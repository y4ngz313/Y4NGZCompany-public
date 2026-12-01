using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using Logger = BepInEx.Logging.Logger;
using Object = UnityEngine.Object;

// Invoke the actual loaders against the shipped bundles with cold lookup/missing
// caches. The expected source inventory is independent of the production routing table:
// equipment a832e0017adf / contracts 2815d23252d6.
public static class BlacksiteAudioLookupChecks
{
    private const string Row = "#1788 R12 audio lookup";
    private const string ShadowDoorStem = "universfield-opening-metal-door-199581";
    private static readonly string[] EquipmentVoices =
    {
        "unitisinbound", "unitismovingin", "readyweapons", "weaponsoffsafeprepforcontact",
        "weareinaninfestationzone", "chatter_alert1", "chatter_callcontacttarget1", "designatetargetas",
        "engaging", "executingfullresponse", "chatter_callcontactparasitics", "readyweaponshostilesinbound",
        "cover", "coverme", "fixsightlinesmovein", "callhotpoint", "chatter_affirmative", "chatter_affirmative2",
        "chatter_confirmsectornotsterile", "sectorisnotsecure", "overwatchconfirmhvtcontained", "heavyresistance",
        "overwatchrequestreinforcement", "overwatchrequestreserveactivation", "overwatchsectoroverrun",
        "isfinalteamunitbackup", "targetblackout", "chatter_affirmativewegothimnow", "sectorissecurenovison",
        "unitisclosing", "chatter_callhotpoint", "engagedincleanup", "Chatter_administer"
    };
    private static readonly string[] ContractVoices =
    {
        "containmentproceeding", "takehimdown", "visualonexogens", "outbreak", "combine-move-in", "contained",
        "onedown", "combine-one-down-1", "targetsterlized", "closing", "lostcontact", "hasnegativemovement",
        "combine-negative-movement", "targetcompromisedmovein", "delivered", "reportpositions", "antiseptic",
        "combine-stay-alert", "stayalertreportsightlines", "priority1objective", "prioritytwoescapee",
        "closing2", "thatsitwrapitup", "copy", "copythat", "covering"
    };

    private sealed class Capture : ILogListener
    {
        internal readonly List<string> BepInExLines = new List<string>();
        internal readonly List<string> UnityLines = new List<string>();
        public void LogEvent(object sender, LogEventArgs args) => BepInExLines.Add(args.Data == null ? "" : args.Data.ToString());
        internal void UnityLog(string line, string trace, LogType type) => UnityLines.Add(line);
        public void Dispose() { }
    }

    private static List<DictionaryEntry> Snapshot(IDictionary dictionary)
    {
        var entries = new List<DictionaryEntry>(dictionary.Count);
        foreach (DictionaryEntry entry in dictionary) entries.Add(entry);
        return entries;
    }

    private static void Restore(IDictionary dictionary, List<DictionaryEntry> entries)
    {
        dictionary.Clear();
        foreach (DictionaryEntry entry in entries) dictionary.Add(entry.Key, entry.Value);
    }

    private static void Check(List<string> failures, string assertion, bool pass, string detail = null)
    {
        string label = Row + ": " + assertion;
        Debug.Log((pass ? "PASS " : "FAIL ") + label + (detail == null ? "" : " [" + detail + "]"));
        if (!pass) failures.Add(label);
    }

    private static bool MissingAudio(string line) => line.IndexOf("no AudioClip named", StringComparison.OrdinalIgnoreCase) >= 0;
    private static object Property(Type type, string name) => AccessTools.Property(type, name).GetValue(null);
    private static AudioClip[] Pool(Type type, string name) => (AudioClip[])Property(type, name);

    public static void Run(Assembly assembly)
    {
        string[] args = Environment.GetCommandLineArgs();
        int contractsIndex = Array.IndexOf(args, "-contractsBundlePath"), equipmentIndex = Array.IndexOf(args, "-equipmentBundlePath");
        if (contractsIndex < 0 || contractsIndex + 1 >= args.Length || equipmentIndex < 0 || equipmentIndex + 1 >= args.Length)
            throw new ArgumentException(Row + " requires -contractsBundlePath and -equipmentBundlePath");
        Type loader = assembly.GetType("Y4NGZCompany.Contracts._Shared.ContractAssetLoader", true);
        Type equipmentType = assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteEquipmentAssets", true);
        Type bootstrap = assembly.GetType("Y4NGZCompany.Bootstrap.ContractsBootstrap", true);
        FieldInfo logField = AccessTools.Field(bootstrap, "Log");
        var savedLog = (ManualLogSource)logField.GetValue(null);
        var source = savedLog ?? new ManualLogSource("Blacksite1788AudioLookup");
        bool addedSource = false, addedListener = false, addedUnityListener = false;
        var capture = new Capture();
        var properties = loader.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Where(p => p.GetSetMethod(true) != null && (p.Name == "Bundle" || p.Name.StartsWith("Breach", StringComparison.Ordinal) ||
                (p.Name.StartsWith("Blacksite", StringComparison.Ordinal) && (p.PropertyType == typeof(AudioClip) || p.PropertyType == typeof(AudioClip[])))))
            .ToDictionary(p => p, p => p.GetValue(null));
        var voices = (IDictionary)AccessTools.Field(loader, "BlacksiteVoiceClips").GetValue(null);
        var savedVoices = Snapshot(voices);
        var assets = (IDictionary)AccessTools.Field(equipmentType, "Assets").GetValue(null);
        var savedAssets = Snapshot(assets);
        var missing = (HashSet<string>)AccessTools.Field(equipmentType, "Missing").GetValue(null);
        string[] savedMissing = missing.ToArray();
        // Absent on e72e5d57; clear when present so All cannot spend a warning before this row.
        var contractMissing = AccessTools.Field(loader, "MissingBlacksiteAndShadowRaidAudioClips")?.GetValue(null) as HashSet<string>;
        string[] savedContractMissing = contractMissing?.ToArray();
        var equipmentVoiceStems = AccessTools.Field(loader, "BlacksiteEquipmentVoiceStems")?.GetValue(null) as HashSet<string>;
        string[] savedEquipmentVoiceStems = equipmentVoiceStems?.ToArray();
        FieldInfo attemptedField = AccessTools.Field(equipmentType, "_attempted"), bundleField = AccessTools.Field(equipmentType, "_bundle");
        object savedAttempted = attemptedField.GetValue(null), savedEquipmentBundle = bundleField.GetValue(null);
        AssetBundle contracts = null, equipment = null;
        bool ownsContracts = false, ownsEquipment = false;
        var failures = new List<string>();
        var oldEmbedded = new HashSet<AudioClip>(EmbeddedClips(loader));
        try
        {
            // Same real-bundle markers as MeleeConnectChecks; never unload a prior fixture's bundle.
            contracts = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains("assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab"));
            ownsContracts = contracts == null;
            if (ownsContracts) contracts = AssetBundle.LoadFromFile(args[contractsIndex + 1]);
            equipment = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.LoadAsset<RuntimeAnimatorController>("BlacksiteBatonRuntime") != null);
            ownsEquipment = equipment == null;
            if (ownsEquipment) equipment = AssetBundle.LoadFromFile(args[equipmentIndex + 1]);
            if (contracts == null || equipment == null) throw new Exception("FAIL " + Row + ": both shipped bundles must load");
            AccessTools.Property(loader, "Bundle").SetValue(null, contracts);
            attemptedField.SetValue(null, true);
            bundleField.SetValue(null, equipment);
            assets.Clear();
            missing.Clear();
            contractMissing?.Clear();
            voices.Clear();

            logField.SetValue(null, source);
            if (!Logger.Sources.Contains(source)) { Logger.Sources.Add(source); addedSource = true; }
            Logger.Listeners.Add(capture); addedListener = true;
            Application.logMessageReceived += capture.UnityLog; addedUnityListener = true;
            AccessTools.Method(loader, "LoadBlacksiteAudio").Invoke(null, null);
            // Exercise the actual Shadow Raid caller too, not a renamed audio helper.
            AccessTools.Method(loader, "LoadShadowRaidAssets").Invoke(null, null);
            Application.logMessageReceived -= capture.UnityLog; addedUnityListener = false;
            Logger.Listeners.Remove(capture); addedListener = false;

            string[] bepWarnings = capture.BepInExLines.Where(MissingAudio).ToArray();
            string[] unityWarnings = capture.UnityLines.Where(MissingAudio).ToArray();
            Check(failures, "cold real-bundle load emits zero missing-AudioClip warnings",
                bepWarnings.Length == 0 && unityWarnings.Length == 0,
                "BepInEx=" + bepWarnings.Length + ", Unity=" + unityWarnings.Length +
                (bepWarnings.Length + unityWarnings.Length == 0 ? "" : "; " + string.Join(" | ", bepWarnings.Concat(unityWarnings).Distinct())));
            Check(failures, "singles=2", Pool(loader, "BlacksiteGunshotSingleClips").Length == 2);
            Check(failures, "gear=5", Pool(loader, "BlacksiteGearFoleyClips").Length == 5);
            Check(failures, "hit=3", Pool(loader, "BlacksiteHitReactionClips").Length == 3);
            Check(failures, "death=7", Pool(loader, "BlacksiteDeathReactionClips").Length == 7);
            var distinctVoices = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
            bool sameStemSameClip = true;
            foreach (DictionaryEntry entry in voices)
                foreach (AudioClip clip in (AudioClip[])entry.Value)
                {
                    if (clip == null) { sameStemSameClip = false; continue; }
                    if (distinctVoices.TryGetValue(clip.name, out AudioClip previous)) sameStemSameClip &= previous == clip;
                    else distinctVoices.Add(clip.name, clip);
                }
            var expectedStems = new HashSet<string>(EquipmentVoices.Concat(ContractVoices), StringComparer.OrdinalIgnoreCase);
            Check(failures, "voices=59 distinct expected stems", distinctVoices.Count == 59 && expectedStems.SetEquals(distinctVoices.Keys));
            Check(failures, "reused voice stems keep one clip identity across event pools", sameStemSameClip);
            foreach (string stem in EquipmentVoices)
            {
                AudioClip expected = equipment.LoadAsset<AudioClip>(stem);
                Check(failures, "voice " + stem + " uses equipment bundle copy",
                    expected != null && distinctVoices.TryGetValue(stem, out AudioClip actual) && actual == expected);
            }
            foreach (string stem in ContractVoices)
            {
                AudioClip expected = contracts.LoadAsset<AudioClip>(stem);
                Check(failures, "voice " + stem + " uses contracts bundle copy",
                    expected != null && distinctVoices.TryGetValue(stem, out AudioClip actual) && actual == expected);
            }
            CheckContractPool(failures, loader, contracts, "BlacksiteGunshotSingleClips", "gunshot01", "gunshot02");
            CheckContractPool(failures, loader, contracts, "BlacksiteGearFoleyClips", "Gear_01", "Gear_02", "Gear_03", "Gear_04", "Gear_05");
            CheckContractPool(failures, loader, contracts, "BlacksiteHitReactionClips", "Hit_01", "Hit_02", "Hit_03");
            CheckContractPool(failures, loader, contracts, "BlacksiteDeathReactionClips", "Death_01", "Death_02", "Death_03", "Death_04", "Death_05", "Death_06", "Death_07");
            CheckContractClip(failures, loader, contracts, "BlacksiteGunshotBurstClip", "gunshot_3_round_burst");
            CheckContractClip(failures, loader, contracts, "BlacksiteGrenadeClip", "grenade");
            CheckContractClip(failures, loader, contracts, "BreachContainerDoorOpenClip", ShadowDoorStem);
            string[] summaries = capture.BepInExLines.Where(l => l.StartsWith("[MoonContracts] Blacksite audio loaded: ", StringComparison.Ordinal)).ToArray();
            Check(failures, "BepInEx summary retains singles=2 gear=5 hit=3 death=7 voices=59",
                summaries.Length == 1 && summaries[0].Contains("singles=2,") && summaries[0].Contains("gear=5, hit=3, death=7, voices=59."),
                string.Join(" | ", summaries));

            const string fallbackStem = "takehimdown";
            AudioClip expectedFallback = (AudioClip)AccessTools.Method(loader, "LoadContractAudioClip").Invoke(null, new object[] { fallbackStem });
            AudioClip actualFallback = null;
            bool absentFromEquipment = equipment.LoadAsset<AudioClip>(fallbackStem) == null;
            capture.BepInExLines.Clear();
            if (equipmentVoiceStems != null)
            {
                equipmentVoiceStems.Add(fallbackStem);
                assets.Remove(fallbackStem);
                missing.Remove(fallbackStem);
                contractMissing?.Remove(fallbackStem);
                Logger.Listeners.Add(capture); addedListener = true;
                try
                {
                    actualFallback = (AudioClip)AccessTools.Method(loader, "LoadBlacksiteVoiceClip").Invoke(null, new object[] { fallbackStem });
                }
                finally
                {
                    Logger.Listeners.Remove(capture); addedListener = false;
                }
            }
            string[] fallbackWarnings = capture.BepInExLines.Where(line =>
                line.StartsWith("[Blacksite.Equipment]", StringComparison.Ordinal) ||
                line.StartsWith("[MoonContracts] no AudioClip", StringComparison.Ordinal)).ToArray();
            const string fallbackAssertion = "#1788 R12: a whitelisted voice stem missing from the equipment bundle falls back to lgucontracts.bundle without a warning";
            bool fallbackPass = absentFromEquipment && expectedFallback != null && actualFallback == expectedFallback && fallbackWarnings.Length == 0;
            Debug.Log((fallbackPass ? "PASS " : "FAIL ") + fallbackAssertion +
                " [warnings=" + fallbackWarnings.Length + (fallbackWarnings.Length == 0 ? "" : "; " + string.Join(" | ", fallbackWarnings)) + "]");
            if (!fallbackPass) failures.Add(fallbackAssertion);
        }
        finally
        {
            if (addedUnityListener) Application.logMessageReceived -= capture.UnityLog;
            if (addedListener) Logger.Listeners.Remove(capture);
            if (addedSource) Logger.Sources.Remove(source);
            logField.SetValue(null, savedLog);
            if (savedLog == null) source.Dispose();
            capture.Dispose();
            // LoadBlacksiteAudio decodes seven embedded WAVs into owned native clips. Do not retain
            // them after restoring the old properties, or destroy a bundle fallback/prior clip.
            foreach (AudioClip clip in EmbeddedClips(loader).Distinct())
                if (clip != null && !oldEmbedded.Contains(clip) &&
                    (contracts == null || contracts.LoadAsset<AudioClip>(clip.name) != clip) &&
                    (equipment == null || equipment.LoadAsset<AudioClip>(clip.name) != clip)) Object.DestroyImmediate(clip);
            foreach (var property in properties) property.Key.SetValue(null, property.Value);
            Restore(voices, savedVoices);
            Restore(assets, savedAssets);
            missing.Clear();
            foreach (string stem in savedMissing) missing.Add(stem);
            if (contractMissing != null) { contractMissing.Clear(); foreach (string stem in savedContractMissing) contractMissing.Add(stem); }
            if (equipmentVoiceStems != null) { equipmentVoiceStems.Clear(); foreach (string stem in savedEquipmentVoiceStems) equipmentVoiceStems.Add(stem); }
            attemptedField.SetValue(null, savedAttempted);
            bundleField.SetValue(null, savedEquipmentBundle);
            if (ownsEquipment && equipment != null) equipment.Unload(false);
            if (ownsContracts && contracts != null) contracts.Unload(false);
        }
        if (failures.Count != 0) throw new Exception(string.Join(" | ", failures));
    }

    private static IEnumerable<AudioClip> EmbeddedClips(Type loader)
    {
        foreach (AudioClip clip in Pool(loader, "BlacksiteFootstepClips")) yield return clip;
        yield return (AudioClip)Property(loader, "BlacksiteBatonEquipClip");
        yield return (AudioClip)Property(loader, "BlacksiteBatonStowClip");
    }

    private static void CheckContractPool(List<string> failures, Type loader, AssetBundle contracts, string property, params string[] stems)
    {
        AudioClip[] actual = Pool(loader, property);
        foreach (string stem in stems)
        {
            AudioClip expected = contracts.LoadAsset<AudioClip>(stem);
            Check(failures, "sound " + stem + " uses contracts bundle copy", expected != null && actual.Contains(expected));
        }
    }

    private static void CheckContractClip(List<string> failures, Type loader, AssetBundle contracts, string property, string stem)
    {
        AudioClip expected = contracts.LoadAsset<AudioClip>(stem);
        Check(failures, "sound " + stem + " uses contracts bundle copy", expected != null && (AudioClip)Property(loader, property) == expected);
    }
}
