using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// The plugin's design tokens: one vocabulary for the type scale and palette reads every
    /// Y4NGZUI surface draws from. Values are the ones already in use, so naming them changes no
    /// pixels; the colors forward to <see cref="UiTheme"/> so a preset change is never left
    /// behind in a baked hex.
    /// </summary>
    internal static class Y4ngzUiStyle
    {
        // Type scale: the interaction control tips.
        internal const float ControlTextSize = 24f;

        // The tighter inset a frame keeps from the content it surrounds.
        internal const float FrameInset = 4f;

        internal static Color Accent => UiTheme.Accent;
        internal static Color Dim => UiTheme.Dim;
        internal static Color Faint => UiTheme.Faint;
        internal static Color Panel => UiTheme.Panel;
        internal static Color White => UiTheme.White;
        internal static Color Muted => UiTheme.Muted;
        internal static Color Warning => UiTheme.Warning;
        internal static Color Danger => UiTheme.Danger;

        internal static Color CurrentAccentColor => UiTheme.Accent;

        internal static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }
    }
}
