// #1741 (MonitorTakeover refresh) rows for ModuleDecouplingRegression.
//
// Everything here runs the real sources the csproj links: the per-quota options and the quota Mode
// bound into a real BepInEx ConfigFile, the Mode's effects, the reward-screen policy, the grant
// parser, the deadline arithmetic, the v3 payload codec, the presentation gate behind the takeover
// handoff flag, the forced-route lock behind the Core finale-route facade, the period-state wire,
// the next-landing item provider and the reward ledger, with the existing rollover publisher stubs
// driving a host rollover.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx.Configuration;
using BepInEx.Logging;
using Y4NGZCompany.Core;
using Y4NGZCompany.ShipSystems.Takeover;
using Y4NGZCore.Modules;
using Y4NGZCore.Modules.Quota;
using Y4NGZCore.Modules.Routes;
using LedgerOutcome = Y4NGZCompany.Core.QuotaRewardOutcome;
using static TestRun;

namespace ModuleDecouplingRegression
{
    internal static partial class Program
    {
        // ================================================== #1741 F1: per-quota options
        private static void MilestoneOptionsBindTheirFourKeysThroughTheRealConfig()
        {
            string path = Path.Combine(Path.GetTempPath(), "y4ngz-1741-" + Guid.NewGuid().ToString("N") + ".cfg");
            try
            {
                File.WriteAllText(path, string.Join("\n", new[]
                {
                    "[Quota 2]",
                    "DeadlineDays = 7",
                    "ForceRoute = Titan",
                    "GrantItems = Shovel|2;Flashlight",
                    "GrantShipUpgrade = Teleporter;Signal Translator",
                    "",
                    "[Quota 3]",
                    "DeadlineDays = 30",
                    "",
                    "[Quota 4]",
                    "GrantItems = Shovel|abc;Boots",
                    "",
                }));
                var config = new ConfigFile(path, false) { SaveOnConfigSet = false };

                var warnings = new List<string>();
                QuotaMilestoneOptions q2 = QuotaMilestoneOptions.Bind(config, "Quota 2", warnings.Add);

                var keys = new SortedSet<string>(
                    config.Keys.Where(k => k.Section == "Quota 2").Select(k => k.Key), StringComparer.Ordinal);
                AssertEqual(
                    "AlarmFile,DeadlineDays,ForceRoute,GrantItems,GrantShipUpgrade,Soundtrack,VoiceFiles",
                    string.Join(",", keys));

                Assert(q2.EffectiveDeadlineDays == 7, "[Quota 2] DeadlineDays = 7 must read back 7.");
                AssertEqual("Titan", q2.ForcedRouteName);
                Assert(q2.Grants.Items.Count == 2
                       && q2.Grants.Items[0].Name == "Shovel" && q2.Grants.Items[0].Count == 2
                       && q2.Grants.Items[1].Name == "Flashlight" && q2.Grants.Items[1].Count == 1,
                    "[Quota 2] GrantItems must read back as (Shovel,2),(Flashlight,1).");
                Assert(q2.Grants.ShipUpgrades.Count == 2
                       && q2.Grants.ShipUpgrades[0] == "Teleporter" && q2.Grants.ShipUpgrades[1] == "Signal Translator",
                    "[Quota 2] GrantShipUpgrade must read back as Teleporter, Signal Translator.");
                Assert(warnings.Count == 0, "Valid [Quota 2] values must not warn.");

                // The views are cached parses: a SettingChanged re-parses, a plain read never does.
                q2.Grants.GrantItems.Value = "Boots|3";
                q2.ForceRoute.Value = "  8-Titan ";
                q2.Grants.GrantShipUpgrade.Value = "Teleporter;teleporter";
                Assert(q2.Grants.Items.Count == 1 && q2.Grants.Items[0].Name == "Boots" && q2.Grants.Items[0].Count == 3,
                    "Editing GrantItems must refresh the parsed items.");
                AssertEqual("8-Titan", q2.ForcedRouteName);
                Assert(q2.Grants.ShipUpgrades.Count == 1 && warnings.Count == 1,
                    "Editing GrantShipUpgrade must re-parse once and warn once for the duplicate.");
                int before = warnings.Count;
                for (int i = 0; i < 5; i++)
                {
                    IReadOnlyList<QuotaItemGrant> unused = q2.Grants.Items;
                    IReadOnlyList<string> unusedUpgrades = q2.Grants.ShipUpgrades;
                }
                Assert(warnings.Count == before, "Reading the cached views must never re-parse or re-warn.");

                // DeadlineDays above the range is clamped to 14 (the key's range and the view agree).
                QuotaMilestoneOptions q3 = QuotaMilestoneOptions.Bind(config, "Quota 3", warnings.Add);
                Assert(q3.EffectiveDeadlineDays == QuotaMilestoneGrantParser.MaxDeadlineDays
                       && QuotaMilestoneGrantParser.MaxDeadlineDays == 14,
                    "DeadlineDays = 30 must clamp to 14.");

                // A bad entry in the file warns once at bind and the good entry survives.
                warnings.Clear();
                QuotaMilestoneOptions q4 = QuotaMilestoneOptions.Bind(config, "Quota 4", warnings.Add);
                Assert(warnings.Count == 1 && warnings[0].Contains("Shovel|abc"),
                    "A bad [Quota 4] GrantItems entry must warn exactly once at bind, naming the entry.");
                Assert(q4.Grants.Items.Count == 1 && q4.Grants.Items[0].Name == "Boots" && q4.Grants.Items[0].Count == 1,
                    "The valid sibling of a bad GrantItems entry must still be granted.");

                // A section with none of the keys written forces nothing and grants nothing.
                QuotaMilestoneOptions q5 = QuotaMilestoneOptions.Bind(config, "Quota 5", warnings.Add);
                Assert(q5.EffectiveDeadlineDays == 0 && q5.ForcedRouteName.Length == 0
                       && q5.Grants.Items.Count == 0 && q5.Grants.ShipUpgrades.Count == 0,
                    "A [Quota N] section without the four keys must keep the game's deadline, force no route and grant nothing.");
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        // ================================================== quota Mode
        internal static string TempConfigPath() =>
            Path.Combine(Path.GetTempPath(), "y4ngz-quota-mode-" + Guid.NewGuid().ToString("N") + ".cfg");

        // The effects a completed quota's Mode decides, in the order of each expected row below.
        private static readonly string[] ModeEffects =
        {
            "takeover", "quota dialogue", "quota media", "reward screen", "the section's reward-screen lines",
            "credits", "tokens", "six unlocks", "fuel", "DeadlineDays", "ForceRoute", "GrantItems", "GrantShipUpgrade",
        };

        private static void QuotaModeDecidesEachEffectOfACompletedQuota()
        {
            var expected = new (QuotaMode Mode, bool[] Effects)[]
            {
                (QuotaMode.TakeoverAndRewards, new[] { true, true, true, true, true, true, true, true, true, true, true, true, true }),
                (QuotaMode.RewardsOnly, new[] { false, true, true, true, true, true, true, true, true, true, true, true, true }),
                (QuotaMode.TakeoverOnly, new[] { true, true, true, true, false, false, false, false, false, false, false, false, false }),
                (QuotaMode.Nothing, new[] { false, false, false, false, false, false, false, false, false, false, false, false, false }),
            };

            foreach ((QuotaMode written, bool[] effects) in expected)
            {
                string path = TempConfigPath();
                try
                {
                    File.WriteAllText(path, "[Quota 2]\nMode = " + written + "\n");
                    var config = new ConfigFile(path, false) { SaveOnConfigSet = false };
                    QuotaMode mode = QuotaMilestoneOptions.BindMode(config, "Quota 2", null).Value;
                    Assert(mode == written, $"[Quota 2] Mode = {written} must bind as {written}, got {mode}.");

                    bool rewards = mode.GrantsRewards();
                    bool[] actual =
                    {
                        QuotaModeEffects.HostPlaysTakeover(true, true, mode),
                        mode.UsesQuotaDialogueAndMedia(),
                        mode.UsesQuotaDialogueAndMedia(),
                        QuotaUnlockAnnouncementPolicy.ShowsRewardScreen(true, mode),
                        rewards, rewards, rewards, rewards, rewards, rewards, rewards, rewards, rewards,
                    };
                    Assert(actual.Length == ModeEffects.Length && effects.Length == ModeEffects.Length,
                        "Every Mode row must name each effect once.");
                    for (int i = 0; i < ModeEffects.Length; i++)
                    {
                        Assert(actual[i] == effects[i],
                            $"Mode {written}: {ModeEffects[i]} must be {(effects[i] ? "on" : "off")}.");
                    }
                }
                finally
                {
                    if (File.Exists(path))
                        File.Delete(path);
                }
            }
        }

        private static void ProgressionOffOrNoSectionAlwaysPlaysTheTakeover()
        {
            foreach (QuotaMode mode in (QuotaMode[])Enum.GetValues(typeof(QuotaMode)))
            {
                Assert(QuotaModeEffects.HostPlaysTakeover(false, true, mode),
                    $"With quota progression off, Mode {mode} must not stop the takeover.");
            }
            Assert(QuotaModeEffects.HostPlaysTakeover(true, false, QuotaMode.Nothing),
                "A quota without a section must play the takeover.");
        }

        private static void ModeNothingShowsNoRewardScreenWhileProgressionIsOn()
        {
            Assert(!QuotaUnlockAnnouncementPolicy.ShowsRewardScreen(true, QuotaMode.Nothing),
                "With quota progression on, Mode Nothing must show no reward screen at all.");
            foreach (QuotaMode mode in (QuotaMode[])Enum.GetValues(typeof(QuotaMode)))
            {
                Assert(QuotaUnlockAnnouncementPolicy.ShowsRewardScreen(false, mode),
                    $"With quota progression off, Mode {mode} must keep the reward screen.");
                if (mode != QuotaMode.Nothing)
                {
                    Assert(QuotaUnlockAnnouncementPolicy.ShowsRewardScreen(true, mode),
                        $"With quota progression on, Mode {mode} must keep the reward screen.");
                }
            }
        }

        // A word BepInEx cannot parse and a number that names no Mode both bind the default and
        // leave one Warning naming the section.
        private static void UnknownModeBindsTakeoverAndRewardsWithAWarning()
        {
            foreach (string written in new[] { "Sometimes", "7" })
            {
                string path = TempConfigPath();
                var log = new CapturedWarnings();
                ManualLogSource source = BepInEx.Logging.Logger.CreateLogSource("QuotaModeRow");
                BepInEx.Logging.Logger.Listeners.Add(log);
                try
                {
                    File.WriteAllText(path, "[Quota 2]\nMode = " + written + "\n");
                    var config = new ConfigFile(path, false) { SaveOnConfigSet = false };
                    ConfigEntry<QuotaMode> mode = null;
                    Exception thrown = null;
                    try { mode = QuotaMilestoneOptions.BindMode(config, "Quota 2", source); }
                    catch (Exception ex) { thrown = ex; }

                    Assert(thrown == null, $"Mode = {written} must not throw at bind, got {thrown?.GetType().Name}.");
                    Assert(mode != null && mode.Value == QuotaMode.TakeoverAndRewards,
                        $"Mode = {written} must bind as TakeoverAndRewards, got {mode?.Value}.");
                    Assert(log.Warnings.Count == 1 && log.Warnings[0].Contains("Quota 2"),
                        $"Mode = {written} must leave one Warning naming [Quota 2], got {log.Warnings.Count}: {string.Join(" | ", log.Warnings)}.");
                }
                finally
                {
                    BepInEx.Logging.Logger.Listeners.Remove(log);
                    BepInEx.Logging.Logger.Sources.Remove(source);
                    if (File.Exists(path))
                        File.Delete(path);
                }
            }
        }

        private sealed class CapturedWarnings : ILogListener
        {
            internal readonly List<string> Warnings = new List<string>();

            public void LogEvent(object sender, LogEventArgs eventArgs)
            {
                if (eventArgs.Level == BepInEx.Logging.LogLevel.Warning)
                    Warnings.Add(eventArgs.Data?.ToString() ?? string.Empty);
            }

            public void Dispose() { }
        }

        private static void NewQuotaSectionsWriteTheNewDefaults()
        {
            string path = TempConfigPath();
            try
            {
                var config = new ConfigFile(path, false) { SaveOnConfigSet = true };
                QuotaMilestoneOptions.BindMode(config, "Quota 1", null);
                QuotaMilestoneOptions.BindName(config, "Quota 1");
                QuotaMilestoneOptions.BindGrantTokensPerPlayer(config, "Quota 1");
                QuotaMilestoneOptions.BindGrantGroupCredits(config, "Quota 1");

                string[] written = File.ReadAllLines(path);
                foreach (string line in new[] { "Mode = TakeoverAndRewards", "Name = ", "GrantTokensPerPlayer = 0", "GrantGroupCredits = 100" })
                    Assert(written.Contains(line), $"A new [Quota 1] section must be written with '{line}'.");
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        // [Quotas 10 And Later] holds the five reward keys at the [Quota N] defaults and nothing else, its
        // values are read live, and a file that already sets a [Quota N] reward keeps it.
        private static void RepeatingRewardSectionWritesOnlyTheFiveRewardKeys()
        {
            const string section = MonitorTakeoverConfigSchemaMigration.RepeatingQuotaSection;
            string path = TempConfigPath();
            try
            {
                File.WriteAllText(path, "[Quota 3]\nGrantGroupCredits = 250\nGrantItems = Shovel|2\n");
                var config = new ConfigFile(path, false) { SaveOnConfigSet = true };
                var warnings = new List<string>();
                ConfigEntry<int> quota3Credits = QuotaMilestoneOptions.BindGrantGroupCredits(config, "Quota 3");
                QuotaMilestoneOptions quota3 = QuotaMilestoneOptions.Bind(config, "Quota 3", warnings.Add);
                QuotaRewardOptions repeating = QuotaRewardOptions.BindRepeating(config, warnings.Add);

                var written = new SortedSet<string>(StringComparer.Ordinal);
                string current = null;
                foreach (string line in File.ReadAllLines(path).Select(line => line.Trim()))
                {
                    if (line.StartsWith("[") && line.EndsWith("]")) current = line.Substring(1, line.Length - 2);
                    else if (current == section && line.Length > 0 && !line.StartsWith("#")) written.Add(line);
                }
                AssertEqual("Quotas 10 And Later", section);
                AssertEqual("GrantGroupCredits = 100|GrantItems =|GrantShipFuel = 0|GrantShipUpgrade =|GrantTokensPerPlayer = 0",
                    string.Join("|", written));
                Assert(new ConfigEntryBase[]
                       {
                           repeating.GrantTokensPerPlayer, repeating.GrantGroupCredits, repeating.GrantShipFuel,
                           repeating.Grants.GrantItems, repeating.Grants.GrantShipUpgrade,
                       }.All(entry => entry.Description.Description.Contains("from 10 on") && !entry.Description.Description.Contains("Mode")),
                    $"Every [{section}] key must describe the quotas from 10 on and name no Mode.");

                Assert(quota3Credits.Value == 250 && quota3.Grants.Items.Count == 1 && quota3.Grants.Items[0].Name == "Shovel" && quota3.Grants.Items[0].Count == 2,
                    "Binding the repeating section must leave a file's own [Quota 3] reward values alone.");
                QuotaRewardSpec spec = repeating.Spec(11);
                Assert(spec.Quota == 11 && spec.Credits == 100 && spec.Tokens == 0 && spec.Fuel == 0f && !spec.PaysNothing,
                    "The repeating reward at its defaults pays 100 credits for the quota asked.");
                repeating.GrantGroupCredits.Value = 300;
                repeating.Grants.GrantItems.Value = "Shovel|2";
                spec = repeating.Spec(12);
                Assert(spec.Credits == 300 && spec.Items.Count == 1 && spec.Items[0].Count == 2 && warnings.Count == 0,
                    "A changed repeating value must apply to the next spec built.");
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        private static void RewardScreenHeaderShowsTheQuotaName()
        {
            const string sub = "NEW AUTHORIZATIONS";
            foreach (string blank in new[] { string.Empty, "   ", null, "\t\r\n" })
                AssertEqual("QUOTA 3|" + sub, Header(3, blank));
            AssertEqual("QUOTA 12|" + sub, Header(12, string.Empty));

            AssertEqual("NIGHT SHIFT|QUOTA 3 \u00B7 " + sub, Header(3, "Night Shift"));
            AssertEqual("NIGHTSHIFT|QUOTA 3 \u00B7 " + sub, Header(3, "  Night\nShift\t"));

            // The whole name is the title: the screen shrinks it and ends it with an ellipsis.
            const string longName = "The Long Night Shift Of The Third Quota Crew";
            AssertEqual(longName.ToUpperInvariant() + "|QUOTA 3 \u00B7 " + sub, Header(3, longName));
            string pair = "\uD83D\uDE80";
            AssertEqual("ABCDEFGHIJ" + pair + "K|QUOTA 3 \u00B7 " + sub, Header(3, "abcdefghij" + pair + "k"));
        }

        private static string Header(int quota, string name)
        {
            (string title, string subLine) = QuotaUnlockAnnouncementPolicy.Header(quota, name);
            return title + "|" + subLine;
        }

        // ================================================== #1741 F2: payload wire v3
        private static void QuotaPayloadWireV3RoundTripsTheHostDecisions()
        {
            AssertEqual("Y4NGZCompany.QuotaTakeoverPayload.v3", QuotaTakeoverPayloadWire.MessageName);

            foreach (bool enabled in new[] { false, true })
            {
                foreach (int days in new[] { 7, 0 })
                {
                    var sent = new QuotaTakeoverPayload(
                        4, "Quota met. Stand by.", "media.mp4", "mhash", 9,
                        "alarm.wav", "ahash", "a.mp3,b.ogg", "h1,h2", enabled, days, "Night Shift");
                    byte[] blob = QuotaTakeoverPayloadWire.Encode(in sent);
                    bool ok = QuotaTakeoverPayloadWire.TryDecode(blob, out QuotaTakeoverPayload got);
                    Assert(ok && SamePayload(sent, got) && got.TakeoverEnabled == enabled && got.NextDeadlineDays == days
                           && got.QuotaName == "Night Shift",
                        $"The v3 blob must round-trip TakeoverEnabled={enabled} NextDeadlineDays={days} and the quota name with every existing field.");
                }
            }

            // The quota name arrives whole, or cut at its byte cap without splitting a UTF-8
            // sequence, and the host's stored copy (AsSent) is the string every client decodes.
            string pair = "\uD83D\uDE80";
            foreach ((string name, string expected) in new[]
            {
                (string.Empty, string.Empty),
                ("Night Shift", "Night Shift"),
                ("Crew " + pair + " One", "Crew " + pair + " One"),
                // 200 bytes of two-byte characters: the 63rd would end at byte 126.
                (new string('\u00E9', 100), new string('\u00E9', 62)),
                // The four-byte pair would end at byte 127.
                (new string('a', 123) + pair, new string('a', 123)),
                // A lone surrogate travels as U+FFFD.
                ("Crew\uD800", "Crew\uFFFD"),
            })
            {
                var sent = new QuotaTakeoverPayload(
                    5, "d", "m", "h", 1, string.Empty, string.Empty, string.Empty, string.Empty, true, 0, name);
                Assert(QuotaTakeoverPayloadWire.TryDecode(QuotaTakeoverPayloadWire.Encode(in sent), out QuotaTakeoverPayload got)
                       && got.QuotaName == expected
                       && QuotaTakeoverPayloadWire.AsSent(name, QuotaTakeoverPayloadWire.QuotaNameMaxBytes) == expected
                       && Encoding.UTF8.GetByteCount(got.QuotaName) <= QuotaTakeoverPayloadWire.QuotaNameMaxBytes,
                    $"A quota name of {name.Length} characters must arrive, and be stored by the host, as the expected {expected.Length} characters within {QuotaTakeoverPayloadWire.QuotaNameMaxBytes} bytes.");
            }

            var payload = new QuotaTakeoverPayload(
                4, "Quota met.", "media.mp4", "mhash", 9, "alarm.wav", "ahash", "a.mp3", "h1", false, 7, "Night Shift");
            Assert(payload.WithDialogue("Other.", 2).QuotaName == "Night Shift"
                   && payload.WithAudio("b.wav", "bhash", "c.mp3", "h2").QuotaName == "Night Shift"
                   && payload.WithNextDeadlineDays(3).QuotaName == "Night Shift",
                "WithDialogue, WithAudio and WithNextDeadlineDays must keep the quota name.");
            byte[] good = QuotaTakeoverPayloadWire.Encode(in payload);
            for (int length = 0; length < good.Length; length++)
            {
                Assert(!QuotaTakeoverPayloadWire.TryDecode(good.Take(length).ToArray(), out _),
                    $"A blob truncated to {length} of {good.Length} bytes must be rejected.");
            }

            foreach (byte format in new byte[] { 0, (byte)(QuotaTakeoverPayloadWire.FormatVersion + 1), 0xFF })
            {
                byte[] unknown = (byte[])good.Clone();
                unknown[0] = format;
                Assert(!QuotaTakeoverPayloadWire.TryDecode(unknown, out _),
                    $"An unknown format byte ({format}) must be rejected.");
            }

            // The previous layout of this message, built by hand: format byte 1, the same header,
            // seven fields and no quota name.
            byte[] previousLayout;
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write((byte)1);
                writer.Write(4);
                writer.Write(9);
                writer.Write(false);
                writer.Write(7);
                foreach (string field in new[] { "Quota met.", "media.mp4", "mhash", "alarm.wav", "ahash", "a.mp3", "h1" })
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(field);
                    writer.Write((ushort)bytes.Length);
                    writer.Write(bytes);
                }
                writer.Flush();
                previousLayout = stream.ToArray();
            }
            Assert(!QuotaTakeoverPayloadWire.TryDecode(previousLayout, out _),
                "A blob in the previous layout of this message (format byte 1, no quota name) must be rejected.");

            Assert(!QuotaTakeoverPayloadWire.TryDecode(good.Concat(new byte[] { 0 }).ToArray(), out _),
                "A blob with trailing bytes must be rejected.");
            Assert(!QuotaTakeoverPayloadWire.TryDecode(null, out _),
                "A missing blob must be rejected.");

            var oversized = new QuotaTakeoverPayload(
                1, "d", "m", new string('h', 400), 1, string.Empty, string.Empty, string.Empty, string.Empty, true, 0, string.Empty);
            Assert(QuotaTakeoverPayloadWire.TryDecode(QuotaTakeoverPayloadWire.Encode(in oversized), out QuotaTakeoverPayload capped)
                   && capped.MediaHash.Length == QuotaTakeoverPayloadWire.MediaHashMaxBytes,
                "A hash longer than its FixedString128 capacity must be cut at the cap, not rejected or overrun.");
        }

        private static bool SamePayload(QuotaTakeoverPayload a, QuotaTakeoverPayload b) =>
            a.Quota == b.Quota && a.Dialogue == b.Dialogue && a.MediaFile == b.MediaFile
            && a.MediaHash == b.MediaHash && a.SelectionId == b.SelectionId
            && a.AlarmAudioFile == b.AlarmAudioFile && a.AlarmAudioHash == b.AlarmAudioHash
            && a.MumbleAudioFiles == b.MumbleAudioFiles && a.MumbleAudioHashes == b.MumbleAudioHashes
            && a.TakeoverEnabled == b.TakeoverEnabled && a.NextDeadlineDays == b.NextDeadlineDays
            && a.QuotaName == b.QuotaName;

        // ================================================== #1741 F3: rollover with the takeover off
        private static void RolloverWithTakeoverOffKeepsTheRewardsAndOwesOnlyTheCeremony()
        {
            Reset();
            QuotaPresentationGate.Reset();
            QuotaTakeoverHandoff.ResetForTests();
            Unity.Netcode.NetworkManager.Singleton = new Unity.Netcode.NetworkManager
            {
                IsListening = true,
                IsServer = true,
            };

            var credits = new StubRewardProvider(QuotaRewardKinds.Credits, QuotaRewardResult.Granted);
            var items = new StubRewardProvider(QuotaRewardKinds.NextLandingItem, QuotaRewardResult.Granted);
            var upgrades = new StubRewardProvider(QuotaRewardKinds.ShipUpgrade, QuotaRewardResult.Granted);
            QuotaRewardBroker.RegisterProvider(credits);
            QuotaRewardBroker.RegisterProvider(items);
            QuotaRewardBroker.RegisterProvider(upgrades);

            var ledger = new HashSet<string>(StringComparer.Ordinal);
            int subscriberCalls = 0;
            bool armed = true;
            // The host subscriber of the shipped path: arm the gate with the host's decision, then
            // offer the milestone rewards for the completed quota.
            QuotaRolloverNotifications.QuotaRolloverFinalized += rollover =>
            {
                subscriberCalls++;
                armed = QuotaPresentationGate.Arm(rollover.CompletedQuotaCount, playTakeover: false, isHost: true);
                QuotaRewardLedger.ApplyBrokered(ledger, rollover.CompletedQuotaCount, "credits",
                    QuotaRewardKinds.Credits, 500f, out _, out _, out _);
                QuotaRewardLedger.OfferMilestoneGrants(
                    ledger,
                    rollover.CompletedQuotaCount,
                    new[] { new KeyValuePair<string, int>("Shovel", 2), new KeyValuePair<string, int>("Flashlight", 1) },
                    new[] { "Teleporter", "Signal Translator" },
                    out _);
            };

            var time = new TimeOfDay { profitQuota = 500, quotaFulfilled = 525, timesFulfilledQuota = 1, daysUntilDeadline = 0 };
            object before = InvokePublisherPrefix(time);
            time.profitQuota = 800;
            time.timesFulfilledQuota = 2;
            time.daysUntilDeadline = 3;
            InvokePublisherPostfix(time, before);
            InvokePublisherPostfix(time, before); // a second call with the same count, which the latch refuses

            Assert(subscriberCalls == 1, "The host subscriber must run once for one rollover.");
            Assert(!armed && !QuotaTakeoverHandoff.QuotaJustCompleted && !QuotaTakeoverHandoff.AnyPending,
                "A rollover whose Mode has no takeover must leave the handoff flag false.");
            Assert(QuotaPresentationGate.HasCeremonyOnlyPending,
                "The skipped takeover must be recorded as a ceremony the host still owes.");
            Assert(!QuotaPresentationGate.TryTakeArmed(99, out _),
                "TryTakeArmed must give no takeover for a skipped quota.");
            Assert(QuotaPresentationGate.TryTakeCeremonyOnly(out int ceremonyQuota) && ceremonyQuota == 2,
                "TryTakeCeremonyOnly must yield the completed quota.");
            Assert(!QuotaPresentationGate.TryTakeCeremonyOnly(out _),
                "The owed ceremony must be yielded exactly once.");

            Assert(credits.Received.Count == 1 && credits.Received[0].ActionId == "q2:credits"
                   && credits.Received[0].Amount == 500d,
                "The credits milestone must still be offered when the takeover is off.");
            Assert(items.Received.Count == 2
                   && items.Received[0].ActionId == "q2:item:shovel" && items.Received[0].TargetId == "Shovel" && items.Received[0].Amount == 2d
                   && items.Received[1].ActionId == "q2:item:flashlight" && items.Received[1].TargetId == "Flashlight" && items.Received[1].Amount == 1d,
                "Each GrantItems entry must be offered as next_landing_item with its own action id, target and count.");
            Assert(upgrades.Received.Count == 2
                   && upgrades.Received[0].ActionId == "q2:upgrade:teleporter" && upgrades.Received[0].TargetId == "Teleporter" && upgrades.Received[0].Amount == 1d
                   && upgrades.Received[1].ActionId == "q2:upgrade:signal translator" && upgrades.Received[1].TargetId == "Signal Translator" && upgrades.Received[1].Amount == 1d,
                "Each GrantShipUpgrade entry must be offered as ship_upgrade, one level, with its own action id.");
            foreach (string id in new[] { "q2:credits", "q2:item:shovel", "q2:item:flashlight", "q2:upgrade:teleporter", "q2:upgrade:signal translator" })
                Assert(QuotaRewardLedger.IsPaid(ledger, id), $"The ledger must record {id} as paid.");

            // A later pass over the same quota pays nothing twice.
            QuotaRewardLedger.OfferMilestoneGrants(
                ledger, 2,
                new[] { new KeyValuePair<string, int>("Shovel", 2), new KeyValuePair<string, int>("Flashlight", 1) },
                new[] { "Teleporter", "Signal Translator" },
                out bool changed);
            Assert(!changed && items.Received.Count == 2 && upgrades.Received.Count == 2,
                "Re-offering paid milestone grants must neither change the ledger nor reach a provider.");

            Reset();
            QuotaPresentationGate.Reset();
            QuotaTakeoverHandoff.ResetForTests();
        }

        private static void RolloverWithTakeoverOnArmsTheTakeoverAndOwesNoCeremony()
        {
            Reset();
            QuotaPresentationGate.Reset();
            QuotaTakeoverHandoff.ResetForTests();

            Assert(QuotaPresentationGate.Arm(3, playTakeover: true, isHost: true) && QuotaTakeoverHandoff.QuotaJustCompleted,
                "A rollover with the takeover on must arm the handoff flag.");
            Assert(!QuotaPresentationGate.HasCeremonyOnlyPending && !QuotaPresentationGate.TryTakeCeremonyOnly(out _),
                "A rollover that plays its takeover owes no separate ceremony.");
            Assert(QuotaPresentationGate.TryTakeArmed(99, out int quota) && quota == 3,
                "The takeover must start for the quota it was armed for, not the fallback.");
            Assert(!QuotaTakeoverHandoff.QuotaJustCompleted && !QuotaPresentationGate.TryTakeArmed(99, out _),
                "The takeover flag must be consumed exactly once.");

            // A newer completion supersedes an older skipped one.
            QuotaPresentationGate.Arm(4, playTakeover: false, isHost: true);
            QuotaPresentationGate.Arm(5, playTakeover: true, isHost: true);
            Assert(!QuotaPresentationGate.HasCeremonyOnlyPending && QuotaTakeoverHandoff.QuotaJustCompleted,
                "A newer completion with the takeover on must replace the older owed ceremony.");

            QuotaPresentationGate.Reset();
            QuotaTakeoverHandoff.ResetForTests();
        }

        private static void ClientProvisionalArmClearsOnlyOnTheHostDecisionForThatQuota()
        {
            Reset();
            QuotaPresentationGate.Reset();
            QuotaTakeoverHandoff.ResetForTests();

            // The vanilla quota RPC reaches a client before the host's payload: armed provisionally.
            Assert(QuotaPresentationGate.Arm(3, playTakeover: true, isHost: false) && QuotaTakeoverHandoff.QuotaJustCompleted,
                "A client arms provisionally on the vanilla quota RPC.");
            Assert(!QuotaPresentationGate.OnPayloadDecision(4, false) && QuotaTakeoverHandoff.QuotaJustCompleted,
                "A payload for another quota must not clear this quota's provisional arm.");
            Assert(!QuotaPresentationGate.OnPayloadDecision(3, true) && QuotaTakeoverHandoff.QuotaJustCompleted,
                "A payload that says the host plays the takeover must keep the arm.");

            // The decision arrives the way a client reads it: through the v3 codec.
            var skipped = new QuotaTakeoverPayload(3, "d", "m", "h", 1, string.Empty, string.Empty, string.Empty, string.Empty, false, 0, string.Empty);
            Assert(QuotaTakeoverPayloadWire.TryDecode(QuotaTakeoverPayloadWire.Encode(in skipped), out QuotaTakeoverPayload decoded),
                "The skipped-takeover payload must decode.");
            Assert(QuotaPresentationGate.OnPayloadDecision(decoded.Quota, decoded.TakeoverEnabled),
                "The host's no-takeover decision for this quota must clear the provisional arm.");
            Assert(!QuotaTakeoverHandoff.QuotaJustCompleted && !QuotaPresentationGate.TryTakeArmed(0, out _),
                "No takeover may start on the client after the host skipped it.");
            Assert(!QuotaPresentationGate.HasCeremonyOnlyPending,
                "A client never owes the ceremony; the host runs it.");

            // A decision that arrives after the takeover was already consumed changes nothing.
            QuotaPresentationGate.Arm(4, playTakeover: true, isHost: false);
            Assert(QuotaPresentationGate.TryTakeArmed(0, out int quota) && quota == 4,
                "The client takeover starts for the quota it armed.");
            Assert(!QuotaPresentationGate.OnPayloadDecision(4, false),
                "A late skip decision must not report clearing a flag that was already consumed.");

            QuotaPresentationGate.Reset();
            QuotaTakeoverHandoff.ResetForTests();
        }

        // ================================================== #1741: pricing window
        private static void PricingWindowKeepsVanillaAndNeverGoesNegative()
        {
            Assert(QuotaPeriodState.PricingWindowDays(7, true, 3) == 7 && QuotaPeriodState.PricingWindowDays(7, false, 3) == 7,
                "A period with its own DeadlineDays prices over exactly those days.");
            Assert(QuotaPeriodState.PricingWindowDays(30, true, 3) == QuotaMilestoneGrantParser.MaxDeadlineDays,
                "A period window above 14 clamps to 14.");
            Assert(QuotaPeriodState.PricingWindowDays(0, true, 3) == 3,
                "A 0-day period on a profile with a window elsewhere prices over vanilla's 3 days.");
            Assert(QuotaPeriodState.PricingWindowDays(0, false, 3) == 0,
                "With no window configured anywhere, vanilla's rate is left untouched (0).");

            int vanilla = QuotaPeriodState.PricingWindowDays(0, true, 3);
            for (int d = 0; d <= 3; d++)
            {
                float expected = d == 0 ? 1f : 0.7f / 3 * (3 - d) + 0.3f;
                Assert(QuotaDeadlineMath.BuyingRate(vanilla, d) == expected,
                    $"With {vanilla} pricing days, {d} days left must equal vanilla's rate exactly.");
            }
            for (int d = 4; d <= 10; d++)
                Assert(QuotaDeadlineMath.BuyingRate(vanilla, d) == 0.3f,
                    $"A deadline longer than vanilla's ({d} days left) must floor at 0.3, never go negative.");

            QuotaPeriodState.Reset();
            Assert(QuotaPeriodState.ApplyHostDeadlineDays(7), "The first receipt must report a change.");
            Assert(!QuotaPeriodState.ApplyHostDeadlineDays(7), "The same value again must not report a change.");
            Assert(QuotaPeriodState.ApplyHostDeadlineDays(0) && QuotaPeriodState.HasHostDeadlineDays && QuotaPeriodState.HostDeadlineDays == 0,
                "A new value, 0 included, must report a change and be held.");
            Assert(!QuotaPeriodState.ApplyHostDeadlineDays(0), "0 again must not report a change.");
            QuotaPeriodState.Reset();
            Assert(QuotaPeriodState.ApplyHostDeadlineDays(0), "After Reset the next receipt is a first receipt again.");
            QuotaPeriodState.Reset();

            var original = new QuotaTakeoverPayload(
                6, "Quota met.", "media.mp4", "mhash", 9, "alarm.wav", "ahash", "a.mp3,b.ogg", "h1,h2", false, 0, "Night Shift");
            QuotaTakeoverPayload resent = original.WithNextDeadlineDays(7);
            Assert(resent.NextDeadlineDays == 7 && !resent.TakeoverEnabled
                   && SamePayload(original, resent.WithNextDeadlineDays(0)),
                "WithNextDeadlineDays must change only the days and keep TakeoverEnabled, the quota name and every other field.");
            Assert(QuotaTakeoverPayloadWire.TryDecode(QuotaTakeoverPayloadWire.Encode(in resent), out QuotaTakeoverPayload decoded)
                   && SamePayload(resent, decoded) && decoded.NextDeadlineDays == 7 && !decoded.TakeoverEnabled,
                "The re-sent payload must round-trip through the v3 wire.");
        }

        // ================================================== #1741 F4: deadline arithmetic
        private static void DeadlineMathMatchesTheContract()
        {
            const float totalTime = 1080f;
            Assert(QuotaDeadlineMath.DeadlineSeconds(totalTime, 0) == null,
                "0 days must leave the game's own deadline alone.");
            Assert(QuotaDeadlineMath.DeadlineSeconds(totalTime, -2) == null,
                "A negative window must not override the deadline.");
            Assert(QuotaDeadlineMath.DeadlineSeconds(totalTime, 3) == totalTime * 3
                   && QuotaDeadlineMath.DeadlineSeconds(totalTime, 7) == totalTime * 7,
                "A 3- or 7-day window must be totalTime * days.");
            Assert(QuotaDeadlineMath.DeadlineSeconds(totalTime, 99) == totalTime * QuotaMilestoneGrantParser.MaxDeadlineDays,
                "A window above 14 days must clamp to 14.");

            Assert(QuotaDeadlineMath.PeriodQuotaAfterRollover(0) == 1 && QuotaDeadlineMath.PeriodQuotaAfterRollover(2) == 3,
                "The rollover after N completions starts quota N + 1 (the quota-1 period for 0).");

            Assert(QuotaDeadlineMath.BuyingRate(7, 7) is float first && Math.Abs(first - 0.30f) < 1e-6f,
                "The first day of a 7-day window must price at 0.30.");
            Assert(QuotaDeadlineMath.BuyingRate(7, 0) == 1.00f,
                "Deadline day must price at 1.00.");
            for (int daysUntil = -1; daysUntil <= 14; daysUntil++)
                Assert(QuotaDeadlineMath.BuyingRate(0, daysUntil) == null,
                    $"A 0-day window must leave vanilla's rate alone (daysUntilDeadline {daysUntil}).");

            for (int days = 1; days <= 14; days++)
            {
                float previous = 0f;
                for (int daysUntil = 14; daysUntil >= 0; daysUntil--)
                {
                    float? rate = QuotaDeadlineMath.BuyingRate(days, daysUntil);
                    Assert(rate.HasValue && rate.Value >= 0.3f && rate.Value <= 1f,
                        $"BuyingRate({days},{daysUntil}) = {rate} must stay within [0.3, 1.0].");
                    if (!rate.HasValue)
                        continue;
                    Assert(rate.Value >= previous,
                        $"BuyingRate({days},{daysUntil}) = {rate} fell below the previous day's {previous}; the rate must not drop as the deadline nears.");
                    previous = rate.Value;
                }
            }
        }

        // ================================================== a rollover or pricing another mod changed
        private static void SkippedRolloverStartsNoDeadlinePeriod()
        {
            Assert(QuotaDeadlineMath.PeriodStartedByRollover(2, 2) == null,
                "A skipped rollover must not start a deadline period (count unchanged at 2).");
            Assert(QuotaDeadlineMath.PeriodStartedByRollover(0, 0) == null,
                "A skipped call at count 0 must not start a deadline period either.");
            Assert(QuotaDeadlineMath.PeriodStartedByRollover(3, 2) == null,
                "A count that went down is not a rollover.");
            Assert(QuotaDeadlineMath.PeriodStartedByRollover(2, 3) == 4,
                "A rollover from 2 to 3 completions starts quota 4.");
            Assert(QuotaDeadlineMath.PeriodStartedByRollover(2, 4) == 5,
                "A call that advanced the count by two starts the period after the new count (quota 5).");
        }

        private static void BuyingRateKeepsAnotherModsChange()
        {
            foreach ((int d, float expected) in new[] { (3, 0.3f), (2, 0.5333333f), (1, 0.7666667f), (0, 1f), (-1, 1.2333333f) })
            {
                float actual = QuotaDeadlineMath.VanillaBuyingRate(3, d);
                Assert(Math.Abs(actual - expected) < 1e-6f,
                    $"Vanilla's rate over 3 deadline days with {d} left must be {expected} (the game's value), got {actual}.");
            }
            Assert(Math.Abs(QuotaDeadlineMath.VanillaBuyingRate(3, 6) - -0.4f) < 1e-5f,
                "Vanilla's rate is unclamped: 3 deadline days with 6 left is -0.4.");

            // No other mod: the rate the original wrote is vanilla's, so ours replaces it exactly.
            foreach (int deadlineDays in new[] { 3, 7 })
            {
                for (int window = 1; window <= 14; window++)
                {
                    for (int d = -1; d <= 14; d++)
                    {
                        float rate = QuotaDeadlineMath.VanillaBuyingRate(deadlineDays, d);
                        int priced = 0;
                        bool wrote = QuotaDeadlineMath.TryPriceDay(true, window, deadlineDays, d, ref rate, ref priced);
                        Assert(wrote && rate == QuotaDeadlineMath.BuyingRate(window, d).Value && priced == window,
                            $"With no other mod, a {window}-day window with {d} of {deadlineDays} days left must price exactly BuyingRate.");
                    }
                }
            }

            // Another mod's postfix raised vanilla's rate by 0.2: the raise stays on top of ours, unclamped.
            float raised = QuotaDeadlineMath.VanillaBuyingRate(3, 6) + 0.2f;
            int raisedPriced = 0;
            Assert(QuotaDeadlineMath.TryPriceDay(true, 7, 3, 6, ref raised, ref raisedPriced)
                   && Math.Abs(raised - 0.6f) < 1e-5f && raisedPriced == 7,
                $"Another mod's buying-rate change (+0.2) must be added to ours: a 7-day window with 6 left gives 0.6, got {raised}.");
            float deadlineDay = 1f + 0.2f;
            Assert(QuotaDeadlineMath.TryPriceDay(true, 7, 3, 0, ref deadlineDay, ref raisedPriced)
                   && Math.Abs(deadlineDay - 1.2f) < 1e-5f,
                $"Another mod's raise on deadline day must stand unclamped at 1.2, got {deadlineDay}.");

            // A difference below the tolerance is float noise, not a change.
            float ours = QuotaDeadlineMath.BuyingRate(7, 2).Value;
            float noise = QuotaDeadlineMath.VanillaBuyingRate(3, 2) + 0.00005f;
            int tolerancePriced = 0;
            Assert(QuotaDeadlineMath.TryPriceDay(true, 7, 3, 2, ref noise, ref tolerancePriced) && noise == ours,
                "A change of 0.00005 is below the tolerance and must give exactly our rate.");
            float small = QuotaDeadlineMath.VanillaBuyingRate(3, 2) + 0.001f;
            Assert(QuotaDeadlineMath.TryPriceDay(true, 7, 3, 2, ref small, ref tolerancePriced)
                   && Math.Abs(small - (ours + 0.001f)) < 1e-6f,
                $"A change of 0.001 is above the tolerance and must be kept, got {small}.");

            // A 0 window writes nothing: vanilla's rate and every other mod's change stand.
            float stands = 0.77f;
            int zeroPriced = 7;
            Assert(!QuotaDeadlineMath.TryPriceDay(true, 0, 3, 2, ref stands, ref zeroPriced)
                   && stands == 0.77f && zeroPriced == 0,
                "A 0 window must write no rate, keep the rate another mod left and record vanilla's pricing (0).");
        }

        private static void SkippedPricingWritesNothing()
        {
            float rate = 0.55f;
            int priced = 7;
            bool wrote = QuotaDeadlineMath.TryPriceDay(false, 7, 3, 2, ref rate, ref priced);
            Assert(!wrote && rate == 0.55f && priced == 7,
                "A skipped SetBuyingRateForDay must write no rate and keep the priced window.");
        }

        // ================================================== #1741 F5: forced route
        private static void ForcedRouteLockThroughTheFinaleFacade()
        {
            Reset();
            var route = new TakeoverRouteLock();
            Assert(ModuleCapabilityRegistry.Register(ModuleCapabilities.FinaleRoutePolicy, route),
                "The route lock must register as the finale route policy.");

            Assert(FinaleRoutes.IsAvailable && !FinaleRoutes.IsFinaleActive
                   && !FinaleRoutes.TryGetForcedRoute(out int idleIndex, out _) && idleIndex == -1,
                "An inactive lock must force nothing.");
            Assert(FinaleRoutes.IsRouteVisibleInCatalogue(3, null) && !FinaleRoutes.ShouldBlockRouteAttempt(3)
                   && FinaleRoutes.GetRouteDenialText(3).Length == 0,
                "An inactive lock must hide and block nothing.");

            var levels = new List<(int, string)> { (0, "0 Experimentation"), (3, "5 Embrion"), (8, "8 Titan") };
            foreach (string configured in new[] { "titan", "8-Titan", "8 Titan", " TITAN " })
            {
                Assert(TakeoverRouteLock.TryResolve(configured, levels, out int levelId, out string planet)
                       && levelId == 8 && planet == "8 Titan",
                    $"'{configured}' must resolve to the 8 Titan level.");
            }
            Assert(!TakeoverRouteLock.TryResolve("Atlantis", levels, out int unknownId, out string unknownName)
                   && unknownId == -1 && unknownName.Length == 0,
                "An unknown moon name must not resolve.");

            Assert(route.Activate(8, "8 Titan"), "Activating the lock must report a state change.");
            Assert(FinaleRoutes.IsFinaleActive, "An active lock must report the finale-route policy active.");
            Assert(FinaleRoutes.TryGetForcedRoute(out int forced, out string constellation)
                   && forced == 8 && constellation == "ASSIGNED ROUTE",
                "The forced route must be the locked level under the ASSIGNED ROUTE constellation.");
            Assert(!FinaleRoutes.IsRouteVisibleInCatalogue(3, null) && FinaleRoutes.IsRouteVisibleInCatalogue(8, null),
                "Only the locked route may stay in the catalogue.");
            Assert(FinaleRoutes.ShouldBlockRouteAttempt(3) && !FinaleRoutes.ShouldBlockRouteAttempt(8),
                "Every other route must be blocked and the locked one allowed.");
            AssertEqual(
                "COMPANY ORDERS: ROUTE LOCKED TO TITAN. LAND THERE ONCE TO UNLOCK OTHER ROUTES.",
                FinaleRoutes.GetRouteDenialText(3));
            Assert(!FinaleRoutes.IsHiddenMoonName("5 Embrion") && !FinaleRoutes.IsHiddenConstellationName("Experimentation"),
                "The lock hides routes by id only, never by name.");

            Assert(!route.OnLanded(3) && route.IsActive && FinaleRoutes.ShouldBlockRouteAttempt(3),
                "Landing on another moon must keep the lock.");
            Assert(route.OnLanded(8) && !route.IsActive && !FinaleRoutes.IsFinaleActive
                   && !FinaleRoutes.ShouldBlockRouteAttempt(3) && FinaleRoutes.IsRouteVisibleInCatalogue(3, null),
                "Landing on the locked moon must clear the lock and free every route.");

            Reset();
        }

        private static void QuotaPeriodStateWireCarriesDaysAndRoute()
        {
            var host = new TakeoverRouteLock();
            host.Activate(8, "8 Titan");
            var snapshot = new QuotaPeriodStateSnapshot(7, host.IsActive, host.LevelId, host.PlanetName);
            byte[] blob = QuotaPeriodStateWire.Encode(in snapshot);

            Assert(QuotaPeriodStateWire.TryDecode(blob, out QuotaPeriodStateSnapshot got)
                   && got.DeadlineDays == 7 && got.RouteActive && got.RouteLevelId == 8 && got.RoutePlanetName == "8 Titan",
                "The period-state wire must round-trip the deadline days and the forced route.");

            // What a client does with it: mirror the host's route lock and deadline window.
            var client = new TakeoverRouteLock();
            client.Apply(got.RouteActive, got.RouteLevelId, got.RoutePlanetName);
            QuotaPeriodState.Reset();
            QuotaPeriodState.ApplyHostDeadlineDays(got.DeadlineDays);
            Assert(client.IsActive && client.LevelId == 8 && client.ShouldBlockRouteAttempt(3) && !client.ShouldBlockRouteAttempt(8),
                "A client applying the snapshot must enforce the host's lock.");
            Assert(QuotaPeriodState.HasHostDeadlineDays && QuotaPeriodState.HostDeadlineDays == 7,
                "A client applying the snapshot must hold the host's deadline window, not its own config.");
            QuotaPeriodState.Reset();
            Assert(!QuotaPeriodState.HasHostDeadlineDays && QuotaPeriodState.HostDeadlineDays == 0,
                "Resetting the period state must forget the host's window.");

            var released = new QuotaPeriodStateSnapshot(0, false, -1, string.Empty);
            Assert(QuotaPeriodStateWire.TryDecode(QuotaPeriodStateWire.Encode(in released), out QuotaPeriodStateSnapshot idle)
                   && idle.DeadlineDays == 0 && !idle.RouteActive && idle.RouteLevelId == -1,
                "A released lock with a vanilla deadline must round-trip as such.");

            for (int length = 0; length < blob.Length; length++)
                Assert(!QuotaPeriodStateWire.TryDecode(blob.Take(length).ToArray(), out _),
                    $"A period-state blob truncated to {length} of {blob.Length} bytes must be rejected.");
        }

        // ================================================== #1741 F6: grants
        private static void MilestoneGrantParserAcceptsAndRejectsEntries()
        {
            var warnings = new List<string>();
            IReadOnlyList<QuotaItemGrant> items = QuotaMilestoneGrantParser.ParseItems("Shovel|2;Flashlight", warnings.Add);
            Assert(items.Count == 2 && items[0].Name == "Shovel" && items[0].Count == 2
                   && items[1].Name == "Flashlight" && items[1].Count == 1 && warnings.Count == 0,
                "'Shovel|2;Flashlight' must parse as (Shovel,2),(Flashlight,1) with no warning.");

            foreach (string bad in new[] { "Shovel|abc", "Shovel|0", "Shovel|21", "Shovel|-1", "Shovel|1|2", "|3", "A:B|1" })
            {
                warnings.Clear();
                Assert(QuotaMilestoneGrantParser.ParseItems(bad, warnings.Add).Count == 0 && warnings.Count == 1,
                    $"The bad GrantItems entry '{bad}' must be skipped with exactly one warning.");
            }

            warnings.Clear();
            items = QuotaMilestoneGrantParser.ParseItems("Shovel|1;Boots|20;Mixed|abc;Zero|0;Big|21;Last", warnings.Add);
            Assert(items.Count == 3 && items[0].Name == "Shovel" && items[1].Name == "Boots" && items[1].Count == 20
                   && items[2].Name == "Last" && warnings.Count == 3,
                "The count bounds are 1 and 20 inclusive; each bad entry warns once and never drops a good sibling.");

            warnings.Clear();
            items = QuotaMilestoneGrantParser.ParseItems("Shovel|2;shovel|3", warnings.Add);
            Assert(items.Count == 1 && items[0].Name == "Shovel" && items[0].Count == 2 && warnings.Count == 1,
                "A case-insensitive duplicate item must keep the first entry and warn once.");

            warnings.Clear();
            IReadOnlyList<string> upgrades = QuotaMilestoneGrantParser.ParseUpgrades(
                "Teleporter;teleporter;Signal Translator;Bad:Name", warnings.Add);
            Assert(upgrades.Count == 2 && upgrades[0] == "Teleporter" && upgrades[1] == "Signal Translator" && warnings.Count == 2,
                "Upgrades must de-duplicate case-insensitively and skip a name containing ':', one warning each.");

            Assert(QuotaMilestoneGrantParser.ClampDeadlineDays(-3) == 0 && QuotaMilestoneGrantParser.ClampDeadlineDays(7) == 7
                   && QuotaMilestoneGrantParser.ClampDeadlineDays(15) == 14,
                "Deadline days clamp to 0-14.");
        }

        private static void NextLandingItemProviderWaitsForALandedShip()
        {
            Reset();
            var warnings = new List<string>();
            bool isHost = true;
            bool landed = false;
            int generation = 1;
            int spawnCalls = 0;
            string spawnedItem = null;
            int spawnedCount = 0;
            var provider = new NextLandingItemRewardProvider(
                () => isHost,
                () => landed,
                name => string.Equals(name, "Shovel", StringComparison.OrdinalIgnoreCase),
                (string name, int count, out string reason) =>
                {
                    spawnCalls++;
                    spawnedItem = name;
                    spawnedCount = count;
                    reason = null;
                    return true;
                },
                () => generation,
                warnings.Add);

            var unknown = new QuotaRewardGrant(QuotaRewardKinds.NextLandingItem, "q2:item:banana", 2, 1d, false, "Banana");
            landed = true;
            Assert(provider.TryGrant(unknown) == QuotaRewardResult.Deferred && provider.TryGrant(unknown) == QuotaRewardResult.Deferred,
                "An item the game does not have must stay owed.");
            Assert(warnings.Count == 1 && spawnCalls == 0,
                "An unknown item must warn exactly once over repeated offers and never spawn.");
            landed = false;

            var shovel = new QuotaRewardGrant(QuotaRewardKinds.NextLandingItem, "q2:item:shovel", 2, 2d, false, "Shovel");
            Assert(provider.TryGrant(shovel) == QuotaRewardResult.Deferred && spawnCalls == 0,
                "A known item must wait while the ship is in orbit.");

            landed = true;
            Assert(provider.TryGrant(shovel) == QuotaRewardResult.Granted && spawnCalls == 1
                   && spawnedItem == "Shovel" && spawnedCount == 2,
                "On a landed ship the item must spawn once with the granted count.");
            Assert(provider.TryGrant(shovel.AsReplay()) == QuotaRewardResult.Granted && spawnCalls == 1,
                "A replay of an already-paid action must report Granted without spawning again.");

            generation = 2;
            Assert(provider.TryGrant(shovel.AsReplay()) == QuotaRewardResult.Granted && spawnCalls == 2,
                "A new session generation forgets the paid actions, so the item spawns again.");

            isHost = false;
            var other = new QuotaRewardGrant(QuotaRewardKinds.NextLandingItem, "q3:item:shovel", 3, 1d, false, "Shovel");
            Assert(provider.TryGrant(other) == QuotaRewardResult.Deferred && spawnCalls == 2,
                "Only the host may place the item in the ship.");
            isHost = true;

            // Through the ledger: owed while in orbit, paid (and the marker removed) once landed.
            QuotaRewardBroker.RegisterProvider(provider);
            var ledger = new HashSet<string>(StringComparer.Ordinal);
            landed = false;
            generation = 3;
            LedgerOutcome orbit = QuotaRewardLedger.ApplyBrokered(
                ledger, 2, "item", QuotaRewardKinds.NextLandingItem, 2f, "Shovel", out _, out _, out _);
            Assert(orbit == LedgerOutcome.Deferred && QuotaRewardLedger.IsDeferred(ledger, "q2:item:shovel"),
                "An item reward earned in orbit must be recorded as owed.");
            landed = true;
            LedgerOutcome landing = QuotaRewardLedger.ApplyBrokered(
                ledger, 2, "item", QuotaRewardKinds.NextLandingItem, 2f, "Shovel",
                out bool wasDeferred, out QuotaRewardResult observed, out bool changed);
            Assert(landing == LedgerOutcome.Granted && wasDeferred && observed == QuotaRewardResult.Granted && changed
                   && QuotaRewardLedger.IsPaid(ledger, "q2:item:shovel") && !QuotaRewardLedger.IsDeferred(ledger, "q2:item:shovel"),
                "The next landing must pay the owed item and settle the ledger.");

            Reset();
        }

        // ================================================== #1741: client waits for the host's decision
        // Models Patches.OnClientTakeoverDecision / TryStartPendingTakeover over the real gate: the
        // client starts only on a decision for its completion received after it armed.
        private static bool ClientDecisionStarts(int quota, bool enabled)
        {
            QuotaPresentationGate.OnPayloadDecision(quota, enabled);
            return QuotaPresentationGate.TryTakeAwaiting(quota, out _) && enabled;
        }

        private static void ClientStartsOnlyOnAHostDecisionReceivedAfterItsArm()
        {
            Reset();
            QuotaPresentationGate.Reset();
            QuotaTakeoverHandoff.ResetForTests();

            // A confirmed arm starts at orbit.
            QuotaPresentationGate.Arm(3, playTakeover: true, isHost: false);
            QuotaPresentationGate.OnPayloadDecision(3, true);
            Assert(QuotaPresentationGate.TryTakeArmed(0, out int quota, out bool confirmed) && quota == 3 && confirmed,
                "A client arm confirmed by the host's true decision must start.");

            // A decision received BEFORE the arm is ignored: the arm is unconfirmed.
            QuotaPresentationGate.OnPayloadDecision(4, true);
            QuotaPresentationGate.Arm(4, playTakeover: true, isHost: false);
            Assert(QuotaPresentationGate.TryTakeArmed(0, out quota, out confirmed) && quota == 4 && !confirmed,
                "A decision that arrived before the client armed must not confirm the arm.");

            // Unconfirmed: wait at orbit, then a later true starts exactly once.
            QuotaPresentationGate.Arm(5, playTakeover: true, isHost: false);
            QuotaPresentationGate.TryTakeArmed(0, out _, out confirmed);
            Assert(!confirmed, "Precondition: the client arm is unconfirmed.");
            QuotaPresentationGate.AwaitDecision(5, skipOrbitDelay: true);
            Assert(!QuotaPresentationGate.TryTakeAwaiting(6, out _),
                "A decision for another quota must not release the wait.");
            Assert(QuotaPresentationGate.TryTakeAwaiting(5, out bool skip) && skip,
                "The wait must be released for its quota and remember the orbit-delay choice.");
            Assert(!QuotaPresentationGate.TryTakeAwaiting(5, out _),
                "The wait is released exactly once, so the takeover starts once.");

            QuotaPresentationGate.AwaitDecision(5, false);
            Assert(!ClientDecisionStarts(5, false) && !QuotaPresentationGate.TryTakeAwaiting(5, out _),
                "A later false decision must consume the wait without starting a takeover.");
            QuotaPresentationGate.AwaitDecision(5, false);
            Assert(ClientDecisionStarts(5, true) && !ClientDecisionStarts(5, true),
                "A later true decision must start the waiting takeover once.");

            // The host's ceremony announcement ends this quota's presentation.
            QuotaPresentationGate.AwaitDecision(6, false);
            Assert(QuotaPresentationGate.OnHostCeremonyAnnounced(6) && !QuotaPresentationGate.TryTakeAwaiting(6, out _),
                "The host's ceremony announcement must drop the wait for that quota.");
            QuotaPresentationGate.AwaitDecision(6, false);
            Assert(!QuotaPresentationGate.OnHostCeremonyAnnounced(7) && QuotaPresentationGate.TryTakeAwaiting(6, out _),
                "A ceremony announcement for another quota must leave the wait alone.");

            QuotaPresentationGate.AwaitDecision(6, false);
            QuotaPresentationGate.DropAwaiting();
            Assert(!QuotaPresentationGate.TryTakeAwaiting(6, out _), "DropAwaiting must clear the wait.");

            // A newer completion supersedes the wait; Reset clears it too.
            QuotaPresentationGate.AwaitDecision(6, false);
            QuotaPresentationGate.Arm(7, playTakeover: true, isHost: false);
            Assert(!QuotaPresentationGate.TryTakeAwaiting(6, out _),
                "A newer completion must supersede the older quota's wait.");
            QuotaPresentationGate.TryTakeArmed(0, out _);
            QuotaPresentationGate.AwaitDecision(7, false);
            QuotaPresentationGate.Reset();
            Assert(!QuotaPresentationGate.TryTakeAwaiting(7, out _), "Reset must clear the wait.");

            // The host: its decision confirms the arm it moves.
            QuotaPresentationGate.Arm(8, playTakeover: false, isHost: true);
            Assert(QuotaPresentationGate.OnHostDecision(8, true), "The host's true decision must arm an owed ceremony.");
            Assert(QuotaPresentationGate.TryTakeArmed(0, out quota, out confirmed) && quota == 8 && confirmed,
                "A host arm moved by its own decision must be confirmed.");

            QuotaPresentationGate.Reset();
            QuotaTakeoverHandoff.ResetForTests();
        }

        // ================================================== #1741: a fired crew restarts at quota 1
        // The publisher refuses a completed-quota count at or below the last one it published; a
        // fired crew keeps the save but restarts at quota 1, so the ResetShip hook must clear the
        // latch (QuotaRolloverNotifications.ResetRunState) or quotas 1..N of the new run never
        // publish. The hook itself is Unity-bound; this row executes what it calls. The publisher
        // has no dedup of its own off-engine: only the latch.
        private static void FiredCrewRepublishesQuotaOneAfterTheRunReset()
        {
            Reset();
            var seen = new List<int>();
            QuotaRolloverNotifications.QuotaRolloverFinalized += payload => seen.Add(payload.CompletedQuotaCount);

            void Complete(int count)
            {
                var time = new TimeOfDay { profitQuota = 500, quotaFulfilled = 525, timesFulfilledQuota = count - 1, daysUntilDeadline = 0 };
                object before = InvokePublisherPrefix(time);
                time.timesFulfilledQuota = count;
                time.profitQuota = 800;
                time.daysUntilDeadline = 3;
                InvokePublisherPostfix(time, before);
            }

            Complete(1);
            Complete(2);
            Assert(seen.Count == 2 && seen[0] == 1 && seen[1] == 2, "Completions 1 and 2 must each publish once.");

            seen.Clear();
            Complete(1);
            Assert(seen.Count == 0, "Without a run reset, a restarted quota 1 is refused as a stale hook.");

            QuotaRolloverNotifications.ResetRunState();
            Complete(1);
            Assert(seen.Count == 1 && seen[0] == 1, "After the run reset, the new run's quota 1 must publish again.");
            Complete(1);
            Assert(seen.Count == 1, "A duplicate of the new run's quota 1 must be refused again.");
            Complete(2);
            Assert(seen.Count == 2 && seen[1] == 2, "The new run's quota 2 must publish after its quota 1.");

            Reset();
        }

        // ================================================== #1741: deadline window record
        private static void DeadlineWindowRecordFollowsTheAppliedPeriod()
        {
            var record = new QuotaDeadlineWindowRecord(4, 7);
            AssertEqual("4:7", record.Encode());
            Assert(QuotaDeadlineWindowRecord.TryDecode("4:7", out QuotaDeadlineWindowRecord decoded)
                   && decoded.Period == 4 && decoded.Days == 7,
                "The record must round-trip through its saved form.");

            foreach (string bad in new[] { "", "x", "0:7", "4:15", "4:-1", "4:7:1", " 4:7", "4:", ":7", "4:7 ", "-4:7", null })
            {
                Assert(!QuotaDeadlineWindowRecord.TryDecode(bad, out QuotaDeadlineWindowRecord none)
                       && none.Period == 0 && none.Days == 0,
                    $"The malformed record '{bad}' must be rejected with no window.");
            }

            Assert(record.DaysFor(4) == 7 && record.DaysFor(3) == 0 && record.DaysFor(5) == 0 && record.DaysFor(0) == 0,
                "A record gives its days only for the period it was written for.");
            Assert(record.For(4).Days == 7 && record.For(4).Period == 4
                   && record.For(5).Days == 0 && record.For(5).Period == 0,
                "For(period) must keep the record for its own period and drop it for any other.");
            Assert(default(QuotaDeadlineWindowRecord).DaysFor(1) == 0 && default(QuotaDeadlineWindowRecord).Encode() == "0:0",
                "The default record is no window.");
            Assert(new QuotaDeadlineWindowRecord(4, 30).Days == 14 && new QuotaDeadlineWindowRecord(0, 7).Days == 0,
                "A record clamps its days and a period below 1 holds no window.");

            // The window the period started with prices it even after the config lost the window.
            int days = QuotaPeriodState.PricingWindowDays(record.DaysFor(4), anyWindowConfigured: false, vanillaDeadlineDays: 3);
            Assert(days == 7, "The applied window must price its own period even with no window configured now.");
            float? rate = QuotaDeadlineMath.BuyingRate(days, 6);
            Assert(rate.HasValue && Math.Abs(rate.Value - 0.4f) < 1e-6f,
                "One day into a 7-day window the rate is 0.4.");
            for (int left = 0; left <= 14; left++)
                Assert(QuotaDeadlineMath.BuyingRate(days, left) >= 0.3f,
                    $"The rate must never go below 0.3 ({left} days left).");

            // Another period's record gives vanilla's pricing (no window anywhere) or vanilla's 3 days.
            Assert(QuotaPeriodState.PricingWindowDays(record.DaysFor(5), false, 3) == 0
                   && QuotaPeriodState.PricingWindowDays(record.DaysFor(5), true, 3) == 3,
                "A period the record was not written for prices as vanilla.");
        }

        // ================================================== #1741: host decision moves the gate
        private static void HostDecisionMovesTheGateOnlyForItsQuota()
        {
            Reset();
            QuotaPresentationGate.Reset();
            QuotaTakeoverHandoff.ResetForTests();

            // The host's loopback leg armed from the previous payload; the host's decision for the
            // quota says no takeover: the arm becomes the owed ceremony.
            QuotaPresentationGate.Arm(3, playTakeover: true, isHost: true);
            Assert(QuotaPresentationGate.OnHostDecision(3, false),
                "A decision of false for the armed quota must move the gate.");
            Assert(!QuotaTakeoverHandoff.QuotaJustCompleted && !QuotaPresentationGate.TryTakeArmed(99, out _),
                "After the decision the takeover must not start.");
            Assert(QuotaPresentationGate.TryTakeCeremonyOnly(out int owed) && owed == 3
                   && !QuotaPresentationGate.TryTakeCeremonyOnly(out _),
                "The ceremony must be owed for that quota, exactly once.");

            // Armed, decision true: nothing to move.
            QuotaPresentationGate.Arm(3, playTakeover: true, isHost: true);
            Assert(!QuotaPresentationGate.OnHostDecision(3, true) && QuotaTakeoverHandoff.QuotaJustCompleted
                   && !QuotaPresentationGate.HasCeremonyOnlyPending,
                "A decision of true for an armed quota must leave it armed.");
            QuotaPresentationGate.TryTakeArmed(0, out _);

            // Ceremony-only, decision true: becomes armed, no longer owed.
            QuotaPresentationGate.Arm(4, playTakeover: false, isHost: true);
            Assert(QuotaPresentationGate.OnHostDecision(4, true),
                "A decision of true for an owed ceremony must move the gate.");
            Assert(QuotaTakeoverHandoff.QuotaJustCompleted && !QuotaPresentationGate.HasCeremonyOnlyPending,
                "The owed ceremony must become an armed takeover.");
            Assert(QuotaPresentationGate.TryTakeArmed(0, out int armedQuota) && armedQuota == 4,
                "The armed takeover must be for the decided quota.");

            // A decision for another quota moves nothing, in either direction.
            QuotaPresentationGate.Arm(5, playTakeover: true, isHost: true);
            Assert(!QuotaPresentationGate.OnHostDecision(6, false) && QuotaTakeoverHandoff.QuotaJustCompleted
                   && !QuotaPresentationGate.HasCeremonyOnlyPending,
                "A false decision for another quota must not disarm this one.");
            QuotaPresentationGate.TryTakeArmed(0, out _);
            QuotaPresentationGate.Arm(5, playTakeover: false, isHost: true);
            Assert(!QuotaPresentationGate.OnHostDecision(6, true) && !QuotaTakeoverHandoff.QuotaJustCompleted
                   && QuotaPresentationGate.HasCeremonyOnlyPending,
                "A true decision for another quota must not arm this one's skipped takeover.");
            QuotaPresentationGate.TryTakeCeremonyOnly(out _);

            // The takeover was already consumed: a late false decision owes nothing.
            QuotaPresentationGate.Arm(7, playTakeover: true, isHost: true);
            QuotaPresentationGate.TryTakeArmed(0, out _);
            Assert(!QuotaPresentationGate.OnHostDecision(7, false) && !QuotaPresentationGate.HasCeremonyOnlyPending
                   && !QuotaPresentationGate.TryTakeCeremonyOnly(out _),
                "A decision after the takeover was consumed must not owe a ceremony.");

            QuotaPresentationGate.Reset();
            QuotaTakeoverHandoff.ResetForTests();
        }
    }
}
