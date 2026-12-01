using System;
using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>What one tick's probes give the player menu bend (<see cref="VisorMenuBendMap.Classify"/>).</summary>
    internal enum VisorMenuBendMapKind
    {
        /// <summary>The probes could not run: no frame layer, or no camera on the HUD canvas. The menu stays flat and waits; not a fault.</summary>
        Unavailable,

        /// <summary>A probe answered with a NaN or infinite value, or a gain at or under 0: a fault once the bend has attached.</summary>
        Invalid,

        /// <summary>Every value finite and both gains above 0: a map to bend with.</summary>
        Good,
    }

    /// <summary>
    /// The player menu bend's map: the Immersive frame at the helmet's rest pose seen through the UI camera, carried into the menu's
    /// root-canvas pixel space, with the glass's "between" rule (<see cref="VisorGlassBend.Y"/>) on it.
    /// <para>
    /// <b>Space.</b> Canvas px: x right, y up, origin at the bottom-left corner of the root canvas's rect, one unit per pixel. A piece's
    /// local point goes there through its <c>localToWorldMatrix</c>, the root's <c>worldToLocalMatrix</c>, minus the root rect's minimum
    /// corner, times the canvas scale factor. On the menu's Screen Space Overlay canvas that is screen px, origin bottom left, y up: the
    /// space the place tick's probes answer in (<c>RectTransformUtility.WorldToScreenPoint</c> through the UI camera,
    /// VisorPlayerMenuAttachment.Place), so the probes are the map with no conversion.
    /// </para>
    /// <para>
    /// <b>The map.</b> (<see cref="CentreX"/>, <see cref="CentreY"/>) is the canvas point of frame point
    /// (<see cref="VisorPlayerMenuPlace.CentreX"/>, <see cref="VisorPlayerMenuPlace.CentreY"/>); <see cref="GainX"/> is the canvas px one
    /// frame px covers to the right and <see cref="GainY"/> the canvas px one frame px covers downward. Frame y runs down and canvas y up,
    /// so canvas x = CentreX + (frame x - 1280) GainX and canvas y = CentreY - (frame y - 688.3) GainY. The map does not depend on the
    /// panel's width, place or Menu Scale.
    /// </para>
    /// <para>
    /// <b>Bend</b> moves y only: canvas point, frame point, <see cref="VisorGlassBend.Y"/>, canvas y. The frame's centre column and the eye
    /// line (frame y <see cref="VisorGlassBend.EyeY"/>) stay where they are. <b>Unbend</b>: at a fixed x the rule is affine in y on each
    /// side of the eye line and keeps the eye line, so one call of <see cref="VisorGlassBend.Y"/> at <c>EyeY - </c><see cref="UnbendSpan"/>
    /// (above it) or <c>EyeY + </c><see cref="UnbendSpan"/> (below it) gives that side's slope; the rule's formula is not copied here.
    /// </para>
    /// <para>
    /// <b>Cut lines.</b> The rule bends in x only at the rim's samples (<see cref="VisorFrameRim.SampleX"/>, <see cref="VisorGlassBend.Step"/>
    /// apart), so meshes are cut at those columns (<see cref="ColumnX"/>), and at rows every <see cref="RowStep"/> frame px from the eye line
    /// (<see cref="RowY"/>, row 0 being the eye line), so each cell's two triangles stay close to the rule. Engine-free; allocates nothing.
    /// </para>
    /// </summary>
    internal readonly struct VisorMenuBendMap
    {
        /// <summary>The frame px between two cut rows, counted from the eye line.</summary>
        internal const float RowStep = 32f;

        /// <summary>The frame px either side of the eye line over which the unbend reads the rule's slope.</summary>
        internal const float UnbendSpan = 100f;

        /// <summary>A cut line this near (canvas px) an edge of the span it would cut is not cut, so no cell is a sliver.</summary>
        internal const float CutEpsilon = 1e-3f;

        /// <summary>The most cut rows one span takes; more means a map too small to bend with, and <see cref="Rows"/> throws.</summary>
        internal const int MaxRows = 4096;

        /// <summary>The canvas point of frame point (<see cref="VisorPlayerMenuPlace.CentreX"/>, <see cref="VisorPlayerMenuPlace.CentreY"/>), canvas px.</summary>
        internal readonly float CentreX, CentreY;

        /// <summary>The canvas px one frame px covers to the right (<see cref="GainX"/>) and downward (<see cref="GainY"/>).</summary>
        internal readonly float GainX, GainY;

        private VisorMenuBendMap(float centreX, float centreY, float gainX, float gainY)
        {
            CentreX = centreX;
            CentreY = centreY;
            GainX = gainX;
            GainY = gainY;
        }

        /// <summary>
        /// One tick's probes: <see cref="VisorMenuBendMapKind.Unavailable"/> when the caller could not probe (<paramref name="available"/>
        /// false), <see cref="VisorMenuBendMapKind.Invalid"/> for a NaN or infinite value or a gain at or under 0, else
        /// <see cref="VisorMenuBendMapKind.Good"/>. <paramref name="map"/> is the map only when Good, else default.
        /// </summary>
        internal static VisorMenuBendMapKind Classify(bool available, float centreX, float centreY, float gainX, float gainY,
            out VisorMenuBendMap map)
        {
            map = default;
            if (!available)
                return VisorMenuBendMapKind.Unavailable;
            if (!IsFinite(centreX) || !IsFinite(centreY) || !IsFinite(gainX) || !IsFinite(gainY) || !(gainX > 0f) || !(gainY > 0f))
                return VisorMenuBendMapKind.Invalid;

            map = new VisorMenuBendMap(centreX, centreY, gainX, gainY);
            return VisorMenuBendMapKind.Good;
        }

        /// <summary>True when every value equals <paramref name="other"/>'s exactly: the same probes, so nothing drawn with it moved.</summary>
        internal bool SameAs(in VisorMenuBendMap other) =>
            CentreX == other.CentreX && CentreY == other.CentreY && GainX == other.GainX && GainY == other.GainY;

        /// <summary>The frame x of canvas x <paramref name="x"/>.</summary>
        internal float FrameX(float x) => VisorPlayerMenuPlace.CentreX + (x - CentreX) / GainX;

        /// <summary>The frame y (down) of canvas y <paramref name="y"/> (up).</summary>
        internal float FrameY(float y) => VisorPlayerMenuPlace.CentreY + (CentreY - y) / GainY;

        /// <summary>The canvas x of frame x <paramref name="frameX"/>.</summary>
        internal float CanvasX(float frameX) => CentreX + (frameX - VisorPlayerMenuPlace.CentreX) * GainX;

        /// <summary>The canvas y (up) of frame y <paramref name="frameY"/> (down).</summary>
        internal float CanvasY(float frameY) => CentreY - (frameY - VisorPlayerMenuPlace.CentreY) * GainY;

        /// <summary>The canvas y at which the flat canvas point (<paramref name="x"/>, <paramref name="y"/>) is drawn on the glass.</summary>
        internal float BendY(float x, float y) => CanvasY(VisorGlassBend.Y(FrameX(x), FrameY(y)));

        /// <summary>The flat canvas y of the point drawn at canvas (<paramref name="x"/>, <paramref name="y"/>): the inverse of <see cref="BendY"/> at that x.</summary>
        internal float UnbendY(float x, float y)
        {
            const float eye = VisorGlassBend.EyeY;
            float frameX = FrameX(x), drawn = FrameY(y);
            float flat = drawn < eye
                ? eye - (eye - drawn) * UnbendSpan / (eye - VisorGlassBend.Y(frameX, eye - UnbendSpan))
                : eye + (drawn - eye) * UnbendSpan / (VisorGlassBend.Y(frameX, eye + UnbendSpan) - eye);
            return CanvasY(flat);
        }

        /// <summary>Where the flat canvas point <paramref name="point"/> is drawn: x kept, y by <see cref="BendY"/>.</summary>
        internal Vector2 Bend(Vector2 point) => new Vector2(point.x, BendY(point.x, point.y));

        /// <summary>The flat canvas point drawn at <paramref name="point"/>: x kept, y by <see cref="UnbendY"/>.</summary>
        internal Vector2 Unbend(Vector2 point) => new Vector2(point.x, UnbendY(point.x, point.y));

        /// <summary>The canvas y of the eye line, which the bend keeps level: row 0.</summary>
        internal float EyeLineY => RowY(0);

        /// <summary>The canvas x of rim column <paramref name="index"/> (0 to <see cref="VisorFrameRim.Samples"/> - 1).</summary>
        internal float ColumnX(int index) => CanvasX(VisorFrameRim.SampleX(index));

        /// <summary>The canvas y of cut row <paramref name="row"/>: frame y <c>EyeY + RowStep row</c>, so canvas y falls as the row grows.</summary>
        internal float RowY(int row) => CanvasY(VisorGlassBend.EyeY + RowStep * row);

        /// <summary>
        /// The rim columns inside the canvas span (<paramref name="x0"/>, <paramref name="x1"/>) by more than <see cref="CutEpsilon"/>:
        /// indices <paramref name="first"/> to <paramref name="last"/>, ascending in x; none when <paramref name="last"/> is under
        /// <paramref name="first"/>.
        /// </summary>
        internal void Columns(float x0, float x1, out int first, out int last)
        {
            const int top = VisorFrameRim.Samples - 1;
            first = Index(Math.Floor(FrameX(x0) / VisorGlassBend.Step - 0.5), top);
            while (first <= top && ColumnX(first) <= x0 + CutEpsilon)
                first++;
            last = Index(Math.Ceiling(FrameX(x1) / VisorGlassBend.Step - 0.5), top);
            while (last >= 0 && ColumnX(last) >= x1 - CutEpsilon)
                last--;
        }

        /// <summary>
        /// The cut rows inside the canvas span (<paramref name="y0"/>, <paramref name="y1"/>), y0 below y1, by more than
        /// <see cref="CutEpsilon"/>: rows <paramref name="first"/> (the highest canvas y) to <paramref name="last"/> (the lowest); none when
        /// <paramref name="last"/> is under <paramref name="first"/>. Throws when the span holds more than <see cref="MaxRows"/> rows.
        /// </summary>
        internal void Rows(float y0, float y1, out int first, out int last)
        {
            double high = (FrameY(y1) - VisorGlassBend.EyeY) / RowStep, low = (FrameY(y0) - VisorGlassBend.EyeY) / RowStep;
            if (!(low - high <= MaxRows) || !(Math.Abs(high) <= int.MaxValue / 2) || !(Math.Abs(low) <= int.MaxValue / 2))
                throw new InvalidOperationException("menu bend: more than " + MaxRows + " cut rows in one span");

            first = (int)Math.Floor(high);
            while (first <= (int)Math.Ceiling(low) && RowY(first) >= y1 - CutEpsilon)
                first++;
            last = (int)Math.Ceiling(low);
            while (last >= first && RowY(last) <= y0 + CutEpsilon)
                last--;
        }

        // A rounded column index held inside [0, top]; NaN reads as 0.
        private static int Index(double value, int top) => value >= 0.0 ? value <= top ? (int)value : top : 0;

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
