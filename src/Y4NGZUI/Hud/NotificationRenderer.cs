using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

using Y4NGZCompany.Experience.UITheme;
using VanillaHudCanvasHost = Y4NGZ.Compatibility.VanillaHudCanvasHost;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (S4): draws the vanilla tips, global announcements and status text as queued cards
    /// while Y4NGZUI owns <see cref="HudSurface.Notifications"/>. Vanilla keeps writing (no
    /// prefix anywhere): the writer postfixes in <c>NotificationWriterPatches</c> feed
    /// <see cref="NotificationIntake{T}"/>, which accepts a tip only when vanilla's own
    /// <c>CanTipDisplay</c> did, and this component paints what <see cref="NotificationQueue"/>
    /// holds. Three independent lanes keep one writer from starving another: Tip and Global under
    /// <see cref="GameplayHudHost.CenterAlertLayer"/>, Status under
    /// <see cref="GameplayHudHost.EdgeAlertLayer"/>, each inside the footprint of the stock object
    /// it replaces.
    ///
    /// <para><b>Stock suppression.</b> While the surface is owned the three stock objects are
    /// hidden through <see cref="NotificationStockClaims{T}"/>: the tip and global panels' own
    /// <c>CanvasGroup</c>, and one added to <c>StatusEffectText</c>, suppressed in
    /// <see cref="HudSuppressionRegistry"/> under <see cref="SuppressionHolder"/>. Never a vanilla
    /// <c>HUDElement</c> group (vanilla lerps those every frame; <c>PlayerInfo</c> is shared). A
    /// lane whose writer could not be patched keeps its stock object unclaimed. Losing the surface
    /// clears the queue and hands the objects back through <see cref="StockHudHandback"/> in the
    /// same call, mid-notice included.</para>
    ///
    /// <para><b>Theme (#1523 H2).</b> One <see cref="HudSurfaceSlot"/> for
    /// <see cref="HudSurface.Notifications"/> binds this component's root while the surface is owned
    /// and unbinds before a loss hands the stock back.
    /// #1523 (T2): unthemed (no renderer, or one that failed to attach) the cards draw no chrome of
    /// their own: white texts as authored at the layout sizes, every lane opaque. #1523 (S10): an
    /// attachment that is an <see cref="IHudNotificationView"/> (Hairline's prefab) is fed by
    /// <see cref="NotificationPrefabReplay"/> instead, and the legacy lanes stay hidden while it is bound.</para>
    ///
    /// <para>Client-local presentation: the writers run on every peer (global announcements from
    /// the HUD RPC bodies), nothing here replicates, and a late joiner starts with an empty
    /// queue.</para>
    /// </summary>
    internal sealed class NotificationRenderer : MonoBehaviour
    {
        /// <summary>This module's registry holder. One per module, never shared.</summary>
        internal const string SuppressionHolder = "y4ngzui-notifications";

        private const string ObjectName = "Y4NGZ_NotificationRenderer";
        private const string StatusLaneName = "Y4NGZ_NotificationStatusLane";

        // Lane footprints in 1080 units, Unity y-up, from the stock objects at 1920x1080 (S4
        // contract lane table). Tip and Global hang off the canvas centre like the stock panels,
        // Status off the top-left corner like StatusEffectText, so 21:9 keeps vanilla's anchoring.
        // Each origin is the footprint corner the lane's pivot sits on.
        private static readonly Vector2 CentreAnchor = new Vector2(0.5f, 0.5f);
        private static readonly Vector2 TopLeft = new Vector2(0f, 1f);
        private static readonly Vector2 BottomLeft = Vector2.zero;
        private static readonly Vector2 TipOrigin = new Vector2(203f, -259f);
        private static readonly Vector2 TipSize = new Vector2(614f, 178f);
        private static readonly Vector2 GlobalOrigin = new Vector2(-280f, -304f);
        private static readonly Vector2 GlobalSize = new Vector2(580f, 80f);
        private static readonly Vector2 StatusOrigin = new Vector2(397f, -156f);
        private static readonly Vector2 StatusSize = new Vector2(378f, 107f);

        // Card stacks, newest nearest the lane's anchor edge, each stack exactly its footprint:
        // Tip (bottom-up) 106 + 4 + 32 + 4 + 32 = 178, so it never grows past the stock panel's top
        // (y 621 at 1080p); Global (bottom-up) 3 x 24 + 2 x 4 = 80; Status (top-down)
        // 71 + 2 + 16 + 2 + 16 = 107.
        private static readonly CardLayout TipExpanded = CardLayout.Expanded(106f, 10f, 6f, 28f, 22f, 38f, 6f, 17f, 11f);
        private static readonly CardLayout TipStrip = CardLayout.Line(32f, 10f, 18f);
        private static readonly CardLayout GlobalRow = CardLayout.Line(24f, 10f, 18f);
        private static readonly CardLayout StatusExpanded = CardLayout.Expanded(71f, 8f, 4f, 24f, 20f, 30f, 4f, 15f, 10f);
        private static readonly CardLayout StatusStrip = CardLayout.Line(16f, 8f, 12f);
        private const float TipGap = 4f;
        private const float GlobalGap = 4f;
        private const float StatusGap = 2f;

        private const float BadgeWidth = 44f;
        private const float BadgeGap = 4f;

        private const float RatioEpsilon = 0.0005f;

        // "+1".."+16", built once; index 0 is unused (no badge).
        private static readonly string[] OverflowLabels = BuildOverflowLabels();

        // Scaled time: the vanilla clips the durations come from run on the Animator's scaled clock.
        private static readonly Func<float> Clock = ReadClock;

        // Created once: OwnsTransform runs inside the polish passes, per graphic.
        private static readonly Func<Transform, Transform> ParentOf = t => t.parent;

        private static NotificationRenderer _instance;
        private static Harmony _patchedBy;
        private static bool _subscribed;
        // False when the tip lane hands tips to the stock panel: CanTipDisplay unresolved or not
        // patched, or an original DisplayTip ran with no observed CanTipDisplay answer (the
        // observer is not in its call path: inlined, or rewritten by another mod), after which no
        // tip could ever be accepted. Kept for the rest of the process; each new intake inherits it.
        private static bool _tipLaneLive;
        private static bool _globalLaneLive;
        private static bool _statusLaneLive;
        private static bool _hudElementGroupWarned;
        private static FaultSite _faultsLogged;

        private readonly List<StockClaim> _stockClaims = new List<StockClaim>(3);
        private readonly List<CanvasGroup> _doomedGroups = new List<CanvasGroup>(3);
        private readonly List<Graphic> _graphicBuffer = new List<Graphic>(8);
        private readonly List<Graphic> _handBackGraphics = new List<Graphic>(8);

        // A release met a destroyed group this sync; see PurgeDeadClaims.
        private bool _deadClaimReleased;
        private object[] _handBackScope = Array.Empty<object>();

        private GameplayHudHost _host;
        private HUDManager _hud;
        private Canvas _canvas;
        private NotificationIntake<GameObject> _intake;

        private LaneView _tipLane;
        private LaneView _globalLane;
        private LaneView _statusLane;
        private GameObject _statusLaneObject;
        // #1882 (R2b): whether Paint's plate branch writes the status lane's alpha (a mirror of PlayerInfo's group), and
        // the PlayerInfo factor the lane's value carried when it last stopped (1 before its first write), for the lane's
        // alpha and what a hold saved for it (HudOpacity.BeginMirroring).
        private bool _statusMirrored;
        private float _statusFactor = HudOpacity.Max;

        // What is on screen, so a paint writes a Unity property only when its value changes.
        private bool _styledBare;
        private int _paintedVersion = -1;
        private bool _repaint = true;
        private bool _layoutDirty = true;
        private float _ratio = 1f;
        private bool _anyShown;

        // #1523 (H2): the Notifications theme slot, bound to this root on the edge where the surface
        // becomes ours and unbound on the edge where it stops being ours.
        private readonly NotificationThemeBinding _theme = new NotificationThemeBinding(HudSurface.Notifications);
        private readonly NotificationPrefabReplay _prefab = new NotificationPrefabReplay(HudNotificationPrefabRenderer.HideFallbackSeconds);

        /// <summary>
        /// Applies the notification patches once per Harmony owner and subscribes the ownership and
        /// theme-package listeners. Subscribing resolves nothing; ownership is first read at
        /// HUDManager.Start.
        /// </summary>
        internal static void Install(Harmony harmony)
        {
            if (harmony != null && !ReferenceEquals(_patchedBy, harmony))
            {
                _patchedBy = harmony;
                TryPatch(harmony, typeof(NotificationHudStartPatch));

                // The DisplayTip patch also carries the stock tip tint, so it is applied even when
                // the policy observer cannot be. Without the observer no tip is ever accepted into
                // the queue, so the tip lane leaves the stock panel unclaimed: tips stay stock.
                bool tipPolicy = NotificationCanTipDisplayPatch.Target != null;
                if (tipPolicy)
                    tipPolicy = TryPatch(harmony, typeof(NotificationCanTipDisplayPatch));
                else
                    WarnMissingTarget("CanTipDisplay(bool, bool, string)", "Tips");
                bool tipWriter = TryPatch(harmony, typeof(NotificationDisplayTipPatch));
                _tipLaneLive = tipPolicy && tipWriter;

                bool global = NotificationDisplayGlobalNotificationPatch.Target != null;
                if (global)
                    global = TryPatch(harmony, typeof(NotificationDisplayGlobalNotificationPatch));
                else
                    WarnMissingTarget("DisplayGlobalNotification(string)", "Announcements");
                _globalLaneLive = global;

                _statusLaneLive = TryPatch(harmony, typeof(NotificationDisplayStatusEffectPatch));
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

            NotificationRenderer renderer = _instance;
            _instance = null;
            if (renderer != null)
                renderer.StandDown(false);

            HudSuppressionRegistry.ReleaseAll(SuppressionHolder);
        }

        /// <summary>
        /// Builds the renderer for a started HUD, or refreshes the live one on the same host. It
        /// lives for the scene whether or not the surface is owned; idle it costs one check a frame.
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
        /// True for a card's subtree: the tip and global lanes under this component's own root on
        /// <see cref="GameplayHudHost.CenterAlertLayer"/>, the status lane on
        /// <see cref="GameplayHudHost.EdgeAlertLayer"/>. #1523 (S4): the cards paint their own texts
        /// (and, H2, a theme its chrome inside the same subtrees), so no polish pass may recolor them.
        /// </summary>
        internal static bool OwnsTransform(Transform transform)
        {
            NotificationRenderer renderer = _instance;
            if (renderer == null || transform == null)
                return false;

            GameObject statusLane = renderer._statusLaneObject;
            Transform statusRoot = statusLane != null ? statusLane.transform : null;
            return NotificationSubtree.Contains(transform, renderer.transform, statusRoot, ParentOf);
        }

        /// <summary>
        /// #1882 (R2b): the plate status lane's group while Paint mirrors the stock PlayerInfo group's alpha (HUD opacity
        /// included) into it, that is from its plate branch until a Notifications prefab draws the lanes, for HUD
        /// opacity's rescale of the lane and of what a holder saved for it; null otherwise.
        /// </summary>
        internal static CanvasGroup MirroredStatusLaneGroup
        {
            get
            {
                NotificationRenderer renderer = _instance;
                return renderer != null && renderer._statusLane != null && renderer._statusMirrored
                    ? renderer._statusLane.Group
                    : null;
            }
        }

        /// <summary>
        /// #1882 (R2b): the Notifications prefab's Statuses lane while this renderer's replay eases it with HUD opacity
        /// (a view is bound), for HUD opacity's rescale of the lane and of what a holder saved for it; null otherwise.
        /// </summary>
        internal static CanvasGroup OpacityStatusLane
        {
            get
            {
                NotificationRenderer renderer = _instance;
                if (renderer == null || !renderer._prefab.Bound)
                    return null;
                Transform instance = GameplayHudHost.PrefabInstance(HudSurface.Notifications);
                Transform lane = instance != null ? instance.Find(HudPrefabContract.NotificationPath.Statuses) : null;
                return lane != null ? lane.GetComponent<CanvasGroup>() : null;
            }
        }

        /// <summary>
        /// Session boundary (disconnect): drops every queued card and hides the lanes now. Ownership
        /// and the stock claims are untouched; the next owned writer starts a fresh queue.
        /// </summary>
        internal static void ResetForSession()
        {
            NotificationRenderer renderer = _instance;
            if (renderer == null || renderer._intake == null)
                return;

            renderer._intake.ResetSession();
            renderer.HideCards();
            renderer._prefab.Replay(renderer._theme.Slot.Attachment as IHudNotificationView, renderer._intake.Queue, renderer.PlayerInfoTarget());
        }

        // ── Writer entry points (NotificationWriterPatches) ────────────────────────────────────

        internal static void ObserveTipPolicy(bool accepted)
        {
            NotificationRenderer renderer = _instance;
            if (renderer != null && renderer._intake != null)
                renderer._intake.ObserveTipPolicy(accepted);
        }

        internal static void OnTip(string header, string body, bool isWarning, bool originalRan)
        {
            NotificationRenderer renderer = _instance;
            if (renderer == null || renderer._intake == null)
                return;

            // Called from the vanilla writer postfixes: nothing here may throw into vanilla.
            try
            {
                NotificationIntake<GameObject> intake = renderer._intake;
                int unobserved = intake.UnobservedTipCount;
                intake.OnTip(header, body, isWarning, originalRan);
                if (intake.UnobservedTipCount != unobserved && _tipLaneLive)
                {
                    // Tips go stock only, never both: the intake drops its tip cards now, and the
                    // next sync passes no tip panel, so the claims hand it back this frame.
                    _tipLaneLive = false;
                    intake.TipLaneLive = false;
                    UiPlugin.Log?.LogWarning(
                        "[Y4NGZUI] HUDManager.DisplayTip ran without its CanTipDisplay check being observed; "
                        + "Tips stay on the stock panel while Y4NGZUI owns Notifications.");
                }
            }
            catch (Exception e)
            {
                LogFaultOnce(FaultSite.Writer, e);
            }
        }

        internal static void OnGlobal(string text)
        {
            NotificationRenderer renderer = _instance;
            if (renderer == null || renderer._intake == null)
                return;

            try
            {
                renderer._intake.OnGlobal(text);
            }
            catch (Exception e)
            {
                LogFaultOnce(FaultSite.Writer, e);
            }
        }

        internal static void OnStatus(string text)
        {
            NotificationRenderer renderer = _instance;
            if (renderer == null || renderer._intake == null)
                return;

            try
            {
                renderer._intake.OnStatus(text);
            }
            catch (Exception e)
            {
                LogFaultOnce(FaultSite.Writer, e);
            }
        }

        private static void EnsureRenderer(HUDManager hud)
        {
            if (hud == null)
                return;

            GameplayHudHost host = GameplayHudHost.Ensure(hud);
            if (host == null || host.CenterAlertLayer == null || host.EdgeAlertLayer == null)
                return;

            NotificationRenderer current = _instance;
            if (current != null)
            {
                if (current._host == host && current._hud == hud)
                {
                    current.Apply();
                    return;
                }

                current.StandDown(true);
            }

            var go = new GameObject(ObjectName, typeof(RectTransform), typeof(CanvasGroup));
            go.transform.SetParent(host.CenterAlertLayer, false);
            NotificationRenderer renderer = go.AddComponent<NotificationRenderer>();
            _instance = renderer;
            renderer.Initialize(host, hud);
        }

        private static bool TryPatch(Harmony harmony, Type patch)
        {
            try
            {
                harmony.PatchAll(patch);
                return true;
            }
            catch (Exception e)
            {
                UiPlugin.Log?.LogWarning($"[Y4NGZUI] Notification patch {patch.Name} was not applied: {e.Message}");
                return false;
            }
        }

        private static void WarnMissingTarget(string method, string lane)
        {
            UiPlugin.Log?.LogWarning(
                $"[Y4NGZUI] HUDManager.{method} was not found; {lane} stay on the stock panel while "
                + "Y4NGZUI owns Notifications.");
        }

        // A throw on these paths reaches a vanilla caller or a shared event, and repeats every
        // frame on LateUpdate's: one warning per site per session (CODING_STANDARDS §6).
        private static void LogFaultOnce(FaultSite site, Exception e)
        {
            if ((_faultsLogged & site) != 0)
                return;

            _faultsLogged |= site;
            UiPlugin.Log?.LogWarning(
                $"[Y4NGZUI] Notification renderer {site} refresh threw; further failures there are not reported: {e}");
        }

        // HudSurfaceOwnership swallows a listener's exception without a trace, so this one logs its own.
        private static void OnOwnershipChanged()
        {
            try
            {
                NotificationRenderer renderer = _instance;
                if (renderer != null)
                {
                    // Engaged covers a loss: the intake still reads Owned, so the hand-back runs here.
                    if (renderer.Engaged)
                        renderer.Apply();
                    return;
                }

                HUDManager hud = HUDManager.Instance;
                if (hud != null && StatusTextCoverageGate.NotificationQueueActive)
                    EnsureRenderer(hud);
            }
            catch (Exception e)
            {
                LogFaultOnce(FaultSite.Ownership, e);
            }
        }

        // #1523 (H2): the active theme or its renderers changed: the bound slot re-resolves here, never
        // per frame, and the paint follows. An unowned renderer has nothing bound and resolves nothing.
        private static void OnThemePackagesChanged()
        {
            try
            {
                NotificationRenderer renderer = _instance;
                if (renderer == null)
                    return;

                renderer._theme.SyncIfBound();
                if (renderer.Engaged)
                    renderer.Apply();
            }
            catch (Exception e)
            {
                LogFaultOnce(FaultSite.Theme, e);
            }
        }

        private static float ReadClock()
        {
            return Time.time;
        }

        private static string[] BuildOverflowLabels()
        {
            var labels = new string[17];
            for (int i = 1; i < labels.Length; i++)
                labels[i] = "+" + i;
            return labels;
        }

        private bool Engaged =>
            _intake != null
            && (StatusTextCoverageGate.NotificationQueueActive || _intake.Owned || _anyShown);

        // The stock objects each lane hides, read live so a destroyed or replaced one is released
        // (and its successor claimed) on the next sync. A lane whose writer is not patched claims
        // nothing: it cannot mirror the stock object, so it must not hide it.
        private GameObject TipPanel => _tipLaneLive ? ObjectOf(_hud.tipsPanelAnimator) : null;

        private GameObject GlobalPanel => _globalLaneLive ? ObjectOf(_hud.globalNotificationAnimator) : null;

        private GameObject StatusPanel => _statusLaneLive ? ObjectOf(_hud.statusEffectAnimator) : null;

        private void Initialize(GameplayHudHost host, HUDManager hud)
        {
            _host = host;
            _hud = hud;
            _canvas = host.SourceCanvas;
            RectTransform rect = GetComponent<RectTransform>();
            VanillaHudCanvasHost.Stretch(rect);
            CanvasGroup group = GetComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;

            var claims = new NotificationStockClaims<GameObject>(SuppressStock, ReleaseStock, HandBackStock);
            _intake = new NotificationIntake<GameObject>(new NotificationQueue(NotificationDurations.Vanilla, Clock), claims);
            // An unresolved or unpatched CanTipDisplay, or an earlier unobserved DisplayTip: this
            // intake queues no tips either, so tips stay stock only.
            _intake.TipLaneLive = _tipLaneLive;

            Build(rect, host.EdgeAlertLayer, hud);
            GameplayHudHost.LayoutChanged += OnLayoutChanged;
            Apply();
        }

        private void LateUpdate()
        {
            if (_intake == null)
                return;
            if (_doomedGroups.Count > 0)
                DestroyDoomedGroups(true);
            if (!Engaged)
                return;

            try
            {
                Apply();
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
            // #1523 (H2): the attachment lets go of the cards before the claims hand the stock back.
            _theme.Release();
            ShutdownIntake(false);
            if (!successor)
                HudSuppressionRegistry.ReleaseAll(SuppressionHolder);
            DestroyStatusLane();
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
            // #1523 (H2): the attachment restores the cards before the stock hand-back and the destroy.
            _theme.Release();
            ShutdownIntake(immediate);
            // Whatever a release could not reach (a group destroyed with its stock object) goes
            // now, before Ensure lets a successor claim under the same holder.
            HudSuppressionRegistry.ReleaseAll(SuppressionHolder);
            _deadClaimReleased = false;
            enabled = false;
            DestroyStatusLane();
            UnityEngine.Object.Destroy(gameObject);
        }

        // Hands every held claim back and empties the queue; a second call finds nothing held.
        private void ShutdownIntake(bool immediate)
        {
            if (_intake != null)
                _intake.Shutdown();
            DestroyDoomedGroups(immediate);
        }

        private void DestroyStatusLane()
        {
            GameObject lane = _statusLaneObject;
            _statusLaneObject = null;
            if (lane != null)
                UnityEngine.Object.Destroy(lane);
        }

        private void OnLayoutChanged()
        {
            _layoutDirty = true;
        }

        // One refresh: bind or release the theme slot on an ownership edge (a loss restores the cards
        // here, before the hand-back), sync the stock claims with ownership (a loss hands back and
        // clears the queue), expire what is due, then paint.
        private void Apply()
        {
            if (_hud == null)
                return;

            bool owned = StatusTextCoverageGate.NotificationQueueActive;
            _theme.Apply(owned, transform, _intake, TipPanel, GlobalPanel, StatusPanel);
            if (_deadClaimReleased)
                PurgeDeadClaims();
            ReassertSuppression();
            _intake.Queue.Tick();
            Paint();
        }

        // ── Stock suppression (NotificationStockClaims callbacks) ───────────────────────────────

        private void SuppressStock(GameObject target)
        {
            if (target == null)
                return;

            int index = FindClaim(target);
            if (index >= 0)
            {
                // The same object behind two writers (a mod rewiring one): one registry claim.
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

        // Something that writes a claimed group's alpha (another mod) would show the stock object
        // again; the registry's re-assert is the documented answer, written only on a change.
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
        // in the same frame, before anything renders, so no stock object shows in between.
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
        // hand back GameObjects. The tip and global panels carry their header/body/announcement
        // text as children, so the tint scope is every Graphic under each handed-back object.
        // Runs only on an owner loss; the buffers and the scope array are reused.
        private void HandBackStock(object[] handedBack, Action restore)
        {
            _handBackGraphics.Clear();
            for (int i = 0; i < handedBack.Length; i++)
            {
                var go = handedBack[i] as GameObject;
                if (go == null)
                    continue;

                go.GetComponentsInChildren(true, _graphicBuffer);
                for (int j = 0; j < _graphicBuffer.Count; j++)
                    _handBackGraphics.Add(_graphicBuffer[j]);
            }

            _graphicBuffer.Clear();
            int count = _handBackGraphics.Count;
            if (_handBackScope.Length != count)
                _handBackScope = new object[count];
            for (int i = 0; i < count; i++)
                _handBackScope[i] = _handBackGraphics[i];
            _handBackGraphics.Clear();

            try
            {
                StockHudHandback.HandBack(_handBackScope, restore);
            }
            finally
            {
                Array.Clear(_handBackScope, 0, _handBackScope.Length);
            }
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
                $"[Y4NGZUI] Notification renderer left '{target.name}' unsuppressed: its CanvasGroup is a "
                + "vanilla HUDElement group, which HUDManager lerps every frame.");
        }

        private static GameObject ObjectOf(Component component)
        {
            return component != null ? component.gameObject : null;
        }

        // ── Painting ───────────────────────────────────────────────────────────────────────────

        private void Paint()
        {
            NotificationQueue queue = _intake.Queue;
            IHudNotificationView prefab = _theme.Slot.Attachment as IHudNotificationView;
            if (prefab != null)
            {
                // #1523 (S10): the prefab draws every lane. The attachment hides this root's group (tip and
                // global lanes); the status lane sits outside it, so all legacy cards are retired here. The
                // reader writes the prefab's texts, activity and cues, never its geometry or card alpha;
                // amendment 28: the replay eases the Status lane toward vanilla's intended PlayerInfo alpha.
                HideLane(_tipLane);
                HideLane(_globalLane);
                HideLane(_statusLane);
                if (_statusMirrored)
                {
                    _statusMirrored = false;
                    HudOpacity.EndMirroring(_hud != null ? _hud.PlayerInfo : null, ref _statusFactor);
                }
                _anyShown = _prefab.Replay(prefab, queue, PlayerInfoTarget());
                return;
            }
            if (_prefab.Bound)
            {
                _prefab.Replay(null, queue, 1f);
                _styledBare = false;
                _repaint = true;
            }

            // #1523 (T2): unthemed cards take the bare style. A change restyles once, never per frame.
            if (!_styledBare)
                RestyleBare();

            UpdateLayout();

            bool repaint = _repaint || queue.Version != _paintedVersion;
            _repaint = false;
            _paintedVersion = queue.Version;
            float now = queue.Now;

            bool shown = PaintLane(_globalLane, queue, now, repaint);
            shown |= PaintLane(_tipLane, queue, now, repaint);
            shown |= PaintLane(_statusLane, queue, now, repaint);
            _anyShown = shown;

            SetAlpha(_tipLane.Group, 1f);
            SetAlpha(_globalLane.Group, 1f);
            // Vanilla's status text sits under the PlayerInfo HUDElement and fades with it.
            // #1882 (R2b): from the first plate paint the lane's value carries PlayerInfo's factor.
            if (!_statusMirrored)
            {
                _statusMirrored = true;
                HudOpacity.BeginMirroring(_statusLane.Group, _hud.PlayerInfo, ref _statusFactor);
            }
            SetAlpha(_statusLane.Group, PlayerInfoAlpha());
        }

        // Texts are rewritten only when the queue's membership or text changed (Version) or after
        // a restyle; a card's alpha follows its timers every frame.
        private bool PaintLane(LaneView lane, NotificationQueue queue, float now, bool repaint)
        {
            NotificationLane id = lane.Lane;
            int count = queue.VisibleCount(id);
            lane.SetShown(count > 0);
            CardView[] cards = lane.Cards;
            for (int i = 0; i < cards.Length; i++)
            {
                CardView card = cards[i];
                if (i >= count)
                {
                    card.SetShown(false);
                    continue;
                }

                NotificationEntry entry = queue.GetVisible(id, i);
                if (repaint)
                    card.Paint(entry, i == 0 ? queue.Overflow(id) : 0);
                card.SetShown(true);
                card.SetAlpha(NotificationThemeRules.Alpha(id, entry, now, 0f, 0f));
            }

            return count > 0;
        }

        // #1560 (U2): the status lane sits under the host root, whose turret dim already covers it.
        private float PlayerInfoAlpha() => HudHideHolds.MirroredStockAlpha(_hud.PlayerInfo);

        // #1523 (S10): the prefab Status lane's target. While a Vitals prefab draws, PlayerInfo's group is the
        // vitals root that Core's claim holds at 0, so the live alpha above would keep the lane hidden; the
        // replay eases toward vanilla's intended alpha instead, as FadePrefabVitals does on the Vitals layer, with HUD
        // opacity (#1882 R2b) as that layer has it.
        private float PlayerInfoTarget() =>
            HudOpacity.Apply(VanillaHudElementAlpha.Intended(_hud != null ? _hud.PlayerInfo : null, 1f));

        // #1523 (T2): unthemed, every card takes the bare style once: white texts at its layout sizes.
        private void RestyleBare()
        {
            _styledBare = true;
            _tipLane.RestyleBare();
            _globalLane.RestyleBare();
            _statusLane.RestyleBare();
            _repaint = true;
        }

        // The ratio is re-read every frame (one read) because a canvas can settle its scale factor
        // after HUDManager.Start without the screen size changing, which LayoutChanged would miss.
        private void UpdateLayout()
        {
            float ratio = VanillaHudCanvasHost.ReferenceScaleRatio(_canvas);
            if (!_layoutDirty && Mathf.Abs(ratio - _ratio) <= RatioEpsilon)
                return;

            _layoutDirty = false;
            _ratio = ratio;
            _tipLane.Place(ratio);
            _globalLane.Place(ratio);
            _statusLane.Place(ratio);
            // #1523 (H2): a theme fits its strokes and type to the new scale.
            _theme.Slot.Refresh();
        }

        private void HideCards()
        {
            HideLane(_tipLane);
            HideLane(_globalLane);
            HideLane(_statusLane);
            _anyShown = false;
            _repaint = true;
        }

        private static void HideLane(LaneView lane)
        {
            if (lane == null)
                return;

            for (int i = 0; i < lane.Cards.Length; i++)
                lane.Cards[i].SetShown(false);
            lane.SetShown(false);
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

        private void Build(RectTransform root, RectTransform edgeLayer, HUDManager hud)
        {
            TMP_FontAsset fallback = FallbackFont(hud);

            // Draw order is sibling order: where the two centre footprints meet, the tip lane draws
            // over the global lane.
            _globalLane = CreateLane(root, "GlobalLane", NotificationLane.Global, CentreAnchor, BottomLeft, GlobalOrigin, GlobalSize);
            TMP_FontAsset globalFont = FontOf(hud.globalNotificationText, fallback);
            AddStack(_globalLane, GlobalRow, GlobalRow, GlobalGap, true, globalFont, globalFont);

            _tipLane = CreateLane(root, "TipLane", NotificationLane.Tip, CentreAnchor, BottomLeft, TipOrigin, TipSize);
            AddStack(_tipLane, TipExpanded, TipStrip, TipGap, true,
                FontOf(hud.tipsPanelHeader, fallback), FontOf(hud.tipsPanelBody, fallback));

            _statusLane = CreateLane(edgeLayer, StatusLaneName, NotificationLane.Status, TopLeft, TopLeft, StatusOrigin, StatusSize);
            _statusLaneObject = _statusLane.Rect.gameObject;
            TMP_FontAsset statusFont = FontOf(hud.statusEffectText, fallback);
            AddStack(_statusLane, StatusExpanded, StatusStrip, StatusGap, false, statusFont, statusFont);

            HideCards();
        }

        private static LaneView CreateLane(Transform parent, string name, NotificationLane lane, Vector2 anchor,
            Vector2 pivot, Vector2 origin, Vector2 size)
        {
            RectTransform rect = CreateRect(parent, name);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.sizeDelta = size;
            return new LaneView(lane, rect, origin);
        }

        private static void AddStack(LaneView lane, CardLayout newest, CardLayout older, float gap, bool fromBottom,
            TMP_FontAsset headerFont, TMP_FontAsset bodyFont)
        {
            float offset = 0f;
            for (int i = 0; i < lane.Cards.Length; i++)
            {
                CardLayout layout = i == 0 ? newest : older;
                lane.Cards[i] = new CardView(lane.Rect, lane.Lane, layout, fromBottom, offset, headerFont, bodyFont, i == 0);
                offset += layout.Height + gap;
            }
        }

        // The stock writer's own font; the borrowed one (the clock's, else the weight counter's) when a mod
        // replaced it.
        private static TMP_FontAsset FontOf(TMP_Text stock, TMP_FontAsset fallback)
        {
            return stock != null && stock.font != null ? stock.font : fallback;
        }

        private static TMP_FontAsset FallbackFont(HUDManager hud)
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

        // Every card text stays inside its rect: a line ellipsizes and never shows a second line
        // (an embedded newline included); a body wraps, shrinks to its minimum size, then ellipsizes.
        private static TextMeshProUGUI CreateText(Transform parent, string name, TMP_FontAsset font,
            TextAlignmentOptions alignment, bool wrap)
        {
            RectTransform rect = CreateRect(parent, name);
            var tmp = rect.gameObject.AddComponent<TextMeshProUGUI>();
            tmp.text = string.Empty;
            tmp.alignment = alignment;
            tmp.enableWordWrapping = wrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            if (wrap)
                tmp.enableAutoSizing = true;
            else
                tmp.maxVisibleLines = 1;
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

        private static void Stretch(RectTransform rect, float left, float bottom, float right, float top)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        // A full-width row hanging from the card's top edge.
        private static void SetRow(RectTransform rect, float left, float right, float top, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = new Vector2(left, -(top + height));
            rect.offsetMax = new Vector2(-right, -top);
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

        /// <summary>The fixed geometry of one card slot, in 1080 units.</summary>
        private sealed class CardLayout
        {
            internal float Height;
            internal float Padding;
            internal float HeaderTop;
            internal float HeaderHeight;
            internal float HeaderFont;
            internal bool HasBody;
            internal float BodyTop;
            internal float BodyBottom;
            internal float BodyFont;
            internal float BodyMinFont;

            internal static CardLayout Line(float height, float padding, float font)
            {
                return new CardLayout
                {
                    Height = height,
                    Padding = padding,
                    HeaderHeight = height,
                    HeaderFont = font,
                };
            }

            internal static CardLayout Expanded(float height, float padding, float headerTop, float headerHeight,
                float headerFont, float bodyTop, float bodyBottom, float bodyFont, float bodyMinFont)
            {
                return new CardLayout
                {
                    Height = height,
                    Padding = padding,
                    HeaderTop = headerTop,
                    HeaderHeight = headerHeight,
                    HeaderFont = headerFont,
                    HasBody = true,
                    BodyTop = bodyTop,
                    BodyBottom = bodyBottom,
                    BodyFont = bodyFont,
                    BodyMinFont = bodyMinFont,
                };
            }
        }

        /// <summary>One lane root: placed and scaled in 1080 units, faded as a whole by its group.</summary>
        private sealed class LaneView
        {
            internal readonly NotificationLane Lane;
            internal readonly RectTransform Rect;
            internal readonly CanvasGroup Group;
            internal readonly CardView[] Cards = new CardView[NotificationQueue.VisiblePerLane];
            private readonly Vector2 _origin;
            private bool _shown = true;

            internal LaneView(NotificationLane lane, RectTransform rect, Vector2 origin)
            {
                Lane = lane;
                Rect = rect;
                _origin = origin;
                Group = AddGroup(rect.gameObject);
            }

            internal void Place(float ratio)
            {
                Rect.localScale = new Vector3(ratio, ratio, 1f);
                Rect.anchoredPosition = _origin * ratio;
            }

            internal void RestyleBare()
            {
                for (int i = 0; i < Cards.Length; i++)
                    Cards[i].RestyleBare();
            }

            internal void SetShown(bool shown)
            {
                if (shown == _shown)
                    return;
                _shown = shown;
                Rect.gameObject.SetActive(shown);
            }
        }

        /// <summary>
        /// One card slot: header line, and on the newest slot the body and the <c>+N</c> overflow badge.
        /// Pooled per slot, never rebuilt; <see cref="Paint"/> writes only what changed since the last
        /// paint. The texts are written as authored and the card has no chrome of its own (#1523 T2).
        /// </summary>
        private sealed class CardView
        {
            private readonly RectTransform _rect;
            private readonly GameObject _object;
            private readonly CanvasGroup _group;
            private readonly CardLayout _layout;
            private readonly TextMeshProUGUI _header;
            private readonly TextMeshProUGUI _body;
            private readonly TextMeshProUGUI _badge;
            private readonly GameObject _badgeObject;
            private readonly NotificationLane _lane;

            private bool _shown = true;
            private bool _dirty = true;
            private string _bodySource;
            private string _badgeLabel;
            private bool _badgeShown;
            // #1523 (H2): what the header line was last made of.
            private string _lineHeader;
            private string _lineBody;
            private NotificationTier _lineTier;

            internal CardView(RectTransform lane, NotificationLane laneId, CardLayout layout, bool fromBottom,
                float offset, TMP_FontAsset headerFont, TMP_FontAsset bodyFont, bool badge)
            {
                _lane = laneId;
                _layout = layout;
                _rect = CreateRect(lane, "Card");
                float edge = fromBottom ? 0f : 1f;
                _rect.anchorMin = new Vector2(0f, edge);
                _rect.anchorMax = new Vector2(1f, edge);
                _rect.pivot = new Vector2(0.5f, edge);
                _rect.anchoredPosition = new Vector2(0f, fromBottom ? offset : -offset);
                _rect.sizeDelta = new Vector2(0f, layout.Height);
                _object = _rect.gameObject;
                _group = AddGroup(_object);

                _header = CreateText(_rect, "Header", headerFont, TextAlignmentOptions.MidlineLeft, false);
                SetRow(_header.rectTransform, layout.Padding, layout.Padding, layout.HeaderTop, layout.HeaderHeight);

                if (layout.HasBody)
                {
                    _body = CreateText(_rect, "Body", bodyFont, TextAlignmentOptions.TopLeft, true);
                    Stretch(_body.rectTransform, layout.Padding, layout.BodyBottom, layout.Padding, layout.BodyTop);
                }

                if (!badge)
                    return;

                _badge = CreateText(_rect, "Badge", headerFont, TextAlignmentOptions.MidlineRight, false);
                RectTransform badgeRect = _badge.rectTransform;
                badgeRect.anchorMin = Vector2.one;
                badgeRect.anchorMax = Vector2.one;
                badgeRect.pivot = Vector2.one;
                badgeRect.anchoredPosition = new Vector2(-layout.Padding, -layout.HeaderTop);
                badgeRect.sizeDelta = new Vector2(BadgeWidth, layout.HeaderHeight);
                _badgeObject = badgeRect.gameObject;
                _badgeObject.SetActive(false);
            }

            internal void SetShown(bool shown)
            {
                if (shown == _shown)
                    return;
                _shown = shown;
                _object.SetActive(shown);
            }

            internal void SetAlpha(float alpha)
            {
                NotificationRenderer.SetAlpha(_group, alpha);
            }

            // #1523 (T2): unthemed, the card draws no chrome: its texts white at the layout sizes.
            internal void RestyleBare()
            {
                _header.color = Color.white;
                _header.fontSize = _layout.HeaderFont;
                if (_badge != null)
                {
                    _badge.color = Color.white;
                    _badge.fontSize = _layout.HeaderFont;
                }
                if (_body != null)
                {
                    _body.color = Color.white;
                    _body.fontSizeMax = _layout.BodyFont;
                    _body.fontSizeMin = _layout.BodyMinFont;
                    _body.fontSize = _layout.BodyFont;
                }

                // The next paint rewrites the texts.
                _dirty = true;
            }

            // Texts as authored, no color.
            internal void Paint(NotificationEntry entry, int overflow)
            {
                // A one-line card's line is made of its header, body and tier; a card with a body shows
                // its header alone, so only the header moves that line.
                bool oneLine = _body == null;
                string lineBody = oneLine ? entry.Body : null;
                NotificationTier lineTier = oneLine ? entry.Tier : NotificationTier.Info;
                if (_dirty || !ReferenceEquals(entry.Header, _lineHeader) || !ReferenceEquals(lineBody, _lineBody)
                    || lineTier != _lineTier)
                {
                    _lineHeader = entry.Header;
                    _lineBody = lineBody;
                    _lineTier = lineTier;
                    _header.text = NotificationThemeRules.HeaderLine(
                        false, _lane, !oneLine, entry.Tier, entry.Header, entry.Body) ?? string.Empty;
                }

                if (_body != null && (_dirty || !ReferenceEquals(entry.Body, _bodySource)))
                {
                    _bodySource = entry.Body;
                    _body.text = entry.Body ?? string.Empty;
                }

                if (_badge != null)
                    PaintBadge(overflow);

                _dirty = false;
            }

            private void PaintBadge(int overflow)
            {
                string label = overflow > 0 ? OverflowLabels[Mathf.Min(overflow, OverflowLabels.Length - 1)] : null;
                if (ReferenceEquals(label, _badgeLabel))
                    return;

                _badgeLabel = label;
                bool shown = label != null;
                if (shown)
                    _badge.text = label;
                if (shown == _badgeShown)
                    return;

                _badgeShown = shown;
                _badgeObject.SetActive(shown);
                // The header gives the badge its room only while the badge shows.
                RectTransform header = _header.rectTransform;
                float right = _layout.Padding + (shown ? BadgeWidth + BadgeGap : 0f);
                header.offsetMax = new Vector2(-right, header.offsetMax.y);
            }
        }
    }
}
