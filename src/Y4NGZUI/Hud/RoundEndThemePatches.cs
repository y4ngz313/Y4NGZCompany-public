using System;
using HarmonyLib;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Immersive;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (H3): drives <see cref="RoundEndThemeSlots"/> from the vanilla round-end calls. Page
    /// patches are postfixes at priority Last that pass <c>__runOriginal</c> through, so vanilla and
    /// every other mod have shown the page first and a call a prefix skipped cues nothing. One state-only
    /// prefix on <c>StartOfRound.EndOfGameClientRpc</c> ends the previous report's stock decision.
    /// Nothing here changes what vanilla does or when: no animator, clip or timing is touched.
    /// A theme failure is logged once per site and never reaches the vanilla caller.
    /// Signatures checked against the v81 decompile of HUDManager (FillEndGameStats 2495,
    /// SetPlayerLevel 2866, ApplyPenalty 2978, DisplayDaysLeft 2271, DisplayNewDeadline 2236,
    /// ShowPlayersFiredScreen 2291).
    /// </summary>
    internal static class RoundEndThemePatches
    {
        [Flags]
        private enum FaultSite
        {
            None = 0,
            Report = 1,
            Level = 2,
            Penalty = 4,
            DaysLeft = 8,
            NewDeadline = 16,
            Fired = 32,
            Theme = 64,
            Ownership = 128,
            Ending = 256,
            Over = 512,
        }

        private static Harmony _patchedBy;
        private static bool _subscribed;
        private static RoundEndThemeSlots _slots;
        // #1523 G3b: the one reader of vanilla's round-end pages, set on the report, XP, fines and fired slots.
        private static HudRoundEndVanillaSource _source;
        private static FaultSite _faultsLogged;

        /// <summary>
        /// Applies the round-end patches once per Harmony owner and subscribes the theme-package and
        /// ownership listeners. Subscribing resolves nothing; ownership is first read when vanilla
        /// fills the first report.
        /// </summary>
        internal static void Install(Harmony harmony)
        {
            if (harmony != null && !ReferenceEquals(_patchedBy, harmony))
            {
                _patchedBy = harmony;
                TryPatch(harmony, typeof(RoundEndThemeFillEndGameStatsPatch));
                TryPatch(harmony, typeof(RoundEndThemeSetPlayerLevelPatch));
                TryPatch(harmony, typeof(RoundEndThemeApplyPenaltyPatch));
                TryPatch(harmony, typeof(RoundEndThemeDisplayDaysLeftPatch));
                TryPatch(harmony, typeof(RoundEndThemeDisplayNewDeadlinePatch));
                TryPatch(harmony, typeof(RoundEndThemeShowPlayersFiredScreenPatch));
                TryPatch(harmony, typeof(RoundEndThemeEndOfGameClientRpcPatch));
                TryPatch(harmony, typeof(RoundEndThemeShipLeavePatch));
                TryPatch(harmony, typeof(RoundEndThemeResetShipPatch));
                TryPatch(harmony, typeof(RoundEndThemeDisconnectPatch));
            }

            if (_subscribed)
                return;
            _subscribed = true;
            _source = new HudRoundEndVanillaSource();
            _slots = new RoundEndThemeSlots(HudSurfaceOwnership.IsOwnedByY4ngzUi, _source);
            HudSurfaceOwnership.OwnershipChanged += OnOwnershipChanged;
            HudThemePackages.Changed += OnThemePackagesChanged;
        }

        /// <summary>
        /// Plugin teardown: unsubscribes, then unbinds every slot so each attachment restores its
        /// vanilla page while the theme bundle is still loaded, and empties the source. Later postfixes
        /// do nothing.
        /// </summary>
        internal static void Teardown()
        {
            if (_subscribed)
            {
                HudSurfaceOwnership.OwnershipChanged -= OnOwnershipChanged;
                HudThemePackages.Changed -= OnThemePackagesChanged;
                _subscribed = false;
            }

            RoundEndThemeSlots slots = _slots;
            HudRoundEndVanillaSource source = _source;
            _slots = null;
            _source = null;
            slots?.Unbind();
            source?.Clear();
        }

        /// <summary>The next report's results arrive: the Immersive round-end page ends at once and forgets every field.</summary>
        internal static void OnRoundEnding()
        {
            try
            {
                _slots?.OnRoundEnding();
                VisorFrameRoundEndPage.EndRound();
            }
            catch (Exception e)
            {
                LogFaultOnce(FaultSite.Ending, e);
            }
        }

        /// <summary>
        /// The round is over (the ship leaves or resets, or the session ends): the Immersive quota banner and round-end
        /// page end at once and forget their texts, and the Immersive report's stock hold lets go.
        /// </summary>
        internal static void OnRoundOver()
        {
            try
            {
                ImmersiveThemePackage.OnRoundOver();
                (_slots?.Quota.Attachment as IVisorRoundEndLife)?.EndRound();
                VisorFrameRoundEndPage.EndRound();
            }
            catch (Exception e)
            {
                LogFaultOnce(FaultSite.Over, e);
            }
        }

        internal static void OnReportFilled(HUDManager hud, bool ran)
        {
            RoundEndThemeSlots slots = _slots;
            if (slots == null)
                return;
            try
            {
                // Decided at every fill, a skipped one too: the report, XP and fines stay stock for this whole report when
                // the Immersive frame does not draw as it starts.
                ImmersiveThemePackage.OnReportStart(UiThemeState.RequestedHudTheme == HudTheme.Immersive, ImmersiveFrame.Draws);
                if (ran)
                {
                    VisorFrameRoundEndPage.OnReportFilled();
                    _source.ReadReport(hud);
                }
                slots.OnReportFilled(RoundEndRoots.Report(hud), RoundEndRoots.LevelUp(hud), ran);
            }
            catch (Exception e)
            {
                LogFaultOnce(FaultSite.Report, e);
            }
        }

        internal static void OnLevelSet(HUDManager hud, bool ran)
        {
            RoundEndThemeSlots slots = _slots;
            if (slots == null)
                return;
            try
            {
                slots.OnLevelSet(RoundEndRoots.LevelUp(hud), ran);
            }
            catch (Exception e)
            {
                LogFaultOnce(FaultSite.Level, e);
            }
        }

        internal static void OnPenaltyApplied(HUDManager hud, bool ran)
        {
            RoundEndThemeSlots slots = _slots;
            if (slots == null)
                return;
            try
            {
                if (ran)
                    _source.ReadFines(hud);
                slots.OnPenaltyApplied(RoundEndRoots.Penalty(hud), ran);
            }
            catch (Exception e)
            {
                LogFaultOnce(FaultSite.Penalty, e);
            }
        }

        internal static void OnDaysLeftShown(HUDManager hud, int daysLeft, bool ran)
        {
            RoundEndThemeSlots slots = _slots;
            if (slots == null)
                return;
            try
            {
                slots.OnDaysLeftShown(RoundEndRoots.ProfitQuota(hud), daysLeft, ran);
            }
            catch (Exception e)
            {
                LogFaultOnce(FaultSite.DaysLeft, e);
            }
        }

        internal static void OnNewDeadline(HUDManager hud, bool ran)
        {
            RoundEndThemeSlots slots = _slots;
            if (slots == null)
                return;
            try
            {
                slots.OnNewDeadline(RoundEndRoots.ProfitQuota(hud), ran);
            }
            catch (Exception e)
            {
                LogFaultOnce(FaultSite.NewDeadline, e);
            }
        }

        internal static void OnFiredScreen(HUDManager hud, bool show, bool ran)
        {
            RoundEndThemeSlots slots = _slots;
            if (slots == null)
                return;
            try
            {
                if (ran && show)
                    _source.ReadFired(hud);
                slots.OnFiredScreen(RoundEndRoots.GameOver(hud), show, ran);
            }
            catch (Exception e)
            {
                LogFaultOnce(FaultSite.Fired, e);
            }
        }

        private static void TryPatch(Harmony harmony, Type patch)
        {
            try
            {
                harmony.PatchAll(patch);
            }
            catch (Exception e)
            {
                UiPlugin.Log?.LogWarning($"[Y4NGZUI] Round-end theme patch {patch.Name} was not applied: {e.Message}");
            }
        }

        // A throw here reaches a vanilla round-end caller or a shared event: one warning per site per
        // session (CODING_STANDARDS §6).
        private static void LogFaultOnce(FaultSite site, Exception e)
        {
            if ((_faultsLogged & site) != 0)
                return;

            _faultsLogged |= site;
            UiPlugin.Log?.LogWarning(
                $"[Y4NGZUI] Round-end theme {site} failed; vanilla's page is unaffected and further failures there are not reported: {e}");
        }

        // HudSurfaceOwnership swallows a listener's exception without a trace, so this one logs its own.
        private static void OnOwnershipChanged()
        {
            try
            {
                _slots?.OnOwnershipChanged();
            }
            catch (Exception e)
            {
                LogFaultOnce(FaultSite.Ownership, e);
            }
        }

        private static void OnThemePackagesChanged()
        {
            try
            {
                _slots?.Sync();
            }
            catch (Exception e)
            {
                LogFaultOnce(FaultSite.Theme, e);
            }

            // After the pages a theme stopped drawing were handed back: the stock colors the Default
            // preset's restore held for them while the theme drew them.
            try
            {
                VanillaUiThemePolish.ReleaseHeldRoundEndColors();
            }
            catch (Exception e)
            {
                LogFaultOnce(FaultSite.Theme, e);
            }
        }
    }

    /// <summary><c>public void FillEndGameStats(EndOfGameStats stats, int scrapCollected = 0)</c>.</summary>
    [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.FillEndGameStats))]
    internal static class RoundEndThemeFillEndGameStatsPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(HUDManager __instance, bool __runOriginal)
        {
            RoundEndThemePatches.OnReportFilled(__instance, __runOriginal);
        }
    }

    /// <summary>
    /// <c>public void SetPlayerLevel(bool isDead, bool mostProfitable, bool allPlayersDead)</c>.
    /// Contracted skips it under the report and replays it when the level box can show; Y4NGZUpgrades
    /// skips it for good and fills the box itself, so the XP page is armed at FillEndGameStats.
    /// </summary>
    [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.SetPlayerLevel))]
    internal static class RoundEndThemeSetPlayerLevelPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(HUDManager __instance, bool __runOriginal)
        {
            RoundEndThemePatches.OnLevelSet(__instance, __runOriginal);
        }
    }

    /// <summary><c>public void ApplyPenalty(int playersDead, int bodiesInsured)</c>.</summary>
    [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.ApplyPenalty))]
    internal static class RoundEndThemeApplyPenaltyPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(HUDManager __instance, bool __runOriginal)
        {
            RoundEndThemePatches.OnPenaltyApplied(__instance, __runOriginal);
        }
    }

    /// <summary>
    /// <c>public void DisplayDaysLeft(int daysLeft)</c>. Contracted skips it under the report and
    /// replays it after the XP window.
    /// </summary>
    [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.DisplayDaysLeft))]
    internal static class RoundEndThemeDisplayDaysLeftPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(HUDManager __instance, int daysLeft, bool __runOriginal)
        {
            RoundEndThemePatches.OnDaysLeftShown(__instance, daysLeft, __runOriginal);
        }
    }

    /// <summary><c>public void DisplayNewDeadline(int overtimeBonus)</c>.</summary>
    [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.DisplayNewDeadline))]
    internal static class RoundEndThemeDisplayNewDeadlinePatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(HUDManager __instance, bool __runOriginal)
        {
            RoundEndThemePatches.OnNewDeadline(__instance, __runOriginal);
        }
    }

    /// <summary><c>public void ShowPlayersFiredScreen(bool show)</c>.</summary>
    [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.ShowPlayersFiredScreen))]
    internal static class RoundEndThemeShowPlayersFiredScreenPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(HUDManager __instance, bool show, bool __runOriginal)
        {
            RoundEndThemePatches.OnFiredScreen(__instance, show, __runOriginal);
        }
    }

    /// <summary>Ends the previous report's stock decision before this round end can fill its report.</summary>
    [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.EndOfGameClientRpc))]
    internal static class RoundEndThemeEndOfGameClientRpcPatch
    {
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void Prefix()
        {
            RoundEndThemePatches.OnRoundEnding();
        }
    }

    /// <summary><c>private void ShipLeave()</c>: every peer, as the ship takes off.</summary>
    [HarmonyPatch(typeof(StartOfRound), "ShipLeave")]
    internal static class RoundEndThemeShipLeavePatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            RoundEndThemePatches.OnRoundOver();
        }
    }

    /// <summary><c>public void ResetShip()</c>: the fired reset.</summary>
    [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.ResetShip))]
    internal static class RoundEndThemeResetShipPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            RoundEndThemePatches.OnRoundOver();
        }
    }

    /// <summary><c>public void Disconnect()</c>: every local leave of a session.</summary>
    [HarmonyPatch(typeof(GameNetworkManager), nameof(GameNetworkManager.Disconnect))]
    internal static class RoundEndThemeDisconnectPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            RoundEndThemePatches.OnRoundOver();
        }
    }
}
