using System;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// #1789 (S1): the damage-source recorders and the owner-side hit hook. Each recorder makes its source current
    /// for exactly the vanilla call that can damage the local player and its finalizer puts the previous one back,
    /// so an explosion that hurt nobody never points the next unrelated hit at itself. The finalizers return void:
    /// a vanilla exception is never swallowed. Owner-only and read-only: DamagePlayer returns at once off the owner,
    /// nothing is sent and no vanilla state is written.
    /// </summary>
    internal static class DamageSourcePatches
    {
        // One class per target, so a game update that moves one costs that recorder alone.
        private static readonly Type[] Patches =
        {
            typeof(LocalHitPatch),
            typeof(ContactRecorder),
            typeof(BlobRecorder),
            typeof(TurretRecorder),
            typeof(LandmineRecorder),
            typeof(StunGrenadeRecorder),
            typeof(PlayerHitRecorder),
        };

        private static readonly Func<object, Vector3?> OwnerPositionOf = OwnerPosition;

        internal static void Apply(Harmony harmony)
        {
            foreach (Type patch in Patches)
            {
                try
                {
                    harmony.PatchAll(patch);
                }
                catch (Exception e)
                {
                    UiPlugin.Log?.LogWarning($"[Y4NGZUI] {patch.Name} was not applied ({e.GetType().Name}: {e.Message}); "
                        + "danger feedback runs without it.");
                }
            }
        }

        // Read only when a hit lands. A destroyed owner has no position: the hit falls back to its force.
        private static Vector3? OwnerPosition(object owner)
        {
            switch (owner)
            {
                case EnemyAICollisionDetect contact:
                    EnemyAI enemy = contact != null ? contact.mainScript : null;
                    return enemy != null ? enemy.transform.position : (Vector3?)null;
                case BlobAI blob:
                    return blob != null ? blob.transform.position : (Vector3?)null;
                case Turret turret:
                    Transform aim = turret != null ? turret.aimPoint : null;
                    return aim != null ? aim.position : (Vector3?)null;
                default:
                    return null;
            }
        }

        [HarmonyPatch(typeof(PlayerControllerB), nameof(PlayerControllerB.DamagePlayer))]
        private static class LocalHitPatch
        {
            // The health before the hit: vanilla clamps a non-critical hit to leave 5, so only a real loss counts.
            [HarmonyPrefix]
            private static void Prefix(PlayerControllerB __instance, out int __state) => __state = __instance.health;

            [HarmonyPostfix]
            private static void Postfix(PlayerControllerB __instance, int damageNumber, CauseOfDeath causeOfDeath, Vector3 force,
                int __state)
            {
                if (__instance.health >= __state || !__instance.IsOwner)
                    return;

                Vector3? scoped = DamageSourceResolver.ScopedPoint(DamageSourceResolver.Current, OwnerPositionOf);
                Vector3? source = DamageSourceResolver.Resolve(scoped, force, causeOfDeath, __instance.transform.position);
                LocalHitFeedback.OnLocalHit(__instance, source, damageNumber, causeOfDeath);
            }
        }

        // Every contact enemy but the Blob's raycast route reaches OnCollideWithPlayer through this trigger. Runs per
        // physics step per overlap, so it stores the reference only.
        [HarmonyPatch(typeof(EnemyAICollisionDetect), "OnTriggerStay")]
        private static class ContactRecorder
        {
            [HarmonyPrefix]
            private static void Prefix(EnemyAICollisionDetect __instance, out DamageSourceRecord __state) =>
                __state = DamageSourceResolver.Enter(DamageSourceRecord.Deferred(__instance));

            [HarmonyFinalizer]
            private static void Finalizer(DamageSourceRecord __state) => DamageSourceResolver.Exit(__state);
        }

        // BlobAI.RaycastCollisionWithPlayers calls this directly, bypassing the trigger.
        [HarmonyPatch(typeof(BlobAI), nameof(BlobAI.OnCollideWithPlayer))]
        private static class BlobRecorder
        {
            [HarmonyPrefix]
            private static void Prefix(BlobAI __instance, out DamageSourceRecord __state) =>
                __state = DamageSourceResolver.Enter(DamageSourceRecord.Deferred(__instance));

            [HarmonyFinalizer]
            private static void Finalizer(DamageSourceRecord __state) => DamageSourceResolver.Exit(__state);
        }

        // Both firing modes damage the local player inside Update; per frame per turret, so the reference only.
        [HarmonyPatch(typeof(Turret), "Update")]
        private static class TurretRecorder
        {
            [HarmonyPrefix]
            private static void Prefix(Turret __instance, out DamageSourceRecord __state) =>
                __state = DamageSourceResolver.Enter(DamageSourceRecord.Deferred(__instance));

            [HarmonyFinalizer]
            private static void Finalizer(DamageSourceRecord __state) => DamageSourceResolver.Exit(__state);
        }

        [HarmonyPatch(typeof(Landmine), nameof(Landmine.SpawnExplosion))]
        private static class LandmineRecorder
        {
            [HarmonyPrefix]
            private static void Prefix(Vector3 explosionPosition, out DamageSourceRecord __state) =>
                __state = DamageSourceResolver.Enter(DamageSourceRecord.AtPoint(explosionPosition));

            [HarmonyFinalizer]
            private static void Finalizer(DamageSourceRecord __state) => DamageSourceResolver.Exit(__state);
        }

        [HarmonyPatch(typeof(StunGrenadeItem), nameof(StunGrenadeItem.StunExplosion))]
        private static class StunGrenadeRecorder
        {
            [HarmonyPrefix]
            private static void Prefix(Vector3 explosionPosition, out DamageSourceRecord __state) =>
                __state = DamageSourceResolver.Enter(DamageSourceRecord.AtPoint(explosionPosition));

            [HarmonyFinalizer]
            private static void Finalizer(DamageSourceRecord __state) => DamageSourceResolver.Exit(__state);
        }

        // PvP melee, on the victim's client. The scope wraps the whole RPC, so its send/execute stage does not matter.
        [HarmonyPatch(typeof(PlayerControllerB), nameof(PlayerControllerB.DamagePlayerFromOtherClientClientRpc))]
        private static class PlayerHitRecorder
        {
            [HarmonyPrefix]
            private static void Prefix(int playerWhoHit, out DamageSourceRecord __state) =>
                __state = DamageSourceResolver.Enter(HitterRecord(playerWhoHit));

            [HarmonyFinalizer]
            private static void Finalizer(DamageSourceRecord __state) => DamageSourceResolver.Exit(__state);

            private static DamageSourceRecord HitterRecord(int playerWhoHit)
            {
                StartOfRound round = StartOfRound.Instance;
                PlayerControllerB[] players = round != null ? round.allPlayerScripts : null;
                if (players == null || playerWhoHit < 0 || playerWhoHit >= players.Length)
                    return DamageSourceRecord.None;

                PlayerControllerB hitter = players[playerWhoHit];
                return hitter != null ? DamageSourceRecord.AtPoint(hitter.transform.position) : DamageSourceRecord.None;
            }
        }
    }
}
