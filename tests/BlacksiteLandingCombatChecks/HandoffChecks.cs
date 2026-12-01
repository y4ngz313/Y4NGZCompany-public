using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using UnityEngine;
public static class BlacksiteHandoffChecks
{
    private static bool AllowServer(ref bool __result) { __result=true; return false; }
    private static bool Skip() => false;
    private static bool Look(Component __instance,ref Transform __result) { __result=__instance.transform;return false; }
    private static int aims,fires;
    private static bool Aim() { aims++; return false; }
    private static bool Fire() { fires++; return false; }
    private static object Get(object o,string f) => AccessTools.Field(o.GetType(),f).GetValue(o);
    private static void Set(object o,string f,object value) => AccessTools.Field(o.GetType(),f).SetValue(o,value);
    private static void Check(bool okay,string why) { if(!okay)throw new Exception(why); }
    // #1702 S18 (-Check ScanNodes): the candidate LethalCCTV.dll named by -cctvAssembly, loaded from a fixture
    // copy that resolves ahead of every profile DLL, so a deployed Gale copy never stands in. Null without it.
    internal static Assembly CctvAssembly;
    internal static string CctvCandidate;
    // -Check TurretConsole: the candidate Y4NGZShipSystems.dll named by -shipSystemsAssembly, loaded the same way. Null without it.
    internal static Assembly ShipSystemsAssembly;
    internal static string ShipSystemsCandidate;
    public static Assembly PrepareFixture()
    {
        var args=Environment.GetCommandLineArgs();string path=args[Array.IndexOf(args,"-companyAssembly")+1];
        string profile=args[Array.IndexOf(args,"-fixtureDependencies")+1];
        int coreArgument=Array.IndexOf(args,"-coreAssembly");
        if(coreArgument<0||coreArgument+1>=args.Length)throw new ArgumentException("Pass -coreAssembly with the candidate's matching Y4NGZCore.dll.");
        string core=args[coreArgument+1];
        int cctvArgument=Array.IndexOf(args,"-cctvAssembly");
        string cctv=null;
        if(cctvArgument>=0)
        {
            if(cctvArgument+1>=args.Length)throw new ArgumentException("Pass -cctvAssembly with the candidate LethalCCTV.dll.");
            cctv=Path.GetFullPath(Path.Combine(Application.dataPath,"../fixture/LethalCCTV.dll"));
            if(CctvAssembly==null)
            {
                CctvCandidate=Path.GetFullPath(args[cctvArgument+1]);
                Directory.CreateDirectory(Path.GetDirectoryName(cctv));File.Copy(CctvCandidate,cctv,true);
            }
        }
        int shipSystemsArgument=Array.IndexOf(args,"-shipSystemsAssembly");
        string shipSystems=null;
        if(shipSystemsArgument>=0)
        {
            if(shipSystemsArgument+1>=args.Length)throw new ArgumentException("Pass -shipSystemsAssembly with the candidate Y4NGZShipSystems.dll.");
            shipSystems=Path.GetFullPath(Path.Combine(Application.dataPath,"../fixture/Y4NGZShipSystems.dll"));
            if(ShipSystemsAssembly==null)
            {
                ShipSystemsCandidate=Path.GetFullPath(args[shipSystemsArgument+1]);
                Directory.CreateDirectory(Path.GetDirectoryName(shipSystems));File.Copy(ShipSystemsCandidate,shipSystems,true);
            }
        }
        // Same-version playtest DLLs may predate the candidate's API. Prefer explicit build dependencies.
        var libraries=new[]{cctv,shipSystems,core}.Where(p=>p!=null).Concat(Directory.GetFiles(Path.GetDirectoryName(path),"*.dll")).Concat(Directory.GetFiles(profile,"*.dll",SearchOption.AllDirectories)).ToArray();
        AppDomain.CurrentDomain.AssemblyResolve += (sender,eventArgs) => {
            string file=new AssemblyName(eventArgs.Name).Name+".dll";
            string found=libraries.FirstOrDefault(p=>string.Equals(Path.GetFileName(p),file,StringComparison.OrdinalIgnoreCase));
            return found==null?null:Assembly.LoadFrom(found);
        };
        var pathsType = Assembly.Load("BepInEx").GetType("BepInEx.Paths", true);
        string configRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "../BepInEx"));
        AccessTools.Method(pathsType, "SetExecutablePath").Invoke(null, new object[] {
            UnityEditor.EditorApplication.applicationPath, configRoot,
            Path.GetDirectoryName(typeof(EnemyAI).Assembly.Location), Array.Empty<string>() });
        Directory.CreateDirectory((string)AccessTools.Property(pathsType, "ConfigPath").GetValue(null));
        // Unity 2022.3.9 cannot load the unrelated spawner's newer AsyncInstantiateOperation field.
        // Stub only fixture setup boundaries before loading; handoff, eligibility and pursuit IL stay unchanged.
        string fixture=Path.Combine(Application.dataPath,"../fixture/Y4NGZCompany.dll");Directory.CreateDirectory(Path.GetDirectoryName(fixture));
        var resolver=new Mono.Cecil.DefaultAssemblyResolver();
        resolver.AddSearchDirectory(Path.Combine(Application.dataPath,"Plugins"));resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(GameObject).Assembly.Location));
        foreach(var directory in libraries.Select(Path.GetDirectoryName).Distinct())resolver.AddSearchDirectory(directory);
        using(var module=Mono.Cecil.AssemblyDefinition.ReadAssembly(path,new Mono.Cecil.ReaderParameters { AssemblyResolver=resolver }))
        {
            foreach(var boundary in new[]{new[]{"BlacksiteMonsterCombatAdapterRegistry","CollectSoldiers"},new[]{"BlacksiteSoldierAI","Awake"},new[]{"BlacksiteVanillaMonsters","SlimeAuthority"}})
            {
                var type=module.MainModule.Types.Single(t=>t.Name==boundary[0]);var method=type.Methods.FirstOrDefault(m=>m.Name==boundary[1]);
                if(method==null)continue;method.Body=new Mono.Cecil.Cil.MethodBody(method);
                if(method.ReturnType.MetadataType==Mono.Cecil.MetadataType.Boolean)
                    method.Body.Instructions.Add(Mono.Cecil.Cil.Instruction.Create(Mono.Cecil.Cil.OpCodes.Ldc_I4_0));
                method.Body.Instructions.Add(Mono.Cecil.Cil.Instruction.Create(Mono.Cecil.Cil.OpCodes.Ret));
            }
            // Constructor NavMeshPath allocations become null (the editor refuses them in a MonoBehaviour constructor;
            // each group refills them). The Stranger's static path scratch is not: ModdedDoors builds it before any
            // Stranger is constructed.
            foreach(var ctor in module.MainModule.Types.Where(t=>t.Name=="BlacksiteSoldierAI" || t.Name=="WhistleblowerEnemyAI" || t.Name=="CongregantAI" || t.Name=="BundyAIBase").SelectMany(t=>t.Methods)
                .Where(m=>m.IsConstructor && m.HasBody && !(m.IsStatic && m.DeclaringType.Name=="BundyAIBase")))
                foreach(var instruction in ctor.Body.Instructions)
                    if(instruction.OpCode==Mono.Cecil.Cil.OpCodes.Newobj && instruction.Operand is Mono.Cecil.MethodReference called && called.DeclaringType.FullName=="UnityEngine.AI.NavMeshPath")
                    { instruction.OpCode=Mono.Cecil.Cil.OpCodes.Ldnull;instruction.Operand=null; }
            module.Write(fixture);
        }
        var assembly=Assembly.LoadFrom(fixture);
        if(cctv!=null&&CctvAssembly==null)CctvAssembly=Assembly.LoadFrom(cctv);
        if(shipSystems!=null&&ShipSystemsAssembly==null)ShipSystemsAssembly=Assembly.LoadFrom(shipSystems);
        // This DLL is loaded after Unity's runtime-initialization pass. Restore NGO registration
        // without replacing NetworkVariable setters or their equality/change notifications.
        var registration=typeof(Unity.Netcode.NetworkVariableSerializationTypes);
        AccessTools.Method(registration,"InitializeIntegerSerialization").Invoke(null,null);
        foreach(var type in new[]{typeof(bool),typeof(byte),typeof(int),typeof(ulong),typeof(float),typeof(double),typeof(Vector3),typeof(Quaternion)})
        {
            AccessTools.Method(registration,"InitializeSerializer_UnmanagedByMemcpy").MakeGenericMethod(type).Invoke(null,null);
            AccessTools.Method(registration,"InitializeEqualityChecker_UnmanagedIEquatable").MakeGenericMethod(type).Invoke(null,null);
        }
        foreach (string name in new[] { "BlacksiteObjectiveSnapshot", "BlacksitePassengerSeat",
            "BlacksiteSoldierSpawnState", "BlacksiteWeaponSnapshot", "BlacksiteBatonSnapshot" })
        {
            var valueType = assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval." + name, true);
            AccessTools.Method(registration,"InitializeSerializer_UnmanagedINetworkSerializable").MakeGenericMethod(valueType).Invoke(null,null);
            AccessTools.Method(registration,"InitializeEqualityChecker_UnmanagedIEquatable").MakeGenericMethod(valueType).Invoke(null,null);
        }
        return assembly;
    }
    // #1788 W2-S2: the boundaries every fixture that borrows the real soldier stands on, in one place so the
    // All path (Run) and a focused group (-Check ObjectiveApproach) cannot drift: the registry's host gate and
    // soldier collection, the soldier's Awake and threat-look transform, the round singleton nulled (production
    // masks read ~0 without it), and the two real BlacksiteSoldierAI actors (old at x=4, next at x=6).
    internal sealed class SoldierBoundaries
    {
        internal Type Bridge;
        internal EnemyAI Old, Next;
        internal StartOfRound OldRound;
        internal void Restore() => AccessTools.Property(typeof(StartOfRound),"Instance").SetValue(null,OldRound);
    }
    internal static SoldierBoundaries EstablishSoldierBoundaries(Harmony harmony,Assembly assembly)
    {
        string ns="Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var registry=assembly.GetType(ns+"BlacksiteMonsterCombatAdapterRegistry",true);
        var bridge=assembly.GetType(ns+"BlacksiteVanillaMonsters",true);
        var soldierType=assembly.GetType(ns+"BlacksiteSoldierAI",true);
        harmony.Patch(AccessTools.Method(registry,"IsServerAuthority"),prefix:new HarmonyMethod(typeof(BlacksiteHandoffChecks),nameof(AllowServer)));
        harmony.Patch(AccessTools.Method(registry,"CollectSoldiers"),prefix:new HarmonyMethod(typeof(BlacksiteHandoffChecks),nameof(Skip)));
        var awake=AccessTools.Method(soldierType,"Awake");if(awake!=null)harmony.Patch(awake,prefix:new HarmonyMethod(typeof(BlacksiteHandoffChecks),nameof(Skip)));
        harmony.Patch(AccessTools.Method(soldierType,"GetThreatLookTransform"),prefix:new HarmonyMethod(typeof(BlacksiteHandoffChecks),nameof(Look)));
        var old=(EnemyAI)new GameObject("PreviousActualSoldier").AddComponent(soldierType);
        var next=(EnemyAI)new GameObject("NextActualSoldier").AddComponent(soldierType);
        old.transform.position=new Vector3(4,0,0);next.transform.position=new Vector3(6,0,0);
        var oldRound=StartOfRound.Instance;AccessTools.Property(typeof(StartOfRound),"Instance").SetValue(null,null);
        return new SoldierBoundaries { Bridge=bridge,Old=old,Next=next,OldRound=oldRound };
    }
    // #1788 W2-S2 (-Check ObjectiveApproach): the objective approach fixture and the lease fixture on the same
    // boundaries and real soldier the All path hands them. All reaches them since #1788 W3-S2, past #1206's
    // ride row at NavigatorChecks.cs:580, and runs green after the #1019 S5 margin follow-up.
    // This group runs those rows alone for a quicker, isolated check.
    // The round singleton is restored before they run, as it is on the All path (Run's finally restores it before
    // its objective calls), so a row sees the same StartOfRound.Instance in both.
    // One more boundary than Run's own: the mission's squad director exists only for a server, and on the All path an
    // earlier fixture's NetworkBehaviour.IsServer prefix is still installed when these classes run (the approach
    // checks never patch it themselves). Here it is installed on its own Harmony instance and removed in the finally.
    private static bool Server(ref bool __result) { __result=true; return false; }
    public static void RunObjectiveApproach(Harmony harmony,Assembly assembly)
    {
        var boundaries=EstablishSoldierBoundaries(harmony,assembly);
        boundaries.Restore();
        var host=new Harmony(harmony.Id+".objective-host");
        try
        {
            host.Patch(AccessTools.PropertyGetter(typeof(Unity.Netcode.NetworkBehaviour),"IsServer"),prefix:new HarmonyMethod(typeof(BlacksiteHandoffChecks),nameof(Server)));
            BlacksiteObjectiveApproachChecks.Run(assembly,harmony,boundaries.Next);
            BlacksiteObjectiveLeaseChecks.Run(assembly,harmony,boundaries.Next);
        }
        finally { host.UnpatchSelf(); }
    }
    public static async Task Run(Harmony harmony, NutcrackerEnemyAI enemy)
    {
        var assembly = PrepareFixture();
        var boundaries=EstablishSoldierBoundaries(harmony,assembly);
        var bridge=boundaries.Bridge;var old=boundaries.Old;var next=boundaries.Next;
        // #1293 R5: the Nutcracker is the lease's since its registry adapter folded into it. The lease's own
        // handoff (NotifySoldierUnavailable, from KillEnemy) and its gun motor on the moved clocks; the
        // lease's host gate and the gun's two native RPCs are the boundaries.
        var local=new Harmony(harmony.Id+".handoff");
        local.Patch(AccessTools.Method(bridge,"Authority"),prefix:new HarmonyMethod(typeof(BlacksiteHandoffChecks),nameof(AllowServer)));
        local.Patch(AccessTools.Method(typeof(NutcrackerEnemyAI),"AimGunServerRpc"),prefix:new HarmonyMethod(typeof(BlacksiteHandoffChecks),nameof(Aim)));
        local.Patch(AccessTools.Method(typeof(NutcrackerEnemyAI),"FireGunClientRpc"),prefix:new HarmonyMethod(typeof(BlacksiteHandoffChecks),nameof(Fire)));
        // The round singleton was nulled by EstablishSoldierBoundaries; the finally below restores it.
        void Configured(EnemyAI member,bool value){var spawn=Get(member,"_spawnState");var state=AccessTools.Property(spawn.GetType(),"Value").GetValue(spawn);Set(state,"IsConfigured",value);Set(spawn,"m_InternalValue",state);}
        var pursuits=(IDictionary)AccessTools.Field(bridge,"Pursuits").GetValue(null);
        var guns=(IDictionary)AccessTools.Field(bridge,"Guns").GetValue(null);
        var gunObject=new GameObject("LeasedNutcrackerGun");
        bool vented=enemy.ventAnimationFinished;
        try
        {
            foreach(var member in new[]{old,next}){Configured(member,true);AccessTools.Method(bridge,"Register").Invoke(null,new object[]{member});}
            var lease=Activator.CreateInstance(bridge.GetNestedType("Pursuit",BindingFlags.NonPublic),true);
            Set(lease,"Soldier",old);Set(lease,"Expires",Time.time+30f);pursuits[enemy]=lease;
            var clock=Activator.CreateInstance(bridge.GetNestedType("GunClock",BindingFlags.NonPublic),true);
            Set(clock,"NextAim",float.PositiveInfinity);guns[enemy]=clock;
            enemy.ventAnimationFinished=true;enemy.currentBehaviourStateIndex=2;enemy.gun=null;
            var aiming=AccessTools.Field(typeof(NutcrackerEnemyAI),"aimingGun");var reloading=AccessTools.Field(typeof(NutcrackerEnemyAI),"reloadingGun");
            aiming.SetValue(enemy,true);reloading.SetValue(enemy,true);old.isEnemyDead=true;
            AccessTools.Method(bridge,"NotifySoldierUnavailable").Invoke(null,new object[]{old});
            Check(pursuits.Contains(enemy) && ReferenceEquals(Get(pursuits[enemy],"Soldier"),next),"the lease hands a dead member's Nutcracker to the living teammate it sees");
            Check(enemy.currentBehaviourStateIndex==2 && (bool)aiming.GetValue(enemy) && (bool)reloading.GetValue(enemy),"handoff retains damageable state and native aim/reload flags");
            Check(ReferenceEquals(guns[enemy],clock) && float.IsPositiveInfinity((float)Get(clock,"NextAim")),"handoff does not reset the gun clocks");
            Debug.Log("PASS built production lease: death handoff preserves native combat state, aim/reload and gun clocks.");
            old.isEnemyDead=false;

            // The gun motor (TickPursuit's Nutcracker arm) on its moved clocks. No NetworkManager runs, so
            // the fixture is the dedicated server whose shot and reload the clocks themselves land.
            var gun=gunObject.AddComponent<FixtureShotgun>();
            var muzzle=new GameObject("LeasedNutcrackerMuzzle").transform;muzzle.SetParent(gunObject.transform);
            enemy.transform.position=Vector3.zero;muzzle.position=Vector3.up;muzzle.rotation=Quaternion.LookRotation(next.transform.position-muzzle.position);
            gun.shotgunRayPoint=muzzle;gun.shellsLoaded=2;enemy.gun=gun;enemy.enemyHP=3;enemy.stunNormalizedTimer=-1f;
            aiming.SetValue(enemy,false);reloading.SetValue(enemy,false);Set(clock,"NextAim",0f);
            var tick=AccessTools.Method(bridge,"TickPursuit");
            void Tick()=>tick.Invoke(null,new object[]{enemy,pursuits[enemy],.2f});
            aims=0;fires=0;Tick();
            Check(aims==1 && (float)Get(clock,"NextAim")>Time.time+3f && (float)Get(clock,"FireAt")<float.MaxValue,"a leased Nutcracker aims at its member once its muzzle bears and schedules its own shot");
            Tick();Check(aims==1,"the next aim waits for its 3.1 s clock");
            Set(clock,"FireAt",Time.time-1f);Tick();
            Check(fires==1 && gun.shellsLoaded==1 && !(bool)aiming.GetValue(enemy) && (float)Get(clock,"FireAt")==float.MaxValue,"the shot fires once on its clock and spends a shell");
            gun.shellsLoaded=0;Set(clock,"NextAim",0f);Tick();
            Check(aims==2 && fires==1 && (bool)reloading.GetValue(enemy) && (float)Get(clock,"ReloadAt")<float.MaxValue,"an empty gun reloads instead of firing");
            Set(clock,"ReloadAt",Time.time-1f);Tick();
            Check(gun.shellsLoaded==2 && !(bool)reloading.GetValue(enemy),"the reload completes on its clock");
            Debug.Log("PASS built production lease: the Nutcracker's gun aims, fires and reloads on its moved clocks.");
        }
        finally
        {
            pursuits.Remove(enemy);guns.Remove(enemy);enemy.gun=null;enemy.ventAnimationFinished=vented;
            foreach(var member in new[]{old,next}){AccessTools.Method(bridge,"Unregister").Invoke(null,new object[]{member});Configured(member,false);}
            UnityEngine.Object.DestroyImmediate(gunObject);
            boundaries.Restore();
            local.UnpatchSelf();
        }
        BlacksiteCombatContinuityChecks.Run(assembly, harmony, next, enemy);
        // #874 S10.3: the same built combat controller, plus the squad director that hands it a
        // target. Runs here, beside the other controller checks, and not at the end of the list.
        BlacksiteRifleTargetChecks.Run(assembly, harmony, next);
        BlacksiteFirePoseChecks.Run(assembly);
        BlacksiteEquipmentLifecycleChecks.Run(assembly, next);
        BlacksiteNavigatorChecks.Run(assembly, harmony, next);
        await BlacksiteElevatorBoardingChecks.Run(assembly, harmony, next);
        BlacksiteElevatorFloorChoiceChecks.Run(assembly, harmony);
        BlacksiteObjectiveApproachChecks.Run(assembly, harmony, next);
        BlacksiteObjectiveLeaseChecks.Run(assembly, harmony, next);
        // #950 S11H U2: the same container geometry, standing in rock outside the navmesh. Runs
        // straight after the approach fixture, whose shell and lock anchor it mirrors, and after
        // that fixture has unpatched the container getter it shares.
        BlacksiteObjectiveReachabilityChecks.Run(assembly, harmony, next);
        BlacksiteMonsterReciprocityChecks.Run(assembly, harmony);
        BlacksiteHazardMemoryChecks.Run(assembly, harmony);
        BlacksiteVanillaRosterChecks.Run(assembly, harmony);
        // #1019 S5: the threat table's adversarial lens - every roster class through DescribeClass
        // and Decide, and the Ignore set asserted by name. Straight after the roster fixture,
        // whose actor-construction pattern it follows.
        BlacksiteThreatTableChecks.Run(assembly, harmony);
        BlacksiteLadderPresentationChecks.Run(assembly, harmony);
        BlacksiteAlertPropagationChecks.Run(assembly, harmony, enemy);
        BlacksiteCombatArbitrationChecks.Run(assembly, harmony);
        BlacksiteWeaponAudioChecks.Run(assembly, harmony);
        // #943 S11 U5: the deck anchor, and the locker-audio failures WeaponAudioChecks parked.
        BlacksiteCargoDeckChecks.Run(assembly, harmony);
        BlacksiteCargoLandingChecks.Run(assembly, harmony);
        BlacksitePathGateChecks.Run(assembly, harmony, next);
        await BlacksiteDoorRouteChecks.Run(assembly, harmony);
        await BlacksiteEntranceTransferChecks.Run(assembly, harmony, next);
        BlacksiteSightChecks.Run(assembly, harmony, next);
        BlacksiteCombatVetoChecks.Run(assembly, harmony);
        // #874 S11 U2: the three silent v14 regressions plus the mission cover ring.
        BlacksiteSquadRegressionChecks.Run(assembly, harmony);
        // #874 S12 U4: the ship-passage deadline renewal and the interior reachability summary.
        BlacksiteCombatRecoveryChecks.Run(assembly, harmony, next);
        // #956 S12A U3: what the production speed application configures a real agent with for a
        // transit goal, and what an agent configured that way achieves over an 8 m leg.
        BlacksiteMotionPacingChecks.Run(assembly, harmony, next);
        // #955 S12A U2: six raiders, a five-room synthetic interior and the production duty board,
        // measuring how many destinations a member is issued in a minute.
        BlacksiteSquadRouteChecks.Run(assembly, harmony);
        // #965 S14 U3: the escorted witness across a paired entrance, through a cabin, and onto the
        // ship's boarding point. Runs after the duty board's fixtures because it puts a soldier in
        // the escalation roster and takes it out again in its own finally.
        BlacksiteWitnessEscortChecks.Run(assembly, harmony, next);
        // #947 S12 U2: the rifle's aim point, sight test, band distance and magazine rule against a
        // real GiantKiwiAI. Runs after the sight fixture, whose player three-sample it mirrors.
        BlacksiteKiwiSightChecks.Run(assembly, harmony);
        // #948 S12 U3: the sapsucker is avoided until it is hostile, and its eggs are footprints.
        BlacksiteKiwiAvoidanceChecks.Run(assembly, harmony);
        // #947 S12 U1: the Giant Sapsucker releases a dead soldier. Last, because it installs the
        // production Harmony prefixes on vanilla GiantKiwiAI and unpatches them in its own finally.
        BlacksiteKiwiThreatChecks.Run(assembly, harmony);
    }
}
