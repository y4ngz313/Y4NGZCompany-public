using System;
using System.Globalization;
using BepInEx.Configuration;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    internal static partial class NativeSettingsRegistryRows
    {
        private const string HudOpacityId = "y4ngz.ui.hud-opacity";

        // #1882 (R2b): [Theme] HUD Opacity and the HUD opacity row over it: the real registry, the real built-in row and
        // BepInEx persistence, under both themes.
        private static void HudOpacitySettingRows(Fixture fixture, Action<bool, string> assert)
        {
            ConfigEntry<float> entry = HudOpacitySettings.Opacity;
            var range = entry?.Description.AcceptableValues as AcceptableValueRange<float>;
            assert(entry != null && entry.Definition.Section == "Theme" && entry.Definition.Key == "HUD Opacity"
                    && (float)entry.DefaultValue == 1f && range != null && range.MinValue == 0.2f && range.MaxValue == 1f
                    && fixture.Config.TryGetEntry("Theme", "HUD Opacity", out ConfigEntry<float> found) && ReferenceEquals(found, entry),
                "R2b-OP-PAGE1: [Theme] HUD Opacity is a float defaulting to 1 over the range 0.2 to 1, in the plugin's own config.");
            if (entry == null)
                return;

            foreach (HudTheme theme in new[] { HudTheme.Vanilla, HudTheme.Hairline })
            {
                fixture.Configure(theme, HudColorPreset.Default);
                entry.Value = 1f;
                NativeSettingsRegistry registry = Builtins();
                var row = Find(registry, HudOpacityId) as HudSettingsSlider;
                bool afterScale = false;
                foreach (var column in SettingsPage.Arrange(registry))
                {
                    int at = column.Rows.FindIndex(shown => shown.Id == HudOpacityId);
                    if (at > 0)
                        afterScale = column.Rows[at - 1].Id == HudScaleId;
                }
                assert(row != null && row.Label == "HUD opacity" && row.Min == 0.2f && row.Max == 1f && row.Step == 0.05f
                        && row.DefaultValue == (float)entry.DefaultValue && registry.IsVisible(HudOpacityId)
                        && SectionOf(registry, HudOpacityId) == NativeSettingsPageOrder.Theme && afterScale,
                    $"R2b-OP-PAGE2: under {theme} the HUD opacity row is a 0.2 to 1 slider in steps of 0.05, defaulting to the key's 1, visible in Theme right after HUD scale.");
                if (row == null)
                    continue;

                assert(registry.SetSlider(HudOpacityId, 0.6f) && entry.Value == 1f,
                    $"R2b-OP-PAGE2: {theme} stages 0.6 without writing the key.");
                registry.Save();
                assert(Near(entry.Value, 0.6f)
                        && Near(float.Parse(Persisted(fixture, "Theme", "HUD Opacity") ?? "NaN", CultureInfo.InvariantCulture), 0.6f)
                        && Near(Builtins().GetSlider(HudOpacityId), 0.6f),
                    $"R2b-OP-PAGE2: {theme}'s Save writes [Theme] HUD Opacity = 0.6 and reopening reads it back.");
                registry.ResetToDefaultsAndSave();
                assert(entry.Value == 1f && Persisted(fixture, "Theme", "HUD Opacity") == "1",
                    $"R2b-OP-PAGE3: Reset to defaults under {theme} returns HUD opacity to 1.0.");
            }
        }

        // #1882 (R2b): the ControlTips prefab replay as Y4ngzPromptOverlay.ReplayPrefabView drives it with HUD opacity: that
        // line passes HudOpacity.Apply over the overlay's alpha as the lines' alpha. The overlay is plugin-only, so these
        // rows pass the argument as that line computes it and hold what the replay does with it: the lines take it, the
        // cursor tip and the hold ring take no alpha from it.
        private static void HudOpacityControlTipRows(Fixture fixture, Action<bool, string> assert)
        {
            var lines = new[] { "Grab : [E]", "Scan : [RMB]", "Drop : [G]" };
            var tipRows = new ControlTipRow[lines.Length];
            var hold = new HoldRingSample(0.4f, 0.7f);
            var point = new UnityEngine.Vector2(12f, -30f);
            float[] alphas = { 1f, 0.6f, 0.35f, 0f, float.Epsilon, float.NaN };
            try
            {
                HudOpacity.Store(1f);
                bool identity = true;
                foreach (float alpha in alphas)
                {
                    var view = new OpacityTipsView();
                    PromptPrefabReplay.Replay(view, new PromptPrefabReplay.RowMemory(), lines, tipRows, lines.Length, 8,
                        HudOpacity.Apply(alpha), alpha, 1f, 0f, PromptCursorState.Active, point, hold, "Grab : [E]");
                    for (int i = 0; i < lines.Length; i++)
                        identity &= BitConverter.SingleToInt32Bits(view.Alpha[i]) == BitConverter.SingleToInt32Bits(alpha);
                }
                assert(identity, "R2b-OP-REPLAY1: the replay hands each line the alpha it is passed, and at m == 1 HudOpacity.Apply passes the overlay's alpha itself, bit for bit.");

                var full = new OpacityTipsView();
                PromptPrefabReplay.Replay(full, new PromptPrefabReplay.RowMemory(), lines, tipRows, lines.Length, 8,
                    HudOpacity.Apply(0.6f), 0.6f, 1f, 0f, PromptCursorState.Active, point, hold, "Grab : [E]");
                HudOpacity.Store(0.5f);
                var dimmed = new OpacityTipsView();
                PromptPrefabReplay.Replay(dimmed, new PromptPrefabReplay.RowMemory(), lines, tipRows, lines.Length, 8,
                    HudOpacity.Apply(0.6f), 0.6f, 1f, 0f, PromptCursorState.Active, point, hold, "Grab : [E]");
                bool linesDimmed = true;
                for (int i = 0; i < lines.Length; i++)
                    linesDimmed &= dimmed.Alpha[i] == 0.6f * 0.5f && full.Alpha[i] == 0.6f;
                assert(linesDimmed, "R2b-OP-REPLAY2: passed HudOpacity.Apply over the overlay's 0.6 at m = 0.5, the replay shows each line at 0.3.");
                assert(dimmed.CursorVisible == full.CursorVisible && dimmed.CursorPoint.x == full.CursorPoint.x
                        && dimmed.CursorPoint.y == full.CursorPoint.y
                        && dimmed.CursorHold == full.CursorHold && dimmed.CursorText == full.CursorText
                        && dimmed.CursorVisible && dimmed.CursorHold == 0.4f,
                    "R2b-OP-REPLAY3: at m = 0.5 the replay gives the cursor tip and the hold ring what it gives them at m == 1: shown, at the same point, the same fill and text, no alpha.");
            }
            finally
            {
                HudOpacity.Store(1f);
            }
        }

        // #1882 (R2b, verifier round 6): the Notifications prefab's Status lane through the real replay, as
        // NotificationRenderer drives it with vanilla's PlayerInfo intent x m. Settled at m = 0.5, m -> 0.2 shows 0.2 on the
        // next replay, with no 0.3 s ease; an ease in flight when m changes runs on frame for frame as a lane at 0.2
        // throughout runs it.
        private static void HudOpacityStatusLaneRows(Fixture fixture, Action<bool, string> assert)
        {
            const float Frame = 1f / 60f;
            const int Frames = 20;
            const int Change = 5;
            float now = 0f;
            var queue = new NotificationQueue(NotificationDurations.Vanilla, () => now);
            try
            {
                HudOpacity.Store(0.5f);
                var view = new OpacityNotificationView();
                var replay = new NotificationPrefabReplay(0.25f);
                replay.Replay(view, queue, HudOpacity.Apply(1f));
                now += Frame;
                replay.Replay(view, queue, HudOpacity.Apply(1f));
                bool settled = view.Status == 0.5f;
                HudOpacity.Store(0.2f);
                now += Frame;
                replay.Replay(view, queue, HudOpacity.Apply(1f));
                assert(settled && view.Status == HudOpacity.Apply(1f),
                    $"R2b-OP-STATUS1: the real replay's Status lane settled at m = 0.5 shows 0.2 on the replay after m -> 0.2, with no 0.3 s ease (alpha {view.Status}).");

                // A lane at m = 0.2 throughout, easing from vanilla's 1 toward 0.13.
                float start = now;
                var steadyView = new OpacityNotificationView();
                var steady = new NotificationPrefabReplay(0.25f);
                steady.Replay(steadyView, queue, HudOpacity.Apply(1f));
                var expected = new float[Frames];
                for (int frame = 0; frame < Frames; frame++)
                {
                    now += Frame;
                    steady.Replay(steadyView, queue, HudOpacity.Apply(0.13f));
                    expected[frame] = steadyView.Status;
                }

                // The same ease begun at m = 0.5, on the same clock steps, with m -> 0.2 five frames in.
                HudOpacity.Store(0.5f);
                now = start;
                var easingView = new OpacityNotificationView();
                var easing = new NotificationPrefabReplay(0.25f);
                easing.Replay(easingView, queue, HudOpacity.Apply(1f));
                bool before = true;
                bool after = true;
                for (int frame = 0; frame < Frames; frame++)
                {
                    if (frame == Change)
                        HudOpacity.Store(0.2f);
                    now += Frame;
                    easing.Replay(easingView, queue, HudOpacity.Apply(0.13f));
                    if (frame < Change)
                        before &= Math.Abs(easingView.Status - expected[frame] * 2.5f) < 1e-5f;
                    else
                        after &= Math.Abs(easingView.Status - expected[frame]) < 1e-5f;
                }
                bool inFlight = expected[Frames - 1] > 0.2f * 0.13f + 0.001f;
                assert(before && after && inFlight,
                    $"R2b-OP-STATUS2: the real replay's Status lane easing from 1 toward vanilla's 0.13 at m = 0.5, m -> 0.2 five frames in: every frame before is 2.5 x a lane's at 0.2 throughout, and from the change on it is that lane's own (frame {Frames}: {easingView.Status}, expected {expected[Frames - 1]}), still easing.");
            }
            finally
            {
                HudOpacity.Store(1f);
            }
        }

        // Core's ControlTips attachment as the replay sees it: each line's last alpha and the cursor's last write.
        private sealed class OpacityTipsView : IHudControlTipsView
        {
            internal readonly float[] Alpha = new float[PromptPrefabReplay.MaxLines];
            private readonly bool[] _active = new bool[PromptPrefabReplay.MaxLines];
            internal bool CursorVisible;
            internal UnityEngine.Vector2 CursorPoint;
            internal float CursorHold;
            internal string CursorText;

            public void SetLine(int index, string text, float alpha, bool active)
            {
                Alpha[index] = alpha;
                _active[index] = active;
            }

            public void SetCursor(bool visible, UnityEngine.Vector2 point, float hold, string text)
            {
                CursorVisible = visible;
                CursorPoint = point;
                CursorHold = hold;
                CursorText = text;
            }

            public int LineRows(int index) => _active[index] ? 1 : 0;
        }

        // Core's Notifications attachment as the replay sees it: the Status lane's last alpha; cards are not drawn.
        private sealed class OpacityNotificationView : IHudNotificationView
        {
            internal float Status = float.NaN;

            public void SetCard(HudNotificationLane lane, int index, string header, string body, bool warning, bool active)
            {
            }

            public float PlayShow(HudNotificationLane lane, int index) => 0f;

            public float PlayHide(HudNotificationLane lane, int index) => 0f;

            public float PlayWarning(HudNotificationLane lane, int index) => 0f;

            public void SetLaneAlpha(HudNotificationLane lane, float alpha)
            {
                if (lane == HudNotificationLane.Status)
                    Status = alpha;
            }
        }
    }
}
