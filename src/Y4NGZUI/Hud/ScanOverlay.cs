using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

using Y4NGZCompany.Experience.Scan;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 S3 (D2, D5): the Scan renderer's Unity half. One root on the gameplay host's centre
    /// alert layer, one label view per pooled stock element (created when that slot is first
    /// shown, then reused for the session) and one total view. Each label is the header and the
    /// subtext on their plate rects, in the vanilla font. Labels sit at the stock element's world
    /// position on the same canvas, so nothing here projects. The root is not under
    /// <c>HUDContainer</c>, so the preset recolor never tints it.
    ///
    /// <para><b>Themes (#1523 H2).</b> One <see cref="HudSurfaceSlot"/> for <see cref="HudSurface.Scan"/>,
    /// bound to the root from <see cref="Show"/> (the controller renders the scan) until
    /// <see cref="Hide"/> or <see cref="Destroy"/>, so it is released before the stock scan comes back.
    /// #1523 (T2): an unthemed scan (no renderer, or one that failed to attach) draws no chrome of its own:
    /// white texts, verbatim, at the stock label's layout, with no marker, lead line, plate fill or frame.</para>
    ///
    /// <para><b>Scan prefab (#1523 S10, D2).</b> While the slot's attachment is a Unity-authored Scan prefab
    /// (<see cref="IHudScanView"/>, Hairline) the overlay builds no labels: <see cref="PresentPrefab"/> replays
    /// each slot onto the prefab's first 16 nodes (a box around the object's projected bounds, else on the element's
    /// place, in the prefab root's units, the vanilla texts in Hairline's form, the contract class) and the total, and plays
    /// the appear, hide and show edges. Slots past the 16 stay stock (<see cref="DrawnSlotCount"/>). The wave is vanilla's
    /// own, retinted to the ink of the attachment drawing the scan: Hairline's under the prefab view, the visor's under the
    /// Immersive frame (<see cref="ScanWaveTint"/>). An
    /// attachment that draws from the model itself (<see cref="IScanModelView"/>, Immersive) gets the model each frame
    /// while the overlay's labels stay hidden, and every slot is concealed.
    /// #1523 (K1): with <see cref="ScanSettings.SweepRevealEnabled"/> an accepted ping also arms a ring that sweeps out
    /// from the crosshair from the first tag's arrival, and each tag waits until it passes its distance
    /// (<see cref="ScanSweep"/>), while the total reads the live tally over a quota bar; with
    /// <see cref="ScanSettings.ShowDistanceEnabled"/> each tag reads its meters. #1523 (K2): with
    /// <see cref="ScanSettings.ThreatTagsEnabled"/> an enemy tag draws pulsing threat brackets and reads
    /// <c>UNKNOWN ENTITY</c> until its creature is in the bestiary (<see cref="ScanBestiary"/>); with
    /// <see cref="ScanSettings.PinOnHoldEnabled"/> holding the scan key past an accepted ping (<see cref="ScanPinHold"/>)
    /// pins the most valuable visible scrap through Core's pins with the overlay as owner, drawn as a marker (or a
    /// screen-edge arrow) on the prefab's pin layer while only the pin keeps it on the scan (<see cref="ScanPins{T}"/>).</para>
    /// </summary>
    internal sealed class ScanOverlay : IScanOverlay
    {
        // The stock scan label, measured at 1920x1080 relative to the node centre
        // (docs/UI_CUSTOM_HUD_PLAN.md, layout table) and turned from screen y-down to UI y-up.
        private const float ReferenceHeight = 1080f;
        private const float BoxLeft = 44f;
        private const float HeaderRight = 357f;
        private const float HeaderBottom = 9f;
        private const float HeaderTop = 61f;
        private const float SubtextRight = 342f;
        private const float SubtextBottom = -29f;
        private const float SubtextTop = 2f;
        private const float HeaderFontSize = 26f;
        private const float SubtextFontSize = 18f;

        // The bare label's text inset and the total's box, in 1080 units.
        private const float TextInset = 8f;
        private const float TotalWidth = 220f;
        private const float TotalHeight = 44f;

        private static readonly Vector2 Centre = new Vector2(0.5f, 0.5f);

        // #1523 (H2): the one overlay; ThemeOwnsTransform resolves a root to it.
        private static ScanOverlay _instance;

        private readonly Action _onLayoutChanged;

        // #1523 (H2): the Scan theme slot, and whether this overlay listens for theme package changes.
        private readonly HudSurfaceSlot _themeSlot = new HudSurfaceSlot(HudSurface.Scan);
        private readonly Action _onThemePackagesChanged;
        private bool _themeSubscribed;

        private RectTransform _root;
        private ScanOverlayDriver _driver;
        private Canvas _canvas;
        private SlotView[] _views = new SlotView[0];
        private LabelPlate _total;
        private float _scale = 1f;
        // Bumped by a layout change; a view whose look is older re-applies the bare style.
        private int _look;
        private bool _layoutSubscribed;

        // The Scan prefab reader. The view the slot's attachment exposes (null: the overlay draws its own labels), the
        // prefab instance root its points are in, and per node one NodeState (the bounds renderers its box stands on,
        // resolved once per assignment, the motion edges, the box, the tag texts and the keys they were built from); the
        // same for the total.
        private const int PrefabNodeCount = HudPrefabContract.ScanPath.NodeCount;
        // Core's node and total hide (100 ms each): the node or the total stays visible that long, on the unscaled
        // clock Core's Advance reads, so Core can play it.
        private const float NodeHideSeconds = 0.10f;
        private const float TotalHideSeconds = 0.10f;
        // No class set on the view yet: the next SetNodeClass is never skipped as unchanged.
        private const int NoClass = -1;
        // The node type of a slot with no node: it is no scrap.
        private const int NoNodeType = -1;
        // The map-radar layer is not looked up yet (a layer that does not exist reads -1).
        private const int UnresolvedLayer = -2;

        private static readonly Vector3[] ScreenCorners = new Vector3[4];
        private static readonly Vector3[] ViewportCorners = new Vector3[ScanPrefabRules.BoundsCorners];
        // The bounds resolver's scratch, reused for every node: the renderers found, those eligible, the bounds of the
        // live ones joined each frame, and the volumes and picks of a node with more than the buffer holds.
        private static readonly List<Renderer> Found = new List<Renderer>(32);
        private static readonly List<Renderer> Eligible = new List<Renderer>(32);
        private static readonly Vector3[] JoinMins = new Vector3[ScanPrefabRules.BoundsKeep];
        private static readonly Vector3[] JoinMaxs = new Vector3[ScanPrefabRules.BoundsKeep];
        private static readonly int[] _picked = new int[ScanPrefabRules.BoundsKeep];
        private static float[] _volumes = new float[32];
        private static int _radarLayer = UnresolvedLayer;
        private readonly Vector2[] _screen = new Vector2[4];
        // The box's room this frame (SetBoxSpace): the player screen's rect, screen pixels per root unit and the lane's top.
        private Vector2 _screenMin;
        private Vector2 _screenMax;
        private float _pixel = 1f;
        private float _laneY;
        private readonly NodeState[] _nodes = NewNodes();
        private readonly int[] _nodeTypes = new int[PrefabNodeCount];
        // The merge of overlapping boxes, the order boxes appeared in (the group's first arrival draws it) and the scratch
        // a scrap stack's values are listed from.
        private readonly ScanBoxMerge _merge = new ScanBoxMerge();
        private int _appearSequence;
        private readonly int[] _stackValues = new int[ScanBoxMerge.Capacity];
        private readonly int[] _stackSorted = new int[ScanBoxMerge.Capacity];
        // #1523 (K1): the sweep that holds tags back, and the tally the total last formatted (its form, value and items)
        // with the quota bar's fill beside it, both kept through the total's hide tail.
        private readonly ScanSweep _sweep = new ScanSweep(PrefabNodeCount);
        private bool _totalTally;
        private int _tallyValue;
        private int _tallyItems;
        private float _tallyBar = -1f;
        // #1523 (K2): threat tags and hold-to-pin. The owner of hold-to-pin's Core pins (PinnedScanNodes) and the margin a
        // pin's edge arrow keeps from the player screen's edges (1080p px). Per node (NodeState): the threat flag last set
        // on the view (NoThreat until a view is told) and, here, whether a marker stands in for its tag (ScanPinTagGate).
        // Per pin slot: the item whose pickup releases it, its tag texts and the key they were built from, whether its
        // node's full tag shows this frame, and whether its marker was drawn. The hold polls the PingScan action vanilla
        // pings with. All allocated once.
        private static readonly object PinOwner = new object();
        private const float PinEdgeMarginPx = 24f;
        private const int NoThreat = -1;
        private const int PinCapacity = ScanPins<ScanNodeProperties>.Capacity;
        private static AccessTools.FieldRef<HUDManager, Terminal> _terminalScript;
        private static bool _terminalResolved;
        private readonly ScanPinTagGate _tagGate = new ScanPinTagGate(PrefabNodeCount);
        private readonly ScanPinHold _pinHold = new ScanPinHold();
        private readonly ScanPins<ScanNodeProperties> _pins = new ScanPins<ScanNodeProperties>();
        private readonly GrabbableObject[] _pinItems = new GrabbableObject[PinCapacity];
        private readonly PinText[] _pinTexts = NewPinTexts();
        private readonly bool[] _pinTagShown = new bool[PinCapacity];
        private readonly bool[] _pinDrawn = new bool[PinCapacity];
        private InputActionAsset _pingActions;
        private InputAction _pingAction;
        private readonly ScanWaveTint _waveTint = new ScanWaveTint();
        private IHudScanView _prefabView;
        private RectTransform _prefabFrame;
        private bool _prefabFresh;
        private bool _totalShown;
        private float _totalHideEnds;
        private string _totalSource;
        private string _totalText = string.Empty;
        private HUDManager _waveHud;
        // The slot attachment the scan wave's ink last followed.
        private HudSurfaceAttachment _waveDrawer;

        internal ScanOverlay()
        {
            _onLayoutChanged = UpdateScale;
            _onThemePackagesChanged = OnThemePackagesChanged;
            _instance = this;
        }

        /// <summary>
        /// #1523 (H2): true for <paramref name="transform"/> under the overlay root while a theme draws the
        /// scan, so the preset walks leave the theme's colors alone; false otherwise.
        /// </summary>
        internal static bool ThemeOwnsTransform(Transform transform)
        {
            ScanOverlay overlay = _instance;
            return overlay != null
                && overlay._themeSlot.IsThemed
                && overlay._root != null
                && transform != null
                && transform.IsChildOf(overlay._root);
        }

        /// <summary>#1523 (S10): the Scan prefab's node pool while a prefab view is bound, else every slot.</summary>
        public int DrawnSlotCount => ScanPrefabRules.PrefabViewOf(_themeSlot.Attachment) != null ? PrefabNodeCount : int.MaxValue;

        public bool Show(HUDManager hud)
        {
            GameplayHudHost host = GameplayHudHost.Ensure(hud);
            if (host == null || host.CenterAlertLayer == null)
                return false;

            if (_root == null || _root.parent != host.CenterAlertLayer)
                Build(host);
            if (!_root.gameObject.activeSelf)
                _root.gameObject.SetActive(true);
            // The wave tint follows this HUD's scan sphere and takes the drawing attachment's ink at once.
            if (!ReferenceEquals(hud, _waveHud))
            {
                _waveHud = hud;
                _waveTint.Retarget(ScanWaveTargets.Resolve(hud));
                FollowWave();
            }
            BindTheme();
            return true;
        }

        public void Present(ScanViewModel model)
        {
            if (_root == null)
                return;

            // #1523 (S10): a Scan prefab draws the scan; the overlay's own labels stay unbuilt meanwhile.
            IHudScanView prefab = SyncPrefabView();
            if (prefab != null)
            {
                long start = VisorFrameCost.Begin();
                long bytes = VisorFrameCost.BeginAlloc();
                PresentPrefab(prefab, model);
                prefab.Advance(Time.unscaledTime);
                VisorFrameCost.EndAlloc(bytes);
                VisorFrameCost.End(VisorFrameCost.HairlineScan, start);
                return;
            }

            if (_themeSlot.Attachment is IScanModelView modelView)
            {
                HideLabels();
                modelView.Present(model);
                return;
            }

            int count = model.SlotCount;
            if (_views.Length != count)
                ResizeViews(count);
            for (int i = 0; i < count; i++)
                PresentSlot(model.Slot(i), i);

            ScanTotal total = model.Total;
            if (total != null)
                PresentTotal(total);
        }

        public void Hide()
        {
            // #1523 (H2): the attachment is released before the labels hide and the stock comes back. #1523 (K2): the
            // prefab view goes with it, which ends hold-to-pin's pins and an armed hold (SyncPrefabView).
            ReleaseTheme();
            HideLabels();
            if (_root != null)
                _root.gameObject.SetActive(false);
        }

        // The overlay's own labels and total, hidden; the next presentation without a prefab view shows them again.
        private void HideLabels()
        {
            for (int i = 0; i < _views.Length; i++)
            {
                if (_views[i] != null)
                    _views[i].SetShown(false);
            }
            if (_total != null)
                _total.SetShown(false);
        }

        public void PlayWave()
        {
            // #1523 (K2): an accepted ping starts a new scan, so a species the last one discovered is named from now on.
            ScanBestiary.Clear();
            if (_root == null)
                return;

            // #1523 (K1): the accepted ping arms the sweep for a bound prefab view; the first tag vanilla assigns after it
            // (or the end of vanilla's ping window) starts it, on the clock PresentPrefab reads.
            bool prefab = SyncPrefabView() != null;
            if (prefab && ScanSettings.SweepRevealEnabled)
                _sweep.Arm(Time.time);
            // A rescan replays every box showing now at its own due time (ReplayDue), never held by the sweep.
            if (prefab)
            {
                for (int i = 0; i < PrefabNodeCount; i++)
                {
                    NodeState state = _nodes[i];
                    if (state.Shown && state.Appeared)
                    {
                        state.Replay = true;
                        state.ReplayTimed = false;
                    }
                }
            }
            // #1523 (K2): and arms hold-to-pin, on the unscaled clock PresentPrefab ticks it with (Core's pins use it).
            if (prefab && ScanSettings.PinOnHoldEnabled)
                _pinHold.Arm(Time.unscaledTime);
            else
                _pinHold.Cancel();
            _themeSlot.PlayCue(HudMotionCue.ScanWave);
        }

        public void Destroy()
        {
            ReleaseTheme();
            if (_root != null)
                UnityEngine.Object.Destroy(_root.gameObject);
            ForgetRoot();
        }

        /// <summary>
        /// The driver of the current root died with it (scene change, host rebuilt). True when it
        /// was the current one; a root this overlay replaced itself reports false.
        /// </summary>
        internal bool OnDriverDestroyed(ScanOverlayDriver driver)
        {
            if (_driver == null || !ReferenceEquals(driver, _driver))
                return false;

            ForgetRoot();
            return true;
        }

        private void Build(GameplayHudHost host)
        {
            Destroy();

            var go = new GameObject("Y4NGZUI_ScanOverlay", typeof(RectTransform));
            _root = (RectTransform)go.transform;
            _root.SetParent(host.CenterAlertLayer, false);
            // First sibling: alerts in the centre layer draw over the scan labels.
            _root.SetAsFirstSibling();
            _root.anchorMin = Vector2.zero;
            _root.anchorMax = Vector2.one;
            _root.pivot = Centre;
            _root.offsetMin = Vector2.zero;
            _root.offsetMax = Vector2.zero;
            _canvas = host.SourceCanvas;
            _driver = go.AddComponent<ScanOverlayDriver>();

            GameplayHudHost.LayoutChanged += _onLayoutChanged;
            _layoutSubscribed = true;
            UpdateScale();
            _look++;
        }

        // Drops every reference into a root that is gone or going; its views die with it.
        private void ForgetRoot()
        {
            ReleaseTheme();
            if (_layoutSubscribed)
            {
                GameplayHudHost.LayoutChanged -= _onLayoutChanged;
                _layoutSubscribed = false;
            }

            _root = null;
            _driver = null;
            _canvas = null;
            Array.Clear(_views, 0, _views.Length);
            _total = null;
            ResetPrefabState();
        }

        // The 1080-unit layout in canvas units: one reference pixel is Screen.height / 1080 screen
        // pixels, and one canvas unit is scaleFactor screen pixels.
        private void UpdateScale()
        {
            float factor = _canvas != null ? _canvas.scaleFactor : 1f;
            float scale = Screen.height > 0 && factor > 0.001f ? Screen.height / ReferenceHeight / factor : 1f;
            if (Mathf.Approximately(scale, _scale))
                return;

            _scale = scale;
            _look++;
            // #1523 (H2): a theme fits its strokes and text to the new scale.
            _themeSlot.Refresh();
        }

        // #1523 (H2): the slot binds while the controller renders the scan; a package change re-resolves it.
        private void BindTheme()
        {
            if (!_themeSubscribed)
            {
                HudThemePackages.Changed += _onThemePackagesChanged;
                _themeSubscribed = true;
            }
            _themeSlot.Bind(_root);
            _themeSlot.SyncIfChanged();
            SyncPrefabView();
        }

        // Idempotent: the attachment, if any, is released.
        private void ReleaseTheme()
        {
            _themeSlot.Unbind();
            // The prefab view and the wave's ink go with the slot: the scan wave takes back its vanilla colors.
            SyncPrefabView();
            if (_themeSubscribed)
            {
                HudThemePackages.Changed -= _onThemePackagesChanged;
                _themeSubscribed = false;
            }
        }

        // The new attachment is resolved; the next presentation re-applies.
        private void OnThemePackagesChanged()
        {
            _themeSlot.SyncIfChanged();
            SyncPrefabView();
        }

        private void PlayNodeAppear()
        {
            if (_themeSlot.IsThemed)
                _themeSlot.PlayCue(HudMotionCue.NodeAppear);
        }

        // Follows the slot's attachment: the scan wave takes the attachment's ink on any change (FollowWave). A new prefab
        // view starts every node fresh (its instance is new) and hides the overlay's own labels (a theme switch from a theme
        // that drew them leaves them built). Gaining or losing a prefab view forgets the sweep and every tag it held; a new
        // instance is told each node's threat flag again and draws no pin marker yet; losing the view (Hide, a theme switch,
        // destroy) also ends hold-to-pin's pins and an armed hold, so no pin outlives the Hairline scan.
        private IHudScanView SyncPrefabView()
        {
            HudSurfaceAttachment attachment = _themeSlot.Attachment;
            if (!ReferenceEquals(attachment, _waveDrawer))
                FollowWave();
            IHudScanView view = ScanPrefabRules.PrefabViewOf(attachment);
            if (ReferenceEquals(view, _prefabView))
                return view;

            _prefabView = view;
            if (view != null)
                HideLabels();
            _prefabFrame = view != null ? PrefabFrame() : null;
            _prefabFresh = true;
            ResetPrefabState();
            _totalShown = false;
            _totalHideEnds = 0f;
            _sweep.Clear();
            if (view == null)
                ReleasePins(null);
            Array.Clear(_pinDrawn, 0, PinCapacity);
            return view;
        }

        // Every node's cache starts over (a new prefab view's instance is new, a gone root takes its renderers with it):
        // bounds, motion edges, texts, merge pairs and the appear order. The next frame resolves each node again.
        private void ResetPrefabState()
        {
            for (int i = 0; i < PrefabNodeCount; i++)
                _nodes[i].Reset();
            _merge.Clear();
            _appearSequence = 0;
        }

        // The scan wave in the ink of the attachment drawing the scan (ScanWaveTint.InkFor), vanilla's colors under none: written
        // when the attachment changes (a bind, a theme switch, the unbind of a hand-back or a destroy) and after a new HUD's wave
        // is resolved, never per frame.
        private void FollowWave()
        {
            HudSurfaceAttachment attachment = _themeSlot.Attachment;
            _waveDrawer = attachment;
            _waveTint.Follow(ScanWaveTint.InkFor(attachment, ScanPrefabRules.PrefabViewOf(attachment) != null));
        }

        // The Scan prefab instance: HudPrefabRenderer instantiates it as the last child of the Scan prefab layer,
        // over which it stretches; the layer itself when no instance is found (the same centre and units).
        private static RectTransform PrefabFrame()
        {
            Transform layer = GameplayHudHost.PrefabParent(HudSurface.Scan);
            if (layer == null)
                return null;
            Transform instance = layer.childCount > 0 ? layer.GetChild(layer.childCount - 1) : layer;
            return instance as RectTransform;
        }

        // The Scan prefab's whole state, replayed every frame (each setter writes only on a change). A node is a thin box
        // around its object (PlaceBox) in the prefab root's units relative to its centre (the crosshair), with a tag of
        // the vanilla texts in Hairline's form and its contract class set when it changes. Boxes of one class and one
        // vanilla name that overlap merge into one, drawn by the group's first arrival with a count and a stack on its
        // tag (ScanBoxMerge); the others only keep their clocks, through their hide too. A tag's strings are rebuilt
        // only when what they read changes. The model's change flags are left to the overlay's own labels, so a switch
        // back to them applies whatever moved meanwhile; only the appear edges are taken here. With the sweep reveal an
        // appear edge waits for the ring (ScanSweep, armed by the ping and started by the first arrival), a rescan
        // replays each showing box at its own due time on the same ring (never held by it, so the tally does not dip),
        // the ring follows the sweep and the total reads the tally over the quota bar; with the distance each tag reads
        // its meters. Both off: every appear at once, no ring, vanilla's total, no bar. With Threat Tags an enemy tag
        // draws pulsing corners and reads UNKNOWN ENTITY until its creature is in the bestiary; with Pin On Hold the hold
        // PlayWave armed pins the most valuable visible scrap, a pinned node only the pin keeps on the scan hides its tag
        // for its marker, and the pin layer follows hold-to-pin's pins (PresentPins). Core draws all of it in Advance.
        private void PresentPrefab(IHudScanView view, ScanViewModel model)
        {
            int count = Math.Min(model.SlotCount, PrefabNodeCount);
            view.SetNodeCount(count);

            RectTransform frame = _prefabFrame;
            bool framed = frame != null;
            Vector2 centre = framed ? frame.rect.center : Vector2.zero;
            bool screened = framed && ReadScreen(model.Hud, frame, centre);
            Camera camera = screened ? GameplayCamera() : null;
            if (framed)
                SetBoxSpace(view, frame, centre, screened);
            IngamePlayerSettings settings = IngamePlayerSettings.Instance;
            bool flip = settings != null && settings.flipCamera;
            float now = Time.time;
            float unscaledNow = Time.unscaledTime;
            bool fresh = _prefabFresh;
            _prefabFresh = false;
            // Read per frame, so a save applies at once. Switching the sweep reveal off disarms it, ends the ring and
            // makes every held tag due, so each appears below on this frame (one parked off screen, when it comes back).
            // An armed sweep no tag reached within vanilla's ping window starts now, so the ring still plays on an
            // empty scan.
            bool sweepReveal = ScanSettings.SweepRevealEnabled;
            bool showDistance = ScanSettings.ShowDistanceEnabled;
            if (!sweepReveal && _sweep.Active)
                _sweep.Stop();
            _sweep.Advance(now);
            bool eyed = camera != null;
            Vector3 eye = eyed ? camera.transform.position : Vector3.zero;
            // A smaller pool (a rebind to another HUD) leaves no tag held past it.
            for (int i = count; i < PrefabNodeCount; i++)
                _sweep.Cancel(i);
            // Read per frame too. Threat Tags off sets no corners, no pulse and no UNKNOWN ENTITY; Pin On Hold off disarms
            // the hold (its Tick), suppresses no tag and ends hold-to-pin's pins (PresentPins). The hold, the pins and
            // the pulse run on unscaled time (Core's pins do), as the hide tails do; the sweep keeps `now`. The scan key
            // is polled only while the hold is armed and enabled, and the pick looks at the slots only on the frame it fires.
            bool threatTags = ScanSettings.ThreatTagsEnabled;
            bool pinOnHold = ScanSettings.PinOnHoldEnabled;
            List<int> scanned = threatTags ? ScannedEnemyIds(model.Hud) : null;
            bool firePin = _pinHold.Tick(pinOnHold, pinOnHold && _pinHold.Armed && PingScanHeld(), unscaledNow);
            ScanPinPick pick = default;
            Array.Clear(_pinTagShown, 0, PinCapacity);
            _merge.Begin();

            for (int i = 0; i < count; i++)
            {
                ScanSlot slot = model.Slot(i);
                ScanNodeProperties node = slot.Node;
                NodeState state = _nodes[i];
                // A held tag is dropped only when its slot loses or changes its node; it never appeared (its Rest state
                // draws nothing), so it plays no Hide. Parked off screen, it stays held. A changed node resolves its bounds
                // again and has no replay and no marker standing in for its tag. A new node also starts at rest with no
                // merge and no texts; a lost one keeps its motion, merge and texts for its hide below.
                bool dropped = false;
                if (!ReferenceEquals(node, state.Node))
                {
                    state.Node = node;
                    ResolveBounds(state, node);
                    dropped = _sweep.Cancel(i);
                    _tagGate.Reset(i);
                    state.Appeared = false;
                    state.Replay = false;
                    if (!ReferenceEquals(node, null))
                    {
                        view.CutNode(i);
                        _merge.Forget(i);
                        state.ForgetTexts();
                    }
                }

                // While hold-to-pin's own pin alone keeps the node on the scan (Core's pin-only latch), its marker stands
                // in for the tag: the tag hides as an unassigned one does (unless the sweep still holds it) and keeps its
                // appear edge. Once the pin ends or a re-pin clears the latch, the tag stays hidden for one more scan
                // pass (ScanPinTagGate.PinReturnSeconds), then appears if vanilla still shows the node. A released pin
                // (its item picked up) hides no tag.
                int pinSlot = pinOnHold && node != null ? _pins.IndexOf(node) : -1;
                bool pinOnly = pinSlot >= 0 && !_pins.Released(pinSlot) && PinnedScanNodes.IsPinnedBy(node, PinOwner)
                    && PinnedScanNodes.IsPinOnly(node);
                bool suppressed = _tagGate.Suppressed(i, pinOnly, now);
                bool visible = framed && slot.Visible && !suppressed;
                bool returning = _tagGate.TakeReturn(i, visible);
                if (visible)
                {
                    state.HideEnd = 0f;
                }
                else if (ScanPinTagGate.HidesTag(state.Shown, dropped, ReferenceEquals(node, null), suppressed, _sweep.Holds(i)))
                {
                    // The visible-to-unassigned edge (or to its marker): the box shrinks where it last stood.
                    view.HideNode(i);
                    state.HideEnd = unscaledNow + NodeHideSeconds;
                    state.Appeared = false;
                    state.Replay = false;
                }
                state.Shown = visible;
                // The scrap nodes vanilla's total counts, by its own test, on or off screen.
                _nodeTypes[i] = ReferenceEquals(node, null) ? NoNodeType : node.nodeType;

                int nodeClass = ScanLabelClasses.ToPrefabClass(slot.Class);
                if (nodeClass != state.Class)
                {
                    state.Class = nodeClass;
                    view.SetNodeClass(i, nodeClass);
                }
                // An enemy tag's threat corners, set when they change. A threat tag reads UNKNOWN ENTITY until its
                // creature is in the bestiary; any other tag reads vanilla's header.
                bool threat = framed && ScanPrefabRules.IsThreat(threatTags, slot.Class);
                int threatState = threat ? 1 : 0;
                if (threatState != state.Threat)
                {
                    state.Threat = threatState;
                    view.SetNodeThreat(i, threat);
                }

                // Metres from the local player's eye while visible, -1 unknown. A hiding node keeps its last box and texts
                // through its Hide, so the stock name never flashes in it.
                float distance = visible && eyed && node != null ? Vector3.Distance(eye, node.transform.position) : -1f;
                if (visible)
                {
                    string header = slot.Header;
                    if (threat && node != null)
                        header = ScanPrefabRules.ThreatHeader(header, threatTags, true, ScanBestiary.IsKnown(node.creatureScanID, scanned));
                    state.ShownHeader = header;
                    state.Distance = distance;
                    PlaceBox(state, slot, camera, flip, frame, centre);
                }

                // A fresh instance starts every node at rest, so a node already on screen appears on it as well.
                // Otherwise the first arrival after a ping starts the armed sweep, and while it runs the node waits until
                // the ring passes its distance. Every appear edge first cuts the slot's motion, so an element vanilla
                // shows again grows from nothing, never from its last box. A tag its marker stands in for keeps its
                // appear edge until it shows again.
                if ((!suppressed && slot.TakeAppeared()) || (fresh && visible))
                {
                    view.CutNode(i);
                    state.Appeared = false;
                    state.Replay = false;
                    if (fresh || _sweep.Schedule(i, distance, slot.Class == ScanLabelClass.Scrap, slot.Value, now))
                        StartAppear(view, i, state);
                }
                else if (visible && _sweep.TakeDue(i, now))
                {
                    // A due tag appears on its first visible frame (its node object is active only then), so one parked
                    // off screen past its due time appears when it comes back.
                    StartAppear(view, i, state);
                }
                else if (returning && !_sweep.Holds(i))
                {
                    // The marker stood in for this tag and no longer does: the tag appears again (a held one waits for
                    // the ring as before).
                    StartAppear(view, i, state);
                }
                else if (visible && state.Replay && ReplayDue(state, distance, sweepReveal, now))
                {
                    // A rescan: the showing box shrinks and grows again at its own due time.
                    state.Replay = false;
                    view.PlayNodeAppear(i);
                }

                // The pinned node's full tag shows this frame, so its marker steps aside. On the hold's firing frame each
                // visible scrap tag no player holds is a candidate.
                if (visible && !_sweep.Holds(i) && pinSlot >= 0)
                    _pinTagShown[pinSlot] = true;
                if (firePin)
                {
                    bool offered = framed && slot.Visible;
                    GrabbableObject item = offered && node != null ? node.GetComponentInParent<GrabbableObject>() : null;
                    pick.Offer(i, offered, slot.Class, slot.Value, item != null && item.isHeld);
                }

                // Only a box that has appeared takes part in the merge.
                state.Candidate = visible && state.Appeared;
                if (state.Candidate)
                    _merge.Add(i, state.Min, state.Max, (int)slot.Class, slot.Header, state.Order);
            }

            _merge.Solve();
            int drawn = 0;
            for (int i = 0; i < count; i++)
            {
                NodeState state = _nodes[i];
                ScanSlot slot = model.Slot(i);
                // A member absorbed into a group draws nothing, through its hide too. A slot out of this frame's merge
                // (hiding, or held by the sweep) keeps its last answer, except a drawing slot leaving while its group
                // stays: it steps aside at once for the group's next drawing slot. A slot that draws is its group's
                // representative.
                bool merged = _merge.Absorbed(i);
                if (state.Shown && !merged)
                {
                    int members = state.Candidate ? _merge.MemberCount(i) : 1;
                    if (members > 1)
                    {
                        ScanPrefabRules.ClampBox(_merge.UnionMin(i), _merge.UnionMax(i), _pixel, _screenMin, _screenMax, _laneY,
                            out Vector2 groupCentre, out Vector2 groupSize);
                        state.Centre = groupCentre;
                        state.Size = groupSize;
                    }

                    BuildTexts(model, state, i, slot, members, showDistance);
                    if (!_sweep.Holds(i))
                        drawn++;
                }

                view.SetNode(i, new HudScanNode(state.Centre, state.Size, state.Header, state.HeaderTail, state.Sub,
                    state.AccentStart, state.AccentEnd, state.Barcode, state.Shown || (framed && unscaledNow < state.HideEnd),
                    merged, state.Distance));
            }

            // A frame with a box drawn counts as a scan frame in the Pilot's cost line.
            if (drawn > 0)
                VisorFrameCost.ScanShown(drawn);
            // The pulse every threat tag shares this frame, then the pick's pin and the pin layer, which follow
            // hold-to-pin's pins whether or not the total shows.
            view.SetThreatPulse(threatTags ? ScanPrefabRules.ThreatPulse(unscaledNow) : 1f);
            if (pick.Best >= 0)
                PinPicked(pick.Best, model.Slot(pick.Best).Node, unscaledNow);
            view.SetSweep(_sweep.Progress(now));
            PresentPins(view, pinOnHold, frame, camera, flip, showDistance, unscaledNow);

            ScanTotal total = model.Total;
            if (total == null)
                return;

            bool totalVisible = total.Visible;
            if (totalVisible)
            {
                _totalHideEnds = 0f;
            }
            else if (_totalShown)
            {
                view.PlayHide();
                _totalHideEnds = unscaledNow + TotalHideSeconds;
            }
            _totalShown = totalVisible;
            if (sweepReveal)
            {
                // Vanilla's total less the scrap still held, so it counts up as scrap tags appear; a merge changes neither
                // the value nor the count. Read only while the total shows: vanilla zeroes its total on the frame it hides
                // it (UpdateScanNodes), so the hide tail keeps the last tally and bar, as it keeps vanilla's last text with
                // the sweep reveal off.
                if (totalVisible)
                {
                    HUDManager hud = model.Hud;
                    int value = _sweep.TallyValue(hud != null ? hud.totalScrapScanned : 0);
                    int items = _sweep.TallyItems(ScanPrefabRules.CountScrap(_nodeTypes, count));
                    if (!_totalTally || value != _tallyValue || items != _tallyItems)
                    {
                        _totalTally = true;
                        _tallyValue = value;
                        _tallyItems = items;
                        _totalText = ScanPrefabRules.TallyText(value, items);
                    }
                    TimeOfDay time = TimeOfDay.Instance;
                    _tallyBar = time != null ? ScanPrefabRules.QuotaFraction(value, time.profitQuota, time.quotaFulfilled) : 0f;
                }
                view.SetTotalBar(_tallyBar);
            }
            else
            {
                if (_totalTally || !ReferenceEquals(total.Text, _totalSource))
                {
                    _totalTally = false;
                    _totalSource = total.Text;
                    _totalText = ScanPrefabRules.TotalText(total.Text);
                }
                _tallyBar = -1f;
                view.SetTotalBar(-1f);
            }
            view.SetTotal(_totalText, totalVisible || unscaledNow < _totalHideEnds);
            if (total.TakeAppeared())
                view.PlayShow();
        }

        // The box's room this frame, in the prefab root's units: screen pixels per unit (root height / 1080), the
        // player screen's rect (the root's own rect without a player screen), and the hotbar lane's top. The screen rect
        // goes to the view, which keeps tags inside it.
        private void SetBoxSpace(IHudScanView view, RectTransform frame, Vector2 centre, bool screened)
        {
            Rect rect = frame.rect;
            _pixel = rect.height / ReferenceHeight;
            Vector2 min = rect.min - centre;
            Vector2 max = rect.max - centre;
            if (screened)
            {
                min = max = _screen[0];
                for (int c = 1; c < _screen.Length; c++)
                {
                    min = Vector2.Min(min, _screen[c]);
                    max = Vector2.Max(max, _screen[c]);
                }
            }

            _screenMin = min;
            _screenMax = max;
            _laneY = rect.yMin - centre.y + ScanPrefabRules.LaneRootUnits;
            view.SetScreen(min, max);
        }

        // The slot's box appears: it joins the merge as the newest arrival.
        private void StartAppear(IHudScanView view, int index, NodeState state)
        {
            state.Appeared = true;
            state.Order = _appearSequence++;
            state.Replay = false;
            view.PlayNodeAppear(index);
        }

        // Whether a replay marked by PlayWave is due: with the sweep reveal at the sweep's start plus its delay for the
        // node's distance, as a new arrival's, read once the ring runs; an armed sweep waits for its start, and one that
        // already ended leaves nothing to wait for. With the sweep reveal off at once.
        private bool ReplayDue(NodeState state, float distance, bool sweepReveal, float now)
        {
            if (!sweepReveal)
                return true;

            if (!state.ReplayTimed)
            {
                if (!_sweep.IsRunning(now))
                    return !_sweep.Armed;

                state.ReplayDue = now - _sweep.Progress(now) * ScanPrefabRules.SweepSeconds + ScanPrefabRules.SweepDelay(distance);
                state.ReplayTimed = true;
            }

            return now >= state.ReplayDue;
        }

        // A drawing slot's tag texts: the shown name with its group's count, the second line (a scrap stack lists its
        // members' values) and the barcode of the vanilla name. The nearest member's metres read on it and order the
        // layout. Built again only when the membership, a value, the rounded metres, a text or a setting changes.
        private void BuildTexts(ScanViewModel model, NodeState state, int index, ScanSlot slot, int members, bool showDistance)
        {
            float nearest = -1f;
            for (int k = 0; k < members; k++)
            {
                int member = state.Candidate ? _merge.Member(index, k) : index;
                float distance = _nodes[member].Distance;
                if (distance >= 0f && (nearest < 0f || distance < nearest))
                    nearest = distance;
                int value = model.Slot(member).Value;
                _stackValues[k] = value;
            }

            state.Distance = nearest;
            int meters = nearest >= 0f ? Mathf.RoundToInt(nearest) : -1;
            int version = state.Candidate ? _merge.Version(index) : -1;
            if (state.TextBuilt && version == state.KeyVersion && ValuesUnchanged(state, members) && meters == state.KeyMeters
                && showDistance == state.KeyDistance && slot.Class == state.KeyClass
                && string.Equals(state.ShownHeader, state.KeyHeader, StringComparison.Ordinal)
                && string.Equals(slot.Header, state.KeyVanilla, StringComparison.Ordinal)
                && string.Equals(slot.Subtext, state.KeySub, StringComparison.Ordinal))
                return;

            state.TextBuilt = true;
            state.KeyVersion = version;
            Array.Copy(_stackValues, state.KeyValues, members);
            state.KeyMemberCount = members;
            state.KeyMeters = meters;
            state.KeyDistance = showDistance;
            state.KeyClass = slot.Class;
            state.KeyHeader = state.ShownHeader;
            state.KeyVanilla = slot.Header;
            state.KeySub = slot.Subtext;
            state.Header = ScanPrefabRules.HeaderText(state.ShownHeader, members, out state.HeaderTail);
            state.Sub = slot.Class == ScanLabelClass.Scrap && members > 1
                ? ScanPrefabRules.ScrapStackText(_stackValues, members, _stackSorted, meters, showDistance, out state.AccentStart, out state.AccentEnd)
                : ScanPrefabRules.SecondLine(slot.Class, slot.Value, slot.Subtext, meters, showDistance, out state.AccentStart, out state.AccentEnd);
            state.Barcode = slot.Class == ScanLabelClass.Scrap ? HudBarcode.IndexFor(slot.Header) : -1;
        }

        private bool ValuesUnchanged(NodeState state, int members)
        {
            if (members != state.KeyMemberCount)
                return false;
            for (int k = 0; k < members; k++)
                if (_stackValues[k] != state.KeyValues[k])
                    return false;
            return true;
        }

        // #1523 (K2): the hold fired on slot `index`'s node. Core pins it with hold-to-pin as owner: a free slot, else in
        // place of hold-to-pin's oldest pin, else (all four held by other owners) refused, which changes nothing. Once it
        // holds, each unreleased record whose pin Core no longer holds for hold-to-pin (the one it replaced) is dropped
        // first; a released record (its pin already ended in Core) keeps fading out until PresentPins drops it. Then a
        // record follows the new pin with a fresh label (a re-pinned node refreshes its own): in a free slot, so a pickup
        // fade runs to its end, or with all four slots taken in place of the oldest released record (ScanPins.Add).
        private void PinPicked(int index, ScanNodeProperties node, float now)
        {
            if (!PinnedScanNodes.Pin(node, ScanPins<ScanNodeProperties>.PinSeconds, PinOwner))
                return;

            for (int s = 0; s < PinCapacity; s++)
            {
                if (_pins.Active(s) && !_pins.Released(s) && !PinnedScanNodes.IsPinnedBy(_pins.Node(s), PinOwner))
                    ForgetPin(s);
            }

            int slot = _pins.Add(node, now);
            _pinItems[slot] = node.GetComponentInParent<GrabbableObject>();
            _pinTexts[slot].Forget();
            // The slot loop ran before the pin: its tag showed this frame unless a marker already stood in for it (a
            // re-pin), so no marker flashes over a tag for a frame.
            _pinTagShown[slot] = _nodes[index].Shown && !_sweep.Holds(index);
        }

        // #1523 (K2): hold-to-pin's markers, every frame the prefab view is presented. Pin On Hold off ends every pin. A
        // pin whose item is picked up or whose node is destroyed ends in Core at once and fades out over
        // PinReleaseFadeSeconds (a destroyed node hides at once: it cannot be projected). A record Core no longer holds
        // for hold-to-pin (a contract pin took the slot, the ship left, a scene unloaded, it expired) or whose pin ended is
        // dropped. A pin draws while its node's full tag does not show (always once released): a dot and label on the
        // node's projected point or, off screen or behind the camera, an arrow PinEdgeMarginPx in from the player
        // screen's edge where the direction from its centre leaves it, pointing that way. Nothing draws without the
        // gameplay camera and the player screen.
        private void PresentPins(IHudScanView view, bool pinOnHold, RectTransform frame, Camera camera, bool flip, bool showDistance, float now)
        {
            if (!pinOnHold)
            {
                ReleasePins(view);
                return;
            }

            // The margin in frame units (1080p px scaled by the frame's height), as fractions of the player screen.
            float insetX = 0f;
            float insetY = 0f;
            Vector2 middle = Vector2.zero;
            Vector3 eye = Vector3.zero;
            if (camera != null)
            {
                float margin = PinEdgeMarginPx * frame.rect.height / ReferenceHeight;
                float width = (_screen[3] - _screen[0]).magnitude;
                float height = (_screen[1] - _screen[0]).magnitude;
                insetX = width > 0f ? margin / width : 0f;
                insetY = height > 0f ? margin / height : 0f;
                middle = ScanPrefabRules.MapViewport(0.5f, 0.5f, _screen, flip);
                eye = camera.transform.position;
            }

            for (int s = 0; s < PinCapacity; s++)
            {
                if (!_pins.Active(s))
                {
                    HidePin(view, s);
                    continue;
                }

                ScanNodeProperties node = _pins.Node(s);
                bool destroyed = node == null;
                if (!_pins.Released(s))
                {
                    GrabbableObject item = _pinItems[s];
                    if (destroyed || (item != null && item.isHeld))
                    {
                        if (!destroyed && PinnedScanNodes.IsPinnedBy(node, PinOwner))
                            PinnedScanNodes.Unpin(node);
                        _pins.Release(s, now);
                    }
                    else if (!PinnedScanNodes.IsPinnedBy(node, PinOwner))
                    {
                        ForgetPin(s);
                        HidePin(view, s);
                        continue;
                    }
                }

                if (!_pins.Live(s, now))
                {
                    if (!destroyed && PinnedScanNodes.IsPinnedBy(node, PinOwner))
                        PinnedScanNodes.Unpin(node);
                    ForgetPin(s);
                    HidePin(view, s);
                    continue;
                }

                if (destroyed || camera == null || (_pinTagShown[s] && !_pins.Released(s)))
                {
                    HidePin(view, s);
                    continue;
                }

                // The edge arrow's angle is taken in frame units, so it follows the flipped camera as the point does.
                Vector3 position = node.transform.position;
                bool onScreen = ScanPrefabRules.PinPlacement(camera.WorldToViewportPoint(position), insetX, insetY, out Vector2 placed, out _);
                Vector2 point = ScanPrefabRules.MapViewport(placed.x, placed.y, _screen, flip);
                float angle = onScreen ? 0f : Mathf.Atan2(point.y - middle.y, point.x - middle.x) * Mathf.Rad2Deg;
                int meters = showDistance ? Mathf.RoundToInt(Vector3.Distance(eye, position)) : -1;
                ReadPin(s, node, meters, out HudScanPin pin, point, _pins.Alpha(s, now), !onScreen, angle);
                view.SetPin(s, pin);
                _pinDrawn[s] = true;
            }
        }

        // Pin slot `s`'s tag texts, the name read as the node's tag reads it (an override's header, else vanilla's): the
        // bracketed name and the second line (PINNED · $62 · 12 m), built again only when the name, the value or the
        // metres (-1 with Show Distance off) change.
        private void ReadPin(int s, ScanNodeProperties node, int meters, out HudScanPin pin, Vector2 point, float alpha, bool edge, float angle)
        {
            string name = ScanNodeLabelOverrides.TryGet(node, out ScanNodeLabel label) && label.Header != null
                ? label.Header
                : node.headerText;
            PinText text = _pinTexts[s];
            int value = node.scrapValue;
            if (!text.Built || meters != text.Meters || value != text.Value || !string.Equals(name, text.Source, StringComparison.Ordinal))
            {
                text.Built = true;
                text.Source = name;
                text.Value = value;
                text.Meters = meters;
                text.Name = ScanPrefabRules.HeaderText(name, 1, out _);
                text.Sub = ScanPrefabRules.PinText(value, meters, meters >= 0, out text.AccentStart, out text.AccentEnd);
                text.Barcode = HudBarcode.IndexFor(name);
            }

            pin = new HudScanPin(point, text.Name, text.Sub, text.AccentStart, text.AccentEnd, text.Barcode, alpha, edge, angle);
        }

        // #1523 (K2): ends hold-to-pin: each pin it still holds in Core is unpinned (other owners' pins are left alone),
        // its records and markers go (a null view, one going away, is only forgotten) and an armed hold disarms.
        private void ReleasePins(IHudScanView view)
        {
            _pinHold.Cancel();
            for (int s = 0; s < PinCapacity; s++)
            {
                if (_pins.Active(s))
                {
                    ScanNodeProperties node = _pins.Node(s);
                    if (PinnedScanNodes.IsPinnedBy(node, PinOwner))
                        PinnedScanNodes.Unpin(node);
                    ForgetPin(s);
                }
                HidePin(view, s);
            }
        }

        // #1523 (K2): frees pin slot `s` and drops its references; the caller hides its marker.
        private void ForgetPin(int s)
        {
            _pins.Remove(s);
            _pinItems[s] = null;
            _pinTexts[s].Forget();
        }

        // #1523 (K2): hides pin slot `s`'s marker if it was drawn; a null view only forgets that it was.
        private void HidePin(IHudScanView view, int s)
        {
            if (!_pinDrawn[s])
                return;

            _pinDrawn[s] = false;
            if (view != null)
                view.SetPin(s, default);
        }

        // #1523 (K2): the scan key is down. Polls (never triggers) the PingScan action vanilla pings with
        // (HUDManager.OnEnable subscribes InputSystem.actions' PingScan), found again when the actions asset changes.
        private bool PingScanHeld()
        {
            InputActionAsset actions = InputSystem.actions;
            if (actions == null)
            {
                _pingActions = null;
                _pingAction = null;
                return false;
            }

            if (!ReferenceEquals(actions, _pingActions))
            {
                _pingActions = actions;
                _pingAction = actions.FindAction("PingScan", false);
            }
            return _pingAction != null && _pingAction.IsPressed();
        }

        // #1523 (K2): vanilla's bestiary (Terminal.scannedEnemyIDs, only read) through HUDManager's private terminalScript,
        // resolved once; null without it, which names every creature.
        private static List<int> ScannedEnemyIds(HUDManager hud)
        {
            if (!_terminalResolved)
            {
                _terminalResolved = true;
                try
                {
                    _terminalScript = AccessTools.FieldRefAccess<HUDManager, Terminal>("terminalScript");
                }
                catch (Exception e)
                {
                    UiPlugin.Log?.LogWarning($"[Y4NGZUI] HUDManager.terminalScript not found; Hairline threat tags name every creature: {e.Message}");
                }
            }

            Terminal terminal = hud != null && _terminalScript != null ? _terminalScript(hud) : null;
            return terminal != null ? terminal.scannedEnemyIDs : null;
        }

        // playerScreenRectTransform's world corners in frame units, for the object bounds; false without a player screen.
        private bool ReadScreen(HUDManager hud, RectTransform frame, Vector2 centre)
        {
            RectTransform screen = hud != null ? hud.playerScreenRectTransform : null;
            if (screen == null)
                return false;

            screen.GetWorldCorners(ScreenCorners);
            for (int c = 0; c < ScreenCorners.Length; c++)
                _screen[c] = ToFrame(frame, centre, ScreenCorners[c]);
            return true;
        }

        private static Vector2 ToFrame(RectTransform frame, Vector2 centre, Vector3 world)
        {
            Vector3 local = frame.InverseTransformPoint(world);
            return new Vector2(local.x - centre.x, local.y - centre.y);
        }

        // Vanilla projects scan nodes through the local player's gameplay camera (HUDManager.Update); so does the visor scan.
        internal static Camera GameplayCamera()
        {
            GameNetworkManager network = GameNetworkManager.Instance;
            PlayerControllerB player = network != null ? network.localPlayerController : null;
            return player != null ? player.gameplayCamera : null;
        }

        // The node's bounds renderers, once per assignment, into the node's fixed buffer: the item's (a
        // GrabbableObject above the node), else the creature's two renderer arrays (an EnemyAI above it), else every
        // renderer under the node's parent. Each passes ScanPrefabRules.IsBoundsRenderer; more than the buffer holds keep
        // the largest by bounds volume. On a Pilot run it logs the node's name, its eligible and its kept renderers.
        private static void ResolveBounds(NodeState state, ScanNodeProperties node)
        {
            state.RendererCount = 0;
            Array.Clear(state.Renderers, 0, state.Renderers.Length);
            if (node == null)
                return;

            Found.Clear();
            GrabbableObject item = node.GetComponentInParent<GrabbableObject>();
            EnemyAI enemy = item == null ? node.GetComponentInParent<EnemyAI>() : null;
            if (item != null)
            {
                item.GetComponentsInChildren(false, Found);
            }
            else if (enemy != null)
            {
                if (enemy.skinnedMeshRenderers != null)
                    Found.AddRange(enemy.skinnedMeshRenderers);
                if (enemy.meshRenderers != null)
                    Found.AddRange(enemy.meshRenderers);
            }
            else if (node.transform.parent != null)
            {
                node.transform.parent.GetComponentsInChildren(false, Found);
            }

            Eligible.Clear();
            for (int r = 0; r < Found.Count; r++)
            {
                if (IsBoundsRenderer(Found[r]))
                    Eligible.Add(Found[r]);
            }

            int eligible = Eligible.Count;
            int kept = Math.Min(eligible, ScanPrefabRules.BoundsKeep);
            if (eligible <= ScanPrefabRules.BoundsKeep)
            {
                for (int r = 0; r < eligible; r++)
                    state.Renderers[r] = Eligible[r];
            }
            else
            {
                if (_volumes.Length < eligible)
                    Array.Resize(ref _volumes, eligible);
                for (int r = 0; r < eligible; r++)
                {
                    Vector3 size = Eligible[r].bounds.size;
                    _volumes[r] = size.x * size.y * size.z;
                }

                kept = ScanPrefabRules.KeepLargest(_volumes, eligible, ScanPrefabRules.BoundsKeep, _picked);
                for (int r = 0; r < kept; r++)
                    state.Renderers[r] = Eligible[_picked[r]];
            }

            state.RendererCount = kept;
            Found.Clear();
            Eligible.Clear();
            if (VisorPostFxHost.PilotLines)
                UiPlugin.Log?.LogInfo($"[Y4NGZUI] Scan bounds: '{node.name}' ({node.headerText}) {eligible} eligible renderers, {kept} kept.");
        }

        // The Unity facts ScanPrefabRules.IsBoundsRenderer takes for one renderer.
        private static bool IsBoundsRenderer(Renderer renderer)
        {
            if (renderer == null)
                return false;

            bool meshOrSkinned = false;
            bool hasMesh = false;
            if (renderer is SkinnedMeshRenderer skinned)
            {
                meshOrSkinned = true;
                hasMesh = skinned.sharedMesh != null;
            }
            else if (renderer is MeshRenderer)
            {
                meshOrSkinned = true;
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                hasMesh = filter != null && filter.sharedMesh != null;
            }

            if (_radarLayer == UnresolvedLayer)
                _radarLayer = LayerMask.NameToLayer("MapRadar");
            GameObject owner = renderer.gameObject;
            return ScanPrefabRules.IsBoundsRenderer(meshOrSkinned, hasMesh, renderer.enabled, owner.activeInHierarchy,
                owner.layer == _radarLayer, renderer.GetComponentInParent<Canvas>() != null);
        }

        // The union, in world space, of the bounds of the node's buffered renderers that are still alive,
        // enabled and active (a destroyed one reads Unity-null); false when none is left or the union has no size.
        private static bool JoinWorldBounds(NodeState state, out Vector3 min, out Vector3 max)
        {
            int joined = 0;
            for (int r = 0; r < state.RendererCount; r++)
            {
                Renderer renderer = state.Renderers[r];
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                    continue;

                Bounds bounds = renderer.bounds;
                JoinMins[joined] = bounds.min;
                JoinMaxs[joined] = bounds.max;
                joined++;
            }

            return ScanPrefabRules.JoinBounds(JoinMins, JoinMaxs, joined, out min, out max);
        }

        // The box the node draws, in the prefab root's units: the 8 corners of its joined bounds through the
        // gameplay camera and the player screen (ScreenBox), clamped to 40..720 px and clipped to the screen and the hotbar
        // lane (ClampBox). A corner behind the camera: FallbackBox about the stock element's point. No camera, no renderer or
        // a failed join: the 40 px box on that point.
        private void PlaceBox(NodeState state, ScanSlot slot, Camera camera, bool flip, RectTransform frame, Vector2 frameCentre)
        {
            Vector2 centre;
            Vector2 size;
            if (camera != null && JoinWorldBounds(state, out Vector3 min, out Vector3 max))
            {
                for (int c = 0; c < ScanPrefabRules.BoundsCorners; c++)
                {
                    var corner = new Vector3(
                        (c & 1) == 0 ? min.x : max.x,
                        (c & 2) == 0 ? min.y : max.y,
                        (c & 4) == 0 ? min.z : max.z);
                    ViewportCorners[c] = camera.WorldToViewportPoint(corner);
                }

                if (ScanPrefabRules.ScreenBox(ViewportCorners, ScanPrefabRules.BoundsCorners, _screen, flip, out Vector2 low, out Vector2 high))
                    ScanPrefabRules.ClampBox(low, high, _pixel, _screenMin, _screenMax, _laneY, out centre, out size);
                else
                    ScanPrefabRules.FallbackBox(ToFrame(frame, frameCentre, slot.Position), _pixel, _screenMin, _screenMax, _laneY, out centre, out size);
            }
            else
            {
                Vector2 point = ToFrame(frame, frameCentre, slot.Position);
                ScanPrefabRules.ClampBox(point, point, _pixel, _screenMin, _screenMax, _laneY, out centre, out size);
            }

            state.Centre = centre;
            state.Size = size;
            state.Min = centre - size * 0.5f;
            state.Max = centre + size * 0.5f;
        }

        private void ResizeViews(int count)
        {
            for (int i = count; i < _views.Length; i++)
            {
                if (_views[i] != null && _views[i].Root != null)
                    UnityEngine.Object.Destroy(_views[i].Root.gameObject);
            }
            Array.Resize(ref _views, count);
        }

        private void PresentSlot(ScanSlot slot, int index)
        {
            SlotView view = _views[index];
            if (!slot.Visible)
            {
                if (view != null)
                    view.SetShown(false);
                // Text, style and position stay pending until the slot is shown again.
                slot.Consume(ScanChanges.Visibility);
                return;
            }

            ScanChanges changes = slot.Changes;
            if (view == null)
            {
                view = new SlotView(_root, index, slot.StockHeader, slot.StockSubtext);
                _views[index] = view;
                changes = ScanChanges.All;
            }

            if (view.Look != _look)
                view.ApplyBare(_scale, _look);
            if ((changes & ScanChanges.Text) != 0)
                view.SetText(slot.Header, slot.Subtext);
            if ((changes & ScanChanges.Position) != 0)
                view.Root.position = slot.Position;
            view.SetShown(true);
            bool appeared = slot.TakeAppeared();
            slot.Consume(ScanChanges.All);
            if (appeared)
                PlayNodeAppear();
        }

        private void PresentTotal(ScanTotal total)
        {
            if (!total.Visible)
            {
                if (_total != null)
                    _total.SetShown(false);
                total.Consume(ScanChanges.Visibility);
                return;
            }

            ScanChanges changes = total.Changes;
            if (_total == null)
            {
                _total = new LabelPlate(_root, "Scan total", total.Source, Centre, TextAlignmentOptions.Center);
                changes = ScanChanges.All;
            }

            bool restyled = _total.Look != _look;
            if (restyled)
                _total.ApplyBare(Vector2.zero, new Vector2(TotalWidth, TotalHeight), HeaderFontSize, _scale, _look);
            if ((changes & ScanChanges.Text) != 0)
                _total.Text.text = total.Text ?? string.Empty;
            // The total plate sits directly on the overlay root and ApplyBare lays it out at the
            // root's origin, so a restyle re-places it on the mirrored anchor. A slot's plates
            // are laid out inside the slot root, which a restyle never moves.
            if (restyled || (changes & ScanChanges.Position) != 0)
                _total.Root.position = total.Anchor;
            _total.SetShown(true);
            bool appeared = total.TakeAppeared();
            total.Consume(ScanChanges.All);
            if (appeared)
                _themeSlot.PlayCue(HudMotionCue.Show);
        }

        private static RectTransform CreateRect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private static NodeState[] NewNodes()
        {
            var nodes = new NodeState[PrefabNodeCount];
            for (int i = 0; i < nodes.Length; i++)
                nodes[i] = new NodeState();
            return nodes;
        }

        private static PinText[] NewPinTexts()
        {
            var texts = new PinText[PinCapacity];
            for (int i = 0; i < texts.Length; i++)
                texts[i] = new PinText();
            return texts;
        }

        /// <summary>
        /// One Scan prefab node's overlay-side state: the renderers its box stands on, its motion edges, the box last
        /// computed and the tag texts last built with the keys they were built from. Allocated once per slot.
        /// </summary>
        private sealed class NodeState
        {
            // The node the state was resolved for, its bounds renderers (the largest few) and how many are kept.
            internal ScanNodeProperties Node;
            internal readonly Renderer[] Renderers = new Renderer[ScanPrefabRules.BoundsKeep];
            internal int RendererCount;

            // The class and threat flag last set on the view, whether the node showed last frame and when its hide ends.
            internal int Class;
            internal int Threat;
            internal bool Shown;
            internal float HideEnd;

            // Whether the box has appeared and in which order, whether it takes part in this frame's merge, and a rescan's
            // replay: marked, whether its due time is read yet, and that time on the sweep's clock.
            internal bool Appeared;
            internal int Order;
            internal bool Candidate;
            internal bool Replay;
            internal bool ReplayTimed;
            internal float ReplayDue;

            // The node's own box (corners, centre, size) in root units, the box drawn (a group's union for its
            // representative) and the metres to the node (the nearest member's for a representative), -1 unknown.
            internal Vector2 Min;
            internal Vector2 Max;
            internal Vector2 Centre;
            internal Vector2 Size;
            internal float Distance;

            // The tag texts and the keys they were built from.
            internal string ShownHeader;
            internal bool TextBuilt;
            internal int KeyVersion;
            internal readonly int[] KeyValues = new int[ScanBoxMerge.Capacity];
            internal int KeyMemberCount;
            internal int KeyMeters;
            internal bool KeyDistance;
            internal ScanLabelClass KeyClass;
            internal string KeyHeader;
            internal string KeyVanilla;
            internal string KeySub;
            internal string Header;
            internal int HeaderTail;
            internal string Sub;
            internal int AccentStart;
            internal int AccentEnd;
            internal int Barcode;

            internal NodeState()
            {
                Reset();
            }

            /// <summary>Forgets everything: no node, no bounds, no motion edge, no box, no text.</summary>
            internal void Reset()
            {
                Node = null;
                Array.Clear(Renderers, 0, Renderers.Length);
                RendererCount = 0;
                Class = NoClass;
                Threat = NoThreat;
                Shown = false;
                HideEnd = 0f;
                Appeared = false;
                Order = 0;
                Candidate = false;
                Replay = false;
                ReplayTimed = false;
                ReplayDue = 0f;
                Min = Max = Centre = Size = Vector2.zero;
                Distance = -1f;
                ShownHeader = null;
                KeyHeader = KeyVanilla = KeySub = null;
                ForgetTexts();
            }

            /// <summary>Forgets the tag texts, so a new node never shows its slot's last ones.</summary>
            internal void ForgetTexts()
            {
                TextBuilt = false;
                KeyMemberCount = 0;
                Header = Sub = string.Empty;
                HeaderTail = AccentStart = AccentEnd = 0;
                Barcode = -1;
            }
        }

        /// <summary>One pin slot's tag texts and the key they were built from.</summary>
        private sealed class PinText
        {
            internal bool Built;
            internal string Source;
            internal int Value;
            internal int Meters;
            internal string Name;
            internal string Sub;
            internal int AccentStart;
            internal int AccentEnd;
            internal int Barcode;

            /// <summary>The next frame builds the texts again.</summary>
            internal void Forget()
            {
                Built = false;
                Source = null;
            }
        }

        /// <summary>One slot's label: the header plate and the subtext plate.</summary>
        private sealed class SlotView
        {
            internal readonly RectTransform Root;
            private readonly LabelPlate _header;
            private readonly LabelPlate _subtext;
            // New GameObjects start active.
            private bool _shown = true;

            internal SlotView(RectTransform parent, int index, TMP_Text headerSource, TMP_Text subtextSource)
            {
                Root = CreateRect(parent, "Scan label " + index);
                Root.anchorMin = Centre;
                Root.anchorMax = Centre;
                Root.pivot = Centre;
                Root.sizeDelta = Vector2.zero;

                _header = new LabelPlate(Root, "Header", headerSource, Vector2.zero, TextAlignmentOptions.MidlineLeft);
                _subtext = new LabelPlate(Root, "Subtext", subtextSource, Vector2.zero, TextAlignmentOptions.MidlineLeft);
            }

            internal int Look { get; private set; } = -1;

            internal LabelPlate Header => _header;

            internal LabelPlate Subtext => _subtext;

            /// <summary>#1523 (T2): unthemed, the label is its two texts at the stock layout, with no chrome.</summary>
            internal void ApplyBare(float scale, int look)
            {
                Look = look;
                _header.ApplyBare(new Vector2(BoxLeft, HeaderBottom), new Vector2(HeaderRight - BoxLeft, HeaderTop - HeaderBottom),
                    HeaderFontSize, scale, look);
                _subtext.ApplyBare(new Vector2(BoxLeft, SubtextBottom), new Vector2(SubtextRight - BoxLeft, SubtextTop - SubtextBottom),
                    SubtextFontSize, scale, look);
            }

            internal void SetText(string header, string subtext)
            {
                _header.Text.text = header ?? string.Empty;
                _subtext.Text.text = subtext ?? string.Empty;
            }

            internal void SetShown(bool shown)
            {
                if (_shown == shown)
                    return;
                _shown = shown;
                Root.gameObject.SetActive(shown);
            }
        }

        /// <summary>A text on its plate rect, which draws nothing itself; the header, the subtext and the total.</summary>
        private sealed class LabelPlate
        {
            internal readonly RectTransform Root;
            internal readonly TextMeshProUGUI Text;
            private bool _shown = true;

            internal LabelPlate(Transform parent, string name, TMP_Text fontSource, Vector2 pivot, TextAlignmentOptions alignment)
            {
                Root = CreateRect(parent, name);
                Root.anchorMin = Centre;
                Root.anchorMax = Centre;
                Root.pivot = pivot;

                var textObject = CreateRect(Root, "Text");
                textObject.anchorMin = Vector2.zero;
                textObject.anchorMax = Vector2.one;
                textObject.pivot = Centre;
                Text = textObject.gameObject.AddComponent<TextMeshProUGUI>();
                // D2: the vanilla font and style, copied once from the stock text this label mirrors.
                if (fontSource != null)
                {
                    Text.font = fontSource.font;
                    Text.fontSharedMaterial = fontSource.fontSharedMaterial;
                    Text.fontStyle = fontSource.fontStyle;
                }
                Text.richText = true;
                Text.enableWordWrapping = false;
                Text.overflowMode = TextOverflowModes.Overflow;
                Text.alignment = alignment;
                Text.raycastTarget = false;
            }

            internal int Look { get; private set; } = -1;

            /// <summary>
            /// #1523 (T2): lays the plate out at <paramref name="position"/> with <paramref name="size"/>, both in
            /// 1080 units, with its text white at <paramref name="fontSize"/>.
            /// </summary>
            internal void ApplyBare(Vector2 position, Vector2 size, float fontSize, float scale, int look)
            {
                Look = look;
                Root.anchoredPosition = position * scale;
                Root.sizeDelta = size * scale;

                Text.color = Color.white;
                Text.fontSize = fontSize * scale;
                Text.rectTransform.offsetMin = new Vector2(TextInset * scale, 0f);
                Text.rectTransform.offsetMax = new Vector2(-TextInset * scale, 0f);
            }

            internal void SetShown(bool shown)
            {
                if (_shown == shown)
                    return;
                _shown = shown;
                Root.gameObject.SetActive(shown);
            }
        }
    }

    /// <summary>
    /// Drives the Scan renderer once per frame after every Update, and reports the overlay's
    /// root going away. Lives on the overlay root, so it dies with the HUD canvas.
    /// </summary>
    internal sealed class ScanOverlayDriver : MonoBehaviour
    {
        private void LateUpdate()
        {
            ScanRenderer.LateTick();
        }

        private void OnDestroy()
        {
            ScanRenderer.OnOverlayDestroyed(this);
        }
    }
}
