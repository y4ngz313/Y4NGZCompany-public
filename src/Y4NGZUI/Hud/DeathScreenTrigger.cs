namespace Y4NGZUI
{
    /// <summary>What the <c>KillPlayer</c> prefix armed for one call.</summary>
    internal enum DeathScreenArm
    {
        /// <summary>Not the local player's own live call on its owner: nothing.</summary>
        None = 0,
        /// <summary>That call: the death cue (<see cref="DeathScreenCue"/>); the screen not, Y4NGZUI not owning it.</summary>
        Cue,
        /// <summary>That call, with the screen armed and the held items staged too.</summary>
        CueAndScreen,
    }

    /// <summary>
    /// When the death screen and the death cue start, from what the <c>KillPlayer</c> patch reads on the dying player. There
    /// is no server check: the same local rule runs on the host and on every client. Engine-free.
    /// </summary>
    internal static class DeathScreenTrigger
    {
        /// <summary>A <c>KillPlayer</c> call arms only for the local player, on its owner, while it is alive.</summary>
        internal static bool Arms(bool isLocal, bool isOwner, bool isDead) => isLocal && isOwner && !isDead;

        /// <summary>An armed call plays the screen only when the player is dead after it; otherwise the death was refused.</summary>
        internal static bool Plays(bool armed, bool isDeadAfter) => armed && isDeadAfter;
    }
}
