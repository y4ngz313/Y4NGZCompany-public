using System;

namespace Y4NGZUI
{
    // Only the control-tip tokens translated by HUDManager.ChangeControlTip* are handled here, and only on a line that
    // still holds the text those writers last set (ControlTipProvenance); a line another mod wrote is shown as written.
    // Cursor tips use a different vanilla translation table and must not pass through this policy.
    // That translation turns every [RMB] into [LMB] (keyboard) or [R-Trigger] (controller), so a
    // held-item tip never reaches the HUD lines as [RMB]; the one vanilla [RMB] line is the HUD
    // prefab's own untranslated "Scan : [RMB]", which names PingScan.
    // The game binds ItemSecondaryUse to Q ([Q], [D-pad down]) and ItemTertiaryUse to E ([E], [D-pad up]).
    internal static class ControlTipBindingPolicy
    {
        /// <summary>
        /// True when <paramref name="tip"/> ends in a token: its last <c>[...]</c>, with no <c>[</c> before it, at the start or
        /// after a space or <c>:</c>, followed by nothing but spaces or <c>(Hold)</c>. A bind on a bracket key is that bracket
        /// between the token's own, so <c>[[]</c> is the token <c>[</c> and <c>[]]</c> the token <c>]</c>. <paramref name="label"/>
        /// is the text left of the token without its trailing spaces and colon (the whole tip when there is no token),
        /// <paramref name="token"/> the text between the brackets as written (null when there is none).
        /// </summary>
        internal static bool TrySplit(string tip, out string label, out string token, out bool hold)
        {
            if (!TryFindToken(tip, out int tokenStart, out int tokenEnd, out hold))
            {
                label = tip;
                token = null;
                return false;
            }
            label = tip.Substring(0, LabelEnd(tip, tokenStart));
            token = tip.Substring(tokenStart + 1, tokenEnd - tokenStart - 1);
            return true;
        }

        internal static string Rewrite(string tip,
            string discard, string activate, string secondary, string tertiary, string scan)
        {
            if (!TryFindToken(tip, out int tokenStart, out int tokenEnd, out _))
                return tip;

            string glyph = null;
            if (Matches(tip, tokenStart, tokenEnd, "RMB") && IsScanLabel(tip, tokenStart))
                glyph = scan; // Unresolved PingScan keeps vanilla's text, never another action's key.
            else if (Matches(tip, tokenStart, tokenEnd, "G") ||
                Matches(tip, tokenStart, tokenEnd, "B"))
                glyph = discard;
            else if (Matches(tip, tokenStart, tokenEnd, "E") ||
                Matches(tip, tokenStart, tokenEnd, "D-pad up"))
                glyph = tertiary;
            else if (Matches(tip, tokenStart, tokenEnd, "Q") ||
                Matches(tip, tokenStart, tokenEnd, "D-pad down"))
                glyph = secondary;
            else if (Matches(tip, tokenStart, tokenEnd, "LMB") ||
                Matches(tip, tokenStart, tokenEnd, "RMB") ||
                Matches(tip, tokenStart, tokenEnd, "Y") ||
                Matches(tip, tokenStart, tokenEnd, "R-Trigger"))
                glyph = activate;

            if (string.IsNullOrEmpty(glyph))
                return tip;

            // No allocation when the vanilla hint already names the effective binding.
            if (glyph.Length == tokenEnd - tokenStart - 1 &&
                string.Compare(tip, tokenStart + 1, glyph, 0, glyph.Length, StringComparison.Ordinal) == 0)
                return tip;

            return tip.Substring(0, tokenStart) + "[" + glyph + "]" + tip.Substring(tokenEnd + 1);
        }

        // The label before the token, with its separating spaces and colon trimmed, is exactly "Scan".
        private static bool IsScanLabel(string tip, int tokenStart)
        {
            const string scanLabel = "Scan";
            return LabelEnd(tip, tokenStart) == scanLabel.Length &&
                string.Compare(tip, 0, scanLabel, 0, scanLabel.Length, StringComparison.Ordinal) == 0;
        }

        private static bool TryFindToken(string tip, out int tokenStart, out int tokenEnd, out bool hold)
        {
            tokenEnd = -1;
            hold = false;
            tokenStart = string.IsNullOrEmpty(tip) ? -1 : tip.LastIndexOf('[');
            if (tokenStart < 0)
                return false;
            // "[[]": the token's own bracket opens before the bound '['.
            if (tokenStart > 0 && tip[tokenStart - 1] == '[' && tokenStart + 1 < tip.Length && tip[tokenStart + 1] == ']')
                tokenStart--;
            if ((tokenStart > 0 && tip[tokenStart - 1] != ' ' && tip[tokenStart - 1] != ':') || tip.IndexOf('[', 0, tokenStart) >= 0)
                return false;
            tokenEnd = tip.IndexOf(']', tokenStart + 1);
            // "[]]": the token's own bracket closes after the bound ']'.
            if (tokenEnd == tokenStart + 1 && tokenEnd + 1 < tip.Length && tip[tokenEnd + 1] == ']')
                tokenEnd++;
            return tokenEnd >= 0 && HasOnlyHoldSuffix(tip, tokenEnd + 1, out hold);
        }

        // Where the label ends: the token's start less the spaces and colons that separate it.
        private static int LabelEnd(string tip, int tokenStart)
        {
            int end = tokenStart;
            while (end > 0 && (tip[end - 1] == ' ' || tip[end - 1] == ':'))
                end--;
            return end;
        }

        private static bool HasOnlyHoldSuffix(string tip, int start, out bool hold)
        {
            while (start < tip.Length && tip[start] == ' ')
                start++;
            hold = false;
            if (start == tip.Length)
                return true;
            const string holdSuffix = "(Hold)";
            hold = tip.Length - start == holdSuffix.Length &&
                string.Compare(tip, start, holdSuffix, 0, holdSuffix.Length, StringComparison.OrdinalIgnoreCase) == 0;
            return hold;
        }

        private static bool Matches(string tip, int start, int end, string token)
        {
            return end - start - 1 == token.Length &&
                string.Compare(tip, start + 1, token, 0, token.Length, StringComparison.Ordinal) == 0;
        }
    }
}
