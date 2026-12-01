using System;
using BepInEx.Configuration;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1631: what one HUD element does while the player is idle. Follow obeys the global
    /// <see cref="HudIdleFadeSettings.Enabled"/> switch; Fade rests at
    /// <see cref="HudIdleFadeSettings.RestingOpacity"/>; Hide fades to 0.
    /// </summary>
    internal enum HudIdleMode
    {
        Follow = 0,
        Never = 1,
        Fade = 2,
        Hide = 3,

        /// <summary>
        /// #1523 C1: chat only. The chat shows just its message text and hides 8 s after the last message unless
        /// the player is typing (<c>ChatMinimal</c>). Every other element and the idle driver treat it as Never.
        /// </summary>
        Minimal = 4,
    }

    /// <summary>
    /// #1631: owns the persisted Idle Fade configuration. Every default leaves the HUD exactly as it
    /// was: idle fading is off, and each element follows that switch.
    /// </summary>
    internal static class HudIdleFadeSettings
    {
        internal const string ConfigSection = "Idle Fade";

        internal static ConfigEntry<bool> Enabled { get; private set; }
        internal static ConfigEntry<float> DelaySeconds { get; private set; }
        internal static ConfigEntry<float> RestingOpacity { get; private set; }
        internal static ConfigEntry<float> FadeSeconds { get; private set; }

        /// <summary>The "Transition Seconds" key; read it through <see cref="TransitionSeconds"/>.</summary>
        internal static ConfigEntry<float> Transition { get; private set; }

        internal static ConfigEntry<HudIdleMode> Hotbar { get; private set; }
        internal static ConfigEntry<HudIdleMode> Vitals { get; private set; }
        internal static ConfigEntry<HudIdleMode> Compass { get; private set; }
        internal static ConfigEntry<HudIdleMode> Chat { get; private set; }
        internal static ConfigEntry<HudIdleMode> ControlTips { get; private set; }

        /// <summary>Raised after any Idle Fade entry changes, so readers re-read the values they cache.</summary>
        internal static event Action SettingsChanged;

        private static ConfigFile _config;

        /// <summary>
        /// Seconds the gameplay HUD takes to fade out and back in for the terminal, a competing mod's
        /// menu or the round-end presentation; 0 while unbound.
        /// </summary>
        internal static float TransitionSeconds => Transition?.Value ?? 0f;

        /// <summary>
        /// The one rule for "does the idle fade own this element's target": <see cref="Enabled"/> is the master, so with
        /// it off no per-element mode idles, fades, hides or takes a target, and with it on an explicit Fade, Hide or
        /// Minimal does. Follow and Never are not driving here (Follow's Fade resolution is
        /// <c>HudIdleFade.Resolve</c>'s; Never is the one mode that hands an element back to the game's own behaviour
        /// while the master is on). Read the raw per-element entries only through this.
        /// </summary>
        internal static bool IdleDrives(HudIdleMode raw) =>
            Enabled != null && Enabled.Value
            && (raw == HudIdleMode.Fade || raw == HudIdleMode.Hide || raw == HudIdleMode.Minimal);

        internal static void BindConfig(ConfigFile config)
        {
            if (_config != null || config == null)
                return;

            _config = config;
            Enabled = _config.Bind(ConfigSection, "Enabled", false,
                "Master switch for the idle fade. Off: no HUD element fades or hides when idle, whatever its own setting says. "
                + "On: elements set to Follow fade after a quiet spell with nothing new to show, and the others do as set.");
            DelaySeconds = Bind("Delay Seconds", 4f, "Seconds without HUD activity before idle elements fade.", 0.5f, 30f);
            RestingOpacity = Bind("Resting Opacity", 0.3f, "Opacity an idle element set to Fade rests at.", 0f, 1f);
            FadeSeconds = Bind("Fade Seconds", 0.5f, "Seconds an idle fade takes in either direction.", 0f, 3f);
            Transition = Bind("Transition Seconds", 0.35f,
                "Seconds the HUD takes to fade out and back for the terminal, a competing mod's menu or the round-end report.", 0f, 2f);
            Hotbar = BindMode("Hotbar", "the hotbar");
            Vitals = BindMode("Vitals", "the vitals", "idle");
            Compass = BindMode("Compass", "the compass");
            // #1523 C1: the chat's own description, since only the chat takes Minimal and its Fade rests elsewhere.
            Chat = _config.Bind(ConfigSection, "Chat", HudIdleMode.Follow,
                "How the chat idles when Enabled is on: Follow obeys Enabled, Never keeps the game's fade, Fade rests at Chat Idle Opacity, Hide fades out, "
                + "Minimal shows only the message text and hides the chat 8 s after the last message unless you are typing.");
            ControlTips = BindMode("Control Tips", "the control tips", "idle", " An escape prompt keeps them up.");
            Subscribe(Enabled);
            Subscribe(DelaySeconds);
            Subscribe(RestingOpacity);
            Subscribe(FadeSeconds);
            Subscribe(Transition);
            Subscribe(Hotbar);
            Subscribe(Vitals);
            Subscribe(Compass);
            Subscribe(Chat);
            Subscribe(ControlTips);
            // #1631 (SB1): Core's seam for the plugins that time their own HUD holds; this is its only writer.
            HudTransitionFade.Seconds = TransitionSeconds;
        }

        private static ConfigEntry<float> Bind(string key, float value, string description, float min, float max) =>
            _config.Bind(ConfigSection, key, value,
                new ConfigDescription(description, new AcceptableValueRange<float>(min, max)));

        // The verb follows the element: "the hotbar idles", "the vitals idle". The note ends the sentence list.
        private static ConfigEntry<HudIdleMode> BindMode(string key, string element, string verb = "idles", string note = "") =>
            _config.Bind(ConfigSection, key, HudIdleMode.Follow,
                $"How {element} {verb} when Enabled is on: Follow obeys Enabled, Never keeps the game's fade, Fade rests at Resting Opacity, Hide fades out.{note}");

        private static void Subscribe<T>(ConfigEntry<T> entry)
        {
            if (entry != null)
                entry.SettingChanged += OnSettingChanged;
        }

        private static void OnSettingChanged(object sender, EventArgs args)
        {
            HudTransitionFade.Seconds = TransitionSeconds;
            SettingsChanged?.Invoke();
        }
    }
}
