using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Core;
using static Checks;

namespace Y4NGZCompany.Tests.TakeoverSoundtrackRegression
{
    /// <summary>
    /// The loose-file takeover audio rules every peer applies before a single clip is
    /// decoded: which configured name becomes which file, what the host publishes, what a client
    /// accepts, and how long the shared timeline waits for local audio. Every row runs the real
    /// <see cref="TakeoverAudioPolicy"/> against real files in a throwaway folder; nothing here
    /// reads production source text.
    ///
    /// One row covers how the takeover finds its own asset bundle when another loader mounted it
    /// first, using the container names the shipped bundle lists. Others run the per-quota
    /// AlarmFile, VoiceFiles and Soundtrack fallback (<see cref="QuotaAudioKeys"/>) over the real
    /// host check.
    ///
    /// Decoding, playback, Replace recovery and the sequence timing are Unity behaviour and live in
    /// tests/TakeoverAudioNativeChecks, which runs the compiled plugin in a Unity editor.
    /// </summary>
    internal static partial class Program
    {
        private static readonly List<string> Results = new List<string>();
        private static int _failed;

        private static int Main()
        {
            Row("an exact name with spaces and mixed case resolves inside the folder and hashes those bytes", ExactNameResolvesAndHashesTheBytes);
            Row("blank, missing, extension-less and unsupported names are rejected with distinct causes", RejectionsCarryDistinctCauses);
            Row("names that leave the folder are contained rejections, never an exception or a foreign file", EscapesAreContainedRejections);
            Row("the 32 MiB cap accepts exactly 32 MiB and rejects one byte more", SizeCapBoundary);
            Row("an overlong name is rejected instead of being truncated into a different real file", OverlongNameNeverSelectsADifferentFile);
            Row("a locked file is a contained rejection with an empty hash", UnreadableFileIsContained);
            Row("a client accepts only a byte-identical copy and never a name without a hash", ClientAcceptsOnlyIdenticalBytes);
            Row("a partial voice list keeps only the usable clips, in order, with aligned hashes", PartialVoiceListKeepsOnlyUsableClips);
            Row("the voice list publishes at most 12 clips and explains the rest", VoiceCountCap);
            Row("long multibyte voice names stay inside the wire fields without shifting a hash", JoinedVoiceFieldsStayInsideCaps);
            Row("wire-field capacity counts UTF-8 bytes as well as characters", WireFieldCountsUtf8Bytes);
            Row("the preparation window is the approved 2 s, never shortens the configured orbit delay, and raises a shorter one to 2 s", PreparationWindowIsBounded);
            Row("the takeover finds its mounted bundle by an asset's exact file name in any case, never by part of one", PreloadedBundleProbeMatchesWholeFileNames);
            Row("a quota's own soundtrack file plays for that quota, the global one for a quota without one, and none under Off", QuotaSoundtrackPrefersItsOwnFile);
            Row("a missing quota soundtrack falls back to the global one and its rejection names [Quota 2] Soundtrack", MissingQuotaSoundtrackFallsBackToTheGlobalOne);
            Row("a quota's own voice list labels its rejected and over-limit entries with [Quota 2] VoiceFiles", QuotaVoiceListLabelsItsEntries);
            RegisterMediaRows();

            Console.WriteLine(string.Join(Environment.NewLine, Results));
            Console.WriteLine($"Takeover soundtrack regression: {Results.Count - _failed} passed, {_failed} failed.");
            return _failed == 0 ? 0 : 1;
        }

        private static void Row(string name, Action<Folder> test)
        {
            using (var folder = new Folder())
            {
                try
                {
                    test(folder);
                    Results.Add("PASS " + name);
                }
                catch (Exception exception)
                {
                    _failed++;
                    Results.Add("FAIL " + name + ": " + exception.Message);
                }
            }
        }

        private static void ExactNameResolvesAndHashesTheBytes(Folder folder)
        {
            byte[] bytes = folder.Bytes(1);
            string file = folder.Write("My Voice 01.MP3", bytes);

            TakeoverAudioFileCheck check = TakeoverAudioPolicy.CheckHostFile(folder.Root, "VoiceFiles", "  My Voice 01.MP3  ");
            Assert(check.Accepted && check.Status == TakeoverAudioFileStatus.Accepted,
                "a present, supported, in-folder file was rejected: " + check.Status + " " + check.Detail);
            Assert(SamePath(check.Path, file), "the accepted name resolved to " + check.Path + " instead of " + file);
            Assert(SameHash(check.Hash, Sha(bytes)), "the published hash is not the SHA-256 of the file's bytes");

            TakeoverAudioFileCheck client = TakeoverAudioPolicy.VerifyPublishedFile(folder.Root, "VoiceFiles", "My Voice 01.MP3", check.Hash);
            Assert(client.Accepted && SamePath(client.Path, file),
                "a client holding the identical file refused the host's own name and hash: " + client.Status);
        }

        private static void RejectionsCarryDistinctCauses(Folder folder)
        {
            folder.Write("notes.txt", folder.Bytes(2));
            folder.Write("voice", folder.Bytes(3));
            folder.Write("voice.mp3", folder.Bytes(4));
            folder.Write("voice.flac", folder.Bytes(5));

            var blank = Expect(folder, "   ", TakeoverAudioFileStatus.Blank);
            var missing = Expect(folder, "absent.wav", TakeoverAudioFileStatus.Missing);
            var unsupported = Expect(folder, "notes.txt", TakeoverAudioFileStatus.Unsupported);
            // The full filename is the contract: "voice" must not quietly become voice.mp3.
            var bare = Expect(folder, "voice", TakeoverAudioFileStatus.Unsupported);
            Expect(folder, "voice.flac", TakeoverAudioFileStatus.Unsupported);

            foreach (TakeoverAudioFileCheck check in new[] { missing, unsupported, bare })
            {
                string message = check.Describe("the game's alarm") ?? string.Empty;
                Assert(message.IndexOf(check.Name, StringComparison.OrdinalIgnoreCase) >= 0,
                    "the diagnostic for " + check.Status + " does not name the file: " + message);
                Assert(message.IndexOf("AlarmFile", StringComparison.OrdinalIgnoreCase) >= 0,
                    "the diagnostic for " + check.Status + " does not name the setting: " + message);
            }
            Assert(missing.Describe("x") != unsupported.Describe("x"),
                "a missing file and an unsupported file produce the same diagnostic");
            Assert(!blank.Accepted, "a blank setting was accepted");
        }

        private static void EscapesAreContainedRejections(Folder folder)
        {
            string outside = folder.WriteOutside("outside.wav", folder.Bytes(6));
            string sibling = Path.Combine(folder.Parent, "MonitorTakeoversEvil");
            Directory.CreateDirectory(sibling);
            File.WriteAllBytes(Path.Combine(sibling, "x.wav"), folder.Bytes(7));
            string nested = folder.Write(Path.Combine("pack", "inside.wav"), folder.Bytes(8));

            Expect(folder, "..\\outside.wav", TakeoverAudioFileStatus.OutsideFolder);
            Expect(folder, outside, TakeoverAudioFileStatus.OutsideFolder);
            Expect(folder, "pack\\..\\..\\outside.wav", TakeoverAudioFileStatus.OutsideFolder);
            // A sibling whose name merely starts with the folder's name is still outside it.
            Expect(folder, "..\\MonitorTakeoversEvil\\x.wav", TakeoverAudioFileStatus.OutsideFolder);
            Expect(folder, "bad\0name.wav", TakeoverAudioFileStatus.InvalidPath);
            TakeoverAudioFileCheck pipe = Check(folder, "bad|name.wav");
            Assert(!pipe.Accepted, "a name with an illegal path character was accepted");

            // The existing sandbox allows the player's own subfolders.
            TakeoverAudioFileCheck inside = Check(folder, "pack\\inside.wav");
            Assert(inside.Accepted && SamePath(inside.Path, nested),
                "a file in a subfolder of the takeover folder was rejected: " + inside.Status);

            List<TakeoverAudioFileCheck> client = TakeoverAudioPolicy.VerifyPublishedVoices(
                folder.Root, "VoiceFiles", "..\\outside.wav", Sha(File.ReadAllBytes(outside)));
            Assert(client.Count == 1 && !client[0].Accepted && client[0].Status == TakeoverAudioFileStatus.OutsideFolder,
                "a client accepted a published name that leaves its folder");
        }

        private static void SizeCapBoundary(Folder folder)
        {
            folder.WriteLength("exact.wav", TakeoverAudioPolicy.MaxAudioBytes);
            folder.WriteLength("over.wav", TakeoverAudioPolicy.MaxAudioBytes + 1);

            TakeoverAudioFileCheck exact = Check(folder, "exact.wav");
            Assert(exact.Accepted, "a file of exactly the 32 MiB cap was rejected: " + exact.Status);
            Expect(folder, "over.wav", TakeoverAudioFileStatus.TooLarge);
        }

        private static void OverlongNameNeverSelectsADifferentFile(Folder folder)
        {
            string shortName = new string('a', TakeoverAudioPolicy.MaxFileNameChars - 4) + ".wav";
            string longName = shortName + "extra.wav";
            byte[] other = folder.Bytes(9);
            folder.Write(shortName, other);
            folder.Write(longName, folder.Bytes(10));

            TakeoverAudioFileCheck check = Expect(folder, longName, TakeoverAudioFileStatus.NameTooLong, "AlarmFile");
            Assert(!SameHash(check.Hash, Sha(other)) && !SamePath(check.Path, Path.Combine(folder.Root, shortName)),
                "an overlong name selected the different file its truncation names");

            folder.Write("ok.mp3", folder.Bytes(11));
            TakeoverVoiceSelection voices = TakeoverAudioPolicy.SelectHostVoices(folder.Root, "VoiceFiles", longName + ",ok.mp3");
            Assert(voices.Names == "ok.mp3", "the voice list published '" + voices.Names + "' instead of only ok.mp3");
            Assert(voices.Rejected.Count == 1 && voices.Rejected[0].Status == TakeoverAudioFileStatus.NameTooLong,
                "the overlong voice entry was not reported as too long");

            // Multibyte names well inside both caps are ordinary names.
            string multibyte = new string('\u3042', 110) + ".wav";
            string multibytePath = folder.Write(multibyte, folder.Bytes(12));
            TakeoverAudioFileCheck accepted = Check(folder, multibyte);
            Assert(accepted.Accepted && SamePath(accepted.Path, multibytePath),
                "a 114-character multibyte name inside both caps was rejected: " + accepted.Status);
        }

        private static void UnreadableFileIsContained(Folder folder)
        {
            string path = folder.Write("locked.ogg", folder.Bytes(13));
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Expect(folder, "locked.ogg", TakeoverAudioFileStatus.Unreadable);
                string hash = TakeoverAudioPolicy.ComputeSha256(path, out string error);
                Assert(hash.Length == 0, "a file that cannot be read produced a hash");
                Assert(!string.IsNullOrEmpty(error), "an unreadable file produced no error text");
            }
        }

        private static void ClientAcceptsOnlyIdenticalBytes(Folder folder)
        {
            string file = folder.Write("alarm.wav", folder.Bytes(14));
            string hostHash = TakeoverAudioPolicy.CheckHostFile(folder.Root, "AlarmFile", "alarm.wav").Hash;
            string outside = folder.WriteOutside("outside.wav", folder.Bytes(15));

            TakeoverAudioFileCheck identical = TakeoverAudioPolicy.VerifyPublishedFile(folder.Root, "AlarmFile", "alarm.wav", hostHash);
            Assert(identical.Accepted && SamePath(identical.Path, file), "the identical client copy was refused: " + identical.Status);

            ExpectClient(folder, "alarm.wav", string.Empty, TakeoverAudioFileStatus.HashMismatch);
            ExpectClient(folder, "absent.wav", hostHash, TakeoverAudioFileStatus.Missing);
            ExpectClient(folder, "..\\outside.wav", Sha(File.ReadAllBytes(outside)), TakeoverAudioFileStatus.OutsideFolder);

            File.WriteAllBytes(file, folder.Bytes(16));
            ExpectClient(folder, "alarm.wav", hostHash, TakeoverAudioFileStatus.HashMismatch);
        }

        private static void PartialVoiceListKeepsOnlyUsableClips(Folder folder)
        {
            byte[] first = folder.Bytes(17);
            byte[] second = folder.Bytes(18);
            folder.Write("ok1.mp3", first);
            string secondPath = folder.Write("ok2.ogg", second);
            folder.Write("bad.txt", folder.Bytes(19));

            TakeoverVoiceSelection selection = TakeoverAudioPolicy.SelectHostVoices(
                folder.Root, "VoiceFiles", " ok1.mp3, missing.wav ,bad.txt,,ok2.ogg ,");
            Assert(selection.Accepted.Select(c => c.Name).SequenceEqual(new[] { "ok1.mp3", "ok2.ogg" }),
                "accepted voices: " + string.Join("|", selection.Accepted.Select(c => c.Name)));
            Assert(selection.Rejected.Select(c => c.Status).SequenceEqual(new[] { TakeoverAudioFileStatus.Missing, TakeoverAudioFileStatus.Unsupported }),
                "rejected voices were not explained in order: " + string.Join("|", selection.Rejected.Select(c => c.Name + "=" + c.Status)));
            Assert(selection.Names == "ok1.mp3,ok2.ogg", "published voice names: " + selection.Names);
            string[] hashes = selection.Hashes.Split(',');
            Assert(hashes.Length == 2 && SameHash(hashes[0], Sha(first)) && SameHash(hashes[1], Sha(second)),
                "published voice hashes are not aligned with their names");

            List<TakeoverAudioFileCheck> client = TakeoverAudioPolicy.VerifyPublishedVoices(folder.Root, "VoiceFiles", selection.Names, selection.Hashes);
            Assert(client.Count == 2 && client.All(c => c.Accepted), "a client with identical copies refused part of the voice list");

            File.WriteAllBytes(secondPath, folder.Bytes(20));
            client = TakeoverAudioPolicy.VerifyPublishedVoices(folder.Root, "VoiceFiles", selection.Names, selection.Hashes);
            Assert(client.Count == 2 && client[0].Accepted && client[1].Status == TakeoverAudioFileStatus.HashMismatch,
                "one mismatched client copy did not leave the other voice usable");

            client = TakeoverAudioPolicy.VerifyPublishedVoices(folder.Root, "VoiceFiles", selection.Names, hashes[0]);
            Assert(client.Count == 2 && client[0].Accepted && !client[1].Accepted,
                "a published voice without a hash was trusted");
        }

        private static void VoiceCountCap(Folder folder)
        {
            var names = new List<string>();
            for (int index = 1; index <= TakeoverAudioPolicy.MaxVoiceClips + 1; index++)
            {
                string name = "v" + index.ToString("00") + ".wav";
                folder.Write(name, folder.Bytes(100 + index));
                names.Add(name);
            }

            TakeoverVoiceSelection selection = TakeoverAudioPolicy.SelectHostVoices(folder.Root, "VoiceFiles", string.Join(",", names));
            Assert(selection.Accepted.Select(c => c.Name).SequenceEqual(names.Take(TakeoverAudioPolicy.MaxVoiceClips)),
                "the first " + TakeoverAudioPolicy.MaxVoiceClips + " voices in configured order were not the ones published");
            Assert(selection.Rejected.Count == 1 && selection.Rejected[0].Name == names[names.Count - 1]
                    && selection.Rejected[0].Status == TakeoverAudioFileStatus.OverLimit,
                "the voice past the cap was not reported as over the limit");
        }

        private static void JoinedVoiceFieldsStayInsideCaps(Folder folder)
        {
            var names = new List<string>();
            for (int index = 0; index < TakeoverAudioPolicy.MaxVoiceClips; index++)
            {
                string name = index.ToString("00") + new string('\u3042', 94) + ".wav";
                folder.Write(name, folder.Bytes(200 + index));
                names.Add(name);
            }
            Assert(names.Sum(n => n.Length + 1) - 1 > TakeoverAudioPolicy.MaxVoiceNamesChars,
                "fixture precondition: the configured list must exceed the joined-name cap");

            TakeoverVoiceSelection selection = TakeoverAudioPolicy.SelectHostVoices(folder.Root, "VoiceFiles", string.Join(",", names));
            Assert(selection.Names.Length <= TakeoverAudioPolicy.MaxVoiceNamesChars
                    && Encoding.UTF8.GetByteCount(selection.Names) <= TakeoverAudioPolicy.VoiceListFieldUtf8Bytes,
                "the published voice names overflow their wire field: " + selection.Names.Length + " chars");
            Assert(selection.Hashes.Length <= TakeoverAudioPolicy.MaxVoiceHashesChars, "the published voice hashes overflow their wire field");
            Assert(selection.Accepted.Count > 0 && selection.Accepted.Count < names.Count,
                "expected a non-empty prefix of the list, got " + selection.Accepted.Count);
            Assert(selection.Rejected.All(c => c.Status == TakeoverAudioFileStatus.OverLimit),
                "voices past the joined cap were not reported as over the limit");

            string[] published = selection.Names.Split(',');
            string[] hashes = selection.Hashes.Split(',');
            Assert(published.SequenceEqual(names.Take(published.Length)) && hashes.Length == published.Length,
                "the published names are not the configured prefix or the hash count differs");
            for (int index = 0; index < published.Length; index++)
            {
                Assert(SameHash(hashes[index], Sha(File.ReadAllBytes(Path.Combine(folder.Root, published[index])))),
                    "voice hash " + index + " belongs to a different file");
            }
        }

        private static void WireFieldCountsUtf8Bytes(Folder folder)
        {
            int chars = TakeoverAudioPolicy.MaxFileNameChars;
            int bytes = TakeoverAudioPolicy.FileNameFieldUtf8Bytes;
            Assert(TakeoverAudioPolicy.FitsWireField(new string('a', chars), chars, bytes), "a name at the character cap was refused");
            Assert(!TakeoverAudioPolicy.FitsWireField(new string('a', chars + 1), chars, bytes), "a name past the character cap fits");
            // Three UTF-8 bytes per character: inside the character cap, past the byte cap.
            int over = bytes / 3 + 1;
            Assert(!TakeoverAudioPolicy.FitsWireField(new string('\u3042', over), 1000, bytes),
                over * 3 + " UTF-8 bytes were reported to fit a " + bytes + "-byte field");
            Assert(TakeoverAudioPolicy.FitsWireField(new string('\u3042', bytes / 3), 1000, bytes),
                "a multibyte value inside the byte cap was refused");
        }

        private static void PreparationWindowIsBounded(Folder folder)
        {
            // The approved window is two seconds. Stated here, not read back from the constant under
            // test, so a shortened window fails instead of moving the expectation with it.
            const float approved = 2f;
            Assert(Math.Abs(TakeoverAudioPolicy.PreparationWindowSeconds - approved) < 1e-4f,
                "the preparation window is " + TakeoverAudioPolicy.PreparationWindowSeconds + "s; the approved window is 2s");
            var expected = new (float OrbitDelay, float Delay)[]
            {
                (-1f, 2f), (0f, 2f), (1f, 2f), (1.99f, 2f), (2f, 2f), (2.5f, 2.5f), (5f, 5f), (30f, 30f),
            };
            foreach (var (orbitDelay, delay) in expected)
            {
                float actual = TakeoverAudioPolicy.PreSequenceDelaySeconds(orbitDelay);
                Assert(Math.Abs(actual - delay) < 1e-4f,
                    "orbit delay " + orbitDelay + " waited " + actual + "s instead of " + delay + "s (the larger of the orbit delay and the approved 2s window)");
            }
        }

        private static void PreloadedBundleProbeMatchesWholeFileNames(Folder folder)
        {
            // The container names monitortakeover.bundle lists for its videos and voices.
            string[] shipped =
            {
                "assets/modassets/monitortakeover/mask_man_video.mp4",
                "assets/modassets/monitortakeover/mumble_01.ogg",
                "assets/modassets/monitortakeover/mumble_02.ogg",
                "assets/modassets/monitortakeover/mumble_03.ogg",
                "assets/modassets/monitortakeover/mumble_04.ogg",
                "assets/modassets/monitortakeover/mumble_05.ogg",
                "assets/modassets/monitortakeover/y4ngz_monitor_takeover.mp4",
            };
            foreach (string probe in new[] { "y4ngz_monitor_takeover", "Y4NGZ_MONITOR_TAKEOVER", "Y4ngz_Monitor_Takeover" })
                Assert(TakeoverBundleProbe.HasAsset(shipped, probe), "the shipped bundle was not recognised by '" + probe + "'");

            string[] nearMisses =
            {
                "assets/modassets/monitortakeover/y4ngz_monitor_takeover_old.mp4",
                "assets/othermod/my_y4ngz_monitor_takeover.mp4",
                "assets/y4ngz_monitor_takeover/preview.png",
            };
            Assert(!TakeoverBundleProbe.HasAsset(nearMisses, "y4ngz_monitor_takeover"),
                "a bundle whose asset names only contain the probe as part of a name was taken for the takeover bundle");
        }

        private static void QuotaSoundtrackPrefersItsOwnFile(Folder folder)
        {
            folder.Write("q2.ogg", folder.Bytes(300));
            folder.Write("global.mp3", folder.Bytes(301));

            foreach (TakeoverSoundtrackMode mode in new[] { TakeoverSoundtrackMode.Mix, TakeoverSoundtrackMode.Replace })
            {
                QuotaAudioChoice<TakeoverAudioFileCheck> quota2 = PickSoundtrack(folder, mode, 2, "q2.ogg", "global.mp3", out bool picked);
                Assert(picked && quota2.Check.Accepted && quota2.Check.Name == "q2.ogg"
                        && quota2.Setting == "[Quota 2] Soundtrack" && !quota2.OwnRejected,
                    "under " + mode + " quota 2 played " + quota2.Check.Name + " (" + quota2.Setting + ") instead of its own q2.ogg");

                QuotaAudioChoice<TakeoverAudioFileCheck> quota3 = PickSoundtrack(folder, mode, 3,
                    QuotaAudioKeys.OwnValue(true, QuotaMode.TakeoverAndRewards, string.Empty), "global.mp3", out picked);
                Assert(picked && quota3.Check.Accepted && quota3.Check.Name == "global.mp3"
                        && quota3.Setting == "Soundtrack" && !quota3.OwnRejected,
                    "under " + mode + " quota 3 without its own Soundtrack played " + quota3.Check.Name + " instead of the global global.mp3");
            }

            PickSoundtrack(folder, TakeoverSoundtrackMode.Off, 2, "q2.ogg", "global.mp3", out bool pickedOff);
            Assert(!pickedOff, "SoundtrackMode Off picked a soundtrack");
        }

        private static void MissingQuotaSoundtrackFallsBackToTheGlobalOne(Folder folder)
        {
            folder.Write("global.mp3", folder.Bytes(302));

            QuotaAudioChoice<TakeoverAudioFileCheck> choice = PickSoundtrack(
                folder, TakeoverSoundtrackMode.Mix, 2, "absent.ogg", "global.mp3", out bool picked);
            Assert(picked && choice.Check.Accepted && choice.Check.Name == "global.mp3" && choice.Setting == "Soundtrack",
                "a missing quota soundtrack did not fall back to the global global.mp3: " + choice.Check.Name + " " + choice.Check.Status);
            Assert(choice.OwnRejected && choice.OwnCheck.Status == TakeoverAudioFileStatus.Missing,
                "the missing quota soundtrack was not kept as a rejected check: " + choice.OwnCheck.Status);
            string message = choice.OwnCheck.Describe("the global Soundtrack is used");
            Assert(message.StartsWith("[Quota 2] Soundtrack 'absent.ogg'", StringComparison.Ordinal),
                "the rejection does not name [Quota 2] Soundtrack and its file: " + message);
        }

        private static void QuotaVoiceListLabelsItsEntries(Folder folder)
        {
            const string setting = "[Quota 2] VoiceFiles";
            var names = new List<string> { "absent.wav" };
            for (int index = 1; index <= TakeoverAudioPolicy.MaxVoiceClips + 1; index++)
            {
                string name = "q" + index.ToString("00") + ".wav";
                folder.Write(name, folder.Bytes(400 + index));
                names.Add(name);
            }

            TakeoverVoiceSelection selection = TakeoverAudioPolicy.SelectHostVoices(folder.Root, setting, string.Join(",", names));
            Assert(selection.Accepted.Count == TakeoverAudioPolicy.MaxVoiceClips && selection.Accepted.All(c => c.Setting == setting),
                "the accepted quota voices are not all labelled " + setting);
            Assert(selection.Rejected.Select(c => c.Status).SequenceEqual(new[] { TakeoverAudioFileStatus.Missing, TakeoverAudioFileStatus.OverLimit }),
                "the quota voice list did not reject the missing and the over-limit entry: " + string.Join("|", selection.Rejected.Select(c => c.Name + "=" + c.Status)));
            foreach (TakeoverAudioFileCheck rejected in selection.Rejected)
            {
                string message = rejected.Describe("x");
                Assert(rejected.Setting == setting && message.StartsWith(setting + " '" + rejected.Name + "'", StringComparison.Ordinal),
                    "a rejected quota voice is not labelled " + setting + ": " + message);
            }
        }

        // The host's soundtrack pick under the real host check over the throwaway folder.
        private static QuotaAudioChoice<TakeoverAudioFileCheck> PickSoundtrack(
            Folder folder, TakeoverSoundtrackMode mode, int quota, string own, string global, out bool picked)
        {
            picked = QuotaAudioKeys.PickSoundtrack(mode, quota, own, global,
                (setting, value) => TakeoverAudioPolicy.CheckHostFile(folder.Root, setting, value),
                check => check.Accepted, out QuotaAudioChoice<TakeoverAudioFileCheck> choice);
            return choice;
        }

        private static TakeoverAudioFileCheck Check(Folder folder, string configured, string setting = "AlarmFile") =>
            TakeoverAudioPolicy.CheckHostFile(folder.Root, setting, configured);

        private static TakeoverAudioFileCheck Expect(Folder folder, string configured, TakeoverAudioFileStatus status, string setting = "AlarmFile")
        {
            TakeoverAudioFileCheck check = Check(folder, configured, setting);
            Assert(!check.Accepted && check.Status == status,
                "'" + Printable(configured) + "' gave " + check.Status + " (accepted=" + check.Accepted + "), expected " + status);
            return check;
        }

        private static void ExpectClient(Folder folder, string name, string hash, TakeoverAudioFileStatus status)
        {
            TakeoverAudioFileCheck check = TakeoverAudioPolicy.VerifyPublishedFile(folder.Root, "AlarmFile", name, hash);
            Assert(!check.Accepted && check.Status == status,
                "client copy '" + name + "' gave " + check.Status + " (accepted=" + check.Accepted + "), expected " + status);
        }

        private static string Printable(string value) => (value ?? string.Empty).Replace("\0", "\\0");

        private static bool SamePath(string actual, string expected) =>
            !string.IsNullOrEmpty(actual)
            && string.Equals(Path.GetFullPath(actual), Path.GetFullPath(expected), StringComparison.OrdinalIgnoreCase);

        private static bool SameHash(string actual, string expected) =>
            !string.IsNullOrEmpty(actual) && string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);

        private static string Sha(byte[] bytes)
        {
            using (SHA256 sha = SHA256.Create())
                return string.Concat(sha.ComputeHash(bytes).Select(b => b.ToString("x2")));
        }

        /// <summary>
        /// A throwaway parent folder holding the takeover folder, so names that escape it have
        /// somewhere real to land.
        /// </summary>
        private sealed class Folder : IDisposable
        {
            internal readonly string Parent;
            internal readonly string Root;

            internal Folder()
            {
                Parent = Path.Combine(Path.GetTempPath(), "y4ngz-takeover-audio-" + Guid.NewGuid().ToString("N"));
                Root = Path.Combine(Parent, "MonitorTakeovers");
                Directory.CreateDirectory(Root);
            }

            internal byte[] Bytes(int seed)
            {
                var data = new byte[256];
                new Random(seed).NextBytes(data);
                return data;
            }

            internal string Write(string name, byte[] bytes)
            {
                string path = Path.Combine(Root, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, bytes);
                return path;
            }

            internal string WriteOutside(string name, byte[] bytes)
            {
                string path = Path.Combine(Parent, name);
                File.WriteAllBytes(path, bytes);
                return path;
            }

            internal void WriteLength(string name, long length)
            {
                using (var stream = new FileStream(Path.Combine(Root, name), FileMode.Create, FileAccess.Write))
                    stream.SetLength(length);
            }

            public void Dispose()
            {
                try { Directory.Delete(Parent, recursive: true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
