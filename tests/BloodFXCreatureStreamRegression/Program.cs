using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.BloodFX;
using static Checks;

namespace BloodFXCreatureStreamRegression
{
    /// <summary>
    /// #1439 sustained creature streams: the stream lifecycle, the per-creature and total caps,
    /// far-first eviction, the beat maths, the emission multiplier, nearest-first decal ranking with
    /// its interval and budget, round clear, dead sources, the idle timeout and the gates, executed
    /// against the production ledger linked by the csproj.
    /// </summary>
    internal static partial class Program
    {
        // Caps at their config defaults; Emission Multiplier 1 so the beat rows test the base numbers.
        private static readonly BloodFXCreatureStreamSettings Defaults = new BloodFXCreatureStreamSettings(true, 6, 12, 6, 1f);

        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("a stream opens, beats, closes, and a restart replaces it", Lifecycle);
            Run("one creature holds six streams, the seventh is refused, another creature still opens", PerCreatureCap);
            Run("a restart at the creature cap reuses its slot, and a refused restart keeps the old stream", RestartAtCap);
            Run("at the total cap a farther newcomer is refused and a nearer one evicts the farthest", GlobalCapEvictsFarthest);
            Run("beat intensity scales particles, level and decal chance", IntensityScalesBeat);
            Run("the emission multiplier scales beat particles, rate and burst probability but not decals or the level", EmissionMultiplierScalesParticles);
            Run("decals drop before particles, far before near, within interval and budget", DecalsFarBeforeNear);
            Run("round clear ends every stream and the ledger opens again", RoundClear);
            Run("a destroyed creature ends only its own streams and frees its slots", SourceDestroyed);
            Run("an unpulsed stream times out and pulses keep it alive", IdleTimeout);
            Run("end play rate: live particles longer than 0.5 s play fast enough to finish within 0.5 s, shorter ones keep normal speed, and NaN, negative, infinite or overflowing drains never speed up", EndPlayRateFinishesWithinFade);
            Run("gates refuse in order and an empty ledger never throws", Gates);
            Run("a tint asks for a recolour only with a positive alpha; Color.clear, zero and NaN keep the authored colour", TintSentinel);
            Run("pure red is the identity: every shipped LiquidBase main, secondary and specular colour comes back unchanged", PureRedTintIsIdentity);
            Run("an insect tint moves each authored colour to the tint hue and scales its saturation and value by the tint's", InsectTintMovesHue);
            Run("a black or NaN tint yields black and a grey tint yields grey (no invented hue)", NeutralTintsInventNoHue);
            Run("the renderer block is written only for a tint, cleared after a tinted play, and never touched on the authored path", RendererBlockStep);
            Run("wound: begins as a child of its anchor at the local offset, and refuses a zero or NaN pose", WoundBeginsOnAnchorAtLocalPose);
            Run("wound: follows its anchor as the anchor moves, with no re-posing by ticks or pulses", WoundFollowsMovingAnchor);
            Run("wound: pulses replay the jet, end releases it off the bone and plays its drops fast enough to finish within the end fade, and it returns to the pool for reuse at normal speed", WoundPulsesEndsAndReturnsToPool);
            Run("wound: two per creature, eight in total, and a nearer newcomer evicts the farthest", WoundCapsAndEviction);
            Run("wound: a destroyed anchor or emitter frees its slot and is never touched again", WoundAnchorDestroyed);
            Run("wound: round reset parks every wound clean, and the idle timeout closes an unpulsed one", WoundRoundResetAndTimeout);
            Run("wound: a round reset parks a fading wound back at normal play rate, and never speeds up an open one", WoundRoundResetRestoresPlayRate);
            Run("wound: the untinted path never writes a tint to the wound set, and a tinted wound's tint is cleared at park", WoundUntintedLeavesRenderers);
            Run("wound: the floor splash looks for its floor again only past 0.25 m, and body marks use the creature cap, scale clamp and final slot", WoundFloorRecheckAndMarkRule);
            Run("wound: three rounds of eight wounds reuse eight emitters", WoundPoolIsBounded);
            Run("wound: a set adopted from the round-start prewarm is the next one rented, within the idle bound, never when destroyed", WoundAdoptedSetIsRentedNext);
            Run("slash: one key cuts at most every 0.12 s, sixteen keys are remembered, and four slots play round robin", SlashIntervalAndPool);
            Run("slash: an untinted cut writes nothing, a tinted cut tints its slot, and a red cut clears a tinted slot", SlashTintSteps);
            Run("wound tint: every wound graph (gush, slash, drip, splash) keeps its authored colours under red and turns green-dominant under green", WoundGraphTintPerElement);
            Run("wound tint: the body mark decal reproduces its shipped red and turns green-dominant in every channel", BodyMarkTintPerChannel);

            if (_failed == 0)
            {
                Console.WriteLine($"BloodFX creature stream regression passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"BloodFX creature stream regression failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        // ------------------------------------------------------------------ lifecycle and caps

        private static void Lifecycle()
        {
            var ledger = new BloodFXCreatureStreamLedger<Creature>();
            var ended = new List<BloodFXCreatureStreamEnded>();
            var choir = new Creature(1);

            Assert(Begin(ledger, 10, choir, 5f, 0.0, Defaults, ended), "A valid stream was refused.");
            Assert(ledger.IsOpen(10) && ledger.Count == 1, "An opened stream was not open.");

            Assert(ledger.TryPulse(10, 1f, 0.1, 0.99, true, in Defaults, out BloodFXCreatureStreamBeat beat),
                "A beat on an open stream did nothing.");
            Assert(beat.Particles == BloodFXCreatureStreamLedger.MaxBeatParticles,
                $"A full beat emitted {beat.Particles} particles, not {BloodFXCreatureStreamLedger.MaxBeatParticles}.");

            Assert(ledger.End(10), "Ending an open stream reported nothing open.");
            Assert(!ledger.IsOpen(10) && ledger.Count == 0, "An ended stream stayed open.");
            Assert(!ledger.TryPulse(10, 1f, 0.2, 0.0, true, in Defaults, out _), "A beat after the end still drew.");
            Assert(!ledger.End(10), "Ending a closed stream reported an open one.");

            Assert(Begin(ledger, 20, choir, 5f, 1.0, Defaults, ended), "A fresh stream was refused.");
            ledger.TryPulse(20, 1f, 1.5, 0.99, true, in Defaults, out _);
            ended.Clear();
            Assert(Begin(ledger, 20, choir, 4f, 1.6, Defaults, ended), "Beginning an open key again was refused.");
            Assert(ledger.Count == 1 && ledger.CountFor(choir.Id) == 1, "A restarted key counted twice.");
            AssertEnded(ended, new[] { 20 }, BloodFXCreatureStreamLedger.ReasonRestarted, "A restart did not end the old stream.");
            Assert(Near(ledger.EmissionLevel(20, 1.6), BloodFXCreatureStreamLedger.IdleDripLevel),
                "A restarted stream kept the old stream's beat.");
        }

        private static void PerCreatureCap()
        {
            var ledger = new BloodFXCreatureStreamLedger<Creature>();
            var ended = new List<BloodFXCreatureStreamEnded>();
            var first = new Creature(1);
            var second = new Creature(2);

            for (int pipe = 0; pipe < 6; pipe++)
                Assert(Begin(ledger, pipe, first, 1f + pipe, 0.0, Defaults, ended), $"Pipe {pipe} of six was refused.");

            Assert(!ledger.TryBegin(6, first.Id, first, true, true, 1f, 0.0, in Defaults, true, ended, out BloodFXCreatureStreamRefusal refusal),
                "A seventh stream on one creature opened.");
            Assert(refusal == BloodFXCreatureStreamRefusal.CreatureCap, $"The seventh stream was refused as {refusal}, not CreatureCap.");
            Assert(ended.Count == 0 && ledger.CountFor(first.Id) == 6, "The per-creature cap evicted a stream.");

            Assert(Begin(ledger, 100, second, 50f, 0.0, Defaults, ended), "A second creature could not open a stream.");
        }

        private static void RestartAtCap()
        {
            var ledger = new BloodFXCreatureStreamLedger<Creature>();
            var ended = new List<BloodFXCreatureStreamEnded>();
            var first = new Creature(1);
            var second = new Creature(2);

            for (int pipe = 0; pipe < 6; pipe++)
            {
                Begin(ledger, pipe, first, 1f + pipe, 0.0, Defaults, ended);
                Begin(ledger, 10 + pipe, second, 1f + pipe, 0.0, Defaults, ended);
            }

            ended.Clear();
            Assert(Begin(ledger, 2, first, 2f, 1.0, Defaults, ended), "Restarting a key on its own full creature was refused.");
            Assert(ledger.Count == 12 && ledger.CountFor(first.Id) == 6, "A restart at the creature cap did not reuse its own slot.");
            AssertEnded(ended, new[] { 2 }, BloodFXCreatureStreamLedger.ReasonRestarted, "A restart at the cap did not end only the old stream.");

            ledger.TryPulse(3, 1f, 1.5, 0.99, true, in Defaults, out _);
            float before = ledger.EmissionLevel(3, 1.6);
            ended.Clear();
            Assert(!ledger.TryBegin(3, second.Id, second, true, true, 1f, 1.6, in Defaults, true, ended, out BloodFXCreatureStreamRefusal refusal),
                "Restarting a key on another creature that is at its cap opened.");
            Assert(refusal == BloodFXCreatureStreamRefusal.CreatureCap, $"The refused restart was refused as {refusal}, not CreatureCap.");
            Assert(ended.Count == 0 && ledger.IsOpen(3) && ledger.CountFor(first.Id) == 6 && ledger.CountFor(second.Id) == 6,
                "A refused restart closed the old stream or moved a slot.");
            Assert(Near(ledger.EmissionLevel(3, 1.6), before), "A refused restart reset the old stream's beat.");
        }

        private static void GlobalCapEvictsFarthest()
        {
            var ledger = new BloodFXCreatureStreamLedger<Creature>();
            var ended = new List<BloodFXCreatureStreamEnded>();
            var first = new Creature(1);
            var second = new Creature(2);
            var third = new Creature(3);

            for (int pipe = 0; pipe < 6; pipe++)
            {
                Begin(ledger, pipe, first, 1f + pipe, 0.0, Defaults, ended);
                Begin(ledger, 10 + pipe, second, 7f + pipe, 0.0, Defaults, ended);
            }

            Assert(ledger.Count == 12, $"Two full creatures opened {ledger.Count} streams, not 12.");

            Assert(!ledger.TryBegin(20, third.Id, third, true, true, 20f, 1.0, in Defaults, true, ended, out BloodFXCreatureStreamRefusal refusal),
                "A newcomer farther than every open stream opened at the cap.");
            Assert(refusal == BloodFXCreatureStreamRefusal.GlobalCap, $"The far newcomer was refused as {refusal}, not GlobalCap.");
            Assert(ended.Count == 0 && ledger.Count == 12, "A refused far newcomer evicted a stream.");

            Assert(Begin(ledger, 21, third, 3f, 1.0, Defaults, ended), "A newcomer nearer than the farthest stream was refused.");
            AssertEnded(ended, new[] { 15 }, BloodFXCreatureStreamLedger.ReasonEvictedFar, "The nearer newcomer did not evict exactly the farthest stream.");
            Assert(ledger.Count == 12 && !ledger.IsOpen(15) && ledger.IsOpen(21), "Eviction did not swap the farthest stream for the newcomer.");

            ended.Clear();
            Assert(!ledger.TryBegin(22, third.Id, third, true, true, 11f, 1.0, in Defaults, true, ended, out refusal),
                "A newcomer as far as the farthest stream evicted it.");
            Assert(refusal == BloodFXCreatureStreamRefusal.GlobalCap && ended.Count == 0, "A tie with the farthest stream was not refused.");
        }

        // ------------------------------------------------------------------ beats

        private static void IntensityScalesBeat()
        {
            Assert(BloodFXCreatureStreamLedger.BeatParticles(0.25f, 1f) < BloodFXCreatureStreamLedger.BeatParticles(1f, 1f),
                "A light beat emitted as many particles as a full one.");
            Assert(BloodFXCreatureStreamLedger.BeatParticles(0f, 1f) == 0, "A zero beat emitted particles.");

            var ledger = new BloodFXCreatureStreamLedger<Creature>();
            var ended = new List<BloodFXCreatureStreamEnded>();
            var choir = new Creature(1);
            Begin(ledger, 1, choir, 2f, 0.0, Defaults, ended);
            Begin(ledger, 2, choir, 3f, 0.0, Defaults, ended);
            Begin(ledger, 3, choir, 4f, 0.0, Defaults, ended);

            Assert(Near(ledger.EmissionLevel(3, 5.0), BloodFXCreatureStreamLedger.IdleDripLevel),
                "A never-pulsed stream did not sit at the idle drip.");

            ledger.TryPulse(1, 1f, 1.0, 0.5, true, in Defaults, out BloodFXCreatureStreamBeat full);
            ledger.TryPulse(2, 0.25f, 1.0, 0.5, true, in Defaults, out BloodFXCreatureStreamBeat light);
            Assert(full.Particles > light.Particles && light.Particles > 0, "Beat particles did not follow intensity.");
            Assert(full.PlaceDecal, "A full beat with roll 0.5 placed no decal.");
            Assert(!light.PlaceDecal, "A quarter beat with roll 0.5 placed a decal.");

            float fullLevel = ledger.EmissionLevel(1, 1.1);
            float lightLevel = ledger.EmissionLevel(2, 1.1);
            Assert(fullLevel > lightLevel && lightLevel > BloodFXCreatureStreamLedger.IdleDripLevel
                && BloodFXCreatureStreamLedger.IdleDripLevel > 0f,
                $"Emission after a beat did not follow intensity (full {fullLevel}, light {lightLevel}).");
            Assert(Near(ledger.EmissionLevel(1, 1.0 + BloodFXCreatureStreamLedger.BeatDecaySeconds), BloodFXCreatureStreamLedger.IdleDripLevel),
                "A beat had not decayed to the idle drip after BeatDecaySeconds.");

            foreach (float bad in new[] { float.NaN, -1f })
            {
                Assert(ledger.TryPulse(3, bad, 2.0, 0.0, true, in Defaults, out BloodFXCreatureStreamBeat beat), "A bad intensity beat was dropped.");
                Assert(beat.Particles == 0 && !beat.PlaceDecal && Near(beat.Level, BloodFXCreatureStreamLedger.IdleDripLevel),
                    $"Intensity {bad} did not behave as 0 (particles {beat.Particles}, decal {beat.PlaceDecal}, level {beat.Level}).");
            }
        }

        private static void EmissionMultiplierScalesParticles()
        {
            Assert(BloodFXCreatureStreamLedger.BeatParticles(1f, 1f) == 24,
                "A full beat under Emission Multiplier 1 did not emit the base 24 particles.");
            Assert(BloodFXCreatureStreamLedger.BeatParticles(1f, 4f) == 96,
                "A full beat under Emission Multiplier 4 did not emit 96 particles.");
            Assert(BloodFXCreatureStreamLedger.BeatParticles(0f, 4f) == 0,
                "A zero beat under Emission Multiplier 4 emitted particles.");

            var heavy = new BloodFXCreatureStreamSettings(true, 6, 12, 6, 4f);
            var ledger = new BloodFXCreatureStreamLedger<Creature>();
            var ended = new List<BloodFXCreatureStreamEnded>();
            var choir = new Creature(1);
            Begin(ledger, 1, choir, 1f, 0.0, heavy, ended);
            Assert(ledger.TryPulse(1, 1f, 1.0, 0.99, true, in heavy, out BloodFXCreatureStreamBeat heavyBeat)
                   && heavyBeat.Particles == 96,
                "A full beat on a stream under Emission Multiplier 4 did not emit 96 particles.");

            float idle = BloodFXCreatureStreamLedger.IdleDripLevel;
            Assert(Near(BloodFXCreatureStreamLedger.RateScale(idle, 4f), idle * 4f)
                   && Near(BloodFXCreatureStreamLedger.RateScale(1f, 4f), 4f)
                   && Near(BloodFXCreatureStreamLedger.RateScale(0.5f, 1f), 0.5f),
                "Stream rate over time was not the level x the Emission Multiplier.");

            Assert(BloodFXCreatureStreamLedger.BurstProbability(1f, 1f, 4f) == 1f,
                "A certain burst at full level under Emission Multiplier 4 was not clamped to probability 1.");
            Assert(Near(BloodFXCreatureStreamLedger.BurstProbability(1f, idle, 4f), 1f * idle * 4f),
                "An idle burst under Emission Multiplier 4 did not fire at authored x 0.08 x 4.");

            Assert(new BloodFXCreatureStreamSettings(true, 6, 12, 6, 0.5f).EmissionMultiplier == 1f,
                "An Emission Multiplier of 0.5 was not raised to 1.");
            Assert(new BloodFXCreatureStreamSettings(true, 6, 12, 6, 20f).EmissionMultiplier == 10f,
                "An Emission Multiplier of 20 was not lowered to 10.");
            Assert(new BloodFXCreatureStreamSettings(true, 6, 12, 6, float.NaN).EmissionMultiplier == 4f,
                "An Emission Multiplier of NaN did not read as the default 4.");

            // The same beat (intensity 0.6, decal chance 0.45) under multipliers 1 and 10, across
            // rolls on both sides of the chance: decals and level must not move.
            var thin = new BloodFXCreatureStreamSettings(true, 6, 12, 6, 1f);
            var thick = new BloodFXCreatureStreamSettings(true, 6, 12, 6, 10f);
            int placed = 0;
            int skipped = 0;
            foreach (double roll in new[] { 0.0, 0.3, 0.44, 0.46, 0.9 })
            {
                var thinLedger = new BloodFXCreatureStreamLedger<Creature>();
                var thickLedger = new BloodFXCreatureStreamLedger<Creature>();
                Begin(thinLedger, 1, choir, 1f, 0.0, thin, ended);
                Begin(thickLedger, 1, choir, 1f, 0.0, thick, ended);
                thinLedger.TryPulse(1, 0.6f, 1.0, roll, true, in thin, out BloodFXCreatureStreamBeat thinBeat);
                thickLedger.TryPulse(1, 0.6f, 1.0, roll, true, in thick, out BloodFXCreatureStreamBeat thickBeat);
                Assert(thinBeat.PlaceDecal == thickBeat.PlaceDecal,
                    $"At roll {roll} Emission Multiplier 10 changed whether the beat placed a decal.");
                Assert(thinBeat.Level == thickBeat.Level,
                    $"At roll {roll} Emission Multiplier 10 changed the beat level ({thinBeat.Level} vs {thickBeat.Level}).");
                if (thinBeat.PlaceDecal)
                    placed++;
                else
                    skipped++;
            }

            Assert(placed > 0 && skipped > 0, $"The decal comparison never split (placed {placed}, skipped {skipped}).");
        }

        private static void DecalsFarBeforeNear()
        {
            var ledger = new BloodFXCreatureStreamLedger<Creature>();
            var ended = new List<BloodFXCreatureStreamEnded>();
            var first = new Creature(1);
            var second = new Creature(2);
            for (int pipe = 0; pipe < 4; pipe++)
            {
                Begin(ledger, pipe, first, 1f + pipe, 0.0, Defaults, ended);
                Begin(ledger, 4 + pipe, second, 5f + pipe, 0.0, Defaults, ended);
            }

            var decals = new List<int>();
            for (int key = 0; key < 8; key++)
            {
                ledger.TryPulse(key, 1f, 1.0, 0.0, true, in Defaults, out BloodFXCreatureStreamBeat beat);
                Assert(beat.Particles > 0, $"Stream {key} lost its particles to the decal budget.");
                if (beat.PlaceDecal)
                    decals.Add(key);
            }

            AssertSequence(decals, new[] { 0, 1, 2, 3, 4, 5 }, "Only the six nearest streams should place decals.");

            // The farthest stream walks up to the camera and takes a decal slot from the new sixth.
            ledger.UpdateDistance(7, 0.5f);
            decals.Clear();
            for (int key = 0; key < 8; key++)
            {
                ledger.TryPulse(key, 1f, 2.0, 0.0, true, in Defaults, out BloodFXCreatureStreamBeat beat);
                if (beat.PlaceDecal)
                    decals.Add(key);
            }

            AssertSequence(decals, new[] { 0, 1, 2, 3, 4, 7 }, "Decal rank did not follow the latest viewer distance.");

            Assert(ledger.TryPulse(0, 1f, 3.0, 0.0, false, in Defaults, out BloodFXCreatureStreamBeat outOfRange)
                   && !outOfRange.PlaceDecal && outOfRange.Particles > 0,
                "A stream beyond the viewer range placed a decal or lost its particles.");

            var single = new BloodFXCreatureStreamLedger<Creature>();
            Begin(single, 1, first, 1f, 0.0, Defaults, ended);
            double[] times = { 0.0, 0.1, 0.3, 0.6, 0.9, 1.2, 5.0 };
            bool[] expected = { true, false, true, true, true, false, false };
            for (int i = 0; i < times.Length; i++)
            {
                single.TryPulse(1, 1f, times[i], 0.0, true, in Defaults, out BloodFXCreatureStreamBeat beat);
                Assert(beat.PlaceDecal == expected[i],
                    $"At {times[i]} s the stream {(beat.PlaceDecal ? "placed" : "skipped")} a decal; the 0.25 s interval or the 4-spray budget broke.");
            }

            var none = new BloodFXCreatureStreamSettings(true, 6, 12, 0, 1f);
            var zero = new BloodFXCreatureStreamLedger<Creature>();
            Begin(zero, 1, first, 1f, 0.0, none, ended);
            zero.TryPulse(1, 1f, 0.0, 0.0, true, in none, out BloodFXCreatureStreamBeat noDecal);
            Assert(!noDecal.PlaceDecal && noDecal.Particles > 0, "Decal Streams 0 still placed a decal or dropped particles.");
        }

        // ------------------------------------------------------------------ closing

        private static void RoundClear()
        {
            var ledger = new BloodFXCreatureStreamLedger<Creature>();
            var ended = new List<BloodFXCreatureStreamEnded>();
            var choir = new Creature(1);
            for (int pipe = 0; pipe < 3; pipe++)
                Begin(ledger, pipe, choir, 1f, 0.0, Defaults, ended);

            ended.Clear();
            ledger.ClearAll("round clear", ended);
            AssertEnded(ended, new[] { 0, 1, 2 }, "round clear", "Round clear did not end every stream.");
            Assert(ledger.Count == 0 && ledger.CountFor(choir.Id) == 0, "A stream survived round clear.");
            Assert(!ledger.TryPulse(1, 1f, 1.0, 0.0, true, in Defaults, out _), "A beat after round clear still drew.");

            Assert(Begin(ledger, 1, choir, 1f, 2.0, Defaults, ended), "No stream could open after round clear.");
        }

        private static void SourceDestroyed()
        {
            var ledger = new BloodFXCreatureStreamLedger<Creature>();
            var ended = new List<BloodFXCreatureStreamEnded>();
            var doomed = new Creature(1);
            var survivor = new Creature(2);
            for (int pipe = 0; pipe < 6; pipe++)
            {
                Begin(ledger, pipe, doomed, 1f, 0.0, Defaults, ended);
                Begin(ledger, 10 + pipe, survivor, 2f, 0.0, Defaults, ended);
            }

            doomed.Alive = false;
            ended.Clear();
            ledger.Tick(1.0, creature => creature.Alive, ended);
            AssertEnded(ended, new[] { 0, 1, 2, 3, 4, 5 }, BloodFXCreatureStreamLedger.ReasonSourceDestroyed,
                "A destroyed creature did not end exactly its own streams.");
            Assert(ledger.CountFor(doomed.Id) == 0 && ledger.CountFor(survivor.Id) == 6, "The surviving creature lost streams.");

            var replacement = new Creature(3);
            for (int pipe = 0; pipe < 6; pipe++)
                Assert(Begin(ledger, 20 + pipe, replacement, 1f, 1.0, Defaults, ended), "The destroyed creature's slots were not freed.");
        }

        private static void IdleTimeout()
        {
            var ledger = new BloodFXCreatureStreamLedger<Creature>();
            var ended = new List<BloodFXCreatureStreamEnded>();
            var choir = new Creature(1);
            double timeout = BloodFXCreatureStreamLedger.IdleTimeoutSeconds;

            Begin(ledger, 1, choir, 1f, 0.0, Defaults, ended);
            Begin(ledger, 2, choir, 1f, 0.0, Defaults, ended);
            ledger.TryPulse(2, 0.5f, 20.0, 0.9, true, in Defaults, out _);

            ended.Clear();
            ledger.Tick(timeout - 0.1, creature => creature.Alive, ended);
            Assert(ended.Count == 0 && ledger.Count == 2, "A stream timed out before IdleTimeoutSeconds.");

            ledger.Tick(timeout, creature => creature.Alive, ended);
            AssertEnded(ended, new[] { 1 }, BloodFXCreatureStreamLedger.ReasonIdleTimeout, "An unpulsed stream did not time out.");
            Assert(ledger.IsOpen(2), "A pulsed stream timed out from its open time.");

            ended.Clear();
            ledger.Tick(20.0 + timeout, creature => creature.Alive, ended);
            AssertEnded(ended, new[] { 2 }, BloodFXCreatureStreamLedger.ReasonIdleTimeout, "A stream did not time out after its last pulse.");
        }

        private static void EndPlayRateFinishesWithinFade()
        {
            float drainEnd = BloodFXCreatureStreamLedger.EndDrainSeconds;
            float fade = BloodFXCreatureStreamLedger.EndFadeSeconds;

            // 2.2 s is the wound set's longest authored lifetime (VFX_DrippingHigh's long drip).
            foreach (float drain in new[] { 2.2f, 2.5f, 9f, fade })
            {
                float rate = BloodFXCreatureStreamLedger.EndPlayRate(drain);
                Assert(rate > 1f && drain / rate <= drainEnd + 1e-5f,
                    $"Live particles needing {drain} s played at {rate} and took {drain / rate} s, past {drainEnd} s.");
            }

            foreach (float drain in new[] { 0f, 0.3f, drainEnd })
                Assert(BloodFXCreatureStreamLedger.EndPlayRate(drain) == 1f, $"Live particles needing {drain} s, within {drainEnd} s, were sped up.");

            foreach (float drain in new[] { float.NaN, -1f, float.PositiveInfinity, float.MaxValue })
                Assert(BloodFXCreatureStreamLedger.EndPlayRate(drain) == 1f, $"A drain of {drain} s changed the play rate.");
        }

        private static void Gates()
        {
            var ledger = new BloodFXCreatureStreamLedger<Creature>();
            var ended = new List<BloodFXCreatureStreamEnded>();
            var choir = new Creature(1);
            var off = new BloodFXCreatureStreamSettings(false, 6, 12, 6, 1f);

            Expect(ledger, 1, choir, true, true, off, false, BloodFXCreatureStreamRefusal.Disabled, "Disabled streams");
            Expect(ledger, 1, null, false, false, off, false, BloodFXCreatureStreamRefusal.Disabled, "Disabled streams with every other gate failing");
            Expect(ledger, 1, choir, true, true, Defaults, false, BloodFXCreatureStreamRefusal.Unavailable, "A missing chute");
            Expect(ledger, 1, null, true, true, Defaults, true, BloodFXCreatureStreamRefusal.InvalidSource, "A null source");
            Expect(ledger, 1, choir, false, true, Defaults, true, BloodFXCreatureStreamRefusal.InvalidSource, "A destroyed source");
            Expect(ledger, 1, choir, true, false, Defaults, true, BloodFXCreatureStreamRefusal.InvalidPose, "A failed first pose");
            Assert(ledger.Count == 0 && ended.Count == 0, "A refused stream opened or closed something.");

            var empty = new BloodFXCreatureStreamLedger<Creature>();
            Assert(!empty.TryPulse(5, 1f, 0.0, 0.0, true, in Defaults, out _), "A beat on an empty ledger drew.");
            Assert(!empty.End(5), "Ending on an empty ledger reported a stream.");
            empty.ClearAll("round clear", ended);
            empty.ClearAll("round clear", null);
            empty.Tick(100.0, creature => creature.Alive, ended);
            empty.Tick(100.0, null, null);
            empty.UpdateDistance(5, 1f);
            Assert(ended.Count == 0 && empty.EmissionLevel(5, 0.0) == 0f, "An empty ledger reported a stream.");
        }

        // ------------------------------------------------------------------ stream tint (#1439)

        private static void TintSentinel()
        {
            Assert(!BloodFXTintRule.IsTinted(0f), "Color.clear's alpha 0 asked for a recolour.");
            Assert(!BloodFXTintRule.IsTinted(-0.5f), "A negative alpha asked for a recolour.");
            Assert(!BloodFXTintRule.IsTinted(float.NaN), "A NaN alpha asked for a recolour.");
            Assert(BloodFXTintRule.IsTinted(1f), "An opaque tint did not ask for a recolour.");
            Assert(BloodFXTintRule.IsTinted(0.01f), "A faint but positive tint did not ask for a recolour.");
        }

        // ------------------------------------------------------------------ particle tint (#1439)

        // The shipped Shader_LiquidBase colours: M_LiquiBaseOpac / M_SplashDripping / M_LiquiBase_02
        // main and secondary, the mist material's main and secondary, and the two specular whites.
        private static readonly float[][] ShippedLiquidBaseColors =
        {
            new[] { 0.42352942f, 0.13333334f, 0.13333334f },
            new[] { 0.35686275f, 0f, 0f },
            new[] { 0.60f, 0.07f, 0.07f },
            new[] { 0.78f, 0.10f, 0.09f },
            new[] { 1f, 0.8117648f, 0.61960787f },
            new[] { 1f, 1f, 1f },
        };

        private static void PureRedTintIsIdentity()
        {
            foreach (float[] authored in ShippedLiquidBaseColors)
            {
                BloodFXTintRule.TintAuthoredColor(
                    authored[0], authored[1], authored[2], 1f, 0f, 0f, out float r, out float g, out float b);
                Assert(Near(r, authored[0]) && Near(g, authored[1]) && Near(b, authored[2]),
                    $"Pure red moved {Rgb(authored[0], authored[1], authored[2])} to {Rgb(r, g, b)}.");
            }
        }

        private static void InsectTintMovesHue()
        {
            const float tr = 0.32f, tg = 0.44f, tb = 0.06f;
            ReferenceHsv(tr, tg, tb, out double tintHue, out double tintSaturation, out double tintValue);

            // M_LiquiBase_02's main and secondary: both pure-red hue, so the result is the tint's hue.
            for (int i = 0; i < 2; i++)
            {
                float[] authored = ShippedLiquidBaseColors[i];
                ReferenceHsv(authored[0], authored[1], authored[2], out _, out double saturation, out double value);

                BloodFXTintRule.TintAuthoredColor(
                    authored[0], authored[1], authored[2], tr, tg, tb, out float r, out float g, out float b);
                ReferenceHsv(r, g, b, out double outHue, out double outSaturation, out double outValue);

                string what = $"{Rgb(authored[0], authored[1], authored[2])} under the insect tint became {Rgb(r, g, b)}";
                Assert(g > r && g > b, $"{what}: green is not its largest channel.");
                Assert(Math.Abs(outHue - tintHue) < 0.0001, $"{what}: hue {outHue:0.####}, not the tint's {tintHue:0.####}.");
                Assert(Math.Abs(outSaturation - saturation * tintSaturation) < 0.0001,
                    $"{what}: saturation {outSaturation:0.####}, not {saturation * tintSaturation:0.####}.");
                Assert(Math.Abs(outValue - value * tintValue) < 0.0001,
                    $"{what}: value {outValue:0.####}, not {value * tintValue:0.####}.");
            }
        }

        private static void NeutralTintsInventNoHue()
        {
            foreach (float[] authored in ShippedLiquidBaseColors)
            {
                float max = Math.Max(authored[0], Math.Max(authored[1], authored[2]));
                string source = Rgb(authored[0], authored[1], authored[2]);

                BloodFXTintRule.TintAuthoredColor(authored[0], authored[1], authored[2], 0f, 0f, 0f, out float r, out float g, out float b);
                Assert(r == 0f && g == 0f && b == 0f, $"A black tint turned {source} into {Rgb(r, g, b)}, not black.");

                BloodFXTintRule.TintAuthoredColor(
                    authored[0], authored[1], authored[2], float.NaN, float.NaN, float.NaN, out r, out g, out b);
                Assert(r == 0f && g == 0f && b == 0f, $"A NaN tint turned {source} into {Rgb(r, g, b)}, not black.");

                BloodFXTintRule.TintAuthoredColor(authored[0], authored[1], authored[2], 0.5f, 0.5f, 0.5f, out r, out g, out b);
                Assert(Near(r, g) && Near(g, b), $"A grey tint gave {source} a hue: {Rgb(r, g, b)}.");
                Assert(Near(r, max * 0.5f), $"A grey tint turned {source} into {Rgb(r, g, b)}, not grey {max * 0.5f:0.####}.");
            }
        }

        private static void RendererBlockStep()
        {
            Assert(BloodFXTintRule.RendererStep(true, false) == BloodFXRendererTintStep.Apply,
                "A tinted play on a never-tinted renderer did not write its block.");
            Assert(BloodFXTintRule.RendererStep(true, true) == BloodFXRendererTintStep.Apply,
                "A tinted play on a renderer still carrying an earlier tint did not rewrite its block.");
            Assert(BloodFXTintRule.RendererStep(false, true) == BloodFXRendererTintStep.Clear,
                "An authored play after a tinted one left the tint block on the renderer.");
            Assert(BloodFXTintRule.RendererStep(false, false) == BloodFXRendererTintStep.Leave,
                "An authored play on a never-tinted renderer touched its property block.");
        }

        // ------------------------------------------------------------------ helpers

        private static bool Begin(
            BloodFXCreatureStreamLedger<Creature> ledger,
            int key,
            Creature creature,
            float distance,
            double now,
            in BloodFXCreatureStreamSettings settings,
            List<BloodFXCreatureStreamEnded> ended)
        {
            return ledger.TryBegin(key, creature.Id, creature, true, true, distance, now, in settings, true, ended, out _);
        }

        private static void Expect(
            BloodFXCreatureStreamLedger<Creature> ledger,
            int key,
            Creature creature,
            bool sourceAlive,
            bool poseValid,
            in BloodFXCreatureStreamSettings settings,
            bool chuteAvailable,
            BloodFXCreatureStreamRefusal expected,
            string what)
        {
            bool opened = ledger.TryBegin(
                key, creature?.Id ?? 0, creature, sourceAlive, poseValid, 1f, 0.0, in settings, chuteAvailable, null,
                out BloodFXCreatureStreamRefusal refusal);
            Assert(!opened && refusal == expected, $"{what} opened={opened} refusal={refusal}, expected a {expected} refusal.");
        }

        private static void AssertEnded(List<BloodFXCreatureStreamEnded> ended, int[] keys, string reason, string message)
        {
            var actual = new List<int>();
            for (int i = 0; i < ended.Count; i++)
            {
                Assert(ended[i].Reason == reason, $"{message} Stream {ended[i].Key} ended as '{ended[i].Reason}', not '{reason}'.");
                actual.Add(ended[i].Key);
            }

            actual.Sort();
            AssertSequence(actual, keys, message);
        }

        private static bool Near(float a, float b)
        {
            return Math.Abs(a - b) < 0.0001f;
        }

        /// <summary>
        /// Textbook hexcone RGB to HSV in doubles, written apart from the production conversion so
        /// the tint rows check the rule against an independent reading of hue, saturation and value.
        /// </summary>
        private static void ReferenceHsv(double r, double g, double b, out double h, out double s, out double v)
        {
            double max = Math.Max(r, Math.Max(g, b));
            double min = Math.Min(r, Math.Min(g, b));
            double delta = max - min;
            v = max;
            s = max > 0 ? delta / max : 0;
            if (delta <= 0)
            {
                h = 0;
                return;
            }

            double sextant;
            if (max == r)
                sextant = (g - b) / delta;
            else if (max == g)
                sextant = 2 + (b - r) / delta;
            else
                sextant = 4 + (r - g) / delta;

            h = sextant / 6;
            if (h < 0)
                h += 1;
        }

        private static string Rgb(float r, float g, float b)
        {
            return $"({r:0.####},{g:0.####},{b:0.####})";
        }

        private static void AssertSequence<T>(IReadOnlyList<T> actual, IReadOnlyList<T> expected, string message)
        {
            bool same = actual.Count == expected.Count;
            for (int i = 0; same && i < actual.Count; i++)
                same = EqualityComparer<T>.Default.Equals(actual[i], expected[i]);

            Assert(same, $"{message} Got [{string.Join(", ", actual)}], expected [{string.Join(", ", expected)}].");
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine($"PASS: {name}");
            }
            catch (Exception ex)
            {
                _failed++;
                Console.Error.WriteLine($"FAIL: {name}: {ex.Message}");
            }
        }

        /// <summary>A creature root stand-in: an id the ledger groups by and a liveness flag.</summary>
        private sealed class Creature
        {
            internal readonly int Id;
            internal bool Alive = true;

            internal Creature(int id)
            {
                Id = id;
            }
        }
    }
}
