namespace Y4NGZUI
{
    /// <summary>
    /// #1884 (R2b): the HUD settings page's own "&gt; Back". It drops every edit the page staged and restores its
    /// previews; it never saves or discards the game's own settings, so unsaved stock edits stay staged. Engine-free.
    /// </summary>
    internal static class NativeSettingsPageBack
    {
        /// <summary>
        /// Drops every staged row (sibling plugins' rows included) through the registry's Discard, which previews each
        /// previewed row's saved value at once. Returns whether the caller clears the game's unsaved flag
        /// (<paramref name="flagSet"/> is its value now): only when it is set and only the page's own marks set it
        /// (<see cref="NativeSettingsDirtyLedger.MayClear"/>).
        /// </summary>
        internal static bool Run(NativeSettingsRegistry registry, NativeSettingsDirtyLedger ledger, bool flagSet)
        {
            registry.Discard();
            return ledger.MayClear(flagSet);
        }
    }
}
