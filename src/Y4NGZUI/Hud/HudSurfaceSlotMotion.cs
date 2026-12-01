using System;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (H1): the one way a consumer plays a theme motion cue on its slot, once per vanilla
    /// trigger, never per frame.
    /// </summary>
    internal static class HudSurfaceSlotMotion
    {
        // One warning per surface for the session: a cue that throws once usually throws every time.
        private static readonly bool[] Warned = new bool[HudSurfaces.Count];

        /// <summary>
        /// Plays <paramref name="cue"/> on the slot's attachment and returns its length in seconds.
        /// 0 when the slot is null or unthemed, when the theme does not animate that cue, and when
        /// <see cref="HudSurfaceAttachment.Play"/> throws (logged once per surface): in each case the
        /// consumer keeps its own motion.
        /// </summary>
        internal static float PlayCue(this HudSurfaceSlot slot, HudMotionCue cue)
        {
            HudSurfaceAttachment attachment = slot?.Attachment;
            if (attachment == null)
                return 0f;

            try
            {
                float seconds = attachment.Play(cue);
                return seconds > 0f ? seconds : 0f;
            }
            catch (Exception ex)
            {
                int index = (int)slot.Surface;
                if (!Warned[index])
                {
                    Warned[index] = true;
                    UiPlugin.Log?.LogWarning(
                        $"[Y4NGZUI] HUD theme attachment for {slot.Surface} failed to play {cue}; keeping the consumer's motion: {ex.Message}");
                }
                return 0f;
            }
        }
    }
}
