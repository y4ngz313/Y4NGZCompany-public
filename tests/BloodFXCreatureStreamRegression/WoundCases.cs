using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.BloodFX;
using static Checks;

namespace BloodFXCreatureStreamRegression
{
    using Book = BloodFXCreatureWoundBook<Program.Anchor, Program.Gush, Program.Tint>;

    /// <summary>
    /// #1439 W9-D1 creature wounds: the production <see cref="BloodFXCreatureWoundBook{TAnchor,TInstance,TTint}"/>
    /// over a fake rig whose instances keep a parent, a local pose, a world position derived from
    /// the parent, and the tint state Unity would hold.
    /// </summary>
    internal static partial class Program
    {
        private static readonly BloodFXCreatureStreamSettings WoundDefaults = Book.Settings(true);
        private static readonly Tint Red = default;
        private static readonly Tint Green = new Tint(0.2f, 0.9f, 0.1f, 1f);

        private static void WoundBeginsOnAnchorAtLocalPose()
        {
            var rig = new FakeRig();
            var book = new Book(rig);
            var arm = new Anchor(1, 2f, 1f, 0f);

            Assert(BeginWound(book, 10, arm, Pose(0.1f, 0.2f, 0.3f, 0f, 0f, 2f), 1.5f, Red), "A valid wound was refused.");
            Assert(book.IsOpen(10) && book.OpenCount == 1, "An opened wound was not open.");

            Gush gush = rig.Created[0];
            Assert(gush.Parent == arm, "The wound's emitter is not a child of its anchor.");
            Assert(gush.Active && gush.Plays == 1, "The emitter was not activated and played once.");
            Assert(gush.Pose.X == 0.1f && gush.Pose.Y == 0.2f && gush.Pose.Z == 0.3f, "The local point was not passed as the local position.");
            Assert(gush.Pose.DirZ == 2f, "The local direction was not passed through.");
            Assert(gush.Scale == 1.5f, $"The wound scale was {gush.Scale}, expected 1.5.");
            Assert(Near(gush.WorldX, 2.1f) && Near(gush.WorldY, 1.2f) && Near(gush.WorldZ, 0.3f), "The emitter is not at the anchor plus its local offset.");

            Assert(!BeginWound(book, 11, arm, Pose(0f, 0f, 0f, 0f, 0f, 0f), 1f, Red), "A zero wound direction was admitted.");
            Assert(!BeginWound(book, 12, arm, Pose(float.NaN, 0f, 0f, 0f, 0f, 1f), 1f, Red), "A NaN wound point was admitted.");
            Assert(rig.Created.Count == 1, "A refused wound still made an instance.");
        }

        private static void WoundFollowsMovingAnchor()
        {
            var rig = new FakeRig();
            var book = new Book(rig);
            var ended = new List<BloodFXCreatureStreamEnded>();
            var arm = new Anchor(1, 0f, 1f, 0f);

            Assert(BeginWound(book, 10, arm, Pose(0.5f, 0f, 0f, 1f, 0f, 0f), 1f, Red), "A valid wound was refused.");
            Gush gush = rig.Created[0];

            double now = 0.0;
            for (int frame = 1; frame <= 90; frame++)
            {
                now = frame / 30.0;
                arm.X = frame * 0.05f;
                arm.Y = 1f + frame * 0.01f;
                book.Tick(now, AnchorAlive, ended);
                if (frame % 30 == 0)
                    book.TryPulse(10, 1f, now, 0.99, true, in WoundDefaults, out _);
            }

            Assert(ended.Count == 0, "A wound on a live, pulsed anchor ended.");
            Assert(gush.Parent == arm && gush.Reparents == 1, "Ticks or pulses moved the emitter off its anchor.");
            Assert(Near(gush.WorldX, arm.X + 0.5f) && Near(gush.WorldY, arm.Y), "The emitter did not follow its anchor.");
            Assert(gush.PoseWrites == 1, "The book re-posed the emitter after attaching it; the anchor carries it.");
        }

        private static void WoundPulsesEndsAndReturnsToPool()
        {
            var rig = new FakeRig();
            var book = new Book(rig);
            var ended = new List<BloodFXCreatureStreamEnded>();
            var arm = new Anchor(1, 0f, 1f, 0f);

            Assert(BeginWound(book, 10, arm, Pose(0f, 0f, 0f, 0f, 0f, 1f), 1f, Red), "A valid wound was refused.");
            Gush gush = rig.Created[0];

            Assert(book.TryPulse(10, 0.6f, 1.0, 0.99, true, in WoundDefaults, out BloodFXCreatureStreamBeat beat), "A pulse on an open wound was dropped.");
            Assert(beat.Intensity == 0.6f && gush.Replays == 1, "The pulse did not fire the gush again.");
            book.TryPulse(10, 7f, 1.5, 0.99, true, in WoundDefaults, out BloodFXCreatureStreamBeat high);
            book.TryPulse(10, float.NaN, 2.0, 0.99, true, in WoundDefaults, out BloodFXCreatureStreamBeat nan);
            Assert(high.Intensity == 1f && nan.Intensity == 0f && gush.Replays == 3, "Pulse intensities were not clamped to [0,1] with NaN as 0, or a pulse did not fire the gush.");
            Assert(!book.TryPulse(99, 1f, 2.0, 0.99, true, in WoundDefaults, out _), "A pulse on an unknown key reported an open wound.");

            book.Tick(2.0, AnchorAlive, ended);
            Assert(gush.Sustains == 1, "A tick did not keep the open wound's floor splash under it exactly once.");

            Assert(book.End(10, 3.0), "Ending an open wound reported none.");
            Assert(!book.IsOpen(10) && book.OpenCount == 0 && book.FadingCount == 1, "An ended wound did not move to fading.");
            Assert(gush.Parent == FakeRig.PoolRoot && gush.Releases == 1, "An ended wound was not released off its anchor.");
            Assert(Near(gush.WorldX, 0f) && Near(gush.WorldY, 1f), "Release did not keep the emitter's world pose.");
            Assert(!book.End(10, 3.0), "A second end reported an open wound.");

            // 1.4 s of drops outlast EndDrainSeconds: they play fast enough to finish within it, and the set parks at the end fade.
            float fastRate = BloodFXCreatureStreamLedger.EndPlayRate(FakeRig.FinishSeconds);
            Assert(fastRate > 1f && gush.PlayRate == fastRate, $"A wound whose drops outlast the end fade played them at {gush.PlayRate}, expected {fastRate}.");

            book.Tick(3.0 + BloodFXCreatureStreamLedger.EndFadeSeconds - 0.01, AnchorAlive, ended);
            Assert(book.FadingCount == 1 && !gush.Parked, "A released wound was parked before its drops finished.");
            Assert(gush.Sustains == 1, "A tick re-placed the floor splash of a wound that had ended.");
            book.Tick(3.0 + BloodFXCreatureStreamLedger.EndFadeSeconds, AnchorAlive, ended);
            Assert(book.FadingCount == 0 && book.IdleCount == 1 && gush.Parked && !gush.Active, "A released wound outlived the end fade or did not return to the pool.");
            Assert(gush.PlayRate == 1f, $"A parked wound kept its end play rate {gush.PlayRate}.");

            var leg = new Anchor(2, 5f, 0.5f, 0f);
            Assert(BeginWound(book, 20, leg, Pose(0f, 0.1f, 0f, 0f, 1f, 0f), 1f, Red), "The next wound was refused.");
            Assert(rig.Created.Count == 1 && gush.Parent == leg && book.IdleCount == 0, "The pooled instance was not reused for the next wound.");
            Assert(gush.Plays == 2 && gush.Replays == 3 && gush.PlayRate == 1f, "The reused instance did not play from clean at normal speed.");

            // Drops shorter than EndDrainSeconds keep normal speed and park when they finish.
            rig.Finish = 0.3f;
            book.End(20, 10.0);
            Assert(gush.PlayRate == 1f, $"Drops shorter than the end drain were played at {gush.PlayRate}.");
            book.Tick(10.0 + 0.29, AnchorAlive, ended);
            Assert(book.FadingCount == 1 && !gush.Parked, "Drops shorter than the end drain were parked before they finished.");
            book.Tick(10.0 + rig.Finish, AnchorAlive, ended);
            Assert(book.FadingCount == 0 && book.IdleCount == 1 && gush.Parked, "Drops shorter than the end drain were not parked when they finished.");
        }

        private static void WoundCapsAndEviction()
        {
            var rig = new FakeRig();
            var book = new Book(rig);
            var ended = new List<BloodFXCreatureStreamEnded>();
            var bug = new Anchor(1, 0f, 0f, 0f);
            var bugLeg = new Anchor(1, 0f, 0f, 1f);

            Assert(BeginWound(book, 1, bug, Pose(0f, 0f, 0f, 0f, 0f, 1f), 1f, Red, 5f), "The first wound was refused.");
            Assert(BeginWound(book, 2, bugLeg, Pose(0f, 0f, 0f, 0f, 0f, 1f), 1f, Red, 5f), "The second wound on another bone was refused.");
            Assert(!book.TryBegin(3, 1, bug, true, Pose(0f, 0f, 0f, 0f, 0f, 1f), 5f, 0.0, in WoundDefaults, true, 1f, Red, false, "x", ended, out BloodFXCreatureStreamRefusal refusal)
                   && refusal == BloodFXCreatureStreamRefusal.CreatureCap, $"A third wound on one creature was not refused for its cap (got {refusal}).");
            Assert(book.OpenFor(1) == Book.PerCreature, "The per-creature count is not two.");

            for (int i = 0; i < 6; i++)
                Assert(BeginWound(book, 100 + i, new Anchor(10 + i, 0f, 0f, 0f), Pose(0f, 0f, 0f, 0f, 0f, 1f), 1f, Red, 10f + i), $"Wound {i + 3} under the total cap was refused.");

            Assert(book.OpenCount == Book.Max, $"Open wounds were {book.OpenCount}, expected the total cap 8.");
            ended.Clear();
            Assert(!book.TryBegin(200, 50, new Anchor(50, 0f, 0f, 0f), true, Pose(0f, 0f, 0f, 0f, 0f, 1f), 99f, 0.0, in WoundDefaults, true, 1f, Red, false, "far", ended, out refusal)
                   && refusal == BloodFXCreatureStreamRefusal.GlobalCap && ended.Count == 0, "A farther newcomer at the total cap was not refused.");

            Gush farthest = rig.Created[7];
            Assert(BeginWound(book, 201, new Anchor(51, 0f, 0f, 0f), Pose(0f, 0f, 0f, 0f, 0f, 1f), 1f, Red, 1f, ended), "A nearer newcomer at the total cap was refused.");
            Assert(ended.Count == 1 && ended[0].Key == 105 && ended[0].Reason == BloodFXCreatureStreamLedger.ReasonEvictedFar, "The farthest wound was not the one evicted.");
            Assert(farthest.Releases == 1 && farthest.Parent == FakeRig.PoolRoot, "The evicted wound's emitter was not released.");
            Assert(book.OpenCount == Book.Max && book.FadingCount == 1, "Eviction did not keep the total at the cap.");
        }

        private static void WoundAnchorDestroyed()
        {
            var rig = new FakeRig();
            var book = new Book(rig);
            var ended = new List<BloodFXCreatureStreamEnded>();
            var arm = new Anchor(1, 0f, 0f, 0f);
            var other = new Anchor(2, 0f, 0f, 0f);

            BeginWound(book, 10, arm, Pose(0f, 0f, 0f, 0f, 0f, 1f), 1f, Green);
            BeginWound(book, 20, other, Pose(0f, 0f, 0f, 0f, 0f, 1f), 1f, Red);
            Gush onArm = rig.Created[0];

            // Unity destroys the children with the anchor at the end of the frame.
            arm.Destroy();
            book.Tick(1.0, AnchorAlive, ended);
            Assert(ended.Count == 1 && ended[0].Key == 10 && ended[0].Reason == BloodFXCreatureStreamLedger.ReasonSourceDestroyed,
                "A destroyed anchor did not end its own wound, and only that one.");
            Assert(!book.IsOpen(10) && book.IsOpen(20) && book.FadingCount == 0, "The destroyed wound was kept or faded.");
            Assert(onArm.Releases == 0 && onArm.ParkCalls == 0, "The book released or parked a wound its anchor took along.");
            Assert(onArm.Destroys == 1 && !onArm.RemnantAlive, "The floor splash of a wound its anchor took along was left behind.");

            Assert(BeginWound(book, 30, new Anchor(3, 0f, 0f, 0f), Pose(0f, 0f, 0f, 0f, 0f, 1f), 1f, Red), "A wound after a destroyed anchor was refused.");
            Assert(rig.Created.Count == 3, "The pool reused a destroyed emitter.");

            // An emitter destroyed under a live anchor frees its slot too.
            Gush lost = rig.Created[1];
            lost.Alive = false;
            ended.Clear();
            book.Tick(2.0, AnchorAlive, ended);
            Assert(ended.Count == 1 && ended[0].Key == 20 && ended[0].Reason == Book.ReasonInstanceDestroyed, "A destroyed emitter did not free its wound.");
            Assert(!book.TryPulse(20, 1f, 2.0, 0.99, true, in WoundDefaults, out _), "A pulse reached a wound whose emitter was destroyed.");
            Assert(lost.Destroys == 1 && !lost.RemnantAlive, "The floor splash of a destroyed emitter was left behind.");
        }

        private static void WoundRoundResetAndTimeout()
        {
            var rig = new FakeRig();
            var book = new Book(rig);
            var ended = new List<BloodFXCreatureStreamEnded>();

            BeginWound(book, 10, new Anchor(1, 0f, 0f, 0f), Pose(0f, 0f, 0f, 0f, 0f, 1f), 1f, Green);
            BeginWound(book, 20, new Anchor(2, 0f, 0f, 0f), Pose(0f, 0f, 0f, 0f, 0f, 1f), 1f, Red);
            BeginWound(book, 30, new Anchor(3, 0f, 0f, 0f), Pose(0f, 0f, 0f, 0f, 0f, 1f), 1f, Red);
            book.End(30, 0.5);

            book.ClearAll("transient state reset", ended);
            Assert(ended.Count == 2 && ended.TrueForAll(e => e.Reason == "transient state reset"), "Round reset did not end every open wound with its reason.");
            Assert(book.OpenCount == 0 && book.FadingCount == 0 && book.IdleCount == 3, "Round reset left wounds open or fading.");
            Assert(rig.Created.TrueForAll(g => g.Parked && !g.BlockSet), "Round reset left an emitter on a bone or with a tint block.");

            ended.Clear();
            var arm = new Anchor(4, 0f, 0f, 0f);
            Assert(BeginWound(book, 40, arm, Pose(0f, 0f, 0f, 0f, 0f, 1f), 1f, Red, 5f, null, 100.0), "A wound after the reset was refused.");
            book.Tick(100.0 + BloodFXCreatureStreamLedger.IdleTimeoutSeconds - 1.0, AnchorAlive, ended);
            Assert(ended.Count == 0, "A wound timed out early.");
            book.TryPulse(40, 0.5f, 129.0, 0.99, true, in WoundDefaults, out _);
            book.Tick(129.0 + BloodFXCreatureStreamLedger.IdleTimeoutSeconds - 1.0, AnchorAlive, ended);
            Assert(ended.Count == 0, "A pulse did not keep the wound alive.");
            book.Tick(129.0 + BloodFXCreatureStreamLedger.IdleTimeoutSeconds, AnchorAlive, ended);
            Assert(ended.Count == 1 && ended[0].Reason == BloodFXCreatureStreamLedger.ReasonIdleTimeout, "An unpulsed wound did not time out.");
            Assert(book.FadingCount == 1, "A timed-out wound was not released to finish its drops.");
        }

        private static void WoundRoundResetRestoresPlayRate()
        {
            var rig = new FakeRig();
            var book = new Book(rig);
            var ended = new List<BloodFXCreatureStreamEnded>();

            BeginWound(book, 10, new Anchor(1, 0f, 0f, 0f), Pose(0f, 0f, 0f, 0f, 0f, 1f), 1f, Red);
            BeginWound(book, 20, new Anchor(2, 0f, 0f, 0f), Pose(0f, 0f, 0f, 0f, 0f, 1f), 1f, Red);
            Gush fading = rig.Created[0];
            Gush open = rig.Created[1];
            book.End(10, 0.5);
            book.Tick(0.5 + BloodFXCreatureStreamLedger.EndFadeSeconds - 0.01, AnchorAlive, ended);
            Assert(book.FadingCount == 1 && fading.PlayRate > 1f, "An ended wound whose drops outlast the end fade did not play them fast.");
            Assert(open.PlayRate == 1f, $"An open wound played at {open.PlayRate} while another wound faded.");

            int writes = fading.PlayRateWrites;
            book.ClearAll("transient state reset", ended);
            Assert(book.OpenCount == 0 && book.FadingCount == 0 && book.IdleCount == 2 && fading.Parked, "Round reset did not park the fading wound.");
            Assert(fading.PlayRate == 1f && fading.PlayRateWrites > writes, $"Round reset parked a fading wound at its end play rate {fading.PlayRate}.");
            Assert(open.PlayRate == 1f, $"Round reset parked an open wound at play rate {open.PlayRate}.");
        }

        private static void WoundUntintedLeavesRenderers()
        {
            var rig = new FakeRig();
            var book = new Book(rig);
            var ended = new List<BloodFXCreatureStreamEnded>();
            var arm = new Anchor(1, 0f, 0f, 0f);

            // Untinted on a fresh instance: the renderers are never written.
            BeginWound(book, 10, arm, Pose(0f, 0f, 0f, 0f, 0f, 1f), 1f, Red);
            Gush gush = rig.Created[0];
            Assert(gush.Steps[0] == BloodFXRendererTintStep.Leave && gush.BlockWrites == 0 && !gush.BlockSet, "An untinted wound wrote to its renderers.");
            ParkNow(book, 10, ended);
            Assert(gush.BlockWrites == 0, "Parking an untinted wound wrote to its renderers.");

            // Tinted on the same instance, then parked: the block goes with it.
            Assert(BeginWound(book, 11, arm, Pose(0f, 0f, 0f, 0f, 0f, 1f), 1f, Green), "A tinted wound was refused.");
            Assert(rig.Created.Count == 1 && gush.Steps[1] == BloodFXRendererTintStep.Apply && gush.BlockSet && gush.LastTint.G == 0.9f, "A tinted wound did not write its tint.");
            ParkNow(book, 11, ended);
            Assert(!gush.BlockSet, "A parked instance kept the last wound's tint block.");

            // Untinted again: nothing carried over and nothing written.
            int writes = gush.BlockWrites;
            Assert(BeginWound(book, 12, arm, Pose(0f, 0f, 0f, 0f, 0f, 1f), 1f, Red), "An untinted wound after a tinted one was refused.");
            Assert(gush.Steps[2] == BloodFXRendererTintStep.Leave && !gush.BlockSet && gush.BlockWrites == writes, "An untinted reuse after a tinted wound touched the renderers.");

            // A tinted restart of an open key swaps instances; the old one is cleared at park.
            Assert(BeginWound(book, 12, arm, Pose(0f, 0f, 0f, 0f, 0f, 1f), 1f, Green), "A tinted restart was refused.");
            Gush restarted = rig.Created[1];
            Assert(restarted.BlockSet && gush.Releases == 3, "A restart did not release the old emitter and tint the new one.");
        }

        private static void WoundFloorRecheckAndMarkRule()
        {
            Assert(BloodFXCreatureWoundFloor.NeedsRecheck(false, 0f, 0f, 0f), "A splash that never looked for its floor did not look.");
            Assert(!BloodFXCreatureWoundFloor.NeedsRecheck(true, 0.2f, 0f, 0f) && !BloodFXCreatureWoundFloor.NeedsRecheck(true, 0f, 0.25f, 0f),
                "The floor was looked up again before the wound moved more than 0.25 m.");
            Assert(BloodFXCreatureWoundFloor.NeedsRecheck(true, 0.2f, 0f, 0.2f) && BloodFXCreatureWoundFloor.NeedsRecheck(true, 0f, -0.3f, 0f),
                "A wound that moved more than 0.25 m kept its old floor.");
            Assert(BloodFXCreatureWoundFloor.NeedsRecheck(true, float.NaN, 0f, 0f), "A non-finite move kept the old floor.");

            Assert(BloodFXCreatureMarkRule.Cap(10) == 6 && BloodFXCreatureMarkRule.Cap(24) == 6, "The body mark cap is not held to six per creature.");
            Assert(BloodFXCreatureMarkRule.Cap(3) == 3, "A lower config cap does not lower the body mark cap.");
            Assert(BloodFXCreatureMarkRule.Cap(0) == 0 && BloodFXCreatureMarkRule.Cap(-2) == 0, "A zero config cap does not turn body marks off.");
            Assert(!BloodFXCreatureMarkRule.IsFinal(4, 6) && BloodFXCreatureMarkRule.IsFinal(5, 6) && BloodFXCreatureMarkRule.IsFinal(6, 6), "Only the last slot is the final, widest mark.");
            Assert(BloodFXCreatureMarkRule.SanitizeScale(float.NaN) == 1f && BloodFXCreatureMarkRule.SanitizeScale(float.PositiveInfinity) == 1f, "A non-finite scale does not read as 1.");
            Assert(BloodFXCreatureMarkRule.SanitizeScale(0.01f) == BloodFXCreatureMarkRule.MinScale && BloodFXCreatureMarkRule.SanitizeScale(50f) == BloodFXCreatureMarkRule.MaxScale, "The scale is not clamped.");
            Assert(BloodFXCreatureMarkRule.MinWidth > 0.28f && BloodFXCreatureMarkRule.MaxWidth > 0.42f && BloodFXCreatureMarkRule.Depth > 0.24f,
                "The creature mark is not larger than the player finisher wound it is sized against.");
        }

        private static void WoundPoolIsBounded()
        {
            var rig = new FakeRig();
            var book = new Book(rig);
            var ended = new List<BloodFXCreatureStreamEnded>();
            for (int round = 0; round < 3; round++)
            {
                for (int i = 0; i < Book.Max; i++)
                    Assert(BeginWound(book, 1000 * round + i, new Anchor(100 * round + i, 0f, 0f, 0f), Pose(0f, 0f, 0f, 0f, 0f, 1f), 1f, Red), "A wound under the cap was refused.");
                book.ClearAll("round", ended);
            }

            Assert(rig.Created.Count == Book.Max, $"Three rounds of eight wounds made {rig.Created.Count} emitters, expected eight reused.");
            Assert(book.IdleCount <= Book.MaxIdle, "The idle pool outgrew its bound.");
        }

        private static void WoundAdoptedSetIsRentedNext()
        {
            // The round-start prewarm's set (#1439 W10-1): made outside the book, then adopted.
            var rig = new FakeRig();
            var book = new Book(rig);
            Gush warmed = rig.Create();
            Assert(book.Adopt(warmed) && book.IdleCount == 1 && warmed.ParkCalls == 1 && warmed.Parked,
                "An adopted set was not parked into the idle pool.");
            Assert(BeginWound(book, 10, new Anchor(1, 0f, 0f, 0f), Pose(0f, 0f, 0f, 0f, 0f, 1f), 1f, Red), "The first wound after an adoption was refused.");
            Assert(rig.Created.Count == 1 && warmed.Parent is Anchor && warmed.Plays == 1 && book.IdleCount == 0,
                "The first wound made a new set instead of renting the adopted one.");

            // The idle bound holds for adopted sets too.
            var full = new Book(rig);
            for (int i = 0; i < Book.MaxIdle; i++)
                Assert(full.Adopt(rig.Create()), $"Adoption {i + 1} of {Book.MaxIdle} was refused.");
            Gush extra = rig.Create();
            Assert(!full.Adopt(extra) && extra.Destroys == 1 && full.IdleCount == Book.MaxIdle, "An adoption past the idle bound was pooled or kept.");

            // A set something destroyed is never pooled.
            var fresh = new Book(rig);
            Gush gone = rig.Create();
            gone.Alive = false;
            Assert(!fresh.Adopt(gone) && gone.Destroys == 1 && gone.ParkCalls == 0 && fresh.IdleCount == 0, "A destroyed set was adopted.");
            Assert(!fresh.Adopt(null) && fresh.IdleCount == 0, "A null set was adopted.");
        }

        private static void SlashIntervalAndPool()
        {
            var book = new BloodFXCreatureSlashBook();
            Assert(book.TryPlay(1, 0.0, false, out int first, out _) && first == 0, "The first slash did not take the first slot.");
            Assert(!book.TryPlay(1, BloodFXCreatureSlashBook.MinIntervalSeconds - 0.01, false, out _, out _), "One key slashed again inside its interval.");
            Assert(book.TryPlay(2, 0.05, false, out int other, out _) && other == 1, "Another key was held by the first key's interval.");
            Assert(book.TryPlay(1, BloodFXCreatureSlashBook.MinIntervalSeconds, false, out int again, out _) && again == 2, "A key could not slash again once its interval passed.");
            Assert(book.TryPlay(3, 1.0, false, out int fourth, out _) && fourth == 3
                   && book.TryPlay(4, 1.0, false, out int wrapped, out _) && wrapped == 0, "The slash pool is not round robin over its four slots.");

            // Seventeen keys: the one that cut longest ago is forgotten, the latest is still held.
            var crowd = new BloodFXCreatureSlashBook();
            for (int key = 0; key <= BloodFXCreatureSlashBook.TrackedKeys; key++)
                Assert(crowd.TryPlay(100 + key, key * 0.001, false, out _, out _), $"Key {key} could not make its first cut.");
            Assert(crowd.TryPlay(100, 0.02, false, out _, out _), "The stalest key was not the one forgotten.");
            Assert(!crowd.TryPlay(100 + BloodFXCreatureSlashBook.TrackedKeys, 0.02, false, out _, out _), "The latest key was forgotten.");

            crowd.ResetKeys();
            Assert(crowd.TryPlay(100, 0.021, false, out _, out _), "Round reset did not free every key's interval.");
        }

        private static void SlashTintSteps()
        {
            var book = new BloodFXCreatureSlashBook();
            var steps = new List<BloodFXRendererTintStep>();
            double now = 0.0;
            void Cut(bool tinted)
            {
                now += 1.0;
                Assert(book.TryPlay(1, now, tinted, out _, out BloodFXRendererTintStep step), "A slash outside its interval was refused.");
                steps.Add(step);
            }

            // Slots 0-3 untinted, slot 0 tinted, slots 1-3 untinted, slot 0 untinted twice over.
            for (int i = 0; i < BloodFXCreatureSlashBook.PoolSize; i++)
                Cut(false);
            Cut(true);
            for (int i = 1; i < BloodFXCreatureSlashBook.PoolSize; i++)
                Cut(false);
            Cut(false);
            for (int i = 1; i < BloodFXCreatureSlashBook.PoolSize; i++)
                Cut(false);
            Cut(false);

            var leave = BloodFXRendererTintStep.Leave;
            AssertSequence(
                steps,
                new[]
                {
                    leave, leave, leave, leave,
                    BloodFXRendererTintStep.Apply, leave, leave, leave,
                    BloodFXRendererTintStep.Clear, leave, leave, leave,
                    leave,
                },
                "The slash pool did not leave untinted slots alone, tint once, and clear a tinted slot before a red cut.");
        }

        /// <summary>
        /// The authored colours of the pack graphs the wound set ships (main, secondary, specular),
        /// read off the .vfx files: VFX_ArteryHigh (gush), VFX_SlashHigh (gush_slash),
        /// VFX_DrippingHigh (gush_drip), VFX_Dripping_SplashHigh (gush_splash).
        /// </summary>
        private static readonly (string Element, float[][] Colours)[] WoundGraphColours =
        {
            ("gush", new[] { new[] { 0.31132078f, 0f, 0f }, new[] { 0.09433961f, 0f, 0f }, new[] { 1f, 0.77987266f, 0.745283f } }),
            ("gush_slash", new[] { new[] { 0.40566039f, 0.02104842f, 0.02104842f }, new[] { 0.09433961f, 0f, 0f }, new[] { 1f, 0.77987266f, 0.745283f } }),
            ("gush_drip", new[] { new[] { 0.40566039f, 0f, 0f }, new[] { 0.09433961f, 0f, 0f }, new[] { 1f, 0.77987266f, 0.745283f } }),
            ("gush_splash", new[] { new[] { 0.26415092f, 0.01868992f, 0.01868992f }, new[] { 0.07169801f, 0.00635812f, 0.00635812f }, new[] { 1f, 0.77987266f, 0.745283f } }),
        };

        // Lawson's green creature blood for the #1439 W9-D1 proof.
        private const float GreenR = 0.32f;
        private const float GreenG = 0.44f;
        private const float GreenB = 0.06f;

        private static void WoundGraphTintPerElement()
        {
            foreach ((string element, float[][] colours) in WoundGraphColours)
            {
                for (int i = 0; i < colours.Length; i++)
                {
                    float[] a = colours[i];
                    BloodFXTintRule.TintAuthoredColor(a[0], a[1], a[2], 1f, 0f, 0f, out float rr, out float rg, out float rb);
                    Assert(Near(rr, a[0]) && Near(rg, a[1]) && Near(rb, a[2]),
                        $"{element} colour {i}: a red tint gave ({rr},{rg},{rb}), not the authored ({a[0]},{a[1]},{a[2]}).");

                    BloodFXTintRule.TintAuthoredColor(a[0], a[1], a[2], GreenR, GreenG, GreenB, out float gr, out float gg, out float gb);
                    Assert(gg > gr && gg > gb, $"{element} colour {i}: the green tint left ({gr},{gg},{gb}), which is not green-dominant.");
                }
            }
        }

        private static void BodyMarkTintPerChannel()
        {
            // Red reproduces the shipped decal material: secondary (0.51,0,0), specular (1,0.7,0.7).
            Assert(Near(BloodFXTintRule.DecalSecondaryChannel(1f), 0.51f) && BloodFXTintRule.DecalSecondaryChannel(0f) == 0f,
                "A red tint does not reproduce the decal's authored secondary colour.");
            Assert(Near(BloodFXTintRule.DecalSpecularChannel(1f), 1f) && Near(BloodFXTintRule.DecalSpecularChannel(0f), 0.7f),
                "A red tint does not reproduce the decal's authored specular colour.");

            float sr = BloodFXTintRule.DecalSecondaryChannel(GreenR);
            float sg = BloodFXTintRule.DecalSecondaryChannel(GreenG);
            float sb = BloodFXTintRule.DecalSecondaryChannel(GreenB);
            float pr = BloodFXTintRule.DecalSpecularChannel(GreenR);
            float pg = BloodFXTintRule.DecalSpecularChannel(GreenG);
            float pb = BloodFXTintRule.DecalSpecularChannel(GreenB);
            Assert(sg > sr && sg > sb, $"The green body mark's secondary ({sr},{sg},{sb}) is not green-dominant.");
            Assert(pg > pr && pg > pb, $"The green body mark's highlight ({pr},{pg},{pb}) is not green-dominant.");
        }

        // ------------------------------------------------------------------ wound helpers

        private static bool BeginWound(
            Book book,
            int key,
            Anchor anchor,
            BloodFXCreatureWoundPose pose,
            float scale,
            Tint tint,
            float distance = 5f,
            List<BloodFXCreatureStreamEnded> ended = null,
            double now = 0.0)
        {
            return book.TryBegin(
                key,
                anchor.CreatureId,
                anchor,
                anchor.Alive,
                in pose,
                distance,
                now,
                in WoundDefaults,
                true,
                scale,
                in tint,
                tint.A > 0f,
                "test",
                ended ?? new List<BloodFXCreatureStreamEnded>(),
                out _);
        }

        private static void ParkNow(Book book, int key, List<BloodFXCreatureStreamEnded> ended)
        {
            book.End(key, 0.0);
            book.Tick(BloodFXCreatureStreamLedger.EndFadeSeconds, AnchorAlive, ended);
        }

        private static BloodFXCreatureWoundPose Pose(float x, float y, float z, float dx, float dy, float dz)
        {
            return new BloodFXCreatureWoundPose(x, y, z, dx, dy, dz);
        }

        private static readonly Func<Anchor, bool> AnchorAlive = anchor => anchor.Alive;

        internal struct Tint
        {
            internal readonly float R;
            internal readonly float G;
            internal readonly float B;
            internal readonly float A;

            internal Tint(float r, float g, float b, float a)
            {
                R = r;
                G = g;
                B = b;
                A = a;
            }
        }

        /// <summary>A bone stand-in: the creature it belongs to, a world position, liveness, children.</summary>
        internal sealed class Anchor
        {
            internal readonly int CreatureId;
            internal float X;
            internal float Y;
            internal float Z;
            internal bool Alive = true;
            internal readonly List<Gush> Children = new List<Gush>();

            internal Anchor(int creatureId, float x, float y, float z)
            {
                CreatureId = creatureId;
                X = x;
                Y = y;
                Z = z;
            }

            /// <summary>Unity's Destroy: the anchor and every child under it.</summary>
            internal void Destroy()
            {
                Alive = false;
                foreach (Gush child in Children)
                    child.Alive = false;
            }
        }

        /// <summary>
        /// A pooled wound-set stand-in: its parent, local pose, world pose and tint state. Like the
        /// real set, the part on the bone dies with the anchor and the floor splash (the remnant)
        /// does not.
        /// </summary>
        internal sealed class Gush
        {
            internal object Parent;
            internal BloodFXCreatureWoundPose Pose;
            internal float FrozenX;
            internal float FrozenY;
            internal float FrozenZ;
            internal bool Alive = true;
            internal bool Active;
            internal bool Parked;
            internal bool BlockSet;
            internal int BlockWrites;
            internal Tint LastTint;
            internal float Scale;
            internal bool RemnantAlive = true;
            internal int Plays;
            internal int Releases;
            internal int ParkCalls;
            internal int Reparents;
            internal int PoseWrites;
            internal int Replays;
            internal int Sustains;
            internal int Destroys;
            internal float PlayRate = 1f;
            internal int PlayRateWrites;
            internal readonly List<BloodFXRendererTintStep> Steps = new List<BloodFXRendererTintStep>();

            // Under an anchor the world position is the anchor's plus the local offset, every frame;
            // off it, the pose frozen when it left.
            internal float WorldX => Parent is Anchor a ? a.X + Pose.X : FrozenX;
            internal float WorldY => Parent is Anchor a ? a.Y + Pose.Y : FrozenY;
            internal float WorldZ => Parent is Anchor a ? a.Z + Pose.Z : FrozenZ;
        }

        internal sealed class FakeRig : IBloodFXWoundRig<Anchor, Gush, Tint>
        {
            internal static readonly object PoolRoot = new object();
            internal const float FinishSeconds = 1.4f;
            internal readonly List<Gush> Created = new List<Gush>();
            internal float Finish = FinishSeconds;

            public Gush Create()
            {
                var gush = new Gush { Parent = PoolRoot, Parked = true };
                Created.Add(gush);
                return gush;
            }

            public bool IsUsable(Gush instance) => instance != null && instance.Alive;

            public void Attach(Gush instance, Anchor anchor, in BloodFXCreatureWoundPose pose, float scale, BloodFXRendererTintStep tintStep, in Tint tint)
            {
                Assert(instance.Alive, "Attach reached a destroyed emitter.");
                instance.Parent = anchor;
                anchor.Children.Add(instance);
                instance.Reparents++;
                instance.Pose = pose;
                instance.PoseWrites++;
                instance.Scale = scale;
                instance.Steps.Add(tintStep);
                if (tintStep == BloodFXRendererTintStep.Apply)
                {
                    instance.BlockSet = true;
                    instance.LastTint = tint;
                    instance.BlockWrites++;
                }
                else if (tintStep == BloodFXRendererTintStep.Clear)
                {
                    instance.BlockSet = false;
                    instance.BlockWrites++;
                }

                instance.Active = true;
                instance.Parked = false;
                instance.Plays++;
            }

            public void Replay(Gush instance) => instance.Replays++;

            public void Sustain(Gush instance)
            {
                Assert(instance.Alive && instance.Parent is Anchor, "Sustain reached a wound that is not open on a live bone.");
                instance.Sustains++;
            }

            public float Release(Gush instance)
            {
                Assert(instance.Alive, "Release reached a destroyed emitter.");
                instance.FrozenX = instance.WorldX;
                instance.FrozenY = instance.WorldY;
                instance.FrozenZ = instance.WorldZ;
                if (instance.Parent is Anchor anchor)
                    anchor.Children.Remove(instance);
                instance.Parent = PoolRoot;
                instance.Releases++;
                return Finish;
            }

            public void SetPlayRate(Gush instance, float playRate)
            {
                Assert(instance.Alive, "SetPlayRate reached a destroyed emitter.");
                instance.PlayRate = playRate;
                instance.PlayRateWrites++;
            }

            public void Park(Gush instance, bool clearBlock)
            {
                Assert(instance.Alive, "Park reached a destroyed emitter.");
                if (instance.Parent is Anchor anchor)
                    anchor.Children.Remove(instance);
                instance.Parent = PoolRoot;
                instance.ParkCalls++;
                if (clearBlock)
                {
                    Assert(instance.BlockSet, "Park cleared a block that was never written.");
                    instance.BlockSet = false;
                    instance.BlockWrites++;
                }

                Assert(!instance.BlockSet, "Park left a tint block behind.");
                instance.Active = false;
                instance.Parked = true;
            }

            /// <summary>Whatever is left: the whole instance, or the floor splash its anchor did not take.</summary>
            public void Destroy(Gush instance)
            {
                Assert(instance.RemnantAlive, "An instance was destroyed twice.");
                instance.Alive = false;
                instance.RemnantAlive = false;
                instance.Destroys++;
            }
        }

    }
}
