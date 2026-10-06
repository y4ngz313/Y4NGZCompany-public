using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

// #874 S7.1 and S7.5: what a sighting is allowed to be throttled by, and what a monster that has
// already acquired a soldier is allowed to tell that soldier before he can see it.
//
// The 2026-09-09 Offense run raised the squad's alert state five times in 347 s (t=240.9, 254.0,
// 266.1, 277.3, 288.1) because BlacksiteSquadDirector.PropagateAlert sat inside the ten-second
// voice bark block. Members 0, 2 and 3 reacted to the t=230.0 sighting 10.1 s, 5.6 s and 34.5 s
// late (findings-reactivity.md, contact table rows C2 to C4), so a diagnostics/voice cadence was
// deciding perception. And the crawler that killed member 0 was announced by MonsterAdapter
// passive acquire at t=309.3, 7.9 m out and 2.7 s before the kill, without touching that
// soldier's awareness at all.
//
// #1293 R1: nothing is propagated any more. The squad has ONE world model (BlacksiteWorldModel,
// the director's World) and every member reads the same row, so the 14/20/35 m shares, their
// cooldowns and the [UAT][Alert] propagation line are gone with NoteAlert. What this fixture
// still pins is what the S7.1 finding was about: the contact bark (AnnounceContactServer, one
// ContactBarkCooldownSeconds clock per class) is the voice cadence and gates nothing a member
// knows; a new or reacquired row makes every living member decide now (the director's pass on
// World.ChangeCount), at any distance; and an adapter acquire (S7.5) writes a Told row - the
// squad knows, the soldier turns, draws and decides, and nobody may fire on it.
//
// The fixture builds the real director on real BlacksiteSoldierAI members at 0, 16, 18 and 25 m.
// Sight is the fixture boundary: a member's sighting is the write the pass's eyes make
// (World.Saw, then the member's own NoteWorldChange). Server identity, the unspawned mission's
// director lookup, voice and the replicated-variable writes are the other boundaries.
public static class BlacksiteAlertPropagationChecks
{
    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool Enabled(ref bool __result) { __result = true; return false; }
    private static bool Clock(ref double __result) { __result = 0d; return false; }
    private static bool WriteVariable<T>(NetworkVariableBase __instance, T value)
    { AccessTools.Field(__instance.GetType(), "m_InternalValue").SetValue(__instance, value); return false; }
    // Every voice request the director makes: the bark's observable effect.
    private static int voices;
    private static bool Voice() { voices++; return false; }
    private static object fixtureDirector;
    private static bool Director(object[] __args, ref bool __result)
    { __args[0] = fixtureDirector; __result = fixtureDirector != null; return false; }
    // The director's pass runs only on an initialized server mission; answered for the fixture's
    // one mission while the fixture runs a pass (IsInitialized here, IsServer in Pass).
    private static object passMission;
    private static bool PassMission(object __instance, ref bool __result)
    { if (passMission == null || !ReferenceEquals(__instance, passMission)) return true; __result = true; return false; }

    private static readonly List<string> Lines = new List<string>();
    private static bool CaptureLog(string area, string message)
    { Lines.Add("[UAT][" + area + "] " + message); return false; }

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

    public static void Run(Assembly assembly, Harmony parent, EnemyAI monster)
    {
        var harmony = new Harmony(parent.Id + ".alertpropagation");
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var directorType = assembly.GetType(ns + "BlacksiteSquadDirector", true);
        var missionType = assembly.GetType(ns + "BlacksiteRetrievalMissionController", true);
        var shipType = assembly.GetType(ns + "BlacksiteShipController", true);
        var classType = assembly.GetType(ns + "BlacksiteWorldClass", true);
        var diagnosticsType = assembly.GetType(ns + "BlacksiteDiagnostics", true);
        var batonSnapshotType = assembly.GetType(ns + "BlacksiteBatonSnapshot", true);
        var batonPhaseType = assembly.GetType(ns + "BlacksiteBatonPhase", true);

        var owned = new List<GameObject>();
        var patched = new List<MethodBase>();
        void Patch(MethodBase method, string prefix)
        { if (method == null) return; harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteAlertPropagationChecks), prefix)); patched.Add(method); }

        Vector3 savedMonsterPosition = monster.transform.position;
        Quaternion savedMonsterRotation = monster.transform.rotation;
        object director = null;
        Lines.Clear(); voices = 0;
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
            Patch(AccessTools.Method(soldierType, "TryGetSquadDirector"), nameof(Director));
            Patch(AccessTools.Method(soldierType, "RequestSquadVoice"), nameof(Skip));
            Patch(AccessTools.Method(directorType, "CanReport"), nameof(True));
            Patch(AccessTools.Method(directorType, "RequestVoice"), nameof(Voice));
            Patch(AccessTools.PropertyGetter(missionType, "IsInitialized"), nameof(PassMission));
            Patch(AccessTools.PropertyGetter(diagnosticsType, "Enabled"), nameof(Enabled));
            Patch(AccessTools.Method(diagnosticsType, "Log"), nameof(CaptureLog));
            var batonValue = AccessTools.PropertySetter(typeof(NetworkVariable<>).MakeGenericType(batonSnapshotType), "Value");
            harmony.Patch(batonValue, prefix: new HarmonyMethod(
                AccessTools.Method(typeof(BlacksiteAlertPropagationChecks), nameof(WriteVariable)).MakeGenericMethod(batonSnapshotType)));
            patched.Add(batonValue);

            var root = new GameObject("AlertPropagationMission"); owned.Add(root);
            root.transform.position = Vector3.zero;
            var mission = root.AddComponent(missionType);
            root.AddComponent(shipType);
            director = Activator.CreateInstance(directorType, BindingFlags.Instance | BindingFlags.NonPublic,
                null, new object[] { mission }, null);
            fixtureDirector = director;

            // 16 and 18 m were inside the old 20 m voice alert radius and 25 m outside it. #1293 R1:
            // the placement is kept so the rows below show that knowledge no longer has a radius.
            var placement = new[] { Vector3.zero, new Vector3(16, 0, 0), new Vector3(18, 0, 0), new Vector3(25, 0, 0) };
            var members = new EnemyAI[placement.Length];
            for (int i = 0; i < placement.Length; i++)
            {
                var go = new GameObject("AlertMember" + i); owned.Add(go);
                go.transform.position = placement[i];
                var member = (EnemyAI)go.AddComponent(soldierType);
                var net = member.GetComponent<NetworkObject>() ?? go.AddComponent<NetworkObject>();
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, (ulong)(7100 + i));
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(member, (ulong)(7100 + i));
                Set(member, "_index", i);
                Set(member, "_combatController", null);
                var spawn = Get(member, "_spawnState");
                var state = Prop(spawn, "Value");
                Set(state, "IsConfigured", true);
                Set(state, "MemberIndex", i);
                Set(state, "Equipment", (byte)1);
                Set(spawn, "m_InternalValue", state);
                member.isOutside = false; member.isEnemyDead = false;
                members[i] = member;
                Call(director, "RegisterMember", member);
            }

            var playerObject = new GameObject("AlertObservedPlayer"); owned.Add(playerObject);
            var player = playerObject.AddComponent<FixturePlayer>();
            player.actualClientId = 7110UL; player.isPlayerControlled = true; player.isInsideFactory = true;
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(player, 7110UL);
            player.transform.position = new Vector3(0, 0, 8);

            var world = Prop(director, "World");
            var saw = AccessTools.Method(world.GetType(), "Saw");
            var noteChange = AccessTools.Method(soldierType, "NoteWorldChange");
            ulong playerKey = player.NetworkObjectId, monsterKey = monster.NetworkObjectId;
            int Slot(int index) => (int)Prop(members[index], "PerceptionSlot");
            // What the pass does when a member's eyes see a subject: the Saw write, then that member's
            // own transition handling (the [UAT][World] line and, for a new or reacquired threat, the bark).
            string See(int index, object subject, string cls, Vector3 at, bool outside, ulong key)
            {
                object change = saw.Invoke(world, new object[] { key, subject, Enum.Parse(classType, cls), at, outside,
                    members[index].NetworkObjectId, Slot(index), Time.time });
                noteChange.Invoke(members[index], new object[] { world, key, change });
                return change.ToString();
            }
            string SeePlayer(int index) => See(index, player, "Player", player.transform.position, !player.isInsideFactory, playerKey);
            string SeeMonster(int index) => See(index, monster, "Monster", monster.transform.position, monster.isOutside, monsterKey);
            object Row(ulong key) { object[] args = { key, null }; return (bool)Call(world, "TryGet", args) ? args[1] : null; }
            // Every eye lost the row a second ago - past the sight grace - so the next sighting is a reacquisition.
            void LoseSight(ulong key) { var row = Row(key); Set(row, "SightMask", 0u); Set(row, "SawAt", Time.time - 1f); }
            bool IsAware(int index) => (bool)Prop(members[index], "IsAware");
            // The director's one perception pass, its 0.1 s clock released (no frame advances in here).
            // The mission is a server through the shipped setter, never a getter prefix: the installed
            // NetworkBehaviour.IsServer is an auto-property the JIT inlines into UpdatePerceptionServer,
            // and an earlier fixture in the same run (RifleTargetChecks' stranded survivor) compiles that
            // pass before this one patches anything, so a prefix would never be reached.
            var isServer = AccessTools.Property(typeof(NetworkBehaviour), "IsServer");
            void Pass()
            {
                passMission = mission;
                isServer.SetValue(mission, true);
                try { Set(director, "_nextPerceptionAt", float.NegativeInfinity); Call(director, "UpdatePerceptionServer"); }
                finally { passMission = null; isServer.SetValue(mission, false); }
            }
            // #1020 S6, #1293 R3: what a member does when it ACCEPTS a "decide now" (RequestDecision)
            // is mark its brain dirty through Brain.Invalidate(cause), and the brain counts that - so
            // a request is measured as a DELTA.
            object Brain(int index) => Prop(members[index], "Brain");
            int Invalidations(int index) => (int)Prop(Brain(index), "Invalidations");
            int[] Snapshot()
            {
                var counts = new int[members.Length];
                for (int i = 0; i < members.Length; i++) counts[i] = Invalidations(i);
                return counts;
            }
            string Deltas(int[] before) => string.Join(",", Enumerable.Range(0, members.Length).Select(i => Invalidations(i) - before[i]));
            float barkCooldown = Constant(directorType, "ContactBarkCooldownSeconds");

            // D. The contact bark is the voice cadence: the first sighting of a player barks and arms
            // ContactBarkCooldownSeconds; a reacquisition inside it is not re-announced.
            string firstSighting = SeePlayer(0);
            float armedBarkAt = (float)Get(director, "_nextPlayerContactBarkAt");
            Check(firstSighting == "New" && voices == 1 && armedBarkAt == Time.time + barkCooldown,
                "the first sighting of a player barks once and arms the contact bark for ContactBarkCooldownSeconds; saw="
                + firstSighting + ", voices=" + voices + ", armed in " + (armedBarkAt - Time.time) + " s");
            LoseSight(playerKey);
            string reacquired = SeePlayer(1);
            Check(reacquired == "Reacquired" && voices == 1 && (float)Get(director, "_nextPlayerContactBarkAt") == armedBarkAt,
                "a reacquisition inside the bark cooldown is not re-announced and does not re-arm it; saw=" + reacquired + ", voices=" + voices);
            // #1293 R1: the bark gates nothing a member knows, and knowledge has no radius. The old rows
            // raised members 1 and 2 inside 20 m and left member 3 at 25 m unraised; every member now
            // reads the same row.
            Check(IsAware(1) && IsAware(2) && IsAware(3),
                "#1293 R1: every member reads the squad's row - members at 16, 18 and 25 m all know the player inside the bark cooldown");
            var playerRow = Row(playerKey);
            Check((bool)Call(playerRow, "SeenByMember", Slot(1)) && !(bool)Call(playerRow, "SeenByMember", Slot(3)),
                "only the eyes that saw him hold his sight bit: member 1 does, member 3 at 25 m does not");

            // D on the monster track: the same rule on its own clock.
            voices = 0;
            string monsterSighting = SeeMonster(0);
            float armedMonsterBarkAt = (float)Get(director, "_nextMonsterContactBarkAt");
            Check(monsterSighting == "New" && voices == 1 && armedMonsterBarkAt == Time.time + barkCooldown,
                "the first sighting of a monster barks on its own clock, armed for ContactBarkCooldownSeconds; saw="
                + monsterSighting + ", voices=" + voices);
            LoseSight(monsterKey);
            string monsterAgain = SeeMonster(2);
            Check(monsterAgain == "Reacquired" && voices == 1 && (float)Get(director, "_nextMonsterContactBarkAt") == armedMonsterBarkAt,
                "a monster reacquisition inside its bark cooldown is not re-announced; saw=" + monsterAgain + ", voices=" + voices);

            // E. A new or reacquired row makes every living member decide now - the director's pass
            // raises a World decision request for each of them on the table's ChangeCount - and a
            // contact merely refreshed requests nothing of anybody. #1293 R1: the old rows asked only
            // the reporter and the aware members inside 20 m; member 3 at 25 m is asked too.
            Call(world, "Reset"); Pass();
            int[] before = Snapshot();
            string fresh = SeePlayer(0);
            Pass();
            Check(fresh == "New" && Enumerable.Range(0, members.Length).All(i => Invalidations(i) == before[i] + 1),
                "#1293 R1: a new row makes every living member decide now within one pass, at any distance; saw=" + fresh
                + ", deltas=" + Deltas(before));
            before = Snapshot();
            string refreshed = SeePlayer(0);
            Pass();
            Check(refreshed == "Refreshed" && Enumerable.Range(0, members.Length).All(i => Invalidations(i) == before[i]),
                "a contact merely refreshed requests nothing of anybody; saw=" + refreshed + ", deltas=" + Deltas(before));
            LoseSight(playerKey);
            before = Snapshot();
            string back = SeePlayer(3);
            Pass();
            Check(back == "Reacquired" && Enumerable.Range(0, members.Length).All(i => Invalidations(i) == before[i] + 1),
                "a reacquisition is news: every living member decides now; saw=" + back + ", deltas=" + Deltas(before));

            // S7.5. A passive adapter acquire is the soldier's own first warning about a monster it
            // cannot see yet: the squad's knowledge, facing, a decision request and the baton, before the cone.
            Call(world, "Reset"); Pass();
            var member1 = members[1];
            member1.transform.position = Vector3.zero;
            member1.transform.rotation = Quaternion.identity;
            monster.transform.position = new Vector3(0, 0, -7.9f);
            Check(!IsAware(1), "with an empty table member 1 knows of no threat");
            int member1Invalidations = Invalidations(1);
            Set(member1, "_hasFacingTarget", false);
            var stowed = Enum.Parse(batonPhaseType, "Stowed");
            var batonVariable = Get(member1, "_baton");
            var batonState = Prop(batonVariable, "Value");
            Set(batonState, "Phase", stowed);
            Set(batonVariable, "m_InternalValue", batonState);
            Vector3 toMonster = monster.transform.position - member1.transform.position;
            float dot = Vector3.Dot(member1.transform.forward, toMonster.normalized);
            Check(dot < Constant(soldierType, "VisionDotThreshold") && dot < Constant(soldierType, "AlertedVisionDotThreshold"),
                "the acquire is measured with the soldier facing away, below both vision dot thresholds, dot was " + dot.ToString("0.00"));
            var hook = AccessTools.Method(soldierType, "NoteAdapterAcquireServer");
            Check(hook != null, "BlacksiteSoldierAI exposes NoteAdapterAcquireServer for the adapter registry (#874 S7.5)");
            voices = 0;
            hook.Invoke(member1, new object[] { monster, 7.9f });
            var acquired = Row(monsterKey);
            Check(acquired != null && Get(acquired, "Source").ToString() == "Told" && Get(acquired, "Class").ToString() == "Monster"
                && (Vector3)Get(acquired, "Position") == monster.transform.position && IsAware(1) && IsAware(3),
                "#1293 R1: a passive adapter acquire writes a Told Monster row where the monster stands, so the squad knows "
                + "of it before any vision test; source=" + (acquired != null ? Get(acquired, "Source") : "no row"));
            object[] targets = { null, null };
            bool fireable = (bool)AccessTools.Method(soldierType, "TryFindCombatTarget").Invoke(member1, targets);
            Check(!fireable && targets[1] == null && !(bool)Prop(acquired, "InSight") && voices == 0,
                "an adapter acquire is an approximate warning: nobody has it in sight, it is no target the soldier may fire at "
                + "and it is not a contact bark; target=" + fireable + ", voices=" + voices);
            Check(Invalidations(1) == member1Invalidations + 1,
                "an adapter acquire requests a decision, delta was "
                + (Invalidations(1) - member1Invalidations));
            Check((bool)Get(member1, "_hasFacingTarget")
                && Vector3.Distance((Vector3)Get(member1, "_facingTarget"), monster.transform.position) < .01f,
                "the acquired soldier turns toward the monster through the ordinary bounded facing request");
            object drawnPhase = Get(Prop(Get(member1, "_baton"), "Value"), "Phase");
            Check(drawnPhase.ToString() == "Drawing",
                "a baton member with free hands begins its 1.233 s draw on the acquire rather than after the first bite, phase was "
                + drawnPhase);

            // The registry is what must call it. Driving AcquirePassiveTargets itself would need the
            // spawned-enemy list, an adapter and a physical line of effect, so the call is asserted
            // in the compiled fixture assembly the rest of this suite already builds.
            string fixturePath = Path.Combine(Application.dataPath, "../fixture/Y4NGZCompany.dll");
            using (var module = Mono.Cecil.AssemblyDefinition.ReadAssembly(fixturePath))
            {
                var registry = module.MainModule.Types.First(t => t.Name == "BlacksiteMonsterCombatAdapterRegistry");
                var acquire = registry.Methods.First(m => m.Name == "AcquirePassiveTargets");
                bool calls = acquire.HasBody && acquire.Body.Instructions.Any(i =>
                    i.Operand is Mono.Cecil.MethodReference reference && reference.Name == "NoteAdapterAcquireServer");
                Check(calls,
                    "AcquirePassiveTargets hands every passive acquire to the acquired soldier's own awareness (#874 S7.5)");
            }

            // The [UAT] shapes this unit produces, echoed once so the score script's ConvertFrom-UatLine
            // can be run against lines this fixture actually emitted.
            foreach (string sample in new[] { "[UAT][Contact] exact player visual", "[UAT][World] new entity=", "[UAT][World] reacquired entity=" })
            {
                string line = Lines.FirstOrDefault(l => l.StartsWith(sample, StringComparison.Ordinal));
                if (line != null) Debug.Log("SAMPLE alert propagation (#1293 R1) " + line);
            }
            Debug.Log("PASS alert propagation (#874 S7.1, S7.5; #1293 R1 one squad table)");
        }
        finally
        {
            passMission = null; fixtureDirector = null;
            if (director != null) Call(director, "Reset");
            monster.transform.position = savedMonsterPosition;
            monster.transform.rotation = savedMonsterRotation;
            // Destroy before unpatching: the PlayerControllerB lifecycle prefixes are what keep a
            // headless FixturePlayer's OnDisable from logging its own input-unsubscribe failure.
            foreach (var go in owned) Object.DestroyImmediate(go);
            foreach (var method in patched) harmony.Unpatch(method, HarmonyPatchType.Prefix, harmony.Id);
            owned.Clear(); patched.Clear(); Lines.Clear();
        }
    }
}
