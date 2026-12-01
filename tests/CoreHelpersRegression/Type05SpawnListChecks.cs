using System.Collections.Generic;
using Y4NGZCore.Compat;
using static TestRun;
using EnemyEntry = Y4NGZCore.Compat.Type05SpawnListPolicy.EnemyEntry;

namespace CoreHelpersRegression
{
    /// <summary>
    /// The Type-05 dormant body spawn-list rule as shipped (<see cref="Type05SpawnListPolicy"/>):
    /// active-enemy matching (absent, zero/negative/positive rarity, duplicates, case/whitespace,
    /// EnemyType reference match, null/empty safety) and effective weight gating.
    /// </summary>
    internal static class Type05SpawnListChecks
    {
        internal static void Run()
        {
            CheckNullAndEmptyListsAreInactive();
            CheckAbsentAndNonPositiveRaritiesAreInactive();
            CheckPositiveRarityMatchesNameOrReference();
            CheckDuplicateEntriesNeedAtLeastOnePositiveRarity();
            CheckResolveEffectiveWeightGatesDawnWeight();
        }

        private static void CheckNullAndEmptyListsAreInactive()
        {
            Assert(!Type05SpawnListPolicy.HasActiveType05(null),
                "type05 spawn list: a null enemy list is inactive");
            Assert(!Type05SpawnListPolicy.HasActiveType05(new List<EnemyEntry>()),
                "type05 spawn list: an empty enemy list is inactive");
            Assert(!Type05SpawnListPolicy.HasActiveType05(new List<EnemyEntry> { null, new EnemyEntry(null, 20), new EnemyEntry("   ", 15) }),
                "type05 spawn list: null entries and blank enemy names are ignored safely");
        }

        private static void CheckAbsentAndNonPositiveRaritiesAreInactive()
        {
            var otherEnemies = new List<EnemyEntry>
            {
                new EnemyEntry("Flowerman", 30),
                new EnemyEntry("Spring", 20),
                new EnemyEntry("Type-06", 15),
            };
            Assert(!Type05SpawnListPolicy.HasActiveType05(otherEnemies),
                "type05 spawn list: a moon without Type-05 is inactive");

            var zeroRarity = new List<EnemyEntry>
            {
                new EnemyEntry("Flowerman", 30),
                new EnemyEntry("Type-05", 0),
            };
            Assert(!Type05SpawnListPolicy.HasActiveType05(zeroRarity),
                "type05 spawn list: Type-05 at rarity 0 is inactive");

            var negativeRarity = new List<EnemyEntry>
            {
                new EnemyEntry("Type-05", -10),
            };
            Assert(!Type05SpawnListPolicy.HasActiveType05(negativeRarity),
                "type05 spawn list: Type-05 at negative rarity is inactive");
        }

        private static void CheckPositiveRarityMatchesNameOrReference()
        {
            Assert(Type05SpawnListPolicy.HasActiveType05(new List<EnemyEntry> { new EnemyEntry("Type-05", 1) }),
                "type05 spawn list: canonical Type-05 with rarity > 0 is active");
            Assert(Type05SpawnListPolicy.HasActiveType05(new List<EnemyEntry> { new EnemyEntry("  type-05  ", 12) }),
                "type05 spawn list: case-insensitive trimmed Type-05 name with rarity > 0 is active");

            var type05Ref = new object();
            var otherRef = new object();
            Assert(Type05SpawnListPolicy.HasActiveType05(
                    new List<EnemyEntry> { new EnemyEntry("RenamedEnemy", 5, type05Ref) },
                    type05Ref),
                "type05 spawn list: matching EnemyType reference with rarity > 0 is active");
            Assert(!Type05SpawnListPolicy.HasActiveType05(
                    new List<EnemyEntry> { new EnemyEntry("RenamedEnemy", 0, type05Ref) },
                    type05Ref),
                "type05 spawn list: matching EnemyType reference at rarity 0 is inactive");
            Assert(!Type05SpawnListPolicy.HasActiveType05(
                    new List<EnemyEntry> { new EnemyEntry("RenamedEnemy", 10, otherRef) },
                    type05Ref),
                "type05 spawn list: a different EnemyType reference with a non-matching name is inactive");
        }

        private static void CheckDuplicateEntriesNeedAtLeastOnePositiveRarity()
        {
            var zeroThenPositive = new List<EnemyEntry>
            {
                null,
                new EnemyEntry("Type-05", 0),
                new EnemyEntry("Type-05", 8),
            };
            Assert(Type05SpawnListPolicy.HasActiveType05(zeroThenPositive),
                "type05 spawn list: duplicate entries with one rarity 0 and one rarity > 0 are active");

            var positiveThenZero = new List<EnemyEntry>
            {
                new EnemyEntry("Type-05", 4),
                new EnemyEntry("Type-05", 0),
            };
            Assert(Type05SpawnListPolicy.HasActiveType05(positiveThenZero),
                "type05 spawn list: duplicate entries with rarity > 0 before rarity 0 are active");

            var allNonPositive = new List<EnemyEntry>
            {
                new EnemyEntry("Type-05", 0),
                new EnemyEntry("type-05", -3),
            };
            Assert(!Type05SpawnListPolicy.HasActiveType05(allNonPositive),
                "type05 spawn list: duplicate entries all at rarity <= 0 are inactive");
        }

        private static void CheckResolveEffectiveWeightGatesDawnWeight()
        {
            Assert(Type05SpawnListPolicy.ResolveEffectiveWeight(2, true) == 2,
                "type05 weight: positive DawnLib weight is preserved when Type-05 is active");
            Assert(Type05SpawnListPolicy.ResolveEffectiveWeight(2, false) == 0,
                "type05 weight: positive DawnLib weight is zeroed when Type-05 is inactive");
            Assert(Type05SpawnListPolicy.ResolveEffectiveWeight(0, true) == 0,
                "type05 weight: zero DawnLib weight stays 0 even when Type-05 is active");
            Assert(Type05SpawnListPolicy.ResolveEffectiveWeight(0, false) == 0,
                "type05 weight: zero DawnLib weight stays 0 when Type-05 is inactive");
            Assert(Type05SpawnListPolicy.ResolveEffectiveWeight(-5, true) == 0,
                "type05 weight: negative DawnLib weight resolves to 0 even when Type-05 is active");
            Assert(Type05SpawnListPolicy.ResolveEffectiveWeight(-5, false) == 0,
                "type05 weight: negative DawnLib weight resolves to 0 when Type-05 is inactive");
        }
    }
}
