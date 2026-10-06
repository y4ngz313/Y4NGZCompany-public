using System;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Reflection.Emit;
using System.Collections.Generic;
using HarmonyLib;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
// The receiver substitutes only network dispatch; the installed game's enemy hit loop remains native.
public static class BlacksiteNativeChecks
{
    private static int hits, health, positionUpdates;
    private static bool PositionSent(Vector3 __0) { positionUpdates++; return false; }
    private static bool contextSeen;
    private static bool Skip() => false;
    private static bool Receive(int force, ref bool __result)
    { hits++; health -= force; contextSeen |= BlacksiteNativeShotgun.Current != null; __result = true; return false; }
    private static IEnumerable<CodeInstruction> EnemyLoop(IEnumerable<CodeInstruction> input)
    {
        var code = input.ToList(); var field = AccessTools.Field(typeof(ShotgunItem), "enemyColliders");
        int start = code.FindIndex(x => x.LoadsField(field)) - 1;
        if (start < 0 || code[start].opcode != OpCodes.Ldarg_0) throw new Exception("Native enemy-loop boundary changed");
        // Omit player camera/audio/network-owner setup in this headless fixture. No hit-loop instructions are replaced.
        code = code.Skip(start).ToList(); code[0].labels.Clear();
        for (int i = 0; i < code.Count - 1; i++)
            if (code[i].Calls(AccessTools.PropertyGetter(typeof(StartOfRound), "Instance")) && code[i+1].LoadsField(AccessTools.Field(typeof(StartOfRound), "collidersAndRoomMaskAndDefault")))
            { code[i].opcode = OpCodes.Ldc_I4_1; code[i].operand = null; code[i+1].opcode = OpCodes.Nop; code[i+1].operand = null; }
        return code;
    }
    private static void Check(bool good,string reason) { if (!good) throw new Exception(reason); }
    private const string PendingRun = "BlacksiteNativeChecks.Pending";
    [InitializeOnLoadMethod]
    private static void ResumePlayModeRun()
    {
        EditorApplication.playModeStateChanged -= OnPlayMode;
        EditorApplication.playModeStateChanged += OnPlayMode;
    }
    private static void OnPlayMode(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(PendingRun, false))
        {
            SessionState.SetBool(PendingRun, false);
            Run();
        }
    }
    public static async void Run()
    {
        // Agent binding and path state require a live player loop; combat checks alone previously
        // ran in edit mode. SessionState carries the request through the play-mode domain reload.
        if (!Application.isPlaying)
        {
            SessionState.SetBool(PendingRun, true);
            ResumePlayModeRun();
            EditorApplication.EnterPlaymode();
            return;
        }
        var harmony = new Harmony("y4ngz.blacksite.native-shotgun-fixture");
        try
        {
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(
                UnityEngine.SceneManagement.SceneManager.CreateScene("NativeChecks"));
            foreach (var type in new[]{typeof(EnemyAI),typeof(GrabbableObject)})
            { var awake=AccessTools.Method(type,"Awake"); if(awake!=null)harmony.Patch(awake,prefix:new HarmonyMethod(typeof(BlacksiteNativeChecks),nameof(Skip))); }
            // Headless fixture actors have no network spawn or round singleton to unregister from.
            harmony.Patch(AccessTools.Method(typeof(EnemyAI), "OnDestroy"),
                prefix: new HarmonyMethod(typeof(BlacksiteNativeChecks), nameof(Skip)));
            var arguments = Environment.GetCommandLineArgs();
            int selectedIndex = Array.IndexOf(arguments, "-recoveryCheck");
            if (selectedIndex >= 0)
            {
                string selected = selectedIndex + 1 < arguments.Length ? arguments[selectedIndex + 1] : "";
                if (selected != "Witness" && selected != "Raid" && selected != "Motion"
                    && selected != "Combat" && selected != "Transport" && selected != "CargoLanding"
                    && selected != "Doors" && selected != "Entrance" && selected != "Elevator" && selected != "Parity" && selected != "Patrol"
                    && selected != "CartRoutes" && selected != "CartRecovery" && selected != "Hit"
                    && selected != "MovingRifle" && selected != "MeleeCadence" && selected != "Continuity" && selected != "Body" && selected != "Chant" && selected != "SeraphimEye" && selected != "Squad"
                    && selected != "Voice" && selected != "Backup" && selected != "Hazard" && selected != "HazardMemory" && selected != "PushGrip" && selected != "PushJitter")
                    throw new ArgumentException("-recoveryCheck requires Witness, Raid, Motion, Patrol, Combat, Transport, CargoLanding, Doors, Entrance, Elevator, Parity, CartRoutes, CartRecovery, Hit, Body, Chant, SeraphimEye, MovingRifle, MeleeCadence, Continuity, Squad, Voice, Backup, Hazard, HazardMemory, PushGrip or PushJitter");
                var assembly = BlacksiteHandoffChecks.PrepareFixture();
                switch (selected)
                {
                    case "Body": BlacksiteBodySeparationChecks.Run(assembly, harmony); break;
                    case "Chant": await CongregantChantChecks.Run(assembly, harmony); break;
                    // #1336 S6: beam origin at the eye bone, the eye-bone cache, the facing guard and the eye aim.
                    case "SeraphimEye": SeraphimEyeBeamChecks.Run(assembly); break;
                    case "Witness":
                        await WitnessCaptureChecks.Run(assembly, harmony);
                        // #1271 S3b (rule 7): custody over off-mesh links, on real frames.
                        await BlacksiteWitnessEscortChecks.RunLinkCustody(assembly, harmony);
                        break;
                    case "CargoLanding":
                        BlacksiteCargoLandingChecks.Run(assembly, harmony);
                        // #874 S3: the crate's place in the ship FIFO (ground item 0, hover after the squad).
                        await BlacksiteCargoLandingChecks.RunCrateOrder(assembly, harmony);
                        // #874 N1: the Icebound touchdown pose steps real frames for the search's async deck bake.
                        await BlacksiteCargoLandingChecks.RunLipAccess(assembly, harmony);
                        break;
                    case "Raid":
                        RaidRetrievalChecks.Run(assembly, harmony);
                        // #1262 P1: a no-contract raid registers the mineshaft floor's scrap through the one oracle.
                        BlacksiteMineshaftOracleChecks.RunSalvage(assembly, harmony);
                        break;
                    case "Patrol": await BlacksitePatrolChecks.Run(assembly, harmony); break;
                    case "Voice":
                        // #1271 S8: squad radio call/response on the real voice director, then the
                        // baton-kill KillClear row, which lives in the production baton sweep fixture
                        // (needs -contractsBundlePath and -equipmentBundlePath).
                        BlacksiteVoiceChatterChecks.Run(assembly, harmony);
                        BlacksiteMeleeConnectChecks.Run(harmony);
                        break;
                    case "Backup":
                        // #1271 S3b: the backup post and player-knowledge response rows. They sit behind
                        // NavigatorChecks on the All path, which stops at #1206's standing failure, so
                        // this group is where they actually run.
                        BlacksiteDutyChecks.RunBackup(assembly, harmony);
                        // #1293 R3: a coordinator claim held through a long walk.
                        await BlacksiteClaimChecks.RunHeldThroughWalk(assembly);
                        break;
                    case "Motion":
                        BlacksiteNavigatorChecks.RunTraversal(assembly, harmony);
                        BlacksiteNavigatorChecks.RunDespawnDuringJump(assembly);
                        BlacksiteLifecycleChecks.Run(assembly, harmony);
                        BlacksiteLadderPresentationChecks.Run(assembly, harmony);
                        // #874 S3.2: the probe reads the rifle mesh's vertices, which Unity refuses once a frame
                        // has played, so it runs before the first await; its failure is thrown after every row ran.
                        ExceptionDispatchInfo poseFailure = null;
                        try { BlacksiteRiflePoseProbeChecks.Run(assembly, harmony); }
                        catch (Exception e) { poseFailure = ExceptionDispatchInfo.Capture(e); }
                        // #1293 R3: a member at rest at the end of a Partial route is decided and re-pathed once, not on every re-path.
                        await BlacksiteMotionPacingChecks.RunRouteEndQuiet(assembly, harmony);
                        // #1219 C1: a goal on an unreachable navmesh island is stalled, never arrived.
                        await BlacksiteNavigatorChecks.RunPathEndIsland(assembly, harmony);
                        poseFailure?.Throw();
                        break;
                    case "Continuity":
                        BlacksiteCombatContinuityChecks.Run(assembly, harmony);
                        break;
                    case "Squad":
                        // #1233 S8: the squad regressions (W1 W3 I6 I8) sit behind NavigatorChecks on the
                        // All path, which stops at #1206's standing failure, so this is where they run.
                        // A REPRO FAIL row is deferred by Record and only thrown here.
                        BlacksiteSquadRegressionChecks.Run(assembly, harmony);
                        BlacksiteCombatVetoChecks.ThrowDeferred();
                        break;
                    case "Hazard":
                        // #1305 H: the hazard footprint rows alone (they also run inside Combat), so a
                        // baseline or candidate DLL is judged on them without the Combat group's prefab rows.
                        await BlacksiteHazardFootprintChecks.Run(assembly, harmony);
                        break;
                    case "HazardMemory":
                        // #1305 H: the four checks the slice changed that otherwise run only on the All
                        // path, in All's order and with All's calls. BehaviourChecks gets the soldier
                        // NavigatorChecks.Run hands it there: unconfigured, initialised, a bound agent on
                        // a baked 30 x 30 m floor at (100, 0, 100) and a built combat controller.
                        var behaviourRoot = new GameObject("BehaviourDispatchSoldier");
                        var behaviourSync = AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients");
                        harmony.Patch(behaviourSync, prefix: new HarmonyMethod(typeof(BlacksiteNativeChecks), nameof(Skip)));
                        var behaviourData = UnityEngine.AI.NavMeshBuilder.BuildNavMeshData(UnityEngine.AI.NavMesh.GetSettingsByIndex(0),
                            new List<UnityEngine.AI.NavMeshBuildSource> { new UnityEngine.AI.NavMeshBuildSource {
                                shape = UnityEngine.AI.NavMeshBuildSourceShape.Box, size = new Vector3(30, .2f, 30), area = 0,
                                transform = Matrix4x4.TRS(new Vector3(100, -.1f, 100), Quaternion.identity, Vector3.one) } },
                            new Bounds(new Vector3(100, 0, 100), new Vector3(40, 10, 40)), Vector3.zero, Quaternion.identity);
                        Check(behaviourData != null, "#1305 H HazardMemory: the behaviour dispatch floor must bake");
                        var behaviourMesh = UnityEngine.AI.NavMesh.AddNavMeshData(behaviourData);
                        try
                        {
                            var behaviourType = assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteSoldierAI", true);
                            behaviourRoot.transform.position = new Vector3(100, 0, 100);
                            var behaviourSoldier = (EnemyAI)behaviourRoot.AddComponent(behaviourType);
                            behaviourSoldier.enabled = false;
                            var behaviourAgent = behaviourRoot.AddComponent<UnityEngine.AI.NavMeshAgent>();
                            behaviourSoldier.agent = behaviourAgent;
                            Check(behaviourAgent.Warp(behaviourRoot.transform.position) && behaviourAgent.isOnNavMesh,
                                "#1305 H HazardMemory: the behaviour dispatch soldier binds to its floor");
                            var behaviourNavigator = AccessTools.Property(behaviourType, "Navigator").GetValue(behaviourSoldier);
                            AccessTools.Method(behaviourNavigator.GetType(), "Bind").Invoke(behaviourNavigator, new object[] { behaviourAgent });
                            AccessTools.Field(behaviourType, "_initialized").SetValue(behaviourSoldier, true);
                            AccessTools.Field(behaviourType, "_combatController").SetValue(behaviourSoldier, Activator.CreateInstance(
                                assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteCombatController", true),
                                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic,
                                null, new object[] { behaviourSoldier }, null));
                            BlacksiteBehaviourChecks.Run(assembly, harmony, behaviourSoldier);
                        }
                        finally
                        {
                            harmony.Unpatch(behaviourSync, HarmonyPatchType.Prefix, harmony.Id);
                            UnityEngine.Object.DestroyImmediate(behaviourRoot);
                            behaviourMesh.Remove(); UnityEngine.Object.DestroyImmediate(behaviourData);
                        }
                        BlacksiteMonsterReciprocityChecks.Run(assembly, harmony);
                        BlacksiteHazardMemoryChecks.Run(assembly, harmony);
                        BlacksiteKiwiAvoidanceChecks.Run(assembly, harmony);
                        break;
                    case "Combat":
                        BlacksiteCombatArbitrationChecks.Run(assembly, harmony);
                        BlacksiteVanillaRosterChecks.Run(assembly, harmony);
                        // #874 N7: rifle guards - the captor shot clear of the held squadmate and the
                        // outdoor near-threat engagement. Own world, own patches; awaited because it
                        // steps frames until the play-mode clock has left 0 (the aim settle needs it).
                        await BlacksiteRifleGuardChecks.Run(assembly, harmony);
                        // #874 N8: the Old Bird - the baton flees, the rifle's two warning bursts, the
                        // stomp that makes an unfired rifle flee. Synchronous, own world, own patches.
                        BlacksiteVanillaRosterChecks.RunOldBirdEncounter(assembly, harmony);
                        // #874 F09: the physical coil encounter steps real frames through the
                        // shipped layer matrix and the authored soldier hit capsule, so this run
                        // must be invoked with -contractsBundlePath AND -equipmentBundlePath.
                        await BlacksiteVanillaRosterChecks.RunPhysicalCoilEncounter(assembly, harmony);
                        // #1219 F1: the one hit resolver and the monster damage table, rows (a)-(e).
                        BlacksiteHitContractChecks.Run(assembly, harmony);
                        // #1271 S3a: the elected Coil-Head observer still fires and keeps its watch, and a rifle
                        // with no line, cover or approach hands the think to its duty. Real frames, own world.
                        await BlacksiteCoilWatchFireChecks.Run(assembly, harmony);
                        await BlacksiteHazardFootprintChecks.Run(assembly, harmony);
                        // #1293 R3: six production members at 30/60/120 fps on real frames - the squad fights,
                        // the brain's share of a frame, and two brain events; the actual prefab again, so the
                        // same -contractsBundlePath and -equipmentBundlePath as the coil encounter above.
                        await BlacksiteSquadPerfChecks.Run(assembly, harmony);
                        break;
                    case "Hit":
                        // #1219 F1: run the hit contract and rendered flash, then the existing cue,
                        // physical reach and occlusion regressions against the same candidate DLL.
                        // This route deliberately does not enter All's unrelated navigator checks.
                        BlacksiteHitContractChecks.Run(assembly, harmony);
                        await BlacksiteHitContractChecks.RunFlashCapture(assembly, harmony);
                        BlacksiteMeleeCadenceChecks.Run(harmony);
                        BlacksiteMeleeReachChecks.Run(harmony);
                        // Keep Connect last: its extra soldier/player/crawler scene has historically
                        // perturbed later melee fixtures. Each fixture retains its own cleanup.
                        BlacksiteMeleeConnectChecks.Run(harmony);
                        break;
                    case "MovingRifle":
                        // #1219 F2.1: the rifleman against a lateral 8-12 m contact, 30 s per rate at
                        // 30/60/120 fps on real frames; needs -contractsBundlePath and -equipmentBundlePath.
                        // -f2Baseline records the C baseline; -f2BaselineEvidence compares against it.
                        await BlacksiteMovingRifleChecks.Run(assembly, harmony);
                        break;
                    case "MeleeCadence":
                        // #1219 F2.2: the baton swing timing on the bundled clips at the policy's
                        // attack playback factor, including the clip time at every confirmed hit
                        // (S1219_BATONHIT). The same row runs last-but-several on the All path.
                        BlacksiteMeleeCadenceChecks.Run(harmony);
                        break;
                    case "Doors":
                        var doorRoot = new GameObject("LockedDoorSoldier");
                        try
                        {
                            var doorSoldier = (EnemyAI)doorRoot.AddComponent(
                                assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteSoldierAI", true));
                            doorSoldier.enabled = false;
                            // #874 (asylum door) / #1233 S5: discovery on a standing member, then the
                            // crossing on real frames with four production members.
                            BlacksitePathGateChecks.Run(assembly, harmony, doorSoldier);
                            await BlacksiteDoorRouteChecks.Run(assembly, harmony);
                        }
                        finally { UnityEngine.Object.DestroyImmediate(doorRoot); }
                        break;
                    case "Entrance":
                        // #1293 R3: an event the brain observes itself (Brain.Raise) marks the squad planner.
                        await BlacksiteEntranceTransferChecks.RunPlannerMark(assembly, harmony);
                        var entranceRoot = new GameObject("EntranceTransferSoldier");
                        try
                        {
                            var entranceSoldier = (EnemyAI)entranceRoot.AddComponent(
                                assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteSoldierAI", true));
                            entranceSoldier.enabled = false;
                            await BlacksiteEntranceTransferChecks.Run(assembly, harmony, entranceSoldier);
                        }
                        finally { UnityEngine.Object.DestroyImmediate(entranceRoot); }
                        // #874 N6: the squad's door weighs the objective; the mineshaft car joins storeys.
                        BlacksiteObjectiveDoorChecks.Run(assembly, harmony);
                        // #1233 S1: the coupled cart and pusher cross the paired door as one transaction.
                        await BlacksiteApproachChecks.RunCoupledPortal(assembly, harmony);
                        // #1233 S3 (P2): escorts keep their follow, cross once and form up on the carrier.
                        await BlacksiteEntranceTransferChecks.RunEscortDoor(assembly, harmony);
                        // #1305 G2 (R16): inside members at the doorway on the recall's Board order cross on the
                        // route's entrance leg with no decision after their commit (M7, EntranceTransferChecks.cs).
                        await BlacksiteEntranceTransferChecks.RunArrivedInsideCrossesOnLeg(assembly, harmony);
                        // #1305 G2 (R16): an outside member whose goal is inside crosses a door whose outside
                        // anchor is 1.57 m off the navmesh (Vertigo) on the route's entrance leg.
                        await BlacksiteEntranceTransferChecks.RunOffMeshDoorEnters(assembly, harmony);
                        // #1305 E3: a locked vanilla door that ends a route is unlocked from any approach angle.
                        await BlacksiteDoorHandChecks.Run(assembly, harmony);
                        break;
                    case "Elevator":
                        // #874 N5 / #1293 R4 / #1305 G3: the mineshaft car's geometry rows and its link
                        // (ElevatorLinkChecks.cs). They sit behind NavigatorChecks on the All path,
                        // which stops at C874_COUPLED_HOLD (#1206), so this group is where they actually run.
                        var elevatorRoot = new GameObject("ElevatorSoldier");
                        try
                        {
                            var elevatorSoldier = (EnemyAI)elevatorRoot.AddComponent(
                                assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteSoldierAI", true));
                            elevatorSoldier.enabled = false;
                            await BlacksiteElevatorBoardingChecks.Run(assembly, harmony, elevatorSoldier);
                            BlacksiteElevatorFloorChoiceChecks.Run(assembly, harmony);
                            // #1233 S3 (P1): an escort's goal follows its operator onto the car's other storey.
                            await BlacksiteElevatorFloorChoiceChecks.RunEscortAnchor(assembly, harmony);
                            // #1262 P1: the one reachability oracle rides the car; the cart's proof lands on its own storey.
                            BlacksiteMineshaftOracleChecks.Run(assembly, harmony);
                            // #1262 P3: outdoors the oracle owns the flood rule the navigator refuses by.
                            BlacksiteMineshaftOracleChecks.RunFlood(assembly);
                            // #1305 G3: the car is a group crossing; vanilla's call cooldown answers one call (ElevatorGroupChecks.cs).
                            await BlacksiteElevatorBoardingChecks.RunGroupRows(assembly, harmony);
                        }
                        finally { UnityEngine.Object.DestroyImmediate(elevatorRoot); }
                        break;
                    case "CartRoutes":
                        await BlacksiteParityChecks.Run(assembly, harmony, cartRoutesOnly: true);
                        break;
                    case "CartRecovery":
                        // #1219 D3: the stuck-cart verdict and the mission's answer on the coupling
                        // harness, independent of the Transport group's standing first failure.
                        await BlacksiteApproachChecks.RunCartRecovery(assembly, harmony);
                        break;
                    case "Parity":
                        // #874 S0: the vanilla parity harness on real interior tiles, every tile x rate.
                        await BlacksiteParityChecks.Run(assembly, harmony);
                        break;
                    case "Transport":
                        // #987 / #1219: the lift-off's occupancy probes on a real ship controller,
                        // first, as the rendezvous rows they came from ran here.
                        BlacksiteDepartureProbeChecks.Run(assembly);
                        // #874 wave 1: the recovery rows run before the physical coupling, whose
                        // standing C874_STRAIGHT_LINE failure (#1206) otherwise stops the group
                        // before any of them has run.
                        var recoveryRoot = new GameObject("PassageRecoverySoldier");
                        try
                        {
                            var recoverySoldier = (EnemyAI)recoveryRoot.AddComponent(
                                assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteSoldierAI", true));
                            recoverySoldier.enabled = false;
                            BlacksiteCombatRecoveryChecks.Run(assembly, harmony, recoverySoldier);
                            BlacksiteCombatRecoveryChecks.Aggregate();
                        }
                        finally { UnityEngine.Object.DestroyImmediate(recoveryRoot); }
                        // #1305 slice L: touchdown publishes the sealed landing plan and never re-judges it;
                        // before the crossing rows, which seal through the same path.
                        BlacksiteShipCrossingChecks.RunSealedTouchdown(assembly, harmony);
                        // #1305 C7: the real landing search refuses Burrow's cactus pose and seals one whose live ladder leg is complete.
                        await BlacksiteShipCrossingChecks.RunBurrowStarboardSeal(assembly, harmony);
                        // #1305 C5: the search's ladder-top gate and the hull passage's ladder leg agree at its boundary.
                        await BlacksiteShipCrossingChecks.RunLadderTopGate(assembly, harmony);
                        // #1305 C4 review: the corridor advance judges the raw route point, never its sampled issue.
                        await BlacksiteShipCrossingChecks.RunSampledShift(assembly, harmony);
                        // #874 S3: the ship's two deck links and its one FIFO, on production soldiers
                        // and real frames; before the coupling for the same #1206 reason.
                        await BlacksiteShipCrossingChecks.RunHoverExit(assembly, harmony);
                        await BlacksiteShipCrossingChecks.RunGroundExitAndReturn(assembly, harmony);
                        // #1233 S4: a Vow-like 6 m hover; corridor followers leave the deck by a crossing
                        // and the station leaves the grace after the live aboard count reads 0.
                        await BlacksiteShipCrossingChecks.RunHoverGroundRouteEgress(assembly, harmony);
                        await BlacksiteApproachChecks.RunPhysicalCoupling(assembly, harmony);
                        break;
                    case "PushGrip":
                        // #1305 E5: hands on the grips - the pusher's body and first-person arms on the shipped cart's grips.
                        BlacksitePushGripChecks.Run(assembly);
                        break;
                    case "PushJitter":
                        // #1305 E6: the third-person pusher, camera and head, frame by frame on the shipped cart; red on reversal.
                        await BlacksitePushJitterChecks.Run(assembly, harmony);
                        break;
                }
                File.WriteAllText(Path.Combine(Application.dataPath, "../results.txt"), "PASS focused " + selected);
                EditorApplication.Exit(0);
                return;
            }
            harmony.Patch(typeof(EnemyAICollisionDetect).GetInterfaceMap(typeof(IHittable)).TargetMethods.Single(), prefix:new HarmonyMethod(typeof(BlacksiteNativeChecks),nameof(Receive)));
            harmony.Patch(AccessTools.Method(typeof(ShotgunItem),"ShootGun"),transpiler:new HarmonyMethod(typeof(BlacksiteNativeChecks),nameof(EnemyLoop)));
            harmony.CreateClassProcessor(typeof(BlacksiteNativeShotgunPatch)).Patch();
            var shooter=new GameObject("Nutcracker").AddComponent<FixtureNutcracker>();
            var gun=new GameObject("NativeShotgun").AddComponent<FixtureShotgun>(); AccessTools.Field(typeof(ShotgunItem),"heldByEnemy").SetValue(gun,shooter);
            var receiver=new GameObject("Receiver").AddComponent<BlacksiteSoldierAI>();
            for(int i=0;i<2;i++)
            { var go=new GameObject("Body"+i);go.layer=19;go.transform.SetParent(receiver.transform);go.transform.position=new Vector3(0,1+i*.6f,5);go.AddComponent<BoxCollider>().size=new Vector3(.7f,.7f,.7f);go.AddComponent<FixtureCollision>().mainScript=receiver; }
            Physics.SyncTransforms(); hits=0;health=4;
            gun.ShootGun(new Vector3(0,1,0),Vector3.forward);
            Check(hits==1 && health==1,"native shotgun plus production observer must hit exactly once at medium range");
            Check(contextSeen && BlacksiteNativeShotgun.Current==null,"native damage context is present during the hit and restored afterward");
            BlacksiteNativeShotgun.ApplyDedicated(shooter);
            Check(hits==1,"non-server fixture cannot apply dedicated fallback");
            var wall=new GameObject("Wall");wall.transform.position=new Vector3(0,1,2);wall.AddComponent<BoxCollider>().size=new Vector3(10,4,.5f);Physics.SyncTransforms();
            gun.ShootGun(new Vector3(0,1,0),Vector3.forward);Check(hits==1,"native loop preserves wall occlusion");
            UnityEngine.Object.DestroyImmediate(wall); Physics.SyncTransforms();
            await BlacksiteHandoffChecks.Run(harmony, shooter);
            harmony.Patch(AccessTools.Method(typeof(EnemyAI),"UpdateEnemyPositionRpc"),prefix:new HarmonyMethod(typeof(BlacksiteNativeChecks),nameof(PositionSent)));
            shooter.enemyType=ScriptableObject.CreateInstance<EnemyType>();
            AccessTools.Field(typeof(EnemyAI),"updatePositionThreshold").SetValue(shooter,.2f);
            shooter.transform.position=Vector3.zero;shooter.serverPosition=Vector3.zero;
            for(int frame=0;frame<60;frame++){shooter.transform.position+=Vector3.forward*(1.65f/60f);shooter.SyncPositionToClients();}
            Check(positionUpdates>=6 && Vector3.Distance(shooter.serverPosition,shooter.transform.position)<.21f,"small physical steps accumulate into native network updates");
            // #874 S2.2: the isolated fixture copy HandoffChecks wrote is already loaded; LoadFrom returns it.
            BlacksiteMeleeApproachChecks.Run(harmony);
            BlacksiteBodySeparationChecks.Run(System.Reflection.Assembly.LoadFrom(Path.Combine(Application.dataPath,"../fixture/Y4NGZCompany.dll")), harmony);
            BlacksiteMeleeCadenceChecks.Run(harmony);
            BlacksiteMeleeReachChecks.Run(harmony);
            BlacksiteLifecycleChecks.Run(System.Reflection.Assembly.LoadFrom(Path.Combine(Application.dataPath,"../fixture/Y4NGZCompany.dll")), harmony);
            BlacksiteRiflePoseProbeChecks.Run(System.Reflection.Assembly.LoadFrom(Path.Combine(Application.dataPath,"../fixture/Y4NGZCompany.dll")), harmony);
            var recoveryAssembly=System.Reflection.Assembly.LoadFrom(Path.Combine(Application.dataPath,"../fixture/Y4NGZCompany.dll"));
            await WitnessCaptureChecks.Run(recoveryAssembly, harmony);
            RaidRetrievalChecks.Run(recoveryAssembly, harmony);
            // #1271 S8: squad radio call/response; own director, members and fake clips, all removed.
            BlacksiteVoiceChatterChecks.Run(recoveryAssembly, harmony);
            // #988 B1/B2: what the swept weapon may be stopped or consumed by, and what it does with
            // a contact standing inside its own minimum reach. LAST on purpose: it puts a second
            // BlacksiteSoldierAI, a PlayerControllerB and a CrawlerAI into this shared scene, and
            // that was measured to perturb a fixture that ran after it (BlacksiteReactiveChecks'
            // own attempt at these cases moved BlacksiteMeleeApproachChecks' 6.6 m/s sprint break
            // from 3.34 m to 2.41 m with no runtime change at all).
            BlacksiteMeleeConnectChecks.Run(harmony);
            // #874 S0: the vanilla parity harness, after every existing group so the sweep's All run
            // reaches it; it builds and removes its own tiles, bakes and actors.
            await BlacksiteParityChecks.Run(System.Reflection.Assembly.LoadFrom(Path.Combine(Application.dataPath,"../fixture/Y4NGZCompany.dll")), harmony);
            await BlacksitePatrolChecks.Run(recoveryAssembly, harmony);
            File.WriteAllText(Path.Combine(Application.dataPath, "../results.txt"),
                "PASS Blacksite native checks (All). See the per-fixture output for measured geometry, timings and assertions.");
            EditorApplication.Exit(0);
        }
        catch(Exception e) { Debug.LogException(e);EditorApplication.Exit(1); }
    }
}
