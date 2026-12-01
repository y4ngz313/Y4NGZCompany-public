using System;
using System.Reflection;
using HarmonyLib;
using Y4NGZCore;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// Feeds <see cref="HudRoundEndRank"/> from vanilla, ends the round-end cards' report and XP presentations at the
    /// round boundary and drives <see cref="HudRoundEndStamps"/>. Client-local: every patched method runs on each peer
    /// for its own player, and nothing here replicates or changes what vanilla does.
    /// <para>Capture: a prefix on the private <c>HUDManager.SetPlayerLevelSmoothly(int)</c> records the entry before
    /// its coroutine moves the XP; when vanilla's <c>SetPlayerLevel</c> ran its no-XP path instead (no coroutine), its
    /// postfix records a zero-gain entry. A <c>SetPlayerLevel</c> another mod's prefix skipped records nothing, and a
    /// call that mod replays later records then.</para>
    /// <para>Round boundary: both slots empty when the ship leaves (before any entry or publish of that round), after
    /// the ship resets (fired) and on a local disconnect. The same three hooks also end every round-end card's report
    /// and XP presentations (<see cref="HudRoundEndCard.EndRound"/>: those tenants stay cue-hidden until their next
    /// Show), so no card carries a page into the next round.</para>
    /// <para>Stamps: a last postfix on <c>HUDManager.FillEndGameStats</c> applies the wipe stamp rule to the filled
    /// report, and the stamps' own hooks on two of those boundaries, the ship leaving and the ship reset, give vanilla's
    /// all-dead picture its stock back (<see cref="HudRoundEndStamps.EndRound"/>). A disconnect writes nothing there:
    /// the picture shows until the menu scene unloads it, so writing its stock would show both stamps for those frames,
    /// and the next HUD's picture records its own. The stamps install apart from the capture, boundaries first, so the
    /// fill postfix never installs without its restore; a missing member or a failed patch in either logs one warning
    /// and leaves the other installed, and a patch body that throws logs once and never reaches vanilla.</para>
    /// </summary>
    internal static class HudRoundEndRankPatches
    {
        private const string LogPrefix = "[RoundEndRank]";

        private static Harmony _harmony;
        private static bool _faultReported;
        private static bool _cardFaultReported;
        private static bool _stampFaultReported;
        // Bumped by every coroutine capture; SetPlayerLevel's postfix compares it with its prefix's copy to tell
        // vanilla's no-XP path (no coroutine started) from a gain.
        private static int _captures;

        /// <summary>
        /// Resolves the vanilla members and patches them. Idempotent; called from <see cref="CorePlugin"/> Awake.
        /// </summary>
        internal static void Install()
        {
            if (_harmony != null)
                return;

            _harmony = new Harmony(CorePlugin.PluginGuid + ".roundendrank");
            InstallRankCapture();
            InstallStamps();
        }

        // A missing member or a failed patch logs one warning and leaves the rank detail to providers.
        private static void InstallRankCapture()
        {
            try
            {
                const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                // HUDManager.cs:2866 (public) and :2899 (private iterator: a prefix runs when SetPlayerLevel creates
                // the coroutine, before it moves localPlayerXP).
                MethodInfo setPlayerLevel = typeof(HUDManager).GetMethod(
                    "SetPlayerLevel", Members, null, new[] { typeof(bool), typeof(bool), typeof(bool) }, null);
                MethodInfo setPlayerLevelSmoothly = AccessTools.Method(typeof(HUDManager), "SetPlayerLevelSmoothly", new[] { typeof(int) });
                // StartOfRound.cs:3015 (private; every peer, as the round ends) and :3543 (public; the fired reset).
                MethodInfo shipLeave = typeof(StartOfRound).GetMethod("ShipLeave", Members, null, Type.EmptyTypes, null);
                MethodInfo resetShip = typeof(StartOfRound).GetMethod("ResetShip", Members, null, Type.EmptyTypes, null);
                // GameNetworkManager.cs:713 (public): every local leave goes through it (the quit menu, a lost host, a
                // kick, an application quit).
                MethodInfo disconnect = typeof(GameNetworkManager).GetMethod("Disconnect", Members, null, Type.EmptyTypes, null);

                string missing = null;
                if (setPlayerLevel == null)
                    missing = AddMissing(missing, "HUDManager.SetPlayerLevel(bool, bool, bool)");
                if (setPlayerLevelSmoothly == null)
                    missing = AddMissing(missing, "HUDManager.SetPlayerLevelSmoothly(int)");
                if (shipLeave == null)
                    missing = AddMissing(missing, "StartOfRound.ShipLeave()");
                if (resetShip == null)
                    missing = AddMissing(missing, "StartOfRound.ResetShip()");
                if (disconnect == null)
                    missing = AddMissing(missing, "GameNetworkManager.Disconnect()");
                if (missing != null)
                {
                    CorePlugin.Log?.LogWarning($"{LogPrefix} Vanilla members not found ({missing}); the round-end rank detail shows only what a provider publishes.");
                    return;
                }

                // The resets first, so a failure part way never leaves a capture without its round boundary. They run
                // First, ahead of any other plugin's prefix there that might already publish the ending round's entry.
                _harmony.Patch(shipLeave, prefix: Method(nameof(ResetEntryPrefix), Priority.First));
                _harmony.Patch(resetShip, postfix: Method(nameof(ResetEntryPostfix), Priority.Normal));
                _harmony.Patch(disconnect, prefix: Method(nameof(ResetEntryPrefix), Priority.First));
                _harmony.Patch(setPlayerLevelSmoothly, prefix: Method(nameof(SetPlayerLevelSmoothlyPrefix), Priority.Normal));
                // First, so the copy is taken before any prefix that skips vanilla, and the zero-gain entry is in the
                // store before other postfixes (Y4NGZUI's round-end cues run Last) read it.
                _harmony.Patch(setPlayerLevel,
                    prefix: Method(nameof(SetPlayerLevelPrefix), Priority.First),
                    postfix: Method(nameof(SetPlayerLevelPostfix), Priority.First));
                CorePlugin.Log?.LogInfo($"{LogPrefix} Round-end rank capture active.");
            }
            catch (Exception e)
            {
                CorePlugin.Log?.LogWarning($"{LogPrefix} Round-end rank capture could not be installed ({e.GetType().Name}: {e.Message}); the round-end rank detail shows only what a provider publishes.");
            }
        }

        // The boundaries first, so the fill postfix never installs without the restore. A missing member or a failed
        // patch logs one warning and leaves the stamps as vanilla draws them.
        private static void InstallStamps()
        {
            try
            {
                MethodInfo shipLeave = AccessTools.Method(typeof(StartOfRound), "ShipLeave", Type.EmptyTypes);
                MethodInfo resetShip = AccessTools.Method(typeof(StartOfRound), "ResetShip", Type.EmptyTypes);
                MethodInfo fill = AccessTools.Method(typeof(HUDManager), nameof(HUDManager.FillEndGameStats));
                string missing = null;
                if (shipLeave == null)
                    missing = AddMissing(missing, "StartOfRound.ShipLeave()");
                if (resetShip == null)
                    missing = AddMissing(missing, "StartOfRound.ResetShip()");
                if (fill == null)
                    missing = AddMissing(missing, "HUDManager.FillEndGameStats");
                if (missing != null)
                {
                    CorePlugin.Log?.LogWarning($"{LogPrefix} Vanilla members not found ({missing}); vanilla draws the end-of-round wipe stamps under every theme.");
                    return;
                }

                _harmony.Patch(shipLeave, prefix: Method(nameof(EndStamps), Priority.Normal));
                _harmony.Patch(resetShip, postfix: Method(nameof(EndStamps), Priority.Normal));
                // Last, after the default-priority postfixes. Harmony runs equal priorities in patch order, so Y4NGZUI's
                // and Contracted's Last postfixes, patched after Core's Awake, run after this one. That order does not
                // matter: only vanilla's body writes the picture's enabled flag read here, and the hand-back is counted
                // from the page, not from an owner's read.
                _harmony.Patch(fill, postfix: Method(nameof(FillEndGameStatsPostfix), Priority.Last));
                HudRoundEndStamps.Subscribe();
            }
            catch (Exception e)
            {
                CorePlugin.Log?.LogWarning($"{LogPrefix} End-of-round wipe stamps could not be installed ({e.GetType().Name}: {e.Message}); vanilla draws them under every theme.");
            }
        }

        private static HarmonyMethod Method(string name, int priority) =>
            new HarmonyMethod(AccessTools.Method(typeof(HudRoundEndRankPatches), name)) { priority = priority };

        private static string AddMissing(string list, string member) => list == null ? member : list + ", " + member;

        private static void ResetEntryPrefix() => ResetEntry();

        private static void ResetEntryPostfix() => ResetEntry();

        // The round boundary: the XP entry clears and the round-end cards' report and XP presentations end, each isolated
        // so one failing never skips the other.
        private static void ResetEntry()
        {
            try
            {
                HudRoundEndRank.ResetEntry();
            }
            catch (Exception e)
            {
                ReportFault("Clearing the XP entry", e);
            }

            try
            {
                HudRoundEndCard.EndRound();
            }
            catch (Exception e)
            {
                ReportCardFault(e);
            }
        }

        // The stamps' round boundary: the ship leaving or reset.
        private static void EndStamps()
        {
            try
            {
                HudRoundEndStamps.EndRound();
            }
            catch (Exception e)
            {
                ReportStampFault("Restoring vanilla's all-dead picture", e);
            }
        }

        private static void FillEndGameStatsPostfix(HUDManager __instance)
        {
            try
            {
                HudRoundEndStamps.OnReportFilled(__instance);
            }
            catch (Exception e)
            {
                ReportStampFault("Applying the wipe stamps", e);
            }
        }

        private static void SetPlayerLevelSmoothlyPrefix(HUDManager __instance, int XPGain)
        {
            try
            {
                // Counted before the capture, so a capture that throws is not retried as a zero gain.
                _captures++;
                HudRoundEndVanillaRankCapture.Capture(__instance, XPGain);
            }
            catch (Exception e)
            {
                ReportFault("Recording the XP entry", e);
            }
        }

        private static void SetPlayerLevelPrefix(out int __state)
        {
            __state = 0;
            try
            {
                __state = _captures;
            }
            catch (Exception e)
            {
                ReportFault("Starting the level-up", e);
            }
        }

        private static void SetPlayerLevelPostfix(HUDManager __instance, bool __runOriginal, int __state)
        {
            try
            {
                // Vanilla ran and started no coroutine: its no-XP path (HUDManager.cs:2886-2892).
                if (__runOriginal && _captures == __state)
                    HudRoundEndVanillaRankCapture.Capture(__instance, 0);
            }
            catch (Exception e)
            {
                ReportFault("Recording the no-XP entry", e);
            }
        }

        private static void ReportFault(string action, Exception e)
        {
            if (_faultReported)
                return;
            _faultReported = true;
            CorePlugin.Log?.LogWarning($"{LogPrefix} {action} failed; vanilla's level-up continues. {e}");
        }

        private static void ReportCardFault(Exception e)
        {
            if (_cardFaultReported)
                return;
            _cardFaultReported = true;
            CorePlugin.Log?.LogWarning($"{LogPrefix} Ending the round-end card's report and XP failed; the cards may stay drawn until their next Show. {e}");
        }

        private static void ReportStampFault(string action, Exception e)
        {
            if (_stampFaultReported)
                return;
            _stampFaultReported = true;
            CorePlugin.Log?.LogWarning($"{LogPrefix} {action} failed; vanilla's all-dead picture may stay cut until the next report. {e}");
        }
    }
}
