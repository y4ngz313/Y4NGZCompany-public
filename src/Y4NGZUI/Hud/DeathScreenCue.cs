using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// The death cue: <see cref="HudSound.DeathCue"/> once on its own voice (<see cref="HudVoice.Death"/>, which death does
    /// not stop) at the local player's own confirmed death, the <c>KillPlayer</c> call the prefix found to be the local
    /// player's live call on its owner (<see cref="DeathScreenTrigger.Arms"/>) with the player dead after it, under Hairline
    /// or Immersive, whether or not the theme draws a death screen. It stops at the revive (a round's reset) and on leaving
    /// a lobby; the ship leaving does not stop it, as the last living player's death sends the ship off within the cue.
    /// Engine-free; a spectated player's death never arms the prefix.
    /// </summary>
    internal static class DeathScreenCue
    {
        /// <summary>Whether the <paramref name="active"/> theme has the cue: Hairline and Immersive, not Vanilla.</summary>
        internal static bool Themed(HudTheme active) => active == HudTheme.Hairline || active == HudTheme.Immersive;

        /// <summary>Plays the cue for a call the prefix armed (<paramref name="arm"/>) whose player is dead after it under a themed HUD; true when it plays.</summary>
        internal static bool Play(IHudSoundOut output, DeathScreenArm arm, bool isDeadAfter, HudTheme active) =>
            arm != DeathScreenArm.None && isDeadAfter && Themed(active) && output.Play(HudVoice.Death, HudSound.DeathCue, false);

        /// <summary>Stops the cue at once.</summary>
        internal static void Stop(IHudSoundOut output) => output.Stop(HudVoice.Death);
    }
}
