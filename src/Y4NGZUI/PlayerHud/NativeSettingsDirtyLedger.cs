namespace Y4NGZUI
{
    /// <summary>
    /// #1884 (R2b): who set the game's one unsaved-settings flag (<c>IngamePlayerSettings.changesNotApplied</c>, the
    /// flag that turns the stock Back into DISCARD). The HUD settings page marks it for its own edits between
    /// <see cref="BeginOwnMark"/> and <see cref="EndOwnMark"/>; any other mark (a stock row, a key rebind, another
    /// mod's page) makes <see cref="OthersDirty"/> true until the game clears the flag (stock Confirm, Discard or
    /// Set to defaults). The page's Back (<see cref="NativeSettingsPageBack"/>) clears the flag only through
    /// <see cref="MayClear"/>. Engine-free; one instance lives as long as the plugin.
    /// </summary>
    internal sealed class NativeSettingsDirtyLedger
    {
        private bool _ownMark;

        /// <summary>
        /// Whether every write of the flag reaches <see cref="OnStockMark"/> (the hook is installed). While false the
        /// page never clears the flag.
        /// </summary>
        internal bool Tracked { get; private set; }

        /// <summary>Whether a mark outside the page's own scope set the flag since the game last cleared it.</summary>
        internal bool OthersDirty { get; private set; }

        /// <summary>
        /// The hook is installed: every later write is seen. A flag already set (<paramref name="alreadyMarked"/>)
        /// counts as another's mark, since nobody saw who set it.
        /// </summary>
        internal void Track(bool alreadyMarked)
        {
            Tracked = true;
            OthersDirty = alreadyMarked;
        }

        /// <summary>The page is about to mark the flag for its own edit.</summary>
        internal void BeginOwnMark() => _ownMark = true;

        /// <summary>The page's own mark is done; later marks are another's again.</summary>
        internal void EndOwnMark() => _ownMark = false;

        /// <summary>
        /// One write of the flag (the hook calls it before the game's setter runs): false (stock Confirm, Discard,
        /// Set to defaults) clears <see cref="OthersDirty"/>; true outside the page's own mark sets it.
        /// </summary>
        internal void OnStockMark(bool visible)
        {
            if (!visible)
                OthersDirty = false;
            else if (!_ownMark)
                OthersDirty = true;
        }

        /// <summary>
        /// Whether the page's Back may clear the flag: it is set (<paramref name="flagSet"/>), every write is seen and
        /// only the page's own marks set it.
        /// </summary>
        internal bool MayClear(bool flagSet) => flagSet && Tracked && !OthersDirty;
    }
}
