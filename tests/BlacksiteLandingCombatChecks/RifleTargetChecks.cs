using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

// #874 S10.3: what a rifle is allowed to be given as a target, and what it is allowed to shoot at.
//
// Run 3 of the 2026-09-09 raid produced Lawson's "shooting at the wall" verbatim. Member 4 turned,
// aimed, played the fire animation and aborted at the trigger three times in 2.5 s against ONE
// point: `[UAT][Shot] cancelled member=4, aligned=True, visible=False, target=(25.79, -217.21,
// 65.76)` at t=1010.11, 1011.66 and 1012.65. The floor there is y -219.59, so the point was the
// player's own camera 2.38 m up, left behind when he walked out of it, and BeginSuppressionFire
// retried it every SuppressionRetrySeconds 0.25 for as long as the contact was remembered.
// In the same fight the rifles reported reason=NoTarget for 135 ticks while the batons 8 m away
// held liveContact=True, because BlacksiteSquadDirector.TryGetExactCombatContact would not hand the
// squad's exact player to a member that could not personally see him: player knowledge was
// broadcast as awareness and never became a target. #1293 R1: there is no hand-over any more -
// every member reads the one squad table, and a rifle's own TryFindCombatTarget takes a squadmate's
// Saw row.
// And `unseen=` on a baton line was the time since the raid began, because _lastVisibleAt was
// stamped only in the rifle branch of EngageSelectedTarget. #1293 R1: unseen= is the engaged row's
// MemberSawAt for this member's own eyes, on a baton line as on a rifle line.
//
// This fixture builds the real BlacksiteCombatController on real BlacksiteSoldierAI members and the
// real BlacksiteSquadDirector, and drives the real EngageSelectedTarget, BeginSuppressionFire,
// FireShotEvent and TryFindCombatTarget over the director's real squad table, whose rows are written
// through the table's own Saw/Heard/Told the way the perception pass and the radio write them.
// Server identity, the member's director (the members are not spawned, so TryGetSquadDirector is
// handed the fixture's director), the firing lane, voice, eligibility, the fire animation and the
// replicated weapon/baton writes are the fixture boundaries. Unity cannot advance Time.time inside
// one synchronous call, so every elapsed interval is expressed the way the runtime stores it: a
// sighting is written with the time it happened.
public static class BlacksiteRifleTargetChecks
{
    private static readonly HashSet<EnemyAI> Blind = new HashSet<EnemyAI>();
    private static object fixtureDirector;
    private static bool Director(object[] __args, ref bool __result)
    { __args[0] = fixtureDirector; __result = fixtureDirector != null; return false; }
    private static int fireAnimations;

    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool Enabled(ref bool __result) { __result = true; return false; }
    private static bool Clock(ref double __result) { __result = 0d; return false; }
    private static bool NoLane(ref bool __result) { __result = false; return false; }
    private static bool Delay(ref float __result) { __result = .02f; return false; }
    private static bool FireAnimation() { fireAnimations++; return false; }
    private static bool Sight(EnemyAI __instance, ref bool __result)
    { __result = !Blind.Contains(__instance); return false; }
    private static bool WriteVariable<T>(NetworkVariableBase __instance, T value)
    { AccessTools.Field(__instance.GetType(), "m_InternalValue").SetValue(__instance, value); return false; }

    private static readonly List<string> Lines = new List<string>();
    private static bool CaptureLog(string area, string message)
    { Lines.Add("[UAT][" + area + "] " + message); return false; }
    private static string Last(string area) =>
        Lines.LastOrDefault(l => l.StartsWith("[UAT][" + area + "]", StringComparison.Ordinal)) ?? "no [UAT][" + area + "] line";
    private static string LastBatonDecision() =>
        Lines.LastOrDefault(l => l.StartsWith("[UAT][CombatDecision]", StringComparison.Ordinal) && l.Contains("weapon=Baton"))
        ?? "no [UAT][CombatDecision] weapon=Baton line";

    private static void Check(bool okay, string why) { if (!okay) throw new Exception(why); }
    private static object Get(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    private static object Prop(object target, string name) => AccessTools.Property(target.GetType(), name).GetValue(target);
    private static object Call(object target, string name, params object[] args) => AccessTools.Method(target.GetType(), name).Invoke(target, args);
    private static float Constant(Type type, string name)
    {
        var field = AccessTools.Field(type, name);
        return field != null && field.IsLiteral ? Convert.ToSingle(field.GetRawConstantValue()) : float.NaN;
    }

    public static void Run(Assembly assembly, Harmony parent, EnemyAI reference)
    {
        var harmony = new Harmony(parent.Id + ".rifletarget");
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var controllerType = assembly.GetType(ns + "BlacksiteCombatController", true);
        var directorType = assembly.GetType(ns + "BlacksiteSquadDirector", true);
        var missionType = assembly.GetType(ns + "BlacksiteRetrievalMissionController", true);
        var shipType = assembly.GetType(ns + "BlacksiteShipController", true);
        var diagnosticsType = assembly.GetType(ns + "BlacksiteDiagnostics", true);
        var snapshotType = assembly.GetType(ns + "BlacksiteWeaponSnapshot", true);
        var weaponStateType = assembly.GetType(ns + "BlacksiteWeaponState", true);
        var batonSnapshotType = assembly.GetType(ns + "BlacksiteBatonSnapshot", true);

        var owned = new List<GameObject>();
        var patched = new List<MethodBase>();
        void Patch(MethodBase method, string prefix)
        { if (method == null) return; harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteRifleTargetChecks), prefix)); patched.Add(method); }

        object director = null; fixtureDirector = null;
        Lines.Clear(); Blind.Clear(); fireAnimations = 0;
        try
        {
            foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Update", "LateUpdate" })
                Patch(AccessTools.Method(typeof(PlayerControllerB), lifecycle), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "OnDestroy"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), nameof(True));
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(True));
            Patch(AccessTools.Method(soldierType, "GetServerTime"), nameof(Clock));
            Patch(AccessTools.Method(soldierType, "HasCombatLineOfSight"), nameof(Sight));
            Patch(AccessTools.Method(soldierType, "TryGetSquadDirector"), nameof(Director));
            Patch(AccessTools.Method(soldierType, "HasCombatAimAlignment"), nameof(True));
            Patch(AccessTools.Method(soldierType, "IsPlayerCombatEligible"), nameof(True));
            Patch(AccessTools.PropertyGetter(soldierType, "IsSuppressionFireRole"), nameof(True));
            Patch(AccessTools.Method(soldierType, "TriggerCombatFireAnimation"), nameof(FireAnimation));
            Patch(AccessTools.Method(soldierType, "HoldForCombatAction"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "GetFireEventDelay"), nameof(Delay));
            Patch(AccessTools.Method(soldierType, "RequestAcquisitionVoice"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "RequestSquadVoice"), nameof(Skip));
            Patch(AccessTools.Method(controllerType, "IsFriendlyLaneBlocked"), nameof(NoLane));
            // The melee close-in releases its combat approach profile on every readiness but
            // Repositioning, which is an agent write; the agent is a fixture boundary here.
            var navigatorType = soldierType.GetNestedType("BlacksiteNavigator", BindingFlags.NonPublic | BindingFlags.Public);
            Patch(AccessTools.Method(navigatorType, "ReleaseCombatApproachProfile"), nameof(Skip));
            Patch(AccessTools.Method(directorType, "CanReport"), nameof(True));
            Patch(AccessTools.Method(directorType, "RequestVoice"), nameof(Skip));
            Patch(AccessTools.PropertyGetter(diagnosticsType, "Enabled"), nameof(Enabled));
            Patch(AccessTools.Method(diagnosticsType, "Log"), nameof(CaptureLog));
            var batonValue = AccessTools.PropertySetter(typeof(NetworkVariable<>).MakeGenericType(batonSnapshotType), "Value");
            harmony.Patch(batonValue, prefix: new HarmonyMethod(
                AccessTools.Method(typeof(BlacksiteRifleTargetChecks), nameof(WriteVariable)).MakeGenericMethod(batonSnapshotType)));
            patched.Add(batonValue);

            var root = new GameObject("RifleTargetMission"); owned.Add(root);
            root.transform.position = Vector3.zero;
            var mission = root.AddComponent(missionType);
            root.AddComponent(shipType);
            director = Activator.CreateInstance(directorType, BindingFlags.Instance | BindingFlags.NonPublic,
                null, new object[] { mission }, null);
            fixtureDirector = director;

            EnemyAI Member(int index, Vector3 at, byte equipment)
            {
                var go = new GameObject("RifleTargetMember" + index); owned.Add(go);
                go.transform.position = at;
                var member = (EnemyAI)go.AddComponent(soldierType);
                var net = member.GetComponent<NetworkObject>() ?? go.AddComponent<NetworkObject>();
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, (ulong)(7200 + index));
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(member, (ulong)(7200 + index));
                Set(member, "_index", index);
                Set(member, "_combatController", null);
                var spawn = Get(member, "_spawnState");
                var state = Prop(spawn, "Value");
                Set(state, "IsConfigured", true);
                Set(state, "MemberIndex", index);
                Set(state, "Equipment", equipment);
                Set(spawn, "m_InternalValue", state);
                member.isOutside = false; member.isEnemyDead = false;
                return member;
            }

            object Controller(EnemyAI member) => Activator.CreateInstance(controllerType,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new object[] { member }, null);

            void Weapon(EnemyAI member, string state)
            {
                var variable = AccessTools.Field(soldierType, "_weaponState").GetValue(member);
                object snapshot = AccessTools.Method(snapshotType, "CreateReady").Invoke(null, new object[] { 18, 0 });
                AccessTools.Field(snapshotType, "State").SetValue(snapshot, Enum.Parse(weaponStateType, state));
                AccessTools.Field(variable.GetType(), "m_InternalValue").SetValue(variable, snapshot);
            }

            // The reporter sees the player; the rifle 8 m away does not. That is run 3's geometry.
            var reporter = Member(0, Vector3.zero, 2);
            var rifle = Member(1, new Vector3(8, 0, 0), 2);
            // The melee member stands its own contact 1.90 m away, inside the unchanged
            // [BatonAttackMinRange 1.62, BatonAttackRange 2.17] reach annulus and on the nose, so
            // the close-in resolves inside the reach gate and never runs a lane sweep: this case is
            // about the visibility stamp, not about navigation.
            var baton = Member(3, new Vector3(10, 0, 10), 1);
            foreach (var member in new[] { reporter, rifle, baton })
                Call(director, "RegisterMember", member);
            Blind.Add(rifle);

            var playerObject = new GameObject("RifleTargetPlayer"); owned.Add(playerObject);
            var player = playerObject.AddComponent<FixturePlayer>();
            player.actualClientId = 7210UL; player.isPlayerControlled = true; player.isInsideFactory = true;
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(player, 7310UL);
            player.transform.position = new Vector3(0, 0, 3);

            float now = Time.time;
            float stale = Constant(controllerType, "SuppressionStaleSeconds");
            float retry = Constant(controllerType, "SuppressionRetrySeconds");
            float defer = Constant(controllerType, "SuppressionCancelDeferSeconds");

            // #1293 R1: the director's squad table, written through its own writers.
            object world = Prop(director, "World");
            var worldType = world.GetType();
            var playerClass = Enum.Parse(assembly.GetType(ns + "BlacksiteWorldClass", true), "Player");
            var worldSaw = AccessTools.Method(worldType, "Saw");
            var worldTryGet = AccessTools.Method(worldType, "TryGet");
            int Slot(EnemyAI member) => (int)Prop(member, "PerceptionSlot");
            // That member's eyes had the player at `at`, `age` seconds ago.
            void Seen(EnemyAI member, Vector3 at, float age) => worldSaw.Invoke(world, new object[] {
                player.NetworkObjectId, player, playerClass, at, !player.isInsideFactory, member.NetworkObjectId, Slot(member), now - age });
            // A report no eye stands behind - the radio (Told) or a hearing (Heard) - from the reporter.
            void Reported(string writer) => AccessTools.Method(worldType, writer).Invoke(world, new object[] {
                player.NetworkObjectId, player, playerClass, player.transform.position, !player.isInsideFactory, reporter.NetworkObjectId, now });
            object Row()
            {
                var args = new object[] { player.NetworkObjectId, null };
                return (bool)worldTryGet.Invoke(world, args) ? args[1] : null;
            }
            var findTarget = AccessTools.Method(soldierType, "TryFindCombatTarget");

            // S103_SUPPRESSION_STALE_POINT. A point last seen 1.2 s ago is geometry, not a target.
            // #1293 R1: the remembered point is the engaged player's row, seen by the reporter's own
            // eyes; the live selection is released, which is what a lost contact leaves him with.
            var suppressor = Controller(reporter);
            Weapon(reporter, "Ready");
            Vector3 remembered = reporter.transform.position + Vector3.forward * 8f;
            Seen(reporter, remembered, 1.2f);
            Call(suppressor, "SelectTarget", player, null, false);
            Call(suppressor, "ReleaseEngagement");
            Set(suppressor, "_nextSuppressionAttemptAt", now - 1f);
            Set(suppressor, "_shotsRemaining", 0);
            fireAnimations = 0; Lines.Clear();
            Call(suppressor, "BeginSuppressionFire");
            string readiness = Get(suppressor, "_lastFireReadiness").ToString();
            Check(fireAnimations == 0 && (int)Get(suppressor, "_shotsRemaining") == 0,
                "a point unseen for 1.20 s must not be suppressed: state=" + Prop(suppressor, "CurrentState")
                + ", fireAnimations=" + fireAnimations + ", shots=" + Get(suppressor, "_shotsRemaining")
                + ", unseen=1.20, limit=" + stale.ToString("0.00"));
            Check(readiness == "SuppressionStale",
                "the refusal is reported as its own readiness reason on the trace for that tick, was " + readiness);

            // Positive control: the same point seen 0.5 s ago is still a suppression target, so the
            // gate is a staleness test and not a blanket refusal to suppress.
            Seen(reporter, remembered, 0.5f);
            Set(suppressor, "_nextSuppressionAttemptAt", now - 1f);
            fireAnimations = 0;
            Call(suppressor, "BeginSuppressionFire");
            Check(fireAnimations == 1 && (int)Get(suppressor, "_shotsRemaining") == 1,
                "a point seen 0.50 s ago is inside the 1.00 s limit and still suppresses, fireAnimations=" + fireAnimations);

            // S103_CANCEL_DEFERS. The muzzle re-check cancels the round for sight; the next attempt
            // waits SuppressionCancelDeferSeconds, not SuppressionRetrySeconds.
            Weapon(reporter, "FiringBurst");
            Set(suppressor, "_burstSize", 1);
            Set(suppressor, "_shotsRemaining", 1);
            Set(suppressor, "_nextSuppressionAttemptAt", now);
            Blind.Add(reporter);
            fireAnimations = 0; Lines.Clear();
            Call(suppressor, "FireShotEvent");
            Blind.Remove(reporter);
            float deferred = (float)Get(suppressor, "_nextSuppressionAttemptAt") - now;
            string shot = Last("Shot");
            Check(shot.Contains("visible=False"), "the cancelled shot is the sight cancel this case is about; line was " + shot);
            Check(Mathf.Abs(deferred - 1.5f) < .001f,
                "a shot cancelled for sight defers the next suppression attempt by " + defer.ToString("0.00")
                + " s, six " + retry.ToString("0.00") + " s retries, so one wall cannot be re-aimed at three times in 2.5 s; deferred by "
                + deferred.ToString("0.00") + " s; line was " + shot);
            Check(shot.Contains("deferred=1.5"),
                "the [UAT][Shot] cancelled line carries the deferral it applied, appended at the end; line was " + shot);

            // S103_RIFLE_INHERITS_SQUAD_CONTACT. #1293 R1: the reporter's eyes write the player's row
            // and the rifle 8 m away reads the same table: its own TryFindCombatTarget takes the
            // squadmate's Saw row although its own eyes do not have the player.
            Seen(reporter, player.transform.position, 0f);
            object squadRow = Row();
            Check(squadRow != null && !(bool)Call(squadRow, "SeenByMember", Slot(rifle)),
                "the reporter's eyes hold the player and the rifle's own eyes do not, which is the whole case");
            object[] inherited = { null, null };
            bool handed = (bool)findTarget.Invoke(rifle, inherited);
            Check(handed && ReferenceEquals(inherited[0], player),
                "a rifle reading the squad's row of the player takes him as a target even with its own eyes blocked "
                + "(run 3: 135 reason=NoTarget ticks while the batons held liveContact=True 8 m away); handed=" + handed);
            // #314 locality: a row no eye wrote - the radio or a hearing - is a warning, never a target.
            foreach (string writer in new[] { "Told", "Heard" })
            {
                Call(world, "Reset");
                Reported(writer);
                object[] warned = { null, null };
                Check(!(bool)findTarget.Invoke(rifle, warned) && warned[0] == null,
                    "#314 locality is intact: a " + writer + " row of the player is a warning, never a target");
            }
            Call(world, "Reset");
            Seen(reporter, player.transform.position, 0f);

            // The same rifle, given that target, orients and does not fire: its own eyes do not have
            // the player (#1293 R1: the row's sight bit), and FireShotEvent still cancels on the
            // firing lane. This clause passes before and after the change.
            var inheritedController = Controller(rifle);
            Weapon(rifle, "Ready");
            fireAnimations = 0; Lines.Clear();
            Call(inheritedController, "EngagePlayer", (PlayerControllerB)inherited[0]);
            string inheritedReadiness = Get(inheritedController, "_lastFireReadiness").ToString();
            Check(inheritedReadiness != "NoTarget",
                "the rifle now has something to move and orient toward, was " + inheritedReadiness);
            Weapon(rifle, "FiringBurst");
            Set(inheritedController, "_burstSize", 1);
            Set(inheritedController, "_shotsRemaining", 1);
            Call(inheritedController, "FireShotEvent");
            Check(fireAnimations == 0 && Last("Shot").Contains("visible=False"),
                "and still cannot fire through the wall: the shot is cancelled at the muzzle, line was " + Last("Shot"));

            // S103_BATON_UNSEEN_TRUTHFUL. unseen= on a baton line used to be the time since the raid
            // began. #1293 R1: it is this member's own eyes on the engaged row (MemberSawAt), fed by the
            // pass, exactly as on a rifle line: a row only the reporter's eyes hold is not a recent
            // sighting of the baton's, and the baton's own sighting 0.5 s ago reads 0.50.
            var batonController = Controller(baton);
            Check((bool)Prop(baton, "UsesBaton"), "the melee member is a baton loadout");
            var visual = new GameObject("RifleTargetBatonVisual"); owned.Add(visual);
            Set(baton, "_batonModel", visual);
            player.transform.position = baton.transform.position + Vector3.forward * 1.9f;
            Call(world, "Reset");
            Seen(reporter, player.transform.position, 0f);
            Call(batonController, "SelectTarget", player, null, false);
            Set(batonController, "_nextDecisionTraceAt", now - 1f);
            Lines.Clear();
            Call(batonController, "EngageSelectedTarget");
            string neverLine = LastBatonDecision();
            int unseenAt = neverLine.IndexOf("unseen=", StringComparison.Ordinal);
            string neverValue = unseenAt < 0 ? "" : neverLine.Substring(unseenAt + 7).Split('s', ',')[0];
            bool finite = float.TryParse(neverValue, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float neverSeconds) && !float.IsInfinity(neverSeconds);
            Check(unseenAt >= 0 && !finite,
                "a baton member whose own eyes never had the contact reports no sighting of its own (unseen=Infinity), "
                + "not the reporter's and not the time since it spawned; line was " + neverLine);
            Call(world, "Reset");
            Seen(baton, player.transform.position, 0.5f);
            Set(batonController, "_nextDecisionTraceAt", now - 1f);
            Lines.Clear();
            Call(batonController, "EngageSelectedTarget");
            string batonLine = LastBatonDecision();
            Check(batonLine.Contains("unseen=0.50"),
                "a baton member that saw the contact 0.50 s ago reports unseen=0.50, not the time since it spawned; line was "
                + batonLine);

            // #1293 R1 STRANDED_SURVIVOR_FIGHTS (network-state review, finding 1). A member whose
            // transport is lost is refused his squad director - production's TryGetSquadDirector
            // refuses a stranded member, and confirmed departure takes the mission away with the
            // ship - and he is still a combatant: his own eyes' Saw row of a player 8 m out is his
            // target and his controller has the player in sight. Then the mission goes (the
            // ReleaseMission its despawn calls): he keeps his slot and the table, and the squad pass
            // runs on his call with no live mission (this fixture's mission is not a server).
            fixtureDirector = null;
            Set(reporter, "_transportLost", true);
            player.transform.position = reporter.transform.position + Vector3.forward * 8f;
            Call(world, "Reset");
            Seen(reporter, player.transform.position, 0f);
            object[] stranded = { null, null };
            bool strandedFound = (bool)findTarget.Invoke(reporter, stranded);
            bool strandedAware = (bool)Prop(reporter, "IsAware");
            Check(strandedFound && ReferenceEquals(stranded[0], player) && strandedAware,
                "#1293 R1: a stranded member reads the table of the squad that registered him - his own Saw row of a player "
                + "8 m out is his target and he is aware; found=" + strandedFound + ", aware=" + strandedAware);
            var survivor = Controller(reporter);
            Weapon(reporter, "Ready");
            Call(survivor, "EngagePlayer", player);
            string survivorReadiness = Get(survivor, "_lastFireReadiness").ToString();
            bool survivorSees = (bool)Prop(survivor, "InOwnSight");
            Check(survivorSees && (bool)Prop(survivor, "HoldsTargetRow")
                && survivorReadiness != "LostSight" && survivorReadiness != "NoTarget",
                "#1293 R1: the stranded rifle's controller holds the engaged player's row in its own sight, so the shot is "
                + "not refused for sight; inSight=" + survivorSees + ", readiness=" + survivorReadiness);
            int strandedSlot = (int)Prop(reporter, "PerceptionSlot");
            Call(director, "ReleaseMission");
            Set(director, "_nextPerceptionAt", float.NegativeInfinity);
            Call(director, "UpdatePerceptionServer");
            object[] kept = { null };
            bool keepsTable = (bool)AccessTools.Method(soldierType, "TryGetWorld").Invoke(reporter, kept)
                && ReferenceEquals(kept[0], world);
            float nextPass = (float)Get(director, "_nextPerceptionAt");
            Check(strandedSlot >= 0 && (int)Prop(reporter, "PerceptionSlot") == strandedSlot && keepsTable && nextPass > now,
                "#1293 R1: with the mission gone the survivor keeps his slot and the squad's table, and the squad pass still "
                + "runs; slot=" + strandedSlot + "->" + Prop(reporter, "PerceptionSlot") + ", table=" + keepsTable + ", nextPass=" + nextPass);
            Set(reporter, "_transportLost", false);
            fixtureDirector = director;

            // Constant pins.
            Check(stale == 1f,
                "SuppressionStaleSeconds is 1.00 s, one walk-speed corridor width (4.6 m/s x 1 s = 4.6 m), was " + stale);
            Check(defer == 1.5f,
                "SuppressionCancelDeferSeconds is 1.50 s, six 0.25 s retries and the order of the 1.5 s persistence floor, was " + defer);
            Check(retry == 0.25f, "SuppressionRetrySeconds stays 0.25 s");
            Check(Constant(controllerType, "MaximumShotRange") == 16f, "MaximumShotRange stays 16 m");

            Debug.Log("SAMPLE rifle target sharing (#874 S10.3) " + shot);
            Debug.Log("PASS rifle target sharing (#874 S10.3)");
        }
        finally
        {
            if (director != null) Call(director, "Reset");
            fixtureDirector = null;
            foreach (var go in owned) Object.DestroyImmediate(go);
            foreach (var method in patched) harmony.Unpatch(method, HarmonyPatchType.Prefix, harmony.Id);
            owned.Clear(); patched.Clear(); Lines.Clear(); Blind.Clear(); fireAnimations = 0;
        }
    }
}
