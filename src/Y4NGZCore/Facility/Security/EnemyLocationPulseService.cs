using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;

namespace Y4NGZCompany.Facility.Security
{
    /// <summary>
    /// Applies discrete interior-player locations to authoritative enemies. The destination
    /// contains no player reference, and the shared per-enemy cooldown prevents a containment
    /// wave and a CCTV alarm from applying two pulses at the same boundary.
    ///
    /// That shared cooldown is why this lives in Y4NGZCore since #393: the callers ship in
    /// different assemblies (Y4NGZCompany's ContainmentWaveHunter and LethalCCTV's security
    /// responses), and two private copies of the cooldown table would let both fire on the same
    /// enemy in the same frame - the exact double-pulse this class exists to prevent.
    ///
    /// <see cref="PulseEnemies"/> sends each enemy to the nearest interior player's frozen
    /// position; <see cref="PulseEnemiesToward"/> sends enemies to one live position the caller
    /// chooses (a marked player, #1741).
    /// </summary>
    public static class EnemyLocationPulseService
    {
        public const float PulseIntervalSeconds = 20f;

        private static readonly List<Vector3> InteriorPlayerLocations = new List<Vector3>(8);
        private static readonly Dictionary<int, float> NextAllowedPulseByEnemy = new Dictionary<int, float>();

        public static void ResetRunState()
        {
            InteriorPlayerLocations.Clear();
            NextAllowedPulseByEnemy.Clear();
        }

        public static void PulseEnemies(IReadOnlyList<EnemyAI> enemies, float unscaledNow)
        {
            if (enemies == null || enemies.Count == 0)
                return;

            CaptureInteriorPlayerLocations();
            if (InteriorPlayerLocations.Count == 0)
                return;

            for (int i = 0; i < enemies.Count; i++)
            {
                EnemyAI enemy = enemies[i];
                if (!IsValidInteriorEnemy(enemy) || (!enemy.IsServer && !enemy.IsOwner))
                    continue;

                int enemyId = enemy.GetInstanceID();
                if (NextAllowedPulseByEnemy.TryGetValue(enemyId, out float nextAllowedAt)
                    && unscaledNow + 0.001f < nextAllowedAt)
                {
                    continue;
                }

                if (!TryPickClosestLocation(enemy.transform.position, out Vector3 frozenDestination))
                    continue;

                ApplyFrozenDestination(enemy, frozenDestination);
                NextAllowedPulseByEnemy[enemyId] = unscaledNow + PulseIntervalSeconds;
            }
        }

        /// <summary>
        /// Sends every enemy in <paramref name="enemies"/> that this peer owns toward
        /// <paramref name="livePosition"/>. Only an enemy's owner runs its navigation, so each
        /// peer calls this for the enemies it owns. The caller paces the updates, so the shared
        /// cooldown does not gate them; it is extended to <paramref name="holdSeconds"/> from now so
        /// a nearest-player pulse cannot redirect a steered enemy before the caller's next update.
        /// Returns the number of enemies steered.
        /// </summary>
        public static int PulseEnemiesToward(IReadOnlyList<EnemyAI> enemies, Vector3 livePosition, float unscaledNow, float holdSeconds)
        {
            if (enemies == null || enemies.Count == 0)
                return 0;

            float holdUntil = unscaledNow + Mathf.Max(0f, holdSeconds);
            int steered = 0;
            for (int i = 0; i < enemies.Count; i++)
            {
                EnemyAI enemy = enemies[i];
                if (!IsValidInteriorEnemy(enemy) || !enemy.IsOwner)
                    continue;

                ApplyFrozenDestination(enemy, livePosition);
                int enemyId = enemy.GetInstanceID();
                if (!NextAllowedPulseByEnemy.TryGetValue(enemyId, out float nextAllowedAt) || nextAllowedAt < holdUntil)
                    NextAllowedPulseByEnemy[enemyId] = holdUntil;
                steered++;
            }

            return steered;
        }

        public static bool IsValidInteriorEnemy(EnemyAI enemy)
        {
            return enemy != null
                && !enemy.isEnemyDead
                && !enemy.isOutside
                && !enemy.isInsidePlayerShip;
        }

        private static void CaptureInteriorPlayerLocations()
        {
            InteriorPlayerLocations.Clear();
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null)
                return;

            for (int i = 0; i < players.Length; i++)
            {
                PlayerControllerB player = players[i];
                if (player == null
                    || !player.isPlayerControlled
                    || player.isPlayerDead
                    || !player.isInsideFactory)
                {
                    continue;
                }

                InteriorPlayerLocations.Add(player.transform.position);
            }
        }

        private static bool TryPickClosestLocation(Vector3 enemyPosition, out Vector3 destination)
        {
            destination = Vector3.zero;
            float bestDistance = float.PositiveInfinity;
            bool found = false;
            for (int i = 0; i < InteriorPlayerLocations.Count; i++)
            {
                Vector3 candidate = InteriorPlayerLocations[i];
                float distance = (candidate - enemyPosition).sqrMagnitude;
                if (distance >= bestDistance)
                    continue;

                bestDistance = distance;
                destination = candidate;
                found = true;
            }

            return found;
        }

        private static void ApplyFrozenDestination(EnemyAI enemy, Vector3 frozenDestination)
        {
            // Do not assign targetPlayer or alter sight/hearing state. Vanilla perception remains
            // authoritative between these sparse location hints.
            enemy.moveTowardsDestination = true;
            enemy.SetDestinationToPosition(frozenDestination, checkForPath: false);
        }
    }
}
