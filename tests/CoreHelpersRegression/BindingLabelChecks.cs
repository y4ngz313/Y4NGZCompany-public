using System.Collections.Generic;
using Y4NGZCore.Bindings;
using static TestRun;
using Binding = Y4NGZCore.Bindings.BindingLabelPolicy.Binding;

namespace CoreHelpersRegression
{
    /// <summary>
    /// The bound-key label rules as shipped (<see cref="BindingLabelPolicy"/>): which binding names an action on the
    /// keyboard and mouse or on a gamepad, its wording, unbound actions, composites and when a kept label is resolved again.
    /// Bindings are given as the values the input-system adapter reads off an action.
    /// </summary>
    internal static class BindingLabelChecks
    {
        private const string Unbound = "unbound";
        private const string KeyboardMouseNotBound = "<InputUtils-Kbm-Not-Bound>";
        private const string GamepadNotBound = "<InputUtils-Gamepad-Not-Bound>";

        // The tokens the base game rewrites in the hover tip (cursorTip) text, decompile PlayerControllerB.cs:7918-7934:
        // [E], [LMB], [RMB], [F] and [Z] on a controller, [LMB] on the keyboard. A token of ours holding one would be
        // rewritten under the player's eyes.
        private static readonly string[] HoverTipTokens = { "[E]", "[LMB]", "[RMB]", "[F]", "[Z]" };

        internal static void Run()
        {
            CheckKeyboardWording();
            CheckMouseWording();
            CheckUnboundReadsUnbound();
            CheckOverrideWins();
            CheckDeviceKindPicksItsOwnBinding();
            CheckModifierComposite();
            CheckAxisComposite();
            CheckCompositeOffTheDeviceKindIsSkipped();
            CheckCacheResolvesOnceUntilInvalidatedOrFlipped();
            CheckInteractTokenHoldsNoHoverTipToken();
        }

        private static void CheckKeyboardWording()
        {
            Assert(Keyboard("<Keyboard>/e") == "E", "keyboard: <Keyboard>/e reads E");
            Assert(Keyboard("<Keyboard>/pageUp") == "Page Up", "keyboard: <Keyboard>/pageUp reads Page Up");
            Assert(Keyboard("<Keyboard>/leftBracket") == "[", "keyboard: <Keyboard>/leftBracket reads [");
            Assert(Keyboard("<Keyboard>/leftShift") == "Left Shift", "keyboard: <Keyboard>/leftShift reads Left Shift");
            Assert(Keyboard("<Keyboard>/space") == "Space", "keyboard: <Keyboard>/space reads Space");
            Assert(Keyboard("<Keyboard>/f4") == "F4", "keyboard: <Keyboard>/f4 reads F4");
            Assert(Keyboard("<Keyboard>/backslash") == "\\" && Keyboard("<Keyboard>/backquote") == "`",
                "keyboard: backslash and backquote read as their characters");
            Assert(Keyboard("<keyboard>/e") == "E", "keyboard: the device prefix matches in any case");
            Assert(BindingLabelPolicy.KeyboardMouseLabel("<Gamepad>/buttonSouth") == null,
                "keyboard: a gamepad path has no keyboard or mouse wording");
            Assert(ReferenceEquals(BindingLabelPolicy.KeyboardMouseLabel("<Keyboard>/pageDown"),
                    BindingLabelPolicy.KeyboardMouseLabel("<Keyboard>/pageDown")),
                "keyboard: a repeat call for one path returns the kept string, not a new one");
        }

        private static void CheckMouseWording()
        {
            Assert(Keyboard("<Mouse>/leftButton") == "Left Mouse", "mouse: <Mouse>/leftButton reads Left Mouse");
            Assert(Keyboard("<Mouse>/rightButton") == "Right Mouse", "mouse: <Mouse>/rightButton reads Right Mouse");
            Assert(Keyboard("<Mouse>/middleButton") == "Middle Mouse", "mouse: <Mouse>/middleButton reads Middle Mouse");
            Assert(Keyboard("<Mouse>/backButton") == "Mouse 4", "mouse: <Mouse>/backButton reads Mouse 4");
            Assert(Keyboard("<Mouse>/forwardButton") == "Mouse 5", "mouse: <Mouse>/forwardButton reads Mouse 5");
            Assert(Keyboard("<Mouse>/scroll/up") == "Wheel Up", "wheel: <Mouse>/scroll/up reads Wheel Up");
            Assert(Keyboard("<Mouse>/scroll/down") == "Wheel Down", "wheel: <Mouse>/scroll/down reads Wheel Down");
            Assert(Keyboard("<Mouse>/scroll") == "Wheel" && Keyboard("<Mouse>/scroll/y") == "Wheel",
                "wheel: <Mouse>/scroll and <Mouse>/scroll/y read Wheel");
        }

        private static void CheckUnboundReadsUnbound()
        {
            foreach (bool controller in new[] { false, true })
            {
                string device = controller ? "controller" : "keyboard";
                Assert(BindingLabelPolicy.Pick(new List<Binding>(), controller) == Unbound,
                    "unbound (" + device + "): no bindings read unbound");
                Assert(BindingLabelPolicy.Pick(List(Simple(string.Empty, string.Empty)), controller) == Unbound,
                    "unbound (" + device + "): an empty path reads unbound");
                Assert(BindingLabelPolicy.Pick(List(Simple(null, null)), controller) == Unbound,
                    "unbound (" + device + "): a null path reads unbound");
                Assert(BindingLabelPolicy.Pick(List(Simple(KeyboardMouseNotBound, "Kbm Not Bound")), controller) == Unbound,
                    "unbound (" + device + "): InputUtils' keyboard sentinel reads unbound");
                Assert(BindingLabelPolicy.Pick(List(Simple(GamepadNotBound, "Gamepad Not Bound")), controller) == Unbound,
                    "unbound (" + device + "): InputUtils' gamepad sentinel reads unbound, although its name holds Gamepad");
                Assert(BindingLabelPolicy.Pick(
                        List(Simple(KeyboardMouseNotBound, "Kbm Not Bound"), Simple(GamepadNotBound, "Gamepad Not Bound")),
                        controller) == Unbound,
                    "unbound (" + device + "): an InputUtils row cleared on both devices reads unbound");
            }
        }

        private static void CheckOverrideWins()
        {
            // A rebind of Interact from E to G: the path in force is G while the stale display string still says E.
            Assert(BindingLabelPolicy.Pick(List(Simple("<Keyboard>/g", "E")), false) == "G",
                "override: the keyboard label reads the path in force, not the display string");
            Assert(BindingLabelPolicy.Pick(List(Simple(KeyboardMouseNotBound, "E"), Simple("<Gamepad>/buttonWest", "X")), false)
                    == Unbound,
                "override: a keyboard binding cleared to the sentinel reads unbound, with no fallback to a key");
        }

        private static void CheckDeviceKindPicksItsOwnBinding()
        {
            List<Binding> interact = List(Simple("<Keyboard>/e", "E"), Simple("<Gamepad>/buttonWest", "X"));
            Assert(BindingLabelPolicy.Pick(interact, true) == "X", "controller: the gamepad display string wins over a keyboard binding");
            Assert(BindingLabelPolicy.Pick(interact, false) == "E", "keyboard: the keyboard binding wins over a gamepad binding");

            List<Binding> gamepadFirst = List(Simple("<Gamepad>/buttonWest", "X"), Simple("<Mouse>/leftButton", "LMB"));
            Assert(BindingLabelPolicy.Pick(gamepadFirst, false) == "Left Mouse",
                "keyboard: a gamepad binding listed first is skipped for the first mouse binding");
            Assert(BindingLabelPolicy.Pick(List(Simple("<Gamepad>/buttonWest", "X")), false) == Unbound,
                "keyboard: an action bound only on the gamepad reads unbound");
            Assert(BindingLabelPolicy.Pick(List(Simple("<Keyboard>/e", "E")), true) == Unbound,
                "controller: an action bound only on the keyboard reads unbound");

            Assert(BindingLabelPolicy.Pick(List(Simple("<XInputController>/buttonSouth", "A")), true) == "A" &&
                    BindingLabelPolicy.Pick(List(Simple("<DualShockGamepad>/buttonSouth", "Cross")), true) == "Cross" &&
                    BindingLabelPolicy.Pick(List(Simple("<DualSenseGamepadHID>/buttonSouth", "Cross")), true) == "Cross" &&
                    BindingLabelPolicy.Pick(List(Simple("<SwitchProControllerHID>/buttonSouth", "B")), true) == "B" &&
                    BindingLabelPolicy.Pick(List(Simple("<gamepad>/buttonSouth", "A")), true) == "A",
                "controller: every gamepad layout, in any case, reads its display string");
            Assert(BindingLabelPolicy.Pick(List(Simple("<Joystick>/trigger", "Trigger")), true) == Unbound,
                "controller: a layout that is no gamepad or controller is skipped");
        }

        private static void CheckModifierComposite()
        {
            List<Binding> ordered = List(
                Header("OneModifier", "Shift+V"), Part("modifier", "<Keyboard>/leftShift"), Part("binding", "<Keyboard>/v"));
            Assert(BindingLabelPolicy.Pick(ordered, false) == "Left Shift+V", "composite: a modifier composite reads Left Shift+V");

            List<Binding> bindingFirst = List(
                Header("OneModifier", "Shift+V"), Part("binding", "<Keyboard>/v"), Part("modifier", "<Keyboard>/leftShift"));
            Assert(BindingLabelPolicy.Pick(bindingFirst, false) == "Left Shift+V",
                "composite: modifiers read first whatever their binding order");

            List<Binding> twoModifiers = List(Header("TwoModifiers", null), Part("binding", "<Mouse>/leftButton"),
                Part("modifier1", "<Keyboard>/leftCtrl"), Part("modifier2", "<Keyboard>/leftAlt"));
            Assert(BindingLabelPolicy.Pick(twoModifiers, false) == "Left Ctrl+Left Alt+Left Mouse",
                "composite: two modifiers in binding order, then a mouse button");

            List<Binding> gamepad = List(Header("OneModifier", "LB+A"),
                Part("modifier", "<Gamepad>/leftShoulder"), Part("binding", "<Gamepad>/buttonSouth"));
            Assert(BindingLabelPolicy.Pick(gamepad, true) == "LB+A", "composite: a gamepad composite reads the header's display string");
        }

        private static void CheckAxisComposite()
        {
            List<Binding> axis = List(Header("1DAxis", "Q/E"), Part("negative", "<Keyboard>/q"), Part("positive", "<Keyboard>/e"));
            Assert(BindingLabelPolicy.Pick(axis, false) == "Q/E", "composite: an axis composite reads Q/E in binding order");

            List<Binding> vector = List(Header("2DVector", null), Part("up", "<Keyboard>/w"), Part("down", "<Keyboard>/s"),
                Part("left", "<Keyboard>/a"), Part("right", "<Keyboard>/d"));
            Assert(BindingLabelPolicy.Pick(vector, false) == "W/S/A/D", "composite: a vector composite reads W/S/A/D in binding order");
        }

        private static void CheckCompositeOffTheDeviceKindIsSkipped()
        {
            List<Binding> mixed = List(Header("1DAxis", "Q/RB"), Part("negative", "<Keyboard>/q"),
                Part("positive", "<Gamepad>/rightShoulder"), Simple("<Keyboard>/r", "R"));
            Assert(BindingLabelPolicy.Pick(mixed, false) == "R",
                "composite: a part on another device skips the composite on the keyboard for the next binding");
            Assert(BindingLabelPolicy.Pick(mixed, true) == Unbound,
                "composite: a keyboard part skips the composite on a controller");

            List<Binding> cleared = List(Header("OneModifier", "Shift+V"), Part("modifier", "<Keyboard>/leftShift"),
                Part("binding", KeyboardMouseNotBound));
            Assert(BindingLabelPolicy.Pick(cleared, false) == Unbound,
                "composite: a part cleared to the sentinel skips the composite");

            List<Binding> empty = List(Header("OneModifier", null), Simple("<Keyboard>/t", "T"));
            Assert(BindingLabelPolicy.Pick(empty, false) == "T", "composite: a composite with no parts is skipped");
        }

        private static void CheckCacheResolvesOnceUntilInvalidatedOrFlipped()
        {
            int resolves = 0;
            var cache = new BindingLabelPolicy.Cache<object>((key, controller) =>
            {
                resolves++;
                return controller ? "X" : "E";
            });
            var interact = new object();

            string label = cache.Label(interact, false);
            string token = cache.Token(interact, false);
            Assert(label == "E" && token == "[E]" && resolves == 1, "cache: the label and its token come from one resolve");
            Assert(ReferenceEquals(cache.Label(interact, false), label) && ReferenceEquals(cache.Token(interact, false), token) &&
                    resolves == 1,
                "cache: a repeat call with the same flag resolves nothing and returns the kept strings");

            cache.Invalidate();
            Assert(cache.Label(interact, false) == "E" && resolves == 2, "cache: after an invalidation the next call resolves again");

            Assert(cache.Token(interact, true) == "[X]" && resolves == 3, "cache: a controller flip resolves again on the gamepad");
            Assert(cache.Label(interact, true) == "X" && resolves == 3, "cache: the flipped label is kept while the flag holds");
            Assert(cache.Label(interact, false) == "E" && resolves == 4, "cache: flipping back resolves again on the keyboard");

            var other = new object();
            Assert(cache.Label(other, false) == "E" && resolves == 5 && cache.Label(interact, false) == "E" && resolves == 5,
                "cache: each key is resolved on its own and kept");
        }

        private static void CheckInteractTokenHoldsNoHoverTipToken()
        {
            // Interact (keyboard E, gamepad X) with its keyboard binding moved to each key the gate names; the token comes
            // from the label cache and rules BindingLabel.Token uses.
            var matrix = new[]
            {
                ("<Keyboard>/q", "[Q]"),
                ("<Keyboard>/g", "[G]"),
                ("<Keyboard>/b", "[B]"),
                ("<Mouse>/leftButton", "[Left Mouse]"),
            };
            foreach ((string path, string expected) in matrix)
            {
                List<Binding> interact = List(Simple(path, null), Simple("<Gamepad>/buttonWest", "X"));
                var cache = new BindingLabelPolicy.Cache<object>((key, controller) => BindingLabelPolicy.Pick(interact, controller));
                string token = cache.Token(interact, false);
                string hit = null;
                foreach (string hover in HoverTipTokens)
                {
                    if (hover != expected && token.Contains(hover))
                        hit = hover;
                }
                Assert(token == expected && hit == null,
                    "hover tip: Interact on " + path + " reads " + expected + " with none of the hover tip's tokens (got "
                    + token + (hit != null ? ", holding " + hit : string.Empty) + ")");
            }
        }

        private static string Keyboard(string path)
        {
            return BindingLabelPolicy.Pick(List(Simple(path, null)), false);
        }

        private static List<Binding> List(params Binding[] bindings)
        {
            return new List<Binding>(bindings);
        }

        private static Binding Simple(string path, string display)
        {
            return new Binding(path, display, false, false, null);
        }

        private static Binding Header(string composite, string display)
        {
            return new Binding(composite, display, true, false, null);
        }

        private static Binding Part(string name, string path)
        {
            return new Binding(path, null, false, true, name);
        }
    }
}
