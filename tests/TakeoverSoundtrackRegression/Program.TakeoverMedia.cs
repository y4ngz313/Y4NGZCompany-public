using System;
using System.Collections.Generic;
using System.IO;
using Y4NGZCompany.Core;
using static Checks;

namespace Y4NGZCompany.Tests.TakeoverSoundtrackRegression
{
    /// <summary>
    /// The takeover media order (<see cref="TakeoverMediaPicker"/>), the media file rules
    /// (<see cref="TakeoverMediaFiles"/>) and the once-per-connection notice queue
    /// (<see cref="TakeoverMediaNotices"/>), all compiled from the shipped sources. Rows assert
    /// on steps, sources, names, counts, fragments and true/false, never on whole sentences.
    /// </summary>
    internal static partial class Program
    {
        private const string YoutubeLink = "https://www.youtube.com/watch?v=abcdefghijk";
        private const long MiB = 1024L * 1024L;

        private static void RegisterMediaRows()
        {
            Row("a set [Quota N] Media wins at step 1 even when its file is missing, without asking the folder", QuotaSettingWinsWithoutTheFile);
            Row("quotaN.mp4 is step 2 and beats MediaForAllQuotas and takeover.mp4", QuotaDropInBeatsTheSharedSources);
            Row("a MediaForAllQuotas YouTube link is step 3 and beats takeover.mp4", AllQuotasLinkBeatsTheDropIn);
            Row("takeover.mp4 is step 4 when no setting has a value", AllQuotasDropInIsStepFour);
            Row("no value and no file picks the built-in video at step 5, with or without a folder check", BuiltInIsStepFive);
            Row("a quota without milestone media skips steps 1 and 2 even when its setting and quotaN.mp4 exist", QuotaStepsSkippedWithoutMedia);
            Row("blank and whitespace media values count as unset and a set value is trimmed", BlankValuesCountAsUnset);
            Row("the audit text is the step number and the source, and 5:built-in for the built-in video", AuditTextNamesStepAndSource);

            Row("a key reported twice with one problem logs once; a changed problem logs again and keeps one tip", SecondReportOfAKeyIsSilent);
            Row("keys the caller lower-cases are one key whatever the file name's case", LowerCasedKeysAreOneKey);
            Row("two reported keys give one tip that names the first and carries +1", TwoKeysGiveOneTipWithPlusOne);
            Row("four pending keys give one tip that names the first and carries +3", FourKeysGivePlusThree);
            Row("a key shown in an earlier tip is not shown again", ShownKeysAreNotShownAgain);
            Row("HostHasNoCopy writes its log line and queues the no-usable-copy tip", HostHasNoCopyQueuesATip);
            Row("no tip is available before anything is reported or after the pending one was shown", NoTipWhenNothingIsPending);
            Row("a tip read but not marked shown stays pending", TipStaysPendingUntilShown);
            Row("a video report of a key pending from the soundtrack gives the tip the video's tail without a second line", VideoReportTakesTheVideoTail);
            Row("CannotBeUsed logs its reason and tips 'cannot be used on this PC', never missing or differs", CannotBeUsedCarriesItsReason);
            Row("a soundtrack line names the setting it came from", SoundtrackLineNamesItsSetting);
            Row("DropPendingTips drops the tip and keeps the key reported", DropPendingTipsKeepsKeysReported);
            Row("ResetForNewConnection drops the tip and re-arms every problem but YoutubeOff", ResetForNewConnectionKeepsYoutubeOff);

            Row("an empty host checksum refuses a file on the server and on a client alike, without hashing", EmptyHostChecksumRefusesEverywhere);
            Row("a matching checksum plays on the server and on a client", MatchingChecksumPlaysEverywhere);
            Row("a link is never refused by the media file rule", LinkIsNeverRefusedByTheFileRule);
            Row("this PC's own pick plays by name without hashing, and its problems are this PC's", OwnPickPlaysByName);
            Row("a host file missing here is MissingOnThisPc on the server and MissingOnClient on a client", MissingHostFileByRole);
            Row("a host file that changed is a cannot-be-used change on the server and DiffersFromHost on a client", ChangedHostFileByRole);
            Row("a file too large, unsupported, unreadable, misnamed or outside the folder cannot be used with its cause", UnusableFileCarriesItsCause);

            Row("a media file over its type's size limit is TooLarge with its size and limit", MediaSizeLimitByType);
            Row("a file fixed after the rollover is published with its checksum at takeover start", FixedFileGetsItsChecksum);
            Row("a file still unusable at takeover start keeps the empty checksum and is refused", StillUnusableFileStaysEmpty);
            Row("a stored checksum is kept without reading the file; a link or blank value stays empty", StoredChecksumIsKept);
            Row("a drop-in added after the rollover leaves the host's takeover-start payload media unchanged, and the next quota's pick takes it", MidQuotaDropInCountsFromNextQuota);
            Row("a quota whose Mode has no media skips quotaN.mp4 and its own setting, as the real Mode reading decides", ModeWithoutMediaSkipsQuotaSteps);
        }

        private static TakeoverMediaPick PickWith(int quota, bool usesMedia, string own, string shared,
            ICollection<string> files, List<string> asked = null)
        {
            return TakeoverMediaPicker.Pick(quota, usesMedia, own, shared, name =>
            {
                asked?.Add(name);
                return files != null && files.Contains(name);
            });
        }

        private static void QuotaSettingWinsWithoutTheFile(Folder folder)
        {
            var asked = new List<string>();
            TakeoverMediaPick pick = PickWith(3, true, "missing-clip.mp4", "shared.mp4",
                new[] { "quota3.mp4", "takeover.mp4" }, asked);

            Assert(pick.Step == TakeoverMediaPickStep.QuotaSetting, "the quota's own setting did not win: " + pick.Step);
            Assert(pick.Source == "missing-clip.mp4", "the picked source was " + pick.Source);
            Assert(asked.Count == 0, "the folder was consulted for a set value: " + string.Join(",", asked));
        }

        private static void QuotaDropInBeatsTheSharedSources(Folder folder)
        {
            var asked = new List<string>();
            TakeoverMediaPick pick = PickWith(3, true, "", "shared.mp4",
                new[] { "quota3.mp4", "takeover.mp4" }, asked);

            Assert(pick.Step == TakeoverMediaPickStep.QuotaDropIn, "quotaN.mp4 did not win: " + pick.Step);
            Assert(pick.Source == "quota3.mp4", "the picked source was " + pick.Source);
            Assert(asked.Count == 1 && asked[0] == "quota3.mp4", "the folder was asked for: " + string.Join(",", asked));

            Assert(PickWith(4, true, null, null, new[] { "quota3.mp4" }).Step == TakeoverMediaPickStep.BuiltIn,
                "another quota's file was picked for quota 4");
        }

        private static void AllQuotasLinkBeatsTheDropIn(Folder folder)
        {
            TakeoverMediaPick pick = PickWith(2, true, null, YoutubeLink, new[] { "takeover.mp4" });

            Assert(pick.Step == TakeoverMediaPickStep.AllQuotasSetting, "the shared setting did not win: " + pick.Step);
            Assert(pick.Source == YoutubeLink, "the picked source was " + pick.Source);
        }

        private static void AllQuotasDropInIsStepFour(Folder folder)
        {
            TakeoverMediaPick pick = PickWith(2, true, "", "  ", new[] { "takeover.mp4" });

            Assert(pick.Step == TakeoverMediaPickStep.AllQuotasDropIn, "takeover.mp4 was not picked: " + pick.Step);
            Assert(pick.Source == TakeoverMediaPicker.AllQuotasDropInName, "the picked source was " + pick.Source);
        }

        private static void BuiltInIsStepFive(Folder folder)
        {
            TakeoverMediaPick empty = PickWith(2, true, null, null, new string[0]);
            Assert(empty.Step == TakeoverMediaPickStep.BuiltIn && empty.Source.Length == 0,
                "an empty folder did not pick the built-in video: " + empty.Step + " '" + empty.Source + "'");

            TakeoverMediaPick noCheck = TakeoverMediaPicker.Pick(2, true, null, null, null);
            Assert(noCheck.Step == TakeoverMediaPickStep.BuiltIn, "a missing folder check did not pick the built-in video");
        }

        private static void QuotaStepsSkippedWithoutMedia(Folder folder)
        {
            var asked = new List<string>();
            TakeoverMediaPick fallsThrough = PickWith(3, false, "own.mp4", null,
                new[] { "quota3.mp4" }, asked);

            Assert(fallsThrough.Step == TakeoverMediaPickStep.BuiltIn,
                "a quota without media still used its own source: " + fallsThrough.Step + " " + fallsThrough.Source);
            Assert(!asked.Contains("quota3.mp4"), "the folder was asked for quota3.mp4 although the quota has no media");

            TakeoverMediaPick shared = PickWith(3, false, "own.mp4", "shared.mp4", new[] { "quota3.mp4" });
            Assert(shared.Step == TakeoverMediaPickStep.AllQuotasSetting && shared.Source == "shared.mp4",
                "the shared setting did not apply to a quota without media: " + shared.Step);

            TakeoverMediaPick dropIn = PickWith(3, false, null, null, new[] { "quota3.mp4", "takeover.mp4" });
            Assert(dropIn.Step == TakeoverMediaPickStep.AllQuotasDropIn,
                "takeover.mp4 did not apply to a quota without media: " + dropIn.Step);
        }

        private static void BlankValuesCountAsUnset(Folder folder)
        {
            TakeoverMediaPick blank = PickWith(1, true, "   \t", " ", new[] { "quota1.mp4" });
            Assert(blank.Step == TakeoverMediaPickStep.QuotaDropIn, "whitespace counted as a set quota value: " + blank.Step);

            TakeoverMediaPick blankShared = PickWith(1, true, "", "\t ", new string[0]);
            Assert(blankShared.Step == TakeoverMediaPickStep.BuiltIn, "whitespace counted as a set shared value: " + blankShared.Step);

            TakeoverMediaPick trimmed = PickWith(1, true, "  clip.mp4  ", null, new string[0]);
            Assert(trimmed.Source == "clip.mp4", "the set value was not trimmed: '" + trimmed.Source + "'");
        }

        private static void AuditTextNamesStepAndSource(Folder folder)
        {
            Assert(TakeoverMediaPicker.DescribeForAudit(PickWith(2, true, "clip.mp4", null, null)) == "1:clip.mp4",
                "step 1 audit text was wrong");
            Assert(TakeoverMediaPicker.DescribeForAudit(PickWith(2, true, null, null, new[] { "quota2.mp4" })) == "2:quota2.mp4",
                "step 2 audit text was wrong");
            Assert(TakeoverMediaPicker.DescribeForAudit(PickWith(2, true, null, YoutubeLink, null)) == "3:" + YoutubeLink,
                "step 3 audit text was wrong");
            Assert(TakeoverMediaPicker.DescribeForAudit(PickWith(2, true, null, null, new[] { "takeover.mp4" })) == "4:takeover.mp4",
                "step 4 audit text was wrong");
            Assert(TakeoverMediaPicker.DescribeForAudit(PickWith(2, true, null, null, null)) == "5:built-in",
                "the built-in audit text was wrong");
        }

        private static bool ReportProblem(TakeoverMediaNotices notices, string key, string name, out string logLine,
            TakeoverMediaProblem problem = TakeoverMediaProblem.MissingOnClient)
        {
            return notices.Report(key, name, problem, TakeoverMediaRole.Video, null, null, out logLine);
        }

        // What the hub does after DisplayTip ran.
        private static bool TakeTip(TakeoverMediaNotices notices, out string header, out string body)
        {
            if (!notices.TryGetTip(out header, out body))
                return false;
            notices.MarkTipShown();
            return true;
        }

        private static void SecondReportOfAKeyIsSilent(Folder folder)
        {
            var notices = new TakeoverMediaNotices();

            Assert(ReportProblem(notices, "alpha.mp4", "alpha.mp4", out string first) && !string.IsNullOrEmpty(first),
                "the first report did not return its log line");
            Assert(first.Contains("alpha.mp4"), "the log line does not name the file: " + first);
            Assert(!ReportProblem(notices, "alpha.mp4", "alpha.mp4", out string second) && second == null,
                "the same key and problem were reported twice");
            Assert(ReportProblem(notices, "alpha.mp4", "alpha.mp4", out string changed, TakeoverMediaProblem.DiffersFromHost)
                    && changed.Contains("alpha.mp4") && changed.Contains("identical"),
                "a changed problem for the same key was not reported again: " + changed);

            Assert(TakeTip(notices, out string header, out string body), "no tip for a reported key");
            Assert(header == TakeoverMediaNotices.TipHeader, "the tip header was " + header);
            Assert(body.Contains("alpha.mp4") && body.Contains("differs") && !body.Contains("+"),
                "the key's one tip did not take the newer problem: " + body);
            Assert(!TakeTip(notices, out _, out _), "a second tip was queued for one key");
        }

        private static void LowerCasedKeysAreOneKey(Folder folder)
        {
            // The caller (TakeoverMediaNoticeHub) lower-cases a file name into the key and keeps
            // the name as typed for display.
            var notices = new TakeoverMediaNotices();
            string typed = "Intro.MP4";
            string other = "intro.mp4";

            Assert(ReportProblem(notices, typed.ToLowerInvariant(), typed, out _), "the first spelling was not reported");
            Assert(!ReportProblem(notices, other.ToLowerInvariant(), other, out _),
                "the same file under another case was reported as a new key");

            Assert(TakeTip(notices, out _, out string body) && body.Contains(typed) && !body.Contains("+"),
                "one file under two cases gave more than one tip entry: " + body);
        }

        private static void TwoKeysGiveOneTipWithPlusOne(Folder folder)
        {
            var notices = new TakeoverMediaNotices();
            Assert(ReportProblem(notices, "first.mp4", "first.mp4", out _), "first key was refused");
            Assert(ReportProblem(notices, "second.mp4", "second.mp4", out string secondLine) && secondLine.Contains("second.mp4"),
                "second key was refused or its log line does not name it");

            Assert(TakeTip(notices, out _, out string body), "no tip for two keys");
            Assert(body.Contains("first.mp4"), "the tip does not name the first key: " + body);
            Assert(!body.Contains("second.mp4"), "the tip names the second key: " + body);
            Assert(body.Contains("+1"), "the tip does not carry +1: " + body);
            Assert(!TakeTip(notices, out _, out _), "two keys gave more than one tip");
        }

        private static void FourKeysGivePlusThree(Folder folder)
        {
            var notices = new TakeoverMediaNotices();
            string[] names = { "a1.mp4", "b2.mp4", "c3.mp4", "d4.mp4" };
            foreach (string name in names)
                Assert(ReportProblem(notices, name, name, out _), name + " was refused");

            Assert(TakeTip(notices, out _, out string body), "no tip for four keys");
            Assert(body.Contains("a1.mp4"), "the tip does not name the first key: " + body);
            Assert(!body.Contains("b2.mp4") && !body.Contains("c3.mp4") && !body.Contains("d4.mp4"),
                "the tip names a later key: " + body);
            Assert(body.Contains("+3"), "the tip does not carry +3: " + body);
        }

        private static void ShownKeysAreNotShownAgain(Folder folder)
        {
            var notices = new TakeoverMediaNotices();
            Assert(ReportProblem(notices, "early.mp4", "early.mp4", out _), "early key was refused");
            Assert(TakeTip(notices, out _, out string firstBody) && firstBody.Contains("early.mp4"), "the first tip was wrong");

            Assert(!ReportProblem(notices, "early.mp4", "early.mp4", out _), "a shown key was reported again");
            Assert(!TakeTip(notices, out _, out _), "a shown key came back as a tip");

            Assert(ReportProblem(notices, "late.mp4", "late.mp4", out _), "a new key was refused after a tip");
            Assert(TakeTip(notices, out _, out string secondBody), "no tip for the new key");
            Assert(secondBody.Contains("late.mp4") && !secondBody.Contains("early.mp4") && !secondBody.Contains("+"),
                "the next tip repeated the shown key or counted it: " + secondBody);
        }

        private static void HostHasNoCopyQueuesATip(Folder folder)
        {
            var notices = new TakeoverMediaNotices();
            Assert(ReportProblem(notices, "nocopy.mp4", "nocopy.mp4", out string line, TakeoverMediaProblem.HostHasNoCopy)
                    && !string.IsNullOrEmpty(line) && line.Contains("nocopy.mp4"),
                "HostHasNoCopy wrote no log line naming the file");
            Assert(TakeTip(notices, out _, out string body) && body.Contains("nocopy.mp4") && body.Contains("no usable copy"),
                "HostHasNoCopy queued no tip naming the file: " + body);
            Assert(!ReportProblem(notices, "nocopy.mp4", "nocopy.mp4", out _, TakeoverMediaProblem.HostHasNoCopy),
                "HostHasNoCopy did not mark its key reported");
        }

        private static void NoTipWhenNothingIsPending(Folder folder)
        {
            var notices = new TakeoverMediaNotices();
            Assert(!notices.TryGetTip(out string header, out string body) && header == null && body == null,
                "a fresh queue had a tip");

            Assert(ReportProblem(notices, "x.mp4", "x.mp4", out _), "key was refused");
            Assert(TakeTip(notices, out _, out _), "the pending tip was not available");
            Assert(!notices.TryGetTip(out header, out body) && header == null && body == null,
                "a shown tip was available again");
        }

        private static void TipStaysPendingUntilShown(Folder folder)
        {
            var notices = new TakeoverMediaNotices();
            Assert(ReportProblem(notices, "held.mp4", "held.mp4", out _), "key was refused");
            Assert(notices.TryGetTip(out _, out string first) && first.Contains("held.mp4"), "no tip for the key");
            Assert(notices.TryGetTip(out _, out string again) && again == first,
                "a tip read without MarkTipShown was gone or changed: " + again);
            notices.MarkTipShown();
            Assert(!notices.TryGetTip(out _, out _), "a tip marked shown was still pending");
        }

        private static void VideoReportTakesTheVideoTail(Folder folder)
        {
            var notices = new TakeoverMediaNotices();
            const string label = "www.youtube.com/watch?v=abcdefghijk";
            Assert(notices.Report(YoutubeLink, label, TakeoverMediaProblem.YoutubeOff, TakeoverMediaRole.Soundtrack, null, null, out _),
                "the soundtrack report was refused");
            Assert(notices.TryGetTip(out _, out string before) && before.Contains("no soundtrack plays"),
                "the soundtrack tip did not carry the soundtrack's tail: " + before);

            Assert(!notices.Report(YoutubeLink, label, TakeoverMediaProblem.YoutubeOff, TakeoverMediaRole.Video, null, null, out string videoLine)
                    && videoLine == null,
                "the same key and problem logged a second line for the video");
            Assert(notices.TryGetTip(out _, out string after) && after.Contains("built-in video plays") && !after.Contains("soundtrack"),
                "the pending tip did not take the video's tail: " + after);
        }

        private static void CannotBeUsedCarriesItsReason(Folder folder)
        {
            var notices = new TakeoverMediaNotices();
            Assert(notices.Report("big.mp4", "big.mp4", TakeoverMediaProblem.CannotBeUsed, TakeoverMediaRole.Video,
                    "it is too large (600.0 MiB; the limit is 512 MiB)", null, out string line),
                "the cannot-be-used report was refused");
            Assert(line.Contains("'big.mp4' cannot be used (it is too large") && line.Contains("built-in video plays"),
                "the log line does not carry the cause: " + line);
            Assert(!line.Contains("missing") && !line.Contains("identical"), "the log line calls it missing or different: " + line);
            Assert(TakeTip(notices, out _, out string body) && body.Contains("big.mp4 cannot be used on this PC")
                    && !body.Contains("missing") && !body.Contains("differs"),
                "the tip was wrong: " + body);
        }

        private static void SoundtrackLineNamesItsSetting(Folder folder)
        {
            var notices = new TakeoverMediaNotices();
            Assert(notices.Report("theme.mp3", "theme.mp3", TakeoverMediaProblem.MissingOnThisPc, TakeoverMediaRole.Soundtrack,
                    null, "[Quota 3] Soundtrack", out string own)
                    && own.Contains("[Quota 3] Soundtrack 'theme.mp3'") && !own.Contains("Takeover soundtrack"),
                "the host's soundtrack line does not name its setting: " + own);
            Assert(notices.Report("other.mp3", "other.mp3", TakeoverMediaProblem.MissingOnClient, TakeoverMediaRole.Soundtrack,
                    null, "Soundtrack for quota 3", out string published)
                    && published.Contains("Soundtrack for quota 3 'other.mp3'"),
                "the peer's soundtrack line does not name the published setting: " + published);
        }

        private static void DropPendingTipsKeepsKeysReported(Folder folder)
        {
            var notices = new TakeoverMediaNotices();
            Assert(ReportProblem(notices, "a.mp4", "a.mp4", out _), "key was refused");
            notices.DropPendingTips();
            Assert(!notices.TryGetTip(out _, out _), "a dropped tip was still pending");
            Assert(!ReportProblem(notices, "a.mp4", "a.mp4", out _), "a dropped key was re-armed");

            Assert(ReportProblem(notices, "b.mp4", "b.mp4", out _), "a new key was refused after the drop");
            Assert(notices.TryGetTip(out _, out string body) && body.Contains("b.mp4") && !body.Contains("a.mp4") && !body.Contains("+"),
                "the next tip carried the dropped key: " + body);
        }

        private static void ResetForNewConnectionKeepsYoutubeOff(Folder folder)
        {
            var notices = new TakeoverMediaNotices();
            Assert(ReportProblem(notices, YoutubeLink, "link", out _, TakeoverMediaProblem.YoutubeOff), "YoutubeOff was refused");
            Assert(ReportProblem(notices, "c.mp4", "c.mp4", out _), "MissingOnClient was refused");
            Assert(ReportProblem(notices, "d.mp4", "d.mp4", out _, TakeoverMediaProblem.HostHasNoCopy), "HostHasNoCopy was refused");

            notices.ResetForNewConnection();
            Assert(!notices.TryGetTip(out _, out _), "a tip survived the new connection");
            Assert(ReportProblem(notices, "c.mp4", "c.mp4", out _), "MissingOnClient was not re-armed");
            Assert(ReportProblem(notices, "d.mp4", "d.mp4", out _, TakeoverMediaProblem.HostHasNoCopy), "HostHasNoCopy was not re-armed");
            Assert(!ReportProblem(notices, YoutubeLink, "link", out _, TakeoverMediaProblem.YoutubeOff), "YoutubeOff was re-armed");
        }

        private static bool AcceptFile(TakeoverMediaSource source, bool server, string expectedHash,
            TakeoverAudioFileStatus status, string localHash, out TakeoverMediaProblem problem, out string reason,
            out bool hashed, string detail = null)
        {
            bool called = false;
            bool accepted = TakeoverMediaFiles.Accept(false, source, server, expectedHash, status, detail,
                () => { called = true; return localHash; }, out problem, out reason);
            hashed = called;
            return accepted;
        }

        private static void EmptyHostChecksumRefusesEverywhere(Folder folder)
        {
            foreach (bool server in new[] { true, false })
            {
                foreach (string empty in new[] { "", "  ", null })
                {
                    Assert(!AcceptFile(TakeoverMediaSource.Host, server, empty, TakeoverAudioFileStatus.Accepted, "abc",
                            out TakeoverMediaProblem problem, out _, out bool hashed),
                        "an empty checksum played (server=" + server + ")");
                    Assert(problem == TakeoverMediaProblem.HostHasNoCopy,
                        "an empty checksum gave " + problem + " (server=" + server + ")");
                    Assert(!hashed, "the local file was hashed for an empty checksum (server=" + server + ")");
                }
            }

            Assert(!AcceptFile(TakeoverMediaSource.Host, true, "", TakeoverAudioFileStatus.Missing, "abc",
                    out TakeoverMediaProblem hostMissing, out _, out _) && hostMissing == TakeoverMediaProblem.MissingOnThisPc,
                "the host's empty checksum for its own missing file gave " + hostMissing);
            Assert(!AcceptFile(TakeoverMediaSource.Host, false, "", TakeoverAudioFileStatus.Missing, "abc",
                    out TakeoverMediaProblem clientMissing, out _, out _) && clientMissing == TakeoverMediaProblem.HostHasNoCopy,
                "a client's empty checksum for a file it lacks gave " + clientMissing);
        }

        private static void MatchingChecksumPlaysEverywhere(Folder folder)
        {
            foreach (bool server in new[] { true, false })
            {
                Assert(AcceptFile(TakeoverMediaSource.Host, server, "ABCDEF", TakeoverAudioFileStatus.Accepted, "abcdef",
                        out _, out _, out bool hashed) && hashed,
                    "a matching checksum did not play (server=" + server + ")");
            }
        }

        private static void LinkIsNeverRefusedByTheFileRule(Folder folder)
        {
            foreach (bool server in new[] { true, false })
            {
                foreach (TakeoverMediaSource source in new[] { TakeoverMediaSource.Host, TakeoverMediaSource.OwnPick })
                {
                    Assert(TakeoverMediaFiles.Accept(true, source, server, "", TakeoverAudioFileStatus.Missing, null,
                            () => throw new InvalidOperationException("a link was hashed"), out _, out _),
                        "a link was refused (server=" + server + ", source=" + source + ")");
                }
            }
        }

        private static void OwnPickPlaysByName(Folder folder)
        {
            Assert(AcceptFile(TakeoverMediaSource.OwnPick, false, "", TakeoverAudioFileStatus.Accepted, "abc",
                    out _, out _, out bool hashed) && !hashed,
                "this PC's own pick was refused or hashed");
            Assert(!AcceptFile(TakeoverMediaSource.OwnPick, false, "", TakeoverAudioFileStatus.Missing, "abc",
                    out TakeoverMediaProblem missing, out _, out _) && missing == TakeoverMediaProblem.MissingOnThisPc,
                "a missing own pick gave " + missing);
            Assert(!AcceptFile(TakeoverMediaSource.OwnPick, false, "", TakeoverAudioFileStatus.TooLarge, "abc",
                    out TakeoverMediaProblem large, out string reason, out _, "600.0 MiB; the limit is 512 MiB")
                    && large == TakeoverMediaProblem.CannotBeUsed && reason.Contains("too large"),
                "a too-large own pick gave " + large + ": " + reason);
        }

        private static void MissingHostFileByRole(Folder folder)
        {
            Assert(!AcceptFile(TakeoverMediaSource.Host, true, "abc", TakeoverAudioFileStatus.Missing, "abc",
                    out TakeoverMediaProblem host, out _, out bool hostHashed) && host == TakeoverMediaProblem.MissingOnThisPc && !hostHashed,
                "the host's missing file gave " + host);
            Assert(!AcceptFile(TakeoverMediaSource.Host, false, "abc", TakeoverAudioFileStatus.Missing, "abc",
                    out TakeoverMediaProblem client, out _, out bool clientHashed) && client == TakeoverMediaProblem.MissingOnClient && !clientHashed,
                "a client's missing file gave " + client);
        }

        private static void ChangedHostFileByRole(Folder folder)
        {
            Assert(!AcceptFile(TakeoverMediaSource.Host, true, "abc", TakeoverAudioFileStatus.Accepted, "def",
                    out TakeoverMediaProblem host, out string reason, out _)
                    && host == TakeoverMediaProblem.CannotBeUsed && reason.Contains("changed since the quota was completed"),
                "the host's changed file gave " + host + ": " + reason);
            Assert(!AcceptFile(TakeoverMediaSource.Host, false, "abc", TakeoverAudioFileStatus.Accepted, "def",
                    out TakeoverMediaProblem client, out _, out _) && client == TakeoverMediaProblem.DiffersFromHost,
                "a client's different file gave " + client);
        }

        private static void UnusableFileCarriesItsCause(Folder folder)
        {
            var causes = new (TakeoverAudioFileStatus Status, string Detail, string Fragment)[]
            {
                (TakeoverAudioFileStatus.TooLarge, "40.0 MiB", "too large"),
                (TakeoverAudioFileStatus.Unsupported, "is a '.webm' file", "not supported"),
                (TakeoverAudioFileStatus.Unreadable, "access denied", "could not be read"),
                (TakeoverAudioFileStatus.InvalidPath, "illegal characters", "not a valid file name"),
                (TakeoverAudioFileStatus.OutsideFolder, null, "outside"),
                (TakeoverAudioFileStatus.NameTooLong, "130 characters", "too long"),
            };
            foreach (bool server in new[] { true, false })
            {
                foreach (var cause in causes)
                {
                    Assert(!AcceptFile(TakeoverMediaSource.Host, server, "abc", cause.Status, "abc",
                            out TakeoverMediaProblem problem, out string reason, out bool hashed, cause.Detail)
                            && problem == TakeoverMediaProblem.CannotBeUsed && reason != null && reason.Contains(cause.Fragment)
                            && !hashed,
                        cause.Status + " gave " + problem + ": " + reason + " (server=" + server + ")");
                }

                Assert(!AcceptFile(TakeoverMediaSource.Host, server, "abc", TakeoverAudioFileStatus.Accepted, "",
                        out TakeoverMediaProblem unhashed, out string unhashedReason, out _)
                        && unhashed == TakeoverMediaProblem.CannotBeUsed && unhashedReason.Contains("could not be read"),
                    "a file whose checksum failed gave " + unhashed + " (server=" + server + ")");
            }
        }

        private static void MediaSizeLimitByType(Folder folder)
        {
            folder.WriteLength("big.png", 32 * MiB + 1);
            folder.WriteLength("fits.png", 32 * MiB);
            folder.WriteLength("clip.mp4", 32 * MiB + 1);

            Assert(TakeoverMediaFiles.Locate(folder.Root, "big.png", TakeoverMediaFiles.Extensions, out string bigPath, out string detail)
                    == TakeoverAudioFileStatus.TooLarge && bigPath == null && detail.Contains("32.0 MiB") && detail.Contains("32 MiB"),
                "an image over 32 MiB was not TooLarge with its size and limit: " + detail);
            Assert(TakeoverMediaFiles.Locate(folder.Root, "fits.png", TakeoverMediaFiles.Extensions, out string fitsPath, out _)
                    == TakeoverAudioFileStatus.Accepted && SamePath(fitsPath, Path.Combine(folder.Root, "fits.png")),
                "an image of exactly 32 MiB was refused");
            Assert(TakeoverMediaFiles.Locate(folder.Root, "clip.mp4", TakeoverMediaFiles.Extensions, out _, out _)
                    == TakeoverAudioFileStatus.Accepted,
                "an MP4 over 32 MiB was refused under the 512 MiB video limit");
            Assert(TakeoverMediaFiles.Locate(folder.Root, "absent.mp4", TakeoverMediaFiles.Extensions, out _, out _)
                    == TakeoverAudioFileStatus.Missing,
                "an absent file was not Missing");
            folder.Write("clip.webm", folder.Bytes(3));
            Assert(TakeoverMediaFiles.Locate(folder.Root, "clip.webm", TakeoverMediaFiles.Extensions, out _, out _)
                    == TakeoverAudioFileStatus.Unsupported,
                "a .webm file was not Unsupported");
        }

        private static void FixedFileGetsItsChecksum(Folder folder)
        {
            string atRollover = TakeoverMediaFiles.ChecksumToPublish(folder.Root, "late.mp4", false, null);
            Assert(atRollover.Length == 0, "a missing file published a checksum at the rollover: " + atRollover);

            byte[] bytes = folder.Bytes(7);
            folder.Write("late.mp4", bytes);
            string atStart = TakeoverMediaFiles.ChecksumToPublish(folder.Root, "late.mp4", false, atRollover);
            Assert(SameHash(atStart, Sha(bytes)), "the fixed file was not published with its checksum: " + atStart);

            foreach (bool server in new[] { true, false })
            {
                Assert(AcceptFile(TakeoverMediaSource.Host, server, atStart, TakeoverAudioFileStatus.Accepted, Sha(bytes),
                        out _, out _, out _),
                    "the fixed file did not play with its new checksum (server=" + server + ")");
            }
        }

        private static void StillUnusableFileStaysEmpty(Folder folder)
        {
            Assert(TakeoverMediaFiles.ChecksumToPublish(folder.Root, "gone.mp4", false, "").Length == 0,
                "a file still missing at takeover start got a checksum");
            folder.WriteLength("huge.png", 32 * MiB + 1);
            Assert(TakeoverMediaFiles.ChecksumToPublish(folder.Root, "huge.png", false, "").Length == 0,
                "a file still too large at takeover start got a checksum");

            Assert(!AcceptFile(TakeoverMediaSource.Host, true, "", TakeoverAudioFileStatus.Missing, null,
                    out TakeoverMediaProblem host, out _, out _) && host == TakeoverMediaProblem.MissingOnThisPc,
                "the host did not refuse its still-missing file: " + host);
            Assert(!AcceptFile(TakeoverMediaSource.Host, false, "", TakeoverAudioFileStatus.Accepted, "abc",
                    out TakeoverMediaProblem client, out _, out _) && client == TakeoverMediaProblem.HostHasNoCopy,
                "a client did not refuse the still-empty checksum: " + client);
        }

        private static void StoredChecksumIsKept(Folder folder)
        {
            folder.Write("kept.mp4", folder.Bytes(11));
            Assert(TakeoverMediaFiles.ChecksumToPublish(folder.Root, "kept.mp4", false, "storedhash") == "storedhash",
                "a stored checksum was replaced");
            Assert(TakeoverMediaFiles.ChecksumToPublish(folder.Root, YoutubeLink, true, null).Length == 0,
                "a link got a checksum");
            Assert(TakeoverMediaFiles.ChecksumToPublish(folder.Root, "  ", false, null).Length == 0,
                "a blank value got a checksum");
        }

        private static void MidQuotaDropInCountsFromNextQuota(Folder folder)
        {
            Func<string, bool> inFolder = name => File.Exists(Path.Combine(folder.Root, name));

            TakeoverMediaPick rollover = TakeoverMediaPicker.Pick(2, true, "", "", inFolder);
            Assert(rollover.Step == TakeoverMediaPickStep.BuiltIn, "quota 2 picked " + rollover.Step + " with no quota2.mp4");
            var published = new QuotaTakeoverPayload(2, "dialogue", rollover.Source, "", 7,
                "pubalarm.wav", "pubalarmhash", "pubvoice1.mp3,pubvoice2.mp3", "pubvoicehash1,pubvoicehash2", true, 5, "Name");

            folder.Write("quota2.mp4", folder.Bytes(21));

            // The host's takeover-start rebuild: audio, pricing window and media checksum only.
            QuotaTakeoverPayload start = published
                .WithAudio("alarm.wav", "alarmhash", "voice.mp3", "voicehash")
                .WithNextDeadlineDays(3);
            string hash = TakeoverMediaFiles.ChecksumToPublish(folder.Root, start.MediaFile, false, start.MediaHash);
            if (!string.Equals(hash, start.MediaHash, StringComparison.Ordinal))
                start = start.WithMediaHash(hash);
            Assert(start.MediaFile.Length == 0 && start.MediaHash.Length == 0,
                "the takeover start changed quota 2's media to '" + start.MediaFile + "' / '" + start.MediaHash + "'");
            Assert(start.Quota == 2 && start.Dialogue == "dialogue" && start.SelectionId == 7 && start.QuotaName == "Name"
                    && start.AlarmAudioFile == "alarm.wav" && start.NextDeadlineDays == 3,
                "the takeover-start rebuild lost or kept the wrong fields");

            var withMedia = new QuotaTakeoverPayload(2, "dialogue", "pub.mp4", "", 7,
                "pubalarm.wav", "pubalarmhash", "pubvoice1.mp3,pubvoice2.mp3", "pubvoicehash1,pubvoicehash2", false, 5, "Name");
            QuotaTakeoverPayload hashed = withMedia.WithMediaHash("abc");
            string[] changed =
            {
                hashed.Quota != withMedia.Quota ? "Quota" : null,
                hashed.Dialogue != withMedia.Dialogue ? "Dialogue" : null,
                hashed.MediaFile != withMedia.MediaFile ? "MediaFile" : null,
                hashed.MediaHash != "abc" ? "MediaHash" : null,
                hashed.SelectionId != withMedia.SelectionId ? "SelectionId" : null,
                hashed.AlarmAudioFile != withMedia.AlarmAudioFile ? "AlarmAudioFile" : null,
                hashed.AlarmAudioHash != withMedia.AlarmAudioHash ? "AlarmAudioHash" : null,
                hashed.MumbleAudioFiles != withMedia.MumbleAudioFiles ? "MumbleAudioFiles" : null,
                hashed.MumbleAudioHashes != withMedia.MumbleAudioHashes ? "MumbleAudioHashes" : null,
                hashed.TakeoverEnabled != withMedia.TakeoverEnabled ? "TakeoverEnabled" : null,
                hashed.NextDeadlineDays != withMedia.NextDeadlineDays ? "NextDeadlineDays" : null,
                hashed.QuotaName != withMedia.QuotaName ? "QuotaName" : null,
            };
            Assert(Array.TrueForAll(changed, field => field == null),
                "WithMediaHash changed more than the media checksum: " + string.Join(", ", Array.FindAll(changed, field => field != null)));

            folder.Write("quota3.mp4", folder.Bytes(22));
            TakeoverMediaPick next = TakeoverMediaPicker.Pick(3, true, "", "", inFolder);
            Assert(next.Step == TakeoverMediaPickStep.QuotaDropIn && next.Source == "quota3.mp4",
                "the next quota's rollover did not pick its drop-in: " + next.Step + " " + next.Source);
            Assert(TakeoverMediaPicker.Pick(2, true, "", "", inFolder).Source == "quota2.mp4",
                "the pick for quota 2 ignores the file once it exists, so only the rollover's fixed payload keeps quota 2 unchanged");
        }

        private static void ModeWithoutMediaSkipsQuotaSteps(Folder folder)
        {
            foreach (QuotaMode mode in Enum.GetValues(typeof(QuotaMode)))
            {
                bool usesMedia = mode.UsesQuotaDialogueAndMedia();
                var asked = new List<string>();

                TakeoverMediaPick own = PickWith(3, usesMedia, "own.mp4", null, new[] { "quota3.mp4" }, asked);
                TakeoverMediaPick dropIn = PickWith(3, usesMedia, "", null, new[] { "quota3.mp4" }, asked);
                if (mode == QuotaMode.Nothing)
                {
                    Assert(own.Step == TakeoverMediaPickStep.BuiltIn && dropIn.Step == TakeoverMediaPickStep.BuiltIn,
                        "a Nothing quota used its own media: " + own.Step + " and " + dropIn.Step);
                    Assert(!asked.Contains("quota3.mp4"), "the folder was asked for quota3.mp4 for a Nothing quota");
                }
                else
                {
                    Assert(own.Step == TakeoverMediaPickStep.QuotaSetting && own.Source == "own.mp4",
                        mode + " did not use its own Media setting: " + own.Step);
                    Assert(dropIn.Step == TakeoverMediaPickStep.QuotaDropIn && dropIn.Source == "quota3.mp4",
                        mode + " did not use its quota3.mp4: " + dropIn.Step);
                }
            }
        }
    }
}
