using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// The plugin's design tokens: one vocabulary for the type scale, meter geometry and
    /// palette reads every Y4NGZUI surface draws from. Values are the ones already in use,
    /// so naming them changes no pixels; the colors forward to <see cref="UiTheme"/> so a
    /// preset change is never left behind in a baked hex.
    /// </summary>
    internal static class Y4ngzUiStyle
    {
        // Type scale. Three steps, smallest first: captions and row labels, every meter value,
        // and the interaction control tips. Hierarchy between meters comes from bar geometry
        // and saturation, never from a larger number.
        internal const float CaptionTextSize = 12f;
        internal const float ValueTextSize = 14f;
        internal const float ControlTextSize = 24f;

        // Meter geometry. The primary and secondary meters are siblings of one anatomy: the
        // primary is taller and fully saturated, the secondary slimmer and washed out. Both
        // sit on the same bordered backplate and carry the same quarter notches.
        internal const float PrimaryBarHeight = 6f;
        internal const float SecondaryBarHeight = 4f;
        internal const float BackplatePadding = 1f;

        // Shared row columns: the label gutter every meter row reserves on the left, and the
        // right edge of the continuous tracks - values sit immediately after this edge so a
        // reading never floats detached from its meter.
        internal const float LabelColumnRightAnchor = 0.16f;
        internal const float BarTrackRightAnchor = 0.84f;

        // Standard insets: the horizontal breathing room a row's content keeps from its edge,
        // and the tighter one a frame keeps from the track it surrounds.
        internal const float RowInset = 6f;
        internal const float FrameInset = 4f;

        internal static Color Accent => UiTheme.Accent;
        internal static Color Dim => UiTheme.Dim;
        internal static Color Faint => UiTheme.Faint;
        internal static Color Panel => UiTheme.Panel;
        internal static Color White => UiTheme.White;
        internal static Color Muted => UiTheme.Muted;
        internal static Color Warning => UiTheme.Warning;
        internal static Color Danger => UiTheme.Danger;
        internal static Color Backplate => UiTheme.Palette.Backplate;
        internal static Color Border => UiTheme.Palette.Border;

        internal static Color CurrentAccentColor => UiTheme.Accent;

        internal static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }
    }
}
