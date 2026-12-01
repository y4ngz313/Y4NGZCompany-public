using System;
using System.IO;
using BepInEx.Configuration;
using GameNetcodeStuff;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    // #1631 (SB1): the policy used by SetClockVisible's prefix, including the actual viewed-player selection.
    internal static class ClockVisibilityRows
    {
        internal static void Run(Action<bool, string> check)
        {
            if (ClockVisibilitySettings.Outside == null)
            {
                var config = new ConfigFile(Path.Combine(Path.GetTempPath(), "ClockVisibilityRows-" + Guid.NewGuid().ToString("N") + ".cfg"), false)
                {
                    SaveOnConfigSet = false,
                };
                ClockVisibilitySettings.BindConfig(config);
            }

            ConfigFile settings = ClockVisibilitySettings.Outside.ConfigFile;
            bool save = settings.SaveOnConfigSet;
            ClockOutsideMode outside = ClockVisibilitySettings.Outside.Value;
            bool inside = ClockVisibilitySettings.InsideFacility.Value;
            settings.SaveOnConfigSet = false;
            TestThemePackages.InstallCustomThemes();
            try
            {
                ResetOwnership();
                LocationTruthTable(check);
                SpectatingUsesTheViewedPlayer(check);
                YieldedClockPassesThrough(check);
            }
            finally
            {
                ClockVisibilitySettings.Outside.Value = outside;
                ClockVisibilitySettings.InsideFacility.Value = inside;
                settings.SaveOnConfigSet = save;
                ResetOwnership();
            }
        }

        private static void LocationTruthTable(Action<bool, string> check)
        {
            var player = new PlayerControllerB();
            foreach (ClockOutsideMode outside in new[] { ClockOutsideMode.Vanilla, ClockOutsideMode.Always })
            foreach (bool insideEnabled in new[] { false, true })
            foreach (bool isInside in new[] { false, true })
            {
                ClockVisibilitySettings.Outside.Value = outside;
                ClockVisibilitySettings.InsideFacility.Value = insideEnabled;
                player.isInsideFactory = isInside;
                bool forced = isInside ? insideEnabled : outside == ClockOutsideMode.Always;
                check(ClockVisibilitySettings.Resolve(false, player) == forced
                    && ClockVisibilitySettings.Resolve(true, player),
                    $"SB1-C1a: outside={outside}, inside enabled={insideEnabled}, facility={isInside}: only the matching location may force a hidden clock, and a visible clock must stay visible.");
            }

            check(!ClockVisibilitySettings.Resolve(false, null) && ClockVisibilitySettings.Resolve(true, null),
                "SB1-C1b: without a local player both vanilla clock arguments must pass through.");
        }

        private static void SpectatingUsesTheViewedPlayer(Action<bool, string> check)
        {
            ClockVisibilitySettings.Outside.Value = ClockOutsideMode.Always;
            ClockVisibilitySettings.InsideFacility.Value = false;
            var viewed = new PlayerControllerB { isInsideFactory = true };
            var local = new PlayerControllerB { isPlayerDead = true, spectatedPlayerScript = viewed };
            check(!ClockVisibilitySettings.Resolve(false, local),
                "SB1-C2a: a dead outside local player watching someone inside must not force the clock with Outside Always alone.");
            local.isInsideFactory = true;
            viewed.isInsideFactory = false;
            check(ClockVisibilitySettings.Resolve(false, local),
                "SB1-C2b: a dead inside local player watching someone outside must use Outside Always.");
            ClockVisibilitySettings.Outside.Value = ClockOutsideMode.Vanilla;
            ClockVisibilitySettings.InsideFacility.Value = true;
            check(!ClockVisibilitySettings.Resolve(false, local),
                "SB1-C2c: Inside Facility must not force the clock for a spectator watching someone outside.");
            local.isPlayerDead = false;
            check(ClockVisibilitySettings.Resolve(false, local),
                "SB1-C2d: a living local player must ignore a stale spectator target.");
            local.isPlayerDead = true;
            local.spectatedPlayerScript = null;
            check(ClockVisibilitySettings.Resolve(false, local),
                "SB1-C2e: a dead player without a spectator target must fall back to the local location.");
        }

        private static void YieldedClockPassesThrough(Action<bool, string> check)
        {
            ClockVisibilitySettings.Outside.Value = ClockOutsideMode.Always;
            ClockVisibilitySettings.InsideFacility.Value = true;
            var player = new PlayerControllerB();
            foreach (bool generalImprovements in new[] { true, false })
            {
                ResetOwnership();
                ClockOwnership.RegisterKnownOwners(() => generalImprovements);
                HudSurfaceOwnership.PluginLoadedProbe = id => !generalImprovements && id == ClockOwnership.BetterClockGuid;
                UiThemeState.PublishHudTheme(HudTheme.Hairline);
                foreach (bool isInside in new[] { false, true })
                {
                    player.isInsideFactory = isInside;
                    check(HudSurfaceOwnership.OwnerOf(HudSurface.Clock).Kind == HudSurfaceOwnerKind.ThirdParty
                        && !ClockVisibilitySettings.Resolve(false, player) && ClockVisibilitySettings.Resolve(true, player),
                        $"SB1-C3a: yielded clock (GI={generalImprovements}, facility={isInside}) must preserve both vanilla visibility arguments despite both overrides.");
                }

                HudSurfaceOwnership.ModeProvider = _ => HudSurfaceMode.On;
                HudSurfaceOwnership.Resolve();
                check(ClockVisibilitySettings.Resolve(false, player),
                    "SB1-C3b: forcing Clock ownership back to Y4NGZUI must re-enable the visibility override.");
            }
        }

        private static void ResetOwnership()
        {
            UiThemeState.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
        }
    }
}
