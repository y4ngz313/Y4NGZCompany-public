using System;
using BepInEx.Configuration;

namespace Y4NGZUI
{
    internal enum UiCoverageElement { Chat, Compass, StatusText }
    internal enum UiCoverageMode { Auto, On, Off }

    /// <summary>
    /// The per-element coverage vocabulary (#704, option A): every optional vanilla surface
    /// Y4NGZUI covers carries one Auto/On/Off key. Auto yields the element to a competing
    /// mod when the arbiter detects one; On and Off are unconditional. Coverage stays
    /// subordinate to the global UI overhaul switch - a coverage module must not build while
    /// the switch is off.
    /// </summary>
    internal static class UiCoverageSettings
    {
        internal const string ConfigSection = "07 - UI Coverage";

        internal static ConfigEntry<string> ChatCoverage { get; private set; }
        internal static ConfigEntry<string> CompassCoverage { get; private set; }
        internal static ConfigEntry<string> StatusTextCoverage { get; private set; }

        /// <summary>
        /// The compass strip's fade policy, orthogonal to its styling: Compass Coverage decides
        /// whether Y4NGZUI touches the element at all, this decides what it does with the
        /// element's visibility once it does. Read only through the CompassCoverage module,
        /// which owns the vocabulary.
        /// </summary>
        internal static ConfigEntry<string> CompassVisibility { get; private set; }

        /// <summary>
        /// The chat element's resting opacity, orthogonal to its styling in the same way the
        /// compass keys are. Read only through the ChatCoverage module, which owns the semantics
        /// of what "resting" means against vanilla's ping cycle.
        /// </summary>
        internal static ConfigEntry<float> ChatIdleOpacity { get; private set; }

        /// <summary>Whether the covered chat draws a panel behind itself while composing.</summary>
        internal static ConfigEntry<bool> ChatBackplate { get; private set; }

        /// <summary>Whether the covered clock readout draws a panel behind itself.</summary>
        internal static ConfigEntry<bool> ClockBackplate { get; private set; }

        internal static event Action SettingsChanged;

        private static ConfigFile _config;

        internal static void BindConfig(ConfigFile config)
        {
            if (_config != null || config == null)
                return;

            _config = config;
            ChatCoverage = BindMode("Chat Coverage",
                "Y4NGZ styling and fade policy for the vanilla chat log, input, and typing indicator.");
            CompassCoverage = BindMode("Compass Coverage",
                "Y4NGZ styling and visibility policy for the vanilla compass strip.");
            StatusTextCoverage = BindMode("Status Text Coverage",
                "Y4NGZ presentation for transient vanilla status text (hands-full notice, hint and warning toasts) and the clock/quota readouts.");

            CompassVisibility = _config.Bind(ConfigSection, "Compass Visibility", "Vanilla",
                new ConfigDescription(
                    "How the covered compass strip behaves. Vanilla keeps the stock fade "
                    + "(visible on a scan ping, then settling back); Always holds it steadily "
                    + "readable; Hidden removes it. Ignored while Compass Coverage is inactive.",
                    new AcceptableValueList<string>("Vanilla", "Always", "Hidden")));

            ChatIdleOpacity = _config.Bind(ConfigSection, "Chat Idle Opacity", 0f,
                new ConfigDescription(
                    "Opacity the covered chat box rests at once it goes quiet, replacing vanilla's "
                    + "faint 0.13. 0 makes it disappear entirely at rest; typing and incoming "
                    + "messages still bring it to full through vanilla's own activity ping. "
                    + "Ignored while Chat Coverage is inactive.",
                    new AcceptableValueRange<float>(0f, 1f)));

            ChatBackplate = _config.Bind(ConfigSection, "Chat Backplate", true,
                new ConfigDescription(
                    "Draw a panel behind the chat log and input while a message is being composed, "
                    + "so typed text stays readable over a bright scene. Ignored while Chat "
                    + "Coverage is inactive."));

            ClockBackplate = _config.Bind(ConfigSection, "Clock Backplate", true,
                new ConfigDescription(
                    "Draw a panel behind the clock readout, so the time stays readable over a "
                    + "bright scene. The panel sits inside the clock element and follows vanilla's "
                    + "own show/hide. Ignored while Status Text Coverage is inactive."));

            Subscribe(ChatCoverage);
            Subscribe(CompassCoverage);
            Subscribe(StatusTextCoverage);
            Subscribe(CompassVisibility);
            Subscribe(ChatIdleOpacity);
            Subscribe(ChatBackplate);
            Subscribe(ClockBackplate);
        }

        internal static UiCoverageMode ModeFor(UiCoverageElement element)
        {
            ConfigEntry<string> entry = element switch
            {
                UiCoverageElement.Chat => ChatCoverage,
                UiCoverageElement.Compass => CompassCoverage,
                UiCoverageElement.StatusText => StatusTextCoverage,
                _ => null,
            };
            return ParseMode(entry?.Value);
        }

        private static UiCoverageMode ParseMode(string value)
        {
            if (string.Equals(value, "On", StringComparison.OrdinalIgnoreCase))
                return UiCoverageMode.On;
            if (string.Equals(value, "Off", StringComparison.OrdinalIgnoreCase))
                return UiCoverageMode.Off;
            return UiCoverageMode.Auto;
        }

        private static ConfigEntry<string> BindMode(string key, string description) =>
            _config.Bind(ConfigSection, key, "Auto",
                new ConfigDescription(
                    description + " Auto yields to a detected competing HUD mod; On and Off are unconditional.",
                    new AcceptableValueList<string>("Auto", "On", "Off")));

        private static void Subscribe<T>(ConfigEntry<T> entry)
        {
            if (entry != null)
                entry.SettingChanged += (_, __) => SettingsChanged?.Invoke();
        }
    }

    /// <summary>
    /// Decides whether a covered element is active right now. Competing-owner detection is
    /// installed by the mod-compat layer through <see cref="CompetingOwnerProbe"/>; until a
    /// probe is installed, Auto behaves as On. Callers re-evaluate on
    /// <see cref="UiCoverageSettings.SettingsChanged"/> rather than caching.
    /// </summary>
    internal static class UiCoverageArbiter
    {
        internal static Func<UiCoverageElement, bool> CompetingOwnerProbe { get; set; }

        internal static bool IsActive(UiCoverageElement element)
        {
            if (!UiTheme.GlobalUiOverhaulEnabled)
                return false;

            switch (UiCoverageSettings.ModeFor(element))
            {
                case UiCoverageMode.Off:
                    return false;
                case UiCoverageMode.On:
                    return true;
                default:
                    return !HasCompetingOwner(element);
            }
        }

        private static bool HasCompetingOwner(UiCoverageElement element)
        {
            Func<UiCoverageElement, bool> probe = CompetingOwnerProbe;
            if (probe == null)
                return false;

            try
            {
                return probe(element);
            }
            catch
            {
                return false;
            }
        }
    }
}
