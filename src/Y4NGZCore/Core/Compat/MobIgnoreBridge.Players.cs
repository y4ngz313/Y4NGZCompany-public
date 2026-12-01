using GameNetcodeStuff;

namespace Y4NGZCompany.Core.Compat
{
    // The engine-typed half of the bridge. MobIgnoreBridge.cs stays BCL-only because the
    // engine-free regressions link it, and they have no PlayerControllerB.
    internal static partial class MobIgnoreBridge
    {
        /// <summary>
        /// True only for the player object the host has switched off
        /// (y4ngz313/Y4NGZPerformance#48). Y4NGZDebugTools' host dummies borrow the host's
        /// actualClientId, so they stay visible to every AI while the host is ignored; the
        /// id decides only on a DebugTools build without <c>IsIgnoredPlayer(object)</c>.
        /// </summary>
        internal static bool IsIgnored(PlayerControllerB player) =>
            player != null && IsIgnoredPlayer(player, player.actualClientId);
    }
}
