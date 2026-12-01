using System;
using Unity.Netcode;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCore.Diagnostics;
using Y4NGZCore.Modules.Quota;
using static Checks;

namespace PerformanceReportRegression
{
    internal static class QuotaYieldRows
    {
        private static readonly QuotaOwnership MathOnHost = QuotaMathOwnership.Decide(true, false);
        private static readonly QuotaOwnership QuotaOffHost = QuotaMathOwnership.Decide(false, false);
        private static readonly QuotaOwnership YieldHost = QuotaMathOwnership.Decide(true, true);

        internal static void Run()
        {
            DecidesMathAndReportFromTheSwitchAndTheProbe();
            ComparesOwnershipByBothFlags();
            RendersUnderYieldWithoutQuotaMath();
            RendersWithQuotaOffOnlyForANonQuotaReceiptUnderYieldToo();
            ClientNeverAsksBeforeTheHostReport();
            ClientFollowsTheHostWhenTheirProbesDisagree();
            ClientWritesTheHostQuotaOnlyWhenTheHostRanTheMath();
            LogsTheYieldNoticeOncePerProcess();
            ReadsTheMathByteOnlyAfterAConsumedReceiptsBlock();
            OlderHostPayloadMeansMathFollowsTheReportByte();
            OlderReaderStopsBeforeTheMathByte();
            ShowsTheYieldQuotaWithoutACountUp();
            MathOnLobbyReleasesADeathsOnlyHoldBelowThePenaltyThreshold();
        }

        private static void Expect(bool enabled, bool loaded, bool math, bool report, bool yielded)
        {
            QuotaOwnership o = QuotaMathOwnership.Decide(enabled, loaded);
            string at = "enabled=" + enabled + ", loaded=" + loaded;
            Check(o.MathOn == math, "[1955-S19] math is " + math + " for " + at);
            Check(o.ReportOn == report, "[1955-S19] report is " + report + " for " + at);
            Check(o.Yielded == yielded, "[1955-S19] yielded is " + yielded + " for " + at);
        }

        private static void DecidesMathAndReportFromTheSwitchAndTheProbe()
        {
            Expect(true, false, true, true, false);
            Expect(true, true, false, true, true);
            Expect(false, false, false, false, false);
            Expect(false, true, false, false, false);
        }

        private static void ComparesOwnershipByBothFlags()
        {
            QuotaOwnership[] all =
            {
                new QuotaOwnership(false, false), new QuotaOwnership(false, true),
                new QuotaOwnership(true, false), new QuotaOwnership(true, true),
            };
            for (int i = 0; i < all.Length; i++)
            {
                for (int j = 0; j < all.Length; j++)
                {
                    bool same = i == j;
                    Check(all[i].Equals(all[j]) == same, "[1955-S19] Equals is " + same + " for " + all[i] + " vs " + all[j]);
                    Check((all[i] == all[j]) == same, "[1955-S19] == is " + same + " for " + all[i] + " vs " + all[j]);
                    Check((all[i] != all[j]) == !same, "[1955-S19] != is " + !same + " for " + all[i] + " vs " + all[j]);
                    Check((all[i].GetHashCode() == all[j].GetHashCode()) || !same, "[1955-S19] equal values share a hash for " + all[i]);
                }
            }
            Check(default(QuotaOwnership) == new QuotaOwnership(false, false), "[1955-S19] default ownership has both parts off");
        }

        // While QuotaOverhaul owns the quota Contracted charges no crew-loss penalty: a contract or salvage round
        // renders whatever its receipts, and a round without either renders when anyone died, whatever penalty
        // amount the outcome carries.
        private static void RendersUnderYieldWithoutQuotaMath()
        {
            ContractEffectDirection reward = ContractEffectDirection.Reward;
            var credits = new ContractEffect(ContractEffectKind.Credits, 100d);
            var item = new ContractEffect(ContractEffectKind.NextLandingItem, 2d, "Shovel", "Shovel");
            var suppressed = new[]
            {
                ContractEffectReceipt.Suppressed(new ContractEffect(ContractEffectKind.QuotaPercent, 15d), reward),
                ContractEffectReceipt.Suppressed(
                    new ContractEffect(ContractEffectKind.QuotaFlat, 50d), ContractEffectDirection.Penalty),
            };
            foreach ((string what, ContractEffectReceipt[] receipts) in new[]
            {
                ("null receipts", (ContractEffectReceipt[])null),
                ("empty receipts", Array.Empty<ContractEffectReceipt>()),
                ("suppressed quota-only receipts", suppressed),
                ("applied credits", new[] { ContractEffectReceipt.Applied(credits, reward, 70d) }),
                ("owed credits", new[] { ContractEffectReceipt.Owed(credits, reward) }),
                ("an owed item beside a suppressed quota effect", new[] { suppressed[0], ContractEffectReceipt.Owed(item, reward) }),
            })
            {
                foreach (bool salvage in new[] { false, true })
                foreach (bool hazard in new[] { false, true })
                foreach (int penalty in new[] { -1, 0, 50 })
                foreach (int dead in new[] { 0, 2 })
                {
                    string at = $"{what}, salvage={salvage}, hazard={hazard}, penalty={penalty}, dead={dead}";
                    Check(ContractEffectDisplay.ShouldRenderPerformanceReport(YieldHost, true, salvage, hazard, penalty, dead, receipts),
                        $"[1955-S19] Under yield a contract round must render for {at}.");
                    bool expected = salvage || hazard || dead > 0;
                    Check(ContractEffectDisplay.ShouldRenderPerformanceReport(YieldHost, false, salvage, hazard, penalty, dead, receipts) == expected,
                        $"[1955-S19] Under yield a round without a contract must render={expected} for {at}.");
                }
            }
        }

        // The yield twin of the Quota-off receipts rule: with the report on, a contract round renders whatever its
        // receipts carry, quota effects suppressed or none at all, and a non-quota receipt alone never brings back a
        // round without a contract, salvage, hazard pay or deaths.
        private static void RendersWithQuotaOffOnlyForANonQuotaReceiptUnderYieldToo()
        {
            const ContractEffectDirection reward = ContractEffectDirection.Reward;
            const ContractEffectDirection penalty = ContractEffectDirection.Penalty;
            var credits = new ContractEffect(ContractEffectKind.Credits, 100d);
            var shovel = new ContractEffect(ContractEffectKind.NextLandingItem, 2d, "Shovel", "Shovel");
            ContractEffectReceipt[] suppressedOnly =
            {
                ContractEffectReceipt.Suppressed(new ContractEffect(ContractEffectKind.QuotaPercent, 15d), reward),
                ContractEffectReceipt.Suppressed(new ContractEffect(ContractEffectKind.QuotaFlat, 50d), reward),
            };

            foreach ((string what, ContractEffectReceipt receipt) in new[]
            {
                ("an applied credit reward", ContractEffectReceipt.Applied(credits, reward, 100d)),
                ("an owed credit penalty", ContractEffectReceipt.Owed(credits, penalty)),
                ("an owed next-landing item", ContractEffectReceipt.Owed(shovel, reward)),
                ("a refused next-landing item", ContractEffectReceipt.Rejected(shovel, reward)),
                ("an applied ship upgrade",
                    ContractEffectReceipt.Applied(new ContractEffect(ContractEffectKind.ShipUpgrade, 1d, "WiderShip", "Wider Ship"), reward, 1d)),
            })
            {
                Check(ContractEffectDisplay.ShouldRenderPerformanceReport(
                        YieldHost, true, false, false, 0, 0, new[] { suppressedOnly[0], receipt }),
                    $"[1955-S19] Under yield a contract round carrying {what} must render the report.");
                Check(!ContractEffectDisplay.ShouldRenderPerformanceReport(
                        YieldHost, false, false, false, 0, 0, new[] { receipt }),
                    $"[1955-S19] Under yield a round without a contract, salvage, hazard pay or deaths must not render, even with {what}.");
            }

            Check(ContractEffectDisplay.ShouldRenderPerformanceReport(YieldHost, true, false, false, 0, 0, suppressedOnly),
                "[1955-S19] Under yield a contract round whose only receipts are suppressed quota effects must render the report.");
            Check(ContractEffectDisplay.ShouldRenderPerformanceReport(YieldHost, true, false, false, 0, 0, Array.Empty<ContractEffectReceipt>())
                  && ContractEffectDisplay.ShouldRenderPerformanceReport(YieldHost, true, false, false, 0, 0, null),
                "[1955-S19] Under yield a contract round without receipts must render the report.");
        }

        // A client stamps its outcome without asking its own config or probe; only a host capture asks.
        private static void ClientNeverAsksBeforeTheHostReport()
        {
            int asked = 0;
            Func<QuotaOwnership> counting = () =>
            {
                asked++;
                return YieldHost;
            };

            Check(QuotaMathOwnership.AwaitingHost == new QuotaOwnership(mathOn: false, reportOn: true),
                "[1955-S19] A client awaiting the host's report has the report on and the math off.");
            Check(QuotaMathOwnership.AtCapture(false, counting) == QuotaMathOwnership.AwaitingHost && asked == 0,
                $"[1955-S19] A client capture must stamp AwaitingHost without asking (asked {asked} times).");
            Check(QuotaMathOwnership.AtCapture(true, counting) == YieldHost && asked == 1,
                $"[1955-S19] A host capture must ask once and stamp its answer (asked {asked} times).");
        }

        // A host and a client whose QuotaOverhaul probes disagree: the client ends with the host's verdict once the
        // host's report is merged, and its XP hold follows the widest verdict before that and the host's after.
        private static void ClientFollowsTheHostWhenTheirProbesDisagree()
        {
            foreach ((bool hostLoaded, bool clientLoaded) in new[] { (true, false), (false, true) })
            {
                QuotaOwnership host = QuotaMathOwnership.Decide(true, hostLoaded);
                string at = $"host loaded={hostLoaded}, client loaded={clientLoaded}";
                int asked = 0;
                QuotaOwnership pending = QuotaMathOwnership.AtCapture(false, () =>
                {
                    asked++;
                    return QuotaMathOwnership.Decide(true, clientLoaded);
                });
                Check(pending == QuotaMathOwnership.AwaitingHost && asked == 0,
                    $"[1955-S19] Before the host's report the client holds AwaitingHost without asking its own probe ({at}).");

                foreach (bool contract in new[] { false, true })
                {
                    QuotaRoundEndReport sent = DeathsWithoutPenaltyReport(contract);
                    ContractEffectDisplay.CopyEffectsToReport(ref sent, host, sent.Receipts);
                    QuotaRoundEndReport decoded = Program.RoundTrip(sent);
                    ContractEffectDisplay.CopyEffectsFromReport(decoded, out QuotaOwnership merged, out ContractEffectReceipt[] receipts);
                    string round = $"{at}, contract={contract}";
                    Check(merged == host, $"[1955-S19] After the merge the client's verdict must be the host's {host}, got {merged} ({round}).");

                    bool before = Renders(pending, decoded, receipts);
                    bool after = Renders(merged, decoded, receipts);
                    Check(before == Renders(QuotaMathOwnership.AwaitingHost, decoded, receipts) && before,
                        $"[1955-S19] Before the host's report the XP hold must start ({round}).");
                    Check(after == Renders(host, sent, sent.Receipts),
                        $"[1955-S19] After the merge the XP hold verdict must be the host's ({round}).");
                    Check(after == (contract || !host.MathOn),
                        $"[1955-S19] After the merge a {(contract ? "contract" : "deaths-only")} round must render={contract || !host.MathOn} ({round}).");
                }
            }
        }

        // The client writes the host's revised quota only when the host ran Contracted's quota math; a host without
        // the math byte never yields, so its report byte decides.
        private static void ClientWritesTheHostQuotaOnlyWhenTheHostRanTheMath()
        {
            foreach (bool reportOn in new[] { true, false })
            {
                QuotaRoundEndReport sent = Program.SampleRoundEndReport(flags: true);
                sent.Ownership = new QuotaOwnership(mathOn: false, reportOn: reportOn);
                byte[] full = Program.WriteRoundEndReport(sent);
                QuotaRoundEndReport older = Program.ReadRoundEndReport(full, full.Length - 1);
                Check(QuotaMathOwnership.ClientAppliesHostQuota(older.Ownership) == reportOn,
                    $"[1955-S19] A host report without the math byte and report byte {(reportOn ? 1 : 0)} must {(reportOn ? "" : "not ")}write the quota.");
            }
        }

        // One Info line per game process, on the first yielded verdict; a verdict that does not yield never spends
        // the key, and a round boundary does not re-arm it.
        private static void LogsTheYieldNoticeOncePerProcess()
        {
            LogGate.ResetForTests();
            Check(QuotaMathOwnership.ShouldLogYield(YieldHost), "[1955-S19] The first yielded verdict logs the notice.");
            Check(!QuotaMathOwnership.ShouldLogYield(YieldHost), "[1955-S19] A second yielded verdict does not log it again.");
            LogGate.ClearRound();
            Check(!QuotaMathOwnership.ShouldLogYield(YieldHost), "[1955-S19] A round boundary does not re-arm the notice.");

            LogGate.ResetForTests();
            Check(!QuotaMathOwnership.ShouldLogYield(MathOnHost) && !QuotaMathOwnership.ShouldLogYield(QuotaOffHost),
                "[1955-S19] A verdict that does not yield logs no notice.");
            Check(QuotaMathOwnership.ShouldLogYield(YieldHost),
                "[1955-S19] A verdict that does not yield must not spend the notice's key.");
            LogGate.ResetForTests();
        }

        // The math byte follows the receipts block, so it is read only after a block the reader consumed whole: a
        // block cut short or declared past MaxReceiptBlockLength leaves the reader inside it, and a payload that ends
        // before the block's length has no block at all; the math then follows the report byte. A consumed block
        // this build cannot decode still lets the byte be read.
        private static void ReadsTheMathByteOnlyAfterAConsumedReceiptsBlock()
        {
            QuotaRoundEndReport sent = Program.SampleRoundEndReport(flags: true);
            sent.Ownership = YieldHost;
            sent.Receipts = null;
            byte[] prefix = Program.ReceiptsTailPrefix(sent);
            QuotaOwnership fallback = QuotaMathOwnership.FromOlderHost(reportOn: true);
            byte[] credits = Program.HandReceipt(kind: 2, direction: 1, status: 0, plannedHundredths: 27500, appliedHundredths: 12000, "");
            byte[] block = Program.HandBlock(1, credits);

            QuotaRoundEndReport whole = ReadAll(WithMathByte(Program.WithReceiptsBlock(prefix, block, block.Length), 0));
            Check(whole.Receipts.Length == 1 && whole.Ownership == YieldHost,
                $"[1955-S19] After a consumed block the math byte is read (got {whole.Ownership}, {whole.Receipts.Length} receipts).");

            byte[] unknown = Program.HandBlock(1, Program.HandReceipt(6, 0, 0, 100, 100, ""));
            QuotaRoundEndReport undecoded = ReadAll(WithMathByte(Program.WithReceiptsBlock(prefix, unknown, unknown.Length), 0));
            Check(undecoded.Receipts.Length == 0 && undecoded.Ownership == YieldHost,
                $"[1955-S19] After a consumed block this build cannot decode the math byte is still read (got {undecoded.Ownership}).");

            // Report byte 0 makes the fallback (math off, report off); a reader that misread the block's count byte
            // (1) as the math byte would answer math on.
            QuotaRoundEndReport offSent = sent;
            offSent.Ownership = QuotaOffHost;
            byte[] offPrefix = Program.ReceiptsTailPrefix(offSent);
            QuotaOwnership offFallback = QuotaMathOwnership.Decide(false, false);

            QuotaRoundEndReport cut = ReadAll(WithMathByte(Program.WithReceiptsBlock(offPrefix, block, block.Length + 2), 0));
            Check(cut.Receipts.Length == 0 && cut.Ownership == offFallback,
                $"[1955-S19] A block cut short leaves the math following the report byte (got {cut.Ownership}).");

            var oversized = new byte[QuotaRoundEndReportCodec.MaxReceiptBlockLength + 1];
            Array.Copy(block, oversized, block.Length);
            QuotaRoundEndReport tooLong = ReadAll(WithMathByte(Program.WithReceiptsBlock(offPrefix, oversized, oversized.Length), 0));
            Check(tooLong.Receipts.Length == 0 && tooLong.Ownership == offFallback,
                $"[1955-S19] A block declared past MaxReceiptBlockLength leaves the math following the report byte (got {tooLong.Ownership}).");

            foreach (int extra in new[] { 0, 1 })
            {
                var noLength = new byte[prefix.Length + extra];
                Array.Copy(prefix, noLength, prefix.Length);
                QuotaRoundEndReport early = ReadAll(noLength);
                Check(early.Receipts.Length == 0 && early.Ownership == fallback,
                    $"[1955-S19] A payload ending {extra} byte(s) into the receipts length leaves the math following the report byte (got {early.Ownership}).");
            }
        }

        // A host without the math byte never yields: whatever its report byte says, the math says too, and every
        // other field reads as sent.
        private static void OlderHostPayloadMeansMathFollowsTheReportByte()
        {
            foreach (QuotaOwnership host in new[] { YieldHost, MathOnHost, QuotaOffHost })
            {
                QuotaRoundEndReport sent = Program.SampleRoundEndReport(flags: true);
                sent.Ownership = host;
                byte[] full = Program.WriteRoundEndReport(sent);
                QuotaRoundEndReport expected = sent;
                expected.Ownership = new QuotaOwnership(mathOn: host.ReportOn, reportOn: host.ReportOn);
                Program.AssertSameRoundEndReport(expected, Program.ReadRoundEndReport(full, full.Length - 1),
                    $"[1955-S19] A host report without the math byte (report byte {(host.ReportOn ? 1 : 0)})");
            }
        }

        // A reader without the math byte stops at the end of the receipts block: a yielding host's report keeps its
        // report byte (on) and its receipts there, and the math byte is the one byte after them.
        private static void OlderReaderStopsBeforeTheMathByte()
        {
            QuotaRoundEndReport sent = Program.SampleRoundEndReport(flags: true);
            sent.Ownership = YieldHost;
            byte[] full = Program.WriteRoundEndReport(sent);
            Check(full[full.Length - 1] == 0, "[1955-S19] A yielding host writes the math byte last, as 0.");
            Check(full[Program.ReceiptsTailPrefix(sent).Length - 4] == 1,
                "[1955-S19] A yielding host writes the report byte in its old place, as 1.");

            var olderView = new byte[full.Length - 1];
            Array.Copy(full, olderView, olderView.Length);
            var reader = new FastBufferReader(olderView);
            QuotaRoundEndReport older = QuotaRoundEndReportCodec.Read(ref reader);
            Check(reader.Position == olderView.Length,
                $"[1955-S19] Everything before the math byte is the older layout, read to its end ({reader.Position} of {olderView.Length} bytes).");
            QuotaRoundEndReport expected = sent;
            expected.Ownership = QuotaMathOwnership.FromOlderHost(reportOn: true);
            Program.AssertSameRoundEndReport(expected, older,
                "[1955-S19] A yielding host's report read without its math byte (report on, receipts intact)");
        }

        // Under yield the QUOTA cell starts and ends at the one quota read at round end, so it never counts up.
        private static void ShowsTheYieldQuotaWithoutACountUp()
        {
            ContractPerformanceReportBox cell = PerformanceReportCells.Quota(500, 500);
            Check(cell.StartAmount == 500 && cell.Amount == 500 && !cell.Animate,
                $"[1955-S19] The yield QUOTA cell shows $500 without a count-up (start {cell.StartAmount}, amount {cell.Amount}, animate {cell.Animate}).");
        }

        // A client's hold starts on AwaitingHost for a round without a contract where crew died below the penalty
        // threshold; the merged math-on host verdict does not render it, so the skip branch releases the hold.
        private static void MathOnLobbyReleasesADeathsOnlyHoldBelowThePenaltyThreshold()
        {
            ContractEffectReceipt[] none = Array.Empty<ContractEffectReceipt>();
            Check(ContractEffectDisplay.ShouldRenderPerformanceReport(QuotaMathOwnership.AwaitingHost, false, false, false, 0, 2, none),
                "[1955-S19] Awaiting the host, a deaths-only round starts the XP hold.");
            Check(!ContractEffectDisplay.ShouldRenderPerformanceReport(MathOnHost, false, false, false, 0, 2, none),
                "[1955-S19] Merged with a math-on host and no crew-loss penalty, a deaths-only round does not render.");
        }

        // A round where two of four died and no crew-loss penalty was charged, with or without a contract.
        private static QuotaRoundEndReport DeathsWithoutPenaltyReport(bool contract)
        {
            return new QuotaRoundEndReport
            {
                HasContract = contract,
                ContractType = contract ? 7 : 0,
                Completed = contract,
                QuotaBeforeModifiers = 500,
                NewQuota = 500,
                RevisedQuota = 500,
                CrewLossCaptured = true,
                CrewLossPlayersDead = 2,
                CrewLossPlayerCount = 4,
                Receipts = Array.Empty<ContractEffectReceipt>(),
            };
        }

        // The client's render verdict for a round without salvage, as RS asks it.
        private static bool Renders(QuotaOwnership ownership, in QuotaRoundEndReport report, ContractEffectReceipt[] receipts) =>
            ContractEffectDisplay.ShouldRenderPerformanceReport(
                ownership, report.HasContract, false, report.HazardPayApplied,
                report.CrewLossPenaltyAmount, report.CrewLossPlayersDead, receipts);

        private static byte[] WithMathByte(byte[] payload, byte math)
        {
            var bytes = new byte[payload.Length + 1];
            Array.Copy(payload, bytes, payload.Length);
            bytes[payload.Length] = math;
            return bytes;
        }

        private static QuotaRoundEndReport ReadAll(byte[] payload) => Program.ReadRoundEndReport(payload, payload.Length);
    }
}
