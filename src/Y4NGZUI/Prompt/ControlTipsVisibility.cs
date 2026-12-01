using System;
using BepInEx.Configuration;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1631 (SB1): whether the control tips show. Vanilla leaves them to the game; Never hides them unless a
    /// <see cref="HudCriticalPrompt"/> is up; Always holds their idle fade, as does a critical prompt while it is up: the
    /// game's own fade-out of the stock tips, the overlay's inactivity fade of Hairline's tips and the Immersive column,
    /// and the Idle Fade row. The overlay's entrance fade-in still plays under Hairline and Immersive, and the HUD's hides
    /// still apply: Hide HUD under every theme, the terminal and the pause menu under Hairline and Immersive.
    /// </summary>
    internal enum ControlTipsMode
    {
        Vanilla = 0,
        Never = 1,
        Always = 2,
    }

    /// <summary>
    /// #1631 (SB1): owns the persisted <c>[Elements] Control Tips</c> key, for every theme. The default, Vanilla, adds
    /// no hold, no pin and no row filter, so the tips are exactly as before. Never is the stock HUD's
    /// <c>ControlTipsNeverHold</c> and the prompt stack dropping raw control-tip rows; Always, and a critical prompt while
    /// it shows, is <c>HudIdleFade</c>'s pin on the Tooltips element and the prompt stack skipping its inactivity fade.
    /// Read per use, so a save applies at once; <see cref="SettingsChanged"/> tells the readers that react at once.
    /// The hold ring is never touched in any mode.
    /// </summary>
    internal static class ControlTipsVisibility
    {
        internal const string ConfigSection = "Elements";

        /// <summary>The key's description, the in-game row's help text too.</summary>
        internal const string Description =
            "Vanilla keeps the game's control tips; Never hides them, an escape prompt aside; Always keeps them from fading, "
            + "as does an escape prompt.";

        internal static ConfigEntry<ControlTipsMode> Mode { get; private set; }

        /// <summary>Raised after the key changes.</summary>
        internal static event Action SettingsChanged;

        /// <summary>The saved mode; Vanilla while unbound or for a value outside the enum.</summary>
        internal static ControlTipsMode Current
        {
            get
            {
                ControlTipsMode mode = Mode != null ? Mode.Value : ControlTipsMode.Vanilla;
                return mode == ControlTipsMode.Never || mode == ControlTipsMode.Always ? mode : ControlTipsMode.Vanilla;
            }
        }

        /// <summary>Never with no critical prompt up: the tips are hidden this frame.</summary>
        internal static bool HidesTips => Current == ControlTipsMode.Never && !HudCriticalPrompt.Active;

        /// <summary>
        /// Always, or a critical prompt up: the idle fade holds (the stock tips' own fade-out, the overlay's inactivity fade,
        /// the Idle Fade row); the overlay's entrance fade-in and the HUD's hides still apply. Every theme and mode, Never
        /// included, where the prompt is also lifted past <see cref="HidesTips"/>.
        /// </summary>
        internal static bool Pinned => Current == ControlTipsMode.Always || HudCriticalPrompt.Active;

        internal static void BindConfig(ConfigFile config)
        {
            if (Mode != null || config == null)
                return;

            Mode = config.Bind(ConfigSection, "Control Tips", ControlTipsMode.Vanilla, Description);
            Mode.SettingChanged += OnSettingChanged;
        }

        private static void OnSettingChanged(object sender, EventArgs args) => SettingsChanged?.Invoke();
    }
}
