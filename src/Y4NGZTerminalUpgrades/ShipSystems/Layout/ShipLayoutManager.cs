using System;
using System.Collections.Generic;
using System.IO;
using GameNetcodeStuff;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Layout
{
    internal static class ShipLayoutManager
    {
        private static AssetBundle _widerBundle;
        private static AssetBundle _twoStoryBundle;
        private static bool _bundlesLoaded;
        private static bool _loggedWiderNotInstalled;
        private static bool _loggedTwoStoryNotInstalled;
        private static bool _warnedWiderLayoutUnavailable;
        private static bool _warnedTwoStoryLayoutUnavailable;

        // Players whose CharacterController this pass disabled. Restoring is keyed off this
        // set rather than off isPlayerDead so a player who dies mid-refit still gets their
        // controller back, and a controller we never disabled is never force-enabled (#436).
        private static readonly HashSet<PlayerControllerB> LayoutDisabledControllers =
            new HashSet<PlayerControllerB>();

        // ── #716 D3: refit scope ────────────────────────────────────────────
        // A refit runs the placement pass five times over ~6.7s, and each pass resolved
        // ~40 objects by name. Every miss fell through to a whole-heap
        // Resources.FindObjectsOfTypeAll<Transform>() walk, so one refit could run dozens
        // of them. The scope below resolves each name at most once per pass, builds the
        // heap index at most once per pass (five per refit, not ~40), and replaces the
        // per-object Info spam with a single summary line when the scope closes.
        private static readonly Dictionary<string, GameObject> PassResolvedObjects =
            new Dictionary<string, GameObject>(StringComparer.Ordinal);
        private static Dictionary<string, GameObject> _refitSceneIndex;
        private static GameObject _refitSceneIndexSample;
        private static int _refitSceneIndexFrame = -1;
        private static bool _refitScopeActive;
        private static bool _refitPassActive;
        private static int _refitPasses;
        private static int _refitLookups;
        private static int _refitPassCacheHits;
        private static int _refitSceneIndexBuilds;
        private static int _refitObjectsMoved;

        /// <summary>
        /// Opens the per-refit resolve scope. Scopes do NOT nest: a second call restarts the
        /// scope from zero and the earlier one's counters are discarded without a summary.
        /// There is only ever one refit in flight, so that is the honest contract.
        /// </summary>
        internal static void BeginRefitScope()
        {
            ResetRefitScopeState();
            _refitScopeActive = true;
            _refitPasses = 0;
            _refitLookups = 0;
            _refitPassCacheHits = 0;
            _refitSceneIndexBuilds = 0;
            _refitObjectsMoved = 0;
        }

        /// <summary>
        /// Closes the scope, drops the cached object references so nothing this refit
        /// resolved is kept alive, and emits the one Info line that replaced the per-object
        /// chatter.
        /// </summary>
        internal static void EndRefitScope()
        {
            if (!_refitScopeActive)
            {
                // Still clear: an abandoned scope must not leave caches behind.
                ResetRefitScopeState();
                return;
            }

            TerminalUpgradesBootstrap.Log?.LogInfo(
                $"[ShipLayout] Refit placement complete: passes={_refitPasses}, nameLookups={_refitLookups}, " +
                $"cached={_refitPassCacheHits}, heapScans={_refitSceneIndexBuilds}, objectsMoved={_refitObjectsMoved}.");

            ResetRefitScopeState();
        }

        /// <summary>
        /// Unconditional clear of every scope cache and flag, with no summary line.
        /// <para>
        /// <see cref="EndRefitScope"/> is called from a coroutine <c>finally</c>, and Unity
        /// does NOT run those when a coroutine is aborted (StopCoroutine, the owner destroyed,
        /// a scene unload). A disconnect during the ~6.7s placement window would otherwise
        /// leave the scope open with an index full of destroyed objects, and the next
        /// session's name lookups would resolve to them. So the disconnect patch, the
        /// ship-phase reset and the controller's OnDisable/OnDestroy all call this directly
        /// (#716 D3).
        /// </para>
        /// </summary>
        internal static void ResetRefitScopeState()
        {
            _refitScopeActive = false;
            _refitPassActive = false;
            _refitSceneIndex = null;
            _refitSceneIndexSample = null;
            _refitSceneIndexFrame = -1;
            PassResolvedObjects.Clear();
        }

        /// <summary>
        /// Starts one placement pass. Positive and negative name resolutions are cached for
        /// the duration of the pass only: the later passes exist precisely to pick up objects
        /// that appeared after the earlier ones, so a cross-pass negative cache would defeat
        /// the retry.
        /// </summary>
        private static void BeginRefitPass()
        {
            PassResolvedObjects.Clear();
            // The heap index is per-pass for the same reason the resolve cache is: a later
            // pass has to be able to see an object that appeared after the earlier one.
            InvalidateSceneIndex();
            _refitPassActive = true;
            if (_refitScopeActive)
                _refitPasses++;
        }

        private static void EndRefitPass()
        {
            _refitPassActive = false;
            PassResolvedObjects.Clear();
            InvalidateSceneIndex();
        }

        private static void InvalidateSceneIndex()
        {
            _refitSceneIndex = null;
            _refitSceneIndexSample = null;
            _refitSceneIndexFrame = -1;
        }

        /// <summary>
        /// A silently swallowed layout exception used to leave a mis-parented item or an
        /// unskinned railing with nothing in the log. Each site reports its first failure at
        /// Debug with the exception type, then stays quiet (#716 G5).
        /// </summary>
        private static void LogSwallowedOnce(string site, Exception ex)
        {
            if (!LoggedSwallowedSites.Add(site))
                return;

            TerminalUpgradesBootstrap.Log?.LogDebug(
                $"[ShipLayout] {site} swallowed {ex?.GetType().Name ?? "null"}: {ex?.Message}. Further occurrences at this site are not logged.");
        }

        private static readonly HashSet<string> LoggedSwallowedSites =
            new HashSet<string>(StringComparer.Ordinal);

        private static void CountMovedObject()
        {
            if (_refitScopeActive)
                _refitObjectsMoved++;
        }

        /// <summary>
        /// The heap walk behind <see cref="FindSceneObjectByName"/>, indexed by name so it
        /// runs at most once per pass instead of once per missing name. It is deliberately
        /// NOT held across passes: an object created inactive after a pass's index was built
        /// is invisible to that index, and picking up exactly those late arrivals is why the
        /// later passes exist. Five heap scans per refit is still far below the old ~40.
        /// </summary>
        private static Dictionary<string, GameObject> GetSceneIndex()
        {
            if (IsSceneIndexUsable())
                return _refitSceneIndex;

            var index = new Dictionary<string, GameObject>(StringComparer.Ordinal);
            GameObject sample = null;
            Transform[] all = Resources.FindObjectsOfTypeAll<Transform>();
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (t == null) continue;
                GameObject go = t.gameObject;
                if (go == null || !go.scene.IsValid()) continue;
                if (index.ContainsKey(t.name)) continue;

                index[t.name] = go;
                if (sample == null)
                    sample = go;
            }

            _refitSceneIndexBuilds++;
            _refitSceneIndex = index;
            _refitSceneIndexSample = sample;
            _refitSceneIndexFrame = Time.frameCount;
            return index;
        }

        /// <summary>
        /// The index is frame-scoped rather than scope-scoped. A placement pass runs inside a
        /// single frame, so this still gives at most one heap walk per pass, and it also
        /// covers callers outside a refit scope, which would otherwise walk the heap once per
        /// missing name. It is additionally validated against a scene unload: a disconnect or
        /// reload destroys everything the index points at, so a cached index whose sample
        /// object is dead or whose scene is no longer loaded is rebuilt rather than handed
        /// back with destroyed references in it (#716 D3).
        /// </summary>
        private static bool IsSceneIndexUsable()
        {
            if (_refitSceneIndex == null || _refitSceneIndexFrame != Time.frameCount)
                return false;

            return _refitSceneIndexSample != null && _refitSceneIndexSample.scene.isLoaded;
        }

        internal static ShipLayoutType CurrentLayout { get; set; } = ShipLayoutType.Vanilla;

        internal static Material[] CachedLampMaterials { get; set; }
        internal static Material CachedBulbOnMat { get; set; }
        internal static Material CachedBulbOffMat { get; set; }
        internal static Material CachedCatwalkMaterial { get; set; }

        internal static void Initialize()
        {
            if (_bundlesLoaded) return;

            // #429: no longer our own bundle copies. Borrow the bundle the real mod already
            // loaded when it is installed; leave the slot null otherwise so
            // HasRequiredBundlesForLayout fails soft and the corresponding upgrade stays gated.
            //
            // #436: the latch only closes once every installed mod's bundle has actually been
            // borrowed. A null borrow is transient - the other mod may not have loaded its
            // bundle yet - and latching on it used to cache the null forever, which on a
            // machine that HAS the mod turned a one-frame race into a permanent failure.
            bool allBorrowsResolved = true;

            if (ShipLayoutModIntegration.WiderShipInstalled)
            {
                if (_widerBundle == null)
                    _widerBundle = ShipLayoutModIntegration.GetWiderBundle();
                if (_widerBundle == null)
                    allBorrowsResolved = false;
            }
            else if (!_loggedWiderNotInstalled)
            {
                _loggedWiderNotInstalled = true;
                TerminalUpgradesBootstrap.Log?.LogInfo("[ShipLayout] Wider Ship Mod not installed; wider layout integration is inactive.");
            }

            if (ShipLayoutModIntegration.TwoStoryShipInstalled)
            {
                if (_twoStoryBundle == null)
                    _twoStoryBundle = ShipLayoutModIntegration.GetTwoStoryBundle();
                if (_twoStoryBundle == null)
                    allBorrowsResolved = false;
            }
            else if (!_loggedTwoStoryNotInstalled)
            {
                _loggedTwoStoryNotInstalled = true;
                TerminalUpgradesBootstrap.Log?.LogInfo("[ShipLayout] 2 Story Ship not installed; two-story layout integration is inactive.");
            }

            _bundlesLoaded = allBorrowsResolved;
        }

        /// <summary>
        /// Permanent, non-retryable reason a layout cannot be built on this machine: the mod
        /// whose asset bundle it is made of is not installed here. Distinct from a null bundle
        /// on a machine that does have the mod, which is transient and worth retrying (#436).
        /// </summary>
        internal static bool TryGetMissingLayoutMod(ShipLayoutType layout, out string missingModName)
        {
            missingModName = null;

            // Mirrors HasRequiredBundlesForLayout: the combined layout is built entirely from
            // the two-story bundle, so it does not require the wider mod's bundle.
            bool needsWiderBundle = layout == ShipLayoutType.Wider;
            bool needsTwoStoryBundle = layout == ShipLayoutType.TwoStory || layout == ShipLayoutType.WiderAndTwoStory;

            if (needsWiderBundle && !ShipLayoutModIntegration.WiderShipInstalled)
            {
                missingModName = "Wider Ship Mod";
                return true;
            }

            if (needsTwoStoryBundle && !ShipLayoutModIntegration.TwoStoryShipInstalled)
            {
                missingModName = "2 Story Ship";
                return true;
            }

            return false;
        }

        internal static void ApplyLayoutAtShipAwake(StartOfRound sor)
        {
            if (sor == null || sor.elevatorTransform == null) return;

            ShipLayoutType target = ShipCommandController.Instance?.GetComputedLayout() ?? ShipLayoutType.Vanilla;
            if (target == ShipLayoutType.Vanilla) return;

            // Re-apply every Awake so the ship is consistent across runs.
            // This mirrors how the upstream mods work and is the guaranteed-safe path.
            try
            {
                TerminalUpgradesBootstrap.Log?.LogInfo($"[ShipLayout] Applying layout {target} at StartOfRound.Awake.");
                if (ApplyLayout(target, sor))
                {
                    CurrentLayout = target;
                    ShipLayoutRefresh.RefreshAllLguReferences();
                }
                else
                {
                    TerminalUpgradesBootstrap.Log?.LogWarning($"[ShipLayout] Layout {target} was not applied at Awake; required assets or prefabs were unavailable.");
                }
            }
            catch (Exception ex)
            {
                TerminalUpgradesBootstrap.Log?.LogError($"[ShipLayout] Failed to apply layout {target} at Awake: {ex.Message}");
                TerminalUpgradesBootstrap.Log?.LogError(ex.StackTrace);
            }
        }

        internal static bool TryApplyLayoutWithSafeguards(ShipLayoutType target, StartOfRound sor)
        {
            if (target == ShipLayoutType.Vanilla) return true;
            if (sor == null || sor.elevatorTransform == null)
            {
                TerminalUpgradesBootstrap.Log?.LogWarning("[ShipLayout] Layout apply skipped: no StartOfRound or elevatorTransform.");
                return false;
            }

            if (!HasRequiredBundlesForLayout(target))
                return false;

            TerminalUpgradesBootstrap.Log?.LogInfo($"[ShipLayout] Applying layout {target} with safeguards.");

            // ── Step 1: teleport all alive players high above the ship (outside any geometry) ──
            PlayerControllerB[] players = sor.allPlayerScripts;
            Vector3 aboveShip = sor.elevatorTransform.position + Vector3.up * 30f;

            if (players != null)
            {
                for (int i = 0; i < players.Length; i++)
                {
                    PlayerControllerB p = players[i];
                    if (p == null || p.isPlayerDead) continue;
                    try
                    {
                        CharacterController cc = p.GetComponent<CharacterController>();
                        if (cc != null) cc.enabled = false;
                        LayoutDisabledControllers.Add(p);

                        // Spread players slightly so they don't collide with each other
                        p.transform.position = aboveShip + Vector3.right * (i * 2f);
                    }
                    catch (Exception ex)
                    {
                        TerminalUpgradesBootstrap.Log?.LogWarning($"[ShipLayout] Player pre-teleport failed: {ex.Message}");
                    }
                }
            }

            // ── Step 2: anchor loose items inside the ship so they don't fall through deleted floors ──
            var shipBounds = sor.shipBounds;
            var itemsAnchored = new System.Collections.Generic.List<(GrabbableObject item, Transform originalParent)>();
            try
            {
                GrabbableObject[] items = UnityEngine.Object.FindObjectsOfType<GrabbableObject>();
                for (int i = 0; i < items.Length; i++)
                {
                    GrabbableObject item = items[i];
                    if (item == null || item.isHeld || item.isInElevator) continue;
                    if (shipBounds != null && !shipBounds.bounds.Contains(item.transform.position)) continue;

                    itemsAnchored.Add((item, item.transform.parent));
                    item.transform.SetParent(sor.elevatorTransform, worldPositionStays: true);
                }
            }
            catch (Exception ex)
            {
                TerminalUpgradesBootstrap.Log?.LogWarning($"[ShipLayout] Item anchor failed: {ex.Message}");
            }

            // ── Step 3: Apply layout ──
            bool success = false;
            try
            {
                success = ApplyLayout(target, sor);
                if (success)
                    CurrentLayout = target;
            }
            catch (Exception ex)
            {
                TerminalUpgradesBootstrap.Log?.LogError($"[ShipLayout] Layout apply failed: {ex.Message}.");
                TerminalUpgradesBootstrap.Log?.LogError(ex.StackTrace);
            }

            // ── Step 4: Restore items ──
            for (int i = 0; i < itemsAnchored.Count; i++)
            {
                var (item, originalParent) = itemsAnchored[i];
                if (item == null) continue;
                try
                {
                    item.transform.SetParent(originalParent, worldPositionStays: true);
                }
                catch (Exception ex) { LogSwallowedOnce("RestoreAnchoredItem", ex); }
            }

            // ── Step 5: Raycast to find new floor and place players back safely ──
            if (success && players != null)
            {
                for (int i = 0; i < players.Length; i++)
                {
                    PlayerControllerB p = players[i];
                    if (p == null || p.isPlayerDead) continue;
                    try
                    {
                        CharacterController cc = p.GetComponent<CharacterController>();

                        // Start raycast from inside the main room, pointing down
                        // Approximate main room center: slightly above expected floor
                        Vector3 roomCenter = sor.elevatorTransform.TransformPoint(new Vector3(0f, 2f, -5f));
                        Vector3 rayStart = roomCenter + Vector3.right * (i * 0.5f);
                        RaycastHit hit;
                        Vector3 targetPos;

                        if (Physics.Raycast(rayStart, Vector3.down, out hit, 8f))
                        {
                            // Account for CharacterController height so FEET are above floor, not center
                            float halfHeight = cc != null ? cc.height * 0.5f : 0.9f;
                            targetPos = hit.point + Vector3.up * (halfHeight + 0.1f);
                            TerminalUpgradesBootstrap.Log?.LogDebug($"[ShipLayout] Floor found for {p.playerUsername} at {hit.point} distance={hit.distance:F2} halfHeight={halfHeight:F2}");
                        }
                        else
                        {
                            // Fallback: place at main room center, well above floor
                            float halfHeight = cc != null ? cc.height * 0.5f : 0.9f;
                            targetPos = sor.elevatorTransform.TransformPoint(new Vector3(0f, -1.5f + halfHeight + 0.1f, -5f));
                            TerminalUpgradesBootstrap.Log?.LogWarning($"[ShipLayout] Floor raycast missed for {p.playerUsername}; using fallback.");
                        }

                        if (cc != null) cc.enabled = false;
                        LayoutDisabledControllers.Add(p);
                        p.transform.position = targetPos;
                        RestorePlayerController(p);
                    }
                    catch (Exception ex)
                    {
                        TerminalUpgradesBootstrap.Log?.LogWarning($"[ShipLayout] Player post-teleport failed: {ex.Message}");
                        RestorePlayerController(p);
                    }
                }

                RestorePlayerControllers(players);
                ShipLayoutRefresh.RefreshAllLguReferences();
                TerminalUpgradesBootstrap.Log?.LogInfo("[ShipLayout] Layout apply succeeded.");
            }
            else if (!success)
            {
                RestorePlayerControllers(players);
                TerminalUpgradesBootstrap.Log?.LogWarning("[ShipLayout] Layout apply failed.");
            }

            // Both branches above ran a full restore pass, so the ledger has done its job;
            // it must not leak into the next refit (#436).
            LayoutDisabledControllers.Clear();

            return success;
        }

        private static void RestorePlayerControllers(PlayerControllerB[] players)
        {
            if (players == null) return;

            for (int i = 0; i < players.Length; i++)
                RestorePlayerController(players[i]);
        }

        private static void RestorePlayerController(PlayerControllerB player)
        {
            if (player == null) return;

            // A player who died between the pre-teleport disable and here still has the
            // CharacterController this pass switched off, and nothing on the respawn path
            // turns it back on - they respawn unable to move. Restore anyone this pass
            // disabled regardless of death state, and never force-enable a controller we
            // did not disable ourselves (#436).
            if (player.isPlayerDead && !LayoutDisabledControllers.Contains(player)) return;

            try
            {
                CharacterController cc = player.GetComponent<CharacterController>();
                if (cc != null)
                {
                    cc.detectCollisions = true;
                    cc.enabled = true;
                }

                if (player.thisController != null)
                {
                    player.thisController.detectCollisions = true;
                    player.thisController.enabled = true;
                }
            }
            catch (Exception ex)
            {
                TerminalUpgradesBootstrap.Log?.LogWarning($"[ShipLayout] Player controller restore failed: {ex.Message}");
            }
        }

        internal static bool ApplyLayout(ShipLayoutType layout, StartOfRound sor)
        {
            Initialize();
            if (!HasRequiredBundlesForLayout(layout))
                return false;

            Transform ship = sor.elevatorTransform;

            bool applyWider = layout == ShipLayoutType.Wider || layout == ShipLayoutType.WiderAndTwoStory;
            bool applyTwoStory = layout == ShipLayoutType.TwoStory || layout == ShipLayoutType.WiderAndTwoStory;

            if (layout == ShipLayoutType.WiderAndTwoStory)
            {
                bool convertingFromRuntimeWider = WiderShipApplicator.HasRuntimeWiderArtifacts(ship);
                WiderShipApplicator.CleanupForTwoStoryCombo(ship);
                bool success = TwoStoryApplicator.Apply(ship, widerActive: true, convertingFromRuntimeWider: convertingFromRuntimeWider);
                if (success)
                {
                    RefreshLayoutObjectPlacements(layout, sor);
                }
                return success;
            }

            if (applyWider)
            {
                if (!WiderShipApplicator.Apply(ship, twoStoryActive: applyTwoStory))
                    return false;
            }

            if (applyTwoStory)
            {
                if (!TwoStoryApplicator.Apply(ship, widerActive: applyWider, convertingFromRuntimeWider: false))
                    return false;
            }

            RefreshLayoutObjectPlacements(layout, sor);
            return true;
        }

        private static bool HasRequiredBundlesForLayout(ShipLayoutType layout)
        {
            Initialize();

            bool needsWiderBundle = layout == ShipLayoutType.Wider;
            bool needsTwoStoryBundle = layout == ShipLayoutType.TwoStory || layout == ShipLayoutType.WiderAndTwoStory;
            bool ok = true;

            // "Mod not installed" is a permanent, expected configuration - a single warning,
            // not a repeated error. Only a null bundle on a machine that does have the mod is
            // an actual fault worth an error on every attempt (#436).
            if (needsWiderBundle && _widerBundle == null)
            {
                if (ShipLayoutModIntegration.WiderShipInstalled)
                {
                    TerminalUpgradesBootstrap.Log?.LogError("[ShipLayout] Wider bundle unavailable (its asset bundle could not be obtained); layout application aborted before moving ship objects.");
                }
                else if (!_warnedWiderLayoutUnavailable)
                {
                    _warnedWiderLayoutUnavailable = true;
                    TerminalUpgradesBootstrap.Log?.LogWarning("[ShipLayout] Wider Ship Mod is not installed; the wider ship layout cannot be built on this machine and the vanilla layout is kept.");
                }
                ok = false;
            }

            if (needsTwoStoryBundle && _twoStoryBundle == null)
            {
                if (ShipLayoutModIntegration.TwoStoryShipInstalled)
                {
                    TerminalUpgradesBootstrap.Log?.LogError("[ShipLayout] Two-story bundle unavailable (its asset bundle could not be obtained); layout application aborted before moving ship objects.");
                }
                else if (!_warnedTwoStoryLayoutUnavailable)
                {
                    _warnedTwoStoryLayoutUnavailable = true;
                    TerminalUpgradesBootstrap.Log?.LogWarning("[ShipLayout] 2 Story Ship is not installed; the two-story ship layout cannot be built on this machine and the vanilla layout is kept.");
                }
                ok = false;
            }

            return ok;
        }

        internal static void RefreshLayoutObjectPlacements(ShipLayoutType layout, StartOfRound sor)
        {
            if (layout == ShipLayoutType.Vanilla || sor == null || sor.elevatorTransform == null) return;

            Transform ship = sor.elevatorTransform;
            bool widerActive = layout == ShipLayoutType.Wider || layout == ShipLayoutType.WiderAndTwoStory;
            bool twoStoryActive = layout == ShipLayoutType.TwoStory || layout == ShipLayoutType.WiderAndTwoStory;

            BeginRefitPass();
            try
            {
                LayoutFixer.FixWallMountedObjects(ship, widerActive, twoStoryActive);
                LayoutFixer.LogDiagnostics(ship);
            }
            finally
            {
                EndRefitPass();
            }
        }

        // ─────────────────────────────────────────────────────────────────
        // Wider Ship Application
        // Faithful clone of WiderShipMod ShipSides.CreateBothSides() +
        // Walls.CreateWalls() + ShipSides.DestroyStuff()
        // ─────────────────────────────────────────────────────────────────
        private static class WiderShipApplicator
        {
            internal static bool HasRuntimeWiderArtifacts(Transform ship)
            {
                if (ShipLayoutManager.FindSceneObjectByName("ShipBoth_LGU") != null || ShipLayoutManager.FindSceneObjectByName("ShipBoth") != null)
                    return true;

                Transform vanillaInside = ship != null ? ship.Find("ShipInside") : null;
                MeshRenderer renderer = vanillaInside != null ? vanillaInside.GetComponent<MeshRenderer>() : null;
                MeshCollider collider = vanillaInside != null ? vanillaInside.GetComponent<MeshCollider>() : null;
                return (renderer != null && !renderer.enabled) || (collider != null && !collider.enabled);
            }

            internal static void CleanupForTwoStoryCombo(Transform ship)
            {
                ShipLayoutManager.CacheCatwalkMaterial(GameObject.Find("Environment/HangarShip/CatwalkShip") ?? ShipLayoutManager.FindSceneObjectByName("CatwalkShip"));
                DestroyExtendedLightCopies();

                ShipLayoutManager.DestroyOldIfExists("ShipBoth_LGU");
                ShipLayoutManager.DestroyOldIfExists("ShipBoth");
                ShipLayoutManager.DestroyOldIfExists("wall_left");
                ShipLayoutManager.DestroyOldIfExists("wall_right");
                ShipLayoutManager.DestroyOldIfExists("left_window");
                ShipLayoutManager.DestroyOldIfExists("right_window");
                ShipLayoutManager.DestroyOldIfExists("floor_window");

                Transform vanillaInside = ship != null ? ship.Find("ShipInside") : null;
                if (vanillaInside != null)
                {
                    vanillaInside.gameObject.SetActive(true);
                    MeshRenderer renderer = vanillaInside.GetComponent<MeshRenderer>();
                    if (renderer != null) renderer.enabled = true;
                    MeshCollider collider = vanillaInside.GetComponent<MeshCollider>();
                    if (collider != null) collider.enabled = true;
                }

                TerminalUpgradesBootstrap.Log?.LogInfo("[ShipLayout] Cleaned full WiderShip runtime artifacts before applying 2Story wider-compatible combo.");
            }

            internal static bool Apply(Transform ship, bool twoStoryActive)
            {
                if (_widerBundle == null)
                {
                    TerminalUpgradesBootstrap.Log?.LogError("[ShipLayout] Wider bundle missing; cannot apply wider layout.");
                    return false;
                }

                // Clean up any previously-applied wider objects from failed attempts
                DestroyOldIfExists("ShipBoth_LGU");
                DestroyOldIfExists("wall_left");
                DestroyOldIfExists("wall_right");
                DestroyOldIfExists("left_window");
                DestroyOldIfExists("right_window");
                DestroyOldIfExists("floor_window");
                if (twoStoryActive)
                    DestroyExtendedLightCopies();

                // Find vanilla references (using exact paths like upstream)
                GameObject vanilaSI = GameObject.Find("Environment/HangarShip/ShipInside");
                GameObject vanilaPosters = GameObject.Find("Environment/HangarShip/Plane.001");
                GameObject vanilaSR = GameObject.Find("Environment/HangarShip/ShipRails");
                GameObject vanilaSRP = GameObject.Find("Environment/HangarShip/ShipRailPosts");
                GameObject vanilaCatwalk = GameObject.Find("Environment/HangarShip/CatwalkShip");
                GameObject vanilaCatwalkRLB = GameObject.Find("Environment/HangarShip/CatwalkRailLiningB");
                GameObject vanilaCatwalkRL = GameObject.Find("Environment/HangarShip/CatwalkRailLining");
                ShipLayoutManager.CacheCatwalkMaterial(vanilaCatwalk);

                if (vanilaSI == null)
                {
                    TerminalUpgradesBootstrap.Log?.LogWarning("[ShipLayout] Wider: ShipInside not found; layout may already be applied.");
                    return HasRuntimeWiderArtifacts(ship);
                }

                // Guard against double-application
                var vanilaRenderer = vanilaSI.GetComponent<MeshRenderer>();
                if (vanilaRenderer != null && !vanilaRenderer.enabled)
                {
                    TerminalUpgradesBootstrap.Log?.LogInfo("[ShipLayout] Wider: ShipInside already disabled; layout likely already applied.");
                    return HasRuntimeWiderArtifacts(ship);
                }

                // ── 1. Create wider ship prefab ──
                // Upstream: ObjMethods.CreateShipObj(vanilaSI, "ShipBoth.prefab", layer, tag)
                GameObject widerShipPrefab = LoadPrefab(_widerBundle, "ShipBoth.prefab");
                if (widerShipPrefab == null)
                {
                    TerminalUpgradesBootstrap.Log?.LogError("[ShipLayout] Wider: prefab 'ShipBoth.prefab' not found in bundle.");
                    return false;
                }

                GameObject shipBoth = UnityEngine.Object.Instantiate(widerShipPrefab, vanilaSI.transform.parent);
                shipBoth.transform.position = vanilaSI.transform.position;
                shipBoth.name = "ShipBoth_LGU";
                shipBoth.tag = vanilaSI.tag;
                shipBoth.layer = vanilaSI.layer;
                // CRITICAL: upstream mod sets localPosition = zero after setting world position.
                // The prefab is authored relative to HangarShip's origin, not ShipInside's offset.
                shipBoth.transform.localPosition = Vector3.zero;

                // ── 2. Create poster ──
                // Clone upstream CreateShipObj exactly: parent = vanilaPosters.parent,
                // world pos = vanilaPosters pos, then set name/tag/layer/localPos.
                GameObject posterPrefab = LoadPrefab(_widerBundle, "Plane.001Both.fbx");
                if (posterPrefab != null && vanilaPosters != null)
                {
                    GameObject newPoster = UnityEngine.Object.Instantiate(posterPrefab, vanilaPosters.transform.parent);
                    newPoster.transform.position = vanilaPosters.transform.position;
                    newPoster.name = vanilaPosters.name;
                    newPoster.tag = vanilaPosters.tag;
                    newPoster.layer = vanilaPosters.layer;
                    newPoster.transform.localPosition = new Vector3(6.913f, 2.157811f, -9.453f);
                }

                // ── 3. Create inner walls (from Walls.CreateWalls) ──
                // Left wall
                GameObject wallLeftPrefab = LoadPrefab(_widerBundle, "wall_left.prefab");
                if (wallLeftPrefab != null)
                {
                    GameObject wallLeft = UnityEngine.Object.Instantiate(wallLeftPrefab, ship);
                    wallLeft.name = "wall_left";
                    wallLeft.transform.localEulerAngles = new Vector3(0f, 180f, 0f);
                    wallLeft.transform.localPosition = new Vector3(-6f, 0.952f, -5.224f);
                    Transform beams = wallLeft.transform.Find("Beams");
                    Transform wallMesh = wallLeft.transform.Find("Wall");
                    if (beams != null) beams.gameObject.SetActive(false);
                    if (wallMesh == null && beams != null) beams.gameObject.SetActive(true);
                }

                // Right wall
                GameObject wallRightPrefab = twoStoryActive ? null : LoadPrefab(_widerBundle, "wall_right.prefab");
                if (wallRightPrefab != null)
                {
                    GameObject wallRight = UnityEngine.Object.Instantiate(wallRightPrefab, ship);
                    wallRight.name = "wall_right";
                    wallRight.transform.localEulerAngles = new Vector3(0f, 180f, 0f);
                    wallRight.transform.localPosition = new Vector3(-6f, 0.952f, -8.16f);
                    Transform beams = wallRight.transform.Find("Beams");
                    Transform wallMesh = wallRight.transform.Find("Wall");
                    if (beams != null) beams.gameObject.SetActive(false);
                    if (wallMesh == null && beams != null) beams.gameObject.SetActive(true);
                }

                // ── 4. Disable window objects from wall prefabs ──
                var leftWin = GameObject.Find("left_window");
                if (leftWin != null) leftWin.SetActive(false);
                var rightWin = GameObject.Find("right_window");
                if (rightWin != null) rightWin.SetActive(false);
                var floorWin = GameObject.Find("floor_window");
                if (floorWin != null) floorWin.SetActive(false);

                // ── 5. DestroyStuff ──
                // Disable vanilla interior mesh/collider (don't Destroy — items might be parented)
                if (vanilaSI != null)
                {
                    var mr = vanilaSI.GetComponent<MeshRenderer>();
                    if (mr != null) mr.enabled = false;
                    var mc = vanilaSI.GetComponent<MeshCollider>();
                    if (mc != null) mc.enabled = false;
                }
                if (vanilaSR != null) UnityEngine.Object.Destroy(vanilaSR);
                if (vanilaSRP != null) UnityEngine.Object.Destroy(vanilaSRP);
                if (vanilaCatwalk != null) UnityEngine.Object.Destroy(vanilaCatwalk);
                if (vanilaCatwalkRLB != null) UnityEngine.Object.Destroy(vanilaCatwalkRLB);
                if (vanilaCatwalkRL != null) UnityEngine.Object.Destroy(vanilaCatwalkRL);
                if (vanilaPosters != null) UnityEngine.Object.Destroy(vanilaPosters);

                // Railing collider
                GameObject railing = GameObject.Find("HangarShip/Railing");
                if (railing != null) UnityEngine.Object.Destroy(railing);

                // ── 6. Move objects (exact clone of upstream CreateBothSides) ──
                MoveObj("ShipDoorClosed", new Vector3(7.3f, 0f, -0.25f), "Environment/HangarShip/ReverbTriggers/");
                ScaleObj("ShipDoorClosed", new Vector3(16f, 1.76f, 15.5f), "Environment/HangarShip/ReverbTriggers/");
                MoveObj("ShipDoorOpened", new Vector3(7.3f, 0f, -0.25f), "Environment/HangarShip/ReverbTriggers/");
                ScaleObj("ShipDoorOpened", new Vector3(16f, 1.76f, 15.5f), "Environment/HangarShip/ReverbTriggers/");

                MoveObj("OutsideShip (1)", new Vector3(-2.519711f, 0f, -3.763971f), "Environment/HangarShip/ReverbTriggers/");
                ScaleObj("OutsideShip (1)", new Vector3(2.4f, 1.7614f, 1.064288f), "Environment/HangarShip/ReverbTriggers/");
                MoveObj("OutsideShip (2)", new Vector3(2.304527f, 3.1895f, 8.89f), "Environment/HangarShip/ReverbTriggers/");
                MoveObj("OutsideShip (3)", new Vector3(14.13f, 3.1895f, 6.08f), "Environment/HangarShip/ReverbTriggers/");

                MoveObj("VentEntrance", new Vector3(-1.37f, 0.567f, 0.721f), "Environment/HangarShip/");

                RotateObj("ChargeStation", Vector3.up, "Environment/HangarShip/ShipModels2b/", -60f);
                MoveObj("ChargeStation", new Vector3(4.201f, 1.25f, -3.774f), "Environment/HangarShip/ShipModels2b/");

                MoveObj("Light (3)", new Vector3(3f, 3.13f, -3.1f), "Environment/HangarShip/ShipModels2b/");
                MoveObj("Light (1)", new Vector3(4.742f, 3.249997f, -10.823f), "Environment/HangarShip/ShipModels2b/");
                RotateObj("Light (3)", Vector3.up, "Environment/HangarShip/ShipModels2b/", -85f);

                MoveObj("LadderShort", new Vector3(6.568f, -2.58f, 2f), "Environment/HangarShip/");
                SetAnglesObj("LadderShort", new Vector3(0f, 120f, 0f), "Environment/HangarShip/");

                MoveObj("LadderShort (1)", new Vector3(-6.93f, -2.58f, -16.156f), "Environment/HangarShip/");

                MoveObj("HangarDoorButtonPanel", new Vector3(6.412f, 2.546f, -3.328f), "Environment/HangarShip/AnimatedShipDoor/");
                SetAnglesObj("HangarDoorButtonPanel", new Vector3(90f, 0f, 0f), "Environment/HangarShip/AnimatedShipDoor/");

                MoveObj("SingleScreen", new Vector3(-3.7253f, -1.017f, 1.9057f), "Environment/HangarShip/ShipModels2b/MonitorWall/");
                SetAnglesObj("SingleScreen", new Vector3(-90f, -90f, -28f), "Environment/HangarShip/ShipModels2b/MonitorWall/");

                MoveObj("Cube.005", new Vector3(5.027f, 3.469644f, -2.696f), "Environment/HangarShip/");
                MoveObj("Cube.006", new Vector3(4.724743f, 3.469644f, -2.696f), "Environment/HangarShip/");

                MoveObj("LeavingShip (3)", new Vector3(-2.817f, 3.2812f, -5.797956f), "Environment/HangarShip/ReverbTriggers/LeavingShipTriggers/HorizontalTriggers/");
                ScaleObj("LeavingShip (3)", new Vector3(2.983845f, 12.2338f, 0.8325825f), "Environment/HangarShip/ReverbTriggers/LeavingShipTriggers/HorizontalTriggers/");
                GameObject leaving6 = GameObject.Find("Environment/HangarShip/ReverbTriggers/LeavingShipTriggers/HorizontalTriggers/LeavingShip (6)");
                if (leaving6 != null) leaving6.SetActive(false);

                SetChildToParent("Pipework2.002", "SideMachineryLeft", "Environment/HangarShip/", "Environment/HangarShip/");
                MoveObj("SideMachineryLeft", new Vector3(8.304f, 1.6f, -2.597f), "Environment/HangarShip/");
                SetAnglesObj("SideMachineryLeft", new Vector3(180f, 90f, -90f), "Environment/HangarShip/");
                ScaleObj("SideMachineryLeft", new Vector3(0.5793436f, 0.4392224f, 0.1953938f), "Environment/HangarShip/");

                SetChildToParent("MeterBoxDevice.001", "SideMachineryRight", "Environment/HangarShip/", "Environment/HangarShip/");
                MoveObj("SideMachineryRight", new Vector3(-4f, 1.947363f, 1.08f), "Environment/HangarShip/");

                AddLocalObj("OutsideShipRoom", new Vector3(0f, 0f, 5f), "Environment/HangarShip/");
                MoveObj("CatwalkUnderneathSupports", new Vector3(-7.093815f, -0.1557276f, -2.39f), "Environment/HangarShip/");

                MoveObj("ShipInnerRoomBoundsTrigger", new Vector3(1.4367f, 1.781f, -6.64f), "Environment/HangarShip/");
                ScaleObj("ShipInnerRoomBoundsTrigger", new Vector3(17.52326f, 5.341722f, 16f), "Environment/HangarShip/");

                MoveObj("ShipBoundsTrigger", new Vector3(1.4908f, 4.1675f, -6.73f), "Environment/HangarShip/");
                ScaleObj("ShipBoundsTrigger", new Vector3(23.75926f, 10.11447f, 22f), "Environment/HangarShip/");

                MoveObj("GiantCylinderMagnet", new Vector3(-0.08f, 2.46f, -14.72f), "Environment/HangarShip/");

                GameObject wallIns = GameObject.Find("Environment/HangarShip/WallInsulator");
                if (wallIns != null) wallIns.SetActive(false);
                GameObject wallIns2 = GameObject.Find("Environment/HangarShip/WallInsulator2");
                if (wallIns2 != null) wallIns2.SetActive(false);

                // ── 7. Copy lamps for extended sides (from LightPatches.cs) ──
                string lightsPath = "Environment/HangarShip/ShipElectricLights/";
                if (!twoStoryActive)
                {
                    string[] lampNames = new string[6] { "HangingLamp (3)", "HangingLamp (4)", "Area Light (4)", "Area Light (5)", "Area Light (8)", "Area Light (7)" };
                    foreach (string lamp in lampNames)
                    {
                        GameObject lampObj = GameObject.Find(lightsPath + lamp);
                        if (lampObj != null)
                        {
                            GameObject copy = UnityEngine.Object.Instantiate(lampObj, lampObj.transform.parent);
                            copy.transform.position += new Vector3(0f, 0f, -4.5f);
                            copy.name = lamp + "_left";
                        }
                    }
                    foreach (string lamp in lampNames)
                    {
                        GameObject lampObj = GameObject.Find(lightsPath + lamp);
                        if (lampObj != null)
                        {
                            GameObject copy = UnityEngine.Object.Instantiate(lampObj, lampObj.transform.parent);
                            copy.transform.position += new Vector3(0f, 0f, 4.5f);
                            copy.name = lamp + "_right";
                        }
                    }
                }

                // Cache lamp materials for the ShipLights patch
                GameObject hangingLamp3 = GameObject.Find(lightsPath + "HangingLamp (3)");
                if (hangingLamp3 != null)
                {
                    var rend = hangingLamp3.GetComponent<MeshRenderer>();
                    if (rend != null)
                    {
                        CachedLampMaterials = rend.materials;
                        if (CachedLampMaterials.Length > 3) CachedBulbOnMat = CachedLampMaterials[3];
                        if (CachedLampMaterials.Length > 0) CachedBulbOffMat = CachedLampMaterials[0];
                    }
                }

                // ── 8. Decorative objects ──
                // Wall-mounted objects will be corrected by LayoutFixer after
                // all layout pieces are instantiated. We log their pre-fix state
                // for diagnostics but do not move them here — placement fix runs
                // in the post-layout pass and uses raycasts against the final geometry.
                TerminalUpgradesBootstrap.Log?.LogInfo("[ShipLayout] Wider layout applied; wall-mounted object placement will be corrected by post-layout fixer.");

                TerminalUpgradesBootstrap.Log?.LogInfo("[ShipLayout] Wider ship layout applied.");
                return true;
            }

            // Exact clones of upstream ObjMethods helpers
            private static void MoveObj(string objName, Vector3 vector, string pathToObj)
            {
                GameObject obj = GameObject.Find(pathToObj + objName);
                if (obj != null) obj.transform.localPosition = vector;
            }

            private static void AddLocalObj(string objName, Vector3 vector, string pathToObj)
            {
                GameObject obj = GameObject.Find(pathToObj + objName);
                if (obj != null) obj.transform.localPosition += vector;
            }

            private static void ScaleObj(string objName, Vector3 scaleVector, string pathToObj)
            {
                GameObject obj = GameObject.Find(pathToObj + objName);
                if (obj != null) obj.transform.localScale = scaleVector;
            }

            private static void RotateObj(string objName, Vector3 axis, string pathToObj, float angle)
            {
                GameObject obj = GameObject.Find(pathToObj + objName);
                if (obj != null) obj.transform.RotateAround(obj.transform.position, axis, angle);
            }

            private static void SetAnglesObj(string objName, Vector3 angles, string pathToObj)
            {
                GameObject obj = GameObject.Find(pathToObj + objName);
                if (obj != null) obj.transform.localEulerAngles = angles;
            }

            private static void SetChildToParent(string childName, string parentName, string pathToChild, string pathToParent)
            {
                GameObject child = GameObject.Find(pathToChild + childName);
                GameObject parent = GameObject.Find(pathToParent + parentName);
                if (child != null && parent != null)
                    child.transform.SetParent(parent.transform, worldPositionStays: true);
            }

            private static void DestroyOldIfExists(string name)
            {
                GameObject old = FindSceneObjectByName(name);
                if (old != null)
                {
                    TerminalUpgradesBootstrap.Log?.LogInfo($"[ShipLayout] Destroying old layout object: {name}");
                    old.SetActive(false);
                    UnityEngine.Object.Destroy(old);
                }
            }

            private static void DestroyExtendedLightCopies()
            {
                Transform lightsRoot = GameObject.Find("Environment/HangarShip/ShipElectricLights")?.transform;
                if (lightsRoot == null) return;

                for (int i = lightsRoot.childCount - 1; i >= 0; i--)
                {
                    Transform child = lightsRoot.GetChild(i);
                    if (child == null) continue;
                    if (child.name.EndsWith("_left", StringComparison.OrdinalIgnoreCase) ||
                        child.name.EndsWith("_right", StringComparison.OrdinalIgnoreCase))
                    {
                        TerminalUpgradesBootstrap.Log?.LogInfo($"[ShipLayout] Destroying wider light copy for 2Story compatibility: {child.name}");
                        UnityEngine.Object.Destroy(child.gameObject);
                    }
                }
            }
        }

        // ─────────────────────────────────────────────────────────────────
        // Two-Story Ship Application
        // Adapted from 2StoryShip audit (HarmonyPatches.cs, Setup.cs)
        // ─────────────────────────────────────────────────────────────────
        private static class TwoStoryApplicator
        {
            internal static bool Apply(Transform ship, bool widerActive, bool convertingFromRuntimeWider)
            {
                if (_twoStoryBundle == null)
                {
                    TerminalUpgradesBootstrap.Log?.LogError("[ShipLayout] TwoStory bundle missing; cannot apply two-story layout.");
                    return false;
                }

                DestroyOldIfExists("MelanieShip_LGU");
                DestroyOldIfExists("MelanieShip");
                DestroyOldIfExists("MelanieShipFloor2");
                DestroyOldIfExists("Windows");
                DestroyOldIfExists("ShipInsideBoth");
                DestroyOldIfExists("Catwalk1");

                GameObject vanillaInside = Find(ship, "ShipInside");
                if (vanillaInside == null)
                {
                    TerminalUpgradesBootstrap.Log?.LogWarning("[ShipLayout] TwoStory: ShipInside not found; layout may already be applied.");
                    return ship != null && ship.Find("MelanieShip_LGU") != null;
                }

                // Choose prefab based on whether wider is already active
                string prefabName = widerActive
                    ? "Assets/Melanie2StoryShip/Prefab/ShipInsideWider.prefab"
                    : "Assets/Melanie2StoryShip/Prefab/ShipInside.prefab";
                GameObject prefab = LoadPrefab(_twoStoryBundle, prefabName);
                if (prefab == null)
                {
                    TerminalUpgradesBootstrap.Log?.LogError($"[ShipLayout] TwoStory: prefab '{prefabName}' not found in bundle.");
                    return false;
                }

                GameObject melShip = UnityEngine.Object.Instantiate(prefab, vanillaInside.transform.position, vanillaInside.transform.rotation, ship);
                melShip.name = "MelanieShip_LGU";

                if (widerActive)
                {
                    GameObject placeholder = new GameObject("ShipInsideBoth");
                    placeholder.transform.SetParent(ship, worldPositionStays: false);
                }

                // Build material reference array (audit: matRef)
                Material[] matRef = BuildMaterialRef(ship, vanillaInside);

                // Apply materials to named sub-meshes if present
                ApplyMaterial(melShip.transform, "FloorWindow0", matRef, 0, 2);
                ApplyMaterial(melShip.transform, "RoofWindow0", matRef, 0, 2);
                ApplyMaterial(melShip.transform, "MelWindow0", matRef, 0, 2);
                ApplyMaterial(melShip.transform, "MelWindow1", matRef, 0, 2);
                ApplyMaterial(melShip.transform, "MelWindow2", matRef, 0, 2);

                // Disable vanilla interior and poster
                vanillaInside.SetActive(false);
                GameObject plane = Find(ship, "Plane.001");
                if (plane != null) plane.transform.localScale = Vector3.zero;

                // Adjust ship bounds (audit: HarmonyPatches PreStart)
                AdjustBounds(ship, widerActive);

                // Move ship objects (audit: Setup.ShipSetup)
                MoveTwoStoryObjects(ship, widerActive, convertingFromRuntimeWider);

                GameObject catwalk = CreateTwoStoryCatwalk(melShip, matRef, widerActive);
                ConfigureTwoStoryMeshesAndMaterials(melShip, matRef, widerActive);
                ConfigureTwoStoryLighting(ship, widerActive);
                if (catwalk != null)
                    ApplyMaterialSet(catwalk.transform, "Detail", new[] { matRef[3] }, 3);

                // Navmesh / OffMeshLinks (audit: HarmonyPatches RemoveNav0)
                AdjustTwoStoryNavmesh(ship, widerActive);

                TerminalUpgradesBootstrap.Log?.LogInfo("[ShipLayout] Two-story ship layout applied.");
                return true;
            }

            private static Material[] BuildMaterialRef(Transform ship, GameObject vanillaInside)
            {
                Material[] baseMats = new Material[0];
                try
                {
                    var rend = vanillaInside.GetComponent<MeshRenderer>();
                    if (rend != null) baseMats = rend.sharedMaterials;
                }
                catch (Exception ex) { LogSwallowedOnce("BuildMaterialRef.baseMats", ex); }

                Material railMat = _twoStoryBundle.LoadAsset<Material>("Assets/Melanie2StoryShip/Material/Rail.mat");
                Material wood0Mat = _twoStoryBundle.LoadAsset<Material>("Assets/Melanie2StoryShip/Material/Wood0.mat");
                Material wood1Mat = _twoStoryBundle.LoadAsset<Material>("Assets/Melanie2StoryShip/Material/Wood1.mat");
                Material blackRubberMat = _twoStoryBundle.LoadAsset<Material>("Assets/Melanie2StoryShip/Material/BlackRubber.mat");
                Material glassMat = _twoStoryBundle.LoadAsset<Material>("Assets/Melanie2StoryShip/Material/Glass.mat");
                Material invisMat = _twoStoryBundle.LoadAsset<Material>("Assets/Melanie2StoryShip/Material/Invis.mat");

                Material catwalkMat = null;
                try
                {
                    var catwalk = Find(ship, "CatwalkShip");
                    if (catwalk != null)
                    {
                        var rend = catwalk.GetComponent<MeshRenderer>();
                        if (rend != null && rend.sharedMaterials.Length > 0)
                            catwalkMat = rend.sharedMaterials[0];
                    }
                }
                catch (Exception ex) { LogSwallowedOnce("BuildMaterialRef.catwalkMat", ex); }

                if (catwalkMat == null)
                    catwalkMat = CachedCatwalkMaterial;

                return new Material[10]
                {
                    baseMats.Length > 0 ? baseMats[0] : null,
                    baseMats.Length > 1 ? baseMats[1] : null,
                    baseMats.Length > 2 ? baseMats[2] : null,
                    railMat,
                    wood0Mat,
                    wood1Mat,
                    blackRubberMat,
                    catwalkMat,
                    glassMat,
                    invisMat
                };
            }

            private static void ConfigureTwoStoryMeshesAndMaterials(GameObject melShip, Material[] matRef, bool widerActive)
            {
                if (melShip == null || matRef == null) return;

                int wider = widerActive ? 1 : 0;
                const int layout = 0;
                const int detailStyle = 0;
                const int railStyle = 0;

                ApplyMaterial(melShip.transform, "Catwalk0", matRef, 7);
                ApplyMaterialSet(melShip.transform, "Detail", new[] { matRef[3], matRef[6], matRef[2], matRef[1] }, 2);
                ApplyMaterial(melShip.transform, "Detail0", matRef, 2);
                ApplyMaterial(melShip.transform, "Floor0", matRef, 2);
                ApplyMaterialSet(melShip.transform, "Floor1", new[] { matRef[2], matRef[1] }, 2);
                ApplyMaterial(melShip.transform, "Rail0", matRef, 3);
                ApplyMaterialSet(melShip.transform, "Roof0", new[] { matRef[0], matRef[2] }, 0);
                ApplyMaterial(melShip.transform, "WallOut", matRef, 0);
                ApplyMaterial(melShip.transform, "WallIn", matRef, 1);

                AssignMesh(melShip.transform, "Floor1",
                    $"Assets/Melanie2StoryShip/Mesh/Floor1.{wider}.{layout}.0.mesh",
                    assignFilter: true,
                    assignCollider: true);
                AssignMesh(melShip.transform, "Detail",
                    $"Assets/Melanie2StoryShip/Mesh/NoClip0.{wider}.{layout}.{detailStyle}.mesh",
                    assignFilter: true,
                    assignCollider: false);
                AssignMesh(melShip.transform, "Detail",
                    $"Assets/Melanie2StoryShip/Mesh/Clip0.{wider}.{layout}.0.mesh",
                    assignFilter: false,
                    assignCollider: true);
                AssignMesh(melShip.transform, "Rail0",
                    $"Assets/Melanie2StoryShip/Mesh/NoClip1.{wider}.{layout}.{railStyle}.mesh",
                    assignFilter: true,
                    assignCollider: false);

                if (widerActive)
                {
                    AssignMesh(melShip.transform, "Rail1",
                        $"Assets/Melanie2StoryShip/Mesh/NoClip2.1.{layout}.{railStyle}.mesh",
                        assignFilter: true,
                        assignCollider: false);
                    AssignMesh(melShip.transform, "Rail1",
                        $"Assets/Melanie2StoryShip/Mesh/Clip1.1.{layout}.0.mesh",
                        assignFilter: false,
                        assignCollider: true);
                    ApplyMaterial(melShip.transform, "Rail1", matRef, 3);
                }
            }

            private static GameObject CreateTwoStoryCatwalk(GameObject melShip, Material[] matRef, bool widerActive)
            {
                if (melShip == null) return null;

                string prefabPath = widerActive
                    ? "Assets/Melanie2StoryShip/Prefab/ShipWiderCatwalk0.prefab"
                    : "Assets/Melanie2StoryShip/Prefab/ShipCatwalk0.prefab";
                GameObject prefab = LoadPrefab(_twoStoryBundle, prefabPath);
                if (prefab == null)
                {
                    TerminalUpgradesBootstrap.Log?.LogWarning($"[ShipLayout] TwoStory catwalk prefab missing: {prefabPath}");
                    return null;
                }

                GameObject catwalk = UnityEngine.Object.Instantiate(prefab, melShip.transform.position, melShip.transform.rotation, melShip.transform);
                catwalk.name = "Catwalk1";
                if (matRef != null)
                    ApplyMaterialSet(catwalk.transform, "Detail", new[] { matRef[3] }, 3);
                return catwalk;
            }

            private static void ConfigureTwoStoryLighting(Transform ship, bool widerActive)
            {
                if (ship == null) return;

                DestroyNamedChild(ship, "ShipElectricLights/2StoryLight0");
                DestroyNamedChild(ship, "ShipElectricLights/2StoryLight1");
                DestroyNamedChild(ship, "ShipElectricLights/2StoryLight2");
                DestroyNamedChild(ship, "ShipElectricLights/2StoryLight3");
                DestroyNamedChild(ship, "ShipElectricLights/2StorySpotlight0");
                DestroyNamedChild(ship, "ShipElectricLights/2StorySpotlight1");
                DestroyNamedChild(ship, "ShipElectricLights/2StorySpotlight2");
                DestroyNamedChild(ship, "ShipElectricLights/2StorySpotlight3");
                DestroyNamedChild(ship, "ShipElectricLights/2StoryLamp0");
                DestroyNamedChild(ship, "ShipElectricLights/2StoryLamp1");
                DestroyNamedChild(ship, "ShipElectricLights/2StoryLamp2");
                DestroyNamedChild(ship, "ShipElectricLights/2StoryLamp3");

                if (widerActive)
                {
                    CloneLocal(ship, "ShipElectricLights/Area Light (4)", "2StoryLight0", new Vector3(850f, 0f, 433f));
                    CloneLocal(ship, "ShipElectricLights/Area Light (4)", "2StoryLight1", new Vector3(-600f, 0f, 433f));
                    CloneLocal(ship, "ShipElectricLights/Area Light (4)", "2StoryLight2", new Vector3(850f, -720f, -77f));
                    CloneLocal(ship, "ShipElectricLights/Area Light (4)", "2StoryLight3", new Vector3(-600f, -720f, -77f));
                    CloneLocal(ship, "ShipElectricLights/Area Light (7)", "2StorySpotlight0", new Vector3(850f, 0f, 433f));
                    CloneLocal(ship, "ShipElectricLights/Area Light (7)", "2StorySpotlight1", new Vector3(-600f, 0f, 433f));
                    CloneLocal(ship, "ShipElectricLights/Area Light (7)", "2StorySpotlight2", new Vector3(850f, -720f, -77f));
                    CloneLocal(ship, "ShipElectricLights/Area Light (7)", "2StorySpotlight3", new Vector3(-600f, -720f, -77f));
                    CloneLocal(ship, "ShipElectricLights/HangingLamp (3)", "2StoryLamp0", new Vector3(850f, 0f, 500f));
                    CloneLocal(ship, "ShipElectricLights/HangingLamp (3)", "2StoryLamp1", new Vector3(-600f, 0f, 500f));
                    CloneLocal(ship, "ShipElectricLights/HangingLamp (3)", "2StoryLamp2", new Vector3(850f, -720f, 0f));
                    CloneLocal(ship, "ShipElectricLights/HangingLamp (3)", "2StoryLamp3", new Vector3(-600f, -720f, 0f));

                    ScaleLightRange(ship, "ShipElectricLights/2StoryLight0", 4f);
                    ScaleLightRange(ship, "ShipElectricLights/2StoryLight1", 4f);
                    ScaleLightRange(ship, "ShipElectricLights/2StorySpotlight0", 4f);
                    ScaleLightRange(ship, "ShipElectricLights/2StorySpotlight1", 4f);
                }
                else
                {
                    CloneLocal(ship, "ShipElectricLights/Area Light (3)", "2StoryLight0", new Vector3(800f, 0f, 500f));
                    CloneLocal(ship, "ShipElectricLights/Area Light (3)", "2StoryLight1", new Vector3(-600f, 0f, 500f));
                    CloneLocal(ship, "ShipElectricLights/Area Light (7)", "2StorySpotlight0", new Vector3(800f, 0f, 315f));
                    CloneLocal(ship, "ShipElectricLights/Area Light (7)", "2StorySpotlight1", new Vector3(-600f, 0f, 315f));
                    CloneLocal(ship, "ShipElectricLights/HangingLamp (2)", "2StoryLamp0", new Vector3(800f, 0f, 500f));
                    CloneLocal(ship, "ShipElectricLights/HangingLamp (2)", "2StoryLamp1", new Vector3(-600f, 0f, 500f));
                    ScaleLightRange(ship, "ShipElectricLights/2StoryLight0", 2f);
                }
            }

            private static void CloneLocal(Transform ship, string sourcePath, string newName, Vector3 localPosition)
            {
                GameObject source = Find(ship, sourcePath);
                if (source == null || source.transform.parent == null) return;
                Transform existing = source.transform.parent.Find(newName);
                if (existing != null) UnityEngine.Object.Destroy(existing.gameObject);
                GameObject clone = UnityEngine.Object.Instantiate(source, source.transform.parent);
                clone.name = newName;
                clone.transform.localPosition = localPosition;
                clone.SetActive(true);
                Light light = clone.GetComponent<Light>();
                if (light != null) light.enabled = true;
                MeshRenderer renderer = clone.GetComponent<MeshRenderer>();
                if (renderer != null) renderer.enabled = true;
            }

            private static void AddLocal(Transform ship, string path, Vector3 delta)
            {
                GameObject go = Find(ship, path);
                if (go != null) go.transform.localPosition += delta;
            }

            private static void SetSprite(Transform ship, string path, string spriteAssetPath)
            {
                GameObject go = Find(ship, path);
                SpriteRenderer renderer = go != null ? go.GetComponent<SpriteRenderer>() : null;
                Sprite sprite = _twoStoryBundle.LoadAsset<Sprite>(spriteAssetPath);
                if (renderer != null && sprite != null) renderer.sprite = sprite;
            }

            private static void ScaleLightRange(Transform ship, string path, float multiplier)
            {
                GameObject go = Find(ship, path);
                Light light = go != null ? go.GetComponent<Light>() : null;
                if (light != null) light.range *= multiplier;
            }

            private static void DestroyNamedChild(Transform ship, string path)
            {
                GameObject go = Find(ship, path);
                if (go != null) UnityEngine.Object.Destroy(go);
            }

            private static void ApplyMaterial(Transform parent, string childName, Material[] matRef, int index)
            {
                if (matRef == null || index < 0 || index >= matRef.Length) return;
                ApplyMaterialSet(parent, childName, new[] { matRef[index] }, index);
            }

            private static void ApplyMaterialSet(Transform parent, string childName, Material[] mats, int tagIndex)
            {
                if (parent == null || mats == null) return;
                Transform t = parent.Find(childName);
                if (t == null) return;

                MeshRenderer rend = t.GetComponent<MeshRenderer>();
                if (rend == null) return;

                rend.sharedMaterials = mats;
                t.gameObject.tag = MaterialTagForIndex(tagIndex);
            }

            private static string MaterialTagForIndex(int index)
            {
                switch (index)
                {
                    case 4:
                    case 5:
                    case 8:
                        return "Wood";
                    case 6:
                    case 9:
                        return "Untagged";
                    case 7:
                        return "Catwalk";
                    default:
                        return "Aluminum";
                }
            }

            private static void AssignMesh(Transform parent, string childName, string meshAssetPath, bool assignFilter, bool assignCollider)
            {
                if (parent == null || string.IsNullOrWhiteSpace(meshAssetPath)) return;
                Transform t = parent.Find(childName);
                if (t == null) return;

                Mesh mesh = _twoStoryBundle.LoadAsset<Mesh>(meshAssetPath);
                if (mesh == null)
                {
                    TerminalUpgradesBootstrap.Log?.LogWarning($"[ShipLayout] TwoStory mesh missing: {meshAssetPath}");
                    return;
                }

                if (assignFilter)
                {
                    MeshFilter filter = t.GetComponent<MeshFilter>();
                    if (filter != null) filter.sharedMesh = mesh;
                }

                if (assignCollider)
                {
                    MeshCollider collider = t.GetComponent<MeshCollider>();
                    if (collider != null)
                    {
                        collider.sharedMesh = mesh;
                        collider.enabled = true;
                        collider.isTrigger = false;
                    }
                }
            }

            private static void ApplyMaterial(Transform parent, string childName, Material[] mats, int hullIndex, int floorIndex)
            {
                if (parent == null || mats == null) return;
                Transform t = parent.Find(childName);
                if (t == null) return;
                var rend = t.GetComponent<MeshRenderer>();
                if (rend == null) return;
                try
                {
                    rend.sharedMaterials = new Material[]
                    {
                        mats.Length > hullIndex ? mats[hullIndex] : null,
                        mats.Length > floorIndex ? mats[floorIndex] : null
                    };
                }
                catch (Exception ex)
                {
                    TerminalUpgradesBootstrap.Log?.LogDebug($"[ShipLayout] Material assign failed for {childName}: {ex.Message}");
                }
            }

            private static void AdjustBounds(Transform ship, bool widerActive)
            {
                BoxCollider bounds = FindCollider(ship, "ShipBoundsTrigger");
                BoxCollider inner = FindCollider(ship, "ShipInnerRoomBoundsTrigger");
                BoxCollider strict = FindCollider(ship, "ShipStrictInnerRoomBoundsTrigger");

                if (widerActive)
                {
                    ApplyLocal(bounds, new Vector3(1.5f, 9.2f, -6.2f), new Vector3(23.8f, 20.2f, 22.5f));
                    ApplyLocal(inner, new Vector3(1.4f, 6.8f, -6.7f), new Vector3(17.6f, 15.4f, 17f));
                    ApplyLocal(strict, new Vector3(1.3f, 6.6f, -6.7f), new Vector3(15.7f, 14f, 14f));
                }
                else
                {
                    ApplyLocal(bounds, new Vector3(1.5f, 9.2f, -5.2f), new Vector3(23.8f, 20.2f, 14.5f));
                    ApplyLocal(inner, new Vector3(1.4f, 6.8f, -5.7f), new Vector3(17.6f, 15.4f, 9f));
                    ApplyLocal(strict, new Vector3(1.3f, 6.6f, -5.7f), new Vector3(15.7f, 14f, 6f));
                }
            }

            private static void ApplyLocal(BoxCollider col, Vector3 pos, Vector3 scale)
            {
                if (col == null) return;
                col.transform.localPosition = pos;
                col.transform.localScale = scale;
            }

            private static void MoveTwoStoryObjects(Transform ship, bool widerActive, bool convertingFromRuntimeWider)
            {
                // Core object moves adapted from Setup.cs.
                // We focus on the most safety-critical and monitor-affecting moves.

                if (widerActive)
                {
                    if (convertingFromRuntimeWider)
                        NormalizePriorWiderStateForTwoStory(ship);

                    DestroyNamedChild(ship, "Nerf");
                    SetSprite(ship, "Square", "Assets/Melanie2StoryShip/Texture2D/ShipMapWider.asset");

                    MoveToPoint(ship, "ShipElectricLights/Area Light (4)", new Vector3(-600f, 720f, -77f));
                    MoveToPoint(ship, "ShipElectricLights/Area Light (5)", new Vector3(850f, 720f, -77f));
                    MoveToPoint(ship, "ShipElectricLights/Area Light (7)", new Vector3(-600f, 720f, -77f));
                    MoveToPoint(ship, "ShipElectricLights/Area Light (8)", new Vector3(850f, 720f, -77f));
                    MoveToPoint(ship, "ShipElectricLights/HangingLamp (3)", new Vector3(850f, 720f, 0f));
                    MoveToPoint(ship, "ShipElectricLights/HangingLamp (4)", new Vector3(-600f, 720f, 0f));

                    MoveToPoint(ship, "ShipModels2b/ChargeStation", new Vector3(-7.2f, 1.25f, -1.9f));
                    SetAngles(ship, "ShipModels2b/ChargeStation", new Vector3(-90f, 0f, 127f));

                    MoveToPoint(ship, "ScavengerModelSuitParts/OxyCharger", new Vector3(5f, -2.7f, 15.5f));
                    MoveToPoint(ship, "ScavengerModelSuitParts/Circle.002", new Vector3(5f, -2.7f, 15.8f));
                    MoveToPoint(ship, "ShipModels2b/AirFilterThing", new Vector3(5.5f, 2.6f, 1.7f));
                    MoveToPoint(ship, "ShipModels2b/Light (1)", new Vector3(4.77f, 3.25f, -10.85f));
                    MoveToPoint(ship, "ShipModels2b/Light (3)", new Vector3(5.2f, 3.1f, -2.7f));
                    MoveToPoint(ship, "Cube.005", new Vector3(0.6f, 3.25f, 2f));
                    MoveToPoint(ship, "Cube.006", new Vector3(0.3f, 3.25f, 2f));

                    MoveToPoint(ship, "GiantCylinderMagnet", new Vector3(1f, 2.5f, -15f));
                    MoveToPoint(ship, "LadderShort", new Vector3(9.4f, -2.6f, 4.4f));
                    MoveToPoint(ship, "LadderShort (1)", new Vector3(-9f, -2.6f, -16.2f));

                    MoveToPoint(ship, "MagnetLever", new Vector3(-7.5f, 1.5f, -14f));
                    SetAngles(ship, "MagnetLever", new Vector3(90f, 0f, 180f));

                    MoveToPoint(ship, "MeterBoxDevice.001", new Vector3(-4.3f, 1f, 1.4f));
                    MoveToPoint(ship, "Pipework2.002", new Vector3(-4.9f, 1.5f, -14.8f));

                    MoveToPoint(ship, "ReverbTriggers/ShipDoorClosed", new Vector3(8f, 5.5f, 0f));
                    Scale(ship, "ReverbTriggers/ShipDoorClosed", new Vector3(17f, 13f, 16f));
                    MoveToPoint(ship, "ReverbTriggers/ShipDoorOpened", new Vector3(8f, 5.5f, 0f));
                    Scale(ship, "ReverbTriggers/ShipDoorOpened", new Vector3(17f, 13f, 16f));

                    MoveToPoint(ship, "AnimatedShipDoor/HangarDoorButtonPanel", new Vector3(-3.42f, 2.2f, -4.25f));
                    SetAngles(ship, "AnimatedShipDoor/HangarDoorButtonPanel", new Vector3(90f, 0f, 0f));

                    AddLocal(ship, "OutsideShipRoom", Vector3.forward * 5f);
                    CloneLocal(ship, "OutsideShipRoom", "OutsideShipRoom0", new Vector3(0f, 5f, 2f));
                    AddLocal(ship, "SideMachineryLeft", Vector3.back * 5f + Vector3.left * 3f);
                    AddLocal(ship, "SideMachineryRight", Vector3.forward * 5f);
                    AddLocal(ship, "StickyNoteItem", Vector3.back * 5f);
                    AddLocal(ship, "ThrusterBackRight", Vector3.forward * 5f);
                    AddLocal(ship, "ThrusterBackLeft", Vector3.back * 5f);
                    AddLocal(ship, "ThrusterFrontRight", Vector3.forward * 5f);
                    AddLocal(ship, "ThrusterFrontLeft", Vector3.back * 5f);
                    AddLocal(ship, "VentEntrance", Vector3.back * 5f);
                }
                else
                {
                    SetSprite(ship, "Square", "Assets/Melanie2StoryShip/Texture2D/ShipMap.asset");
                    Disable(ship, "Cube.005");
                    Disable(ship, "Cube.006");

                    MoveToPoint(ship, "ShipElectricLights/Area Light (4)", new Vector3(-600f, 720f, -77f));
                    MoveToPoint(ship, "ShipElectricLights/Area Light (7)", new Vector3(-600f, 720f, -77f));

                    MoveToPoint(ship, "ShipModels2b/ChargeStation", new Vector3(4.194f, 1.25f, -3.788f));
                    RotateAroundY(ship, "ShipModels2b/ChargeStation", -61.5f);

                    MoveToPoint(ship, "ShipModels2b/Light (3)", new Vector3(0.2f, 3.1f, -2.7f));

                    MoveToPoint(ship, "GiantCylinderMagnet", new Vector3(1f, 2.5f, -10f));
                    MoveToPoint(ship, "LadderShort", new Vector3(9.4f, -2.6f, 1.4f));
                    MoveToPoint(ship, "LadderShort (1)", new Vector3(-9f, -2.6f, -11.2f));

                    MoveToPoint(ship, "MeterBoxDevice.001", new Vector3(-4.3f, 1f, -1.6f));
                    MoveToPoint(ship, "Pipework2.002", new Vector3(-4.9f, 1.5f, -9.8f));

                    MoveToPoint(ship, "ReverbTriggers/ShipDoorClosed", new Vector3(8f, 5.5f, 1f));
                    Scale(ship, "ReverbTriggers/ShipDoorClosed", new Vector3(17f, 13f, 7f));
                    MoveToPoint(ship, "ReverbTriggers/ShipDoorOpened", new Vector3(8f, 5.5f, 1f));
                    Scale(ship, "ReverbTriggers/ShipDoorOpened", new Vector3(17f, 13f, 7f));
                }

                // Common moves regardless of wider
                MoveToPoint(ship, "ShipModels2b/MonitorWall/SingleScreen", new Vector3(-11.95f, -1.3f, -0.3f));
                SetAngles(ship, "ShipModels2b/MonitorWall/SingleScreen", new Vector3(-90f, 64.3f, 180f));

                // Disable catwalk pieces replaced by 2Story
                Disable(ship, "CatwalkShip");
                Disable(ship, "CatwalkRailLining");
                Disable(ship, "CatwalkRailLiningB");
                Disable(ship, "CatwalkUnderneathSupports");
                Disable(ship, "ShipRails");
                Disable(ship, "ShipRailPosts");
                Disable(ship, "Railing");
                Disable(ship, "wall_left");
                Disable(ship, "WallInsulator");
                Disable(ship, "WallInsulator2");

                MoveToPoint(ship, "Cube.007", new Vector3(12.75f, 4f, -8f));
                MoveToPoint(ship, "Cube.008", new Vector3(12.75f, 4f, -7.75f));
                MoveToPoint(ship, "ShipModels2b/Cube.005 (1)", new Vector3(-5f, 2.8f, -12f));
                MoveToPoint(ship, "ShipModels2b/Cube.005 (2)", new Vector3(-5f, 2.8f, -5f));
                MoveToPoint(ship, "ShipModels2b/Light", new Vector3(-5.9f, 3f, -3.05f));
                SetAngles(ship, "ShipModels2b/Light", new Vector3(-90f, 0f, 129f));
                MoveToPoint(ship, "ShipModels2b/Light (2)", new Vector3(-4.9f, 3f, -11.4f));
            }

            private static void NormalizePriorWiderStateForTwoStory(Transform ship)
            {
                // Wider-only mode reparents a few exterior detail objects and
                // shifts OutsideShipRoom. The normal upstream combined setup does
                // not run those WiderShip mutations before 2Story's wider branch,
                // so undo the non-idempotent pieces before applying combo moves.
                ReparentNamedToShip(ship, "Pipework2.002");
                ReparentNamedToShip(ship, "MeterBoxDevice.001");
                AddLocal(ship, "OutsideShipRoom", Vector3.back * 5f);

                TerminalUpgradesBootstrap.Log?.LogInfo("[ShipLayout] Normalized prior Wider runtime state for 2Story-compatible combo.");
            }

            private static void ReparentNamedToShip(Transform ship, string objectName)
            {
                if (ship == null || string.IsNullOrWhiteSpace(objectName)) return;

                GameObject go = ShipLayoutManager.FindSceneObjectByName(objectName);
                if (go == null || go.transform.parent == ship) return;
                go.transform.SetParent(ship, worldPositionStays: true);
            }

            private static void AdjustTwoStoryNavmesh(Transform ship, bool widerActive)
            {
                // Deactivate old navmesh modifiers on PlayerShipNavmesh
                GameObject playerNav = GameObject.Find("PlayerShipNavmesh");
                if (playerNav == null) return;

                foreach (Transform child in playerNav.transform)
                {
                    var mod = child.GetComponent<NavMeshModifier>();
                    if (mod != null && child.name != "Cube (6)")
                    {
                        child.gameObject.SetActive(false);
                    }
                    else if (child.name == "ShipLadder3")
                    {
                        var link = child.GetComponent<OffMeshLink>();
                        if (link != null) link.activated = false;
                    }
                }

                // Outside navmesh adjustments (OffMeshLinks)
                GameObject offMeshRoot = GameObject.Find("NavMeshColliders/OffMeshLinks");
                if (offMeshRoot != null)
                {
                    Vector3 ladderStart = widerActive ? new Vector3(0f, -1f, 4.8f) : new Vector3(0f, -1f, 1.8f);
                    Vector3 ladderEndRay = widerActive ? new Vector3(0f, -1f, 6.5f) : new Vector3(0f, 0f, 3.5f);

                    foreach (Transform child in offMeshRoot.transform)
                    {
                        var link = child.GetComponent<OffMeshLink>();
                        if (link == null) continue;

                        if (child.name == "ShipLadder")
                        {
                            Vector3 endPt = link.endTransform != null ? link.endTransform.position : Vector3.zero;
                            RaycastHit hit;
                            if (Physics.Raycast(ladderEndRay, Vector3.down, out hit, 10f))
                                endPt = hit.point;
                            if (link.endTransform != null) link.endTransform.localPosition = endPt;
                            if (link.startTransform != null) link.startTransform.localPosition = ladderStart;
                            link.costOverride = 0f;
                            link.UpdatePositions();
                        }
                    }
                }
            }
        }

        // ─────────────────────────────────────────────────────────────────
        // Helpers
        // ─────────────────────────────────────────────────────────────────

        private static GameObject LoadPrefab(AssetBundle bundle, string name)
        {
            if (bundle == null) return null;
            try
            {
                GameObject direct = bundle.LoadAsset<GameObject>(name);
                if (direct != null) return direct;

                if (!name.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (string assetName in bundle.GetAllAssetNames())
                    {
                        if (assetName.EndsWith("/" + name, StringComparison.OrdinalIgnoreCase) ||
                            assetName.EndsWith("\\" + name, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(Path.GetFileName(assetName), name, StringComparison.OrdinalIgnoreCase))
                        {
                            direct = bundle.LoadAsset<GameObject>(assetName);
                            if (direct != null) return direct;
                        }
                    }
                }

                return null;
            }
            catch (Exception ex)
            {
                TerminalUpgradesBootstrap.Log?.LogWarning($"[ShipLayout] Failed to load prefab '{name}': {ex.Message}");
                return null;
            }
        }

        private static void DestroyOldIfExists(string name)
        {
            GameObject old = FindSceneObjectByName(name);
            if (old != null)
            {
                TerminalUpgradesBootstrap.Log?.LogInfo($"[ShipLayout] Destroying old layout object: {name}");
                old.SetActive(false);
                UnityEngine.Object.Destroy(old);
            }
        }

        private static GameObject FindSceneObjectByName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;

            _refitLookups++;

            // Only a placement pass caches. A pass reads the scene without creating or
            // destroying anything, so a name resolved once stays resolved for its duration;
            // the apply path does mutate the scene, so it always resolves live (#716 D3).
            if (_refitPassActive && PassResolvedObjects.TryGetValue(name, out GameObject cached))
            {
                _refitPassCacheHits++;
                return cached != null ? cached : null;
            }

            GameObject resolved = GameObject.Find(name);
            if (resolved == null && GetSceneIndex().TryGetValue(name, out GameObject indexed) && indexed != null)
                resolved = indexed;

            if (_refitPassActive)
                PassResolvedObjects[name] = resolved;
            return resolved;
        }

        private static void CacheCatwalkMaterial(GameObject catwalk)
        {
            if (catwalk == null || CachedCatwalkMaterial != null) return;

            MeshRenderer renderer = catwalk.GetComponent<MeshRenderer>();
            if (renderer == null || renderer.sharedMaterials == null || renderer.sharedMaterials.Length == 0) return;

            Material material = renderer.sharedMaterials[0];
            if (material == null) return;

            CachedCatwalkMaterial = material;
            TerminalUpgradesBootstrap.Log?.LogInfo($"[ShipLayout] Cached vanilla catwalk material '{material.name}' for 2Story combo refits.");
        }

        private static GameObject Find(Transform ship, string path)
        {
            if (ship == null) return null;

            // Try direct descendant path first (Transform.Find supports nested paths with slashes)
            Transform t = ship.Find(path);
            if (t != null)
            {
                TerminalUpgradesBootstrap.Log?.LogDebug($"[ShipLayout] Find(ship, '{path}') found under ship directly.");
                return t.gameObject;
            }

            // Try common nested prefixes that upstream mod uses
            string[] prefixes = new[]
            {
                "ShipModels2b/",
                "AnimatedShipDoor/",
                "ShipElectricLights/",
                "ShipModels2b/MonitorWall/",
                "ReverbTriggers/",
                "ReverbTriggers/LeavingShipTriggers/HorizontalTriggers/"
            };
            foreach (var prefix in prefixes)
            {
                t = ship.Find(prefix + path);
                if (t != null)
                {
                    TerminalUpgradesBootstrap.Log?.LogDebug($"[ShipLayout] Find(ship, '{path}') found under {prefix}{path}.");
                    return t.gameObject;
                }
            }

            // Try global find with HangarShip prefix
            GameObject go = GameObject.Find($"Environment/HangarShip/{path}");
            if (go != null)
            {
                TerminalUpgradesBootstrap.Log?.LogDebug($"[ShipLayout] Find(ship, '{path}') found via global 'Environment/HangarShip/{path}'.");
                return go;
            }

            // Last resort: global scene search
            go = GameObject.Find(path);
            if (go != null)
            {
                TerminalUpgradesBootstrap.Log?.LogDebug($"[ShipLayout] Find(ship, '{path}') found via global '{path}' (last resort).");
                return go;
            }

            TerminalUpgradesBootstrap.Log?.LogWarning($"[ShipLayout] Find(ship, '{path}') FAILED — object not found.");
            return null;
        }

        private static void SafeDisable(GameObject go)
        {
            if (go != null) go.SetActive(false);
        }

        private static void Disable(Transform ship, string path)
        {
            GameObject go = Find(ship, path);
            if (go != null) go.SetActive(false);
        }

        private static void MoveToPoint(Transform ship, string path, Vector3 localPos)
        {
            GameObject go = Find(ship, path);
            if (go != null) go.transform.localPosition = localPos;
        }

        private static void Scale(Transform ship, string path, Vector3 localScale)
        {
            GameObject go = Find(ship, path);
            if (go != null) go.transform.localScale = localScale;
        }

        private static void SetAngles(Transform ship, string path, Vector3 angles)
        {
            GameObject go = Find(ship, path);
            if (go != null) go.transform.localEulerAngles = angles;
        }

        private static void RotateAroundY(Transform ship, string path, float angle)
        {
            GameObject go = Find(ship, path);
            if (go != null) go.transform.RotateAround(go.transform.position, Vector3.up, angle);
        }

        private static void Reparent(Transform ship, string childName, string newParentName)
        {
            GameObject child = Find(ship, childName);
            GameObject parent = Find(ship, newParentName);
            if (child != null && parent != null)
            {
                child.transform.SetParent(parent.transform, worldPositionStays: true);
            }
        }

        internal static BoxCollider FindCollider(Transform ship, string path)
        {
            GameObject go = Find(ship, path);
            if (go == null) return null;
            return go.GetComponent<BoxCollider>();
        }

        private static Vector3 FindSafeSpawnPoint(StartOfRound sor)
        {
            if (sor?.elevatorTransform == null) return Vector3.zero;

            // Try to find a named spawn point inside the ship
            Transform spawn = sor.elevatorTransform.Find("SpawnDen")
                ?? sor.elevatorTransform.Find("PlayerSpawn")
                ?? sor.elevatorTransform.Find("Spawn");

            if (spawn != null)
                return spawn.position + Vector3.up * 0.5f;

            // Fallback: main room center, slightly above floor
            return sor.elevatorTransform.position
                + sor.elevatorTransform.TransformDirection(new Vector3(0f, 2f, -5f));
        }

        // ─────────────────────────────────────────────────────────────────
        // Layout Fixer — runs AFTER all layout pieces are instantiated
        // to correct wall-mounted objects, lighting, materials, and collision.
        // ─────────────────────────────────────────────────────────────────
        private static class LayoutFixer
        {
            private const string HangarShipPath = "Environment/HangarShip/";

            internal static void FixWallMountedObjects(Transform ship, bool widerActive, bool twoStoryActive)
            {
                if (!widerActive && !twoStoryActive) return;

                TerminalUpgradesBootstrap.Log?.LogDebug("[ShipLayoutFix] Running wall-mounted object placement fix.");

                // Objects that may be floating because the new wall geometry differs
                // from the vanilla ShipInside that was disabled.
                if (widerActive)
                {
                    PlaceLocal(ship, "ClipboardManual", new Vector3(5.15f, 1.75f, -9.39f));
                    PlaceLocal(ship, "LightSwitchContainer", new Vector3(1.5f, 2f, -4.25f));
                    NeutralizeMirroredScale(ship, "LightSwitchContainer");
                    PlaceLocal(ship, "StickyNoteItem", twoStoryActive ? null : new Vector3(0.65f, 1.75f, -9.34f));
                    PlaceShipSpeaker(ship, new Vector3(0f, 3.18f, -9.18f));
                }
                else if (twoStoryActive)
                {
                    OffsetLocal(ship, "StickyNoteItem", Vector3.back * 5f);
                }

                if (widerActive)
                    ApplyCustomPosterLayout(ship, twoStoryActive);

                // Speakers — find all speaker objects and fix them
                string[] speakerPaths = new[]
                {
                    "Speaker",
                    "Speaker (1)",
                    "Speaker (2)",
                    "Speaker (3)",
                    "Speaker (4)",
                };
                foreach (string speakerName in speakerPaths)
                {
                }

                // Custom posters/paintings — ensure they're flush with back wall
                Transform customPosters = ship.Find("CustomPosters");
                if (customPosters != null)
                {
                    foreach (Transform poster in customPosters)
                    {
                        if (poster == null) continue;
                        TerminalUpgradesBootstrap.Log?.LogDebug($"[ShipLayoutFix] CustomPoster '{poster.name}' left at local={poster.localPosition}, rot={poster.localEulerAngles}");
                    }
                }
            }

            private sealed class LayoutPlacementMarker : MonoBehaviour { }

            private static void PlaceLocal(Transform ship, string objName, Vector3? localPosition)
            {
                if (!localPosition.HasValue) return;
                GameObject go = FindShipObject(ship, objName);
                if (go == null || !go.activeInHierarchy) return;

                go.transform.localPosition = localPosition.Value;
                CountMovedObject();
                TerminalUpgradesBootstrap.Log?.LogDebug($"[ShipLayoutFix] Placed '{objName}' at local={go.transform.localPosition:F3}");
            }

            /// <summary>
            /// Unity logs "BoxCollider does not support negative scale or negative scale inherited
            /// from its parent" every time such a collider is touched, and the wider-ship light
            /// switch housing arrives mirrored, producing dozens of those lines per session.
            ///
            /// A sign flip on an EVEN number of axes is a pure rotation — flipping two axes equals
            /// a 180° turn about the third — so it can be rewritten as positive scale plus rotation
            /// with the rendered result bit-for-bit unchanged. A flip on an ODD number of axes is a
            /// true reflection (it reverses handedness) and has no rotational equivalent; that case
            /// is load-bearing for how the housing faces, so it is reported once and left alone
            /// rather than silently mirrored back.
            /// </summary>
            private static void NeutralizeMirroredScale(Transform ship, string objName)
            {
                GameObject go = FindShipObject(ship, objName);
                if (go == null) return;

                Transform t = go.transform;
                Vector3 scale = t.localScale;
                int negativeAxes = (scale.x < 0f ? 1 : 0) + (scale.y < 0f ? 1 : 0) + (scale.z < 0f ? 1 : 0);
                if (negativeAxes == 0)
                    return;

                if (negativeAxes % 2 != 0)
                {
                    TerminalUpgradesBootstrap.Log?.LogWarning(
                        $"[ShipLayoutFix] '{objName}' has an odd mirrored scale {scale:F3}; that is a reflection, " +
                        "not a rotation, so it is left as authored (Unity collider warnings will persist).");
                    return;
                }

                // Two negative axes: rotate 180° about the remaining (positive) axis.
                Vector3 axis = scale.x > 0f ? Vector3.right : (scale.y > 0f ? Vector3.up : Vector3.forward);
                t.localRotation = t.localRotation * Quaternion.AngleAxis(180f, axis);
                t.localScale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
                TerminalUpgradesBootstrap.Log?.LogInfo(
                    $"[ShipLayoutFix] '{objName}': rewrote mirrored scale {scale:F3} as positive scale " +
                    $"{t.localScale:F3} plus a 180° turn about {axis:F0}.");
            }

            private static void OffsetLocal(Transform ship, string objName, Vector3 delta)
            {
                GameObject go = FindShipObject(ship, objName);
                if (go == null || !go.activeInHierarchy) return;

                if (go.GetComponent<LayoutPlacementMarker>() != null) return;
                go.transform.localPosition += delta;
                go.AddComponent<LayoutPlacementMarker>();
                CountMovedObject();
                TerminalUpgradesBootstrap.Log?.LogDebug($"[ShipLayoutFix] Offset '{objName}' by {delta:F3}; local={go.transform.localPosition:F3}");
            }

            private static void MoveAllNamedLike(Transform ship, string nameFragment, Vector3 localPosition, bool keepOriginalX)
            {
                if (ship == null) return;
                Transform[] all = ship.GetComponentsInChildren<Transform>(includeInactive: true);
                for (int i = 0; i < all.Length; i++)
                {
                    Transform t = all[i];
                    if (t == null || t == ship) continue;
                    if (t.name.IndexOf(nameFragment, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (!t.gameObject.activeInHierarchy) continue;

                    Vector3 pos = localPosition;
                    if (keepOriginalX) pos.x = t.localPosition.x;
                    t.localPosition = pos;
                    CountMovedObject();
                    TerminalUpgradesBootstrap.Log?.LogDebug($"[ShipLayoutFix] Placed speaker-like object '{t.name}' at local={t.localPosition:F3}");
                }
            }

            private static void PlaceShipSpeaker(Transform ship, Vector3 shipLocalPosition)
            {
                if (ship == null) return;

                MoveAllNamedLike(ship, "Speaker", shipLocalPosition, keepOriginalX: true);

                AudioSource source = StartOfRound.Instance != null ? StartOfRound.Instance.speakerAudioSource : null;
                if (source != null)
                    PlaceTransformInShipLocal(ship, source.transform, shipLocalPosition, preserveLocalX: true, "StartOfRound.speakerAudioSource");

                // #716 D3: the ship's own children already cover every speaker that can be
                // placed ship-locally, and this ran five times per refit on the whole heap.
                Transform[] all = ship.GetComponentsInChildren<Transform>(includeInactive: true);
                for (int i = 0; i < all.Length; i++)
                {
                    Transform t = all[i];
                    if (t == null || t == ship) continue;
                    if (t.name.IndexOf("speaker", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (!t.gameObject.scene.IsValid() || !t.gameObject.activeInHierarchy) continue;
                    if (!IsDescendantOf(t, ship)) continue;
                    if (t.GetComponent<AudioSource>() == null && t.GetComponentInChildren<MeshRenderer>(true) == null) continue;

                    PlaceTransformInShipLocal(ship, t, shipLocalPosition, preserveLocalX: true, $"speaker-like '{t.name}'");
                }
            }

            private static void PlaceTransformInShipLocal(Transform ship, Transform target, Vector3 shipLocalPosition, bool preserveLocalX, string label)
            {
                if (ship == null || target == null) return;

                Vector3 local = ship.InverseTransformPoint(target.position);
                Vector3 next = shipLocalPosition;
                if (preserveLocalX)
                    next.x = local.x;

                target.position = ship.TransformPoint(next);
                TerminalUpgradesBootstrap.Log?.LogDebug($"[ShipLayoutFix] Placed {label} at shipLocal={next:F3}, world={target.position:F3}");
            }

            private static bool IsDescendantOf(Transform child, Transform parent)
            {
                Transform t = child;
                while (t != null)
                {
                    if (t == parent) return true;
                    t = t.parent;
                }

                return false;
            }

            private struct PosterPlacement
            {
                internal string Name;
                internal Vector3 LocalPosition;
                internal Vector3 LocalEulerAngles;
                internal Vector3 Scale;

                internal PosterPlacement(string name, Vector3 localPosition, Vector3 localEulerAngles, Vector3 scale)
                {
                    Name = name;
                    LocalPosition = localPosition;
                    LocalEulerAngles = localEulerAngles;
                    Scale = scale;
                }
            }

            private static void ApplyCustomPosterLayout(Transform ship, bool twoStoryActive)
            {
                Transform customPosters = ship.Find("CustomPosters");
                if (customPosters == null) return;

                int moved = 0;
                ApplyPoster(ship, customPosters, new PosterPlacement(
                    "Poster1",
                    twoStoryActive ? new Vector3(5.4012f, 2.9407f, -18.9355f) : new Vector3(4.6877f, 2.9407f, -19.62f),
                    twoStoryActive ? new Vector3(0f, 231.1166f, 0f) : new Vector3(0f, 118.2274f, 0f),
                    new Vector3(0.6391f, 0.4882f, 2f)), ref moved);
                ApplyPoster(ship, customPosters, new PosterPlacement(
                    "Poster2",
                    twoStoryActive ? new Vector3(5.9419f, 2.4776f, -6.5299f) : new Vector3(6.4202f, 2.4776f, -10.8218f),
                    twoStoryActive ? new Vector3(0f, 270f, 0f) : Vector3.zero,
                    new Vector3(0.7296f, 0.4896f, 1f)), ref moved);
                ApplyPoster(ship, customPosters, new PosterPlacement(
                    "Poster3",
                    twoStoryActive ? new Vector3(10.1364f, 2.8591f, -22.4808f) : new Vector3(9.9186f, 2.8591f, -17.4716f),
                    new Vector3(0f, 180f, 356.3345f),
                    new Vector3(0.7487f, 1.0539f, 1f)), ref moved);
                ApplyPoster(ship, customPosters, new PosterPlacement(
                    "Poster4",
                    twoStoryActive ? new Vector3(5.9419f, 2.5963f, -8.2335f) : new Vector3(5.5699f, 2.5963f, -10.3268f),
                    twoStoryActive ? new Vector3(0f, 270f, 2.68f) : new Vector3(0f, 62.0324f, 2.6799f),
                    new Vector3(0.7289f, 0.9989f, 1f)), ref moved);

                Transform poster5 = FindDirectChild(customPosters, "Poster5");
                bool poster5Vanilla = poster5 != null && poster5.localScale.x < 0.51f;
                ApplyPoster(ship, customPosters, GetPoster5Placement(twoStoryActive, poster5Vanilla), ref moved);

                Transform tips = FindDirectChild(customPosters, "CustomTips");
                bool tipsVanilla = tips != null && tips.localScale.x > 5f;
                ApplyPoster(ship, customPosters, GetTipsPlacement(twoStoryActive, tipsVanilla), ref moved);

                TerminalUpgradesBootstrap.Log?.LogDebug($"[ShipLayoutFix] CustomPosters wide layout applied to {moved} poster(s).");
            }

            private static PosterPlacement GetPoster5Placement(bool twoStoryActive, bool vanillaModel)
            {
                if (twoStoryActive)
                {
                    return vanillaModel
                        ? new PosterPlacement("Poster5", new Vector3(5.8554f, 2.5882f, -19.9712f), new Vector3(359.4623f, 68.8888f, 180f), new Vector3(0.465f, 0.71f, 1f))
                        : new PosterPlacement("Poster5", new Vector3(5.8425f, 2.5882f, -19.9712f), new Vector3(0f, 270f, 359.8f), new Vector3(0.5516f, 0.769f, 1f));
                }

                return vanillaModel
                    ? new PosterPlacement("Poster5", new Vector3(5.3602f, 2.5882f, -18.3492f), new Vector3(357.7245f, 277.6282f, 180f), new Vector3(0.465f, 0.71f, 1f))
                    : new PosterPlacement("Poster5", new Vector3(5.3602f, 2.5882f, -18.3793f), new Vector3(0f, 118.0114f, 359.8f), new Vector3(0.5516f, 0.769f, 1f));
            }

            private static PosterPlacement GetTipsPlacement(bool twoStoryActive, bool vanillaModel)
            {
                if (twoStoryActive)
                {
                    return vanillaModel
                        ? new PosterPlacement("CustomTips", new Vector3(8.147f, 2.399426f, -21.929f), new Vector3(-270.38f, -321.026f, 219.239f), new Vector3(46.75954f, 100f, 70.89838f))
                        : new PosterPlacement("CustomTips", new Vector3(2.9911f, 2.8174f, -11.7254f), new Vector3(0f, 0f, 358.6752f), new Vector3(0.8596f, 1.2194f, 1f));
                }

                return vanillaModel
                    ? new PosterPlacement("CustomTips", new Vector3(7.7417f, 2.4171f, -16.9514f), new Vector3(90f, 180f, 0f), new Vector3(46.75954f, 100f, 70.89838f))
                    : new PosterPlacement("CustomTips", new Vector3(3.0947f, 2.8174f, -6.7252f), new Vector3(0f, 0f, 358.6752f), new Vector3(0.8596f, 1.2194f, 1f));
            }

            private static void ApplyPoster(Transform ship, Transform parent, PosterPlacement placement, ref int moved)
            {
                if (ship == null) return;

                Transform poster = FindDirectChild(parent, placement.Name);
                if (poster == null || !poster.gameObject.activeInHierarchy) return;

                Vector3 worldPosition = ship.TransformPoint(placement.LocalPosition);
                Quaternion worldRotation = ship.rotation * Quaternion.Euler(placement.LocalEulerAngles);
                poster.position = worldPosition;
                poster.rotation = worldRotation;
                poster.localScale = placement.Scale;
                moved++;
                TerminalUpgradesBootstrap.Log?.LogDebug($"[ShipLayoutFix] CustomPoster '{placement.Name}' placed at shipLocal={placement.LocalPosition:F3}, world={worldPosition:F3}, localRot={placement.LocalEulerAngles:F1}, worldRot={poster.eulerAngles:F1}, scale={placement.Scale:F3}");
            }

            private static Transform FindDirectChild(Transform parent, string childName)
            {
                if (parent == null) return null;

                Transform exact = parent.Find(childName);
                if (exact != null) return exact;

                for (int i = 0; i < parent.childCount; i++)
                {
                    Transform child = parent.GetChild(i);
                    if (child != null && child.name.StartsWith(childName, StringComparison.OrdinalIgnoreCase))
                        return child;
                }

                return null;
            }

            private static GameObject FindShipObject(Transform ship, string objName)
            {
                if (ship != null)
                {
                    Transform direct = ship.Find(objName);
                    if (direct != null) return direct.gameObject;
                }

                GameObject go = GameObject.Find(HangarShipPath + objName);
                if (go != null) return go;
                return GameObject.Find(objName);
            }

            private static void FixObjectAgainstNearestWall(Transform ship, string objName, Vector3 mountDirection)
            {
                GameObject go = GameObject.Find(HangarShipPath + objName);
                if (go == null)
                {
                    // Try without HangarShip prefix for objects parented elsewhere
                    go = GameObject.Find(objName);
                    if (go == null) return;
                }

                if (!go.activeInHierarchy)
                {
                    TerminalUpgradesBootstrap.Log?.LogDebug($"[ShipLayoutFix] '{objName}' is inactive; skipping wall placement.");
                    return;
                }

                Vector3 worldPos = go.transform.position;
                string parentPath = go.transform.parent != null ? GetTransformPath(go.transform.parent) : "(root)";

                TerminalUpgradesBootstrap.Log?.LogDebug($"[ShipLayoutFix] Fixing '{objName}': worldPos={worldPos:F3}, localPos={go.transform.localPosition:F3}, parent={parentPath}");

                // Try primary direction first, then all cardinal directions
                Vector3[] directions = new[]
                {
                    mountDirection,
                    -mountDirection,
                    Vector3.forward,
                    Vector3.back,
                    Vector3.left,
                    Vector3.right,
                    Vector3.up,
                    Vector3.down,
                };

                float bestDist = float.MaxValue;
                RaycastHit bestHit = default;
                bool found = false;

                for (int i = 0; i < directions.Length; i++)
                {
                    RaycastHit hit;
                    if (Physics.Raycast(worldPos, directions[i], out hit, 5f))
                    {
                        if (hit.distance < bestDist)
                        {
                            bestDist = hit.distance;
                            bestHit = hit;
                            found = true;
                        }
                    }
                }

                if (found && bestDist < 5f)
                {
                    // Move flush with the wall surface
                    Vector3 newPos = bestHit.point + bestHit.normal * 0.05f;
                    go.transform.position = newPos;
                    TerminalUpgradesBootstrap.Log?.LogDebug($"[ShipLayoutFix]   -> moved flush to wall: newWorldPos={newPos:F3}, newLocalPos={go.transform.localPosition:F3}, dist={bestDist:F3}, wallObj='{bestHit.collider?.name}'");
                }
                else
                {
                    TerminalUpgradesBootstrap.Log?.LogWarning($"[ShipLayoutFix]   -> no wall found within 5m; keeping original position.");
                }
            }

            internal static void FixCombinedLayoutLighting(Transform ship)
            {
                TerminalUpgradesBootstrap.Log?.LogInfo("[ShipLayoutFix] Fixing combined Wider+2Story lighting.");

                Transform lightsRoot = GameObject.Find("Environment/HangarShip/ShipElectricLights")?.transform;
                if (lightsRoot == null) return;

                int disabledCount = 0;
                int cappedCount = 0;

                // Step 1: Disable wider-ship side lamps (_left / _right copies) since
                // the 2Story prefab provides its own lighting and these would double
                // the illumination, causing overexposure.
                for (int i = lightsRoot.childCount - 1; i >= 0; i--)
                {
                    Transform child = lightsRoot.GetChild(i);
                    string name = child.name;
                    if (name.EndsWith("_left") || name.EndsWith("_right"))
                    {
                        Light light = child.GetComponent<Light>();
                        if (light != null)
                        {
                            light.enabled = false;
                            disabledCount++;
                        }
                        // Also disable the MeshRenderer so the bulb doesn't glow
                        MeshRenderer mr = child.GetComponent<MeshRenderer>();
                        if (mr != null) mr.enabled = false;
                    }
                }

                // Step 2: Find all Light components and fix excessive values
                Light[] allLights = lightsRoot.GetComponentsInChildren<Light>(includeInactive: true);

                for (int i = 0; i < allLights.Length; i++)
                {
                    Light light = allLights[i];
                    if (light == null) continue;

                    Vector3 pos = light.transform.position;

                    // If the light was moved to an extreme "hide" position (y > 500), disable it
                    if (pos.y > 500f)
                    {
                        if (light.enabled)
                        {
                            light.enabled = false;
                            disabledCount++;
                        }
                        continue;
                    }

                    // Cap intensity — vanilla ship lights are typically ≤ 5
                    if (light.intensity > 8f)
                    {
                        light.intensity = Mathf.Min(light.intensity, 5f);
                        cappedCount++;
                    }

                    // Cap range — 4x multiplier from upstream is too aggressive in combination
                    if (light.range > 40f)
                    {
                        light.range = Mathf.Min(light.range, 25f);
                        cappedCount++;
                    }

                    // Reset corrupted color values
                    if (light.color.r > 2f || light.color.g > 2f || light.color.b > 2f ||
                        light.color.r < 0f || light.color.g < 0f || light.color.b < 0f)
                    {
                        light.color = Color.white;
                        cappedCount++;
                    }

                    light.useColorTemperature = false;
                }

                // Step 3: Handle 2Story-specific cloned lights (named "2Story..." or "3Story...")
                foreach (Transform child in lightsRoot)
                {
                    if (child.name.StartsWith("2Story") || child.name.StartsWith("3Story"))
                    {
                        Light light = child.GetComponent<Light>();
                        if (light != null && light.enabled)
                        {
                            light.useColorTemperature = false;
                        }
                    }
                }

                TerminalUpgradesBootstrap.Log?.LogInfo($"[ShipLayoutFix] Combined lighting fix: disabled {disabledCount} excess lights, capped {cappedCount} excessive values.");
            }

            internal static void FixCombinedLayoutMaterials(Transform ship)
            {
                TerminalUpgradesBootstrap.Log?.LogInfo("[ShipLayoutFix] Fixing combined layout materials (pink railing fix).");

                // Find the MelanieShip prefab
                GameObject melShip = ship.Find("MelanieShip_LGU")?.gameObject;
                if (melShip == null)
                {
                    TerminalUpgradesBootstrap.Log?.LogWarning("[ShipLayoutFix] MelanieShip_LGU not found; material fix skipped.");
                    return;
                }

                Material fallbackMat = FindFallbackMaterial(ship);
                if (fallbackMat == null)
                {
                    TerminalUpgradesBootstrap.Log?.LogWarning("[ShipLayoutFix] No fallback material found; skipping pink material fix.");
                    return;
                }

                int fixedCount = 0;

                // Check all MeshRenderers in the MelanieShip for null materials
                MeshRenderer[] renderers = melShip.GetComponentsInChildren<MeshRenderer>(includeInactive: true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    MeshRenderer rend = renderers[i];
                    if (rend == null) continue;

                    Material[] mats = rend.sharedMaterials;
                    if (mats == null || mats.Length == 0) continue;

                    bool needsFix = false;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        if (mats[m] == null)
                        {
                            needsFix = true;
                            break;
                        }
                        // Check for pink/missing shader (pink in Unity means shader is missing)
                        if (mats[m].shader == null || mats[m].shader.name == "Hidden/InternalErrorShader")
                        {
                            needsFix = true;
                            break;
                        }
                    }

                    if (needsFix)
                    {
                        // Replace all null/error materials with fallback
                        Material[] fixedMats = new Material[mats.Length];
                        for (int m = 0; m < mats.Length; m++)
                        {
                            fixedMats[m] = (mats[m] != null && mats[m].shader != null && mats[m].shader.name != "Hidden/InternalErrorShader")
                                ? mats[m]
                                : fallbackMat;
                        }
                        rend.sharedMaterials = fixedMats;
                        fixedCount++;
                        TerminalUpgradesBootstrap.Log?.LogInfo($"[ShipLayoutFix] Fixed null/error materials on '{rend.name}' in '{rend.transform.parent?.name}'");
                    }
                }

                // Also check the Catwalk1 if it exists
                GameObject catwalk = ship.Find("Catwalk1")?.gameObject;
                if (catwalk != null)
                {
                    MeshRenderer[] catRenderers = catwalk.GetComponentsInChildren<MeshRenderer>(includeInactive: true);
                    for (int i = 0; i < catRenderers.Length; i++)
                    {
                        MeshRenderer rend = catRenderers[i];
                        if (rend == null) continue;
                        Material[] mats = rend.sharedMaterials;
                        if (mats == null || mats.Length == 0 || mats[0] == null)
                        {
                            rend.sharedMaterials = new Material[] { fallbackMat };
                            fixedCount++;
                            TerminalUpgradesBootstrap.Log?.LogInfo($"[ShipLayoutFix] Fixed null material on catwalk renderer '{rend.name}'");
                        }
                    }
                }

                TerminalUpgradesBootstrap.Log?.LogInfo($"[ShipLayoutFix] Material fix: replaced materials on {fixedCount} renderers.");
            }

            private static Material FindFallbackMaterial(Transform ship)
            {
                // Try vanilla ShipInside (still present in hierarchy, just disabled)
                GameObject shipInside = GameObject.Find("Environment/HangarShip/ShipInside");
                if (shipInside != null)
                {
                    MeshRenderer rend = shipInside.GetComponent<MeshRenderer>();
                    if (rend != null && rend.sharedMaterials != null && rend.sharedMaterials.Length > 0 && rend.sharedMaterials[0] != null)
                        return rend.sharedMaterials[0];
                }

                // Try CatwalkShip (it's set inactive but not destroyed)
                GameObject catwalk = GameObject.Find("Environment/HangarShip/CatwalkShip");
                if (catwalk == null) catwalk = ship.Find("CatwalkShip")?.gameObject;
                if (catwalk != null)
                {
                    MeshRenderer rend = catwalk.GetComponent<MeshRenderer>();
                    if (rend != null && rend.sharedMaterials != null && rend.sharedMaterials.Length > 0 && rend.sharedMaterials[0] != null)
                        return rend.sharedMaterials[0];
                }

                // Try ShipBoth_LGU (wider ship prefab)
                GameObject shipBoth = ship.Find("ShipBoth_LGU")?.gameObject;
                if (shipBoth != null)
                {
                    MeshRenderer[] renderers = shipBoth.GetComponentsInChildren<MeshRenderer>();
                    foreach (MeshRenderer rend in renderers)
                    {
                        if (rend != null && rend.sharedMaterials != null && rend.sharedMaterials.Length > 0 && rend.sharedMaterials[0] != null)
                            return rend.sharedMaterials[0];
                    }
                }

                return null;
            }

            internal static void FixSecondFloorCollision(Transform ship)
            {
                TerminalUpgradesBootstrap.Log?.LogInfo("[ShipLayoutFix] Fixing second-floor collision.");

                GameObject melShip = ship.Find("MelanieShip_LGU")?.gameObject;
                if (melShip == null)
                {
                    TerminalUpgradesBootstrap.Log?.LogWarning("[ShipLayoutFix] MelanieShip_LGU not found; collision fix skipped.");
                    return;
                }

                bool anyFixed = false;

                // Check Floor1 collider (main second floor)
                FixFloorCollider(melShip.transform, "Floor1", ref anyFixed);

                // Check Rail1 collider (extended floor for wider variant)
                FixFloorCollider(melShip.transform, "Rail1", ref anyFixed);

                // Also ensure the ship is on the correct physics layer (8 = Room)
                int roomLayer = LayerMask.NameToLayer("Room");
                if (roomLayer >= 0)
                {
                    // Ensure Floor1 and its collider are on the Room layer
                    SetLayerRecursive(melShip.transform, roomLayer, maxDepth: 3);
                }

                if (!anyFixed)
                {
                    TerminalUpgradesBootstrap.Log?.LogInfo("[ShipLayoutFix] Second-floor colliders found valid; no fix needed.");
                }
            }

            private static void FixFloorCollider(Transform root, string childName, ref bool anyFixed)
            {
                Transform floor = root.Find(childName);
                if (floor == null) return;

                Collider col = floor.GetComponent<Collider>();
                if (col == null)
                {
                    // Try finding a MeshCollider on children
                    col = floor.GetComponentInChildren<Collider>();
                    if (col == null)
                    {
                        TerminalUpgradesBootstrap.Log?.LogWarning($"[ShipLayoutFix] {childName}: no Collider found; adding BoxCollider.");
                        BoxCollider bc = floor.gameObject.AddComponent<BoxCollider>();
                        bc.size = floor.localScale;
                        col = bc;
                        anyFixed = true;
                    }
                }

                // Ensure collider is enabled
                if (!col.enabled)
                {
                    col.enabled = true;
                    TerminalUpgradesBootstrap.Log?.LogInfo($"[ShipLayoutFix] {childName}: enabled disabled collider.");
                    anyFixed = true;
                }

                // Ensure isTrigger is false (floor must be solid)
                if (col.isTrigger)
                {
                    col.isTrigger = false;
                    TerminalUpgradesBootstrap.Log?.LogInfo($"[ShipLayoutFix] {childName}: set isTrigger=false.");
                    anyFixed = true;
                }

                // For MeshCollider, ensure sharedMesh is valid
                MeshCollider mc = col as MeshCollider;
                if (mc != null && mc.sharedMesh == null)
                {
                    MeshFilter mf = floor.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null)
                    {
                        mc.sharedMesh = mf.sharedMesh;
                        TerminalUpgradesBootstrap.Log?.LogInfo($"[ShipLayoutFix] {childName}: assigned sharedMesh from MeshFilter.");
                        anyFixed = true;
                    }
                    else
                    {
                        // Try to get mesh from a child MeshFilter
                        MeshFilter childMf = floor.GetComponentInChildren<MeshFilter>();
                        if (childMf != null && childMf.sharedMesh != null)
                        {
                            mc.sharedMesh = childMf.sharedMesh;
                            TerminalUpgradesBootstrap.Log?.LogInfo($"[ShipLayoutFix] {childName}: assigned sharedMesh from child MeshFilter.");
                            anyFixed = true;
                        }
                        else
                        {
                            TerminalUpgradesBootstrap.Log?.LogWarning($"[ShipLayoutFix] {childName}: MeshCollider has null sharedMesh and no MeshFilter found.");
                        }
                    }
                }

                // Ensure the GameObject is active
                if (!floor.gameObject.activeSelf)
                {
                    floor.gameObject.SetActive(true);
                    TerminalUpgradesBootstrap.Log?.LogInfo($"[ShipLayoutFix] {childName}: activated inactive GameObject.");
                    anyFixed = true;
                }

                TerminalUpgradesBootstrap.Log?.LogInfo($"[ShipLayoutFix] {childName}: enabled={col.enabled}, isTrigger={col.isTrigger}, sharedMesh={mc?.sharedMesh?.name ?? "N/A"}, layer={floor.gameObject.layer}");
            }

            private static void SetLayerRecursive(Transform root, int layer, int maxDepth)
            {
                if (root == null || maxDepth < 0) return;
                // Only set layer for floors and colliders, not everything
                if (root.name.StartsWith("Floor") || root.name.StartsWith("Rail") || root.name.StartsWith("Nav"))
                    root.gameObject.layer = layer;

                Collider col = root.GetComponent<Collider>();
                if (col != null)
                    root.gameObject.layer = layer;

                for (int i = 0; i < root.childCount; i++)
                {
                    SetLayerRecursive(root.GetChild(i), layer, maxDepth - 1);
                }
            }

            internal static void LogDiagnostics(Transform ship)
            {
                TerminalUpgradesBootstrap.Log?.LogDebug("[ShipLayoutFix] === Layout Diagnostics ===");

                string[] diagnosticObjects = new[]
                {
                    "ClipboardManual",
                    "LightSwitchContainer",
                    "StickyNoteItem",
                    "Speaker",
                    "Speaker (1)",
                    "Speaker (2)",
                };

                foreach (string name in diagnosticObjects)
                {
                    GameObject go = GameObject.Find(HangarShipPath + name);
                    if (go == null) go = GameObject.Find(name);
                    if (go == null)
                    {
                        TerminalUpgradesBootstrap.Log?.LogDebug($"[ShipLayoutFix] '{name}': NOT FOUND in scene.");
                        continue;
                    }

                    string parentPath = GetTransformPath(go.transform.parent);
                    string active = go.activeInHierarchy ? "active" : "INACTIVE";
                    string layer = LayerMask.LayerToName(go.layer);

                    TerminalUpgradesBootstrap.Log?.LogDebug(
                        $"[ShipLayoutFix] '{name}': worldPos={go.transform.position:F3}, localPos={go.transform.localPosition:F3}, " +
                        $"rot={go.transform.localEulerAngles:F1}, parent=[{parentPath}], {active}, layer={layer}");
                }

                // Log new layout prefab info
                GameObject shipBoth = ship.Find("ShipBoth_LGU")?.gameObject;
                if (shipBoth != null)
                {
                    TerminalUpgradesBootstrap.Log?.LogDebug($"[ShipLayoutFix] ShipBoth_LGU: active={shipBoth.activeSelf}, layer={LayerMask.LayerToName(shipBoth.layer)}, childCount={shipBoth.transform.childCount}");
                }

                GameObject melShip = ship.Find("MelanieShip_LGU")?.gameObject;
                if (melShip != null)
                {
                    TerminalUpgradesBootstrap.Log?.LogDebug($"[ShipLayoutFix] MelanieShip_LGU: active={melShip.activeSelf}, layer={LayerMask.LayerToName(melShip.layer)}, childCount={melShip.transform.childCount}");

                    // Check floor collider
                    Transform floor1 = melShip.transform.Find("Floor1");
                    if (floor1 != null)
                    {
                        Collider fc = floor1.GetComponent<Collider>();
                        MeshCollider fmc = fc as MeshCollider;
                        TerminalUpgradesBootstrap.Log?.LogDebug($"[ShipLayoutFix]   Floor1: hasCollider={fc != null}, enabled={fc?.enabled}, isTrigger={fc?.isTrigger}, sharedMesh={fmc?.sharedMesh?.name ?? "N/A"}, active={floor1.gameObject.activeSelf}");
                    }
                }

                // Count lights
                Transform lightsRoot = GameObject.Find("Environment/HangarShip/ShipElectricLights")?.transform;
                if (lightsRoot != null)
                {
                    Light[] allLights = lightsRoot.GetComponentsInChildren<Light>(includeInactive: true);
                    int activeLights = 0;
                    int hiddenLights = 0;
                    float maxIntensity = 0f;
                    float maxRange = 0f;
                    for (int i = 0; i < allLights.Length; i++)
                    {
                        if (allLights[i].enabled) activeLights++;
                        else hiddenLights++;
                        if (allLights[i].intensity > maxIntensity) maxIntensity = allLights[i].intensity;
                        if (allLights[i].range > maxRange) maxRange = allLights[i].range;
                    }
                    TerminalUpgradesBootstrap.Log?.LogDebug($"[ShipLayoutFix] ShipElectricLights: total={allLights.Length}, active={activeLights}, hidden={hiddenLights}, maxIntensity={maxIntensity:F1}, maxRange={maxRange:F1}");
                }

                TerminalUpgradesBootstrap.Log?.LogDebug("[ShipLayoutFix] === End Diagnostics ===");
            }

            private static string GetTransformPath(Transform t)
            {
                if (t == null) return "(null)";
                string path = t.name;
                while (t.parent != null)
                {
                    t = t.parent;
                    path = t.name + "/" + path;
                }
                return path;
            }
        }
    }
}
