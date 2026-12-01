using System;
using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The bend raycaster's decision for one pointer position (<see cref="VisorMenuBendPoint.Decide"/>), as data: where the stock raycast
    /// runs and which of the results it adds to keep.
    /// </summary>
    internal readonly struct VisorMenuBendHit
    {
        /// <summary>The pointer's own position, canvas px; the raycaster puts it back on the event after the stock raycast.</summary>
        internal readonly Vector2 Pointer;

        /// <summary>Where the stock raycast runs: the unbent point on the drawn panel, else <see cref="Pointer"/> unchanged.</summary>
        internal readonly Vector2 Cast;

        /// <summary>True when the unbent point lies inside the panel's flat bound: the pointer is on the drawn panel.</summary>
        internal readonly bool OnPanel;

        internal VisorMenuBendHit(Vector2 pointer, Vector2 cast, bool onPanel)
        {
            Pointer = pointer;
            Cast = cast;
            OnPanel = onPanel;
        }

        /// <summary>
        /// Whether to keep one result the stock raycast added: a graphic outside the panel always; one under the panel only on the drawn
        /// panel and inside its flat clip at <see cref="Cast"/> (<paramref name="clip"/>; the masks are off while bent, so the stock raycast
        /// does not test them). Off the drawn panel what is kept is exactly the stock result for the pointer outside the panel.
        /// </summary>
        internal bool Keeps(bool underPanel, in VisorMenuClip clip) => !underPanel || (OnPanel && clip.Contains(Cast));
    }

    /// <summary>
    /// The player menu bend's point rule for hit tests, in canvas px (<see cref="VisorMenuBendMap"/>). With <c>p</c> the pointer and
    /// <c>q</c> its unbent point, <c>R</c> the flat bound of the panel's raycast targets (the panel's rect grown by every raycast target
    /// under it that pokes out, <see cref="Grow"/>): <c>q</c> inside <c>R</c> means <c>p</c> is on the drawn panel, so the raycast runs at
    /// <c>q</c>; otherwise it runs at <c>p</c> and drops the panel's results. The bend moves the panel's top up and its bottom down, never
    /// inward, so a used <c>q</c> lies between <c>p</c> and the eye line and is on screen whenever <c>p</c> is; outside the panel the unbend
    /// could leave the screen, where the stock raycaster rejects a point, so <c>p</c> stays. At Menu Scale 1.5 the drawn panel's corners
    /// cover the screen's top and bottom rows: a point there on the drawn panel unbends into <c>R</c>, one beside it keeps <c>p</c>.
    /// Engine-free; allocates nothing.
    /// </summary>
    internal static class VisorMenuBendPoint
    {
        /// <summary>The decision for pointer <paramref name="pointer"/> over a panel whose flat bound is <paramref name="bound"/>.</summary>
        internal static VisorMenuBendHit Decide(Vector2 pointer, in VisorMenuBendMap map, Rect bound)
        {
            Vector2 unbent = map.Unbend(pointer);
            bool onPanel = unbent.x >= bound.xMin && unbent.x < bound.xMax && unbent.y >= bound.yMin && unbent.y < bound.yMax;
            return new VisorMenuBendHit(pointer, onPanel ? unbent : pointer, onPanel);
        }

        /// <summary>The bound <paramref name="bound"/> grown to hold <paramref name="target"/>: the raycast bound's step per target.</summary>
        internal static Rect Grow(Rect bound, Rect target)
        {
            float xMin = Math.Min(bound.xMin, target.xMin), yMin = Math.Min(bound.yMin, target.yMin);
            return new Rect(xMin, yMin, Math.Max(bound.xMax, target.xMax) - xMin, Math.Max(bound.yMax, target.yMax) - yMin);
        }
    }
}
