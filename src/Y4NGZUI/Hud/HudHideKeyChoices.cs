using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine.InputSystem;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R2b): the Hide HUD key row's choices over <c>[Hide HUD] Hotkey</c>: None, F1 to F12, Insert, Delete,
    /// Home, End, Page Up, Page Down, Pause and Scroll Lock. The cfg takes any key name, so a saved key outside that list
    /// is one last choice named as the cfg spells it. Every <see cref="Read"/> (the page's open, reset and save) makes the
    /// choices follow the saved key, so the row always shows the key in use and commits what it shows; the list object
    /// stays the same, which the page compares to its dropdown's options. Plain C# over the entry.
    /// </summary>
    internal sealed class HudHideKeyChoices
    {
        private static readonly Key[] Listed =
        {
            Key.None, Key.F1, Key.F2, Key.F3, Key.F4, Key.F5, Key.F6, Key.F7, Key.F8, Key.F9, Key.F10, Key.F11, Key.F12,
            Key.Insert, Key.Delete, Key.Home, Key.End, Key.PageUp, Key.PageDown, Key.Pause, Key.ScrollLock,
        };

        private static readonly string[] ListedNames =
        {
            "None", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12",
            "Insert", "Delete", "Home", "End", "Page Up", "Page Down", "Pause", "Scroll Lock",
        };

        private readonly ConfigEntry<Key> _entry;
        private readonly List<string> _names = new List<string>(ListedNames.Length + 1);
        // The saved key outside the list that the last choice names, while there is one.
        private Key _extra;
        private bool _hasExtra;

        internal HudHideKeyChoices(ConfigEntry<Key> entry)
        {
            _entry = entry;
            _names.AddRange(ListedNames);
            Follow(entry.Value);
            DefaultIndex = IndexOf((Key)entry.DefaultValue);
        }

        /// <summary>The row's options, in order; the same list object throughout, its last choice following the saved key.</summary>
        internal IReadOnlyList<string> Names => _names;

        /// <summary>The entry's default key's choice (F10).</summary>
        internal int DefaultIndex { get; }

        /// <summary>The saved key's choice, after the choices follow it.</summary>
        internal int Read()
        {
            Key saved = _entry.Value;
            Follow(saved);
            return IndexOf(saved);
        }

        /// <summary>Writes choice <paramref name="index"/>'s key to the entry; an index outside the choices writes nothing.</summary>
        internal void Commit(int index)
        {
            if (index >= 0 && index < Listed.Length)
                _entry.Value = Listed[index];
            else if (_hasExtra && index == Listed.Length)
                _entry.Value = _extra;
        }

        // A listed key drops the extra choice; an unlisted one becomes it, renamed only when the key changed.
        private void Follow(Key saved)
        {
            if (Find(saved) >= 0)
            {
                if (_hasExtra)
                    _names.RemoveAt(Listed.Length);
                _hasExtra = false;
                return;
            }

            if (_hasExtra && _extra == saved)
                return;

            string name = saved.ToString();
            if (_hasExtra)
                _names[Listed.Length] = name;
            else
                _names.Add(name);
            _extra = saved;
            _hasExtra = true;
        }

        private int IndexOf(Key key)
        {
            int index = Find(key);
            return index >= 0 ? index : _hasExtra && _extra == key ? Listed.Length : 0;
        }

        private static int Find(Key key)
        {
            for (int i = 0; i < Listed.Length; i++)
            {
                if (Listed[i] == key)
                    return i;
            }

            return -1;
        }
    }
}
