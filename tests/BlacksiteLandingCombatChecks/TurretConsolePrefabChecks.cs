using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

// TurretConsole check (-Check TurretConsole, needs -shipSystemsAssembly, defaulted by RunNative): the turret console's network
// prefab template and the copy NGO's client spawn path makes of it. NetworkSpawnManager.InstantiateNetworkPrefab is
// Object.Instantiate(networkPrefab) with no parent and no SetActive, so a copy is active only when the template root is; an
// inactive copy never runs its NetworkBehaviours' network spawn (NetworkObject.InvokeBehaviourNetworkSpawn skips a behaviour that
// is not isActiveAndEnabled) and never runs TurretConsole.OnEnable. The row runs production's private
// TurretConsoleFurnitureRegistry.EnsurePrefabBuilt, takes the template it caches, instantiates it that way and asserts the copy.
// Every ShipSystems type and member is reached by name, so the row compiles against any ShipSystems build.
// What the fixture owns: an inactive FixtureRound as StartOfRound.Instance with an elevatorTransform (vanilla
// AutoParentToShip.Awake dereferences it) and an unlockables list holding one entry, the registry's unlockable id set to that
// entry so ConfigureSpawned skips the external furniture registration, the GameObject.AddComponent(Type) redirect to attachable
// subclasses of the vanilla components the template carries, and a non-skipping Harmony prefix on TurretConsole.OnEnable that
// counts calls per instance. The sidecar bundle is not staged (no Assets folder beside the fixture copy of the DLL), so the real
// builder takes its generated housing and anchors. Every static the row touches is snapshotted first and put back after it.
public static class TurretConsolePrefabChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const string Ns = "Y4NGZCompany.ShipSystems.";
    private static readonly Dictionary<Type, Type> Attachable = new Dictionary<Type, Type>
    {
        { typeof(AutoParentToShip), typeof(FixtureAutoParent) },
        { typeof(PlaceableShipObject), typeof(FixturePlaceable) },
        { typeof(InteractTrigger), typeof(FixtureInteractTrigger) },
    };
    private static readonly Dictionary<int, int> EnableCalls = new Dictionary<int, int>();

    private static void AttachableComponent(ref Type __0)
    {
        if (__0 != null && Attachable.TryGetValue(__0, out Type attachable))
            __0 = attachable;
    }

    private static void CountEnable(MonoBehaviour __instance)
    {
        int id = __instance.GetInstanceID();
        EnableCalls.TryGetValue(id, out int calls);
        EnableCalls[id] = calls + 1;
    }

    private static int Calls(UnityEngine.Object instance) => EnableCalls.TryGetValue(instance.GetInstanceID(), out int calls) ? calls : 0;

    private static void Require(bool good, string message)
    {
        if (!good)
            throw new Exception(message);
    }

    public static int Run(Assembly shipSystems)
    {
        if (shipSystems == null)
            throw new ArgumentException("-Check TurretConsole needs -shipSystemsAssembly with the candidate Y4NGZShipSystems.dll (RunNative.ps1 -ShipSystemsAssembly); it never loads a deployed profile copy.");
        string candidateCopy = Path.GetFullPath(Path.Combine(Application.dataPath, "../fixture/Y4NGZShipSystems.dll"));
        if (!string.Equals(Path.GetFullPath(shipSystems.Location), candidateCopy, StringComparison.OrdinalIgnoreCase))
            throw new Exception("TurretConsole: Y4NGZShipSystems loaded from " + shipSystems.Location + ", not the candidate's fixture copy " + candidateCopy);
        Debug.Log("TurretConsole inputs: shipSystems=" + shipSystems.Location + " <= " + BlacksiteHandoffChecks.ShipSystemsCandidate
            + " bundleStaged=" + Directory.Exists(Path.Combine(Path.GetDirectoryName(candidateCopy), "Assets")));

        Type registryType = shipSystems.GetType(Ns + "Turret.TurretConsoleFurnitureRegistry", true);
        Type consoleType = shipSystems.GetType(Ns + "Turret.TurretConsole", true);
        Type turretType = shipSystems.GetType(Ns + "Turret.ShipTurret", true);
        Type specType = shipSystems.GetType(Ns + "Turret.TurretConsoleSpec", true);
        Type sidecarType = shipSystems.GetType(Ns + "Assets.SidecarBundle", true);
        MethodInfo ensure = registryType.GetMethod("EnsurePrefabBuilt", Members)
            ?? throw new Exception("TurretConsole: TurretConsoleFurnitureRegistry lost EnsurePrefabBuilt.");
        FieldInfo prefabField = registryType.GetField("_prefab", Members) ?? throw new Exception("TurretConsole: TurretConsoleFurnitureRegistry lost _prefab.");
        FieldInfo idField = registryType.GetField("_unlockableId", Members) ?? throw new Exception("TurretConsole: TurretConsoleFurnitureRegistry lost _unlockableId.");
        MethodInfo onEnable = consoleType.GetMethod("OnEnable", Members) ?? throw new Exception("TurretConsole: TurretConsole lost OnEnable.");

        var statics = new List<Action>();
        Type fuelType = shipSystems.GetType(Ns + "Fuel.FuelRuntimeUtility", true);
        foreach (Type type in new[] { registryType, consoleType, turretType, sidecarType, fuelType })
            Snapshot(type, statics);
        PropertyInfo instance = typeof(StartOfRound).GetProperty("Instance", Members);
        StartOfRound savedRound = StartOfRound.Instance;
        var harmony = new Harmony("y4ngz.turret-console-prefab-fixture");
        var created = new List<UnityEngine.Object>();
        GameObject template = null, clone = null;
        FieldInfo fallbackField = registryType.GetField("_fallbackMaterial", Members) ?? throw new Exception("TurretConsole: TurretConsoleFurnitureRegistry lost _fallbackMaterial.");
        object savedFallback = fallbackField.GetValue(null);
        // The build's template and holder are found by name, not through the parent link a regression can break.
        string prefabName = (string)specType.GetField("PrefabName", Members).GetRawConstantValue();
        var builtBefore = new HashSet<int>(BuiltObjects(prefabName).Select(o => o.GetInstanceID()));
        EnableCalls.Clear();
        try
        {
            var fixtureHolder = new GameObject("TurretConsoleFixtureRound");
            fixtureHolder.SetActive(false);
            created.Add(fixtureHolder);
            var elevator = new GameObject("TurretConsoleFixtureElevator");
            elevator.transform.SetParent(fixtureHolder.transform, false);
            var round = fixtureHolder.AddComponent<FixtureRound>();
            round.elevatorTransform = elevator.transform;
            var list = ScriptableObject.CreateInstance<FixtureUnlockables>();
            created.Add(list);
            list.unlockables.Add(new UnlockableItem { unlockableName = "TurretConsoleFixture", IsPlaceable = true, placedPosition = Vector3.zero });
            round.unlockablesList = list;
            instance.SetValue(null, round);
            idField.SetValue(null, 0);
            prefabField.SetValue(null, null);

            harmony.Patch(AccessTools.Method(typeof(GameObject), "AddComponent", new[] { typeof(Type) }),
                prefix: new HarmonyMethod(typeof(TurretConsolePrefabChecks), nameof(AttachableComponent)));
            harmony.Patch(onEnable, prefix: new HarmonyMethod(typeof(TurretConsolePrefabChecks), nameof(CountEnable)));

            // The registry builds its template with whatever the production call at plugin load meets: no listening NetworkManager.
            var buildLogged = new List<string>();
            Application.LogCallback captureBuild = (condition, stack, type) =>
            {
                if (type == LogType.Exception)
                    buildLogged.Add(condition);
            };
            Application.logMessageReceived += captureBuild;
            try { ensure.Invoke(null, null); }
            catch (TargetInvocationException e) { throw new Exception("TurretConsole: EnsurePrefabBuilt threw " + e.InnerException); }
            finally { Application.logMessageReceived -= captureBuild; }
            template = (GameObject)prefabField.GetValue(null);
            Require(template != null, "TurretConsole: EnsurePrefabBuilt left no template in _prefab.");
            Require(buildLogged.Count == 0, "TurretConsole template build logged " + buildLogged.Count + " exception(s), first: " + (buildLogged.Count > 0 ? buildLogged[0] : ""));
            Component templateConsole = template.GetComponent(consoleType)
                ?? throw new Exception("TurretConsole: the template root carries no TurretConsole.");

            // NetworkSpawnManager.InstantiateNetworkPrefab on a client: Object.Instantiate(networkPrefab), nothing else.
            var logged = new List<string>();
            Application.LogCallback capture = (condition, stack, type) =>
            {
                if (type == LogType.Exception)
                    logged.Add(condition);
            };
            Application.logMessageReceived += capture;
            try { clone = UnityEngine.Object.Instantiate(template); }
            finally { Application.logMessageReceived -= capture; }

            Require(clone.activeInHierarchy, "TurretConsole clone inactive: Object.Instantiate(template) with no parent and no SetActive gave a clone with activeInHierarchy=False (template activeSelf="
                + template.activeSelf + " activeInHierarchy=" + template.activeInHierarchy + "); NGO's client spawn never activates it, so its NetworkBehaviours get no network identity.");
            Require(logged.Count == 0, "TurretConsole clone threw while it enabled: " + logged.Count + " exception(s) logged, first: " + (logged.Count > 0 ? logged[0] : ""));

            NetworkBehaviour[] behaviours = clone.GetComponentsInChildren<NetworkBehaviour>(true);
            string dormant = string.Join(", ", behaviours.Where(b => !b.isActiveAndEnabled).Select(b => b.GetType().Name + " on " + b.gameObject.name).ToArray());
            Require(dormant.Length == 0, "TurretConsole clone NetworkBehaviour not active: " + dormant + " is not isActiveAndEnabled, so NetworkObject.InvokeBehaviourNetworkSpawn skips it.");
            Require(behaviours.Any(b => b is InteractTrigger), "TurretConsole clone has no InteractTrigger among its " + behaviours.Length + " NetworkBehaviour(s).");
            Require(behaviours.Any(b => b is AutoParentToShip), "TurretConsole clone has no AutoParentToShip among its " + behaviours.Length + " NetworkBehaviour(s).");

            Component cloneConsole = clone.GetComponent(consoleType) ?? throw new Exception("TurretConsole: the clone root carries no TurretConsole.");
            Require(Calls(templateConsole) == 0, "TurretConsole template woke: its OnEnable ran " + Calls(templateConsole) + " time(s), want 0 (the template must stay under an inactive holder).");
            Require(Calls(cloneConsole) == 1, "TurretConsole clone OnEnable ran " + Calls(cloneConsole) + " time(s), want exactly 1.");

            Require(clone.hideFlags == HideFlags.None, "TurretConsole clone hideFlags are " + clone.hideFlags + ", want None (vanilla's FindObjectsOfType sweeps skip DontSave objects).");
            Require(template.hideFlags == HideFlags.HideAndDontSave, "TurretConsole template hideFlags are " + template.hideFlags + ", want HideAndDontSave.");

            foreach (string member in new[] { "VisualRoot", "OperatorAnchor", "OperatorStand", "Trigger", "Placeable", "Parent" })
            {
                object value = (consoleType.GetField(member, Members)?.GetValue(cloneConsole)) ?? consoleType.GetProperty(member, Members)?.GetValue(cloneConsole);
                Component part = value as Component;
                Require(part != null, "TurretConsole clone reference " + member + " is unresolved after OnEnable.");
                Require(part.transform.IsChildOf(clone.transform), "TurretConsole clone reference " + member + " points outside the clone (" + part.transform.root.name + "/" + part.name + ").");
                Require(!part.transform.IsChildOf(template.transform), "TurretConsole clone reference " + member + " points into the template.");
            }

            string holderName = (string)specType.GetField("PrefabName", Members).GetRawConstantValue() + "Holder";
            Transform templateParent = template.transform.parent;
            Require(templateParent != null && templateParent.name == holderName && !templateParent.gameObject.activeSelf,
                "TurretConsole template is not under its inactive holder: parent=" + (templateParent != null ? templateParent.name + " activeSelf=" + templateParent.gameObject.activeSelf : "<none>") + ", want " + holderName + " inactive.");
            NetworkObject templateIdentity = template.GetComponent<NetworkObject>();
            Require(templateIdentity != null && templateIdentity.AutoObjectParentSync, "TurretConsole template NetworkObject.AutoObjectParentSync is not true after the build.");
            Debug.Log("PASS turret console template clone is live (TurretConsole)");
            return 1;
        }
        finally
        {
            harmony.UnpatchSelf();
            if (clone != null)
                UnityEngine.Object.DestroyImmediate(clone);
            DestroyBuilt(prefabField, prefabName, builtBefore);
            foreach (UnityEngine.Object made in created)
                if (made != null)
                    UnityEngine.Object.DestroyImmediate(made);
            // The generated housing's material, when this row's build created it.
            if (fallbackField.GetValue(null) is UnityEngine.Object fallback && fallback != null && !ReferenceEquals(fallback, savedFallback))
                UnityEngine.Object.DestroyImmediate(fallback);
            foreach (Action restore in statics)
                restore();
            instance.SetValue(null, savedRound);
            EnableCalls.Clear();
        }
    }

    // A template built before a throw (never one that existed before the row), its holder, then whatever the build left under
    // its names (a detached template, its hidden holder).
    private static void DestroyBuilt(FieldInfo prefabField, string prefabName, HashSet<int> builtBefore)
    {
        if (prefabField.GetValue(null) is GameObject built && built != null && built.scene.IsValid() && !builtBefore.Contains(built.GetInstanceID()))
        {
            Transform builtParent = built.transform.parent;
            if (builtParent != null && builtParent.gameObject.scene.IsValid() && !builtBefore.Contains(builtParent.gameObject.GetInstanceID()))
                UnityEngine.Object.DestroyImmediate(builtParent.gameObject);
            if (built != null)
                UnityEngine.Object.DestroyImmediate(built);
        }
        foreach (GameObject leftover in BuiltObjects(prefabName))
            if (leftover != null && !builtBefore.Contains(leftover.GetInstanceID()))
                UnityEngine.Object.DestroyImmediate(leftover);
    }

    private static bool SkipRegistration() => false;

    // The id the copy's AutoParentToShip.Awake sees, recorded with the vanilla body skipped (it would dereference the ship).
    private static readonly List<int> CopyAwakeIds = new List<int>();
    private static string _copyName;

    private static bool CaptureCopyAwake(AutoParentToShip __instance)
    {
        if (__instance.gameObject.name == _copyName)
            CopyAwakeIds.Add(__instance.unlockableID);
        return false;
    }

    private sealed class LateJoin
    {
        internal GameObject Template;
        internal UnlockableItem Console;
        internal List<MethodInfo> StartOfRoundHooks, TerminalHooks;
        internal PropertyInfo Instance;
        internal string PrefabName;
        internal List<HiddenFurniture> Hidden;
    }

    // The fuel chute's or the exterior battery's registry state the row presets: a template the registry stamps, its item, and the
    // stamp DawnLib's insert puts on that template in the current session.
    private sealed class HiddenFurniture
    {
        internal string Label;
        internal GameObject Template;
        internal UnlockableItem Item;
        internal int Stale;
    }

    // -Check TurretConsole, second row: a late joiner's console copy. DawnLib's Terminal.Awake hook inserts the hidden furniture
    // entries and stamps each template's AutoParentToShip and PlaceableShipObject unlockableID with the list count after the
    // Add, one past the entry's own index. Netcode then makes the copy from that template, and vanilla's AutoParentToShip.Awake
    // reads the id inside Instantiate. The row emulates the scene load with the plugin's own StartOfRound.Awake and Terminal.Awake
    // postfixes (found by reflection: every static [HarmonyPostfix] of the ShipSystems assembly whose [HarmonyPatch] targets
    // those methods, so no method name is assumed), in both orders, with the console entry last in the list and with another
    // mod's entry after it, over two sessions that keep the registry's statics. After every hook the list count must be
    // unchanged; the copy must wake with the console's own list index. The fuel chute and the exterior battery are inserted and
    // stamped by the same emulated DawnLib hook, and after the hooks their templates must still carry that stale stamp: the early
    // stamp covers the console only (the chute's replica lookup matches by that id, so an early stamp would wake the chute on clients).
    // What the fixture owns beyond the first row: the registry's DawnLib definition is preset as done (_dawnUnlockableDefined) and its
    // definition step run before any ship exists, as at plugin load, so the entry DawnLib inserts is the registry's own item;
    // a Harmony prefix on AutoParentToShip.Awake records the copy's id and skips the vanilla body; ShipFurnitureUnlockable.EnsureAllRegistered
    // is skipped, since a candidate whose copy calls it from OnEnable would build the other furniture.
    // The chute and battery registries get a fixture template (an AutoParentToShip root and an inactive PlaceableShipObject child
    // on attachable subclasses) in their own _prefab, so their EnsureRegistered would restamp it, and an item named as the registry
    // names its entry, so a by-name lookup finds the inserted entry. Their statics are snapshotted with the console's.
    public static int RunLateJoinStamp(Assembly shipSystems)
    {
        if (shipSystems == null)
            throw new ArgumentException("-Check TurretConsole needs -shipSystemsAssembly with the candidate Y4NGZShipSystems.dll (RunNative.ps1 -ShipSystemsAssembly); it never loads a deployed profile copy.");
        Type registryType = shipSystems.GetType(Ns + "Turret.TurretConsoleFurnitureRegistry", true);
        Type consoleType = shipSystems.GetType(Ns + "Turret.TurretConsole", true);
        Type turretType = shipSystems.GetType(Ns + "Turret.ShipTurret", true);
        Type specType = shipSystems.GetType(Ns + "Turret.TurretConsoleSpec", true);
        Type sidecarType = shipSystems.GetType(Ns + "Assets.SidecarBundle", true);
        Type fuelType = shipSystems.GetType(Ns + "Fuel.FuelRuntimeUtility", true);
        Type chuteType = shipSystems.GetType(Ns + "Fuel.FuelChuteFurnitureRegistry", true);
        Type batteryType = shipSystems.GetType(Ns + "Power.BatteryFurnitureRegistry", true);
        MethodInfo ensure = registryType.GetMethod("EnsurePrefabBuilt", Members) ?? throw new Exception("TurretConsole: TurretConsoleFurnitureRegistry lost EnsurePrefabBuilt.");
        MethodInfo define = registryType.GetMethod("EnsureUnlockableDefined", Members) ?? throw new Exception("TurretConsole: TurretConsoleFurnitureRegistry lost EnsureUnlockableDefined.");
        FieldInfo prefabField = registryType.GetField("_prefab", Members) ?? throw new Exception("TurretConsole: TurretConsoleFurnitureRegistry lost _prefab.");
        FieldInfo idField = registryType.GetField("_unlockableId", Members) ?? throw new Exception("TurretConsole: TurretConsoleFurnitureRegistry lost _unlockableId.");
        FieldInfo itemField = registryType.GetField("_unlockable", Members) ?? throw new Exception("TurretConsole: TurretConsoleFurnitureRegistry lost _unlockable.");
        FieldInfo dawnField = registryType.GetField("_dawnUnlockableDefined", Members) ?? throw new Exception("TurretConsole: TurretConsoleFurnitureRegistry lost _dawnUnlockableDefined.");
        FieldInfo fallbackField = registryType.GetField("_fallbackMaterial", Members) ?? throw new Exception("TurretConsole: TurretConsoleFurnitureRegistry lost _fallbackMaterial.");
        MethodInfo registerAll = shipSystems.GetType(Ns + "Layout.ShipFurnitureUnlockable", true).GetMethod("EnsureAllRegistered", Members);
        string prefabName = (string)specType.GetField("PrefabName", Members).GetRawConstantValue();

        var late = new LateJoin
        {
            Instance = typeof(StartOfRound).GetProperty("Instance", Members),
            PrefabName = prefabName,
            StartOfRoundHooks = DiscoverHooks(shipSystems, typeof(StartOfRound)),
            TerminalHooks = DiscoverHooks(shipSystems, typeof(Terminal)),
        };
        Require(late.StartOfRoundHooks.Count > 0, "TurretConsole: no [HarmonyPostfix] targeting StartOfRound.Awake found in the ShipSystems assembly.");

        var statics = new List<Action>();
        foreach (Type type in new[] { registryType, consoleType, turretType, sidecarType, fuelType, chuteType, batteryType })
            Snapshot(type, statics);
        StartOfRound savedRound = StartOfRound.Instance;
        object savedFallback = fallbackField.GetValue(null);
        var builtBefore = new HashSet<int>(BuiltObjects(prefabName).Select(o => o.GetInstanceID()));
        var harmony = new Harmony("y4ngz.turret-console-latejoin-fixture");
        var created = new List<UnityEngine.Object>();
        _copyName = prefabName + "(Clone)";
        CopyAwakeIds.Clear();
        try
        {
            idField.SetValue(null, -1);
            itemField.SetValue(null, null);
            prefabField.SetValue(null, null);
            dawnField.SetValue(null, true);
            late.Instance.SetValue(null, null);

            harmony.Patch(AccessTools.Method(typeof(GameObject), "AddComponent", new[] { typeof(Type) }),
                prefix: new HarmonyMethod(typeof(TurretConsolePrefabChecks), nameof(AttachableComponent)));
            harmony.Patch(AccessTools.Method(typeof(AutoParentToShip), "Awake"),
                prefix: new HarmonyMethod(typeof(TurretConsolePrefabChecks), nameof(CaptureCopyAwake)));
            if (registerAll != null)
                harmony.Patch(registerAll, prefix: new HarmonyMethod(typeof(TurretConsolePrefabChecks), nameof(SkipRegistration)));

            // Plugin load: the template and the registry's item exist before any ship does; DawnLib later inserts that item.
            try
            {
                ensure.Invoke(null, null);
                define.Invoke(null, null);
            }
            catch (TargetInvocationException e) { throw new Exception("TurretConsole: the registry's plugin-load build threw " + e.InnerException); }
            late.Template = (GameObject)prefabField.GetValue(null);
            late.Console = (UnlockableItem)itemField.GetValue(null);
            Require(late.Template != null && late.Console != null, "TurretConsole: the registry's plugin-load build left no template or no unlockable item.");
            late.Hidden = new List<HiddenFurniture>
            {
                PrepareHidden(chuteType, "chute", created),
                PrepareHidden(batteryType, "battery", created),
            };

            foreach (bool otherAfter in new[] { false, true })
                foreach (bool terminalFirst in new[] { true, false })
                    for (int session = 1; session <= 2; session++)
                        LateJoinSession(late, otherAfter, terminalFirst, session);
            Debug.Log("PASS turret console late-join copy wakes with its own unlockable id (TurretConsole)");
            return 1;
        }
        finally
        {
            harmony.UnpatchSelf();
            DestroyBuilt(prefabField, prefabName, builtBefore);
            foreach (UnityEngine.Object made in created)
                if (made != null)
                    UnityEngine.Object.DestroyImmediate(made);
            if (fallbackField.GetValue(null) is UnityEngine.Object fallback && fallback != null && !ReferenceEquals(fallback, savedFallback))
                UnityEngine.Object.DestroyImmediate(fallback);
            foreach (Action restore in statics)
                restore();
            late.Instance.SetValue(null, savedRound);
            CopyAwakeIds.Clear();
            _copyName = null;
        }
    }

    // One session of the joiner's scene load, then Netcode's copy. The statics of the registry carry over from the session before.
    private static void LateJoinSession(LateJoin late, bool otherAfter, bool terminalFirst, int session)
    {
        string label = (otherAfter ? "another mod's entry after ours" : "ours last") + ", " + (terminalFirst ? "Terminal hooks first" : "StartOfRound hooks first") + ", session " + session;
        var round = new GameObject("TurretConsoleLateJoinRound");
        round.SetActive(false);
        var elevator = new GameObject("TurretConsoleLateJoinElevator");
        elevator.transform.SetParent(round.transform, false);
        var fixtureRound = round.AddComponent<FixtureRound>();
        fixtureRound.elevatorTransform = elevator.transform;
        var list = ScriptableObject.CreateInstance<FixtureUnlockables>();
        fixtureRound.unlockablesList = list;
        GameObject copy = null;
        try
        {
            // A different index every session, so an id kept from the session before is wrong in this one.
            for (int i = 0; i < 1 + 2 * session; i++)
                list.unlockables.Add(new UnlockableItem { unlockableName = "LateJoinFiller" + i });

            if (terminalFirst)
            {
                // DawnLib's Terminal.Awake ran before ours; no ship is current yet.
                DawnInsert(late, list, otherAfter, out int stale0, out int index0);
                RunHooks(late.TerminalHooks, fixtureRound, list, label + ", Terminal hooks with no StartOfRound");
                late.Instance.SetValue(null, fixtureRound);
                RunHooks(late.StartOfRoundHooks, fixtureRound, list, label + ", StartOfRound hooks");
                AssertCopy(late, index0, stale0, label, out copy);
                AssertHiddenUntouched(late, label);
            }
            else
            {
                // StartOfRound.Awake first, before DawnLib inserted anything.
                late.Instance.SetValue(null, fixtureRound);
                RunHooks(late.StartOfRoundHooks, fixtureRound, list, label + ", StartOfRound hooks before the entries exist");
                DawnInsert(late, list, otherAfter, out int stale1, out int index1);
                RunHooks(late.TerminalHooks, fixtureRound, list, label + ", Terminal hooks");
                AssertCopy(late, index1, stale1, label, out copy);
                AssertHiddenUntouched(late, label);
            }
        }
        finally
        {
            if (copy != null)
                UnityEngine.Object.DestroyImmediate(copy);
            late.Instance.SetValue(null, null);
            UnityEngine.Object.DestroyImmediate(round);
            UnityEngine.Object.DestroyImmediate(list);
        }
    }

    // DawnLib's Terminal.Awake hook: the fuel chute's, the battery's and the console's items are added in that order, and each
    // template's ids are stamped with the count after its Add (the entry's index + 1). Another mod's entry may follow.
    private static void DawnInsert(LateJoin late, FixtureUnlockables list, bool otherAfter, out int stale, out int index)
    {
        foreach (HiddenFurniture hidden in late.Hidden)
            hidden.Stale = InsertAndStamp(list, hidden.Item, hidden.Template);
        stale = InsertAndStamp(list, late.Console, late.Template);
        index = stale - 1;
        if (otherAfter)
            list.unlockables.Add(new UnlockableItem { unlockableName = "LateJoinOtherMod" });
    }

    private static int InsertAndStamp(FixtureUnlockables list, UnlockableItem item, GameObject template)
    {
        list.unlockables.Add(item);
        int stale = list.unlockables.Count;
        template.GetComponent<AutoParentToShip>().unlockableID = stale;
        foreach (PlaceableShipObject placeable in template.GetComponentsInChildren<PlaceableShipObject>(true))
            placeable.unlockableID = stale;
        return stale;
    }

    // The registry's plugin-load state for a furniture whose template the row does not build: the fixture template is the registry's
    // _prefab, and its item is what the registry's own definition step makes (DawnLib is not driven: _dawnUnlockableDefined is true).
    private static HiddenFurniture PrepareHidden(Type registryType, string label, List<UnityEngine.Object> created)
    {
        FieldInfo prefabField = registryType.GetField("_prefab", Members) ?? throw new Exception("TurretConsole: " + registryType.Name + " lost _prefab.");
        FieldInfo itemField = registryType.GetField("_unlockable", Members) ?? throw new Exception("TurretConsole: " + registryType.Name + " lost _unlockable.");
        FieldInfo idField = registryType.GetField("_unlockableId", Members) ?? throw new Exception("TurretConsole: " + registryType.Name + " lost _unlockableId.");
        FieldInfo dawnField = registryType.GetField("_dawnUnlockableDefined", Members) ?? throw new Exception("TurretConsole: " + registryType.Name + " lost _dawnUnlockableDefined.");
        MethodInfo define = registryType.GetMethod("EnsureUnlockableDefined", Members) ?? throw new Exception("TurretConsole: " + registryType.Name + " lost EnsureUnlockableDefined.");

        var root = new GameObject("TurretConsoleLateJoin" + label + "Template");
        root.SetActive(false);
        created.Add(root);
        root.AddComponent(typeof(FixtureAutoParent));
        var handle = new GameObject("TurretConsoleLateJoin" + label + "Handle");
        handle.transform.SetParent(root.transform, false);
        handle.SetActive(false);
        handle.AddComponent(typeof(FixturePlaceable));

        prefabField.SetValue(null, root);
        itemField.SetValue(null, null);
        idField.SetValue(null, -1);
        dawnField.SetValue(null, true);
        try { define.Invoke(null, null); }
        catch (TargetInvocationException e) { throw new Exception("TurretConsole: the " + label + " registry's definition step threw " + e.InnerException); }
        var item = (UnlockableItem)itemField.GetValue(null);
        Require(item != null && !string.IsNullOrEmpty(item.unlockableName), "TurretConsole: the " + label + " registry's definition step left no named unlockable item.");
        return new HiddenFurniture { Label = label, Template = root, Item = item };
    }

    // After both Awake hooks: the chute's and the battery's templates carry what DawnLib stamped, on the root and on every placeable.
    private static void AssertHiddenUntouched(LateJoin late, string label)
    {
        foreach (HiddenFurniture hidden in late.Hidden)
        {
            var ids = new List<int> { hidden.Template.GetComponent<AutoParentToShip>().unlockableID };
            ids.AddRange(hidden.Template.GetComponentsInChildren<PlaceableShipObject>(true).Select(p => p.unlockableID));
            foreach (int id in ids)
                Require(id == hidden.Stale, "TurretConsole hooks changed the " + hidden.Label + " template id from " + hidden.Stale + " to " + id
                    + ": the early Awake stamp must cover the console only (" + label + ").");
        }
    }

    // Netcode's client spawn: Object.Instantiate(template), no parent. The copy's Awake is the one the Harmony prefix records.
    private static void AssertCopy(LateJoin late, int index, int stale, string label, out GameObject copy)
    {
        CopyAwakeIds.Clear();
        var logged = new List<string>();
        Application.LogCallback capture = (condition, stack, type) =>
        {
            if (type == LogType.Exception)
                logged.Add(condition);
        };
        Application.logMessageReceived += capture;
        try { copy = UnityEngine.Object.Instantiate(late.Template); }
        finally { Application.logMessageReceived -= capture; }

        Require(CopyAwakeIds.Count == 1, "TurretConsole copy ran AutoParentToShip.Awake " + CopyAwakeIds.Count + " time(s), want exactly 1 (" + label + ").");
        Require(CopyAwakeIds[0] == index, "TurretConsole copy woke with unlockableID " + CopyAwakeIds[0] + ", want " + index
            + ": the template still carries DawnLib's stale stamp (" + stale + ") when Netcode makes the copy (" + label + ").");
        Require(logged.Count == 0, "TurretConsole late-join copy threw while it enabled: " + logged.Count + " exception(s) logged, first: " + (logged.Count > 0 ? logged[0] : "") + " (" + label + ").");
    }

    private static void RunHooks(List<MethodInfo> hooks, StartOfRound round, UnlockablesList unlockables, string phase)
    {
        foreach (MethodInfo hook in hooks)
        {
            int before = unlockables.unlockables.Count;
            object[] arguments = hook.GetParameters()
                .Select(p => p.ParameterType == typeof(StartOfRound) ? round : p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null).ToArray();
            try { hook.Invoke(null, arguments); }
            catch (TargetInvocationException e) { throw new Exception("TurretConsole hook " + hook.DeclaringType.Name + "." + hook.Name + " threw (" + phase + "): " + e.InnerException); }
            Require(unlockables.unlockables.Count == before, "TurretConsole hook " + hook.DeclaringType.Name + "." + hook.Name + " changed the unlockables list count from " + before + " to " + unlockables.unlockables.Count + " (" + phase + ").");
        }
    }

    // Every static [HarmonyPostfix] method whose [HarmonyPatch] (on the method or its class) names target.Awake.
    private static List<MethodInfo> DiscoverHooks(Assembly assembly, Type target)
    {
        Type[] types;
        try { types = assembly.GetTypes(); }
        catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
        var hooks = new List<MethodInfo>();
        foreach (Type type in types)
        {
            foreach (MethodInfo method in type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (!method.IsDefined(typeof(HarmonyPostfix), false))
                    continue;
                Type declaring = null;
                string name = null;
                foreach (object attribute in type.GetCustomAttributes(typeof(HarmonyAttribute), true).Concat(method.GetCustomAttributes(typeof(HarmonyAttribute), true)))
                {
                    HarmonyMethod info = ((HarmonyAttribute)attribute).info;
                    declaring = info.declaringType ?? declaring;
                    name = info.methodName ?? name;
                }
                if (declaring == target && name == "Awake")
                    hooks.Add(method);
            }
        }
        return hooks;
    }

    // The scene objects named like the template root or its holder, hidden ones included.
    private static GameObject[] BuiltObjects(string prefabName) =>
        Resources.FindObjectsOfTypeAll<GameObject>().Where(o => o.scene.IsValid() && (o.name == prefabName || o.name == prefabName + "Holder")).ToArray();

    // Every static field of the type is put back after the row: a plain field to its value, a readonly list or dictionary to its
    // contents (the console list, the registered stands, the sidecar bundle map).
    private static void Snapshot(Type type, List<Action> restore)
    {
        foreach (FieldInfo field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Where(f => !f.IsLiteral))
        {
            object value = field.GetValue(null);
            if (!field.IsInitOnly)
            {
                restore.Add(() => field.SetValue(null, value));
            }
            else if (value is IList list && !list.IsFixedSize)
            {
                object[] items = list.Cast<object>().ToArray();
                restore.Add(() => { list.Clear(); foreach (object item in items) list.Add(item); });
            }
            else if (value is IDictionary dictionary)
            {
                var entries = new List<DictionaryEntry>();
                foreach (DictionaryEntry entry in dictionary)
                    entries.Add(entry);
                restore.Add(() => { dictionary.Clear(); foreach (DictionaryEntry entry in entries) dictionary.Add(entry.Key, entry.Value); });
            }
        }
    }
}
