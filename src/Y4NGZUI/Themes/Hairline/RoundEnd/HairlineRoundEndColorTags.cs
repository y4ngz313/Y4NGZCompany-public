namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 (H3): one restyled round-end text's <c>TMP_Text.overrideColorTags</c>, restored on detach
    /// like the theme's other borrowed text properties. Another mod may write
    /// <c>&lt;color&gt;</c> tags into a text the theme draws in Ink (the XP box's rank name and counter),
    /// and a tag beats the vertex color; with <c>overrideColorTags</c> set the vertex color wins. An
    /// entry that ignores color tags sets it while applied and puts back the value it found; any other
    /// entry leaves it as it is. Engine-free (the text's live value goes in, the value to leave on it
    /// comes out), so the rows run it for real.
    /// </summary>
    internal sealed class HairlineRoundEndColorTags
    {
        private bool _applied;
        private bool _original;

        /// <summary>A text that ignores color tags while restyled when <paramref name="ignore"/>, else one left alone.</summary>
        internal HairlineRoundEndColorTags(bool ignore)
        {
            Ignores = ignore;
        }

        /// <summary>Whether the text ignores color tags while restyled; when false the text's setting is never read or written.</summary>
        internal bool Ignores { get; }

        /// <summary>
        /// The text's <c>overrideColorTags</c> once applied, given its <paramref name="live"/> value: true
        /// for a text that ignores color tags, else <paramref name="live"/>. The first apply's value, and a
        /// later one that is not the true this wrote (a consumer's), becomes the value to put back.
        /// </summary>
        internal bool Apply(bool live)
        {
            if (!Ignores)
                return live;
            if (!_applied || !live)
                _original = live;
            _applied = true;
            return true;
        }

        /// <summary>
        /// The text's <c>overrideColorTags</c> once restored, given its <paramref name="live"/> value: the
        /// value found on apply while the text still holds the true this wrote, else
        /// <paramref name="live"/> (a consumer's write is kept). A text left alone, or not applied, keeps
        /// <paramref name="live"/>; idempotent.
        /// </summary>
        internal bool Restore(bool live)
        {
            if (!Ignores || !_applied)
                return live;
            _applied = false;
            bool ours = live;
            return ours ? _original : live;
        }
    }
}
