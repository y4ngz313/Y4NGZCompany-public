// The [Quota N] AlarmFile, VoiceFiles and Soundtrack keys over the [Audio] ones: which value a
// completed quota uses, when the Mode lets a quota's own value count, and how the three keys bind
// beside an existing [Quota N] section in a real BepInEx ConfigFile. The rows run the shipped
// QuotaAudioKeys with a fake host check, so "usable" is whatever the row says it is.

using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using Y4NGZCompany.Core;
using static TestRun;

namespace ModuleDecouplingRegression
{
    internal static partial class Program
    {
        private static readonly string[] QuotaAudioKeyNames =
        {
            QuotaAudioKeys.AlarmKey, QuotaAudioKeys.VoicesKey, QuotaAudioKeys.SoundtrackKey,
        };

        private static void QuotaAudioKeysRows()
        {
            QuotaAudioPickUsesTheQuotaValueOnlyWhenTheHostCanUseIt();
            QuotaSoundtrackFollowsSoundtrackMode();
            QuotaAudioOwnValueCountsOnlyWhereTheModeUsesQuotaMedia();
            QuotaAudioKeysBindBesideAnOldSectionThroughTheRealConfig();
        }

        // The fake host check echoes the label and value it was given; a value is usable when it
        // starts with "ok".
        private static (string Setting, string Value) FakeAudioCheck(string setting, string value) => (setting, value);

        private static bool FakeAudioUsable((string Setting, string Value) check) =>
            check.Value != null && check.Value.StartsWith("ok", StringComparison.Ordinal);

        private static void QuotaAudioPickUsesTheQuotaValueOnlyWhenTheHostCanUseIt()
        {
            foreach (string key in QuotaAudioKeyNames)
            {
                string own = "[Quota 3] " + key;
                var checkedValues = new List<string>();
                Func<string, string, (string Setting, string Value)> check = (setting, value) =>
                {
                    checkedValues.Add(value);
                    return FakeAudioCheck(setting, value);
                };

                QuotaAudioChoice<(string Setting, string Value)> choice =
                    QuotaAudioKeys.Pick(key, 3, "ok-own", "ok-global", check, FakeAudioUsable);
                Assert(choice.Setting == own && choice.Check.Setting == own && choice.Check.Value == "ok-own"
                       && !choice.OwnRejected && checkedValues.Count == 1,
                    $"A usable {own} must be used, labelled '{own}', without checking the global {key}.");

                foreach (string blank in new[] { null, string.Empty, "   " })
                {
                    checkedValues.Clear();
                    choice = QuotaAudioKeys.Pick(key, 3, blank, "ok-global", check, FakeAudioUsable);
                    Assert(choice.Setting == key && choice.Check.Setting == key && choice.Check.Value == "ok-global"
                           && !choice.OwnRejected && checkedValues.Count == 1,
                        $"A {(blank == null ? "missing" : "blank")} {own} must use the global {key}, labelled '{key}', and check nothing else.");
                }

                choice = QuotaAudioKeys.Pick(key, 3, "bad-own", "ok-global", check, FakeAudioUsable);
                Assert(choice.Setting == key && choice.Check.Setting == key && choice.Check.Value == "ok-global"
                       && choice.OwnRejected && choice.OwnCheck.Setting == own && choice.OwnCheck.Value == "bad-own",
                    $"An unusable {own} must use the global {key} and keep its own rejected check, labelled '{own}', for its warning.");

                foreach (string blankGlobal in new[] { null, string.Empty })
                {
                    choice = QuotaAudioKeys.Pick(key, 3, "bad-own", blankGlobal, check, FakeAudioUsable);
                    Assert(choice.Setting == key && choice.Check.Setting == key && choice.Check.Value == string.Empty
                           && !FakeAudioUsable(choice.Check) && choice.OwnRejected && choice.OwnCheck.Setting == own,
                        $"An unusable {own} over a blank global {key} must return the global's unusable check, never the quota's.");
                }
            }
        }

        private static void QuotaSoundtrackFollowsSoundtrackMode()
        {
            int calls = 0;
            Func<string, string, (string Setting, string Value)> check = (setting, value) =>
            {
                calls++;
                return FakeAudioCheck(setting, value);
            };

            bool picked = QuotaAudioKeys.PickSoundtrack(TakeoverSoundtrackMode.Off, 2, "ok-q2", "ok-global",
                check, FakeAudioUsable, out _);
            Assert(!picked && calls == 0, "SoundtrackMode Off must pick no soundtrack and run no host check.");

            foreach (TakeoverSoundtrackMode mode in new[] { TakeoverSoundtrackMode.Mix, TakeoverSoundtrackMode.Replace })
            {
                picked = QuotaAudioKeys.PickSoundtrack(mode, 2, "ok-q2", "ok-global", check, FakeAudioUsable,
                    out QuotaAudioChoice<(string Setting, string Value)> quota2);
                Assert(picked && quota2.Setting == "[Quota 2] Soundtrack" && quota2.Check.Value == "ok-q2",
                    $"Under {mode} quota 2 must play its own Soundtrack.");

                string quota3Own = QuotaAudioKeys.OwnValue(true, QuotaMode.TakeoverAndRewards, string.Empty);
                picked = QuotaAudioKeys.PickSoundtrack(mode, 3, quota3Own, "ok-global", check, FakeAudioUsable,
                    out QuotaAudioChoice<(string Setting, string Value)> quota3);
                Assert(picked && quota3.Setting == "Soundtrack" && quota3.Check.Value == "ok-global",
                    $"Under {mode} a quota without its own Soundtrack must play the global one.");
            }
        }

        private static void QuotaAudioOwnValueCountsOnlyWhereTheModeUsesQuotaMedia()
        {
            Assert(QuotaAudioKeys.OwnValue(true, QuotaMode.Nothing, "q.ogg") == null,
                "A quota whose Mode is Nothing must use the global audio keys, not its own.");
            foreach (QuotaMode mode in new[] { QuotaMode.TakeoverAndRewards, QuotaMode.RewardsOnly, QuotaMode.TakeoverOnly })
            {
                AssertEqual("q.ogg", QuotaAudioKeys.OwnValue(true, mode, "q.ogg"));
            }
            Assert(QuotaAudioKeys.OwnValue(false, QuotaMode.TakeoverAndRewards, "q.ogg") == null,
                "A quota without a [Quota N] section must use the global audio keys.");
        }

        private static void QuotaAudioKeysBindBesideAnOldSectionThroughTheRealConfig()
        {
            string oldPath = Path.Combine(Path.GetTempPath(), "y4ngz-quota-audio-old-" + Guid.NewGuid().ToString("N") + ".cfg");
            string newPath = Path.Combine(Path.GetTempPath(), "y4ngz-quota-audio-new-" + Guid.NewGuid().ToString("N") + ".cfg");
            try
            {
                File.WriteAllText(oldPath, string.Join("\n", new[]
                {
                    "[Quota 2]",
                    "DeadlineDays = 7",
                    "ForceRoute = Titan",
                    "GrantItems = Shovel|2",
                    "GrantShipUpgrade = Teleporter",
                    "",
                }));
                var oldConfig = new ConfigFile(oldPath, false) { SaveOnConfigSet = false };
                var warnings = new List<string>();
                QuotaMilestoneOptions old = QuotaMilestoneOptions.Bind(oldConfig, "Quota 2", warnings.Add);
                Assert(old.DeadlineDays.Value == 7 && old.ForceRoute.Value == "Titan"
                       && old.Grants.GrantItems.Value == "Shovel|2" && old.Grants.GrantShipUpgrade.Value == "Teleporter"
                       && warnings.Count == 0,
                    "An old [Quota 2] section must keep its four values when the audio keys bind beside them.");
                Assert(old.AlarmFile.Value.Length == 0 && old.VoiceFiles.Value.Length == 0 && old.Soundtrack.Value.Length == 0,
                    "An old [Quota 2] section must bind AlarmFile, VoiceFiles and Soundtrack blank.");

                File.WriteAllText(newPath, string.Join("\n", new[]
                {
                    "[Quota 2]",
                    "AlarmFile = q2.ogg",
                    "",
                }));
                var newConfig = new ConfigFile(newPath, false) { SaveOnConfigSet = false };
                QuotaMilestoneOptions withAlarm = QuotaMilestoneOptions.Bind(newConfig, "Quota 2", warnings.Add);
                AssertEqual("q2.ogg", withAlarm.AlarmFile.Value);
                Assert(withAlarm.VoiceFiles.Value.Length == 0 && withAlarm.Soundtrack.Value.Length == 0,
                    "[Quota 2] AlarmFile = q2.ogg must leave its VoiceFiles and Soundtrack blank.");
            }
            finally
            {
                if (File.Exists(oldPath))
                    File.Delete(oldPath);
                if (File.Exists(newPath))
                    File.Delete(newPath);
            }
        }
    }
}
