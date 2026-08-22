using System;
using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Core.Compat;
using Y4NGZCompany.ShipSystems.MonitorRow;
using Y4NGZCompany.ShipSystems.Power;
using Y4NGZCompany.ShipSystems.Takeover;

namespace Y4NGZCompany.ShipSystems.Layout
{
    /// <summary>
    /// Carries the ceremony's middle-row marquee across the vanilla interior-
    /// camera monitor. That screen is not a BlackScreen face — it has no entry
    /// in the face map and no claim — so it is resolved from the scene the way
    /// the takeover resolves its fifth monitor: a renderer under the MonitorWall
    /// driven by a vanilla <see cref="ManualCameraRenderer"/>, through either
    /// its primary or its mirror mesh (the mirror survives when LethalCCTV's
    /// large-monitor takeover owns the primary slots). While bound, the
    /// producer is suspended (it rewrites its slot's texture every frame) and a
    /// clone material samples the camera's own arc slice of the shared ribbon,
    /// so the band runs through this screen instead of breaking around it.
    /// Everything here fails closed: an unresolved screen means the camera feed
    /// simply keeps playing, which is the pre-ceremony behaviour.
    /// </summary>
    internal sealed class CeremonyCameraMonitorBinding
    {
        private const float ResolveRetrySeconds = 1.5f;
        private const string CloneNamePrefix = "_LGUCeremonyCamera";
        private const string RibbonCloneSuffix = CloneNamePrefix + "Ribbon";
        private const string StaticCloneSuffix = CloneNamePrefix + "Static";

        private MeshRenderer _renderer;
        private int _slotIndex = -1;
        private Material _savedMaterial;
        private Material _runtimeMaterial;
        private ManualCameraRenderer _producer;
        private bool _producerWasEnabled;
        private Texture _texture;
        private float _period;
        private float _arcMin;
        private float _arcWidth;
        private float _scaleY;
        private float _offsetY;
        private float _offset;
        private float _nextResolveAt;
        private float _lastModeSwitchAt;
        private bool _loggedResolveFailure;
        // A static broadcast tile is shown whole rather than through an arc
        // slice, so the two modes differ only in the texture transform — and in
        // needing a re-resolve when the scope switches between them.
        private bool _staticMode;

        internal bool IsBound => _renderer != null && _runtimeMaterial != null;

        /// <summary>
        /// The period every middle-row ribbon consumer must share. The director
        /// publishes a period measured at the ticker row's tile density, which
        /// is shorter than a row's full arc span — a face near the far end of
        /// the row then samples one whole tile beyond the first face and its
        /// wrapped window re-shows the first panel's glyphs (the duplicated
        /// "MET AU" fault). Using the face's own row arc span instead maps
        /// exactly one tile onto the row from its first face's left edge to its
        /// last face's right edge, so the slices partition the tile and no
        /// window can wrap inside the row. Falls back to the published period
        /// only when the face's row can no longer vouch for it.
        /// </summary>
        internal static float ResolveRowPeriod(MonitorWallFace face, float fallbackPeriod)
        {
            MonitorWallFaceMap map = face?.OwnerMap;
            if (map == null || !map.IsValid || face.RowIndex < 0 || face.RowIndex >= map.Rows.Count)
                return fallbackPeriod;

            // A rebuild may have replaced the row list under a face that
            // survived in a consumer; a row that no longer contains this face
            // cannot supply its basis.
            MonitorWallRow row = map.Rows[face.RowIndex];
            bool member = false;
            for (int i = 0; i < row.Faces.Count; i++)
            {
                if (ReferenceEquals(row.Faces[i], face))
                {
                    member = true;
                    break;
                }
            }

            return member && row.ArcSpan > 0.001f ? row.ArcSpan : fallbackPeriod;
        }

        /// <summary>
        /// Binds or re-binds the camera screen to the live ribbon. Safe to call
        /// every slow tick: once bound it costs a reference compare, and a
        /// failed resolution retries no faster than the other monitor probes.
        /// </summary>
        internal void Bind(MonitorRowCeremonyRibbon ribbon, MonitorWallFaceMap faceMap)
        {
            if (ribbon.Texture == null)
            {
                Release();
                return;
            }

            if (IsBound)
            {
                if (_staticMode)
                {
                    // The scope switched from the static tile to the ribbon. The
                    // ribbon needs an arc window this binding never resolved, so
                    // hand the screen back and re-resolve on the next pass —
                    // ReleaseForModeSwitch clears the retry throttle, so a lone
                    // switch rebinds immediately.
                    ReleaseForModeSwitch();
                    return;
                }

                if (!ReferenceEquals(_texture, ribbon.Texture))
                {
                    // Theme repaints recreate the wrap texture but not the wall;
                    // the existing clone just samples the new tile.
                    _texture = ribbon.Texture;
                    ShipPowerDisplay.ApplyTextureToMaterial(_runtimeMaterial, _texture);
                    ApplyTransform();
                }
                ReassertSlot();
                return;
            }

            if (Time.unscaledTime < _nextResolveAt)
                return;
            _nextResolveAt = Time.unscaledTime + ResolveRetrySeconds;

            if (GeneralImprovementsReplacesMonitorMesh())
            {
                SkipOnce("GeneralImprovements replacement monitor mesh is active");
                return;
            }

            if (!TryResolveArcWindow(
                    faceMap,
                    out float period,
                    out float arcMin,
                    out float arcWidth,
                    out float referenceFaceHeight,
                    out string arcDetail))
            {
                SkipOnce(arcDetail);
                return;
            }

            if (!TryResolveCameraScreen(
                    out ManualCameraRenderer producer,
                    out MeshRenderer renderer,
                    out int slotIndex,
                    out Material savedMaterial,
                    out bool producerHeldByCctv,
                    out string screenDetail))
            {
                SkipOnce(screenDetail);
                return;
            }

            // Vertical window: the neighbours sample the tile's full 192 px over
            // their own screen height, so a squarer camera screen showing the
            // full tile height would stretch its glyphs. A reduced, centred
            // scaleY letterboxes instead. Never above one — sampling outside
            // the tile wraps vertically on a repeat texture.
            float scaleY = 1f;
            float offsetY = 0f;
            float cameraHeight = ProjectedHeight(renderer, faceMap);
            if (referenceFaceHeight > 0.0001f && cameraHeight > 0.0001f)
            {
                scaleY = Mathf.Clamp(cameraHeight / referenceFaceHeight, 0.25f, 1f);
                offsetY = (1f - scaleY) * 0.5f;
            }

            if (!TrySwapInClone(renderer, slotIndex, savedMaterial, ribbon.Texture,
                    RibbonCloneSuffix, out Material runtimeMaterial))
            {
                SkipOnce("camera monitor material slot rejected the ribbon clone");
                return;
            }

            SuspendProducer(producer);
            _renderer = renderer;
            _slotIndex = slotIndex;
            _savedMaterial = savedMaterial;
            _runtimeMaterial = runtimeMaterial;
            _texture = ribbon.Texture;
            _staticMode = false;
            _period = period;
            _arcMin = arcMin;
            _arcWidth = arcWidth;
            _scaleY = scaleY;
            _offsetY = offsetY;
            _offset = ribbon.Offset;
            _loggedResolveFailure = false;
            ApplyTransform();
            ShipSystemsBootstrap.Log.LogInfo(
                (producerHeldByCctv
                    ? "[LGUShipSystems] Ceremony ribbon joined the interior-camera monitor through LethalCCTV's suspended producer: "
                    : "[LGUShipSystems] Ceremony ribbon joined the interior-camera monitor: ") +
                $"renderer='{renderer.gameObject.name}', slot={slotIndex}, " +
                $"arc=[{arcMin:0.000},{arcMin + arcWidth:0.000}] of period {period:0.000}, " +
                $"scaleY={scaleY:0.00}.");
        }

        /// <summary>
        /// The ceremony's static broadcast tile on the same screen. Resolves,
        /// suspends and restores exactly as the ribbon does and differs only in
        /// what it draws: a whole tile, shown whole (scaleX 1, offsetX 0), so no
        /// arc window is resolved and the row's geometry is not consulted at all.
        /// Before this the static path released the screen instead, which left
        /// the camera feed playing through the middle of a coordinated broadcast
        /// (issue #564). Safe to call every maintenance pass, same as
        /// <see cref="Bind"/>.
        /// </summary>
        internal void BindStatic(Texture faceTexture)
        {
            if (faceTexture == null)
            {
                Release();
                return;
            }

            if (IsBound)
            {
                if (!_staticMode)
                {
                    // Ribbon to static: the arc transform has to go, and the
                    // cheapest correct way there is the ordinary rebind.
                    ReleaseForModeSwitch();
                    return;
                }

                if (!ReferenceEquals(_texture, faceTexture))
                {
                    _texture = faceTexture;
                    ShipPowerDisplay.ApplyTextureToMaterial(_runtimeMaterial, _texture);
                    ApplyTransform();
                }
                ReassertSlot();
                return;
            }

            if (Time.unscaledTime < _nextResolveAt)
                return;
            _nextResolveAt = Time.unscaledTime + ResolveRetrySeconds;

            if (GeneralImprovementsReplacesMonitorMesh())
            {
                SkipOnce("GeneralImprovements replacement monitor mesh is active");
                return;
            }

            if (!TryResolveCameraScreen(
                    out ManualCameraRenderer producer,
                    out MeshRenderer renderer,
                    out int slotIndex,
                    out Material savedMaterial,
                    out bool producerHeldByCctv,
                    out string screenDetail))
            {
                SkipOnce(screenDetail);
                return;
            }

            if (!TrySwapInClone(renderer, slotIndex, savedMaterial, faceTexture,
                    StaticCloneSuffix, out Material runtimeMaterial))
            {
                SkipOnce("camera monitor material slot rejected the broadcast clone");
                return;
            }

            SuspendProducer(producer);
            _renderer = renderer;
            _slotIndex = slotIndex;
            _savedMaterial = savedMaterial;
            _runtimeMaterial = runtimeMaterial;
            _texture = faceTexture;
            _staticMode = true;
            _period = 0f;
            _arcMin = 0f;
            _arcWidth = 0f;
            _scaleY = 1f;
            _offsetY = 0f;
            _offset = 0f;
            _loggedResolveFailure = false;
            ApplyTransform();
            ShipSystemsBootstrap.Log.LogInfo(
                (producerHeldByCctv
                    ? "[LGUShipSystems] Quota broadcast tile joined the interior-camera monitor through LethalCCTV's suspended producer: "
                    : "[LGUShipSystems] Quota broadcast tile joined the interior-camera monitor: ") +
                $"renderer='{renderer.gameObject.name}', slot={slotIndex}.");
        }

        /// <summary>
        /// Clones the slot's material and puts the clone in its place. The clone
        /// is destroyed again on any failure, so a rejected slot costs nothing
        /// and leaves the screen exactly as found.
        /// </summary>
        private static bool TrySwapInClone(
            MeshRenderer renderer,
            int slotIndex,
            Material savedMaterial,
            Texture texture,
            string cloneSuffix,
            out Material runtimeMaterial)
        {
            runtimeMaterial = new Material(savedMaterial)
            {
                name = savedMaterial.name + cloneSuffix
            };
            ShipPowerDisplay.ApplyTextureToMaterial(runtimeMaterial, texture);

            try
            {
                Material[] materials = renderer.sharedMaterials;
                materials[slotIndex] = runtimeMaterial;
                renderer.sharedMaterials = materials;
            }
            catch
            {
                UnityEngine.Object.Destroy(runtimeMaterial);
                runtimeMaterial = null;
                return false;
            }

            return true;
        }

        /// <summary>
        /// Suspended exactly like the announcement suspends the map screen: the
        /// component re-applies its camera texture to this slot every frame, so
        /// disabling the renderer's camera alone is not ownership. When
        /// LethalCCTV already holds the producer (its large-monitor takeover
        /// disables every driver of the wall), this is a no-op and the saved
        /// state is "disabled" — release then hands the producer back to CCTV's
        /// suppression, not to a live feed, so the screen resumes exactly what
        /// it showed before the ceremony.
        /// </summary>
        private void SuspendProducer(ManualCameraRenderer producer)
        {
            _producer = producer;
            _producerWasEnabled = producer.enabled;
            producer.enabled = false;
        }

        /// <summary>
        /// Puts the clone back if something else claimed the slot after the
        /// bind. LethalCCTV stands its reassert down for the presentation's
        /// length, but the bridge caches that answer for a fraction of a second,
        /// so one of its passes can still land just after the ceremony opened.
        /// Costs one shared-material read per maintenance pass.
        /// </summary>
        private void ReassertSlot()
        {
            if (_renderer == null || _runtimeMaterial == null || _slotIndex < 0)
                return;

            try
            {
                Material[] materials = _renderer.sharedMaterials;
                if (_slotIndex >= materials.Length ||
                    ReferenceEquals(materials[_slotIndex], _runtimeMaterial))
                {
                    return;
                }

                materials[_slotIndex] = _runtimeMaterial;
                _renderer.sharedMaterials = materials;
            }
            catch { }
        }

        /// <summary>
        /// Per-frame marquee travel: one texture-transform write, no render, no
        /// allocation. No-ops unless the ribbon actually holds the screen.
        /// </summary>
        internal void UpdateScroll(float uOffset)
        {
            if (!IsBound)
                return;

            // A producer re-enabled under the ceremony (LethalCCTV restoring
            // its suppressed drivers when its feed toggles off mid-ceremony)
            // rewrites mainTexture on whatever instance sits in the slot —
            // this clone. One reference compare per frame keeps the ribbon on
            // the screen without contesting the slot itself.
            if (_runtimeMaterial != null && !ReferenceEquals(_runtimeMaterial.mainTexture, _texture))
                ShipPowerDisplay.ApplyTextureToMaterial(_runtimeMaterial, _texture);

            _offset = uOffset;
            ApplyTransform();
        }

        /// <summary>
        /// Puts the screen back exactly as found: original material in the
        /// slot, producer re-enabled, clone destroyed. Must run before anyone
        /// else captures the wall — the takeover's monitor pass and the power
        /// swap's original-material cache must both see the vanilla material,
        /// never the ceremony clone.
        /// </summary>
        internal void Release()
        {
            _loggedResolveFailure = false;
            _nextResolveAt = 0f;

            // A saved material that has been destroyed under us means its owner
            // tore down while we held the slot: LethalCCTV's Restore destroys its
            // clone even when it finds our clone in the slot and therefore leaves
            // the vanilla material unrestored. Writing a destroyed material back
            // would blank the screen for good, and there is no other original to
            // write, so the clone is abandoned into the slot instead — renamed so
            // no clone marker survives on it (a name still carrying our prefix or
            // LethalCCTV's would fail IsPaintableScreenMaterial and lock this
            // screen out of every later ceremony), and its producer is forced on
            // so the abandoned instance is repainted with the live feed. The
            // saved "was enabled" flag is useless here: it was captured false
            // because CCTV held the producer at bind time, and the CCTV that
            // would have owned that suppression is gone.
            bool savedMaterialLost = _savedMaterial == null;
            if (savedMaterialLost && _runtimeMaterial != null)
            {
                try
                {
                    _runtimeMaterial.name = _runtimeMaterial.name
                        .Replace(CloneNamePrefix, string.Empty)
                        .Replace("_LethalCCTV_", "_OrphanedScreen_");
                }
                catch { }
                ShipSystemsBootstrap.Log.LogWarning(
                    "[LGUShipSystems] The interior-camera monitor's original material was destroyed " +
                    "while the ceremony held its slot; abandoning the ceremony clone into the slot " +
                    $"as '{_runtimeMaterial.name}' and forcing its producer back on.");
            }

            if (!savedMaterialLost && _renderer != null && _runtimeMaterial != null)
            {
                try
                {
                    Material[] materials = _renderer.sharedMaterials;
                    if (_slotIndex >= 0 && _slotIndex < materials.Length &&
                        materials[_slotIndex] == _runtimeMaterial)
                    {
                        materials[_slotIndex] = _savedMaterial;
                        _renderer.sharedMaterials = materials;
                    }
                }
                catch { }
            }

            if (_runtimeMaterial != null && !savedMaterialLost)
                UnityEngine.Object.Destroy(_runtimeMaterial);
            if (_producer != null)
            {
                try { _producer.enabled = savedMaterialLost || _producerWasEnabled; }
                catch { }
            }

            _renderer = null;
            _slotIndex = -1;
            _savedMaterial = null;
            _runtimeMaterial = null;
            _producer = null;
            _producerWasEnabled = false;
            _texture = null;
            _period = 0f;
            _staticMode = false;
        }

        /// <summary>
        /// Release on a ribbon⇄static switch. A lone switch rebinds on the very
        /// next pass (Release clears the retry throttle), but a flapping ribbon
        /// texture would otherwise turn that into a scene scan plus a material
        /// clone/destroy pair every other slow tick — so a second switch inside
        /// the retry window keeps the ordinary throttle instead.
        /// </summary>
        private void ReleaseForModeSwitch()
        {
            float now = Time.unscaledTime;
            bool rapid = now - _lastModeSwitchAt < ResolveRetrySeconds;
            _lastModeSwitchAt = now;
            Release();
            if (rapid)
                _nextResolveAt = now + ResolveRetrySeconds;
        }

        private void ApplyTransform()
        {
            if (_runtimeMaterial == null)
                return;

            if (_staticMode)
            {
                // A broadcast tile is authored for the whole face, so it is shown
                // whole — the arc maths belongs to the ribbon alone.
                MonitorMaterialBinding.SetTextureTransform(
                    _runtimeMaterial,
                    Vector2.one,
                    Vector2.zero);
                return;
            }

            if (_period <= 0.0001f)
                return;

            MonitorRowCeremonyMath.ComputeRibbonFaceTransform(
                _arcMin,
                _arcWidth,
                _period,
                _offset,
                out float scaleX,
                out float offsetX);
            MonitorMaterialBinding.SetTextureTransform(
                _runtimeMaterial,
                new Vector2(scaleX, _scaleY),
                new Vector2(offsetX, _offsetY));
        }

        private void SkipOnce(string reason)
        {
            if (_loggedResolveFailure)
                return;

            _loggedResolveFailure = true;
            ShipSystemsBootstrap.Log.LogInfo(
                "[LGUShipSystems] Ceremony ribbon skipping the interior-camera monitor (" +
                (reason ?? "unknown") + "); its feed keeps playing.");
        }

        /// <summary>
        /// The camera screen's slice of the row, measured from the mapped faces
        /// around it. The gap between the second styled panel and the fuel face
        /// is bezel + camera screen + bezel; the two bezels are taken as wide
        /// as the measured panel-to-panel bezel, so the band disappears behind
        /// the camera's frame by the same margin it disappears behind every
        /// other bezel on the row.
        /// </summary>
        private static bool TryResolveArcWindow(
            MonitorWallFaceMap faceMap,
            out float period,
            out float arcMin,
            out float arcWidth,
            out float referenceFaceHeight,
            out string detail)
        {
            period = 0f;
            arcMin = 0f;
            arcWidth = 0f;
            referenceFaceHeight = 0f;
            detail = faceMap?.InvalidReason ?? "shared face map is missing";
            if (faceMap == null || !faceMap.Ensure())
                return false;

            for (int rowIndex = 0; rowIndex < faceMap.Rows.Count; rowIndex++)
            {
                MonitorWallRow row = faceMap.Rows[rowIndex];
                MonitorWallFace quota = null;
                MonitorWallFace deadline = null;
                for (int i = 0; i < row.Faces.Count; i++)
                {
                    MonitorWallFace face = row.Faces[i];
                    if (face.IsClaimedBy(ShipMonitorStyler.ProfitFaceOwner))
                        quota = face;
                    else if (face.IsClaimedBy(ShipMonitorStyler.DeadlineFaceOwner))
                        deadline = face;
                }

                if (deadline == null)
                    continue;

                MonitorWallFace last = row.Faces[row.Faces.Count - 1];
                if (ReferenceEquals(last, deadline))
                {
                    detail = "no mapped face sits right of the styled deadline panel";
                    return false;
                }

                float bezel = quota != null
                    ? Mathf.Max(0f, deadline.ArcMin - quota.ArcMax)
                    : 0f;
                float gapStart = deadline.ArcMax;
                float gapEnd = last.ArcMin;
                float windowMin = gapStart + bezel;
                float windowMax = gapEnd - bezel;
                if (windowMax - windowMin < 0.02f)
                {
                    // Bezel margins ate the gap; a full-gap window still keeps
                    // the band continuous, it just tucks less behind the frame.
                    windowMin = gapStart;
                    windowMax = gapEnd;
                }
                if (windowMax - windowMin < 0.01f || row.ArcSpan <= 0.001f)
                {
                    detail = "no usable gap between the deadline panel and the far-right face";
                    return false;
                }

                period = row.ArcSpan;
                arcMin = windowMin;
                arcWidth = windowMax - windowMin;
                referenceFaceHeight = deadline.HasLocalFrame
                    ? deadline.LocalUpMax - deadline.LocalUpMin
                    : 0f;
                return true;
            }

            detail = "styled panel claims not found in any mapped row";
            return false;
        }

        /// <summary>
        /// The interior-camera screen, identified through its producer rather
        /// than by name: the vanilla <see cref="ManualCameraRenderer"/> that is
        /// not the map screen and whose mesh lives under the MonitorWall. The
        /// producer's primary mesh gives the renderer and the exact material
        /// slot from one object; the mirror mesh (mesh2) is resolved by slot
        /// scoring instead, because materialIndex only indexes the primary
        /// mesh. The mirror route matters when LethalCCTV owns the wall: its
        /// large-monitor takeover clones the primary-mesh slots on Cube.001
        /// and suppresses every driver, so the only untouched face this
        /// producer still carries is the SingleScreen mirror — the same mesh
        /// the LGUMonitorTakeover pass overrides by path.
        /// </summary>
        private static bool TryResolveCameraScreen(
            out ManualCameraRenderer producer,
            out MeshRenderer renderer,
            out int slotIndex,
            out Material savedMaterial,
            out bool producerHeldByCctv,
            out string detail)
        {
            producer = null;
            renderer = null;
            slotIndex = -1;
            savedMaterial = null;
            producerHeldByCctv = false;
            detail = LethalCctvCompat.VanillaMonitorDisplayActive
                ? "no interior-camera monitor screen found under the MonitorWall while LethalCCTV holds the large-monitor feed"
                : "no interior-camera monitor producer found under the MonitorWall";

            StartOfRound round = StartOfRound.Instance;
            ManualCameraRenderer mapScreen = round != null ? round.mapScreen : null;
            MeshRenderer mapMesh = mapScreen != null ? mapScreen.mesh : null;

            int bestScore = int.MinValue;
            ManualCameraRenderer[] candidates;
            try { candidates = UnityEngine.Object.FindObjectsOfType<ManualCameraRenderer>(); }
            catch { return false; }

            for (int i = 0; i < candidates.Length; i++)
            {
                ManualCameraRenderer candidate = candidates[i];
                if (candidate == null || candidate == mapScreen)
                    continue;

                // Primary route scores +1 so a producer that carries the same
                // screen on both fields keeps resolving exactly as before.
                MeshRenderer mesh = candidate.mesh;
                if (TryEvaluateScreenRoute(mesh, mapMesh, candidate.materialIndex,
                        out int slot, out Material material, out int score))
                {
                    score += 1;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        producer = candidate;
                        renderer = mesh;
                        slotIndex = slot;
                        savedMaterial = material;
                    }
                }

                MeshRenderer mirror = candidate.mesh2;
                if (mirror != null && mirror != mesh &&
                    TryEvaluateScreenRoute(mirror, mapMesh, -1,
                        out slot, out material, out score) &&
                    score > bestScore)
                {
                    bestScore = score;
                    producer = candidate;
                    renderer = mirror;
                    slotIndex = slot;
                    savedMaterial = material;
                }
            }

            if (producer == null)
                return false;

            bool producerEnabled;
            try { producerEnabled = producer.enabled; }
            catch { producerEnabled = true; }
            producerHeldByCctv = !producerEnabled && LethalCctvCompat.VanillaMonitorDisplayActive;
            return true;
        }

        /// <summary>
        /// One producer-to-renderer route. A non-negative producerSlot is
        /// trusted (the producer's own materialIndex on its primary mesh);
        /// otherwise the screen slot is scored out of the renderer's materials
        /// the way the takeover's brute-force pass distinguishes the unlit
        /// screen slots from the HDRP/Lit bezel submesh.
        /// </summary>
        private static bool TryEvaluateScreenRoute(
            MeshRenderer mesh,
            MeshRenderer mapMesh,
            int producerSlot,
            out int slotIndex,
            out Material material,
            out int score)
        {
            slotIndex = -1;
            material = null;
            score = int.MinValue;

            if (mesh == null || mesh == mapMesh || !IsUnderMonitorWall(mesh.transform))
                return false;

            string name = mesh.gameObject.name ?? string.Empty;
            if (name.Contains("BodyCam") || name.Contains("Button") || name.Contains("Overlay"))
                return false;

            Material[] materials;
            try { materials = mesh.sharedMaterials; }
            catch { return false; }
            if (materials == null)
                return false;

            int slot = producerSlot >= 0 ? producerSlot : ResolveMirrorScreenSlot(materials);
            if (slot < 0 || slot >= materials.Length || materials[slot] == null)
                return false;

            if (!IsPaintableScreenMaterial(materials[slot]))
                return false;

            slotIndex = slot;
            material = materials[slot];
            score = string.Equals(name, "SingleScreen", StringComparison.Ordinal) ? 10 : 0;
            return true;
        }

        private static bool IsPaintableScreenMaterial(Material material)
        {
            // Claim-owned Y4NGZ faces already ride the ribbon through their
            // own bindings; painting them here would double-own a material.
            if (TakeoverManager.IsShipSystemsClaimOwnedMaterial(material))
                return false;

            // Our own clone is never a source; re-resolving onto it would save a
            // clone as the "original" and restore it to itself.
            string materialName = material.name ?? string.Empty;
            if (materialName.IndexOf(CloneNamePrefix, StringComparison.Ordinal) >= 0)
                return false;

            // A runtime clone otherwise belongs to its writer, and overriding a
            // slot whose owner reasserts every 0.1s would only fight it — except
            // that LethalCCTV stands its reassert down for the quota
            // presentation's length (CCTVVanillaMonitorDisplay.Ownership.cs), so
            // for the ceremony its slot is borrowable and hands back cleanly.
            // With CCTV holding Cube.001 this is also the only route to the
            // primary camera screen at all (issue #564). A *_LethalCCTV_* name
            // while CCTV is *not* holding the wall is a leftover nobody is
            // standing down for, so it stays untouchable.
            if (materialName.IndexOf("_LethalCCTV_", StringComparison.Ordinal) >= 0 &&
                !LethalCctvCompat.VanillaMonitorDisplayActive)
            {
                return false;
            }

            // Never paint an HDRP/Lit slot — that submesh carries the bezel.
            string shaderName = material.shader != null ? material.shader.name : string.Empty;
            return shaderName.IndexOf("HDRP/Lit", StringComparison.Ordinal) < 0;
        }

        // Mirror-mesh slot selection, same shape as the takeover's unlit-slot
        // detection: the screen face is the unlit ShipScreen slot, and a high
        // floor keeps the bezel and any unknown slots out.
        private static int ResolveMirrorScreenSlot(Material[] materials)
        {
            int bestIndex = -1;
            int bestScore = 199;
            for (int i = 0; i < materials.Length; i++)
            {
                Material material = materials[i];
                if (material == null || !IsPaintableScreenMaterial(material))
                    continue;

                int score = 0;
                string shaderName = material.shader != null ? material.shader.name : string.Empty;
                string name = material.name ?? string.Empty;
                if (shaderName.IndexOf("Unlit", StringComparison.OrdinalIgnoreCase) >= 0) score += 250;
                if (name.IndexOf("ShipScreen", StringComparison.OrdinalIgnoreCase) >= 0) score += 180;
                if (material.HasProperty("_UnlitColorMap")) score += 120;
                if (material.mainTexture is RenderTexture) score += 70;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }

        private static bool IsUnderMonitorWall(Transform transform)
        {
            while (transform != null)
            {
                if (string.Equals(transform.name, "MonitorWall", StringComparison.Ordinal))
                    return true;
                transform = transform.parent;
            }
            return false;
        }

        private static float ProjectedHeight(MeshRenderer renderer, MonitorWallFaceMap faceMap)
        {
            if (renderer == null)
                return 0f;

            Vector3 up = faceMap != null ? faceMap.UpAxis : Vector3.up;
            Vector3 size = renderer.bounds.size;
            return Mathf.Abs(size.x * up.x) + Mathf.Abs(size.y * up.y) + Mathf.Abs(size.z * up.z);
        }

        // Mirrors MonitorWallFaceMap's yield check: GeneralImprovements'
        // replacement mesh removes or re-parents the vanilla wall, so nothing
        // this class could resolve there is safe to paint.
        private static bool GeneralImprovementsReplacesMonitorMesh()
        {
            try
            {
                Type api = Type.GetType(
                    "GeneralImprovements.API.MonitorsAPI, GeneralImprovements",
                    throwOnError: false);
                System.Reflection.PropertyInfo property = api?.GetProperty(
                    "NewMonitorMeshActive",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                return property?.GetValue(null) is bool active && active;
            }
            catch
            {
                return false;
            }
        }
    }
}
