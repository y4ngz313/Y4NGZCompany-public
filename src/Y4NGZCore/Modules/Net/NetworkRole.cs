using Unity.Netcode;

namespace Y4NGZCore.Modules.Net
{
    /// <summary>
    /// The local machine's netcode role, in the four forms the family's callers ask for. They differ
    /// only when no session is listening or there is no <see cref="NetworkManager"/>:
    /// <list type="table">
    /// <listheader><term>Method</term><description>host / client / not listening / no manager</description></listheader>
    /// <item><term><see cref="IsListeningServer"/></term><description>true / false / false / false</description></item>
    /// <item><term><see cref="IsServerFlagSet"/></term><description>true / false / <c>IsServer</c> / false</description></item>
    /// <item><term><see cref="IsServerOrNotListening"/></term><description>true / false / true / true</description></item>
    /// <item><term><see cref="IsServerOrNoManager"/></term><description>true / false / <c>IsServer</c> / true</description></item>
    /// </list>
    /// </summary>
    internal static class NetworkRole
    {
        /// <summary>The server of a listening session.</summary>
        internal static bool IsListeningServer()
        {
            NetworkManager manager = NetworkManager.Singleton;
            return manager != null && manager.IsListening && manager.IsServer;
        }

        /// <summary>The manager's server flag, whether or not its session is listening.</summary>
        internal static bool IsServerFlagSet()
        {
            NetworkManager manager = NetworkManager.Singleton;
            return manager != null && manager.IsServer;
        }

        /// <summary>
        /// The server of a listening session, or any process with no listening session at all
        /// (offline, a test harness, between lobbies).
        /// </summary>
        internal static bool IsServerOrNotListening()
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || !manager.IsListening)
                return true;
            return manager.IsServer;
        }

        /// <summary>The manager's server flag, or true for a process with no <see cref="NetworkManager"/> at all.</summary>
        internal static bool IsServerOrNoManager()
        {
            NetworkManager manager = NetworkManager.Singleton;
            return manager == null || manager.IsServer;
        }
    }
}
