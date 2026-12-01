using System;
using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// Where the visor's reticle leaves room for the cursor marks beside it, px of a 1440-high screen, at rest: none of the
    /// fire feedback moves it (<see cref="VisorCrosshairModel.Rest"/>). Shared by the control tips renderer's two
    /// attachments; the reticle's attachment writes it when its rest inputs change and zeroes it when it clears.
    /// </summary>
    internal sealed class VisorCrosshairReach
    {
        /// <summary>The weapon's rest inner radius; 0 while no weapon reticle is drawn.</summary>
        internal float WeaponRadius;

        /// <summary>How far the bars reach right of the centre at rest, stroke included; 0 while none is drawn.</summary>
        internal float Reach;

        internal void Clear()
        {
            WeaponRadius = 0f;
            Reach = 0f;
        }
    }

    /// <summary>
    /// The crosshair set's strokes on Under, engine-free, by <see cref="VisorCrosshairTable"/>: every mark centred on the
    /// picture's centre (<see cref="VisorPictureView"/>), screen px carried to frame px over the gains, reticle units over
    /// the live frame px per unit across and down. Frame y is down, so a reticle segment's y and turn flip sign. A bar is a
    /// strip through its centre line whose two points sit half its length less half the stroke from its centre, so the
    /// ink's squared ends make the bar's length; a square pip is a strip of its side's width whose two points sit a
    /// hundredth of a px apart. Circles start at the top and run clockwise on the screen. Each call clears the strokes it
    /// is given and allocates nothing.
    /// </summary>
    internal static class VisorCrosshairModel
    {
        private const float PipSpan = 0.01f;
        private const int CirclePoints = VisorCrosshairTable.CirclePoints;
        private const double FullTurn = 2.0 * Math.PI;

        private static readonly float[] CircleSin = new float[CirclePoints];
        private static readonly float[] CircleCos = new float[CirclePoints];

        static VisorCrosshairModel()
        {
            for (int p = 0; p < CirclePoints; p++)
            {
                double angle = FullTurn * p / CirclePoints;
                CircleSin[p] = (float)Math.Sin(angle);
                CircleCos[p] = (float)Math.Cos(angle);
            }
        }

        /// <summary>
        /// The reticle's strips for <paramref name="frame"/>, with <paramref name="unitX"/> and <paramref name="unitY"/> frame
        /// px per reticle unit across and down: the weapon's bars (<see cref="ReticleFrame.WeaponCount"/>) and then the
        /// cue's (<see cref="ReticleFrame.TargetCount"/>), a cue also with no weapon, then the always-on centre mark's
        /// (<see cref="ReticleFrame.MarkCount"/>) at the weapon's settled level, and while
        /// <see cref="ReticleFrame.HitStrength"/> is above 0 the hit marker in <see cref="VisorCrosshairTable.HitColour"/>.
        /// </summary>
        internal static void Reticle(VisorFrameStrokes strokes, in VisorPictureView view, float unitX, float unitY,
            in ReticleFrame frame)
        {
            strokes.Clear();
            float fade = Clamp01(frame.Fade);
            ReticleSegment[] segments = frame.Segments;
            int weaponCount = Math.Max(frame.WeaponCount, 0);
            int cueEnd = weaponCount + Math.Max(frame.TargetCount, 0);
            int count = segments == null ? 0 : Math.Min(cueEnd + Math.Max(frame.MarkCount, 0), segments.Length);
            float weaponLevel = Math.Min(1f, VisorCrosshairTable.WeaponLevel * frame.WeaponShare);
            float cueLevel = Math.Min(1f,
                (frame.TargetDisabled ? VisorCrosshairTable.DisabledCueLevel : VisorCrosshairTable.CueLevel) * frame.TargetShare);
            for (int i = 0; i < count; i++)
            {
                ReticleSegment s = segments[i];
                float level = Clamp01(i < weaponCount ? weaponLevel : i < cueEnd ? cueLevel : VisorCrosshairTable.WeaponLevel)
                    * fade * Clamp01(s.Opacity);
                Bar(strokes, in view, unitX, unitY, s.X, s.Y, s.Width, s.Height, s.RotationDegrees, VisorCrosshairTable.BarStroke,
                    level, ImmersiveStyle.Frame);
            }

            if (frame.HitStrength > 0f)
            {
                float scale = frame.HitScale;
                float level = Clamp01(frame.HitStrength) * fade;
                for (int i = 0; i < ReticleGeometry.HitBars.Length; i++)
                {
                    ReticleSegment bar = ReticleGeometry.HitBars[i];
                    Bar(strokes, in view, unitX, unitY, bar.X * scale, bar.Y * scale, bar.Width * scale, bar.Height * scale,
                        bar.RotationDegrees, VisorCrosshairTable.HitStroke * scale, level, VisorCrosshairTable.HitColour);
                }
            }
        }

        /// <summary>
        /// Where the cursor marks stand by the reticle of <paramref name="frame"/>, px of a 1440-high screen:
        /// <paramref name="reach"/> is how far the weapon's, the cue's and the centre mark's bars reach right of the centre,
        /// stroke included, built again into <paramref name="scratch"/> (<see cref="ReticleGeometry.PoolSize"/> long) at the
        /// weapon's rest radius (<see cref="ReticleFrame.RestRadius"/>) and the cue's rest size, 0 with none of them;
        /// <paramref name="weaponRadius"/> is the rest radius, 0 with no weapon. The fire feedback and the cue's acquire
        /// growth move neither.
        /// </summary>
        internal static void Rest(in VisorPictureView view, float unitX, float unitY, in ReticleFrame frame, ReticleSegment[] scratch,
            out float reach, out float weaponRadius)
        {
            bool weapon = frame.WeaponCount > 0;
            bool cue = frame.TargetCount > 0;
            int weaponCount = weapon ? ReticleGeometry.BuildWeapon(frame.WeaponShape, frame.RestRadius, scratch, 0, cue) : 0;
            int cueEnd = weaponCount + (cue
                ? ReticleGeometry.BuildTarget(frame.TargetShape, 1f, weaponCount > 0 ? frame.RestRadius : ReticleGeometry.UnboundedInnerRadius,
                    scratch, weaponCount)
                : 0);
            int count = cueEnd + (frame.MarkCount > 0 ? ReticleGeometry.BuildCentreMark(scratch, cueEnd) : 0);
            float right = view.CentreX;
            for (int i = 0; i < count; i++)
            {
                ReticleSegment s = scratch[i];
                right = Math.Max(right, Bar(null, in view, unitX, unitY, s.X, s.Y, s.Width, s.Height, s.RotationDegrees,
                    VisorCrosshairTable.BarStroke, 0f, default));
            }

            reach = (right - view.CentreX) * view.GainX;
            weaponRadius = weapon ? frame.RestRadius * unitX * view.GainX : 0f;
        }

        /// <summary>
        /// The hold's radius, px of a 1440-high screen: <see cref="VisorCrosshairTable.HoldRadius"/>, or with a weapon reticle
        /// drawn (<paramref name="weaponRadius"/> above 0) that radius less <see cref="VisorCrosshairTable.HoldInset"/>, held
        /// to <see cref="VisorCrosshairTable.HoldRadiusMin"/> .. <see cref="VisorCrosshairTable.HoldRadius"/>.
        /// </summary>
        internal static float HoldRadius(float weaponRadius) => weaponRadius > 0f
            ? Math.Max(VisorCrosshairTable.HoldRadiusMin, Math.Min(VisorCrosshairTable.HoldRadius, weaponRadius - VisorCrosshairTable.HoldInset))
            : VisorCrosshairTable.HoldRadius;

        /// <summary>
        /// The cursor's strips: the ring while <paramref name="cursor"/> is not Hidden (dimmer when Disabled), and while
        /// <paramref name="hold"/> is above 0 the unlit track (no halo) and then the lit arc to that share of the turn, at
        /// <see cref="HoldRadius"/> of <paramref name="weaponRadius"/>, whatever the cursor. <paramref name="tipX"/> is where
        /// the tip row starts, <see cref="VisorCrosshairTable.TipGap"/> past the outermost mark right of the centre (the
        /// reticle's <paramref name="reticleReach"/>, the ring's, the hold's), and <paramref name="aimY"/> the aim line it
        /// is centred on, frame px.
        /// </summary>
        internal static void Cursor(VisorFrameStrokes strokes, in VisorPictureView view, PromptCursorState cursor, float hold,
            float weaponRadius, float reticleReach, out float tipX, out float aimY)
        {
            strokes.Clear();
            float reach = reticleReach > 0f ? reticleReach : 0f;
            if (cursor != PromptCursorState.Hidden)
            {
                float level = cursor == PromptCursorState.Disabled ? VisorCrosshairTable.DisabledRingLevel : VisorCrosshairTable.RingLevel;
                Circle(strokes, in view, VisorCrosshairTable.RingRadius, VisorCrosshairTable.RingStroke, level, true);
                reach = Math.Max(reach, VisorCrosshairTable.RingRadius + VisorCrosshairTable.ReachPad);
            }

            if (hold > 0f)
            {
                float radius = HoldRadius(weaponRadius);
                Circle(strokes, in view, radius, VisorCrosshairTable.TrackStroke, VisorCrosshairTable.TrackLevel, false);
                Arc(strokes, in view, radius, hold);
                reach = Math.Max(reach, radius + VisorCrosshairTable.ReachPad);
            }

            tipX = view.CentreX + (reach + VisorCrosshairTable.TipGap) / view.GainX;
            aimY = view.CentreY;
        }

        /// <summary>The tip row label's baseline: its caps centred on <paramref name="aimY"/>.</summary>
        internal static float TipBaseline(float aimY) => aimY + VisorCrosshairTable.TipLabel.Cap / 2f;

        /// <summary>The key cap's left edge: <see cref="VisorCrosshairTable.KeyGap"/> past a label <paramref name="labelWidth"/> wide, or the row's start with none.</summary>
        internal static float TipKeyLeft(in VisorPictureView view, float tipX, float labelWidth) =>
            labelWidth > 0f ? tipX + labelWidth + VisorCrosshairTable.KeyGap / view.GainX : tipX;

        /// <summary>The line the key cap stands on (<see cref="VisorStraightLine"/>), so its ink box is centred on <paramref name="aimY"/>.</summary>
        internal static float TipKeyLine(float aimY, bool pill)
        {
            float above = pill ? VisorTipsTable.PillAbove : VisorTipsTable.CapAbove;
            float below = pill ? VisorTipsTable.PillBelow : VisorTipsTable.CapBelow;
            return aimY + (above - below) * VisorFrameHotbarBars.DesignDown / 2f;
        }

        internal static float TipLabelLevel(PromptCursorState cursor) => VisorCrosshairTable.TipLabel.Level
            * (cursor == PromptCursorState.Disabled ? VisorCrosshairTable.DisabledLabelShare : 1f);

        internal static float TipKeyLevel(PromptCursorState cursor) => VisorCrosshairTable.KeyLevel
            * (cursor == PromptCursorState.Disabled ? VisorCrosshairTable.DisabledKeyShare : 1f);

        /// <summary>The box every strip's ink covers, frame px (each point grown by half its strip's width); false with no strip.</summary>
        internal static bool InkBox(VisorFrameStrokes strokes, out float left, out float top, out float right, out float bottom)
        {
            left = top = float.MaxValue;
            right = bottom = float.MinValue;
            for (int s = 0; s < strokes.Strips.Count; s++)
            {
                VisorFrameStrokes.Strip strip = strokes.Strips[s];
                float half = strip.Width / 2f;
                for (int p = strip.First; p < strip.First + strip.Count; p++)
                {
                    Vector3 point = strokes.Points[p];
                    left = Math.Min(left, point.x - half);
                    top = Math.Min(top, point.y - half);
                    right = Math.Max(right, point.x + half);
                    bottom = Math.Max(bottom, point.y + half);
                }
            }

            if (strokes.Strips.Count > 0)
                return true;
            left = top = right = bottom = 0f;
            return false;
        }

        // A reticle rectangle of <width> x <height> units centred at (<x>, <y>) units and turned <degrees> counterclockwise,
        // y up, as one strip <stroke> frame px wide along its long side (a square: its own side wide), added to <strokes>
        // unless null. Returns the right edge of its ink, frame px; the centre with nothing drawn for a rectangle of no size.
        private static float Bar(VisorFrameStrokes strokes, in VisorPictureView view, float unitX, float unitY, float x, float y,
            float width, float height, float degrees, float stroke, float level, Color32 colour)
        {
            bool square = width == height;
            bool along = width >= height;
            double turn = (degrees + (along ? 0.0 : 90.0)) * Math.PI / 180.0;
            float half = (along ? width : height) / 2f;
            float dx = (float)Math.Cos(turn) * half;
            float dy = (float)Math.Sin(turn) * half;
            float x0 = view.CentreX + (x - dx) * unitX;
            float y0 = view.CentreY - (y - dy) * unitY;
            float x1 = view.CentreX + (x + dx) * unitX;
            float y1 = view.CentreY - (y + dy) * unitY;
            float length = (float)Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
            if (!(length > 0f))
                return view.CentreX;

            float ex = (x1 - x0) / length;
            float ey = (y1 - y0) / length;
            float midX = (x0 + x1) / 2f;
            float midY = (y0 + y1) / 2f;
            float wide = square ? length : stroke;
            float span = square ? PipSpan / 2f : Math.Max(PipSpan / 2f, (length - wide) / 2f);
            if (strokes != null)
            {
                strokes.Begin();
                strokes.Point(midX - ex * span, midY - ey * span, level);
                strokes.Point(midX + ex * span, midY + ey * span, level);
                strokes.End(wide, false, colour);
            }

            return midX + Math.Abs(ex) * (span + wide / 2f) + Math.Abs(ey) * wide / 2f;
        }

        // A closed circle <radius> px of a 1440-high screen about the picture's centre, round on the screen.
        private static void Circle(VisorFrameStrokes strokes, in VisorPictureView view, float radius, float stroke, float level, bool halo)
        {
            float radiusX = radius / view.GainX;
            float radiusY = radius / view.GainY;
            strokes.Begin();
            for (int p = 0; p < CirclePoints; p++)
                strokes.Point(view.CentreX + radiusX * CircleSin[p], view.CentreY - radiusY * CircleCos[p], level);
            strokes.End(stroke, true, ImmersiveStyle.Frame, 0f, halo);
        }

        // The lit arc from the top, clockwise on the screen, to <fill> of the turn: the closed circle at 1; otherwise inset
        // half the stroke along the arc at both ends, so the squared ends span exactly the share, and nothing when the arc
        // is no longer than the stroke.
        private static void Arc(VisorFrameStrokes strokes, in VisorPictureView view, float radius, float fill)
        {
            const float stroke = VisorCrosshairTable.ArcStroke;
            if (fill >= 1f)
            {
                Circle(strokes, in view, radius, stroke, VisorCrosshairTable.ArcLevel, true);
                return;
            }

            double radiusX = radius / view.GainX;
            double radiusY = radius / view.GainY;
            double sweep = fill * FullTurn;
            if (sweep * (radiusX + radiusY) / 2.0 <= stroke)
                return;

            double endCos = Math.Cos(sweep);
            double endSin = Math.Sin(sweep);
            double from = stroke / 2.0 / radiusX;
            double to = sweep - stroke / 2.0 / Math.Sqrt(radiusX * endCos * radiusX * endCos + radiusY * endSin * radiusY * endSin);
            if (!(to > from))
                return;

            int points = Math.Max(2, (int)Math.Ceiling((to - from) / FullTurn * CirclePoints) + 1);
            strokes.Begin();
            for (int p = 0; p < points; p++)
            {
                double angle = from + (to - from) * p / (points - 1);
                strokes.Point((float)(view.CentreX + radiusX * Math.Sin(angle)), (float)(view.CentreY - radiusY * Math.Cos(angle)),
                    VisorCrosshairTable.ArcLevel);
            }

            strokes.End(stroke, false, ImmersiveStyle.Frame);
        }

        private static float Clamp01(float value) => !(value > 0f) ? 0f : value > 1f ? 1f : value;
    }
}
