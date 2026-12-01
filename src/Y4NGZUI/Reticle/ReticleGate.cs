namespace Y4NGZUI
{
    /// <summary>
    /// What the reticle's presence gate reads: the gameplay HUD gate's answer and the local player's state. Each term is
    /// read when the gate reaches it, so a closed gate costs only the terms up to the first that fails.
    /// </summary>
    internal interface IReticleGateSource
    {
        /// <summary><c>GameplayUiVisibility.IsVisible</c>: false for every term that hides the gameplay HUD.</summary>
        bool UiVisible { get; }

        bool Owner { get; }
        bool Controlled { get; }
        bool Local { get; }
        bool Dead { get; }
        bool MenuOpen { get; }
        bool TypingChat { get; }
        bool InTerminalMenu { get; }
        bool InSpecialMenu { get; }
    }

    /// <summary>Plain-data <see cref="IReticleGateSource"/>, so the gate runs off-engine.</summary>
    internal readonly struct ReticleGateInput : IReticleGateSource
    {
        public bool UiVisible { get; }
        public bool Owner { get; }
        public bool Controlled { get; }
        public bool Local { get; }
        public bool Dead { get; }
        public bool MenuOpen { get; }
        public bool TypingChat { get; }
        public bool InTerminalMenu { get; }
        public bool InSpecialMenu { get; }

        internal ReticleGateInput(bool uiVisible, bool owner, bool controlled, bool local, bool dead, bool menuOpen,
            bool typingChat, bool inTerminalMenu, bool inSpecialMenu)
        {
            UiVisible = uiVisible;
            Owner = owner;
            Controlled = controlled;
            Local = local;
            Dead = dead;
            MenuOpen = menuOpen;
            TypingChat = typingChat;
            InTerminalMenu = inTerminalMenu;
            InSpecialMenu = inSpecialMenu;
        }
    }

    /// <summary>
    /// The one gate every reticle element passes: the weapon's reticle, the interaction cue and the centre mark all
    /// draw only while it is open, and clear the moment it closes.
    /// </summary>
    internal static class ReticleGate
    {
        internal static bool Open<TSource>(in TSource source) where TSource : struct, IReticleGateSource =>
            source.UiVisible
            && source.Owner
            && source.Controlled
            && source.Local
            && !source.Dead
            && !source.MenuOpen
            && !source.TypingChat
            && !source.InTerminalMenu
            && !source.InSpecialMenu;
    }
}
