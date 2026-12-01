using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCore.Lifecycle;

namespace Y4NGZUI
{
    // #1882 (R2b): HUD opacity in the game. A change of the setting rescales the stock targets, the groups outside them
    // that carry it (CollectCarriers) and what holds saved for all of them at once, and every Hairline writer takes the new
    // m on its next frame; one tick after the idle fade's steps the insanity HUD dropout (HudDropout), the hit dip
    // (HudHitFlicker), then the Immersive frame's flicker (HudFlicker), and watches vanilla's planet intro card; the
    // teardown ends the dropout and a dip and hands every stock element back without m.
    internal static partial class HudOpacity
    {
        private static bool _installed;

        // The ControlTips line paths, built once: the walk runs on every frame of a hit dip and allocates nothing.
        private static readonly string[] LinePaths = BuildLinePaths();

        /// <summary>
        /// Called once from <c>UiPlugin.Awake</c> after <see cref="HudIdleFade.Install"/>, so this tick runs after the idle
        /// fade's in the same slot. Teardown runs ahead of the HUD surfaces', so they hand back targets without m.
        /// </summary>
        internal static void Install()
        {
            if (_installed || HudOpacitySettings.Opacity == null)
                return;

            _installed = true;
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Ui,
                ModuleTeardownOrder.ThemeObservers,
                "HudOpacity",
                Uninstall);
            Carriers = CollectCarriers;
            Set(HudOpacitySettings.Opacity.Value, HUDManager.Instance);
            HudOpacitySettings.Opacity.SettingChanged += OnSettingChanged;
            ModuleTickRegistry.RegisterTick(
                ModuleHarmonyIds.Ui,
                ModuleTickOrder.GameplayUiVisibility,
                "HudOpacity",
                Tick);
        }

        private static void Uninstall()
        {
            if (!_installed)
                return;

            _installed = false;
            HudOpacitySettings.Opacity.SettingChanged -= OnSettingChanged;
            HudDropout.Teardown();
            HudHitFlicker.Clear();
            HudFlicker.Clear();
            Set(Max, HUDManager.Instance);
            Carriers = null;
        }

        private static void OnSettingChanged(object sender, EventArgs args) =>
            Set(HudOpacitySettings.Opacity.Value, HUDManager.Instance);

        // The dropout's step first, so the frame's flicker reads this frame's lead-in; then the hit dip's step (one test
        // while none runs), then the frame's flicker; then, at m == 1, nothing to watch: returns before any read.
        private static void Tick()
        {
            HudDropout.Step();
            HudHitFlicker.Step();
            HudFlicker.Step();
            if (_multiplier != Max)
                Frame(HUDManager.Instance);
        }

        // The carriers (HudOpacity.Carriers.cs), each from the writer that multiplies it, by that writer's own test of
        // whether it drives the group now. Runs only on a change of a factor.
        private static int CollectCarriers(HUDElement source, CanvasGroup[] into)
        {
            int count = 0;
            if (source == null)
            {
                // Written × m: the Vitals and Hotbar layers, the Clock instance's root, the Notifications instance's
                // Statuses lane and the ControlTips instance's lines.
                count = Add(into, count, NativePlayerHudController.OpacityLayer);
                count = Add(into, count, HotbarRenderer.OpacityLayer);
                count = Add(into, count, ClockRenderer.OpacityGroup);
                count = Add(into, count, NotificationRenderer.OpacityStatusLane);
                Transform tips = Y4ngzPromptOverlay.OpacityLines;
                if (tips != null)
                {
                    for (int line = 0; line < HudPrefabContract.ControlTipsPath.LineCount; line++)
                        count = Add(into, count, LineGroup(tips, line));
                }
                return count;
            }

            // Mirrors of the element's live group alpha: the Chat instance's root, the plate hotbar row and the plate
            // status lane.
            HUDManager hud = HUDManager.Instance;
            if (hud == null)
                return count;
            if (ReferenceEquals(source, hud.Chat))
                return Add(into, count, ChatCoverage.MirroredGroup);
            if (ReferenceEquals(source, hud.Inventory))
                return Add(into, count, HotbarRenderer.MirroredRowGroup);
            if (ReferenceEquals(source, hud.PlayerInfo))
                return Add(into, count, NotificationRenderer.MirroredStatusLaneGroup);
            return count;
        }

        /// <summary>
        /// The ControlTips instance <paramref name="tips"/> as its writer first replays it (Y4ngzPromptOverlay): each
        /// line's group starts carrying m (<see cref="BeginCarrying"/>). Nothing for null.
        /// </summary>
        internal static void BeginCarryingLines(Transform tips)
        {
            if (tips == null)
                return;
            for (int line = 0; line < HudPrefabContract.ControlTipsPath.LineCount; line++)
                BeginCarrying(LineGroup(tips, line));
        }

        // A ControlTips instance's line group (HudControlTipsPrefabRenderer writes each line's alpha there); null when
        // the instance lacks it.
        private static CanvasGroup LineGroup(Transform tips, int line)
        {
            Transform node = tips.Find(LinePaths[line]);
            return node != null ? node.GetComponent<CanvasGroup>() : null;
        }

        private static string[] BuildLinePaths()
        {
            var paths = new string[HudPrefabContract.ControlTipsPath.LineCount];
            for (int line = 0; line < paths.Length; line++)
                paths[line] = HudPrefabContract.ControlTipsPath.Line(line);
            return paths;
        }

        private static int Add(CanvasGroup[] into, int count, CanvasGroup group)
        {
            if (group == null || count >= into.Length)
                return count;
            into[count] = group;
            return count + 1;
        }
    }
}
