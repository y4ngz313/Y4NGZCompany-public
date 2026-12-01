using System;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (N1): the rules that lift Hairline's chat above the Command Net minimap while the map shows. Engine-free:
    /// floats in the chat layer's parent-local units, so the rows drive it without a canvas.
    /// <c>ChatCoverage</c> measures the two rects and writes the layer in the game.
    /// </summary>
    internal static class ChatMinimapLift
    {
        /// <summary>The gap the chat keeps above the minimap's top edge, in 1080p pixels.</summary>
        internal const float ChatLiftGapPx = 10f;

        /// <summary>How long the chat takes to rise above the map and to drop back, in seconds.</summary>
        internal const float ChatLiftSeconds = 0.22f;

        /// <summary>A new target closer than this to the running one does not restart the tween (local units).</summary>
        internal const float RetargetEpsilon = 0.01f;

        /// <summary>A layer value within this of the last one written is still ours; a rect write needs more (local units).</summary>
        internal const float WriteEpsilon = 0.01f;

        /// <summary>
        /// Whether the lift runs: only for a chat Y4NGZUI owns and a theme draws as Core's chat prefab
        /// (<see cref="HudChatPrefabAttachment"/>, Hairline). The stock chat is not owned, and any other chat view (the
        /// Immersive frame chat) keeps its own place.
        /// </summary>
        internal static bool Engages(bool y4ngzUiOwnsChat, object attachment) =>
            y4ngzUiOwnsChat && attachment is HudChatPrefabAttachment;

        /// <summary>
        /// The offset the chat layer rises by: the minimap's top plus the gap, less where the chat's bottom rests without
        /// the lift. 0 unless the lift is engaged and the map is attached and active; never negative; a non-finite
        /// measure counts as 0. Every length is in the chat layer's parent-local units.
        /// </summary>
        internal static float Target(
            bool engaged, bool minimapAttached, bool minimapActive,
            float minimapTop, float gap, float chatBottomRest)
        {
            if (!engaged || !minimapAttached || !minimapActive)
                return 0f;

            float lift = minimapTop + gap - chatBottomRest;
            if (float.IsNaN(lift) || float.IsInfinity(lift) || !(lift > 0f))
                return 0f;
            return lift;
        }

        /// <summary>
        /// The layer's y without this lift. While the value still is the one last written, our share
        /// (<paramref name="appliedLift"/>) comes off it. Any other value means another writer replaced it: that is the
        /// new baseline and our share is 0. The lift adds to whatever else offsets the rect and never replaces it.
        /// </summary>
        internal static float Baseline(float currentY, float lastWrittenY, float appliedLift, bool hasWritten) =>
            hasWritten && Math.Abs(currentY - lastWrittenY) <= WriteEpsilon
                ? currentY - appliedLift
                : currentY;
    }

    /// <summary>
    /// #1523 (N1): the chat lift's tween. One instance, reused. A retarget starts from the value now, so a mid-tween
    /// retarget never jumps; the curve is out-cubic, monotonic and never passes its end.
    /// </summary>
    internal sealed class ChatLiftTween
    {
        private float _from;
        private float _elapsed;

        /// <summary>The offset now.</summary>
        internal float Value { get; private set; }

        /// <summary>The offset the tween runs to.</summary>
        internal float Target { get; private set; }

        /// <summary>
        /// Runs to <paramref name="target"/> from <see cref="Value"/>. A target within
        /// <see cref="ChatMinimapLift.RetargetEpsilon"/> of the running one (or NaN) changes nothing.
        /// </summary>
        internal void Retarget(float target)
        {
            if (!(Math.Abs(target - Target) > ChatMinimapLift.RetargetEpsilon))
                return;

            _from = Value;
            Target = target;
            _elapsed = 0f;
        }

        /// <summary>
        /// Advances by <paramref name="deltaSeconds"/> (a negative or NaN step counts as 0) and returns the new
        /// <see cref="Value"/>: exactly <see cref="Target"/> once <see cref="ChatMinimapLift.ChatLiftSeconds"/> have passed.
        /// </summary>
        internal float Step(float deltaSeconds)
        {
            if (deltaSeconds > 0f)
                _elapsed += deltaSeconds;

            float t = HudEasing.Evaluate(HudEase.OutCubic, _elapsed / ChatMinimapLift.ChatLiftSeconds);
            Value = _elapsed >= ChatMinimapLift.ChatLiftSeconds ? Target : _from + (Target - _from) * t;
            return Value;
        }

        /// <summary>Back to rest: value, target and the running tween all 0.</summary>
        internal void Reset()
        {
            _from = 0f;
            _elapsed = 0f;
            Value = 0f;
            Target = 0f;
        }
    }
}
