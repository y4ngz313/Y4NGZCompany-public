using System;
using System.Reflection;
using BepInEx.Configuration;
using GameNetcodeStuff;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 C4: InsanityDisplay's (<c>InsanityDisplay.Confusified.com.GitHub</c>) meter for the Hairline vitals' bar. The
    /// value is the game's own, with no reflection: the local player's <c>insanityLevel / maxInsanityLevel</c>. From the mod
    /// only its "Meter enabled" option is read: the public static <c>ConfigEntry&lt;bool&gt;</c>
    /// <c>LC_InsanityDisplay.Plugin.ConfigHandler.ModEnabled</c>, which it binds in its own config file and tests in Awake.
    /// That entry is found by name once per process, on the first <see cref="Refresh"/> that finds the mod loaded; each
    /// <see cref="Refresh"/> (one per HUD session) reads its value. If it cannot be found: one warning, and the meter
    /// counts as enabled, the option's default.
    /// </summary>
    internal sealed class InsanityMeterReader : IHudMeterReader
    {
        internal const string ConfigHandlerTypeName = "LC_InsanityDisplay.Plugin.ConfigHandler";
        internal const string ModEnabledMember = "ModEnabled";

        private readonly Func<bool> _pluginLoaded;
        private readonly Func<string, Type> _findType;
        private readonly Action<string> _warn;

        private bool _bindAttempted;
        private ConfigEntry<bool> _modEnabled;
        private bool _available;
        private PlayerControllerB _player;

        /// <param name="pluginLoaded">Whether InsanityDisplay is loaded; asked by each <see cref="Refresh"/>.</param>
        /// <param name="findType">A loaded type by full name, or null; asked once, at the bind.</param>
        /// <param name="warn">Receives the one bind warning.</param>
        internal InsanityMeterReader(Func<bool> pluginLoaded, Func<string, Type> findType, Action<string> warn)
        {
            _pluginLoaded = pluginLoaded;
            _findType = findType;
            _warn = warn;
        }

        /// <summary>The process's reader: ModCompatArbitration creates it once, the regressions install their own.</summary>
        internal static InsanityMeterReader Shared { get; set; }

        /// <summary>InsanityDisplay is loaded and its meter enabled, as of the last <see cref="Refresh"/>; false before one.</summary>
        public bool Available => _available;

        /// <summary>
        /// Once per HUD session, when the meters are built: re-reads whether InsanityDisplay is loaded and its "Meter
        /// enabled" value. The option is bound on the first call that finds the mod loaded, and never again.
        /// </summary>
        internal void Refresh()
        {
            bool loaded;
            try
            {
                loaded = _pluginLoaded();
            }
            catch (Exception)
            {
                loaded = false;
            }
            if (!loaded)
            {
                _available = false;
                return;
            }

            if (!_bindAttempted)
                Bind();

            ConfigEntry<bool> entry = _modEnabled;
            _available = entry == null || entry.Value;
        }

        /// <summary>The local player whose insanity the bar shows; null drops it, so there is no value.</summary>
        internal void SetPlayer(PlayerControllerB player)
        {
            _player = player;
        }

        /// <summary>
        /// False with no local player: no bar. A max insanity of 0 or less reads 0, an empty bar; otherwise
        /// <c>insanityLevel / maxInsanityLevel</c> clamped to [0, 1].
        /// </summary>
        public bool TryRead(out float fill)
        {
            PlayerControllerB player = _player;
            if (player == null)
            {
                fill = 0f;
                return false;
            }

            fill = Share(player);
            return true;
        }

        /// <summary>
        /// <paramref name="player"/>'s <c>insanityLevel / maxInsanityLevel</c> clamped to [0, 1]; 0 when the max is 0 or less.
        /// The bar and the HUD's insanity flicker read it.
        /// </summary>
        internal static float Share(PlayerControllerB player) =>
            player.maxInsanityLevel > 0f ? Mathf.Clamp01(player.insanityLevel / player.maxInsanityLevel) : 0f;

        private void Bind()
        {
            _bindAttempted = true;
            string failure;
            try
            {
                failure = BindModEnabled();
            }
            catch (Exception ex)
            {
                failure = $"reading {ConfigHandlerTypeName}.{ModEnabledMember} failed ({ex.GetType().Name}: {ex.Message})";
            }

            if (failure != null)
                _warn?.Invoke($"InsanityDisplay: {failure}; the Hairline vitals show its bar as if 'Meter enabled' were on.");
        }

        // Null once the entry is held, else what is missing.
        private string BindModEnabled()
        {
            Type type = _findType(ConfigHandlerTypeName);
            if (type == null)
                return ConfigHandlerTypeName + " not found";

            PropertyInfo property = type.GetProperty(ModEnabledMember, BindingFlags.Public | BindingFlags.Static);
            if (property == null || property.PropertyType != typeof(ConfigEntry<bool>) || property.GetGetMethod() == null)
                return "ConfigHandler." + ModEnabledMember + " not found";

            if (!(property.GetValue(null) is ConfigEntry<bool> entry))
                return "ConfigHandler." + ModEnabledMember + " is not bound";

            _modEnabled = entry;
            return null;
        }
    }
}
