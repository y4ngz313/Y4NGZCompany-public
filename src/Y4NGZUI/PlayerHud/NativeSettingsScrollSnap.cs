using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 M1: a scrolling HUD settings page rests only on the planner's page tops (<c>ScrollStops</c>),
    /// so a viewport edge never cuts a row. The offset is the content's distance below its top in
    /// page-content units: <c>anchoredPosition.y</c> is in viewport units, the content's local scale
    /// converts. Nothing moves while the page does not scroll (its ScrollRect is disabled).
    /// </summary>
    internal static class NativeSettingsScrollSnap
    {
        internal static void Snap(ScrollRect scroll, IReadOnlyList<float> stops) => MoveTo(scroll, stops, 0);

        internal static void Step(ScrollRect scroll, IReadOnlyList<float> stops, int direction)
            => MoveTo(scroll, stops, direction);

        // direction 0 snaps to the nearest stop; otherwise steps one stop that way (+1 down, -1 up).
        private static void MoveTo(ScrollRect scroll, IReadOnlyList<float> stops, int direction)
        {
            if (scroll == null || !scroll.enabled || scroll.content == null || stops == null || stops.Count == 0)
                return;
            RectTransform content = scroll.content;
            float scale = Mathf.Max(0.001f, Mathf.Abs(content.localScale.y));
            float offset = content.anchoredPosition.y / scale;
            float stop = direction == 0
                ? NativeSettingsLayout.SnapScrollOffset(stops, offset)
                : NativeSettingsLayout.StepScrollOffset(stops, offset, direction);
            scroll.StopMovement();
            content.anchoredPosition = new Vector2(0f, stop * scale);
        }
    }

    /// <summary>On the page viewport: the wheel steps one page; a content drag snaps on release.</summary>
    internal sealed class NativeSettingsViewportSnap : MonoBehaviour, IScrollHandler, IEndDragHandler
    {
        internal ScrollRect Scroll;
        internal IReadOnlyList<float> Stops;

        public void OnScroll(PointerEventData data)
        {
            if (data.scrollDelta.y == 0f)
                return;
            // Wheel down (negative delta) pages down: the content offset grows.
            NativeSettingsScrollSnap.Step(Scroll, Stops, data.scrollDelta.y < 0f ? 1 : -1);
        }

        public void OnEndDrag(PointerEventData data) => NativeSettingsScrollSnap.Snap(Scroll, Stops);
    }

    /// <summary>On the page scrollbar: a handle drag or a track click snaps on release.</summary>
    internal sealed class NativeSettingsScrollbarSnap : MonoBehaviour, IPointerUpHandler, IEndDragHandler
    {
        internal ScrollRect Scroll;
        internal IReadOnlyList<float> Stops;

        public void OnPointerUp(PointerEventData data) => NativeSettingsScrollSnap.Snap(Scroll, Stops);

        public void OnEndDrag(PointerEventData data) => NativeSettingsScrollSnap.Snap(Scroll, Stops);
    }
}
