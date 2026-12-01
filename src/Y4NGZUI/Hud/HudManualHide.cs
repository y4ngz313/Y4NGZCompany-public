using UnityEngine.InputSystem;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R2b): one frame of the game as the Hide HUD key sees it. <see cref="HudHideHolds"/> fills it from vanilla's
    /// state (<see cref="HudManualHideKey.Read"/>); every rule that reads it is in <see cref="HudManualHide"/>.
    /// </summary>
    internal struct HudManualHideInput
    {
        /// <summary><c>[Hide HUD] Hotkey</c>; <see cref="Key.None"/> turns the key off.</summary>
        internal Key Key;

        /// <summary>The key went down this frame.</summary>
        internal bool KeyPressed;

        /// <summary>Alt, Ctrl or Shift is held (Alt+F10 is NVIDIA's save-replay key).</summary>
        internal bool ModifierHeld;

        /// <summary><c>HUDManager.Instance</c> exists.</summary>
        internal bool HudPresent;

        /// <summary>
        /// The HUD the hold was turned on for is destroyed or is no longer <c>HUDManager.Instance</c>, or its stock
        /// container (<c>HUDContainer</c>) is destroyed or rewired (<see cref="HudManualHideHold.Replaced"/>, which
        /// <see cref="HudHideHolds"/> sets after the read); false while off.
        /// </summary>
        internal bool HudReplaced;

        /// <summary><c>StartOfRound.Instance</c> exists.</summary>
        internal bool RoundPresent;

        /// <summary>The local player exists.</summary>
        internal bool PlayerPresent;

        /// <summary>The local player's <c>isPlayerDead</c>.</summary>
        internal bool PlayerDead;

        /// <summary>The local player's <c>isTypingChat</c>.</summary>
        internal bool TypingChat;

        /// <summary>The local player's <c>inTerminalMenu</c>.</summary>
        internal bool InTerminal;

        /// <summary>The local player's <c>quickMenuManager.isMenuOpen</c>.</summary>
        internal bool QuickMenuOpen;

        /// <summary>The local player's <c>inSpecialMenu</c>.</summary>
        internal bool InSpecialMenu;

        /// <summary>A <c>TMP_InputField</c> or <c>InputField</c> is, or is the parent of, the selected object.</summary>
        internal bool TextFieldSelected;

        /// <summary>
        /// <see cref="HudManualHide.Busy"/> held on the previous tick. Vanilla's input callbacks run before the tick, so
        /// a key that closed the terminal, chat or a menu this frame (Escape, from a hand-edited cfg) finds this tick's
        /// guards already clear while the key still reads as pressed: that press was the menu's, never the toggle's.
        /// </summary>
        internal bool BusyLastTick;
    }

    /// <summary>#1882 (R2b): what one tick does with the Hide HUD key's hold (<see cref="HudManualHideHold"/>).</summary>
    internal enum HudManualHideStep
    {
        /// <summary>Off, and it stays off.</summary>
        None,

        /// <summary>On, and it stays on: every claim is re-asserted.</summary>
        Keep,

        /// <summary>A press turns it on, over <see cref="GameplayUiTransitionFade.ManualHideSeconds"/>.</summary>
        TurnOn,

        /// <summary>A press turns it off, over <see cref="GameplayUiTransitionFade.ManualHideSeconds"/>.</summary>
        TurnOff,

        /// <summary>The HUD, the round or the local player's life ended under it: off at once.</summary>
        Release,
    }

    /// <summary>
    /// #1882 (R2b): the Hide HUD key's rules, a local toggle that is never networked. A press toggles only when every
    /// guard in <see cref="Allows"/> holds; the hold ends at once when the HUD or the round goes, the HUD is replaced or
    /// the local player dies. While on, the gameplay gate names <see cref="GameplayUiHideReason.ManualHide"/> in both of
    /// its channels (<see cref="GateReason"/>). Plain C#.
    /// </summary>
    internal static class HudManualHide
    {
        /// <summary>
        /// True when this frame's press toggles the key's hold: a key is set and went down, no Alt, Ctrl or Shift is
        /// held, the HUD, the round and a living local player exist, and the player was not busy (<see cref="Busy"/>)
        /// on this tick or the previous one.
        /// </summary>
        internal static bool Allows(in HudManualHideInput input) =>
            input.Key != Key.None
            && input.KeyPressed
            && !input.ModifierHeld
            && input.HudPresent
            && input.RoundPresent
            && input.PlayerPresent
            && !input.PlayerDead
            && !Busy(input)
            && !input.BusyLastTick;

        /// <summary>
        /// The player is typing in chat, in the terminal, in the quick menu, in a special menu or in a selected text
        /// field; the caller keeps it for the next tick's <see cref="HudManualHideInput.BusyLastTick"/>.
        /// </summary>
        internal static bool Busy(in HudManualHideInput input) =>
            input.TypingChat
            || input.InTerminal
            || input.QuickMenuOpen
            || input.InSpecialMenu
            || input.TextFieldSelected;

        /// <summary>
        /// One tick for a hold that is <paramref name="on"/> or off. A hold whose HUD or round is gone, whose HUD was
        /// replaced (<see cref="HudManualHideInput.HudReplaced"/>) or whose local player is dead (the backstop to the
        /// death's own release) ends at once; otherwise an allowed press flips it, and a hold whose key was set to None
        /// since turns off as a press would, as no key could turn it off any more. Off without a press holds nothing, the
        /// main menu included.
        /// </summary>
        internal static HudManualHideStep Step(bool on, in HudManualHideInput input)
        {
            if (on && (!input.HudPresent || input.HudReplaced || !input.RoundPresent || input.PlayerDead))
                return HudManualHideStep.Release;
            if (on && input.Key == Key.None)
                return HudManualHideStep.TurnOff;
            if (Allows(input))
                return on ? HudManualHideStep.TurnOff : HudManualHideStep.TurnOn;
            return on ? HudManualHideStep.Keep : HudManualHideStep.None;
        }

        /// <summary>
        /// A <c>PlayerControllerB.KillPlayer</c> call ends a hold that is <paramref name="on"/> only when the player it
        /// ran for is the local player and is now dead; another player's death changes nothing here.
        /// </summary>
        internal static bool KillReleases(bool on, bool killedIsLocal, bool killedIsDead) =>
            on && killedIsLocal && killedIsDead;

        /// <summary>
        /// The gate's last terms, as <see cref="GameplayUiVisibility"/> checks them after every other term, for the
        /// overlay and the under-pause channel alike: the key's hold, then the insanity HUD dropout's gone phase, then the
        /// landing/takeoff window. The key comes first, so the planet card layer, which shows through the landing/takeoff
        /// window, hides while the key holds; the dropout comes before the window for the same reason.
        /// </summary>
        internal static GameplayUiHideReason GateReason(bool manualHide, bool shipTransit, bool insanityDropout = false) =>
            manualHide ? GameplayUiHideReason.ManualHide
            : insanityDropout ? GameplayUiHideReason.InsanityDropout
            : shipTransit ? GameplayUiHideReason.ShipTransit
            : GameplayUiHideReason.None;
    }
}
