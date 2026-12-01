namespace Y4NGZUI
{
    /// <summary>
    /// #1523 C2: vanilla's terminal pings on the chat are not chat activity. Terminal.BeginUsingTerminal pings the chat
    /// to 0.35 in its own call and FadeUIElement lands the 0.13 endpoint a frame later, the local player's
    /// inTerminalMenu already true for both (Terminal.cs:1591); Terminal.QuitTerminal pings it to 1 in its own call,
    /// inTerminalMenu already false (Terminal.cs:1681). Counted as activity, they woke a Fade or Hide chat on every
    /// terminal visit and a Minimal one on every quit. A chat write is the terminal's while a Begin or Quit call runs
    /// (<see cref="Enter"/> to <see cref="Exit"/>, from TerminalChatPingPatches) or, below 1, while the local player sits
    /// at the terminal (the endpoint). A message received at the terminal still counts: AddChatMessage's ping starts at
    /// 1 outside both calls, as do a submit, the input opening and a cancel. Client-local, engine-free and
    /// allocation-free.
    /// </summary>
    internal static class TerminalChatPing
    {
        // Begin and Quit calls running; a depth, so the Quit that a failed Begin calls cannot close Begin's window.
        private static int _depth;

        /// <summary>A Begin or Quit call starts.</summary>
        internal static void Enter() => _depth++;

        /// <summary>A Begin or Quit call ended, however it ended. One without its <see cref="Enter"/> does nothing.</summary>
        internal static void Exit()
        {
            if (_depth > 0)
                _depth--;
        }

        /// <summary>A new HUD, a session reset or the teardown: no call is running.</summary>
        internal static void Reset() => _depth = 0;

        /// <summary>
        /// Whether a chat write of <paramref name="alpha"/> is the terminal's own ping: inside a Begin or Quit call, or
        /// below 1 while the local player is at the terminal (<paramref name="atTerminal"/>).
        /// </summary>
        internal static bool Owns(float alpha, bool atTerminal) => _depth > 0 || (atTerminal && alpha < 1f);

        /// <summary>
        /// Vanilla wrote <paramref name="alpha"/> to the chat's target. It lands through the idle fade either way; only
        /// a write the terminal does not own is activity, for the idle fade and for Minimal. Returns the value the live
        /// field and any hand-back take.
        /// </summary>
        internal static float NoteChatWrite(HUDElement chat, float alpha, bool atTerminal)
        {
            bool activity = !Owns(alpha, atTerminal);
            float effective = HudIdleFade.NoteWrite(chat, alpha, activity);
            if (activity)
                ChatMinimal.NoteVanillaWrite(alpha);
            return effective;
        }
    }
}
