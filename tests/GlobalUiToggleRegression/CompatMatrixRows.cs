using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>Exercises the exact known-owner registrations used by the runtime, not copied GUID tables.</summary>
    internal static class CompatMatrixRows
    {
        internal static void Run(Action<bool, string> assert)
        {
            try
            {
                GenericOwnersAndIndependentSurfaces(assert);
                HotbarOwnersYieldAndReturn(assert);
                BetterClockOnlyYieldsClock(assert);
                VitalOwnerTransitions(assert);
            }
            finally
            {
                UiThemeState.ResetForTests();
                HudSurfaceOwnership.ResetForTests();
            }
        }

        private static void GenericOwnersAndIndependentSurfaces(Action<bool, string> assert)
        {
            var loaded = new HashSet<string>(StringComparer.Ordinal);
            HudSurfaceMode chatMode = HudSurfaceMode.Auto;
            Begin(loaded, surface => surface == HudSurface.Chat ? chatMode : HudSurfaceMode.Auto);
            HudKnownOwnerRegistration.RegisterKnownOwners(index =>
                loaded.Contains(HudKnownOwnerRegistration.Rules[index].Owner));
            HudSurfaceOwnership.Resolve();
            bool empty = HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Chat)
                && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Compass);

            loaded.Add("taffyko.NiceChat");
            HudSurfaceOwnership.Resolve();
            bool niceChat = HudSurfaceOwnership.OwnerOf(HudSurface.Chat) ==
                HudSurfaceOwner.ThirdParty("taffyko.NiceChat")
                && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Notifications)
                && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Compass);
            chatMode = HudSurfaceMode.On;
            HudSurfaceOwnership.Resolve();
            bool forced = HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Chat);
            chatMode = HudSurfaceMode.Off;
            HudSurfaceOwnership.Resolve();
            bool stock = HudSurfaceOwnership.OwnerOf(HudSurface.Chat) == HudSurfaceOwner.Stock;
            chatMode = HudSurfaceMode.Auto;
            loaded.Clear();
            loaded.Add("LethalHUD");
            HudSurfaceOwnership.Resolve();
            // #1882 F13: LethalHUD no longer takes Notifications; Hairline keeps tips, notices and status effects.
            bool lethalHud = HudSurfaceOwnership.OwnerOf(HudSurface.Chat) == HudSurfaceOwner.ThirdParty("LethalHUD")
                && HudSurfaceOwnership.OwnerOf(HudSurface.Compass) == HudSurfaceOwner.ThirdParty("LethalHUD")
                && HudSurfaceOwnership.OwnerOf(HudSurface.Clock) == HudSurfaceOwner.ThirdParty("LethalHUD")
                && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Notifications);
            loaded.Add("taffyko.NiceChat");
            HudSurfaceOwnership.Resolve();
            bool priority = HudSurfaceOwnership.OwnerOf(HudSurface.Chat) == HudSurfaceOwner.ThirdParty("LethalHUD");
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            bool vanilla = HudSurfaceOwnership.OwnerOf(HudSurface.Chat) == HudSurfaceOwner.Stock
                && HudSurfaceOwnership.OwnerOf(HudSurface.Compass) == HudSurfaceOwner.Stock;
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            bool returnedToLethalHud = HudSurfaceOwnership.OwnerOf(HudSurface.Chat) ==
                HudSurfaceOwner.ThirdParty("LethalHUD");
            loaded.Clear();
            HudSurfaceOwnership.Resolve();
            assert(empty && niceChat && forced && stock && lethalHud && priority && vanilla
                && returnedToLethalHud && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Chat),
                "CM1: NiceChat yields only Chat, LethalHUD yields Chat, Compass and Clock but not Notifications (#1882 F13), "
                + "priority is stable, On/Off override and Vanilla returns stock before Auto resumes.");
        }

        private static void HotbarOwnersYieldAndReturn(Action<bool, string> assert)
        {
            var loaded = new HashSet<string>(StringComparer.Ordinal);
            HudSurfaceMode mode = HudSurfaceMode.Auto;
            Begin(loaded, surface => surface == HudSurface.Hotbar ? mode : HudSurfaceMode.Auto);
            HudKnownOwnerRegistration.RegisterKnownOwners(index =>
                loaded.Contains(HudKnownOwnerRegistration.Rules[index].Owner));
            loaded.Add("FlipMods.ReservedItemSlotCore");
            HudSurfaceOwnership.Resolve();
            bool reserved = HudSurfaceOwnership.OwnerOf(HudSurface.Hotbar) ==
                HudSurfaceOwner.ThirdParty("FlipMods.ReservedItemSlotCore");
            loaded.Clear();
            loaded.Add("FlipMods.HotbarPlus");
            HudSurfaceOwnership.Resolve();
            bool plus = HudSurfaceOwnership.OwnerOf(HudSurface.Hotbar) ==
                HudSurfaceOwner.ThirdParty("FlipMods.HotbarPlus");
            mode = HudSurfaceMode.On;
            HudSurfaceOwnership.Resolve();
            bool forced = HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Hotbar);
            mode = HudSurfaceMode.Off;
            HudSurfaceOwnership.Resolve();
            bool stock = HudSurfaceOwnership.OwnerOf(HudSurface.Hotbar) == HudSurfaceOwner.Stock;
            mode = HudSurfaceMode.Auto;
            HudSurfaceOwnership.Resolve();
            bool resumed = HudSurfaceOwnership.OwnerOf(HudSurface.Hotbar) ==
                HudSurfaceOwner.ThirdParty("FlipMods.HotbarPlus");
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            bool vanilla = HudSurfaceOwnership.OwnerOf(HudSurface.Hotbar) == HudSurfaceOwner.Stock;
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            loaded.Clear();
            HudSurfaceOwnership.Resolve();
            assert(reserved && plus && forced && stock && resumed && vanilla
                && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Hotbar)
                && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Chat),
                "CM2: hotbar addons yield only Hotbar; On/Off/Vanilla override and Auto returns after unload.");
        }

        private static void BetterClockOnlyYieldsClock(Action<bool, string> assert)
        {
            var loaded = new HashSet<string>(StringComparer.Ordinal);
            HudSurfaceMode mode = HudSurfaceMode.Auto;
            Begin(loaded, surface => surface == HudSurface.Clock ? mode : HudSurfaceMode.Auto);
            ClockOwnership.RegisterKnownOwners(() => false);
            loaded.Add("BlueAmulet.BetterClock");
            HudSurfaceOwnership.Resolve();
            bool yielded = HudSurfaceOwnership.OwnerOf(HudSurface.Clock) ==
                HudSurfaceOwner.ThirdParty("BlueAmulet.BetterClock")
                && StatusTextCoverageGate.NotificationQueueActive;
            mode = HudSurfaceMode.On;
            HudSurfaceOwnership.Resolve();
            bool forced = ClockOwnership.Owned;
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            bool vanilla = HudSurfaceOwnership.OwnerOf(HudSurface.Clock) == HudSurfaceOwner.Stock;
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            mode = HudSurfaceMode.Off;
            HudSurfaceOwnership.Resolve();
            bool stock = HudSurfaceOwnership.OwnerOf(HudSurface.Clock) == HudSurfaceOwner.Stock;
            mode = HudSurfaceMode.Auto;
            loaded.Clear();
            HudSurfaceOwnership.Resolve();
            assert(yielded && forced && vanilla && stock && ClockOwnership.Owned
                && StatusTextCoverageGate.NotificationQueueActive,
                "CM3: LCBetterClock yields Clock without Notifications; On/Off/Vanilla and Auto recover.");
        }

        private static void VitalOwnerTransitions(Action<bool, string> assert)
        {
            var loaded = new HashSet<string>(StringComparer.Ordinal);
            HudSurfaceMode mode = HudSurfaceMode.Auto;
            Begin(loaded, surface => surface == HudSurface.Vitals ? mode : HudSurfaceMode.Auto);
            HudKnownOwnerRegistration.RegisterKnownOwners(index =>
                loaded.Contains(HudKnownOwnerRegistration.Rules[index].Owner));

            loaded.Add("me.eladnlg.customhud");
            HudSurfaceOwnership.Resolve();
            bool elads = HudSurfaceOwnership.OwnerOf(HudSurface.Vitals) ==
                HudSurfaceOwner.ThirdParty("me.eladnlg.customhud")
                && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Notifications)
                && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Chat);
            mode = HudSurfaceMode.On;
            HudSurfaceOwnership.Resolve();
            bool forced = HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Vitals);
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            bool vanilla = HudSurfaceOwnership.OwnerOf(HudSurface.Vitals) == HudSurfaceOwner.Stock;
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            mode = HudSurfaceMode.Off;
            HudSurfaceOwnership.Resolve();
            bool stock = HudSurfaceOwnership.OwnerOf(HudSurface.Vitals) == HudSurfaceOwner.Stock;
            mode = HudSurfaceMode.Auto;
            HudSurfaceOwnership.Resolve();
            bool resumed = HudSurfaceOwnership.OwnerOf(HudSurface.Vitals) ==
                HudSurfaceOwner.ThirdParty("me.eladnlg.customhud");
            assert(elads && forced && vanilla && stock && resumed,
                "CM5: EladsHUD yields only Vitals in Auto; resolver On/Off, theme Vanilla and Auto restore.");

            loaded.Clear();
            loaded.Add("LethalHUD");
            HudSurfaceOwnership.Resolve();
            bool lethalHud = HudSurfaceOwnership.OwnerOf(HudSurface.Vitals) ==
                HudSurfaceOwner.ThirdParty("LethalHUD");
            loaded.Add("me.eladnlg.customhud");
            HudSurfaceOwnership.Resolve();
            bool priority = HudSurfaceOwnership.OwnerOf(HudSurface.Vitals) ==
                HudSurfaceOwner.ThirdParty("me.eladnlg.customhud");
            loaded.Remove("me.eladnlg.customhud");
            HudSurfaceOwnership.Resolve();
            bool fallback = HudSurfaceOwnership.OwnerOf(HudSurface.Vitals) ==
                HudSurfaceOwner.ThirdParty("LethalHUD");
            loaded.Clear();
            HudSurfaceOwnership.Resolve();
            assert(lethalHud && priority && fallback && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Vitals),
                "CM5: LethalHUD yields Vitals in Auto; Elads replaces it when present, then fallback and unload restore.");
        }

        private static void Begin(HashSet<string> loaded, Func<HudSurface, HudSurfaceMode> mode)
        {
            UiThemeState.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
            HudSurfaceOwnership.PluginLoadedProbe = loaded.Contains;
            HudSurfaceOwnership.ModeProvider = mode;
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
        }
    }
}
