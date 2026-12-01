using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The Immersive crosshair set's strokes (<see cref="VisorCrosshairModel"/>) against <see cref="ReticleGeometry"/>, the
    /// crosshair table and the camera picture's view on Under, and the replay handing the cursor state to the visor's
    /// rows. Engine-free: the live unit scale, the UI camera's projection and the drawn graphics are not covered.
    /// </summary>
    internal static class VisorCrosshairRows
    {
        private const float Near = 0.02f;
        private const float DesignUnit = 2.844f; // design px per reticle unit on a 1440-high screen
        private static readonly ReticleSegment[] RestScratch = new ReticleSegment[ReticleGeometry.PoolSize];

        private static readonly ReticleShape[] Weapons =
        {
            ReticleShape.Pistol, ReticleShape.Rifle, ReticleShape.Marksman, ReticleShape.Shotgun, ReticleShape.Stream,
            ReticleShape.Projectile,
        };

        private static readonly ReticleShape[] Cues =
        {
            ReticleShape.None, ReticleShape.Pickup, ReticleShape.Interactable, ReticleShape.DisabledInteractable,
        };

        internal static void Run(Action<bool, string> assert)
        {
            WeaponAndCueBarsMatchTheGeometry(assert);
            HitMarkerFollowsItsScaleAndStrength(assert);
            ReticleLevels(assert);
            ShowRules(assert);
            HoldArcAndTrack(assert);
            HoldRadius(assert);
            TipRow(assert);
            MarksCentreOnThePicture(assert);
            ReplayHandsTheCursorStateToTheRows(assert);
            CueWithoutAWeapon(assert);
            CursorStateFollowsTheIconAndTheReticle(assert);
            TipAndHoldStayStillThroughThePulse(assert);
        }

        // XH1: every weapon shape at its fixed radius and two provider radii, alone and with each cue: each strip rebuilds
        // its segment's rectangle (centre, length with the squared ends, turn), a bar's minor side is the 2 px stroke, a
        // square keeps its side, and the rest reach (built again at the rest radius, here the drawn one) is the drawn bars'
        // exact right extent.
        private static void WeaponAndCueBarsMatchTheGeometry(Action<bool, string> assert)
        {
            VisorPictureView view = RestView(2560f, 1440f);
            float unit = DesignUnit / view.GainX;
            var strokes = new VisorFrameStrokes();
            var segments = new ReticleSegment[ReticleGeometry.PoolSize];
            int failures = 0;
            string first = null;
            for (int w = 0; w < Weapons.Length; w++)
            {
                float[] radii = { ReticleGeometry.FixedFamilyRadius(Weapons[w]), 4f, 40f };
                for (int r = 0; r < radii.Length; r++)
                {
                    for (int c = 0; c < Cues.Length; c++)
                    {
                        ReticleShape cue = Cues[c];
                        int weapon = ReticleGeometry.BuildWeapon(Weapons[w], radii[r], segments, 0, cue != ReticleShape.None);
                        int target = cue == ReticleShape.None ? 0 : ReticleGeometry.BuildTarget(cue, 1f, radii[r], segments, weapon);
                        var frame = new ReticleFrame(segments, Weapons[w], weapon, cue, target, 1f, 1f, radii[r], radii[r], 0f, 1f, 1f);
                        Draw(strokes, in view, unit, in frame, out float reach, out float weaponRadius);
                        string why = CheckBars(strokes, segments, weapon, target, view, unit, reach, weaponRadius, radii[r],
                            cue == ReticleShape.DisabledInteractable);
                        if (why == null)
                            continue;
                        failures++;
                        first = first ?? $"{Weapons[w]} r {radii[r]} cue {cue}: {why}";
                    }
                }
            }

            assert(failures == 0,
                $"XH1: every weapon shape's bars and cues must rebuild ReticleGeometry's rectangles at the live unit scale ({failures} failed; first: {first}).");
        }

        private static string CheckBars(VisorFrameStrokes strokes, ReticleSegment[] segments, int weapon, int target,
            VisorPictureView view, float unit, float reach, float weaponRadius, float radius, bool disabled)
        {
            if (strokes.Strips.Count != weapon + target)
                return $"{strokes.Strips.Count} strips for {weapon + target} segments";

            float right = 0f;
            for (int i = 0; i < weapon + target; i++)
            {
                ReticleSegment s = segments[i];
                Bar bar = ReadBar(strokes, i);
                if (Math.Abs(bar.X - (view.CentreX + s.X * unit)) > Near || Math.Abs(bar.Y - (view.CentreY - s.Y * unit)) > Near)
                    return $"segment {i} centre ({bar.X}, {bar.Y})";

                float extent;
                if (s.Width == s.Height)
                {
                    if (Math.Abs(bar.Minor - s.Width * unit) > Near || Math.Abs(bar.Length - s.Width * unit) > Near)
                        return $"square {i} side {bar.Minor} x {bar.Length}, expected {s.Width * unit}";
                    extent = s.X * unit + s.Width * unit / 2f;
                }
                else
                {
                    float major = Math.Max(s.Width, s.Height) * unit;
                    float turn = s.RotationDegrees + (s.Height > s.Width ? 90f : 0f);
                    if (bar.Minor != VisorCrosshairTable.BarStroke || Math.Abs(bar.Length - major) > Near || !SameLine(bar.Degrees, turn))
                        return $"bar {i} minor {bar.Minor} length {bar.Length} turn {bar.Degrees}, expected {major} at {turn}";
                    double radians = turn * Math.PI / 180.0;
                    extent = s.X * unit + (float)(Math.Abs(Math.Cos(radians)) * major / 2.0
                        + Math.Abs(Math.Sin(radians)) * VisorCrosshairTable.BarStroke / 2.0);
                }

                right = Math.Max(right, extent);
                float level = (i < weapon ? VisorCrosshairTable.WeaponLevel
                    : disabled ? VisorCrosshairTable.DisabledCueLevel : VisorCrosshairTable.CueLevel) * s.Opacity;
                if (Math.Abs(bar.Level - level) > 1e-4f)
                    return $"segment {i} level {bar.Level}, expected {level}";
            }

            if (Math.Abs(reach - right * view.GainX) > 0.05f)
                return $"reach {reach}, expected {right * view.GainX}";
            if (Math.Abs(weaponRadius - radius * DesignUnit) > Near)
                return $"weapon radius {weaponRadius}, expected {radius * DesignUnit}";
            return null;
        }

        // XH2: the hit marker draws with no weapon reticle: four bars at today's centres and length times the hit scale,
        // a 2.6 px stroke times the scale, the accent, at the hit strength; it adds nothing to the reach.
        private static void HitMarkerFollowsItsScaleAndStrength(Action<bool, string> assert)
        {
            VisorPictureView view = RestView(2560f, 1440f);
            float unit = DesignUnit / view.GainX;
            const float scale = 1.2f;
            var strokes = new VisorFrameStrokes();
            var frame = new ReticleFrame(new ReticleSegment[ReticleGeometry.PoolSize], ReticleShape.None, 0, ReticleShape.None, 0, 0f,
                0f, 0f, 0f, 0.6f, scale, 1f);
            Draw(strokes, in view, unit, in frame, out float reach, out float weaponRadius);
            bool bars = strokes.Strips.Count == ReticleGeometry.HitBars.Length;
            for (int i = 0; bars && i < ReticleGeometry.HitBars.Length; i++)
            {
                ReticleSegment s = ReticleGeometry.HitBars[i];
                Bar bar = ReadBar(strokes, i);
                bars = Math.Abs(bar.X - (view.CentreX + s.X * scale * unit)) < Near
                    && Math.Abs(bar.Y - (view.CentreY - s.Y * scale * unit)) < Near
                    && Math.Abs(bar.Length - ReticleGeometry.HitBarLength * scale * unit) < Near
                    && Math.Abs(bar.Minor - VisorCrosshairTable.HitStroke * scale) < 1e-4f
                    && SameLine(bar.Degrees, s.RotationDegrees)
                    && Math.Abs(bar.Level - 0.6f) < 1e-4f
                    && Same(bar.Colour, VisorCrosshairTable.HitColour);
            }

            assert(bars && reach == 0f && weaponRadius == 0f,
                $"XH2: the hit marker must draw its four scaled bars in the accent at the hit strength, with no weapon reticle and no reach (strips {strokes.Strips.Count}, reach {reach}).");
        }

        // XH3: a settled weapon draws at 0.85, a fire pulse's peak clamps to 1, a cue at 1.0, a disabled cue at 0.4, and the
        // turret fade multiplies every level.
        private static void ReticleLevels(Action<bool, string> assert)
        {
            float settled = FirstLevel(1f, 1f, false, 1f, 0);
            float pulse = FirstLevel(1.5f, 1f, false, 1f, 0);
            float cue = FirstLevel(1f, 1f, false, 1f, 1);
            float disabled = FirstLevel(1f, 1f, true, 1f, 1);
            float faded = FirstLevel(1f, 1f, false, 0.5f, 0);
            float fadedCue = FirstLevel(1f, 1f, false, 0.5f, 1);
            assert(Math.Abs(settled - 0.85f) < 1e-4f && pulse == 1f && Math.Abs(cue - 1f) < 1e-4f && Math.Abs(disabled - 0.4f) < 1e-4f
                && Math.Abs(faded - 0.425f) < 1e-4f && Math.Abs(fadedCue - 0.5f) < 1e-4f,
                $"XH3: weapon 0.85, pulse peak 1, cue 1.0, disabled cue 0.4, turret fade multiplies (got {settled}, {pulse}, {cue}, {disabled}, {faded}, {fadedCue}).");
        }

        // The level of a rifle's first bar (cueStrip 0) or of its cue's (1).
        private static float FirstLevel(float weaponShare, float targetShare, bool disabled, float fade, int cueStrip)
        {
            VisorPictureView view = RestView(2560f, 1440f);
            var segments = new ReticleSegment[ReticleGeometry.PoolSize];
            int weapon = ReticleGeometry.BuildWeapon(ReticleShape.Rifle, 12f, segments, 0, true);
            int target = ReticleGeometry.BuildTarget(disabled ? ReticleShape.DisabledInteractable : ReticleShape.Interactable, 1f, 12f,
                segments, weapon);
            var strokes = new VisorFrameStrokes();
            var frame = new ReticleFrame(segments, ReticleShape.Rifle, weapon,
                disabled ? ReticleShape.DisabledInteractable : ReticleShape.Interactable, target, weaponShare, targetShare, 12f, 12f, 0f,
                1f, fade);
            VisorCrosshairModel.Reticle(strokes, in view, 1f, 1f, in frame);
            return ReadBar(strokes, cueStrip == 0 ? 0 : weapon).Level;
        }

        // XH4: no reticle strip with neither a weapon nor a cue; the ring only while the cursor shows (0.85 active, 0.4
        // disabled); at hold 0 the ring alone; a hold with the cursor hidden still draws its track and arc.
        private static void ShowRules(Action<bool, string> assert)
        {
            VisorPictureView view = RestView(2560f, 1440f);
            var strokes = new VisorFrameStrokes();
            var nothing = new ReticleFrame(new ReticleSegment[ReticleGeometry.PoolSize], ReticleShape.None, 0, ReticleShape.None, 0,
                0f, 0f, 0f, 0f, 0f, 1f, 1f);
            Draw(strokes, in view, 1f, in nothing, out float reach, out _);
            bool noCrosshair = strokes.Strips.Count == 0 && reach == 0f;

            VisorCrosshairModel.Cursor(strokes, in view, PromptCursorState.Active, 0f, 0f, 0f, out _, out _);
            bool active = strokes.Strips.Count == 1 && Ring(strokes, 0, VisorCrosshairTable.RingStroke, VisorCrosshairTable.RingLevel, false);
            VisorCrosshairModel.Cursor(strokes, in view, PromptCursorState.Disabled, 0f, 0f, 0f, out _, out _);
            bool disabled = strokes.Strips.Count == 1 && Ring(strokes, 0, VisorCrosshairTable.RingStroke, VisorCrosshairTable.DisabledRingLevel, false);
            VisorCrosshairModel.Cursor(strokes, in view, PromptCursorState.Hidden, 0f, 0f, 0f, out _, out _);
            bool hidden = strokes.Strips.Count == 0;
            VisorCrosshairModel.Cursor(strokes, in view, PromptCursorState.Hidden, 0.3f, 0f, 0f, out _, out _);
            bool hold = strokes.Strips.Count == 2 && Ring(strokes, 0, VisorCrosshairTable.TrackStroke, VisorCrosshairTable.TrackLevel, true);
            assert(noCrosshair && active && disabled && hidden && hold,
                $"XH4: no crosshair without a weapon ({noCrosshair}), ring active 0.85 ({active}) and disabled 0.4 ({disabled}), none hidden ({hidden}), a hold with the cursor hidden keeps track and arc ({hold}).");
        }

        // XH10: a cue with no weapon (one fading out after the weapon went) draws each segment at the cue's level (0.4
        // disabled), counts in the reach, and leaves the weapon radius 0.
        private static void CueWithoutAWeapon(Action<bool, string> assert)
        {
            VisorPictureView view = RestView(2560f, 1440f);
            float unit = DesignUnit / view.GainX;
            var strokes = new VisorFrameStrokes();
            var segments = new ReticleSegment[ReticleGeometry.PoolSize];
            ReticleShape[] cues = { ReticleShape.Pickup, ReticleShape.Interactable, ReticleShape.DisabledInteractable };
            string failed = null;
            for (int c = 0; c < cues.Length && failed == null; c++)
            {
                bool disabled = cues[c] == ReticleShape.DisabledInteractable;
                int target = ReticleGeometry.BuildTarget(cues[c], 1f, ReticleGeometry.UnboundedInnerRadius, segments, 0);
                var frame = new ReticleFrame(segments, ReticleShape.None, 0, cues[c], target, 0f, 1f, 12f, 12f, 0f, 1f, 1f);
                Draw(strokes, in view, unit, in frame, out float reach, out float weaponRadius);
                string why = reach > 0f ? CheckBars(strokes, segments, 0, target, view, unit, reach, weaponRadius, 0f, disabled) : "no reach";
                if (why != null)
                    failed = $"{cues[c]}: {why}";
            }

            assert(failed == null,
                $"XH10: a cue with no weapon must draw its segments at the cue's level, count in the reach and leave the weapon radius 0 ({failed}).");
        }

        // XH11: the cursor state the visor draws from: hidden while vanilla's icon is off or the reticle stands in for it
        // (Vanilla Cursor Icon Hide turns the icon off, Fade keeps it on but suppressed), disabled only on a hovered,
        // non-interactable trigger showing the disabled-hover sprite, else active; the visor's ring follows it.
        private static void CursorStateFollowsTheIconAndTheReticle(Action<bool, string> assert)
        {
            bool hide = PromptPresentationPolicy.CursorState(false, true, true, true, false) == PromptCursorState.Hidden;
            bool fade = PromptPresentationPolicy.CursorState(true, true, true, true, false) == PromptCursorState.Hidden;
            bool off = PromptPresentationPolicy.CursorState(false, false, true, true, false) == PromptCursorState.Hidden;
            bool show = PromptPresentationPolicy.CursorState(true, false, true, true, false) == PromptCursorState.Active;
            bool disabled = PromptPresentationPolicy.CursorState(true, false, true, false, true) == PromptCursorState.Disabled;
            bool stale = PromptPresentationPolicy.CursorState(true, false, true, false, false) == PromptCursorState.Active
                && PromptPresentationPolicy.CursorState(true, false, false, false, true) == PromptCursorState.Active;

            VisorPictureView view = RestView(2560f, 1440f);
            var strokes = new VisorFrameStrokes();
            VisorCrosshairModel.Cursor(strokes, in view, PromptPresentationPolicy.CursorState(true, true, true, true, false), 0f, 0f, 0f,
                out _, out _);
            bool noRing = strokes.Strips.Count == 0;
            VisorCrosshairModel.Cursor(strokes, in view, PromptPresentationPolicy.CursorState(true, false, true, false, true), 0f, 0f, 0f,
                out _, out _);
            bool dimRing = strokes.Strips.Count == 1
                && Ring(strokes, 0, VisorCrosshairTable.RingStroke, VisorCrosshairTable.DisabledRingLevel, false);
            assert(hide && fade && off && show && disabled && stale && noRing && dimRing,
                $"XH11: cursor hidden under Hide ({hide}), Fade ({fade}) and an icon off ({off}), active under Show ({show}), disabled only on the disabled-hover sprite ({disabled}, stale {stale}); the visor draws no ring when suppressed ({noRing}) and the dim ring when disabled ({dimRing}).");
        }

        // XH12: the tip row and the hold stand by the reticle at rest. For a fixed-radius weapon and two weapons at a
        // provider's radius, alone and with a cue, the fullest pulse (fire 1, hit 1, and an open stream on the stream)
        // spreads the drawn bars but leaves the tip x and the drawn hold where they stand at pulse 0. The radii keep the
        // hold inside its clamp, so a pulsed radius would move it.
        private static void TipAndHoldStayStillThroughThePulse(Action<bool, string> assert)
        {
            VisorPictureView view = RestView(2560f, 1440f);
            float unit = DesignUnit / view.GainX;
            var strokes = new VisorFrameStrokes();
            var segments = new ReticleSegment[ReticleGeometry.PoolSize];
            ReticleShape[] weapons = { ReticleShape.Marksman, ReticleShape.Rifle, ReticleShape.Stream };
            float[] rests = { ReticleGeometry.FixedFamilyRadius(ReticleShape.Marksman), 6f, 6f };
            ReticleShape[] cues = { ReticleShape.None, ReticleShape.Interactable };
            string failed = null;
            for (int w = 0; w < weapons.Length && failed == null; w++)
            {
                for (int c = 0; c < cues.Length && failed == null; c++)
                {
                    float pulsed = ReticleGeometry.PulsedRadius(rests[w], 1f, 1f, weapons[w] == ReticleShape.Stream);
                    Pulse(strokes, in view, unit, segments, weapons[w], cues[c], rests[w], ReticleGeometry.PulsedRadius(rests[w], 0f, 0f, false),
                        0f, out float calmSpread, out float calmTip, out float calmHold);
                    Pulse(strokes, in view, unit, segments, weapons[w], cues[c], rests[w], pulsed, 1f, out float spread, out float tip,
                        out float hold);
                    if (!(spread > calmSpread + 1f) || tip != calmTip || hold != calmHold)
                        failed = $"{weapons[w]} rest {rests[w]} cue {cues[c]}: bars {calmSpread} -> {spread}, tip x {calmTip} -> {tip}, hold {calmHold} -> {hold}";
                }
            }

            assert(failed == null,
                $"XH12: the fullest pulse must spread the drawn bars and leave the tip x and the hold at their rest places ({failed}).");
        }

        // <weaponShape> drawn at <radius> with <cue> and the hit marker at <hit>, at rest <rest>, then the active cursor at
        // hold 0.5 by the reticle's rest reach: how far the weapon's strip centres spread from the centre, the tip x and the
        // hold track's right edge, frame px.
        private static void Pulse(VisorFrameStrokes strokes, in VisorPictureView view, float unit, ReticleSegment[] segments,
            ReticleShape weaponShape, ReticleShape cue, float rest, float radius, float hit, out float spread, out float tipX, out float hold)
        {
            int weapon = ReticleGeometry.BuildWeapon(weaponShape, radius, segments, 0, cue != ReticleShape.None);
            int target = cue == ReticleShape.None ? 0 : ReticleGeometry.BuildTarget(cue, 1f, radius, segments, weapon);
            var frame = new ReticleFrame(segments, weaponShape, weapon, cue, target, 1f, 1f, radius, rest, hit, 0.9f, 1f);
            Draw(strokes, in view, unit, in frame, out float reach, out float weaponRadius);
            spread = 0f;
            for (int i = 0; i < weapon; i++)
            {
                Bar bar = ReadBar(strokes, i);
                spread = Math.Max(spread, (float)Math.Sqrt((bar.X - view.CentreX) * (bar.X - view.CentreX)
                    + (bar.Y - view.CentreY) * (bar.Y - view.CentreY)));
            }

            VisorCrosshairModel.Cursor(strokes, in view, PromptCursorState.Active, 0.5f, weaponRadius, reach, out tipX, out _);
            hold = float.MinValue;
            VisorFrameStrokes.Strip track = strokes.Strips[1];
            for (int p = track.First; p < track.First + track.Count; p++)
                hold = Math.Max(hold, strokes.Points[p].x);
        }

        // The reticle's strips for <frame> and its rest reach and weapon radius, as the reticle's attachment works them out.
        private static void Draw(VisorFrameStrokes strokes, in VisorPictureView view, float unit, in ReticleFrame frame, out float reach,
            out float weaponRadius)
        {
            VisorCrosshairModel.Reticle(strokes, in view, unit, unit, in frame);
            VisorCrosshairModel.Rest(in view, unit, unit, in frame, RestScratch, out reach, out weaponRadius);
        }

        // XH5: fill 0 draws no track or arc; at 0.5 the unlit track (1.6, 0.28, no halo) then the lit arc (2.0, 1.0, halo)
        // whose ink runs from the top through the right side to the bottom; at 1 the arc is a closed circle.
        private static void HoldArcAndTrack(Action<bool, string> assert)
        {
            VisorPictureView view = RestView(2560f, 1440f);
            var strokes = new VisorFrameStrokes();
            VisorCrosshairModel.Cursor(strokes, in view, PromptCursorState.Active, 0f, 0f, 0f, out _, out _);
            bool empty = strokes.Strips.Count == 1;

            VisorCrosshairModel.Cursor(strokes, in view, PromptCursorState.Active, 0.5f, 0f, 0f, out _, out _);
            float rx = VisorCrosshairTable.HoldRadius / view.GainX;
            float ry = VisorCrosshairTable.HoldRadius / view.GainY;
            bool half = strokes.Strips.Count == 3
                && Ring(strokes, 1, VisorCrosshairTable.TrackStroke, VisorCrosshairTable.TrackLevel, true);
            if (half)
            {
                VisorFrameStrokes.Strip arc = strokes.Strips[2];
                Vector3 start = strokes.Points[arc.First];
                Vector3 end = strokes.Points[arc.First + arc.Count - 1];
                Vector3 middle = strokes.Points[arc.First + arc.Count / 2];
                float edge = float.MinValue;
                for (int p = arc.First; p < arc.First + arc.Count; p++)
                    edge = Math.Max(edge, strokes.Points[p].x);
                half = !arc.Closed && !arc.NoHalo && arc.Width == VisorCrosshairTable.ArcStroke
                    && start.z == VisorCrosshairTable.ArcLevel
                    && Math.Abs(start.x - arc.Width / 2f - view.CentreX) < 0.05f && Math.Abs(start.y - (view.CentreY - ry)) < 0.1f
                    && Math.Abs(end.x - arc.Width / 2f - view.CentreX) < 0.05f && Math.Abs(end.y - (view.CentreY + ry)) < 0.1f
                    && middle.x > view.CentreX && Math.Abs(edge - (view.CentreX + rx)) < 0.05f;
            }

            VisorCrosshairModel.Cursor(strokes, in view, PromptCursorState.Active, 1f, 0f, 0f, out _, out _);
            bool full = strokes.Strips.Count == 3 && Ring(strokes, 2, VisorCrosshairTable.ArcStroke, VisorCrosshairTable.ArcLevel, false);
            assert(empty && half && full,
                $"XH5: no track or arc at fill 0 ({empty}); at 0.5 track then a clockwise arc from the top to the bottom through the right ({half}); at 1 a closed arc ({full}).");
        }

        // XH6: the hold radius is 23 px without a weapon, else the weapon radius less 5 held to 12..23, and the track is
        // drawn at it.
        private static void HoldRadius(Action<bool, string> assert)
        {
            VisorPictureView view = RestView(2560f, 1440f);
            var strokes = new VisorFrameStrokes();
            VisorCrosshairModel.Cursor(strokes, in view, PromptCursorState.Hidden, 0.25f, 19.908f, 0f, out _, out _);
            float edge = float.MinValue;
            VisorFrameStrokes.Strip track = strokes.Strips[0];
            for (int p = track.First; p < track.First + track.Count; p++)
                edge = Math.Max(edge, strokes.Points[p].x);
            bool drawn = Math.Abs((edge - view.CentreX) * view.GainX - 14.908f) < Near;
            assert(VisorCrosshairModel.HoldRadius(0f) == 23f && VisorCrosshairModel.HoldRadius(10f) == 12f
                && Math.Abs(VisorCrosshairModel.HoldRadius(20f) - 15f) < 1e-4f && VisorCrosshairModel.HoldRadius(30f) == 23f && drawn,
                $"XH6: hold radius 23 without a weapon, clamped 12..23 from the weapon radius less 5, and drawn at it ({drawn}).");
        }

        // XH7: the tip row starts 14 px past the outermost mark (the ring, the hold, or the reticle's reach), its label's caps
        // and the key's ink box centred on the aim line, the key 9 px past the label; a disabled cursor dims both.
        private static void TipRow(Action<bool, string> assert)
        {
            VisorPictureView view = RestView(2560f, 1440f);
            var strokes = new VisorFrameStrokes();
            VisorCrosshairModel.Cursor(strokes, in view, PromptCursorState.Active, 0f, 0f, 0f, out float ring, out float aimY);
            VisorCrosshairModel.Cursor(strokes, in view, PromptCursorState.Active, 0.5f, 0f, 0f, out float hold, out _);
            VisorCrosshairModel.Cursor(strokes, in view, PromptCursorState.Active, 0.5f, 0f, 60f, out float weapon, out _);
            bool x = Math.Abs((ring - view.CentreX) * view.GainX - 32f) < Near && Math.Abs((hold - view.CentreX) * view.GainX - 38f) < Near
                && Math.Abs((weapon - view.CentreX) * view.GainX - 74f) < Near && aimY == view.CentreY;

            float cap = VisorCrosshairModel.TipKeyLine(aimY, false);
            float pill = VisorCrosshairModel.TipKeyLine(aimY, true);
            float down = VisorFrameHotbarBars.DesignDown;
            bool lines = Math.Abs(VisorCrosshairModel.TipBaseline(aimY) - VisorCrosshairTable.TipLabel.Cap / 2f - aimY) < 1e-3f
                && Math.Abs((cap - VisorTipsTable.CapAbove * down + cap + VisorTipsTable.CapBelow * down) / 2f - aimY) < 1e-3f
                && Math.Abs((pill - VisorTipsTable.PillAbove * down + pill + VisorTipsTable.PillBelow * down) / 2f - aimY) < 1e-3f
                && Math.Abs(VisorCrosshairModel.TipKeyLeft(in view, ring, 40f) - (ring + 40f + VisorCrosshairTable.KeyGap / view.GainX)) < 1e-3f
                && VisorCrosshairModel.TipKeyLeft(in view, ring, 0f) == ring;
            bool levels = VisorCrosshairModel.TipLabelLevel(PromptCursorState.Active) == VisorTipsTable.Label.Level
                && Math.Abs(VisorCrosshairModel.TipLabelLevel(PromptCursorState.Disabled) - VisorTipsTable.Label.Level * 0.55f) < 1e-5f
                && VisorCrosshairModel.TipKeyLevel(PromptCursorState.Active) == VisorTipsTable.PictureLevel
                && Math.Abs(VisorCrosshairModel.TipKeyLevel(PromptCursorState.Disabled) - VisorTipsTable.PictureLevel * 0.9f) < 1e-5f;
            assert(x && lines && levels,
                $"XH7: tip x reach + 14 for the ring, ring and hold, and a weapon reach ({x}); caps and key centred on the aim line, key 9 px on ({lines}); disabled dims ({levels}).");
        }

        // XH8: the picture's rest corners (VisorGlassPoseModel's helmet-space reading) put every mark on the picture's
        // centre, 1.7 frame px off (1280, 720); on 2560 x 1080 and 1920 x 1080 screens the ring stays 17 px of a
        // 1440-high screen, 17 x height / 1440 screen px across and down.
        private static void MarksCentreOnThePicture(Action<bool, string> assert)
        {
            VisorPictureView rest = RestView(2560f, 1440f);
            var strokes = new VisorFrameStrokes();
            VisorCrosshairModel.Cursor(strokes, in rest, PromptCursorState.Active, 0f, 0f, 0f, out _, out _);
            Mean(strokes, 0, out float meanX, out float meanY);
            bool centre = Math.Abs(rest.CentreX - (1280f - 2560f * 0.6f / 900f)) < 1e-3f
                && Math.Abs(rest.CentreY - (720f + 1440f * 0.6f / 506.25f)) < 1e-3f
                && Math.Abs(meanX - rest.CentreX) < 1e-3f && Math.Abs(meanY - rest.CentreY) < 1e-3f;

            bool screens = true;
            float[] widths = { 2560f, 1920f };
            for (int i = 0; i < widths.Length; i++)
            {
                VisorPictureView view = RestView(widths[i], 1080f, out float frameWidth, out float frameHeight);
                VisorCrosshairModel.Cursor(strokes, in view, PromptCursorState.Active, 0f, 0f, 0f, out _, out _);
                float right = float.MinValue, bottom = float.MinValue;
                VisorFrameStrokes.Strip ring = strokes.Strips[0];
                for (int p = ring.First; p < ring.First + ring.Count; p++)
                {
                    right = Math.Max(right, strokes.Points[p].x);
                    bottom = Math.Max(bottom, strokes.Points[p].y);
                }

                float expected = VisorCrosshairTable.RingRadius * 1080f / 1440f;
                screens &= Math.Abs((right - view.CentreX) * widths[i] / frameWidth - expected) < Near
                    && Math.Abs((bottom - view.CentreY) * 1080f / frameHeight - expected) < Near;
            }

            assert(centre && screens,
                $"XH8: marks centre on the picture's centre, not (1280, 720) ({centre}); the ring stays 17 x height / 1440 screen px on 2560 x 1080 and 1920 x 1080 ({screens}).");
        }

        // XH9: the replay hands the cursor's state, Disabled included, to the visor's rows before the cursor call.
        private static void ReplayHandsTheCursorStateToTheRows(Action<bool, string> assert)
        {
            var lines = new string[PromptPrefabReplay.MaxLines];
            var tipRows = new ControlTipRow[PromptPrefabReplay.MaxLines];
            var view = new CursorRecordingView();
            var rows = new PromptPrefabReplay.RowMemory();
            PromptPrefabReplay.Replay(view, rows, lines, tipRows, 0, 8, 1f, 1f, 1f, 0f, PromptCursorState.Disabled,
                Vector2.zero, new HoldRingSample(0.5f, 1f), "Locked");
            bool disabled = view.State == PromptCursorState.Disabled && view.Visible && view.RowsBeforeCursor;
            PromptPrefabReplay.Replay(view, rows, lines, tipRows, 0, 8, 1f, 1f, 1f, 0f, PromptCursorState.Hidden,
                Vector2.zero, new HoldRingSample(0.5f, 1f), null);
            bool hidden = view.State == PromptCursorState.Hidden && !view.Visible && view.RowsBeforeCursor;
            assert(disabled && hidden,
                $"XH9: the replay must hand the Disabled ({disabled}) and Hidden ({hidden}) cursor states to the visor's rows before the cursor call.");
        }

        // The camera picture at rest on Under, from VisorGlassPoseModel's helmet-space reading (any glass depth gives the
        // same frame px), filling a width x height screen.
        private static VisorPictureView RestView(float width, float height) => RestView(width, height, out _, out _);

        private static VisorPictureView RestView(float width, float height, out float frameWidth, out float frameHeight)
        {
            const float depth = 0.3f;
            VisorGlassPoseModel.PlaneScale(depth, out float scaleX, out float scaleY);
            double half = Math.Tan(VisorHelmetSpaceModel.RestFieldOfView * Math.PI / 360.0) * depth;
            float halfX = (float)(VisorGlassEdgeModel.StockAspect * half / scaleX);
            float halfY = (float)(half / scaleY);
            VisorGlassPoseModel.FramePoint(0f, 0f, out float originX, out float originY);
            Vector2[] frame =
            {
                new Vector2(-halfX - originX, originY + halfY), new Vector2(-halfX - originX, originY - halfY),
                new Vector2(halfX - originX, originY - halfY), new Vector2(halfX - originX, originY + halfY),
            };
            Vector2[] screen = { new Vector2(0f, 0f), new Vector2(0f, height), new Vector2(width, height), new Vector2(width, 0f) };
            VisorPictureView.Of(frame, screen, out VisorPictureView view);
            frameWidth = 2f * halfX;
            frameHeight = 2f * halfY;
            return view;
        }

        private struct Bar
        {
            internal float X, Y, Length, Minor, Degrees, Level;
            internal Color32 Colour;
        }

        // A two-point strip as the rectangle its ink covers: centre, length with the squared ends, width, turn (y up).
        private static Bar ReadBar(VisorFrameStrokes strokes, int index)
        {
            VisorFrameStrokes.Strip strip = strokes.Strips[index];
            Vector3 a = strokes.Points[strip.First];
            Vector3 b = strokes.Points[strip.First + strip.Count - 1];
            float dx = b.x - a.x;
            float dy = b.y - a.y;
            return new Bar
            {
                X = (a.x + b.x) / 2f, Y = (a.y + b.y) / 2f, Length = (float)Math.Sqrt(dx * dx + dy * dy) + strip.Width,
                Minor = strip.Width, Degrees = (float)(Math.Atan2(-dy, dx) * 180.0 / Math.PI), Level = a.z, Colour = strip.Colour,
            };
        }

        private static bool Ring(VisorFrameStrokes strokes, int index, float width, float level, bool noHalo)
        {
            VisorFrameStrokes.Strip strip = strokes.Strips[index];
            return strip.Closed && strip.Count == VisorCrosshairTable.CirclePoints && strip.Width == width
                && Math.Abs(strokes.Points[strip.First].z - level) < 1e-5f && strip.NoHalo == noHalo;
        }

        private static void Mean(VisorFrameStrokes strokes, int index, out float x, out float y)
        {
            VisorFrameStrokes.Strip strip = strokes.Strips[index];
            x = y = 0f;
            for (int p = strip.First; p < strip.First + strip.Count; p++)
            {
                x += strokes.Points[p].x / strip.Count;
                y += strokes.Points[p].y / strip.Count;
            }
        }

        // Two turns of one line, which has no direction.
        private static bool SameLine(float a, float b)
        {
            double d = ((a - b) % 180.0 + 180.0) % 180.0;
            return d < 0.01 || d > 179.99;
        }

        private static bool Same(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b;

        private sealed class CursorRecordingView : IHudControlTipsView, IVisorTipRows
        {
            internal PromptCursorState State;
            internal bool Visible;
            internal bool RowsBeforeCursor;
            private bool _rows;

            public void SetLine(int index, string text, float alpha, bool active)
            {
            }

            public void SetRows(ControlTipRow[] rows, int count, float entrance, float idle, float quiet, PromptCursorState cursor)
            {
                State = cursor;
                _rows = true;
            }

            public void SetCursor(bool visible, Vector2 point, float hold, string text)
            {
                Visible = visible;
                RowsBeforeCursor = _rows;
                _rows = false;
            }

            public int LineRows(int index) => 0;
        }
    }
}
