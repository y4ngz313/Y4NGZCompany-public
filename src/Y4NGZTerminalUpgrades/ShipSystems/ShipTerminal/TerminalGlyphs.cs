using System;
using TMPro;

using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.ShipTerminal
{
    /// <summary>
    /// Box-drawing and arrow glyphs for the moons screen, with an ASCII fallback.
    /// The vanilla terminal font is not guaranteed to carry U+2500-block characters,
    /// and a missing glyph renders as a tofu box rather than as nothing, so the whole
    /// set is probed once against the live font asset and the screen commits to either
    /// the Unicode set or the ASCII one. The probe requires the PRIMARY font to carry
    /// every glyph: a fallback font would draw the character but at its own advance
    /// width, which silently breaks the one-cell-per-character layout assumption while
    /// still "passing". Every glyph is exactly one visible column wide in both sets, so
    /// layout arithmetic - which runs on plain text - is identical either way.
    /// </summary>
    internal static class TerminalGlyphs
    {
        // Every glyph the Unicode set can emit. All or nothing: a partial set would mix
        // box-drawing with plus signs and read as a rendering bug.
        private const string UnicodeProbeSet =
            "┌┐└┘─│├┤▌▐◄►↑↓—";

        private static bool _probed;
        private static bool _unicode;

        internal static bool UnicodeEnabled => _unicode;

        internal static string BoxTopLeft => _unicode ? "┌" : "+";
        internal static string BoxTopRight => _unicode ? "┐" : "+";
        internal static string BoxBottomLeft => _unicode ? "└" : "+";
        internal static string BoxBottomRight => _unicode ? "┘" : "+";
        internal static string BoxTeeLeft => _unicode ? "├" : "+";
        internal static string BoxTeeRight => _unicode ? "┤" : "+";
        internal static char BoxHorizontal => _unicode ? '─' : '-';
        internal static string BoxVertical => _unicode ? "│" : "|";
        internal static string SelectionLeft => _unicode ? "▌" : ">";
        internal static string SelectionRight => _unicode ? "▐" : "<";
        internal static string FocusLeft => _unicode ? "◄" : "<";
        internal static string FocusRight => _unicode ? "►" : ">";
        internal static string ArrowUp => _unicode ? "↑" : "^";
        internal static string ArrowDown => _unicode ? "↓" : "v";
        internal static string EmDash => _unicode ? "—" : "-";

        internal static string Rule(int width)
        {
            return width <= 0 ? string.Empty : new string(BoxHorizontal, width);
        }

        /// <summary>
        /// One-time probe. Called from the moons view's text-style pass, which already
        /// runs once per render and owns the terminal's TMP component.
        /// </summary>
        internal static void Probe(TMP_Text textComponent)
        {
            if (_probed)
                return;

            try
            {
                TMP_FontAsset font = textComponent?.font;
                // No font yet means no answer yet, not "ASCII forever": an early render
                // without a font must leave the probe open for the next one.
                if (font == null)
                    return;

                _probed = true;
                foreach (char glyph in UnicodeProbeSet)
                {
                    // tryAddCharacter without searchFallbacks: this is a "will the
                    // PRIMARY face draw it" test. A dynamic font asset reports false for
                    // a glyph it could rasterize, and priming the atlas here is what TMP
                    // would do at draw time anyway - but a fallback face's advance width
                    // is not the monospace cell the layout is measured in, so a glyph
                    // only a fallback carries counts as missing.
                    if (!font.HasCharacter(glyph, false, true))
                        return;
                }

                _unicode = true;
            }
            catch (Exception e)
            {
                _probed = true;
                _unicode = false;
                TerminalBootstrap.Log?.LogWarning(
                    "[TerminalGlyphs] Glyph probe failed; using the ASCII moon-screen set. " + e.Message);
            }
        }
    }
}
