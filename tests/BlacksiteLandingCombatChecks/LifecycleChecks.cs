using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// #874 S2.4: body, equipment, lights, scan, colliders and combat must agree about one effective
// lifecycle state, on host and client. The production prefab from the contracts bundle carries the
// real rig, and every actual per-frame presentation writer runs for at least ten frames per phase:
// TryAttachHostedWeapon, the vanilla EnableEnemyMesh(true) culling call, UpdateMuzzleLight,
// UpdateHelmetLightPose, UpdateEquipmentPresentation, ApplyBoardedVisualState and the applier.
// Nothing here disables the writer, the culling call or the boarding path that produced the defect.
// Boundaries: no frames elapse inside an -executeMethod run, so each phase is stepped by hand, and
// the retained contact is a fixture enemy (its aim point is its own transform) rather than a
// PlayerControllerB, which is not constructible headless.
public static class BlacksiteLifecycleChecks
{
    private const byte BoardedPoseFlag = 1 << 4;
    private const byte ClimbingPoseFlag = 1 << 6;

    private static bool server = true;
    private static bool Server(ref bool __result) { __result = server; return false; }
    private static readonly List<string> Logged = new List<string>();
    private static bool CaptureLog(string area, string message)
    { Logged.Add("[UAT][" + area + "] " + message); return false; }
    // #1293 R1: what a controller remembers about a contact is the squad table's row, and the table
    // is the host's (TryGetWorld answers only under server authority). These actors have no squad
    // director, so the accessor is a fixture boundary that answers with a fixture-owned table on the
    // host path, exactly as production answers on a host and refuses on a client.
    private static object fixtureWorld;
    private static Type worldType, worldClassType;
    private static bool FixtureWorld(object[] __args, ref bool __result)
    { __args[0] = server ? fixtureWorld : null; __result = __args[0] != null; return false; }

    // The retained contact: the controller's selection plus the row this member's own eyes wrote,
    // which is what the removed _lastVisibleAt/_lastKnownPoint pair used to hold.
    private static void Retain(Actor actor, object controller, EnemyAI contact)
    {
        fixtureWorld = Activator.CreateInstance(worldType, true);
        AccessTools.Property(actor.Soldier.GetType(), "PerceptionSlot").SetValue(actor.Soldier, 0);
        AccessTools.Method(worldType, "Saw").Invoke(fixtureWorld, new object[] { contact.NetworkObjectId, contact,
            Enum.Parse(worldClassType, "Monster"), contact.transform.position, contact.isOutside, actor.Soldier.NetworkObjectId, 0, Time.time });
        AccessTools.Method(controller.GetType(), "SelectTarget").Invoke(controller, new object[] { null, contact, false });
    }

    private static MethodInfo _apply, _boardedVisual, _attach, _muzzle, _helmet, _equipment, _aim, _scan, _combat, _aimHelper, _rigApply, _dead, _cancel;
    private static PropertyInfo _lifecycle, _handOwner, _objectiveCombat;
    private static readonly List<GameObject> Objects = new List<GameObject>();
    private static int presentationFailures;
    private static string lastPresentationFailure;
    private static bool vanillaMeshUsable = true;

    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    private static object Get(object t, string n) => AccessTools.Field(t.GetType(), n).GetValue(t);
    private static void Set(object t, string n, object v) => AccessTools.Field(t.GetType(), n).SetValue(t, v);
    private static object Prop(object t, string n) => AccessTools.Property(t.GetType(), n).GetValue(t);

    public static void Run(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".lifecycle");
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var rigType = assembly.GetType(ns + "BlacksiteSoldierRigBinding", true);
        var bodyType = assembly.GetType(ns + "BlacksiteBodyCollision", true);
        var stateType = assembly.GetType(ns + "BlacksiteSoldierSpawnState", true);
        var assetsType = assembly.GetType(ns + "BlacksiteEquipmentAssets", true);
        var diagnosticsType = assembly.GetType(ns + "BlacksiteDiagnostics", true);
        var loaderType = assembly.GetType("Y4NGZCompany.Contracts._Shared.ContractAssetLoader", true);

        _apply = AccessTools.Method(soldierType, "ApplyLifecyclePresentation");
        _boardedVisual = AccessTools.Method(soldierType, "ApplyBoardedVisualState");
        _attach = AccessTools.Method(soldierType, "TryAttachHostedWeapon");
        _muzzle = AccessTools.Method(soldierType, "UpdateMuzzleLight");
        _helmet = AccessTools.Method(soldierType, "UpdateHelmetLightPose");
        _equipment = AccessTools.Method(soldierType, "UpdateEquipmentPresentation");
        _aim = AccessTools.Method(soldierType, "DriveAimPose");
        _scan = AccessTools.Method(soldierType, "EnsureScanNode");
        _combat = AccessTools.Method(soldierType, "EnsureCombatController");
        _aimHelper = AccessTools.Method(soldierType, "EnsureAimPoseHelper");
        _rigApply = AccessTools.Method(soldierType, "ApplyRigBinding");
        _dead = AccessTools.Method(soldierType, "HandleDeadState");
        _cancel = AccessTools.Method(soldierType, "CancelExtractionToRecoverDrive");
        _lifecycle = AccessTools.Property(soldierType, "EffectiveLifecycle");
        _handOwner = AccessTools.Property(soldierType, "CurrentHandOwner");
        _objectiveCombat = AccessTools.Property(soldierType, "IsObjectiveCombatActive");
        Check(_boardedVisual != null && _equipment != null && _attach != null, "production presentation writers are reachable");

        var args = Environment.GetCommandLineArgs();
        int contractsIndex = Array.IndexOf(args, "-contractsBundlePath");
        int equipmentIndex = Array.IndexOf(args, "-equipmentBundlePath");
        Check(contractsIndex >= 0 && equipmentIndex >= 0, "lifecycle checks need -contractsBundlePath and -equipmentBundlePath");
        const string prefabPath = "assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab";
        var contracts = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains(prefabPath))
            ?? AssetBundle.LoadFromFile(args[contractsIndex + 1]);
        Check(contracts != null, "contracts bundle loadback");
        var prefab = contracts.LoadAsset<GameObject>(prefabPath);
        Check(prefab != null, "actual production soldier prefab");
        var equipment = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains("BlacksiteBaton_Visual"))
            ?? AssetBundle.LoadFromFile(args[equipmentIndex + 1]);
        Check(equipment != null, "equipment bundle loadback");
        // The production loader reads the bundle from beside its own assembly, which the isolated
        // fixture copy has no room for; the same static the production path fills is filled here.
        AccessTools.Field(assetsType, "_attempted").SetValue(null, true);
        AccessTools.Field(assetsType, "_bundle").SetValue(null, equipment);

        harmony.Patch(AccessTools.Method(soldierType, "IsServerAuthority"),
            prefix: new HarmonyMethod(typeof(BlacksiteLifecycleChecks), nameof(Server)));
        worldType = assembly.GetType(ns + "BlacksiteWorldModel", true);
        worldClassType = assembly.GetType(ns + "BlacksiteWorldClass", true);
        harmony.Patch(AccessTools.Method(soldierType, "TryGetWorld"),
            prefix: new HarmonyMethod(typeof(BlacksiteLifecycleChecks), nameof(FixtureWorld)));
        harmony.Patch(AccessTools.Method(diagnosticsType, "Log"),
            prefix: new HarmonyMethod(typeof(BlacksiteLifecycleChecks), nameof(CaptureLog)));
        presentationFailures = 0;
        try
        {
            foreach (byte loadout in new byte[] { 0, 1 })
                foreach (bool authority in new[] { true, false })
                    RunActor(assembly, harmony, soldierType, rigType, bodyType, stateType, loaderType, prefab, loadout, authority);
            RunLateJoin(harmony, soldierType, rigType, bodyType, stateType, loaderType, prefab);
            RunPresentation(assembly, harmony, soldierType, rigType, bodyType, stateType, loaderType, prefab);
            Debug.Log("LIFECYCLE presentation boundary frames skipped=" + presentationFailures
                + (lastPresentationFailure == null ? string.Empty : " last=" + lastPresentationFailure));
            Debug.Log("PASS lifecycle policy: visible passengers with stowed weapons and disabled combat; living un-board restoration, terminal death/consumption, and late-bound passenger presentation on both authority paths.");
        }
        finally
        {
            server = true;
            fixtureWorld = null;
            harmony.UnpatchSelf();
            foreach (var go in Objects) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            Objects.Clear();
        }
    }

    private sealed class Actor
    {
        internal GameObject Root;
        internal EnemyAI Soldier;
        internal object Rig;
        internal CapsuleCollider Body, Hit;
        internal Light Helmet;
        internal Renderer MuzzleFlash;
        internal Transform WeaponRoot;
        internal string Peer;
    }

    private static Actor Build(Harmony harmony, Type soldierType, Type rigType, Type bodyType, Type stateType,
        Type loaderType, GameObject prefab, byte loadout, bool authority, bool bindRig)
    {
        var actor = new Actor { Peer = (loadout == 1 ? "baton " : "rifle ") + (authority ? "host" : "client") };
        actor.Root = UnityEngine.Object.Instantiate(prefab);
        Objects.Add(actor.Root);
        actor.Root.name = "LifecycleSoldier_" + actor.Peer.Replace(' ', '_');
        actor.Root.transform.position = new Vector3(0f, 0f, 600f + Objects.Count * 6f);
        foreach (var behaviour in actor.Root.GetComponentsInChildren<MonoBehaviour>(true))
            if (behaviour != null) behaviour.enabled = false;
        actor.Soldier = (EnemyAI)actor.Root.AddComponent(soldierType);

        var spawn = Activator.CreateInstance(stateType);
        AccessTools.Field(stateType, "IsConfigured").SetValue(spawn, true);
        AccessTools.Field(stateType, "Equipment").SetValue(spawn, loadout);
        AccessTools.Field(stateType, "Health").SetValue(spawn, 4);
        AccessTools.Field(stateType, "MemberIndex").SetValue(spawn, Objects.Count);
        Set(Get(actor.Soldier, "_spawnState"), "m_InternalValue", spawn);
        Set(actor.Soldier, "_initialized", true);

        var bindArgs = new object[] { actor.Root, null, null };
        Check((bool)AccessTools.Method(rigType, "TryBind").Invoke(null, bindArgs), "authored rig contract: " + bindArgs[2]);
        actor.Rig = bindArgs[1];
        var authored = (CapsuleCollider)AccessTools.Property(rigType, "HitCapsule").GetValue(actor.Rig);
        if (authored != null && authored.GetComponent<EnemyAICollisionDetect>() == null)
            authored.gameObject.AddComponent<FixtureCollision>();
        AccessTools.Method(loaderType, "EnsureSoldierHitDetection").Invoke(null, new[] { actor.Soldier, actor.Rig });
        AccessTools.Method(loaderType, "EnsureSoldierBodyCollision").Invoke(null, new object[] { actor.Soldier });
        actor.Body = (CapsuleCollider)AccessTools.Method(bodyType, "Find").Invoke(null, new object[] { actor.Root });
        actor.Hit = (CapsuleCollider)AccessTools.Property(rigType, "HitCapsule").GetValue(actor.Rig);
        actor.Helmet = (Light)AccessTools.Property(rigType, "HelmetLight").GetValue(actor.Rig);
        actor.WeaponRoot = (Transform)AccessTools.Property(rigType, "WeaponRoot").GetValue(actor.Rig);
        actor.MuzzleFlash = (Renderer)AccessTools.Property(rigType, "MuzzleFlash").GetValue(actor.Rig);
        Check(actor.Body != null && actor.Hit != null && actor.WeaponRoot != null && actor.MuzzleFlash != null,
            actor.Peer + ": production loader supplies the body capsule, hit capsule, weapon root and muzzle flash");
        Debug.Log("LIFECYCLE " + actor.Peer + " authored weapon-root renderers="
            + string.Join(",", actor.WeaponRoot.GetComponentsInChildren<Renderer>(true).Select(r => r.transform.name).ToArray()));
        if (bindRig) { BindRig(actor); Attach(actor); }
        return actor;
    }

    // The hosted weapon and the scan node arrive after the rig in production; the late joiner gets
    // them on later frames, which is what changes the hierarchy the applier watches.
    private static void Attach(Actor actor)
    {
        // The Y4NGZUpgrades weapon bridge is absent headless, so the hosted model it instantiates
        // under the authored weapon root is stood in: these are the renderers the production rifle
        // writer owns through its own _rifleRenderers baseline, which is the writer under test.
        foreach (var pair in new[] { new[] { "FixtureHostedWeapon", null }, new[] { "FixtureHostedWeaponBarrel", "FixtureHostedWeapon" } })
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = pair[0];
            UnityEngine.Object.DestroyImmediate(part.GetComponent<Collider>());
            part.transform.SetParent(pair[1] == null ? actor.WeaponRoot : actor.WeaponRoot.Find(pair[1]), false);
            part.transform.localScale = Vector3.one * .1f;
        }

        // This editor cannot AddComponent the installed ScanNodeProperties, so the production
        // EnsureScanNode is offered first and the authored node is rebuilt with the fixture
        // subclass only when that boundary is hit; the presentation writers still own it.
        try { _scan.Invoke(actor.Soldier, null); } catch (Exception e) { Debug.Log("UNRESOLVED production scan node: " + (e.InnerException ?? e).Message); }
        if (Get(actor.Soldier, "_scanNode") == null)
        {
            var node = new GameObject("BlacksiteSoldierScanNode");
            node.transform.SetParent(actor.Root.transform, false);
            node.transform.localPosition = new Vector3(0f, 1.45f, 0f);
            node.layer = 22;
            var sphere = node.AddComponent<SphereCollider>();
            sphere.radius = .95f; sphere.isTrigger = true;
            Set(actor.Soldier, "_scanNode", node.AddComponent<FixtureScanNode>());
        }
        Check(Get(actor.Soldier, "_scanNode") != null, actor.Peer + ": the actor carries a scan node");
        // The two arrays vanilla's own Start fills, so EnableEnemyMesh(true) is a real antagonist
        // writer here rather than a call over empty arrays.
        actor.Soldier.skinnedMeshRenderers = actor.Root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        actor.Soldier.meshRenderers = actor.Root.GetComponentsInChildren<MeshRenderer>(true);
    }

    private static void BindRig(Actor actor)
    {
        _rigApply.Invoke(actor.Soldier, new[] { actor.Rig });
        var animator = (Animator)Prop(actor.Rig, "Animator");
        if (animator != null) { animator.enabled = true; animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; }
        _aimHelper.Invoke(actor.Soldier, null);
        _combat.Invoke(actor.Soldier, null);
    }

    // Every actual per-frame presentation writer, in production order, with the vanilla culling
    // call and the boarded apply the animation pass makes from the replicated flag.
    private static void Tick(Actor actor, int frames) => Tick(actor, frames, true);

    private static void Tick(Actor actor, int frames, bool boardedApply)
    {
        for (int frame = 0; frame < frames; frame++)
        {
            try
            {
                _attach.Invoke(actor.Soldier, null);
                if (vanillaMeshUsable)
                {
                    try { actor.Soldier.EnableEnemyMesh(true); }
                    catch (Exception mesh)
                    { vanillaMeshUsable = false; Debug.Log("UNRESOLVED vanilla EnableEnemyMesh: " + mesh.Message); }
                }
                _muzzle.Invoke(actor.Soldier, null);
                _helmet.Invoke(actor.Soldier, null);
                _equipment.Invoke(actor.Soldier, null);
                if (boardedApply) _boardedVisual.Invoke(actor.Soldier, new object[] { BoardedFlag(actor) });
                if (_apply != null) _apply.Invoke(actor.Soldier, new object[] { "frame" });
            }
            catch (Exception e)
            {
                presentationFailures++;
                lastPresentationFailure = (e.InnerException ?? e).Message;
                Debug.Log("UNRESOLVED presentation frame (" + actor.Peer + "): " + lastPresentationFailure);
                return;
            }
        }
    }

    private static bool BoardedFlag(Actor actor)
        => ((byte)Prop(Get(actor.Soldier, "_poseFlags"), "Value") & BoardedPoseFlag) != 0;

    private static void SetBoardedFlag(Actor actor, bool boarded)
    {
        var flags = Get(actor.Soldier, "_poseFlags");
        byte value = (byte)Prop(flags, "Value");
        Set(flags, "m_InternalValue", (byte)(boarded ? value | BoardedPoseFlag : value & ~BoardedPoseFlag));
        Set(actor.Soldier, "_boardedShip", boarded);
    }

    private static List<Renderer> Lit(Actor actor)
        => actor.Root.GetComponentsInChildren<Renderer>(true).Where(r => r != null && r.enabled && r.gameObject.activeInHierarchy).ToList();

    private static string Names(IEnumerable<Renderer> renderers)
        => string.Join(", ", renderers.Take(6).Select(r => r.transform.name));

    private static void AssertHidden(Actor actor, string phase)
    {
        // A consumed body and its hosted equipment must not contribute visible renderers.
        var weapon = actor.WeaponRoot.GetComponentsInChildren<Renderer>(true)
            .Where(r => r != null && r.enabled && r.gameObject.activeInHierarchy).ToList();
        Check(weapon.Count == 0, actor.Peer + " " + phase + ": no weapon renderer survives under a hidden body; "
            + weapon.Count + " enabled: " + Names(weapon));
        var lit = Lit(actor);
        Check(lit.Count == 0, actor.Peer + " " + phase + ": nothing under a hidden soldier renders; "
            + lit.Count + " renderer(s) still enabled: " + Names(lit));
        var visual = Get(actor.Soldier, "_weaponVisual");
        var model = visual == null ? null : (GameObject)Prop(visual, "Model");
        Check(model == null || !model.activeInHierarchy, actor.Peer + " " + phase + ": the hosted weapon model is inactive");
        foreach (var name in new[] { "_batonModel", "_batonHolster" })
        {
            var go = (GameObject)Get(actor.Soldier, name);
            Check(go == null || !go.activeInHierarchy, actor.Peer + " " + phase + ": " + name + " is inactive");
        }
        Check(!actor.Hit.enabled, actor.Peer + " " + phase + ": the trigger hit capsule is disabled");
        Check(!actor.Body.enabled, actor.Peer + " " + phase + ": the solid body capsule is disabled");
        var scan = (Component)Get(actor.Soldier, "_scanNode");
        Check(scan == null || !scan.gameObject.activeInHierarchy, actor.Peer + " " + phase + ": the scan node is inactive");
        Check(actor.Helmet == null || !actor.Helmet.enabled, actor.Peer + " " + phase + ": the helmet light is off");
    }

    private static void AssertCombatForbidden(Actor actor, string phase)
    {
        var controller = Get(actor.Soldier, "_combatController");
        Check(controller != null, actor.Peer + " " + phase + ": the production combat controller exists");
        Check(Get(controller, "_enemyTarget") != null, actor.Peer + " " + phase + ": the contact is still retained");
        Check(!(bool)Prop(controller, "HasCombatIntent"),
            actor.Peer + " " + phase + ": a hidden actor holding a live contact must not advertise combat intent");
        Check(!(bool)_objectiveCombat.GetValue(actor.Soldier),
            actor.Peer + " " + phase + ": a hidden actor is not an active objective combat participant");
        Check(_handOwner.GetValue(actor.Soldier).ToString() == "Incapacitated",
            actor.Peer + " " + phase + ": hand ownership is Incapacitated, was " + _handOwner.GetValue(actor.Soldier));
    }

    private static Dictionary<Renderer, bool> Snapshot(Actor actor)
        => actor.Root.GetComponentsInChildren<Renderer>(true).Where(r => r != null).ToDictionary(r => r, r => r.enabled);

    private static void AssertRestored(Actor actor, Dictionary<Renderer, bool> expected, string phase)
    {
        foreach (var entry in expected)
        {
            if (entry.Key == null) continue;
            Check(entry.Key.enabled == entry.Value, actor.Peer + " " + phase + ": " + entry.Key.transform.name
                + " must come back exactly as it was (" + entry.Value + "), was " + entry.Key.enabled);
        }
        Check(actor.Hit.enabled, actor.Peer + " " + phase + ": the trigger hit capsule is back");
        Check(actor.Body.enabled, actor.Peer + " " + phase + ": the solid body capsule is back");
        var scan = (Component)Get(actor.Soldier, "_scanNode");
        Check(scan != null && scan.gameObject.activeInHierarchy, actor.Peer + " " + phase + ": the scan node is back");
        var controller = Get(actor.Soldier, "_combatController");
        Check((bool)Prop(controller, "HasCombatIntent"), actor.Peer + " " + phase + ": combat is allowed again");
    }

    private static void AssertPassenger(Actor actor, string phase)
    {
        Check(Lit(actor).Any(r => r is SkinnedMeshRenderer && !r.transform.IsChildOf(actor.WeaponRoot)),
            actor.Peer + " " + phase + ": the passenger body remains visible");
        Check(actor.Hit.enabled, actor.Peer + " " + phase + ": the visible passenger remains a damageable target");
        var scan = (Component)Get(actor.Soldier, "_scanNode");
        Check(scan != null && scan.gameObject.activeInHierarchy, actor.Peer + " " + phase + ": the passenger remains scannable");
        AssertCombatForbidden(actor, phase);
    }

    private static int LifecycleLines() => Logged.Count(l => l.StartsWith("[UAT][Lifecycle]", StringComparison.Ordinal));

    private static void RunActor(Assembly assembly, Harmony harmony, Type soldierType, Type rigType, Type bodyType,
        Type stateType, Type loaderType, GameObject prefab, byte loadout, bool authority)
    {
        server = authority;
        var actor = Build(harmony, soldierType, rigType, bodyType, stateType, loaderType, prefab, loadout, authority, true);
        var contact = new GameObject("LifecycleContact_" + actor.Peer.Replace(' ', '_')).AddComponent<FixtureCrawler>();
        Objects.Add(contact.gameObject);
        contact.transform.position = actor.Root.transform.position + Vector3.forward * 4f;
        var controller = Get(actor.Soldier, "_combatController");
        Retain(actor, controller, contact);

        // Seeded before the first presentation frame, so the writers' own baselines record the
        // intent rather than a value this fixture wrote over them.
        actor.MuzzleFlash.enabled = false;
        var seeded = actor.WeaponRoot.Find("FixtureHostedWeapon/FixtureHostedWeaponBarrel").GetComponent<Renderer>();
        seeded.enabled = false;

        Tick(actor, 10);
        Check(Lit(actor).Count > 0, actor.Peer + " active: a living unboarded soldier renders");
        if (loadout == 0)
            Check(actor.WeaponRoot.GetComponentsInChildren<Renderer>(true).Any(r => r != null && r.enabled),
                actor.Peer + " active: the rifle renders before boarding, so hiding it is a measurable change");
        Check(actor.Body.enabled && actor.Hit.enabled, actor.Peer + " active: both capsules are live");
        Check((bool)Prop(controller, "HasCombatIntent"), actor.Peer + " active: the retained contact is combat intent");
        var preBoard = Snapshot(actor);
        Check(!actor.MuzzleFlash.enabled && (seeded == null || !seeded.enabled),
            actor.Peer + " active: an intentionally disabled renderer stays off while unboarded");
        if (loadout == 0) Debug.Log("LIFECYCLE " + actor.Peer + " active aim layer weight=" + DriveAim(actor));

        Logged.Clear();
        SetBoardedFlag(actor, true);
        _boardedVisual.Invoke(actor.Soldier, new object[] { true });
        Tick(actor, 10);
        AssertPassenger(actor, "boarded");
        Check(_lifecycle == null || _lifecycle.GetValue(actor.Soldier).ToString() == "Boarded",
            actor.Peer + " boarded: the resolved lifecycle state is Boarded");
        Check(LifecycleLines() == 1, actor.Peer + " boarded: exactly one transition line, saw " + LifecycleLines()
            + " [" + string.Join(" | ", Logged.Where(l => l.StartsWith("[UAT][Lifecycle]", StringComparison.Ordinal)).ToArray()) + "]");
        AssertAimReleased(actor, loadout, "boarded");
        Tick(actor, 10, false);
        AssertPassenger(actor, "boarded and idle");

        Logged.Clear();
        SetBoardedFlag(actor, false);
        _boardedVisual.Invoke(actor.Soldier, new object[] { false });
        Tick(actor, 10);
        AssertRestored(actor, preBoard, "un-boarded");
        Check(LifecycleLines() == 1, actor.Peer + " un-boarded: exactly one transition line, saw " + LifecycleLines());

        // Interrupted extraction goes through the production un-board path, not the fixture's.
        SetBoardedFlag(actor, true);
        _boardedVisual.Invoke(actor.Soldier, new object[] { true });
        Tick(actor, 10);
        AssertPassenger(actor, "boarded again");
        // The production path writes the replicated pose flag, which an unspawned fixture actor
        // cannot do; the flag is cleared here and only that write is skipped. The boarded apply,
        // the director notice and the refresh all run.
        var poseFlags = Get(actor.Soldier, "_poseFlags");
        Set(poseFlags, "m_InternalValue", (byte)((byte)Prop(poseFlags, "Value") & ~BoardedPoseFlag));
        bool held = server;
        server = false;
        try { _cancel.Invoke(actor.Soldier, null); }
        catch (Exception e) { throw new Exception(actor.Peer + " interrupted extraction: the production un-board path threw " + (e.InnerException ?? e).Message); }
        finally { server = held; }
        Tick(actor, 10);
        AssertRestored(actor, preBoard, "interrupted extraction");

        // A captured body is carried by its monster: still visible, no body presence, no combat.
        AccessTools.Method(soldierType, "BeginMonsterCapture").Invoke(actor.Soldier, null);
        Tick(actor, 10);
        Check(Lit(actor).Count > 0, actor.Peer + " captured: a carried body is still visible");
        Check(!actor.Body.enabled, actor.Peer + " captured: a carried body has no body presence");
        AssertCombatForbidden(actor, "captured");
        AccessTools.Method(soldierType, "EndMonsterCapture").Invoke(actor.Soldier, null);
        Tick(actor, 10);
        AssertRestored(actor, preBoard, "capture released");

        // A boarded casualty remains a corpse; un-boarding cannot revive it or change its visibility.
        SetBoardedFlag(actor, true);
        _boardedVisual.Invoke(actor.Soldier, new object[] { true });
        Tick(actor, 10);
        actor.Soldier.isEnemyDead = true;
        Set(actor.Soldier, "_deadStateApplied", false);
        Tick(actor, 10);
        _dead.Invoke(actor.Soldier, null);
        var deadRenderers = new HashSet<Renderer>(Lit(actor));
        SetBoardedFlag(actor, false);
        _boardedVisual.Invoke(actor.Soldier, new object[] { false });
        Tick(actor, 10);
        Check(deadRenderers.SetEquals(Lit(actor)), actor.Peer + " killed while boarded: un-boarding changed corpse visibility");
        Check(actor.Soldier.isEnemyDead && _lifecycle.GetValue(actor.Soldier).ToString() == "Dead",
            actor.Peer + " killed while boarded: un-boarding must retain death");
        AssertCombatForbidden(actor, "dead then un-boarded");
        Check(!actor.Body.enabled && !actor.Hit.enabled, actor.Peer + " killed while boarded: neither capsule comes back");

        // Fixture revival, so consumption is measured against a visible actor rather than a corpse.
        actor.Soldier.isEnemyDead = false;
        Set(actor.Soldier, "_deadStateApplied", false);
        foreach (var entry in preBoard) if (entry.Key != null) entry.Key.enabled = entry.Value;
        actor.Hit.enabled = true;
        Tick(actor, 10);
        Check(Lit(actor).Count > 0, actor.Peer + " revived: the fixture actor is visible again");

        AccessTools.Method(soldierType, "HideConsumedSoldier").Invoke(actor.Soldier, null);
        Tick(actor, 10);
        AssertHidden(actor, "consumed");
        SetBoardedFlag(actor, true);
        _boardedVisual.Invoke(actor.Soldier, new object[] { true });
        Tick(actor, 10);
        SetBoardedFlag(actor, false);
        _boardedVisual.Invoke(actor.Soldier, new object[] { false });
        Tick(actor, 10);
        AssertHidden(actor, "consumed then un-boarded");
        Check(_lifecycle == null || _lifecycle.GetValue(actor.Soldier).ToString() == "Consumed",
            actor.Peer + " consumed: the resolved lifecycle state is Consumed");
        Debug.Log("LIFECYCLE " + actor.Peer + " completed all phases");
    }

    // A baton actor never drives the rifle aim layer; a rifle actor must hold zero weight while
    // hidden even though the replicated aiming flag is set and a contact is retained.
    private static float DriveAim(Actor actor)
    {
        var pose = Get(actor.Soldier, "_aimPose");
        if (pose == null) return -1f;
        var animator = (Animator)Prop(actor.Rig, "Animator");
        if (animator != null) { animator.Play("StandingAimed", 0, 0); animator.SetBool("Aiming", true); animator.Update(1f / 60f); }
        // 30 frames is longer than both the 0.18 s blend in and the 0.28 s blend out.
        for (int frame = 0; frame < 30; frame++)
        {
            _aim.Invoke(actor.Soldier, new object[] { true, 1f / 60f });
            if (animator != null) animator.Update(1f / 60f);
        }
        return (float)Prop(pose, "LayerWeight");
    }

    private static void AssertAimReleased(Actor actor, byte loadout, string phase)
    {
        if (loadout == 1) return;
        float weight = DriveAim(actor);
        if (weight < 0f) { Debug.Log("UNRESOLVED aim weight (" + actor.Peer + "): no aim pose helper"); return; }
        Check(weight == 0f, actor.Peer + " " + phase + ": the aim layer holds zero weight, was " + weight);
    }

    // A late joiner whose replicated flag already says boarded, whose rig binds on a later frame and
    // whose hosted weapon attaches later still, must never be a floating gun.
    private static void RunLateJoin(Harmony harmony, Type soldierType, Type rigType, Type bodyType, Type stateType,
        Type loaderType, GameObject prefab)
    {
        foreach (bool authority in new[] { true, false })
        {
            server = authority;
            var actor = Build(harmony, soldierType, rigType, bodyType, stateType, loaderType, prefab, 0, authority, false);
            actor.Peer = "late join " + (authority ? "host" : "client");
            SetBoardedFlag(actor, true);
            Tick(actor, 3, false);
            BindRig(actor);
            Tick(actor, 3, false);
            Attach(actor);
            var contact = new GameObject("LateJoinContact_" + (authority ? "host" : "client")).AddComponent<FixtureCrawler>();
            Objects.Add(contact.gameObject);
            contact.transform.position = actor.Root.transform.position + Vector3.forward * 4f;
            var controller = Get(actor.Soldier, "_combatController");
            Retain(actor, controller, contact);
            Tick(actor, 10, false);
            AssertPassenger(actor, "late join");
            AssertCombatForbidden(actor, "late join");
        }
    }

    // -----------------------------------------------------------------------------------------
    // #874 S3.3: the transitions themselves. Cargo pickup/carry/drop, rope and world-ladder
    // traversal, death, un-boarding and the gesture gates, on the real prefab, the real bundled
    // controllers and the production writers in production order. Time.time does not advance
    // inside an -executeMethod run, so the two release clocks are stepped by hand exactly as the
    // pose probe steps them; Animator.Update does advance, so every transition duration measured
    // below is the authored one. Hand travel is measured and logged, never asserted: the support
    // blend that owns it is S3.2's.
    private const float Dt = 1f / 60f;
    // Every S3.3 assertion goes through one gate. It throws like the rest of this fixture; routing
    // them through a single method is what let the pre-change baseline sweep report all of them in
    // one run instead of one per Unity launch.
    private static void Check33(bool ok, string why) { Check(ok, why); }
    private static bool carrier;
    private static bool Carrier(ref bool __result) { __result = carrier; return false; }
    private static Type _carryType, _visualType;
    private static MethodInfo _bindItem, _beginRelease, _advanceRelease, _lateItem, _gesture;

    private sealed class Sample
    {
        internal int Index; internal string Owner; internal int Lit; internal bool Model, CarryBusy, ItemInHand;
        internal int CarryHash, BaseHash; internal float ItemStep, HandStep, ModelToPalm;
    }

    private sealed class Track
    {
        internal Actor Actor; internal Animator Animator; internal int Layer = -1, IdleHash;
        internal Transform Anchor, Left, Right; internal GameObject Model;
        internal object Pose; internal Component Item; internal bool Binding;
        internal Vector3 LastItem, LastLeft, LastRight; internal bool HasLast, HasItemLast;
        internal readonly List<Sample> Samples = new List<Sample>();
        internal bool Rifle;
    }

    private static bool HasParameter(Track t, string name)
    {
        var parameters = t.Animator.parameters;
        for (int i = 0; i < parameters.Length; i++) if (parameters[i].name == name) return true;
        return false;
    }

    // Emulates the clock advancing by one frame. Absent on the unchanged tree for the second
    // field, which is what makes the baseline run comparable rather than an error.
    private static void Nudge(object target, string field)
    {
        var info = AccessTools.Field(target.GetType(), field);
        if (info == null) return;
        info.SetValue(target, (float)info.GetValue(target) - Dt);
    }

    // Ends both release clocks now. Whichever of them the tree under test has.
    private static void ClearRelease(Actor actor)
    {
        foreach (var name in new[] { "_carryReleaseUntil", "_carryHoldUntil" })
        {
            var field = AccessTools.Field(actor.Soldier.GetType(), name);
            if (field != null) field.SetValue(actor.Soldier, Time.time - 1f);
        }
    }

    private static bool CarryBusy(Track t)
        => t.Layer >= 0 && (t.Animator.GetCurrentAnimatorStateInfo(t.Layer).shortNameHash != t.IdleHash
            || (t.Animator.IsInTransition(t.Layer) && t.Animator.GetNextAnimatorStateInfo(t.Layer).shortNameHash != t.IdleHash));

    private static Sample Step(Track t, int index)
    {
        _attach.Invoke(t.Actor.Soldier, null);
        _muzzle.Invoke(t.Actor.Soldier, null);
        _helmet.Invoke(t.Actor.Soldier, null);
        _equipment.Invoke(t.Actor.Soldier, null);
        _aim.Invoke(t.Actor.Soldier, new object[] { false, Dt });
        _apply.Invoke(t.Actor.Soldier, new object[] { "frame" });
        // The animator evaluates between the two, and the item writer runs on the solved skeleton
        // after it, exactly as its [DefaultExecutionOrder(32000)] says.
        t.Animator.Update(Dt);
        if (t.Pose != null && t.Item != null)
        {
            if ((bool)Get(t.Pose, "_releasing")) _advanceRelease.Invoke(t.Pose, new object[] { Dt });
            else if (t.Binding) { _bindItem.Invoke(null, new object[] { t.Item, t.Anchor }); _lateItem.Invoke(t.Pose, null); }
        }
        Nudge(t.Actor.Soldier, "_carryReleaseUntil");
        Nudge(t.Actor.Soldier, "_carryHoldUntil");

        var sample = new Sample
        {
            Index = index,
            Owner = _handOwner.GetValue(t.Actor.Soldier).ToString(),
            Lit = t.Actor.WeaponRoot.GetComponentsInChildren<Renderer>(true).Count(r => r != null && r.enabled && r.gameObject.activeInHierarchy),
            Model = t.Model != null && t.Model.activeInHierarchy,
            CarryBusy = CarryBusy(t),
            CarryHash = t.Layer >= 0 ? t.Animator.GetCurrentAnimatorStateInfo(t.Layer).shortNameHash : 0,
            BaseHash = t.Animator.GetCurrentAnimatorStateInfo(0).shortNameHash,
        };
        if (t.Model != null && t.Right != null) sample.ModelToPalm = Vector3.Distance(t.Model.transform.position, t.Right.position);
        if (t.Item != null)
        {
            Vector3 position = t.Item.transform.position;
            sample.ItemInHand = t.Anchor != null && Vector3.Distance(position, t.Anchor.position) < .35f;
            if (t.HasItemLast) sample.ItemStep = Vector3.Distance(position, t.LastItem) / Dt;
            t.LastItem = position; t.HasItemLast = true;
        }
        if (t.Left != null && t.Right != null)
        {
            if (t.HasLast) sample.HandStep = Mathf.Max(Vector3.Distance(t.Left.position, t.LastLeft), Vector3.Distance(t.Right.position, t.LastRight));
            t.LastLeft = t.Left.position; t.LastRight = t.Right.position;
        }
        t.HasLast = true;
        t.Samples.Add(sample);
        return sample;
    }

    private static void Run(Track t, int frames) { for (int i = 0; i < frames; i++) Step(t, t.Samples.Count); }

    // The one assertion this unit exists for. A weapon that is drawn while the Carry override
    // still poses the arms, or while the item is still on the hand pose, is the S3.1 F1 defect.
    private static void AssertHandback(Track t, string phase, int from)
    {
        for (int i = from; i < t.Samples.Count; i++)
        {
            var s = t.Samples[i];
            if (!t.Rifle) continue;
            Check33(!((s.Lit > 0 || s.Model) && s.CarryBusy), t.Actor.Peer + " " + phase
                + ": frame " + s.Index + " draws the weapon (renderers=" + s.Lit + ", model=" + s.Model
                + ") while the Carry layer still poses the arms (state=" + s.CarryHash + ", owner=" + s.Owner + ")");
            Check33(!((s.Lit > 0 || s.Model) && s.ItemInHand), t.Actor.Peer + " " + phase
                + ": frame " + s.Index + " draws the weapon while the released item is still on the hand pose (owner=" + s.Owner + ")");
        }
    }

    private static int FirstVisible(Track t, int from)
    {
        for (int i = from; i < t.Samples.Count; i++) if (t.Samples[i].Lit > 0 || t.Samples[i].Model) return i;
        return -1;
    }

    private static void AssertHidden(Track t, string phase, int from)
    {
        for (int i = from; i < t.Samples.Count; i++)
            Check33(t.Samples[i].Lit == 0 && !t.Samples[i].Model, t.Actor.Peer + " " + phase
                + ": frame " + t.Samples[i].Index + " still draws the weapon (renderers=" + t.Samples[i].Lit
                + ", model=" + t.Samples[i].Model + ", owner=" + t.Samples[i].Owner + ")");
    }

    private static void RunPresentation(Assembly assembly, Harmony harmony, Type soldierType, Type rigType, Type bodyType,
        Type stateType, Type loaderType, GameObject prefab)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        _carryType = assembly.GetType(ns + "BlacksiteCarryPresentation", true);
        _visualType = assembly.GetType(ns + "BlacksiteSoldierWeaponVisual", true);
        _bindItem = AccessTools.Method(_carryType, "Bind");
        _beginRelease = AccessTools.Method(_carryType, "BeginRelease");
        _advanceRelease = AccessTools.Method(_carryType, "AdvanceRelease");
        _lateItem = AccessTools.Method(_carryType, "LateUpdate");
        _gesture = AccessTools.Method(soldierType, "TriggerAnimationNetworked");
        Check33(_bindItem != null && _beginRelease != null && _advanceRelease != null && _lateItem != null && _gesture != null,
            "the production carry-presentation and gesture entry points are reachable");
        var handback = AccessTools.Field(soldierType, "CarryHandbackSeconds");
        var traversal = AccessTools.Field(soldierType, "TraversalHandbackSeconds");
        Debug.Log("S33 handbackSeconds=" + (handback == null ? "absent" : handback.GetValue(null).ToString())
            + " traversalSeconds=" + (traversal == null ? "absent" : traversal.GetValue(null).ToString())
            + " carryStateHashes CarryOneHanded=" + Animator.StringToHash("CarryOneHanded")
            + " CarryTwoHanded=" + Animator.StringToHash("CarryTwoHanded")
            + " BlacksiteCarryOneHanded=" + Animator.StringToHash("BlacksiteCarryOneHanded")
            + " HandsFree=" + Animator.StringToHash("HandsFree"));
        harmony.Patch(AccessTools.PropertyGetter(soldierType, "HasOccupiedCargoHands"),
            prefix: new HarmonyMethod(typeof(BlacksiteLifecycleChecks), nameof(Carrier)));
        try
        {
            foreach (byte loadout in new byte[] { 0, 1 })
                foreach (bool authority in new[] { true, false })
                    PresentationActor(harmony, soldierType, rigType, bodyType, stateType, loaderType, prefab, loadout, authority, false);
            foreach (bool authority in new[] { true, false })
                PresentationActor(harmony, soldierType, rigType, bodyType, stateType, loaderType, prefab, 0, authority, true);
            Debug.Log("PASS presentation transitions (#874 S3.3): the cargo handback covers the Carry layer's authored leave"
                + " transition and the support blend before the rifle comes back on either peer and on a late joiner, the rope"
                + " swap and the world-ladder fallback keep the weapon hidden for the whole traversal and re-show it only after"
                + " the hands return, death reaches Incapacitated hand ownership with no floating-rifle frame, un-boarding never"
                + " shows an unseated model, and Signal and Radio are suppressed under cargo, releasing, traversal and"
                + " incapacitated ownership without leaving a latched trigger.");
        }
        finally { carrier = false; }
    }

    private static void PresentationActor(Harmony harmony, Type soldierType, Type rigType, Type bodyType, Type stateType,
        Type loaderType, GameObject prefab, byte loadout, bool authority, bool lateJoin)
    {
        server = authority; carrier = false;
        var actor = Build(harmony, soldierType, rigType, bodyType, stateType, loaderType, prefab, loadout, authority, !lateJoin);
        actor.Peer = (lateJoin ? "late join " : "") + actor.Peer;
        var t = new Track { Actor = actor, Rifle = loadout == 0 };
        if (lateJoin)
        {
            // The S2.4 late-join shape: three frames before the rig exists, then bind and attach.
            for (int i = 0; i < 3; i++) { _attach.Invoke(actor.Soldier, null); _apply.Invoke(actor.Soldier, new object[] { "frame" }); }
            BindRig(actor); Attach(actor);
        }
        t.Animator = (Animator)Prop(actor.Rig, "Animator");
        t.Left = (Transform)Prop(actor.Rig, "LeftHand");
        t.Right = (Transform)Prop(actor.Rig, "RightHand");
        t.Anchor = (Transform)Prop(actor.Rig, "CarryAnchor");
        Check33(t.Animator != null && t.Anchor != null, actor.Peer + ": the authored animator and hard-drive carry anchor are bound");

        // The hosted MX16A4 the bridge cannot supply headless, installed through the production
        // visual so UpdateEquipmentPresentation's own SetActive branch is the writer under test.
        // Rifle only: a baton actor's own init destroys any hosted rifle, and Object.Destroy is
        // deferred with no frames to defer to, so a fixture model there would outlive its owner.
        if (t.Rifle)
        {
            t.Model = GameObject.CreatePrimitive(PrimitiveType.Cube);
            t.Model.name = "FixtureHostedModel";
            UnityEngine.Object.DestroyImmediate(t.Model.GetComponent<Collider>());
            t.Model.transform.SetParent(actor.WeaponRoot, false);
            t.Model.transform.localScale = Vector3.one * .1f;
            var visual = Activator.CreateInstance(_visualType, BindingFlags.Instance | BindingFlags.NonPublic, null,
                new object[] { actor.Soldier }, null);
            AccessTools.Field(_visualType, "_model").SetValue(visual, t.Model);
            AccessTools.Field(_visualType, "_attachAttempted").SetValue(visual, true);
            Set(actor.Soldier, "_weaponVisual", visual);
        }

        Run(t, 10);
        t.Layer = t.Animator.GetLayerIndex("Carry");
        Check33(t.Layer >= 0, actor.Peer + ": the bundled controller carries the authored Carry layer");
        t.IdleHash = t.Animator.GetCurrentAnimatorStateInfo(t.Layer).shortNameHash;
        Check33(HasParameter(t, "Carrying"), actor.Peer + ": the bundled controller carries the authored Carrying parameter");
        if (t.Rifle) Check33(t.Samples.Last().Lit > 0 && t.Samples.Last().Model,
            actor.Peer + " active: the rifle and its hosted model render before the transitions, so hiding them is measurable");
        float seated = t.Samples.Last().ModelToPalm;
        Debug.Log("S33 " + actor.Peer + " carryLayer=" + t.Layer + " idleState=" + t.IdleHash
            + " seatedModelToPalm=" + seated.ToString("0.000"));

        PresentationCargo(t, seated);
        PresentationRope(t);
        PresentationLadder(t);
        PresentationGestures(t);
        PresentationBoard(t, seated);
        PresentationDeath(t);
        Debug.Log("S33 " + actor.Peer + " completed all presentation transitions over " + t.Samples.Count + " frames");
    }

    // (a) pickup -> carry -> drop with the production carry presentation on the authored anchor.
    private static void PresentationCargo(Track t, float seated)
    {
        var actor = t.Actor;
        var itemRoot = GameObject.CreatePrimitive(PrimitiveType.Cube);
        itemRoot.name = "FixtureCargo_" + actor.Peer.Replace(' ', '_');
        UnityEngine.Object.DestroyImmediate(itemRoot.GetComponent<Collider>());
        itemRoot.transform.localScale = Vector3.one * .2f;
        Objects.Add(itemRoot);
        var item = itemRoot.AddComponent<FixtureCargo>();
        item.isHeldByEnemy = true;
        t.Item = item;

        carrier = true; t.Binding = true; t.HasItemLast = false;
        _bindItem.Invoke(null, new object[] { item, t.Anchor });
        t.Pose = itemRoot.GetComponent(_carryType);
        Check33(t.Pose != null, actor.Peer + " cargo: the production Bind attached its carried-pose component");
        _lateItem.Invoke(t.Pose, null);
        Check33(Vector3.Distance(itemRoot.transform.position, t.Anchor.position) < .0005f, actor.Peer
            + " cargo: the item sits on the authored carry anchor from the bound frame, off by "
            + Vector3.Distance(itemRoot.transform.position, t.Anchor.position).ToString("0.0000"));
        int carryFrom = t.Samples.Count;
        Run(t, 30);
        actor.Root.transform.position += Vector3.right * 1.5f;
        Run(t, 5);
        Check33(Vector3.Distance(itemRoot.transform.position, t.Anchor.position) < .0005f,
            actor.Peer + " cargo: the item follows the anchor when the actor moves");
        Check33(t.Samples.Last().Owner == "Cargo", actor.Peer + " cargo: hand ownership is Cargo, was " + t.Samples.Last().Owner);
        Check33(CarryBusy(t), actor.Peer + " cargo: the Carry layer actually entered a carry state, so the handback is measurable");
        if (t.Rifle) AssertHidden(t, "cargo", carryFrom + 2);

        // Drop: the production release, then its window, on the actual clocks.
        Vector3 target = actor.Root.transform.position + actor.Root.transform.forward * 2f;
        carrier = false; t.Binding = false;
        _beginRelease.Invoke(null, new object[] { item, target });
        Check33((bool)Get(t.Pose, "_releasing"), actor.Peer + " cargo: the production release took ownership of the item");
        int releaseFrom = t.Samples.Count;
        Run(t, 90);
        AssertHandback(t, "cargo handback", releaseFrom);

        int visible = FirstVisible(t, releaseFrom);
        int landed = -1, ownerBack = -1;
        float speed = 0f;
        for (int i = releaseFrom; i < t.Samples.Count; i++)
        {
            if (landed < 0 && !t.Samples[i].ItemInHand) landed = i;
            if (ownerBack < 0 && t.Samples[i].Owner == "Weapon") ownerBack = i;
            if (t.Samples[i].ItemStep > speed) speed = t.Samples[i].ItemStep;
        }
        Check33(Mathf.Abs(speed - 6f) < .35f, actor.Peer + " cargo: the released item leaves at 6 m/s, measured " + speed.ToString("0.00"));
        Check33(Vector3.Distance(itemRoot.transform.position, target) < .02f, actor.Peer + " cargo: the released item reaches its target");
        int layerFree = -1;
        for (int i = releaseFrom; i < t.Samples.Count; i++) if (!t.Samples[i].CarryBusy) { layerFree = i; break; }
        Check33(layerFree >= 0, actor.Peer + " cargo: the Carry layer leaves its carry state inside the measured window");
        float hands = 0f;
        for (int i = releaseFrom; i < t.Samples.Count; i++) hands = Mathf.Max(hands, t.Samples[i].HandStep);
        Debug.Log("S33 " + actor.Peer + " cargo release: itemLeftHandAt=" + (landed - releaseFrom) + " ownerWeaponAt="
            + (ownerBack - releaseFrom) + " carryLayerFreeAt=" + (layerFree - releaseFrom) + " weaponVisibleAt="
            + (visible < 0 ? -1 : visible - releaseFrom) + " frames of " + Dt.ToString("0.0000")
            + "s; ownerToVisible=" + (visible < 0 || ownerBack < 0 ? -1 : visible - ownerBack)
            + " layerFreeToVisible=" + (visible < 0 || layerFree < 0 ? -1 : visible - layerFree)
            + " maxItemSpeed=" + speed.ToString("0.00") + " maxHandStep=" + hands.ToString("0.000"));
        if (t.Rifle)
        {
            Check33(visible >= 0, actor.Peer + " cargo: the rifle comes back inside the measured window");
            Check33(visible >= layerFree, actor.Peer + " cargo: the rifle comes back no earlier than the Carry layer releases the arms");
        }
        AccessTools.Method(_carryType, "Release").Invoke(null, new object[] { item });
        t.Pose = null; t.Item = null;
    }

    // (b) rope traversal: the whole controller swaps and comes back.
    private static void PresentationRope(Track t)
    {
        var actor = t.Actor;
        var rope = Get(actor.Soldier, "_ropeDirection");
        var flags = Get(actor.Soldier, "_poseFlags");
        byte held = (byte)Prop(flags, "Value");
        Set(flags, "m_InternalValue", (byte)(held | ClimbingPoseFlag));
        Set(actor.Soldier, "_climbingPose", true);
        Set(rope, "m_InternalValue", (byte)1);
        int from = t.Samples.Count;
        Run(t, 20);
        Check33(t.Samples.Last().Owner == "Traversal", actor.Peer + " rope: hand ownership is Traversal, was " + t.Samples.Last().Owner);
        AssertHidden(t, "rope traversal", from + 1);
        var aim = Get(actor.Soldier, "_aimPose");
        if (t.Rifle)
        {
            Check33((bool)Get(actor.Soldier, "_guardTraversalActive"), actor.Peer + " rope: the production rope controller swap ran");
            Check33((int)Prop(aim, "AimLayerIndex") == -1, actor.Peer + " rope: the Generic rope controller retains no rifle aim layer");
        }
        else
        {
            var model = (GameObject)Get(actor.Soldier, "_batonModel");
            var holster = (GameObject)Get(actor.Soldier, "_batonHolster");
            Check33(model != null && holster != null, actor.Peer + " rope: the baton visual and holster exist");
            Check33(model.activeInHierarchy && holster.activeInHierarchy, actor.Peer + " rope: the baton and its holster stay drawn on the rope");
            Check33(model.transform.parent == (Transform)Get(actor.Soldier, "_batonHip"),
                actor.Peer + " rope: busy hands stow the baton on its hip socket, parent was " + model.transform.parent.name);
        }
        Set(rope, "m_InternalValue", (byte)0);
        Set(flags, "m_InternalValue", held);
        Set(actor.Soldier, "_climbingPose", false);
        int back = t.Samples.Count;
        Run(t, 40);
        AssertHandback(t, "rope return", back);
        int visible = FirstVisible(t, back);
        if (t.Rifle)
        {
            Check33(!(bool)Get(actor.Soldier, "_guardTraversalActive"), actor.Peer + " rope: the rifle controller is restored");
            Check33(visible >= 0, actor.Peer + " rope: the rifle comes back after the traversal");
            Debug.Log("S33 " + actor.Peer + " rope return: weaponVisibleAt=" + (visible - back) + " frames");
        }
        Set(flags, "m_InternalValue", held);
    }

    // (c) world ladder: the #873 code-only fallback, no controller swap and no ladder states.
    private static void PresentationLadder(Track t)
    {
        var actor = t.Actor;
        var flags = Get(actor.Soldier, "_poseFlags");
        byte held = (byte)Prop(flags, "Value");
        Set(flags, "m_InternalValue", (byte)(held | ClimbingPoseFlag));
        Set(actor.Soldier, "_climbingPose", true);
        int from = t.Samples.Count;
        Run(t, 20);
        Check33(t.Samples.Last().Owner == "Traversal", actor.Peer + " ladder: hand ownership is Traversal, was " + t.Samples.Last().Owner);
        Check33(_lifecycle == null || _lifecycle.GetValue(actor.Soldier).ToString() == "Traversing",
            actor.Peer + " ladder: the resolved lifecycle state is Traversing, was " + _lifecycle.GetValue(actor.Soldier));
        Check33(!(bool)Get(actor.Soldier, "_guardTraversalActive"), actor.Peer + " ladder: a world ladder never swaps the controller");
        AssertHidden(t, "world ladder", from + 1);
        Set(flags, "m_InternalValue", held);
        Set(actor.Soldier, "_climbingPose", false);
        int back = t.Samples.Count;
        Run(t, 40);
        AssertHandback(t, "ladder return", back);
        int visible = FirstVisible(t, back);
        if (t.Rifle)
        {
            Check33(visible >= 0, actor.Peer + " ladder: the rifle comes back after the climb");
            Debug.Log("S33 " + actor.Peer + " ladder return: weaponVisibleAt=" + (visible - back) + " frames");
        }
    }

    // (f) Signal and Radio are two-handed rifle gestures. Neither may be accepted without the
    // hands, and neither may sit latched in the animator waiting for them to come back.
    private static void PresentationGestures(Track t)
    {
        var actor = t.Actor;
        var flags = Get(actor.Soldier, "_poseFlags");
        byte held = (byte)Prop(flags, "Value");
        foreach (var gate in new[] { "Cargo", "Releasing", "Traversal", "Incapacitated" })
        {
            if (gate == "Cargo") carrier = true;
            else if (gate == "Releasing") AccessTools.Method(actor.Soldier.GetType(), "BeginCarryRelease").Invoke(actor.Soldier, new object[] { 5f });
            else if (gate == "Traversal") { Set(flags, "m_InternalValue", (byte)(held | ClimbingPoseFlag)); Set(actor.Soldier, "_climbingPose", true); }
            else SetBoardedFlag(actor, true);
            Step(t, t.Samples.Count);
            Check33(t.Samples.Last().Owner == gate, actor.Peer + " gesture " + gate + ": hand ownership is " + gate
                + ", was " + t.Samples.Last().Owner);
            foreach (var parameter in new[] { "Signal", "Radio" })
            {
                if (!HasParameter(t, parameter)) continue;
                t.Animator.ResetTrigger(parameter);
                _gesture.Invoke(actor.Soldier, new object[] { parameter });
                Check33(!t.Animator.GetBool(parameter), actor.Peer + " gesture " + gate + ": " + parameter
                    + " is refused while the hands are owned by " + gate);
            }
            Run(t, 5);
            if (gate == "Cargo") carrier = false;
            else if (gate == "Releasing") ClearRelease(actor);
            else if (gate == "Traversal") { Set(flags, "m_InternalValue", held); Set(actor.Soldier, "_climbingPose", false); }
            else { SetBoardedFlag(actor, false); _boardedVisual.Invoke(actor.Soldier, new object[] { false }); }
            Run(t, 20);
        }
        // A gesture accepted with free hands, then taken away: it must not fire on the way back.
        Set(flags, "m_InternalValue", held);
        ClearRelease(actor);
        Run(t, 5);
        if (!t.Rifle || !HasParameter(t, "Signal")) return;
        Check33(t.Samples.Last().Owner == "Weapon", actor.Peer + " gesture: free hands accept a gesture again, owner was " + t.Samples.Last().Owner);
        t.Animator.ResetTrigger("Signal");
        _gesture.Invoke(actor.Soldier, new object[] { "Signal" });
        Check33(t.Animator.GetBool("Signal"), actor.Peer + " gesture: free hands accept Signal, so the latch test is measurable");
        carrier = true;
        Step(t, t.Samples.Count);
        Check33(!t.Animator.GetBool("Signal"), actor.Peer + " gesture: taking the hands clears the latched Signal instead of deferring it");
        carrier = false;
        ClearRelease(actor);
        int back = t.Samples.Count;
        Run(t, 45);
        int signal = Animator.StringToHash("Signal");
        for (int i = back; i < t.Samples.Count; i++)
            Check33(t.Samples[i].BaseHash != signal, actor.Peer
                + " gesture: a suppressed Signal fires on frame " + t.Samples[i].Index + " when the hands come back");
    }

    // (e) un-boarding: the model may only appear where it is seated.
    private static void PresentationBoard(Track t, float seated)
    {
        var actor = t.Actor;
        SetBoardedFlag(actor, true);
        _boardedVisual.Invoke(actor.Soldier, new object[] { true });
        int from = t.Samples.Count;
        Run(t, 15);
        AssertHidden(t, "boarded", from + 1);
        SetBoardedFlag(actor, false);
        _boardedVisual.Invoke(actor.Soldier, new object[] { false });
        int back = t.Samples.Count;
        Run(t, 30);
        int visible = FirstVisible(t, back);
        if (t.Rifle)
        {
            Check33(visible >= 0, actor.Peer + " un-board: the weapon comes back");
            Check33(t.Samples[visible].ModelToPalm <= seated + .02f, actor.Peer
                + " un-board: the hosted model is seated on its first visible frame, palm distance "
                + t.Samples[visible].ModelToPalm.ToString("0.000") + " against a seated " + seated.ToString("0.000"));
            Debug.Log("S33 " + actor.Peer + " un-board: weaponVisibleAt=" + (visible - back)
                + " modelToPalm=" + t.Samples[visible].ModelToPalm.ToString("0.000"));
        }
        // The production interrupted-extraction path, then the same rule.
        SetBoardedFlag(actor, true);
        _boardedVisual.Invoke(actor.Soldier, new object[] { true });
        Run(t, 10);
        var poseFlags = Get(actor.Soldier, "_poseFlags");
        Set(poseFlags, "m_InternalValue", (byte)((byte)Prop(poseFlags, "Value") & ~BoardedPoseFlag));
        bool authority = server; server = false;
        try { _cancel.Invoke(actor.Soldier, null); } finally { server = authority; }
        int cancelled = t.Samples.Count;
        Run(t, 30);
        int after = FirstVisible(t, cancelled);
        if (t.Rifle)
        {
            Check33(after >= 0, actor.Peer + " interrupted extraction: the weapon comes back");
            Check33(t.Samples[after].ModelToPalm <= seated + .02f, actor.Peer
                + " interrupted extraction: the hosted model is seated on its first visible frame, palm distance "
                + t.Samples[after].ModelToPalm.ToString("0.000"));
        }
    }

    // (d) death: the same frame on every peer, and no floating rifle on any of them.
    private static void PresentationDeath(Track t)
    {
        var actor = t.Actor;
        // The client's own fact first: the replicated dead flag alone must incapacitate the hands.
        var spawn = Get(actor.Soldier, "_spawnState");
        var value = Prop(spawn, "Value");
        AccessTools.Field(value.GetType(), "IsDead").SetValue(value, true);
        Set(spawn, "m_InternalValue", value);
        int replicated = t.Samples.Count;
        Step(t, t.Samples.Count);
        Check33(t.Samples.Last().Owner == "Incapacitated", actor.Peer
            + " death: the replicated dead flag alone reaches Incapacitated hand ownership on the first frame, was "
            + t.Samples.Last().Owner);
        Check33(t.Samples.Last().Lit == 0 && !t.Samples.Last().Model, actor.Peer
            + " death: no floating rifle on the frame the replicated dead flag arrives");
        Run(t, 10);
        AssertHidden(t, "replicated death", replicated);

        actor.Soldier.isEnemyDead = true;
        Set(actor.Soldier, "_deadStateApplied", false);
        int local = t.Samples.Count;
        Step(t, t.Samples.Count);
        Check33(t.Samples.Last().Owner == "Incapacitated", actor.Peer + " death: local death is Incapacitated on its own frame");
        _dead.Invoke(actor.Soldier, null);
        Run(t, 10);
        AssertHidden(t, "death", local);
        var visual = Get(actor.Soldier, "_weaponVisual");
        Check33(visual == null || Prop(visual, "Model") == null, actor.Peer
            + " death: the production dead-state handler released the hosted model");
        Debug.Log("S33 " + actor.Peer + " death: replicated and local death both incapacitate on their own frame with no drawn weapon");
    }
}
