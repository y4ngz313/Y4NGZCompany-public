using System;
using System.Collections.Generic;

namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal enum BlacksiteMonsterSupportLevel : byte
    {
        NativeVisibleThreat = 0,
        NativeEnemyCollision = 1,
        ExplicitStateAdapter = 2,
        Unsupported = 3
    }

    internal readonly struct BlacksiteMonsterCompatibilityEntry
    {
        internal BlacksiteMonsterCompatibilityEntry(
            string displayName,
            string runtimeTypeName,
            BlacksiteMonsterSupportLevel support,
            string acquisition,
            string hitWindow,
            string reset)
        {
            DisplayName = displayName;
            RuntimeTypeName = runtimeTypeName;
            Support = support;
            Acquisition = acquisition;
            HitWindow = hitWindow;
            Reset = reset;
        }

        internal string DisplayName { get; }
        internal string RuntimeTypeName { get; }
        internal BlacksiteMonsterSupportLevel Support { get; }
        internal string Acquisition { get; }
        internal string HitWindow { get; }
        internal string Reset { get; }
    }

    internal static class BlacksiteThreatCompatibility
    {
        // Assembly-CSharp.dll shipped 2026-04-21, SHA-256
        // 5F7DB5538B78DC408845A3002907619785AC9F9C6B6059D13DC9A602D9B65731.
        // All shipped IVisibleThreat consumers were audited before selecting this
        // non-player classification. No adapter may infer a player-shaped target.
        internal const ThreatType SoldierThreatType = ThreatType.BaboonHawk;

        internal static readonly IReadOnlyList<BlacksiteMonsterCompatibilityEntry> Matrix =
            new[]
            {
                new BlacksiteMonsterCompatibilityEntry(
                    "Baboon Hawk", nameof(BaboonBirdAI), BlacksiteMonsterSupportLevel.NativeVisibleThreat,
                    "native IVisibleThreat scan", "native OnCollideWithEnemy", "native threat loss"),
                new BlacksiteMonsterCompatibilityEntry(
                    "Old Bird", nameof(RadMechAI), BlacksiteMonsterSupportLevel.NativeVisibleThreat,
                    "native IVisibleThreat scan", "native stomp animation event adapter", "native threat loss"),
                new BlacksiteMonsterCompatibilityEntry(
                    "Bush Wolf", nameof(BushWolfEnemy), BlacksiteMonsterSupportLevel.Unsupported,
                    "none: shipped AI only acquires PlayerControllerB", "incidental native enemy collision only", "ignored safely"),
                new BlacksiteMonsterCompatibilityEntry(
                    "Giant Kiwi", nameof(GiantKiwiAI), BlacksiteMonsterSupportLevel.NativeVisibleThreat,
                    "native IVisibleThreat scan", "native OnCollideWithEnemy", "native threat loss"),
                new BlacksiteMonsterCompatibilityEntry(
                    "Eyeless Dog", nameof(MouthDogAI), BlacksiteMonsterSupportLevel.NativeEnemyCollision,
                    "native audible-noise chase", "native OnCollideWithEnemy lunge", "native suspicion decay"),
                new BlacksiteMonsterCompatibilityEntry(
                    "Thumper", nameof(CrawlerAI), BlacksiteMonsterSupportLevel.ExplicitStateAdapter,
                    "state 1 chase destination", "collision-gated HitPlayer animation", "adapter release"),
                new BlacksiteMonsterCompatibilityEntry(
                    "Bunker Spider", nameof(SandSpiderAI), BlacksiteMonsterSupportLevel.ExplicitStateAdapter,
                    "state 2 chase destination", "collision-gated attack animation", "adapter release"),
                new BlacksiteMonsterCompatibilityEntry(
                    "Nutcracker", nameof(NutcrackerEnemyAI), BlacksiteMonsterSupportLevel.ExplicitStateAdapter,
                    "native AimGun target position", "native FireGunClientRpc event", "native aim recovery"),
                new BlacksiteMonsterCompatibilityEntry(
                    "Bracken", nameof(FlowermanAI), BlacksiteMonsterSupportLevel.Unsupported,
                    "none: player-shaped contract", "none", "ignored safely")
            };

        internal static bool IsVerifiedVisibleThreatConsumer(EnemyAI enemy)
        {
            if (enemy == null)
                return false;
            Type type = enemy.GetType();
            return type == typeof(BaboonBirdAI)
                || type == typeof(RadMechAI)
                || type == typeof(GiantKiwiAI);
        }

        internal static BlacksiteMonsterSupportLevel GetSupportLevel(EnemyAI enemy)
        {
            if (IsVerifiedVisibleThreatConsumer(enemy))
                return BlacksiteMonsterSupportLevel.NativeVisibleThreat;
            if (enemy != null && enemy.GetType() == typeof(MouthDogAI))
                return BlacksiteMonsterSupportLevel.NativeEnemyCollision;
            if (enemy != null
                && (enemy.GetType() == typeof(CrawlerAI)
                    || enemy.GetType() == typeof(SandSpiderAI)
                    || enemy.GetType() == typeof(NutcrackerEnemyAI)))
                return BlacksiteMonsterSupportLevel.ExplicitStateAdapter;
            return BlacksiteMonsterSupportLevel.Unsupported;
        }

        internal static bool IsSupported(EnemyAI enemy)
        {
            return GetSupportLevel(enemy) != BlacksiteMonsterSupportLevel.Unsupported;
        }

        internal static string Describe(EnemyAI enemy)
        {
            if (enemy == null)
                return "null enemy";
            string typeName = enemy.GetType().Name;
            for (int i = 0; i < Matrix.Count; i++)
            {
                BlacksiteMonsterCompatibilityEntry entry = Matrix[i];
                if (string.Equals(entry.RuntimeTypeName, typeName, StringComparison.Ordinal))
                    return $"{entry.DisplayName}: {entry.Support}; acquire={entry.Acquisition}; hit={entry.HitWindow}; reset={entry.Reset}";
            }
            return $"{typeName}: unsupported (no registered adapter)";
        }
    }
}
