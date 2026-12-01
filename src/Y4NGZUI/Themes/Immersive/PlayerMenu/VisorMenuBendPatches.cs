using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The menu bend's three drag patches: a prefix and a finalizer on <c>ScrollRect.OnBeginDrag</c>, <c>ScrollRect.OnDrag</c> and
    /// <c>Scrollbar.OnDrag</c>, under their own Harmony id, installed by the first attach (<see cref="Ensure"/>) and left installed for
    /// the process. A call whose press the bend's raycaster made while its bend is Bent runs at the unbent drag point and gets the
    /// raw point back after; every other call runs untouched (<see cref="VisorMenuBendPress"/>). The prefix never skips the original.
    /// They are installed on first use rather than with the plugin's patches, so a game that never bends the menu never patches.
    /// </summary>
    internal static class VisorMenuBendPatches
    {
        internal const string HarmonyId = "y4ngz.ui.menu-bend";

        private static Harmony _harmony;
        private static bool _installed;

        /// <summary>Installs the three patches once; when one fails, unpatches this id alone and throws (the attach's fault).</summary>
        internal static void Ensure()
        {
            if (_installed)
                return;

            if (_harmony == null)
                _harmony = new Harmony(HarmonyId);
            var prefix = new HarmonyMethod(typeof(VisorMenuBendPatches), nameof(Prefix));
            var finalizer = new HarmonyMethod(typeof(VisorMenuBendPatches), nameof(Finalizer));
            try
            {
                _harmony.Patch(AccessTools.Method(typeof(ScrollRect), nameof(ScrollRect.OnBeginDrag)), prefix: prefix, finalizer: finalizer);
                _harmony.Patch(AccessTools.Method(typeof(ScrollRect), nameof(ScrollRect.OnDrag)), prefix: prefix, finalizer: finalizer);
                _harmony.Patch(AccessTools.Method(typeof(Scrollbar), nameof(Scrollbar.OnDrag)), prefix: prefix, finalizer: finalizer);
            }
            catch
            {
                _harmony.UnpatchSelf();
                throw;
            }

            _installed = true;
        }

        private static void Prefix(PointerEventData eventData, out VisorMenuBendPress __state)
        {
            __state = default;
            using (VisorMenuBendMarkers.Patch.Auto())
            {
                VisorMenuBend bend = null;
                try
                {
                    if (eventData == null || !(eventData.pointerPressRaycast.module is VisorMenuBendRaycaster caster))
                        return;
                    bend = caster.Bend;
                    if (bend == null)
                        return;
                    var pointer = new Pointer(eventData, bend);
                    __state = VisorMenuBendPress.Prefix(bend.Life, ref pointer);
                }
                catch (Exception ex)
                {
                    // The original still runs, with the position the event holds.
                    bend?.Fault("drag patch: " + ex.Message);
                }
            }
        }

        private static Exception Finalizer(Exception __exception, PointerEventData eventData, VisorMenuBendPress __state)
        {
            if (!__state.Swapped || eventData == null)
                return __exception;
            var pointer = new Pointer(eventData, null);
            return VisorMenuBendPress.Finalizer(__state, ref pointer, __exception);
        }

        // The event as VisorMenuBendPress sees it, by value so the press state reaches it without boxing.
        private readonly struct Pointer : IVisorMenuBendPointer
        {
            private readonly PointerEventData _event;
            private readonly VisorMenuBend _bend;

            internal Pointer(PointerEventData eventData, VisorMenuBend bend)
            {
                _event = eventData;
                _bend = bend;
            }

            public Vector2 Position
            {
                get => _event.position;
                set => _event.position = value;
            }

            public Vector2 Flat(Vector2 screen) => _bend.Unbend(screen);
        }
    }
}
