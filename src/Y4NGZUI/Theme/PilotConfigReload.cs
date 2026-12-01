using System;
using System.Collections;
using System.IO;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Immersive;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (H6): the pilot's hot-switch path. The pilot bus lives in another repo and only discovers
    /// commands in its own assembly, so Y4NGZUI cannot add a bus command. Instead, while the game runs
    /// under the pilot (<c>Y4NGZ_PILOT=1</c>), this watches the plugin's config file and reloads it when it
    /// changes. A changed <c>HUD Theme</c> entry then fires <c>SettingChanged</c>, the same path the
    /// settings dropdown takes, so editing the file switches the theme live.
    /// </summary>
    /// <remarks>
    /// Never active without the environment variable: no object, no coroutine and no file I/O. Runs on
    /// the Unity main thread (a coroutine on the Y4NGZUI host), so the reload and everything it raises
    /// stay on the thread the HUD reads from.
    /// </remarks>
    internal static class PilotConfigReload
    {
        internal const string EnvironmentVariable = "Y4NGZ_PILOT";
        internal const float PollSeconds = 0.5f;

        private static MonoBehaviour _host;
        private static Coroutine _routine;

        /// <summary>True when the pilot variable is exactly <c>1</c>.</summary>
        internal static bool IsPilotRun() => Environment.GetEnvironmentVariable(EnvironmentVariable) == "1";

        /// <summary>
        /// Starts the watcher on <paramref name="host"/> when this is a pilot run. Returns true when it
        /// started. Call after the host object exists; <see cref="Stop"/> ends it.
        /// </summary>
        internal static bool StartIfPilot(MonoBehaviour host, ConfigFile config, ManualLogSource log)
        {
            if (!IsPilotRun() || host == null || config == null || _routine != null)
                return false;

            _host = host;
            _routine = host.StartCoroutine(Watch(config, log));
            return true;
        }

        /// <summary>Stops the watcher. Idempotent, and safe after the host object was destroyed.</summary>
        internal static void Stop()
        {
            MonoBehaviour host = _host;
            Coroutine routine = _routine;
            _host = null;
            _routine = null;
            if (host != null && routine != null)
                host.StopCoroutine(routine);
        }

        private static IEnumerator Watch(ConfigFile config, ManualLogSource log)
        {
            var wait = new WaitForSecondsRealtime(PollSeconds);
            DateTime seen = ReadStamp(config, log, DateTime.MinValue, out bool warned);
            while (true)
            {
                yield return wait;
                seen = Poll(config, log, seen, ref warned);
            }
        }

        private static DateTime ReadStamp(ConfigFile config, ManualLogSource log, DateTime fallback, out bool warned)
        {
            warned = false;
            try
            {
                return File.GetLastWriteTimeUtc(config.ConfigFilePath);
            }
            catch (Exception ex)
            {
                warned = true;
                log?.LogWarning($"[pilot] config watcher could not read the config file time: {ex.Message}");
                return fallback;
            }
        }

        private static DateTime Poll(ConfigFile config, ManualLogSource log, DateTime seen, ref bool warned)
        {
            try
            {
                DateTime stamp = File.GetLastWriteTimeUtc(config.ConfigFilePath);
                if (stamp == seen)
                    return seen;

                config.Reload();
                // BepInEx saves before it raises SettingChanged and swallows a failed save, so a
                // reloaded HUD Theme can change without its event firing. Publish any divergence
                // directly, as the SettingChanged handler does, then ImmersiveFrame.Sync, which is
                // idempotent, so it runs on every reload.
                HudTheme saved = UiTheme.HudThemeSetting?.Value ?? UiThemeState.RequestedHudTheme;
                if (HudThemes.Normalize(saved) != UiThemeState.RequestedHudTheme)
                {
                    UiThemeState.PublishHudTheme(saved);
                    UiTheme.LogHudThemeChange(saved);
                    HudThemeFallbackNotice.ObserveInstalled();
                }
                ImmersiveFrame.Sync();
                // Reload can rewrite the file; read the time again so that write is not seen as an edit.
                seen = File.GetLastWriteTimeUtc(config.ConfigFilePath);
                log?.LogInfo($"[pilot] config reloaded (HUD Theme requested {UiThemeState.RequestedHudTheme}, drawn {UiThemeState.CurrentHudTheme})");
            }
            catch (Exception ex)
            {
                if (!warned)
                {
                    warned = true;
                    log?.LogWarning($"[pilot] config watcher failed (further failures are not logged): {ex.Message}");
                }
            }
            return seen;
        }
    }
}
