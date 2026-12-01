using System;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// What a control tip's bind shows: the sheet cell and the text drawn on it, in capitals. Engine-free. <see cref="Of"/>
    /// maps the Input System control path of the bound control, or the literal token another mod wrote when no path stands
    /// behind it.
    /// </summary>
    internal readonly struct VisorTipKey
    {
        /// <summary>Nothing to show: the row is its label alone.</summary>
        internal static readonly VisorTipKey None = default;

        private static readonly string[] PadPrefixes = { "Gamepad", "XInputController", "DualShock", "DualSense", "SwitchProController" };

        /// <summary>True when a picture shows; <see cref="Cell"/> and <see cref="Text"/> mean nothing without it.</summary>
        internal readonly bool Shown;

        internal readonly VisorTipCell Cell;

        /// <summary>The text on the picture; null for a picture with none (the mouse, the d-pad).</summary>
        internal readonly string Text;

        private VisorTipKey(VisorTipCell cell, string text)
        {
            Shown = true;
            Cell = cell;
            Text = text;
        }

        /// <summary>
        /// The key for <paramref name="token"/>, the text written between a line's brackets, bound to the control at
        /// <paramref name="path"/> (null when no single control stands behind it); <paramref name="pad"/> is true while the
        /// active device is a controller, which a path-less token needs to read as a button. No token shows nothing. A pad
        /// control not in the sheet shows its token on a key cap.
        /// </summary>
        internal static VisorTipKey Of(string token, string path, bool pad)
        {
            if (string.IsNullOrWhiteSpace(token))
                return None;

            return string.IsNullOrEmpty(path) ? OfLiteral(token, pad) : OfPath(token, path);
        }

        // ------------------------------------------------------------------------------------------------------ paths

        private static VisorTipKey OfPath(string token, string path)
        {
            int slash = path.IndexOf('/');
            string device = slash < 0 ? string.Empty : Device(path, slash);
            string control = slash < 0 ? path : path.Substring(slash + 1);

            if (Is(device, "Mouse") && Mouse(control, out VisorTipKey mouse))
                return mouse;
            if (IsPad(device) && Pad(control, out VisorTipKey pad))
                return pad;

            return Cap(Word(token, control));
        }

        // The layout name inside the path's first segment: "<DualShockGamepad>{LeftHand}" gives DualShockGamepad.
        private static string Device(string path, int slash)
        {
            int open = path.IndexOf('<');
            int close = path.IndexOf('>');
            return open >= 0 && close > open && close < slash ? path.Substring(open + 1, close - open - 1) : path.Substring(0, slash);
        }

        private static bool IsPad(string device)
        {
            for (int i = 0; i < PadPrefixes.Length; i++)
            {
                if (device.StartsWith(PadPrefixes[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        private static bool Mouse(string control, out VisorTipKey key)
        {
            key = Is(control, "leftButton") ? new VisorTipKey(VisorTipCell.MouseL, null)
                : Is(control, "rightButton") ? new VisorTipKey(VisorTipCell.MouseR, null)
                : Is(control, "middleButton") ? new VisorTipKey(VisorTipCell.MouseM, null)
                : Is(control, "backButton") ? Cap("MOUSE4")
                : Is(control, "forwardButton") ? Cap("MOUSE5")
                : None;
            return key.Shown;
        }

        // A face button's ring letter is by its position, as on an Xbox pad, whatever the pad and its display string: south A,
        // east B, west X, north Y.
        private static bool Pad(string control, out VisorTipKey key)
        {
            key = Is(control, "buttonSouth") ? new VisorTipKey(VisorTipCell.Ring, "A")
                : Is(control, "buttonEast") ? new VisorTipKey(VisorTipCell.Ring, "B")
                : Is(control, "buttonWest") ? new VisorTipKey(VisorTipCell.Ring, "X")
                : Is(control, "buttonNorth") ? new VisorTipKey(VisorTipCell.Ring, "Y")
                : Is(control, "leftTrigger") ? new VisorTipKey(VisorTipCell.Trig, "LT")
                : Is(control, "rightTrigger") ? new VisorTipKey(VisorTipCell.Trig, "RT")
                : Is(control, "leftShoulder") ? new VisorTipKey(VisorTipCell.Pill, "LB")
                : Is(control, "rightShoulder") ? new VisorTipKey(VisorTipCell.Pill, "RB")
                : Is(control, "dpad/up") ? new VisorTipKey(VisorTipCell.DpadUp, null)
                : Is(control, "dpad/down") ? new VisorTipKey(VisorTipCell.DpadDown, null)
                : Is(control, "dpad/left") ? new VisorTipKey(VisorTipCell.DpadLeft, null)
                : Is(control, "dpad/right") ? new VisorTipKey(VisorTipCell.DpadRight, null)
                : control.StartsWith("leftStick", StringComparison.OrdinalIgnoreCase) ? new VisorTipKey(VisorTipCell.Stick, "L")
                : control.StartsWith("rightStick", StringComparison.OrdinalIgnoreCase) ? new VisorTipKey(VisorTipCell.Stick, "R")
                : None;
            return key.Shown;
        }

        // -------------------------------------------------------------------------------------------------- literals

        private static VisorTipKey OfLiteral(string token, bool pad)
        {
            if (Is(token, "LMB"))
                return new VisorTipKey(VisorTipCell.MouseL, null);
            if (Is(token, "RMB"))
                return new VisorTipKey(VisorTipCell.MouseR, null);
            if (Is(token, "MMB"))
                return new VisorTipKey(VisorTipCell.MouseM, null);

            if (pad)
            {
                if (Is(token, "A") || Is(token, "B") || Is(token, "X") || Is(token, "Y"))
                    return new VisorTipKey(VisorTipCell.Ring, token.ToUpperInvariant());
                if (Is(token, "D-pad up"))
                    return new VisorTipKey(VisorTipCell.DpadUp, null);
                if (Is(token, "D-pad down"))
                    return new VisorTipKey(VisorTipCell.DpadDown, null);
                if (Is(token, "D-pad left"))
                    return new VisorTipKey(VisorTipCell.DpadLeft, null);
                if (Is(token, "D-pad right"))
                    return new VisorTipKey(VisorTipCell.DpadRight, null);
                if (Is(token, "R-Trigger") || Is(token, "RT"))
                    return new VisorTipKey(VisorTipCell.Trig, "RT");
                if (Is(token, "L-Trigger") || Is(token, "LT"))
                    return new VisorTipKey(VisorTipCell.Trig, "LT");
                if (Is(token, "RB") || Is(token, "LB"))
                    return new VisorTipKey(VisorTipCell.Pill, token.ToUpperInvariant());
            }

            return Cap(Word(token, null));
        }

        // ------------------------------------------------------------------------------------------------------- words

        private static VisorTipKey Cap(string text) => new VisorTipKey(VisorTipCell.Keycap, text);

        // The key cap's text: the six numpad keys by their control; the eleven marks by their word wherever the layout puts
        // them; any other single mark as the control's name (the mark itself with no control); the rest as written.
        private static string Word(string token, string control)
        {
            if (control != null)
            {
                if (Is(control, "numpadDivide"))
                    return "NUM SLASH";
                if (Is(control, "numpadMultiply"))
                    return "NUM STAR";
                if (Is(control, "numpadMinus"))
                    return "NUM MINUS";
                if (Is(control, "numpadPlus"))
                    return "NUM PLUS";
                if (Is(control, "numpadPeriod"))
                    return "NUM PERIOD";
                if (Is(control, "numpadEquals"))
                    return "NUM EQUALS";
            }

            switch (token)
            {
                case "`": return "BACKTICK";
                case "'": return "QUOTE";
                case ",": return "COMMA";
                case ".": return "PERIOD";
                case ";": return "SEMICOLON";
                case "/": return "SLASH";
                case "\\": return "BACKSLASH";
                case "[": return "L BRACKET";
                case "]": return "R BRACKET";
                case "-": return "MINUS";
                case "=": return "EQUALS";
            }

            if (token.Length == 1 && !char.IsLetterOrDigit(token[0]) && !string.IsNullOrEmpty(control))
                return control.ToUpperInvariant();

            return token.ToUpperInvariant();
        }

        private static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
