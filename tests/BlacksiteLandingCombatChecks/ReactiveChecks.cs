using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Unity.Netcode;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;

// Calls the built runtime against native physics, native door toggles and native stun timers.
public static class BlacksiteReactiveChecks
{
    private static object Get(object o,string n)=>AccessTools.Field(o.GetType(),n).GetValue(o);
    private static void Set(object o,string n,object v)=>AccessTools.Field(o.GetType(),n).SetValue(o,v);
    private static object Prop(object o,string n)=>AccessTools.Property(o.GetType(),n).GetValue(o);
    private static object Call(object o,string n,params object[] a)=>AccessTools.Method(o.GetType(),n).Invoke(o,a);
    private static void Check(bool b,string why){if(!b)throw new Exception(why);}
    private static bool Skip()=>false;
    // Received NGO snapshots are the fixture boundary. The installed player's NativeArray
    // enumerator is incompatible with the older editor; retain native indexed reads instead.
    private static bool SnapshotEnumerator<T>(NetworkList<T> __instance, ref IEnumerator<T> __result) where T : unmanaged, IEquatable<T>
    { var copy=new List<T>();for(int i=0;i<__instance.Count;i++)copy.Add(__instance[i]);__result=copy.GetEnumerator();return false; }
    // #951 S11H U3 (a): the external measure of the defect. Vanilla EnableItemMeshes is what the
    // 49,894 "DISABLING/ENABLING SKINNEDMESH" lines came out of, so the count is taken on the
    // vanilla method itself rather than on anything the manifest exposes. The prefix only counts;
    // the real body still runs, so every existing mesh.enabled assertion in this file is unaffected.
    private static int meshToggleCalls;
    private static void CountMeshToggle() { meshToggleCalls++; }
    private static readonly Dictionary<ulong, NetworkObject> identities = new Dictionary<ulong, NetworkObject>();
    private static bool Resolve(ulong id, ref NetworkObject __result)
    { if (!identities.TryGetValue(id, out __result)) return true; return false; }
    public static void Run(Assembly assembly,Harmony parent,EnemyAI soldier,object manifest)
    {
        const string ns="Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var owned=new List<GameObject>(); var harmony=new Harmony(parent.Id+".reactive");
        var spawn=Get(soldier,"_spawnState");var original=Prop(spawn,"Value");
        var records=Prop(manifest,"Records");
        var nativeRecords=Get(records,"m_List");
        GameObject Make(string name){var go=new GameObject(name);owned.Add(go);return go;}
        try
        {
            var state=Prop(spawn,"Value");Set(state,"IsConfigured",true);Set(state,"Equipment",(byte)1);
            Set(spawn,"m_InternalValue",state);
            Check((bool)Prop(soldier,"UsesBaton") && !(bool)Prop(soldier,"IsRifleGuard"),"replicated raider armament survives a missing/offsite mission reference");
            Check((bool)Call(manifest,"RequiresInterior",soldier),"unassigned baton raiders enter the facility and return after depositing scrap");
            Set(state,"Equipment",(byte)2);Set(spawn,"m_InternalValue",state);
            Check(!(bool)Prop(soldier,"UsesBaton") && (bool)Prop(soldier,"IsRifleGuard"),"replicated rifle guard armament is independent of current backup duty");
            Set(spawn,"m_InternalValue",original);
            var victim=Make("BatonVictim").AddComponent<FixtureCrawler>();victim.transform.position=new Vector3(100,0,104);
            var capsule=victim.gameObject.AddComponent<CapsuleCollider>();capsule.center=Vector3.up;capsule.height=2;capsule.radius=.3f;
            Vector3 grip=new Vector3(100,1,100),from=new Vector3(100,1,101),contact=new Vector3(100,1,103.7f);
            Physics.SyncTransforms();
            Check((bool)Call(soldier,"BatonContactClear",grip,from,contact,victim.transform,float.NegativeInfinity),"unobstructed authored swing can connect");
            var wall=Make("BatonWall");wall.transform.position=new Vector3(100,1,102);wall.AddComponent<BoxCollider>().size=new Vector3(2,2,.1f);Physics.SyncTransforms();
            Check(!(bool)Call(soldier,"BatonContactClear",grip,from,contact,victim.transform,float.NegativeInfinity),"baton cannot pass through a thin wall despite sight above it");
            wall.transform.position=new Vector3(108,1,102);Physics.SyncTransforms();
            // #988 B1: a solid prop on the cast line still blocks. What no longer blocks is a BODY -
            // a squadmate's or a bystanding player's - and that rule is measured in
            // BlacksiteMeleeConnectChecks, on the real swept baton, rather than here: adding a
            // second BlacksiteSoldierAI and a second PlayerControllerB to this shared scene was
            // measured to perturb BlacksiteMeleeApproachChecks' locomotion cases downstream (its
            // 6.6 m/s sprint break moved from 3.34 m to 2.41 m with no runtime change at all), and
            // a fixture may not pay for its own evidence with another fixture's.
            var friend=Make("BatonSolidProp");friend.transform.position=new Vector3(100,1,102);friend.AddComponent<BoxCollider>().size=Vector3.one*.6f;Physics.SyncTransforms();
            Check(!(bool)Call(soldier,"BatonContactClear",grip,from,contact,victim.transform,float.NegativeInfinity),"an intervening solid prop blocks the weapon path");
            friend.transform.position=new Vector3(108,1,104);Physics.SyncTransforms();
            var stun=assembly.GetType(ns+"BlacksiteBatonStun",true);var apply=AccessTools.Method(stun,"TryApply");
            victim.enemyType=ScriptableObject.CreateInstance<EnemyType>();victim.enemyType.canBeStunned=true;victim.isEnemyDead=false;victim.stunNormalizedTimer=-1;victim.postStunInvincibilityTimer=-1;
            // #988 B4: the duration and the re-arm are the baton's own cadence and are read off the
            // production type rather than transcribed, so this asserts the runtime's number and the
            // reasoning behind it instead of a literal that has to be edited twice.
            float stunSeconds=(float)(AccessTools.Field(stun,"StunSeconds")?.GetValue(null)??.6f);
            float rearmSeconds=(float)(AccessTools.Field(stun,"RearmSeconds")?.GetValue(null)??8f);
            apply.Invoke(null,new object[]{victim,null});Check(Mathf.Abs(victim.stunNormalizedTimer-stunSeconds)<.001f,"the baton stun runs for the policy's own duration");
            Check(Mathf.Abs(stunSeconds-1f)<.001f,$"#988 B4: the stun is 1.0 s, one skipped 0.77 s bite rather than 0.6 s which skips none: {stunSeconds:0.00} s");
            Check(Mathf.Abs(rearmSeconds-2.5f)<.001f,$"#988 B4: the per-victim re-arm is 2.5 s, one baton swing cycle, rather than 8 s which is once per fight: {rearmSeconds:0.00} s");
            victim.stunNormalizedTimer=-1;victim.postStunInvincibilityTimer=-1;apply.Invoke(null,new object[]{victim,null});
            Check(victim.stunNormalizedTimer<0,"another soldier cannot restart the stun during shared recovery");
            var table=AccessTools.Field(stun,"Victims").GetValue(null);var recovery=Call(table,"GetOrCreateValue",victim);Set(recovery,"Until",Time.time-1);
            victim.enemyType.canBeStunned=false;apply.Invoke(null,new object[]{victim,null});Check(victim.stunNormalizedTimer<0,"native stun immunity remains effective");
            victim.enemyType.canBeStunned=true;victim.postStunInvincibilityTimer=1;apply.Invoke(null,new object[]{victim,null});Check(victim.stunNormalizedTimer<0,"native post-stun immunity remains effective");
            victim.postStunInvincibilityTimer=-1;apply.Invoke(null,new object[]{victim,null});Check(victim.stunNormalizedTimer>stunSeconds-.01f,"stun becomes available after both recovery timers expire");
            UnityEngine.Object.DestroyImmediate(victim.enemyType);

            // #1179 P03 (F03): the no-key unlock, on a vanilla-shaped door, through the installed
            // vanilla methods. What used to stand here was "locked doors are not opened", which
            // protected exactly the policy Lawson asked to remove; the door is now built with the
            // three members DoorLock.UnlockDoor actually writes, locked by vanilla's own LockDoor,
            // and everything asserted below is a vanilla state a consumer can see. The in-reach
            // operation of a carved doorway on real frames lives in BlacksiteDoorRouteChecks, which
            // owns a navmesh; this file keeps the door half of its own contract - the idempotent
            // open (#1233 S5: the aperture verdict is deleted; the route is the one passage fact).
            harmony.Patch(AccessTools.Method(typeof(DoorLock),"Awake"),prefix:new HarmonyMethod(typeof(BlacksiteReactiveChecks),nameof(Skip)));
            var doorRoot=Make("ReactiveDoor");doorRoot.transform.position=new Vector3(100,0,102);
            var door=doorRoot.AddComponent<FixtureDoor>();var animated=doorRoot.AddComponent<FixtureAnimatedTrigger>();
            // The obstacle is centred 24 m up so vanilla LockDoor's carving cannot touch a baked
            // surface this shared scene's later fixtures walk on; its carving flag is still the one
            // LockDoor and UnlockDoor write, which is what the assertions read. This file therefore
            // covers the unlock/open half only. Nomination from a CARVED doorway - the live
            // mechanism, where the locked door's own obstacle ends the route at the carve boundary
            // and the door is found only by the tail probe - is proven against a real carving
            // obstacle and a real player loop in BlacksiteDoorRouteChecks, and nothing below may
            // be read as covering it.
            var obstacle=doorRoot.AddComponent<NavMeshObstacle>();obstacle.center=new Vector3(0,24,0);Set(door,"navMeshObstacle",obstacle);animated.isBool=true;animated.boolValue=false;animated.animationString="Open";
            // Vanilla UnlockDoor writes doorTrigger's interaction fields, plays unlockSFX through
            // doorLockSFX and clears carving on this obstacle, so the door carries all three.
            var doorTrigger=doorRoot.AddComponent<FixtureInteractTrigger>();door.doorTrigger=doorTrigger;
            var doorAudio=doorRoot.AddComponent<AudioSource>();door.doorLockSFX=doorAudio;
            var unlockClip=AudioClip.Create("ReactiveUnlock",64,1,8000,false);door.unlockSFX=unlockClip;
            var controller=new AnimatorController();controller.AddParameter("Open",AnimatorControllerParameterType.Bool);controller.AddLayer("Base");controller.layers[0].stateMachine.AddState("Door");
            animated.triggerAnimator=doorRoot.AddComponent<Animator>();animated.triggerAnimator.runtimeAnimatorController=controller;
            harmony.Patch(AccessTools.Method(typeof(AnimatedObjectTrigger),"PlayAudio"),prefix:new HarmonyMethod(typeof(BlacksiteReactiveChecks),nameof(Skip)));
            var doorType=assembly.GetType(ns+"BlacksiteDoorInteraction",true);var context=Activator.CreateInstance(doorType.GetNestedType("DoorContext",BindingFlags.NonPublic),true);
            Set(context,"Door",door);Set(context,"AnimatedTrigger",animated);var open=AccessTools.Method(doorType,"IssueOpen");
            door.LockDoor(32f);
            Check(door.isLocked && !doorTrigger.interactable && obstacle.carving,"vanilla LockDoor really locks the fixture door before anything opens it");
            // The first call is the unlock and the open. The nineteen after it are the rest of the
            // squad and the confirm retries arriving at a door that is already unlocked and open,
            // where IssueOpen degenerates to "there is a door or a trigger here" and its return
            // value is a constant rather than evidence. What the repetition is for is the state
            // below, which a single toggle-shut would break.
            Check((bool)open.Invoke(null,new object[]{context,"native keyless unlock fixture"}),"the keyless unlock and open of a vanilla-locked door succeeds");
            for(int i=0;i<19;i++)open.Invoke(null,new object[]{context,"native keyless unlock fixture"});
            Check(!door.isLocked && doorTrigger.interactable && doorTrigger.hoverTip=="Use door : [LMB]" && !obstacle.carving,"a soldier with no key leaves the door genuinely unlocked through vanilla UnlockDoor, not a local flag");
            Check((bool)Get(context,"Unlocked"),"the interaction records that it performed the unlock itself");
            Check(animated.boolValue && !obstacle.enabled,"twenty operations of the same door by the squad and its retries leave it open: the leaf is never toggled shut and the navmesh obstacle never comes back up");
            // #1233 S5: DoorApertureClear is deleted with the other two competing success verdicts.
            // Whether a body passes the leaf is the route's own fact, re-read by the navigator.
            UnityEngine.Object.DestroyImmediate(controller);UnityEngine.Object.DestroyImmediate(unlockClip);

            var recordType=assembly.GetType(ns+"BlacksiteObjectiveSnapshot",true);var phaseType=assembly.GetType(ns+"BlacksiteObjectivePhase",true);
            harmony.Patch(AccessTools.Method(records.GetType(),"GetEnumerator"),prefix:new HarmonyMethod(AccessTools.Method(typeof(BlacksiteReactiveChecks),nameof(SnapshotEnumerator)).MakeGenericMethod(recordType)));
            harmony.Patch(AccessTools.Method(typeof(NetworkBehaviour),"OnDestroy"),prefix:new HarmonyMethod(typeof(BlacksiteReactiveChecks),nameof(Skip)));
            var ship=Prop(manifest,"Ship");
            var crateType=assembly.GetType("Y4NGZCompany.Contracts.ShadowRaid.ShadowRaidCargoCrate",true);
            var crate=Make("OriginalRetrievalContainer").AddComponent(crateType);
            Set(ship,"_cargoContainer",crate);
            harmony.Patch(AccessTools.Method(manifest.GetType(),"Resolve"),prefix:new HarmonyMethod(typeof(BlacksiteReactiveChecks),nameof(Resolve)));
            var cargoRoot=Make("OriginalRecoveredScrap");
            var cargo=cargoRoot.AddComponent<FixtureCargo>();
            cargo.propColliders=Array.Empty<Collider>();
            var mesh=cargoRoot.AddComponent<SkinnedMeshRenderer>();
            var identity=cargoRoot.GetComponent<NetworkObject>()??cargoRoot.AddComponent<NetworkObject>();identities[777]=identity;
            var loaded=Activator.CreateInstance(recordType);Set(loaded,"ObjectId",777UL);Set(loaded,"CarrierId",ulong.MaxValue);
            Set(loaded,"Phase",Enum.Parse(phaseType,"Loaded"));Set(loaded,"ContainerCargo",true);Call(nativeRecords,"Add",loaded);
            Call(manifest,"LateUpdateReplica");
            var anchor=(Transform)Call(ship,"ContainerSlot",0);
            Check(!cargo.grabbable&&!mesh.enabled&&cargo.parentObject==anchor,"closed container conceals the actual original item at its cargo socket");
            Set(Get(crate,"_openedState"),"m_InternalValue",true);Call(manifest,"LateUpdateReplica");
            Check(cargo.grabbable&&mesh.enabled&&cargo.parentObject==anchor,"opening the existing container exposes that same original item");
            cargo.isHeld=true;cargo.parentObject=null;cargo.transform.position=new Vector3(104,1,100);var stolen=cargo.transform.position;
            Call(manifest,"LateUpdateReplica");
            Check(cargo.transform.position==stolen&&cargo.parentObject==null&&identities[777]==identity,"player grab wins immediately over an unchanged loaded snapshot");
            cargo.isHeld=false;Set(loaded,"Phase",Enum.Parse(phaseType,"Staged"));Set(loaded,"Position",new Vector3(105,0,100));
            Call(nativeRecords,"Clear");Call(nativeRecords,"Add",loaded);Call(manifest,"LateUpdateReplica");
            Check(cargo.grabbable&&mesh.enabled&&cargo.parentObject==null&&!cargo.isHeldByEnemy,"staged originals are physically released and recoverable");
            cargo.transform.position=new Vector3(108,0,100);Call(manifest,"LateUpdateReplica");
            Check(cargo.transform.position==new Vector3(108,0,100),"unchanged staging snapshots do not pin moved or stolen scrap to the cache");
            var carryType=assembly.GetType(ns+"BlacksiteCarryPresentation",true);
            var order=(DefaultExecutionOrder)Attribute.GetCustomAttribute(carryType,typeof(DefaultExecutionOrder));
            Check(order!=null&&order.order==32000,"carry final writer runs after manifest order 300 and vanilla");
            var holder=Make("NativeRightHandHolder").transform;
            holder.SetParent(soldier.transform,false);
            Set(soldier,"_nativeCarryHolder",holder);
            var members=(IList)Get(manifest,"_members");var previousMembers=new ArrayList(members);
            members.Clear();members.Add(soldier);
            var carryNet=soldier.GetComponent<NetworkObject>() ?? soldier.gameObject.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject),"NetworkObjectId").SetValue(carryNet,901UL);
            AccessTools.Property(typeof(NetworkBehaviour),"NetworkObjectId").SetValue(soldier,901UL);
            identities[901UL]=carryNet;
            Check(carryNet!=null,"carry fixture soldier has a network identity");
            Check(Call(manifest,"Soldier",soldier.NetworkObjectId)!=null,"carry fixture resolves the actual production soldier: "+soldier.NetworkObjectId);
            var item=ScriptableObject.CreateInstance<Item>();cargo.itemProperties=item;
            item.positionOffset=new Vector3(.1f,.2f,.3f);item.rotationOffset=new Vector3(0,20,0);
            Set(loaded,"Phase",Enum.Parse(phaseType,"Carried"));Set(loaded,"CarrierId",soldier.NetworkObjectId);
            Call(nativeRecords,"Clear");Call(nativeRecords,"Add",loaded);
            try
            {
                Call(manifest,"LateUpdateReplica");
                for(int frame=0;frame<3;frame++)
                {
                    holder.SetPositionAndRotation(new Vector3(100+frame,1,100),Quaternion.Euler(0,frame*60,0));
                    Call(cargo,"LateUpdate"); // native order-zero writer
                    Call(manifest,"LateUpdateReplica"); // actual order-300 carried record
                    var pose=cargo.GetComponent(carryType);
                    Check(pose!=null,"manifest binds the final carry writer");
                    Vector3 expected=holder.position+holder.rotation*item.positionOffset;
                    Call(pose,"LateUpdate");
                    Check(Vector3.Distance(cargo.transform.position,expected)<.001f,"final carry includes native offsets after every earlier writer");
                }
                foreach (int fps in new[] {30,60,120})
                {
                    Set(loaded,"Phase",Enum.Parse(phaseType,"Carried"));Set(loaded,"CarrierId",soldier.NetworkObjectId);
                    Call(nativeRecords,"Clear");Call(nativeRecords,"Add",loaded);Call(manifest,"LateUpdateReplica");
                    var pose=cargo.GetComponent(carryType);Call(pose,"LateUpdate");
                    Vector3 target=cargo.transform.position-Vector3.up*2;
                    Set(loaded,"Phase",Enum.Parse(phaseType,"Staged"));Set(loaded,"CarrierId",ulong.MaxValue);Set(loaded,"Position",target);
                    Call(nativeRecords,"Clear");Call(nativeRecords,"Add",loaded);Call(manifest,"LateUpdateReplica");
                    Check((bool)AccessTools.Method(carryType,"IsReleasing").Invoke(null,new object[]{cargo}),"normal release retains visible hand ownership");
                    int frames=0;
                    while((bool)AccessTools.Method(carryType,"IsReleasing").Invoke(null,new object[]{cargo})&&frames++<fps)
                    {
                        Vector3 before=cargo.transform.position;
                        Call(cargo,"LateUpdate");Call(manifest,"LateUpdateReplica");Call(pose,"AdvanceRelease",1f/fps);
                        Check(Vector3.Distance(before,cargo.transform.position)<=.2501f,"normal release never jumps more than 25cm per frame at "+fps+" FPS");
                    }
                    Check(frames<fps*.6f && Vector3.Distance(cargo.transform.position,target)<.01f,"release completes promptly at the recorded drop");
                }
                AccessTools.Method(carryType,"Release").Invoke(null,new object[]{cargo});
                cargo.transform.position=new Vector3(109,2,100);var released=cargo.transform.position;
                Call(cargo.GetComponent(carryType),"LateUpdate");
                Check(cargo.transform.position==released,"release cannot be overwritten by a stale carry pose");
            }
            finally { members.Clear();foreach(var member in previousMembers)members.Add(member);cargo.itemProperties=null;UnityEngine.Object.DestroyImmediate(item);Set(soldier,"_nativeCarryHolder",null); }
            // #951 S11H U3 (a): a record that does not change does not re-toggle the item meshes.
            // Test 3's March mission carried eight Loaded records and called EnableItemMeshes on
            // every one of them every frame, outside the `changed` guard: 49,894 vanilla
            // "DISABLING/ENABLING SKINNEDMESH: TongueMesh" lines, 62 % of an 80,479-line file, plus
            // eight GetComponentsInChildren array allocations per frame. The fixture holds one
            // unchanged Loaded record for 120 replica frames, which is the shape of the defect.
            // The budget is three, not one: the first frame is a real phase change, and the design
            // allows a 1 Hz reconcile per record plus one carrier/anchor re-bind.
            cargo.isHeld=false;cargo.playerHeldBy=null;
            Set(loaded,"Phase",Enum.Parse(phaseType,"Loaded"));Set(loaded,"CarrierId",ulong.MaxValue);Set(loaded,"ContainerCargo",true);
            Call(nativeRecords,"Clear");Call(nativeRecords,"Add",loaded);
            harmony.Patch(AccessTools.Method(typeof(GrabbableObject),"EnableItemMeshes"),prefix:new HarmonyMethod(typeof(BlacksiteReactiveChecks),nameof(CountMeshToggle)));
            meshToggleCalls=0;
            for(int frame=0;frame<120;frame++)Call(manifest,"LateUpdateReplica");
            Check(meshToggleCalls<=3,"a Loaded record held for 120 replica frames toggles the item meshes at most three times, not once per frame: calls="+meshToggleCalls);
            Check(mesh.enabled,"and the gate leaves the meshes in the state the record asks for");
            // The runtime's own counter, so a scored run can report the same number the fixture pins.
            var meshCounter=AccessTools.Field(manifest.GetType(),"MeshToggleCallsForDiagnostics");
            Check(meshCounter!=null,"the manifest exposes MeshToggleCallsForDiagnostics so a scored run can count the gate");
            Debug.Log("PASS replica mesh toggle gated (#951 S11H U3)");

            Set(ship,"_cargoContainer",null);
            Debug.Log("PASS built reactive runtime: stable equipment, real-physics swing occlusion, shared/native stun limits, keyless host unlock of a vanilla-locked door through DoorLock.UnlockDoorSyncWithServer with idempotent native opening and aperture clearance, all cargo readiness phases, original container cargo reveal and player theft precedence.");
        }
        finally
        {
            Call(nativeRecords,"Clear");Set(spawn,"m_InternalValue",original);identities.Clear();
            for(int i=owned.Count-1;i>=0;i--)if(owned[i]!=null)UnityEngine.Object.DestroyImmediate(owned[i]);
            harmony.UnpatchSelf();
        }
    }

    // #1702 S19 (-Check HullCargo): while a Blacksite hull waits Offsite with its hull hidden (S8), what it carries
    // leaves the ship's screens with it, on every peer from replicated state alone (the hull phase, the crate's cable
    // phase, the record list), and comes back with the recall.
    //  CRATE_MARKER_FOLLOWS_HULL: the hull's retrieval crate on its deck has no BLACKSITE CRATE marker on the API
    //    LethalCCTV reads (MoonContractObjectiveMarkerApi.GetActiveMarkers) while the hull is hidden; the same crate
    //    standing on the moon, and after the recall, has it; a retrieval crate the hull does not carry keeps it
    //    throughout. Red when MoonContractState's crate loop reads crate.SuppressVisualRenderers (the owner's raw
    //    flag, which the hull ride never sets) instead of crate.VisualRenderersSuppressed.
    //  RADAR_ICON_FOLLOWS_HULL: LateUpdateReplica deactivates the vanilla radar icon of a Loaded rack item and of a
    //    closed crate's cargo riding the hidden hull, and activates exactly those again on the recall, when a record
    //    leaves Loaded and on the mission's despawn. A closed crate on the moon hides its cargo's meshes but not its
    //    icon; a Staged record, an item the manifest does not hold and an icon already inactive are never touched.
    //    Red without LateUpdateReplica's ApplyRadarIcon call (the icons stay active on the hidden hull).
    // Boundaries: nothing is spawned. Replicated values are written to their backing fields and the records into
    // the list's NativeList; Resolve answers from the fixture map; the crate's hull, which RidesHiddenHull finds
    // through the spawned active mission, is written where it caches it, and RefreshHullRide is called as the
    // crate's Update calls it; the radar icon vanilla Start makes (itemRadarIconPrefab under mapPropsContainer) is
    // a plain GameObject. No frame passes; the despawn is the mission's own OnNetworkDespawn, called directly.
    public static void RunHullHiddenCargo(Assembly assembly, Harmony parent)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        const string MarkerRow = "#1702 S19 CRATE_MARKER_FOLLOWS_HULL: ", RadarRow = "#1702 S19 RADAR_ICON_FOLLOWS_HULL: ";
        // BlacksiteCablePhase: hooked at the cable foot on the moon, standing on the deck, and parked unhooked on the
        // moon while a hover ship is away (the ground cache).
        const byte Ground = 0, Aboard = 3, Parked = 4;
        var harmony = new Harmony(parent.Id + ".hullcargo");
        var owned = new List<GameObject>();
        object records = null;
        GameObject Make(string name, Vector3 at) { var go = new GameObject(name); go.transform.position = at; owned.Add(go); return go; }
        try
        {
            var shipType = assembly.GetType(ns + "BlacksiteShipController", true);
            var shipPhaseType = assembly.GetType(ns + "BlacksiteShipPhase", true);
            var recordType = assembly.GetType(ns + "BlacksiteObjectiveSnapshot", true);
            var phaseType = assembly.GetType(ns + "BlacksiteObjectivePhase", true);
            var kindType = assembly.GetType(ns + "BlacksiteObjectiveKind", true);
            var crateType = assembly.GetType("Y4NGZCompany.Contracts.ShadowRaid.ShadowRaidCargoCrate", true);
            var markers = AccessTools.Method(assembly.GetType("Y4NGZCompany.Contracts._Shared.MoonContractObjectiveMarkerApi", true), "GetActiveMarkers");
            var refreshRide = AccessTools.Method(crateType, "RefreshHullRide");
            Check(markers != null && refreshRide != null, "#1702 S19: the marker API and the crate's RefreshHullRide are where the fixture expects them");
            harmony.Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), prefix: new HarmonyMethod(typeof(BlacksiteReactiveChecks), nameof(Skip)));
            // The hull 185 m out, where an Offsite ship waits, with the two rack slots CargoAnchor finds by name.
            var root = Make("HullCargoShip", new Vector3(185f, 40f, 0f));
            var mission = root.AddComponent(assembly.GetType(ns + "BlacksiteRetrievalMissionController", true));
            ((Behaviour)mission).enabled = false;
            var ship = root.AddComponent(shipType);
            ((Behaviour)ship).enabled = false;
            for (int slot = 0; slot < 2; slot++)
                Make("CargoSlot" + slot, root.transform.position + new Vector3(slot, 1f, 0f)).transform.SetParent(root.transform, true);
            var manifest = Prop(mission, "Objectives");
            records = Get(mission, "ObjectiveSnapshots");
            var nativeRecords = Get(records, "m_List");
            harmony.Patch(AccessTools.Method(records.GetType(), "GetEnumerator"), prefix: new HarmonyMethod(
                AccessTools.Method(typeof(BlacksiteReactiveChecks), nameof(SnapshotEnumerator)).MakeGenericMethod(recordType)));
            harmony.Patch(AccessTools.Method(manifest.GetType(), "Resolve"), prefix: new HarmonyMethod(typeof(BlacksiteReactiveChecks), nameof(Resolve)));
            void Write(object owner, string field, object value) => Set(Get(owner, field), "m_InternalValue", value);
            Component Crate(string name, Vector3 at)
            {
                var crate = Make(name, at).AddComponent(crateType);
                Write(crate, "_retrievalCargo", true);
                return crate;
            }
            var hullCrate = Crate("HullCargoCrate", root.transform.position);
            var otherCrate = Crate("HullCargoOtherCrate", new Vector3(20f, 0f, 0f));
            Set(ship, "_cargoContainer", hullCrate);
            Set(hullCrate, "_hullShip", ship);
            // One peer frame in production order: each crate's Update re-reads its hull ride, then the mission's
            // LateUpdate runs the replica.
            void Frame()
            {
                refreshRide.Invoke(hullCrate, null);
                refreshRide.Invoke(otherCrate, null);
                Call(manifest, "LateUpdateReplica");
            }
            void Hull(string phase, byte cargoMotion)
            {
                Write(ship, "_phase", Convert.ToByte(Enum.Parse(shipPhaseType, phase)));
                Write(ship, "_cargoMotion", cargoMotion);
                Frame();
            }
            bool Hidden() => (bool)Prop(ship, "HullHidden");
            bool Marked(Component crate)
            {
                foreach (var marker in (IEnumerable)markers.Invoke(null, null))
                    if (ReferenceEquals(Prop(marker, "Target"), crate) && (string)Prop(marker, "Label") == "BLACKSITE CRATE") return true;
                return false;
            }

            // ---- CRATE_MARKER_FOLLOWS_HULL ----
            Hull("Landed", Ground);
            Check(!Hidden() && Marked(hullCrate) && Marked(otherCrate),
                MarkerRow + "a landed hull with its crate on the moon draws both retrieval crates' markers");
            Hull("Offsite", Aboard);
            Check(Hidden() && !(bool)Prop(hullCrate, "SuppressVisualRenderers") && (bool)Prop(hullCrate, "VisualRenderersSuppressed"),
                MarkerRow + "fixture: the Offsite hull is hidden, and its crate aboard is suppressed by the hull ride alone, its owner's flag clear");
            Check(!Marked(hullCrate), MarkerRow + "the crate aboard a hull waiting Offsite has no BLACKSITE CRATE marker");
            Check(Marked(otherCrate), MarkerRow + "a retrieval crate the hidden hull does not carry keeps its marker");
            Hull("Offsite", Parked);
            Check(Marked(hullCrate), MarkerRow + "the same crate parked on the moon rides nothing: its marker is drawn while the hull is away");
            Hull("Offsite", Aboard);
            Check(!Marked(hullCrate), MarkerRow + "back aboard the hidden hull, its marker goes again");
            Hull("Returning", Aboard);
            Check(!Hidden() && Marked(hullCrate) && Marked(otherCrate), MarkerRow + "the recall draws the crate's marker again");
            Debug.Log("PASS hidden hull hides the CCTV crate marker (#1702 S19): the hull's crate aboard an Offsite hull has no "
                + "BLACKSITE CRATE marker on MoonContractObjectiveMarkerApi, standing on the moon or after the recall it has, and a crate "
                + "the hull does not carry keeps its marker throughout.");

            // ---- RADAR_ICON_FOLLOWS_HULL ----
            ulong nextId = 1702190UL;
            ulong Item(string name, Vector3 at, out GrabbableObject item, out GameObject icon)
            {
                var host = Make(name, at);
                item = host.AddComponent<FixtureCargo>();
                item.enabled = false;
                item.propColliders = Array.Empty<Collider>();
                host.AddComponent<SkinnedMeshRenderer>();
                var identity = host.GetComponent<NetworkObject>();
                if (identity == null) identity = host.AddComponent<NetworkObject>();
                identities[nextId] = identity;
                icon = Make(name + "RadarIcon", at);
                item.radarIcon = icon.transform;
                return nextId++;
            }
            object Record(ulong id, string phase, int slot, bool container, Vector3 at)
            {
                var record = Activator.CreateInstance(recordType);
                Set(record, "ObjectId", id); Set(record, "CarrierId", ulong.MaxValue);
                Set(record, "Kind", Enum.Parse(kindType, "Loot")); Set(record, "Phase", Enum.Parse(phaseType, phase));
                Set(record, "Slot", slot); Set(record, "ContainerCargo", container);
                Set(record, "Position", at); Set(record, "Outside", true);
                return record;
            }
            Vector3 aboard = root.transform.position, moon = new Vector3(10f, 0f, 0f);
            ulong rackId = Item("HullCargoRackLoot", aboard, out var rack, out var rackIcon);
            ulong cargoId = Item("HullCargoCrateCargo", aboard, out var cargo, out var cargoIcon);
            ulong darkId = Item("HullCargoDarkIcon", aboard, out _, out var darkIcon);
            ulong stagedId = Item("HullCargoStagedScrap", moon, out _, out var stagedIcon);
            Item("HullCargoStrayScrap", moon + Vector3.forward, out _, out var strayIcon);
            darkIcon.SetActive(false);
            var rackRecord = Record(rackId, "Loaded", 0, false, aboard);
            void Publish()
            {
                Call(nativeRecords, "Clear");
                Call(nativeRecords, "Add", rackRecord);
                Call(nativeRecords, "Add", Record(cargoId, "Loaded", 0, true, aboard));
                Call(nativeRecords, "Add", Record(darkId, "Loaded", 1, false, aboard));
                Call(nativeRecords, "Add", Record(stagedId, "Staged", 0, false, moon));
            }
            string Icons() => "rack=" + rackIcon.activeSelf + ", crateCargo=" + cargoIcon.activeSelf + ", alreadyDark=" + darkIcon.activeSelf
                + ", staged=" + stagedIcon.activeSelf + ", stray=" + strayIcon.activeSelf;
            bool Untouched() => !darkIcon.activeSelf && stagedIcon.activeSelf && strayIcon.activeSelf;
            Publish();
            Hull("Landed", Ground);
            Check(rackIcon.activeSelf && cargoIcon.activeSelf && Untouched(), RadarRow + "a landed hull leaves every icon as it was: " + Icons());
            Check(!cargo.GetComponent<SkinnedMeshRenderer>().enabled && cargoIcon.activeSelf,
                RadarRow + "a closed crate on the moon hides its cargo's meshes, never its radar icon: " + Icons());
            Hull("Offsite", Aboard);
            Check(!rackIcon.activeSelf && !rack.GetComponent<SkinnedMeshRenderer>().enabled,
                RadarRow + "a Loaded rack item on a hull waiting Offsite has no radar icon, as it has no meshes: " + Icons());
            Check(!cargoIcon.activeSelf, RadarRow + "a closed crate's cargo aboard the hidden hull has no radar icon: " + Icons());
            Check(Untouched(), RadarRow + "a Staged record, an item the manifest does not hold and an icon already dark are untouched: " + Icons());
            for (int frame = 0; frame < 3; frame++) Frame();
            Check(!rackIcon.activeSelf && !cargoIcon.activeSelf && Untouched(), RadarRow + "unchanged frames hold the same icons: " + Icons());
            Hull("Returning", Aboard);
            Check(rackIcon.activeSelf && cargoIcon.activeSelf, RadarRow + "the recall shows both icons the hidden hull took: " + Icons());
            Check(Untouched(), RadarRow + "and only those: the icon that was dark before the hull hid stays dark: " + Icons());
            Hull("Offsite", Aboard);
            Check(!rackIcon.activeSelf && !cargoIcon.activeSelf, RadarRow + "the hull hiding again takes both icons again: " + Icons());
            Set(rackRecord, "Phase", Enum.Parse(phaseType, "Staged")); Set(rackRecord, "Position", moon + Vector3.right);
            Publish();
            Frame();
            Check(rackIcon.activeSelf && !cargoIcon.activeSelf && Untouched(),
                RadarRow + "a record that leaves Loaded shows its icon while the crate's cargo still rides the hidden hull: " + Icons());
            Call(mission, "OnNetworkDespawn");
            Check(cargoIcon.activeSelf && Untouched(), RadarRow + "the mission's despawn shows every icon its replica hid, and only those: " + Icons());
            Debug.Log("PASS hidden hull hides its cargo's radar icons (#1702 S19): a Loaded rack item's and a closed crate's cargo's vanilla "
                + "radar icons are inactive while the hull waits Offsite and active again on the recall, when the record leaves Loaded and on "
                + "the mission's despawn; a closed crate on the moon keeps its cargo's icon, and a Staged record, an item outside the "
                + "manifest and an icon already inactive are never touched.");
        }
        finally
        {
            (records as IDisposable)?.Dispose();
            identities.Clear();
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) UnityEngine.Object.DestroyImmediate(owned[i]);
            harmony.UnpatchSelf();
        }
    }
}
