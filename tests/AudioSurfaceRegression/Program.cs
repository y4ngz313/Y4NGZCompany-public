using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;
using static Checks;

namespace Y4NGZCompany.Tests.AudioSurfaceRegression
{
    internal static class Program
    {
        private static int Main()
        {
            ValidatePerformanceReportCueClips();
            ValidatePerformanceReportCueMix();
            ValidateReportCueBoostRange();
            ValidateReportCueBoostLimitsThePeak();
            ValidateReportCueBoostIsACleanGainBelowFullScale();
            ValidateReportCueBoostCacheLifetime();

            Console.WriteLine("Audio surface regression tests passed.");
            return 0;
        }

        /// <summary>
        /// Each report cue plays its own vanilla HUDManager clip: a cell's reveal the ship computer's bleep, a count's
        /// settle the HUD tip chime, a passing grade the rank-up sting, and a failure the rank-down sting.
        /// </summary>
        private static void ValidatePerformanceReportCueClips()
        {
            var expected = new Dictionary<PerformanceReportCue, PerformanceReportClip>
            {
                [PerformanceReportCue.Reveal] = PerformanceReportClip.ComputerBeep4,
                [PerformanceReportCue.Settle] = PerformanceReportClip.TipsHUD2,
                [PerformanceReportCue.Grade] = PerformanceReportClip.LevelUp,
                [PerformanceReportCue.Failure] = PerformanceReportClip.LevelDown,
            };
            foreach (KeyValuePair<PerformanceReportCue, PerformanceReportClip> pin in expected)
            {
                PerformanceReportClip clip = PerformanceReportAudioPolicy.Clip(pin.Key);
                Assert(clip == pin.Value, $"The {pin.Key} cue must play {pin.Value}, got {clip}.");
            }
        }

        /// <summary>
        /// The report plays vanilla's own HUD clips at the scale vanilla plays them (PlayOneShot with no scale, 1), and
        /// the player's HUD audio keys mute and scale it.
        /// </summary>
        private static void ValidatePerformanceReportCueMix()
        {
            foreach (PerformanceReportCue cue in Enum.GetValues(typeof(PerformanceReportCue)))
            {
                float gain = PerformanceReportAudioPolicy.Gain(cue);
                Assert(gain > 0f && gain <= 1f && gain == 1f,
                    $"The {cue} cue must play at vanilla's own scale for its clip (1, UIAudio.PlayOneShot with no scale), got {gain}.");
            }

            PerformanceReportClip failure = PerformanceReportAudioPolicy.Clip(PerformanceReportCue.Failure);
            Assert(failure != PerformanceReportAudioPolicy.Clip(PerformanceReportCue.Reveal)
                   && failure != PerformanceReportAudioPolicy.Clip(PerformanceReportCue.Settle)
                   && failure != PerformanceReportAudioPolicy.Clip(PerformanceReportCue.Grade),
                "A failure must not sound like a reveal, a settle or a passing grade.");

            const float gainForVolume = 0.25f;
            Assert(PerformanceReportAudioPolicy.EffectiveVolume(gainForVolume, false, 1f) == 0f,
                "The report must be silent while the HUD audio is off.");
            Assert(PerformanceReportAudioPolicy.EffectiveVolume(gainForVolume, true, 0f) == 0f
                   && PerformanceReportAudioPolicy.EffectiveVolume(gainForVolume, true, -1f) == 0f
                   && PerformanceReportAudioPolicy.EffectiveVolume(gainForVolume, true, float.NaN) == 0f,
                "A zero, negative or NaN HUD audio volume must be silence.");
            Assert(PerformanceReportAudioPolicy.EffectiveVolume(gainForVolume, true, 4f) == gainForVolume,
                "The HUD audio volume must clamp to 1, never lifting a cue past its gain.");
            Assert(Math.Abs(PerformanceReportAudioPolicy.EffectiveVolume(gainForVolume, true, 0.5f) - gainForVolume * 0.5f) < 1e-6f,
                "The HUD audio volume must scale the cue's gain.");
        }

        /// <summary>
        /// [Contract HUD Audio] Report Cue Boost ships a default inside its range, 1 (vanilla) to 4, and the
        /// value read at each cue is clamped to that range.
        /// </summary>
        private static void ValidateReportCueBoostRange()
        {
            Assert(PerformanceReportAudioPolicy.MinReportCueBoost == 1f && PerformanceReportAudioPolicy.MaxReportCueBoost == 4f,
                $"Report Cue Boost must range 1 (vanilla) to 4, got {PerformanceReportAudioPolicy.MinReportCueBoost} to {PerformanceReportAudioPolicy.MaxReportCueBoost}.");
            float shipped = PerformanceReportAudioPolicy.DefaultReportCueBoost;
            Assert(shipped == 2f && shipped >= PerformanceReportAudioPolicy.MinReportCueBoost && shipped <= PerformanceReportAudioPolicy.MaxReportCueBoost,
                $"Report Cue Boost must default to 2, inside its range, got {shipped}.");
            Assert(PerformanceReportAudioPolicy.ClampReportCueBoost(float.NaN) == 1f
                   && PerformanceReportAudioPolicy.ClampReportCueBoost(0.5f) == 1f
                   && PerformanceReportAudioPolicy.ClampReportCueBoost(9f) == 4f
                   && PerformanceReportAudioPolicy.ClampReportCueBoost(2.5f) == 2.5f,
                "A NaN or low Report Cue Boost must play vanilla's level (1), a high one 4, and one in range as set.");
        }

        /// <summary>
        /// A boost that would push a clip past full scale scales the whole clip to a 0.98 peak instead: the
        /// waveform keeps its shape and no sample is clipped.
        /// </summary>
        private static void ValidateReportCueBoostLimitsThePeak()
        {
            float[] source = { 0.1f, -0.8f, 0.4f, 0f, 0.25f, -0.05f };
            float[] samples = (float[])source.Clone();
            float gain = PerformanceReportAudioPolicy.ApplyBoost(samples, 2f);

            float peak = 0f;
            foreach (float sample in samples)
                peak = Math.Max(peak, Math.Abs(sample));
            Assert(peak <= PerformanceReportAudioPolicy.BoostPeakCeiling + 1e-6f && Math.Abs(peak - PerformanceReportAudioPolicy.BoostPeakCeiling) < 1e-4f,
                $"A 0.8-peak clip boosted x2 must be limited to a {PerformanceReportAudioPolicy.BoostPeakCeiling} peak, got {peak} (gain {gain}).");
            Assert(Math.Abs(gain - PerformanceReportAudioPolicy.BoostPeakCeiling / 0.8f) < 1e-4f,
                $"The limited gain must be 0.98 / 0.8, got {gain}.");
            for (int i = 0; i < samples.Length; i++)
            {
                Assert(Math.Abs(samples[i]) < 1f && Math.Abs(samples[i] - source[i] * gain) < 1e-6f,
                    $"Sample {i} must be its source times the one gain {gain}, unclipped: {source[i]} became {samples[i]}.");
            }
            Assert(Math.Abs(samples[2] / samples[0] - source[2] / source[0]) < 1e-4f,
                $"The limiter must keep the waveform's shape: samples 2 and 0 were {source[2] / source[0]}:1, became {samples[2] / samples[0]}:1.");
        }

        /// <summary>Below full scale the boost is exactly its gain; a boost of 1 or NaN leaves the clip alone.</summary>
        private static void ValidateReportCueBoostIsACleanGainBelowFullScale()
        {
            float[] source = { 0.05f, -0.1f, 0.075f, 0f };
            float[] samples = (float[])source.Clone();
            float gain = PerformanceReportAudioPolicy.ApplyBoost(samples, 2f);
            Assert(gain == 2f, $"A 0.1-peak clip boosted x2 must take a gain of exactly 2, got {gain}.");
            for (int i = 0; i < samples.Length; i++)
            {
                Assert(samples[i] == source[i] * 2f,
                    $"Sample {i} must be exactly doubled below full scale: {source[i]} became {samples[i]}.");
            }

            foreach (float boost in new[] { 1f, 0.5f, float.NaN })
            {
                float[] untouched = (float[])source.Clone();
                Assert(PerformanceReportAudioPolicy.ApplyBoost(untouched, boost) == 1f && untouched[1] == source[1] && untouched[2] == source[2],
                    $"A boost of {boost} must leave the clip unchanged.");
            }
        }

        /// <summary>
        /// The boosted copies are built once per vanilla clip, never per cue: a boost of 1 plays the vanilla
        /// clip itself, a new boost releases the old copy and builds once, and a clip that cannot be boosted plays as it
        /// is with one warning.
        /// </summary>
        private static void ValidateReportCueBoostCacheLifetime()
        {
            int builds = 0;
            int reports = 0;
            var released = new List<FakeClip>();
            var cache = new PerformanceReportCueBoostCache<FakeClip>(
                (clip, boost) =>
                {
                    builds++;
                    return new FakeClip();
                },
                clip => reports++,
                clip => clip != null && clip.Alive,
                copy =>
                {
                    copy.Alive = false;
                    released.Add(copy);
                });
            var source = new FakeClip();

            Assert(ReferenceEquals(cache.Resolve(source, 1f), source) && ReferenceEquals(cache.Resolve(source, float.NaN), source) && builds == 0,
                $"A boost of 1 (or NaN) must play the vanilla clip itself and build nothing; built {builds}.");
            Assert(cache.Resolve(null, 2f) == null, "A missing vanilla clip must resolve to nothing.");

            FakeClip first = cache.Resolve(source, 2f);
            bool same = true;
            for (int i = 0; i < 4; i++)
                same &= ReferenceEquals(cache.Resolve(source, 2f), first);
            Assert(!ReferenceEquals(first, source) && same && builds == 1,
                $"Five cues at boost 2 must build one copy and play it every time; built {builds}, same copy {same}.");

            first.Alive = false;
            FakeClip rebuilt = cache.Resolve(source, 2f);
            Assert(builds == 2 && rebuilt.Alive && !ReferenceEquals(rebuilt, first),
                $"A destroyed copy must be rebuilt once; built {builds}.");

            FakeClip third = cache.Resolve(source, 3f);
            Assert(builds == 3 && released.Count == 1 && ReferenceEquals(released[0], rebuilt) && !ReferenceEquals(third, rebuilt)
                   && ReferenceEquals(cache.Resolve(source, 3f), third) && builds == 3,
                $"Changing the boost to 3 must release the boost-2 copy and build once; built {builds}, released {released.Count}.");

            int failedBuilds = 0;
            int unboostable = 0;
            var failing = new PerformanceReportCueBoostCache<FakeClip>(
                (clip, boost) =>
                {
                    failedBuilds++;
                    return null;
                },
                clip => unboostable++,
                clip => clip != null && clip.Alive,
                copy => { });
            var streamed = new FakeClip();
            bool playsSource = true;
            for (int i = 0; i < 3; i++)
                playsSource &= ReferenceEquals(failing.Resolve(streamed, 2f), streamed);
            Assert(playsSource && unboostable == 1 && failedBuilds == 1,
                $"A clip that cannot be boosted must play as it is and warn once across three cues; warned {unboostable}, tried {failedBuilds} builds.");
            Assert(ReferenceEquals(failing.Resolve(streamed, 3f), streamed) && unboostable == 2 && failedBuilds == 2,
                $"A new boost must retry an unboostable clip once; warned {unboostable}, tried {failedBuilds} builds.");
        }

        // An engine-free stand-in for an AudioClip: Alive is Unity's destroyed check.
        private sealed class FakeClip
        {
            internal bool Alive = true;
        }
    }
}
