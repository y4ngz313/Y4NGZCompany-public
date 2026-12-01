using System;

namespace Y4NGZUI
{
    /// <summary>One of the three colour buffers a visor post-process step reads or writes.</summary>
    internal enum VisorChainBuffer
    {
        /// <summary><c>_VisorFrame</c>: the fixed-size copy of the camera colour taken before the first stage.</summary>
        Frame = 0,

        /// <summary><c>_VisorFrameB</c>: the second fixed-size buffer, allocated only while two or more stages are active.</summary>
        FrameB = 1,

        /// <summary>The camera colour buffer; only ever the last step's destination.</summary>
        Camera = 2,
    }

    /// <summary>
    /// The visor post-process stage order and its ping-pong plan. Engine-free so the regression rows can link it without
    /// Unity.
    /// <para>
    /// The stages run in the fixed order Glass, Rain, Crack, Blood, Fog, Debug, skipping every inactive one: the glass
    /// bends and lights the clean scene, the marks on it composite over that unbent, and the debug view comes last. With
    /// none active nothing is copied or drawn. Otherwise the camera colour is copied once into <c>_VisorFrame</c>, then
    /// step i reads <c>_VisorFrame</c> when i is even and <c>_VisorFrameB</c> when it is odd, and writes the other
    /// one, except the last step, which writes the camera colour buffer. So every stage source is a fixed-size
    /// Texture2D (the camera buffer is a texture array on D3D11, Vulkan and Metal and is never a source), the chain
    /// always ends on the camera, and the cost is one copy plus one draw per active stage.
    /// </para>
    /// </summary>
    internal static class VisorStageChain
    {
        internal const int Glass = 0;
        internal const int Rain = 1;
        internal const int Crack = 2;
        internal const int Blood = 3;
        internal const int Fog = 4;
        internal const int Debug = 5;

        /// <summary>Number of stage slots.</summary>
        internal const int StageCount = 6;

        /// <summary>The stage names in run order; index i is the slot of the constant with that value.</summary>
        internal static readonly string[] StageNames = { "Glass", "Rain", "Crack", "Blood", "Fog", "Debug" };

        /// <summary>
        /// Writes the indices of the active stages into <paramref name="order"/> in run order and returns how many
        /// there are. Reads at most <see cref="StageCount"/> flags and never writes past either array. No allocation.
        /// </summary>
        internal static int Collect(bool[] active, int[] order)
        {
            if (active == null || order == null)
                return 0;

            int slots = Math.Min(StageCount, active.Length);
            int count = 0;
            for (int i = 0; i < slots && count < order.Length; i++)
            {
                if (active[i])
                    order[count++] = i;
            }

            return count;
        }

        /// <summary>Fullscreen draws per frame for <paramref name="activeCount"/> active stages: 0 when none, else the copy plus one per stage.</summary>
        internal static int BlitCount(int activeCount) => activeCount <= 0 ? 0 : 1 + activeCount;

        /// <summary>True when the plan uses <see cref="VisorChainBuffer.FrameB"/>: two or more active stages.</summary>
        internal static bool NeedsSecondFrame(int activeCount) => activeCount >= 2;

        /// <summary>
        /// The source and destination of step <paramref name="step"/> (0-based) out of <paramref name="activeCount"/>.
        /// The source is <see cref="VisorChainBuffer.Frame"/> on even steps and <see cref="VisorChainBuffer.FrameB"/>
        /// on odd ones; the destination is the other one, or <see cref="VisorChainBuffer.Camera"/> on the last step.
        /// </summary>
        internal static void Step(int step, int activeCount, out VisorChainBuffer source, out VisorChainBuffer destination)
        {
            if (step < 0 || step >= activeCount)
                throw new ArgumentOutOfRangeException(nameof(step), step, $"step must be in [0, {activeCount}).");

            bool even = (step & 1) == 0;
            source = even ? VisorChainBuffer.Frame : VisorChainBuffer.FrameB;
            if (step == activeCount - 1)
                destination = VisorChainBuffer.Camera;
            else
                destination = even ? VisorChainBuffer.FrameB : VisorChainBuffer.Frame;
        }
    }
}
