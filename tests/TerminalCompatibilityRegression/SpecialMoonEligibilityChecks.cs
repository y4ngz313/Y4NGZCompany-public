using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Y4NGZCompany.Contracts._Shared;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    // Contracted's eligibility service runs unchanged here. The special-moon gate is not in it: the
    // assignment roll applies it first (MoonContractState.CanReceiveContract), which needs the
    // game's netcode.
    internal static class SpecialMoonEligibilityChecks
    {
        internal static void Run()
        {
            OrdinaryMoonKeepsTheExistingGates();
        }

        private static void OrdinaryMoonKeepsTheExistingGates()
        {
            const string row = "[1760-D4-R3 OrdinaryMoonKeepsTheExistingGates]";
            ContractSelectionProfile survey = Profile(MoonContractType.Survey);
            ContractEligibilityDecision allowed = Evaluate(survey);
            Assert(allowed.Allowed, row + " An enabled contract on an ordinary moon is allowed");
            Equal(ContractEligibilityReason.Allowed, allowed.Reason, row + " allowed reason");

            ContractSelectionProfile disabled = Profile(MoonContractType.Payload);
            disabled.Enabled.Value = false;
            ContractEligibilityDecision denied = Evaluate(disabled);
            Equal(ContractEligibilityReason.Disabled, denied.Reason, row + " A disabled contract keeps its own denial");
            Equal("disabled in config", denied.Detail, row + " disabled detail");
        }

        private static ContractSelectionProfile Profile(MoonContractType contract)
            => new ContractSelectionProfile(new ConfigFile(), contract, 1);

        private static ContractEligibilityDecision Evaluate(ContractSelectionProfile profile)
        {
            IReadOnlyList<string> constellations = new[] { "Experimentation" };
            return ContractEligibilityService.Evaluate(profile, 0, "Titan", constellations, true);
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException($"{message}: expected [{expected}] got [{actual}]");
        }
    }
}
