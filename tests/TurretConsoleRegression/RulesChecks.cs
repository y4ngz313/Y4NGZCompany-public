using System;
using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Turret;

namespace Y4NGZCompany.Tests.TurretConsoleRegression
{
    // #1560 S7a2 R1-R12 (R4 and R9 retired by U1, R6 by #1760 S8), U1 R5 and #1760 W14-D R1, R4, R7: the console's pure
    // rules. #1760 S8 R4 (endless yaw) retired by W14-D: each wall gun stops at its own yaw limit.
    internal static class RulesChecks
    {
        // The yaw stops and the plain pitch range: Vanilla raises no pitch floor.
        private const ShipLayoutType Vanilla = ShipLayoutType.Vanilla;

        internal static readonly (string Id, string Name, Action Body)[] Rows =
        {
            ("1560-S7a2-R1", "HoverTextPerBlock", HoverTextPerBlock),
            ("1560-S7a2-R2", "BlockPrecedence", BlockPrecedence),
            ("1560-S7a2-R3", "LedMapping", LedMapping),
            ("1560-U1-R5", "SightModePrecedence", SightModePrecedence),
            ("1560-S7a2-R5", "LookScaling", LookScaling),
            ("1760-W14D-R1", "ArrowKeysCycleThroughTheGuns", ArrowKeysCycleThroughTheGuns),
            ("1760-W14D-R4", "LookStopsAtEachGunsYawLimit", LookStopsAtEachGunsYawLimit),
            ("1560-S7a2-R7", "PitchClamp", PitchClamp),
            ("1560-S7a2-R8", "StatusKey", StatusKey),
            ("1560-S7a2-R10", "FireButtonAndGripRecoilCurves", FireButtonAndGripRecoil),
            ("1560-S7a2-R11", "Ease", Ease),
            ("1560-S7a2-R12", "ShotRefusalText", ShotRefusalText),
            ("1760-W14D-R7", "ShotRefusalNamesTheUnselectedGun", ShotRefusalNamesTheUnselectedGun),
        };

        private static void HoverTextPerBlock()
        {
            var hoverTexts = new HashSet<string>();
            foreach (TurretConsoleBlock block in Enum.GetValues(typeof(TurretConsoleBlock)))
            {
                string text = TurretConsoleRules.HoverText(block);
                Check.That(!string.IsNullOrEmpty(text), "hover text: non-empty for " + block);
                Check.That(hoverTexts.Add(text), "hover text: " + block + " repeats another block's text");
                Check.Equal(block == TurretConsoleBlock.None, TurretConsoleRules.CanOperate(block), "CanOperate is true only for None: " + block);
                if (block == TurretConsoleBlock.None)
                    continue;
                Check.Equal(text, TurretConsoleRules.RefusalText(block), "refusal text: a block reuses its hover text: " + block);
                Check.That(TurretConsoleRules.RefusalText(TurretConsoleBlock.None) != text, "refusal text: with no explaining state it differs from the " + block + " text");
            }

            Check.Equal(TurretConsoleRules.OperateLabel, TurretConsoleRules.HoverText(TurretConsoleBlock.None), "hover text: an operable console names the operation without a key");
            Check.That(!TurretConsoleRules.HoverText(TurretConsoleBlock.None).Contains("[LMB]"), "hover text: no block ships vanilla's [LMB] placeholder");
            Check.That(!string.IsNullOrEmpty(TurretConsoleRules.RefusalText(TurretConsoleBlock.None)), "refusal text: non-empty when nothing explains the refusal");
        }

        private static void BlockPrecedence()
        {
            // resolve(unlocked, spawned, powerOnline, emergency, inOrbit, otherOperator)
            Check.Equal(TurretConsoleBlock.None, TurretConsoleRules.ResolveBlock(true, true, true, false, false, false), "precedence: all clear is None");

            // Every blocker at once resolves to the head of the chain; peeling blockers off one by one
            // walks down it: NotInstalled > InUse > InOrbit > NoPower > Emergency > Offline.
            Check.Equal(TurretConsoleBlock.NotInstalled, TurretConsoleRules.ResolveBlock(false, false, false, true, true, true), "precedence: not unlocked beats everything");
            Check.Equal(TurretConsoleBlock.InUse, TurretConsoleRules.ResolveBlock(true, false, false, true, true, true), "precedence: other operator beats orbit/power/emergency/offline");
            Check.Equal(TurretConsoleBlock.InOrbit, TurretConsoleRules.ResolveBlock(true, false, false, true, true, false), "precedence: orbit beats power/emergency/offline");
            Check.Equal(TurretConsoleBlock.NoPower, TurretConsoleRules.ResolveBlock(true, false, false, true, false, false), "precedence: no power beats emergency/offline");
            Check.Equal(TurretConsoleBlock.Emergency, TurretConsoleRules.ResolveBlock(true, false, true, true, false, false), "precedence: emergency beats offline");
            Check.Equal(TurretConsoleBlock.Offline, TurretConsoleRules.ResolveBlock(true, false, true, false, false, false), "precedence: not spawned alone is Offline");

            // Each single blocker on its own.
            Check.Equal(TurretConsoleBlock.NotInstalled, TurretConsoleRules.ResolveBlock(false, true, true, false, false, false), "single blocker: not unlocked");
            Check.Equal(TurretConsoleBlock.InUse, TurretConsoleRules.ResolveBlock(true, true, true, false, false, true), "single blocker: other operator");
            Check.Equal(TurretConsoleBlock.InOrbit, TurretConsoleRules.ResolveBlock(true, true, true, false, true, false), "single blocker: orbit");
            Check.Equal(TurretConsoleBlock.NoPower, TurretConsoleRules.ResolveBlock(true, true, false, false, false, false), "single blocker: power offline");
            Check.Equal(TurretConsoleBlock.Emergency, TurretConsoleRules.ResolveBlock(true, true, true, true, false, false), "single blocker: emergency");
        }

        private static void LedMapping()
        {
            AssertLeds(true, true, 0f, true, false, false, "available and cold: only Ready");
            AssertLeds(true, true, 2f, false, true, false, "available and cooling: only Cooldown, not Ready");
            AssertLeds(true, false, 0f, false, false, true, "unlocked but unavailable: only Fault");
            AssertLeds(true, false, 3f, false, true, true, "cooldown while unavailable: Cooldown and Fault, never Ready");
            AssertLeds(false, false, 0f, false, false, false, "not unlocked: no Fault (nothing is broken)");
            AssertLeds(false, false, 1f, false, true, false, "not unlocked with leftover cooldown: Cooldown but no Fault");

            Check.Equal(0, new TurretConsoleLeds(false, false, false).Bits, "LED bits: none");
            Check.Equal(1, new TurretConsoleLeds(true, false, false).Bits, "LED bits: Ready is 1");
            Check.Equal(2, new TurretConsoleLeds(false, true, false).Bits, "LED bits: Cooldown is 2");
            Check.Equal(4, new TurretConsoleLeds(false, false, true).Bits, "LED bits: Fault is 4");
            Check.Equal(7, new TurretConsoleLeds(true, true, true).Bits, "LED bits: all is 7");
        }

        private static void AssertLeds(bool unlocked, bool available, float cooldown, bool ready, bool cool, bool fault, string label)
        {
            TurretConsoleLeds leds = TurretConsoleRules.ResolveLeds(unlocked, available, cooldown);
            Check.Equal(ready, leds.Ready, "LED Ready: " + label);
            Check.Equal(cool, leds.Cooldown, "LED Cooldown: " + label);
            Check.Equal(fault, leds.Fault, "LED Fault: " + label);
        }

        private static void SightModePrecedence()
        {
            // resolve(viewCreated, available, otherOperator): the local view beats another operator beats availability.
            foreach (bool available in new[] { false, true })
            {
                foreach (bool other in new[] { false, true })
                    Check.Equal(TurretConsoleSightMode.Operating, TurretConsoleRules.ResolveSightMode(true, available, other), "sight mode: a live local view is operating (available " + available + ", other " + other + ")");
            }

            Check.Equal(TurretConsoleSightMode.InUse, TurretConsoleRules.ResolveSightMode(false, true, true), "sight mode: another operator is IN USE while available");
            Check.Equal(TurretConsoleSightMode.InUse, TurretConsoleRules.ResolveSightMode(false, false, true), "sight mode: another operator wins over unavailable");
            Check.Equal(TurretConsoleSightMode.Idle, TurretConsoleRules.ResolveSightMode(false, true, false), "sight mode: available and free is the idle card");
            Check.Equal(TurretConsoleSightMode.Offline, TurretConsoleRules.ResolveSightMode(false, false, false), "sight mode: unavailable and free is OFFLINE");
        }

        private static void LookScaling()
        {
            // #1760 W15-B: LookScale is 0.65 of the S8 scale 0.0056; a 90 deg/s per-axis cap applies at the operator.
            const float dt = 0.016f;
            Check.Near(0.0056f * 0.65f, TurretConsoleRules.LookScale, 1e-8f, "look scale: LookScale is 0.0056 x 0.65 = 0.00364");

            TurretConsoleRules.ScaleLook(10f, -5f, 1f, false, false, dt, out float dx, out float dy);
            Check.Near(0.0364f, dx, 1e-6f, "look scale: raw x 10 at sensitivity 1 is 10 * 0.00364");
            Check.Near(-0.0182f, dy, 1e-6f, "look scale: raw y -5 at sensitivity 1 is -5 * 0.00364");

            TurretConsoleRules.ScaleLook(10f, -5f, 0.5f, false, false, dt, out dx, out dy);
            Check.Near(0.0182f, dx, 1e-6f, "look scale: sensitivity 0.5 halves x");
            Check.Near(-0.0091f, dy, 1e-6f, "look scale: sensitivity 0.5 halves y");

            TurretConsoleRules.ScaleLook(10f, -5f, 1f, true, false, dt, out dx, out dy);
            Check.Near(-0.0364f, dx, 1e-6f, "look scale: flipCamera negates x only");
            Check.Near(-0.0182f, dy, 1e-6f, "look scale: flipCamera leaves y");

            TurretConsoleRules.ScaleLook(10f, -5f, 1f, false, true, dt, out dx, out dy);
            Check.Near(0.0364f, dx, 1e-6f, "look scale: invertY leaves x");
            Check.Near(0.0182f, dy, 1e-6f, "look scale: invertY negates y only");

            TurretConsoleRules.ScaleLook(10f, -5f, 1f, true, true, dt, out dx, out dy);
            Check.Near(-0.0364f, dx, 1e-6f, "look scale: flip and invert negate x");
            Check.Near(0.0182f, dy, 1e-6f, "look scale: flip and invert negate y");

            TurretConsoleRules.ScaleLook(0f, 0f, 2f, true, true, dt, out dx, out dy);
            Check.Near(0f, dx, 0f, "look scale: no input is no delta (x)");
            Check.Near(0f, dy, 0f, "look scale: no input is no delta (y)");

            // A small delta is far below the 1.44 degree cap of one 0.016 s frame, so the cap leaves it as it was.
            TurretConsoleRules.ScaleLook(100f, -100f, 1f, false, false, dt, out dx, out dy);
            Check.Near(0.364f, dx, 1e-6f, "slew cap: a small delta is unchanged by the cap (x)");
            Check.Near(-0.364f, dy, 1e-6f, "slew cap: a small delta is unchanged by the cap (y)");

            // 90 deg/s x 0.016 s = 1.44 degrees per axis per frame; the surplus of a huge flick is dropped.
            TurretConsoleRules.ScaleLook(10000f, 10000f, 1f, false, false, dt, out dx, out dy);
            Check.Near(1.44f, dx, 1e-5f, "slew cap: a huge +x flick turns exactly 90 * dt");
            Check.Near(1.44f, dy, 1e-5f, "slew cap: a huge +y flick turns exactly 90 * dt");

            TurretConsoleRules.ScaleLook(-10000f, -10000f, 1f, false, false, dt, out dx, out dy);
            Check.Near(-1.44f, dx, 1e-5f, "slew cap: a huge -x flick turns exactly -90 * dt");
            Check.Near(-1.44f, dy, 1e-5f, "slew cap: a huge -y flick turns exactly -90 * dt");

            // The capped step then goes through the console's clamp: no more than the cap on either axis.
            TurretConsoleRules.ScaleLook(10000f, 10000f, 1f, false, false, dt, out dx, out dy);
            TurretConsoleRules.ApplyLook(TurretSide.Port, Vanilla, 0f, 0f, dx, dy, out float yaw, out float pitch);
            Check.That(Math.Abs(yaw) <= 1.44f + 1e-5f, "slew cap: a huge flick moves the aim yaw by at most 1.44 degrees (" + yaw + ")");
            Check.That(Math.Abs(pitch) <= 1.44f + 1e-5f, "slew cap: a huge flick moves the aim pitch by at most 1.44 degrees (" + pitch + ")");

            TurretConsoleRules.ScaleLook(10000f, 10000f, 1f, true, false, dt, out dx, out dy);
            Check.Near(-1.44f, dx, 1e-5f, "slew cap: flipCamera still negates x under the cap");
            Check.Near(1.44f, dy, 1e-5f, "slew cap: flipCamera still leaves y under the cap");

            TurretConsoleRules.ScaleLook(10000f, 10000f, 1f, false, true, dt, out dx, out dy);
            Check.Near(1.44f, dx, 1e-5f, "slew cap: invertY still leaves x under the cap");
            Check.Near(-1.44f, dy, 1e-5f, "slew cap: invertY still negates y under the cap");

            TurretConsoleRules.ScaleLook(10000f, 10000f, 1f, true, true, dt, out dx, out dy);
            Check.Near(-1.44f, dx, 1e-5f, "slew cap: flip and invert still negate x under the cap");
            Check.Near(-1.44f, dy, 1e-5f, "slew cap: flip and invert still negate y under the cap");

            TurretConsoleRules.ScaleLook(10000f, -10000f, 1f, false, false, 0f, out dx, out dy);
            Check.Near(0f, dx, 0f, "slew cap: dt 0 gives no turn (x)");
            Check.Near(0f, dy, 0f, "slew cap: dt 0 gives no turn (y)");
        }

        // #1760 W14-D R1: the previous-gun and next-gun presses cycle through the guns (wrapping both ways, never a
        // no-op); neither, or both at once, names none.
        private static void ArrowKeysCycleThroughTheGuns()
        {
            Check.That(TurretConsoleRules.SideForSelect(TurretSide.Port, true, false, out TurretSide side), "select: previous alone names a gun");
            Check.Equal(TurretSide.Starboard, side, "select: previous from port wraps to starboard");
            Check.That(TurretConsoleRules.SideForSelect(TurretSide.Starboard, false, true, out side), "select: next alone names a gun");
            Check.Equal(TurretSide.Port, side, "select: next from starboard wraps to port");
            TurretConsoleRules.SideForSelect(TurretSide.Port, false, true, out side);
            Check.Equal(TurretSide.Starboard, side, "select: next from port is starboard");
            TurretConsoleRules.SideForSelect(TurretSide.Starboard, true, false, out side);
            Check.Equal(TurretSide.Port, side, "select: previous from starboard is port");
            Check.That(!TurretConsoleRules.SideForSelect(TurretSide.Port, false, false, out _), "select: no press names no gun");
            Check.That(!TurretConsoleRules.SideForSelect(TurretSide.Port, true, true, out _), "select: both presses on one frame name no gun");
        }

        // #1760 W14-D R4: look input turns each gun up to its own yaw stop and no further (port 90, starboard 95 degrees
        // either side of straight out of the wall); it never wraps across +-180.
        private static void LookStopsAtEachGunsYawLimit()
        {
            Check.Near(90f, TurretWallMount.YawLimitDeg(TurretSide.Port), 0f, "yaw limit: the port gun turns 90 degrees either way");
            Check.Near(95f, TurretWallMount.YawLimitDeg(TurretSide.Starboard), 0f, "yaw limit: the starboard gun turns 95 degrees either way");

            foreach (TurretSide side in new[] { TurretSide.Port, TurretSide.Starboard })
            {
                float limit = TurretWallMount.YawLimitDeg(side);
                string gun = side + " (" + limit + ")";

                bool moved = TurretConsoleRules.ApplyLook(side, Vanilla, limit - 2f, 7f, 5f, 0f, out float yaw, out float pitch);
                Check.That(moved, gun + ": a push across the stop still moves up to it");
                Check.Near(limit, yaw, 0f, gun + ": the push stops at +limit");
                Check.Near(7f, pitch, 0f, gun + ": a yaw-only push leaves pitch");

                moved = TurretConsoleRules.ApplyLook(side, Vanilla, limit, 0f, 5f, 0f, out yaw, out _);
                Check.That(!moved, gun + ": pushing further at +limit does nothing");
                Check.Near(limit, yaw, 0f, gun + ": the yaw stays at +limit, never wrapping to the far side");

                moved = TurretConsoleRules.ApplyLook(side, Vanilla, -limit + 1f, 0f, -4f, 0f, out yaw, out _);
                Check.That(moved, gun + ": a push across the other stop still moves up to it");
                Check.Near(-limit, yaw, 0f, gun + ": the push stops at -limit");

                moved = TurretConsoleRules.ApplyLook(side, Vanilla, -limit, 0f, -5f, 0f, out yaw, out _);
                Check.That(!moved, gun + ": pushing further at -limit does nothing");
                Check.Near(-limit, yaw, 0f, gun + ": the yaw stays at -limit");

                // A sweep of 1 degree steps from 0 to past each stop: every step turns by exactly the input or stops.
                foreach (float step in new[] { 1f, -1f })
                {
                    float current = 0f;
                    for (int i = 0; i < 200; i++)
                    {
                        TurretConsoleRules.ApplyLook(side, Vanilla, current, 0f, step, 0f, out float next, out _);
                        Check.That(Math.Abs(next) <= limit, gun + ": the yaw stays inside +-limit (" + next + ")");
                        float turned = next - current;
                        Check.That(Math.Abs(turned - step) < 1e-3f || Math.Abs(turned) < 1e-6f,
                            gun + ": each step turns by the input or not at all (" + current + " -> " + next + ")");
                        current = next;
                    }

                    Check.Near(step * limit, current, 1e-3f, gun + ": a long sweep ends on the stop");
                }
            }

            // The guns' stops differ: 92 degrees is past the port stop but inside the starboard one.
            TurretConsoleRules.ApplyLook(TurretSide.Port, Vanilla, 88f, 0f, 4f, 0f, out float portYaw, out _);
            TurretConsoleRules.ApplyLook(TurretSide.Starboard, Vanilla, 88f, 0f, 4f, 0f, out float starboardYaw, out _);
            Check.Near(90f, portYaw, 0f, "yaw limit: the port gun stops at 90 where the starboard gun goes on");
            Check.Near(92f, starboardYaw, 1e-5f, "yaw limit: the starboard gun turns on to 92");
        }

        // #1760 W14-D: the pitch range, and on Wider the port gun's -40 floor past yaw +75 (W14-F risk 2).
        private static void PitchClamp()
        {
            foreach (TurretSide side in new[] { TurretSide.Port, TurretSide.Starboard })
            {
                bool moved = TurretConsoleRules.ApplyLook(side, Vanilla, 0f, 25f, 0f, 3f, out float yaw, out float pitch);
                Check.That(!moved, "ApplyLook is false when already at the pitch limit and pushed further (" + side + ")");
                Check.Near(25f, pitch, 0f, "ApplyLook keeps pitch at the upper limit (" + side + ")");

                moved = TurretConsoleRules.ApplyLook(side, Vanilla, 0f, -46f, 0f, -3f, out yaw, out pitch);
                Check.That(!moved, "ApplyLook is false when already at the lower pitch limit and pushed further (" + side + ")");
                Check.Near(-46f, pitch, 0f, "ApplyLook keeps pitch at the lower limit (" + side + ")");

                moved = TurretConsoleRules.ApplyLook(side, Vanilla, 0f, -45f, 0f, -5f, out yaw, out pitch);
                Check.That(moved, "ApplyLook is true when the push reaches the lower limit from above (" + side + ")");
                Check.Near(-46f, pitch, 0f, "pitch clamp: -45 - 5 stops at -46 (" + side + ")");

                moved = TurretConsoleRules.ApplyLook(side, Vanilla, 10f, 0f, 0f, 0f, out yaw, out pitch);
                Check.That(!moved, "ApplyLook is false for a zero delta (" + side + ")");

                moved = TurretConsoleRules.ApplyLook(side, Vanilla, 10f, 5f, 2f, -1f, out yaw, out pitch);
                Check.That(moved, "ApplyLook is true for a real change (" + side + ")");
                Check.Near(12f, yaw, 1e-5f, "ApplyLook adds the yaw delta (" + side + ")");
                Check.Near(4f, pitch, 1e-5f, "ApplyLook adds the pitch delta (" + side + ")");

                moved = TurretConsoleRules.ApplyLook(side, Vanilla, 0f, 24f, 0f, 5f, out yaw, out pitch);
                Check.That(moved, "ApplyLook is true when the push reaches the limit from below (" + side + ")");
                Check.Near(25f, pitch, 0f, "ApplyLook clamps the overshoot to the limit (" + side + ")");
            }

            TurretConsoleRules.ApplyLook(TurretSide.Port, ShipLayoutType.Wider, 75f, -40f, 0f, -6f, out _, out float port75);
            Check.Near(-46f, port75, 0f, "Wider port at yaw 75 still looks down to -46");
            TurretConsoleRules.ApplyLook(TurretSide.Port, ShipLayoutType.Wider, 80f, -40f, 0f, -6f, out _, out float port80);
            Check.Near(-40f, port80, 0f, "Wider port past yaw 75 stops at its -40 floor");
            TurretConsoleRules.ApplyLook(TurretSide.Starboard, ShipLayoutType.Wider, 80f, -40f, 0f, -6f, out _, out float starboard80);
            Check.Near(-46f, starboard80, 0f, "Wider starboard keeps -46 at yaw 80");
        }

        private static void StatusKey()
        {
            Check.Equal(0, TurretConsoleRules.StatusKey(TurretConsoleBlock.None, 0f), "status key: ready is 0");

            int key = TurretConsoleRules.StatusKey(TurretConsoleBlock.None, 3.15f);
            Check.Equal(32, key, "status key: cooldown 3.15 s rounds up to 32 tenths");

            key = TurretConsoleRules.StatusKey(TurretConsoleBlock.None, 0.01f);
            Check.Equal(1, key, "status key: a sliver of cooldown is at least 1 tenth");

            Check.Equal(999, TurretConsoleRules.StatusKey(TurretConsoleBlock.None, 5000f), "status key: huge cooldown clamps to 999");

            foreach (TurretConsoleBlock block in Enum.GetValues(typeof(TurretConsoleBlock)))
            {
                if (block == TurretConsoleBlock.None)
                    continue;
                int blockedKey = TurretConsoleRules.StatusKey(block, 4f);
                Check.That(blockedKey >= 1000, "status key: a block always outranks the cooldown (" + block + ")");
                Check.Equal(1000 + (int)block, blockedKey, "status key: each block has its own key (" + block + ")");
            }

            // The key must change exactly when the shown cooldown changes, so presentation can write the slot
            // only on a key change. Walk a cooldown down in 1 ms steps.
            int previousKey = int.MinValue;
            string previousText = null;
            for (int ms = 6000; ms >= 0; ms--)
            {
                float cooldown = ms / 1000f;
                int k = TurretConsoleRules.StatusKey(TurretConsoleBlock.None, cooldown);
                string text = TextOracles.SlotText(TurretConsoleSightMode.Operating, k);
                if (previousText != null)
                {
                    Check.Equal(previousKey == k, previousText == text, "status key changes only when the shown text changes (cooldown " + cooldown + ")");
                }

                previousKey = k;
                previousText = text;
            }

            var seenText = new Dictionary<string, int>();
            for (int k = 0; k < 1000; k++)
            {
                string text = TextOracles.SlotText(TurretConsoleSightMode.Operating, k);
                if (seenText.TryGetValue(text, out int other))
                    throw new CheckFailedException("slot text: keys " + other + " and " + k + " both show '" + text + "'");
                seenText[text] = k;
            }
        }

        private static void FireButtonAndGripRecoil()
        {
            Check.Near(0.006f, TurretConsoleRules.FireButtonDepth(0f), 0f, "fire button: full 6 mm at the shot");
            Check.Near(0.006f, TurretConsoleRules.FireButtonDepth(0.05f), 0f, "fire button: held 6 mm mid-press");
            Check.Near(0.006f, TurretConsoleRules.FireButtonDepth(0.119f), 0f, "fire button: still 6 mm just before 120 ms");
            Check.Near(0f, TurretConsoleRules.FireButtonDepth(0.12f), 0f, "fire button: released at exactly 120 ms");
            Check.Near(0f, TurretConsoleRules.FireButtonDepth(1f), 0f, "fire button: released after the press");
            Check.Near(0f, TurretConsoleRules.FireButtonDepth(-0.1f), 0f, "fire button: not pressed before the shot");
            Check.Near(0f, TurretConsoleRules.FireButtonDepth(float.NaN), 0f, "fire button: NaN is not pressed");

            Check.Near(2f, TurretConsoleRules.GripRecoil(0f), 1e-6f, "grip recoil: 2 degrees at the shot");
            float previous = TurretConsoleRules.GripRecoil(0f);
            for (float t = 0.01f; t < 0.4f; t += 0.01f)
            {
                float now = TurretConsoleRules.GripRecoil(t);
                if (now > 0f)
                    Check.That(now < previous, "grip recoil strictly decreases while non-zero (t=" + t + ")");
                else
                    Check.That(previous >= 0f, "grip recoil never goes negative (t=" + t + ")");
                previous = now;
            }

            Check.Near(0f, TurretConsoleRules.GripRecoil(0.5f), 0f, "grip recoil: settled to 0 by 0.5 s");
            Check.Near(0f, TurretConsoleRules.GripRecoil(5f), 0f, "grip recoil: stays 0 later");
            Check.Near(0f, TurretConsoleRules.GripRecoil(-1f), 0f, "grip recoil: none before the shot");
            Check.Near(0f, TurretConsoleRules.GripRecoil(float.NaN), 0f, "grip recoil: NaN is none");
        }

        private static void Ease()
        {
            Check.Near(5f, TurretConsoleRules.Ease(0f, 10f, 5f, 0.1f), 1e-5f, "ease: rate * dt is the step fraction");
            Check.Near(10f, TurretConsoleRules.Ease(0f, 10f, 20f, 1f), 0f, "ease: a long frame clamps the fraction to 1 and lands on target, no overshoot");
            Check.Near(10f, TurretConsoleRules.Ease(0f, 10f, 20f, 0.05f), 0f, "ease: rate * dt of exactly 1 lands on target");
            Check.Near(3f, TurretConsoleRules.Ease(3f, 10f, 20f, 0f), 0f, "ease: zero dt does not move");
            Check.Near(3f, TurretConsoleRules.Ease(3f, 10f, 20f, -1f), 0f, "ease: negative step is clamped to 0, no backwards move");
            Check.Near(-10f, TurretConsoleRules.Ease(0f, -10f, 100f, 1f), 0f, "ease: downward overshoot clamped too");

            float value = 0f;
            float previousGap = 10f;
            for (int i = 0; i < 120; i++)
            {
                value = TurretConsoleRules.Ease(value, 10f, TurretConsoleRules.PoseEaseRate, 1f / 60f);
                float gap = 10f - value;
                Check.That(gap >= 0f && gap <= previousGap, "ease: approaches the target monotonically without overshoot (step " + i + ")");
                previousGap = gap;
            }

            Check.Near(10f, value, 1e-3f, "ease: converges on the target after 2 s at 20/s");
        }

        private static void ShotRefusalText()
        {
            Check.Equal(string.Empty, TurretConsoleRules.ShotRefusalText(ShipTurretShotReason.Accepted), "shot refusal text: Accepted has none");

            var seen = new Dictionary<string, ShipTurretShotReason>();
            foreach (ShipTurretShotReason reason in Enum.GetValues(typeof(ShipTurretShotReason)))
            {
                if (reason == ShipTurretShotReason.Accepted)
                    continue;
                string text = TurretConsoleRules.ShotRefusalText(reason);
                Check.That(!string.IsNullOrEmpty(text), "shot refusal text: non-empty for " + reason);
                if (seen.TryGetValue(text, out ShipTurretShotReason other))
                    throw new CheckFailedException("shot refusal text: " + other + " and " + reason + " share '" + text + "'");
                seen[text] = reason;
            }
        }

        // #1760 W14-D R7: a shot the host refused because it named the gun the host has not selected says so, instead of
        // the generic text an unknown reason gets.
        private static void ShotRefusalNamesTheUnselectedGun()
        {
            string text = TurretConsoleRules.ShotRefusalText(ShipTurretShotReason.SideNotSelected);
            Check.Equal("Gun not selected", text, "shot refusal text: SideNotSelected");
            Check.That(text != TurretConsoleRules.ShotRefusalText((ShipTurretShotReason)byte.MaxValue),
                "shot refusal text: SideNotSelected is not the generic text of an unknown reason");
        }
    }
}
