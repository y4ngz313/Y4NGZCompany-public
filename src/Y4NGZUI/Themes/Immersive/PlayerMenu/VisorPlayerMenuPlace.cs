using System;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// Where and how big the player menu's panel stands under the Immersive frame: at Menu Scale 1 a flat rectangle at the frame's
    /// own place, <see cref="PxPerUnit"/> frame px per menu unit, centred on frame point (<see cref="CentreX"/>, <see cref="CentreY"/>).
    /// The rule gives the menu's canvas scaler a constant pixel scale factor and the panel an anchored position (canvas units, y up)
    /// from the frame's map to the screen, so uGUI draws and hits the panel as one flat rect. Menu Scale scales it both ways, about
    /// that centre: below 1 it shrinks the panel, above 1 it enlarges it past the flat rect.
    /// <para>
    /// <b>Inputs.</b> The map: the screen position (y up) of frame point (<see cref="CentreX"/>, <see cref="CentreY"/>) and the
    /// screen px one frame px covers across (<c>gainX</c>) and down (<c>gainY</c>); the panel's width in menu units (its height is
    /// <see cref="PanelHeight"/>); the screen size; <c>L</c>, the panel's current uniform scale (the menu writes it from its Menu
    /// Scale setting and its fit). The panel keeps its flat rect on the narrower axis, so <c>g = min(gainX, gainY)</c>.
    /// </para>
    /// <para>
    /// <b>Output.</b> <see cref="ScaleFactor"/> = <c>PxPerUnit g</c>, one factor for both axes whatever the width, so the drawn px per
    /// unit is <c>PxPerUnit g L</c>. It does not depend on <c>L</c>: the menu's fit reads the canvas, which is the screen over this
    /// factor, and writes <c>L</c>, so the fit bounds <c>L</c> to the screen (20 units of margin) with no path back to the factor.
    /// <see cref="PositionX"/>, <see cref="PositionY"/> = (panel centre on screen - screen centre) / <see cref="ScaleFactor"/>, the
    /// panel centre being the frame centre moved inward just far enough to keep the whole drawn panel, at its width, on screen.
    /// </para>
    /// <para>
    /// <b>Bad input.</b> A gain, width, screen side or <c>L</c> at or under 0, or a NaN or infinite input, keeps the last good place
    /// and reports no change; before the first good input <see cref="HasPlace"/> is false. Nothing is NaN or infinite. Engine-free;
    /// no allocation.
    /// </para>
    /// </summary>
    internal sealed class VisorPlayerMenuPlace
    {
        /// <summary>Frame px per menu unit at Menu Scale 1: the largest that keeps the compass (above) and HANDS FULL (below) their pinned clearance from the flat rect.</summary>
        internal const float PxPerUnit = 0.9532f;

        /// <summary>The flat rect's centre in frame px (y down).</summary>
        internal const float CentreX = 1280f, CentreY = 688.3f;

        /// <summary>The authored panel's height, menu units; its width is an input (<see cref="VisorPlayerMenuWidth"/>).</summary>
        internal const float PanelHeight = 900f;

        /// <summary>The panel's flat rect in frame px (y down) at Menu Scale 1 and the frame's rest place.</summary>
        internal const float FlatTop = CentreY - PanelHeight / 2f * PxPerUnit, FlatBottom = CentreY + PanelHeight / 2f * PxPerUnit;

        /// <summary>The flat rect's left edge in frame px for a panel <paramref name="width"/> units wide.</summary>
        internal static float FlatLeft(float width) => CentreX - width / 2f * PxPerUnit;

        /// <summary>The flat rect's right edge in frame px for a panel <paramref name="width"/> units wide.</summary>
        internal static float FlatRight(float width) => CentreX + width / 2f * PxPerUnit;

        /// <summary>A factor or position that moved by no more than this since the last reported place is not a change.</summary>
        internal const float ChangeEpsilon = 0.001f;

        /// <summary>True once an input has been good.</summary>
        internal bool HasPlace { get; private set; }

        /// <summary>The canvas scaler's scale factor, from the last reported place.</summary>
        internal float ScaleFactor { get; private set; }

        /// <summary>The panel's anchored position in canvas units (y up), from the last reported place.</summary>
        internal float PositionX { get; private set; }

        internal float PositionY { get; private set; }

        /// <summary>
        /// Takes one frame's inputs and returns whether the factor or the position moved by more than <see cref="ChangeEpsilon"/>
        /// since the last place it reported, so the caller writes only on change. A first good input always reports a change.
        /// </summary>
        internal bool Update(float mapX, float mapY, float gainX, float gainY, float panelWidth, float screenWidth, float screenHeight,
            float panelScale)
        {
            if (!IsFinite(mapX) || !IsFinite(mapY) || !IsFinite(gainX) || !IsFinite(gainY) || !IsFinite(panelWidth)
                || !IsFinite(screenWidth) || !IsFinite(screenHeight) || !IsFinite(panelScale)
                || gainX <= 0f || gainY <= 0f || panelWidth <= 0f || screenWidth <= 0f || screenHeight <= 0f || panelScale <= 0f)
                return false;

            float factor = PxPerUnit * Math.Min(gainX, gainY);
            float halfWidth = panelWidth / 2f * factor * panelScale;
            float halfHeight = PanelHeight / 2f * factor * panelScale;
            float x = (Inside(mapX, halfWidth, screenWidth) - screenWidth / 2f) / factor;
            float y = (Inside(mapY, halfHeight, screenHeight) - screenHeight / 2f) / factor;
            if (!(factor > 0f) || !IsFinite(factor) || !IsFinite(x) || !IsFinite(y))
                return false;

            if (HasPlace && Math.Abs(factor - ScaleFactor) <= ChangeEpsilon && Math.Abs(x - PositionX) <= ChangeEpsilon
                && Math.Abs(y - PositionY) <= ChangeEpsilon)
                return false;

            HasPlace = true;
            ScaleFactor = factor;
            PositionX = x;
            PositionY = y;
            return true;
        }

        // The centre moved inward until a panel `half` to each side lies within [0, size]; a panel wider than the screen is centred.
        private static float Inside(float centre, float half, float size) =>
            2f * half >= size ? size / 2f : Math.Min(Math.Max(centre, half), size - half);

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
