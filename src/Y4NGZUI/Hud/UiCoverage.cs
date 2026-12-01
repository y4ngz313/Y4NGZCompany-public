using System;
using BepInEx.Configuration;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    internal enum UiCoverageElement { Chat, Compass }

    /// <summary>
    /// The per-element coverage vocabulary (#704, option A): every optional vanilla surface
    /// Y4NGZUI covers carries one Auto/On/Off key, under <c>[Elements]</c> beside the other element keys. Auto yields the
    /// element to a competing mod when one is detected; On and Off ignore other HUD mods. Since #1523 these keys are
    /// the <see cref="HudSurfaceOwnership.ModeProvider"/> and the HUD theme sits above them:
    /// under Vanilla every surface resolves to the stock owner, so no coverage module engages.
    /// </summary>
    internal static class UiCoverageSettings
    {
        /// <summary>The section of the coverage modes and the compass visibility.</summary>
        internal const string ConfigSection = "Elements";

        internal static ConfigEntry<string> ChatCoverage { get; private set; }
        internal static ConfigEntry<string> CompassCoverage { get; private set; }
        internal static ConfigEntry<string> StatusTextCoverage { get; private set; }

        /// <summary>
        /// The compass strip's visibility choice. Hidden applies in every theme; Always is
        /// enforced only while Compass Coverage is active.
        /// </summary>
        internal static ConfigEntry<string> CompassVisibility { get; private set; }

        internal static bool HidesCompass =>
            string.Equals(CompassVisibility?.Value, "Hidden", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// ChatCoverage's resting opacity (<c>[Idle Fade] Chat Idle Opacity</c>), also used by the explicit Chat: Fade when
        /// idle choice in every theme. Follow and Never retain the coverage layer's settle policy.
        /// </summary>
        internal static ConfigEntry<float> ChatIdleOpacity { get; private set; }

        internal static event Action SettingsChanged;

        private static ConfigFile _config;

        internal static void BindConfig(ConfigFile config)
        {
            if (_config != null || config == null)
                return;

            _config = config;
            ChatCoverage = BindMode("Chat Coverage",
                "Restyles the game's chat log, input and typing indicator and controls how they fade. "
                + "Auto steps aside when another HUD mod handles the chat; On and Off ignore other HUD mods. "
                + "The Vanilla theme leaves the chat as the game draws it in every mode.");
            CompassCoverage = BindMode("Compass Coverage",
                "Restyles the game's compass strip and controls when it shows. "
                + "Auto steps aside when another HUD mod handles the compass; On and Off ignore other HUD mods. "
                + "The Vanilla theme leaves the compass as the game draws it in every mode.");
            StatusTextCoverage = BindMode("Status Text Coverage",
                "Restyles the notification queue, the hands-full notice and the clock frame. Quota text follows the color preset instead. "
                + "Auto steps aside when another HUD mod handles them; On and Off ignore other HUD mods. "
                + "The Vanilla theme leaves them as the game draws them in every mode.");

            CompassVisibility = _config.Bind(ConfigSection, "Compass Visibility", "Vanilla",
                new ConfigDescription(
                    "How the compass strip behaves. Vanilla keeps the game's fade (it shows on a scan, then fades back); "
                    + "Always keeps it readable while Compass Coverage is active; Hidden removes it in every theme.",
                    new AcceptableValueList<string>("Vanilla", "Always", "Hidden")));

            ChatIdleOpacity = _config.Bind(HudIdleFadeSettings.ConfigSection, "Chat Idle Opacity", 0f,
                new ConfigDescription(
                    "Opacity the chat rests at once it goes quiet, in place of the game's faint 0.13. "
                    + "0 hides it at rest; typing and new messages still bring it back to full. "
                    + "Used by [Idle Fade] Chat = Fade in every theme, and by the restyled chat while Chat Coverage is active.",
                    new AcceptableValueRange<float>(0f, 1f)));

            Subscribe(ChatCoverage);
            Subscribe(CompassCoverage);
            Subscribe(StatusTextCoverage);
            Subscribe(CompassVisibility);
            Subscribe(ChatIdleOpacity);
        }

        /// <summary>
        /// #1523: the <see cref="HudSurfaceOwnership.ModeProvider"/>. Chat and Compass follow
        /// their own keys; Status Text Coverage covers both the notification toasts and the clock
        /// readout; every other surface is Auto. Reads the bound entries on each call and
        /// allocates nothing, so every resolve sees the current file.
        /// </summary>
        internal static HudSurfaceMode SurfaceMode(HudSurface surface)
        {
            switch (surface)
            {
                case HudSurface.Chat:
                    return ParseMode(ChatCoverage?.Value);
                case HudSurface.Compass:
                    return ParseMode(CompassCoverage?.Value);
                case HudSurface.Clock:
                case HudSurface.Notifications:
                    return ParseMode(StatusTextCoverage?.Value);
                default:
                    return HudSurfaceMode.Auto;
            }
        }

        private static HudSurfaceMode ParseMode(string value)
        {
            if (string.Equals(value, "On", StringComparison.OrdinalIgnoreCase))
                return HudSurfaceMode.On;
            if (string.Equals(value, "Off", StringComparison.OrdinalIgnoreCase))
                return HudSurfaceMode.Off;
            return HudSurfaceMode.Auto;
        }

        private static ConfigEntry<string> BindMode(string key, string description) =>
            _config.Bind(ConfigSection, key, "Auto",
                new ConfigDescription(description, new AcceptableValueList<string>("Auto", "On", "Off")));

        private static void Subscribe<T>(ConfigEntry<T> entry)
        {
            if (entry != null)
                entry.SettingChanged += (_, __) => OnEntryChanged();
        }

        private static void OnEntryChanged()
        {
            // #1523: re-resolve ownership before any listener re-evaluates. A mode edit then
            // reaches the modules through at most one OwnershipChanged, and the SettingsChanged
            // listeners below already read the new owners rather than the previous ones.
            HudSurfaceOwnership.Resolve();
            SettingsChanged?.Invoke();
        }
    }

    /// <summary>
    /// Decides whether chat or compass coverage is active right now: whether
    /// <see cref="HudSurfaceOwnership"/> hands that element's surface to Y4NGZUI (#1523). The
    /// theme, the coverage mode and the known competing owners are all inputs to that answer,
    /// resolved in Core; after the first resolve this is an array read. Callers re-evaluate on
    /// <see cref="UiCoverageSettings.SettingsChanged"/> and
    /// <see cref="HudSurfaceOwnership.OwnershipChanged"/> rather than caching.
    /// </summary>
    internal static class UiCoverageArbiter
    {
        internal static bool IsActive(UiCoverageElement element)
        {
            switch (element)
            {
                case UiCoverageElement.Chat:
                    return HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Chat);
                case UiCoverageElement.Compass:
                    return HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Compass);
                default:
                    return false;
            }
        }
    }
}
