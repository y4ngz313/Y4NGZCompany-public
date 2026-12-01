using System;
using System.Collections.Generic;
using TMPro;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    internal struct PromptCompositionInput
    {
        internal HudSurfaceOwner Owner;
        internal string Cursor;
        internal IReadOnlyList<TextMeshProUGUI> External;
        internal TextMeshProUGUI[] Raw;
        // Which raw lines still hold vanilla's own text; only those get their keys rewritten. Null rewrites none.
        internal ControlTipProvenance Provenance;
        // The engine frame of this composition; the provenance reads its lines at it.
        internal int Frame;
        internal Dictionary<string, string> Persistent;
        internal Func<string> PlayerMenu;
        internal IReadOnlyList<string> PostKeys;
        internal Dictionary<string, string[]> PostBlocks;
        internal bool SuppressWeaponPrompts;
        // #1631 (SB1): [Elements] Control Tips = Never with no critical prompt up drops the raw control-tip rows.
        internal bool HideRawControlTips;
    }

    /// <summary>Composes the live source and registered producer rows into one bounded stack.</summary>
    internal sealed class PromptComposer
    {
        private readonly Func<string, string> _normalize;
        private readonly Func<string, bool> _suppressWeaponPrompt;
        private readonly Func<string, string> _rewriteRaw;
        private readonly bool[] _rewriteRows;
        private readonly Dictionary<string, string[]> _externalLines =
            new Dictionary<string, string[]>(StringComparer.Ordinal);

        internal PromptComposer(int capacity, Func<string, string> normalize,
            Func<string, bool> suppressWeaponPrompt, Func<string, string> rewriteRaw)
        {
            _rewriteRows = new bool[capacity];
            _normalize = normalize;
            _suppressWeaponPrompt = suppressWeaponPrompt;
            _rewriteRaw = rewriteRaw;
        }

        /// <summary>Line 0 of the last <see cref="Compose"/> is the cursor tip.</summary>
        internal bool CursorLine { get; private set; }

        internal int Compose(in PromptCompositionInput input, string[] output, out bool availableAction)
        {
            for (int i = 0; i < output.Length; i++)
            {
                output[i] = string.Empty;
                _rewriteRows[i] = false;
            }
            // #1614 (S2): under a Stock owner Y4NGZUI draws no row of its own; ComposeStockColumn feeds vanilla's column.
            if (PromptPresentationPolicy.UsesStockColumn(input.Owner))
            {
                availableAction = false;
                CursorLine = false;
                return 0;
            }
            int count = 0;
            string cursor = _normalize(input.Cursor);
            availableAction = !string.IsNullOrWhiteSpace(cursor);
            CursorLine = PromptPresentationPolicy.AppendDistinct(output, ref count, cursor, false, input.Owner);

            // Spectator controls keep their priority over generic hints, including their authored
            // multiline order. Source discovery/suppression stays in the Unity adapter.
            if (input.External != null)
            {
                for (int i = input.External.Count - 1; i >= 0 && count < output.Length; i--)
                {
                    TextMeshProUGUI source = input.External[i];
                    if (source == null || string.IsNullOrWhiteSpace(source.text))
                        continue;
                    string[] lines = ExternalLines(source.text);
                    for (int j = 0; j < lines.Length && count < output.Length; j++)
                        PromptPresentationPolicy.AppendDistinct(output, ref count, lines[j], false, input.Owner);
                }
            }

            if (PromptPresentationPolicy.ComposesRawControlTips(input.Owner, input.HideRawControlTips) && input.Raw != null)
            {
                for (int i = 0; i < input.Raw.Length && count < output.Length; i++)
                {
                    TextMeshProUGUI source = input.Raw[i];
                    if (source == null)
                        continue;
                    string text = _normalize(source.text);
                    if (input.SuppressWeaponPrompts && _suppressWeaponPrompt(text))
                        continue;
                    if (PromptPresentationPolicy.AppendDistinct(output, ref count, text, true, input.Owner)
                        && input.Provenance != null && input.Provenance.Holds(i, source.text, input.Frame))
                        _rewriteRows[count - 1] = true;
                }
            }

            int beforePersistent = count;
            if (input.Persistent != null)
            {
                foreach (KeyValuePair<string, string> pair in input.Persistent)
                {
                    if (count >= output.Length)
                        break;
                    PromptPresentationPolicy.AppendDistinct(output, ref count, pair.Value, false, input.Owner);
                }
            }
            if (count > beforePersistent)
                availableAction = true;

            // Resolve at its actual place in the stack, after persistent producers have contributed.
            string playerMenu = input.PlayerMenu?.Invoke();
            if (!string.IsNullOrWhiteSpace(playerMenu))
            {
                availableAction = true;
                PromptPresentationPolicy.AppendDistinct(output, ref count, playerMenu, false, input.Owner);
            }

            int beforePost = count;
            if (input.PostKeys != null && input.PostBlocks != null)
            {
                for (int k = 0; k < input.PostKeys.Count && count < output.Length; k++)
                {
                    if (!input.PostBlocks.TryGetValue(input.PostKeys[k], out string[] block))
                        continue;
                    for (int i = 0; i < block.Length && count < output.Length; i++)
                        PromptPresentationPolicy.AppendDistinct(output, ref count, block[i], false, input.Owner);
                }
            }
            if (count > beforePost)
                availableAction = true;

            // Deduplicate authored text before keycaps; a matching independent producer must not
            // gain rewriting simply because vanilla also offers that action. A raw line a mod wrote
            // itself is shown as written.
            for (int i = 0; i < count; i++)
            {
                if (_rewriteRows[i])
                    output[i] = _rewriteRaw(output[i]);
            }
            return count;
        }

        /// <summary>
        /// #1614 (S2): the producer lines (persistent prompts, the player-menu line, post-player-menu blocks) that go
        /// into vanilla's own control-tip column while ControlTips is Stock. No cursor, source or raw rows and no
        /// normalisation: vanilla's column shows them as authored. Zero rows under any other owner.
        /// </summary>
        internal int ComposeStockColumn(in PromptCompositionInput input, string[] output)
        {
            for (int i = 0; i < output.Length; i++)
                output[i] = string.Empty;
            if (!PromptPresentationPolicy.UsesStockColumn(input.Owner))
                return 0;

            int count = 0;
            if (input.Persistent != null)
            {
                foreach (KeyValuePair<string, string> pair in input.Persistent)
                {
                    if (count >= output.Length)
                        break;
                    PromptPresentationPolicy.AppendDistinct(output, ref count, pair.Value, false, input.Owner);
                }
            }

            PromptPresentationPolicy.AppendDistinct(output, ref count, input.PlayerMenu?.Invoke(), false, input.Owner);

            if (input.PostKeys != null && input.PostBlocks != null)
            {
                for (int k = 0; k < input.PostKeys.Count && count < output.Length; k++)
                {
                    if (!input.PostBlocks.TryGetValue(input.PostKeys[k], out string[] block))
                        continue;
                    for (int i = 0; i < block.Length && count < output.Length; i++)
                        PromptPresentationPolicy.AppendDistinct(output, ref count, block[i], false, input.Owner);
                }
            }
            return count;
        }

        internal void ClearCache() => _externalLines.Clear();

        private string[] ExternalLines(string text)
        {
            if (_externalLines.TryGetValue(text, out string[] lines))
                return lines;
            lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
                lines[i] = _normalize(lines[i]);
            if (_externalLines.Count >= 64)
                _externalLines.Clear();
            _externalLines[text] = lines;
            return lines;
        }
    }
}
