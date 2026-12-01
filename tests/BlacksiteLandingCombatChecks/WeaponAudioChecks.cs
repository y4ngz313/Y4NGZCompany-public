using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Audio;

// #929. The soldier's weapon audio: facility routing, the reverb send, and the derived shot gain.
//
// The defect this fixture reproduces: BlacksiteWeaponAudioSource was left exactly as the prefab
// serialised it. Nothing in code set outputAudioMixerGroup, rolloffMode, minDistance or maxDistance,
// so the rifle report bypassed the diagetic mixer (no occlusion low-pass, no room reverb, no volume
// slider) and fell off on whatever curve the prefab happened to carry. The clips themselves were
// played at PlayOneShot volume 0.9/0.95 with no measurement of where their own peaks sat.
//
// Everything below drives the compiled production code: BlacksiteAudioPolicy's derivations,
// ContractSpatialAudio.ApplyFacilityCarryProfile, and the shot normalizer, on real AudioSources and
// real AudioClips.
//
// Honest limits, all deliberate:
//  - A headless editor run has no SoundManager and no AudioMixer asset, so ResolveMixerGroup returns
//    null here. The routing assertion is therefore "the source ends on exactly the group the
//    resolver found", which is the strongest statement that can be made without the game's mixer.
//    Whether that group is the one vanilla's AudioReverbTrigger drives is a live question.
//  - How loud "loud enough" is, and how much reverb reads as facility reverb, are live questions.
//    What is measured here is that the ceiling is respected and never exceeded.
public static class BlacksiteWeaponAudioChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const string SharedNs = "Y4NGZCompany.Contracts._Shared.";

    private static readonly List<GameObject> Owned = new List<GameObject>();
    private static readonly List<UnityEngine.Object> OwnedAssets = new List<UnityEngine.Object>();
    private static readonly List<string> Failures = new List<string>();
    private static readonly List<string> Findings = new List<string>();

    // #943 S11 U5: the storage-locker cue is a separate defect on separate sources, so it is
    // reported separately. CargoDeckChecks collects these and throws once with both halves of the
    // unit, which keeps one native run reporting the whole issue instead of only whichever check
    // happened to run first.
    public static readonly List<string> LockerFailures = new List<string>();
    public static readonly List<string> LockerFindings = new List<string>();
    private static void LockerCheck(bool ok, string why) { if (!ok) LockerFailures.Add(why); }

    private static bool Skip() => false;
    private static void Check(bool ok, string why) { if (!ok) Failures.Add(why); }
    private static string F(double v) => v.ToString("0.0000", CultureInfo.InvariantCulture);
    private static string D(double amplitude) => amplitude <= 0 ? "-inf" : F(20d * Math.Log10(amplitude));

    // Unity's own linear rolloff between minDistance and maxDistance, which is what every one of
    // these sources used before #929 and what the derived volumes are referenced against.
    private static float Linear(float distance, float min, float max)
        => Mathf.Clamp01((max - distance) / (max - min));

    private static float ConstF(Type type, string name, float fallback)
    {
        var field = AccessTools.Field(type, name);
        return field == null ? fallback : (float)field.GetValue(null);
    }

    private static AudioClip Synth(string name, float peak, int frames, int frequency, int channels, int seed = 4211)
    {
        var clip = AudioClip.Create(name, frames, channels, frequency, stream: false);
        OwnedAssets.Add(clip);
        var data = new float[frames * channels];
        var random = new System.Random(seed);
        for (int i = 0; i < data.Length; i++)
        {
            float envelope = Mathf.Exp(-(i / (float)data.Length) * 5f);
            data[i] = (float)(random.NextDouble() * 2.0 - 1.0) * envelope * 0.5f;
        }
        // Put the requested peak exactly on one sample so the scaling is testable to the bit.
        float highest = data.Max(Mathf.Abs);
        if (highest > 0f) for (int i = 0; i < data.Length; i++) data[i] *= peak / highest;
        clip.SetData(data, 0);
        return clip;
    }

    private static float PeakOf(AudioClip clip)
    {
        var data = new float[clip.samples * clip.channels];
        clip.GetData(data, 0);
        return data.Length == 0 ? 0f : data.Max(Mathf.Abs);
    }

    public static void Run(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".weaponaudio");
        Failures.Clear(); Findings.Clear(); Owned.Clear(); OwnedAssets.Clear();
        LockerFailures.Clear(); LockerFindings.Clear();
        try
        {
            LockerAudio(assembly, harmony);
            // Degrading reflection everywhere: an unchanged tree has no audio policy at all, so the
            // fixture reports a failed assertion naming the missing member rather than throwing.
            var policy = assembly.GetType(Ns + "BlacksiteAudioPolicy", false);
            Check(policy != null,
                "#929: BlacksiteAudioPolicy carries the derived weapon and baton audio constants; the unchanged tree has no audio policy at all");
            var spatial = assembly.GetType(SharedNs + "ContractSpatialAudio", false);
            Check(spatial != null, "ContractSpatialAudio is reachable from the fixture");
            if (spatial == null) throw new Exception(string.Join(" | ", Failures));

            var curve = (AnimationCurve)AccessTools.Method(spatial, "BuildCarryFalloffCurve").Invoke(null, null);
            var apply = AccessTools.Method(spatial, "ApplyFacilityCarryProfile");
            var resolveGroup = AccessTools.Method(spatial, "ResolveMixerGroup");

            // ---- 1: the derivation the constants are written against. ---------------------------
            // The carry curve is normalised over [0, maxDistance], so its value at a reference
            // distance depends on the source's own range. Every derived volume below is
            // (old linear value at the reference) / (carry value at the reference), so the cue is
            // presented at the level it used to be presented at where it actually matters.
            float cueCarry = curve.Evaluate(2f / 15f);
            float loopCarry = curve.Evaluate(2f / 8f);
            float weaponCarry = curve.Evaluate(2f / 36f);
            Debug.Log($"S929_CURVE cueCarry(2/15)={F(cueCarry)} loopCarry(2/8)={F(loopCarry)} weaponCarry(2/36)={F(weaponCarry)} "
                + $"cueLinear={F(Linear(2f, 1f, 15f))} loopLinear={F(Linear(2f, 1f, 8f))}");
            Check(Mathf.Abs(cueCarry - 0.4275f) < 0.005f,
                $"the carry curve at the 2 m baton-cue reference is the documented 0.4275: {F(cueCarry)}");
            Check(Mathf.Abs(loopCarry - 0.3000f) < 0.005f,
                $"the carry curve at the 2 m baton-loop reference is the documented 0.3000: {F(loopCarry)}");

            if (policy != null)
            {
                float cueVolume = ConstF(policy, "BatonCueVolume", -1f);
                float loopVolume = ConstF(policy, "BatonLoopVolume", -1f);
                // 0.55 was the old cue gain, 0.16 the old loop gain, both on Unity linear rolloff
                // from a minDistance of 1. The new impact clip measures 1.0 LU louder than the S2.3
                // zap (-21.0 LUFS against -22.0 LUFS), which is the last term on the cue.
                float derivedCue = Mathf.Min(1f, 0.55f * Linear(2f, 1f, 15f) / cueCarry * Mathf.Pow(10f, -1f / 20f));
                float derivedLoop = 0.16f * Linear(2f, 1f, 8f) / loopCarry;
                Debug.Log($"S929_BATONGAIN cueVolume={F(cueVolume)} derivedCue={F(derivedCue)} "
                    + $"loopVolume={F(loopVolume)} derivedLoop={F(derivedLoop)}");
                Check(Mathf.Abs(cueVolume - derivedCue) < 0.005f,
                    $"the baton cue gain is the derived equal-presentation value clamped at the engine ceiling: policy={F(cueVolume)}, derived={F(derivedCue)}");
                Check(Mathf.Abs(loopVolume - derivedLoop) < 0.005f,
                    $"the baton loop gain is the derived equal-presentation value: policy={F(loopVolume)}, derived={F(derivedLoop)}");

                // ---- 2: the weapon range. ------------------------------------------------------
                // 36 m is the Whistleblower voice precedent (WhistleblowerEnemyAI.ConfigureSpatialAudio):
                // a human shout that has to be trackable facility-wide. A rifle report is never
                // quieter than a shout, so 36 m is the floor; when vanilla's own shotgun source can
                // be read at bind, its range wins because that is the game's own answer for a gun.
                var resolveMax = AccessTools.Method(policy, "ResolveWeaponMaxDistance");
                Check(resolveMax != null, "#929: BlacksiteAudioPolicy.ResolveWeaponMaxDistance derives the weapon range");
                if (resolveMax != null)
                {
                    float floor = ConstF(policy, "WeaponVoiceCarryFloor", -1f);
                    float noVanilla = (float)resolveMax.Invoke(null, new object[] { 0f });
                    float smallVanilla = (float)resolveMax.Invoke(null, new object[] { 20f });
                    float bigVanilla = (float)resolveMax.Invoke(null, new object[] { 60f });
                    Debug.Log($"S929_RANGE floor={F(floor)} noVanilla={F(noVanilla)} vanilla20={F(smallVanilla)} vanilla60={F(bigVanilla)}");
                    Check(Mathf.Abs(floor - 36f) < 0.01f,
                        $"the weapon carry floor is the Whistleblower voice precedent, 36 m: {F(floor)}");
                    Check(Mathf.Abs(noVanilla - 36f) < 0.01f,
                        $"with no readable vanilla gun the weapon range falls back to the 36 m floor: {F(noVanilla)}");
                    Check(Mathf.Abs(smallVanilla - 36f) < 0.01f,
                        $"a vanilla gun that carries less far than a shout does not shorten the rifle: {F(smallVanilla)}");
                    Check(Mathf.Abs(bigVanilla - 60f) < 0.01f,
                        $"a vanilla gun that carries further than the floor sets the rifle range: {F(bigVanilla)}");
                }
            }

            // ---- 3: what the profile does to a weapon source. -----------------------------------
            var host = new GameObject("WeaponAudioProbe"); Owned.Add(host);
            var source = host.AddComponent<AudioSource>();
            source.rolloffMode = AudioRolloffMode.Linear;
            source.spatialBlend = 0f;
            source.minDistance = 1f;
            source.maxDistance = 20f;
            var propagation = apply.Invoke(null, new object[] { source, 36f, 2f, 25f, 110 });
            var group = (AudioMixerGroup)resolveGroup.Invoke(null, null);
            var occlude = source.GetComponent<OccludeAudio>();
            Debug.Log($"S929_PROFILE rolloff={source.rolloffMode} min={F(source.minDistance)} max={F(source.maxDistance)} "
                + $"blend={F(source.spatialBlend)} doppler={F(source.dopplerLevel)} spread={F(source.spread)} "
                + $"group={(group == null ? "none" : group.name)} routed={(source.outputAudioMixerGroup == null ? "none" : source.outputAudioMixerGroup.name)} "
                + $"occlude={(occlude != null)} reverb={(occlude != null && occlude.useReverb)} propagation={(propagation != null)}");
            Check(source.rolloffMode == AudioRolloffMode.Custom,
                $"the weapon source leaves Linear rolloff for the facility carry curve: {source.rolloffMode}");
            Check(Mathf.Abs(source.maxDistance - 36f) < 0.01f,
                $"the weapon source takes the derived carry range: {F(source.maxDistance)}");
            Check(Mathf.Abs(source.minDistance - 2f) < 0.01f && Mathf.Abs(source.spatialBlend - 1f) < 0.01f,
                $"the weapon source is fully 3D with the shared 2 m near field: min={F(source.minDistance)}, blend={F(source.spatialBlend)}");
            // A headless editor cannot instantiate a MonoBehaviour that lives in the patched
            // Assembly-CSharp copy ("Script OccludeAudio has not finished compilation yet"), so the
            // reverb send is asserted when the component exists and reported as a fixture boundary
            // when it does not. Production is null-safe on exactly this.
            if (occlude != null)
                Check(occlude.useReverb,
                    "the weapon source carries OccludeAudio with the facility reverb send, which is vanilla's own AudioReverbTrigger path");
            else
                Findings.Add("OccludeAudio=unavailable (a headless editor refuses AddComponent on the patched Assembly-CSharp copy; the reverb send is a live check)");
            Check(propagation != null, "the profile hands back a propagation driver for the caller to Tick");
            Check(ReferenceEquals(source.outputAudioMixerGroup, group),
                "the weapon source ends on exactly the group the resolver found");
            if (group == null)
                Findings.Add("mixer group=null (a headless run has no SoundManager and no AudioMixer asset; the routing itself is a live check)");

            // A source whose prefab already carried an OccludeAudio with the reverb send switched OFF
            // silently opted out of the facility reverb. The flag belongs to the profile.
            var second = new GameObject("WeaponAudioPreOccluded"); Owned.Add(second);
            var preSource = second.AddComponent<AudioSource>();
            var preOcclude = second.AddComponent<OccludeAudio>();
            if (preOcclude != null)
            {
                preOcclude.useReverb = false;
                apply.Invoke(null, new object[] { preSource, 36f, 2f, 25f, 110 });
                Debug.Log($"S929_PREOCCLUDED reverb={preOcclude.useReverb}");
                Check(preOcclude.useReverb,
                    "a source that already carried an OccludeAudio with the reverb send off is switched back on by the profile, not left opted out");
            }
            else
            {
                apply.Invoke(null, new object[] { preSource, 36f, 2f, 25f, 110 });
                Debug.Log("S929_PREOCCLUDED reverb=unavailable");
            }

            // ---- 4: the shot gain. ---------------------------------------------------------------
            if (policy != null)
            {
                float ceiling = ConstF(policy, "ShotPeakCeiling", -1f);
                var normalize = AccessTools.Method(policy, "NormalizedShot");
                Check(normalize != null, "#929: BlacksiteAudioPolicy.NormalizedShot pre-scales a shot clip to the ceiling");
                Check(Mathf.Abs(ceiling - Mathf.Pow(10f, -1f / 20f)) < 1e-4f,
                    $"the shot ceiling is -1.0 dBFS, the conventional 16-bit/ADPCM headroom: {F(ceiling)} ({D(ceiling)} dBFS)");
                if (normalize != null && ceiling > 0f)
                {
                    foreach (var probe in new[]
                    {
                        Tuple.Create("quiet", 0.2512f),      // -12 dBFS
                        Tuple.Create("hot", 1.0f),           //   0 dBFS
                        Tuple.Create("at-ceiling", 0.8913f), //  -1 dBFS
                    })
                    {
                        var raw = Synth("Shot" + probe.Item1, probe.Item2, 4800, 48000, 1);
                        float before = PeakOf(raw);
                        var scaled = (AudioClip)normalize.Invoke(null, new object[] { raw });
                        Check(scaled != null, $"the {probe.Item1} shot clip normalizes to something playable");
                        if (scaled == null) continue;
                        float after = PeakOf(scaled);
                        Debug.Log($"S929_SHOTGAIN probe={probe.Item1} beforePeak={D(before)} afterPeak={D(after)} "
                            + $"gain={F(before > 0 ? after / before : 0f)} channels={scaled.channels} frequency={scaled.frequency} samples={scaled.samples}");
                        Check(after <= ceiling + 1e-3f,
                            $"the scaled {probe.Item1} shot copy never exceeds the -1 dBFS ceiling: {D(after)} dBFS");
                        Check(Mathf.Abs(after - ceiling) < 0.01f,
                            $"the scaled {probe.Item1} shot copy reaches the ceiling: {D(after)} dBFS, ceiling {D(ceiling)} dBFS");
                        Check(scaled.channels == raw.channels && scaled.frequency == raw.frequency && scaled.samples == raw.samples,
                            $"the scaled {probe.Item1} shot copy keeps the source format: {scaled.channels}ch {scaled.frequency}Hz {scaled.samples} samples");
                        if (!ReferenceEquals(scaled, raw)) OwnedAssets.Add(scaled);
                        // The cache must hand back the same copy rather than allocating one per shot.
                        var again = (AudioClip)normalize.Invoke(null, new object[] { raw });
                        Check(ReferenceEquals(again, scaled),
                            $"the {probe.Item1} shot copy is built once and cached, not allocated per shot");
                    }
                    Check((AudioClip)normalize.Invoke(null, new object[] { null }) == null,
                        "normalizing a null clip is a no-op rather than a throw on the fire path");
                }
                HostedShotCache(policy);
                HostedShotStaging(policy);
            }

            if (Failures.Count > 0) throw new Exception("#929 weapon audio: " + string.Join(" | ", Failures));
            Debug.Log("PASS weapon and baton audio routing (#929): the weapon source leaves the prefab's bare Linear rolloff for the "
                + "diagetic mixer group, the facility carry curve over the derived 36 m floor and vanilla's OccludeAudio with the reverb "
                + "send on - switched back on even when a prefab carried the component with it off - and the shot clips are played "
                + "through cached copies pre-scaled to the -1.0 dBFS ceiling, never above it, with the baton cue and loop gains derived "
                + "from the carry curve's own value at the 2 m reference rather than guessed"
                + (Findings.Count == 0 ? "." : "; findings: " + string.Join("; ", Findings) + "."));
        }
        finally
        {
            for (int i = Owned.Count - 1; i >= 0; i--) if (Owned[i] != null) UnityEngine.Object.DestroyImmediate(Owned[i]);
            for (int i = OwnedAssets.Count - 1; i >= 0; i--) if (OwnedAssets[i] != null) UnityEngine.Object.DestroyImmediate(OwnedAssets[i]);
            Owned.Clear(); OwnedAssets.Clear();
            harmony.UnpatchSelf();
        }
    }

    private static void HostedShotCache(Type policy)
    {
        var normalize = AccessTools.Method(policy, "NormalizedHostedShots");
        var reset = AccessTools.Method(policy, "ResetRunState");
        AudioClip[] Read(AudioClip[] sources)
        {
            var clips = (AudioClip[])normalize.Invoke(null, new object[] { sources });
            if (clips != null)
                foreach (var clip in clips)
                    if (clip != null && !OwnedAssets.Contains(clip)) OwnedAssets.Add(clip);
            return clips;
        }

        reset.Invoke(null, null);
        try
        {
            var first = Synth("HostedShot", .25f, 4800, 48000, 1);
            var replacement = Synth("HostedShot", .5f, 4800, 48000, 1);
            var sources = new[] { first, (AudioClip)null };
            var shared = Read(sources);
            Check(!ReferenceEquals(shared, sources) && ReferenceEquals(sources[0], first) && sources[1] == null,
                "#1478: normalizing hosted shots never mutates the BetterArmory-owned array");
            Check(Mathf.Abs(PeakOf(first) - .25f) < 1e-3f && Mathf.Abs(PeakOf(shared[0]) - ConstF(policy, "ShotPeakCeiling", -1f)) < 1e-3f,
                "#1478: hosted shots reach the ceiling without changing the source PCM");
            Check(ReferenceEquals(shared, Read(new[] { first, (AudioClip)null })),
                "#1478: fresh bridge arrays containing the same ordered clip identities share one normalized set");
            Check(shared[1] == null, "#1478: a missing variation remains missing in the normalized set");

            sources[0] = replacement;
            var changed = Read(sources);
            Check(!ReferenceEquals(changed, shared) && !ReferenceEquals(changed[0], shared[0]),
                "#1478: replacing a source with a same-named clip invalidates the hosted set by identity");
            Check(ReferenceEquals(sources[0], replacement) && Mathf.Abs(PeakOf(shared[0]) - ConstF(policy, "ShotPeakCeiling", -1f)) < 1e-3f,
                "#1478: rebuilding the cache changes neither the external array nor an earlier soldier's published set");

            reset.Invoke(null, null);
            var nextRound = Read(sources);
            Check(!ReferenceEquals(nextRound, changed) && !ReferenceEquals(nextRound[0], changed[0]),
                "#1478: round reset retires both the hosted array and the per-clip normalized copies");
        }
        finally
        {
            reset.Invoke(null, null);
        }
    }

    // #1788 R5: the staging invariants, not its pace. A variation's load, measure and scale are separate lane units now and the
    // number of frames a set takes depends on the lane's measured prices, so no frame count is pinned. What is pinned: a set
    // publishes atomically and only after every variation is prepared, a changed source set restarts, and the published
    // clips are exactly what the synchronous path produces. Every frame given to the policy here is a synthetic one the shared
    // budget has already spent, which admits at most one unit per frame, so a half-prepared set is observable by construction.
    private static void HostedShotStaging(Type policy)
    {
        var prepare = AccessTools.Method(policy, "PrepareHostedShotsStep");
        var ready = AccessTools.Method(policy, "TryGetPreparedHostedShots");
        var reset = AccessTools.Method(policy, "ResetRunState");
        var normalize = AccessTools.Method(policy, "NormalizedHostedShots");
        var nextShot = AccessTools.Field(policy, "_nextShot");
        var pendingSources = AccessTools.Field(policy, "_pendingShotSources");
        Type budgetType = policy.Assembly.GetType("Y4NGZCompany.Contracts._Shared.ContractRuntimeFrameBudget", true);
        object budget = AccessTools.Field(budgetType, "Shared").GetValue(null);
        var charge = AccessTools.Method(budgetType, "Charge");
        int frame = 50000000;
        bool Step(AudioClip[] sources)
        {
            frame++;
            charge.Invoke(budget, new object[] { frame, 10.0 });
            return (bool)prepare.Invoke(null, new object[] { sources, frame });
        }
        int Prepared() => (int)nextShot.GetValue(null);
        AudioClip[] ReadReady(AudioClip[] sources)
        {
            var args = new object[] { sources, null };
            if (!(bool)ready.Invoke(null, args)) return null;
            var clips = (AudioClip[])args[1];
            foreach (var clip in clips)
                if (clip != null && !OwnedAssets.Contains(clip)) OwnedAssets.Add(clip);
            return clips;
        }
        // Steps frames until the set is published, or (stopAt > 0) until that many variations are prepared and it is not.
        // leaked: a step that returned false while the set was already readable; highest: most variations seen prepared unpublished.
        bool Drive(AudioClip[] sources, int stopAt, out bool leaked, out int highest)
        {
            leaked = false; highest = 0;
            for (int n = 0; n < 400; n++)
            {
                if (Step(sources)) return true;
                int prepared = Prepared();
                if (prepared > highest) highest = prepared;
                if (ReadReady(sources) != null) leaked = true;
                if (stopAt > 0 && prepared >= stopAt) return false;
            }
            return false;
        }
        float[] Samples(AudioClip clip)
        {
            var samples = new float[clip.samples * clip.channels];
            clip.GetData(samples, 0);
            return samples;
        }
        bool MatchesScaledSource(AudioClip clip, float[] source)
        {
            float[] samples = Samples(clip);
            if (samples.Length != source.Length) return false;
            float gain = ConstF(policy, "ShotPeakCeiling", -1f) / source.Max(Mathf.Abs);
            for (int i = 0; i < samples.Length; i++)
                if (Mathf.Abs(samples[i] - source[i] * gain) > 1e-5f) return false;
            return true;
        }

        reset.Invoke(null, null);
        try
        {
            var first = Synth("StagedShot", .25f, 4800, 48000, 1);
            var second = Synth("StagedShot", .5f, 4800, 48000, 1, seed: 4212);
            var third = Synth("StagedShot", .6f, 4800, 48000, 1, seed: 4214);
            var replacement = Synth("StagedShot", .75f, 4800, 48000, 1, seed: 4213);
            float[] firstSamples = Samples(first);
            float[] secondSamples = Samples(second);
            float[] thirdSamples = Samples(third);
            float[] replacementSamples = Samples(replacement);

            // Atomic publication: nothing is readable while any variation is unprepared.
            var sources = new[] { first, second, (AudioClip)null };
            bool done = Drive(sources, 0, out bool leaked, out int highest);
            Check(done && !leaked && highest >= 1,
                "#1788 R5: a hosted set is unreadable (TryGetPreparedHostedShots false, Step false) until every variation is prepared, then readable at once; "
                + "a prepared prefix is never exposed (highest prefix seen unpublished: " + highest + ")");
            var published = ReadReady(sources);
            Check(published != null && published.Length == 3 && published[2] == null
                && Mathf.Abs(PeakOf(published[0]) - ConstF(policy, "ShotPeakCeiling", -1f)) < 1e-3f
                && Mathf.Abs(PeakOf(published[1]) - ConstF(policy, "ShotPeakCeiling", -1f)) < 1e-3f
                && MatchesScaledSource(published[0], firstSamples) && MatchesScaledSource(published[1], secondSamples)
                && Samples(first).SequenceEqual(firstSamples) && Samples(second).SequenceEqual(secondSamples),
                "#1788 R5: staged publication keeps variation order, missing entries, the ceiling and source PCM");
            var retained = (AudioClip[])published.Clone();
            float[] retainedFirstSamples = Samples(published[0]);
            float[] retainedSecondSamples = Samples(published[1]);

            // Equivalence: the same sources through the synchronous path, in a fresh policy state, give the same PCM.
            reset.Invoke(null, null);
            var synchronous = (AudioClip[])normalize.Invoke(null, new object[] { sources });
            foreach (var clip in synchronous) if (clip != null && !OwnedAssets.Contains(clip)) OwnedAssets.Add(clip);
            bool equal = synchronous != null && synchronous.Length == published.Length;
            for (int i = 0; equal && i < published.Length; i++)
                equal = (published[i] == null) == (synchronous[i] == null)
                    && (published[i] == null || (Samples(published[i]).SequenceEqual(Samples(synchronous[i]))
                        && published[i].channels == synchronous[i].channels && published[i].frequency == synchronous[i].frequency
                        && published[i].samples == synchronous[i].samples));
            Check(equal, "#1788 R5: the staged set's clips equal the synchronous path's, sample for sample, with the same format");

            // A changed source set restarts: its pending state is the new identities, and nothing of the old set is ever published.
            reset.Invoke(null, null);
            var original = new[] { first, second, third };
            var changed = new[] { first, second, replacement };
            bool partial = !Drive(original, 2, out leaked, out highest) && Prepared() == 2 && !leaked;
            Check(partial, "#1788 R5: two of three variations prepared leaves the set unpublished (prepared " + Prepared() + ")");
            bool restarted = Step(changed);
            var pending = (AudioClip[])pendingSources.GetValue(null);
            Check(!restarted && ReadReady(changed) == null && ReadReady(original) == null
                && pending != null && pending.SequenceEqual(changed) && !ReferenceEquals(pending, changed),
                "#1788 R5: a changed ordered source set restarts staging on a snapshot of the new identities and publishes nothing");
            done = Drive(changed, 0, out leaked, out highest);
            var replaced = ReadReady(changed);
            Check(done && !leaked && replaced != null && ReadReady(original) == null
                && MatchesScaledSource(replaced[0], firstSamples) && MatchesScaledSource(replaced[1], secondSamples)
                && MatchesScaledSource(replaced[2], replacementSamples)
                && !ReferenceEquals(replaced[2], published[1]),
                "#1788 R5: the restarted set publishes only the changed identities, each scaled from its own PCM, never the old set's third variation");
            // The earlier set published two clips and its missing third entry (asserted null above), so "every
            // published clip is still alive" is the two published variations; retained[2] is the missing entry.
            Check(retained.Take(2).All(c => c != null) && ReferenceEquals(published[0], retained[0]) && ReferenceEquals(published[1], retained[1])
                && published[2] == null
                && Samples(published[0]).SequenceEqual(retainedFirstSamples)
                && Samples(published[1]).SequenceEqual(retainedSecondSamples)
                && Samples(third).SequenceEqual(thirdSamples),
                "#1788 R5: replacing the current set leaves an earlier soldier's published clips and every source's PCM intact");

            // Round reset retires the published set and the per-clip copies: the next round prepares afresh.
            reset.Invoke(null, null);
            Check(ReadReady(changed) == null && !ReferenceEquals(pendingSources.GetValue(null), pending),
                "#1788 R5: round reset retires publication and the pending set");
            done = Drive(changed, 0, out leaked, out highest);
            var nextRound = ReadReady(changed);
            Check(done && !leaked && nextRound != null && !ReferenceEquals(nextRound[0], replaced[0]) && MatchesScaledSource(nextRound[0], firstSamples),
                "#1788 R5: the new round prepares afresh and does not retain the previous round's normalized Unity clips");
        }
        finally
        {
            reset.Invoke(null, null);
        }
    }

    private static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) { setter.Invoke(null, new object[] { value }); return; }
        AccessTools.Field(type, "Instance").SetValue(null, value);
    }

    private static bool SkipStartup() => false;

    // #943 S11 U5: the storage lockers on the Blacksite ship.
    //
    // The defect this reproduces: BlacksiteShipController.InitializeAudio adds ONE AudioSource to
    // the ship ROOT with minDistance 3 / maxDistance 35 and no outputAudioMixerGroup, resolves its
    // clip to StartOfRound.openingHangarDoorAudio (the crew ship's four-metre powered hangar door),
    // falls back to a Resources.FindObjectsOfTypeAll name scan across every loaded bundle, and then
    // plays that one clip at 0.25 for EVERY bit change of _lockerDoors - open and close alike, from
    // the middle of the ship, off the diagetic bus.
    //
    // Everything below drives the compiled production helpers on the shipped ship prefab's own
    // locker animators, with a fixture-owned StartOfRound carrying a crew-ship StorageCloset
    // exactly as vanilla serialises one.
    private static void LockerAudio(Assembly assembly, Harmony harmony)
    {
        var owned = new List<GameObject>();
        var savedRound = StartOfRound.Instance;
        try
        {
            var shipType = assembly.GetType(Ns + "BlacksiteShipController", false);
            LockerCheck(shipType != null, "#943 S11 U5: BlacksiteShipController is reachable from the fixture");
            if (shipType == null) return;

            var configure = AccessTools.Method(shipType, "ConfigureLockerAudio");
            var resolve = AccessTools.Method(shipType, "TryResolveLockerClips");
            // An unchanged tree has neither helper: there is one root source playing the hangar door.
            LockerCheck(configure != null && resolve != null,
                "#943 S11 U5: opening a storage locker must sound like the crew ship's own closet from the closet's own position; the "
                + "unchanged tree adds a single AudioSource to the ship ROOT (BlacksiteShipController.cs:329-331, minDistance 3 / "
                + "maxDistance 35, outputAudioMixerGroup never assigned) and plays StartOfRound.openingHangarDoorAudio at 0.25 for every "
                + "locker bit change, open and close alike (:369-373), with a Resources.FindObjectsOfTypeAll clip name scan as its "
                + "fallback (:340-342), and carries no per-locker source or closet clip resolution at all");
            if (configure == null || resolve == null) return;

            // A fixture-owned StartOfRound with the crew ship's StorageCloset under
            // elevatorTransform, serialised the way vanilla serialises an AnimatedObjectTrigger,
            // plus the hangar door clip the production code must never reach for.
            foreach (var startup in new[] { AccessTools.Method(typeof(StartOfRound), "Awake"), AccessTools.Method(typeof(StartOfRound), "OnEnable"),
                AccessTools.Method(typeof(AnimatedObjectTrigger), "Awake"), AccessTools.Method(typeof(AnimatedObjectTrigger), "Start") })
                if (startup != null) harmony.Patch(startup, prefix: new HarmonyMethod(typeof(BlacksiteWeaponAudioChecks), nameof(SkipStartup)));
            if (StartOfRound.Instance == null)
            { var host = new GameObject("LockerAudioStartOfRound"); owned.Add(host); Singleton(typeof(StartOfRound), host.AddComponent<FixtureRound>()); }
            var round = StartOfRound.Instance;
            var hangar = Synth("FixtureHangarDoor", .5f, 2400, 48000, 1);
            var closetOpen = Synth("FixtureClosetOpen", .5f, 2400, 48000, 1);
            var closetClose = Synth("FixtureClosetClose", .5f, 2400, 48000, 1);
            round.openingHangarDoorAudio = hangar;
            var elevator = new GameObject("FixtureCrewShip"); owned.Add(elevator);
            var crewCloset = new GameObject("StorageCloset"); crewCloset.transform.SetParent(elevator.transform, false);
            var crewTrigger = crewCloset.AddComponent<FixtureAnimatedTrigger>();
            crewTrigger.boolTrueAudios = new[] { closetOpen };
            crewTrigger.boolFalseAudios = new[] { closetClose };
            round.elevatorTransform = elevator.transform;

            object[] clipArgs = { null, null };
            bool resolved = (bool)resolve.Invoke(null, clipArgs);
            var openClips = clipArgs[0] as AudioClip[];
            var closeClips = clipArgs[1] as AudioClip[];
            Debug.Log($"S943_LOCKERCLIPS resolved={resolved} open={(openClips == null ? "none" : string.Join("+", openClips.Select(c => c == null ? "null" : c.name).ToArray()))} "
                + $"close={(closeClips == null ? "none" : string.Join("+", closeClips.Select(c => c == null ? "null" : c.name).ToArray()))}");
            LockerCheck(resolved && openClips != null && openClips.Length > 0 && closeClips != null && closeClips.Length > 0,
                "#943 S11 U5: the locker clips come from the crew ship's own StorageCloset AnimatedObjectTrigger");
            if (openClips != null) foreach (var clip in openClips)
                LockerCheck(!ReferenceEquals(clip, hangar), "#943 S11 U5: no locker open clip is the hangar door");
            if (closeClips != null) foreach (var clip in closeClips)
                LockerCheck(!ReferenceEquals(clip, hangar), "#943 S11 U5: no locker close clip is the hangar door");
            LockerCheck(openClips != null && closeClips != null && !ReferenceEquals(openClips[0], closeClips[0]),
                "#943 S11 U5: open and close are different clips, not the same one played twice");

            // No crew closet at all: silence, never the hangar door.
            round.elevatorTransform = null;
            object[] emptyArgs = { null, null };
            bool resolvedEmpty = (bool)resolve.Invoke(null, emptyArgs);
            LockerCheck(!resolvedEmpty && emptyArgs[0] == null && emptyArgs[1] == null,
                "#943 S11 U5: with no crew closet reachable the lockers fall back to silence, not to the hangar door");
            round.elevatorTransform = elevator.transform;

            // The real ship prefab's own locker animators.
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-blacksiteBundlePath");
            LockerCheck(index >= 0, "#943 S11 U5: the ship bundle path is supplied to the locker audio checks");
            if (index < 0) return;
            var bundle = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b != null && b.Contains("BlacksiteShip"))
                ?? AssetBundle.LoadFromFile(args[index + 1]);
            GameObject prefab = null;
            if (bundle != null) foreach (var item in bundle.LoadAllAssets<GameObject>()) if (item.name == "BlacksiteShip") prefab = item;
            LockerCheck(prefab != null, "#943 S11 U5: blacksite-ship.bundle carries BlacksiteShip");
            if (prefab == null) return;
            var ship = UnityEngine.Object.Instantiate(prefab); owned.Add(ship);
            ship.transform.position = new Vector3(900f, 0f, 900f);
            var closet = ship.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "StorageCloset");
            LockerCheck(closet != null, "#943 S11 U5: the ship prefab carries the StorageCloset the lockers live in");
            if (closet == null) return;
            var lockers = closet.GetComponentsInChildren<Animator>(true);
            LockerCheck(lockers.Length > 0, "#943 S11 U5: the StorageCloset carries the locker animators the bit field drives");

            var sources = (AudioSource[])configure.Invoke(null, new object[] { lockers, null });
            LockerCheck(sources != null && sources.Length == lockers.Length,
                "#943 S11 U5: exactly one AudioSource per locker, not one for the whole ship: sources="
                + (sources == null ? "none" : sources.Length.ToString()) + ", lockers=" + lockers.Length);
            var group = (AudioMixerGroup)AccessTools.Method(assembly.GetType(SharedNs + "ContractSpatialAudio", true), "ResolveMixerGroup").Invoke(null, null);

            // 12 m is the ship interior's own length: the CargoBounds trigger the aboard test uses,
            // authored 5.4 x 3.4 x 12.0 m. Read it back off the prefab rather than trusting the number.
            var cargoBounds = ship.transform.Find("CargoBounds");
            var boundsBox = cargoBounds != null ? cargoBounds.GetComponent<BoxCollider>() : null;
            float interiorLength = boundsBox != null ? boundsBox.size.z : 0f;

            if (sources != null) for (int i = 0; i < sources.Length; i++)
            {
                var source = sources[i];
                LockerCheck(source != null, "#943 S11 U5: locker " + i + " has a source");
                if (source == null) continue;
                Debug.Log($"S943_LOCKERSOURCE locker={i} parent={(source.transform.parent == null ? "none" : source.transform.parent.name)} "
                    + $"underLocker={source.transform.IsChildOf(lockers[i].transform)} blend={F(source.spatialBlend)} "
                    + $"min={F(source.minDistance)} max={F(source.maxDistance)} rolloff={source.rolloffMode} "
                    + $"routed={(source.outputAudioMixerGroup == null ? "none" : source.outputAudioMixerGroup.name)} "
                    + $"clip={(source.clip == null ? "none" : source.clip.name)} playOnAwake={source.playOnAwake}");
                LockerCheck(source.transform.IsChildOf(lockers[i].transform),
                    "#943 S11 U5: locker " + i + "'s source is parented under that locker, not on the ship root");
                LockerCheck(Mathf.Abs(source.spatialBlend - 1f) < .01f,
                    "#943 S11 U5: locker " + i + "'s source is fully 3D: blend=" + F(source.spatialBlend));
                LockerCheck(Mathf.Abs(source.minDistance - 1f) < .01f,
                    "#943 S11 U5: locker " + i + "'s near field is the 1 m cabinet face, not the hangar door's 3 m: " + F(source.minDistance));
                LockerCheck(interiorLength <= 0f || Mathf.Abs(source.maxDistance - interiorLength) < .01f,
                    "#943 S11 U5: locker " + i + "'s range is the ship interior's own measured length (" + F(interiorLength)
                    + " m), not the hangar door's 35 m: " + F(source.maxDistance));
                LockerCheck(ReferenceEquals(source.outputAudioMixerGroup, group),
                    "#943 S11 U5: locker " + i + "'s source ends on exactly the group the resolver found, never the default bus");
                LockerCheck(!ReferenceEquals(source.clip, hangar),
                    "#943 S11 U5: locker " + i + "'s source never carries the hangar door clip");
                LockerCheck(!source.playOnAwake, "#943 S11 U5: locker " + i + "'s source does not fire on awake");
            }
            if (group == null)
                LockerFindings.Add("locker mixer group=null (a headless run has no SoundManager and no AudioMixer asset; the routing itself is a live check)");

            // The gain: equal presentation against vanilla's own PlayOneShot(clip, 1f) for these
            // exact clips, over the carry curve instead of Linear rolloff.
            var volumeMember = AccessTools.PropertyGetter(shipType, "LockerCueVolume") ?? AccessTools.Method(shipType, "get_LockerCueVolume");
            float volume = volumeMember != null ? (float)volumeMember.Invoke(null, null)
                : (AccessTools.Field(shipType, "LockerCueVolume") != null ? (float)AccessTools.Field(shipType, "LockerCueVolume").GetValue(null) : -1f);
            var curveMethod = AccessTools.Method(assembly.GetType(SharedNs + "ContractSpatialAudio", true), "BuildCarryFalloffCurve");
            var carry = (AnimationCurve)curveMethod.Invoke(null, null);
            float derived = Mathf.Min(1f, Linear(2f, 1f, 12f) / carry.Evaluate(2f / 12f));
            Debug.Log($"S943_LOCKERGAIN volume={F(volume)} derived={F(derived)} linear={F(Linear(2f, 1f, 12f))} carry={F(carry.Evaluate(2f / 12f))}");
            LockerCheck(volume > 0f && Mathf.Abs(volume - derived) < .005f,
                "#943 S11 U5: the locker cue gain is the derived equal-presentation value against vanilla's own closet cue: policy="
                + F(volume) + ", derived=" + F(derived));
            LockerCheck(volume <= 1f + 1e-4f, "#943 S11 U5: the locker cue gain respects the engine's 1.0 ceiling: " + F(volume));
        }
        catch (Exception e)
        {
            LockerFailures.Add("#943 S11 U5: the locker audio fixture threw: " + e.GetBaseException().Message);
        }
        finally
        {
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) UnityEngine.Object.DestroyImmediate(owned[i]);
            Singleton(typeof(StartOfRound), savedRound);
        }
    }
}
