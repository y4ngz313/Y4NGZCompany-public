using Unity.Netcode;

namespace Y4NGZCore.Modules.Net
{
    /// <summary>
    /// The family's named-message sends and sender check. Each send goes reliable and in order, and
    /// does nothing when there is no <see cref="NetworkManager"/> or messaging manager, or when this
    /// machine has the wrong role for that direction.
    /// </summary>
    internal static class NamedMessages
    {
        /// <summary>True when the message came from the server.</summary>
        internal static bool IsServerMessage(ulong senderClientId)
        {
            return senderClientId == NetworkManager.ServerClientId;
        }

        /// <summary>Server only: sends to every client.</summary>
        internal static void SendToAll(string messageName, FastBufferWriter writer)
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || manager.CustomMessagingManager == null || !manager.IsServer) return;
            manager.CustomMessagingManager.SendNamedMessageToAll(messageName, writer, NetworkDelivery.ReliableSequenced);
        }

        /// <summary>Client only: sends to the server.</summary>
        internal static void SendToServer(string messageName, FastBufferWriter writer)
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || manager.CustomMessagingManager == null || !manager.IsClient) return;
            manager.CustomMessagingManager.SendNamedMessage(messageName, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
        }

        /// <summary>Server only: sends to one client.</summary>
        internal static void SendToClient(string messageName, ulong targetClientId, FastBufferWriter writer)
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || manager.CustomMessagingManager == null || !manager.IsServer) return;
            manager.CustomMessagingManager.SendNamedMessage(messageName, targetClientId, writer, NetworkDelivery.ReliableSequenced);
        }
    }
}
