using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

// Authority, object lookup and RPC delivery are emulated; production burn, item construction,
// value application, replay ledger and settlement execute unchanged. This is not a connected-peer test.
public static class WasteDisposalChecks
{
    private const string Waste = "Y4NGZCompany.Contracts.WasteDisposal.";
    private const string Shared = "Y4NGZCompany.Contracts._Shared.";
    private static readonly Dictionary<ulong, NetworkObject> Objects = new Dictionary<ulong, NetworkObject>();
    private static readonly List<object[]> Packets = new List<object[]>();
    internal static bool server = true;
    private static ulong nextId = 100;
    private static Type syncType;
    private static object owner;
    private static RoundManager round;
    private static bool Skip() => false;
    private static bool Server(ref bool __result) { __result = server; return false; }
    private static bool Spawned(NetworkBehaviour __instance, ref bool __result)
    { __result = __instance.GetComponent<NetworkObject>()?.IsSpawned == true; return false; }
    private static bool ObjectId(NetworkBehaviour __instance, ref ulong __result)
    { __result = __instance.GetComponent<NetworkObject>().NetworkObjectId; return false; }
    private static bool Spawn(NetworkObject __instance)
    {
        AccessTools.PropertySetter(typeof(NetworkObject), "NetworkObjectId").Invoke(__instance, new object[] { nextId++ });
        AccessTools.PropertySetter(typeof(NetworkObject), "IsSpawned").Invoke(__instance, new object[] { true });
        Objects[__instance.NetworkObjectId] = __instance;
        return false;
    }
    private static bool Despawn(NetworkObject __instance, bool destroy)
    {
        Objects.Remove(__instance.NetworkObjectId);
        AccessTools.PropertySetter(typeof(NetworkObject), "IsSpawned").Invoke(__instance, new object[] { false });
        if (destroy) UnityEngine.Object.DestroyImmediate(__instance.gameObject);
        return false;
    }
    private static bool Resolve(NetworkObjectReference __instance, ref NetworkObject networkObject, ref bool __result)
    { __result = Objects.TryGetValue(__instance.NetworkObjectId, out networkObject); return false; }
    private static bool Send(NetworkObjectReference reference, ulong revision, int value, bool countInLevel, ClientRpcParams target)
    {
        if (!server) return true;
        Packets.Add(new object[] { reference, revision, value, countInLevel, target });
        return false;
    }
    private static object Get(object o, string name) => AccessTools.Field(o.GetType(), name).GetValue(o);
    private static void Set(object o, string name, object value) => AccessTools.Field(o.GetType(), name).SetValue(o, value);
    private static object Call(object o, string name, params object[] args) => AccessTools.Method(o is Type t ? t : o.GetType(), name).Invoke(o is Type ? null : o, args);
    private static void Variable(object o, string name, object value)
    { object variable = Get(o, name); AccessTools.Property(variable.GetType(), "Value").SetValue(variable, value); }
    private static T Property<T>(object o, string name) => (T)AccessTools.Property(o.GetType(), name).GetValue(o);
    private static void Check(bool good, string row)
    { if (!good) throw new Exception("Waste " + row); Debug.Log("PASS Waste " + row); }
    private static GameObject Root(string name)
    { var root = new GameObject(name); root.SetActive(false); return root; }
    private static void Singleton(Type type, object instance)
    { AccessTools.PropertySetter(type, "Instance").Invoke(null, new[] { instance }); }
    private static object Controller(Assembly assembly)
    {
        var root = Root("Waste fixture"); root.AddComponent<NetworkObject>();
        var controller = root.AddComponent(assembly.GetType(Waste + "WasteDisposalIncineratorController", true));
        ((Behaviour)controller).enabled = false;
        return controller;
    }
    private static GrabbableObject Scrap(int value, Vector3 position)
    {
        var root = Root("Committed scrap"); root.transform.position = position;
        var obj = root.AddComponent<NetworkObject>();
        var item = root.AddComponent<FixtureCargo>(); item.enabled = false;
        item.itemProperties = ScriptableObject.CreateInstance<Item>(); item.itemProperties.isScrap = true;
        item.scrapValue = value; item.grabbable = true; item.grabbableToEnemies = true;
        item.propBody = root.AddComponent<Rigidbody>(); item.propBody.useGravity = false;
        item.propColliders = new Collider[] { root.AddComponent<BoxCollider>() };
        ((BoxCollider)item.propColliders[0]).size = Vector3.one * .1f;
        root.SetActive(true); obj.Spawn(); return item;
    }
    private static void Commit(object controller, GrabbableObject item)
    {
        var type = controller.GetType().GetNestedType("CommittedItem", BindingFlags.NonPublic);
        object capture = Call(type, "Capture", item); Call(capture, "Lock");
        ((IList)Get(controller, "_committed")).Add(capture);
        Variable(controller, "_requiredValue", 100); Variable(controller, "_stagedValue", item.scrapValue);
        Variable(controller, "_stagedCount", 1); Variable(controller, "_state", (byte)1);
    }
    // Imported game MonoScripts cannot be attached directly in an Editor fixture.
    // Only substitute attachable subclasses; the registry still constructs and configures the real item.
    private static PhysicsProp AddPhysicsProp(GameObject root) => root.AddComponent<WasteFixturePhysicsProp>();
    private static ScanNodeProperties AddScanNode(GameObject root) => root.AddComponent<WasteFixtureScanNode>();
    private static IEnumerable<CodeInstruction> AttachableComponents(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var instruction in instructions)
        {
            if (instruction.operand is MethodInfo method && method.DeclaringType == typeof(GameObject) &&
                method.Name == "AddComponent" && method.IsGenericMethod)
            {
                Type type = method.GetGenericArguments()[0];
                string replacement = type == typeof(PhysicsProp) ? nameof(AddPhysicsProp) :
                    type == typeof(ScanNodeProperties) ? nameof(AddScanNode) : null;
                if (replacement != null)
                {
                    instruction.opcode = System.Reflection.Emit.OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(WasteDisposalChecks), replacement);
                }
            }
            yield return instruction;
        }
    }
    public static void Run(Assembly assembly, Harmony harmony)
    {
        var tags = new UnityEditor.SerializedObject(UnityEditor.AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var list = tags.FindProperty("tags");
        foreach (string tag in new[] { "PhysicsProp", "InteractTrigger", "DoNotSet", "Enemy" })
        {
            if (Enumerable.Range(0, list.arraySize).Any(i => list.GetArrayElementAtIndex(i).stringValue == tag)) continue;
            list.InsertArrayElementAtIndex(list.arraySize);
            list.GetArrayElementAtIndex(list.arraySize - 1).stringValue = tag;
        }
        tags.FindProperty("layers").GetArrayElementAtIndex(6).stringValue = "Props";
        tags.FindProperty("layers").GetArrayElementAtIndex(22).stringValue = "ScanNode";
        tags.ApplyModifiedPropertiesWithoutUndo();
        harmony.Patch(AccessTools.PropertyGetter(typeof(NetworkBehaviour), "IsServer"), prefix: new HarmonyMethod(typeof(WasteDisposalChecks), nameof(Server)));
        harmony.Patch(AccessTools.PropertyGetter(typeof(NetworkBehaviour), "IsSpawned"), prefix: new HarmonyMethod(typeof(WasteDisposalChecks), nameof(Spawned)));
        harmony.Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), prefix: new HarmonyMethod(typeof(WasteDisposalChecks), nameof(Skip)));
        harmony.Patch(AccessTools.PropertyGetter(typeof(NetworkBehaviour), "NetworkObjectId"), prefix: new HarmonyMethod(typeof(WasteDisposalChecks), nameof(ObjectId)));
        harmony.Patch(AccessTools.Method(typeof(NetworkObject), "Spawn"), prefix: new HarmonyMethod(typeof(WasteDisposalChecks), nameof(Spawn)));
        harmony.Patch(AccessTools.Method(typeof(NetworkObject), "Despawn"), prefix: new HarmonyMethod(typeof(WasteDisposalChecks), nameof(Despawn)));
        harmony.Patch(AccessTools.Method(typeof(NetworkObjectReference), "TryGet"), prefix: new HarmonyMethod(typeof(WasteDisposalChecks), nameof(Resolve)));
        round = Root("Waste round").AddComponent<FixtureRoundManager>(); Singleton(typeof(RoundManager), round);
        var core = Assembly.Load("Y4NGZCore");
        var dawn = core.GetType("Y4NGZCompany.Core.Compat.DawnLibCompat", true);
        foreach (string method in new[] { "RegisterNetworkPrefab", "RegisterItem", "FixMixerGroups" })
            harmony.Patch(AccessTools.Method(dawn, method), prefix: new HarmonyMethod(typeof(WasteDisposalChecks), nameof(Skip)));
        syncType = assembly.GetType(Shared + "ContractScrapValueSync");
        if (syncType != null)
        {
            var args = Environment.GetCommandLineArgs();
            File.Copy(args[Array.IndexOf(args, "-ingotBundlePath") + 1], Path.Combine(Path.GetDirectoryName(assembly.Location), "y4ngz-slag-ingot.bundle"), true);
            harmony.Patch(AccessTools.Method(syncType, "PublishClientRpc"), prefix: new HarmonyMethod(typeof(WasteDisposalChecks), nameof(Send)));
            harmony.Patch(AccessTools.Method(assembly.GetType(Waste + "ContractSlagIngotItemRegistry", true), "EnsureRegistered"),
                transpiler: new HarmonyMethod(typeof(WasteDisposalChecks), nameof(AttachableComponents)));
            var root = Root("Scrap value owner"); root.AddComponent<NetworkObject>().Spawn(); owner = root.AddComponent(syncType);
            Call(owner, "OnNetworkSpawn");
        }
        // First row deliberately runs on the old assembly too. It fails on missing output, not a missing new symbol.
        object furnace = Controller(assembly);
        var original = Scrap(173, new Vector3(0, 1.05f, .25f)); Commit(furnace, original);
        Call(furnace, "CompleteBurnOnServer");
        var outputs = Objects.Values.Select(o => o.GetComponent<GrabbableObject>()).Where(i => i != null && i.itemProperties.itemName == "Fused Slag Ingot").ToArray();
        Check(outputs.Length == 1 && outputs[0].scrapValue == 173 && original == null,
            "Committed173ReturnsOneFullValueIngot");
        var ingot = outputs[0];
        Check(ingot.grabbable && ingot.itemProperties.isScrap && !ingot.grabbableToEnemies &&
            ingot.GetComponent(assembly.GetType(Waste + "WasteDisposalItemProtection", true)) != null &&
            !(bool)Call(furnace.GetType(), "IsEligibleHeldScrap", ingot), "IngotSellableGrabbableProtected");
        Check(ingot.transform.localScale == Vector3.one && ingot.GetComponent<BoxCollider>().bounds.size.x > .4f &&
            ingot.GetComponentInChildren<ScanNodeProperties>().scrapValue == 173 && ingot.itemProperties.itemIcon != null,
            "AuthoredIngotScaleColliderScanAndIcon");
        Call(furnace, "CompleteBurnOnServer");
        Check(Objects.Values.Count(o => o.GetComponent<PhysicsProp>() != null) == 1 && round.totalScrapValueInLevel == 173,
            "RepeatCompletionDoesNotDuplicateOutputOrTotal");
        object interrupted = Controller(assembly); var retained = Scrap(80, Vector3.right * 5); Commit(interrupted, retained);
        Call(interrupted, "OnNetworkDespawn");
        Check(retained != null && retained.grabbable && retained.propColliders[0].enabled && !retained.propBody.isKinematic &&
            round.totalScrapValueInLevel == 173, "InterruptedBurnRestoresOriginalWithoutOutput");
        retained.NetworkObject.Despawn(true);
        UnityEngine.Object.DestroyImmediate(((Component)furnace).gameObject);
        RunDuration(assembly);
        RunReplay(assembly, ingot);
        RunSettlement(assembly, harmony);
        RunDoorAudio(assembly, harmony);
    }
    private static void RunDuration(Assembly assembly)
    {
        object furnace = Controller(assembly);
        var item = Scrap(173, new Vector3(0, 1.05f, .25f));
        Variable(furnace, "_requiredValue", 100); Variable(furnace, "_doorOpen", false);
        Physics.SyncTransforms();
        Check((bool)Call(furnace, "ServerTryStartBurn", ulong.MaxValue) && Math.Abs(Property<float>(furnace, "CycleDurationSeconds") - 103.8f) < .01f,
            "HostStarts173AtDefaultRate");
        Call(furnace, "OnNetworkDespawn"); UnityEngine.Object.DestroyImmediate(((Component)furnace).gameObject);
        var bepinex = Assembly.Load("BepInEx");
        var config = Activator.CreateInstance(bepinex.GetType("BepInEx.Configuration.ConfigFile", true),
            new object[] { Path.Combine(Application.temporaryCachePath, "waste-native.cfg"), false, null });
        AccessTools.Property(config.GetType(), "SaveOnConfigSet").SetValue(config, false);
        var balance = Activator.CreateInstance(assembly.GetType(Shared + "WasteDisposalBalanceConfig", true),
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new object[] { config }, null);
        var rate = Get(balance, "BurnSecondsPerScrapValue");
        AccessTools.Property(rate.GetType(), "Value").SetValue(rate, 1.25f);
        var balanceField = AccessTools.Field(assembly.GetType("Y4NGZCompany.Bootstrap.ContractsBootstrap", true), "WasteDisposalBalance");
        balanceField.SetValue(null, balance);
        furnace = Controller(assembly); Variable(furnace, "_requiredValue", 100); Variable(furnace, "_doorOpen", false);
        Check((bool)Call(furnace, "ServerTryStartBurn", ulong.MaxValue) && Math.Abs(Property<float>(furnace, "CycleDurationSeconds") - 216.25f) < .01f,
            "HostRate125Latches21625Seconds");
        Variable(furnace, "_burnEndServerTime", Time.timeAsDouble + 42d);
        Call(furnace, "ServerPauseBurn");
        float remaining = Property<float>(furnace, "RemainingSeconds");
        AccessTools.Property(rate.GetType(), "Value").SetValue(rate, 9f);
        Call(furnace, "ServerResumeBurn");
        Check(Math.Abs(Property<float>(furnace, "RemainingSeconds") - remaining) < .1f && remaining > 41f && remaining <= 42.1f,
            "PauseResumePreservesCommittedRemainder");
        server = false;
        Check(Property<float>(furnace, "CycleDurationSeconds") == 216.25f && Math.Abs(Property<float>(furnace, "RemainingSeconds") - remaining) < .1f,
            "ClientReadsReplicatedDurationAndDeadline");
        server = true; Call(furnace, "OnNetworkDespawn"); item.NetworkObject.Despawn(true);
        balanceField.SetValue(null, null);
    }
    private static void Deliver(object client, object[] packet) { server = false; Call(client, "PublishClientRpc", packet); }
    private static object Client()
    { var root = Root("Scrap client"); root.AddComponent<NetworkObject>().Spawn(); return root.AddComponent(syncType); }
    private static void RunReplay(Assembly assembly, GrabbableObject ingot)
    {
        server = true;
        Check((bool)Call(syncType, "PublishServer", ingot, 173, true) && round.totalScrapValueInLevel == 173,
            "HostDuplicatePublicationCountsOnce");
        object[] packet = Packets[0]; ulong id = ingot.NetworkObjectId;
        Objects.Remove(id); round.totalScrapValueInLevel = 0;
        object client = Client(); Deliver(client, packet); Call(client, "LateUpdate");
        Check(round.totalScrapValueInLevel == 0, "PendingReferenceDoesNotCountBeforeSpawn");
        var replica = Scrap(0, Vector3.right * 10); ulong temporary = replica.NetworkObjectId;
        Objects.Remove(temporary); AccessTools.PropertySetter(typeof(NetworkObject), "NetworkObjectId").Invoke(replica.NetworkObject, new object[] { id });
        Objects[id] = replica.NetworkObject;
        Call(client, "LateUpdate"); Deliver(client, packet);
        Check(replica.scrapValue == 173 && round.totalScrapValueInLevel == 173, "ClientPendingThenDuplicateAppliesOnce");
        // Late join uses the actual targeted snapshot entrypoint after the source furnace is gone.
        server = true; Packets.Clear();
        Call(owner, "RequestReplayServerRpc", new ServerRpcParams { Receive = new ServerRpcReceiveParams { SenderClientId = 77 } });
        Check(Packets.Count == 1 && ((ClientRpcParams)Packets[0][4]).Send.TargetClientIds.Single() == 77,
            "LateJoinSnapshotTargetsRequester");
        object late = Client(); round.totalScrapValueInLevel = 0; replica.scrapValue = 0;
        Deliver(late, Packets[0]); Deliver(late, Packets[0]);
        Check(replica.scrapValue == 173 && round.totalScrapValueInLevel == 173, "LateJoinRestoresValueOnce");
        Call(late, "RetireClientRpc", id, (ulong)packet[1]);
        replica.scrapValue = 5; Deliver(late, packet); Call(late, "LateUpdate");
        Check(replica.scrapValue == 5 && round.totalScrapValueInLevel == 173, "RetiredIdRejectsStaleReplay");
        object[] newer = (object[])packet.Clone(); newer[1] = (ulong)packet[1] + 1; newer[2] = 44;
        Deliver(late, newer); Deliver(late, packet);
        Check(replica.scrapValue == 44 && round.totalScrapValueInLevel == 217, "ReusedIdAcceptsOnlyNewRevision");
        server = true;
        var cargo = Scrap(0, Vector3.right * 20);
        Check((bool)Call(syncType, "PublishServer", cargo, 81, false) && cargo.scrapValue == 81 && round.totalScrapValueInLevel == 217,
            "BlacksitePolicyPublishesWithoutAddingHostTotal");
        object[] cargoPacket = Packets.Last(); cargo.scrapValue = 0;
        Deliver(late, cargoPacket); Deliver(late, cargoPacket);
        Check(cargo.scrapValue == 81 && round.totalScrapValueInLevel == 217, "BlacksitePolicyPreservesClientTotal");
        server = true; cargo.NetworkObject.Despawn(true); Call(owner, "LateUpdate"); Packets.Clear();
        Call(owner, "RequestReplayServerRpc", new ServerRpcParams { Receive = new ServerRpcReceiveParams { SenderClientId = 77 } });
        Check(Packets.Count == 1 && ((NetworkObjectReference)Packets[0][0]).NetworkObjectId == id,
            "DespawnedCargoExcludedFromLateJoinSnapshot");
        var pending = Scrap(0, Vector3.right * 30);
        object[] unresolved = (object[])packet.Clone(); unresolved[0] = new NetworkObjectReference(pending.NetworkObject);
        unresolved[1] = 99UL; Objects.Remove(pending.NetworkObjectId);
        Deliver(late, unresolved);
        Call(late, "OnNetworkDespawn");
        Check(((IDictionary)Get(late, "_entries")).Count == 0, "DisconnectClearsPendingAndAppliedState");
        Objects[pending.NetworkObjectId] = pending.NetworkObject; Call(late, "LateUpdate");
        Check(pending.scrapValue == 0 && round.totalScrapValueInLevel == 217, "DisconnectDoesNotApplyPreviouslyPendingValue");
        server = true; Call(owner, "OnNetworkDespawn");
        Check(((IDictionary)Get(owner, "_entries")).Count == 0 && !(bool)AccessTools.Property(syncType, "Ready").GetValue(null),
            "RoundOwnerDespawnClearsLedger");
    }
    // The current moon's reward plan, a single quota_percent:10 (Core types are reached by name).
    private static object rewardPlan;
    private static bool RewardPlan(ref object __result) { __result = rewardPlan; return false; }
    private static void RunSettlement(Assembly assembly, Harmony harmony)
    {
        var state = assembly.GetType(Shared + "MoonContractRoundEndState", true);
        var rules = assembly.GetTypes().Single(t => t.Name == "QuotaOverhaulRules");
        var core = Assembly.Load("Y4NGZCore");
        Type effectType = core.GetType("Y4NGZCore.Modules.Quota.ContractEffect", true);
        Type kindType = core.GetType("Y4NGZCore.Modules.Quota.ContractEffectKind", true);
        Type directionType = core.GetType("Y4NGZCore.Modules.Quota.ContractEffectDirection", true);
        Type planType = core.GetType("Y4NGZCore.Modules.Quota.ContractEffectPlan", true);
        Array effects = Array.CreateInstance(effectType, 1);
        effects.SetValue(AccessTools.Constructor(effectType, new[] { kindType, typeof(double) })
            .Invoke(new object[] { Enum.Parse(kindType, "QuotaPercent"), 10d }), 0);
        rewardPlan = AccessTools.Constructor(planType, new[] { directionType, effectType.MakeArrayType() })
            .Invoke(new object[] { Enum.Parse(directionType, "Reward"), effects });
        harmony.Patch(AccessTools.Method(rules, "IsServerRuntime"), prefix: new HarmonyMethod(typeof(WasteDisposalChecks), nameof(Server)));
        harmony.Patch(AccessTools.Method(assembly.GetType(Shared + "MoonContractState", true), "GetContractEffectPlanForCurrentMoon",
                new[] { directionType, typeof(bool) }),
            prefix: new HarmonyMethod(typeof(WasteDisposalChecks), nameof(RewardPlan)));
        harmony.Patch(AccessTools.Method(typeof(TimeOfDay), "UpdateProfitQuotaCurrentTime"), prefix: new HarmonyMethod(typeof(WasteDisposalChecks), nameof(Skip)));
        var time = Root("Settlement time").AddComponent<FixtureTimeOfDay>(); Singleton(typeof(TimeOfDay), time); time.profitQuota = 500;
        Singleton(typeof(StartOfRound), Root("Settlement round").AddComponent<FixtureRound>());
        object outcome = Activator.CreateInstance(state.GetNestedType("Outcome", BindingFlags.NonPublic));
        Set(outcome, "HasContract", true); Set(outcome, "Completed", true); Set(outcome, "HazardPayChecked", true);
        Set(outcome, "Type", Enum.Parse(AccessTools.Field(outcome.GetType(), "Type").FieldType, "WasteDisposal"));
        // A host capture stamps the host's quota verdict on the outcome; settlement reads that stamp.
        Set(outcome, "Ownership", AccessTools.Property(rules, "Ownership").GetValue(null));
        AccessTools.Field(state, "_pending").SetValue(null, outcome); AccessTools.Field(state, "_hasPending").SetValue(null, true);
        Call(state, "ApplyEndOfRoundEffects", false);
        outcome = AccessTools.Field(state, "_pending").GetValue(null);
        Check((int)Get(outcome, "RewardAmount") == 50 && time.profitQuota == 450, "OrdinaryTierRewardIndependentOf173Ingot");
        Call(state, "ApplyEndOfRoundEffects", false);
        Check(time.profitQuota == 450, "SettlementAppliesOnce");
        QuotaYieldChecks.Run(assembly, harmony);
    }
    private static readonly List<AudioClip> Played = new List<AudioClip>();
    private static void ObserveOneShot(AudioClip clip) => Played.Add(clip);
    private static int doorWarnings;
    private static void ObserveWarning(object data)
    { if (data.ToString().Contains("Required audio unavailable: door_open.wav")) doorWarnings++; }
    private static void RunDoorAudio(Assembly assembly, Harmony harmony)
    {
        var args = Environment.GetCommandLineArgs();
        string path = Path.Combine(Path.GetDirectoryName(args[Array.IndexOf(args, "-ingotBundlePath") + 1]), "y4ngz-contracted-audio.bundle");
        var bundle = AssetBundle.LoadFromFile(path);
        var open = bundle.LoadAsset<AudioClip>("contracts/wastedisposal/door_open.wav");
        var close = bundle.LoadAsset<AudioClip>("contracts/wastedisposal/door_close.wav");
        Check(open != null && close != null && open.length > 2f && open.length < 3f, "BundledDoorClipsLoadWithFiniteDuration");
        var root = new GameObject("Door audio");
        var audio = root.AddComponent(assembly.GetType(Waste + "WasteDisposalIncineratorAudio", true));
        Set(audio, "_oneShot", root.AddComponent<AudioSource>()); Set(audio, "_doorOpenClip", open); Set(audio, "_doorClose", close);
        harmony.Patch(AccessTools.Method(typeof(AudioSource), "PlayOneShot", new[] { typeof(AudioClip), typeof(float) }),
            prefix: new HarmonyMethod(typeof(WasteDisposalChecks), nameof(ObserveOneShot)));
        Call(audio, "SetDoorOpen", true); Call(audio, "SetAshDoorOpen", false);
        Check(Played.Count == 0, "InitialDoorStateSilent");
        Call(audio, "SetDoorOpen", false); Call(audio, "SetDoorOpen", false); Call(audio, "SetDoorOpen", true);
        Call(audio, "SetAshDoorOpen", true); Call(audio, "SetAshDoorOpen", true); Call(audio, "SetAshDoorOpen", false);
        Check(Played.SequenceEqual(new[] { close, open, open, close }), "FeedAndAshTransitionsPlayCorrectCueOnce");
        var logField = AccessTools.Field(assembly.GetType("Y4NGZCompany.Bootstrap.ContractsBootstrap", true), "Log");
        var loggerType = Assembly.Load("BepInEx").GetType("BepInEx.Logging.ManualLogSource", true);
        var logger = Activator.CreateInstance(loggerType, new object[] { "Waste fixture" });
        harmony.Patch(AccessTools.Method(loggerType, "LogWarning"), prefix: new HarmonyMethod(typeof(WasteDisposalChecks), nameof(ObserveWarning)));
        logField.SetValue(null, logger);
        Set(audio, "_doorOpenClip", null);
        Call(audio, "SetAshDoorOpen", true); Call(audio, "SetAshDoorOpen", false); Call(audio, "SetAshDoorOpen", true);
        Check(doorWarnings == 1, "MissingRequiredDoorClipWarnsOnce");
        logField.SetValue(null, null); ((IDisposable)logger).Dispose();
        UnityEngine.Object.DestroyImmediate(root); bundle.Unload(true);
    }
}
