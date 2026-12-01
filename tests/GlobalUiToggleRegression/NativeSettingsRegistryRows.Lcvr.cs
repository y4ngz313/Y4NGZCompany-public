using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    internal static partial class NativeSettingsRegistryRows
    {
        private static void LcvrKeepsSavedTheme(Fixture fixture, Action<bool, string> assert, bool loaded, bool inVr)
        {
            string row = !loaded ? "C2-VR-SETTINGS-ABSENT" : inVr ? "C2-VR-SETTINGS-ACTIVE" : "C2-VR-SETTINGS-FLAT";
            var plugins = new HashSet<string>(StringComparer.Ordinal);
            if (loaded)
                plugins.Add("io.daxcess.lcvr");
            var warnings = new List<string>();
            var lines = new List<string>();
            var infoLines = new List<string>();
            SettingsVrSession.InVR = inVr;
            LcvrProbeFixture.Configure(plugins.Contains, _ => typeof(SettingsVrSession), warnings.Add, infoLines.Add);
            NativeSettingsRegistry registry = null;
            int writes = 0;
            EventHandler onWrite = (_, _) => writes++;
            try
            {
                HudThemePackages.ResetForTests();
                HudSurfaceOwnership.ResetForTests();
                // The Core suite exercises the real complete Hairline package. Here the existing package
                // stand-in supplies the same startup availability to the real config, registry and built-ins.
                var package = new StubThemePackage(HudTheme.Hairline, "Hairline", !LcvrProbeFixture.InVr);
                HudThemePackages.Register(package);
                fixture.Configure(HudTheme.Hairline, HudColorPreset.Blue);
                string persisted = File.ReadAllText(fixture.Config.ConfigFilePath);
                UiTheme.HudThemeSetting.SettingChanged += onWrite;
                var notice = new HudThemeFallbackNotice(lines.Add);
                notice.Observe();
                registry = Builtins();

                assert(UiThemeState.CurrentHudTheme == (inVr ? HudTheme.Vanilla : HudTheme.Hairline)
                    && UiThemeState.RequestedHudTheme == HudTheme.Hairline && UiTheme.HudThemeSetting.Value == HudTheme.Hairline,
                    row + ": only the effective theme falls back; the real config entry and request remain Hairline.");
                assert(ThemeOptions(registry).SequenceEqual(new[] { "Vanilla", "Hairline" })
                    && registry.GetDropdown(NativeSettingsRegistry.ThemeId) == 1,
                    row + ": the dropdown keeps Hairline offered and selected even when VR makes it unavailable.");
                assert(HudThemePackages.Available.Contains(HudTheme.Hairline) == !inVr,
                    row + ": retaining the settings choice must not pretend the package can render in VR.");
                assert(VisorPostFxCoexistence.StagesAllowed(plugins.Contains) == !inVr,
                    row + ": the same cached VR mode gates every visor stage.");
                assert(registry.IsVisible(NativeSettingsRegistry.PresetId) == inVr
                    && UiThemeState.CurrentPreset == (inVr ? HudColorPreset.Blue : HudColorPreset.Default),
                    row + ": with Hairline staged the Color preset shows exactly while Hairline cannot draw (VR), where the saved "
                    + "Blue recolors the Vanilla HUD.");
                if (inVr)
                {
                    foreach (HudSurface surface in Enum.GetValues<HudSurface>())
                        assert(HudSurfaceOwnership.OwnerOf(surface).Kind == HudSurfaceOwnerKind.Stock,
                            row + ": effective Vanilla leaves " + surface + " stock.");
                }

                for (int i = 0; i < 3; i++)
                {
                    registry.Save();
                    registry.Open();
                    HudThemePackages.Refresh();
                    notice.Observe();
                }
                assert(registry.SetDropdown(NativeSettingsRegistry.ThemeId, 0),
                    row + ": the player can still stage an explicit theme change.");
                registry.Discard();
                assert(registry.GetDropdown(NativeSettingsRegistry.ThemeId) == 1
                    && UiTheme.HudThemeSetting.Value == HudTheme.Hairline && UiThemeState.RequestedHudTheme == HudTheme.Hairline
                    && writes == 0 && File.ReadAllText(fixture.Config.ConfigFilePath) == persisted,
                    row + ": open, untouched Save, refresh and Discard never write back the fallback or change config bytes.");
                assert(warnings.Count == 0 && lines.Count == 0
                    && (inVr ? infoLines.Count == 1 && infoLines[0] == LcvrSession.VrLine : infoLines.Count == 0),
                    row + ": only actual VR logs one VR line, from the session, exactly once; the fallback notice stays silent.");
            }
            finally
            {
                UiTheme.HudThemeSetting.SettingChanged -= onWrite;
                registry?.Shutdown();
                LcvrProbeFixture.Absent();
            }
        }

        // A saved Immersive with LCVR loaded: on a flat screen it is offered and drawn by its package; in VR the theme
        // row offers only Vanilla and Hairline and reads Vanilla, Immersive stays saved and requested, and only the
        // session's VR line is logged.
        private static void LcvrKeepsSavedImmersive(Fixture fixture, Action<bool, string> assert, bool inVr)
        {
            string row = inVr ? "C2-VR-IMMERSIVE-ACTIVE" : "C2-VR-IMMERSIVE-FLAT";
            var warnings = new List<string>();
            var lines = new List<string>();
            var infoLines = new List<string>();
            SettingsVrSession.InVR = inVr;
            LcvrProbeFixture.Configure(new HashSet<string> { "io.daxcess.lcvr" }.Contains, _ => typeof(SettingsVrSession),
                warnings.Add, infoLines.Add);
            NativeSettingsRegistry registry = null;
            int writes = 0;
            EventHandler onWrite = (_, _) => writes++;
            try
            {
                HudThemePackages.ResetForTests();
                HudSurfaceOwnership.ResetForTests();
                HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline, "Hairline", !LcvrProbeFixture.InVr));
                HudThemePackages.Register(new StubThemePackage(HudTheme.Immersive, "Immersive", !LcvrProbeFixture.InVr));
                fixture.Configure(HudTheme.Immersive, HudColorPreset.Default);
                string persisted = File.ReadAllText(fixture.Config.ConfigFilePath);
                UiTheme.HudThemeSetting.SettingChanged += onWrite;
                var notice = new HudThemeFallbackNotice(lines.Add);
                notice.Observe();
                registry = Builtins();

                string[] options = inVr ? new[] { "Vanilla", "Hairline" } : new[] { "Vanilla", "Hairline", "Immersive" };
                assert(UiThemeState.CurrentHudTheme == HudTheme.Vanilla && UiThemeState.RequestedHudTheme == HudTheme.Immersive
                    && (HudThemePackages.Active?.Theme == HudTheme.Immersive) == !inVr
                    && ThemeOptions(registry).SequenceEqual(options)
                    && registry.GetDropdown(NativeSettingsRegistry.ThemeId) == (inVr ? 0 : 2),
                    row + ": a saved Immersive stays requested, the theme row offers " + string.Join(", ", options)
                    + " and reads " + (inVr ? "Vanilla" : "Immersive") + ".");
                if (inVr)
                {
                    foreach (HudSurface surface in Enum.GetValues<HudSurface>())
                        assert(HudSurfaceOwnership.OwnerOf(surface).Kind == HudSurfaceOwnerKind.Stock,
                            row + ": VR leaves " + surface + " stock.");
                }

                for (int i = 0; i < 3; i++)
                {
                    registry.Save();
                    registry.Open();
                    HudThemePackages.Refresh();
                    notice.Observe();
                }
                assert(UiTheme.HudThemeSetting.Value == HudTheme.Immersive && UiThemeState.RequestedHudTheme == HudTheme.Immersive
                    && writes == 0 && File.ReadAllText(fixture.Config.ConfigFilePath) == persisted,
                    row + ": open, untouched Save and refresh keep HUD Theme Immersive and never change config bytes.");
                assert(warnings.Count == 0 && lines.Count == 0
                    && (inVr ? infoLines.Count == 1 && infoLines[0] == LcvrSession.VrLine : infoLines.Count == 0),
                    row + ": only actual VR logs one VR line, from the session; the fallback notice stays silent.");
            }
            finally
            {
                UiTheme.HudThemeSetting.SettingChanged -= onWrite;
                registry?.Shutdown();
                LcvrProbeFixture.Absent();
            }
        }

        private static class SettingsVrSession
        {
            public static bool InVR { get; set; }
        }
    }
}
