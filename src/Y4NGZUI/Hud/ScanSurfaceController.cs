using System;
using TMPro;
using UnityEngine;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>Who presents the scan this frame, as decided by the <c>UpdateScanNodes</c> mirror.</summary>
    internal enum ScanSurfaceRole
    {
        /// <summary>The stock scan elements, under the preset tint.</summary>
        Stock,

        /// <summary>Y4NGZUI's overlay; the stock elements are concealed.</summary>
        Rendered,

        /// <summary>A known third-party scan mod; nothing here touches the scan.</summary>
        Yielded
    }

    /// <summary>The Unity half of the Scan renderer, as the engine-light controller sees it.</summary>
    internal interface IScanOverlay
    {
        /// <summary>Builds the overlay on the HUD's gameplay host if needed, shows it and binds its theme (#1523 H2). False when no host exists.</summary>
        bool Show(HUDManager hud);

        /// <summary>Applies what changed in <paramref name="model"/> and consumes those changes.</summary>
        void Present(ScanViewModel model);

        /// <summary>Releases the overlay's theme (#1523 H2), then hides every label.</summary>
        void Hide();

        /// <summary>#1523 (H2): plays the theme's scan wave for a ping vanilla accepted; nothing while unthemed.</summary>
        void PlayWave();

        /// <summary>
        /// #1523 (S10): how many leading slots the overlay draws itself: the Scan prefab's
        /// <c>HudPrefabContract.ScanPath.NodeCount</c> nodes while a prefab view is bound, otherwise
        /// <see cref="int.MaxValue"/> (every slot). The stock elements past it stay on screen.
        /// </summary>
        int DrawnSlotCount { get; }

        /// <summary>Destroys the overlay; idempotent.</summary>
        void Destroy();
    }

    /// <summary>
    /// #1523 S3: the Scan surface's lifecycle, engine-light so ScanRendererRegression drives it
    /// with stubs and a fake <see cref="IScanOverlay"/>.
    ///
    /// <para><b>Active</b> exactly while a live HUD is bound and
    /// <see cref="HudSurfaceOwnership.OwnerOf"/>(<see cref="HudSurface.Scan"/>) is Y4NGZUI (the
    /// Vanilla theme resolves Stock, a loaded known scan mod resolves ThirdParty). Ownership is
    /// first asked from the first <c>UpdateScanNodes</c> postfix, never from plugin Awake. A gain
    /// activates on the next postfix; a loss is handled at once. Toward Stock (a hot theme switch
    /// to Vanilla, mode Off, the HUD going away, teardown) it is a full hand-back, release then
    /// preset tint; toward a third-party owner it is the release alone.</para>
    ///
    /// <para><b>Stock objects touched.</b> One <see cref="ScanStockConcealer"/> per pooled element
    /// and one on the total readout's branch (<c>GlobalScanInfo</c> in v81): a nested Canvas kept
    /// disabled while active, which no vanilla code and no <c>ScanObject</c> clip writes (v81
    /// <c>level3</c>, offline read). Not the element's <c>CanvasGroup</c>: every v81
    /// <c>ScanObject</c> root carries an authored one (alpha 0.68) that other code drives.
    /// Vanilla re-activates a mapped element with <c>SetActive(true)</c> (HUDManager.cs:1823-1826),
    /// and a mod's every-frame fade zeroed that group in OnEnable and rewrote its alpha each Update, so a one-shot
    /// alpha-0 claim on it came back to its captured alpha and the stock boxes, rings and
    /// text drew under the custom label (#1523 P3). Y4NGZUI's own <c>ScanNodeFadeDriver</c> (HudFeedback.cs, behind
    /// <c>[Elements] Pickup And Scan Feedback</c>) fades for 0.18 s after an activation, but is gated off while this
    /// controller conceals the elements. This class never writes that group; a hand-back
    /// leaves its alpha with whoever wrote it last. Per element rather than on the shared
    /// <c>ObjectScanner</c> parent because Contracted's <c>SurveyDeploymentScan</c> instantiates
    /// its survey marks under that parent from <c>scanElements[0]</c> and fades their own group
    /// (SurveyDeploymentScan.cs:62-71,118-127): a parent concealment would hide them too, and a
    /// mark copied from a concealed element strips the copied concealment itself. #1523 (S10): only the
    /// elements the overlay draws (<see cref="IScanOverlay.DrawnSlotCount"/>, the Scan prefab's 16 nodes)
    /// and the total's branch are concealed; an element past them keeps its stock look, and a theme switch
    /// that moves the line conceals or reveals the elements in between on the next LateUpdate.</para>
    /// </summary>
    internal sealed class ScanSurfaceController
    {
        private static readonly Transform[] NoRoots = new Transform[0];
        private static readonly ScanStockConcealer[] NoConcealers = new ScanStockConcealer[0];

        private readonly IScanOverlay _overlay;
        private readonly Action _requestStockTint;
        private readonly Action _restoreStock;
        private readonly ScanViewModel _model = new ScanViewModel();

        // The HUD whose stock roots and hand-back list are prepared. Outlives a deactivation, so
        // a re-activation on the same HUD reuses them.
        private HUDManager _stockHud;
        private Transform[] _roots = NoRoots;
        private ScanStockConcealer[] _concealers = NoConcealers;
        private object[] _handedBack;
        // #1523 (S10): how many of _roots are pooled elements (the total's branch follows them), and the
        // overlay's DrawnSlotCount the live concealment follows.
        private int _elementCount;
        private int _concealedSlots;

        private bool _active;
        private bool _subscribed;
        private bool _mirroredThisFrame;

        /// <param name="overlay">The presentation.</param>
        /// <param name="requestStockTint">Asks the preset recolor to tint the stock scan at once.</param>
        internal ScanSurfaceController(IScanOverlay overlay, Action requestStockTint)
        {
            _overlay = overlay;
            _requestStockTint = requestStockTint;
            _restoreStock = RestoreStock;
        }

        /// <summary>Subscribes the hot switch. Resolves nothing.</summary>
        internal void Subscribe()
        {
            if (_subscribed)
                return;
            _subscribed = true;
            HudSurfaceOwnership.OwnershipChanged += OnOwnershipChanged;
        }

        /// <summary>The <c>AssignNodeToUIElement</c> postfix.</summary>
        internal void OnNodeAssigned(HUDManager hud, ScanNodeProperties node)
        {
            if (_active && ReferenceEquals(hud, _model.Hud))
                _model.OnNodeAssigned(node);
        }

        /// <summary>
        /// #1523 (H2): the <c>PingScan_performed</c> postfix, with <c>playerPingingScan</c> read before the
        /// call (null when the reading prefix did not run) and after it. A ping vanilla accepted
        /// (<see cref="ScanPingGate"/>) plays the theme's scan wave only while this controller renders the
        /// scan: the stock scan (Vanilla, mode Off) keeps vanilla's own effect and a third-party owner its
        /// own, so neither gets an overlay call, and a refused or skipped ping plays nothing.
        /// </summary>
        internal void OnScanPinged(HUDManager hud, float? pingBefore, float pingAfter)
        {
            if (_active && ReferenceEquals(hud, _model.Hud) && ScanPingGate.Accepted(pingBefore, pingAfter))
                _overlay.PlayWave();
        }

        /// <summary>
        /// The <c>UpdateScanNodes</c> postfix: activates or hands back by ownership, mirrors when
        /// active, and tells the caller whether the stock scan is the one on screen.
        /// </summary>
        internal ScanSurfaceRole OnUpdateScanNodes(HUDManager hud)
        {
            HudSurfaceOwnerKind owner = HudSurfaceOwnership.OwnerOf(HudSurface.Scan).Kind;
            if (owner != HudSurfaceOwnerKind.Y4ngzUi)
            {
                Deactivate();
                return owner == HudSurfaceOwnerKind.ThirdParty ? ScanSurfaceRole.Yielded : ScanSurfaceRole.Stock;
            }

            if (!Activate(hud))
                return ScanSurfaceRole.Stock;

            _model.Mirror();
            _mirroredThisFrame = true;
            return ScanSurfaceRole.Rendered;
        }

        /// <summary>
        /// The overlay's LateUpdate: hands back a destroyed HUD, hides what vanilla deactivated on
        /// a frame without <c>UpdateScanNodes</c>, mirrors the total and presents.
        /// </summary>
        internal void LateTick()
        {
            if (!_active)
                return;

            if (_model.Hud == null)
            {
                Deactivate();
                return;
            }

            if (!_mirroredThisFrame)
                _model.SyncVisibility();
            _mirroredThisFrame = false;
            // #1523 (S10): a theme switch moved how many slots the overlay draws itself.
            int drawn = _overlay.DrawnSlotCount;
            if (drawn != _concealedSlots)
                FollowDrawnSlots(drawn);
            _model.MirrorTotal();
            _overlay.Present(_model);
        }

        /// <summary>The overlay was destroyed under a running controller (scene change, host rebuilt).</summary>
        internal void OnOverlayDestroyed()
        {
            Deactivate();
        }

        /// <summary>Hands the stock scan back, drops the bound HUD and destroys the overlay. Idempotent.</summary>
        internal void Shutdown()
        {
            if (_subscribed)
            {
                _subscribed = false;
                HudSurfaceOwnership.OwnershipChanged -= OnOwnershipChanged;
            }

            Deactivate();
            UnbindStock();
            _overlay.Destroy();
        }

        private bool Activate(HUDManager hud)
        {
            if (_active && ReferenceEquals(hud, _model.Hud))
                return true;

            // A different HUD: hand the old one back first.
            Deactivate();
            if (hud == null || !_overlay.Show(hud))
                return false;

            if (!ReferenceEquals(hud, _stockHud))
                BindStock(hud);
            _model.Bind(hud);
            Conceal();
            ScanNodeLabelOverrides.AttachReader(this);
            _active = true;
            return true;
        }

        private void Deactivate()
        {
            if (!_active)
                return;

            _active = false;
            _mirroredThisFrame = false;
            _overlay.Hide();
            ScanNodeLabelOverrides.DetachReader(this);
            // D2: a stock destination (theme Vanilla, mode Off, the HUD gone, teardown) gets the
            // stock baseline first, then the current preset over the handed-back objects alone.
            // A third-party destination gets the release only: the plan leaves its scan untouched,
            // and the preset tint would recolor the totalValueText it writes. #1882 C2: that includes a
            // scan mod loaded under the Vanilla theme (Hairline with Scan forced On, then Vanilla with
            // ScanTweaks), where OwnerOf answers Stock: StockScanTintGate names it either way.
            if (!StockScanTintGate.MayTint)
                Reveal();
            else
                StockHudHandback.HandBack(_handedBack, _restoreStock);
            _model.Clear();
        }

        private void RestoreStock()
        {
            Reveal();
            _requestStockTint?.Invoke();
        }

        private void Conceal()
        {
            _concealedSlots = _overlay.DrawnSlotCount;
            for (int i = 0; i < _roots.Length; i++)
            {
                if (i >= _elementCount || i < _concealedSlots)
                    _concealers[i] = ScanStockConcealer.Attach(_roots[i]);
            }
        }

        // #1523 (S10): conceals the elements the overlay now draws and reveals the rest; the total's branch
        // stays concealed. Runs only when the count moved.
        private void FollowDrawnSlots(int drawn)
        {
            _concealedSlots = drawn;
            for (int i = 0; i < _elementCount; i++)
            {
                ScanStockConcealer concealer = _concealers[i];
                if (i < drawn)
                {
                    if (concealer == null)
                        _concealers[i] = ScanStockConcealer.Attach(_roots[i]);
                }
                else if (!ReferenceEquals(concealer, null))
                {
                    _concealers[i] = null;
                    if (concealer != null)
                        concealer.Detach();
                }
            }
        }

        // Ends every live concealment; a concealer destroyed with its root is skipped.
        private void Reveal()
        {
            for (int i = 0; i < _concealers.Length; i++)
            {
                ScanStockConcealer concealer = _concealers[i];
                _concealers[i] = null;
                if (concealer != null)
                    concealer.Detach();
            }
        }

        private void BindStock(HUDManager hud)
        {
            UnbindStock();

            RectTransform[] elements = hud.scanElements ?? new RectTransform[0];
            TMP_Text total = hud.totalValueText;
            Transform totalBranch = TotalBranch(elements, total);
            int count = elements.Length + (totalBranch != null ? 1 : 0);

            _roots = new Transform[count];
            Array.Copy(elements, _roots, elements.Length);
            if (totalBranch != null)
                _roots[count - 1] = totalBranch;
            _concealers = new ScanStockConcealer[count];
            _elementCount = elements.Length;

            _handedBack = new object[elements.Length + 1];
            Array.Copy(elements, _handedBack, elements.Length);
            _handedBack[elements.Length] = total;
            _stockHud = hud;
        }

        // Drops the bound HUD. Every caller deactivates first, so no concealment is live here.
        private void UnbindStock()
        {
            if (ReferenceEquals(_stockHud, null))
                return;

            _roots = NoRoots;
            _concealers = NoConcealers;
            _handedBack = null;
            _elementCount = 0;
            _stockHud = null;
        }

        // The total readout's branch under the elements' parent (GlobalScanInfo in v81), so the
        // concealment covers the readout's frame and label, not just the number.
        private static Transform TotalBranch(RectTransform[] elements, TMP_Text total)
        {
            if (total == null)
                return null;

            Transform scanner = null;
            for (int i = 0; i < elements.Length && scanner == null; i++)
            {
                if (elements[i] != null)
                    scanner = elements[i].parent;
            }

            Transform start = total.transform;
            if (scanner != null)
            {
                for (Transform current = start; current != null; current = current.parent)
                {
                    if (current.parent == scanner)
                        return current;
                }
            }

            return start.parent;
        }

        private void OnOwnershipChanged()
        {
            if (_active && HudSurfaceOwnership.OwnerOf(HudSurface.Scan).Kind != HudSurfaceOwnerKind.Y4ngzUi)
                Deactivate();
        }
    }
}
