using System;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The visor radar's rules on <see cref="VisorRadarTable"/>'s numbers: which mark a marker's name draws, where a marker
    /// lands in the ring, which way the self chevron points, and how the stock picture's brightness becomes ink.
    /// Engine-free, so the regression suites run the real rules.
    /// </summary>
    internal static class VisorRadarModel
    {
        /// <summary>The mark Upgrades' marker <paramref name="name"/> draws; <see cref="VisorRadarMark.Dot"/> for any other name, empty or null.</summary>
        internal static VisorRadarMark MarkOf(string name)
        {
            switch (name)
            {
                case VisorRadarTable.SelfName: return VisorRadarMark.Self;
                case VisorRadarTable.TeammateName: return VisorRadarMark.Teammate;
                case VisorRadarTable.ShipName: return VisorRadarMark.Ship;
                case VisorRadarTable.EntranceMainName: return VisorRadarMark.EntranceMain;
                case VisorRadarTable.EntranceFireName: return VisorRadarMark.EntranceFire;
                case VisorRadarTable.CameraName: return VisorRadarMark.Camera;
                case VisorRadarTable.ObjectiveName: return VisorRadarMark.Objective;
                case VisorRadarTable.EnemyName: return VisorRadarMark.Enemy;
                default: return VisorRadarMark.Dot;
            }
        }

        /// <summary>The radar shows exactly while Upgrades' radar would: its root is bound, alive and active in the hierarchy.</summary>
        internal static bool Wanted(bool bound, bool rootAlive, bool rootActive) => bound && rootAlive && rootActive;

        /// <summary>
        /// The picture's level at <paramref name="content"/>: while <paramref name="bound"/>, only while Upgrades shows its
        /// own picture (<paramref name="sourceShows"/>: its image alive and enabled; a failed render disables it), else 0;
        /// once the root went, the content's, so the disappear runs on the last picture.
        /// </summary>
        internal static float PictureLevel(float content, bool bound, bool sourceShows) => !bound || sourceShows ? content : 0f;

        /// <summary>
        /// Frame px (<paramref name="x"/>, <paramref name="y"/>) of a marker at <paramref name="anchoredX"/>,
        /// <paramref name="anchoredY"/> from the centre of a marker layer <paramref name="width"/> x
        /// <paramref name="height"/> (y up): its share of the layer scaled to the ring's box. False when the layer has no
        /// size or the point is farther than <see cref="VisorRadarTable.Radius"/> less <see cref="VisorRadarTable.MarkInset"/>
        /// from the ring's centre, so the mark is not drawn.
        /// </summary>
        internal static bool Place(float anchoredX, float anchoredY, float width, float height, out float x, out float y)
        {
            x = 0f;
            y = 0f;
            if (!(width > 0f) || !(height > 0f))
                return false;
            x = VisorRadarTable.Left + (anchoredX / width + 0.5f) * VisorRadarTable.Diameter;
            y = VisorRadarTable.Top + (0.5f - anchoredY / height) * VisorRadarTable.Diameter;
            float dx = x - VisorRadarTable.CentreX;
            float dy = y - VisorRadarTable.CentreY;
            float reach = VisorRadarTable.Radius - VisorRadarTable.MarkInset;
            return dx * dx + dy * dy <= reach * reach;
        }

        /// <summary>
        /// The self chevron's forward direction in frame px (y down) for the marker's local z rotation
        /// <paramref name="degrees"/> (Upgrades sets minus the heading): 0 points up, -90 right.
        /// </summary>
        internal static void Heading(float degrees, out float x, out float y)
        {
            double angle = degrees * (Math.PI / 180.0);
            x = (float)-Math.Sin(angle);
            y = (float)-Math.Cos(angle);
        }

        /// <summary>
        /// The self chevron at (<paramref name="x"/>, <paramref name="y"/>) turned by <paramref name="degrees"/>
        /// (<see cref="Heading"/>) into <paramref name="points"/>, 8 floats: the tip, the right wing, the notch and the left
        /// wing, x then y each.
        /// </summary>
        internal static void Chevron(float x, float y, float degrees, float[] points)
        {
            Heading(degrees, out float fx, out float fy);
            float rx = -fy;
            float ry = fx;
            points[0] = x + fx * VisorRadarTable.SelfTip;
            points[1] = y + fy * VisorRadarTable.SelfTip;
            points[2] = x - fx * VisorRadarTable.SelfWingBack + rx * VisorRadarTable.SelfWingAside;
            points[3] = y - fy * VisorRadarTable.SelfWingBack + ry * VisorRadarTable.SelfWingAside;
            points[4] = x - fx * VisorRadarTable.SelfNotch;
            points[5] = y - fy * VisorRadarTable.SelfNotch;
            points[6] = x - fx * VisorRadarTable.SelfWingBack - rx * VisorRadarTable.SelfWingAside;
            points[7] = y - fy * VisorRadarTable.SelfWingBack - ry * VisorRadarTable.SelfWingAside;
        }

        /// <summary>The ink level of a stock picture pixel of <paramref name="brightness"/> 0..1, on <see cref="VisorRadarTable.CurveIn"/>'s knots.</summary>
        internal static float Curve(float brightness)
        {
            float[] from = VisorRadarTable.CurveIn;
            float[] to = VisorRadarTable.CurveOut;
            if (!(brightness > from[0]))
                return to[0];
            for (int k = 1; k < from.Length; k++)
            {
                if (brightness <= from[k])
                    return to[k - 1] + (to[k] - to[k - 1]) * (brightness - from[k - 1]) / (from[k] - from[k - 1]);
            }

            return to[to.Length - 1];
        }

        /// <summary>The dark edge's share under ink of <paramref name="level"/>: none on the floors, all under the line work.</summary>
        internal static float Edge(float level) => Clamp01((level - VisorRadarTable.EdgeFrom) / VisorRadarTable.EdgeSpan);

        /// <summary>
        /// The picture's disc mask, 0..1, at texel (<paramref name="column"/>, <paramref name="row"/>) of a
        /// <paramref name="side"/> x <paramref name="side"/> picture drawn over the ring's box: full to
        /// <see cref="VisorRadarTable.PictureInset"/> inside the ring, then out over <see cref="VisorRadarTable.PictureFeather"/>.
        /// </summary>
        internal static float Mask(int column, int row, int side)
        {
            float half = side * 0.5f;
            float dx = (column + 0.5f - half) / side * VisorRadarTable.Diameter;
            float dy = (row + 0.5f - half) / side * VisorRadarTable.Diameter;
            float distance = MathF.Sqrt(dx * dx + dy * dy);
            return Clamp01((VisorRadarTable.Radius - VisorRadarTable.PictureInset - distance) / VisorRadarTable.PictureFeather);
        }

        /// <summary><paramref name="value"/> held to 0..1; NaN counts as 0.</summary>
        internal static float Clamp01(float value) => !(value > 0f) ? 0f : value < 1f ? value : 1f;
    }

    /// <summary>
    /// The radar's appear and disappear: one progress 0..1 that rises while the radar is wanted and falls otherwise, so a
    /// reversal mid-way runs back from where it is. Every level the radar draws at is a function of it. The radar holds
    /// the chat's corner from the moment it is wanted until it is hidden; the chat reads the hold a frame later, so a step
    /// that leaves rest only takes the corner and the appear runs from the next, on the same clock as the chat's lift.
    /// </summary>
    internal sealed class VisorRadarTimeline
    {
        /// <summary>0 hidden, 1 shown.</summary>
        internal float Progress { get; private set; }

        /// <summary>What the last <see cref="Step"/> was told.</summary>
        internal bool Wanted { get; private set; }

        /// <summary>Something draws: past <see cref="VisorRadarTable.Quiet"/>.</summary>
        internal bool Draws => Progress > VisorRadarTable.Quiet;

        /// <summary>The radar holds the chat's corner: while it is wanted or not yet hidden.</summary>
        internal bool HoldsCorner => !Done;

        /// <summary>Nothing left to show or animate, and the corner let go.</summary>
        internal bool Done => !Wanted && !(Progress > 0f);

        /// <summary>The share of the ring drawn on, from 12 o'clock clockwise.</summary>
        internal float RingArc => HudEasing.Evaluate(HudEase.OutCubic, (Progress - VisorRadarTable.Quiet) / VisorRadarTable.RingSpan);

        /// <summary>The sweep ring's radius, frame px.</summary>
        internal float SweepRadius => Sweep * (VisorRadarTable.Radius - VisorRadarTable.PictureInset);

        /// <summary>The sweep ring's level: a half sine over its run, exactly 0 before and after it.</summary>
        internal float SweepLevel
        {
            get
            {
                float sweep = Sweep;
                return sweep > 0f && sweep < 1f ? VisorRadarTable.SweepLevel * MathF.Sin(MathF.PI * sweep) : 0f;
            }
        }

        /// <summary>The picture's and the marks' level factor.</summary>
        internal float Content => VisorRadarModel.Clamp01((Progress - VisorRadarTable.ContentFrom) / VisorRadarTable.ContentSpan);

        private float Sweep => VisorRadarModel.Clamp01((Progress - VisorRadarTable.SweepFrom) / VisorRadarTable.SweepSpan);

        /// <summary>
        /// Moves the progress <paramref name="seconds"/> toward shown while <paramref name="wanted"/>, else toward hidden;
        /// a negative or NaN time counts as 0. Wanted from rest (the corner not held before this step), it takes the
        /// corner and moves nothing.
        /// </summary>
        internal void Step(float seconds, bool wanted)
        {
            bool held = HoldsCorner;
            Wanted = wanted;
            float dt = seconds > 0f ? seconds : 0f;
            if (!wanted)
                Progress = Math.Max(0f, Progress - dt / VisorRadarTable.DisappearSeconds);
            else if (held)
                Progress = Math.Min(1f, Progress + dt / VisorRadarTable.AppearSeconds);
        }

        /// <summary>Hidden at once and not wanted.</summary>
        internal void Reset()
        {
            Progress = 0f;
            Wanted = false;
        }
    }

    /// <summary>
    /// Turns one read-back stock picture, RGBA bytes of a <see cref="Side"/> x <see cref="Side"/> texture, into the visor's
    /// ink: each pixel's brightness (the largest of red, green and blue; the alpha is ignored) through
    /// <see cref="VisorRadarModel.Curve"/> and the disc mask. Allocation-free per picture.
    /// </summary>
    internal sealed class VisorRadarConverter
    {
        private static readonly byte[] InkLevels = Levels(edge: false);
        private static readonly byte[] EdgeLevels = Levels(edge: true);

        private readonly byte[] _mask;

        /// <exception cref="ArgumentOutOfRangeException"><paramref name="side"/> is not positive.</exception>
        internal VisorRadarConverter(int side)
        {
            if (side <= 0)
                throw new ArgumentOutOfRangeException(nameof(side), side, "The picture needs a side.");
            Side = side;
            _mask = new byte[side * side];
            for (int row = 0; row < side; row++)
            {
                for (int column = 0; column < side; column++)
                    _mask[row * side + column] = Byte(VisorRadarModel.Mask(column, row, side));
            }
        }

        internal int Side { get; }

        /// <summary>
        /// Converts <paramref name="rgba"/> in place to white at the ink's alpha and writes the dark edge's alpha to
        /// <paramref name="edge"/>, one byte per pixel.
        /// </summary>
        /// <exception cref="ArgumentException">A buffer is null or shorter than the picture.</exception>
        internal void Convert(byte[] rgba, byte[] edge)
        {
            int count = _mask.Length;
            if (rgba == null || rgba.Length < count * 4 || edge == null || edge.Length < count)
                throw new ArgumentException("The buffers do not hold the picture.");
            for (int i = 0, p = 0; i < count; i++, p += 4)
            {
                int brightness = rgba[p];
                if (rgba[p + 1] > brightness)
                    brightness = rgba[p + 1];
                if (rgba[p + 2] > brightness)
                    brightness = rgba[p + 2];
                int mask = _mask[i];
                rgba[p] = 255;
                rgba[p + 1] = 255;
                rgba[p + 2] = 255;
                if (mask == 255)
                {
                    rgba[p + 3] = InkLevels[brightness];
                    edge[i] = EdgeLevels[brightness];
                }
                else
                {
                    rgba[p + 3] = (byte)((InkLevels[brightness] * mask + 127) / 255);
                    edge[i] = (byte)((EdgeLevels[brightness] * mask + 127) / 255);
                }
            }
        }

        private static byte[] Levels(bool edge)
        {
            var levels = new byte[256];
            for (int brightness = 0; brightness < levels.Length; brightness++)
            {
                float level = VisorRadarModel.Curve(brightness / 255f);
                levels[brightness] = Byte(edge ? VisorRadarModel.Edge(level) : level);
            }

            return levels;
        }

        private static byte Byte(float share) => (byte)(share * 255f + 0.5f);
    }
}
