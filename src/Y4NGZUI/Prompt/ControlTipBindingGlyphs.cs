using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;

namespace Y4NGZUI
{
    /// <summary>Local-player binding display and bound control path for vanilla control-tip action tokens.</summary>
    internal static class ControlTipBindingGlyphs
    {
        private static readonly string[] ActionNames =
        {
            "Discard", "ActivateItem", "ItemSecondaryUse", "ItemTertiaryUse", "PingScan"
        };
        private static readonly string[] Glyphs = new string[ActionNames.Length];
        // Each glyph's bound control path on the active device, beside Glyphs; null for a composite.
        private static readonly string[] Paths = new string[ActionNames.Length];
        private const int MaxCachedTips = 64;
        private static readonly Dictionary<string, string> PlainCache = new Dictionary<string, string>(MaxCachedTips);
        private static readonly Dictionary<string, ControlTipRow> RowCache =
            new Dictionary<string, ControlTipRow>(MaxCachedTips, StringComparer.Ordinal);
        private static InputActionAsset _asset;
        private static bool _usingController;
        private static bool _dirty;
        private static bool _initialized;

        /// <summary>The glyphs read the gamepad's bindings: the device flag the control tips' rows carry.</summary>
        internal static bool UsingController => _usingController;

        internal static void Initialize()
        {
            if (_initialized)
                return;
            InputSystem.onActionChange += OnActionChange;
            InputSystem.onDeviceChange += OnDeviceChange;
            _initialized = true;
            _dirty = true;
        }

        internal static void Shutdown()
        {
            if (_initialized)
            {
                InputSystem.onActionChange -= OnActionChange;
                InputSystem.onDeviceChange -= OnDeviceChange;
            }
            _initialized = false;
            _asset = null;
            _usingController = false;
            _dirty = false;
            for (int i = 0; i < Glyphs.Length; i++)
            {
                Glyphs[i] = null;
                Paths[i] = null;
            }
            PlainCache.Clear();
            RowCache.Clear();
        }

        // Called by the overlay on its prompt poll, not on every rendered frame.
        // Asset identity and the game's last-used-device flag choose the local bindings.
        internal static bool Refresh(InputActionAsset actions, bool usingController)
        {
            bool sourceChanged = _asset != actions || _usingController != usingController;
            if (!sourceChanged && !_dirty)
                return false;

            _asset = actions;
            _usingController = usingController;
            _dirty = false;
            bool changed = sourceChanged;
            for (int i = 0; i < Glyphs.Length; i++)
            {
                string glyph = Resolve(actions, ActionNames[i], usingController, out string path);
                if (!string.Equals(Glyphs[i], glyph, StringComparison.Ordinal) ||
                    !string.Equals(Paths[i], path, StringComparison.Ordinal))
                {
                    Glyphs[i] = glyph;
                    Paths[i] = path;
                    changed = true;
                }
            }
            if (changed)
            {
                PlainCache.Clear();
                RowCache.Clear();
            }
            return changed;
        }

        internal static string Rewrite(string tip)
        {
            if (string.IsNullOrEmpty(tip))
                return tip;
            if (PlainCache.TryGetValue(tip, out string result))
                return result;
            result = ControlTipBindingPolicy.Rewrite(tip,
                Glyphs[0], Glyphs[1], Glyphs[2], Glyphs[3], Glyphs[4]);
            if (PlainCache.Count == MaxCachedTips)
                PlainCache.Clear();
            PlainCache[tip] = result;
            return result;
        }

        /// <summary>
        /// A composed <paramref name="line"/> split for a view that draws key pictures: without its TextMeshPro tags, by
        /// <see cref="ControlTipBindingPolicy.TrySplit"/>, with the path of the resolved binding whose display string is the
        /// token and the device flag of the last <see cref="Refresh"/>. Rows are kept by the line as given and by its text
        /// without tags, so a line seen before costs nothing and a recoloured one reuses its label and token.
        /// </summary>
        internal static ControlTipRow Describe(string line)
        {
            if (string.IsNullOrEmpty(line))
                return new ControlTipRow(line, null, null, false, _usingController, false);
            if (RowCache.TryGetValue(line, out ControlTipRow row))
                return row;
            string plain = Themes.Immersive.VisorContractText.StripTags(line);
            if (!RowCache.TryGetValue(plain, out row))
            {
                ControlTipBindingPolicy.TrySplit(plain, out string label, out string token, out bool hold);
                string path = null;
                for (int i = 0; token != null && path == null && i < Glyphs.Length; i++)
                {
                    if (string.Equals(Glyphs[i], token, StringComparison.Ordinal))
                        path = Paths[i];
                }
                row = new ControlTipRow(label, token, path, hold, _usingController, false);
                CacheRow(plain, row);
            }
            if (!ReferenceEquals(plain, line))
                CacheRow(line, row);
            return row;
        }

        private static void CacheRow(string text, ControlTipRow row)
        {
            if (RowCache.Count == MaxCachedTips)
                RowCache.Clear();
            RowCache[text] = row;
        }

        private static void OnActionChange(object source, InputActionChange change)
        {
            if (change != InputActionChange.BoundControlsChanged || _asset == null)
                return;
            // Changes on another player's/global asset do not invalidate this local display.
            if (source is InputAction action && action.actionMap != null && action.actionMap.asset != _asset)
                return;
            if (source is InputActionMap map && map.asset != _asset)
                return;
            if (source is InputActionAsset asset && asset != _asset)
                return;
            _dirty = true;
        }

        private static void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            // A controller swap can change the display name without changing the game's
            // last-used-controller bool. Resolve again, but only advance if a glyph or its path differs.
            _dirty = true;
        }

        private static string Resolve(InputActionAsset actions, string actionName, bool usingController, out string path)
        {
            path = null;
            if (actions == null)
                return null;
            InputAction action = actions.FindAction(actionName, false);
            if (action == null)
                return null;

            // A simple binding wins over composite parts. Never depend on a numbered
            // binding: overrides may reorder bindings and keyboards may have composites.
            var bindings = action.bindings;
            for (int i = 0; i < bindings.Count; i++)
            {
                InputBinding binding = bindings[i];
                if (binding.isComposite || binding.isPartOfComposite ||
                    !IsDevicePath(binding.effectivePath, usingController))
                    continue;
                string display = action.GetBindingDisplayString(i);
                if (!string.IsNullOrWhiteSpace(display))
                {
                    path = binding.effectivePath;
                    return display;
                }
            }

            for (int i = 0; i < bindings.Count; i++)
            {
                if (!bindings[i].isComposite)
                    continue;
                int part = i + 1;
                bool any = false;
                bool compatible = true;
                while (part < bindings.Count && bindings[part].isPartOfComposite)
                {
                    string partPath = bindings[part].effectivePath;
                    if (string.IsNullOrEmpty(partPath) || !IsDevicePath(partPath, usingController))
                        compatible = false;
                    any = true;
                    part++;
                }
                // A composite stands for several controls, so its glyph has no one path.
                if (any && compatible)
                {
                    string display = action.GetBindingDisplayString(i);
                    if (!string.IsNullOrWhiteSpace(display))
                        return display;
                }
                i = part - 1;
            }
            return null;
        }

        private static bool IsDevicePath(string path, bool usingController)
        {
            if (string.IsNullOrEmpty(path))
                return false;
            if (!usingController)
                return path.StartsWith("<Keyboard>", StringComparison.OrdinalIgnoreCase) ||
                    path.StartsWith("<Mouse>", StringComparison.OrdinalIgnoreCase);
            return path.StartsWith("<Gamepad>", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("<XInputController", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("<DualShock", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("<DualSense", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("<SwitchProController", StringComparison.OrdinalIgnoreCase);
        }
    }
}
