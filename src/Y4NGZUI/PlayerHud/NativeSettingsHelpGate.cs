namespace Y4NGZUI
{
    /// <summary>
    /// #1882 C2: when the settings page's help line rewrites its text. It writes when the row it describes changes,
    /// and again for the same row after <see cref="MarkDirty"/>: a row's description can follow what is loaded and
    /// which theme draws (<c>HudSettingsControl.DescriptionSource</c>), so an ownership change while the row stays
    /// hovered or selected must show the current text. Allocation-free; the text is read only when this says write.
    /// Engine-free, so GlobalUiToggleRegression drives the same-row case.
    /// </summary>
    internal sealed class NativeSettingsHelpGate
    {
        private object _shown;
        private bool _dirty;

        /// <summary>The row's text may have changed: the next frame rewrites it even for the same row.</summary>
        internal void MarkDirty() => _dirty = true;

        /// <summary>The help line was disabled or re-enabled: nothing is shown and nothing is pending.</summary>
        internal void Reset()
        {
            _shown = null;
            _dirty = false;
        }

        /// <summary>
        /// True when this frame's <paramref name="row"/> (null for none) must be written: it is not the row already
        /// shown, or the text was marked dirty since. Records the row and clears the mark.
        /// </summary>
        internal bool ShouldWrite(object row)
        {
            if (ReferenceEquals(row, _shown) && !_dirty)
                return false;

            _shown = row;
            _dirty = false;
            return true;
        }
    }
}
