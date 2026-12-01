using System;
using UnityEngine;
using Y4NGZCompany.ShipSystems.Turret;

namespace Y4NGZCompany.Tests.ShipTurretRegression
{
    // #1560 S7: rows R1-R18, the host's claim / aim / shot rules in ShipTurretAuthority; #1760 W14-D rows R3-R7, the
    // two wall guns behind one lease: the selected gun, per-gun aim, clamps, cooldowns and muzzles.
    internal static class AuthorityChecks
    {
        private const ulong Operator = 7;
        private const ulong Other = 8;
        private const float Now = 50f;
        private const TurretSide Port = TurretSide.Port;
        private const TurretSide Starboard = TurretSide.Starboard;
        private const TurretSide NoGun = (TurretSide)2;

        private static TurretShipFacts Ship() => new TurretShipFacts
        {
            Level = 1, Spawned = true, PowerOnline = true, Emergency = false, InShipPhase = false,
        };

        private static TurretSenderFacts Who(float distance = 1f) => new TurretSenderFacts
        {
            Alive = true, HasConsole = true, ConsoleDistance = distance,
        };

        private static TurretSettings Settings() => new TurretSettings { CooldownSeconds = 4f, ReachMetres = 1.5f };

        private static ShipTurretAuthority Claimed(ulong sender = Operator, TurretSide side = Port)
        {
            var authority = new ShipTurretAuthority();
            TurretClaimReason reason = authority.TryClaim(sender, Ship(), Who(), Settings().ReachMetres, side);
            Check.Equal(TurretClaimReason.Accepted, reason, "setup: a valid claim must be accepted");
            return authority;
        }

        // A shot from the selected gun that must be refused for exactly `expected`: no ray requested, neither gun's
        // cooldown consumed, whatever the previous NextShotAt was.
        private static void AssertShotRefused(
            ShipTurretAuthority authority, ulong sender, TurretShipFacts ship, TurretSenderFacts who,
            ShipTurretShotReason expected, string label)
        {
            var muzzle = new FakeMuzzle();
            float portBefore = authority.NextShotAt(Port);
            float starboardBefore = authority.NextShotAt(Starboard);
            TurretShotOutcome outcome = authority.TryShoot(sender, authority.SelectedSide, 0f, 0f, ship, who, Settings(), Now, muzzle);
            Check.Equal(expected, outcome.Reason, label + ": shot refusal reason");
            Check.That(muzzle.Calls == 0, label + ": a refused shot must never ask the muzzle for a ray");
            Check.Equal(portBefore, authority.NextShotAt(Port), label + ": a refused shot must leave the port NextShotAt unchanged");
            Check.Equal(starboardBefore, authority.NextShotAt(Starboard), label + ": a refused shot must leave the starboard NextShotAt unchanged");
        }

        internal static void ClaimAccepted()
        {
            var authority = new ShipTurretAuthority();
            Check.Equal(ShipTurretAuthority.NoOperator, authority.OperatorClientId, "a fresh turret has no operator");
            TurretClaimReason reason = authority.TryClaim(Operator, Ship(), Who(), Settings().ReachMetres, Port);
            Check.Equal(TurretClaimReason.Accepted, reason, "an alive, in-reach sender with a console must be accepted at level 1 on a spawned turret");
            Check.Equal(Operator, authority.OperatorClientId, "an accepted claim must make the sender the operator");
        }

        internal static void SecondClaimantOccupied()
        {
            ShipTurretAuthority authority = Claimed(Operator);
            TurretClaimReason reason = authority.TryClaim(Other, Ship(), Who(), Settings().ReachMetres, Starboard);
            Check.Equal(TurretClaimReason.Occupied, reason, "a second claimant must be refused while an operator holds the turret");
            Check.Equal(Operator, authority.OperatorClientId, "a refused second claim must not change the operator");
            Check.Equal(Port, authority.SelectedSide, "a refused second claim must not change the selected gun");
            Check.Equal(TurretClaimReason.Accepted, authority.TryClaim(Operator, Ship(), Who(), Settings().ReachMetres, Port),
                "a re-claim by the current operator is accepted (idempotent)");
            Check.Equal(Operator, authority.OperatorClientId, "a re-claim must keep the operator");
        }

        internal static void DeadClaimantRefused()
        {
            var authority = new ShipTurretAuthority();
            TurretSenderFacts dead = Who();
            dead.Alive = false;
            Check.Equal(TurretClaimReason.OperatorDead, authority.TryClaim(Operator, Ship(), dead, Settings().ReachMetres, Port),
                "a dead claimant must be refused OperatorDead");
            Check.Equal(ShipTurretAuthority.NoOperator, authority.OperatorClientId, "a refused claim must leave the turret unclaimed");
        }

        internal static void ClaimReachBoundary()
        {
            float reach = Settings().ReachMetres;
            var beyond = new ShipTurretAuthority();
            Check.Equal(TurretClaimReason.OutOfReach, beyond.TryClaim(Operator, Ship(), Who(reach + 0.01f), reach, Port),
                "a claimant just beyond the reach distance must be refused OutOfReach");
            Check.Equal(ShipTurretAuthority.NoOperator, beyond.OperatorClientId, "an out-of-reach claim must leave the turret unclaimed");

            var exactly = new ShipTurretAuthority();
            Check.Equal(TurretClaimReason.Accepted, exactly.TryClaim(Operator, Ship(), Who(reach), reach, Port),
                "a claimant exactly at the reach distance must be accepted");
            Check.Equal(Operator, exactly.OperatorClientId, "the claimant at exactly the reach distance must become the operator");
        }

        internal static void NoConsoleRefused()
        {
            TurretSenderFacts noConsole = Who();
            noConsole.HasConsole = false;

            var unclaimed = new ShipTurretAuthority();
            Check.Equal(TurretClaimReason.NoConsole, unclaimed.TryClaim(Operator, Ship(), noConsole, Settings().ReachMetres, Port),
                "a claim with no registered console must be refused NoConsole");
            Check.Equal(ShipTurretAuthority.NoOperator, unclaimed.OperatorClientId, "a NoConsole claim must leave the turret unclaimed");

            AssertShotRefused(Claimed(), Operator, Ship(), noConsole, ShipTurretShotReason.NoConsole, "operator shot with no console");
        }

        internal static void LevelZeroRefused()
        {
            TurretShipFacts levelZero = Ship();
            levelZero.Level = 0;

            var unclaimed = new ShipTurretAuthority();
            Check.Equal(TurretClaimReason.NotUnlocked, unclaimed.TryClaim(Operator, levelZero, Who(), Settings().ReachMetres, Port),
                "a claim at level 0 must be refused NotUnlocked");
            Check.Equal(ShipTurretAuthority.NoOperator, unclaimed.OperatorClientId, "a NotUnlocked claim must leave the turret unclaimed");

            AssertShotRefused(Claimed(), Operator, levelZero, Who(), ShipTurretShotReason.NotUnlocked, "operator shot at level 0");
        }

        internal static void NonOperatorShotRefused()
        {
            ShipTurretAuthority authority = Claimed(Operator);
            Check.That(authority.TryApplyAim(Operator, Port, 20f, 5f), "setup: the operator's aim must be stored");
            var muzzle = new FakeMuzzle();
            TurretShotOutcome first = authority.TryShoot(Operator, Port, 20f, 5f, Ship(), Who(), Settings(), 100f, muzzle);
            Check.Equal(ShipTurretShotReason.Accepted, first.Reason, "setup: the operator's first shot must be accepted");
            Check.Equal(104f, authority.NextShotAt(Port), "setup: the first shot must start the 4 s cooldown");
            int callsAfterFirst = muzzle.Calls;

            TurretShotOutcome outcome = authority.TryShoot(Other, Port, -90f, -20f, Ship(), Who(), Settings(), 110f, muzzle);
            Check.Equal(ShipTurretShotReason.NotOperator, outcome.Reason, "a non-operator's shot must be refused NotOperator");
            Check.Equal(104f, authority.NextShotAt(Port), "a non-operator's shot must leave NextShotAt unchanged");
            Check.Equal(callsAfterFirst, muzzle.Calls, "a non-operator's shot must never ask the muzzle for a ray");
            Check.Equal(20f, authority.Yaw(Port), "a non-operator's aim hint must not move the stored yaw");
            Check.Equal(5f, authority.Pitch(Port), "a non-operator's aim hint must not move the stored pitch");
            Check.Equal(Operator, authority.OperatorClientId, "a non-operator's shot must not change the operator");

            var unclaimed = new ShipTurretAuthority();
            var idle = new FakeMuzzle();
            Check.Equal(ShipTurretShotReason.NotOperator,
                unclaimed.TryShoot(Operator, Port, 0f, 0f, Ship(), Who(), Settings(), Now, idle).Reason,
                "a shot with no operator at all must be refused NotOperator");
            Check.That(idle.Calls == 0, "a shot with no operator must never ask the muzzle for a ray");
        }

        internal static void OperatorBeyondReachRefused()
        {
            AssertShotRefused(Claimed(), Operator, Ship(), Who(Settings().ReachMetres + 0.5f),
                ShipTurretShotReason.OutOfReach, "operator beyond reach");
        }

        internal static void DeadOperatorShotRefused()
        {
            TurretSenderFacts dead = Who();
            dead.Alive = false;
            AssertShotRefused(Claimed(), Operator, Ship(), dead, ShipTurretShotReason.OperatorDead, "dead operator");
        }

        internal static void ShotInOrbitRefused()
        {
            TurretShipFacts orbit = Ship();
            orbit.InShipPhase = true;
            AssertShotRefused(Claimed(), Operator, orbit, Who(), ShipTurretShotReason.InOrbit, "shot in orbit");

            var authority = new ShipTurretAuthority();
            Check.Equal(TurretClaimReason.Accepted, authority.TryClaim(Operator, orbit, Who(), Settings().ReachMetres, Port),
                "claims are allowed in orbit; only firing is refused there");
        }

        internal static void PowerOutageRefusal()
        {
            TurretShipFacts outage = Ship();
            outage.PowerOnline = false;
            ShipTurretAuthority authority = Claimed();

            AssertShotRefused(authority, Operator, outage, Who(), ShipTurretShotReason.PowerOffline, "power offline");
            Check.Equal(Operator, authority.OperatorClientId, "a power outage must not release the operator's claim");

            var muzzle = new FakeMuzzle();
            TurretShotOutcome restored = authority.TryShoot(Operator, Port, 0f, 0f, Ship(), Who(), Settings(), Now, muzzle);
            Check.Equal(ShipTurretShotReason.Accepted, restored.Reason,
                "after power returns the next shot must be accepted at once (the outage refusal consumed no cooldown)");
            Check.Equal(Now + 4f, authority.NextShotAt(Port), "the restored-power shot must start the cooldown from its own time");

            var offlineClaim = new ShipTurretAuthority();
            Check.Equal(TurretClaimReason.Accepted, offlineClaim.TryClaim(Operator, outage, Who(), Settings().ReachMetres, Port),
                "claims are allowed with power offline; only firing is refused");
        }

        internal static void EmergencyProtocolRefused()
        {
            TurretShipFacts emergency = Ship();
            emergency.Emergency = true;
            AssertShotRefused(Claimed(), Operator, emergency, Who(), ShipTurretShotReason.EmergencyProtocol, "emergency protocol");
        }

        internal static void CooldownRefusalAndBoundary()
        {
            ShipTurretAuthority authority = Claimed();
            var muzzle = new FakeMuzzle();
            Check.Equal(ShipTurretShotReason.Accepted,
                authority.TryShoot(Operator, Port, 0f, 0f, Ship(), Who(), Settings(), 100f, muzzle).Reason,
                "setup: the first shot must be accepted");
            Check.Equal(104f, authority.NextShotAt(Port), "setup: NextShotAt must be 104 after a shot at 100 with a 4 s cooldown");
            int calls = muzzle.Calls;

            TurretShotOutcome cooling = authority.TryShoot(Operator, Port, 0f, 0f, Ship(), Who(), Settings(), 103.5f, muzzle);
            Check.Equal(ShipTurretShotReason.CoolingDown, cooling.Reason, "a shot inside the cooldown must be refused CoolingDown");
            Check.Equal(104f, authority.NextShotAt(Port), "a CoolingDown refusal must leave NextShotAt unchanged");
            Check.Equal(calls, muzzle.Calls, "a CoolingDown refusal must never ask the muzzle for a ray");

            TurretShotOutcome onTime = authority.TryShoot(Operator, Port, 0f, 0f, Ship(), Who(), Settings(), 104f, muzzle);
            Check.Equal(ShipTurretShotReason.Accepted, onTime.Reason, "a shot at exactly NextShotAt must be accepted");
            Check.Equal(108f, authority.NextShotAt(Port), "the boundary shot must start a fresh cooldown");
        }

        internal static void AcceptedShotStartsCooldown()
        {
            ShipTurretAuthority authority = Claimed();
            TurretShotOutcome outcome = authority.TryShoot(Operator, Port, 0f, 0f, Ship(), Who(), Settings(), 10.5f, new FakeMuzzle());
            Check.Equal(ShipTurretShotReason.Accepted, outcome.Reason, "an operator shot with every gate open must be accepted");
            Check.Equal(14.5f, authority.NextShotAt(Port), "an accepted shot must set NextShotAt to now + CooldownSeconds");
            Check.Equal(4f, authority.CooldownRemaining(Port, 10.5f), "the cooldown remaining right after a shot must be the full cooldown");
            Check.Equal(0f, authority.CooldownRemaining(Port, 20f), "the cooldown remaining after it ends must be zero");
        }

        internal static void RayFromAuthoritativeAim()
        {
            ShipTurretAuthority authority = Claimed();
            var muzzle = new FakeMuzzle();
            TurretShotOutcome outcome = authority.TryShoot(Operator, Port, 30f, 80f, Ship(), Who(), Settings(), Now, muzzle);
            Check.Equal(ShipTurretShotReason.Accepted, outcome.Reason, "setup: the operator's shot must be accepted");
            Check.Equal(1, muzzle.Calls, "an accepted shot must ask the muzzle for exactly one ray");
            Check.Equal(Port, muzzle.LastSide, "the muzzle must be asked for the shooting gun");
            Check.Equal(30f, muzzle.LastYaw, "the muzzle must be asked at the stored yaw");
            Check.Equal(25f, muzzle.LastPitch, "the muzzle must be asked at the stored, clamped pitch (hint 80 -> 25), never the raw hint");
            Check.Equal(30f, authority.Yaw(Port), "the shot's aim hint must be stored as the authoritative yaw");
            Check.Equal(25f, authority.Pitch(Port), "the shot's aim hint must be stored clamped as the authoritative pitch");
            Check.That(outcome.Origin == FakeMuzzle.Origin(Port), "the outcome origin must be exactly the muzzle's origin, got " + outcome.Origin);
            Check.That(outcome.Direction == FakeMuzzle.Direction(Port), "the outcome direction must be exactly the muzzle's direction, got " + outcome.Direction);
        }

        internal static void AimRules()
        {
            var unclaimed = new ShipTurretAuthority();
            Check.That(!unclaimed.TryApplyAim(Operator, Port, 10f, 10f), "aim with no operator must be ignored");

            ShipTurretAuthority authority = Claimed(Operator);
            Check.That(!authority.TryApplyAim(Other, Port, 10f, 10f), "a non-operator's aim must be ignored");
            Check.That(authority.Yaw(Port) == 0f && authority.Pitch(Port) == 0f, "a non-operator's aim must not move the stored aim");

            Check.That(authority.TryApplyAim(Operator, Port, 0f, 30f), "an operator's aim must be stored");
            Check.Equal(25f, authority.Pitch(Port), "pitch above the limit must clamp to +25");
            Check.That(authority.TryApplyAim(Operator, Port, 0f, -60f), "an operator's aim must be stored");
            Check.Equal(-46f, authority.Pitch(Port), "pitch below the limit must clamp to -46");
            Check.That(authority.TryApplyAim(Operator, Port, 0f, 25f), "an operator's aim must be stored");
            Check.Equal(25f, authority.Pitch(Port), "pitch exactly at the upper limit must stay");
            Check.That(authority.TryApplyAim(Operator, Port, 0f, -46f), "an operator's aim must be stored");
            Check.Equal(-46f, authority.Pitch(Port), "pitch exactly at the lower limit must stay");
            Check.That(authority.TryApplyAim(Operator, Port, 0f, -45f), "an operator's aim must be stored");
            Check.Equal(-45f, authority.Pitch(Port), "pitch just above the lower limit must pass through");
            Check.That(authority.TryApplyAim(Operator, Port, 0f, 10f), "an operator's aim must be stored");
            Check.Equal(10f, authority.Pitch(Port), "pitch inside the limits must pass through");

            Check.That(authority.TryApplyAim(Operator, Port, 30f, 10f), "setup: a valid aim must be stored");
            foreach ((float yaw, float pitch, string what) in new[]
            {
                (float.NaN, 5f, "NaN yaw"),
                (5f, float.NaN, "NaN pitch"),
                (float.PositiveInfinity, 5f, "+Infinity yaw"),
                (5f, float.NegativeInfinity, "-Infinity pitch"),
            })
            {
                Check.That(!authority.TryApplyAim(Operator, Port, yaw, pitch), what + " must be rejected");
                Check.That(authority.Yaw(Port) == 30f && authority.Pitch(Port) == 10f, what + " must leave the stored aim unchanged");
            }
        }

        internal static void ReleaseRules()
        {
            var unclaimed = new ShipTurretAuthority();
            Check.That(!unclaimed.TryRelease(Operator), "a release with no operator must be false");
            Check.That(!unclaimed.ForceRelease(), "a force release with no operator must be false");

            ShipTurretAuthority authority = Claimed(Operator);
            Check.That(!authority.TryRelease(Other), "a non-operator's release must be false");
            Check.Equal(Operator, authority.OperatorClientId, "a non-operator's release must change nothing");

            Check.That(authority.TryRelease(Operator), "the operator's release must be true");
            Check.Equal(ShipTurretAuthority.NoOperator, authority.OperatorClientId, "the operator's release must clear the operator");
            Check.Equal(TurretClaimReason.Accepted, authority.TryClaim(Other, Ship(), Who(), Settings().ReachMetres, Port),
                "after a release another player must be able to claim");

            Check.That(authority.ForceRelease(), "a force release must return true when someone was released");
            Check.Equal(ShipTurretAuthority.NoOperator, authority.OperatorClientId, "a force release must clear the operator");
            Check.That(!authority.ForceRelease(), "a second force release must return false");
        }

        internal static void OperatorAutoReleaseRule()
        {
            float reach = Settings().ReachMetres;
            float slack = ShipTurretAuthority.ReleaseSlackMetres;
            Check.That(!ShipTurretAuthority.ShouldRelease(Who(reach), reach),
                "an alive operator at the reach distance with a console must not be auto-released");
            Check.That(!ShipTurretAuthority.ShouldRelease(Who(reach + slack), reach),
                "an operator exactly at reach + slack must not be auto-released (boundary)");
            Check.That(ShipTurretAuthority.ShouldRelease(Who(reach + slack + 0.01f), reach),
                "an operator just beyond reach + slack must be auto-released");

            TurretSenderFacts dead = Who();
            dead.Alive = false;
            Check.That(ShipTurretAuthority.ShouldRelease(dead, reach), "a dead operator must be auto-released");

            TurretSenderFacts noConsole = Who();
            noConsole.HasConsole = false;
            Check.That(ShipTurretAuthority.ShouldRelease(noConsole, reach), "an operator with no console must be auto-released");
        }

        internal static void MuzzleUnavailable()
        {
            ShipTurretAuthority authority = Claimed();
            var muzzle = new FakeMuzzle { Available = false };
            float before = authority.NextShotAt(Port);
            TurretShotOutcome outcome = authority.TryShoot(Operator, Port, 0f, 0f, Ship(), Who(), Settings(), Now, muzzle);
            Check.Equal(ShipTurretShotReason.NotSpawned, outcome.Reason, "an unavailable muzzle must refuse the shot NotSpawned");
            Check.Equal(before, authority.NextShotAt(Port), "an unavailable muzzle must leave the cooldown untouched");

            muzzle.Available = true;
            Check.Equal(ShipTurretShotReason.Accepted,
                authority.TryShoot(Operator, Port, 0f, 0f, Ship(), Who(), Settings(), Now, muzzle).Reason,
                "once the muzzle is back the same shot must be accepted at once");
        }

        // #1760 W14-D R3: a claim names its first gun; afterwards only the lease holder switches guns.
        internal static void ClaimSelectsAndOnlyTheLeaseHolderSelects()
        {
            ShipTurretAuthority authority = Claimed(Operator, Starboard);
            Check.Equal(Starboard, authority.SelectedSide, "a claim for starboard must select starboard");

            var invalid = new ShipTurretAuthority();
            Check.Equal(TurretClaimReason.InvalidSide, invalid.TryClaim(Operator, Ship(), Who(), Settings().ReachMetres, NoGun),
                "a claim naming no gun must be refused InvalidSide");
            Check.Equal(ShipTurretAuthority.NoOperator, invalid.OperatorClientId, "an InvalidSide claim must leave the turret unclaimed");
            Check.Equal(Port, invalid.SelectedSide, "an InvalidSide claim must leave the selection at Port");

            Check.That(!authority.TrySelect(Other, Port), "a non-operator must not switch guns");
            Check.Equal(Starboard, authority.SelectedSide, "a refused select must keep the selection");
            Check.That(!authority.TrySelect(Operator, NoGun), "the operator must not select a side that names no gun");
            Check.Equal(Starboard, authority.SelectedSide, "an invalid select must keep the selection");
            Check.That(authority.TrySelect(Operator, Port), "the operator must be able to switch to port");
            Check.Equal(Port, authority.SelectedSide, "the operator's select must change the selection");
            Check.That(authority.TrySelect(Operator, Port), "re-selecting the selected gun is accepted");

            var unclaimed = new ShipTurretAuthority();
            Check.That(!unclaimed.TrySelect(Operator, Starboard), "nobody selects while the turret is unclaimed");
            Check.Equal(Port, unclaimed.SelectedSide, "an unclaimed turret keeps Port selected");
        }

        // #1760 W14-D R4: the operator aims and fires only the selected gun; the other gun and undefined sides are refused.
        internal static void AimAndShotsOnlyForTheSelectedGun()
        {
            ShipTurretAuthority authority = Claimed(Operator, Starboard);
            Check.That(authority.TryApplyAim(Operator, Starboard, 40f, 10f), "setup: the selected gun's aim must be stored");

            Check.That(!authority.TryApplyAim(Operator, Port, 30f, 5f), "aim for the unselected gun must be refused");
            Check.That(authority.Yaw(Port) == 0f && authority.Pitch(Port) == 0f, "a refused aim must not move the unselected gun");
            Check.That(authority.Yaw(Starboard) == 40f && authority.Pitch(Starboard) == 10f, "a refused aim must not move the selected gun");
            Check.That(!authority.TryApplyAim(Operator, NoGun, 30f, 5f), "aim for a side that names no gun must be refused");
            Check.Equal(0f, authority.Yaw(NoGun), "an undefined side reads yaw 0");

            foreach (TurretSide side in new[] { Port, NoGun, (TurretSide)255 })
            {
                var muzzle = new FakeMuzzle();
                TurretShotOutcome outcome = authority.TryShoot(Operator, side, 0f, 0f, Ship(), Who(), Settings(), Now, muzzle);
                string label = "a shot from side " + (byte)side + " while starboard is selected";
                Check.Equal(ShipTurretShotReason.SideNotSelected, outcome.Reason, label + " must be refused SideNotSelected");
                Check.Equal(0, muzzle.Calls, label + " must never ask the muzzle for a ray");
                Check.Equal(0f, authority.NextShotAt(Port), label + " must leave the port cooldown");
                Check.Equal(0f, authority.NextShotAt(Starboard), label + " must leave the starboard cooldown");
            }

            Check.That(authority.Yaw(Starboard) == 40f && authority.Pitch(Starboard) == 10f,
                "the refused shots' hints must not move the selected gun");
        }

        // #1760 W14-D R5: each gun has its own cooldown and its own muzzle.
        internal static void CooldownsAndMuzzlesArePerGun()
        {
            ShipTurretAuthority authority = Claimed(Operator, Port);
            var muzzle = new FakeMuzzle();
            Check.Equal(ShipTurretShotReason.Accepted,
                authority.TryShoot(Operator, Port, -20f, 5f, Ship(), Who(), Settings(), 100f, muzzle).Reason,
                "setup: the port shot must be accepted");
            Check.Equal(4f, authority.CooldownRemaining(Port, 100f), "the port shot must start the port cooldown");
            Check.Equal(0f, authority.CooldownRemaining(Starboard, 100f), "the port shot must leave starboard ready");

            Check.That(authority.TrySelect(Operator, Starboard), "setup: the operator switches to starboard");
            TurretShotOutcome starboardShot = authority.TryShoot(Operator, Starboard, 60f, -10f, Ship(), Who(), Settings(), 101f, muzzle);
            Check.Equal(ShipTurretShotReason.Accepted, starboardShot.Reason, "starboard must fire while port is still cooling");
            Check.Equal(Starboard, muzzle.LastSide, "the starboard shot must ask the starboard muzzle");
            Check.Equal(60f, muzzle.LastYaw, "the starboard muzzle must be asked at starboard's stored yaw");
            Check.Equal(-10f, muzzle.LastPitch, "the starboard muzzle must be asked at starboard's stored pitch");
            Check.That(starboardShot.Origin == FakeMuzzle.Origin(Starboard), "the starboard ray must start at the starboard muzzle, got " + starboardShot.Origin);
            Check.That(starboardShot.Direction == FakeMuzzle.Direction(Starboard), "the starboard ray must point along the starboard muzzle, got " + starboardShot.Direction);
            Check.Equal(105f, authority.NextShotAt(Starboard), "the starboard shot must start its own cooldown");
            Check.Equal(104f, authority.NextShotAt(Port), "the starboard shot must leave the port cooldown");
            Check.Equal(-20f, authority.Yaw(Port), "the starboard shot must leave the port aim");

            Check.That(authority.TrySelect(Operator, Port), "setup: the operator switches back to port");
            Check.Equal(ShipTurretShotReason.CoolingDown,
                authority.TryShoot(Operator, Port, 0f, 0f, Ship(), Who(), Settings(), 103f, muzzle).Reason,
                "port must still be cooling down after the switch");
        }

        // #1760 W14-D R6: a release keeps the selection for the next claim to replace; a reset selects Port and clears both guns.
        internal static void ReleaseKeepsSelectionResetSelectsPort()
        {
            ShipTurretAuthority authority = Claimed(Operator, Starboard);
            Check.That(authority.TryApplyAim(Operator, Starboard, 50f, 12f), "setup: starboard aim stored");
            Check.Equal(ShipTurretShotReason.Accepted,
                authority.TryShoot(Operator, Starboard, 50f, 12f, Ship(), Who(), Settings(), 100f, new FakeMuzzle()).Reason,
                "setup: starboard shot accepted");
            Check.That(authority.TryRelease(Operator), "setup: the operator releases");
            Check.Equal(Starboard, authority.SelectedSide, "a release must keep the selected gun");
            Check.Equal(50f, authority.Yaw(Starboard), "a release must keep the gun's aim");
            Check.Equal(104f, authority.NextShotAt(Starboard), "a release must keep the gun's cooldown");

            Check.Equal(TurretClaimReason.Accepted, authority.TryClaim(Other, Ship(), Who(), Settings().ReachMetres, Port),
                "another player claims port");
            Check.Equal(Port, authority.SelectedSide, "the next claim must replace the kept selection");

            Check.That(authority.TrySelect(Other, Starboard), "setup: starboard selected again");
            authority.Reset();
            Check.Equal(ShipTurretAuthority.NoOperator, authority.OperatorClientId, "a reset must clear the operator");
            Check.Equal(Port, authority.SelectedSide, "a reset must select Port");
            foreach (TurretSide side in new[] { Port, Starboard })
            {
                Check.Equal(0f, authority.Yaw(side), "a reset must zero " + side + " yaw");
                Check.Equal(0f, authority.Pitch(side), "a reset must zero " + side + " pitch");
                Check.Equal(0f, authority.NextShotAt(side), "a reset must make " + side + " ready");
            }
        }

        // #1760 W14-D R7: each wall gun's yaw clamps to its own limit with no wrap (starboard ±95, port ±90); pitch -46..+25.
        internal static void YawClampsPerGunWithoutWrap()
        {
            Check.Equal(90f, TurretWallMount.YawLimitDeg(Port), "port turns 90 either side of straight out");
            Check.Equal(95f, TurretWallMount.YawLimitDeg(Starboard), "starboard turns 95 either side of straight out");

            foreach ((TurretSide side, float limit) in new[] { (Port, 90f), (Starboard, 95f) })
            {
                ShipTurretAuthority authority = Claimed(Operator, side);
                foreach ((float sent, float stored, string what) in new[]
                {
                    (200f, limit, "200 must clamp to the limit, never wrap to -160"),
                    (-200f, -limit, "-200 must clamp to the negative limit, never wrap to 160"),
                    (limit + 0.5f, limit, "just past the limit must clamp to it"),
                    (limit, limit, "exactly the limit must stay"),
                    (-limit, -limit, "exactly the negative limit must stay"),
                    (89.5f, 89.5f, "inside the limit must pass through"),
                    (-30f, -30f, "inside the limit must pass through"),
                })
                {
                    Check.That(authority.TryApplyAim(Operator, side, sent, 0f), side + ": the operator's aim must be stored");
                    Check.Equal(stored, authority.Yaw(side), side + " yaw " + what);
                    Check.Equal(stored, TurretWallMount.ClampYaw(side, sent), side + " ClampYaw " + what);
                }

                Check.That(authority.TryApplyAim(Operator, side, 0f, 40f), side + ": aim stored");
                Check.Equal(ShipTurretAuthority.PitchMaxDeg, authority.Pitch(side), side + " pitch above +25 must clamp to +25");
                Check.That(authority.TryApplyAim(Operator, side, 0f, -80f), side + ": aim stored");
                Check.Equal(ShipTurretAuthority.PitchMinDeg, authority.Pitch(side), side + " pitch below -46 must clamp to -46");
                Check.Equal(0f, TurretWallMount.ClampYaw(side, float.NaN), side + " NaN yaw must read as straight out");
            }

            Check.Equal(-46f, ShipTurretAuthority.PitchMinDeg, "the lowest pitch is -46");
            Check.Equal(25f, ShipTurretAuthority.PitchMaxDeg, "the highest pitch is +25");
        }

        // Records every ray request; returns distinctive vectors per gun so a swapped or recomputed ray shows.
        private sealed class FakeMuzzle : ITurretMuzzle
        {
            internal bool Available = true;
            internal int Calls;
            internal TurretSide LastSide = NoGun;
            internal float LastYaw = float.NaN;
            internal float LastPitch = float.NaN;

            internal static Vector3 Origin(TurretSide side) =>
                side == Starboard ? new Vector3(0.5f, 4.8f, -9.25f) : new Vector3(7f, 3.3f, -2.125f);

            internal static Vector3 Direction(TurretSide side) =>
                side == Starboard ? new Vector3(-0.25f, 0.125f, -0.75f) : new Vector3(0.5f, -0.25f, 0.75f);

            public bool TryGetRay(TurretSide side, float yawDeg, float pitchDeg, out Vector3 origin, out Vector3 direction)
            {
                Calls++;
                LastSide = side;
                LastYaw = yawDeg;
                LastPitch = pitchDeg;
                origin = Available ? Origin(side) : default;
                direction = Available ? Direction(side) : default;
                return Available;
            }
        }
    }
}
