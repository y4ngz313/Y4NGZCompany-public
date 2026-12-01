using TMPro;
using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>Makes the frame's labels from an engine-free text style.</summary>
    internal static class VisorPaint
    {
        /// <summary>The label for <paramref name="text"/> under <paramref name="parent"/>: its cap, alignment, spacing and colour.</summary>
        internal static VisorFrameLabel Label(Transform parent, TMP_FontAsset font, in VisorText text)
        {
            TextAlignmentOptions alignment = text.Align == VisorAlign.Right ? TextAlignmentOptions.BaselineRight
                : text.Align == VisorAlign.Centre ? TextAlignmentOptions.Baseline
                : TextAlignmentOptions.BaselineLeft;
            var label = new VisorFrameLabel(parent, text.Text ?? text.Kind.ToString(), font, text.Cap, text.Level, alignment,
                text.Colour);
            label.SetSpacing(text.Spacing);
            return label;
        }
    }
}
