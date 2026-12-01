using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Power;
using static Checks;

namespace Y4NGZCompany.Tests.BatterySabotageRegression
{
    internal static partial class Program
    {
        private static void RunNoiseRows()
        {
            Run("N1 Hearing range", NoiseHearingRange);
            Run("N2 Reachable player exclusion", NoisePlayerExclusion);
            Run("N3 Global cooldown", NoiseCooldown);
            Run("N4 Dog and closed-ship hearing", NoiseDogHearing);
            Run("N5 Nearest eligible listener", NoiseSelection);
            Run("N6 Door arming and transitions", NoiseDoorWatch);
            Run("N7 Per-sender throttle", NoiseSenderThrottle);
            Run("[1560-B2-R15] Noise cannot target a spent battery", NoiseCannotTargetSpentBattery);
        }

        private static void NoiseCannotTargetSpentBattery()
        {
            var enemy = Spawn<MaskedPlayerEnemy>();
            var noise = new BatteryNoiseEvent { Range = 30f, Loudness = .9f };
            var listeners = new List<BatteryNoiseListener> { Listener(BatterySaboteurKind.Masked, 2f) };
            Require(BatteryNoiseTrigger.SelectTarget(listeners, in noise, 30f) == 0,
                "precondition: audible noise did not select the eligible listener");
            ShipSystemsController.Instance.BatteryBreakSpentThisRound = true;
            bool spentForced = BatterySabotageDirector.TryForceBatteryTarget(enemy);
            Require(!spentForced && !BatterySabotageDirector.IsBatteryTargetActive(enemy),
                "noise forced a target onto a spent battery");
            ShipSystemsController.Instance.BatteryBreakSpentThisRound = false;
            bool selected = BatteryNoiseTrigger.SelectTarget(listeners, in noise, 30f) == 0;
            bool freshForced = BatterySabotageDirector.TryForceBatteryTarget(enemy);
            Require(selected && freshForced && BatterySabotageDirector.IsBatteryTargetActive(enemy),
                "the same audible noise could not force a target after the round latch cleared");
        }

        private static BatteryNoiseListener Listener(BatterySaboteurKind kind, float distance) => new BatteryNoiseListener
        {
            Kind = kind,
            Alive = true,
            Outdoor = true,
            Distance = distance
        };

        private static void NoiseHearingRange()
        {
            var noise = new BatteryNoiseEvent { Range = 12f, Loudness = .9f };
            var listeners = new List<BatteryNoiseListener> { Listener(BatterySaboteurKind.Hawk, 29f) };
            Require(BatteryNoiseTrigger.SelectTarget(listeners, in noise, 30f) == 0,
                "hawk within configured 30 m hearing range was not selected");
            listeners[0] = Listener(BatterySaboteurKind.Hawk, 31f);
            Require(BatteryNoiseTrigger.SelectTarget(listeners, in noise, 30f) == -1,
                "hawk outside configured 30 m hearing range was selected");
        }

        private static void NoisePlayerExclusion()
        {
            var noise = new BatteryNoiseEvent { Range = 30f, Loudness = .9f };
            BatteryNoiseListener listener = Listener(BatterySaboteurKind.Hawk, 2f);
            listener.HasReachablePlayerTarget = true;
            var listeners = new List<BatteryNoiseListener> { listener };
            Require(BatteryNoiseTrigger.SelectTarget(listeners, in noise, 30f) == -1,
                "noise stole an enemy from its reachable player target");
            Require(BatteryNoiseTrigger.HasReachablePlayerTarget(BatterySaboteurKind.Dog, 2, false) &&
                BatteryNoiseTrigger.HasReachablePlayerTarget(BatterySaboteurKind.Dog, 3, false),
                "dog chase or lunge without targetPlayer was treated as calm");
            Require(!BatteryNoiseTrigger.HasReachablePlayerTarget(BatterySaboteurKind.Dog, 1, false),
                "alerted dog without a reachable player was treated as engaged");
            Require(BatteryNoiseTrigger.HasReachablePlayerTarget(BatterySaboteurKind.Hawk, 2, false) &&
                !BatteryNoiseTrigger.HasReachablePlayerTarget(BatterySaboteurKind.Hawk, 0, false),
                "hawk threat/scouting state did not gate eligibility");
            Require(BatteryNoiseTrigger.HasReachablePlayerTarget(BatterySaboteurKind.Masked, 1, true) &&
                !BatteryNoiseTrigger.HasReachablePlayerTarget(BatterySaboteurKind.Masked, 0, true),
                "Masked engagement ignored its chase state");
            Require(BatteryNoiseTrigger.HasReachablePlayerTarget(BatterySaboteurKind.Bundy, 0, true) &&
                !BatteryNoiseTrigger.HasReachablePlayerTarget(BatterySaboteurKind.Bundy, 0, false),
                "Bundy engagement ignored target reachability");
        }

        private static void NoiseCooldown()
        {
            var cooldown = new BatteryNoiseCooldown();
            cooldown.Consume(0f, 20f);
            Require(!cooldown.IsReady(19.9f), "global noise cooldown reopened before its deadline");
            Require(cooldown.IsReady(20f), "global noise cooldown did not reopen exactly at its deadline");
            cooldown.Reset();
            Require(cooldown.IsReady(0f), "round reset retained a noise cooldown deadline");
        }

        private static void NoiseDogHearing()
        {
            var noise = new BatteryNoiseEvent { Range = 12f, Loudness = .6f };
            BatteryNoiseListener dog = Listener(BatterySaboteurKind.Dog, 10f);
            Require(BatteryNoiseTrigger.CanHear(in dog, in noise, 30f), "unobstructed dog did not hear a 0.6 noise within dispatch range");
            dog.Occluded = true;
            Require(BatteryNoiseTrigger.CanHear(in dog, in noise, 30f), "occluded dog rejected loudness 0.3 after halving");
            noise.Loudness = .45f;
            Require(!BatteryNoiseTrigger.CanHear(in dog, in noise, 30f), "occluded dog heard loudness 0.225 below its 0.25 threshold");
            dog.Occluded = false;
            noise.Loudness = .6f;
            dog.Distance = 13f;
            Require(!BatteryNoiseTrigger.CanHear(in dog, in noise, 30f), "dog used configured hearing range instead of its 12 m dispatch range");
            noise.Range = 36f;
            dog.Distance = 20f;
            Require(BatteryNoiseTrigger.CanHear(in dog, in noise, 5f), "configured hearing range incorrectly capped the dog's 36 m dispatch range");

            noise.InsideClosedShip = true;
            dog.Distance = 2f;
            BatteryNoiseListener hawk = Listener(BatterySaboteurKind.Hawk, 2f);
            Require(!BatteryNoiseTrigger.CanHear(in dog, in noise, 30f) &&
                !BatteryNoiseTrigger.CanHear(in hawk, in noise, 30f), "quiet closed-ship noise escaped to an outdoor dog or hawk");
            noise.Loudness = .9f;
            noise.Range = 12f;
            dog.Distance = 5f;
            Require(BatteryNoiseTrigger.CanHear(in dog, in noise, 30f), "dog rejected loud closed-ship noise within the halved range");
            dog.Distance = 7f;
            Require(!BatteryNoiseTrigger.CanHear(in dog, in noise, 30f), "dog heard loud closed-ship noise beyond the halved range");
            hawk.Distance = 14f;
            Require(BatteryNoiseTrigger.CanHear(in hawk, in noise, 30f), "hawk rejected loud closed-ship noise within the halved configured range");
            hawk.Distance = 16f;
            Require(!BatteryNoiseTrigger.CanHear(in hawk, in noise, 30f), "hawk heard loud closed-ship noise beyond the halved configured range");
        }

        private static void NoiseSelection()
        {
            var noise = new BatteryNoiseEvent { Range = 30f, Loudness = .9f };
            var listeners = new List<BatteryNoiseListener>
            {
                Listener(BatterySaboteurKind.Masked, 12f),
                Listener(BatterySaboteurKind.Bundy, 4f)
            };
            Require(BatteryNoiseTrigger.SelectTarget(listeners, in noise, 30f) == 1,
                "noise did not choose the nearer eligible hearing listener");
            BatteryNoiseListener targeted = listeners[1];
            targeted.AlreadyTargeted = true;
            listeners[1] = targeted;
            Require(BatteryNoiseTrigger.SelectTarget(listeners, in noise, 30f) == 0,
                "already-targeted listener blocked selection of the farther eligible enemy");
            listeners.Add(Listener(BatterySaboteurKind.Mimic, .5f));
            listeners.Add(Listener(BatterySaboteurKind.None, .5f));
            BatteryNoiseListener dead = Listener(BatterySaboteurKind.Dog, .5f);
            dead.Alive = false;
            listeners.Add(dead);
            BatteryNoiseListener indoor = Listener(BatterySaboteurKind.Hawk, .5f);
            indoor.Outdoor = false;
            listeners.Add(indoor);
            Require(BatteryNoiseTrigger.SelectTarget(listeners, in noise, 30f) == 0,
                "nearest Mimic, unknown, dead or indoor listener displaced the eligible target");
            listeners.RemoveAt(0);
            Require(BatteryNoiseTrigger.SelectTarget(listeners, in noise, 30f) == -1,
                "noise selected a listener when no eligible candidate remained");
        }

        private static void NoiseDoorWatch()
        {
            var watch = new BatteryDoorNoiseWatch();
            Require(!watch.Observe(false, false, 0f) && !watch.Observe(true, false, 1f),
                "disarmed door changes emitted noise");
            watch.Reset();
            float grace = BatteryDoorNoiseWatch.ArmGraceSeconds;
            Require(!watch.Observe(false, true, 0f), "first armed door observation did not prime the baseline");
            Require(!watch.Observe(true, true, grace - 1f), "landing-grace door change emitted noise");
            Require(!watch.Observe(true, true, grace), "grace-period door change was deferred instead of becoming the baseline");
            Require(watch.Observe(false, true, grace), "post-grace door change did not emit noise at the deadline");
            Require(!watch.Observe(false, true, grace + 1f), "unchanged door state emitted duplicate noise");
            Require(watch.Observe(true, true, grace + 2f), "reverse door transition did not emit noise");
            Require(!watch.Observe(false, false, grace + 3f), "disarming door transition emitted noise");
            Require(!watch.Observe(true, true, grace + 4f), "re-armed door watch did not re-prime");
            Require(!watch.Observe(false, true, grace + 5f), "re-armed door watch skipped its new grace period");
        }

        private static void NoiseSenderThrottle()
        {
            var throttle = new BatteryNoiseSenderThrottle();
            Require(throttle.TryAccept(1, 0f, 20f), "first sender was throttled without a prior request");
            Require(!throttle.TryAccept(1, 10f, 20f), "repeat sender bypassed its cooldown");
            Require(throttle.TryAccept(2, 10f, 20f), "one sender's throttle suppressed a different sender");
            Require(throttle.TryAccept(1, 20f, 20f), "sender throttle did not reopen exactly at the deadline");
            throttle.Reset();
            Require(throttle.TryAccept(1, 21f, 20f), "round reset retained a sender throttle deadline");
        }
    }
}
