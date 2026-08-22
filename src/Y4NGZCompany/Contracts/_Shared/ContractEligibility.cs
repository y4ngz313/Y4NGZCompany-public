using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;

namespace Y4NGZCompany.Contracts._Shared
{
    internal enum ContractEligibilityReason
    {
        Allowed,
        InvalidContract,
        QuotaLocked,
        WeightZero,
        MoonDenied,
        MoonNotAllowed,
        ConstellationDenied,
        ConstellationNotAllowed,
        ConstellationDataUnavailable,
        InteriorDenied,
        InteriorNotAllowed,
        CapabilityUnavailable,
        DebugOverride
    }

    internal readonly struct ContractEligibilityDecision
    {
        internal readonly bool Allowed;
        internal readonly ContractEligibilityReason Reason;
        internal readonly string Detail;

        internal ContractEligibilityDecision(bool allowed, ContractEligibilityReason reason, string detail = "")
        {
            Allowed = allowed;
            Reason = reason;
            Detail = detail ?? string.Empty;
        }
    }

    internal sealed class ContractSelectionProfile
    {
        internal readonly MoonContractType Contract;
        internal readonly ConfigEntry<int> Weight;
        internal readonly ConfigEntry<int> UnlockAtCompletedQuota;
        internal readonly ConfigEntry<string> MoonAllowList;
        internal readonly ConfigEntry<string> MoonDenyList;
        internal readonly ConfigEntry<string> ConstellationAllowList;
        internal readonly ConfigEntry<string> ConstellationDenyList;
        internal readonly ConfigEntry<string> InteriorAllowList;
        internal readonly ConfigEntry<string> InteriorDenyList;

        internal ContractSelectionProfile(
            ConfigFile config,
            MoonContractType contract,
            int defaultWeight,
            string moonAllow,
            string moonDeny,
            string interiorAllow,
            string interiorDeny)
        {
            Contract = contract;
            const string section = "01 - Contract Selection";
            string prefix = contract.ToString();
            Weight = config.Bind(section, prefix + ".Weight", Math.Max(0, defaultWeight),
                "Ordinary random-selection weight. Zero disables random selection.");

            // "None" is the weighted no-directive outcome. Eligibility returns before
            // consulting gates or route filters, so exposing those seven values implied
            // customization that the runtime could never honor.
            if (contract == MoonContractType.None)
                return;

            UnlockAtCompletedQuota = config.Bind(section, prefix + ".UnlockAtCompletedQuota", 0,
                new ConfigDescription("Completed quota count required before this contract can roll. Zero means immediately available.",
                    new AcceptableValueRange<int>(0, 99)));
            MoonAllowList = config.Bind(section, prefix + ".MoonAllowList", moonAllow ?? string.Empty,
                "Comma-separated moon names. Empty allows every otherwise eligible moon.");
            MoonDenyList = config.Bind(section, prefix + ".MoonDenyList", moonDeny ?? string.Empty,
                "Comma-separated moon names that always reject this contract.");
            ConstellationAllowList = config.Bind(section, prefix + ".ConstellationAllowList", string.Empty,
                "Comma-separated constellation names. Empty allows every constellation.");
            ConstellationDenyList = config.Bind(section, prefix + ".ConstellationDenyList", string.Empty,
                "Comma-separated constellation names that always reject this contract.");
            InteriorAllowList = config.Bind(section, prefix + ".InteriorAllowList", interiorAllow ?? string.Empty,
                "Comma-separated DungeonFlow names. Empty allows every otherwise eligible interior.");
            InteriorDenyList = config.Bind(section, prefix + ".InteriorDenyList", interiorDeny ?? string.Empty,
                "Comma-separated DungeonFlow names that always reject this contract.");
        }

        internal IReadOnlyList<string> MoonAllows => Split(MoonAllowList?.Value);
        internal IReadOnlyList<string> MoonDenies => Split(MoonDenyList?.Value);
        internal IReadOnlyList<string> ConstellationAllows => Split(ConstellationAllowList?.Value);
        internal IReadOnlyList<string> ConstellationDenies => Split(ConstellationDenyList?.Value);
        internal IReadOnlyList<string> InteriorAllows => Split(InteriorAllowList?.Value);
        internal IReadOnlyList<string> InteriorDenies => Split(InteriorDenyList?.Value);

        private static IReadOnlyList<string> Split(string value)
        {
            return (value ?? string.Empty)
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(item => item.Trim())
                .Where(item => item.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
    }

    internal sealed class ContractSelectionConfig
    {
        private static readonly MoonContractType[] SelectableContracts =
        {
            MoonContractType.None,
            MoonContractType.Whistleblower,
            MoonContractType.BlackoutAudit,
            MoonContractType.ShadowRaid,
            MoonContractType.ContainmentBreach,
            MoonContractType.Survey,
            MoonContractType.Defuse,
            MoonContractType.Payload,
            MoonContractType.PestControl,
            MoonContractType.WasteDisposal
        };

        private readonly Dictionary<MoonContractType, ContractSelectionProfile> _profiles =
            new Dictionary<MoonContractType, ContractSelectionProfile>();

        internal ContractSelectionConfig(ConfigFile config)
        {
            for (int i = 0; i < SelectableContracts.Length; i++)
            {
                MoonContractType contract = SelectableContracts[i];
                int defaultWeight = contract == MoonContractType.None ? 2 : 1;
                _profiles[contract] = new ContractSelectionProfile(
                    config,
                    contract,
                    defaultWeight,
                    string.Empty,
                    string.Empty,
                    string.Empty,
                    string.Empty);
            }
        }

        internal ContractSelectionProfile Get(MoonContractType contract)
        {
            return _profiles.TryGetValue(contract, out ContractSelectionProfile profile) ? profile : null;
        }

        internal Dictionary<MoonContractType, int> BuildBaseWeights()
        {
            return _profiles.ToDictionary(pair => pair.Key, pair => Math.Max(0, pair.Value.Weight.Value));
        }

    }

    internal static class ContractEligibilityService
    {
        internal static ContractEligibilityDecision Evaluate(
            ContractSelectionProfile profile,
            int completedQuotas,
            string moonName,
            IReadOnlyList<string> constellations,
            bool constellationDataAvailable,
            string interiorName = null,
            bool debugOverride = false,
            bool capabilityAvailable = true,
            bool includeWeight = true)
        {
            if (profile == null)
                return Deny(ContractEligibilityReason.InvalidContract, "No selection profile exists.");
            if (profile.Contract == MoonContractType.None)
                return Allow();
            if (debugOverride)
                return new ContractEligibilityDecision(true, ContractEligibilityReason.DebugOverride, "Diagnostics override bypassed normal eligibility.");
            if (completedQuotas < Math.Max(0, profile.UnlockAtCompletedQuota.Value))
                return Deny(ContractEligibilityReason.QuotaLocked, $"requires quota {profile.UnlockAtCompletedQuota.Value}");
            if (includeWeight && profile.Weight.Value <= 0)
                return Deny(ContractEligibilityReason.WeightZero, "ordinary selection weight is zero");
            if (MatchesAny(moonName, profile.MoonDenies))
                return Deny(ContractEligibilityReason.MoonDenied, moonName);
            if (profile.MoonAllows.Count > 0 && !MatchesAny(moonName, profile.MoonAllows))
                return Deny(ContractEligibilityReason.MoonNotAllowed, moonName);

            if (profile.ConstellationAllows.Count > 0 && !constellationDataAvailable)
                return Deny(ContractEligibilityReason.ConstellationDataUnavailable, "an allow list is configured but membership data is unavailable");
            if (MatchesAny(constellations, profile.ConstellationDenies))
                return Deny(ContractEligibilityReason.ConstellationDenied, string.Join(",", constellations ?? Array.Empty<string>()));
            if (profile.ConstellationAllows.Count > 0 && !MatchesAny(constellations, profile.ConstellationAllows))
                return Deny(ContractEligibilityReason.ConstellationNotAllowed, string.Join(",", constellations ?? Array.Empty<string>()));

            if (!string.IsNullOrWhiteSpace(interiorName))
            {
                if (MatchesAny(interiorName, profile.InteriorDenies))
                    return Deny(ContractEligibilityReason.InteriorDenied, interiorName);
                if (profile.InteriorAllows.Count > 0 && !MatchesAny(interiorName, profile.InteriorAllows))
                    return Deny(ContractEligibilityReason.InteriorNotAllowed, interiorName);
            }

            if (!capabilityAvailable)
                return Deny(ContractEligibilityReason.CapabilityUnavailable, "required runtime capability is unavailable");
            return Allow();
        }

        private static bool MatchesAny(string actual, IReadOnlyList<string> configured)
        {
            if (string.IsNullOrWhiteSpace(actual) || configured == null)
                return false;
            for (int i = 0; i < configured.Count; i++)
                if (ContractConfigRules.NameMatches(actual, configured[i])) return true;
            return false;
        }

        private static bool MatchesAny(IReadOnlyList<string> actual, IReadOnlyList<string> configured)
        {
            if (actual == null || configured == null)
                return false;
            for (int i = 0; i < actual.Count; i++)
                if (MatchesAny(actual[i], configured)) return true;
            return false;
        }

        private static ContractEligibilityDecision Allow() =>
            new ContractEligibilityDecision(true, ContractEligibilityReason.Allowed);

        private static ContractEligibilityDecision Deny(ContractEligibilityReason reason, string detail) =>
            new ContractEligibilityDecision(false, reason, detail);
    }
}
