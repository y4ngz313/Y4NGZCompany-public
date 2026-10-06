using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// Exercise the built controller's actual lost-contact branch. Only outbound movement commands,
// sight input and replicated weapon storage are fixture boundaries; decision/acquisition IL stays intact.
// #1293 R1: what the controller remembers is the squad table's row for the engaged contact. This
// fixture has no squad director, so the table accessor (TryGetWorld) is a fixture boundary that
// answers with a fixture-owned BlacksiteWorldModel, and the member holds perception slot 0. A
// sighting is the table's own Saw; expiry is the table's own Expire, as the director's pass runs it.
public static class BlacksiteCombatContinuityChecks
{
    private static int holds;
    private static bool Skip() => false;
    private static bool Hold() { holds++; return false; }
    private static bool Visible(ref bool __result) { __result = true; return false; }
    private static object fixtureWorld;
    private static bool FixtureWorld(object[] __args, ref bool __result)
    { __args[0] = fixtureWorld; __result = fixtureWorld != null; return false; }
    // #988 F06 (B3): the suppression role is a SQUAD fact - only the Support gunner suppresses,
    // and the Leader when Support is dead - and this fixture has no squad. Answered yes so the
    // hold-fire row below is refused by the stand-down under test and by nothing else.
    private static bool Affirm(ref bool __result) { __result = true; return false; }
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    private static object Call(object target, string method, params object[] args)
        => AccessTools.Method(target.GetType(), method).Invoke(target, args);
    private static void Set(object target, string field, object value)
        => AccessTools.Field(target.GetType(), field).SetValue(target, value);
    private static object Prop(object target, string property)
        => AccessTools.Property(target.GetType(), property).GetValue(target);

    public static void Run(Assembly assembly, Harmony harmony)
    {
        var actor = new GameObject("RifleContinuity");
        var target = new GameObject("RifleContinuityContact");
        try
        {
            var soldier = (EnemyAI)actor.AddComponent(assembly.GetType(
                "Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteSoldierAI", true));
            var enemy = target.AddComponent<FixtureNutcracker>();
            soldier.enabled = false;
            enemy.enabled = false;
            target.transform.position = Vector3.forward * 8f;
            Run(assembly, harmony, soldier, enemy);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(actor);
        }
    }

    public static void Run(Assembly assembly, Harmony harmony, EnemyAI soldier, EnemyAI enemy)
    {
        string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var type = assembly.GetType(ns + "BlacksiteCombatController", true);
        var soldierType = soldier.GetType();
        var controller = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, new object[] { soldier }, null);
        var holdMethod = AccessTools.Method(soldierType, "HoldForCombatAction");
        var sightMethod = AccessTools.Method(soldierType, "HasCombatLineOfSight");
        harmony.Patch(holdMethod, prefix: new HarmonyMethod(typeof(BlacksiteCombatContinuityChecks), nameof(Hold)));
        harmony.Patch(sightMethod, prefix: new HarmonyMethod(typeof(BlacksiteCombatContinuityChecks), nameof(Visible)));
        var moveMethod = AccessTools.Method(soldierType, "SetCombatDestination");
        harmony.Patch(moveMethod, prefix: new HarmonyMethod(typeof(BlacksiteCombatContinuityChecks), nameof(Skip)));
        var navigator = Prop(soldier, "Navigator");
        var worldType = assembly.GetType(ns + "BlacksiteWorldModel", true);
        var classType = assembly.GetType(ns + "BlacksiteWorldClass", true);
        var worldMethod = AccessTools.Method(soldierType, "TryGetWorld");
        harmony.Patch(worldMethod, prefix: new HarmonyMethod(typeof(BlacksiteCombatContinuityChecks), nameof(FixtureWorld)));
        fixtureWorld = Activator.CreateInstance(worldType, true);
        var slotProperty = AccessTools.Property(soldierType, "PerceptionSlot");
        object previousSlot = slotProperty.GetValue(soldier);
        slotProperty.SetValue(soldier, 0);
        const int slot = 0;
        ulong key = enemy.NetworkObjectId;
        float memorySeconds = (float)AccessTools.Field(worldType, "MemorySeconds").GetValue(null);
        // This member's own eyes write the contact's row at `at`, exactly as its perception pass would.
        void Saw(Vector3 point, float at)
            => Call(fixtureWorld, "Saw", key, enemy, Enum.Parse(classType, "Monster"), point, enemy.isOutside, soldier.NetworkObjectId, slot, at);
        object Row()
        {
            var args = new object[] { key, null };
            return (bool)AccessTools.Method(worldType, "TryGet").Invoke(fixtureWorld, args) ? args[1] : null;
        }
        Vector3 RowPosition() => (Vector3)AccessTools.Field(Row().GetType(), "Position").GetValue(Row());
        bool HoldsRow() => (bool)Prop(controller, "HoldsTargetRow");
        // The director's expiry, run one memory window past the newest refresh.
        void ExpireMemory()
        {
            var expired = Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(Row().GetType()));
            Call(fixtureWorld, "Expire", Time.time + memorySeconds + 1f, expired);
            Check(Row() == null, "fixture: the table's own expiry removes the engaged row");
        }
        float originalStop = (float)Prop(navigator, "StopDistance");
        var variable = AccessTools.Field(soldierType, "_weaponState").GetValue(soldier);
        var snapshotType = assembly.GetType(ns + "BlacksiteWeaponSnapshot", true);
        var stateType = assembly.GetType(ns + "BlacksiteWeaponState", true);
        var storage = AccessTools.Field(variable.GetType(), "m_InternalValue");
        if (storage == null) throw new Exception("Weapon replication fixture boundary changed.");
        object previousSnapshot = storage.GetValue(variable);
        void State(string name)
        {
            object snapshot = AccessTools.Method(snapshotType, "CreateReady").Invoke(null, new object[] { 18, 0 });
            AccessTools.Field(snapshotType, "State").SetValue(snapshot, Enum.Parse(stateType, name));
            storage.SetValue(variable, snapshot);
        }
        try
        {
            Vector3 observed = soldier.transform.position + Vector3.forward * 8f;
            Saw(observed, Time.time - .2f);
            Call(controller, "SelectTarget", null, enemy, false);
            Call(controller, "CommitReposition", observed, 3f);
            Check((bool)Prop(navigator, "HasCombatApproach") && (float)Prop(navigator, "StopDistance") < originalStop,
                "built controller: a committed rifle step installs a reach profile inside the travel stop");
            State("Reloading");
            holds = 0;
            Check((bool)Call(controller, "ContinueWithoutContact") && holds == 0,
                "built controller: lost sight during reload must retain its move without issuing a hold");
            State("Ready");
            Check((bool)Call(controller, "ContinueWithoutContact") && holds == 0,
                "built controller: contact loss cannot erase an ordinary reposition either");

            // #1293 R1: the memory is the row, and it expires with the table's one decay (14 s, was the
            // controller's own 4 s), so the expiry is the table's.
            ExpireMemory();
            Check((bool)Call(controller, "ContinueWithoutContact") && holds == 0,
                "built controller: a bounded move survives memory expiry");
            Call(controller, "TickServer", false);
            Check((bool)Call(controller, "ContinueWithoutContact") && holds == 0
                  && (bool)Prop(navigator, "HasCombatApproach")
                  && (float)AccessTools.Field(type, "_repositionCommittedUntil").GetValue(controller) > Time.time,
                "built controller: repeated thinks and weapon ticks retain the bounded move after memory expires");
            Set(controller, "_repositionCommittedUntil", Time.time - 1f);
            Check(!(bool)Call(controller, "ContinueWithoutContact") && holds == 0,
                "built controller: expired memory and move yield to the mission");
            Check(!(bool)Prop(navigator, "HasCombatApproach") && (float)Prop(navigator, "StopDistance") == originalStop,
                "built controller: the expired move restores navigation before yielding to the mission");

            Saw(observed, Time.time - .2f);
            Call(controller, "SelectTarget", null, enemy, false);
            Check((bool)Call(controller, "ContinueWithoutContact") && holds == 1,
                "built controller: a brief peek without an existing move still holds its firing position");

            // SelectTarget must recognise the identity retained through the actual no-contact call.
            Call(controller, "SelectTarget", null, enemy, false);
            var acquisition = AccessTools.Field(type, "_acquisition").GetValue(controller);
            Call(acquisition, "Clear");
            Call(acquisition, "Select", enemy);
            Call(acquisition, "Observe", Time.time - 1f, true, .9f, .5f);
            Saw(observed, Time.time - .1f);
            Call(controller, "ContinueWithoutContact");
            Call(controller, "SelectTarget", null, enemy, false);
            Call(controller, "UpdateAcquisitionRamp", true);
            Check((bool)Call(controller, "IsAcquisitionRampComplete"),
                "built controller: reacquiring the same enemy after a brief loss preserves acquisition");
            Check(RowPosition() == observed,
                "built controller: selecting a remembered identity alone cannot update its observed location");

            // #988 F06 (B3): the stand-down a member takes while its hands are still its own. It
            // drops what it is DOING to the contact - the selection, the committed reposition, a
            // burst in flight - and keeps what it KNOWS about it, because a hazard frame measured
            // at 0.21 s must not cost a rifleman the whole memory window (#1293 R1: the row's 14 s). The
            // first form called ClearTarget and lost both halves at once.
            //
            // The row runs on the state the reacquisition row above left: the same enemy selected
            // and the same observed point inside the memory window. After the hold drops the live
            // target every precondition of the suppression arm is met - Ready, no target, no
            // reposition, a point, inside the window - so the refusal being measured is the
            // hold's own.
            var roleMethod = AccessTools.PropertyGetter(soldierType, "IsSuppressionFireRole");
            harmony.Patch(roleMethod, prefix: new HarmonyMethod(typeof(BlacksiteCombatContinuityChecks), nameof(Affirm)));
            try
            {
                State("Ready");
                Check((bool)AccessTools.Property(soldierType, "AllowsCombatLifecycle").GetValue(soldier),
                    "built controller: the fixture member is combat-alive, so the intent read below is about "
                    + "the memory it retained and not about a boarded, captured or dead lifecycle");
                Call(controller, "CommitReposition", observed, 3f);
                Set(controller, "_shotsRemaining", 0);
                Set(controller, "_burstSize", 0);
                Set(controller, "_nextSuppressionAttemptAt", Time.time - 1f);
                Check(AccessTools.Field(type, "_enemyTarget").GetValue(controller) != null,
                    "built controller: the hold-fire row begins with a live contact to drop");
                Call(controller, "HoldFireWithFreeHands");
                Check(AccessTools.Field(type, "_enemyTarget").GetValue(controller) == null
                      && AccessTools.Field(type, "_playerTarget").GetValue(controller) == null
                      && (float)AccessTools.Field(type, "_repositionCommittedUntil").GetValue(controller) == 0f,
                    "built controller: a member that may not attack drops the contact it was engaging and the "
                    + "reposition it committed to");
                Check(!(bool)Prop(navigator, "HasCombatApproach") && (float)Prop(navigator, "StopDistance") == originalStop,
                    "built controller: free-hands stand-down restores the prior navigation stopping policy");
                Check(RowPosition() == observed && HoldsRow()
                      && (bool)AccessTools.Property(type, "HasCombatIntent").GetValue(controller),
                    "built controller: and keeps what it observed - one hazard frame costs no part of the "
                    + "suppression memory window, and the contact intent the close-in and the navigation "
                    + "recovery gate read stands through it");
                Check((int)AccessTools.Field(type, "_shotsRemaining").GetValue(controller) == 0
                      && (float)AccessTools.Field(type, "_nextSuppressionAttemptAt").GetValue(controller) < Time.time,
                    "built controller: and opens no suppression fire on the point it kept - the arm is not "
                    + "entered at all, so not even a retry slot is spent on it");
            }
            finally
            {
                harmony.Unpatch(roleMethod, HarmonyPatchType.Prefix, harmony.Id);
            }
            // A taken-hands/disabled tick also ends the step, but does not erase an observation.
            State("Ready");
            float seenAt = Time.time - .1f;
            Saw(observed, seenAt);
            Call(controller, "CommitReposition", observed, 3f);
            Call(controller, "TickServer", true);
            Check(!(bool)Prop(navigator, "HasCombatApproach")
                  && (float)Prop(navigator, "StopDistance") == originalStop
                  && (float)AccessTools.Field(type, "_repositionCommittedUntil").GetValue(controller) == 0f,
                "built controller: disabled rifle releases the committed step and restores navigation");
            Check(RowPosition() == observed && HoldsRow()
                  && (float)Call(Row(), "MemberSawAt", slot) == seenAt,
                "built controller: a disabled tick keeps the observed contact memory");

            Call(controller, "CommitReposition", observed, 3f);
            Call(controller, "Reset");
            Check(!(bool)Prop(navigator, "HasCombatApproach") && (float)Prop(navigator, "StopDistance") == originalStop,
                "built controller: reset restores an existing navigator after a committed step");

            // Use the real callback and its disposal-before-combat-reset ordering, as the existing
            // NavigatorChecks.RunDespawnDuringJump row does. No lifecycle method is patched.
            var despawnRoot = new GameObject("CommittedRifleDespawn");
            try
            {
                var despawning = (EnemyAI)despawnRoot.AddComponent(soldierType);
                despawning.enabled = false;
                var agent = despawnRoot.AddComponent<UnityEngine.AI.NavMeshAgent>();
                despawning.agent = agent;
                var despawnNavigator = Prop(despawning, "Navigator");
                Call(despawnNavigator, "Bind", agent);
                var despawnCombat = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new object[] { despawning }, null);
                Set(despawning, "_combatController", despawnCombat);
                Call(despawnCombat, "CommitReposition", observed, 3f);
                Check((bool)Prop(despawnNavigator, "HasCombatApproach"),
                    "built controller: despawn begins with a committed rifle reach profile");
                despawning.OnNetworkDespawn();
                Check(AccessTools.Field(soldierType, "_navigator").GetValue(despawning) == null
                      && AccessTools.Field(soldierType, "_combatController").GetValue(despawning) == null,
                    "built controller: committed-rifle despawn never reconstructs its disposed navigator");
                Call(despawnCombat, "Reset");
                Check(AccessTools.Field(soldierType, "_navigator").GetValue(despawning) == null,
                    "built controller: repeated reset after despawn leaves navigation cleared");
            }
            finally { UnityEngine.Object.DestroyImmediate(despawnRoot); }
            Debug.Log("PASS rifle movement lifecycle: bounded memory-expired continuation, stop-profile restoration, "
                + "disabled memory retention, and real committed-rifle despawn/reset without navigator resurrection.");
            Debug.Log("PASS built combat controller: reload/reposition continuity, bounded memory, deliberate hold, "
                + "same-target reacquisition, and a stand-down that drops the engagement without dropping the memory.");
        }
        finally
        {
            storage.SetValue(variable, previousSnapshot);
            slotProperty.SetValue(soldier, previousSlot);
            fixtureWorld = null;
            harmony.Unpatch(worldMethod, HarmonyPatchType.Prefix, harmony.Id);
            harmony.Unpatch(holdMethod, HarmonyPatchType.Prefix, harmony.Id);
            harmony.Unpatch(sightMethod, HarmonyPatchType.Prefix, harmony.Id);
            harmony.Unpatch(moveMethod, HarmonyPatchType.Prefix, harmony.Id);
        }
    }
}
