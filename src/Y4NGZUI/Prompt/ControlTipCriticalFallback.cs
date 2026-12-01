using System;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1631 (SB1), TEMPORARY: delete once Y4NGZMonsters' Cook calls <see cref="HudCriticalPrompt"/> itself. The Cook
    /// writes <c>ChangeControlTip(0, "Mash [E] to escape (N%)", clearAllOther: true)</c> every 0.25 s while the victim is
    /// in the cauldron and knows nothing of the seam yet, so its write stands in for <c>Begin</c>. The end condition is
    /// a superset of the Cook's own "slot 0 set to empty": any control-tip write that leaves slot 0 without the escape
    /// text ends it (ClearControlTips included), and a new HUDManager clears the seam, so this owner can never be left
    /// active. Engine-free; the patches pass slot 0's text after each vanilla writer.
    /// </summary>
    internal static class ControlTipCriticalFallback
    {
        internal const string Owner = "cook-fallback";

        // Ordinal, case-insensitive; survives the controller remap of [E].
        private const string EscapeText = "to escape";

        /// <summary>
        /// After a vanilla control-tip writer: <paramref name="slot0"/> is control tip line 0's text now;
        /// <paramref name="clearingSlot0Write"/> is true for a <c>ChangeControlTip(0, ..., clearAllOther: true)</c>.
        /// </summary>
        internal static void Observe(string slot0, bool clearingSlot0Write)
        {
            if (slot0 == null || slot0.IndexOf(EscapeText, StringComparison.OrdinalIgnoreCase) < 0)
                HudCriticalPrompt.End(Owner);
            else if (clearingSlot0Write)
                HudCriticalPrompt.Begin(Owner);
        }
    }
}
