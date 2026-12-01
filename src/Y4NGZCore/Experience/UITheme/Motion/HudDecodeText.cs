using TMPro;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// Writes a <see cref="HudDecodeLine"/>'s output into one TextMeshPro text, only when the line's output changed
    /// since this text last took it.
    /// </summary>
    internal sealed class HudDecodeText
    {
        private readonly TMP_Text _text;
        private HudDecodeLine _line;
        private int _version;

        internal HudDecodeText(TMP_Text text)
        {
            _text = text;
            if (_text != null)
                _text.richText = true;
        }

        /// <summary>Takes <paramref name="line"/>'s output into the text unless this text already shows that version of it.</summary>
        internal void Write(HudDecodeLine line)
        {
            if (_text == null || line == null || (ReferenceEquals(_line, line) && _version == line.Version))
                return;

            _line = line;
            _version = line.Version;
            _text.SetCharArray(line.Chars, 0, line.Length);
        }
    }
}
