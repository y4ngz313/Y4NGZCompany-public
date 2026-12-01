using System;
using System.Globalization;
using Y4NGZCompany.Core;
using Y4NGZCompany.Escalations._Shared;

namespace Y4NGZCompany.Tests.RoundSetupRegression
{
    /// <summary>The host's per-round escalation pick: the forces in order, the moon gate and the weighted draw.</summary>
    internal static class RuntimeEscalationDrawChecks
    {
        internal static void Run(Action<bool, string> assert)
        {
            // The roll's reason is formatted with the current culture; these rows read it with a period.
            CultureInfo culture = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            ArmedForceBeatsEverything(assert);
            MoonGateBeatsForceSwitches(assert);
            ForceSwitchesInKindOrder(assert);
            AllWeightsZeroSkipsTheDraw(assert);
            BandEdgesAreStrict(assert);
            DisabledKindsWeighNothing(assert);
            FullDrawFallsThroughToBlacksiteGate(assert);
            ReasonShowsTheScaledDraw(assert);
            DefaultWeightsEscalateTenPercentAndNeverPickDisabledCongregation(assert);
            CultureInfo.CurrentCulture = culture;
        }

        /// <summary>A random source that always returns one value and counts its calls.</summary>
        private sealed class Draw
        {
            private readonly float _value;
            internal int Calls;

            internal Draw(float value) => _value = value;

            internal float Next()
            {
                Calls++;
                return _value;
            }
        }

        private static RuntimeEscalationSwitches AllEnabled() => new RuntimeEscalationSwitches
        {
            StrangerEnabled = true,
            CongregationEnabled = true,
            BlacksiteEnabled = true,
            BlacksiteContractEligible = true
        };

        private static RuntimeEscalationSwitches AllForced()
        {
            RuntimeEscalationSwitches switches = AllEnabled();
            switches.StrangerForce = true;
            switches.CongregationForce = true;
            switches.BlacksiteForce = true;
            return switches;
        }

        private static RuntimeEscalationWeights Quarters() => new RuntimeEscalationWeights
        {
            None = 0.25f,
            Stranger = 0.25f,
            Congregation = 0.25f,
            Blacksite = 0.25f
        };

        private static RuntimeEscalationDrawStep Forces(bool armedForceApplied, bool levelEligible, RuntimeEscalationSwitches switches,
            out RuntimeEscalationKind kind, out string reason)
            => RuntimeEscalationDraw.Forces(armedForceApplied, levelEligible, switches, out kind, out reason);

        private static RuntimeEscalationKind Roll(RuntimeEscalationSwitches switches, RuntimeEscalationWeights weights, float value,
            out string reason, out int calls)
        {
            var draw = new Draw(value);
            RuntimeEscalationKind kind = RuntimeEscalationDraw.Roll(switches, weights, draw.Next, out reason);
            calls = draw.Calls;
            return kind;
        }

        private static void ArmedForceBeatsEverything(Action<bool, string> assert)
        {
            const string id = "[1955-C19-D1 ArmedForceBeatsEverything]";
            assert(Forces(armedForceApplied: true, levelEligible: false, AllForced(), out _, out _) == RuntimeEscalationDrawStep.ArmedForce,
                id + " the moon gate replaced the armed debug force the roll had applied.");
            assert(Forces(armedForceApplied: true, levelEligible: true, AllForced(), out _, out _) == RuntimeEscalationDrawStep.ArmedForce,
                id + " a Force Every Round switch replaced the armed debug force the roll had applied.");
        }

        private static void MoonGateBeatsForceSwitches(Action<bool, string> assert)
        {
            const string id = "[1955-C19-D2 MoonGateBeatsForceSwitches]";
            assert(Forces(armedForceApplied: false, levelEligible: false, AllForced(), out RuntimeEscalationKind kind, out _) == RuntimeEscalationDrawStep.MoonGate
                   && kind == RuntimeEscalationKind.None,
                id + " a forced kind ran on a moon that takes no escalation.");
            assert(Forces(armedForceApplied: false, levelEligible: false, default, out kind, out _) == RuntimeEscalationDrawStep.MoonGate
                   && kind == RuntimeEscalationKind.None,
                id + " a moon that takes no escalation went on to the roll.");
        }

        private static void ForceSwitchesInKindOrder(Action<bool, string> assert)
        {
            const string id = "[1955-C19-D3 ForceSwitchesInKindOrder]";
            RuntimeEscalationSwitches switches = AllForced();
            assert(Forces(false, true, switches, out RuntimeEscalationKind kind, out string reason) == RuntimeEscalationDrawStep.Forced
                   && kind == RuntimeEscalationKind.Stranger && reason == "forced",
                id + $" with every kind forced the pick was {kind} ({reason}), not the Stranger (forced).");

            switches.StrangerEnabled = false;
            assert(Forces(false, true, switches, out kind, out reason) == RuntimeEscalationDrawStep.Forced
                   && kind == RuntimeEscalationKind.Congregation && reason == "forced",
                id + $" with the Stranger disabled the pick was {kind} ({reason}), not the Congregation (forced).");

            switches.CongregationEnabled = false;
            assert(Forces(false, true, switches, out kind, out reason) == RuntimeEscalationDrawStep.Forced
                   && kind == RuntimeEscalationKind.BlacksiteRetrieval && reason == "forced",
                id + $" with the Stranger and the Congregation disabled the pick was {kind} ({reason}), not Blacksite Retrieval (forced).");

            switches.BlacksiteContractEligible = false;
            assert(Forces(false, true, switches, out _, out _) == RuntimeEscalationDrawStep.Roll,
                id + " Blacksite Retrieval was forced on a contract that does not let it be scheduled.");

            switches.BlacksiteContractEligible = true;
            switches.BlacksiteEnabled = false;
            assert(Forces(false, true, switches, out _, out _) == RuntimeEscalationDrawStep.Roll,
                id + " a Force Every Round switch forced a disabled kind.");
            assert(Forces(false, true, AllEnabled(), out _, out _) == RuntimeEscalationDrawStep.Roll,
                id + " a round with no force switch on skipped the roll.");
        }

        private static void AllWeightsZeroSkipsTheDraw(Action<bool, string> assert)
        {
            const string id = "[1955-C19-D4 AllWeightsZeroSkipsTheDraw]";
            RuntimeEscalationKind kind = Roll(AllEnabled(), default, 0.5f, out string reason, out int calls);
            assert(kind == RuntimeEscalationKind.None && reason == "all weights zero" && calls == 0,
                id + $" all weights 0 gave {kind} ({reason}) after {calls} draws, not none (all weights zero) without a draw.");

            // Only disabled kinds, and Blacksite on a contract that excludes it, carry weight.
            RuntimeEscalationSwitches switches = default;
            switches.BlacksiteEnabled = true;
            RuntimeEscalationWeights weights = Quarters();
            weights.None = 0f;
            kind = Roll(switches, weights, 0.5f, out reason, out calls);
            assert(kind == RuntimeEscalationKind.None && reason == "all weights zero" && calls == 0,
                id + $" weight on disabled or excluded kinds gave {kind} ({reason}) after {calls} draws.");
        }

        private static void BandEdgesAreStrict(Action<bool, string> assert)
        {
            const string id = "[1955-C19-D5 BandEdgesAreStrict]";
            // Quarters: None below 0.25, the Stranger below 0.5, the Congregation below 0.75, then Blacksite.
            var cases = new (float Value, RuntimeEscalationKind Kind)[]
            {
                (0f, RuntimeEscalationKind.None),
                (MathF.BitDecrement(0.25f), RuntimeEscalationKind.None),
                (0.25f, RuntimeEscalationKind.Stranger),
                (MathF.BitDecrement(0.5f), RuntimeEscalationKind.Stranger),
                (0.5f, RuntimeEscalationKind.Congregation),
                (MathF.BitDecrement(0.75f), RuntimeEscalationKind.Congregation),
                (0.75f, RuntimeEscalationKind.BlacksiteRetrieval)
            };
            foreach ((float value, RuntimeEscalationKind expected) in cases)
            {
                RuntimeEscalationKind kind = Roll(AllEnabled(), Quarters(), value, out _, out int calls);
                assert(kind == expected && calls == 1,
                    id + $" a draw of {value:R} picked {kind} after {calls} draws, not {expected} after one.");
            }
        }

        private static void DisabledKindsWeighNothing(Action<bool, string> assert)
        {
            const string id = "[1955-C19-D6 DisabledKindsWeighNothing]";
            RuntimeEscalationWeights weights = new RuntimeEscalationWeights { None = 0.5f, Stranger = 0.5f, Congregation = 0.5f, Blacksite = 0.5f };

            RuntimeEscalationSwitches noStranger = AllEnabled();
            noStranger.StrangerEnabled = false;
            noStranger.BlacksiteEnabled = false;
            RuntimeEscalationKind kind = Roll(noStranger, weights, 0.5f, out string reason, out _);
            assert(kind == RuntimeEscalationKind.Congregation && reason == "roll=0.500/1.000",
                id + $" a disabled Stranger still took a band: {kind} ({reason}).");

            RuntimeEscalationSwitches noCongregation = AllEnabled();
            noCongregation.CongregationEnabled = false;
            noCongregation.BlacksiteEnabled = false;
            kind = Roll(noCongregation, weights, 0.75f, out reason, out _);
            assert(kind == RuntimeEscalationKind.Stranger && reason == "roll=0.750/1.000",
                id + $" a disabled Congregation still took a band: {kind} ({reason}).");

            RuntimeEscalationSwitches excludedBlacksite = AllEnabled();
            excludedBlacksite.StrangerEnabled = false;
            excludedBlacksite.CongregationEnabled = false;
            excludedBlacksite.BlacksiteContractEligible = false;
            kind = Roll(excludedBlacksite, weights, 0.5f, out reason, out _);
            assert(kind == RuntimeEscalationKind.None && reason == "roll=0.250/0.500",
                id + $" Blacksite Retrieval took a band on a contract that excludes it: {kind} ({reason}).");
        }

        private static void FullDrawFallsThroughToBlacksiteGate(Action<bool, string> assert)
        {
            const string id = "[1955-C19-D7 FullDrawFallsThroughToBlacksiteGate]";
            RuntimeEscalationKind kind = Roll(AllEnabled(), Quarters(), 1f, out string reason, out int calls);
            assert(kind == RuntimeEscalationKind.BlacksiteRetrieval && reason == "roll=1.000/1.000" && calls == 1,
                id + $" a draw of 1 picked {kind} ({reason}), not Blacksite Retrieval.");

            // None 0.5, the Stranger and the Congregation 0.25 each: a draw of 1 passes every band.
            var weights = new RuntimeEscalationWeights { None = 0.5f, Stranger = 0.25f, Congregation = 0.25f, Blacksite = 0.25f };
            RuntimeEscalationSwitches excluded = AllEnabled();
            excluded.BlacksiteContractEligible = false;
            kind = Roll(excluded, weights, 1f, out reason, out calls);
            assert(kind == RuntimeEscalationKind.None && reason == "Blacksite contract gate" && calls == 1,
                id + $" a draw of 1 with Blacksite Retrieval excluded picked {kind} ({reason}), not none (Blacksite contract gate).");

            RuntimeEscalationSwitches disabled = AllEnabled();
            disabled.BlacksiteEnabled = false;
            kind = Roll(disabled, weights, 1f, out reason, out _);
            assert(kind == RuntimeEscalationKind.None && reason == "Blacksite contract gate",
                id + $" a draw of 1 with Blacksite Retrieval disabled picked {kind} ({reason}), not none (Blacksite contract gate).");
        }

        private static void ReasonShowsTheScaledDraw(Action<bool, string> assert)
        {
            const string id = "[1955-C19-D8 ReasonShowsTheScaledDraw]";
            // A total of 2: the draw is scaled by the total, not compared as drawn.
            var weights = new RuntimeEscalationWeights { None = 0.5f, Stranger = 1f, Congregation = 0.5f };
            RuntimeEscalationSwitches switches = AllEnabled();
            switches.BlacksiteEnabled = false;
            RuntimeEscalationKind kind = Roll(switches, weights, 0.5f, out string reason, out _);
            assert(kind == RuntimeEscalationKind.Stranger && reason == "roll=1.000/2.000",
                id + $" a draw of 0.5 over a total of 2 gave {kind} ({reason}), not the Stranger (roll=1.000/2.000).");
            kind = Roll(switches, weights, 0.1234f, out reason, out _);
            assert(kind == RuntimeEscalationKind.None && reason == "roll=0.247/2.000",
                id + $" a draw of 0.1234 over a total of 2 gave {kind} ({reason}), not none (roll=0.247/2.000).");
        }

        private static void DefaultWeightsEscalateTenPercentAndNeverPickDisabledCongregation(Action<bool, string> assert)
        {
            const string id = "[2128-C1 DefaultWeightsEscalateTenPercentAndNeverPickDisabledCongregation]";
            var weights = new RuntimeEscalationWeights
            {
                None = EscalationConfigDefaults.NoneWeight,
                Stranger = EscalationConfigDefaults.StrangerChance,
                Congregation = EscalationConfigDefaults.CongregationChance,
                Blacksite = EscalationConfigDefaults.BlacksiteRetrievalChance
            };
            RuntimeEscalationSwitches switches = AllEnabled();
            switches.CongregationEnabled = EscalationConfigDefaults.CongregationEnabled;

            // 1000 evenly spaced draws, each at least 0.0005 from a band edge: the bands are 0.90, 0.05 and 0.05 wide.
            const int draws = 1000;
            int none = 0, stranger = 0, congregation = 0, blacksite = 0;
            for (int i = 0; i < draws; i++)
            {
                switch (Roll(switches, weights, (i + 0.5f) / draws, out _, out _))
                {
                    case RuntimeEscalationKind.None: none++; break;
                    case RuntimeEscalationKind.Stranger: stranger++; break;
                    case RuntimeEscalationKind.Congregation: congregation++; break;
                    case RuntimeEscalationKind.BlacksiteRetrieval: blacksite++; break;
                }
            }

            assert(none == 900 && stranger == 50 && blacksite == 50 && congregation == 0,
                id + $" the default weights with Congregation off drew none {none}, Stranger {stranger}, Blacksite {blacksite}, Congregation {congregation} of {draws}, not 900, 50, 50, 0.");
        }
    }
}
