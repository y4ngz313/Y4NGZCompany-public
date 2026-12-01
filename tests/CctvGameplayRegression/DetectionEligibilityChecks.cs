using System;
using System.Reflection;
using Y4NGZCompany.Core.Compat;
using Y4NGZCompany.Facility.Security;
using static Checks;

// y4ngz313/Y4NGZPerformance#48: Y4NGZDebugTools' host dummies borrow the host's actualClientId
// (0), so the cameras' mob-ignore question has to be asked about the player object. The rule
// and the Core bridge are linked unchanged from production; the stubs stand in for the two
// shapes of Y4NGZDebugTools.MobIgnoreState.
internal static class DetectionEligibilityChecks
{
    private const ulong HostClientId = 0UL;
    private static readonly object Pilot = new object();
    private static readonly object Dummy = new object();

    internal static void Run()
    {
        try
        {
            CheckPerPlayerStateKeepsDummyDetectable();
            CheckIdOnlyStateHidesDummyWithHost();
            Console.WriteLine("CCTV detection mob-ignore eligibility checks passed.");
        }
        finally
        {
            ResetBridge();
        }
    }

    private static void CheckPerPlayerStateKeepsDummyDetectable()
    {
        BindBridge(typeof(PerPlayerMobIgnoreState));
        Check(!IsDetectable(Pilot), "The ignored pilot must not be detectable by the cameras.");
        Check(IsDetectable(Dummy),
            "A host dummy sharing the ignored pilot's client id must stay detectable when DebugTools answers per player.");
    }

    private static void CheckIdOnlyStateHidesDummyWithHost()
    {
        BindBridge(typeof(IdOnlyMobIgnoreState));
        Check(!IsDetectable(Pilot) && !IsDetectable(Dummy),
            "Against a DebugTools build without IsIgnoredPlayer the id decides, so the host and its dummies are both hidden.");
    }

    // Every vanilla flag passes, so the mob-ignore lookup alone decides.
    private static bool IsDetectable(object player) =>
        CctvDetectionEligibility.IsDetectable(
            player,
            HostClientId,
            isPlayerControlled: true,
            isPlayerDead: false,
            isInElevator: false,
            isInHangarShipRoom: false);

    // Drives the bridge's own private binder, as tests/ModuleContractsRegression does, instead
    // of planting delegates the product code never validated.
    private static void BindBridge(Type stateType)
    {
        ResetBridge();
        typeof(MobIgnoreBridge)
            .GetMethod("Bind", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { stateType });
        BridgeField("_resolved").SetValue(null, true);
    }

    private static void ResetBridge()
    {
        BridgeField("_resolved").SetValue(null, false);
        BridgeField("_isIgnored").SetValue(null, null);
        BridgeField("_isIgnoredPlayer").SetValue(null, null);
    }

    private static FieldInfo BridgeField(string name) =>
        typeof(MobIgnoreBridge).GetField(name, BindingFlags.Static | BindingFlags.NonPublic);

    private static class PerPlayerMobIgnoreState
    {
        internal static bool IsIgnored(ulong clientId) => clientId == HostClientId;
        internal static bool IsIgnoredPlayer(object player) => ReferenceEquals(player, Pilot);
    }

    private static class IdOnlyMobIgnoreState
    {
        internal static bool IsIgnored(ulong clientId) => clientId == HostClientId;
    }
}
