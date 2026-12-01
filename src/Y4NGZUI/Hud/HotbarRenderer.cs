using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Immersive;
using VanillaHudCanvasHost = Y4NGZ.Compatibility.VanillaHudCanvasHost;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (S2): draws the hotbar and the utility slot from <see cref="HotbarViewModel{TSprite}"/>
    /// while Y4NGZUI owns <see cref="HudSurface.Hotbar"/> / <see cref="HudSurface.UtilitySlot"/>.
    /// Vanilla keeps computing (D5): every frame the view-model re-reads the live HUD arrays, the
    /// selected slot, HANDS FULL and the inventory fade, and this component paints what it read.
    /// Item art is copied verbatim (D2; the Immersive frame draws it through its brightness copy); only key numbers, the pulse and the HANDS FULL text are ours,
    /// and a theme draws the frames and the selection. The utility slot stays where the stock one renders (D3).
    ///
    /// <para><b>Stock suppression.</b> While a surface is owned its stock objects are hidden through
    /// <see cref="HotbarStockClaims{T}"/>: a get-or-add <c>CanvasGroup</c> per object, suppressed in
    /// <see cref="HudSuppressionRegistry"/> under <see cref="SuppressionHolder"/>. Never
    /// <c>SetActive(false)</c> (vanilla drives the frame Animators) and never a vanilla
    /// <c>HUDElement</c> group (vanilla lerps those every frame). Losing a surface hands its objects
    /// back through <see cref="StockHudHandback"/> in the same frame.</para>
    ///
    /// <para><b>Themes (#1523 H1).</b> Two <see cref="HudSurfaceSlot"/>s, one per surface, because the
    /// two yield independently (ReservedItemSlotCore and HotbarPlus take Hotbar only): the row view
    /// binds to <see cref="HudSurface.Hotbar"/> (its attachment also styles HANDS FULL) and the utility
    /// view to <see cref="HudSurface.UtilitySlot"/>, each only while its surface is owned. A lost
    /// surface, a stand-down and a teardown unbind first, so the attachment restores the view before
    /// the stock hand-back and the destroy. #1523 (T1): an unthemed surface draws no chrome of its
    /// own: the item icons, white key labels and the white HANDS FULL text only, verbatim content and
    /// no selection enlarge (the Vanilla theme never engages the renderer).</para>
    ///
    /// <para><b>Hotbar prefab (#1523 S3).</b> While the Hotbar slot's renderer is a
    /// <see cref="HudPrefabRenderer"/>, the slot binds vanilla's Inventory element root, which the
    /// prefab attachment hides itself, and an <see cref="IHudHotbarView"/> attachment draws the row
    /// and HANDS FULL: the runtime row and notice stay hidden and every refresh replays the whole
    /// view state (<see cref="ApplyPrefabRow"/>). The prefab instance lives on its own host layer,
    /// outside anything this renderer claims, whose alpha follows vanilla's intended Inventory fade
    /// (<see cref="FadePrefabRow"/>). Any other attachment keeps the paths above.</para>
    ///
    /// <para>Reads vanilla only; it writes no vanilla component and never
    /// <c>Inventory.targetAlpha</c>. Client-local presentation: nothing here replicates.</para>
    /// </summary>
    internal sealed class HotbarRenderer : MonoBehaviour
    {
        /// <summary>This module's registry holder. One per module, never shared.</summary>
        internal const string SuppressionHolder = "y4ngzui-hotbar";

        private const string ObjectName = "Y4NGZ_HotbarRenderer";

        // Layout, authored at 1080 px (plan §3a/§4.4). The vanilla v81 row at 1920x1080 is four
        // 132 px squares on a 188 px pitch (left edges 613/800/989/1177) whose bottom edge sits 65 px
        // above the screen bottom; N slots centre at (i - (N-1)/2) * 188.
        private const float SlotSize = 132f;
        private const float SlotPitch = 188f;
        private const float RowBottom = 65f;

        // The stock HANDS FULL text spans 38,904-1882,974 at 1080p: 1844 x 70, centred 141 px above
        // the bottom, over the dimmed row.
        private const float HandsFullCentre = 141f;
        private const float HandsFullWidth = 1844f;
        private const float HandsFullHeight = 70f;
        private const float HandsFullFallbackFontSize = 22f;

        private const float IconInset = 12f;
        private const float PulseScaleGain = 0.08f;
        private const float KeyFontSize = 22f;
        private const float KeyCapSize = 26f;
        private const float KeyInset = 4f;

        private const float RatioEpsilon = 0.0005f;
        private const float PlacementEpsilon = 0.01f;

        // #1523 (S3): HUDManager.Update's HUDElement lerp rate, and where the mirrored fade lands.
        private const float VanillaFadeRate = 10f;
        private const float FadeSnapEpsilon = 0.001f;

        private static HotbarRenderer _instance;
        private static Harmony _patchedBy;
        private static bool _subscribed;
        private static bool _hudElementGroupWarned;
        private static FaultSite _faultsLogged;

        private readonly List<SlotWidget> _slots = new List<SlotWidget>();
        private readonly List<StockClaim> _stockClaims = new List<StockClaim>();
        private readonly List<CanvasGroup> _doomedGroups = new List<CanvasGroup>();

        // A release met a destroyed group this sync; see PurgeDeadClaims.
        private bool _deadClaimReleased;
        private object[] _handBackScope = Array.Empty<object>();

        private GameplayHudHost _host;
        private HUDManager _hud;
        private Canvas _canvas;
        private RectTransform _rect;
        private TMP_FontAsset _font;
        private HotbarViewModel<Sprite> _vm;
        private HudSource _source;
        private HudStockObjects _stock;
        private HotbarStockClaims<GameObject> _claims;

        private GameObject _rowObject;
        private RectTransform _row;
        private CanvasGroup _rowGroup;
        private GameObject _utilityObject;
        private CanvasGroup _utilityGroup;
        private RectTransform _utilityAnchor;
        private SlotWidget _utilitySlot;
        private RectTransform _utilityKey;
        private TextMeshProUGUI _utilityKeyText;
        private GameObject _utilityKeyObject;
        private TextMeshProUGUI _handsFull;
        private GameObject _handsFullObject;

        // #1523 (H1): the theme slots, one per surface.
        private readonly HudSurfaceSlot _rowTheme = new HudSurfaceSlot(HudSurface.Hotbar);
        private readonly HudSurfaceSlot _utilityTheme = new HudSurfaceSlot(HudSurface.UtilitySlot);
        private HotbarSelectCues _selectCues;
        private HudCueEdge _handsFullCue;
        // #1523 (S3): the Hotbar prefab layer's alpha, following vanilla's Inventory fade; NaN while
        // no prefab draws the row, so the first frame under one snaps to the intended target.
        private float _prefabAlpha = float.NaN;
        private int _prefabAlphaFrame = -1;
        // #1882 (R2b): the HUD opacity _prefabAlpha carries (HudOpacity.Carry).
        private float _prefabFactor = HudOpacity.Max;
        // The gauges of the local player's slot items the frame hotbar's bars show, with the provider's pull and spare.
        private readonly HotbarGaugeReader _gauges = new HotbarGaugeReader(
            new HotbarFeedCache<GrabbableObject, Sprite>(HotbarAmmoProvider.Source, VisorFrameHotbarModel.MaxSlots, readout: true));
        // The held utility item's gauge for the hotbar's wake, read through the utility slot's shared feed, as the vitals read it.
        private readonly HotbarGaugeReader _utilityGauge = new HotbarGaugeReader(HotbarAmmoProvider.UtilityFeed);
        // #1882 (R2b): the Inventory factor the plate row's value carried when its writer last let go of it (1 before its
        // first write), for the hidden row's alpha and what a hold saved for it (HudOpacity.BeginMirroring).
        private float _rowFactor = HudOpacity.Max;

        // What is on screen, so a paint writes a Unity property only when its value changes.
        // #1523 (T1): whether each unthemed view already has its bare style (white key labels).
        private bool _rowBare;
        private bool _utilityBare;
        private bool _layoutDirty = true;
        private float _ratio = 1f;
        private float _bottomInset;
        private int _laidOutCount = -1;
        private bool _rowShown;
        private bool _utilityShown;
        private bool _handsFullShown;
        private string _paintedHandsFull;
        private string _paintedUtilityKey;
        private bool _utilityKeyShown;
        private bool _utilityPlaced;
        private bool _utilityKeyPlaced;
        private bool _placementStale = true;
        private Vector2 _utilityCentre;
        private Vector2 _utilitySize;
        private Vector2 _utilityKeyCentre;
        private Vector2 _utilityKeySize;

        /// <summary>
        /// Applies the hotbar patches once per Harmony owner and subscribes the ownership and
        /// theme-package listeners. Subscribing resolves nothing; ownership is first read at
        /// HUDManager.Start.
        /// </summary>
        internal static void Install(Harmony harmony)
        {
            if (harmony != null && !ReferenceEquals(_patchedBy, harmony))
            {
                _patchedBy = harmony;
                TryPatch(harmony, typeof(HotbarHudStartPatch));
                TryPatch(harmony, typeof(HotbarSwitchToItemSlotPatch));
                TryPatch(harmony, typeof(HotbarSetObjectAsNoLongerHeldPatch));
                TryPatch(harmony, typeof(HotbarPlaceGrabbableObjectPatch));
                TryPatch(harmony, typeof(HotbarDestroyItemInSlotPatch));
            }

            if (_subscribed)
                return;
            _subscribed = true;
            HudSurfaceOwnership.OwnershipChanged += OnOwnershipChanged;
            HudThemePackages.Changed += OnThemePackagesChanged;
        }

        /// <summary>
        /// Plugin teardown: unsubscribes, hands every stock object back now and destroys the
        /// renderer. The registry release afterwards is the safety net for a claim nothing tracks.
        /// </summary>
        internal static void Teardown()
        {
            if (_subscribed)
            {
                HudSurfaceOwnership.OwnershipChanged -= OnOwnershipChanged;
                HudThemePackages.Changed -= OnThemePackagesChanged;
                _subscribed = false;
            }

            HotbarRenderer renderer = _instance;
            _instance = null;
            if (renderer != null)
                renderer.StandDown(false);

            HudSuppressionRegistry.ReleaseAll(SuppressionHolder);
        }

        /// <summary>
        /// Builds the renderer for a started HUD, or refreshes the live one on the same host. It
        /// lives for the scene whether or not either surface is owned; idle it costs one check a frame.
        /// </summary>
        internal static void Ensure(HUDManager hud)
        {
            // Called from HUDManager.Start: nothing here may throw into vanilla.
            try
            {
                EnsureRenderer(hud);
            }
            catch (Exception e)
            {
                LogFaultOnce(FaultSite.HudStart, e);
            }
        }

        /// <summary>
        /// True for the renderer's own subtree. A theme attachment draws its chrome and item icons (verbatim, or the
        /// Immersive frame's through their brightness copy), so no recolor pass may touch it.
        /// </summary>
        internal static bool OwnsTransform(Transform transform)
        {
            HotbarRenderer renderer = _instance;
            return renderer != null && transform != null && transform.IsChildOf(renderer.transform);
        }

        /// <summary>
        /// #1882 (R2b): the Hotbar prefab sub-layer while this renderer eases it with HUD opacity (FadePrefabRow, until
        /// ResetPrefabFade), for HUD opacity's rescale of the layer and of what a holder saved for it; null otherwise.
        /// </summary>
        internal static CanvasGroup OpacityLayer =>
            _instance != null && !float.IsNaN(_instance._prefabAlpha) ? GameplayHudHost.PrefabLayerGroup(HudSurface.Hotbar) : null;

        /// <summary>
        /// #1882 (R2b): the plate row's group while Paint shows the row with the stock hotbar group's alpha mirrored into
        /// it (HUD opacity included), for HUD opacity's rescale of the row and of what a holder saved for it; null
        /// otherwise.
        /// </summary>
        internal static CanvasGroup MirroredRowGroup =>
            _instance != null && _instance._rowShown ? _instance._rowGroup : null;

        private static void EnsureRenderer(HUDManager hud)
        {
            if (hud == null)
                return;

            GameplayHudHost host = GameplayHudHost.Ensure(hud);
            if (host == null || host.HotbarLayer == null)
                return;

            HotbarRenderer current = _instance;
            if (current != null)
            {
                if (current._host == host && current._hud == hud)
                {
                    current.Apply(HotbarWriter.Frame);
                    return;
                }

                current.StandDown(true);
            }

            var go = new GameObject(ObjectName, typeof(RectTransform), typeof(CanvasGroup));
            go.transform.SetParent(host.HotbarLayer, false);
            HotbarRenderer renderer = go.AddComponent<HotbarRenderer>();
            _instance = renderer;
            renderer.Initialize(host, hud);
        }

        /// <summary>A vanilla writer ran for the local player: refresh now, so a pulse starts at it.</summary>
        internal static void NotifyWriter(HotbarWriter writer)
        {
            HotbarRenderer renderer = _instance;
            if (renderer == null || !renderer.enabled || !renderer.Engaged)
                return;

            // Called from the vanilla writer postfixes: nothing here may throw into vanilla.
            try
            {
                renderer.Apply(writer);
            }
            catch (Exception e)
            {
                LogFaultOnce(FaultSite.Writer, e);
            }
        }

        internal static bool IsLocalPlayer(PlayerControllerB player)
        {
            return player != null
                && GameNetworkManager.Instance != null
                && player == GameNetworkManager.Instance.localPlayerController;
        }

        private static void TryPatch(Harmony harmony, Type patch)
        {
            try
            {
                harmony.PatchAll(patch);
            }
            catch (Exception e)
            {
                UiPlugin.Log?.LogWarning($"[Y4NGZUI] Hotbar patch {patch.Name} was not applied: {e.Message}");
            }
        }

        // A throw on these paths reaches a vanilla caller or a shared event, and repeats every
        // frame on LateUpdate's: one warning per site per session (CODING_STANDARDS §6).
        private static void LogFaultOnce(FaultSite site, Exception e)
        {
            if ((_faultsLogged & site) != 0)
                return;

            _faultsLogged |= site;
            UiPlugin.Log?.LogWarning(
                $"[Y4NGZUI] Hotbar renderer {site} refresh threw; further failures there are not reported: {e}");
        }

        // HudSurfaceOwnership swallows a listener's exception without a trace, so this one logs its own.
        private static void OnOwnershipChanged()
        {
            try
            {
                HotbarRenderer renderer = _instance;
                if (renderer != null)
                {
                    if (renderer.Engaged)
                        renderer.Apply(HotbarWriter.Frame);
                    return;
                }

                HUDManager hud = HUDManager.Instance;
                if (hud != null && (HotbarSurfaceGate.HotbarOwned || HotbarSurfaceGate.UtilitySlotOwned))
                    EnsureRenderer(hud);
            }
            catch (Exception e)
            {
                LogFaultOnce(FaultSite.Ownership, e);
            }
        }

        // #1523 (H1): the active theme or its renderers changed; Apply re-resolves both theme slots.
        // An idle renderer has nothing bound (a slot binds only while its surface is owned).
        private static void OnThemePackagesChanged()
        {
            try
            {
                HotbarRenderer renderer = _instance;
                if (renderer != null && renderer.Engaged)
                    renderer.Apply(HotbarWriter.Frame);
            }
            catch (Exception e)
            {
                LogFaultOnce(FaultSite.Theme, e);
            }
        }

        private bool Engaged =>
            _vm != null
            && (HotbarSurfaceGate.HotbarOwned
                || HotbarSurfaceGate.UtilitySlotOwned
                || _vm.HotbarDrawn
                || _vm.UtilityDrawn);

        private void Initialize(GameplayHudHost host, HUDManager hud)
        {
            _host = host;
            _hud = hud;
            _canvas = host.SourceCanvas;
            _rect = GetComponent<RectTransform>();
            VanillaHudCanvasHost.Stretch(_rect);
            CanvasGroup group = GetComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;

            _font = BorrowFont(hud);
            _vm = new HotbarViewModel<Sprite>();
            _source = new HudSource(hud);
            _stock = new HudStockObjects(hud);
            _claims = new HotbarStockClaims<GameObject>(SuppressStock, ReleaseStock, HandBackStock);

            Build();
            GameplayHudHost.LayoutChanged += OnLayoutChanged;
            Apply(HotbarWriter.Frame);
        }

        private void LateUpdate()
        {
            if (_vm == null)
                return;
            if (_doomedGroups.Count > 0)
                DestroyDoomedGroups(true);
            if (!Engaged)
                return;

            try
            {
                Apply(HotbarWriter.Frame);
            }
            catch (Exception e)
            {
                LogFaultOnce(FaultSite.Frame, e);
            }
        }

        private void OnDestroy()
        {
            // A successor already built on another host owns the same holder now; releasing every
            // claim under it would hand that renderer's stock objects back under it. StandDown
            // already dropped every claim of ours before that successor could claim anything.
            bool successor = _instance != null && _instance != this;
            if (_instance == this)
                _instance = null;

            GameplayHudHost.LayoutChanged -= OnLayoutChanged;
            // #1523 (H1): the attachments let go of the views before the claims hand the stock back.
            UnbindThemes();
            ReleaseStockClaims(false);
            if (!successor)
                HudSuppressionRegistry.ReleaseAll(SuppressionHolder);
        }

        /// <summary>
        /// Hands the stock back now rather than at the deferred Destroy, so a successor built in the
        /// same frame claims a clean HUD, and stops this component painting before it goes.
        /// </summary>
        private void StandDown(bool immediate)
        {
            if (_instance == this)
                _instance = null;

            GameplayHudHost.LayoutChanged -= OnLayoutChanged;
            // #1523 (H1): the attachments restore the views before the stock hand-back and the destroy.
            UnbindThemes();
            ReleaseStockClaims(immediate);
            // Whatever a release could not reach (a group destroyed with its stock object) goes
            // now, before Ensure lets a successor claim under the same holder.
            HudSuppressionRegistry.ReleaseAll(SuppressionHolder);
            _deadClaimReleased = false;
            enabled = false;
            UnityEngine.Object.Destroy(gameObject);
        }

        private void ReleaseStockClaims(bool immediate)
        {
            if (_claims != null)
                _claims.ReleaseAll();
            DestroyDoomedGroups(immediate);
        }

        private void UnbindThemes()
        {
            _rowTheme.Unbind();
            _utilityTheme.Unbind();
            ResetPrefabFade();
        }

        private void OnLayoutChanged()
        {
            _layoutDirty = true;
        }

        // One refresh: resolve the theme slots (a lost surface's attachment restores its view here,
        // before the hand-back), mirror vanilla, sync the stock claims with ownership (claiming
        // objects a slot mod added, handing back a lost surface), then paint.
        private void Apply(HotbarWriter writer)
        {
            if (_hud == null)
                return;

            bool hotbarOwned = HotbarSurfaceGate.HotbarOwned;
            bool utilityOwned = HotbarSurfaceGate.UtilitySlotOwned;
            SyncTheme(_rowTheme, hotbarOwned, RowThemeRoot());
            SyncTheme(_utilityTheme, utilityOwned, _utilityObject.transform);
            // #1523 (S3): a Hotbar prefab draws the row itself, so the runtime row stays hidden.
            var prefabRow = _rowTheme.Attachment as IHudHotbarView;

            _vm.Refresh(
                _source,
                writer,
                hotbarOwned,
                utilityOwned,
                HotbarContentStyle.Verbatim,
                HotbarContentStyle.Verbatim,
                Time.unscaledTime);
            _claims.Sync(hotbarOwned, utilityOwned, _stock);
            if (_deadClaimReleased)
                PurgeDeadClaims();
            ReassertSuppression();
            Paint(writer, prefabRow);
        }

        // #1523 (H1): a slot binds its view while the surface is owned and re-resolves the theme on a
        // package change (one int compare otherwise); a lost surface unbinds, restoring the view.
        private static void SyncTheme(HudSurfaceSlot slot, bool owned, Transform root)
        {
            if (!owned)
            {
                slot.Unbind();
                return;
            }

            slot.Bind(root);
            slot.SyncIfChanged();
        }

        // A prefab renderer, or the Immersive frame's hotbar in its place, hides the stock view it is
        // bound to, so the Hotbar slot binds vanilla's Inventory element root for it; every other renderer themes the
        // runtime row.
        private Transform RowThemeRoot()
        {
            HudSurfaceRenderer renderer = HudThemePackages.RendererFor(HudSurface.Hotbar);
            if (renderer is HudPrefabRenderer || renderer is VisorFrameRenderer)
            {
                HUDElement inventory = _hud.Inventory;
                CanvasGroup group = inventory != null ? inventory.canvasGroup : null;
                if (group != null)
                    return group.transform;
            }

            return _row;
        }

        // ── Stock suppression (HotbarStockClaims callbacks) ─────────────────────────────────────

        private void SuppressStock(GameObject target)
        {
            if (target == null)
                return;

            int index = FindClaim(target);
            if (index >= 0)
            {
                // The same object in both groups (a slot mod reusing one): one registry claim.
                _stockClaims[index].Count++;
                return;
            }

            CanvasGroup group = target.GetComponent<CanvasGroup>();
            bool added;
            if (group != null)
            {
                if (IsHudElementGroup(group))
                {
                    WarnHudElementGroupOnce(target);
                    return;
                }

                // Released earlier this frame and not destroyed yet: ours again.
                added = _doomedGroups.Remove(group);
            }
            else
            {
                group = target.AddComponent<CanvasGroup>();
                added = true;
            }

            HudSuppressionRegistry.Suppress(group, SuppressionHolder);
            _stockClaims.Add(new StockClaim(target, group, added));
        }

        private void ReleaseStock(GameObject target)
        {
            int index = FindClaim(target);
            if (index < 0)
                return;

            StockClaim claim = _stockClaims[index];
            if (--claim.Count > 0)
                return;

            _stockClaims.RemoveAt(index);
            CanvasGroup group = claim.Group;
            if (group == null)
            {
                // Destroyed with its stock object: the registry's Release refuses a Unity-null
                // group, so its entry under our holder would outlive it. PurgeDeadClaims drops it.
                _deadClaimReleased = true;
                return;
            }

            HudSuppressionRegistry.Release(group, SuppressionHolder);
            if (claim.Added && !HudSuppressionRegistry.IsSuppressed(group))
                _doomedGroups.Add(group);
        }

        // Something that animates a claimed group's alpha (a frame Animator) would show the stock
        // object again; the registry's re-assert is the documented answer, written only on a change.
        private void ReassertSuppression()
        {
            for (int i = 0; i < _stockClaims.Count; i++)
            {
                CanvasGroup group = _stockClaims[i].Group;
                if (group != null && group.alpha != 0f)
                    HudSuppressionRegistry.Suppress(group, SuppressionHolder);
            }
        }

        // The registry compares by reference, yet Release refuses a destroyed group, so the only
        // way to drop a dead entry is the holder-wide release. Every live claim is suppressed again
        // in the same frame, before anything renders, so no stock object shows in between; another
        // holder's claim on a shared group is untouched throughout.
        private void PurgeDeadClaims()
        {
            _deadClaimReleased = false;
            HudSuppressionRegistry.ReleaseAll(SuppressionHolder);
            for (int i = 0; i < _stockClaims.Count; i++)
            {
                CanvasGroup group = _stockClaims[i].Group;
                if (group != null)
                    HudSuppressionRegistry.Suppress(group, SuppressionHolder);
            }
        }

        // #1523 (D2): StockHudHandback.MayTint and the preset tint match Graphics, while the claims
        // hand back GameObjects, so the tint scope is the Graphic on each one (TMP_Text is one).
        // Item icons stay unpainted by the recolor's own artwork guard. Runs only on an owner
        // loss; the scope array is reused while the Graphic count matches.
        private void HandBackStock(object[] handedBack, Action restore)
        {
            int count = 0;
            for (int i = 0; i < handedBack.Length; i++)
            {
                if (GraphicOf(handedBack[i]) != null)
                    count++;
            }

            if (_handBackScope.Length != count)
                _handBackScope = new object[count];
            int next = 0;
            for (int i = 0; i < handedBack.Length && next < count; i++)
            {
                Graphic graphic = GraphicOf(handedBack[i]);
                if (graphic != null)
                    _handBackScope[next++] = graphic;
            }

            try
            {
                StockHudHandback.HandBack(_handBackScope, restore);
            }
            finally
            {
                Array.Clear(_handBackScope, 0, _handBackScope.Length);
            }
        }

        private static Graphic GraphicOf(object target)
        {
            var go = target as GameObject;
            if (go == null)
                return null;

            Graphic graphic = go.GetComponent<Graphic>();
            return graphic != null ? graphic : null;
        }

        // A CanvasGroup we added is destroyed only once its claim is over. Destroy is deferred to the
        // end of the frame, and a re-claim in that frame would find the doomed group again through
        // GetComponent, so wherever a re-claim can follow (LateUpdate, a renderer replaced by
        // Ensure) the destroy is immediate; teardown defers, since nothing re-claims after it and
        // the stock objects may already be going down with their scene.
        private void DestroyDoomedGroups(bool immediate)
        {
            for (int i = 0; i < _doomedGroups.Count; i++)
            {
                CanvasGroup group = _doomedGroups[i];
                if (group == null || HudSuppressionRegistry.IsSuppressed(group))
                    continue;

                if (immediate)
                    UnityEngine.Object.DestroyImmediate(group);
                else
                    UnityEngine.Object.Destroy(group);
            }

            _doomedGroups.Clear();
        }

        private int FindClaim(GameObject target)
        {
            for (int i = 0; i < _stockClaims.Count; i++)
            {
                if (ReferenceEquals(_stockClaims[i].Target, target))
                    return i;
            }

            return -1;
        }

        private bool IsHudElementGroup(CanvasGroup group)
        {
            HUDElement[] elements = _hud != null ? _hud.HUDElements : null;
            if (elements == null)
                return false;

            for (int i = 0; i < elements.Length; i++)
            {
                HUDElement element = elements[i];
                if (element != null && ReferenceEquals(element.canvasGroup, group))
                    return true;
            }

            return false;
        }

        private static void WarnHudElementGroupOnce(GameObject target)
        {
            if (_hudElementGroupWarned)
                return;

            _hudElementGroupWarned = true;
            UiPlugin.Log?.LogWarning(
                $"[Y4NGZUI] Hotbar renderer left '{target.name}' unsuppressed: its CanvasGroup is a "
                + "vanilla HUDElement group, which HUDManager lerps every frame.");
        }

        // ── Painting ───────────────────────────────────────────────────────────────────────────

        private void Paint(HotbarWriter writer, IHudHotbarView prefabRow)
        {
            StyleRow();
            StyleUtility();
            UpdateLayout();

            // #1523 (S3): under a Hotbar prefab the runtime row stays hidden; the selection still steps.
            bool hotbar = _vm.HotbarDrawn && prefabRow == null;
            bool rowWasShown = _rowShown;
            SetShown(_rowObject, hotbar, ref _rowShown);
            // #1882 (R2b): the row's value carries the Inventory factor only while this writes it (MirroredRowGroup).
            if (_rowShown != rowWasShown)
            {
                if (_rowShown)
                    HudOpacity.BeginMirroring(_rowGroup, _hud.Inventory, ref _rowFactor);
                else
                    HudOpacity.EndMirroring(_hud.Inventory, ref _rowFactor);
            }
            if (hotbar)
            {
                int count = _vm.SlotCount;
                if (count != _laidOutCount)
                    LayoutRow(count);
                SetAlpha(_rowGroup, _vm.RowAlpha);
            }

            // #1523 (H1): Select plays before the slots paint, so a theme moves its selection away
            // from the slot it last painted; a frame read only records the selection (HotbarSelectCues).
            HotbarSelectCue cue = _selectCues.Step(
                _vm.HotbarDrawn ? _vm.SelectedIndex : -1, _vm.UtilityDrawn && _vm.Utility.Selected, writer);
            if ((cue & HotbarSelectCue.Row) != 0)
                _rowTheme.PlayCue(HudMotionCue.Select);
            if ((cue & HotbarSelectCue.Utility) != 0)
                _utilityTheme.PlayCue(HudMotionCue.Select);

            if (hotbar)
            {
                int count = _vm.SlotCount;
                for (int i = 0; i < count; i++)
                {
                    HotbarSlotView<Sprite> view = _vm.GetSlot(i);
                    _slots[i].Paint(in view);
                }
            }

            if (prefabRow != null)
            {
                // The prefab's HandsFull replaces the runtime notice; its edge re-primes, so a later
                // takeover starts from what it then reads, not from a stale edge.
                SetShown(_handsFullObject, false, ref _handsFullShown);
                _handsFullCue = default;
                ApplyPrefabRow(prefabRow);
            }
            else
            {
                ResetPrefabFade();
                PaintHandsFull();
            }

            bool utility = _vm.UtilityDrawn;
            SetShown(_utilityObject, utility, ref _utilityShown);
            if (utility)
            {
                PlaceUtility();
                SetAlpha(_utilityGroup, _vm.UtilityAlpha);
                HotbarSlotView<Sprite> view = _vm.Utility;
                _utilitySlot.Paint(in view);
                PaintUtilityKey(view.KeyLabel);
            }

            // #1523 (S3): a theme claim on the runtime utility view (Hairline's hide-only renderer: its
            // Vitals prefab draws the TAB box) is re-asserted after this frame's writers, as the compass
            // claim is, and handed back while the Vitals prefab is not drawing. SetAlpha already skips the
            // claimed group; this answers any other writer. Only a claim: a drawing attachment's Refresh
            // re-fits it, so those keep PlaceUtility's cadence.
            if (_utilityTheme.Attachment is HudPrefabAttachment)
                _utilityTheme.Refresh();
        }

        // #1523 (H1): HANDS FULL plays Show as the notice turns on and Hide as it turns off; the notice
        // goes at once.
        private void PaintHandsFull()
        {
            bool notice = _vm.HandsFullShown;
            int edge = _handsFullCue.Step(notice);
            if (edge < 0)
                _rowTheme.PlayCue(HudMotionCue.Hide);

            SetShown(_handsFullObject, notice, ref _handsFullShown);
            if (_handsFullShown)
            {
                string text = _vm.HandsFullText;
                if (!ReferenceEquals(text, _paintedHandsFull))
                {
                    _paintedHandsFull = text;
                    _handsFull.text = text ?? string.Empty;
                    _rowTheme.Refresh();
                }
            }

            if (edge > 0)
                _rowTheme.PlayCue(HudMotionCue.Show);
        }

        // #1523 (S3): the Hotbar prefab's whole state (HotbarPrefabRow: unlocked slots only), replayed on
        // every refresh right after the stock re-hide (vanilla's PingHUDElement raises the Inventory element
        // again). The Select cue plays once per switch in Paint, never here.
        private void ApplyPrefabRow(IHudHotbarView view)
        {
            _rowTheme.Refresh();
            HotbarPrefabRow.Replay(view, _vm, HotbarUpgradesSlotBridge.UnlockedSlotCount());
            FadePrefabRow();
            // The Immersive frame's hotbar draws on the glass, not under the Hotbar sub-layer: it takes the
            // sub-layer's alpha as faded and held, each slot's charge, rounds or pull for its bar, the provider's throwable
            // slot and key labels, and wakes the row when the held slot's readout (a cell's, or the utility slot's while it
            // is held) or the throwable changes. The pull, spare and throwable only while it owns the readout, read once per
            // paint as the provider reads it.
            if (view is VisorFrameHotbarAttachment frame)
            {
                CanvasGroup layer = GameplayHudHost.PrefabLayerGroup(HudSurface.Hotbar);
                frame.SetAlpha(layer != null ? layer.alpha : _prefabAlpha);
                PlayerControllerB player = GameNetworkManager.Instance != null
                    ? GameNetworkManager.Instance.localPlayerController
                    : null;
                int count = frame.Layout.Count;
                bool readout = HotbarAmmoProvider.OwnsAmmoReadout();
                int selected = _vm.SelectedIndex;
                VisorHotbarGauge selectedGauge = VisorHotbarGauge.None;
                for (int i = 0; i < VisorFrameHotbarModel.MaxSlots; i++)
                {
                    GrabbableObject item = i < count ? SlotItem(player, i) : null;
                    VisorHotbarGauge gauge = i < count ? _gauges.Read(i, item, readout) : VisorHotbarGauge.None;
                    frame.SetSlotGauge(i, gauge, PocketLit(player, i, item));
                    if (i == selected)
                        selectedGauge = gauge;
                }

                if (player != null && player.currentItemSlot == HotbarViewModel<Sprite>.UtilitySlotIndex)
                {
                    selected = HotbarViewModel<Sprite>.UtilitySlotIndex;
                    selectedGauge = _utilityGauge.Read(0, player.ItemOnlySlot, readout: false);
                }

                bool throwShown = _gauges.ReadThrowable(readout, out Sprite throwIcon, out int throwCount, out bool throwHeld);
                frame.SetThrowable(throwShown, throwIcon, throwCount, throwHeld);
                _gauges.ReadKeys(out string reload, out string throwKey);
                frame.SetKeys(reload, throwKey);
                HudIdleFade.ObserveHotbar(selected, in selectedGauge, throwShown, throwCount, throwHeld);
            }
        }

        // The local player's item in slot `slot`, null past the row.
        private static GrabbableObject SlotItem(PlayerControllerB player, int slot)
        {
            GrabbableObject[] slots = player != null ? player.ItemSlots : null;
            return slots != null && (uint)slot < (uint)slots.Length ? slots[slot] : null;
        }

        // The item is the flashlight vanilla keeps lit from the pocket (its charge feeds the battery meter while no battery item
        // is held, PlayerControllerB.LateUpdate) and its slot is not the held one.
        private static bool PocketLit(PlayerControllerB player, int slot, GrabbableObject item) =>
            item != null && player.currentItemSlot != slot && item == player.pocketedFlashlight
            && player.helmetLight != null && player.helmetLight.enabled;

        // #1523 (S3): vanilla dims the Inventory element (PingHUDElement: 1, then 0.13 after 1.5 s;
        // 0.13 while two-handed) and HUDManager.Update lerps its alpha toward that target at 10 per
        // second. Core's claim zeroes the stock target, so the intended one comes from
        // VanillaHudElementAlpha and the same lerp runs here on the prefab's own layer, once a frame
        // whichever refresh comes first.
        private void FadePrefabRow()
        {
            int frame = Time.frameCount;
            if (frame == _prefabAlphaFrame)
                return;
            _prefabAlphaFrame = frame;

            // #1882 (R2b): the layer takes HUD opacity here, once; a change of it takes at once, so the ease never runs
            // from a value that carries the old one. Nothing eased yet: this tick starts the drive, and the layer's alpha
            // and what a hold saved for it while no writer drove it take m from here.
            if (float.IsNaN(_prefabAlpha))
                HudOpacity.BeginCarrying(GameplayHudHost.PrefabLayerGroup(HudSurface.Hotbar));
            _prefabAlpha = HudOpacity.Carry(_prefabAlpha, ref _prefabFactor);
            float target = HudOpacity.Apply(VanillaHudElementAlpha.Intended(_hud.Inventory, 1f));
            float alpha = float.IsNaN(_prefabAlpha)
                ? target
                : Mathf.Lerp(_prefabAlpha, target, VanillaFadeRate * Time.deltaTime);
            if (Mathf.Abs(alpha - target) < FadeSnapEpsilon)
                alpha = target;
            _prefabAlpha = alpha;
            GameplayHudHost.SetPrefabLayerAlpha(HudSurface.Hotbar, alpha);
        }

        // Once no prefab draws the row the layer goes back to opaque, so a later prefab starts clean.
        private void ResetPrefabFade()
        {
            if (float.IsNaN(_prefabAlpha))
                return;
            // #1882 (R2b): the drive ends; the layer's alpha and what a hold saved for it let go of HUD opacity with it.
            HudOpacity.EndCarrying(GameplayHudHost.PrefabLayerGroup(HudSurface.Hotbar));
            _prefabAlpha = float.NaN;
            _prefabAlphaFrame = -1;
            GameplayHudHost.SetPrefabLayerAlpha(HudSurface.Hotbar, 1f);
        }

        // #1523 (T1): the row (slots and HANDS FULL) takes the bare style once, never per frame.
        private void StyleRow()
        {
            if (_rowBare)
                return;
            _rowBare = true;
            for (int i = 0; i < _slots.Count; i++)
                _slots[i].ApplyBare();
            // Not inside the row's group: the row dims to vanilla's 0.13 while two-handed, the
            // notice stays opaque.
            _handsFull.color = Color.white;
        }

        // #1523 (T1): the utility slot and its key take the bare style once. A hide-only claim on the
        // utility view (Hairline) keeps the root suppressed meanwhile: the bare style writes only the
        // key text's color and size and the slot's scale, never the root's alpha or active state.
        private void StyleUtility()
        {
            if (_utilityBare)
                return;
            _utilityBare = true;
            _utilitySlot.ApplyBare();
            StyleBareKey(_utilityKeyText);
        }

        // The ratio is re-read every frame (two reads) because a canvas can settle its scale factor
        // after HUDManager.Start without the screen size changing, which LayoutChanged would miss.
        private void UpdateLayout()
        {
            float ratio = VanillaHudCanvasHost.ReferenceScaleRatio(_canvas);
            float inset = BottomInset();
            if (!_layoutDirty
                && Mathf.Abs(ratio - _ratio) <= RatioEpsilon
                && Mathf.Abs(inset - _bottomInset) <= PlacementEpsilon)
            {
                return;
            }

            _layoutDirty = false;
            _ratio = ratio;
            _bottomInset = inset;
            var scale = new Vector3(ratio, ratio, 1f);

            _row.localScale = scale;
            _row.anchoredPosition = new Vector2(0f, (RowBottom + inset) * ratio);

            RectTransform handsFull = _handsFull.rectTransform;
            handsFull.localScale = scale;
            handsFull.anchoredPosition = new Vector2(0f, (HandsFullCentre + inset) * ratio);
            _handsFull.fontSize = HandsFullFontSize();

            _utilityAnchor.localScale = scale;
            _utilityKey.localScale = scale;
            _placementStale = true;
            // #1523 (H1): a theme fits its strokes to the new scale.
            _rowTheme.Refresh();
        }

        private void LayoutRow(int count)
        {
            while (_slots.Count < count)
            {
                var widget = new SlotWidget(_row, "Slot", new Vector2(0.5f, 0f), true, _font);
                if (_rowBare)
                    widget.ApplyBare();
                _slots.Add(widget);
            }

            float middle = (count - 1) * 0.5f;
            for (int i = 0; i < _slots.Count; i++)
            {
                SlotWidget widget = _slots[i];
                bool used = i < count;
                widget.SetActive(used);
                if (used)
                    widget.Rect.anchoredPosition = new Vector2((i - middle) * SlotPitch, SlotSize * 0.5f);
            }

            _row.sizeDelta = new Vector2(count > 0 ? (count - 1) * SlotPitch + SlotSize : 0f, SlotSize);
            _laidOutCount = count;
            // #1523 (H1): a theme dresses slots the pool just grew and re-reads the layout.
            _rowTheme.Refresh();
        }

        // D3: the utility widget sits where the stock frame renders, measured every frame it is
        // drawn and written only when it moved.
        private void PlaceUtility()
        {
            bool slotPlaced = false;
            Image frame = _hud.itemOnlySlotIconFrame;
            if (frame != null && Measure(frame.rectTransform, out Vector2 centre, out Vector2 size)
                && (_placementStale || !_utilityPlaced || Moved(centre, _utilityCentre) || Moved(size, _utilitySize)))
            {
                _utilityPlaced = true;
                _utilityCentre = centre;
                _utilitySize = size;
                _utilityAnchor.anchoredPosition = centre;
                _utilitySlot.Rect.sizeDelta = size / _ratio;
                slotPlaced = true;
            }

            _utilitySlot.SetActive(_utilityPlaced);

            TextMeshProUGUI key = _hud.utilitySlotKeyText;
            if (key != null && Measure(key.rectTransform, out Vector2 keyCentre, out Vector2 keySize)
                && (_placementStale || !_utilityKeyPlaced || Moved(keyCentre, _utilityKeyCentre) || Moved(keySize, _utilityKeySize)))
            {
                _utilityKeyPlaced = true;
                _utilityKeyCentre = keyCentre;
                _utilityKeySize = keySize;
                _utilityKey.anchoredPosition = keyCentre;
                _utilityKey.sizeDelta = keySize / _ratio;
            }

            _placementStale = false;
            if (slotPlaced)
                _utilityTheme.Refresh();
        }

        private void PaintUtilityKey(string label)
        {
            bool hasLabel = !string.IsNullOrEmpty(label);
            if (!ReferenceEquals(label, _paintedUtilityKey))
            {
                _paintedUtilityKey = label;
                if (hasLabel)
                    _utilityKeyText.text = label;
            }

            SetShown(_utilityKeyObject, _utilityKeyPlaced && hasLabel, ref _utilityKeyShown);
        }

        // The ChatCoverage/StatusTextCoverage Accumulate pattern (world corners into our space),
        // with the source's own localScale left out so vanilla's selection enlarge on the stock
        // frame can never resize ours.
        private bool Measure(RectTransform source, out Vector2 centre, out Vector2 size)
        {
            Rect local = source.rect;
            Transform parent = source.parent;
            Vector3 position = source.localPosition;
            Quaternion rotation = source.localRotation;
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i < 4; i++)
            {
                var corner = new Vector3(i < 2 ? local.xMin : local.xMax, (i & 1) == 0 ? local.yMin : local.yMax, 0f);
                Vector3 inParent = position + rotation * corner;
                Vector3 world = parent != null ? parent.TransformPoint(inParent) : inParent;
                Vector2 point = _rect.InverseTransformPoint(world);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }

            centre = (min + max) * 0.5f;
            size = max - min;
            return size.x > 0f && size.y > 0f;
        }

        // The stock notice's rendered size, in the authored units of our ratio-scaled label.
        private float HandsFullFontSize()
        {
            TextMeshProUGUI stock = _hud != null ? _hud.holdingTwoHandedItem : null;
            float ours = _handsFull.rectTransform.lossyScale.y;
            if (stock == null || ours <= 0.0001f)
                return HandsFullFallbackFontSize;

            float rendered = stock.fontSize * stock.rectTransform.lossyScale.y;
            return rendered > 0f ? rendered / ours : HandsFullFallbackFontSize;
        }

        private static float BottomInset()
        {
            float pixelsPerUnit = Screen.height / VanillaHudCanvasHost.ReferenceHeight;
            return pixelsPerUnit > 0f ? Screen.safeArea.yMin / pixelsPerUnit : 0f;
        }

        private static bool Moved(Vector2 a, Vector2 b)
        {
            return Mathf.Abs(a.x - b.x) > PlacementEpsilon || Mathf.Abs(a.y - b.y) > PlacementEpsilon;
        }

        private static void SetShown(GameObject target, bool shown, ref bool current)
        {
            if (shown == current)
                return;
            current = shown;
            target.SetActive(shown);
        }

        // Another module may hide our groups through the registry (MonitorTakeover suppresses every
        // CanvasGroup under the HUD canvas, then restores its own first-observer alpha), so a
        // suppressed group is left to its holders and the live alpha, never a cache, is compared.
        private static void SetAlpha(CanvasGroup group, float alpha)
        {
            if (group.alpha == alpha || HudSuppressionRegistry.IsSuppressed(group))
                return;
            group.alpha = alpha;
        }

        // ── Construction ───────────────────────────────────────────────────────────────────────

        private void Build()
        {
            // Draw order is sibling order: the row, the utility slot, then HANDS FULL over the row.
            _row = CreateRect(_rect, "Row");
            _row.anchorMin = new Vector2(0.5f, 0f);
            _row.anchorMax = new Vector2(0.5f, 0f);
            _row.pivot = new Vector2(0.5f, 0f);
            _rowObject = _row.gameObject;
            _rowGroup = AddGroup(_rowObject);

            RectTransform utility = CreateRect(_rect, "Utility");
            Stretch(utility, 0f);
            _utilityObject = utility.gameObject;
            _utilityGroup = AddGroup(_utilityObject);
            _utilityAnchor = CreateRect(utility, "SlotAnchor");
            _utilitySlot = new SlotWidget(_utilityAnchor, "Slot", new Vector2(0.5f, 0.5f), false, _font);
            _utilityKey = CreateRect(utility, "Key");
            _utilityKeyText = CreateText(_utilityKey, "Label", _font, TextAlignmentOptions.Center);
            Stretch(_utilityKeyText.rectTransform, 0f);
            _utilityKeyObject = _utilityKey.gameObject;
            _utilityKeyObject.SetActive(false);

            _handsFull = CreateText(_rect, "HandsFull", _font, TextAlignmentOptions.Center);
            RectTransform handsFull = _handsFull.rectTransform;
            handsFull.anchorMin = new Vector2(0.5f, 0f);
            handsFull.anchorMax = new Vector2(0.5f, 0f);
            handsFull.pivot = new Vector2(0.5f, 0.5f);
            handsFull.sizeDelta = new Vector2(HandsFullWidth, HandsFullHeight);

            _rowObject.SetActive(false);
            _utilityObject.SetActive(false);
            _handsFullObject = _handsFull.gameObject;
            _handsFullObject.SetActive(false);
        }

        // The vanilla clock font, else the weight counter's.
        private static TMP_FontAsset BorrowFont(HUDManager hud)
        {
            if (hud.clockNumber != null && hud.clockNumber.font != null)
                return hud.clockNumber.font;
            return hud.weightCounter != null ? hud.weightCounter.font : null;
        }

        private static RectTransform CreateRect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            return rect;
        }

        private static Image CreateImage(Transform parent, string name)
        {
            RectTransform rect = CreateRect(parent, name);
            var image = rect.gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            return image;
        }

        private static TextMeshProUGUI CreateText(Transform parent, string name, TMP_FontAsset font, TextAlignmentOptions alignment)
        {
            RectTransform rect = CreateRect(parent, name);
            var tmp = rect.gameObject.AddComponent<TextMeshProUGUI>();
            tmp.text = string.Empty;
            tmp.alignment = alignment;
            tmp.enableWordWrapping = false;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            if (font != null)
                tmp.font = font;
            return tmp;
        }

        private static CanvasGroup AddGroup(GameObject target)
        {
            var group = target.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
            return group;
        }

        private static void Stretch(RectTransform rect, float inset)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(inset, inset);
            rect.offsetMax = new Vector2(-inset, -inset);
        }

        // #1523 (T1): the unthemed key label, white at the authored key size.
        private static void StyleBareKey(TextMeshProUGUI label)
        {
            label.color = Color.white;
            label.fontSize = KeyFontSize;
        }

        /// <summary>The entry points whose failures are each reported once (see LogFaultOnce).</summary>
        [Flags]
        private enum FaultSite
        {
            HudStart = 1,
            Writer = 2,
            Ownership = 4,
            Frame = 16,
            Theme = 32,
        }

        /// <summary>One stock object we hide, and whether the CanvasGroup hiding it is one we added.</summary>
        private sealed class StockClaim
        {
            internal readonly GameObject Target;
            internal readonly CanvasGroup Group;
            internal readonly bool Added;
            internal int Count = 1;

            internal StockClaim(GameObject target, CanvasGroup group, bool added)
            {
                Target = target;
                Group = group;
                Added = added;
            }
        }

        /// <summary>
        /// One drawn slot: the item icon and, on the main row, the key number. Pooled, never rebuilt;
        /// <see cref="Paint"/> writes only what changed since the last paint. The slot draws no chrome
        /// of its own (#1523 T1).
        /// </summary>
        private sealed class SlotWidget
        {
            internal readonly RectTransform Rect;
            private readonly GameObject _object;
            private readonly Image _icon;
            private readonly RectTransform _key;
            private readonly GameObject _keyObject;
            private readonly TextMeshProUGUI _keyText;

            private bool _active = true;

            private bool _occupied;
            private Sprite _sprite;
            private Color _iconColor;
            private float _scale = 1f;
            private string _keyLabel;
            private bool _keyShown;

            internal SlotWidget(Transform parent, string name, Vector2 anchor, bool keyNumber, TMP_FontAsset font)
            {
                Rect = CreateRect(parent, name);
                Rect.anchorMin = anchor;
                Rect.anchorMax = anchor;
                Rect.sizeDelta = new Vector2(SlotSize, SlotSize);
                _object = Rect.gameObject;

                // D2: the stock icon's sprite and color, never a recolor, material or effect.
                _icon = CreateImage(Rect, "Icon");
                Stretch(_icon.rectTransform, IconInset);
                _icon.preserveAspect = true;
                _icon.enabled = false;

                if (!keyNumber)
                    return;

                _key = CreateRect(Rect, "Key");
                _key.anchorMin = new Vector2(0f, 1f);
                _key.anchorMax = new Vector2(0f, 1f);
                _key.pivot = new Vector2(0f, 1f);
                _key.anchoredPosition = new Vector2(KeyInset, -KeyInset);
                _key.sizeDelta = new Vector2(KeyCapSize, KeyCapSize);
                _keyObject = _key.gameObject;
                _keyText = CreateText(_key, "Label", font, TextAlignmentOptions.Center);
                Stretch(_keyText.rectTransform, 0f);
                _keyObject.SetActive(false);
            }

            internal void SetActive(bool active)
            {
                if (active == _active)
                    return;
                _active = active;
                _object.SetActive(active);
            }

            // #1523 (T1): unthemed, the key label is white at the authored key size and the next
            // paint rewrites the scale.
            internal void ApplyBare()
            {
                if (_keyText != null)
                    StyleBareKey(_keyText);
                _scale = -1f;
            }

            internal void Paint(in HotbarSlotView<Sprite> view)
            {
                if (_occupied != view.Occupied)
                {
                    _occupied = view.Occupied;
                    _icon.enabled = view.Occupied;
                }

                if (view.Occupied)
                {
                    if (!ReferenceEquals(_sprite, view.Sprite))
                    {
                        _sprite = view.Sprite;
                        _icon.sprite = view.Sprite;
                    }

                    if (_iconColor != view.IconColor)
                    {
                        _iconColor = view.IconColor;
                        _icon.color = view.IconColor;
                    }
                }

                float scale = 1f + PulseScaleGain * view.Pulse;

                if (scale != _scale)
                {
                    _scale = scale;
                    Rect.localScale = new Vector3(scale, scale, 1f);
                }

                if (_keyObject == null || ReferenceEquals(view.KeyLabel, _keyLabel))
                    return;

                _keyLabel = view.KeyLabel;
                bool shown = _keyLabel != null;
                if (shown)
                    _keyText.text = _keyLabel;
                if (shown != _keyShown)
                {
                    _keyShown = shown;
                    _keyObject.SetActive(shown);
                }
            }
        }

        /// <summary>The live HUD as the view-model reads it. Nothing is cached: every read is today's field.</summary>
        private sealed class HudSource : IHotbarSource<Sprite>
        {
            private readonly HUDManager _hud;

            internal HudSource(HUDManager hud)
            {
                _hud = hud;
            }

            public int SlotCount
            {
                get
                {
                    Image[] frames = _hud.itemSlotIconFrames;
                    return frames != null ? frames.Length : 0;
                }
            }

            public bool IsSlotIconShown(int slot)
            {
                Image icon = Icon(slot);
                return icon != null && icon.enabled && icon.sprite != null;
            }

            public Sprite GetSlotSprite(int slot)
            {
                Image icon = Icon(slot);
                return icon != null ? icon.sprite : null;
            }

            public Color GetSlotIconColor(int slot)
            {
                Image icon = Icon(slot);
                return icon != null ? icon.color : Color.clear;
            }

            public int SelectedSlot
            {
                get
                {
                    PlayerControllerB player = GameNetworkManager.Instance != null
                        ? GameNetworkManager.Instance.localPlayerController
                        : null;
                    return player != null ? player.currentItemSlot : -1;
                }
            }

            public bool IsUtilityIconShown
            {
                get
                {
                    Image icon = _hud.itemOnlySlotIcon;
                    return icon != null && icon.enabled && icon.sprite != null;
                }
            }

            public Sprite UtilitySprite
            {
                get
                {
                    Image icon = _hud.itemOnlySlotIcon;
                    return icon != null ? icon.sprite : null;
                }
            }

            public Color UtilityIconColor
            {
                get
                {
                    Image icon = _hud.itemOnlySlotIcon;
                    return icon != null ? icon.color : Color.clear;
                }
            }

            public string UtilityKeyText
            {
                get
                {
                    TextMeshProUGUI key = _hud.utilitySlotKeyText;
                    return key != null ? key.text : null;
                }
            }

            public bool IsHandsFull
            {
                get
                {
                    TextMeshProUGUI notice = _hud.holdingTwoHandedItem;
                    return notice != null && notice.enabled;
                }
            }

            public string HandsFullText
            {
                get
                {
                    TextMeshProUGUI notice = _hud.holdingTwoHandedItem;
                    return notice != null ? notice.text : null;
                }
            }

            // #1560 (U2): the row sits under the host root, whose turret dim already covers it.
            public float InventoryAlpha => HudHideHolds.MirroredStockAlpha(_hud.Inventory);

            private Image Icon(int slot)
            {
                Image[] icons = _hud.itemSlotIcons;
                return icons != null && (uint)slot < (uint)icons.Length ? icons[slot] : null;
            }
        }

        /// <summary>
        /// The stock objects each surface hides, read live so a replaced or extended slot array is
        /// claimed (and the old one released) on the next sync. Destroyed objects read as null.
        /// </summary>
        private sealed class HudStockObjects : IHotbarStockObjects<GameObject>
        {
            private readonly HUDManager _hud;

            internal HudStockObjects(HUDManager hud)
            {
                _hud = hud;
            }

            // Frames, then icons, then HANDS FULL.
            public int MainCount => Length(_hud.itemSlotIconFrames) + Length(_hud.itemSlotIcons) + 1;

            public GameObject GetMain(int index)
            {
                Image[] frames = _hud.itemSlotIconFrames;
                int frameCount = Length(frames);
                if (index < frameCount)
                    return ObjectOf(frames[index]);

                index -= frameCount;
                Image[] icons = _hud.itemSlotIcons;
                int iconCount = Length(icons);
                if (index < iconCount)
                    return ObjectOf(icons[index]);

                return index == iconCount ? ObjectOf(_hud.holdingTwoHandedItem) : null;
            }

            // The utility frame, icon and key text.
            public int UtilityCount => 3;

            public GameObject GetUtility(int index)
            {
                switch (index)
                {
                    case 0:
                        return ObjectOf(_hud.itemOnlySlotIconFrame);
                    case 1:
                        return ObjectOf(_hud.itemOnlySlotIcon);
                    case 2:
                        return ObjectOf(_hud.utilitySlotKeyText);
                    default:
                        return null;
                }
            }

            private static int Length(Image[] array)
            {
                return array != null ? array.Length : 0;
            }

            private static GameObject ObjectOf(Component component)
            {
                return component != null ? component.gameObject : null;
            }
        }
    }
}
