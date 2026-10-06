using UnityEngine;

namespace Y4NGZCompany.ShipSystems
{
    /// <summary>
    /// The fixed colours every Y4NGZ ship monitor draws with.
    ///
    /// <para><b>Why these live in Y4NGZCore (#611 task 1.3).</b> Both the ship monitor row and
    /// the quota reward ceremony paint the same physical screens, and after the DLL split they
    /// are in different assemblies — Ship Systems and Monitor Takeover. The ceremony reached
    /// across to <c>ShipSystems.Layout.ShipUiTheme</c> for exactly these values, which is a
    /// forbidden import; copying them into the takeover instead would be worse, because two
    /// copies of a colour drift the first time either module ships alone and the seam shows up
    /// as a visible mismatch between the announcement and the row beside it.</para>
    ///
    /// <para>They are deliberately <em>not</em> theme-derived. These are the vanilla monitor's
    /// own greens: the ship screens read as ship screens whatever the player has set the HUD
    /// palette to, and the theme-following members stay on <c>ShipUiTheme</c>, where the theme
    /// lives.</para>
    /// </summary>
    internal static class MonitorPalette
    {
        /// <summary>The vanilla monitor green.</summary>
        internal static readonly Color UiAccent = new Color(0.0f, 1.0f, 0.05f, 1f);

        /// <summary>Slightly dimmed accent, for secondary text and rules.</summary>
        internal static readonly Color UiAccentDim = new Color(0.0f, 0.92f, 0.04f, 0.94f);

        /// <summary>Barely-there accent, for hairlines and inactive fills.</summary>
        internal static readonly Color UiAccentFaint = new Color(0.0f, 0.44f, 0.05f, 0.34f);

        /// <summary>Header/label cyan.</summary>
        internal static readonly Color MonitorLabel = new Color(0.0f, 0.84f, 0.90f, 1f);

        /// <summary>Scanline overlay.</summary>
        internal static readonly Color MonitorScanline = new Color(0.0f, 0.0f, 0.0f, 0.16f);

        /// <summary>Travelling scan-beam highlight.</summary>
        internal static readonly Color MonitorScanBeam = new Color(0.0f, 1.0f, 0.18f, 0.075f);

        /// <summary>Screen background — what a monitor camera clears to.</summary>
        internal static readonly Color MonitorBackground = new Color(0.015f, 0.13f, 0.055f, 1f);

        /// <summary>Raised panel behind foreground content.</summary>
        internal static readonly Color MonitorBackplate = new Color(0.01f, 0.18f, 0.055f, 0.92f);
    }
}
