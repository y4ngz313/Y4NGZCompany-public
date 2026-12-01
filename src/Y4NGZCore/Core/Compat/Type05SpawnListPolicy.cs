using System;
using System.Collections.Generic;

namespace Y4NGZCore.Compat
{
    /// <summary>
    /// Pure spawn-list eligibility rule for Type-05 dormant bodies. No Unity or game types:
    /// <see cref="Type05SpawnListGuard"/> hands it a moon's enemy entries as plain values.
    /// </summary>
    internal static class Type05SpawnListPolicy
    {
        internal const string CanonicalEnemyName = "Type-05";

        internal sealed class EnemyEntry
        {
            internal EnemyEntry(string enemyName, int rarity, object enemyReference = null)
            {
                EnemyName = enemyName;
                Rarity = rarity;
                EnemyReference = enemyReference;
            }

            internal string EnemyName { get; }
            internal int Rarity { get; }
            internal object EnemyReference { get; }
        }

        internal static bool MatchesType05(string enemyName, object enemyReference = null, object type05EnemyType = null)
        {
            if (type05EnemyType != null && enemyReference != null && ReferenceEquals(enemyReference, type05EnemyType))
                return true;

            if (string.IsNullOrWhiteSpace(enemyName))
                return false;

            return string.Equals(enemyName.Trim(), CanonicalEnemyName, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsActiveEntry(string enemyName, int rarity, object enemyReference = null, object type05EnemyType = null)
        {
            return rarity > 0 && MatchesType05(enemyName, enemyReference, type05EnemyType);
        }

        internal static bool HasActiveType05(IReadOnlyList<EnemyEntry> entries, object type05EnemyType = null)
        {
            if (entries == null)
                return false;

            for (int i = 0; i < entries.Count; i++)
            {
                EnemyEntry entry = entries[i];
                if (entry == null)
                    continue;

                if (IsActiveEntry(entry.EnemyName, entry.Rarity, entry.EnemyReference, type05EnemyType))
                    return true;
            }

            return false;
        }

        internal static int ResolveEffectiveWeight(int dawnWeight, bool isPresentWithPositiveRarity)
        {
            return dawnWeight > 0 && isPresentWithPositiveRarity ? dawnWeight : 0;
        }
    }
}
