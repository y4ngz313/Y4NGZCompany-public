using System;

namespace Y4NGZUI
{
    /// <summary>
    /// R6-F (#1882): the visor post-process stage resets, engine-free. The round reset (revive, ship leave) clears the
    /// condensation plan and resets every stage; the session reset (disconnect) runs the round reset, then releases what
    /// the host holds for the session. <see cref="VisorPostFxHost"/> and the regression rows both run these, so either
    /// one no longer clearing the plan fails a row; no row runs the host's calls into them or the Harmony postfixes.
    /// </summary>
    internal static class VisorStageResets
    {
        /// <summary>
        /// The round reset (revive, ship leave): the plan first, so it is clear even when the reset ends early, then
        /// stages 0 to <paramref name="stageCount"/> - 1 in order. A stage reset that throws goes to
        /// <paramref name="onFailed"/> and the rest still run; an exception from <paramref name="onFailed"/> propagates.
        /// </summary>
        internal static void Round(int stageCount, Action<int> resetStage, Action<int, Exception> onFailed)
        {
            // R6-F (#1882): a broken condensation plan does not carry into the next round or lobby; the stamps expire by themselves.
            VisorCondensationSuppression.ResetPlan();
            for (int i = 0; i < stageCount; i++)
            {
                try
                {
                    resetStage(i);
                }
                catch (Exception e)
                {
                    onFailed(i, e);
                }
            }
        }

        /// <summary>
        /// The session reset (disconnect): the round reset, then <paramref name="release"/>, whose exceptions propagate.
        /// </summary>
        internal static void Session(int stageCount, Action<int> resetStage, Action<int, Exception> onFailed, Action release)
        {
            Round(stageCount, resetStage, onFailed);
            release();
        }
    }
}
