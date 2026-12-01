namespace Y4NGZUI
{
    /// <summary>
    /// R6-F (#1882): ours or vanilla's helmet condensation, not both, with one exception below. The fog and rain stages
    /// stamp the frame they drew. On a frame either is due to draw, the host's tick (after vanilla's HUD update, before
    /// the frame renders) plans the draw (<see cref="PlanDraw"/>) and, when the plan holds, <c>VisorCondensationPatch</c>
    /// sets the sprite's alpha to 0, so the sprite is hidden from the frame a stage first draws. While either drew this
    /// frame or the previous one, the patch also clears <c>increaseHelmetCondensation</c> before vanilla consumes it
    /// (<see cref="Request"/>) and sets the alpha to 0 after vanilla's update (<see cref="SpriteAlpha"/>). Updates
    /// hidden without a draw: a plan that does not draw hides exactly its own frame; directly after a stamp's one-update
    /// tail that makes two consecutive hidden updates without a draw, the most there can be, plus one for each stage
    /// reset in between (<see cref="ResetPlan"/> honours the next plan once). The exception: after such a broken plan
    /// nothing is hidden ahead until a stage really draws or the stages are reset (round reset, session reset,
    /// teardown), so that first draw can show with the sprite for its one frame. Nothing asks vanilla for condensation;
    /// the only writes are a cleared request and vanilla's own resting alpha, so nothing is stored and there is nothing
    /// to restore: once neither stage is selected the plan is not asked, the stamps go stale after the tail and vanilla
    /// behaves as vanilla. Client-local; engine-free, linked into the rows.
    /// </summary>
    internal static class VisorCondensationSuppression
    {
        private static bool _fogMarked;
        private static int _fogFrame;
        private static bool _rainMarked;
        private static int _rainFrame;
        private static bool _planMarked;
        private static int _planFrame;
        private static bool _planBroken;

        /// <summary>The fog stage drew its composite on <paramref name="frame"/>; a broken plan is cleared.</summary>
        internal static void MarkFogDrawn(int frame)
        {
            _fogFrame = frame;
            _fogMarked = true;
            _planBroken = false;
        }

        /// <summary>The rain stage drew its composite on <paramref name="frame"/>; a broken plan is cleared.</summary>
        internal static void MarkRainDrawn(int frame)
        {
            _rainFrame = frame;
            _rainMarked = true;
            _planBroken = false;
        }

        /// <summary>
        /// The host's tick, on a frame the fog or rain stage is due to draw: true when the sprite is to be hidden now,
        /// before <paramref name="frame"/> renders. A plan for another frame that neither stamp equals is broken; after
        /// one, false until a stage draws or the stages are reset (round reset, session reset, teardown). So a plan that
        /// does not draw hides exactly its own frame, which right after a stamp's tail makes two consecutive hidden
        /// updates without a draw, the most there can be, plus one for each stage reset in between. A repeat on the same
        /// frame gives the same answer unless a stage drew or the stages were reset in between (both clear the broken
        /// state). A plan is no stamp: <see cref="ShouldSuppress"/> ignores it.
        /// </summary>
        internal static bool PlanDraw(int frame)
        {
            if (_planMarked && _planFrame != frame && !Stamped(_planFrame))
                _planBroken = true;

            _planFrame = frame;
            _planMarked = true;
            return !_planBroken;
        }

        /// <summary>Either stamp equals <paramref name="frame"/> or the frame before it; an unset stamp never matches.</summary>
        internal static bool ShouldSuppress(int frame) =>
            Recent(_fogMarked, _fogFrame, frame) || Recent(_rainMarked, _rainFrame, frame);

        /// <summary>The request vanilla may consume this update: <paramref name="requested"/> unless suppressing.</summary>
        internal static bool Request(bool suppress, bool requested) => requested && !suppress;

        /// <summary>The sprite's alpha after vanilla's update: 0, vanilla's resting value, while suppressing.</summary>
        internal static float SpriteAlpha(bool suppress, float vanillaAlpha) => suppress ? 0f : vanillaAlpha;

        /// <summary>
        /// Only the plan unset: the stage resets (round reset, session reset), so a broken plan does not carry over. The
        /// stamps stay: each records a frame that was really drawn, the frame counter does not restart with a round, and
        /// a stamp expires by itself after one update (the tail); clearing it would only drop that tail and cost one more
        /// write when a stage keeps drawing through the reset.
        /// </summary>
        internal static void ResetPlan()
        {
            _planMarked = false;
            _planFrame = 0;
            _planBroken = false;
        }

        /// <summary>Both stamps and the plan unset (teardown).</summary>
        internal static void Reset()
        {
            _fogMarked = false;
            _fogFrame = 0;
            _rainMarked = false;
            _rainFrame = 0;
            ResetPlan();
        }

        // The age in long, so int.MinValue - 1 never wraps around to a stamp at int.MaxValue.
        private static bool Recent(bool marked, int stamp, int frame)
        {
            if (!marked)
                return false;

            long age = (long)frame - stamp;
            return age == 0L || age == 1L;
        }

        // Equality only, so a frame that wrapped around never matches a stamp.
        private static bool Stamped(int frame) =>
            (_fogMarked && _fogFrame == frame) || (_rainMarked && _rainFrame == frame);
    }
}
