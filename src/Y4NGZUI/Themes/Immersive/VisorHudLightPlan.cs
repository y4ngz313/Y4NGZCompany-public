using System;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The decisions of the frame's light treatment (<c>VisorHudLight</c>) that need no engine: whether it exists, and the
    /// overlay's colour over a stroke for a dimming and a lift. Engine-free.
    /// </summary>
    internal static class VisorHudLightPlan
    {
        /// <summary>
        /// The display brightness the overlay is exact at: the luma (0.2126 R + 0.7152 G + 0.0722 B on linear channels,
        /// then encoded) of the frame ink (190, 229, 251) at <c>ImmersiveStyle.InkAlphaMax</c> 0.95 over black.
        /// </summary>
        internal const double InkDisplayLuma = 0.8557;

        private static readonly double InkLinear = SrgbCurve.Linear(InkDisplayLuma);

        // The dim branch's alpha, 1 - Lin(b0 f) / Lin(b0), at DimEntries evenly spaced net factors f from 0 to 1: a stroke's
        // dimming is read from it by interpolation, so a mesh build takes no power per vertex.
        private const int DimEntries = 1025;
        private static readonly float[] DimAlpha = BuildDimAlpha();

        /// <summary>
        /// True only with a surface drawing on the glass plane at a strength above 0. Otherwise there is no light and no
        /// overlay, and every surface draws with the stock UI and font materials.
        /// </summary>
        internal static bool Exists(int members, bool hasPlane, float strength) =>
            members > 0 && hasPlane && VisorHudLightModel.Enabled(strength);

        /// <summary>
        /// The overlay over a stroke pixel, alpha-blended in linear light by a white of 0 or 1: the pixel's display
        /// brightness is darkened by <paramref name="dim"/> (0..1) and brightened by <paramref name="lift"/> (0..1), so
        /// it becomes (1 - dim)(1 + lift) times itself, capped at full. The blend is exact for ink of
        /// <see cref="InkDisplayLuma"/>; any other brightness follows the sRGB curve's shape. Nothing to do gives alpha 0.
        /// </summary>
        internal static void Overlay(float dim, float lift, out float white, out float alpha)
        {
            double factor = (1.0 - Unit(dim)) * (1.0 + Unit(lift));
            double target = Math.Min(1.0, InkDisplayLuma * factor);
            if (target <= InkDisplayLuma)
            {
                white = 0f;
                alpha = DimmedAlpha(factor);
                return;
            }

            white = 1f;
            alpha = (float)((SrgbCurve.Linear(target) - InkLinear) / (1.0 - InkLinear));
        }

        /// <summary>
        /// The alpha share a surface draws at so its inked pixels show <paramref name="brightness"/> (0..1) times their
        /// resting display brightness under the light at <paramref name="strength"/>, over black. The light's overlay
        /// draws at its surface's alpha too, so a lower alpha also thins the resting dimming: with b the reference ink,
        /// M = <see cref="VisorHudLightModel.RestFactor"/> and x = 1 - Lin(b M) / Lin(b) the resting overlay's alpha, the
        /// share is the smaller root of a (1 - a x) = Lin(b M brightness) / Lin(b). The inked pixels' brightness is
        /// continuous in <paramref name="brightness"/>; the alpha is too while x is at most 0.5 (strength up to about
        /// 1.63). Above that the root tends to (1 - x) / x just below brightness 1, so the alpha steps there while the
        /// inked pixels do not, and pixels the light does not reach (outlines, fills) dip deeper than the inked ones.
        /// Without a light (strength 0) it is Lin(b brightness) / Lin(b). 1 at brightness 1 or more, 0 at 0 or less and
        /// for NaN.
        /// </summary>
        internal static float SurfaceAlpha(float brightness, float strength)
        {
            if (!(brightness > 0f))
                return 0f;
            if (brightness >= 1f)
                return 1f;

            double rest = InkDisplayLuma * VisorHudLightModel.RestFactor(strength);
            double thinned = 1.0 - SrgbCurve.Linear(rest) / InkLinear;
            double target = SrgbCurve.Linear(rest * brightness) / InkLinear;
            if (thinned < 1e-9)
                return (float)target;
            return (float)((1.0 - Math.Sqrt(Math.Max(0.0, 1.0 - 4.0 * thinned * target))) / (2.0 * thinned));
        }

        // The dim branch's alpha at net factor 0..1, interpolated linearly between table entries; exactly 0 at 1.
        private static float DimmedAlpha(double factor)
        {
            double position = factor * (DimEntries - 1);
            int at = Math.Min((int)position, DimEntries - 2);
            float share = (float)(position - at);
            return DimAlpha[at] + (DimAlpha[at + 1] - DimAlpha[at]) * share;
        }

        private static float[] BuildDimAlpha()
        {
            var table = new float[DimEntries];
            for (int i = 0; i < DimEntries; i++)
                table[i] = (float)(1.0 - SrgbCurve.Linear(InkDisplayLuma * i / (DimEntries - 1)) / InkLinear);
            return table;
        }

        /// <summary>
        /// One overlay vertex's colour bytes (the same white in red, green and blue, and the alpha): the brightness is
        /// (1 - <paramref name="dimming"/> x <paramref name="scanWeight"/>) times <paramref name="shimmer"/>, lifted by
        /// <paramref name="lift"/> (<see cref="Overlay"/>).
        /// </summary>
        internal static void Vertex(float dimming, float scanWeight, float shimmer, float lift, out byte white, out byte alpha)
        {
            Overlay(1f - (1f - dimming * scanWeight) * shimmer, lift, out float w, out float a);
            white = (byte)(Unit(w) * 255f + 0.5f);
            alpha = (byte)(Unit(a) * 255f + 0.5f);
        }

        /// <summary>
        /// A rectangle's weight at <paramref name="value"/> along one axis: 1 from <paramref name="low"/> to
        /// <paramref name="high"/>, falling linearly to 0 over <paramref name="ramp"/> outside them.
        /// </summary>
        internal static float Inside(float value, float low, float high, float ramp)
        {
            float outside = value < low ? low - value : value > high ? value - high : 0f;
            return outside <= 0f ? 1f : outside >= ramp ? 0f : 1f - outside / ramp;
        }

        private static float Unit(float value) => !(value > 0f) ? 0f : value > 1f ? 1f : value;
    }

    /// <summary>
    /// One pulse channel of a surface (the hotbar's selection, its hands-full text, the clock): a start its element's
    /// <see cref="VisorHudPulseGate"/> accepts replaces the running pulse, so the element pulsing before returns to its
    /// steady level at once; a start the gate refuses changes nothing. <c>default</c> runs none. Mutable struct: keep it
    /// in a non-readonly field or array slot.
    /// </summary>
    internal struct VisorHudPulseChannel
    {
        private bool _started;

        /// <summary>The element of the last accepted start.</summary>
        internal int Element { get; private set; }

        /// <summary>When the last accepted start happened, seconds on the light's clock.</summary>
        internal float Start { get; private set; }

        /// <summary>Starts <paramref name="element"/>'s pulse at <paramref name="now"/> when <paramref name="gate"/> accepts it.</summary>
        internal bool TryStart(int element, ref VisorHudPulseGate gate, float now)
        {
            if (!gate.TryStart(now))
                return false;

            _started = true;
            Element = element;
            Start = now;
            return true;
        }

        /// <summary>True while the last accepted pulse still runs at <paramref name="now"/>.</summary>
        internal bool Running(float now) => _started && now - Start >= 0f && now - Start < VisorHudLightModel.PulseSeconds;

        /// <summary><paramref name="element"/>'s lift at <paramref name="now"/>: the running pulse's while it is that element's, else 0.</summary>
        internal float Lift(int element, float now, float strength) =>
            _started && element == Element ? VisorHudLightModel.Pulse(now - Start, strength) : 0f;
    }

    /// <summary>
    /// How one overlay's scan lines look: the brightness a line takes away at strength 1 and at
    /// <see cref="VisorHudLightModel.MaxStrength"/>, and the frame px of its full band and of each ramp. The pitch and the
    /// drift are the light's, the same for every overlay.
    /// </summary>
    internal readonly struct VisorHudScanLook
    {
        internal VisorHudScanLook(float dim, float band, float edge, float dimAtMax)
        {
            Dim = dim;
            Band = band;
            Edge = edge;
            DimAtMax = dimAtMax;
        }

        /// <summary>
        /// The look of every overlay but the top line's: <see cref="VisorHudLightModel.ScanDim"/>,
        /// <see cref="VisorHudLightModel.ScanBand"/> and <see cref="VisorHudLightModel.ScanEdge"/>, its dimming linear in
        /// the strength.
        /// </summary>
        internal static VisorHudScanLook Default => new VisorHudScanLook(VisorHudLightModel.ScanDim, VisorHudLightModel.ScanBand,
            VisorHudLightModel.ScanEdge, VisorHudLightModel.ScanDim * VisorHudLightModel.MaxStrength);

        /// <summary>
        /// The top line's look (the vitals, the compass with the clock and the contract card):
        /// <see cref="VisorHudLightModel.TopLineScanDim"/> at strength 1, <see cref="VisorHudLightModel.TopLineScanDimAtMax"/>
        /// at the most, over a <see cref="VisorHudLightModel.TopLineScanBand"/> px band with
        /// <see cref="VisorHudLightModel.TopLineScanEdge"/> px ramps.
        /// </summary>
        internal static VisorHudScanLook TopLine => new VisorHudScanLook(VisorHudLightModel.TopLineScanDim,
            VisorHudLightModel.TopLineScanBand, VisorHudLightModel.TopLineScanEdge, VisorHudLightModel.TopLineScanDimAtMax);

        /// <summary>The brightness a scan line takes away at strength 1.</summary>
        internal float Dim { get; }

        /// <summary>Frame px a scan line dims in full, centred on it.</summary>
        internal float Band { get; }

        /// <summary>Frame px each side of the band over which the dimming ramps to nothing.</summary>
        internal float Edge { get; }

        /// <summary>The brightness a scan line takes away at <see cref="VisorHudLightModel.MaxStrength"/>.</summary>
        internal float DimAtMax { get; }

        /// <summary>
        /// The brightness a scan line takes away at <paramref name="strength"/>, clamped: <see cref="Dim"/> times it up to
        /// 1, then on in a straight line to <see cref="DimAtMax"/> at the most. A look whose <see cref="DimAtMax"/> is
        /// <see cref="Dim"/> times the most stays exactly linear.
        /// </summary>
        internal float Dimming(float strength)
        {
            float s = VisorHudLightModel.ClampStrength(strength);
            float linear = Dim * s;
            return s <= 1f ? linear
                : linear + (DimAtMax - Dim * VisorHudLightModel.MaxStrength) * (s - 1f) / (VisorHudLightModel.MaxStrength - 1f);
        }

        /// <summary>True when <paramref name="other"/> has the same four numbers.</summary>
        internal bool Same(VisorHudScanLook other) =>
            Dim == other.Dim && Band == other.Band && Edge == other.Edge && DimAtMax == other.DimAtMax;
    }

    /// <summary>
    /// The scan rows of one light region's mesh over a rectangle, top to bottom: each scan line takes <see cref="RowsPerLine"/>
    /// rows, at the weights 0, 1, 1, 0 and the offsets -(band / 2 + edge), -band / 2, +band / 2, band / 2 + edge from the
    /// line's centre, so the line is a flat band of the look's <see cref="VisorHudScanLook.Band"/> frame px with ramps of
    /// its <see cref="VisorHudScanLook.Edge"/> either side and nothing between lines. The centres are multiples of
    /// <see cref="VisorHudLightModel.ScanPitch"/>, from the first one a pitch above the rectangle's top (the lines drift
    /// down by up to a pitch) to the last whose rows reach the rectangle's bottom. Rows are in the drifting child's frame
    /// px (true y = row y + the drift). Engine-free so the rows run it.
    /// </summary>
    internal readonly struct VisorHudLightGrid
    {
        /// <summary>Rows of one scan line.</summary>
        internal const int RowsPerLine = 4;

        private static readonly float[] Weights = { 0f, 1f, 1f, 0f };

        private readonly float _firstCentre;
        private readonly float _band;
        private readonly float _edge;

        internal VisorHudLightGrid(float top, float bottom, VisorHudScanLook look)
        {
            _band = look.Band;
            _edge = look.Edge;
            float pitch = VisorHudLightModel.ScanPitch;
            float reach = _band / 2f + _edge;
            _firstCentre = (float)Math.Floor((top - pitch) / pitch) * pitch;
            int lines = Math.Max(1, (int)Math.Ceiling((bottom - reach - _firstCentre) / pitch) + 1);
            Rows = lines * RowsPerLine;
            Start = _firstCentre - reach;
            End = _firstCentre + (lines - 1) * pitch + reach;
        }

        /// <summary>The mesh's row count.</summary>
        internal int Rows { get; }

        /// <summary>The first row's y.</summary>
        internal float Start { get; }

        /// <summary>The last row's y.</summary>
        internal float End { get; }

        /// <summary>The y and the scan weight (0..1) of row <paramref name="row"/>, 0 to <see cref="Rows"/> - 1; y strictly increases with the row.</summary>
        internal void Row(int row, out float y, out float weight)
        {
            int k = row % RowsPerLine;
            float offset = k == 0 ? -(_band / 2f + _edge) : k == 1 ? -_band / 2f : k == 2 ? _band / 2f : _band / 2f + _edge;
            y = _firstCentre + row / RowsPerLine * VisorHudLightModel.ScanPitch + offset;
            weight = Weights[k];
        }

        /// <summary>How far down the mesh <paramref name="y"/> lies: 0 at <see cref="Start"/>, 1 at <see cref="End"/>.</summary>
        internal float Along(float y) => (y - Start) / (End - Start);
    }
}
