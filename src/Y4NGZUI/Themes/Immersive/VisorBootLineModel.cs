using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The frame's boot line, engine-free: the plugin's name and version printed after one another on the glass under the
    /// compass line, a caret at the print head while it prints, then faded out. All places are frame px (2560 x 1440, origin
    /// top left, y down); <c>t</c> is seconds since the stock <c>SystemsOnline</c> object turned on.
    /// <para>
    /// <b>Print.</b> One budget of <c>name + version</c> characters (the gap between the words is not a character) is spent
    /// over <see cref="VisorStartupTable.BootPrintSeconds"/>: <c>RoundToInt(total * share)</c>, the name first. Every prefix is
    /// made in the constructor, so nothing builds a string afterwards.
    /// </para>
    /// <para>
    /// <b>Layout.</b> Both words are <see cref="VisorStartupTable.FirstCap"/> tall with <see cref="VisorStartupTable.FirstSpacing"/>
    /// between letters, so <c>n</c> glyphs are <c>n * advancePerCap * cap + (n - 1) * spacing</c> wide. The version starts
    /// <see cref="VisorStartupTable.BootVersionGap"/> after the name; the line as a whole is centred on
    /// <see cref="VisorFrameLayout.CentreX"/> and grows both ways with a longer text. Its baseline is the compass line's, fitted
    /// <see cref="VisorStartupTable.FirstBaseline"/> below it.
    /// </para>
    /// </summary>
    internal sealed class VisorBootLineModel
    {
        /// <summary>The caret's uniform scale: its authored height drawn at the words' cap.</summary>
        internal const float CaretScale = VisorStartupTable.FirstCap / VisorMoonCardModel.CaretMeshHeight;

        /// <summary>
        /// How much wider than its scaled self the caret's ink is made, as a share of the ink's width: the ink reaches
        /// <see cref="VisorStartupTable.Factor"/> times its authored width while its edge and halo keep theirs.
        /// </summary>
        internal const float CaretWiden = VisorStartupTable.Factor / CaretScale - 1f;

        /// <summary>How far past its gap the caret's halo reaches, at most: its authored reach at <see cref="VisorStartupTable.Factor"/>.</summary>
        internal const float CaretReach = VisorMoonCardModel.CaretRight * VisorStartupTable.Factor;

        private readonly string _name;
        private readonly string _version;
        private readonly string[] _namePrefixes; // the name's first k characters at k
        private readonly string[] _versionPrefixes;
        private readonly int _total;
        private float _advance; // the font's advance per px of cap the layout was made at

        internal VisorBootLineModel(string name, string version)
        {
            _name = name ?? string.Empty;
            _version = version ?? string.Empty;
            _namePrefixes = Prepare(_name);
            _versionPrefixes = Prepare(_version);
            _total = _name.Length + _version.Length;
            SetAdvance(ImmersiveStyle.DefaultAdvancePerCap);
        }

        /// <summary>The first word.</summary>
        internal string Name => _name;

        /// <summary>The second word.</summary>
        internal string Version => _version;

        /// <summary>The name's pen origin x.</summary>
        internal float NameX { get; private set; }

        /// <summary>The version's pen origin x.</summary>
        internal float VersionX { get; private set; }

        /// <summary>The line's left and right ends.</summary>
        internal float Left { get; private set; }

        internal float Right { get; private set; }

        /// <summary>The middle of the line, and the baseline's y there, its slope (dy/dx) and its bend (dy per px squared) about that column.</summary>
        internal float MidX { get; private set; }

        internal float MidY { get; private set; }

        internal float Slope { get; private set; }

        internal float Bend { get; private set; }

        /// <summary>
        /// The frame font's advance per px of cap, measured once by the view: the line is laid out again at it, centred on
        /// the frame, and its baseline fitted.
        /// </summary>
        internal void SetAdvance(float advancePerCap)
        {
            float nameWidth = Width(_name.Length, advancePerCap);
            float width = nameWidth + VisorStartupTable.BootVersionGap + Width(_version.Length, advancePerCap);
            Left = VisorFrameLayout.CentreX - width / 2f;
            Right = Left + width;
            NameX = Left;
            VersionX = Left + nameWidth + VisorStartupTable.BootVersionGap;
            VisorLoadingTextModel.Fit(Left, Right, VisorStartupTable.FirstBaseline, out float midX, out float midY, out float slope,
                out float bend);
            MidX = midX;
            MidY = midY;
            Slope = slope;
            Bend = bend;
            _advance = advancePerCap;
        }

        /// <summary>The baseline's frame y at frame x <paramref name="x"/>.</summary>
        internal float BaselineY(float x)
        {
            float dx = x - MidX;
            return MidY + Slope * dx + Bend * dx * dx;
        }

        // ----------------------------------------------------------------------------------------------------- print

        /// <summary>The characters shown <paramref name="t"/> seconds after the object turned on: none before it, then the budget's share rounded.</summary>
        internal int Printed(float t) =>
            t < 0f ? 0 : Mathf.RoundToInt(_total * Mathf.Clamp01(t / VisorStartupTable.BootPrintSeconds));

        /// <summary>The name's shown characters at <paramref name="t"/>: the budget goes to the name first.</summary>
        internal int NameCount(float t) => Mathf.Min(Printed(t), _name.Length);

        /// <summary>The version's shown characters at <paramref name="t"/>: what the name leaves of the budget.</summary>
        internal int VersionCount(float t) => Mathf.Max(0, Printed(t) - _name.Length);

        /// <summary>The name's first <paramref name="count"/> characters; the same instance on every call.</summary>
        internal string NamePrefix(int count) => _namePrefixes[count];

        /// <summary>The version's first <paramref name="count"/> characters; the same instance on every call.</summary>
        internal string VersionPrefix(int count) => _versionPrefixes[count];

        /// <summary>The line's level <paramref name="t"/> seconds after the object turned on: 0 before it, 1 until the fade, then linear to 0.</summary>
        internal static float Level(float t) =>
            t < 0f ? 0f : 1f - Mathf.Clamp01((t - VisorStartupTable.BootFadeAt) / VisorStartupTable.BootFadeSeconds);

        /// <summary>The fade has ended: the line goes.</summary>
        internal static bool Done(float t) => t >= VisorStartupTable.BootFadeAt + VisorStartupTable.BootFadeSeconds;

        /// <summary>
        /// The caret, a solid block after the print head from the first printed character until the print ends: the head is
        /// the end of the printed prefix, in the name until it is whole and in the version after; the caret's ink
        /// left edge <paramref name="x"/> is <see cref="VisorMoonCardModel.CaretGap"/> times <see cref="VisorStartupTable.Factor"/> past it,
        /// its ink bottom <paramref name="y"/> on the baseline there and <paramref name="shear"/> the baseline's slope there. False,
        /// with the outs zero, when no caret is drawn.
        /// </summary>
        internal bool Caret(float t, out float x, out float y, out float shear)
        {
            x = y = shear = 0f;
            int printed = Printed(t);
            if (printed <= 0 || t >= VisorStartupTable.BootPrintSeconds)
                return false;

            float head = printed <= _name.Length ? NameX + Width(printed, _advance) : VersionX + Width(printed - _name.Length, _advance);
            x = head + VisorMoonCardModel.CaretGap * VisorStartupTable.Factor;
            y = BaselineY(x);
            shear = Slope + 2f * Bend * (x - MidX);
            return true;
        }

        // ----------------------------------------------------------------------------------------------------- helpers

        private static float Width(int count, float advancePerCap) =>
            count <= 0 ? 0f : count * advancePerCap * VisorStartupTable.FirstCap + (count - 1) * VisorStartupTable.FirstSpacing;

        private static string[] Prepare(string text)
        {
            var prefixes = new string[text.Length + 1];
            for (int k = 0; k < prefixes.Length; k++)
                prefixes[k] = text.Substring(0, k);
            return prefixes;
        }
    }
}
