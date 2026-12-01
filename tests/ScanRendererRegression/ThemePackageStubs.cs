using Y4NGZCompany.Experience.UITheme;

namespace ScanRendererRegression
{
    /// <summary>
    /// #1523 V1: Hairline takes effect only while a registered package reports itself available.
    /// This headless stand-in lets scenarios publish that theme; it draws nothing.
    /// </summary>
    internal sealed class StubThemePackage : HudThemePackage
    {
        internal StubThemePackage(HudTheme theme, string displayName)
            : base(theme, displayName)
        {
        }

        public override bool IsAvailable => true;
    }
}
