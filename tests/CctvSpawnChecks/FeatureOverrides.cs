using System;
using System.Collections;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

// Fixture-only overrides of the bound plugin config. The default run does not inspect or change either entry.
internal static class FeatureOverrides
{
    const BindingFlags StaticFields = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    const BindingFlags InstanceProperties = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    static NetworkBehaviour _probeOwner;

    internal static void Apply(Type moduleConfig, bool disableMainframe, bool disableCompanyStashes, Action<string> record)
    {
        if (!disableMainframe && !disableCompanyStashes) return;

        bool mainframeEnabled = ReadOrDisable(moduleConfig, "MainframeEnabled", disableMainframe);
        bool companyStashesEnabled = ReadOrDisable(moduleConfig, "CompanyStashesEnabled", disableCompanyStashes);
        record("FIXTURE_FEATURE_OVERRIDES mainframeEnabled=" + mainframeEnabled.ToString().ToLowerInvariant() +
               " companyStashesEnabled=" + companyStashesEnabled.ToString().ToLowerInvariant());
    }

    static bool ReadOrDisable(Type moduleConfig, string fieldName, bool disable)
    {
        FieldInfo field = moduleConfig.GetField(fieldName, StaticFields);
        if (field == null) throw new InvalidOperationException("Missing fixture config field: " + moduleConfig.FullName + "." + fieldName);
        object entry = field.GetValue(null);
        Type entryType = entry?.GetType();
        if (entryType == null || !entryType.IsGenericType ||
            entryType.GetGenericTypeDefinition().FullName != "BepInEx.Configuration.ConfigEntry`1" ||
            entryType.GetGenericArguments()[0] != typeof(bool))
            throw new InvalidOperationException("Expected bound ConfigEntry<bool>: " + moduleConfig.FullName + "." + fieldName);
        PropertyInfo value = entryType.GetProperty("Value", InstanceProperties);
        if (value == null || !value.CanRead || !value.CanWrite)
            throw new InvalidOperationException("Missing ConfigEntry<bool>.Value: " + moduleConfig.FullName + "." + fieldName);
        if (disable) value.SetValue(entry, false);
        return (bool)value.GetValue(entry);
    }

    // A hidden alarm owner is a real spawned MainframeSupport, not a placed support fixture.
    // Older DLLs without the physical identity are still measurable in the default (enabled) fixture.
    internal static bool IsHiddenOwner(GameObject fixture, Type mainframeType)
    {
        Component mainframe = mainframeType == null ? null : fixture.GetComponent(mainframeType);
        PropertyInfo physical = mainframeType?.GetProperty("IsPhysicalMainframe", InstanceProperties);
        return mainframe != null && physical != null && !(bool)physical.GetValue(mainframe);
    }

    internal static void AssertOwner(Assembly cctv, string output, bool supportRequested,
        bool mainframeDisabled, bool companyStashesDisabled, Action<string> record)
    {
        if (!supportRequested)
        {
            record("FIXTURE_MAINFRAME_OWNER status=SKIP reason=no-support (fixture explicitly disabled support ticks)");
            return;
        }
        Type mainframeType = cctv.GetType("Y4NGZCompany.Facility.Mainframe.MainframeSupport", true);
        PropertyInfo physical = mainframeType.GetProperty("IsPhysicalMainframe", InstanceProperties);
        if (mainframeDisabled && physical == null)
            throw new InvalidOperationException("Disabled mainframe DLL has no IsPhysicalMainframe identity");
        Type spawner = cctv.GetType("Y4NGZCompany.Facility.Interior.InteriorSupportSpawner", true);
        var instances = spawner.GetField("RuntimeInstances", StaticFields)?.GetValue(null) as IEnumerable;
        Require(instances != null, "support runtime instances unavailable");

        Component owner = null;
        int owners = 0, physicalCount = 0;
        foreach (GameObject instance in instances)
        {
            if (instance == null) continue;
            Component mainframe = instance.GetComponent(mainframeType);
            if (mainframe == null) continue;
            owners++;
            owner = mainframe;
            if (physical == null || (bool)physical.GetValue(mainframe)) physicalCount++;
        }
        Require(owners == 1, "expected one MainframeSupport network owner, found " + owners);
        Require(physicalCount == (mainframeDisabled ? 0 : 1), "physical MainframeSupport count=" + physicalCount);
        Require(ReferenceEquals(mainframeType.GetProperty("Active", StaticFields)?.GetValue(null), owner),
            "MainframeSupport.Active does not name the spawned owner");
        NetworkObject network = owner.GetComponent<NetworkObject>();
        Require(network != null && network.IsSpawned, "mainframe alarm owner is not spawned in fixture host boundary");

        string[] mainframeRows = File.ReadAllLines(Path.Combine(output, "mainframe-placement.txt"));
        int expectedPlaced = mainframeDisabled ? 0 : 1;
        Require(Array.Exists(mainframeRows, row => row.StartsWith("MAINFRAME_COUNTS ") &&
            row.Contains(" spawned=" + expectedPlaced + " ")),
            "physical mainframe placement count differs from " + expectedPlaced);
        if (companyStashesDisabled)
            Require(Array.Exists(File.ReadAllLines(Path.Combine(output, "stash-metrics.txt")),
                row => row == "STASH_COUNT count=0"), "disabled company stashes still spawned");
        if (mainframeDisabled)
        {
            Require(owner.GetComponentsInChildren<Renderer>(true).Length == 0, "hidden owner has a renderer");
            Require(owner.GetComponentsInChildren<Collider>(true).Length == 0, "hidden owner has a collider");
            Require(!(bool)mainframeType.GetProperty("IsCctvTargetAvailable", InstanceProperties).GetValue(owner),
                "hidden owner is available as a CCTV hack target");
            Type commandApi = cctv.GetType("Y4NGZCompany.Facility.Security.CctvCommandTargetApi", true);
            var targets = commandApi.GetMethod("GetActiveTargets", StaticFields).Invoke(null, null) as IEnumerable;
            Require(targets != null, "CCTV command targets unavailable");
            foreach (object target in targets)
                Require(!ReferenceEquals(target.GetType().GetProperty("Target", InstanceProperties).GetValue(target), owner),
                    "hidden owner appears in active CCTV targets");
            object hack = mainframeType.GetMethod("ExecuteCctvCommand", InstanceProperties).Invoke(owner, new object[] { "hack" });
            Require(!(bool)hack.GetType().GetProperty("Success", InstanceProperties).GetValue(hack),
                "hidden owner accepted a hack command");
            string[] placements = File.ReadAllLines(Path.Combine(output, "placements.txt"));
            Require(!Array.Exists(placements, row => row.StartsWith("SUPPORT name=" + owner.gameObject.name + " ")),
                "hidden owner counted as a placed support");
        }

        // The editor's Spawn stub has no NGO serializer bootstrap, NetworkBehaviour host role,
        // or transport scheduler. Initialize NGO's real serializers and the owner's real variables;
        // only dirty transport scheduling is replaced during the alarm probe.
        Type director = cctv.GetType("Y4NGZCompany.Facility.Security.CctvSecurityDirector", true);
        MethodInfo reset = director.GetMethod("ResetRound", StaticFields);
        MethodInfo refresh = director.GetMethod("RefreshAlarmTimer", StaticFields);
        MethodInfo setAlarm = mainframeType.GetMethod("SetAlarmServerSide", InstanceProperties);
        FieldInfo isServer = typeof(NetworkBehaviour).GetField("<IsServer>k__BackingField", InstanceProperties);
        FieldInfo isHost = typeof(NetworkBehaviour).GetField("<IsHost>k__BackingField", InstanceProperties);
        Require(reset != null && refresh != null && setAlarm != null && isServer != null, "mainframe alarm seam unavailable");
        MethodInfo dirty = AccessTools.Method(typeof(NetworkVariableBase), "MarkNetworkBehaviourDirty");
        Require(dirty != null, "NGO dirty transport seam unavailable");
        var hook = new Harmony("y4ngz.cctv.spawn-fixture.mainframe-owner");
        string[] alarmFields = { "_alarmOn", "_securityAlarmEndTime", "_securityAlarmReasonCode" };
        var alarmVariables = new NetworkVariableBase[alarmFields.Length];
        Require(!ReadOwnerBool(mainframeType, owner, "IsAlarmOn") &&
            !ReadOwnerBool(mainframeType, owner, "IsSecurityAlarmActive"), "mainframe alarm already active before fixture probe");
        object previousServer = isServer.GetValue(owner);
        object previousHost = isHost?.GetValue(owner);
        bool alarmVerified = false;
        try
        {
            if (NetworkVariableSerialization<bool>.AreEqual == null)
            {
                NetworkVariableSerializationTypes.InitializeSerializer_UnmanagedByMemcpy<bool>();
                NetworkVariableSerializationTypes.InitializeEqualityChecker_UnmanagedValueEquals<bool>();
            }
            if (NetworkVariableSerialization<float>.AreEqual == null)
            {
                NetworkVariableSerializationTypes.InitializeSerializer_UnmanagedByMemcpy<float>();
                NetworkVariableSerializationTypes.InitializeEqualityChecker_UnmanagedValueEquals<float>();
            }
            if (NetworkVariableSerialization<int>.AreEqual == null)
            {
                NetworkVariableSerializationTypes.InitializeSerializer_UnmanagedByMemcpy<int>();
                NetworkVariableSerializationTypes.InitializeEqualityChecker_UnmanagedValueEquals<int>();
            }
            for (int i = 0; i < alarmFields.Length; i++)
            {
                alarmVariables[i] = mainframeType.GetField(alarmFields[i], InstanceProperties)?.GetValue(owner) as NetworkVariableBase;
                Require(alarmVariables[i] != null, "missing real NGO alarm variable " + alarmFields[i]);
                alarmVariables[i].Initialize((NetworkBehaviour)owner);
                Require(alarmVariables[i].CanClientWrite(0) && !alarmVariables[i].CanClientWrite(1),
                    "NGO host-only write policy changed for " + alarmFields[i]);
            }
            _probeOwner = (NetworkBehaviour)owner;
            hook.Patch(dirty, prefix: new HarmonyMethod(typeof(FeatureOverrides).GetMethod(nameof(SkipOwnerTransportDirty), StaticFields)));
            isServer.SetValue(owner, true);
            isHost?.SetValue(owner, true);
            refresh.Invoke(null, new object[] { null, "SECURITY CAMERA" });
            Require(ReadOwnerBool(mainframeType, owner, "IsAlarmOn") &&
                ReadOwnerBool(mainframeType, owner, "IsSecurityAlarmActive") &&
                (float)mainframeType.GetProperty("SecurityAlarmRemaining", InstanceProperties).GetValue(owner) > 0f &&
                (string)mainframeType.GetProperty("SecurityAlarmReason", InstanceProperties).GetValue(owner) == "SECURITY CAMERA",
                "camera alarm did not update owner network variables");
            Require(alarmVariables[0].IsDirty() && alarmVariables[1].IsDirty() && alarmVariables[2].IsDirty(),
                "camera alarm did not mark real NGO alarm variables dirty");
            reset.Invoke(null, null);
            Require(!ReadOwnerBool(mainframeType, owner, "IsAlarmOn"), "camera-owned alarm survived reset");
            setAlarm.Invoke(owner, new object[] { true });
            refresh.Invoke(null, new object[] { null, "CAMERA SABOTAGE" });
            Require(ReadOwnerBool(mainframeType, owner, "IsAlarmOn") &&
                ReadOwnerBool(mainframeType, owner, "IsSecurityAlarmActive") &&
                (string)mainframeType.GetProperty("SecurityAlarmReason", InstanceProperties).GetValue(owner) == "CAMERA SABOTAGE",
                "manual alarm failed camera refresh");
            reset.Invoke(null, null);
            Require(ReadOwnerBool(mainframeType, owner, "IsAlarmOn") &&
                !ReadOwnerBool(mainframeType, owner, "IsSecurityAlarmActive"),
                "camera reset erased an independently owned manual alarm");
            alarmVerified = true;
        }
        finally
        {
            try
            {
                // A failed native assertion must not be hidden by a second reset exception.
                if (alarmVerified)
                {
                    reset.Invoke(null, null);
                    setAlarm.Invoke(owner, new object[] { false });
                }
            }
            finally
            {
                try
                {
                    hook.Unpatch(dirty, HarmonyPatchType.Prefix, hook.Id);
                }
                finally
                {
                    _probeOwner = null;
                    isServer.SetValue(owner, previousServer);
                    if (isHost != null) isHost.SetValue(owner, previousHost);
                }
            }
        }
        record("FIXTURE_MAINFRAME_OWNER physical=" + physicalCount + " owners=" + owners +
               " spawned=true cameraAlarm=pass manualAlarm=preserved state=restored authority=fixture-host transport=dirty-scheduler-only");
    }

    // The game transport is intentionally absent; preserve the real variable setter, dirty bit and
    // CanClientWrite policy while skipping only registration with NetworkManager.BehaviourUpdater.
    static bool SkipOwnerTransportDirty(NetworkVariableBase __instance) =>
        !ReferenceEquals(__instance.GetBehaviour(), _probeOwner);

    static bool ReadOwnerBool(Type mainframeType, Component owner, string name) =>
        (bool)mainframeType.GetProperty(name, InstanceProperties).GetValue(owner);

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("FIXTURE_MAINFRAME_OWNER " + message);
    }
}
