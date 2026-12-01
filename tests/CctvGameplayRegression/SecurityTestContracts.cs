using System;
using System.Reflection;
using Y4NGZCompany.Core.Compat;

// Keep the existing camera rows' current-tier/contract inputs while compiling the real bridge.
// Publisher absence rows clear these inputs and let the real CompanyAssemblyBridge resolve.
internal static class SecurityTestContracts
{
    private const BindingFlags StaticMembers = BindingFlags.Static | BindingFlags.NonPublic;
    private static readonly FieldInfo Resolved = Field("_resolved");
    private static readonly FieldInfo CurrentContract = Field("_getCurrentContract");
    private static readonly FieldInfo CurrentRiskTier = Field("_getCurrentRiskTier");
    private static readonly FieldInfo MoonRiskTier = Field("_getRiskTier");
    private static readonly FieldInfo NoContractLevel = Field("_isNoContractLevel");
    private static readonly FieldInfo CachedRiskTier = Field("_cachedRiskTier");
    private static readonly FieldInfo RiskTierCachedAt = Field("_riskTierCachedAt");
    private static readonly MethodInfo CurrentContractMethod =
        typeof(SecurityTestContracts).GetMethod(nameof(GetCurrentContract), StaticMembers);
    private static readonly MethodInfo CurrentRiskTierMethod =
        typeof(SecurityTestContracts).GetMethod(nameof(GetCurrentRiskTier), StaticMembers);
    private static char _riskTier = '?';

    internal static char RiskTier
    {
        get => _riskTier;
        set
        {
            _riskTier = value;
            // These rows switch tiers within the same frame, as the former bridge stub allowed.
            RiskTierCachedAt.SetValue(null, 0f);
        }
    }

    internal static bool ContainmentBreach;

    internal static void Reset()
    {
        ResetBridge();
        Resolved.SetValue(null, true);
        CurrentContract.SetValue(null, CurrentContractMethod);
        CurrentRiskTier.SetValue(null, CurrentRiskTierMethod);
    }

    internal static void ResetBridge()
    {
        _riskTier = '?';
        ContainmentBreach = false;
        Resolved.SetValue(null, false);
        CurrentContract.SetValue(null, null);
        CurrentRiskTier.SetValue(null, null);
        MoonRiskTier.SetValue(null, null);
        NoContractLevel.SetValue(null, null);
        CachedRiskTier.SetValue(null, '?');
        RiskTierCachedAt.SetValue(null, 0f);
    }

    // The resolved-provider rows exercise GetRiskTier's real reflection call, not plugin discovery.
    internal static void ResolveMoonRiskTier(MethodInfo method)
    {
        Resolved.SetValue(null, true);
        MoonRiskTier.SetValue(null, method);
    }

    // As ResolveMoonRiskTier, for IsNoContractLevel's reflection call (#1760 W14-B).
    internal static void ResolveNoContractLevel(MethodInfo method)
    {
        Resolved.SetValue(null, true);
        NoContractLevel.SetValue(null, method);
    }

    private static char GetCurrentRiskTier() => _riskTier;
    private static string GetCurrentContract() => ContainmentBreach ? "ContainmentBreach" : "None";

    private static FieldInfo Field(string name) =>
        typeof(ContractsBridge).GetField(name, StaticMembers)
        ?? throw new InvalidOperationException($"Security fixture requires ContractsBridge.{name}.");
}
