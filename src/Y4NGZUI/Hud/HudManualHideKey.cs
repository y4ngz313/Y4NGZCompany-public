using GameNetcodeStuff;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R2b): the game side of the Hide HUD key. Reads <c>[Hide HUD] Hotkey</c>'s key and vanilla's state into one
    /// <see cref="HudManualHideInput"/> for <see cref="HudManualHide.Step"/>; it decides nothing. Plugin-only and
    /// allocation-free; the modifier read runs only on a frame the key went down, and the selected object's text-field
    /// check only when the selection changed.
    /// </summary>
    internal static class HudManualHideKey
    {
        // The selected object the text-field check last ran for, and its answer.
        private static GameObject _selected;
        private static bool _selectedIsTextField;

        /// <summary>
        /// True when <paramref name="key"/> went down this frame; false for <see cref="Key.None"/>, without a keyboard
        /// and for a key the keyboard does not have (its indexer reads <c>allKeys[key - 1]</c> and throws past the end).
        /// </summary>
        internal static bool Pressed(Key key)
        {
            if (key == Key.None)
                return false;

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
                return false;

            int index = (int)key - 1;
            if (index < 0 || index >= keyboard.allKeys.Count)
                return false;

            KeyControl control = keyboard[key];
            return control != null && control.wasPressedThisFrame;
        }

        /// <summary>
        /// This frame's input for <paramref name="key"/>; <paramref name="busyLastTick"/> is the previous tick's
        /// <see cref="HudManualHide.Busy"/>.
        /// </summary>
        internal static HudManualHideInput Read(Key key, bool busyLastTick)
        {
            bool pressed = Pressed(key);
            PlayerControllerB player = LocalPlayer();
            QuickMenuManager quickMenu = player != null ? player.quickMenuManager : null;
            return new HudManualHideInput
            {
                Key = key,
                KeyPressed = pressed,
                ModifierHeld = pressed && ModifierHeld(),
                HudPresent = HUDManager.Instance != null,
                RoundPresent = StartOfRound.Instance != null,
                PlayerPresent = player != null,
                PlayerDead = player != null && player.isPlayerDead,
                TypingChat = player != null && player.isTypingChat,
                InTerminal = player != null && player.inTerminalMenu,
                QuickMenuOpen = quickMenu != null && quickMenu.isMenuOpen,
                InSpecialMenu = player != null && player.inSpecialMenu,
                TextFieldSelected = TextFieldSelected(),
                BusyLastTick = busyLastTick,
            };
        }

        /// <summary>The local player, as the terminal hold reads it; null outside a lobby.</summary>
        internal static PlayerControllerB LocalPlayer()
        {
            GameNetworkManager network = GameNetworkManager.Instance;
            return network != null ? network.localPlayerController : null;
        }

        private static bool ModifierHeld()
        {
            Keyboard keyboard = Keyboard.current;
            return keyboard != null
                && (keyboard.leftAltKey.isPressed || keyboard.rightAltKey.isPressed
                    || keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed
                    || keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);
        }

        // The selected object, or its parent, is a text field (a field's caret or text child can hold the selection).
        private static bool TextFieldSelected()
        {
            EventSystem events = EventSystem.current;
            GameObject selected = events != null ? events.currentSelectedGameObject : null;
            if (selected == null)
            {
                _selected = null;
                return false;
            }

            if (!ReferenceEquals(selected, _selected))
            {
                _selected = selected;
                Transform parent = selected.transform.parent;
                _selectedIsTextField = IsTextField(selected) || (parent != null && IsTextField(parent.gameObject));
            }

            return _selectedIsTextField;
        }

        private static bool IsTextField(GameObject node) =>
            node.GetComponent<TMP_InputField>() != null || node.GetComponent<InputField>() != null;
    }
}
