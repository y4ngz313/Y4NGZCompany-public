using GameNetcodeStuff;

namespace Y4NGZCore.Players
{
    /// <summary>
    /// A player in <c>StartOfRound.allPlayerScripts</c> by one of its two ids, which are different
    /// numbers once a second player joins. <c>actualClientId</c> is NGO's transport id (an RPC or
    /// named-message sender, <c>NetworkManager.LocalClientId</c>) and is searched for; the slot
    /// (<c>playerClientId</c>) is the index into the array. Neither checks whether the player is
    /// controlled or alive; the caller does.
    /// </summary>
    internal static class PlayerLookup
    {
        /// <summary>The first non-null player whose <c>actualClientId</c> is <paramref name="actualClientId"/>, or null.</summary>
        internal static PlayerControllerB ByActualClientId(ulong actualClientId)
        {
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null)
                return null;

            for (int i = 0; i < players.Length; i++)
            {
                PlayerControllerB player = players[i];
                if (player != null && player.actualClientId == actualClientId)
                    return player;
            }

            return null;
        }

        /// <summary>The entry at <paramref name="slot"/> as it stands (null or an unused slot included), or null when out of range.</summary>
        internal static PlayerControllerB BySlot(int slot)
        {
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null || slot < 0 || slot >= players.Length)
                return null;

            return players[slot];
        }
    }
}
