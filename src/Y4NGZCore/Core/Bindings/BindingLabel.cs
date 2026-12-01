using System.Collections.Generic;
using UnityEngine.InputSystem;

namespace Y4NGZCore.Bindings
{
    /// <summary>
    /// The name of the key, button or gamepad control an action is bound to on the device kind the local player uses,
    /// following the player's rebinds. Labels are cached per action and dropped when the input system re-resolves bound
    /// controls or the player switches between keyboard and controller, so a per-frame call builds no string. Local only;
    /// main thread only.
    /// </summary>
    public static class BindingLabel
    {
        /// <summary>The label of an action with no binding on the device kind in use, or no action at all.</summary>
        public const string Unbound = BindingLabelPolicy.Unbound;

        private static readonly BindingLabelPolicy.Cache<InputAction> Labels = new BindingLabelPolicy.Cache<InputAction>(Resolve);
        private static readonly List<BindingLabelPolicy.Binding> Scratch = new List<BindingLabelPolicy.Binding>();
        private static bool _listening;

        /// <summary>
        /// The base game's action <paramref name="actionName"/> from <c>InputSystem.actions</c>, the asset the game loads
        /// rebinds into and reads; null when the asset or the action is missing. A lookup by name: keep the result.
        /// </summary>
        public static InputAction Vanilla(string actionName)
        {
            InputActionAsset actions = InputSystem.actions;
            return actions != null ? actions.FindAction(actionName, throwIfNotFound: false) : null;
        }

        /// <summary>
        /// The label of the binding that drives <paramref name="action"/> on the device kind in use, such as <c>E</c>,
        /// <c>Left Mouse</c> or <c>Left Shift+V</c>; <see cref="Unbound"/> for a null action or no binding. Cached.
        /// </summary>
        public static string Of(InputAction action)
        {
            return action == null ? Unbound : Labels.Label(action, Prepare());
        }

        /// <summary><see cref="Of"/> in brackets, such as <c>[E]</c>; <c>[unbound]</c> for a null action. Cached.</summary>
        public static string Token(InputAction action)
        {
            return action == null ? BindingLabelPolicy.UnboundToken : Labels.Token(action, Prepare());
        }

        // Starts listening for re-resolved bindings on first use and reads the device kind in use.
        private static bool Prepare()
        {
            if (!_listening)
            {
                InputSystem.onActionChange += OnActionChange;
                _listening = true;
            }
            StartOfRound round = StartOfRound.Instance;
            return round != null && round.localPlayerUsingController;
        }

        private static void OnActionChange(object source, InputActionChange change)
        {
            if (change == InputActionChange.BoundControlsChanged)
                Labels.Invalidate();
        }

        private static string Resolve(InputAction action, bool controller)
        {
            Scratch.Clear();
            InputBinding? mask = action.bindingMask;
            var bindings = action.bindings;
            for (int i = 0; i < bindings.Count; i++)
            {
                InputBinding binding = bindings[i];
                // As in the input system's own resolution: the mask never drops a composite header, and a binding
                // without groups passes the mask's group test only; the mask's path, name, action and id still apply.
                if (mask.HasValue && !binding.isComposite && !MaskMatches(mask.Value, binding))
                    continue;
                Scratch.Add(new BindingLabelPolicy.Binding(
                    binding.effectivePath,
                    controller ? action.GetBindingDisplayString(i) : null,
                    binding.isComposite,
                    binding.isPartOfComposite,
                    binding.name));
            }
            return BindingLabelPolicy.Pick(Scratch, controller);
        }

        private static bool MaskMatches(InputBinding mask, InputBinding binding)
        {
            if (string.IsNullOrEmpty(binding.groups))
                mask.groups = null;
            return mask.Matches(binding);
        }
    }
}
