using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Y4NGZUI
{
    /// <summary>
    /// #1789 (W5-A): one stage of the visor post-process on the local player's gameplay camera
    /// (<see cref="VisorPostFxHost"/>). Stages run in the fixed order of <see cref="VisorStageChain"/>; an inactive
    /// stage costs nothing, not even a copy.
    /// <para>
    /// <see cref="Render"/> reads <c>source</c> and must fill all of <c>destination</c> (the next stage, or the
    /// camera, sees only what it wrote). <c>source</c> is always a fixed-size Texture2D at the camera's actual pixel
    /// size, so its UV scale is (1, 1); <c>destination</c> is the other ping-pong buffer or, for the last active stage,
    /// the camera colour buffer. Draw with <c>HDUtils.DrawFullScreen(ctx.cmd, material, destination, block, pass)</c>,
    /// which binds the destination with its own viewport. A stage that samples a scaled handle (the camera's own
    /// buffers) takes its UV scale from <see cref="VisorPostFxPass.UvScale"/>.
    /// </para>
    /// </summary>
    internal interface IVisorStage
    {
        /// <summary>The stage's slot name in <see cref="VisorStageChain.StageNames"/>.</summary>
        string Name { get; }

        /// <summary>Settings row on, content present, player alive and controlled. Read once per tick by the host.</summary>
        bool IsActive { get; }

        /// <summary>Simulation upload and RT upkeep for this frame, before any stage renders; never reads the camera.</summary>
        void Prepare(CommandBuffer cmd, in VisorFrameInfo frame);

        /// <summary>Reads <paramref name="source"/>, fills <paramref name="destination"/>.</summary>
        void Render(CustomPassContext ctx, RTHandle source, RTHandle destination, in VisorFrameInfo frame);

        /// <summary>Round end, revive, disconnect, row off: drop everything that belongs to the moment.</summary>
        void Reset();

        /// <summary>Teardown 450, before <c>VisorAssets.Unload</c>: release every material, RT and buffer the stage owns.</summary>
        void Dispose();
    }
}
