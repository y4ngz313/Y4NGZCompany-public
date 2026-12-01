using System;
using System.IO;
using BepInEx.Configuration;
using UnityEngine;
using Y4NGZUI;
using Y4NGZUI.Themes.Hairline;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The always-on centre crosshair (<c>[Elements] Show Crosshair</c>): its decision (<see cref="CentreMark.Requested"/>)
    /// over the reticle's one gate (<see cref="ReticleGate"/>), its geometry, and what each theme's chrome or the visor model
    /// makes of it. Engine-free: the live gate terms (<c>GameplayUiVisibility</c>), the pooled Images, the Immersive
    /// drawer's graphics and the player's real cursor icon are not covered; they need the game.
    /// </summary>
    internal static class CentreMarkRows
    {
        private const float PxPerUnit1080 = 2.1333f; // the reticle's canvas units are 1080p / 2.1333
        private const float DesignUnit = 2.844f; // design px per reticle unit on a 1440-high screen
        private static readonly Color Accent = new Color(1f, 0.46f, 0f, 1f);

        internal static void Run(Action<bool, string> assert)
        {
            string root = Environment.GetEnvironmentVariable("Y4NGZ_TEST_ARTIFACTS") ?? Path.GetTempPath();
            string directory = Path.Combine(root, "CentreMarkRows-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                ReticleSettings.BindConfig(new ConfigFile(Path.Combine(directory, "Y4NGZUI.cfg"), false));
                TheKeyIsOffByDefault(assert);
                SettingOffRequestsNothing(assert);
                OnWithNothingElseRequestsAMark(assert);
                OnlyOneStateRequestsAMark(assert);
                AWeaponNeverSharesTheCentre(assert);
                ACursorIconNeverSharesTheCentre(assert);
                EveryHideCaseClosesTheOneGate(assert);
                ToggleTakesEffectBothWays(assert);
                GeometryIsAnOpenPlus(assert);
                VanillaDrawsTheMarkInTheAccent(assert);
                HairlineDrawsHairInk(assert);
                ImmersiveDrawsVisorStrips(assert);
                ThemeSwitchKeepsOneMark(assert);
            }
            finally
            {
                ReticleSettings.ShowCrosshairEntry.Value = false;
                Directory.Delete(directory, true);
            }
        }

        // XM0: the key is [Elements] Show Crosshair, bool, off by default, with a plain-English description.
        private static void TheKeyIsOffByDefault(Action<bool, string> assert)
        {
            ConfigEntry<bool> entry = ReticleSettings.ShowCrosshairEntry;
            assert(entry != null && entry.Definition.Section == "Elements" && entry.Definition.Key == "Show Crosshair"
                    && !(bool)entry.DefaultValue && !entry.Value && !ReticleSettings.ShowCrosshair
                    && entry.Description.Description.Contains("crosshair"),
                "XM0: [Elements] Show Crosshair must be a bool off by default, so a fresh install draws no centre mark.");
        }

        // XM1: with the setting off no state at all asks for the mark: every gate term, the weapon and the cursor icon.
        private static void SettingOffRequestsNothing(Action<bool, string> assert)
        {
            ReticleSettings.ShowCrosshairEntry.Value = false;
            int requested = 0;
            string first = null;
            for (int state = 0; state < StateCount; state++)
            {
                if (!CentreMark.Requested(GateOf(state), WeaponOf(state), IconOf(state)))
                    continue;
                requested++;
                first = first ?? Describe(state);
            }

            assert(requested == 0,
                $"XM1: with Show Crosshair off the centre mark must never be requested, in any gate, weapon or cursor state ({requested} of {StateCount} states asked for it; first: {first}).");
        }

        // XM2: on, the gate open, no weapon and no cursor icon: the mark is requested.
        private static void OnWithNothingElseRequestsAMark(Action<bool, string> assert)
        {
            ReticleSettings.ShowCrosshairEntry.Value = true;
            assert(CentreMark.Requested(Open(), false, false),
                "XM2: with Show Crosshair on, an open gate, no weapon reticle and no interaction icon, the centre mark must be requested.");
        }

        // XM3: across every gate, weapon and icon state, exactly one asks for the mark: the open gate with neither.
        private static void OnlyOneStateRequestsAMark(Action<bool, string> assert)
        {
            ReticleSettings.ShowCrosshairEntry.Value = true;
            int requested = 0;
            string wrong = null;
            for (int state = 0; state < StateCount; state++)
            {
                bool asks = CentreMark.Requested(GateOf(state), WeaponOf(state), IconOf(state));
                bool shouldAsk = state == OpenState;
                if (asks)
                    requested++;
                if (asks != shouldAsk)
                    wrong = wrong ?? Describe(state);
            }

            assert(requested == 1 && wrong == null,
                $"XM3: with Show Crosshair on, only the open gate with no weapon and no cursor icon may request the mark ({requested} of {StateCount} states did; first wrong: {wrong}).");
        }

        // XM4: weaponShown (a weapon reticle requested or still fading out) blocks the mark, with the gate open.
        private static void AWeaponNeverSharesTheCentre(Action<bool, string> assert)
        {
            ReticleSettings.ShowCrosshairEntry.Value = true;
            bool weaponShown = CentreMark.Requested(Open(), true, false);
            bool weaponAndIcon = CentreMark.Requested(Open(), true, true);
            assert(!weaponShown && !weaponAndIcon,
                "XM4: with the gate open, weaponShown must block the centre mark, with or without an icon showing.");
        }

        // XM5: the game's own interaction icon on screen means no mark: the icon, the Hairline ring and the Immersive ring
        // all stand in for it.
        private static void ACursorIconNeverSharesTheCentre(Action<bool, string> assert)
        {
            ReticleSettings.ShowCrosshairEntry.Value = true;
            assert(!CentreMark.Requested(Open(), false, true),
                "XM5: while the interaction icon shows (looking at something usable) the centre mark must not be requested, in any theme.");
        }

        // XM6: each way the reticle hides closes the one gate, and the weapon reticle and the mark are both held by it:
        // the first from ReticleGate.Open, the second from CentreMark.Requested over the same input. The eight UI terms
        // (GameplayUiVisibility's terminal, Hide HUD key, vanilla HideHUD, pause, competing modal, round end, landing
        // and takeoff, insanity dropout) all reach the gate as UiVisible false; the terms themselves run in the game.
        private static void EveryHideCaseClosesTheOneGate(Action<bool, string> assert)
        {
            ReticleSettings.ShowCrosshairEntry.Value = true;
            ReticleGateInput open = Open();
            bool baseline = ReticleGate.Open(open) && CentreMark.Requested(open, false, false);
            var cases = new (string Reason, ReticleGateInput Input)[]
            {
                ("terminal in use", With(uiVisible: false)),
                ("Hide HUD key held", With(uiVisible: false)),
                ("vanilla HideHUD or hudHidden", With(uiVisible: false)),
                ("pause menu (HUD gate)", With(uiVisible: false)),
                ("competing modal", With(uiVisible: false)),
                ("round-end report", With(uiVisible: false)),
                ("landing or takeoff window", With(uiVisible: false)),
                ("insanity HUD dropout", With(uiVisible: false)),
                ("quick menu open", With(menuOpen: true)),
                ("player dead", With(dead: true)),
                ("typing in chat", With(typingChat: true)),
                ("in the terminal menu", With(inTerminalMenu: true)),
                ("in a special menu", With(inSpecialMenu: true)),
                ("not the owner", With(owner: false)),
                ("not player controlled", With(controlled: false)),
                ("not the local player", With(local: false)),
            };
            string weaponLeaks = null;
            string markLeaks = null;
            foreach ((string reason, ReticleGateInput input) in cases)
            {
                if (ReticleGate.Open(input))
                    weaponLeaks = weaponLeaks ?? reason;
                if (CentreMark.Requested(input, false, false))
                    markLeaks = markLeaks ?? reason;
            }

            assert(baseline && weaponLeaks == null && markLeaks == null,
                $"XM6: every hide case must close the one reticle gate, which holds the weapon reticle (leaks: {weaponLeaks ?? "none"}) and the centre mark (leaks: {markLeaks ?? "none"}) alike; the open gate passes both ({baseline}).");
        }

        // XM8: the setting takes effect at once both ways, with no state kept between reads: on asks, off withdraws, on
        // asks again, and a frame with no mark draws no strip and no reach.
        private static void ToggleTakesEffectBothWays(Action<bool, string> assert)
        {
            ConfigEntry<bool> entry = ReticleSettings.ShowCrosshairEntry;
            entry.Value = true;
            bool on = CentreMark.Requested(Open(), false, false);
            entry.Value = false;
            bool off = !CentreMark.Requested(Open(), false, false);
            entry.Value = true;
            bool again = CentreMark.Requested(Open(), false, false);

            var segments = new ReticleSegment[ReticleGeometry.PoolSize];
            int marks = ReticleGeometry.BuildCentreMark(segments, 0);
            VisorPictureView view = new VisorPictureView(500f, 300f, 1f, 1f, 16f / 9f);
            var strokes = new VisorFrameStrokes();
            var drawn = new ReticleFrame(segments, ReticleShape.None, 0, ReticleShape.None, 0, 0f, 0f, 0f, 0f, 0f, 1f, 1f, marks);
            var cleared = new ReticleFrame(segments, ReticleShape.None, 0, ReticleShape.None, 0, 0f, 0f, 0f, 0f, 0f, 1f, 1f);
            VisorCrosshairModel.Reticle(strokes, in view, DesignUnit, DesignUnit, in drawn);
            int withMark = strokes.Strips.Count;
            VisorCrosshairModel.Reticle(strokes, in view, DesignUnit, DesignUnit, in cleared);
            VisorCrosshairModel.Rest(in view, DesignUnit, DesignUnit, in cleared, new ReticleSegment[ReticleGeometry.PoolSize],
                out float reach, out float radius);

            assert(on && off && again && withMark == 4 && strokes.Strips.Count == 0 && reach == 0f && radius == 0f,
                $"XM8: Show Crosshair must request the mark when on and withdraw it when off, on the next read both ways (on {on}, off {off}, on again {again}), and a frame without the mark must draw no strip and no reach (strips {withMark} then {strokes.Strips.Count}, reach {reach}).");
        }

        // XM9: the mark is an open plus of four non-square ticks: 3.5 x 2 units, their inner ends 2 units from the centre,
        // so 7.5 x 4.3 px ticks 4.3 px clear of the centre at 1080, mirrored on both axes.
        private static void GeometryIsAnOpenPlus(Action<bool, string> assert)
        {
            var segments = new ReticleSegment[ReticleGeometry.PoolSize];
            int count = ReticleGeometry.BuildCentreMark(segments, 0);
            bool shape = count == 4 && count == ReticleGeometry.CentreMarkSegments;
            const float centre = 2f + 3.5f / 2f;
            int up = 0, down = 0, left = 0, right = 0;
            for (int i = 0; shape && i < count; i++)
            {
                ReticleSegment s = segments[i];
                shape &= s.Width != s.Height && s.RotationDegrees == 0f && s.Opacity == 1f;
                bool vertical = s.Height > s.Width;
                shape &= vertical
                    ? s.Width == 2f && s.Height == 3.5f && s.X == 0f && Math.Abs(s.Y) == centre
                    : s.Height == 2f && s.Width == 3.5f && s.Y == 0f && Math.Abs(s.X) == centre;
                up += s.Y > 0f ? 1 : 0;
                down += s.Y < 0f ? 1 : 0;
                left += s.X < 0f ? 1 : 0;
                right += s.X > 0f ? 1 : 0;
            }

            var offset = new ReticleSegment[ReticleGeometry.PoolSize];
            int placed = ReticleGeometry.BuildCentreMark(offset, 6);
            bool atOffset = placed == 4 && offset[6].Height == 3.5f && offset[9].Width == 3.5f;
            assert(shape && up == 1 && down == 1 && left == 1 && right == 1 && atOffset,
                "XM9: the centre mark must be four non-square ticks (3.5 x 2 units) a 2-unit gap from the centre, one on each side, written at the given offset.");
        }

        // XM10: Vanilla's chrome draws the mark in the Color Theme accent, not white, at the authored stroke: the ticks
        // keep their size.
        private static void VanillaDrawsTheMarkInTheAccent(Action<bool, string> assert)
        {
            var segments = new ReticleSegment[ReticleGeometry.PoolSize];
            ReticleGeometry.BuildCentreMark(segments, 0);
            ReticleChrome vanilla = ReticleChrome.Unthemed(Accent);
            bool unthinned = vanilla.StrokeScale == 1f;
            for (int i = 0; i < 4; i++)
            {
                ReticleSegment drawn = vanilla.ApplyStroke(segments[i]);
                unthinned &= drawn.Width == segments[i].Width && drawn.Height == segments[i].Height;
            }

            assert(vanilla.MarkColor == Accent && vanilla.MarkColor != vanilla.SegmentColor && vanilla.SegmentColor == Color.white
                    && Math.Abs(CentreMark.Alpha - 0.78f) < 1e-6f && unthinned,
                $"XM10: Vanilla must draw the centre mark in the Color Theme accent at 0.78, unthinned, while its weapon bars stay white (mark {vanilla.MarkColor.r},{vanilla.MarkColor.g},{vanilla.MarkColor.b}).");
        }

        // XM11: Hairline's chrome draws the mark in its Ink, thinned to the 1.5 px hairline across and down; the tick
        // length stays.
        private static void HairlineDrawsHairInk(Action<bool, string> assert)
        {
            var segments = new ReticleSegment[ReticleGeometry.PoolSize];
            ReticleGeometry.BuildCentreMark(segments, 0);
            float stroke = HairlineStyle.StrokePx / PxPerUnit1080;
            ReticleChrome hairline = ReticleChrome.Themed(HairlineStyle.Ink, HairlineStyle.Accent, stroke);
            bool thin = true;
            for (int i = 0; i < 4; i++)
            {
                ReticleSegment drawn = hairline.ApplyStroke(segments[i]);
                float minor = Math.Min(drawn.Width, drawn.Height) * PxPerUnit1080;
                float major = Math.Max(drawn.Width, drawn.Height);
                thin &= Math.Abs(minor - HairlineStyle.StrokePx) < 0.01f && major == 3.5f;
            }

            assert(hairline.MarkColor == (Color)HairlineStyle.Ink && hairline.MarkColor == hairline.SegmentColor && thin,
                "XM11: Hairline must draw the centre mark in its Ink with each tick thinned to the 1.5 px hairline and its length kept.");
        }

        // XM12: Immersive turns the mark into visor strips: four, a 2 px stroke along each tick at the weapon's settled level,
        // in the frame ink, centred on the picture, multiplied by the turret fade; the rest reach is the right tick's ink.
        private static void ImmersiveDrawsVisorStrips(Action<bool, string> assert)
        {
            var segments = new ReticleSegment[ReticleGeometry.PoolSize];
            int marks = ReticleGeometry.BuildCentreMark(segments, 0);
            VisorPictureView view = new VisorPictureView(500f, 300f, 1f, 1f, 16f / 9f);
            var strokes = new VisorFrameStrokes();
            string failed = null;
            foreach (float fade in new[] { 1f, 0.5f })
            {
                var frame = new ReticleFrame(segments, ReticleShape.None, 0, ReticleShape.None, 0, 0f, 0f, 0f, 0f, 0f, 1f, fade, marks);
                VisorCrosshairModel.Reticle(strokes, in view, DesignUnit, DesignUnit, in frame);
                if (strokes.Strips.Count != 4)
                {
                    failed = $"{strokes.Strips.Count} strips at fade {fade}";
                    break;
                }

                for (int i = 0; i < 4 && failed == null; i++)
                {
                    VisorFrameStrokes.Strip strip = strokes.Strips[i];
                    Vector3 a = strokes.Points[strip.First];
                    Vector3 b = strokes.Points[strip.First + strip.Count - 1];
                    float midX = (a.x + b.x) / 2f;
                    float midY = (a.y + b.y) / 2f;
                    float length = (float)Math.Sqrt((b.x - a.x) * (b.x - a.x) + (b.y - a.y) * (b.y - a.y)) + strip.Width;
                    float expectedLevel = VisorCrosshairTable.WeaponLevel * fade;
                    bool onAxis = Math.Abs(midX - view.CentreX) < 0.02f ? Math.Abs(Math.Abs(midY - view.CentreY) - 3.75f * DesignUnit) < 0.02f
                        : Math.Abs(midY - view.CentreY) < 0.02f && Math.Abs(Math.Abs(midX - view.CentreX) - 3.75f * DesignUnit) < 0.02f;
                    if (strip.Width != VisorCrosshairTable.BarStroke || Math.Abs(length - 3.5f * DesignUnit) > 0.02f || !onAxis
                        || Math.Abs(a.z - expectedLevel) > 1e-4f || strip.Colour.r != ImmersiveStyle.Frame.r
                        || strip.Colour.g != ImmersiveStyle.Frame.g || strip.Colour.b != ImmersiveStyle.Frame.b)
                        failed = $"tick {i} width {strip.Width} length {length} level {a.z} at fade {fade}";
                }
            }

            var rest = new ReticleFrame(segments, ReticleShape.None, 0, ReticleShape.None, 0, 0f, 0f, 0f, 0f, 0f, 1f, 1f, marks);
            VisorCrosshairModel.Rest(in view, DesignUnit, DesignUnit, in rest, new ReticleSegment[ReticleGeometry.PoolSize],
                out float reach, out float weaponRadius);
            assert(failed == null && Math.Abs(reach - 5.5f * DesignUnit) < 0.02f && weaponRadius == 0f,
                $"XM12: Immersive must draw the centre mark as four 2 px visor strips at 0.85 times the turret fade, centred, with the rest reach at the right tick's ink and no weapon radius ({failed}; reach {reach}, expected {5.5f * DesignUnit}).");
        }

        // XM13: a theme switch only changes how the one buffer is styled: through Vanilla, Hairline, back to Vanilla (the
        // chrome released) and Immersive, the same four ticks come out in the same places, so the mark is never doubled or
        // moved. The pooled Images and the drawer's hand-over run in the game.
        private static void ThemeSwitchKeepsOneMark(Action<bool, string> assert)
        {
            var segments = new ReticleSegment[ReticleGeometry.PoolSize];
            int count = ReticleGeometry.BuildCentreMark(segments, 0);
            ReticleChrome vanilla = ReticleChrome.Unthemed(Accent);
            ReticleChrome hairline = ReticleChrome.Themed(HairlineStyle.Ink, HairlineStyle.Accent, HairlineStyle.StrokePx / PxPerUnit1080);
            ReticleChrome[] sequence = { vanilla, hairline, vanilla, hairline };
            bool same = count == 4;
            for (int c = 0; c < sequence.Length; c++)
            {
                for (int i = 0; i < count; i++)
                {
                    ReticleSegment drawn = sequence[c].ApplyStroke(segments[i]);
                    same &= drawn.X == segments[i].X && drawn.Y == segments[i].Y && drawn.RotationDegrees == segments[i].RotationDegrees;
                }
            }

            VisorPictureView view = new VisorPictureView(500f, 300f, 1f, 1f, 16f / 9f);
            var strokes = new VisorFrameStrokes();
            var frame = new ReticleFrame(segments, ReticleShape.None, 0, ReticleShape.None, 0, 0f, 0f, 0f, 0f, 0f, 1f, 1f, count);
            VisorCrosshairModel.Reticle(strokes, in view, DesignUnit, DesignUnit, in frame);
            int first = strokes.Strips.Count;
            VisorCrosshairModel.Reticle(strokes, in view, DesignUnit, DesignUnit, in frame);
            assert(same && first == 4 && strokes.Strips.Count == 4,
                $"XM13: through Vanilla's and Hairline's chrome and Immersive's strips the same four ticks are drawn in the same places (same {same}, strips {first} then {strokes.Strips.Count}); attachment hand-over is not exercised.");
        }

        // ------------------------------------------------------------------------------ the gate states

        // The nine gate bits (UI visible, owner, controlled, local, dead, menu open, typing chat, terminal menu, special
        // menu), then the weapon and the icon: every state is one number.
        private const int GateBits = 9;
        private const int StateCount = 1 << (GateBits + 2);
        private const int OpenGate = 0b0_0000_1111;

        private static int OpenState => OpenGate;

        private static ReticleGateInput GateOf(int state)
        {
            bool Bit(int n) => (state & (1 << n)) != 0;
            return new ReticleGateInput(Bit(0), Bit(1), Bit(2), Bit(3), Bit(4), Bit(5), Bit(6), Bit(7), Bit(8));
        }

        private static bool WeaponOf(int state) => (state & (1 << GateBits)) != 0;

        private static bool IconOf(int state) => (state & (1 << (GateBits + 1))) != 0;

        private static string Describe(int state)
        {
            ReticleGateInput g = GateOf(state);
            return $"ui {g.UiVisible} owner {g.Owner} controlled {g.Controlled} local {g.Local} dead {g.Dead} menu {g.MenuOpen} "
                + $"chat {g.TypingChat} terminal {g.InTerminalMenu} special {g.InSpecialMenu} weapon {WeaponOf(state)} icon {IconOf(state)}";
        }

        private static ReticleGateInput Open() => GateOf(OpenGate);

        // The open gate with the named terms changed.
        private static ReticleGateInput With(bool uiVisible = true, bool owner = true, bool controlled = true, bool local = true,
            bool dead = false, bool menuOpen = false, bool typingChat = false, bool inTerminalMenu = false, bool inSpecialMenu = false) =>
            new ReticleGateInput(uiVisible, owner, controlled, local, dead, menuOpen, typingChat, inTerminalMenu, inSpecialMenu);
    }
}
