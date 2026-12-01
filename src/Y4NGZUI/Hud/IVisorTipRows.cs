namespace Y4NGZUI
{
    /// <summary>One composed control tip line, split for a view that draws key pictures. Engine-free.</summary>
    internal readonly struct ControlTipRow
    {
        /// <summary>The text left of the token without its trailing spaces and colon; the whole line when it ends in no token.</summary>
        internal readonly string Label;

        /// <summary>The text between the brackets as written; null when the line ends in no token.</summary>
        internal readonly string Token;

        /// <summary>
        /// The bound control's path on the active device (<c>&lt;Keyboard&gt;/g</c>); null for a token no single bound control
        /// stands behind (no bind, or a composite such as WASD).
        /// </summary>
        internal readonly string Path;

        /// <summary>The line ended in <c>(Hold)</c>.</summary>
        internal readonly bool Hold;

        /// <summary>The active device was a controller when the row was described.</summary>
        internal readonly bool Pad;

        /// <summary>The line is the composed cursor tip (line 0), which the cursor itself shows at the same moment.</summary>
        internal readonly bool Cursor;

        internal ControlTipRow(string label, string token, string path, bool hold, bool pad, bool cursor)
        {
            Label = label;
            Token = token;
            Path = path;
            Hold = hold;
            Pad = pad;
            Cursor = cursor;
        }

        /// <summary>This row marked as the cursor tip; the same strings.</summary>
        internal ControlTipRow AsCursor() => new ControlTipRow(Label, Token, Path, Hold, Pad, true);
    }

    /// <summary>
    /// What a control tips view implements beyond Core's <c>IHudControlTipsView</c> to draw each line as a label and key
    /// pictures: the replay hands it every composed line's row beside the <c>SetLine</c> calls. The array is the overlay's
    /// own: a view reads what it needs inside the call and never keeps the array.
    /// </summary>
    internal interface IVisorTipRows
    {
        /// <summary>
        /// Every composed line in order, not limited by the row budget; called once per replay before <c>SetCursor</c>.
        /// <paramref name="entrance"/> and <paramref name="idle"/> are the overlay's entrance and inactivity fades, each
        /// 0..1 and before HUD opacity: their product through <c>HudOpacity.Apply</c> is the alpha <c>SetLine</c> gets in
        /// the same replay. <paramref name="quiet"/> is the seconds since the overlay's last activity
        /// (<c>PromptPrefabReplay.QuietSeconds</c>), which an action the player can take does not hold at 0.
        /// <paramref name="cursor"/> is the cursor's state in the same replay; <c>SetCursor</c> gets only whether it shows.
        /// </summary>
        void SetRows(ControlTipRow[] rows, int count, float entrance, float idle, float quiet, PromptCursorState cursor);
    }
}
