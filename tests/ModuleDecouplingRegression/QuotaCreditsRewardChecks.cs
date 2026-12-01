using System;
using System.Collections.Generic;
using Y4NGZCore.Modules;
using Y4NGZCore.Modules.Quota;
using LedgerOutcome = Y4NGZCompany.Core.QuotaRewardOutcome;
using QuotaRewardLedger = Y4NGZCompany.Core.QuotaRewardLedger;
using QuotaRewardPass = Y4NGZCompany.Core.QuotaRewardPass;
using QuotaRewardPayability = Y4NGZCompany.Core.QuotaRewardPayability;
using QuotaRewardSpec = Y4NGZCompany.Core.QuotaRewardSpec;

namespace ModuleDecouplingRegression
{
    internal static class QuotaCreditsRewardChecks
    {
        internal static void Run(Action<bool, string> assert)
        {
            MissingTerminalRemainsOwedAndRetriesAfterRecovery(assert);
            AbsentProviderRegistrationPaysTheOwedAction(assert);
            FailedWriteRemainsOwedUntilSuccessfulRetry(assert);
            LegacyPaidCreditsAreNotOffered(assert);
            LegacyDeferredCreditsArePaidOnce(assert);
            DuplicateOffersResetWithSessionGeneration(assert);
            NoHeadroomKeepsCreditsOwedUntilSpending(assert);
            Reset();
        }

        private static void MissingTerminalRemainsOwedAndRetriesAfterRecovery(Action<bool, string> assert)
        {
            Reset();
            var purse = new CreditPurse { Available = false, Balance = 100 };
            QuotaRewardBroker.RegisterProvider(new QuotaCreditsRewardProvider(purse));
            // Core registers before Monitor subscribes. Terminal recovery is not another
            // registration event, so the ordinary deferred retry must finish the payment.
            int registrations = 0;
            QuotaRewardBroker.RewardProviderAvailable += _ => registrations++;
            var ledger = new HashSet<string>(StringComparer.Ordinal);
            LedgerOutcome first = QuotaRewardLedger.ApplyBrokered(
                ledger, 3, "credits", QuotaRewardKinds.Credits, 125f,
                out bool firstReplay, out QuotaRewardResult firstResult, out bool firstChanged);
            assert(first == LedgerOutcome.Deferred && firstResult == QuotaRewardResult.Deferred && !firstReplay,
                "A missing Terminal must defer the first credit offer.");
            assert(firstChanged && ledger.Contains("q3:credits:deferred") && !ledger.Contains("q3:credits"),
                "A missing Terminal must persist the owed marker, never the paid marker.");
            assert(purse.Balance == 100 && purse.WriteAttempts == 0,
                "An unavailable purse must not receive a credit write.");

            QuotaRewardLedger.ApplyBrokered(
                ledger, 3, "credits", QuotaRewardKinds.Credits, 125f, out _, out _, out bool stillChanged);
            assert(!stillChanged, "A still-missing Terminal must not dirty the ledger on every retry.");
            purse.Available = true;
            bool shouldRetry = QuotaRewardPass.RetryTarget(
                true, false, ledger, new[] { new QuotaRewardSpec(3, 125, 0f, 0, null, null) }, 3,
                QuotaRewardPayability.Current()) == "q3:credits";
            assert(shouldRetry, "Owed credits must retry even when optional-reward retries are disabled.");
            if (shouldRetry)
            {
                LedgerOutcome retry = QuotaRewardLedger.ApplyBrokered(
                    ledger, 3, "credits", QuotaRewardKinds.Credits, 125f,
                    out bool replay, out _, out bool changed);
                assert(retry == LedgerOutcome.Granted && replay && changed,
                    "Terminal recovery must grant the owed credit action as a replay.");
            }
            assert(purse.Balance == 225 && purse.WriteAttempts == 1 && registrations == 0,
                "Terminal recovery must pay exactly once without another provider registration.");
            assert(ledger.Contains("q3:credits") && !ledger.Contains("q3:credits:deferred"),
                "Successful delivery must replace the owed credit marker with the original paid id.");
            LedgerOutcome repeated = QuotaRewardLedger.ApplyBrokered(
                ledger, 3, "credits", QuotaRewardKinds.Credits, 125f, out _, out _, out bool repeatChanged);
            assert(repeated == LedgerOutcome.AlreadyPaid && !repeatChanged && purse.Balance == 225 && purse.WriteAttempts == 1,
                "Later reward passes must not pay an already-paid credit action again.");
        }

        private static void AbsentProviderRegistrationPaysTheOwedAction(Action<bool, string> assert)
        {
            Reset();
            var ledger = new HashSet<string>(StringComparer.Ordinal);
            LedgerOutcome first = QuotaRewardLedger.ApplyBrokered(
                ledger, 2, "credits", QuotaRewardKinds.Credits, 75f, out _, out _, out _);
            assert(first == LedgerOutcome.Deferred && ledger.Contains("q2:credits:deferred") && !ledger.Contains("q2:credits"),
                "An absent credits provider must leave the original action owed.");

            LedgerOutcome replayOutcome = LedgerOutcome.NotConfigured;
            bool wasReplay = false;
            QuotaRewardBroker.RewardProviderAvailable += kind =>
            {
                if (kind == QuotaRewardKinds.Credits)
                    replayOutcome = QuotaRewardLedger.ApplyBrokered(
                        ledger, 2, "credits", QuotaRewardKinds.Credits, 75f, out wasReplay, out _, out _);
            };
            var purse = new CreditPurse { Balance = 20 };
            QuotaRewardBroker.RegisterProvider(new QuotaCreditsRewardProvider(purse));
            assert(replayOutcome == LedgerOutcome.Granted && wasReplay && purse.Balance == 95 && purse.WriteAttempts == 1,
                "Provider registration must make the owed credit action payable on its replay pass.");
            assert(ledger.Contains("q2:credits") && !ledger.Contains("q2:credits:deferred"),
                "Registration replay must consume only the delivered credit action.");
        }

        private static void FailedWriteRemainsOwedUntilSuccessfulRetry(Action<bool, string> assert)
        {
            Reset();
            var purse = new CreditPurse { Balance = 50, FailWrites = true };
            QuotaRewardBroker.RegisterProvider(new QuotaCreditsRewardProvider(purse));
            var ledger = new HashSet<string>(StringComparer.Ordinal);
            LedgerOutcome first = QuotaRewardLedger.ApplyBrokered(
                ledger, 4, "credits", QuotaRewardKinds.Credits, 25f, out _, out QuotaRewardResult result, out _);
            assert(first == LedgerOutcome.Deferred && result == QuotaRewardResult.Deferred && purse.Balance == 50,
                "A failed purse write must not report a delivered reward or change the balance.");
            assert(ledger.Contains("q4:credits:deferred") && !ledger.Contains("q4:credits") && purse.WriteAttempts == 1,
                "A failed write must keep the credit action owed.");

            purse.FailWrites = false;
            LedgerOutcome retry = QuotaRewardLedger.ApplyBrokered(
                ledger, 4, "credits", QuotaRewardKinds.Credits, 25f, out _, out _, out _);
            assert(retry == LedgerOutcome.Granted && purse.Balance == 75 && purse.WriteAttempts == 2,
                "The provider must not remember a failed write as paid and suppress its successful retry.");
            assert(ledger.Contains("q4:credits") && !ledger.Contains("q4:credits:deferred"),
                "Only the successful retry may consume the credit action.");
        }

        private static void LegacyPaidCreditsAreNotOffered(Action<bool, string> assert)
        {
            Reset();
            var purse = new CreditPurse { Balance = 400 };
            QuotaRewardBroker.RegisterProvider(new QuotaCreditsRewardProvider(purse));
            var ledger = new HashSet<string>(StringComparer.Ordinal) { "q3:credits" };
            LedgerOutcome outcome = QuotaRewardLedger.ApplyBrokered(
                ledger, 3, "credits", QuotaRewardKinds.Credits, 25f, out _, out _, out bool changed);
            assert(outcome == LedgerOutcome.AlreadyPaid && !changed && ledger.SetEquals(new[] { "q3:credits" }),
                "The broker cutover must recognize an old paid credit id without rewriting its ledger.");
            assert(purse.Balance == 400 && purse.ReadAttempts == 0 && purse.WriteAttempts == 0,
                "An old paid credit id must never reach the purse, even with a fresh provider.");
        }

        private static void LegacyDeferredCreditsArePaidOnce(Action<bool, string> assert)
        {
            Reset();
            var purse = new CreditPurse { Balance = 400 };
            QuotaRewardBroker.RegisterProvider(new QuotaCreditsRewardProvider(purse));
            var ledger = new HashSet<string>(StringComparer.Ordinal) { "q3:credits:deferred" };
            LedgerOutcome outcome = QuotaRewardLedger.ApplyBrokered(
                ledger, 3, "credits", QuotaRewardKinds.Credits, 25f,
                out bool replay, out _, out bool changed);
            assert(outcome == LedgerOutcome.Granted && replay && changed && ledger.SetEquals(new[] { "q3:credits" }),
                "An old deferred credit id must replay into the same paid id, not a new broker-specific id.");
            LedgerOutcome repeated = QuotaRewardLedger.ApplyBrokered(
                ledger, 3, "credits", QuotaRewardKinds.Credits, 25f, out _, out _, out _);
            assert(repeated == LedgerOutcome.AlreadyPaid && purse.Balance == 425 && purse.WriteAttempts == 1,
                "A migrated deferred credit action must pay exactly once.");
        }

        private static void DuplicateOffersResetWithSessionGeneration(Action<bool, string> assert)
        {
            Reset();
            var purse = new CreditPurse { Balance = 10 };
            QuotaRewardBroker.RegisterProvider(new QuotaCreditsRewardProvider(purse));
            var ledger = new HashSet<string>(StringComparer.Ordinal);
            LedgerOutcome first = QuotaRewardLedger.ApplyBrokered(
                ledger, 1, "credits", QuotaRewardKinds.Credits, 40f, out _, out _, out _);
            QuotaRewardResult duplicate = QuotaRewardBroker.Offer(
                new QuotaRewardGrant(QuotaRewardKinds.Credits, "q1:credits", 1, 40d, true));
            assert(first == LedgerOutcome.Granted && duplicate == QuotaRewardResult.Granted && purse.Balance == 50 && purse.WriteAttempts == 1,
                "A duplicate broker offer in one session must acknowledge delivery without a second credit write.");

            purse.SessionGeneration++;
            var nextRunLedger = new HashSet<string>(StringComparer.Ordinal);
            LedgerOutcome nextRun = QuotaRewardLedger.ApplyBrokered(
                nextRunLedger, 1, "credits", QuotaRewardKinds.Credits, 40f, out _, out _, out _);
            assert(nextRun == LedgerOutcome.Granted && nextRunLedger.Contains("q1:credits") && purse.Balance == 90 && purse.WriteAttempts == 2,
                "A fresh run must be able to pay q1:credits again after the purse session generation changes.");
        }

        private static void NoHeadroomKeepsCreditsOwedUntilSpending(Action<bool, string> assert)
        {
            Reset();
            var purse = new CreditPurse { Balance = int.MaxValue };
            QuotaRewardBroker.RegisterProvider(new QuotaCreditsRewardProvider(purse));
            var ledger = new HashSet<string>(StringComparer.Ordinal);
            LedgerOutcome first = QuotaRewardLedger.ApplyBrokered(
                ledger, 5, "credits", QuotaRewardKinds.Credits, 100f, out _, out QuotaRewardResult result, out _);
            assert(first == LedgerOutcome.Deferred && result == QuotaRewardResult.NoHeadroom && purse.WriteAttempts == 0,
                "A capped credit purse must report NoHeadroom without writing or consuming the reward.");
            assert(ledger.Contains("q5:credits:deferred") && !ledger.Contains("q5:credits"),
                "NoHeadroom must leave credits owed, just like fuel.");

            purse.Balance -= 100;
            LedgerOutcome retry = QuotaRewardLedger.ApplyBrokered(
                ledger, 5, "credits", QuotaRewardKinds.Credits, 100f, out _, out _, out _);
            assert(retry == LedgerOutcome.Granted && purse.Balance == int.MaxValue && purse.WriteAttempts == 1,
                "Spending credits must make the deferred grant payable without overflow or a lost reward.");
            assert(ledger.Contains("q5:credits") && !ledger.Contains("q5:credits:deferred"),
                "The first payment with headroom must consume the owed credit action.");
        }

        private static void Reset()
        {
            ModuleCapabilityRegistry.ResetForTests();
            QuotaRewardBroker.ResetForTests();
            ModuleDiagnostics.ResetForTests();
        }

        private sealed class CreditPurse : IQuotaCreditPurse
        {
            public int SessionGeneration { get; set; }
            public bool Available { get; set; } = true;
            public bool FailWrites { get; set; }
            public int Balance { get; set; }
            public int ReadAttempts { get; private set; }
            public int WriteAttempts { get; private set; }

            public bool TryGetBalance(out int credits)
            {
                ReadAttempts++;
                credits = Balance;
                return Available;
            }

            public bool TrySetBalance(int credits)
            {
                WriteAttempts++;
                if (!Available || FailWrites) return false;
                Balance = credits;
                return true;
            }
        }
    }
}
