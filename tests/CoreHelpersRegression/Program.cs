using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

using BepInEx.Logging;
using GameNetcodeStuff;
using Y4NGZCore.Diagnostics;
using Y4NGZCore.Interop;
using Y4NGZCore.Lifecycle;
using Y4NGZCore.Players;
using Y4NGZCore.Saves;
using static TestRun;

namespace CoreHelpersRegression
{
    /// <summary>
    /// The shared Core helpers as shipped, against plain stubs of the game types: the save name and
    /// guarded ES3 calls (<see cref="SaveFiles"/>), the optional-plugin answers and the bridge Warning
    /// (<see cref="PluginPresence"/>), the two player lookups (<see cref="PlayerLookup"/>), the load
    /// receipt line (<see cref="LoadReceiptText"/>), the older-package Error (<see cref="PackageFloors"/>)
    /// and the bound-key label rules (<see cref="BindingLabelChecks"/>).
    /// </summary>
    internal static class Program
    {
        private const string SaveName = "LCSaveFile1";
        private const string Key = "Y4NGZ_UnlockAnnouncementLastQuota";

        private static int Main()
        {
            CheckSaveNameIsNullWithoutASave();
            CheckSaveCallsPassKeyAndFileThrough();
            CheckSaveFailureReturnsDefaultAndError();
            CheckPresenceAnswersPresentAndAbsent();
            CheckPresenceKeepsPresentAndAsksAbsentAgain();
            CheckPresenceAbsentThenLoadedReadsPresent();
            CheckPresenceLookupFailureCountsAsAbsent();
            CheckPlayerByActualClientIdSearchesTheTransportId();
            CheckPlayerBySlotIndexesTheArray();
            CheckReceiptLineCarriesTheFourFieldsInOrder();
            CheckReceiptStampIsTheSha256PrefixOrUnknown();
            CheckFloorsOlderPackageIsOneError();
            CheckFloorsEqualNewerOrAbsentWriteNothing();
            CheckFloorsTwoOlderPackagesShareOneError();
            CheckFloorsFallBackToTheLoadedAssembly();
            CheckFloorsAreNotAboveThePackagesBuiltFromThisSource();
            CheckBridgeWarningOncePerSessionNamingBothVersions();
            BindingLabelChecks.Run();
            Type05SpawnListChecks.Run();

            return Exit("CoreHelpersRegression");
        }

        private static void CheckSaveNameIsNullWithoutASave()
        {
            GameNetworkManager.Instance = null;
            Assert(SaveFiles.CurrentSaveName() == null, "save name: no network manager reads as null");

            GameNetworkManager.Instance = new GameNetworkManager { currentSaveFileName = SaveName };
            Assert(SaveFiles.CurrentSaveName() == SaveName, "save name: a set name is returned unchanged");

            GameNetworkManager.Instance.currentSaveFileName = string.Empty;
            Assert(SaveFiles.CurrentSaveName() == null, "save name: an empty name reads as null");

            GameNetworkManager.Instance.currentSaveFileName = null;
            Assert(SaveFiles.CurrentSaveName() == null, "save name: a null name reads as null");

            // The first caller treats only an empty name as no save; a whitespace name is a file name to it.
            GameNetworkManager.Instance.currentSaveFileName = " ";
            Assert(SaveFiles.CurrentSaveName() == " ", "save name: a whitespace name is returned unchanged, not as null");

            GameNetworkManager.Instance = null;
        }

        private static void CheckSaveCallsPassKeyAndFileThrough()
        {
            ES3.Reset();

            bool missing = SaveFiles.TryLoad(Key, SaveName, -1, out int absent, out Exception missingError);
            Assert(missing && absent == -1 && missingError == null, "save load: an absent key gives the default without an error");

            bool saved = SaveFiles.TrySave(Key, 3, SaveName, out Exception saveError);
            Assert(saved && saveError == null, "save write: a write that ES3 accepts succeeds without an error");
            Assert(ES3.Values.Count == 1 && ES3.Values.TryGetValue((SaveName, Key), out object stored) && (int)stored == 3,
                "save write: the value lands under exactly the caller's file and key");

            bool loaded = SaveFiles.TryLoad(Key, SaveName, -1, out int quota, out Exception loadError);
            Assert(loaded && quota == 3 && loadError == null, "save load: reads back the value under the caller's file and key");

            bool otherFile = SaveFiles.TryLoad(Key, "LCSaveFile2", -1, out int other, out _);
            Assert(otherFile && other == -1, "save load: another save file does not see this file's value");

            ES3.Reset();
        }

        private static void CheckSaveFailureReturnsDefaultAndError()
        {
            ES3.Reset();
            ES3.Values[(SaveName, Key)] = 5;
            var failure = new InvalidOperationException("corrupt save");
            ES3.Failure = failure;

            bool loaded = SaveFiles.TryLoad(Key, SaveName, -1, out int quota, out Exception loadError);
            Assert(!loaded && quota == -1 && ReferenceEquals(loadError, failure),
                "save load failure: false, the caller's default and the thrown exception");

            bool saved = SaveFiles.TrySave(Key, 7, SaveName, out Exception saveError);
            Assert(!saved && ReferenceEquals(saveError, failure), "save write failure: false and the thrown exception");

            ES3.Failure = null;
            Assert((int)ES3.Values[(SaveName, Key)] == 5, "save write failure: the stored value is untouched");
            ES3.Reset();
        }

        private static void CheckPresenceAnswersPresentAndAbsent()
        {
            PluginPresence.ResetForTests();
            int lookups = 0;
            PluginPresence.LookupForTests = guid =>
            {
                lookups++;
                return guid == "test.present";
            };

            Assert(PluginPresence.IsLoaded("test.present", null), "presence: a loaded plugin reads as present");
            Assert(!PluginPresence.IsLoaded("test.absent", null), "presence: a missing plugin reads as absent");
            Assert(!PluginPresence.IsLoaded(null, null) && !PluginPresence.IsLoaded(string.Empty, null) && lookups == 2,
                "presence: no GUID reads as absent without a lookup");

            PluginPresence.ResetForTests();
        }

        private static void CheckPresenceKeepsPresentAndAsksAbsentAgain()
        {
            PluginPresence.ResetForTests();
            var lookups = new Dictionary<string, int>(StringComparer.Ordinal);
            bool answer = true;
            PluginPresence.LookupForTests = guid =>
            {
                lookups[guid] = Lookups(lookups, guid) + 1;
                return answer;
            };

            bool first = PluginPresence.IsLoaded("test.cached", null);
            answer = false;
            bool second = PluginPresence.IsLoaded("test.cached", null);
            Assert(first && second && Lookups(lookups, "test.cached") == 1,
                $"presence cache: a second ask for a present GUID keeps the first answer without a lookup (lookups={Lookups(lookups, "test.cached")})");

            answer = false;
            bool absentFirst = PluginPresence.IsLoaded("test.cachedAbsent", null);
            bool absentSecond = PluginPresence.IsLoaded("test.cachedAbsent", null);
            Assert(!absentFirst && !absentSecond && Lookups(lookups, "test.cachedAbsent") == 2,
                $"presence cache: an absent answer is not kept, so a second ask looks again (lookups={Lookups(lookups, "test.cachedAbsent")})");

            PluginPresence.ResetForTests();
        }

        private static void CheckPresenceAbsentThenLoadedReadsPresent()
        {
            PluginPresence.ResetForTests();
            bool loadedNow = false;
            PluginPresence.LookupForTests = _ => loadedNow;

            bool before = PluginPresence.IsLoaded("test.late", null);
            loadedNow = true;
            bool after = PluginPresence.IsLoaded("test.late", null);
            Assert(!before && after, "presence late load: a GUID absent on the first ask reads present once the plugin has loaded");

            PluginPresence.ResetForTests();
        }

        private static int Lookups(Dictionary<string, int> lookups, string guid)
            => lookups.TryGetValue(guid, out int count) ? count : 0;

        private static void CheckPresenceLookupFailureCountsAsAbsent()
        {
            PluginPresence.ResetForTests();
            LogGate.ResetForTests();
            var recorder = new LogRecorder("CoreHelpersRegression");
            int lookups = 0;
            PluginPresence.LookupForTests = _ =>
            {
                lookups++;
                throw new TypeLoadException("chainloader unavailable");
            };

            bool loaded;
            try
            {
                loaded = PluginPresence.IsLoaded("test.broken", recorder.Log);
            }
            catch (Exception ex)
            {
                Fail("presence failure: IsLoaded threw " + ex.GetType().Name);
                return;
            }

            List<string> warnings = recorder.At(LogLevel.Warning);
            Assert(!loaded, "presence failure: a lookup that throws reads as absent");
            Assert(warnings.Count == 1
                    && warnings[0].StartsWith("[Y4NGZCore.Interop] ", StringComparison.Ordinal)
                    && warnings[0].Contains("'test.broken'")
                    && warnings[0].Contains("TypeLoadException"),
                "presence failure: one warning through the caller's log names the GUID and the error; was [" + string.Join(" | ", warnings) + "]");

            Assert(!PluginPresence.IsLoaded("test.broken", recorder.Log) && lookups == 2 && recorder.Count(LogLevel.Warning) == 1,
                $"presence failure: a second ask looks again but does not warn again (lookups={lookups}, warnings={recorder.Count(LogLevel.Warning)})");

            PluginPresence.ResetForTests();
            LogGate.ResetForTests();
        }

        private static void CheckPlayerByActualClientIdSearchesTheTransportId()
        {
            // A host in slot 0 and a client in slot 2 whose NGO id (7) matches no slot.
            var host = new PlayerControllerB { actualClientId = 0, playerClientId = 0 };
            var client = new PlayerControllerB { actualClientId = 7, playerClientId = 2 };
            var unused = new PlayerControllerB { actualClientId = 0, playerClientId = 3 };
            StartOfRound.Instance = new StartOfRound { allPlayerScripts = new[] { host, null, client, unused } };

            Assert(ReferenceEquals(PlayerLookup.ByActualClientId(7), client), "by client id: finds the player whose actualClientId matches");
            Assert(PlayerLookup.ByActualClientId(2) == null, "by client id: a slot number is not a client id");
            Assert(ReferenceEquals(PlayerLookup.ByActualClientId(0), host), "by client id: the first match wins over a later slot with the same id");

            StartOfRound.Instance.allPlayerScripts = null;
            Assert(PlayerLookup.ByActualClientId(0) == null, "by client id: no player array reads as null");

            StartOfRound.Instance = null;
            Assert(PlayerLookup.ByActualClientId(0) == null, "by client id: no StartOfRound reads as null");
        }

        private static void CheckPlayerBySlotIndexesTheArray()
        {
            var host = new PlayerControllerB { actualClientId = 0, playerClientId = 0 };
            var client = new PlayerControllerB { actualClientId = 7, playerClientId = 2 };
            StartOfRound.Instance = new StartOfRound { allPlayerScripts = new[] { host, null, client, null } };

            Assert(ReferenceEquals(PlayerLookup.BySlot(2), client), "by slot: returns the entry at the slot");
            Assert(PlayerLookup.BySlot(1) == null, "by slot: an empty slot reads as its null entry");
            Assert(PlayerLookup.BySlot(-1) == null && PlayerLookup.BySlot(4) == null, "by slot: a slot outside the array reads as null");

            StartOfRound.Instance.allPlayerScripts = null;
            Assert(PlayerLookup.BySlot(0) == null, "by slot: no player array reads as null");

            StartOfRound.Instance = null;
            Assert(PlayerLookup.BySlot(0) == null, "by slot: no StartOfRound reads as null");
        }

        private static void CheckReceiptLineCarriesTheFourFieldsInOrder()
        {
            string line = LoadReceiptText.Build(
                "Y4NGZCore.Receipt",
                LoadReceiptText.FormatVersion(new Version(1, 0, 14)),
                "0123456789ab",
                new[]
                {
                    new KeyValuePair<string, BundleState>("y4ngz-outlinehalo.bundle", BundleState.Later),
                    new KeyValuePair<string, BundleState>("test-missing.bundle", BundleState.Missing),
                    new KeyValuePair<string, BundleState>("test-loaded.bundle", BundleState.Loaded),
                    new KeyValuePair<string, BundleState>("test-failed.bundle", BundleState.Failed),
                },
                new[]
                {
                    new KeyValuePair<string, string>("com.y4ngz.company.lethalcctv", null),
                    new KeyValuePair<string, string>("ShaosilGaming.GeneralImprovements", "1.4.11"),
                });
            Console.WriteLine("receipt line: " + line);

            int version = line.IndexOf(" version=1.0.14 ", StringComparison.Ordinal);
            int stamp = line.IndexOf(" stamp=0123456789ab ", StringComparison.Ordinal);
            int bundles = line.IndexOf(" bundles=", StringComparison.Ordinal);
            int optional = line.IndexOf(" optional=", StringComparison.Ordinal);
            Assert(line.StartsWith("[Y4NGZCore.Receipt] ", StringComparison.Ordinal)
                    && version > 0 && version < stamp && stamp < bundles && bundles < optional,
                "receipt: one line under the tag with version, stamp, bundles and optional in that order; was " + line);

            string bundleField = line.Substring(bundles, optional - bundles);
            Assert(bundleField.Contains("y4ngz-outlinehalo.bundle:later")
                    && bundleField.Contains("test-missing.bundle:missing")
                    && bundleField.Contains("test-loaded.bundle:loaded")
                    && bundleField.Contains("test-failed.bundle:failed"),
                "receipt: each bundle carries its loaded, missing, later or failed state; was " + bundleField);

            string optionalField = line.Substring(optional);
            Assert(optionalField.Contains("com.y4ngz.company.lethalcctv:absent")
                    && optionalField.Contains("ShaosilGaming.GeneralImprovements:1.4.11"),
                "receipt: an absent optional mod reads absent and a found one carries its version; was " + optionalField);

            string empty = LoadReceiptText.Build("Test.Receipt", "1.0.0", LoadReceiptText.Unknown, null,
                Array.Empty<KeyValuePair<string, string>>());
            Assert(empty.Contains(" stamp=unknown ") && empty.Contains(" bundles=none ") && empty.EndsWith(" optional=none", StringComparison.Ordinal),
                "receipt: no bundles and no optional mods read none; was " + empty);

            Assert(LoadReceiptText.FormatVersion(new Version(1, 0, 3, 0)) == "1.0.3",
                "receipt: a four-part version prints its first three parts");
        }

        private static void CheckReceiptStampIsTheSha256PrefixOrUnknown()
        {
            string path = Path.Combine(Path.GetTempPath(), "CoreHelpersRegression-" + Guid.NewGuid().ToString("N") + ".dll");
            byte[] bytes = Encoding.UTF8.GetBytes("CoreHelpersRegression receipt stamp");
            File.WriteAllBytes(path, bytes);
            try
            {
                string expected = Convert.ToHexString(SHA256.HashData(bytes), 0, 6).ToLowerInvariant();
                string stamp = LoadReceiptText.Stamp(path);
                Assert(stamp == expected && stamp.Length == 12,
                    $"receipt stamp: a readable file gives the first 12 lowercase hex characters of its SHA-256 (expected {expected}, got {stamp})");
            }
            finally
            {
                File.Delete(path);
            }

            string absentFile = Path.Combine(Path.GetTempPath(), "CoreHelpersRegression-absent-" + Guid.NewGuid().ToString("N") + ".dll");
            foreach (string unreadable in new[] { null, string.Empty, absentFile, Path.GetTempPath() })
            {
                string stamp;
                try
                {
                    stamp = LoadReceiptText.Stamp(unreadable);
                }
                catch (Exception ex)
                {
                    Fail($"receipt stamp: '{unreadable}' threw {ex.GetType().Name}");
                    continue;
                }

                Assert(stamp == "unknown", $"receipt stamp: an unreadable path '{unreadable}' gives unknown (got {stamp})");
            }
        }

        private static string RunFloors(LogRecorder recorder, Dictionary<string, Version> byGuid, Dictionary<string, Version> byAssembly)
        {
            return PackageFloors.ReportOlder(
                recorder.Log,
                PackageFloors.Table,
                guid => byGuid.TryGetValue(guid, out Version version) ? version : null,
                name => byAssembly.TryGetValue(name, out Version version) ? version : null,
                "1.0.14");
        }

        private static void CheckFloorsOlderPackageIsOneError()
        {
            var recorder = new LogRecorder();
            string returned = RunFloors(recorder,
                new Dictionary<string, Version> { [ModuleHarmonyIds.Contracted] = new Version(1, 0, 2) },
                new Dictionary<string, Version>());

            List<string> errors = recorder.At(LogLevel.Error);
            Assert(errors.Count == 1 && recorder.Lines.Count == 1 && returned == errors[0],
                $"floors: an older package writes exactly one Error and returns it (lines={recorder.Lines.Count})");
            Assert(errors.Count == 1
                    && errors[0].StartsWith("[Y4NGZCore.Versions] ", StringComparison.Ordinal)
                    && errors[0].Contains("Contracted 1.0.2")
                    && errors[0].Contains("1.0.3")
                    && errors[0].Contains("1.0.14"),
                "floors: the Error names the package, its installed version, the version it needs and this Core's; was ["
                + string.Join(" | ", errors) + "]");
        }

        private static void CheckFloorsEqualNewerOrAbsentWriteNothing()
        {
            var cases = new (string Name, Dictionary<string, Version> ByGuid)[]
            {
                ("equal", new Dictionary<string, Version>
                {
                    [ModuleHarmonyIds.Contracted] = new Version(1, 0, 3),
                    [ModuleHarmonyIds.ShipSystems] = new Version(1, 0, 1, 0),
                    [ModuleHarmonyIds.MonitorTakeover] = new Version(1, 1, 1),
                }),
                ("newer", new Dictionary<string, Version>
                {
                    [ModuleHarmonyIds.Contracted] = new Version(1, 0, 4),
                    [ModuleHarmonyIds.ShipSystems] = new Version(1, 1, 0),
                    [ModuleHarmonyIds.MonitorTakeover] = new Version(2, 0, 0),
                }),
                ("absent", new Dictionary<string, Version>()),
            };

            foreach ((string name, Dictionary<string, Version> byGuid) in cases)
            {
                var recorder = new LogRecorder();
                string returned = RunFloors(recorder, byGuid, new Dictionary<string, Version>());
                Assert(returned == null && recorder.Lines.Count == 0,
                    $"floors: {name} packages write nothing; was [{string.Join(" | ", recorder.At(LogLevel.Error))}]");
            }
        }

        private static void CheckFloorsTwoOlderPackagesShareOneError()
        {
            var recorder = new LogRecorder();
            RunFloors(recorder,
                new Dictionary<string, Version>
                {
                    [ModuleHarmonyIds.Contracted] = new Version(1, 0, 2),
                    [ModuleHarmonyIds.ShipSystems] = new Version(1, 0, 0),
                    [ModuleHarmonyIds.MonitorTakeover] = new Version(1, 1, 1),
                },
                new Dictionary<string, Version>());

            List<string> errors = recorder.At(LogLevel.Error);
            Assert(errors.Count == 1 && recorder.Lines.Count == 1
                    && errors[0].Contains("Contracted 1.0.2")
                    && errors[0].Contains("Ship Systems 1.0.0")
                    && !errors[0].Contains("Monitor Takeover"),
                "floors: two older packages share one Error that names both and not the current one; was ["
                + string.Join(" | ", errors) + "]");
        }

        private static void CheckFloorsFallBackToTheLoadedAssembly()
        {
            // BepInEx drops a plugin whose type failed to load from its list, but its assembly stays loaded.
            var recorder = new LogRecorder();
            RunFloors(recorder,
                new Dictionary<string, Version>(),
                new Dictionary<string, Version> { ["Y4NGZMonitorTakeover"] = new Version(1, 1, 0, 0) });

            List<string> errors = recorder.At(LogLevel.Error);
            Assert(errors.Count == 1 && errors[0].Contains("Monitor Takeover 1.1.0") && errors[0].Contains("1.1.1"),
                "floors: a package missing from the plugin list is read from its loaded assembly; was ["
                + string.Join(" | ", errors) + "]");

            var listed = new LogRecorder();
            RunFloors(listed,
                new Dictionary<string, Version> { [ModuleHarmonyIds.MonitorTakeover] = new Version(1, 1, 1) },
                new Dictionary<string, Version> { ["Y4NGZMonitorTakeover"] = new Version(1, 1, 0, 0) });
            Assert(listed.Lines.Count == 0, "floors: a listed plugin's version wins over the assembly scan");
        }

        private static void CheckFloorsAreNotAboveThePackagesBuiltFromThisSource()
        {
            string root = RepoRoot.Find();
            foreach (PackageFloors.Floor floor in PackageFloors.Table)
            {
                string path = Path.Combine(root, "src", floor.AssemblyName, "bin", "Debug", floor.AssemblyName + ".dll");
                if (!File.Exists(path))
                {
                    Fail($"floors vs source: build {floor.AssemblyName} in Debug first; missing {path}");
                    continue;
                }

                Version built = AssemblyName.GetAssemblyName(path).Version;
                Assert(!PackageFloors.IsBelow(built, floor.Minimum),
                    $"floors vs source: {floor.DisplayName} built from this source is {built}, below the table's minimum {floor.Minimum}; "
                    + $"rebuild {floor.AssemblyName} in Debug, or lower the minimum");
            }
        }

        private static (string Name, Version Version)? OtherModLoaded(string guid)
            => guid == "test.other" ? ("Other Mod", new Version(3, 1, 4)) : null;

        private static void CheckBridgeWarningOncePerSessionNamingBothVersions()
        {
            PluginPresence.ResetForTests();
            LogGate.ResetForTests();
            var recorder = new LogRecorder();
            void Warn() => PluginPresence.WarnShapeChanged(recorder.Log, "Test.Compat", "OtherBridge", "test.other",
                "OtherApi.Resolve", "the test feature stays off", "Test Package", "2.0.0");

            PluginPresence.VersionLookupForTests = _ => null;
            Warn();
            Assert(recorder.Lines.Count == 0, "bridge warning: nothing when the other plugin is not loaded");

            PluginPresence.VersionLookupForTests = OtherModLoaded;
            Warn();
            List<string> warnings = recorder.At(LogLevel.Warning);
            Assert(warnings.Count == 1 && recorder.Lines.Count == 1
                    && warnings[0].StartsWith("[Test.Compat] ", StringComparison.Ordinal)
                    && warnings[0].Contains("OtherApi.Resolve")
                    && warnings[0].Contains("Other Mod 3.1.4")
                    && warnings[0].Contains("Test Package 2.0.0"),
                "bridge warning: one Warning names the member and both versions; was [" + string.Join(" | ", warnings) + "]");

            Warn();
            Assert(recorder.Lines.Count == 1, "bridge warning: a second call for the same bridge writes nothing");

            LogGate.ClearRound();
            Warn();
            Assert(recorder.Lines.Count == 1, "bridge warning: a new round does not re-arm it (once per session)");

            LogGate.ResetForTests();
            Warn();
            Assert(recorder.Count(LogLevel.Warning) == 2, "bridge warning: a new session writes it again");

            PluginPresence.ResetForTests();
            LogGate.ResetForTests();
        }
    }
}
