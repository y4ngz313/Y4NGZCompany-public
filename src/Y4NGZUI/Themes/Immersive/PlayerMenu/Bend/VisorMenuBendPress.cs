using System;
using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// A drag patch's view of one call: the event's screen position (<c>PointerEventData.position</c>) and the flat point the
    /// drawn map unbends a screen point to (<see cref="VisorMenuBendMap.Unbend"/>). The patches implement it as a struct over the
    /// event, so <see cref="VisorMenuBendPress"/> reaches it without boxing.
    /// </summary>
    internal interface IVisorMenuBendPointer
    {
        Vector2 Position { get; set; }

        Vector2 Flat(Vector2 screen);
    }

    /// <summary>
    /// The per-call state of the three drag patches (<c>ScrollRect.OnBeginDrag</c>, <c>ScrollRect.OnDrag</c>,
    /// <c>Scrollbar.OnDrag</c>): Harmony's <c>__state</c>, a flag and the saved raw position, one per call, nested calls included.
    /// <para>
    /// <see cref="Prefix"/> has two branches and never skips the original. The press came from the bend's raycaster and its bend is
    /// <see cref="VisorMenuBendState.Bent"/>: the position becomes the unbent point, the swap being the last statement of its
    /// <c>try</c>, so a throw before it leaves nothing swapped; a throw is caught, raised as a fault (one log line at most), and the
    /// original runs with the raw position. Anything else, a press made before the bend ended included: nothing is read or
    /// written and the original runs untouched. <see cref="Finalizer"/> puts the raw position back when the flag is set, on every
    /// path, a throw of the original included, and returns the original's exception unchanged. Engine-free; allocates nothing
    /// on either branch.
    /// </para>
    /// </summary>
    internal struct VisorMenuBendPress
    {
        internal bool Swapped;
        internal Vector2 Saved;

        /// <param name="life">The bend of the raycaster that made the press (<c>pointerPressRaycast.module</c>); null when another made it.</param>
        /// <param name="pointer">The call's event.</param>
        internal static VisorMenuBendPress Prefix<TPointer>(VisorMenuBendLife life, ref TPointer pointer)
            where TPointer : struct, IVisorMenuBendPointer
        {
            VisorMenuBendPress press = default;
            if (life == null || !life.Bent)
                return press;
            try
            {
                Vector2 raw = pointer.Position;
                Vector2 flat = pointer.Flat(raw);
                press.Saved = raw;
                press.Swapped = true;
                pointer.Position = flat;
            }
            catch (Exception ex)
            {
                life.Fault("drag patch: " + ex.Message);
            }

            return press;
        }

        /// <summary>Puts the raw position back when <paramref name="press"/> swapped it; returns <paramref name="exception"/> unchanged.</summary>
        internal static Exception Finalizer<TPointer>(VisorMenuBendPress press, ref TPointer pointer, Exception exception)
            where TPointer : struct, IVisorMenuBendPointer
        {
            if (press.Swapped)
                pointer.Position = press.Saved;
            return exception;
        }
    }
}
