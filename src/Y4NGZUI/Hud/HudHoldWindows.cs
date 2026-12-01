using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1631 (SB1): one holder's claim on vanilla's stock <see cref="HUDElement"/> groups through
    /// <see cref="HudSuppressionRegistry"/>, with the element passed so its target is held too. Every hold and
    /// release is timed by the caller's seconds; the release is holder-wide, so a group destroyed with its HUD is
    /// dropped as well, and nothing here ever force-restores another holder's claim. Engine-free apart from
    /// <see cref="CanvasGroup"/> and <see cref="Transform"/> identity; allocation-free after construction.
    /// </summary>
    internal sealed class HudElementHold
    {
        // HUDManager's stock HUDElements: Inventory, Chat, PlayerInfo, Tooltips, InstabilityCounter, Clock, Compass.
        internal const int StockElementCount = 7;

        private readonly CanvasGroup[] _groups = new CanvasGroup[StockElementCount];
        private readonly HUDElement[] _elements = new HUDElement[StockElementCount];
        private int _count;
        private HUDManager _hud;
        // Take's keepVisible, re-checked by every Reassert.
        private Transform[] _keepVisible;
        // #1560 (U2): Take's except, for Follow's re-read of each element's group.
        private HUDElement _except;

        internal HudElementHold(string holder)
        {
            Holder = holder;
        }

        internal string Holder { get; }

        /// <summary>True from <see cref="Take"/> until <see cref="Release"/>.</summary>
        internal bool Held { get; private set; }

        /// <summary>
        /// Holds every stock element group of <paramref name="hud"/> but <paramref name="except"/>'s and any group
        /// that is, or is an ancestor of, a transform in <paramref name="keepVisible"/>, fading each out over
        /// <paramref name="fadeSeconds"/>. A hold already taken on another HUD is dropped first. #1560 (U2): a group
        /// that is, or lies under, <paramref name="dimmedRoot"/> (the gameplay HUD host's root, whose own hide already
        /// covers it) is never taken (<see cref="Follow(Transform)"/>).
        /// </summary>
        internal void Take(HUDManager hud, HUDElement except, Transform[] keepVisible, float fadeSeconds,
            Transform dimmedRoot = null)
        {
            if (Held && !ReferenceEquals(_hud, hud))
                Release(0f);

            Held = true;
            _hud = hud;
            _except = except;
            _keepVisible = keepVisible;
            _count = 0;
            if (hud != null)
            {
                Add(hud.Inventory, dimmedRoot);
                Add(hud.Chat, dimmedRoot);
                Add(hud.PlayerInfo, dimmedRoot);
                Add(hud.Tooltips, dimmedRoot);
                Add(hud.InstabilityCounter, dimmedRoot);
                Add(hud.Clock, dimmedRoot);
                Add(hud.Compass, dimmedRoot);
            }

            Reassert(fadeSeconds);
        }

        /// <summary>
        /// Re-asserts every held group, as vanilla's own targetAlpha lerp needs each frame. A fade-out in flight is
        /// joined, never restarted. #1523 G3d: a held group that now contains a kept transform leaves the hold here,
        /// fading back in: a theme hand-back mid-window (Hairline to Vanilla) puts vanilla's planet card home into
        /// PlayerInfo, a group the hold took while the card was in the theme's layer.
        /// </summary>
        internal void Reassert(float fadeSeconds)
        {
            for (int i = _count - 1; i >= 0; i--)
            {
                CanvasGroup group = _groups[i];
                if (group != null && ContainsKept(group.transform, _keepVisible))
                {
                    HudSuppressionRegistry.Release(group, Holder, fadeSeconds);
                    RemoveAt(i);
                }
            }

            for (int i = 0; i < _count; i++)
                HudSuppressionRegistry.Suppress(_groups[i], Holder, _elements[i], fadeSeconds);
        }

        /// <summary>
        /// #1560 (U2): keeps the hold on each element's current group, called every frame before <see cref="Reassert"/>
        /// by a holder whose dim <paramref name="dimmedRoot"/> (the gameplay HUD host's root; null without a host)
        /// already applies to everything under it. A held group that is no longer its element's (something swapped
        /// the element's group, possibly for one under the host) or that now lies under the root is let
        /// go at once, element target and all, so no claim is stranded and the root's dim is the only one on it. An
        /// element whose group is now outside the root and not held (a swap handed back) is
        /// taken, for the next <see cref="Reassert"/> to fade it to its target. Allocation-free.
        /// </summary>
        internal void Follow(Transform dimmedRoot)
        {
            if (!Held)
                return;

            for (int i = _count - 1; i >= 0; i--)
            {
                CanvasGroup group = _groups[i];
                HUDElement element = _elements[i];
                if (element != null && ReferenceEquals(element.canvasGroup, group) && !UnderRoot(group, dimmedRoot))
                    continue;

                HudSuppressionRegistry.Release(group, Holder);
                RemoveAt(i);
            }

            if (_hud == null)
                return;

            Follow(_hud.Inventory, dimmedRoot);
            Follow(_hud.Chat, dimmedRoot);
            Follow(_hud.PlayerInfo, dimmedRoot);
            Follow(_hud.Tooltips, dimmedRoot);
            Follow(_hud.InstabilityCounter, dimmedRoot);
            Follow(_hud.Clock, dimmedRoot);
            Follow(_hud.Compass, dimmedRoot);
        }

        /// <summary>
        /// #1560 (U2): the held groups, copied into <paramref name="into"/> (<see cref="StockElementCount"/> long);
        /// returns how many.
        /// </summary>
        internal int CopyGroups(CanvasGroup[] into)
        {
            for (int i = 0; i < _count; i++)
                into[i] = _groups[i];
            return _count;
        }

        /// <summary>Drops this holder from every group, fading back in over <paramref name="fadeSeconds"/>.</summary>
        internal void Release(float fadeSeconds)
        {
            HudSuppressionRegistry.ReleaseAll(Holder, fadeSeconds);
            for (int i = 0; i < _count; i++)
            {
                _groups[i] = null;
                _elements[i] = null;
            }

            _count = 0;
            _hud = null;
            _except = null;
            _keepVisible = null;
            Held = false;
        }

        // Keeps the held groups packed in Take's order.
        private void RemoveAt(int index)
        {
            _count--;
            for (int i = index; i < _count; i++)
            {
                _groups[i] = _groups[i + 1];
                _elements[i] = _elements[i + 1];
            }

            _groups[_count] = null;
            _elements[_count] = null;
        }

        private void Add(HUDElement element, Transform dimmedRoot)
        {
            CanvasGroup group = element != null ? element.canvasGroup : null;
            if (!Takes(element, group, dimmedRoot))
                return;

            _groups[_count] = group;
            _elements[_count] = element;
            _count++;
        }

        // Takes an element Follow finds outside the hold, once its group qualifies.
        private void Follow(HUDElement element, Transform dimmedRoot)
        {
            for (int i = 0; i < _count; i++)
            {
                if (ReferenceEquals(_elements[i], element))
                    return;
            }

            Add(element, dimmedRoot);
        }

        // Neither the except, a group holding a kept transform, nor one the dimmed root already covers.
        private bool Takes(HUDElement element, CanvasGroup group, Transform dimmedRoot) =>
            element != null && !ReferenceEquals(element, _except) && group != null
            && !ContainsKept(group.transform, _keepVisible) && !UnderRoot(group, dimmedRoot);

        // Unity's IsChildOf is true for the root itself; a destroyed group is under nothing.
        private static bool UnderRoot(CanvasGroup group, Transform dimmedRoot) =>
            dimmedRoot != null && group != null && group.transform.IsChildOf(dimmedRoot);

        private static bool ContainsKept(Transform group, Transform[] keepVisible)
        {
            if (keepVisible == null)
                return false;

            for (int i = 0; i < keepVisible.Length; i++)
            {
                Transform kept = keepVisible[i];
                if (kept != null && kept.IsChildOf(group))
                    return true;
            }

            return false;
        }
    }

    /// <summary>
    /// #1631 (SB1): the ship terminal's claim on the stock HUD. Driven by one state, the local player's
    /// <c>inTerminalMenu</c>, observed every frame and at once on the ways out: a quit, a death that clears it
    /// without QuitTerminal (PlayerControllerB.KillPlayer), a disconnect. Holds every stock element group but
    /// Tooltips, which carries the terminal's own quit prompt. #1523 (S2): enabled by <c>[Hide HUD] At
    /// Stations</c>, which the caller reads; this type knows no setting.
    /// </summary>
    internal sealed class HudTerminalHold
    {
        internal const string Holder = "Y4NGZUI.Terminal";

        private readonly HudElementHold _hold = new HudElementHold(Holder);

        internal bool Held => _hold.Held;

        /// <summary>
        /// One observation: held while <paramref name="enabled"/> and <paramref name="inTerminal"/> on a live HUD,
        /// released in this call otherwise (leaving, a death, the key turned off).
        /// </summary>
        internal void Observe(HUDManager hud, bool inTerminal, bool enabled, float fadeSeconds)
        {
            if (enabled && inTerminal && hud != null)
            {
                if (_hold.Held)
                    _hold.Reassert(fadeSeconds);
                else
                    _hold.Take(hud, hud.Tooltips, null, fadeSeconds);
            }
            else if (_hold.Held)
            {
                _hold.Release(fadeSeconds);
            }
        }

        /// <summary>Session reset: hands back at once.</summary>
        internal void Reset() => _hold.Release(0f);
    }

    /// <summary>
    /// #1560 (U2): the turret console's claim on the stock HUD. Driven by one state, whether the local player
    /// pilots the turret, observed every frame and at once on the focus edges. Holds every stock element group but
    /// Tooltips, which carries the console's own Fire turret / Quit turret tips, at 0, each going back to its prior
    /// state on release. #1523 (S2): enabled by <c>[Hide HUD] At Stations</c>, which the caller reads; off
    /// takes no claim. A group the gameplay HUD host's root already covers (an element group swapped for one under
    /// the host) is never held, re-checked every frame (<see cref="HudElementHold.Follow(Transform)"/>), so nothing under
    /// the root is claimed twice. The times and the root come in from the caller; this type knows no signal or setting.
    /// </summary>
    internal sealed class HudTurretFocusHold
    {
        internal const string Holder = "Y4NGZUI.TurretFocus";

        private readonly HudElementHold _hold = new HudElementHold(Holder);
        // The groups the last timed release let go, while that release's fade-in still carries them back.
        private readonly CanvasGroup[] _fadingIn = new CanvasGroup[HudElementHold.StockElementCount];
        private int _fadingInCount;

        internal bool Held => _hold.Held;

        /// <summary>
        /// True while a group this hold let go is still fading back in. The caller keeps observing every frame until
        /// then, so a group another holder takes over meanwhile drops out of <see cref="Drives"/> in that frame.
        /// </summary>
        internal bool FadingIn => _fadingInCount > 0;

        /// <summary>
        /// One observation: held while <paramref name="enabled"/> and <paramref name="focused"/> on a live HUD,
        /// re-asserted every call and following each element's group against <paramref name="dimmedRoot"/> (the host
        /// root; null without a host); released in this call otherwise (leaving the console, the setting turned off),
        /// fading back over <paramref name="fadeSeconds"/>.
        /// </summary>
        internal void Observe(HUDManager hud, bool focused, bool enabled, float fadeSeconds, Transform dimmedRoot = null)
        {
            PruneFadingIn();
            if (enabled && focused && hud != null)
            {
                if (_hold.Held)
                {
                    _hold.Follow(dimmedRoot);
                    _hold.Reassert(fadeSeconds);
                }
                else
                {
                    // A group still fading in is adopted by the new hold, which drives it from here.
                    ClearFadingIn();
                    _hold.Take(hud, hud.Tooltips, null, fadeSeconds, dimmedRoot);
                }
            }
            else if (_hold.Held)
            {
                _fadingInCount = _hold.CopyGroups(_fadingIn);
                _hold.Release(fadeSeconds);
                PruneFadingIn();
            }
        }

        /// <summary>Session reset: hands back at once.</summary>
        internal void Reset()
        {
            _hold.Release(0f);
            ClearFadingIn();
        }

        /// <summary>
        /// True while this hold alone drives <paramref name="group"/>'s alpha: held by it and no other holder, or carried
        /// back by the fade-in of this hold's own release. A Y4NGZUI surface under the host root that mirrors the group
        /// then reads the turret-free alpha, since the root's dim already covers it; with a hiding co-holder (the
        /// terminal, the landing/takeoff window) this is false and the mirror reads the live alpha, hidden as it is.
        /// Read-only and allocation-free.
        /// </summary>
        internal bool Drives(CanvasGroup group)
        {
            if (group == null)
                return false;

            int holders = HudSuppressionRegistry.HolderCount(group);
            if (holders > 0)
                return holders == 1 && HudSuppressionRegistry.IsHeldBy(group, Holder);

            for (int i = 0; i < _fadingInCount; i++)
            {
                if (ReferenceEquals(_fadingIn[i], group))
                    return HudSuppressionRegistry.IsFadingIn(group);
            }

            return false;
        }

        // Drops every group whose fade-in landed, that was destroyed, or that a hold took over.
        private void PruneFadingIn()
        {
            int kept = 0;
            for (int i = 0; i < _fadingInCount; i++)
            {
                CanvasGroup group = _fadingIn[i];
                if (group != null && HudSuppressionRegistry.IsFadingIn(group)
                    && HudSuppressionRegistry.HolderCount(group) == 0)
                    _fadingIn[kept++] = group;
            }

            for (int i = kept; i < _fadingInCount; i++)
                _fadingIn[i] = null;
            _fadingInCount = kept;
        }

        private void ClearFadingIn()
        {
            for (int i = 0; i < _fadingInCount; i++)
                _fadingIn[i] = null;
            _fadingInCount = 0;
        }
    }

    internal enum HudShipTransitPhase
    {
        None = 0,
        Landing,
        Takeoff,
    }

    /// <summary>
    /// #1631 (SB1): the landing and takeoff of <c>[Hide HUD] During Landing, Takeoff And Report</c>. Landing runs from the committed landing
    /// point to the clock intro (quotaAnimator's visible bool set true), or, on a moon without one, until the ship
    /// has landed or openingDoorsSequence ends; takeoff runs from ShipLeave to orbit, the start of EndOfGame. The
    /// moon's info card plays inside the landing hold, so no group holding it is taken, and a held group the card
    /// moves into mid-window is let go. Every Begin and End returns whether the gameplay layers' hide changed, for
    /// the caller to publish.
    /// </summary>
    internal sealed class HudShipTransitWindow
    {
        internal const string Holder = "Y4NGZUI.HideHudDuringTransitAndReport";

        private readonly HudElementHold _hold = new HudElementHold(Holder);
        // planetIntroAnimator, planetInfoHeaderText, planetInfoSummaryText, planetRiskLevelText.
        private readonly Transform[] _planetCard = new Transform[4];

        internal HudShipTransitPhase Phase { get; private set; }

        /// <summary>True while a window hides the gameplay layers.</summary>
        internal bool HidesGameplayLayers => Phase != HudShipTransitPhase.None;

        /// <summary>The committed landing (host StartGame, non-host ResetPlayersLoadedValueClientRpc(true)).</summary>
        internal bool BeginLanding(HUDManager hud, bool enabled, float fadeSeconds) =>
            Begin(HudShipTransitPhase.Landing, hud, enabled, fadeSeconds);

        /// <summary>ShipLeave, on every client and every leave path.</summary>
        internal bool BeginTakeoff(HUDManager hud, bool enabled, float fadeSeconds) =>
            Begin(HudShipTransitPhase.Takeoff, hud, enabled, fadeSeconds);

        /// <summary>
        /// quotaAnimator's visible bool: true is the clock intro, which ends the landing hold in this call. False
        /// (EndOfGame's own hide) and any write outside a landing change nothing.
        /// </summary>
        internal bool QuotaVisibleSet(bool visible, float fadeSeconds) =>
            visible && Phase == HudShipTransitPhase.Landing && End(fadeSeconds);

        /// <summary>
        /// The landing's fallback end, for a moon with no clock intro: the first step after which the ship has
        /// landed or openingDoorsSequence has ended. Every earlier step, the info card's included, keeps the hold.
        /// </summary>
        internal bool LandingStep(bool shipHasLanded, bool sequenceEnded, float fadeSeconds) =>
            Phase == HudShipTransitPhase.Landing && (shipHasLanded || sequenceEnded) && End(fadeSeconds);

        /// <summary>The start of EndOfGame: orbit, where vanilla's results HideHUD takes over. Ends either phase.</summary>
        internal bool Orbit(float fadeSeconds) => Phase != HudShipTransitPhase.None && End(fadeSeconds);

        /// <summary>Every frame while a window runs, against vanilla's targetAlpha lerp.</summary>
        internal void Reassert(float fadeSeconds)
        {
            if (Phase != HudShipTransitPhase.None)
                _hold.Reassert(fadeSeconds);
        }

        /// <summary>The key turned off: hands back now, over the transition.</summary>
        internal bool Disable(float fadeSeconds) => Phase != HudShipTransitPhase.None && End(fadeSeconds);

        /// <summary>A round or session reset: hands back at once, holder-wide.</summary>
        internal void Reset()
        {
            Phase = HudShipTransitPhase.None;
            _hold.Release(0f);
        }

        private bool Begin(HudShipTransitPhase phase, HUDManager hud, bool enabled, float fadeSeconds)
        {
            if (!enabled)
                return false;

            bool wasHiding = HidesGameplayLayers;
            Phase = phase;
            CollectPlanetCard(hud);
            _hold.Take(hud, null, _planetCard, fadeSeconds);
            return !wasHiding;
        }

        private bool End(float fadeSeconds)
        {
            Phase = HudShipTransitPhase.None;
            _hold.Release(fadeSeconds);
            return true;
        }

        private void CollectPlanetCard(HUDManager hud)
        {
            _planetCard[0] = hud != null && hud.planetIntroAnimator != null ? hud.planetIntroAnimator.transform : null;
            _planetCard[1] = hud != null && hud.planetInfoHeaderText != null ? hud.planetInfoHeaderText.transform : null;
            _planetCard[2] = hud != null && hud.planetInfoSummaryText != null ? hud.planetInfoSummaryText.transform : null;
            _planetCard[3] = hud != null && hud.planetRiskLevelText != null ? hud.planetRiskLevelText.transform : null;
        }
    }
}
