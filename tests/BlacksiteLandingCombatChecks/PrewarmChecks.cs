using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;
using Logger = BepInEx.Logging.Logger;
using Object = UnityEngine.Object;

// #1788 R5 (-Check Prewarm, a focused group that keeps a graphics device: ShaderVariantCollection.WarmUp*
// does nothing without a GPU). Real shipped ship prefab, real hosted MX16A4 rifle clips
// (-hostedClipBundlePath; gunshot01/gunshot02 from the contracts bundle when that bundle is absent),
// real frames. One run is one DLL:
//  - BASE DLL (no BlacksiteRuntimePrewarm.AdvanceShipMaterialsForSpawn): report only. Times the base
//    PrepareShipMaterials() once and each base PrepareHostedShotsStep call, and writes the evidence file
//    (-prewarmEvidence): variant/material counts and each normalised clip's samples/channels/frequency/SHA-256.
//  - CANDIDATE DLL: drives the production calls in MoonEscalationState.UpdateRuntimeCore's order
//    (PrepareHostedShotsStep then BlacksiteRuntimePrewarm.Advance(true)) on consecutive real frames, spawns the
//    real shipped hull on frame 10 and ticks it the way its Update does, and asserts the R5 contract.
// Fixture boundary: the hull is the DoorApplyChecks Hull (unspawned, behaviours disabled); TickShipPrewarm and
// ApplyHullPresentation are invoked by reflection in the order BlacksiteShipController.Update runs them.
// Reflected product members: BlacksiteRuntimePrewarm.{PrepareShipMaterials (base), AdvanceShipMaterialsForSpawn,
// Advance, ResetRunState, ShipMaterialsReady}; BlacksiteAudioPolicy.{PrepareHostedShotsStep, TryGetPreparedHostedShots,
// NormalizedHostedShots, ResetRunState}; BlacksitePreparationLane.{Shared, FrameOwner}; ContractAssetLoader.BlacksiteShipPrefab;
// ContractsBootstrap.Log; MoonContractTimingScope.Collection; BlacksiteShipController.{_phase, _awaitingShipPrewarm,
// TickShipPrewarm, ApplyHullPresentation}.
public static class BlacksitePrewarmChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const string SharedNs = "Y4NGZCompany.Contracts._Shared.";
    private const string Row = "#1788 R5 prewarm";
    private const string HostedClipPrefix = "S_MX16A4_Fire_";
    private const int MaxFrames = 600;
    private const int SpawnIteration = 10;
    private const double FrameLimitMs = 8.0;
    private const string EvidenceFormat = "1";

    private sealed class Capture : ILogListener
    {
        internal readonly List<string> Lines = new List<string>();
        public void LogEvent(object sender, LogEventArgs args) => Lines.Add(args.Data == null ? "" : args.Data.ToString());
        public void Dispose() { }
    }

    private struct ClipRecord
    {
        internal string Source, Name, Sha256;
        internal int Samples, Channels, Frequency;

        internal bool Same(ClipRecord other)
            => Samples == other.Samples && Channels == other.Channels && Frequency == other.Frequency && Sha256 == other.Sha256;

        public override string ToString()
            => string.Format(CultureInfo.InvariantCulture, "{0}:{1}ch/{2}Hz/{3}smp/{4}", Name, Channels, Frequency, Samples,
                Sha256 == null || Sha256.Length < 12 ? Sha256 : Sha256.Substring(0, 12));
    }

    private sealed class Counts
    {
        internal int Variants, Materials, Unusable, Renderers;
    }

    private static string F2(double value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static string Arg(string flag)
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, flag);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    private static void Check(List<string> failures, string assertion, bool pass, string detail = null)
    {
        string label = Row + ": " + assertion;
        Debug.Log((pass ? "PASS " : "FAIL ") + label + (detail == null ? "" : " [" + detail + "]"));
        if (!pass) failures.Add(label);
    }

    private static GameObject LoadShip(List<AssetBundle> owned)
    {
        string path = Arg("-blacksiteBundlePath");
        if (path == null) throw new ArgumentException(Row + " requires -blacksiteBundlePath");
        var bundle = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains("BlacksiteShip"));
        if (bundle == null) { bundle = AssetBundle.LoadFromFile(path); if (bundle != null) owned.Add(bundle); }
        var prefab = bundle != null ? bundle.LoadAsset<GameObject>("BlacksiteShip") : null;
        if (prefab == null) throw new Exception("FAIL " + Row + ": could not load the shipped BlacksiteShip");
        return prefab;
    }

    // The live hosted clip was S_MX16A4_Fire_A; every S_MX16A4_Fire_* in the pack is loaded, in name order.
    // Without that bundle the run falls back to the contracts bundle's gunshot01/gunshot02 and says so.
    private static AudioClip[] LoadClips(List<AssetBundle> owned, out string source, out string detail)
    {
        string hosted = Arg("-hostedClipBundlePath");
        if (!string.IsNullOrEmpty(hosted) && File.Exists(hosted))
        {
            var bundle = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b =>
                b.GetAllAssetNames().Any(n => n.IndexOf(HostedClipPrefix, StringComparison.OrdinalIgnoreCase) >= 0));
            if (bundle == null) { bundle = AssetBundle.LoadFromFile(hosted); if (bundle != null) owned.Add(bundle); }
            AudioClip[] clips = bundle == null ? new AudioClip[0] : bundle.LoadAllAssets<AudioClip>()
                .Where(c => c.name.StartsWith(HostedClipPrefix, StringComparison.Ordinal))
                .OrderBy(c => c.name, StringComparer.Ordinal).ToArray();
            if (clips.Length > 0)
            {
                source = "hosted";
                detail = hosted;
                return clips;
            }
            Debug.Log("[PrewarmTiming] hosted bundle " + hosted + " holds no " + HostedClipPrefix + "* clip; falling back to the contracts bundle");
        }
        else
            Debug.Log("[PrewarmTiming] hosted rifle bundle absent (" + (hosted ?? "-hostedClipBundlePath not passed") + "); falling back to the contracts bundle");
        string contractsPath = Arg("-contractsBundlePath");
        var contracts = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains("gunshot01"));
        if (contracts == null && contractsPath != null) { contracts = AssetBundle.LoadFromFile(contractsPath); if (contracts != null) owned.Add(contracts); }
        var fallback = contracts == null ? new AudioClip[0]
            : new[] { contracts.LoadAsset<AudioClip>("gunshot01"), contracts.LoadAsset<AudioClip>("gunshot02") }.Where(c => c != null).ToArray();
        if (fallback.Length == 0)
            throw new Exception("FAIL " + Row + ": neither the hosted rifle bundle nor the contracts bundle's gunshot01/gunshot02 could be loaded");
        source = "contracts";
        detail = contractsPath ?? "(already loaded contracts bundle)";
        return fallback;
    }

    // The base rule, computed independently of the product: one variant per distinct usable material's
    // (shader, ScriptableRenderPipeline pass, shaderKeywords) pair.
    private static Counts Compute(GameObject prefab)
    {
        var counts = new Counts();
        var variants = new ShaderVariantCollection();
        var seen = new HashSet<Material>();
        try
        {
            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
            counts.Renderers = renderers.Length;
            foreach (Renderer renderer in renderers)
            {
                if (renderer == null) continue;
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material == null || !seen.Add(material)) continue;
                    Shader shader = material.shader;
                    if (shader == null || shader.name == "Hidden/InternalErrorShader" || !shader.isSupported) { counts.Unusable++; continue; }
                    try { variants.Add(new ShaderVariantCollection.ShaderVariant(shader, PassType.ScriptableRenderPipeline, material.shaderKeywords)); }
                    catch (Exception) { }
                }
            }
            counts.Variants = variants.variantCount;
            counts.Materials = seen.Count;
        }
        finally { Object.DestroyImmediate(variants); }
        return counts;
    }

    private static string Sha(float[] data)
    {
        var bytes = new byte[data.Length * sizeof(float)];
        Buffer.BlockCopy(data, 0, bytes, 0, bytes.Length);
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
    }

    private static ClipRecord[] Describe(AudioClip[] sources, AudioClip[] shots)
    {
        var records = new ClipRecord[shots.Length];
        for (int i = 0; i < shots.Length; i++)
        {
            AudioClip clip = shots[i];
            var record = new ClipRecord { Source = sources[i] == null ? "<null>" : sources[i].name };
            if (clip == null) { record.Name = "<null>"; record.Samples = record.Channels = record.Frequency = -1; record.Sha256 = "none"; }
            else
            {
                if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
                record.Name = clip.name; record.Samples = clip.samples; record.Channels = clip.channels; record.Frequency = clip.frequency;
                var data = new float[clip.samples * clip.channels];
                record.Sha256 = clip.GetData(data, 0) ? Sha(data) : "unreadable";
            }
            records[i] = record;
        }
        return records;
    }

    private static void WriteEvidence(string path, string mode, string clipSource, string clipDetail, Counts computed, int variants, int materials, double maxFrameMs, ClipRecord[] clips)
    {
        var text = new StringBuilder();
        text.AppendLine("#1788 R5 prewarm evidence");
        text.AppendLine("format=" + EvidenceFormat);
        text.AppendLine("mode=" + mode);
        text.AppendLine("clipSource=" + clipSource);
        text.AppendLine("clipBundle=" + clipDetail);
        text.AppendLine("shipRenderers=" + computed.Renderers);
        text.AppendLine("variants=" + variants);
        text.AppendLine("materials=" + materials);
        text.AppendLine("computedVariants=" + computed.Variants);
        text.AppendLine("computedMaterials=" + computed.Materials);
        text.AppendLine("maxFrameMs=" + F2(maxFrameMs));
        text.AppendLine("clips=" + clips.Length);
        for (int i = 0; i < clips.Length; i++)
            text.AppendLine(string.Format(CultureInfo.InvariantCulture, "clip|i={0}|source={1}|name={2}|samples={3}|channels={4}|frequency={5}|sha256={6}",
                i, clips[i].Source, clips[i].Name, clips[i].Samples, clips[i].Channels, clips[i].Frequency, clips[i].Sha256));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
        File.WriteAllText(path, text.ToString());
    }

    private sealed class Evidence
    {
        internal string Mode, ClipSource;
        internal int ShipRenderers = -1, Variants = -1, Materials = -1;
        internal double MaxFrameMs = -1;
        internal readonly List<ClipRecord> Clips = new List<ClipRecord>();
    }

    private static Evidence ReadEvidence(string path)
    {
        if (!File.Exists(path)) return null;
        var evidence = new Evidence();
        foreach (string line in File.ReadAllLines(path))
        {
            if (line.StartsWith("clip|", StringComparison.Ordinal))
            {
                var fields = line.Split('|').Skip(1).Select(p => p.Split(new[] { '=' }, 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1]);
                evidence.Clips.Add(new ClipRecord
                {
                    Source = fields["source"], Name = fields["name"], Sha256 = fields["sha256"],
                    Samples = int.Parse(fields["samples"], CultureInfo.InvariantCulture),
                    Channels = int.Parse(fields["channels"], CultureInfo.InvariantCulture),
                    Frequency = int.Parse(fields["frequency"], CultureInfo.InvariantCulture),
                });
                continue;
            }
            int equals = line.IndexOf('=');
            if (equals < 0) continue;
            string key = line.Substring(0, equals), value = line.Substring(equals + 1);
            if (key == "mode") evidence.Mode = value;
            else if (key == "clipSource") evidence.ClipSource = value;
            else if (key == "shipRenderers") evidence.ShipRenderers = int.Parse(value, CultureInfo.InvariantCulture);
            else if (key == "variants") evidence.Variants = int.Parse(value, CultureInfo.InvariantCulture);
            else if (key == "materials") evidence.Materials = int.Parse(value, CultureInfo.InvariantCulture);
            else if (key == "maxFrameMs") evidence.MaxFrameMs = double.Parse(value, CultureInfo.InvariantCulture);
        }
        return evidence;
    }

    private static readonly Regex WarmedLine = new Regex(@"Blacksite prewarm warmed (\d+) ship shader variant\(s\) of (\d+) material\(s\)", RegexOptions.CultureInvariant);

    private static bool TryReadWarmed(Capture capture, out int variants, out int materials, out string line)
    {
        variants = materials = -1;
        line = capture.Lines.LastOrDefault(l => WarmedLine.IsMatch(l));
        if (line == null) return false;
        Match match = WarmedLine.Match(line);
        variants = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        materials = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
        return true;
    }

    private static string EvidencePath()
        => Arg("-prewarmEvidence") ?? Path.Combine(Application.dataPath, "../prewarm-evidence.txt");

    public static async Task Run(Assembly assembly)
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            throw new Exception("FAIL " + Row + ": the Prewarm group needs a graphics device (run RunNative.ps1 -Check Prewarm without -nographics); ShaderVariantCollection.WarmUp does nothing without one");
        Type prewarm = assembly.GetType(Ns + "BlacksiteRuntimePrewarm", true);
        Type policy = assembly.GetType(Ns + "BlacksiteAudioPolicy", true);
        Type loader = assembly.GetType(SharedNs + "ContractAssetLoader", true);
        Type bootstrap = assembly.GetType("Y4NGZCompany.Bootstrap.ContractsBootstrap", true);
        bool candidate = AccessTools.Method(prewarm, "AdvanceShipMaterialsForSpawn") != null;

        var owned = new List<AssetBundle>();
        var created = new List<AudioClip>();
        var failures = new List<string>();
        var capture = new Capture();
        FieldInfo logField = AccessTools.Field(bootstrap, "Log");
        var savedLog = (ManualLogSource)logField.GetValue(null);
        var source = savedLog ?? new ManualLogSource("Blacksite1788Prewarm");
        bool addedSource = false, addedListener = false;
        MethodInfo shipSetter = AccessTools.PropertySetter(loader, "BlacksiteShipPrefab");
        object savedShip = AccessTools.PropertyGetter(loader, "BlacksiteShipPrefab").Invoke(null, null);
        try
        {
            GameObject prefab = LoadShip(owned);
            AudioClip[] sources = LoadClips(owned, out string clipSource, out string clipDetail);
            Counts computed = Compute(prefab);
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[PrewarmTiming] mode={0} gpu={1} clipSource={2} clips={3} ({4}) shipRenderers={5} computedVariants={6} computedMaterials={7} unusable={8}",
                candidate ? "candidate" : "base", SystemInfo.graphicsDeviceType, clipSource, sources.Length,
                string.Join(",", sources.Select(c => c.name)), computed.Renderers, computed.Variants, computed.Materials, computed.Unusable));

            logField.SetValue(null, source);
            if (!Logger.Sources.Contains(source)) { Logger.Sources.Add(source); addedSource = true; }
            Logger.Listeners.Add(capture); addedListener = true;
            shipSetter.Invoke(null, new[] { prefab });
            AccessTools.Method(policy, "ResetRunState").Invoke(null, null);
            AccessTools.Method(prewarm, "ResetRunState")?.Invoke(null, null);

            if (candidate) await RunCandidate(assembly, prewarm, policy, prefab, sources, clipSource, clipDetail, computed, capture, created, failures, shipSetter);
            else await RunBase(prewarm, policy, sources, clipSource, clipDetail, computed, capture);
        }
        finally
        {
            if (addedListener) Logger.Listeners.Remove(capture);
            if (addedSource) Logger.Sources.Remove(source);
            logField.SetValue(null, savedLog);
            if (savedLog == null) source.Dispose();
            capture.Dispose();
            shipSetter.Invoke(null, new[] { savedShip });
            AccessTools.Method(policy, "ResetRunState").Invoke(null, null);
            AccessTools.Method(prewarm, "ResetRunState")?.Invoke(null, null);
            foreach (var clip in created) if (clip != null) Object.DestroyImmediate(clip);
            foreach (var bundle in owned) if (bundle != null) bundle.Unload(false);
        }
        if (failures.Count != 0) throw new Exception(string.Join(" | ", failures));
    }

    // ---- BASE DLL: report only ---------------------------------------------------------------------

    private static async Task RunBase(Type prewarm, Type policy, AudioClip[] sources, string clipSource, string clipDetail, Counts computed, Capture capture)
    {
        MethodInfo ship = AccessTools.Method(prewarm, "PrepareShipMaterials")
            ?? throw new MissingMethodException(prewarm.FullName, "PrepareShipMaterials");
        MethodInfo step = AccessTools.Method(policy, "PrepareHostedShotsStep");
        MethodInfo tryGet = AccessTools.Method(policy, "TryGetPreparedHostedShots");

        long start = Stopwatch.GetTimestamp();
        ship.Invoke(null, null);
        double shipMs = (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;
        Debug.Log("[PrewarmTiming] mode=base unit=ShipMaterials ms=" + F2(shipMs));
        double max = shipMs, firstClipMs = -1;
        bool done = false;
        for (int i = 0; i < MaxFrames && !done; i++)
        {
            await BlacksiteDoorApplyChecks.NextFrame();
            int frame = Time.frameCount;
            start = Stopwatch.GetTimestamp();
            done = (bool)step.Invoke(null, new object[] { sources, frame });
            double ms = (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;
            if (firstClipMs < 0) firstClipMs = ms;
            if (ms > max) max = ms;
            Debug.Log("[PrewarmTiming] mode=base unit=HostedClip ms=" + F2(ms));
        }
        if (!done) throw new Exception("FAIL " + Row + ": base hosted shots were not published within " + MaxFrames + " frames");
        var args = new object[] { sources, null };
        if (!(bool)tryGet.Invoke(null, args)) throw new Exception("FAIL " + Row + ": base TryGetPreparedHostedShots is false after publication");
        var shots = (AudioClip[])args[1];

        int variants = computed.Variants, materials = computed.Materials;
        string counted = "computed";
        if (TryReadWarmed(capture, out int loggedVariants, out int loggedMaterials, out string line))
        {
            variants = loggedVariants; materials = loggedMaterials; counted = "product log line";
            if (loggedVariants != computed.Variants || loggedMaterials != computed.Materials)
                Debug.Log("[PrewarmTiming] mode=base NOTE: product reported " + loggedVariants + "/" + loggedMaterials + " but the row computed " + computed.Variants + "/" + computed.Materials);
        }
        Debug.Log(string.Format(CultureInfo.InvariantCulture,
            "[PrewarmTiming] mode=base maxFrameMs={0} variants={1} materials={2} (counts from {3}; first hosted clip {4} ms, same-frame ship+clip {5} ms)",
            F2(max), variants, materials, counted, F2(firstClipMs), F2(shipMs + firstClipMs)));

        ClipRecord[] clips = Describe(sources, shots);
        foreach (ClipRecord clip in clips) Debug.Log("[PrewarmTiming] mode=base clip " + clip);
        string path = EvidencePath();
        WriteEvidence(path, "base", clipSource, clipDetail, computed, variants, materials, max, clips);
        Debug.Log("PASS " + Row + " base timings and evidence recorded (report only, no performance assertion): " + path);
        foreach (var clip in shots) if (clip != null && !sources.Contains(clip)) Object.DestroyImmediate(clip);
    }

    // ---- CANDIDATE DLL: the R5 contract ---------------------------------------------------------------

    // What one scenario's frames observed.
    private sealed class Drive
    {
        internal readonly List<string> BothOwners = new List<string>(), OverBudget = new List<string>(), RenderedEarly = new List<string>();
        internal double Max;
        internal readonly List<string> HoverRenderedEarly = new List<string>();
        internal string HoverError, HoverFirstRender;
        internal int HoverCopies;
        internal bool HoverFirstRenderReady;
        internal int Frames, ReadyFrame = -1, AudioFrame = -1, FirstRender = -1, BaselineRendering, HiddenFrames;
        internal bool FirstRenderReady, AudioDone, SpawnedReady, AwaitingAtSpawn, HiddenAtSpawn;
        internal readonly List<string> B1 = new List<string>(), PreExisting = new List<string>();
        internal readonly List<DecodeFrame> Decodes = new List<DecodeFrame>();
    }

    private sealed class DecodeFrame { internal int Frame; internal double Ms; internal bool Alone; internal string Units; }

    // The candidate's per-frame production calls in UpdateRuntimeCore's order, the hull spawned either late (frame SpawnIteration,
    // the placement-cache-hit window) or first (before the frame's first prewarm unit, so the hide path is exercised).
    private static async Task<Drive> DriveFrames(Assembly assembly, Type prewarm, Type policy, AudioClip[] sources, string scenario, bool spawnFirst)
    {
        MethodInfo step = AccessTools.Method(policy, "PrepareHostedShotsStep");
        MethodInfo advance = AccessTools.Method(prewarm, "Advance", new[] { typeof(bool) })
            ?? throw new MissingMethodException(prewarm.FullName, "Advance");
        MethodInfo readyGetter = AccessTools.PropertyGetter(prewarm, "ShipMaterialsReady")
            ?? throw new MissingMethodException(prewarm.FullName, "ShipMaterialsReady");
        bool Ready() => (bool)readyGetter.Invoke(null, null);
        Type shipType = assembly.GetType(Ns + "BlacksiteShipController", true);
        MethodInfo tick = AccessTools.Method(shipType, "TickShipPrewarm") ?? throw new MissingMethodException(shipType.FullName, "TickShipPrewarm");
        MethodInfo apply = AccessTools.Method(shipType, "ApplyHullPresentation") ?? throw new MissingMethodException(shipType.FullName, "ApplyHullPresentation");
        Type laneType = assembly.GetType(Ns + "BlacksitePreparationLane", true);
        object lane = AccessTools.Field(laneType, "Shared").GetValue(null);
        MethodInfo frameOwner = AccessTools.Method(laneType, "FrameOwner");

        // The product's own unit scopes say which owner ran a unit in a frame and what it cost; the lane's FrameOwner is printed beside them.
        int audioUnits = 0, prewarmUnits = 0;
        var units = new List<string>();
        var names = new List<string>();
        Action<string, long, bool> recorder = (name, startTicks, ok) =>
        {
            names.Add(name);
            units.Add(name + ":" + F2((Stopwatch.GetTimestamp() - startTicks) * 1000d / Stopwatch.Frequency));
            if (name.StartsWith("Soldier.Audio.Prepare.HostedClip", StringComparison.Ordinal)) audioUnits++;
            else if (name.StartsWith("Blacksite.Prewarm.", StringComparison.Ordinal)) prewarmUnits++;
        };
        Type scopeType = assembly.GetType("Y4NGZCompany.Escalations._Shared.MoonContractTimingScope", true);
        Type collectionType = scopeType.GetNestedType("Collection", BindingFlags.NonPublic | BindingFlags.Public)
            ?? throw new MissingMemberException(scopeType.FullName, "Collection");
        var collection = (IDisposable)Activator.CreateInstance(collectionType, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new object[] { recorder }, null);

        var d = new Drive();
        // BlacksiteRuntimePrewarm's compile stage state, read before and after each frame to name what a Compile unit compiled.
        FieldInfo fMethods = AccessTools.Field(prewarm, "_methods"), fIndex = AccessTools.Field(prewarm, "_methodIndex"),
            fCompiled = AccessTools.Field(prewarm, "_compiled"), fTypes = AccessTools.Field(prewarm, "_types");
        (MethodBase[] Methods, int Index, int Compiled, int Types) CompileState()
            => fMethods == null || fIndex == null || fCompiled == null || fTypes == null ? (null, 0, 0, 0)
                : ((MethodBase[])fMethods.GetValue(null), (int)fIndex.GetValue(null), (int)fCompiled.GetValue(null), (int)fTypes.GetValue(null));
        string MethodName(MethodBase method) => method == null ? "?" : method.DeclaringType?.FullName + "." + method.Name;
        string CompileInfo((MethodBase[] Methods, int Index, int Compiled, int Types) before, (MethodBase[] Methods, int Index, int Compiled, int Types) after)
        {
            if (fMethods == null) return "compiled=? (compile-stage fields not found)";
            // _methods is replaced when the stage moves to the next type: the first method is the one at the old index, the last the one
            // at index-1 of the current array (or the old array's tail when the new type has compiled nothing yet).
            string first = before.Methods != null && before.Index < before.Methods.Length ? MethodName(before.Methods[before.Index]) : "<start of next type>";
            string last = "none";
            if (after.Methods != null && after.Index > 0 && after.Index <= after.Methods.Length) last = MethodName(after.Methods[after.Index - 1]);
            else if (!ReferenceEquals(before.Methods, after.Methods) && before.Methods != null && before.Methods.Length > 0) last = MethodName(before.Methods[before.Methods.Length - 1]);
            return "compiled=" + (after.Compiled - before.Compiled) + " types=" + (after.Types - before.Types) + " firstMethod=" + first + " lastMethod=" + last;
        }
        bool unitList_HasCompile(List<string> scopes) => scopes.Any(s => s.StartsWith("Blacksite.Prewarm.Compile", StringComparison.Ordinal));
        BlacksiteDoorApplyChecks.Hull hull = null;
        Renderer[] hullRenderers = null;
        // The hover-grounded hull: ApplyHoverVisual builds MeshRenderer copies under "HoverPresentation" when IsHovering && IsGrounded.
        // IsHovering is _hoverDeployment.Value and IsGrounded is Phase Landed/Boarding (_phase, set to Landed in Spawn).
        MethodInfo applyHover = spawnFirst ? AccessTools.Method(assembly.GetType(Ns + "BlacksiteShipController", true), "ApplyHoverVisual") : null;
        void MakeHoverGrounded()
        {
            Type ship = hull.Ship.GetType();
            FieldInfo backing = AccessTools.Field(ship, "_hoverDeployment");
            PropertyInfo hovering = AccessTools.Property(ship, "IsHovering"), grounded = AccessTools.Property(ship, "IsGrounded");
            if (backing == null) d.HoverError = "the field backing IsHovering (_hoverDeployment) was not found on BlacksiteShipController";
            else if (hovering == null || grounded == null) d.HoverError = "BlacksiteShipController.IsHovering/IsGrounded was not found";
            else if (applyHover == null) d.HoverError = "BlacksiteShipController.ApplyHoverVisual was not found";
            else
            {
                BlacksiteDoorApplyChecks.Replicate(hull.Ship, "_hoverDeployment", true);
                if (!(bool)hovering.GetValue(hull.Ship) || !(bool)grounded.GetValue(hull.Ship))
                    d.HoverError = "the hull is not hover-grounded after setting _hoverDeployment and _phase (IsHovering=" + hovering.GetValue(hull.Ship) + ", IsGrounded=" + grounded.GetValue(hull.Ship) + ")";
            }
        }
        void ApplyHover()
        {
            if (d.HoverError == null) applyHover.Invoke(hull.Ship, null);
        }
        void ObserveHover(string label, Renderer[] all)
        {
            var copies = all.Where(r => r != null && r.transform.parent != null && r.transform.parent.name == "HoverPresentation").ToArray();
            if (copies.Length > d.HoverCopies) d.HoverCopies = copies.Length;
            int rendering = copies.Count(Rendering);
            if (rendering > 0 && !Ready()) d.HoverRenderedEarly.Add(label + "(" + rendering + " of " + copies.Length + " copies)");
            if (rendering > 0 && d.HoverFirstRender == null) { d.HoverFirstRender = label; d.HoverFirstRenderReady = Ready(); }
        }
        void Spawn()
        {
            // The hull spawns, asks whether the materials are ready and hides until they are.
            hull = new BlacksiteDoorApplyChecks.Hull(assembly);
            BlacksiteDoorApplyChecks.Replicate(hull.Ship, "_phase", (byte)1); // Landed: HullHidden is false, only the prewarm may hide it
            hullRenderers = hull.Ship.GetComponentsInChildren<Renderer>(true);
            d.BaselineRendering = hullRenderers.Count(Rendering);
            d.SpawnedReady = Ready();
            d.AwaitingAtSpawn = !d.SpawnedReady;
            BlacksiteDoorApplyChecks.Set(hull.Ship, "_awaitingShipPrewarm", d.AwaitingAtSpawn);
            if (spawnFirst) MakeHoverGrounded();
        }
        try
        {
            for (int i = 0; i < MaxFrames; i++)
            {
                await BlacksiteDoorApplyChecks.NextFrame();
                int frame = Time.frameCount;
                if (spawnFirst && i == 0)
                {
                    // OnNetworkSpawn's own presentation pass, before any prewarm unit has run for this prefab.
                    Spawn();
                    apply.Invoke(hull.Ship, null);
                    if (spawnFirst) ApplyHover();
                    hullRenderers = hull.Ship.GetComponentsInChildren<Renderer>(true);
                    int atSpawn = hullRenderers.Count(Rendering);
                    if (spawnFirst) ObserveHover("spawn", hullRenderers);
                    d.HiddenAtSpawn = atSpawn == 0;
                    if (d.HiddenAtSpawn) d.HiddenFrames++;
                    if (atSpawn > 0 && !Ready()) d.RenderedEarly.Add("spawn(" + atSpawn + " renderers)");
                    Debug.Log(string.Format(CultureInfo.InvariantCulture,
                        "[PrewarmTiming] mode=candidate scenario={0} spawn awaiting={1} hullRendering={2} shipMaterialsReady={3}", scenario, d.AwaitingAtSpawn, atSpawn, Ready()));
                }
                audioUnits = prewarmUnits = 0;
                units.Clear();
                names.Clear();
                var compileBefore = CompileState();
                int gcBefore = GC.CollectionCount(0);
                long start = Stopwatch.GetTimestamp();
                // UpdateRuntimeCore's order: hosted shots first, then the prewarm; the spawned ship's Update ticks its own share.
                d.AudioDone = (bool)step.Invoke(null, new object[] { sources, frame });
                advance.Invoke(null, new object[] { true });
                int advanceUnits = prewarmUnits;
                if (hull != null) tick.Invoke(hull.Ship, null);
                int claimUnits = prewarmUnits - advanceUnits;
                double ms = (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;
                int gcDelta = GC.CollectionCount(0) - gcBefore;
                var compileAfter = CompileState();
                string compileInfo = unitList_HasCompile(units) ? CompileInfo(compileBefore, compileAfter) : "";
                d.Frames = i + 1;
                string unitList = units.Count == 0 ? "none" : string.Join(",", units);
                if (ms > d.Max) d.Max = ms;
                string frameDetail = i + ":" + F2(ms) + "[" + unitList + "] gc=" + gcDelta + (compileInfo.Length == 0 ? "" : " " + compileInfo);
                if (ms > FrameLimitMs) d.OverBudget.Add(frameDetail);
                bool onlyDecode = names.Count == 1 && names[0] == DecodeUnit;
                if (ms > FrameLimitMs && !onlyDecode && names.Any(IsR5Unit)) d.B1.Add(frameDetail);
                if (names.Contains(DecodeUnit)) d.Decodes.Add(new DecodeFrame { Frame = i, Ms = ms, Alone = onlyDecode, Units = unitList });
                if (ms > FrameLimitMs && names.Any(n => !IsR5Unit(n))) d.PreExisting.Add(frameDetail);
                // Lane rule 1, strict: no frame, the spawned ship's claim-opening frame included, runs an audio unit and a prewarm unit.
                if (audioUnits > 0 && prewarmUnits > 0)
                    d.BothOwners.Add(i + "(frame " + frame + ", audio=" + audioUnits + ", prewarm=" + prewarmUnits + ", of which ship claim=" + claimUnits + ")");
                if (audioUnits > 0 || prewarmUnits > 0)
                {
                    object laneOwner = frameOwner.Invoke(lane, new object[] { frame });
                    Debug.Log(string.Format(CultureInfo.InvariantCulture, "[PrewarmTiming] mode=candidate frame={0} owner={1} ms={2} laneOwner={3} units={4} scenario={5} gc={6}{7}",
                        i, audioUnits > 0 && prewarmUnits > 0 ? "Both" : audioUnits > 0 ? "Audio" : "Prewarm", F2(ms), laneOwner == null ? "none" : laneOwner.ToString(), unitList, scenario, gcDelta,
                        compileInfo.Length == 0 ? "" : " " + compileInfo));
                }
                if (d.AudioDone && d.AudioFrame < 0) d.AudioFrame = i;
                if (Ready() && d.ReadyFrame < 0) d.ReadyFrame = i;

                if (!spawnFirst && i == SpawnIteration) Spawn();
                if (hull != null)
                {
                    apply.Invoke(hull.Ship, null);
                    if (spawnFirst) ApplyHover();
                    hullRenderers = hull.Ship.GetComponentsInChildren<Renderer>(true); // re-collected: HoverPresentation copies appear after spawn
                    int rendering = hullRenderers.Count(Rendering);
                    if (spawnFirst) ObserveHover(i.ToString(), hullRenderers);
                    bool ready = Ready();
                    if (rendering == 0) d.HiddenFrames++;
                    if (rendering > 0 && !ready) d.RenderedEarly.Add(i + "(" + rendering + " renderers)");
                    if (rendering > 0 && d.FirstRender < 0) { d.FirstRender = i; d.FirstRenderReady = ready; }
                    if (spawnFirst || i >= SpawnIteration)
                        Debug.Log(string.Format(CultureInfo.InvariantCulture, "[PrewarmTiming] mode=candidate frame={0} hullRendering={1} shipMaterialsReady={2} scenario={3}", i, rendering, ready, scenario));
                }
                if (hull != null && d.AudioDone && d.ReadyFrame >= 0 && d.FirstRender >= 0) break;
            }
        }
        finally
        {
            collection.Dispose();
            if (hull != null) hull.Dispose();
        }
        return d;
    }

    // A ship prefab of a new identity with the real prefab's renderers and materials, so the staging restarts from its first unit
    // without instantiating the networked ship.
    private static GameObject FreshShip(GameObject prefab)
    {
        var root = new GameObject("PrewarmFreshShip");
        root.SetActive(false);
        foreach (Renderer renderer in prefab.GetComponentsInChildren<Renderer>(true))
        {
            var child = new GameObject(renderer.name);
            child.transform.SetParent(root.transform, false);
            child.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
        }
        return root;
    }

    private static async Task RunCandidate(Assembly assembly, Type prewarm, Type policy, GameObject prefab, AudioClip[] sources,
        string clipSource, string clipDetail, Counts computed, Capture capture, List<AudioClip> created, List<string> failures, MethodInfo shipSetter)
    {
        MethodInfo tryGet = AccessTools.Method(policy, "TryGetPreparedHostedShots");

        Drive s = await DriveFrames(assembly, prewarm, policy, sources, "late-spawn", false);
        double max = s.Max;
        int frames = s.Frames;

        int stagedVariants = -1, stagedMaterials = -1;
        bool captured = TryReadWarmed(capture, out stagedVariants, out stagedMaterials, out string warmedLine);
        Debug.Log(string.Format(CultureInfo.InvariantCulture,
            "[PrewarmTiming] mode=candidate frames={0} maxFrameMs={1} variants={2} materials={3} readyFrame={4} firstRenderFrame={5} audioFrame={6}",
            frames, F2(max), stagedVariants, stagedMaterials, s.ReadyFrame, s.FirstRender, s.AudioFrame));
        if (warmedLine != null) Debug.Log("[PrewarmTiming] mode=candidate product line: " + warmedLine);

        Check(failures, "(a) no frame has both an audio unit and a prewarm unit", s.BothOwners.Count == 0,
            s.BothOwners.Count == 0 ? "owner per frame holds over " + frames + " frames" : "frames: " + string.Join(", ", s.BothOwners));
        Evidence evidence = ReadEvidence(EvidencePath());
        CheckBudget(failures, "", s, evidence);

        bool baseEvidence = evidence != null && evidence.Mode == "base" && evidence.ClipSource == clipSource;
        bool variantsMatch = captured && stagedVariants == computed.Variants && stagedMaterials == computed.Materials;
        string variantDetail = captured
            ? "staged " + stagedVariants + " variants of " + stagedMaterials + " materials; computed " + computed.Variants + " of " + computed.Materials
            : "the product's 'Blacksite prewarm warmed' info line was never logged";
        Check(failures, "(c) the staged variant count equals the count computed from the prefab with the base rule", variantsMatch, variantDetail);
        if (evidence == null) Debug.Log("[PrewarmTiming] no base evidence at " + EvidencePath() + "; (c) compares the computed count only");
        else if (!baseEvidence) Debug.Log("[PrewarmTiming] evidence at " + EvidencePath() + " is not a base run on the same clip source (mode=" + evidence.Mode + ", clipSource=" + evidence.ClipSource + "); not compared");
        else
            Check(failures, "(c) the staged variant count equals the base run's evidence", captured && stagedVariants == evidence.Variants && stagedMaterials == evidence.Materials && computed.Renderers == evidence.ShipRenderers,
                "evidence " + evidence.Variants + " variants of " + evidence.Materials + " materials on " + evidence.ShipRenderers + " renderers; staged " + stagedVariants + "/" + stagedMaterials + " on " + computed.Renderers);

        var shots = new object[] { sources, null };
        bool published = (bool)tryGet.Invoke(null, shots);
        var published0 = published ? (AudioClip[])shots[1] : null;
        ClipRecord[] actual = published ? Describe(sources, published0) : new ClipRecord[0];
        ClipRecord[] expected;
        string expectedFrom;
        if (baseEvidence && evidence.Clips.Count == sources.Length)
        {
            expected = evidence.Clips.ToArray();
            expectedFrom = "base evidence " + EvidencePath();
        }
        else
        {
            // No usable base evidence: the product's own synchronous path, in a fresh policy state, is the reference.
            AccessTools.Method(policy, "ResetRunState").Invoke(null, null);
            var synchronous = (AudioClip[])AccessTools.Method(policy, "NormalizedHostedShots").Invoke(null, new object[] { sources });
            expected = Describe(sources, synchronous);
            foreach (var clip in synchronous) if (clip != null && !sources.Contains(clip)) created.Add(clip);
            expectedFrom = "the synchronous fallback after ResetRunState (" + (evidence == null ? "no base evidence file" : "base evidence unusable for this clip source") + ")";
        }
        if (published0 != null) foreach (var clip in published0) if (clip != null && !sources.Contains(clip)) created.Add(clip);
        bool same = published && actual.Length == expected.Length;
        for (int i = 0; same && i < actual.Length; i++) same = actual[i].Same(expected[i]);
        Check(failures, "(d) every published normalised clip equals the reference samples/channels/frequency/SHA-256", same,
            "against " + expectedFrom + "; published " + (published ? string.Join(", ", actual.Select(r => r.ToString())) : "NOTHING")
            + "; reference " + string.Join(", ", expected.Select(r => r.ToString())));

        bool earlyOk = s.RenderedEarly.Count == 0 && s.FirstRender >= 0 && s.FirstRenderReady && s.BaselineRendering > 0;
        Check(failures, "(e) no hull renderer renders before the ship materials are ready, and the first rendered frame is a ready one", earlyOk,
            "hull renderers rendering at spawn " + s.BaselineRendering + "; ready at spawn " + s.SpawnedReady + "; hidden frames " + s.HiddenFrames
            + "; ready frame " + s.ReadyFrame + "; first render frame " + s.FirstRender + " (ready=" + s.FirstRenderReady + ")"
            + (s.RenderedEarly.Count == 0 ? "" : "; rendering while not ready: " + string.Join(", ", s.RenderedEarly)));
        if (s.SpawnedReady) Debug.Log("[PrewarmTiming] NOTE: the ship materials were already ready at the spawn frame; (e) proved only the visible path (see scenario spawn-first)");
        Check(failures, "(f) both preparations finish within " + MaxFrames + " frames", s.AudioDone && s.ReadyFrame >= 0,
            "ship materials ready at frame " + s.ReadyFrame + ", hosted shots published at frame " + s.AudioFrame + ", " + frames + " frames run");

        WriteEvidence(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(EvidencePath())), Path.GetFileNameWithoutExtension(EvidencePath()) + "-candidate" + Path.GetExtension(EvidencePath())),
            "candidate", clipSource, clipDetail, computed, stagedVariants, stagedMaterials, max, actual);

        // Scenario 2, spawn-first: the hull spawns before the first prewarm unit of a ship prefab of a new identity, so the staging
        // restarts from its first unit and the hide path (not only the visible one) is what the frames observe.
        GameObject fresh = null;
        try
        {
            AccessTools.Method(policy, "ResetRunState").Invoke(null, null);
            AccessTools.Method(prewarm, "ResetRunState").Invoke(null, null);
            fresh = FreshShip(prefab);
            shipSetter.Invoke(null, new object[] { fresh });
            Drive f = await DriveFrames(assembly, prewarm, policy, sources, "spawn-first", true);
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[PrewarmTiming] mode=candidate scenario=spawn-first hiddenFrames={0} readyFrame={1} firstRenderFrame={2} hiddenAtSpawn={3} frames={4} maxFrameMs={5}",
                f.HiddenFrames, f.ReadyFrame, f.FirstRender, f.HiddenAtSpawn, f.Frames, F2(f.Max)));
            Check(failures, "spawn-first: the hull was awaiting the ship prewarm at spawn (ShipMaterialsReady false)", f.AwaitingAtSpawn,
                "awaiting " + f.AwaitingAtSpawn + ", ready at spawn " + f.SpawnedReady);
            Check(failures, "spawn-first: at least one frame had no hull renderer rendering", f.HiddenFrames >= 1,
                "hidden frames " + f.HiddenFrames + " (at spawn: " + f.HiddenAtSpawn + "); renderers rendering before the warm-up: " + f.BaselineRendering);
            Check(failures, "spawn-first: no renderer rendered while ShipMaterialsReady was false", f.RenderedEarly.Count == 0,
                f.RenderedEarly.Count == 0 ? "none over " + f.Frames + " frames" : string.Join(", ", f.RenderedEarly));
            Check(failures, "spawn-first: the first rendered frame has ShipMaterialsReady true", f.FirstRender >= 0 && f.FirstRenderReady,
                "ready frame " + f.ReadyFrame + ", first render frame " + f.FirstRender + " (ready=" + f.FirstRenderReady + ")");
            Check(failures, "spawn-first: (a) no frame has both an audio unit and a prewarm unit", f.BothOwners.Count == 0,
                f.BothOwners.Count == 0 ? "owner per frame holds over " + f.Frames + " frames" : "frames: " + string.Join(", ", f.BothOwners));
            Check(failures, "spawn-first: hover copies exist and none renders while ShipMaterialsReady is false",
                f.HoverError == null && f.HoverCopies > 0 && f.HoverRenderedEarly.Count == 0,
                f.HoverError != null ? "FAIL setup: " + f.HoverError
                    : "copies " + f.HoverCopies + "; first copy rendering at " + (f.HoverFirstRender ?? "never") + " (ready=" + f.HoverFirstRenderReady + ")"
                      + (f.HoverRenderedEarly.Count == 0 ? "" : "; copies rendering while not ready: " + string.Join(", ", f.HoverRenderedEarly)));
            CheckBudget(failures, "spawn-first: ", f, evidence);
            var again = new object[] { sources, null };
            if ((bool)tryGet.Invoke(null, again))
                foreach (var clip in (AudioClip[])again[1]) if (clip != null && !sources.Contains(clip)) created.Add(clip);
        }
        finally
        {
            if (fresh != null) Object.DestroyImmediate(fresh);
        }
    }

    private const string DecodeUnit = "Soldier.Audio.Prepare.HostedClip.Load";

    // The #1788 R5 units: the ship shader staging's Collect/Warm and the hosted shots' Load/Measure/Scale.
    private static bool IsR5Unit(string name)
        => name.StartsWith("Blacksite.Prewarm.ShipMaterials.", StringComparison.Ordinal)
           || name.StartsWith("Soldier.Audio.Prepare.HostedClip.", StringComparison.Ordinal);

    // (b1) the R5 units' frames stay within the limit except one lone indivisible engine decode; (b2) that decode runs alone and
    // under the base's single worst frame; (b3) report only: the pre-existing stages (Compile, Voice, Controller) over the limit.
    private static void CheckBudget(List<string> failures, string prefix, Drive d, Evidence evidence)
    {
        Check(failures, prefix + "(b1) every frame of the #1788 R5 units stays within " + F2(FrameLimitMs) + " ms, except a frame whose only unit is one indivisible engine decode",
            d.B1.Count == 0,
            "max " + F2(d.Max) + " ms over " + d.Frames + " frames" + (d.B1.Count == 0 ? "" : "; over (frame:ms[units] gc=): " + string.Join(", ", d.B1)));
        bool haveBase = evidence != null && evidence.Mode == "base" && evidence.MaxFrameMs >= 0;
        foreach (DecodeFrame decode in d.Decodes)
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[PrewarmTiming] indivisible frame={0} unit=HostedClip.Load ms={1} baseMaxFrameMs={2} alone={3} scenario={4}",
                decode.Frame, F2(decode.Ms), haveBase ? F2(evidence.MaxFrameMs) : "missing", decode.Alone, prefix.Length == 0 ? "late-spawn" : prefix.Trim(' ', ':')));
        bool alone = d.Decodes.All(x => x.Alone);
        bool below = haveBase && d.Decodes.All(x => x.Ms < evidence.MaxFrameMs);
        Check(failures, prefix + "(b2) an indivisible decode frame runs that one unit alone and stays below the base single frame",
            haveBase && alone && below,
            !haveBase ? "the base evidence file (mode=base, maxFrameMs) is missing at " + EvidencePath()
                : d.Decodes.Count + " decode frame(s), base maxFrameMs " + F2(evidence.MaxFrameMs)
                  + (d.Decodes.Count == 0 ? "" : "; " + string.Join(", ", d.Decodes.Select(x => x.Frame + ":" + F2(x.Ms) + "[" + x.Units + "]"))));
        foreach (string note in d.PreExisting)
            Debug.Log("[PrewarmTiming] NOTE pre-existing stage over " + F2(FrameLimitMs) + " ms: " + note);
        Check(failures, prefix + "(b3) pre-existing stages over " + F2(FrameLimitMs) + " ms (report only)", true,
            d.PreExisting.Count == 0 ? "none" : string.Join(", ", d.PreExisting));
    }

    // What a camera would draw: Renderer.enabled, an active object, and not forced off (how the hull hides itself).
    private static bool Rendering(Renderer renderer)
        => renderer != null && renderer.enabled && !renderer.forceRenderingOff && renderer.gameObject.activeInHierarchy;
}
