using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 B1: Hairline's hold on vanilla's boot banner, <c>IngamePlayerHUD/BottomMiddle/SystemsOnline</c>, the
    /// <c>SYSTEMS ONLINE</c> line that plays as the ship loads. The text reads <c>Y4NGZ UI</c> with the plugin
    /// version in InkDim after it, in Hairline's font, over a hairline rule; the dialogue-box frame
    /// (<c>Image (1)</c>) is hidden. Vanilla keeps the timing: its <c>SpawnUI</c> clip still toggles the object and
    /// fades the HUD, and nothing here runs per frame.
    ///
    /// <para>Every stock write goes through the <see cref="HudStockRestoreLedger"/>, so <see cref="Restore"/> hands the
    /// text back as the game last set it. The frame is hidden by a suppression hold on its <c>CanvasGroup</c> (never
    /// <c>SetActive</c> or a write to its Image or Animator, which animate every frame). Engine-light: the suites
    /// link this file.</para>
    /// </summary>
    internal sealed class HairlineBootLine
    {
        /// <summary>The suppression holder for the stock frame.</summary>
        internal const string Holder = "hairline-boot-line";

        /// <summary>The rule's object name, under the text.</summary>
        internal const string RuleName = "HairlineBootRule";

        /// <summary>The line's first words; the version follows in InkDim.</summary>
        internal const string Label = "Y4NGZ UI";

        private const string TextName = "TipLeft1";
        private const string FrameName = "Image (1)";
        private const string FontKey = "font";
        private const string ColorKey = "color";
        private const string RichTextKey = "richText";
        private const string OverrideColorTagsKey = "overrideColorTags";
        private const string TextKey = "text";

        // The gap between the text's bottom and the rule, in 1080p pixels.
        private const float RuleGapPx = 4f;

        // TMP's alignment value keeps the horizontal part in its low byte: Left 1, Center 2, Right 4, Justified 8,
        // Flush 16, Geometry 32; the vertical part is in the next byte: Top 1, Middle 2, Bottom 4, then the baselines.
        private const int ByteMask = 0xFF;
        private const int VerticalShift = 8;
        private const int HorizontalRight = 4;
        private const int HorizontalLeft = 1;
        private const int HorizontalFlush = 16;
        private const int HorizontalJustified = 8;
        private const int VerticalTop = 1;
        private const int VerticalBottom = 4;

        private readonly HudStockRestoreLedger _ledger = new HudStockRestoreLedger();
        private readonly TMP_Text _text;
        private Image _rule;
        private CanvasGroup _frameGroup;
        private bool _frameGroupAdded;
        private bool _restored;

        private HairlineBootLine(TMP_Text text)
        {
            _text = text;
        }

        /// <summary>Ledger entries that threw, over this line's lifetime; the host logs the first once.</summary>
        internal int Failures => _ledger.Failures;

        /// <summary>
        /// Styles <paramref name="systemsOnline"/>'s text, hides its frame and draws the rule. Returns null when
        /// the object or its <c>TipLeft1</c> is missing. A null <paramref name="font"/> keeps vanilla's.
        /// </summary>
        internal static HairlineBootLine Apply(Transform systemsOnline, TMP_FontAsset font, string version)
        {
            if (systemsOnline == null)
                return null;

            Transform textTransform = systemsOnline.Find(TextName);
            TMP_Text text = textTransform != null ? textTransform.GetComponent<TMP_Text>() : null;
            if (text == null)
                return null;

            var line = new HairlineBootLine(text);
            try
            {
                line.StyleText(font, version);
                line.HideFrame(systemsOnline.Find(FrameName));
                line.BuildRule();
            }
            catch
            {
                // A later step threw: hand back what the earlier ones wrote, then let the host log it.
                line.Restore();
                throw;
            }
            return line;
        }

        /// <summary>
        /// The text <see cref="Apply"/> writes: <see cref="Label"/>, then the version at <see cref="HairlineStyle.InkDim"/>'s
        /// alpha. The text's color stays Ink, so the version is exactly InkDim.
        /// </summary>
        internal static string ThemedText(string version) =>
            string.IsNullOrEmpty(version) ? Label : Label + " " + AlphaTag(HairlineStyle.InkDim.a) + version;

        /// <summary>TMP's rich-text alpha tag for <paramref name="alpha"/> (0 to 1).</summary>
        internal static string AlphaTag(float alpha) =>
            "<alpha=#" + Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255).ToString("X2") + ">";

        /// <summary>True when <paramref name="target"/> is the styled text or the rule under it (the preset walks skip it).</summary>
        internal bool Owns(Transform target) =>
            !_restored && target != null && _text != null && target.IsChildOf(_text.transform);

        /// <summary>
        /// Destroys the rule, releases the frame and writes the stock text properties back. Idempotent; every
        /// step tolerates objects the scene already destroyed.
        /// </summary>
        internal void Restore()
        {
            if (_restored)
                return;
            _restored = true;

            if (_rule != null)
            {
                _rule.transform.SetParent(null, false);
                UnityEngine.Object.Destroy(_rule.gameObject);
            }
            _rule = null;

            if (_frameGroup != null)
            {
                HudSuppressionRegistry.Release(_frameGroup, Holder);
                if (_frameGroupAdded && !HudSuppressionRegistry.IsSuppressed(_frameGroup))
                    UnityEngine.Object.Destroy(_frameGroup);
            }
            _frameGroup = null;

            // Release(group) cannot release a destroyed Unity handle; holder-wide cleanup can. One boot line
            // exists at a time, so the holder is this line's alone.
            HudSuppressionRegistry.ReleaseAll(Holder);

            _ledger.RestoreAll();
        }

        private void StyleText(TMP_FontAsset font, string version)
        {
            TMP_Text text = _text;
            Func<bool> alive = () => text != null;

            if (font != null)
            {
                var themed = new FontPair(font, font.material);
                _ledger.Apply(text, FontKey,
                    () => new FontPair(text.font, text.fontSharedMaterial),
                    pair => pair.WriteTo(text),
                    _ => themed,
                    alive);
            }

            _ledger.Apply(text, ColorKey,
                () => text.color,
                value => text.color = value,
                _ => HairlineStyle.Ink,
                alive);
            _ledger.Apply(text, RichTextKey,
                () => text.richText,
                value => text.richText = value,
                _ => true,
                alive);
            _ledger.Apply(text, OverrideColorTagsKey,
                () => text.overrideColorTags,
                value => text.overrideColorTags = value,
                _ => false,
                alive);

            string themedText = ThemedText(version);
            _ledger.Apply(text, TextKey,
                () => text.text,
                value => text.text = value,
                _ => themedText,
                alive);
        }

        // A suppression hold on a CanvasGroup beside the frame's own Image and Animator, which stay untouched.
        private void HideFrame(Transform frame)
        {
            if (frame == null)
                return;

            CanvasGroup group = frame.GetComponent<CanvasGroup>();
            if (group == null)
            {
                group = frame.gameObject.AddComponent<CanvasGroup>();
                _frameGroupAdded = true;
            }

            _frameGroup = group;
            HudSuppressionRegistry.Suppress(group, Holder);
        }

        // One stroke under the text, as wide as the themed text renders and on the side its alignment sets.
        private void BuildRule()
        {
            var rect = _text.transform as RectTransform;
            if (rect == null)
                return;

            float pixel = HairlineChrome.LocalPer1080Px(rect);
            Vector2 size = _text.GetPreferredValues(_text.text);
            int alignment = (int)_text.alignment;
            int horizontal = alignment & ByteMask;
            int vertical = (alignment >> VerticalShift) & ByteMask;

            float anchorX = 0.5f;
            if ((horizontal & (HorizontalLeft | HorizontalJustified | HorizontalFlush)) != 0)
                anchorX = 0f;
            else if ((horizontal & HorizontalRight) != 0)
                anchorX = 1f;

            // The rule's top edge sits the gap under the rendered text's bottom: the rect's bottom edge for
            // Bottom, its centre less half the text for Middle and the baselines, its top less the text for Top.
            float anchorY;
            float drop;
            if ((vertical & VerticalTop) != 0)
            {
                anchorY = 1f;
                drop = size.y;
            }
            else if ((vertical & VerticalBottom) != 0)
            {
                anchorY = 0f;
                drop = 0f;
            }
            else
            {
                anchorY = 0.5f;
                drop = size.y * 0.5f;
            }

            var anchor = new Vector2(anchorX, anchorY);
            Image rule = HairlineChrome.CreateLine(_text.transform, RuleName, HairlineStyle.InkDim,
                anchor, anchor, Vector2.zero, Vector2.zero);
            RectTransform ruleRect = rule.rectTransform;
            ruleRect.pivot = new Vector2(anchorX, 1f);
            ruleRect.anchoredPosition = new Vector2(0f, -(drop + RuleGapPx * pixel));
            ruleRect.sizeDelta = new Vector2(Mathf.Max(0f, size.x), HairlineStyle.StrokePx * pixel);
            _rule = rule;
        }

        /// <summary>A TMP text's font and shared material, tracked and restored as one stock value.</summary>
        private readonly struct FontPair : IEquatable<FontPair>
        {
            private readonly TMP_FontAsset _font;
            private readonly Material _material;

            internal FontPair(TMP_FontAsset font, Material material)
            {
                _font = font;
                _material = material;
            }

            /// <summary>Font first: TMP may swap in the font's own material, which the pair's material then replaces.</summary>
            internal void WriteTo(TMP_Text text)
            {
                if ((object)_font != null)
                    text.font = _font;
                if ((object)_material != null)
                    text.fontSharedMaterial = _material;
            }

            public bool Equals(FontPair other) =>
                ReferenceEquals(_font, other._font) && ReferenceEquals(_material, other._material);

            public override bool Equals(object obj) => obj is FontPair other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    return ((object)_font != null ? _font.GetHashCode() * 397 : 0)
                        ^ ((object)_material != null ? _material.GetHashCode() : 0);
                }
            }
        }
    }
}
