using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1631: the idle fade. After <see cref="HudIdleFadeSettings.DelaySeconds"/> without activity, an element
    /// set to Fade rests at <see cref="HudIdleFadeSettings.RestingOpacity"/> (explicit Chat Fade uses
    /// <see cref="UiCoverageSettings.ChatIdleOpacity"/>) and one set to Hide at 0, never above vanilla's own
    /// target; activity brings it back. Either way takes <see cref="HudIdleFadeSettings.FadeSeconds"/>.
    /// Activity is a vanilla targetAlpha write above the resting opacity, or a <see cref="Ping"/> from a Y4NGZUI
    /// site watching something vanilla does not ping for.
    /// <para>Each element has the seconds it has been quiet and an idle weight from 0 (awake) to 1 (resting);
    /// <see cref="Effective"/> blends vanilla's target toward the rest by that weight. At weight 0 it returns
    /// vanilla's float untouched, so with Enabled off (the master: every per-element mode is then ignored) nothing
    /// changes, and with it on and every element on Follow only today's global fade runs.</para>
    /// <para>#1631 (SB1): <c>[Elements] Control Tips = Always</c>, or a critical prompt up, pins the Tooltips element: it
    /// never idles and <see cref="Effective"/> shows it at 1, so vanilla's own fades (the terminal's ping) do not lower it
    /// either. The pin is an idle value like any other: a holder's snapshot takes it and a hiding holder still wins.</para>
    /// <para>Engine-free apart from the HUD types and the suppression registry, so the rows step it off-engine with
    /// an explicit delta. HudIdleFade.Install.cs drives it in the game and pushes what it moves.</para>
    /// </summary>
    internal static partial class HudIdleFade
    {
        // The covered elements, in config-key order. InstabilityCounter is not one of them.
        private const int Hotbar = 0, Vitals = 1, Clock = 2, Compass = 3, Chat = 4, ControlTips = 5;
        private const int ElementCount = 6;

        // Resolved from the config: Fade, Hide or Never, never Follow.
        private static readonly HudIdleMode[] Modes = new HudIdleMode[ElementCount];
        private static readonly float[] IdleFor = new float[ElementCount];
        private static readonly float[] Weight = new float[ElementCount];
        // The push: the weight moved since the last one, and the element was write-blocked at it.
        private static readonly bool[] Dirty = new bool[ElementCount];
        private static readonly bool[] WasBlocked = new bool[ElementCount];
        // Some element is dirty.
        private static bool _pending;
        // The element's live target, or what a hold hands back, may carry an idle value over vanilla's. While any
        // does, the driver runs, so a group-only hold that outlives the idle fade still gets vanilla's value back.
        private static readonly bool[] Stale = new bool[ElementCount];
        private static int _staleCount;

        private static bool _subscribed;
        // Some element can idle. False with Enabled off (the master), or on with every element on Never.
        private static bool _any;
        // [Elements] Control Tips = Always, or a critical prompt up. The Tooltips element never idles and shows 1, not
        // vanilla's target; a hiding holder still wins. False under the shipped default.
        private static bool _pinned;
        private static float _delay, _resting, _chatResting, _fadeSeconds;
        // The Immersive frame hotbar's readout as last painted; see HotbarWake.
        private static HotbarWake _hotbar;

        /// <summary>
        /// Some element can idle, has its awake value to take back, or still shows an idle value. False under the
        /// shipped defaults, where nothing is ever stale and the driver neither ticks nor pushes.
        /// </summary>
        internal static bool Active => _any || _pending || _staleCount > 0;

        /// <summary>Subscribes the live re-read and reads the config once. Idempotent.</summary>
        internal static void Initialize()
        {
            if (!_subscribed)
            {
                _subscribed = true;
                HudIdleFadeSettings.SettingsChanged += ReadSettings;
                UiCoverageSettings.SettingsChanged += ReadSettings;
                ControlTipsVisibility.SettingsChanged += ReadSettings;
                HudCriticalPrompt.Changed += ReadSettings;
            }
            ReadSettings();
        }

        internal static void Shutdown()
        {
            if (_subscribed)
            {
                _subscribed = false;
                HudIdleFadeSettings.SettingsChanged -= ReadSettings;
                UiCoverageSettings.SettingsChanged -= ReadSettings;
                ControlTipsVisibility.SettingsChanged -= ReadSettings;
                HudCriticalPrompt.Changed -= ReadSettings;
            }
            _any = false;
            _pinned = false;
            Reset();
        }

        /// <summary>A new HUD or a session reset: every element awake, every timer at 0.</summary>
        internal static void Reset()
        {
            Array.Clear(IdleFor, 0, ElementCount);
            Array.Clear(Weight, 0, ElementCount);
            Array.Clear(Dirty, 0, ElementCount);
            Array.Clear(WasBlocked, 0, ElementCount);
            _pending = false;
            Array.Clear(Stale, 0, ElementCount);
            _staleCount = 0;
            _hotbar.Reset();
            // A new HUD's Tooltips takes the pin on the next push.
            if (_pinned)
                MarkDirty(ControlTips);
            ResetDriver();
        }

        /// <summary>
        /// Vanilla's <paramref name="intended"/> target as the idle fade shows it: the same float while the element
        /// is awake, else blended toward the resting value (never above <paramref name="intended"/>); 1 for the
        /// Tooltips element while Control Tips is Always or a critical prompt is up. Allocation-free.
        /// </summary>
        internal static float Effective(HUDElement element, float intended)
        {
            if (!_any && !_pinned)
                return intended;

            int slot = SlotOf(element);
            if (slot < 0)
                return intended;
            if (_pinned && slot == ControlTips)
                return 1f;

            float weight = Weight[slot];
            if (weight <= 0f)
                return intended;

            float rest = Resting(slot);
            float floor = intended < rest ? intended : rest;
            return weight >= 1f ? floor : intended + (floor - intended) * weight;
        }

        /// <summary>
        /// The compass a themed clock draws (Hairline's tape and caret, the Immersive frame's strip) at
        /// <paramref name="shown"/>: through the Compass element's own idle fade, never the clock's, then HUD opacity, once.
        /// The stock compass the theme hides stands in for its idle state.
        /// </summary>
        internal static float CarriedCompass(HUDManager hud, float shown) => HudOpacity.Apply(Effective(hud.Compass, shown));

        /// <summary>
        /// Vanilla wrote <paramref name="alpha"/>; above the element's resting value it is activity. Returns the value
        /// the live field and any hand-back take: <paramref name="alpha"/> itself, the same float, while the element
        /// is not idling. #1523 C2: with <paramref name="activity"/> false (the terminal's own chat pings,
        /// <see cref="TerminalChatPing"/>) the write lands the same way but leaves the quiet time running.
        /// </summary>
        internal static float NoteWrite(HUDElement element, float alpha, bool activity = true)
        {
            if (!_any && !_pinned && _staleCount == 0)
                return alpha;

            int slot = SlotOf(element);
            if (slot < 0)
                return alpha;

            if (activity && _any && Modes[slot] != HudIdleMode.Never && alpha > Resting(slot))
                IdleFor[slot] = 0f;
            // The write lands everywhere the element shows: the live field and every hand-back.
            float effective = Effective(element, alpha);
            SetStale(slot, effective != alpha);
            return effective;
        }

        /// <summary>Activity vanilla does not ping for: the element's quiet time starts over.</summary>
        internal static void Ping(HUDElement element)
        {
            if (!_any)
                return;

            int slot = SlotOf(element);
            if (slot >= 0)
                IdleFor[slot] = 0f;
        }

        /// <summary>
        /// Hotbar activity from a paint of the Immersive frame's hotbar, in <see cref="HotbarWake"/>'s numbers: pings
        /// <paramref name="inventory"/> when the selected slot's readout or the throwable slot changed since the last paint.
        /// </summary>
        internal static void NoteHotbar(HUDElement inventory, int slot, int kind, int number, int capacity, int spare,
            bool throwShown, int throwCount, bool throwHeld)
        {
            if (_hotbar.Step(slot, kind, number, capacity, spare, throwShown, throwCount, throwHeld))
                Ping(inventory);
        }

        /// <summary>The local player is dead: the first paint after the revive only learns the hotbar's readout.</summary>
        internal static void ForgetHotbar() => _hotbar.Reset();

        /// <summary>
        /// Steps every element by <paramref name="deltaSeconds"/> of unscaled time. An element set to Never does not
        /// idle and its timers clear; so do those of one whose group a hiding holder holds, except the chat's. #1523 C2:
        /// under a hiding holder (the terminal hold, a monitor takeover, the turret dim) the chat's quiet time stands
        /// still and its idle weight stays where it is, so a resting chat still rests when the holder lets go and an
        /// awake one counts on from where it was; activity meanwhile still wakes it over Fade Seconds
        /// (<see cref="CarryChat"/>). #1523 G3d: the moon's intro card appearing is activity for the element whose group
        /// holds vanilla's card (PlayerInfo's TopLeftCorner under the Vanilla theme): it stays awake from the intro's
        /// start until its clip ends, then idles as usual. Allocation-free.
        /// </summary>
        internal static void Tick(float deltaSeconds)
        {
            if (!_any)
                return;

            HUDManager hud = HUDManager.Instance;
            if (hud == null)
                return;

            float delta = deltaSeconds > 0f ? deltaSeconds : 0f;
            Transform introCard = PlanetCardPresenter.PlayingIntro(hud) != 0 ? hud.planetIntroAnimator.transform : null;
            for (int slot = 0; slot < ElementCount; slot++)
            {
                HUDElement element = ElementAt(hud, slot);
                if (element == null || Modes[slot] == HudIdleMode.Never)
                {
                    Clear(slot);
                    continue;
                }

                if (HeldToHide(element.canvasGroup))
                {
                    if (slot == Chat)
                        CarryChat(delta);
                    else
                        Clear(slot);
                    continue;
                }

                if (introCard != null && element.canvasGroup != null && introCard.IsChildOf(element.canvasGroup.transform))
                    IdleFor[slot] = 0f;
                Step(slot, delta);
            }
        }

        /// <summary>
        /// The gameplay HUD is hidden (the pause menu, the terminal, HideHud, the round end, the ship transit): nothing
        /// idles, and every timer clears but the chat's. #1523 C2: unless set to Never the chat's quiet time stands still
        /// and its idle weight stays where it is, so closing the menu or leaving the terminal does not wake it; activity
        /// meanwhile (a message received, through <see cref="NoteWrite"/>) still wakes it over Fade Seconds
        /// (<see cref="CarryChat"/>), <paramref name="deltaSeconds"/> of unscaled time a call.
        /// </summary>
        internal static void Block(float deltaSeconds)
        {
            float delta = deltaSeconds > 0f ? deltaSeconds : 0f;
            for (int slot = 0; slot < ElementCount; slot++)
            {
                if (slot == Chat && Modes[Chat] != HudIdleMode.Never)
                    CarryChat(delta);
                else
                    Clear(slot);
            }
        }

        /// <summary>
        /// One driver frame: while <see cref="Active"/>, steps every element on a visible HUD, or blocks every one on
        /// a hidden HUD, then pushes what moved for vanilla's recorded targets in <paramref name="vanillaTargets"/>.
        /// Allocation-free.
        /// </summary>
        internal static void Frame(HUDManager hud, bool visible, float deltaSeconds,
            IReadOnlyDictionary<HUDElement, float> vanillaTargets)
        {
            if (!Active || hud == null)
                return;

            if (visible)
                Tick(deltaSeconds);
            else
                Block(deltaSeconds);
            Push(hud, vanillaTargets);
        }

        /// <summary>
        /// After a <see cref="Tick"/> or <see cref="Block"/>: every element whose weight moved, or which just stopped
        /// being write-blocked, takes its value for vanilla's recorded target in <paramref name="vanillaTargets"/>, as
        /// a vanilla write does. Every holder's snapshot and a fade-in carrying the element take it, so a release or a
        /// landing fade hands back what the idle fade shows. The live field takes it unless a holder or a fade-in owns
        /// the group; those are never fought. A group-only fade-in hands back nothing, so its landing is the release.
        /// Allocation-free.
        /// </summary>
        private static void Push(HUDManager hud, IReadOnlyDictionary<HUDElement, float> vanillaTargets)
        {
            _pending = false;
            for (int slot = 0; slot < ElementCount; slot++)
            {
                HUDElement element = ElementAt(hud, slot);
                CanvasGroup group = element != null ? element.canvasGroup : null;
                // Any fade-in moves the group's alpha toward its hand-back; a live target written under it would pull
                // HUDManager's lerp the other way.
                bool blocked = element == null
                    || HudSuppressionRegistry.IsSuppressed(group)
                    || HudSuppressionRegistry.IsFadingIn(group);
                // A release hands back the snapshot's target and a group-only hold none at all, so the element
                // takes its own value once whatever its weight.
                bool released = WasBlocked[slot] && !blocked;
                WasBlocked[slot] = blocked;
                // #1523 C1: Minimal owns the chat's target and its hand-backs; the driver must not write either.
                if (slot == Chat && ChatMinimal.OwnsChatTarget)
                {
                    Dirty[slot] = false;
                    continue;
                }
                if (!Dirty[slot] && !released)
                    continue;

                Dirty[slot] = false;
                if (element == null || !vanillaTargets.TryGetValue(element, out float target))
                    continue;

                float effective = Effective(element, target);
                // #1882 (R2b): what the element shows carries HUD opacity; staleness and the clock's intent do not.
                float shown = HudOpacity.Apply(element, effective);
                // Only a holder's snapshot or a fade-in carrying this element hands the value back.
                bool handedBack = HudSuppressionRegistry.UpdateHeldTarget(element, shown)
                    || HudSuppressionRegistry.IsFadingIn(group, element);
                if (!blocked)
                    element.targetAlpha = shown;
                // Written live, or owned by a snapshot or a fade-in that now carries it, the value is settled. A
                // group-only hold or fade-in hands back nothing, so the idle value it found stays stale until it ends.
                if (!blocked || handedBack)
                    SetStale(slot, effective != target);
                else if (effective != target)
                    SetStale(slot, true);
                Landed(hud, element, effective);
            }
        }

        private static void Step(int slot, float delta)
        {
            float idle = IdleFor[slot];
            float fade = delta;
            if (idle < _delay)
            {
                idle += delta;
                // Only the time past the delay counts toward the fade out.
                if (idle >= _delay)
                {
                    fade = idle - _delay;
                    idle = _delay;
                }
            }
            IdleFor[slot] = idle;

            float goal = idle >= _delay ? 1f : 0f;
            float weight = Weight[slot];
            if (weight == goal)
                return;

            float step = _fadeSeconds > 0f ? fade / _fadeSeconds : 1f;
            float next = goal > weight ? Math.Min(goal, weight + step) : Math.Max(goal, weight - step);
            if (next == weight)
                return;

            Weight[slot] = next;
            MarkDirty(slot);
        }

        // #1523 C2: the chat on a hidden HUD or under a hiding holder, by delta seconds. Its quiet time never advances, so
        // a resting chat, or one fading to rest, stays where it is and an awake one keeps the time it had. Activity
        // meanwhile put the quiet time back under the delay; then the weight eases to 0 over Fade Seconds (at once
        // without a fade), as Step wakes it on a visible HUD, so a message received there shows.
        private static void CarryChat(float delta)
        {
            float weight = Weight[Chat];
            if (IdleFor[Chat] >= _delay || weight <= 0f)
                return;

            float next = _fadeSeconds > 0f ? Math.Max(0f, weight - delta / _fadeSeconds) : 0f;
            if (next == weight)
                return;

            Weight[Chat] = next;
            MarkDirty(Chat);
        }

        private static void Clear(int slot)
        {
            IdleFor[slot] = 0f;
            if (Weight[slot] == 0f)
                return;

            Weight[slot] = 0f;
            MarkDirty(slot);
        }

        private static void MarkDirty(int slot)
        {
            Dirty[slot] = true;
            _pending = true;
        }

        private static void SetStale(int slot, bool stale)
        {
            if (Stale[slot] == stale)
                return;

            Stale[slot] = stale;
            _staleCount += stale ? 1 : -1;
        }

        /// <summary>
        /// Whether a holder hides <paramref name="group"/>: any holder but a prefab theme holding the stock group it
        /// replaces, whose layer reads VanillaHudElementAlpha.Intended, which is this fade's value. A hiding holder
        /// outranks the idle fade.
        /// </summary>
        internal static bool HeldToHide(CanvasGroup group)
        {
            int holders = HudSuppressionRegistry.HolderCount(group);
            if (holders == 0)
                return false;
            return holders > 1 || !HudSuppressionRegistry.IsHeldBy(group, HudSuppressionHolders.PrefabTheme);
        }

        private static float Resting(int slot) =>
            Modes[slot] == HudIdleMode.Hide ? 0f : slot == Chat ? _chatResting : _resting;

        private static int SlotOf(HUDElement element)
        {
            HUDManager hud = HUDManager.Instance;
            if (element == null || hud == null)
                return -1;

            for (int slot = 0; slot < ElementCount; slot++)
            {
                if (ReferenceEquals(ElementAt(hud, slot), element))
                    return slot;
            }
            return -1;
        }

        private static HUDElement ElementAt(HUDManager hud, int slot)
        {
            switch (slot)
            {
                case Hotbar: return hud.Inventory;
                case Vitals: return hud.PlayerInfo;
                case Clock: return hud.Clock;
                case Compass: return hud.Compass;
                case Chat: return hud.Chat;
                case ControlTips: return hud.Tooltips;
                default: return null;
            }
        }

        // Cached here so no frame reads the config. A change that stops an element idling hands it back through the
        // driver; one that moves the rest re-pushes every idling element.
        private static void ReadSettings()
        {
            // The driver runs while Active; a change that starts it again finds a blocked state last seen long ago.
            bool driven = Active;
            bool enabled = HudIdleFadeSettings.Enabled != null && HudIdleFadeSettings.Enabled.Value;
            _delay = HudIdleFadeSettings.DelaySeconds?.Value ?? 0f;
            _resting = HudIdleFadeSettings.RestingOpacity?.Value ?? 0f;
            _chatResting = HudIdleFadeSettings.Chat?.Value == HudIdleMode.Fade
                ? UiCoverageSettings.ChatIdleOpacity?.Value ?? 0f : _resting;
            _fadeSeconds = HudIdleFadeSettings.FadeSeconds?.Value ?? 0f;
            Modes[Hotbar] = Resolve(HudIdleFadeSettings.Hotbar, enabled);
            Modes[Vitals] = Resolve(HudIdleFadeSettings.Vitals, enabled);
            // The clock has no row of its own: it follows the HUD.
            Modes[Clock] = enabled ? HudIdleMode.Fade : HudIdleMode.Never;
            Modes[Compass] = Resolve(HudIdleFadeSettings.Compass, enabled);
            Modes[Chat] = Resolve(HudIdleFadeSettings.Chat, enabled);
            // Control Tips = Always or a critical prompt up: the Tooltips element never idles, whatever [Idle Fade] says.
            bool pinned = ControlTipsVisibility.Pinned;
            Modes[ControlTips] = pinned ? HudIdleMode.Never : Resolve(HudIdleFadeSettings.ControlTips, enabled);
            // Pinned or unpinned, the push takes Tooltips to 1 or hands vanilla's own target back.
            bool pinChanged = pinned != _pinned;
            _pinned = pinned;
            if (pinChanged)
                MarkDirty(ControlTips);

            bool any = false;
            for (int slot = 0; slot < ElementCount; slot++)
            {
                if (Modes[slot] == HudIdleMode.Never)
                {
                    Clear(slot);
                    continue;
                }

                any = true;
                if (Weight[slot] > 0f)
                    MarkDirty(slot);
            }
            if ((any || pinChanged) && !driven)
                Array.Clear(WasBlocked, 0, ElementCount);
            _any = any;
        }

        // #1882 (R2): Enabled is the master. Off: every mode, Follow, Fade, Hide and Minimal alike, is Never, so nothing
        // fades or hides. On: Follow takes the global Fade, a per-element Fade or Hide overrides it, Never hands the
        // element back to the game's own behaviour, and Minimal is Never here because ChatMinimal owns the chat's target.
        private static HudIdleMode Resolve(ConfigEntry<HudIdleMode> entry, bool enabled)
        {
            if (!enabled)
                return HudIdleMode.Never;
            HudIdleMode mode = entry != null ? entry.Value : HudIdleMode.Follow;
            if (mode == HudIdleMode.Follow)
                return HudIdleMode.Fade;
            return mode == HudIdleMode.Fade || mode == HudIdleMode.Hide ? mode : HudIdleMode.Never;
        }

        /// <summary>
        /// #1631 (SB1): teardown, before the last push: the pin lets go, so that push hands Tooltips back vanilla's
        /// own target with every other element.
        /// </summary>
        private static void Unpin()
        {
            if (!_pinned)
                return;

            _pinned = false;
            MarkDirty(ControlTips);
        }

        // The live push's game-side half (HudIdleFade.Install.cs): the clock's prefab path. Nothing off-engine.
        static partial void Landed(HUDManager hud, HUDElement element, float effective);

        // The driver's observer memory.
        static partial void ResetDriver();
    }

    /// <summary>
    /// #1882 (R2, S8): when the vitals wake. The memory of what the vitals last showed: health, the displayed carry
    /// weight in pounds, the held battery item with its charge in tenths, and the lit ticks of the oxygen row's Oxygen
    /// reading. Engine-free, so the rows step it with plain numbers; <c>HudIdleFade.ObserveVitals</c> feeds it the local
    /// player's. The first <see cref="Step"/> after a <see cref="Reset"/> only learns the values, so a reset never wakes
    /// the vitals by itself.
    /// </summary>
    internal struct VitalsWake
    {
        private bool _primed;
        private int _health, _pounds, _item, _step, _oxygenLit;

        /// <summary>The displayed carry weight, as the vitals show it before any unit conversion.</summary>
        internal static int Pounds(float carryWeight) => (int)Math.Round(Math.Max(0f, Math.Min(100f, carryWeight - 1f)) * 105f);

        /// <summary>The charge of an inserted battery in tenths, 0 to 10: each 10 % of drain is one step.</summary>
        internal static int ChargeStep(float charge) => (int)Math.Floor(Math.Max(0f, Math.Min(1f, charge)) * 10f);

        internal void Reset() => _primed = false;

        /// <summary>
        /// True when the vitals should wake: health changed, stamina is not full, the displayed weight changed, or the held
        /// battery item (<paramref name="itemId"/>, 0 with none) or its charge step changed, so a swap, a recharge and each
        /// 10 % of drain wake it while a steady drain inside one step does not keep it awake. Oxygen's reading comes as the
        /// oxygen row shows it, its percent <paramref name="oxygenPercent"/> and its lit ticks <paramref name="oxygenLit"/>
        /// (<c>VisorFrameHotbarBars.Percent</c>, <c>VisorFrameHotbarBars.LitTicks</c>), both -1 without a reading: a change
        /// of the lit ticks wakes the vitals, and a percent under <c>VisorFrameLayout.OxygenLow</c> keeps them awake; a
        /// drain inside one tick above that does not.
        /// </summary>
        internal bool Step(int health, float sprintMeter, int pounds, int itemId, int chargeStep, int oxygenPercent, int oxygenLit)
        {
            bool changed = _primed
                && (health != _health || pounds != _pounds || itemId != _item || chargeStep != _step || oxygenLit != _oxygenLit);
            _primed = true;
            _health = health;
            _pounds = pounds;
            _item = itemId;
            _step = chargeStep;
            _oxygenLit = oxygenLit;
            return changed || sprintMeter < 1f || oxygenPercent >= 0 && oxygenPercent < Themes.Immersive.VisorFrameLayout.OxygenLow;
        }
    }

    /// <summary>
    /// When the hotbar wakes for the Immersive frame's readout: the memory of the selected slot's gauge and the throwable
    /// slot as the frame hotbar last painted them. The gauge comes as plain numbers: its kind (<see cref="None"/>,
    /// <see cref="Charge"/>, <see cref="Ammo"/>, <see cref="Pull"/>), its number (a charge's percent, rounds loaded, pulls
    /// landed), its capacity and its spare rounds (-1 with none). A charge's number drains with the battery and wakes only
    /// as it first reads under <c>VisorFrameLayout.LowCharge</c>, from that or above, so a draining battery wakes the
    /// hotbar once as it runs low and again only after it read that or above. An ammo gauge of capacity
    /// <see cref="Meter"/> is read as a meter fed as ammo (a running chainsaw, the extinguisher, the Flamethrower): its
    /// number wakes only when it moves into another ten-point band (1-10, 11-20, ..., 91-100) or to 0, so a steady burn
    /// does not keep the hotbar awake; a gun with a 100-round magazine reads the same and wakes every ten rounds. Every
    /// other change wakes at once. Engine-free, so the rows step it with plain numbers;
    /// <c>HudIdleFade.ObserveHotbar</c> feeds it the frame's paint through <see cref="HudIdleFade.NoteHotbar"/>. The first
    /// <see cref="Step"/> after a <see cref="Reset"/> (a new HUD, as on joining; the local player's death), and the first
    /// after the selection moved, only learn the values: a reset never wakes the hotbar by itself, and vanilla pings the
    /// selection.
    /// </summary>
    internal struct HotbarWake
    {
        /// <summary>The gauge kinds, as <c>HudIdleFade.ObserveHotbar</c> maps <c>VisorHotbarGaugeKind</c>.</summary>
        internal const int None = 0, Charge = 1, Ammo = 2, Pull = 3;

        /// <summary>The capacity of a meter fed as ammo, read in ten-point bands.</summary>
        internal const int Meter = 100;

        private bool _primed, _throwShown, _throwHeld;
        private int _slot, _kind, _number, _capacity, _spare, _throwCount;

        internal void Reset() => _primed = false;

        /// <summary>
        /// True when the hotbar should wake: for the same selected <paramref name="slot"/> as the last step, the gauge's
        /// kind, capacity, spare or number (a charge's as it first reads low, a meter's per ten-point band) changed, or the
        /// throwable slot's shown, count or held changed.
        /// </summary>
        internal bool Step(int slot, int kind, int number, int capacity, int spare, bool throwShown, int throwCount, bool throwHeld)
        {
            bool changed = _primed && slot == _slot
                && (kind != _kind || capacity != _capacity || spare != _spare || NumberWakes(kind, capacity, number, _number)
                    || throwShown != _throwShown || throwCount != _throwCount || throwHeld != _throwHeld);
            _primed = true;
            _slot = slot;
            _kind = kind;
            _number = number;
            _capacity = capacity;
            _spare = spare;
            _throwShown = throwShown;
            _throwCount = throwCount;
            _throwHeld = throwHeld;
            return changed;
        }

        // Reached only when the kind and capacity match the last step's: a charge as it first reads low, a meter per band,
        // the rest at once.
        private static bool NumberWakes(int kind, int capacity, int number, int was) =>
            kind == Charge
                ? number < Themes.Immersive.VisorFrameLayout.LowCharge && was >= Themes.Immersive.VisorFrameLayout.LowCharge
                : number != was && (kind != Ammo || capacity != Meter || Band(number) != Band(was));

        // 0 for 0, 1 for 1-10, ..., 10 for 91-100.
        private static int Band(int number) => (number + 9) / 10;
    }
}
