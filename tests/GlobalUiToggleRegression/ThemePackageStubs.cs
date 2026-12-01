using Y4NGZCompany.Experience.UITheme;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 V1: Hairline takes effect only while a registered package reports itself available.
    /// This headless stand-in lets rows publish that theme; it draws nothing, so every surface keeps
    /// its consumer's own drawing.
    /// </summary>
    internal sealed class StubThemePackage : HudThemePackage
    {
        internal StubThemePackage(HudTheme theme, string displayName, bool available = true)
            : base(theme, displayName)
        {
            Available = available;
        }

        internal bool Available { get; set; }

        /// <summary>The renderer the package hands for the chat; null (the default) leaves the chat to its consumer.</summary>
        internal HudSurfaceRenderer ChatRenderer { get; set; }

        public override bool IsAvailable => Available;

        public override HudSurfaceRenderer GetRenderer(HudSurface surface) => surface == HudSurface.Chat ? ChatRenderer : null;
    }

    internal static class TestThemePackages
    {
        /// <summary>
        /// Registers an available Hairline stub. A theme slot that already holds a package keeps it,
        /// so calling this again is harmless.
        /// </summary>
        internal static void InstallCustomThemes()
        {
            HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline, "Hairline"));
        }

        // The Immersive stub the last successful InstallImmersive registered: what the slot holds while that package
        // stays registered.
        private static StubThemePackage _immersive;

        /// <summary>
        /// Registers an Immersive stub, available unless <paramref name="available"/> says otherwise, and returns the
        /// stub registered for the slot: the new one, or, when the slot already holds one (which it keeps), the one
        /// registered earlier.
        /// </summary>
        internal static StubThemePackage InstallImmersive(bool available = true)
        {
            var immersive = new StubThemePackage(HudTheme.Immersive, "Immersive", available);
            if (HudThemePackages.Register(immersive))
                _immersive = immersive;
            return _immersive;
        }
    }
}
