namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>The lowest frame y the frame chat's ink may reach while something holds the chat's corner (the visor radar); NaN while nothing does.</summary>
    internal static class VisorChatCorner
    {
        internal static float Limit { get; private set; } = float.NaN;
        internal static void Hold(float limit) => Limit = limit;
        internal static void Release() => Limit = float.NaN;
    }
}
