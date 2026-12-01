using System;
using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using UnityEngine;
using Y4NGZCore.Lifecycle;
using Y4NGZUI.Themes.Immersive;

namespace Y4NGZUI
{
    // #1631: the idle fade in the game. One tick right after the visibility publish steps the model on unscaled time
    // and pushes every element it moved for vanilla's targets as VanillaHudElementAlpha recorded them. The observers
    // below are the activity vanilla does not ping for.
    internal static partial class HudIdleFade
    {
        private static bool _installed;

        // Clock: vanilla's displayed hour (HUDManager.previousHours) and the ship-leaving glyph, as last seen.
        private static AccessTools.FieldRef<HUDManager, int> _previousHoursRef;
        private static bool _previousHoursResolved;
        private static int _clockHour = int.MinValue;
        private static bool _shipLeaving;

        // Control Tips: the line texts as last seen.
        private static string[] _tipTexts;

        // Vitals: what the vitals showed as last seen (health, carry weight, held battery); see VitalsWake.
        private static VitalsWake _vitals;

        /// <summary>
        /// Called once from <c>UiPlugin.Awake</c>, right after the visibility publish registered, so this tick runs
        /// after it in the same slot and reads the gate that frame settled on. The teardown hands every element back
        /// at vanilla's own target.
        /// </summary>
        internal static void Install(Harmony harmony)
        {
            if (_installed)
                return;

            _installed = true;
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Ui,
                ModuleTeardownOrder.GameplayHudSurfaces,
                "HudIdleFade",
                Uninstall);
            Initialize();
            GameplayUiVisibility.VisibilityChanged += OnVisibilityChanged;
            if (harmony != null)
            {
                try
                {
                    harmony.PatchAll(typeof(HudIdleFadeVitalsPatch));
                }
                catch (Exception e)
                {
                    UiPlugin.Log?.LogWarning($"[Y4NGZUI] {nameof(HudIdleFadeVitalsPatch)} was not applied "
                        + $"({e.GetType().Name}: {e.Message}); the vitals wake only on vanilla's own writes.");
                }
                // #1523 C2: without it the endpoint filter alone runs, and leaving the terminal wakes the chat.
                try
                {
                    harmony.PatchAll(typeof(TerminalChatPingPatches));
                }
                catch (Exception e)
                {
                    UiPlugin.Log?.LogWarning($"[Y4NGZUI] {nameof(TerminalChatPingPatches)} was not applied "
                        + $"({e.GetType().Name}: {e.Message}); leaving the terminal wakes the idle or Minimal chat.");
                }
            }
            ModuleTickRegistry.RegisterTick(
                ModuleHarmonyIds.Ui,
                ModuleTickOrder.GameplayUiVisibility,
                "HudIdleFade",
                Drive);
        }

        private static void Uninstall()
        {
            if (!_installed)
                return;

            _installed = false;
            GameplayUiVisibility.VisibilityChanged -= OnVisibilityChanged;
            Unpin();
            // #1523 C2: Block keeps the chat's idle weight, so the chat lets go of it here and the last push hands it
            // vanilla's own target with every other element.
            Clear(Chat);
            Frame(HUDManager.Instance, false, 0f, VanillaHudElementAlpha.RecordedTargets);
            Shutdown();
        }

        // With Enabled off and every element on Follow, nothing to hand back: returns before any read or write.
        private static void Drive()
        {
            if (!Active)
                return;

            Frame(HUDManager.Instance, GameplayUiVisibility.IsVisible, Time.unscaledDeltaTime,
                VanillaHudElementAlpha.RecordedTargets);
        }

        // The idle-block on the invisible transition itself, not one tick later.
        private static void OnVisibilityChanged(bool visible)
        {
            if (!visible)
                Frame(HUDManager.Instance, false, 0f, VanillaHudElementAlpha.RecordedTargets);
        }

        /// <summary>
        /// Clock, from SetClock's postfix: activity when the displayed hour changes or the ship-leaving glyph turns
        /// on. Not each new minute, which would keep the clock awake for good.
        /// </summary>
        internal static void ObserveClock(HUDManager hud)
        {
            if (!_any || hud == null)
                return;

            int hour = DisplayedHour(hud);
            bool leaving = hud.shipLeavingEarlyIcon != null && hud.shipLeavingEarlyIcon.enabled;
            if (hour != _clockHour || (leaving && !_shipLeaving))
                Ping(hud.Clock);
            _clockHour = hour;
            _shipLeaving = leaving;
        }

        /// <summary>
        /// Control Tips, from the one site ChangeControlTip, ChangeControlTipMultiple and ClearControlTips reach:
        /// activity only when a line's text actually changed.
        /// </summary>
        internal static void ObserveControlTips(HUDManager hud)
        {
            if (!_any || hud == null)
                return;

            TextMeshProUGUI[] lines = hud.controlTipLines;
            if (lines == null)
                return;

            if (_tipTexts == null || _tipTexts.Length != lines.Length)
                _tipTexts = new string[lines.Length];

            bool changed = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string text = lines[i] != null ? lines[i].text : null;
                if (string.Equals(text, _tipTexts[i], StringComparison.Ordinal))
                    continue;

                _tipTexts[i] = text;
                changed = true;
            }

            if (changed)
                Ping(hud.Tooltips);
        }

        /// <summary>
        /// Vitals, every local frame: activity when health changed, while stamina is not full, when the displayed carry
        /// weight changed and when the held battery item or its 10 % charge step changed (#1882 S8), and when Oxygen's
        /// reading lights another tick of the oxygen row or while it reads under <see cref="VisorFrameLayout.OxygenLow"/>,
        /// read only through <see cref="OxygenMeterReader.TryRead"/> (none while it does not answer), under every theme. A
        /// no-op while no element can idle (<c>_any</c>), and <see cref="Ping"/> is a no-op without one.
        /// </summary>
        internal static void ObserveVitals(PlayerControllerB player)
        {
            if (!_any || player == null)
                return;

            GameNetworkManager network = GameNetworkManager.Instance;
            if (network == null || player != network.localPlayerController || player.isPlayerDead)
                return;

            HUDManager hud = HUDManager.Instance;
            if (hud == null)
                return;

            // The held battery: an inserted battery on a battery item.
            GrabbableObject held = player.currentlyHeldObjectServer;
            bool battery = held != null && held.itemProperties != null && held.itemProperties.requiresBattery
                && held.insertedBattery != null;
            int itemId = battery ? held.GetInstanceID() : 0;
            int step = battery ? VitalsWake.ChargeStep(held.insertedBattery.charge) : 0;
            int oxygenPercent = -1, oxygenLit = -1;
            OxygenMeterReader oxygen = OxygenMeterReader.Shared;
            if (oxygen != null && oxygen.TryRead(out float fill))
            {
                oxygenPercent = VisorFrameHotbarBars.Percent(fill);
                oxygenLit = VisorFrameHotbarBars.LitTicks(oxygenPercent);
            }

            if (_vitals.Step(player.health, player.sprintMeter, VitalsWake.Pounds(player.carryWeight), itemId, step, oxygenPercent,
                    oxygenLit))
                Ping(hud.PlayerInfo);
        }

        /// <summary>
        /// Hotbar, from each paint of the Immersive frame's hotbar: activity when the held slot's readout (a cell's, or the
        /// utility slot's while it is held, as slot <c>HotbarViewModel.UtilitySlotIndex</c>) or the throwable slot changed
        /// (<see cref="HotbarWake"/>), so a shot wakes a faded or hidden hotbar while a battery's draining charge does so
        /// only as it first reads low (its percent, <see cref="VisorFrameHotbarBars.Percent"/>).
        /// While the local player is dead the readout is forgotten, so the first paint after the revive only learns it. A
        /// no-op while no element can idle.
        /// </summary>
        internal static void ObserveHotbar(int selectedSlot, in VisorHotbarGauge selected, bool throwShown, int throwCount, bool throwHeld)
        {
            if (!_any)
                return;

            GameNetworkManager network = GameNetworkManager.Instance;
            PlayerControllerB player = network != null ? network.localPlayerController : null;
            if (player == null)
                return;
            if (player.isPlayerDead)
            {
                ForgetHotbar();
                return;
            }

            HUDManager hud = HUDManager.Instance;
            if (hud == null)
                return;

            int number = selected.Kind == VisorHotbarGaugeKind.Charge ? VisorFrameHotbarBars.Percent(selected.Charge) : selected.Rounds;
            NoteHotbar(hud.Inventory, selectedSlot, WakeKind(selected.Kind), number, selected.Capacity, selected.Spare,
                throwShown, throwCount, throwHeld);
        }

        private static int WakeKind(VisorHotbarGaugeKind kind)
        {
            switch (kind)
            {
                case VisorHotbarGaugeKind.Charge: return HotbarWake.Charge;
                case VisorHotbarGaugeKind.Ammo: return HotbarWake.Ammo;
                case VisorHotbarGaugeKind.Pull: return HotbarWake.Pull;
                default: return HotbarWake.None;
            }
        }

        // previousHours is the hour SetClock last displayed; resolved once. Without it the hour never reads as changed.
        private static int DisplayedHour(HUDManager hud)
        {
            if (!_previousHoursResolved)
            {
                _previousHoursResolved = true;
                try
                {
                    _previousHoursRef = AccessTools.FieldRefAccess<HUDManager, int>("previousHours");
                }
                catch (Exception e)
                {
                    _previousHoursRef = null;
                    UiPlugin.Log?.LogWarning("[Y4NGZUI] HUDManager.previousHours is unavailable; the idle clock "
                        + "wakes only on vanilla's own writes and the ship-leaving glyph: " + e.Message);
                }
            }

            return _previousHoursRef != null ? _previousHoursRef(hud) : _clockHour;
        }

        static partial void Landed(HUDManager hud, HUDElement element, float effective)
        {
            if (ReferenceEquals(element, hud.Clock))
                ClockRenderer.OnClockAlphaSet(hud, effective);
        }

        static partial void ResetDriver()
        {
            _clockHour = int.MinValue;
            _shipLeaving = false;
            _tipTexts = null;
            _vitals.Reset();
        }
    }

    /// <summary>
    /// #1631: the vitals' idle activity. Y4NGZUI's own vitals readers exist only while it owns Vitals, never under
    /// the Vanilla theme, so this reads the local player after vanilla's LateUpdate under every theme.
    /// </summary>
    [HarmonyPatch(typeof(PlayerControllerB), "LateUpdate")]
    internal static class HudIdleFadeVitalsPatch
    {
        [HarmonyPostfix]
        private static void Postfix(PlayerControllerB __instance) => HudIdleFade.ObserveVitals(__instance);
    }

    /// <summary>
    /// #1523 C2: the window in which Terminal.BeginUsingTerminal and Terminal.QuitTerminal ping the chat
    /// (<see cref="TerminalChatPing"/>). The prefix runs first, ahead of any prefix that skips the original
    /// (Y4NGZShipSystems has one on BeginUsingTerminal); the void finalizer closes the window whether the call ran, was
    /// skipped or threw, and never swallows the exception.
    /// </summary>
    [HarmonyPatch]
    internal static class TerminalChatPingPatches
    {
        [HarmonyPatch(typeof(Terminal), nameof(Terminal.BeginUsingTerminal))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void PreBeginUsingTerminal() => TerminalChatPing.Enter();

        [HarmonyPatch(typeof(Terminal), nameof(Terminal.BeginUsingTerminal))]
        [HarmonyFinalizer]
        private static void FinalizeBeginUsingTerminal() => TerminalChatPing.Exit();

        [HarmonyPatch(typeof(Terminal), nameof(Terminal.QuitTerminal))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void PreQuitTerminal() => TerminalChatPing.Enter();

        [HarmonyPatch(typeof(Terminal), nameof(Terminal.QuitTerminal))]
        [HarmonyFinalizer]
        private static void FinalizeQuitTerminal() => TerminalChatPing.Exit();
    }
}
