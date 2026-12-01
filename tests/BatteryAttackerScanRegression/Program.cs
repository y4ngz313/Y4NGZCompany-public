// BatteryAttackerScanRegression — #1433.
//
// Runs the shipped battery attacker rule (BatteryAttackerEligibility + BatteryAttackerNames)
// and the station's scan cadence (BatteryAttackerScan) against fake enemies, driven frame by
// frame the way ExternalBatteryStation.FindSaboteurs drives them: the full spawned-list walk
// when the cadence fires, then the per-frame pass over the kept candidates.

using System;
using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.Power;
using static TestRun;

namespace Y4NGZCompany.Tests.BatteryAttackerScanRegression
{
    /// <summary>One spawned enemy as the station sees it.</summary>
    internal sealed class FakeEnemy
    {
        internal FakeEnemy(string enemyName, string typeName, bool directorState, bool canAttack)
        {
            EnemyName = enemyName;
            TypeName = typeName;
            DirectorState = directorState;
            CanAttack = canAttack;
        }

        internal readonly string EnemyName;
        internal readonly string TypeName;

        /// <summary>BatterySabotageDirector keeps an entry (it does for saboteur types after a roll).</summary>
        internal readonly bool DirectorState;

        /// <summary>Ground truth for the roster: may this enemy ever act on the battery.</summary>
        internal readonly bool CanAttack;

        internal bool Dead;

        /// <summary>Times the per-frame candidate pass reached this enemy.</summary>
        internal int Visits;
    }

    internal static class Program
    {
        private const int FramesPerSecond = 60;

        // The Blacksite soldier: enemyType.enemyName set in
        // src/Y4NGZCompany/Contracts/_Shared/ContractAssetLoader.cs (CreateBlacksiteSoldierEnemyType),
        // AI class src/Y4NGZCompany/Escalations/BlacksiteRetrieval/BlacksiteSoldierAI.cs.
        private const string SoldierName = "Blacksite Soldier";
        private const string SoldierType = "BlacksiteSoldierAI";
        private const string MaskedName = "Masked";
        private const string MaskedType = "MaskedPlayerEnemy";
        // Bundy's enemy type: src/Y4NGZCompany/Bootstrap/BundyBootstrap.cs (CreateEnemyType "BundyChainsaw").
        private const string BundyName = "BundyChainsaw";
        private const string BundyType = "BundyAIChainsaw";
        private const string NutcrackerName = "Nutcracker";
        private const string NutcrackerType = "NutcrackerEnemyAI";

        private static int Main()
        {
            ScanCadenceAndCandidatesDoNotGrowWithRoundLength();
            SoldiersNeverBecomeBatteryCandidates();
            EligibleAttackerIsContactCheckedEveryFrame();
            RoundResetDropsCandidatesAndRescansNextFrame();
            S10BuiltInEligibilityPreservesLegacyNames();

            return Exit("BatteryAttackerScanRegression");
        }

        /// <summary>
        /// Ten minutes at 60 fps. Fourteen enemies are alive at every instant; each dies on its own
        /// clock, stays in the spawned list as a dead entry, and is replaced by a fresh entry of the
        /// same kind, so the live mix never changes while the spawned list keeps growing.
        /// </summary>
        private static void ScanCadenceAndCandidatesDoNotGrowWithRoundLength()
        {
            const string Row = "A1-scan ScanCadenceAndCandidatesDoNotGrowWithRoundLength";
            var station = new Station { Config = NutcrackerName };

            var roster = new (string Name, string Type, bool DirectorState, bool CanAttack, float Lifetime)[]
            {
                (SoldierName, SoldierType, false, false, 19f),
                (SoldierName, SoldierType, false, false, 23f),
                (SoldierName, SoldierType, false, false, 29f),
                (SoldierName, SoldierType, false, false, 31f),
                (SoldierName, SoldierType, false, false, 37f),
                (SoldierName, SoldierType, false, false, 43f),
                (MaskedName, MaskedType, true, true, 47f),
                (MaskedName, MaskedType, true, true, 53f),
                (BundyName, BundyType, true, true, 59f),
                (NutcrackerName, NutcrackerType, false, true, 41f),
                ("Hoarding bug", "HoarderBugAI", false, false, 17f),
                ("Bunker Spider", "SandSpiderAI", false, false, 61f),
                ("Crawler", "CrawlerAI", false, false, 67f),
                ("ForestGiant", "ForestGiantAI", false, false, 71f),
            };

            var live = new FakeEnemy[roster.Length];
            var diesAt = new float[roster.Length];
            for (int k = 0; k < roster.Length; k++)
            {
                live[k] = station.Spawn(roster[k].Name, roster[k].Type, roster[k].DirectorState, roster[k].CanAttack);
                diesAt[k] = roster[k].Lifetime;
            }

            const int Frames = 10 * 60 * FramesPerSecond;
            int scans = 0, deaths = 0, firstOverBound = -1;
            int minuteOneCandidates = -1, minuteTenCandidates = -1, liveAttackersAtLastScan = -1;
            float now = 0f;

            for (int frame = 0; frame < Frames; frame++)
            {
                now = frame / (float)FramesPerSecond;
                for (int k = 0; k < roster.Length; k++)
                {
                    if (now < diesAt[k]) continue;
                    live[k].Dead = true;
                    deaths++;
                    live[k] = station.Spawn(roster[k].Name, roster[k].Type, roster[k].DirectorState, roster[k].CanAttack);
                    diesAt[k] = now + roster[k].Lifetime;
                }

                if (!station.Frame(now)) continue;
                scans++;

                int liveAttackers = 0;
                foreach (FakeEnemy enemy in station.Spawned)
                    if (!enemy.Dead && enemy.CanAttack) liveAttackers++;

                int candidates = station.Scan.Candidates.Count;
                if (candidates > liveAttackers && firstOverBound < 0) firstOverBound = frame;
                if (minuteOneCandidates < 0 && now >= 60f) minuteOneCandidates = candidates;
                minuteTenCandidates = candidates;
                liveAttackersAtLastScan = liveAttackers;
            }

            int allowedScans = (int)Math.Floor(now / BatteryAttackerScan<FakeEnemy>.IntervalSeconds) + 1;
            Check($"{Row}: precondition, the spawned list grew with dead entries ({deaths} deaths, {station.Spawned.Count} entries)",
                deaths >= 100 && station.Spawned.Count == roster.Length + deaths);
            Check($"{Row}: full walks <= floor(elapsed / 0.25 s) + 1 ({scans} walks, {allowedScans} allowed over {now:0.##} s)",
                scans <= allowedScans);
            Check($"{Row}: after every walk the candidates are no more than the live enemies that can attack (first bad frame {firstOverBound})",
                firstOverBound < 0);
            Check($"{Row}: the candidate count at minute 10 is no larger than at minute 1 ({minuteTenCandidates} vs {minuteOneCandidates}, {liveAttackersAtLastScan} live attackers)",
                minuteOneCandidates >= 0 && minuteTenCandidates <= minuteOneCandidates);
        }

        private static void SoldiersNeverBecomeBatteryCandidates()
        {
            const string Row = "A2 SoldiersNeverBecomeBatteryCandidates";

            Check($"{Row}: a Blacksite soldier cannot attack with the default empty Additional Nearby Attackers",
                !BatteryAttackerEligibility.CanEverAttack(SoldierName, SoldierType, string.Empty));
            Check($"{Row}: a Blacksite soldier cannot attack while the config entry is unbound (null)",
                !BatteryAttackerEligibility.CanEverAttack(SoldierName, SoldierType, null));
            Check($"{Row}: Masked (MaskedPlayerEnemy) can attack with the default config",
                BatteryAttackerEligibility.CanEverAttack(MaskedName, MaskedType, string.Empty));
            Check($"{Row}: Bundy can attack with the default config",
                BatteryAttackerEligibility.CanEverAttack(BundyName, BundyType, string.Empty));
            Check($"{Row}: a Nutcracker cannot attack unless it is configured",
                !BatteryAttackerEligibility.CanEverAttack(NutcrackerName, NutcrackerType, string.Empty));
            Check($"{Row}: a configured Nutcracker can attack",
                BatteryAttackerEligibility.CanEverAttack(NutcrackerName, NutcrackerType, NutcrackerName));
            Check($"{Row}: a soldier the player lists by enemy name in Additional Nearby Attackers can attack",
                BatteryAttackerEligibility.CanEverAttack(SoldierName, SoldierType, "Nutcracker, Blacksite Soldier"));
            Check($"{Row}: a soldier the player lists by AI class name in Additional Nearby Attackers can attack",
                BatteryAttackerEligibility.CanEverAttack(SoldierName, SoldierType, "BlacksiteSoldierAI"));

            var station = new Station { Config = NutcrackerName };
            for (int i = 0; i < 3; i++) station.Spawn(SoldierName, SoldierType, false, false);
            FakeEnemy masked = station.Spawn(MaskedName, MaskedType, true, true);
            FakeEnemy bundy = station.Spawn(BundyName, BundyType, true, true);
            FakeEnemy nutcracker = station.Spawn(NutcrackerName, NutcrackerType, false, true);
            station.Frame(0f);

            bool soldierKept = false;
            foreach (FakeEnemy enemy in station.Scan.Candidates)
                soldierKept |= enemy.EnemyName == SoldierName;
            Check($"{Row}: a scan over soldiers, Masked, Bundy and a configured Nutcracker keeps exactly the three attackers",
                !soldierKept && station.Scan.Candidates.Count == 3 &&
                Contains(station.Scan.Candidates, masked) && Contains(station.Scan.Candidates, bundy) &&
                Contains(station.Scan.Candidates, nutcracker));
        }

        private static void EligibleAttackerIsContactCheckedEveryFrame()
        {
            const string Row = "A2 EligibleAttackerIsContactCheckedEveryFrame";
            var station = new Station();
            FakeEnemy soldier = station.Spawn(SoldierName, SoldierType, false, false);
            FakeEnemy masked = station.Spawn(MaskedName, MaskedType, true, true);

            int frame = 0, scans = 0;
            for (; frame < FramesPerSecond; frame++)
                if (station.Frame(frame / (float)FramesPerSecond)) scans++;

            Check($"{Row}: a candidate attacker is visited on every frame, not only on the {scans} scan frames ({masked.Visits} visits in {FramesPerSecond} frames)",
                masked.Visits == FramesPerSecond);
            Check($"{Row}: a soldier is never visited ({soldier.Visits} visits)",
                soldier.Visits == 0);

            // Spawn a Bundy on the frame right after a walk: the worst case for the cadence.
            FakeEnemy bundy = null;
            int spawnFrame = -1, firstVisitFrame = -1;
            for (; frame < 3 * FramesPerSecond && firstVisitFrame < 0; frame++)
            {
                if (frame == spawnFrame)
                    bundy = station.Spawn(BundyName, BundyType, true, true);

                bool scanned = station.Frame(frame / (float)FramesPerSecond);
                if (scanned && spawnFrame < 0) spawnFrame = frame + 1;
                if (bundy != null && bundy.Visits > 0) firstVisitFrame = frame;
            }

            float delay = (firstVisitFrame - spawnFrame) / (float)FramesPerSecond;
            Check($"{Row}: a newly spawned attacker becomes a candidate within one cadence ({delay:0.###} s)",
                firstVisitFrame >= 0 && delay <= BatteryAttackerScan<FakeEnemy>.IntervalSeconds + 1e-4f);
        }

        /// <summary>The station resets the scan at round reset, battery break and teardown.</summary>
        private static void RoundResetDropsCandidatesAndRescansNextFrame()
        {
            const string Row = "RoundResetDropsCandidatesAndRescansNextFrame";
            var station = new Station();
            station.Spawn(MaskedName, MaskedType, true, true);
            station.Frame(0f);

            station.Scan.Reset();
            Check($"{Row}: a reset drops every candidate reference",
                station.Scan.Candidates.Count == 0);

            int before = station.Scan.ScanCount;
            bool scanned = station.Frame(0.05f);
            Check($"{Row}: the first frame after a reset walks the spawned list at once instead of waiting out the cadence",
                scanned && station.Scan.ScanCount == before + 1 && station.Scan.Candidates.Count == 1);
        }

        private static void S10BuiltInEligibilityPreservesLegacyNames()
        {
            const string Row = "S10 built-in eligibility";
            int before = Failures;
            Check($"{Row}: MouthDogAI classifies as Dog",
                BatteryAttackerEligibility.ClassifyTypeName("MouthDogAI") == BatterySaboteurKind.Dog);
            Check($"{Row}: BaboonBirdAI classifies as Hawk",
                BatteryAttackerEligibility.ClassifyTypeName("BaboonBirdAI") == BatterySaboteurKind.Hawk);
            Check($"{Row}: MaskedPlayerEnemy classifies as Masked",
                BatteryAttackerEligibility.ClassifyTypeName("MaskedPlayerEnemy") == BatterySaboteurKind.Masked);
            Check($"{Row}: CrawlerAI remains excluded",
                BatteryAttackerEligibility.ClassifyTypeName("CrawlerAI") == BatterySaboteurKind.None);
            Check($"{Row}: Dog is a candidate without extra config",
                BatteryAttackerEligibility.CanEverAttack("Eyeless dog", "MouthDogAI", string.Empty));
            Check($"{Row}: Hawk is a candidate without extra config",
                BatteryAttackerEligibility.CanEverAttack("Baboon hawk", "BaboonBirdAI", string.Empty));
            Check($"{Row}: Thumper is not a candidate without extra config",
                !BatteryAttackerEligibility.CanEverAttack("Crawler", "CrawlerAI", string.Empty));
            Check($"{Row}: case-insensitive Masked names remain eligible",
                BatteryAttackerEligibility.CanEverAttack("mAsKeD", "CustomEnemyAI", string.Empty));
            Check($"{Row}: case-insensitive Bundy names remain eligible",
                BatteryAttackerEligibility.CanEverAttack("bUnDyChainsaw", "CustomEnemyAI", string.Empty));
            Check($"{Row}: case-insensitive Mimic names remain eligible",
                BatteryAttackerEligibility.CanEverAttack("mImIc", "CustomEnemyAI", string.Empty));
            if (Failures == before)
                Pass(Row);
        }

        // ── Harness ───────────────────────────────────────────────────────────

        /// <summary>ExternalBatteryStation.FindSaboteurs with the per-enemy contact body reduced to a visit count.</summary>
        private sealed class Station
        {
            private static readonly Func<FakeEnemy, bool> IsLive = enemy => !enemy.Dead;
            private readonly Func<FakeEnemy, bool> _couldEverReach;

            internal readonly BatteryAttackerScan<FakeEnemy> Scan = new BatteryAttackerScan<FakeEnemy>();
            internal readonly List<FakeEnemy> Spawned = new List<FakeEnemy>();
            internal string Config = string.Empty;

            internal Station()
            {
                // The station's filter: CanEverAttack, or an existing director entry.
                _couldEverReach = enemy =>
                    BatteryAttackerEligibility.CanEverAttack(enemy.EnemyName, enemy.TypeName, Config) ||
                    enemy.DirectorState;
            }

            internal FakeEnemy Spawn(string name, string type, bool directorState, bool canAttack)
            {
                var enemy = new FakeEnemy(name, type, directorState, canAttack);
                Spawned.Add(enemy);
                return enemy;
            }

            /// <summary>One frame; true when the full walk ran.</summary>
            internal bool Frame(float now)
            {
                bool scanned = Scan.TryBeginScan(now);
                if (scanned) Scan.Rebuild(Spawned, IsLive, _couldEverReach);

                IReadOnlyList<FakeEnemy> candidates = Scan.Candidates;
                for (int i = 0; i < candidates.Count; i++)
                {
                    FakeEnemy enemy = candidates[i];
                    if (enemy == null || enemy.Dead) continue;
                    enemy.Visits++;
                }
                return scanned;
            }
        }

        private static bool Contains(IReadOnlyList<FakeEnemy> list, FakeEnemy enemy)
        {
            for (int i = 0; i < list.Count; i++)
                if (ReferenceEquals(list[i], enemy)) return true;
            return false;
        }

        private static void Check(string what, bool condition) => Assert(condition, what);
    }
}
