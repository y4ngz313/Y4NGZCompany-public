using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

// #1702 S8 (decision D1): a baton member's death drops his stun baton, every time, exactly once; a rifle
// member's death still takes the rifle drop and never the baton one.
//
// The unchanged tree called BlacksiteEquipmentAssets.DropServer only inside the rifle's weapon-visual
// gate (`_weaponVisual != null && _weaponVisual.HasModel`), and a baton member never has a weapon visual
// (TryAttachHostedWeapon returns for UsesBaton), so the baton never dropped. This row runs the production
// BlacksiteSoldierAI.KillEnemy on two real soldiers - a baton raider with no weapon visual, as in play,
// and a rifle guard whose hosted visual holds a model - and counts what the death reaches.
//
// Boundaries, none of them the drop decision: server identity (IsServerAuthority), the two drops
// themselves (counted, never spawned), the replicated spawn-state write (m_InternalValue, as
// MeleeConnectChecks), and the work KillEnemy does around the decision that needs a spawned round -
// the combat tick, pose flags, the carried-drive release, vanilla's corpse teardown, the monster
// registries' fan-out and the corpse presentation (HandleDeadState).
public static class BlacksiteBatonDropChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";

    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool WriteVariable<T>(NetworkVariableBase __instance, T value)
    { AccessTools.Field(__instance.GetType(), "m_InternalValue").SetValue(__instance, value); return false; }

    private static int batonDrops, rifleDrops;
    private static object batonDropper, rifleDropper;
    private static bool CountBatonDrop(object[] __args) { batonDrops++; batonDropper = __args[0]; return false; }
    private static bool CountRifleDrop(object[] __args) { rifleDrops++; rifleDropper = __args[0]; return false; }

    private static readonly List<string> failures = new List<string>();
    private static void Check(bool ok, string why) { if (!ok) failures.Add(why); }
    private static object Get(object o, string n) => AccessTools.Field(o.GetType(), n).GetValue(o);
    private static void Set(object o, string n, object v) => AccessTools.Field(o.GetType(), n).SetValue(o, v);
    private static object Prop(object o, string n) => AccessTools.Property(o.GetType(), n).GetValue(o);

    public static void Run(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".batondrop");
        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var assetsType = assembly.GetType(Ns + "BlacksiteEquipmentAssets", true);
        var visualType = assembly.GetType(Ns + "BlacksiteSoldierWeaponVisual", true);
        var combatType = assembly.GetType(Ns + "BlacksiteCombatController", true);
        var targetingType = assembly.GetType(Ns + "BlacksiteMonsterTargeting", true);
        var spawnStateType = assembly.GetType(Ns + "BlacksiteSoldierSpawnState", true);
        var owned = new List<GameObject>();
        failures.Clear();
        batonDrops = rifleDrops = 0; batonDropper = rifleDropper = null;
        void Patch(MethodBase method, string prefix, string what)
        {
            if (method == null) throw new Exception("#1702 S8 baton drop: missing fixture boundary " + what);
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteBatonDropChecks), prefix));
        }
        try
        {
            // The two drops under test, counted. Neither spawns anything in this fixture.
            Patch(AccessTools.Method(assetsType, "DropServer"), nameof(CountBatonDrop), "BlacksiteEquipmentAssets.DropServer");
            Patch(AccessTools.Method(visualType, "TrySpawnDeathDropServer"), nameof(CountRifleDrop), "BlacksiteSoldierWeaponVisual.TrySpawnDeathDropServer");
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(True), "BlacksiteSoldierAI.IsServerAuthority");
            Patch(AccessTools.Method(combatType, "TickServer"), nameof(Skip), "BlacksiteCombatController.TickServer");
            Patch(AccessTools.Method(soldierType, "UpdatePoseFlagsServer"), nameof(Skip), "BlacksiteSoldierAI.UpdatePoseFlagsServer");
            Patch(AccessTools.Method(soldierType, "DropCarriedDriveServer"), nameof(Skip), "BlacksiteSoldierAI.DropCarriedDriveServer");
            Patch(AccessTools.Method(soldierType, "HandleDeadState"), nameof(Skip), "BlacksiteSoldierAI.HandleDeadState");
            Patch(AccessTools.Method(targetingType, "NotifySoldierUnavailable"), nameof(Skip), "BlacksiteMonsterTargeting.NotifySoldierUnavailable");
            Patch(AccessTools.Method(typeof(EnemyAI), "KillEnemy"), nameof(Skip), "EnemyAI.KillEnemy");
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), nameof(Skip), "NetworkVariableBase.SetDirty");
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Skip), "NetworkBehaviour.OnDestroy");
            Patch(AccessTools.Method(soldierType, "OnDestroy"), nameof(Skip), "BlacksiteSoldierAI.OnDestroy");
            harmony.Patch(AccessTools.PropertySetter(typeof(NetworkVariable<>).MakeGenericType(spawnStateType), "Value"),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(BlacksiteBatonDropChecks), nameof(WriteVariable)).MakeGenericMethod(spawnStateType)));

            EnemyAI Soldier(string name, int index, byte equipment)
            {
                var go = new GameObject(name); owned.Add(go);
                var soldier = (EnemyAI)go.AddComponent(soldierType);
                soldier.enabled = false;
                if (go.GetComponent<NetworkObject>() == null) go.AddComponent<NetworkObject>();
                Set(soldier, "_index", index);
                var spawn = Get(soldier, "_spawnState"); var state = Prop(spawn, "Value");
                Set(state, "IsConfigured", true); Set(state, "MemberIndex", index);
                Set(state, "Equipment", equipment); Set(state, "Health", 10);
                Set(spawn, "m_InternalValue", state);
                soldier.isOutside = false; soldier.isEnemyDead = false;
                return soldier;
            }
            bool Dead(EnemyAI soldier) => soldier.isEnemyDead && (bool)Get(Prop(Get(soldier, "_spawnState"), "Value"), "IsDead");

            // (a) The baton raider: no weapon visual, exactly as TryAttachHostedWeapon and
            // EnsureBatonEquipment leave him in play.
            var baton = Soldier("BatonDropRaider", 0, 1);
            Check((bool)Prop(baton, "UsesBaton") && Get(baton, "_weaponVisual") == null,
                "fixture: the baton raider uses the baton and carries no weapon visual");
            baton.KillEnemy(false);
            int batonAfterDeath = batonDrops;
            Check(Dead(baton), "the baton soldier's production KillEnemy ran to the end: isEnemyDead and the replicated IsDead are both set");
            Check(batonDrops == 1, $"baton soldier death reached DropServer {batonDrops} times (expected 1)");
            Check(batonDrops == 0 || ReferenceEquals(batonDropper, baton), "baton soldier death passed DropServer a soldier other than the one that died");
            Check(rifleDrops == 0, $"baton soldier death reached the rifle TrySpawnDeathDropServer {rifleDrops} times (expected 0)");
            // Any later KillEnemy for the same death (a vanilla kill RPC, ApplySpawnState on the replicated
            // IsDead) must not drop a second baton; the _deadHandled latch at KillEnemy's top holds it.
            baton.KillEnemy(false);
            Check(batonDrops == batonAfterDeath,
                $"a second KillEnemy on the already-dead baton soldier added {batonDrops - batonAfterDeath} DropServer calls (expected 0)");

            // (b) The rifle guard: a hosted weapon visual that holds a model, so the rifle drop is due.
            batonDrops = rifleDrops = 0; batonDropper = rifleDropper = null;
            var rifle = Soldier("BatonDropRifleGuard", 1, 2);
            var visual = Activator.CreateInstance(visualType, BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { rifle }, null);
            var model = new GameObject("BatonDropRifleModel"); owned.Add(model);
            Set(visual, "_model", model);
            Set(rifle, "_weaponVisual", visual);
            Check(!(bool)Prop(rifle, "UsesBaton") && (bool)Prop(visual, "HasModel"),
                "fixture: the rifle guard does not use the baton and its weapon visual holds a model");
            rifle.KillEnemy(false);
            Check(Dead(rifle), "the rifle soldier's production KillEnemy ran to the end: isEnemyDead and the replicated IsDead are both set");
            Check(batonDrops == 0, $"rifle soldier death reached DropServer {batonDrops} times (expected 0)");
            Check(rifleDrops == 1, $"rifle soldier death reached TrySpawnDeathDropServer {rifleDrops} times (expected 1)");
            Check(rifleDrops == 0 || ReferenceEquals(rifleDropper, rifle), "rifle soldier death passed TrySpawnDeathDropServer a soldier other than the one that died");

            Debug.Log($"S1702_BATON_DROP batonDeath=DropServer:{batonAfterDeath} rifleDeath=DropServer:{batonDrops},TrySpawnDeathDropServer:{rifleDrops}");
            if (failures.Count > 0) throw new Exception("#1702 S8 baton drop: " + string.Join(" | ", failures));
            Debug.Log("PASS baton death drop (#1702 S8): a baton soldier's production KillEnemy drops his baton through "
                + "BlacksiteEquipmentAssets.DropServer exactly once without a weapon visual, a second KillEnemy for the same death "
                + "drops nothing more, and a rifle soldier's death takes TrySpawnDeathDropServer and never DropServer.");
        }
        finally
        {
            foreach (var go in owned) if (go != null) Object.DestroyImmediate(go);
            owned.Clear();
            batonDropper = rifleDropper = null;
            harmony.UnpatchSelf();
        }
    }
}
