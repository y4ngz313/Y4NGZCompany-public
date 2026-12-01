using System;
using UnityEngine;
using Y4NGZCompany.Facility.Mainframe;
using Y4NGZCompany.Facility.Security;
using static SecurityTestRig;
using static Checks;

// #1741 rows F: SECURITY OFF and the shutdown's end. F1 drives the linked CctvSecurityDirector through
// the linked mainframe action server path; F2 and F3 run the linked SecurityPowerRule, the decision
// SecurityShutdownService and CctvSecurityLightPulse take from vanilla's power state. Those two owners
// are not linked: they read BreakerBox, TerminalAccessibleObject, RoundManager events and HDRP lights.
internal static class SecurityOffChecks
{
    private const ulong Owner = 1UL;
    private const ulong OwnerPlayerIndex = 4UL;

    internal static void Run()
    {
        try
        {
            CheckSecurityOffCancelsDrillOnce();
            CheckShutdownEndRestore();
            CheckPulseRestoreLights();
        }
        finally
        {
            Reset(isServer: false);
        }
    }

    // F1: SECURITY OFF is the DetectionAllowed true-to-false edge. The director cancels a running
    // lockdown drill on that edge once, not on Login and not again on later frames.
    private static void CheckSecurityOffCancelsDrillOnce()
    {
        Reset(isServer: true);
        SecurityTestContracts.RiskTier = 'D';
        MainframeSupport mainframe = SpawnMainframe(isPhysical: true, isServer: true);
        AddPlayer(Owner, OwnerPlayerIndex, new Vector3(1f, 0f, 0f));
        ArmActiveProfile();
        CctvSecurityDirector.Tick();
        Check(SecurityTripDirector.DetectionAllowed && MainframeProtocolDirector.SecurityDisableCancels == 0,
            $"F1 setup: an active profile must allow detection without a cancel: detectionAllowed={SecurityTripDirector.DetectionAllowed} " +
            $"cancels={MainframeProtocolDirector.SecurityDisableCancels}.");

        CompleteAction(mainframe, MainframeAction.Login);
        CctvSecurityDirector.Tick();
        Check(MainframeProtocolDirector.SecurityDisableCancels == 0,
            $"F1 Login leaves security on and must not cancel a drill: cancels={MainframeProtocolDirector.SecurityDisableCancels}.");

        CompleteAction(mainframe, MainframeAction.SecurityOff);
        SecurityProfile profile = CctvSecurityState.Current;
        Check(profile.SecurityOff && !SecurityTripDirector.DetectionAllowed,
            $"F1 SECURITY OFF must publish a security-off profile: securityOff={profile.SecurityOff} detectionAllowed={SecurityTripDirector.DetectionAllowed}.");

        CctvSecurityDirector.Tick();
        int afterEdge = MainframeProtocolDirector.SecurityDisableCancels;
        CctvSecurityDirector.Tick();
        int afterNext = MainframeProtocolDirector.SecurityDisableCancels;
        Check(afterEdge == 1 && afterNext == 1,
            $"F1 the first Tick after SECURITY OFF must cancel the drill exactly once and later Ticks never again: " +
            $"afterEdge={afterEdge} afterNext={afterNext}.");
        Pass("F1", "SECURITY OFF through the mainframe action cancels the lockdown drill once on the next Tick, never again");
    }

    // F2: the host restores the facility power at the shutdown's end only by vanilla's breaker rule,
    // and every peer's falling-edge door test agrees with it: a door the shutdown kept powered is
    // unpowered exactly when the power stays off.
    private static void CheckShutdownEndRestore()
    {
        // (powerCut, powerOnAtBegin, refusedPowerOn, powerOffPermanently, hasBreaker, leversSwitchedOff, restores, case)
        var cases = new (bool, bool, bool, bool, bool, int, bool, string)[]
        {
            (true, true, false, false, true, 0, true, "cut a powered facility, every lever up"),
            (true, true, false, false, true, 1, false, "cut a powered facility, a lever landed down mid-hold"),
            (true, true, false, true, true, 0, false, "cut a powered facility, apparatus pulled mid-hold"),
            (true, true, false, false, false, 0, true, "cut a powered facility, no breaker box"),
            (true, false, false, false, true, 0, false, "power already off at the begin, nothing refused"),
            (true, false, true, false, true, 0, true, "power off at the begin, the last lever landed up mid-hold"),
            (true, false, true, false, true, 2, false, "a refused power-on, then a lever down again"),
            (true, false, true, true, true, 0, false, "a refused power-on, then the apparatus pulled"),
            (false, true, false, false, true, 0, false, "ended before the cut: the power never went off"),
            (false, false, true, false, true, 0, true, "ended before the cut, a refused power-on with every lever up"),
        };
        foreach ((bool cut, bool onAtBegin, bool refused, bool permanent, bool breaker, int levers, bool expected, string what) in cases)
        {
            bool restores = SecurityPowerRule.RestoresAtEnd(cut, onAtBegin, refused, permanent, breaker, levers);
            Check(restores == expected,
                $"F2 {what}: the power restore must be {expected}: restores={restores}.");
        }

        // The doors: a powered door is one the shutdown cut while the power was on. Unpowered at the
        // falling edge (HeldOffByVanilla) must be exactly "no restore", whatever was refused.
        foreach (bool permanent in new[] { false, true })
        foreach (bool breaker in new[] { false, true })
        foreach (int levers in new[] { 0, 1, 3 })
        foreach (bool refused in new[] { false, true })
        {
            bool unpowered = SecurityPowerRule.HeldOffByVanilla(permanent, breaker, levers);
            bool restores = SecurityPowerRule.RestoresAtEnd(true, true, refused, permanent, breaker, levers);
            Check(unpowered == !restores,
                $"F2 doors must be unpowered exactly when the power stays off: permanent={permanent} breaker={breaker} " +
                $"levers={levers} refused={refused} unpowered={unpowered} restores={restores}.");
        }
        Pass("F2", "the shutdown end restores power only with every lever up and the apparatus in, also after a refused lever power-on; doors unpower exactly when it stays off");
    }

    // F3: a siren pulse's restore relights the facility only when the power is on or the host's
    // shutdown restore is on its way; otherwise its lights stay parked for vanilla's power-on.
    private static void CheckPulseRestoreLights()
    {
        // (powerOffPermanently, hasBreaker, leversSwitchedOff, facilityPowerOn, restorePending, staysOff, case)
        var cases = new (bool, bool, int, bool, bool, bool, string)[]
        {
            (false, true, 0, true, false, false, "power on, every lever up"),
            (false, false, 0, true, false, false, "power on, no breaker box"),
            (true, true, 0, false, false, true, "apparatus pulled"),
            (false, true, 1, false, false, true, "a breaker lever down"),
            (false, true, 0, false, false, true, "a client after SECURITY OFF, before the host's power-on arrives"),
            (false, true, 0, false, true, false, "the host after SECURITY OFF with its restore pending"),
            (false, true, 1, false, true, true, "a restore pending but a lever down"),
        };
        foreach ((bool permanent, bool breaker, int levers, bool powerOn, bool pending, bool expected, string what) in cases)
        {
            bool staysOff = SecurityPowerRule.LightsStayOff(permanent, breaker, levers, powerOn, pending);
            Check(staysOff == expected,
                $"F3 {what}: the pulse restore must {(expected ? "park the lights" : "relight")}: staysOff={staysOff}.");
        }
        Pass("F3", "a siren pulse restore relights only with the power on or the host's restore pending; apparatus out, a lever down or a dark client keeps the lights parked");
    }

    // Begin and answer one action as the owner through the host RPCs, as MainframeActionChecks does.
    private static void CompleteAction(MainframeSupport mainframe, MainframeAction kind)
    {
        uint token = 0u;
        int seed = 0;
        MainframeActionDifficulty difficulty = MainframeActionDifficulty.Easy;
        bool? success = null;
        string text = string.Empty;
        Action<MainframeAction, uint, int, MainframeActionDifficulty> began = (k, t, s, d) => { token = t; seed = s; difficulty = d; };
        Action<MainframeAction, uint, bool, string> completed = (k, t, ok, result) => { success = ok; text = result; };
        mainframe.ActionBegan += began;
        mainframe.ActionCompleted += completed;
        try
        {
            MainframeActionChecks.Begin(mainframe, kind, Owner);
            Check(token != 0u && success == null, $"F1 setup: BeginAction({kind}) must open a session: refused='{text}'.");
            MainframePasswordBoard board = MainframePasswordBoard.Generate(seed, difficulty);
            MainframeActionChecks.Submit(mainframe, kind, token, board.Answer, Owner);
            Check(success == true, $"F1 setup: {kind} must complete with its answer: success={success} text='{text}'.");
        }
        finally
        {
            mainframe.ActionBegan -= began;
            mainframe.ActionCompleted -= completed;
        }
    }

    private static void Pass(string row, string text) => Console.WriteLine($"PASS {row} {text}");
}
