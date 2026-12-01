using System;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>The visor crack levels, sounds, heal, repair and vanilla hide rule, and the front run (front, flash, shard, tip).</summary>
    internal static class VisorCrackRows
    {
        // Times near 10 to 30 s resolve about 2e-6 s, and no look value moves faster than about 5 per second.
        private const float Tolerance = 1e-4f;

        internal static void Run(Action<bool, string> assert)
        {
            ThresholdsMapHealthToLevels(assert);
            HitsNeverLowerTheLevel(assert);
            SoundsFollowTheLevelJump(assert);
            ExcludedCausesDoNotCrack(assert);
            RepairClearsLevelAndLook(assert);
            HideRuleTruthTable(assert);
            FrontRunsEachLevelInItsTime(assert);
            FrontRestsExactlyOnTheLevel(assert);
            SecondRiseMidRunGoesOnWithoutAJump(assert);
            FlashFollowsTheLatestRise(assert);
            ShardOvershootsAsTheFrontPassesTheBreak(assert);
            TipFadesAfterTheFrontStops(assert);
            HitsCountWhileOff(assert);
            LateFramesMissNothing(assert);
            HealDrawsTheCracksBack(assert);
            HitAfterAHealGrowsFromTheFront(assert);
            HealMidRiseTurnsTheFront(assert);
        }

        private static void ThresholdsMapHealthToLevels(Action<bool, string> assert)
        {
            int[,] cases = { { 100, 0 }, { 76, 0 }, { 75, 1 }, { 46, 1 }, { 45, 2 }, { 20, 2 }, { 19, 3 }, { 1, 3 }, { 0, 3 } };
            for (int i = 0; i < cases.GetLength(0); i++)
            {
                int health = cases[i, 0];
                int expected = cases[i, 1];
                int actual = VisorCrackModel.LevelForHealth(health);
                assert(actual == expected, $"VC-THRESHOLDS: health {health} gives level {actual}; expected {expected}.");
            }
        }

        private static void HitsNeverLowerTheLevel(Action<bool, string> assert)
        {
            var model = new VisorCrackModel();
            VisorCrackHit first = model.OnHit(40, CauseOfDeath.Bludgeoning, 1f);
            assert(first.Level == 2 && first.Rose, $"VC-HIT-NEVER-DOWN: OnHit health 40 gives level {first.Level} (rose {first.Rose}); expected 2 (rose True).");

            VisorCrackHit lighter = model.OnHit(70, CauseOfDeath.Bludgeoning, 2f);
            assert(lighter.Level == 2 && model.Level == 2,
                $"VC-HIT-NEVER-DOWN: OnHit health 70 after level 2 gives level {lighter.Level} (model {model.Level}); expected 2.");
            assert(!lighter.Rose, $"VC-HIT-NEVER-DOWN: OnHit health 70 after level 2 Rose {lighter.Rose}; expected False.");
            assert(lighter.Sound == VisorCrackSound.None, $"VC-HIT-NEVER-DOWN: OnHit health 70 after level 2 sound {lighter.Sound}; expected None.");

            VisorCrackHit worse = model.OnHit(15, CauseOfDeath.Bludgeoning, 3f);
            assert(worse.Level == 3 && model.Level == 3, $"VC-HIT-NEVER-DOWN: OnHit health 15 after level 2 gives level {worse.Level}; expected 3.");
        }

        private static void SoundsFollowTheLevelJump(Action<bool, string> assert)
        {
            (int from, int to, VisorCrackSound expected)[] cases =
            {
                (0, 1, VisorCrackSound.Light),
                (1, 2, VisorCrackSound.Light),
                (2, 3, VisorCrackSound.Hard),
                (0, 2, VisorCrackSound.Hard),
                (0, 3, VisorCrackSound.Hard),
                (1, 3, VisorCrackSound.Hard),
                (2, 2, VisorCrackSound.None),
                (3, 1, VisorCrackSound.None),
            };
            foreach (var c in cases)
            {
                VisorCrackSound actual = VisorCrackModel.SoundFor(c.from, c.to);
                assert(actual == c.expected, $"VC-SFX: SoundFor({c.from}, {c.to}) is {actual}; expected {c.expected}.");
            }

            // OnHit returns the same sound as SoundFor for the rise it caused.
            int[] healths = { 70, 40, 15, 70, 15 };
            int[] startLevels = { 0, 0, 0, 2, 1 };
            for (int i = 0; i < healths.Length; i++)
            {
                var model = new VisorCrackModel();
                if (startLevels[i] > 0)
                    model.OnHit(startLevels[i] == 1 ? 70 : 40, CauseOfDeath.Bludgeoning, 0f);
                VisorCrackHit hit = model.OnHit(healths[i], CauseOfDeath.Bludgeoning, 1f);
                VisorCrackSound expected = VisorCrackModel.SoundFor(hit.Previous, hit.Level);
                assert(hit.Sound == expected,
                    $"VC-SFX: OnHit health {healths[i]} from level {hit.Previous} to {hit.Level} sounds {hit.Sound}; expected {expected}.");
            }

            var repeated = new VisorCrackModel();
            repeated.OnHit(70, CauseOfDeath.Bludgeoning, 1f);
            VisorCrackHit again = repeated.OnHit(65, CauseOfDeath.Bludgeoning, 2f);
            assert(again.Sound == VisorCrackSound.None, $"VC-SFX: a repeated same-level hit sounds {again.Sound}; expected None.");
        }

        private static void ExcludedCausesDoNotCrack(Action<bool, string> assert)
        {
            CauseOfDeath[] excluded = { CauseOfDeath.Drowning, CauseOfDeath.Suffocation, CauseOfDeath.Abandoned };
            foreach (CauseOfDeath cause in excluded)
            {
                var model = new VisorCrackModel();
                VisorCrackHit hit = model.OnHit(10, cause, 5f);
                assert(model.Level == 0 && hit.Level == 0, $"VC-CAUSE: {cause} at health 10 gives level {model.Level}; expected 0.");
                assert(!hit.Counted, $"VC-CAUSE: {cause} at health 10 Counted {hit.Counted}; expected False.");
                assert(hit.Sound == VisorCrackSound.None && !hit.Rose, $"VC-CAUSE: {cause} at health 10 sounds {hit.Sound} (rose {hit.Rose}); expected None (rose False).");
                VisorCrackLook look = model.Sample(5f);
                assert(Same(look, VisorCrackLook.Rest), $"VC-CAUSE: {cause} at health 10 gives the look {Show(look)}; expected Rest (0, 0, 1, 0).");
            }

            CauseOfDeath[] cracking =
            {
                CauseOfDeath.Bludgeoning, CauseOfDeath.Gravity, CauseOfDeath.Blast, CauseOfDeath.Electrocution,
                CauseOfDeath.Unknown, CauseOfDeath.Mauling, CauseOfDeath.Fan,
            };
            foreach (CauseOfDeath cause in cracking)
            {
                var model = new VisorCrackModel();
                VisorCrackHit hit = model.OnHit(70, cause, 5f);
                assert(hit.Counted && hit.Level == 1 && model.Level == 1,
                    $"VC-CAUSE: {cause} at health 70 gives level {model.Level} (counted {hit.Counted}); expected 1 (counted True).");
            }
        }

        private static void RepairClearsLevelAndLook(Action<bool, string> assert)
        {
            var model = new VisorCrackModel();
            model.OnHit(10, CauseOfDeath.Bludgeoning, 20f);
            int old = model.Repair();
            assert(old == 3, $"VC-REPAIR: Repair from level 3 returned {old}; expected 3.");
            assert(model.Level == 0, $"VC-REPAIR: level after Repair is {model.Level}; expected 0.");
            VisorCrackLook sameTick = model.Sample(20f);
            assert(Same(sameTick, VisorCrackLook.Rest), $"VC-REPAIR: the look at 20 in the Repair tick is {Show(sameTick)}; expected Rest (0, 0, 1, 0).");

            // Mid-run: the front, the flash and the tip go at once, and the run never resumes.
            var running = new VisorCrackModel();
            running.OnHit(10, CauseOfDeath.Bludgeoning, 20f);
            VisorCrackLook mid = running.Sample(20.5f);
            running.Repair();
            VisorCrackLook cleared = running.Sample(20.5f);
            VisorCrackLook later = running.Sample(40f);
            assert(mid.Front > 0f && mid.Front < 3f && Same(cleared, VisorCrackLook.Rest) && Same(later, VisorCrackLook.Rest),
                $"VC-REPAIR: a 0 -> 3 run at 20.5 shows {Show(mid)}; after Repair {Show(cleared)} then {Show(later)} at 40; expected a running front, then Rest (0, 0, 1, 0) both times.");

            VisorCrackHit hit = model.OnHit(70, CauseOfDeath.Bludgeoning, 21f);
            assert(hit.Previous == 0 && hit.Level == 1 && hit.Rose,
                $"VC-REPAIR: OnHit 70 after Repair goes {hit.Previous} -> {hit.Level} (rose {hit.Rose}); expected 0 -> 1 (rose True).");
            assert(hit.Sound == VisorCrackSound.Light, $"VC-REPAIR: OnHit 70 after Repair sounds {hit.Sound}; expected Light.");
            VisorCrackLook fresh = model.Sample(21f);
            assert(fresh.Front == 0f && fresh.Flash == 0.22f && fresh.Shard == 1f && fresh.Tip == 1f,
                $"VC-REPAIR: the look at the first rise after Repair is {Show(fresh)}; expected (0, 0.22, 1, 1): a new run from clear glass.");

            // The break is armed again: a later rise to 3 overshoots as the front passes 2 (1 -> 3 at 22, 0.60 s on).
            model.OnHit(15, CauseOfDeath.Bludgeoning, 22f);
            float shard = model.Sample(22.61f).Shard;
            assert(Math.Abs(shard - 1.8555625f) <= Tolerance,
                $"VC-REPAIR: shard at 22.61 after a 1 -> 3 rise at 22 that follows a Repair is {shard}; expected 1.8555625 (the break overshoots again).");
        }

        private static void HideRuleTruthTable(Action<bool, string> assert)
        {
            foreach (bool rowOn in new[] { true, false })
            foreach (int level in new[] { 0, 2 })
            foreach (bool available in new[] { true, false })
            {
                bool expected = !rowOn || (level > 0 && available);
                bool actual = VisorCrackHideRule.HidesVanilla(rowOn, level, available);
                assert(actual == expected,
                    $"VC-HIDE: rowOn {rowOn}, level {level}, stageAvailable {available} hides vanilla {actual}; expected {expected}.");
            }

            // #1882 (R2): Show Visor is the master of the cracks: with it off, vanilla's cracks hide whatever the row and
            // the stage say, and ours neither draw nor sound.
            foreach (bool visorOn in new[] { true, false })
            foreach (bool rowOn in new[] { true, false })
            foreach (int level in new[] { 0, 2 })
            foreach (bool available in new[] { true, false })
            {
                bool shown = VisorCrackHideRule.CracksShown(visorOn, rowOn);
                bool hides = VisorCrackHideRule.HidesVanilla(shown, level, available && shown);
                bool expected = !(visorOn && rowOn) || (level > 0 && available);
                assert(shown == (visorOn && rowOn) && hides == expected && (visorOn || hides),
                    $"R2-VC-MASTER: Show Visor {visorOn}, Visor Cracks {rowOn}, level {level}, stage {available}: shown {shown}, vanilla hidden {hides}; expected hidden {expected}, and always hidden with Show Visor off.");
            }
        }

        private static void FrontRunsEachLevelInItsTime(Action<bool, string> assert)
        {
            // A rise at 10 s from a level held at rest: the front starts where it is, passes a mid-run instant at the
            // expected value, and is just short of the level 0.01 s before the run time and exactly the level 0.01 s after.
            (int from, int to, float seconds, float before, float after, float mid, float midFront)[] cases =
            {
                (0, 1, 0.45f, 10.44f, 10.46f, 10.225f, 0.5f),
                (1, 2, 0.60f, 10.59f, 10.61f, 10.3f, 1.5f),
                (2, 3, 0.42f, 10.41f, 10.43f, 10.21f, 2.5f),
                (0, 2, 1.05f, 11.04f, 11.06f, 10.75f, 1.5f),
                (1, 3, 1.02f, 11.01f, 11.03f, 10.81f, 2.5f),
                (0, 3, 1.47f, 11.46f, 11.48f, 11.26f, 2.5f),
            };
            foreach (var c in cases)
            {
                VisorCrackModel model = AtRest(c.from);
                model.OnHit(HealthFor(c.to), CauseOfDeath.Bludgeoning, 10f);
                float start = model.Sample(10f).Front;
                assert(start == c.from,
                    $"VC-FRONT-RUN: {c.from} -> {c.to} front at the rise (10) is {start}; expected {c.from} (the run starts where the front is).");
                float mid = model.Sample(c.mid).Front;
                assert(Math.Abs(mid - c.midFront) <= Tolerance,
                    $"VC-FRONT-RUN: {c.from} -> {c.to} front at {c.mid} is {mid}; expected {c.midFront}.");
                float before = model.Sample(c.before).Front;
                float after = model.Sample(c.after).Front;
                assert(before < c.to && before > c.to - 0.05f && after == c.to,
                    $"VC-FRONT-RUN: {c.from} -> {c.to} front at {c.before} is {before} and at {c.after} is {after}; expected just under {c.to}, then exactly {c.to} (a {c.seconds} s run).");
            }

            // The 0 -> 3 run segment by segment: 0.45 s over level 1, 0.60 s over level 2, 0.42 s over the break.
            VisorCrackModel full = AtRest(0);
            full.OnHit(HealthFor(3), CauseOfDeath.Bludgeoning, 10f);
            (float now, float front)[] marks = { (10.45f, 1f), (10.75f, 1.5f), (11.05f, 2f), (11.26f, 2.5f) };
            foreach (var m in marks)
            {
                float front = full.Sample(m.now).Front;
                assert(Math.Abs(front - m.front) <= Tolerance, $"VC-FRONT-RUN: 0 -> 3 front at {m.now} is {front}; expected {m.front}.");
            }
        }

        private static void FrontRestsExactlyOnTheLevel(Action<bool, string> assert)
        {
            // One rise from clear glass, 20 s later: the level exactly, no flash, no overshoot, no tip.
            for (int level = 1; level <= VisorCrackModel.MaxLevel; level++)
            {
                VisorCrackModel model = AtRest(0);
                model.OnHit(HealthFor(level), CauseOfDeath.Bludgeoning, 10f);
                VisorCrackLook rest = model.Sample(30f);
                assert(rest.Front == level && rest.Flash == 0f && rest.Shard == 1f && rest.Tip == 0f,
                    $"VC-FRONT-REST: level {level} 20 s after its rise shows {Show(rest)}; expected ({level}, 0, 1, 0) exactly.");
            }

            // Level by level, each held 20 s: every rest is the level exactly (no drift from the runs before it).
            VisorCrackModel stepped = AtRest(0);
            (int level, float hitAt, float restAt)[] steps = { (1, 10f, 30f), (2, 30f, 50f), (3, 50f, 70f) };
            foreach (var s in steps)
            {
                stepped.OnHit(HealthFor(s.level), CauseOfDeath.Bludgeoning, s.hitAt);
                float held = stepped.Sample(s.restAt).Front;
                assert(held == s.level, $"VC-FRONT-REST: level {s.level} risen at {s.hitAt} has the front {held} at {s.restAt}; expected {s.level} exactly.");
            }

            // A hit that raises nothing leaves the rest exactly where it was.
            VisorCrackHit healed = stepped.OnHit(70, CauseOfDeath.Bludgeoning, 70f);
            VisorCrackLook kept = stepped.Sample(90f);
            assert(!healed.Rose && kept.Front == 3f && kept.Flash == 0f && kept.Shard == 1f && kept.Tip == 0f,
                $"VC-FRONT-REST: a health 70 hit at level 3 (rose {healed.Rose}) leaves {Show(kept)} at 90; expected (3, 0, 1, 0) exactly.");
        }

        private static void SecondRiseMidRunGoesOnWithoutAJump(Action<bool, string> assert)
        {
            // 0 -> 1 at 10 s, then a rise to 2 halfway up level 1: the front goes on from 0.5 and reaches 2 at 11.05 s,
            // as one 0 -> 2 run would.
            VisorCrackModel model = AtRest(0);
            model.OnHit(HealthFor(1), CauseOfDeath.Bludgeoning, 10f);
            float atHit = model.Sample(10.225f).Front;
            VisorCrackHit second = model.OnHit(HealthFor(2), CauseOfDeath.Bludgeoning, 10.225f);
            float afterHit = model.Sample(10.225f).Front;
            assert(second.Rose && Math.Abs(atHit - 0.5f) <= Tolerance && afterHit == atHit,
                $"VC-FRONT-MIDRUN: a rise to 2 at 10.225 (rose {second.Rose}) moves the front from {atHit} to {afterHit}; expected 0.5 both (no jump).");
            float one = model.Sample(10.45f).Front;
            assert(Math.Abs(one - 1f) <= Tolerance, $"VC-FRONT-MIDRUN: front at 10.45 after the second rise is {one}; expected 1 (level 1 keeps its 0.45 s).");
            float before = model.Sample(11.04f).Front;
            float after = model.Sample(11.06f).Front;
            assert(before < 2f && before > 1.95f && after == 2f,
                $"VC-FRONT-MIDRUN: front {before} at 11.04 and {after} at 11.06; expected just under 2, then exactly 2 (1.05 s from the first rise).");

            // 0 -> 2 at 10 s, then a rise to 3 at front 1.5: no jump, the front passes 2 at 11.05 s and reaches 3 at 11.47 s.
            VisorCrackModel broken = AtRest(0);
            broken.OnHit(HealthFor(2), CauseOfDeath.Bludgeoning, 10f);
            float midway = broken.Sample(10.75f).Front;
            VisorCrackHit third = broken.OnHit(HealthFor(3), CauseOfDeath.Bludgeoning, 10.75f);
            float continued = broken.Sample(10.75f).Front;
            assert(third.Rose && Math.Abs(midway - 1.5f) <= Tolerance && continued == midway,
                $"VC-FRONT-MIDRUN: a rise to 3 at 10.75 (rose {third.Rose}) moves the front from {midway} to {continued}; expected 1.5 both (no jump).");
            float two = broken.Sample(11.05f).Front;
            assert(Math.Abs(two - 2f) <= Tolerance, $"VC-FRONT-MIDRUN: front at 11.05 after the rise to 3 is {two}; expected 2.");
            float lastBefore = broken.Sample(11.46f).Front;
            float lastAfter = broken.Sample(11.48f).Front;
            assert(lastBefore < 3f && lastBefore > 2.95f && lastAfter == 3f,
                $"VC-FRONT-MIDRUN: front {lastBefore} at 11.46 and {lastAfter} at 11.48; expected just under 3, then exactly 3 (1.47 s from the first rise).");
        }

        private static void FlashFollowsTheLatestRise(Action<bool, string> assert)
        {
            // A rise that stops below level 3 starts the flash at 0.22, one that reaches 3 at 1; both fall as
            // (1 - t / 0.30)^2 (a quarter at 0.15 s) and are 0 from 0.30 s on.
            (int from, int to, float start)[] rises = { (0, 1, 0.22f), (1, 2, 0.22f), (0, 2, 0.22f), (0, 3, 1f), (2, 3, 1f) };
            foreach (var r in rises)
            {
                VisorCrackModel model = AtRest(r.from);
                model.OnHit(HealthFor(r.to), CauseOfDeath.Bludgeoning, 10f);
                float atRise = model.Sample(10f).Flash;
                float quarter = model.Sample(10.15f).Flash;
                float gone = model.Sample(10.31f).Flash;
                assert(atRise == r.start && Math.Abs(quarter - r.start * 0.25f) <= Tolerance && gone == 0f,
                    $"VC-FLASH: {r.from} -> {r.to} flash {atRise} at the rise, {quarter} at 0.15 s, {gone} at 0.31 s; expected {r.start}, {r.start * 0.25f}, 0.");
            }

            // The fall is smooth and strictly down while it lasts.
            VisorCrackModel decay = AtRest(0);
            decay.OnHit(HealthFor(3), CauseOfDeath.Bludgeoning, 10f);
            float[] times = { 10f, 10.05f, 10.1f, 10.15f, 10.2f, 10.25f };
            for (int i = 1; i < times.Length; i++)
            {
                float earlier = decay.Sample(times[i - 1]).Flash;
                float later = decay.Sample(times[i]).Flash;
                assert(later < earlier && later > 0f,
                    $"VC-FLASH: flash at {times[i]} is {later}; expected below the {earlier} at {times[i - 1]} and above 0.");
            }

            // A second rise inside the window starts the flash again: 0.22 for level 2, then 1 when a third reaches 3.
            VisorCrackModel again = AtRest(0);
            again.OnHit(HealthFor(1), CauseOfDeath.Bludgeoning, 10f);
            again.OnHit(HealthFor(2), CauseOfDeath.Bludgeoning, 10.2f);
            float second = again.Sample(10.2f).Flash;
            again.OnHit(HealthFor(3), CauseOfDeath.Bludgeoning, 10.25f);
            float third = again.Sample(10.25f).Flash;
            assert(second == 0.22f && third == 1f,
                $"VC-FLASH: flash {second} at a rise to 2 at 10.2 and {third} at a rise to 3 at 10.25; expected 0.22 and 1 (each rise restarts it).");

            // A hit that raises nothing restarts nothing: the whole look at that instant is the same before and after it.
            VisorCrackModel held = AtRest(0);
            held.OnHit(HealthFor(2), CauseOfDeath.Bludgeoning, 10f);
            VisorCrackLook before = held.Sample(10.1f);
            VisorCrackHit same = held.OnHit(30, CauseOfDeath.Bludgeoning, 10.1f);
            VisorCrackLook after = held.Sample(10.1f);
            assert(!same.Rose && Same(before, after),
                $"VC-FLASH: a health 30 hit at level 2 (rose {same.Rose}) changes the look at 10.1 from {Show(before)} to {Show(after)}; expected no change.");
        }

        private static void ShardOvershootsAsTheFrontPassesTheBreak(Action<bool, string> assert)
        {
            // 0 -> 3 at 10 s: 1 until the front passes 2 at 11.05 s, 1.9 there, 1 + 0.9 * (1 - t / 0.40)^2 after, 1 from 0.40 s.
            VisorCrackModel full = AtRest(0);
            full.OnHit(HealthFor(3), CauseOfDeath.Bludgeoning, 10f);
            float early = full.Sample(10.5f).Shard;
            float justBefore = full.Sample(11.04f).Shard;
            float passing = full.Sample(11.05f).Shard;
            float settling = full.Sample(11.25f).Shard;
            float settled = full.Sample(11.46f).Shard;
            assert(early == 1f && justBefore == 1f,
                $"VC-SHARD: 0 -> 3 shard {early} at 10.5 and {justBefore} at 11.04; expected 1 before the front passes 2.");
            assert(Math.Abs(passing - 1.9f) <= Tolerance, $"VC-SHARD: 0 -> 3 shard at 11.05 (the front passes 2, 1.05 s in) is {passing}; expected 1.9.");
            assert(Math.Abs(settling - 1.225f) <= Tolerance && settled == 1f,
                $"VC-SHARD: 0 -> 3 shard {settling} at 11.25 and {settled} at 11.46; expected 1.225 and 1.");

            // 2 -> 3 at 10 s: the break begins at the hit.
            VisorCrackModel last = AtRest(2);
            last.OnHit(HealthFor(3), CauseOfDeath.Bludgeoning, 10f);
            float atHit = last.Sample(10f).Shard;
            float done = last.Sample(10.41f).Shard;
            assert(Math.Abs(atHit - 1.9f) <= Tolerance && done == 1f,
                $"VC-SHARD: 2 -> 3 shard {atHit} at the hit (10) and {done} at 10.41; expected 1.9 and 1.");

            // 1 -> 3 at 10 s: the front passes 2 after 0.60 s.
            VisorCrackModel jump = AtRest(1);
            jump.OnHit(HealthFor(3), CauseOfDeath.Bludgeoning, 10f);
            float waiting = jump.Sample(10.59f).Shard;
            float started = jump.Sample(10.61f).Shard;
            assert(waiting == 1f && Math.Abs(started - 1.8555625f) <= Tolerance,
                $"VC-SHARD: 1 -> 3 shard {waiting} at 10.59 and {started} at 10.61; expected 1 and 1.8555625.");

            // No break below level 3: a level 2 run never overshoots.
            VisorCrackModel two = AtRest(0);
            two.OnHit(HealthFor(2), CauseOfDeath.Bludgeoning, 10f);
            float[] instants = { 10f, 10.5f, 11.05f, 11.2f, 30f };
            foreach (float t in instants)
            {
                float shard = two.Sample(t).Shard;
                assert(shard == 1f, $"VC-SHARD: 0 -> 2 shard at {t} is {shard}; expected 1 (no break below level 3).");
            }
        }

        private static void TipFadesAfterTheFrontStops(Action<bool, string> assert)
        {
            // 0 -> 1 at 10 s: 0 before any rise, 1 while the front moves (to 10.45 s), half at 0.06 s after the stop, 0 from 0.12 s.
            VisorCrackModel model = AtRest(0);
            float none = model.Sample(10f).Tip;
            model.OnHit(HealthFor(1), CauseOfDeath.Bludgeoning, 10f);
            float[] moving = { 10f, 10.2f, 10.44f };
            foreach (float t in moving)
            {
                float tip = model.Sample(t).Tip;
                assert(tip == 1f, $"VC-TIP: tip at {t} while the 0 -> 1 front from 10 moves is {tip}; expected 1.");
            }

            float half = model.Sample(10.51f).Tip;
            float gone = model.Sample(10.58f).Tip;
            assert(none == 0f && Math.Abs(half - 0.5f) <= Tolerance && gone == 0f,
                $"VC-TIP: tip {none} before any rise, {half} at 10.51 and {gone} at 10.58; expected 0, 0.5 and 0.");

            // A rise mid-run keeps the tip lit to the new stop; a rise from rest lights it again.
            VisorCrackModel longer = AtRest(0);
            longer.OnHit(HealthFor(1), CauseOfDeath.Bludgeoning, 10f);
            longer.OnHit(HealthFor(2), CauseOfDeath.Bludgeoning, 10.3f);
            float stillMoving = longer.Sample(10.55f).Tip;
            VisorCrackModel rested = AtRest(1);
            float dark = rested.Sample(10f).Tip;
            rested.OnHit(HealthFor(2), CauseOfDeath.Bludgeoning, 10f);
            float lit = rested.Sample(10f).Tip;
            assert(stillMoving == 1f && dark == 0f && lit == 1f,
                $"VC-TIP: tip {stillMoving} at 10.55 after a rise to 2 at 10.3, {dark} at rest on level 1, {lit} at a rise from that rest; expected 1, 0 and 1.");
        }

        private static void HitsCountWhileOff(Action<bool, string> assert)
        {
            // The stage off (the row off, the visor pass off, ImmersiveVisor) never samples, yet the hits count: the first
            // sample after shows the finished front with no flash, no tip and no overshoot left. Never a replay.
            VisorCrackModel model = AtRest(0);
            model.OnHit(HealthFor(1), CauseOfDeath.Bludgeoning, 10f);
            model.OnHit(HealthFor(2), CauseOfDeath.Bludgeoning, 10.1f);
            VisorCrackHit third = model.OnHit(HealthFor(3), CauseOfDeath.Bludgeoning, 10.2f);
            assert(third.Previous == 2 && third.Level == 3 && model.Level == 3,
                $"VC-OFF-COUNTS: three unsampled rises end at level {model.Level} (last {third.Previous} -> {third.Level}); expected 3.");
            VisorCrackLook back = model.Sample(40f);
            assert(back.Front == 3f && back.Flash == 0f && back.Shard == 1f && back.Tip == 0f,
                $"VC-OFF-COUNTS: the first sample (40) after three unsampled rises shows {Show(back)}; expected (3, 0, 1, 0).");

            VisorCrackModel held = AtRest(0);
            held.OnHit(HealthFor(2), CauseOfDeath.Bludgeoning, 10f);
            VisorCrackLook on = held.Sample(25f);
            assert(on.Front == 2f && on.Flash == 0f && on.Shard == 1f && on.Tip == 0f,
                $"VC-OFF-COUNTS: the first sample (25) after an unsampled rise to 2 shows {Show(on)}; expected (2, 0, 1, 0).");
        }

        private static void LateFramesMissNothing(Action<bool, string> assert)
        {
            // The same three rises fed to two models: one sampled every 1/60 s from 10 to 13 s with the hits between its
            // frames, one never sampled until a few late frames. Both show the same look at those instants.
            (int level, float at)[] rises = { (1, 10f), (2, 10.3f), (3, 10.9f) };
            var dense = new VisorCrackModel();
            int next = 0;
            for (int frame = 0; frame <= 180; frame++)
            {
                float now = 10f + frame / 60f;
                while (next < rises.Length && rises[next].at <= now)
                {
                    dense.OnHit(HealthFor(rises[next].level), CauseOfDeath.Bludgeoning, rises[next].at);
                    next++;
                }

                dense.Sample(now);
            }

            var sparse = new VisorCrackModel();
            foreach (var r in rises)
                sparse.OnHit(HealthFor(r.level), CauseOfDeath.Bludgeoning, r.at);
            float[] late = { 10.1f, 10.55f, 11.2f, 11.8f, 13f };
            foreach (float t in late)
            {
                VisorCrackLook a = dense.Sample(t);
                VisorCrackLook b = sparse.Sample(t);
                assert(Same(a, b), $"VC-LATE-FRAME: at {t} the model sampled every frame shows {Show(a)} and the unsampled one {Show(b)}; expected the same.");
            }

            // Sample changes nothing: later, earlier and non-finite samples leave the look at 10.55 as it was.
            VisorCrackLook first = sparse.Sample(10.55f);
            sparse.Sample(30f);
            sparse.Sample(10.05f);
            sparse.Sample(float.NaN);
            VisorCrackLook again = sparse.Sample(10.55f);
            assert(Same(first, again) && sparse.Level == 3,
                $"VC-LATE-FRAME: the look at 10.55 is {Show(first)}, then {Show(again)} after other samples (level {sparse.Level}); expected no change.");

            // A non-finite clock gives the look at the anchor instant (the latest rise, 10.9) and never throws.
            VisorCrackLook anchor = sparse.Sample(10.9f);
            VisorCrackLook nan = sparse.Sample(float.NaN);
            VisorCrackLook up = sparse.Sample(float.PositiveInfinity);
            VisorCrackLook down = sparse.Sample(float.NegativeInfinity);
            assert(Same(nan, anchor) && Same(up, anchor) && Same(down, anchor),
                $"VC-LATE-FRAME: Sample(NaN, +inf, -inf) is {Show(nan)}, {Show(up)}, {Show(down)}; expected the anchor look {Show(anchor)}.");
            VisorCrackLook clear = new VisorCrackModel().Sample(float.NaN);
            assert(Same(clear, VisorCrackLook.Rest), $"VC-LATE-FRAME: a fresh model's Sample(NaN) is {Show(clear)}; expected Rest (0, 0, 1, 0).");

            // A rise on a non-finite clock still counts and leaves every later look finite.
            var clockless = new VisorCrackModel();
            VisorCrackHit nanHit = clockless.OnHit(HealthFor(2), CauseOfDeath.Bludgeoning, float.NaN);
            VisorCrackLook afterNan = clockless.Sample(5f);
            assert(nanHit.Rose && afterNan.Front == 2f && afterNan.Flash == 0f && afterNan.Shard == 1f && afterNan.Tip == 0f,
                $"VC-LATE-FRAME: a rise to 2 on a NaN clock (rose {nanHit.Rose}) shows {Show(afterNan)} at 5; expected (2, 0, 1, 0).");
        }

        private static void HealDrawsTheCracksBack(Action<bool, string> assert)
        {
            float r = VisorCrackModel.RecedeSeconds;

            // Full health at 10 s on a level 3 rest: the level drops at once, the front draws back from 3 with no jump at
            // one level per RecedeSeconds, with no flash, no tip and no overshoot, and the glass is clear exactly from 3 *
            // RecedeSeconds on. The shown level stays above 0 until then, so the stage never drops a drawn crack.
            VisorCrackModel full = AtRest(3);
            int had = full.OnHealth(100, 10f);
            VisorCrackLook start = full.Sample(10f);
            assert(had == 3 && full.Level == 0 && start.Front == 3f && start.Flash == 0f && start.Shard == 1f && start.Tip == 0f,
                $"VC-HEAL: health 100 at 10 on level 3 returned {had}, level {full.Level}, look {Show(start)}; expected 3, 0 and (3, 0, 1, 0) (no jump).");
            float mid = full.Sample(10f + 1.5f * r).Front;
            float lastBefore = full.Sample(10f + 3f * r - 0.01f).Front;
            VisorCrackLook clear = full.Sample(10f + 3f * r + 0.01f);
            assert(Math.Abs(mid - 1.5f) <= Tolerance && lastBefore > 0f && lastBefore < 0.05f && Same(clear, VisorCrackLook.Rest),
                $"VC-HEAL: the 3 -> 0 front is {mid} halfway, {lastBefore} just before the end and {Show(clear)} after; expected 1.5, just above 0, then Rest (0, 0, 1, 0).");
            int[] shown =
            {
                full.ShownLevel(10f), full.ShownLevel(10f + 1.5f * r), full.ShownLevel(10f + 3f * r - 0.01f),
                full.ShownLevel(10f + 3f * r + 0.01f),
            };
            assert(shown[0] == 3 && shown[1] == 2 && shown[2] == 1 && shown[3] == 0,
                $"VC-HEAL: shown level {shown[0]}, {shown[1]}, {shown[2]}, {shown[3]} at the heal, halfway, just before and after the end; expected 3, 2, 1, 0.");
            float tip = full.Sample(10f + 0.5f * r).Tip;
            assert(tip == 0f, $"VC-HEAL: tip while the front draws back is {tip}; expected 0.");

            // A partial heal stops on its level: level 3 to health 40 rests exactly on 2 after one RecedeSeconds.
            VisorCrackModel partial = AtRest(3);
            partial.OnHealth(40, 10f);
            float half = partial.Sample(10f + 0.5f * r).Front;
            int shownBefore = partial.ShownLevel(10f + r - 0.01f);
            VisorCrackLook rested = partial.Sample(10f + r + 0.01f);
            assert(partial.Level == 2 && Math.Abs(half - 2.5f) <= Tolerance && shownBefore == 3
                && Same(rested, new VisorCrackLook(2f, 0f, 1f, 0f)) && partial.ShownLevel(10f + r + 0.01f) == 2,
                $"VC-HEAL: health 40 on level 3 gives level {partial.Level}, front {half} halfway, shown {shownBefore} just before the end, then {Show(rested)}; expected 2, 2.5, 3, then (2, 0, 1, 0).");

            // Vanilla's critical regeneration climbs one health a second and stops at 20: the break holds through 19 and
            // steps down to level 2 at 20.
            VisorCrackModel critical = AtRest(3);
            bool held = true;
            for (int health = 16; health <= 19; health++)
                held &= critical.OnHealth(health, 10f + health) == 3 && critical.Level == 3;
            int beforeTwenty = critical.OnHealth(20, 30f);
            assert(held && beforeTwenty == 3 && critical.Level == 2,
                $"VC-HEAL: regeneration 16..19 held level 3 ({held}); 20 left level {critical.Level} (from {beforeTwenty}); expected held, then 3 -> 2.");

            // Only a hit raises the level: a lower health between hits (a drowning tick) and any health on clear glass
            // change nothing.
            VisorCrackModel two = AtRest(2);
            VisorCrackLook kept = two.Sample(10f);
            int unchanged = two.OnHealth(10, 10f);
            VisorCrackModel fresh = new VisorCrackModel();
            int none = fresh.OnHealth(100, 5f);
            assert(unchanged == 2 && two.Level == 2 && Same(kept, two.Sample(10f)) && none == 0 && Same(fresh.Sample(5f), VisorCrackLook.Rest),
                $"VC-HEAL: health 10 on level 2 leaves level {two.Level} ({Show(two.Sample(10f))}); health 100 on clear glass leaves {Show(fresh.Sample(5f))}; expected 2 unchanged and Rest.");
        }

        private static void HitAfterAHealGrowsFromTheFront(Action<bool, string> assert)
        {
            float r = VisorCrackModel.RecedeSeconds;

            // Drawing back from 3 at front 2.5, a hit to level 2: the glass still shows 2, so nothing new cracks (no clip,
            // no flash, no jump) and the front stops drawing back on 2.
            VisorCrackModel stops = AtRest(3);
            stops.OnHealth(100, 10f);
            float at = 10f + 0.5f * r;
            VisorCrackLook before = stops.Sample(at);
            VisorCrackHit hit = stops.OnHit(HealthFor(2), CauseOfDeath.Bludgeoning, at);
            VisorCrackLook after = stops.Sample(at);
            VisorCrackLook settled = stops.Sample(at + 0.5f * r + 0.01f);
            assert(hit.Rose && hit.Previous == 0 && hit.Level == 2 && hit.Sound == VisorCrackSound.None && Same(before, after)
                && Same(settled, new VisorCrackLook(2f, 0f, 1f, 0f)),
                $"VC-HEAL-HIT: a hit to 2 at front {before.Front} went {hit.Previous} -> {hit.Level} sounding {hit.Sound}, look {Show(before)} -> {Show(after)}, then {Show(settled)}; expected 0 -> 2, None, no change, then (2, 0, 1, 0).");

            // Drawing back from 3 at front 0.5, a hit to level 3: the cracks grow again from 0.5 with the hard clip and
            // the full flash, and the break overshoots again as the front passes 2.
            VisorCrackModel grows = AtRest(3);
            grows.OnHealth(100, 10f);
            float late = 10f + 2.5f * r;
            VisorCrackHit again = grows.OnHit(HealthFor(3), CauseOfDeath.Bludgeoning, late);
            VisorCrackLook rise = grows.Sample(late);
            assert(again.Rose && again.Level == 3 && again.Sound == VisorCrackSound.Hard
                && Math.Abs(rise.Front - 0.5f) <= Tolerance && rise.Flash == 1f && rise.Tip == 1f,
                $"VC-HEAL-HIT: a hit to 3 at front 0.5 sounds {again.Sound} and shows {Show(rise)}; expected Hard and (0.5, 1, 1, 1).");
            float breakAt = late + 0.5f * VisorCrackModel.GrowLevel1Seconds + VisorCrackModel.GrowLevel2Seconds;
            float waiting = grows.Sample(breakAt - 0.01f).Shard;
            float breaking = grows.Sample(breakAt + 0.01f).Shard;
            float top = grows.Sample(breakAt + VisorCrackModel.GrowBreakSeconds + 0.01f).Front;
            assert(waiting == 1f && breaking > 1.8f && top == 3f,
                $"VC-HEAL-HIT: shard {waiting} and {breaking} either side of the front passing 2, front {top} after the break run; expected 1, above 1.8, and 3.");

            // Drawing back from 2 at front 0.5, a hit to level 1: a small rise, the light clip.
            VisorCrackModel small = AtRest(2);
            small.OnHealth(100, 10f);
            float hitAt = 10f + 1.5f * r;
            VisorCrackHit light = small.OnHit(HealthFor(1), CauseOfDeath.Bludgeoning, hitAt);
            float flash = small.Sample(hitAt).Flash;
            assert(light.Sound == VisorCrackSound.Light && flash == VisorCrackModel.FlashSmall,
                $"VC-HEAL-HIT: a hit to 1 at front 0.5 sounds {light.Sound} with flash {flash}; expected Light and {VisorCrackModel.FlashSmall}.");
        }

        private static void HealMidRiseTurnsTheFront(Action<bool, string> assert)
        {
            float r = VisorCrackModel.RecedeSeconds;

            // 0 -> 3 at 10 s, healed to level 1 at front 1.5 (10.75 s): the front turns there with no jump, its tip goes
            // dark, the break never comes and it rests on 1.
            VisorCrackModel back = AtRest(0);
            back.OnHit(HealthFor(3), CauseOfDeath.Bludgeoning, 10f);
            float turn = back.Sample(10.75f).Front;
            back.OnHealth(HealthFor(1), 10.75f);
            float turned = back.Sample(10.75f).Front;
            float dark = back.Sample(10.75f + VisorCrackModel.TipFadeSeconds + 0.01f).Tip;
            float shard = back.Sample(11.1f).Shard;
            float rest = back.Sample(10.75f + 0.5f * r + 0.01f).Front;
            assert(Math.Abs(turn - 1.5f) <= Tolerance && turned == turn && dark == 0f && shard == 1f && rest == 1f,
                $"VC-HEAL-MIDRUN: front {turn} -> {turned} at the heal, tip {dark} after the fade, shard {shard} at 11.1, front {rest} at the end; expected 1.5 both, 0, 1 and 1.");

            // The same rise healed to level 2 at front 1.5: the front grows on to 2 (reached at 11.05 s) and stops there,
            // the tip lit until then, and the break never comes.
            VisorCrackModel onward = AtRest(0);
            onward.OnHit(HealthFor(3), CauseOfDeath.Bludgeoning, 10f);
            onward.OnHealth(HealthFor(2), 10.75f);
            float lit = onward.Sample(11f).Tip;
            float justBefore = onward.Sample(11.04f).Front;
            VisorCrackLook stopped = onward.Sample(11.06f);
            assert(lit == 1f && justBefore < 2f && justBefore > 1.95f && stopped.Front == 2f && stopped.Shard == 1f,
                $"VC-HEAL-MIDRUN: healed to 2 at front 1.5: tip {lit} at 11, front {justBefore} at 11.04, then {Show(stopped)} at 11.06; expected 1, just under 2, then front 2 with shard 1.");
        }

        /// <summary>A model at rest on <paramref name="level"/>: one rise at 0 s, long finished by 10 s.</summary>
        private static VisorCrackModel AtRest(int level)
        {
            var model = new VisorCrackModel();
            if (level > 0)
                model.OnHit(HealthFor(level), CauseOfDeath.Bludgeoning, 0f);
            return model;
        }

        /// <summary>A health inside crack level 1, 2 or 3.</summary>
        private static int HealthFor(int level) => level >= 3 ? 15 : level == 2 ? 40 : 70;

        private static bool Same(VisorCrackLook a, VisorCrackLook b) =>
            a.Front == b.Front && a.Flash == b.Flash && a.Shard == b.Shard && a.Tip == b.Tip;

        private static string Show(VisorCrackLook look) => $"({look.Front}, {look.Flash}, {look.Shard}, {look.Tip})";
    }
}
