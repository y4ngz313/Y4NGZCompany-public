using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCore.Modules.Quota;

namespace Y4NGZCompany.Tests.ContractEffectPipelineRegression
{
    /// <summary>
    /// The xp reward kind settled on the fake host (paid once per entry, refused when Upgrades cannot pay, never owed),
    /// the reflection bridge that asks Y4NGZUpgrades whether it can pay, bound to stand-in API types, and the bridge's
    /// pay rule the runtime host applies, for the settle that may pay and the one that may not.
    /// </summary>
    internal static class RewardXpRows
    {
        private const string Prefix = "ce:9:r:00c0ffee";

        internal static void Run(Action<string, Action> row, Action<bool, string> check)
        {
            row("[1955-S9-P1] a reward xp effect is paid once under its action id and reads +250 XP", () =>
            {
                var host = new FakeEffectHost();
                ContractEffectApplication app = new ContractEffectSettlement().Settle(Reward(Xp(250)), true, Prefix, host);
                check(host.XpAwards.Count == 1 && host.XpAwards[0].Key == Prefix + ":0" && host.XpAwards[0].Value == 250,
                    $"Expected one award of 250 under {Prefix}:0, got {host.XpAwards.Count}.");
                check(app.Receipts.Length == 1 && app.Receipts[0].Status == ContractEffectStatus.Applied
                      && app.Receipts[0].AppliedAmount == 250d && ContractEffectText.Format(app.Receipts[0]) == "+250 XP",
                    "The receipt must read Applied +250 XP.");
                check(app.Owed.Length == 0 && host.Offers.Count == 0 && host.QuotaSets.Count == 0 && host.Debits.Count == 0,
                    "Reward XP is neither owed, a broker offer, a quota move nor a debit.");
            });

            row("[1955-S9-P2] reward xp the host cannot pay is refused, reads +250 XP (REFUSED) and is never owed", () =>
            {
                var host = new FakeEffectHost { RewardXpPayer = (_, _) => false };
                ContractEffectApplication app = ContractEffectPipeline.Apply(Reward(Xp(250)), true, Prefix, host);
                check(app.Receipts.Length == 1 && app.Receipts[0].Status == ContractEffectStatus.Rejected
                      && ContractEffectText.Format(app.Receipts[0]) == "+250 XP (REFUSED)",
                    $"The receipt must read +250 XP (REFUSED), not {ContractEffectText.Format(app.Receipts[0])}.");
                check(app.Owed.Length == 0 && host.XpAwards.Count == 0, "A refused xp reward must not be owed or recorded.");
            });

            row("[1955-S9-P3] a penalty xp effect is refused without asking the host", () =>
            {
                var host = new FakeEffectHost();
                ContractEffectApplication app = ContractEffectPipeline.Apply(Penalty(Xp(250)), true, Prefix, host);
                check(app.Receipts.Length == 1 && app.Receipts[0].Status == ContractEffectStatus.Rejected && app.Owed.Length == 0,
                    "A penalty xp effect must be refused and never owed.");
                check(host.XpAwards.Count == 0, "A penalty xp effect must never reach the host's XP payer.");
            });

            row("[1955-S9-P4] xp is never owed: IsOwable refuses it, Add refuses it and a saved entry is dropped on decode", () =>
            {
                check(!ContractEffectLedger.IsOwable(ContractEffectDirection.Reward, Xp(250))
                      && !ContractEffectLedger.IsOwable(ContractEffectDirection.Penalty, Xp(250)),
                    "IsOwable must refuse xp in either direction.");
                var ledger = new ContractEffectLedger();
                check(ledger.Add(new ContractEffectLedgerEntry("X", ContractEffectDirection.Reward, Xp(250), 1))
                      == ContractEffectLedgerAdd.NotOwable && ledger.Count == 0,
                    "Add must refuse an xp entry as NotOwable.");

                var decoded = new ContractEffectLedger();
                check(decoded.TryDecode(ContractEffectLedger.EncodingVersion + ";id1,r,xp,300,,,1;id2,r,credits,5,,,1")
                      && decoded.DroppedOnDecode == 1 && decoded.Count == 1 && decoded.Contains("id2") && !decoded.Contains("id1"),
                    $"A saved xp entry must be dropped and counted; got {decoded.Count} kept, {decoded.DroppedOnDecode} dropped.");
            });

            row("[1955-S9-P5] D=xp:300;S=xp:300 pays 300 for both tiers", () =>
            {
                var warnings = new List<string>();
                ContractEffectTable table = ContractEffectConfig.Parse("D=xp:300;S=xp:300", ContractEffectDirection.Reward, warnings);
                check(warnings.Count == 0, "The list must parse without a warning: " + string.Join(" / ", warnings));
                foreach (char tier in new[] { 'D', 'S' })
                {
                    var host = new FakeEffectHost();
                    ContractEffectApplication app = new ContractEffectSettlement().Settle(
                        table.Get(tier).Plan(0), true, Prefix, host);
                    check(host.XpAwards.Count == 1 && host.XpAwards[0].Value == 300 && app.Receipts.Length == 1
                          && ContractEffectText.Format(app.Receipts[0]) == "+300 XP",
                        $"Tier {tier} must pay one award of 300 and read +300 XP.");
                }
            });

            row("[1955-S9-P6] two xp entries in one package are two awards under distinct action ids, both paid", () =>
            {
                var host = new FakeEffectHost();
                ContractEffectApplication app = ContractEffectPipeline.Apply(Reward(Xp(100), Xp(200)), true, Prefix, host);
                check(host.XpAwards.Count == 2
                      && host.XpAwards[0].Key == Prefix + ":0" && host.XpAwards[0].Value == 100
                      && host.XpAwards[1].Key == Prefix + ":1" && host.XpAwards[1].Value == 200,
                    $"Expected awards 100 at :0 and 200 at :1, got {host.XpAwards.Count}.");
                check(app.Receipts.Length == 2 && app.Receipts[0].IsApplied && app.Receipts[1].IsApplied,
                    "Both receipts must read Applied.");
            });

            row("[1955-S9-P7] the bridge names the Upgrades API by the agreed literals", () =>
            {
                check(ContractRewardXpBridge.ApiTypeName == "Y4NGZUpgrades.ProgressionApi"
                      && ContractRewardXpBridge.VersionFieldName == "ContractRewardXpVersion"
                      && ContractRewardXpBridge.CanAwardMethodName == "CanAwardContractRewardXp"
                      && ContractRewardXpBridge.Version == 1,
                    "A bridge name or version drifted from the shared contract.");
            });

            row("[1955-S9-P8] a right-shaped API binds and answers what it returns", () =>
            {
                var bridge = new ContractRewardXpBridge(() => typeof(RightShape),
                    member => check(false, "A right shape must not report a shape change: " + member),
                    ex => check(false, "A right shape must not throw: " + ex.Message));
                RightShape.Answer = true;
                check(bridge.CanPay(), "The bridge must answer true while the API does.");
                RightShape.Answer = false;
                check(!bridge.CanPay(), "The bridge must answer false while the API does.");
                RightShape.Answer = true;
                check(bridge.CanPay(), "The bridge must ask again on every call.");
            });

            row("[1955-S9-P9] a wrong version or a method returning int answers false twice with one shape warning", () =>
            {
                foreach ((Type type, string expected) in new[]
                {
                    (typeof(VersionTwo), "public const int Y4NGZUpgrades.ProgressionApi.ContractRewardXpVersion = 1"),
                    (typeof(IntMethod), "public static bool Y4NGZUpgrades.ProgressionApi.CanAwardContractRewardXp()")
                })
                {
                    var warned = new List<string>();
                    var bridge = new ContractRewardXpBridge(() => type, warned.Add, ex => check(false, "Unexpected throw: " + ex.Message));
                    check(!bridge.CanPay() && !bridge.CanPay(), type.Name + ": a wrong shape must answer false.");
                    check(warned.Count == 1 && warned[0] == expected,
                        $"{type.Name}: expected one shape warning '{expected}', got {warned.Count}: {string.Join(" / ", warned)}.");
                }
            });

            row("[1955-S9-P10] an API type without either member answers false without a callback", () =>
            {
                int callbacks = 0;
                var bridge = new ContractRewardXpBridge(() => typeof(NoMembers), _ => callbacks++, _ => callbacks++);
                check(!bridge.CanPay() && !bridge.CanPay() && callbacks == 0,
                    $"An older Upgrades must answer false silently, got {callbacks} callback(s).");
            });

            row("[1955-S9-P11] a type that is not found yet is looked for again: false, then true once it loads", () =>
            {
                Type found = null;
                int lookups = 0;
                var bridge = new ContractRewardXpBridge(() =>
                    {
                        lookups++;
                        return found;
                    },
                    member => check(false, "Unexpected shape warning: " + member),
                    ex => check(false, "Unexpected throw: " + ex.Message));
                RightShape.Answer = true;
                check(!bridge.CanPay(), "Before the type loads the bridge must answer false.");
                found = typeof(RightShape);
                check(bridge.CanPay() && bridge.CanPay(), "Once the type loads the bridge must bind and answer true.");
                check(lookups == 2, $"A found type must settle the lookup: expected 2 lookups, got {lookups}.");
            });

            row("[1955-S9-P12] a throwing API answers false and reports each throw", () =>
            {
                var failures = new List<Exception>();
                var bridge = new ContractRewardXpBridge(() => typeof(Throws),
                    member => check(false, "Unexpected shape warning: " + member), failures.Add);
                check(!bridge.CanPay() && !bridge.CanPay() && failures.Count == 2 && failures[0] is InvalidOperationException,
                    $"Each throw must answer false and be reported, got {failures.Count} report(s).");
            });

            row("[1955-S9-P13] a settle that may not pay (a first settle from FillEndGameStats) reads +250 XP (REFUSED), asks Upgrades nothing and publishes nothing", () =>
            {
                var calls = new List<KeyValuePair<string, int>>();
                RightShape.Answer = true;
                RightShape.Asks = 0;
                var host = new FakeEffectHost { RewardXpPayer = PayRule(false, true, calls, check) };
                ContractEffectApplication app = new ContractEffectSettlement().Settle(Reward(Xp(250)), true, Prefix, host);
                string got = app.Receipts.Length == 1 ? ContractEffectText.Format(app.Receipts[0]) : app.Receipts.Length + " receipts";
                check(app.Receipts.Length == 1 && app.Receipts[0].Status == ContractEffectStatus.Rejected && got == "+250 XP (REFUSED)",
                    $"The receipt must read +250 XP (REFUSED), not {got}.");
                check(calls.Count == 0 && host.XpAwards.Count == 0 && app.Owed.Length == 0,
                    $"Nothing may be published, paid or owed; got {calls.Count} publish call(s), {host.XpAwards.Count} award(s).");
                check(RightShape.Asks == 0, $"Upgrades must not be asked, was asked {RightShape.Asks} time(s).");
            });

            row("[1955-S9-P14] the settle that may pay publishes once while Upgrades can pay; Upgrades saying no or no copy going out reads (REFUSED)", () =>
            {
                foreach ((bool upgradesCanPay, bool sent, string text) in new[]
                {
                    (true, true, "+250 XP"), (false, true, "+250 XP (REFUSED)"), (true, false, "+250 XP (REFUSED)")
                })
                {
                    var calls = new List<KeyValuePair<string, int>>();
                    RightShape.Answer = upgradesCanPay;
                    RightShape.Asks = 0;
                    var host = new FakeEffectHost { RewardXpPayer = PayRule(true, sent, calls, check) };
                    ContractEffectApplication app = new ContractEffectSettlement().Settle(Reward(Xp(250)), true, Prefix, host);
                    string what = $"Upgrades {(upgradesCanPay ? "can" : "cannot")} pay and publish {(sent ? "sends a copy" : "sends none")}";
                    string got = app.Receipts.Length == 1 ? ContractEffectText.Format(app.Receipts[0]) : app.Receipts.Length + " receipts";
                    check(got == text && app.Owed.Length == 0, $"{what}: the receipt must read {text}, not {got}, and nothing is owed.");
                    check(RightShape.Asks == 1, $"{what}: Upgrades must be asked once, was asked {RightShape.Asks} time(s).");
                    int expected = upgradesCanPay ? 1 : 0;
                    check(calls.Count == expected && (expected == 0 || (calls[0].Key == Prefix + ":0" && calls[0].Value == 250)),
                        $"{what}: expected {expected} publish call(s) of 250 under {Prefix}:0, got {calls.Count}.");
                }

                RightShape.Answer = true;
            });
        }

        // The runtime host's reward XP rule (ContractRewardXpBridge.Pay) over the RightShape stand-in, with a publish
        // that records each call and answers whether a copy went out.
        private static Func<string, int, bool> PayRule(bool settleMayPay, bool sent, List<KeyValuePair<string, int>> calls,
            Action<bool, string> check)
        {
            var bridge = new ContractRewardXpBridge(() => typeof(RightShape),
                member => check(false, "Unexpected shape warning: " + member),
                ex => check(false, "Unexpected throw: " + ex.Message));
            return (actionId, amount) => bridge.Pay(settleMayPay, actionId, amount, (id, xp) =>
            {
                calls.Add(new KeyValuePair<string, int>(id, xp));
                return sent;
            });
        }

        private static ContractEffect Xp(double amount) => new ContractEffect(ContractEffectKind.Xp, amount);

        private static ContractEffectPlan Reward(params ContractEffect[] effects) =>
            new ContractEffectPlan(ContractEffectDirection.Reward, effects);

        private static ContractEffectPlan Penalty(params ContractEffect[] effects) =>
            new ContractEffectPlan(ContractEffectDirection.Penalty, effects);

        private static class RightShape
        {
            public const int ContractRewardXpVersion = 1;
            internal static bool Answer;
            internal static int Asks;

            public static bool CanAwardContractRewardXp()
            {
                Asks++;
                return Answer;
            }
        }

        private static class VersionTwo
        {
            public const int ContractRewardXpVersion = 2;

            public static bool CanAwardContractRewardXp() => true;
        }

        private static class IntMethod
        {
            public const int ContractRewardXpVersion = 1;

            public static int CanAwardContractRewardXp() => 1;
        }

        private static class NoMembers
        {
        }

        private static class Throws
        {
            public const int ContractRewardXpVersion = 1;

            public static bool CanAwardContractRewardXp() => throw new InvalidOperationException("stand-in");
        }
    }
}
