using UnityEngine;

namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal static class BlacksiteRetrievalTuning
    {
        private const float BaseAcceleration = 18f;
        private const float MinAccelerationMultiplier = 0.94f;
        private const float MaxAccelerationMultiplier = 1.06f;
        private const float MinLookCadenceMultiplier = 0.92f;
        private const float MaxLookCadenceMultiplier = 1.08f;
        private const float MinAcquisitionRampSeconds = 0.35f;
        private const float MaxAcquisitionRampSeconds = 0.9f;
        private const float MinBurstCadenceWindowSeconds = 2f;
        private const float MaxBurstCadenceWindowSeconds = 3f;

        internal const float AlertedAcquisitionRampMultiplier = 0.7f;
        internal const float AcquisitionRampLineOfSightGraceSeconds = 0.5f;

        // #316: how the hosted MX16A4 world model sits in the soldier's BlacksiteWeaponRoot socket.
        // These are eyeballed against the soldier rig - the humanoid clips already pose the hands
        // around the authored weapon volume, so identity is the correct starting point and any
        // adjustment here is a fit correction against a live capture, not a computed value.
        internal static readonly Vector3 HostedWeaponLocalPosition = Vector3.zero;
        internal static readonly Vector3 HostedWeaponLocalEuler = Vector3.zero;
        internal const float HostedWeaponUniformScale = 1f;

        // A soldier's rifle reads at a slightly smaller flash than a player's, because it is seen
        // from across a room rather than from behind the sights.
        internal const float HostedWeaponMuzzleFlashScale = 0.8f;

        // #314: a soldier commits to burst or single fire for a couple of seconds at a time
        // instead of re-rolling per trigger pull, so his cadence reads as a decision.
        internal static float GetBurstCadenceWindowSeconds(int animationSeed)
        {
            return Mathf.Lerp(
                MinBurstCadenceWindowSeconds,
                MaxBurstCadenceWindowSeconds,
                GetUnit(animationSeed, 127));
        }

        // How many bursts he will take from one spot before he shuffles off it.
        internal static int GetBurstsBeforeReposition(int animationSeed)
        {
            return 2 + Mathf.RoundToInt(GetUnit(animationSeed, 131));
        }

        internal static int CreateAnimationSeed(ulong squadId, int memberIndex)
        {
            unchecked
            {
                uint hash = (uint)squadId ^ (uint)(squadId >> 32);
                hash ^= (uint)(memberIndex + 1) * 0x9E3779B9u;
                hash = Mix(hash);
                return hash == 0u ? memberIndex + 1 : (int)hash;
            }
        }

        internal static float GetDeploymentDelay(
            BlacksiteSoldierTacticalRole tacticalRole,
            int memberIndex,
            int animationSeed)
        {
            float baseDelay;
            switch (tacticalRole)
            {
                case BlacksiteSoldierTacticalRole.Pointman:
                    baseDelay = 0.4f;
                    break;
                case BlacksiteSoldierTacticalRole.Leader:
                    baseDelay = 1f;
                    break;
                case BlacksiteSoldierTacticalRole.Support:
                    baseDelay = 1.55f;
                    break;
                case BlacksiteSoldierTacticalRole.RearGuard:
                    baseDelay = 2.1f;
                    break;
                default:
                    baseDelay = 0.28f + Mathf.Clamp(memberIndex, 0, 3) * 0.31f;
                    break;
            }

            return Mathf.Max(0.15f, baseDelay + GetSignedUnit(animationSeed, 11) * 0.08f);
        }

        internal static float GetMovementAcceleration(int animationSeed)
        {
            return BaseAcceleration * Mathf.Lerp(
                MinAccelerationMultiplier,
                MaxAccelerationMultiplier,
                GetUnit(animationSeed, 23));
        }

        internal static float GetLookCadenceMultiplier(int animationSeed)
        {
            return Mathf.Lerp(
                MinLookCadenceMultiplier,
                MaxLookCadenceMultiplier,
                GetUnit(animationSeed, 37));
        }

        // Each soldier tracks a target for his own beat before the first shot, so a squad opens
        // fire in a ragged sweep instead of a single frame-perfect volley.
        internal static float GetAcquisitionRampSeconds(int animationSeed)
        {
            return Mathf.Lerp(
                MinAcquisitionRampSeconds,
                MaxAcquisitionRampSeconds,
                GetUnit(animationSeed, 89));
        }

        internal static float GetAnimationPhase(int animationSeed)
        {
            return GetUnit(animationSeed, 53);
        }

        internal static float GetInitialThinkDelay(int memberIndex, int animationSeed)
        {
            return (Mathf.Max(0, memberIndex) % 7) * 0.027f
                + Mathf.Lerp(0.01f, 0.055f, GetUnit(animationSeed, 71));
        }

        private static float GetSignedUnit(int seed, int salt)
        {
            return GetUnit(seed, salt) * 2f - 1f;
        }

        private static float GetUnit(int seed, int salt)
        {
            unchecked
            {
                uint value = Mix((uint)seed ^ ((uint)salt * 0x85EBCA6Bu));
                return (value & 0x00FFFFFFu) / 16777215f;
            }
        }

        private static uint Mix(uint value)
        {
            value ^= value >> 16;
            value *= 0x7FEB352Du;
            value ^= value >> 15;
            value *= 0x846CA68Bu;
            value ^= value >> 16;
            return value;
        }
    }
}
