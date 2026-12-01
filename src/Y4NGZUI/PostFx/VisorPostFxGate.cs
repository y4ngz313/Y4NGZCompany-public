namespace Y4NGZUI
{
    /// <summary>
    /// #1789 (W5-F B1): whether the visor post-process pass runs this tick and how many stages it runs. Engine-free so
    /// the regression rows can link it without Unity.
    /// <para>
    /// The pass runs with Show Visor on and the first-person visor shown (<see cref="VisorRainModel.VisorShown"/>). An
    /// owner that hides the visor (the payload cart's third-person camera, the mainframe seat) switches the pass off
    /// the way Show Visor off does: no stage is read, prepared or drawn and none is reset, so each carries on from its
    /// own state when the visor is shown again (the Blood stage wipes itself after its read gap, as with Show Visor
    /// off). The visor counts only for an alive, controlled player, the order of <see cref="VisorRainModel.Gate"/>:
    /// dead or not controlled, the pass stays on and each stage's own rule takes the glass off.
    /// </para>
    /// </summary>
    internal static class VisorPostFxGate
    {
        /// <summary>
        /// Show Visor on and, for an alive and controlled player, the first-person visor shown. A dead or uncontrolled
        /// player keeps the pass whatever the visor says.
        /// </summary>
        internal static bool PassOn(bool hidesVisor, bool alive, bool controlled, bool visorShown) =>
            !hidesVisor && (!alive || !controlled || visorShown);

        /// <summary>The host reads the stages' <c>IsActive</c> only while the pass is on and has not faulted.</summary>
        internal static bool RunsStages(bool passOn, bool faulted) => passOn && !faulted;

        /// <summary>
        /// This tick's active stage count, writing their slots into <paramref name="order"/>: 0 unless
        /// <see cref="RunsStages"/>, whatever <paramref name="active"/> still holds from an earlier tick, else
        /// <see cref="VisorStageChain.Collect"/>. No allocation.
        /// </summary>
        internal static int ActiveCount(bool passOn, bool faulted, bool[] active, int[] order) =>
            RunsStages(passOn, faulted) ? VisorStageChain.Collect(active, order) : 0;
    }
}
