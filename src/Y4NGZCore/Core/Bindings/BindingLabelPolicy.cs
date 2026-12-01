using System;
using System.Collections.Generic;
using System.Text;

namespace Y4NGZCore.Bindings
{
    /// <summary>
    /// Which binding of an action names it on the device kind in use, how that binding reads, and the per-action label
    /// cache. No Unity types: <c>BindingLabel</c> hands it the action's bindings as plain values. Main thread only.
    /// </summary>
    internal static class BindingLabelPolicy
    {
        internal const string Unbound = "unbound";
        internal const string UnboundToken = "[" + Unbound + "]";

        // InputUtils writes these paths when a player clears a binding; the gamepad one names no gamepad.
        private const string KeyboardMouseNotBound = "<InputUtils-Kbm-Not-Bound>";
        private const string GamepadNotBound = "<InputUtils-Gamepad-Not-Bound>";
        private const string KeyboardPrefix = "<Keyboard>/";
        private const string MousePrefix = "<Mouse>/";
        private const string ModifierPart = "modifier";

        private static readonly Dictionary<string, string> KeyWords = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "leftBracket", "[" }, { "rightBracket", "]" }, { "semicolon", ";" }, { "quote", "'" },
            { "comma", "," }, { "period", "." }, { "slash", "/" }, { "backslash", "\\" },
            { "minus", "-" }, { "equals", "=" }, { "backquote", "`" },
            { "digit0", "0" }, { "digit1", "1" }, { "digit2", "2" }, { "digit3", "3" }, { "digit4", "4" },
            { "digit5", "5" }, { "digit6", "6" }, { "digit7", "7" }, { "digit8", "8" }, { "digit9", "9" },
        };

        // Never LMB/RMB: the game's hover-tip table rewrites those tokens.
        private static readonly Dictionary<string, string> MouseWords = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "leftButton", "Left Mouse" }, { "rightButton", "Right Mouse" }, { "middleButton", "Middle Mouse" },
            { "backButton", "Mouse 4" }, { "forwardButton", "Mouse 5" },
            { "scroll/up", "Wheel Up" }, { "scroll/down", "Wheel Down" }, { "scroll", "Wheel" }, { "scroll/y", "Wheel" },
        };

        private static readonly Dictionary<string, string> KeyboardMouseLabels = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>One binding of an action as the label rules read it.</summary>
        internal readonly struct Binding
        {
            /// <summary>The path in force: the player's override when there is one, else the default.</summary>
            internal readonly string EffectivePath;
            /// <summary>The input system's display string; only gamepad labels read it.</summary>
            internal readonly string DisplayString;
            internal readonly bool IsComposite;
            internal readonly bool IsPartOfComposite;
            /// <summary>A composite part's role (<c>modifier</c>, <c>binding</c>, <c>negative</c>, ...).</summary>
            internal readonly string PartName;

            internal Binding(string effectivePath, string displayString, bool isComposite, bool isPartOfComposite, string partName)
            {
                EffectivePath = effectivePath;
                DisplayString = displayString;
                IsComposite = isComposite;
                IsPartOfComposite = isPartOfComposite;
                PartName = partName;
            }
        }

        /// <summary>
        /// The label of the first binding, in binding order, on the device kind in use (gamepad when
        /// <paramref name="controller"/>, else keyboard and mouse); <see cref="Unbound"/> when there is none.
        /// </summary>
        internal static string Pick(IReadOnlyList<Binding> bindings, bool controller)
        {
            int count = bindings != null ? bindings.Count : 0;
            for (int i = 0; i < count; i++)
            {
                Binding binding = bindings[i];
                if (binding.IsComposite)
                {
                    int end = i + 1;
                    while (end < count && bindings[end].IsPartOfComposite)
                        end++;
                    string composite = CompositeLabel(bindings, i, end, controller);
                    if (composite != null)
                        return composite;
                    i = end - 1;
                    continue;
                }
                if (binding.IsPartOfComposite)
                    continue;
                string label = controller ? GamepadLabel(binding) : KeyboardMouseLabel(binding.EffectivePath);
                if (label != null)
                    return label;
            }
            return Unbound;
        }

        /// <summary>
        /// The keyboard or mouse wording of <paramref name="effectivePath"/>; null when the path is not a keyboard or
        /// mouse control. Kept per path, so a repeat call returns the same string.
        /// </summary>
        internal static string KeyboardMouseLabel(string effectivePath)
        {
            if (effectivePath == null)
                return null;
            if (!KeyboardMouseLabels.TryGetValue(effectivePath, out string label))
            {
                label = Word(effectivePath);
                KeyboardMouseLabels.Add(effectivePath, label);
            }
            return label;
        }

        private static string Word(string path)
        {
            bool mouse = path.StartsWith(MousePrefix, StringComparison.OrdinalIgnoreCase);
            if (!mouse && !path.StartsWith(KeyboardPrefix, StringComparison.OrdinalIgnoreCase))
                return null;
            string control = path.Substring(mouse ? MousePrefix.Length : KeyboardPrefix.Length);
            if (control.Length == 0)
                return null;
            if ((mouse ? MouseWords : KeyWords).TryGetValue(control, out string word))
                return word;

            // pageUp -> Page Up, f4 -> F4.
            var text = new StringBuilder(control.Length + 4);
            text.Append(char.ToUpperInvariant(control[0]));
            for (int i = 1; i < control.Length; i++)
            {
                char c = control[i];
                if (char.IsUpper(c) && (char.IsLower(control[i - 1]) || char.IsDigit(control[i - 1])))
                    text.Append(' ');
                text.Append(c);
            }
            return text.ToString();
        }

        private static string GamepadLabel(in Binding binding)
        {
            return IsGamepadPath(binding.EffectivePath) && !string.IsNullOrWhiteSpace(binding.DisplayString)
                ? binding.DisplayString
                : null;
        }

        private static bool IsGamepadPath(string path)
        {
            if (string.IsNullOrEmpty(path) || path[0] != '<' ||
                string.Equals(path, KeyboardMouseNotBound, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(path, GamepadNotBound, StringComparison.OrdinalIgnoreCase))
                return false;
            int layoutEnd = path.IndexOf('>');
            return layoutEnd > 1 &&
                (path.IndexOf("Gamepad", 1, layoutEnd - 1, StringComparison.OrdinalIgnoreCase) >= 0 ||
                 path.IndexOf("Controller", 1, layoutEnd - 1, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        // Parts are bindings[header + 1 .. end). Null when a part is off the device kind or there are no parts.
        private static string CompositeLabel(IReadOnlyList<Binding> bindings, int header, int end, bool controller)
        {
            if (end == header + 1)
                return null;
            bool modifiers = false;
            for (int p = header + 1; p < end; p++)
            {
                string path = bindings[p].EffectivePath;
                if (controller ? !IsGamepadPath(path) : KeyboardMouseLabel(path) == null)
                    return null;
                modifiers |= IsModifier(bindings[p].PartName);
            }
            if (controller)
            {
                string display = bindings[header].DisplayString;
                return string.IsNullOrWhiteSpace(display) ? null : display;
            }

            // Modifier composites read "Left Shift+V", modifiers first; axis and vector composites read "Q/E" in binding order.
            char separator = modifiers ? '+' : '/';
            var text = new StringBuilder();
            for (int pass = modifiers ? 0 : 1; pass < 2; pass++)
            {
                for (int p = header + 1; p < end; p++)
                {
                    if (modifiers && IsModifier(bindings[p].PartName) != (pass == 0))
                        continue;
                    if (text.Length > 0)
                        text.Append(separator);
                    text.Append(KeyboardMouseLabel(bindings[p].EffectivePath));
                }
            }
            return text.ToString();
        }

        private static bool IsModifier(string partName)
        {
            return partName != null && partName.StartsWith(ModifierPart, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Label and token per key, resolved once and kept until <see cref="Invalidate"/> or until the controller flag
        /// differs from the last call's. A kept answer is one dictionary lookup and builds no string.
        /// </summary>
        internal sealed class Cache<TKey> where TKey : class
        {
            private readonly Dictionary<TKey, (string Label, string Token)> _entries = new Dictionary<TKey, (string Label, string Token)>();
            private readonly Func<TKey, bool, string> _resolve;
            private bool _controller;

            /// <param name="resolve">The key's label on the device kind the flag names; never null.</param>
            internal Cache(Func<TKey, bool, string> resolve)
            {
                _resolve = resolve;
            }

            internal string Label(TKey key, bool controller) => Entry(key, controller).Label;

            /// <summary>The label in brackets, such as <c>[E]</c>.</summary>
            internal string Token(TKey key, bool controller) => Entry(key, controller).Token;

            internal void Invalidate() => _entries.Clear();

            private (string Label, string Token) Entry(TKey key, bool controller)
            {
                if (controller != _controller)
                {
                    _entries.Clear();
                    _controller = controller;
                }
                if (!_entries.TryGetValue(key, out (string Label, string Token) entry))
                {
                    string label = _resolve(key, controller);
                    entry = (label, "[" + label + "]");
                    _entries.Add(key, entry);
                }
                return entry;
            }
        }
    }
}
