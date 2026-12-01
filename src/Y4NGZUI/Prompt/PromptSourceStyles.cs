using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// #1614 (S2): the look each source text the prompt overlay restyles or hides (vanilla's cursor tip, a Poltergeist
    /// spectator-controls text) had before the overlay first touched it: every member the overlay's text style
    /// writes except the text itself (live content its owner rewrites), plus <c>enabled</c>. Captured once per
    /// instance; <see cref="RestoreAll"/> puts each live one back (ControlTips turning Stock, session reset,
    /// shutdown) and forgets them all, so a later restyle captures afresh.
    /// </summary>
    internal sealed class PromptSourceStyles
    {
        private readonly List<Snapshot> _snapshots = new List<Snapshot>(4);

        /// <summary>Records <paramref name="text"/>'s look unless it is already recorded. Call before the first write.</summary>
        internal void Capture(TextMeshProUGUI text)
        {
            if (text == null)
                return;
            for (int i = 0; i < _snapshots.Count; i++)
            {
                if (ReferenceEquals(_snapshots[i].Text, text))
                    return;
            }
            // A source destroyed with its HUD or spectator camera has nothing left to restore.
            for (int i = _snapshots.Count - 1; i >= 0; i--)
            {
                if (_snapshots[i].Text == null)
                    _snapshots.RemoveAt(i);
            }
            _snapshots.Add(new Snapshot(text));
        }

        internal void RestoreAll()
        {
            for (int i = 0; i < _snapshots.Count; i++)
            {
                if (_snapshots[i].Text != null)
                    _snapshots[i].Restore();
            }
            _snapshots.Clear();
        }

        private readonly struct Snapshot
        {
            internal readonly TextMeshProUGUI Text;
            private readonly TMP_FontAsset _font;
            private readonly float _fontSize;
            private readonly FontStyles _fontStyle;
            private readonly TextAlignmentOptions _alignment;
            private readonly float _characterSpacing;
            private readonly float _lineSpacing;
            private readonly bool _autoSizing;
            private readonly bool _wordWrapping;
            private readonly TextOverflowModes _overflow;
            private readonly bool _richText;
            private readonly Color _color;
            private readonly bool _enabled;

            internal Snapshot(TextMeshProUGUI text)
            {
                Text = text;
                _font = text.font;
                _fontSize = text.fontSize;
                _fontStyle = text.fontStyle;
                _alignment = text.alignment;
                _characterSpacing = text.characterSpacing;
                _lineSpacing = text.lineSpacing;
                _autoSizing = text.enableAutoSizing;
                _wordWrapping = text.enableWordWrapping;
                _overflow = text.overflowMode;
                _richText = text.richText;
                _color = text.color;
                _enabled = text.enabled;
            }

            // Writes only what differs, so restoring an untouched source dirties nothing.
            internal void Restore()
            {
                TextMeshProUGUI text = Text;
                if (_font != null && text.font != _font)
                    text.font = _font;
                if (!Mathf.Approximately(text.fontSize, _fontSize))
                    text.fontSize = _fontSize;
                if (text.fontStyle != _fontStyle)
                    text.fontStyle = _fontStyle;
                if (text.alignment != _alignment)
                    text.alignment = _alignment;
                if (!Mathf.Approximately(text.characterSpacing, _characterSpacing))
                    text.characterSpacing = _characterSpacing;
                if (!Mathf.Approximately(text.lineSpacing, _lineSpacing))
                    text.lineSpacing = _lineSpacing;
                if (text.enableAutoSizing != _autoSizing)
                    text.enableAutoSizing = _autoSizing;
                if (text.enableWordWrapping != _wordWrapping)
                    text.enableWordWrapping = _wordWrapping;
                if (text.overflowMode != _overflow)
                    text.overflowMode = _overflow;
                if (text.richText != _richText)
                    text.richText = _richText;
                if (text.color != _color)
                    text.color = _color;
                if (text.enabled != _enabled)
                    text.enabled = _enabled;
            }
        }
    }
}
