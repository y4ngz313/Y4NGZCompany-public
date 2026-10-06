using System;
using UnityEngine;

namespace Y4NGZCore.Modules.Hud
{
    /// <summary>
    /// The shared gameplay-HUD offset and its two change channels, published by whoever animates
    /// the HUD, read by whoever anchors a surface to it.
    ///
    /// <para><b>Why this exists (#731).</b> Y4NGZUI owns the motion publisher
    /// (<c>Y4NGZUI.GameplayHudMotion</c>) and Contracted's contract card follows its offset.
    /// Y4NGZUI is an optional companion, so Contracted may not compile against it; this is the
    /// neutral read side in the assembly both already reference, the same shape as
    /// <see cref="TerminalUseSignal"/>.</para>
    ///
    /// <para><b>Two channels, on purpose.</b> <see cref="MotionSampled"/> carries the offset and
    /// is raised only when it actually moved, so a subscriber that only follows the offset pays
    /// nothing for a no-op sample. <see cref="LayoutChanged"/> carries no value: it means
    /// "re-derive your anchors" after a resolution, safe-area or scene change. The publisher
    /// decides which to raise; this type never infers one from the other.</para>
    ///
    /// <para><b>No publisher:</b> <see cref="CurrentOffset"/> is <see cref="Vector2.zero"/> and
    /// nothing is raised — a HUD nobody animates sits at rest. <b>No subscriber:</b> publishing
    /// is a cheap no-op.</para>
    ///
    /// <para>Client-local presentation. Nothing here replicates.</para>
    /// </summary>
    public static class GameplayHudMotionSignal
    {
        /// <summary>The offset the shared HUD currently sits at. Zero until anything publishes.</summary>
        public static Vector2 CurrentOffset { get; private set; }

        /// <summary>Raised with the new offset whenever the publisher reports that it moved.</summary>
        public static event Action<Vector2> MotionSampled;

        /// <summary>Raised whenever the publisher reports that the HUD layout itself changed.</summary>
        public static event Action LayoutChanged;

        /// <summary>
        /// Publishes a new offset. The publisher has already decided this is a real move, so it
        /// is stored and raised unconditionally. A throwing subscriber is contained.
        /// </summary>
        public static void PublishOffset(Vector2 offset)
        {
            CurrentOffset = offset;

            Action<Vector2> handlers = MotionSampled;
            if (handlers == null)
                return;

            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try
                {
                    ((Action<Vector2>)callback)(offset);
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.WarnOnce(
                        "hud.gameplayHudMotionSignal.motion",
                        $"[GameplayHudMotionSignal] A motion subscriber threw: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }

        /// <summary>Publishes a layout change. A throwing subscriber is contained.</summary>
        public static void PublishLayoutChanged()
        {
            Action handlers = LayoutChanged;
            if (handlers == null)
                return;

            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try
                {
                    ((Action)callback)();
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.WarnOnce(
                        "hud.gameplayHudMotionSignal.layout",
                        $"[GameplayHudMotionSignal] A layout subscriber threw: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// Publisher teardown. Returns the offset to rest without raising: the HUD it described
        /// no longer exists and the publisher's own shutdown has already told its listeners.
        /// Subscribers are kept; they belong to the reading plugins.
        /// </summary>
        public static void Reset()
        {
            CurrentOffset = Vector2.zero;
        }

        /// <summary>
        /// Forgets the offset and every subscriber. For off-engine regression harnesses; the
        /// shipped runtime never calls it.
        /// </summary>
        public static void ResetForTests()
        {
            CurrentOffset = Vector2.zero;
            MotionSampled = null;
            LayoutChanged = null;
        }
    }
}
