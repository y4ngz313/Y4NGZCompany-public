using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Networking;

namespace Y4NGZCompany.Experience.Audio
{
    /// <summary>
    /// Every client-side audio layer this mod plays, in one place (#166, #361).
    ///
    ///   ground   the room tone. Non-tonal, 2D, constant while inside. One clip per
    ///            round from the pool matching the interior. Never fully ducks.
    ///   atmos    the mood. Tonal, 2D, layered over ground and modulated by how
    ///            isolated the player is. Swells on spawn waves. Muted whenever a
    ///            sting or the escalation cue is playing.
    ///   machines looping emitters parked on AINodes for the round, so interiors
    ///            gain audible landmarks.
    ///   spots    one-shots biased toward places the player cannot see, lowpassed
    ///            when occluded, with an enforced silence budget.
    ///   stings   the jumpscare on first aggro against the local player, played whole.
    ///   music    the Stranger closing on the player it hunts. One source at a time.
    ///
    /// Ground and atmos replaced a single crossfading bed (#361). The material is
    /// authored seamless loops, so neither layer swaps or crossfades: each plays
    /// untouched for the round and what moves is the atmos gain. That removed the
    /// swap seam the old bed sagged through three times a minute.
    ///
    /// **Only one pitched 2D layer is ever at full: sting > music > atmos.** The
    /// beds are tonal now, and a tonal bed under a tonal escalation cue is what
    /// makes a mod read as a soundtrack instead of a place. Ground is exempt --
    /// it is noise, not pitch, and the room should not vanish because something
    /// else is talking.
    ///
    /// These were two modules. They are one because they share a mixer bus, a
    /// clip loader, and — most importantly — a mix: the sting is the loudest
    /// thing this mod plays, and the ambience underneath it has to get out of
    /// the way. Ducking on the aggro *trigger* was wrong, because the sting
    /// declines to play far more often than it plays (two cooldowns), which
    /// left ambience ducking for nothing. It now ducks when a sting actually
    /// starts, for as long as that sting lasts.
    ///
    /// Deliberately not networked. Vanilla only networks ambience because
    /// SoundManager shares a single AudioSource across clients.
    /// </summary>
    public static class CompanyAudioManager
    {
        /// <summary>
        /// Unchanged across the #393 split so an existing profile's tuning still
        /// applies once the section is imported into the new plugin's own cfg.
        /// </summary>
        public const string ConfigSection = "05 - Audio";

        private const float StingGlobalCooldownSeconds = 5f;
        private const float StingAggroCooldownSeconds = 30f;

        // Ground and atmos are authored seamless loops, so nothing swaps and nothing
        // crossfades. These are only the in/out ramps at the interior boundary.
        private const float LayerFadeSeconds = 3f;
        // Isolation ramp. Slow on purpose: at 20-30s it reads as mood, at 2s it
        // reads as a bug. The atmos layer is the musical one, so it must never
        // look like someone is riding a volume fader.
        private const float AtmosRampSeconds = 25f;
        private const float AtmosSwellAttackSeconds = 1.5f;
        private const float AtmosSwellDecaySeconds = 20f;
        // Distance to the nearest living crewmate at which the player counts as
        // fully alone. Distance only -- no line-of-sight raycasts. Tick runs every
        // frame and a 4-element sqrMagnitude loop is free; raycasts would not be.
        private const float AtmosIsolationRange = 22f;
        // Ground dips but never disappears under a sting: the jumpscare needs space,
        // the room does not need a hole punched in it.
        private const float GroundStingDuck = 0.7f;

        private const float AnchorMinSeparation = 18f;
        private const float SpotMinDistance = 8f;
        private const float SpotMaxDistance = 45f;
        private const float OccludedCutoffHz = 900f;
        private const float ClearCutoffHz = 22000f;
        private const int SpotCandidateTries = 12;

        // Two frames of slack at 30 fps. Long enough that a hitch does not cut the
        // cue, short enough that a despawn stops it without a Clear call.
        private const float StalkerSignalTimeoutSeconds = 0.5f;
        // Stops the arrival gesture retriggering if the stalker crosses the range
        // boundary repeatedly while circling at the edge of it.
        private const float EscalationApproachCooldownSeconds = 20f;

        private static readonly string[] ClipExtensions = { "*.ogg", "*.wav" };

        // The escalation arrival gesture. approaching_1_loop drops 21.8 dB in its
        // last quarter second, so it is a one-shot swell, not a loop, whatever the
        // filename says. Everything else in that folder sustains and can loop.
        private static readonly Regex ApproachStem = new Regex(@"^approach", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// One bed pool per interior family. Folder name under Ground/ and Atmos/ is
        /// the contract; the DungeonFlow name picks which one a round uses.
        /// </summary>
        private sealed class BedPool
        {
            public readonly List<string> GroundPaths = new List<string>();
            public readonly List<string> AtmosPaths = new List<string>();
        }

        /// <summary>Highest wins; only one music source is ever audible.</summary>
        private enum MusicState
        {
            None,
            Escalation
        }

        private sealed class SpotEmitter
        {
            public AudioSource Source;
            public AudioLowPassFilter Lowpass;
            public float FreeAt;
        }

        // Pool name -> its ground and atmos paths. Ordinal-ignore-case so the folder
        // names on disk do not have to match the lookup exactly.
        private static readonly Dictionary<string, BedPool> BedPools =
            new Dictionary<string, BedPool>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<string> MachinePaths = new List<string>();
        private static readonly List<string> SpotPaths = new List<string>();
        private static readonly List<string> StingPaths = new List<string>();
        private static readonly List<string> EscalationApproachPaths = new List<string>();
        private static readonly List<string> EscalationLoopPaths = new List<string>();
        private static readonly List<AudioClip> MachineClips = new List<AudioClip>();
        private static readonly List<AudioClip> SpotClips = new List<AudioClip>();
        private static readonly List<AudioClip> StingClips = new List<AudioClip>();
        private static readonly List<AudioClip> EscalationApproachClips = new List<AudioClip>();
        private static readonly List<AudioClip> EscalationLoopClips = new List<AudioClip>();
        private static readonly List<AudioSource> Anchors = new List<AudioSource>();
        private static readonly List<SpotEmitter> Spots = new List<SpotEmitter>();
        private static readonly List<AudioSource> StingSources = new List<AudioSource>();
        private static readonly HashSet<EnemyAI> AggroPlayedEnemies = new HashSet<EnemyAI>();
        private static readonly System.Random Random =
            new System.Random(unchecked(Environment.TickCount ^ Guid.NewGuid().GetHashCode()));

        private static ManualLogSource _log;
        private static MonoBehaviour _host;
        private static GameObject _root;
        private static AudioMixerGroup _mixerGroup;
        private static bool _clipsLoadRequested;
        private static bool _roundActive;
        private static int _tickGeneration;

        private static AudioSource _groundSource;
        private static AudioSource _atmosSource;
        private static string _lastGroundName = string.Empty;
        private static string _lastAtmosName = string.Empty;
        private static bool _bedLoadInFlight;
        // The pool cannot be picked at StartRound: the dungeon has usually not
        // finished generating, so the flow name is not resolvable yet. Tick retries
        // until it is, which lands well before anyone reaches the interior.
        private static bool _bedChosen;
        private static string _poolName = string.Empty;

        // Isolation envelope, 0 = crew at your shoulder, 1 = alone. Smoothed rather
        // than read raw so a crewmate walking past cannot chatter the atmos gain.
        private static float _isolation;
        // Spawn-wave swell, normalized 0-1. Rises fast, decays slowly, on its own.
        private static float _atmosSwell;
        private static bool _atmosSwellRising;

        private static bool _anchorsPlaced;
        private static float _nextSpotAt;
        private static float _duckUntil;

        private static int _spawnWaveCount;
        private static float _lastStingAt = -999f;
        private static float _lastAggroStingAt = -999f;
        private static int _stingIndex;

        // Music. Two sources so a swap is a real crossfade; constant power, because
        // two linear ramps across decorrelated material sag 3 dB at the midpoint.
        private static AudioSource _musicA;
        private static AudioSource _musicB;
        private static bool _musicUsingA;
        private static float _musicFade;          // 0 = all B, 1 = all A
        private static float _musicGain;          // master envelope, ramps in and out
        private static MusicState _musicState = MusicState.None;
        private static int _escalationLoopIndex;
        private static float _escalationApproachAt = -999f;

        // Escalation signal, pushed by Bundy every frame it is alive. Read with a
        // staleness window so a death, despawn or round end stops the music without
        // needing Bundy to clear it on every exit path.
        private static float _stalkerReportedAt = -999f;
        private static float _stalkerDistance = float.MaxValue;
        private static bool _stalkerTargetsLocal;
        private static bool _stalkerHunting;

        private static ConfigEntry<bool> Enabled;
        private static ConfigEntry<bool> AmbienceEnabled;
        private static ConfigEntry<float> GroundVolume;
        private static ConfigEntry<float> AtmosVolume;
        private static ConfigEntry<float> AtmosFloor;
        private static ConfigEntry<float> AtmosIsolationRangeMeters;
        private static ConfigEntry<float> AtmosSwellAmount;
        private static ConfigEntry<bool> MachineAnchorsEnabled;
        private static ConfigEntry<float> MachineAnchorVolume;
        private static ConfigEntry<int> MachineAnchorMinCount;
        private static ConfigEntry<int> MachineAnchorMaxCount;
        private static ConfigEntry<float> MachineAnchorRange;
        private static ConfigEntry<bool> SpotsEnabled;
        private static ConfigEntry<float> SpotVolume;
        private static ConfigEntry<float> SpotMinGapSeconds;
        private static ConfigEntry<float> SpotMaxGapSeconds;
        private static ConfigEntry<float> SpotMaxLengthSeconds;
        private static ConfigEntry<bool> StingEnabled;
        private static ConfigEntry<float> StingVolume;
        private static ConfigEntry<float> EnemyDuckSeconds;
        private static ConfigEntry<float> EnemyDuckAmount;
        private static ConfigEntry<bool> MusicEnabled;
        private static ConfigEntry<float> MusicVolume;
        private static ConfigEntry<float> MusicCrossfadeSeconds;
        private static ConfigEntry<bool> EscalationMusicEnabled;
        private static ConfigEntry<float> EscalationMusicRange;

        public static void Initialize(ConfigFile config, ManualLogSource log, MonoBehaviour host, Harmony harmony)
        {
            _log = log;
            _host = host;
            _clipsLoadRequested = false;

            DiscoverPacks();
            BindConfig(config);
            harmony.PatchAll(typeof(CompanyAudioPatch));
        }

        public static void Shutdown()
        {
            EndRound();
            _host = null;
            MachineClips.Clear();
            SpotClips.Clear();
            StingClips.Clear();
            EscalationApproachClips.Clear();
            EscalationLoopClips.Clear();
            StopStingSources();
            if (_root != null)
                UnityEngine.Object.Destroy(_root);
            _root = null;
            _groundSource = null;
            _atmosSource = null;
            _musicA = null;
            _musicB = null;
            Spots.Clear();
        }

        public static void StartRound()
        {
            if (!Enabled.Value)
                return;

            _roundActive = true;
            _anchorsPlaced = false;
            _duckUntil = -999f;
            _bedChosen = false;
            _poolName = string.Empty;
            _isolation = 0f;
            _atmosSwell = 0f;
            _nextSpotAt = Time.time + RandomGap();
            _spawnWaveCount = 0;
            _lastStingAt = -999f;
            _lastAggroStingAt = -999f;
            _escalationApproachAt = -999f;
            _stalkerReportedAt = -999f;
            _musicState = MusicState.None;
            _musicFade = 0f;
            _musicGain = 0f;
            AggroPlayedEnemies.Clear();
            ResetCueIndexes();

            // StartGame can fire again without an intervening EndOfGame. Stamping a
            // generation lets the previous Tick retire itself instead of running
            // alongside the new one and double-stepping every fade.
            _tickGeneration++;

            EnsureClipsLoadRequested();
            EnsureRoot();

            // The bed is chosen in Tick, not here: the DungeonFlow name that picks
            // the pool is not resolvable until generation finishes.

            _log?.LogInfo($"[CompanyAudio] Round start: {BedPools.Count} bed pool(s), "
                          + $"{MachinePaths.Count} machine loop(s), {SpotPaths.Count} spot(s), "
                          + $"{StingPaths.Count} sting(s), "
                          + $"{EscalationApproachPaths.Count + EscalationLoopPaths.Count} escalation music.");

            _host?.StartCoroutine(Tick());
        }

        public static void EndRound()
        {
            _roundActive = false;
            ClearAnchors();
            AggroPlayedEnemies.Clear();
            _stalkerReportedAt = -999f;
            _musicState = MusicState.None;

            foreach (SpotEmitter spot in Spots)
            {
                if (spot.Source != null)
                    spot.Source.Stop();
            }

            StopBedSource(ref _groundSource);
            StopBedSource(ref _atmosSource);
            _bedChosen = false;
            // Not StopBedSource: bed clips are loaded per round and owned by their
            // source, but music clips come from the shared pool and are reused for
            // the whole session. Destroying them here would empty the pool.
            StopMusicSources();
            StopStingSources();
        }

        // ------------------------------------------------------------------ config

        private static void BindConfig(ConfigFile config)
        {
            Enabled = config.Bind(ConfigSection, "Enabled", true,
                "Master switch for every sound this mod plays.");
            AmbienceEnabled = config.Bind(ConfigSection, "Ambience Enabled", true,
                "Enable interior ambience (ground room tone, tonal atmosphere, machine anchors, roving spots).");

            GroundVolume = config.Bind(ConfigSection, "Ground Volume", 0.55f,
                new ConfigDescription(
                    "Volume of the constant 2D room-tone layer. This one does not modulate: a room "
                    + "does not get quieter because you walked across it.",
                    new AcceptableValueRange<float>(0f, 1f)));
            AtmosVolume = config.Bind(ConfigSection, "Atmos Volume", 0.55f,
                new ConfigDescription(
                    "Volume of the tonal atmosphere layer at full isolation. It sits under the "
                    + "escalation music on purpose, and mutes entirely while that music or a sting "
                    + "is playing.",
                    new AcceptableValueRange<float>(0f, 1f)));
            AtmosFloor = config.Bind(ConfigSection, "Atmos Floor", 0.5f,
                new ConfigDescription(
                    "Fraction of Atmos Volume held when the crew is right beside you. 0 makes the "
                    + "atmosphere appear only as you separate from them.",
                    new AcceptableValueRange<float>(0f, 1f)));
            AtmosIsolationRangeMeters = config.Bind(ConfigSection, "Atmos Isolation Range", AtmosIsolationRange,
                new ConfigDescription(
                    "Metres to the nearest living crewmate at which you count as fully alone and the "
                    + "atmosphere reaches full volume.",
                    new AcceptableValueRange<float>(4f, 80f)));
            AtmosSwellAmount = config.Bind(ConfigSection, "Atmos Swell Amount", 0.41f,
                new ConfigDescription(
                    "Extra atmosphere gain on a spawn wave, as a fraction above its current level. "
                    + "0.41 is about +3 dB. This replaced the separate drone layer: the swell is the "
                    + "bed itself rising, so it can never clash with what is already playing.",
                    new AcceptableValueRange<float>(0f, 2f)));

            MachineAnchorsEnabled = config.Bind(ConfigSection, "Machine Anchors Enabled", true,
                "Park looping machine sounds on fixed interior positions for the round.");
            MachineAnchorVolume = config.Bind(ConfigSection, "Machine Anchor Volume", 0.7f,
                new ConfigDescription("Volume of each machine anchor at its loudest.",
                    new AcceptableValueRange<float>(0f, 1f)));
            MachineAnchorMinCount = config.Bind(ConfigSection, "Machine Anchor Min Count", 3,
                new ConfigDescription("Fewest machine anchors placed in an interior.",
                    new AcceptableValueRange<int>(0, 20)));
            MachineAnchorMaxCount = config.Bind(ConfigSection, "Machine Anchor Max Count", 6,
                new ConfigDescription("Most machine anchors placed in an interior.",
                    new AcceptableValueRange<int>(0, 20)));
            MachineAnchorRange = config.Bind(ConfigSection, "Machine Anchor Range", 15f,
                new ConfigDescription("Metres at which a machine anchor falls silent.",
                    new AcceptableValueRange<float>(4f, 40f)));

            SpotsEnabled = config.Bind(ConfigSection, "Spots Enabled", true,
                "Play occasional one-shot sounds from unseen positions around the player.");
            SpotVolume = config.Bind(ConfigSection, "Spot Volume", 0.75f,
                new ConfigDescription("Volume of roving one-shot spot sounds.",
                    new AcceptableValueRange<float>(0f, 1f)));
            SpotMinGapSeconds = config.Bind(ConfigSection, "Spot Min Gap Seconds", 25f,
                new ConfigDescription("Shortest enforced silence between spot sounds.",
                    new AcceptableValueRange<float>(5f, 120f)));
            SpotMaxGapSeconds = config.Bind(ConfigSection, "Spot Max Gap Seconds", 70f,
                new ConfigDescription("Longest gap before the next spot sound.",
                    new AcceptableValueRange<float>(10f, 300f)));
            SpotMaxLengthSeconds = config.Bind(ConfigSection, "Spot Max Length Seconds", 8f,
                new ConfigDescription(
                    "Spot clips longer than this are skipped, keeping set-piece length material out "
                    + "of the ordinary rotation. Note this skips rather than truncates, so a clip "
                    + "over the limit never plays at all.",
                    new AcceptableValueRange<float>(1f, 30f)));

            StingEnabled = config.Bind(ConfigSection, "Sting Enabled", true,
                "Enable the jumpscare sting on first aggro, and the spawn-wave atmosphere swell.");
            StingVolume = config.Bind(ConfigSection, "Sting Volume", 0.9f,
                new ConfigDescription("Volume multiplier for jumpscare stings.",
                    new AcceptableValueRange<float>(0f, 1f)));

            EnemyDuckSeconds = config.Bind(ConfigSection, "Enemy Duck Seconds", 12f,
                new ConfigDescription(
                    "Minimum duck length when a monster aggros the local player. A sting that runs "
                    + "longer than this holds the duck for its own length instead.",
                    new AcceptableValueRange<float>(0f, 60f)));
            EnemyDuckAmount = config.Bind(ConfigSection, "Enemy Duck Amount", 0.35f,
                new ConfigDescription("Volume multiplier applied to ambience while ducked. Lower ducks harder.",
                    new AcceptableValueRange<float>(0f, 1f)));

            MusicEnabled = config.Bind(ConfigSection, "Music Enabled", true,
                "Master switch for the Stranger escalation music layer.");
            MusicVolume = config.Bind(ConfigSection, "Music Volume", 0.8f,
                new ConfigDescription(
                    "Volume of the music layer. Music is authored to sit about 4 dB above the bed: "
                    + "present, but subordinate to it.",
                    new AcceptableValueRange<float>(0f, 1f)));
            MusicCrossfadeSeconds = config.Bind(ConfigSection, "Music Crossfade Seconds", 4f,
                new ConfigDescription(
                    "Seconds to fade the escalation music in and out. Constant power, so the level "
                    + "holds through the middle of the fade.",
                    new AcceptableValueRange<float>(0.5f, 15f)));


            EscalationMusicEnabled = config.Bind(ConfigSection, "Escalation Music Enabled", true,
                "Play the approach cue while the Stranger closes on the player it is hunting.");
            EscalationMusicRange = config.Bind(ConfigSection, "Escalation Music Range", 25f,
                new ConfigDescription(
                    "Metres within which the Stranger starts the approach cue against its target. "
                    + "The cue stops as soon as it sees them and gives chase.",
                    new AcceptableValueRange<float>(5f, 80f)));
        }

        // ---------------------------------------------------------------- catalog

        /// <summary>
        /// Folder name is the contract, per docs/assets/README.md. Ground and Atmos are
        /// keyed by pool subfolder; machines, spots and stings are flat folders;
        /// escalation music is split into approach gestures and sustained loops by
        /// filename stem.
        /// </summary>

        private static void DiscoverPacks()
        {
            BedPools.Clear();
            MachinePaths.Clear();
            SpotPaths.Clear();
            StingPaths.Clear();
            EscalationApproachPaths.Clear();
            EscalationLoopPaths.Clear();

            string root = ResolveAudioRoot();
            if (string.IsNullOrEmpty(root))
            {
                _log?.LogWarning("[CompanyAudio] Assets/Audio folder not found; no sound this session.");
                return;
            }

            DiscoverBedPools(root);
            Collect(Path.Combine(root, "machines"), MachinePaths);
            Collect(Path.Combine(root, "spots"), SpotPaths);
            Collect(Path.Combine(root, "stings"), StingPaths);

            string music = Path.Combine(root, "music");
            DiscoverEscalationMusic(Path.Combine(music, "Escalations"));

            string pools = string.Join(", ", BedPools
                .OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase)
                .Select(p => $"{p.Key} {p.Value.GroundPaths.Count}g/{p.Value.AtmosPaths.Count}a"));
            _log?.LogInfo($"[CompanyAudio] Catalog: beds [{pools}], {MachinePaths.Count} machine loops, "
                          + $"{SpotPaths.Count} spots, {StingPaths.Count} stings, "
                          + $"{EscalationApproachPaths.Count} approach + {EscalationLoopPaths.Count} loop "
                          + $"escalation music from '{root}'.");
        }

        /// <summary>
        /// Ground/&lt;pool&gt; and Atmos/&lt;pool&gt;. The subfolder name is the pool key,
        /// so a new pool is a new folder on both sides and needs no code change.
        /// Collect is deliberately non-recursive, so each pool folder stays flat.
        /// </summary>
        private static void DiscoverBedPools(string root)
        {
            AddPoolSide(Path.Combine(root, "Ground"), ground: true);
            AddPoolSide(Path.Combine(root, "Atmos"), ground: false);

            // A pool with nothing on one side cannot produce a layered bed. Keep it
            // if it has ground (ground alone is still a valid, if plain, bed) and
            // drop it if it has only atmos, which would be pitch with no floor.
            foreach (string key in BedPools.Where(p => p.Value.GroundPaths.Count == 0)
                         .Select(p => p.Key).ToList())
            {
                _log?.LogWarning($"[CompanyAudio] Bed pool '{key}' has no ground clips; ignoring it.");
                BedPools.Remove(key);
            }
        }

        private static void AddPoolSide(string sideRoot, bool ground)
        {
            if (!Directory.Exists(sideRoot))
                return;

            foreach (string dir in Directory.GetDirectories(sideRoot))
            {
                string key = Path.GetFileName(dir);
                if (string.IsNullOrEmpty(key))
                    continue;

                if (!BedPools.TryGetValue(key, out BedPool pool))
                {
                    pool = new BedPool();
                    BedPools[key] = pool;
                }

                Collect(dir, ground ? pool.GroundPaths : pool.AtmosPaths);
            }
        }

        private static void DiscoverEscalationMusic(string escalationRoot)
        {
            List<string> files = new List<string>();
            Collect(escalationRoot, files);

            foreach (string path in files)
            {
                string name = Path.GetFileNameWithoutExtension(path);
                if (ApproachStem.IsMatch(name))
                    EscalationApproachPaths.Add(path);
                else
                    EscalationLoopPaths.Add(path);
            }
        }

        /// <summary>
        /// The assembly directory is the only answer that is correct by construction;
        /// the package-name probes below only matter when the DLL was relocated away
        /// from its assets. Since #393 this audio ships with Y4NGZAtmosphere, so its
        /// package names are tried first, with the historic Y4NGZCompany package kept
        /// so an in-place upgrade over an old profile still finds the clips.
        /// </summary>
        private static readonly string[] PackageDirCandidates =
        {
            "y4ngz-Y4NGZAtmosphere",
            "Y4NGZAtmosphere",
            "y4ngz-Y4NGZCompany",
            "Y4NGZCompany"
        };

        private static string ResolveAudioRoot()
        {
            string assemblyDir = Path.GetDirectoryName(typeof(CompanyAudioManager).Assembly.Location);
            if (!string.IsNullOrEmpty(assemblyDir))
            {
                string local = Path.Combine(assemblyDir, "Assets", "Audio");
                if (Directory.Exists(local))
                    return local;
            }

            foreach (string package in PackageDirCandidates)
            {
                string candidate = Path.Combine(Paths.PluginPath, package, "Assets", "Audio");
                if (Directory.Exists(candidate))
                    return candidate;
            }

            return string.Empty;
        }

        private static void Collect(string dir, List<string> destination)
        {
            if (!Directory.Exists(dir))
                return;
            foreach (string pattern in ClipExtensions)
            {
                foreach (string path in Directory.GetFiles(dir, pattern))
                    destination.Add(path);
            }
            destination.Sort(StringComparer.OrdinalIgnoreCase);
        }

        private static void EnsureClipsLoadRequested()
        {
            if (_clipsLoadRequested || _host == null)
                return;

            _clipsLoadRequested = true;
            _host.StartCoroutine(LoadAllClips());
        }

        private static IEnumerator LoadAllClips()
        {
            foreach (string path in MachinePaths)
                yield return LoadClip(path, MachineClips, stream: false);
            foreach (string path in SpotPaths)
                yield return LoadClip(path, SpotClips, stream: false);
            foreach (string path in StingPaths)
                yield return LoadClip(path, StingClips, stream: false);
            foreach (string path in EscalationApproachPaths)
                yield return LoadClip(path, EscalationApproachClips, stream: false);
            foreach (string path in EscalationLoopPaths)
                yield return LoadClip(path, EscalationLoopClips, stream: true);

            _log?.LogInfo($"[CompanyAudio] Loaded {MachineClips.Count} machine loop(s), {SpotClips.Count} spot(s), "
                          + $"{StingClips.Count} sting(s), "
                          + $"{EscalationApproachClips.Count + EscalationLoopClips.Count} escalation music.");
        }

        private static IEnumerator LoadClip(string path, List<AudioClip> destination, bool stream)
        {
            AudioType type = Path.GetExtension(path).Equals(".wav", StringComparison.OrdinalIgnoreCase)
                ? AudioType.WAV
                : AudioType.OGGVORBIS;

            using (UnityWebRequest request =
                   UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, type))
            {
                if (request.downloadHandler is DownloadHandlerAudioClip handler)
                    handler.streamAudio = stream;

                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    _log?.LogWarning($"[CompanyAudio] Failed to load '{path}': {request.error}");
                    yield break;
                }

                AudioClip clip = DownloadHandlerAudioClip.GetContent(request);
                if (clip == null)
                    yield break;

                clip.name = Path.GetFileNameWithoutExtension(path);
                destination?.Add(clip);
            }
        }

        // ---------------------------------------------------------- ground + atmos

        /// <summary>
        /// Level1Flow / Level1FlowExtraLarge are the Factory; Level2Flow the Manor
        /// and Level3Flow the Mineshaft both want the Dark pool. Everything else is
        /// a modded interior we have never seen, so it gets Tonal: mood only, which
        /// cannot contradict a visual we cannot predict.
        /// </summary>
        private static string ResolvePoolName(string flowName)
        {
            if (!string.IsNullOrEmpty(flowName))
            {
                if (flowName.StartsWith("Level1Flow", StringComparison.OrdinalIgnoreCase))
                    return "Factory";
                if (flowName.StartsWith("Level2Flow", StringComparison.OrdinalIgnoreCase)
                    || flowName.StartsWith("Level3Flow", StringComparison.OrdinalIgnoreCase))
                    return "Dark";
            }

            return "Tonal";
        }

        private static string ResolveDungeonFlowName()
        {
            try
            {
                return RoundManager.Instance?.dungeonGenerator?.Generator?.DungeonFlow?.name;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Called every tick until it succeeds. The flow name is not resolvable at
        /// StartRound because the dungeon has not generated yet, and picking the pool
        /// without it would defeat the point of keying at all.
        /// </summary>
        private static void EnsureBedChosen()
        {
            if (_bedChosen || _bedLoadInFlight || _host == null || BedPools.Count == 0)
                return;

            string flow = ResolveDungeonFlowName();
            if (string.IsNullOrEmpty(flow))
                return;

            string wanted = ResolvePoolName(flow);
            if (!BedPools.TryGetValue(wanted, out BedPool pool))
            {
                // A pool folder that is not on disk must not mean silence.
                KeyValuePair<string, BedPool> fallback = BedPools.First();
                _log?.LogWarning($"[CompanyAudio] Bed pool '{wanted}' missing; falling back to '{fallback.Key}'.");
                wanted = fallback.Key;
                pool = fallback.Value;
            }

            _bedChosen = true;
            _poolName = wanted;

            string ground = PickNoRepeat(pool.GroundPaths, ref _lastGroundName);
            string atmos = PickNoRepeat(pool.AtmosPaths, ref _lastAtmosName);
            if (ground == null)
                return;

            _bedLoadInFlight = true;
            _host.StartCoroutine(LoadBed(flow, ground, atmos));
        }

        private static string PickNoRepeat(List<string> paths, ref string lastName)
        {
            if (paths == null || paths.Count == 0)
                return null;

            // Copied out of the ref parameter: a ref cannot be captured by the lambda.
            string previous = lastName;
            List<string> available = paths;
            if (available.Count > 1 && !string.IsNullOrEmpty(previous))
            {
                List<string> noRepeat = available
                    .Where(p => !string.Equals(Path.GetFileNameWithoutExtension(p), previous,
                        StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (noRepeat.Count > 0)
                    available = noRepeat;
            }

            string chosen = available[Random.Next(available.Count)];
            lastName = Path.GetFileNameWithoutExtension(chosen);
            return chosen;
        }

        private static IEnumerator LoadBed(string flow, string groundPath, string atmosPath)
        {
            // Streamed, like the old bed: these are ~60 s stereo loops and only one
            // of each is ever audible. Unlike the old bed there is no second copy,
            // because nothing crossfades against itself any more.
            List<AudioClip> loadedGround = new List<AudioClip>();
            yield return LoadClip(groundPath, loadedGround, stream: true);

            List<AudioClip> loadedAtmos = new List<AudioClip>();
            if (!string.IsNullOrEmpty(atmosPath))
                yield return LoadClip(atmosPath, loadedAtmos, stream: true);

            _bedLoadInFlight = false;

            if (loadedGround.Count == 0)
            {
                _log?.LogWarning($"[CompanyAudio] Ground '{Path.GetFileNameWithoutExtension(groundPath)}' "
                                 + "failed to load; no bed this round.");
                yield break;
            }

            EnsureRoot();
            _groundSource = EnsureBedSource(_groundSource, "Ground", loadedGround[0]);
            if (loadedAtmos.Count > 0)
                _atmosSource = EnsureBedSource(_atmosSource, "Atmos", loadedAtmos[0]);

            _log?.LogInfo($"[CompanyAudio] Bed pool '{_poolName}' for flow '{flow}': ground "
                          + $"'{_lastGroundName}' ({loadedGround[0].length:F0}s)"
                          + (loadedAtmos.Count > 0 ? $" + atmos '{_lastAtmosName}'" : " (no atmos)") + ".");
        }

        private static AudioSource EnsureBedSource(AudioSource existing, string name, AudioClip clip)
        {
            AudioSource source = existing;
            if (source == null)
            {
                GameObject obj = new GameObject($"Y4NGZCompany_Audio_{name}");
                obj.transform.SetParent(_root.transform, false);
                source = obj.AddComponent<AudioSource>();
            }

            if (source.clip != null && source.clip != clip)
                UnityEngine.Object.Destroy(source.clip);

            source.Stop();
            source.clip = clip;
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.volume = 0f;
            source.outputAudioMixerGroup = ResolveMixerGroup();
            return source;
        }

        private static void StopBedSource(ref AudioSource source)
        {
            if (source == null)
                return;
            source.Stop();
            if (source.clip != null)
            {
                UnityEngine.Object.Destroy(source.clip);
                source.clip = null;
            }
        }

        /// <summary>
        /// Ground is the floor: it holds a flat level for the whole interior visit and
        /// only dips for a sting. Nothing about walking around changes it.
        /// </summary>
        private static void UpdateGround(bool inside, bool stingPlaying)
        {
            if (_groundSource == null)
                return;

            float target = inside && AmbienceEnabled.Value
                ? GroundVolume.Value * (stingPlaying ? GroundStingDuck : 1f)
                : 0f;

            if (target > 0f && !_groundSource.isPlaying)
            {
                // Random entry point so consecutive rounds on the same clip do not
                // open identically. It loops, so any offset is safe.
                _groundSource.time = _groundSource.clip != null
                    ? UnityEngine.Random.Range(0f, Mathf.Max(0f, _groundSource.clip.length - 0.5f))
                    : 0f;
                _groundSource.Play();
            }

            float step = Time.deltaTime / LayerFadeSeconds;
            _groundSource.volume = Mathf.MoveTowards(_groundSource.volume, target, step);

            if (_groundSource.isPlaying && target <= 0f && _groundSource.volume <= 0.001f)
                _groundSource.Stop();
        }

        /// <summary>
        /// Atmos is the mood, and the only pitched layer we control. Precedence is
        /// absolute: a sting or the escalation cue mutes it outright rather than
        /// ducking it, because two of these clips are openly dissonant and a
        /// dissonant drone under a pitched cue beats rather than blends.
        /// </summary>
        private static void UpdateAtmos(bool inside, bool stingPlaying, float musicPresence)
        {
            if (_atmosSource == null)
                return;

            bool suppressed = stingPlaying || musicPresence > 0.01f;
            float envelope = Mathf.Clamp01(AtmosFloor.Value
                                           + (1f - AtmosFloor.Value) * Mathf.Clamp01(_isolation));
            envelope *= 1f + AtmosSwellAmount.Value * Mathf.Clamp01(_atmosSwell);

            float target = inside && AmbienceEnabled.Value && !suppressed
                ? Mathf.Clamp01(AtmosVolume.Value * envelope)
                : 0f;

            if (target > 0f && !_atmosSource.isPlaying)
            {
                _atmosSource.time = _atmosSource.clip != null
                    ? UnityEngine.Random.Range(0f, Mathf.Max(0f, _atmosSource.clip.length - 0.5f))
                    : 0f;
                _atmosSource.Play();
            }

            // Suppression is fast so the sting lands in cleared space; recovery uses
            // the ordinary ramp so the mood returns rather than snapping back.
            float step = Time.deltaTime / (suppressed ? 0.5f : LayerFadeSeconds);
            _atmosSource.volume = Mathf.MoveTowards(_atmosSource.volume, target, step);

            if (_atmosSource.isPlaying && target <= 0f && _atmosSource.volume <= 0.001f)
                _atmosSource.Stop();
        }

        /// <summary>
        /// Distance to the nearest living crewmate, normalized and smoothed. Distance
        /// only: four sqrMagnitude comparisons per frame is nothing, whereas a
        /// line-of-sight raycast per frame would be a real cost for a slow envelope
        /// that cannot show the difference anyway.
        /// </summary>
        private static void UpdateIsolation(PlayerControllerB local, bool inside)
        {
            float raw = 0f;
            if (inside && local != null)
            {
                StartOfRound round = StartOfRound.Instance;
                float nearestSqr = float.MaxValue;

                if (round?.allPlayerScripts != null)
                {
                    Vector3 here = local.transform.position;
                    foreach (PlayerControllerB other in round.allPlayerScripts)
                    {
                        if (other == null || other == local)
                            continue;
                        if (!other.isPlayerControlled || other.isPlayerDead)
                            continue;

                        float sqr = (other.transform.position - here).sqrMagnitude;
                        if (sqr < nearestSqr)
                            nearestSqr = sqr;
                    }
                }

                float range = Mathf.Max(1f, AtmosIsolationRangeMeters.Value);
                // Nobody else alive on the crew reads as fully alone, which is
                // correct: a solo run should sit at the top of the envelope.
                raw = nearestSqr == float.MaxValue
                    ? 1f
                    : Mathf.Clamp01(Mathf.Sqrt(nearestSqr) / range);
            }

            _isolation = Mathf.MoveTowards(_isolation, raw, Time.deltaTime / AtmosRampSeconds);

            // Fast up, slow down. A swell that decays as fast as it rose reads as a
            // glitch; the long tail is what makes it land as an event.
            if (_atmosSwellRising)
            {
                _atmosSwell = Mathf.MoveTowards(_atmosSwell, 1f, Time.deltaTime / AtmosSwellAttackSeconds);
                if (_atmosSwell >= 0.999f)
                    _atmosSwellRising = false;
            }
            else if (_atmosSwell > 0f)
            {
                _atmosSwell = Mathf.MoveTowards(_atmosSwell, 0f, Time.deltaTime / AtmosSwellDecaySeconds);
            }
        }

        // -------------------------------------------------------------- anchors

        private static void PlaceAnchors()
        {
            List<GameObject> nodes = InsideNodes();
            if (nodes.Count == 0 || MachineClips.Count == 0)
                return;

            int min = Mathf.Min(MachineAnchorMinCount.Value, MachineAnchorMaxCount.Value);
            int max = Mathf.Max(MachineAnchorMinCount.Value, MachineAnchorMaxCount.Value);

            // The Factory ground clips are recorded machine-room ambience -- distant
            // rumble, muffled movement, steady rattle -- so anchors there re-state
            // what the bed already says. Dark and Tonal grounds are room tone with no
            // machinery, so anchors are the only machines those interiors get.
            if (string.Equals(_poolName, "Factory", StringComparison.OrdinalIgnoreCase))
            {
                min = Mathf.Min(min, 0);
                max = Mathf.Min(max, 1);
            }

            int want = UnityEngine.Random.Range(min, max + 1);
            if (want <= 0)
            {
                _anchorsPlaced = true;
                return;
            }

            List<GameObject> shuffled = nodes.OrderBy(_ => Random.Next()).ToList();
            List<Vector3> chosen = new List<Vector3>();
            List<AudioClip> clipBag = MachineClips.OrderBy(_ => Random.Next()).ToList();
            List<string> placed = new List<string>();

            foreach (GameObject node in shuffled)
            {
                if (chosen.Count >= want)
                    break;
                Vector3 pos = node.transform.position;
                // Spread them out, or the interior reads as one machine room
                // instead of several landmarks.
                if (chosen.Any(c => Vector3.Distance(c, pos) < AnchorMinSeparation))
                    continue;

                AudioClip clip = clipBag[chosen.Count % clipBag.Count];
                chosen.Add(pos);
                placed.Add(clip.name);
                SpawnAnchor(pos, clip);
            }

            _anchorsPlaced = true;
            // The flow name is logged here rather than at round start because the
            // generator has not assigned a DungeonFlow yet when StartGame's postfix
            // runs -- that logged 'unknown-flow' every round, collecting nothing.
            // By the time anchors are placed the interior demonstrably exists.
            _log?.LogInfo($"[CompanyAudio] Flow '{ResolveCurrentDungeonFlowName()}': placed {Anchors.Count} "
                          + $"machine anchor(s) across {nodes.Count} interior node(s): {string.Join(", ", placed)}.");
        }

        private static void SpawnAnchor(Vector3 position, AudioClip clip)
        {
            GameObject obj = new GameObject($"Y4NGZCompany_Audio_Anchor_{clip.name}");
            obj.transform.SetParent(_root.transform, false);
            obj.transform.position = position;

            AudioSource source = obj.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 1.5f;
            source.maxDistance = MachineAnchorRange.Value;
            source.volume = MachineAnchorVolume.Value;
            source.outputAudioMixerGroup = ResolveMixerGroup();
            source.time = UnityEngine.Random.Range(0f, Mathf.Max(0.01f, clip.length - 0.01f));
            source.Play();
            Anchors.Add(source);
        }

        private static void ClearAnchors()
        {
            foreach (AudioSource anchor in Anchors)
            {
                if (anchor == null)
                    continue;
                anchor.Stop();
                if (anchor.gameObject != null)
                    UnityEngine.Object.Destroy(anchor.gameObject);
            }
            Anchors.Clear();
            _anchorsPlaced = false;
        }

        private static void UpdateAnchors(bool inside, float duck)
        {
            float volume = inside && AmbienceEnabled.Value ? MachineAnchorVolume.Value * duck : 0f;
            foreach (AudioSource anchor in Anchors)
            {
                if (anchor == null)
                    continue;
                anchor.volume = volume;
                anchor.maxDistance = MachineAnchorRange.Value;
            }
        }

        // ---------------------------------------------------------------- spots

        private static void UpdateSpots(PlayerControllerB local, float duck)
        {
            if (!SpotsEnabled.Value || !AmbienceEnabled.Value || SpotClips.Count == 0 || local == null)
                return;
            if (Time.time < _nextSpotAt)
                return;

            _nextSpotAt = Time.time + RandomGap();

            // Ducked means a sting is playing or a monster is on the local player;
            // the last thing the mix needs is a mystery noise competing with that.
            if (duck < 1f)
                return;

            AudioClip clip = PickSpotClip();
            if (clip == null)
                return;

            SpotEmitter emitter = RentSpotEmitter();
            if (emitter == null)
                return;

            if (!TryPickSpotPosition(local, out Vector3 position, out bool occluded))
                return;

            emitter.Source.transform.position = position;
            emitter.Source.clip = clip;
            emitter.Source.volume = SpotVolume.Value;
            emitter.Lowpass.cutoffFrequency = occluded ? OccludedCutoffHz : ClearCutoffHz;
            emitter.FreeAt = Time.time + clip.length + 0.25f;
            emitter.Source.Play();
            _log?.LogDebug($"[CompanyAudio] Spot '{clip.name}' at {position} "
                           + $"({(occluded ? "occluded" : "line of sight")}).");
        }

        /// <summary>Silence budget between spots, tolerant of a min/max the user inverted.</summary>
        private static float RandomGap()
        {
            return UnityEngine.Random.Range(
                Mathf.Min(SpotMinGapSeconds.Value, SpotMaxGapSeconds.Value),
                Mathf.Max(SpotMinGapSeconds.Value, SpotMaxGapSeconds.Value));
        }

        private static AudioClip PickSpotClip()
        {
            List<AudioClip> usable = SpotClips
                .Where(c => c != null && c.length <= SpotMaxLengthSeconds.Value)
                .ToList();
            return usable.Count == 0 ? null : usable[Random.Next(usable.Count)];
        }

        private static SpotEmitter RentSpotEmitter()
        {
            foreach (SpotEmitter spot in Spots)
            {
                if (spot.Source != null && Time.time >= spot.FreeAt && !spot.Source.isPlaying)
                    return spot;
            }

            // One concurrent spot. Ambience that overlaps itself stops reading as
            // the building and starts reading as a soundtrack.
            if (Spots.Count >= 1)
                return null;

            GameObject obj = new GameObject($"Y4NGZCompany_Audio_Spot{Spots.Count}");
            obj.transform.SetParent(_root.transform, false);
            AudioSource source = obj.AddComponent<AudioSource>();
            source.loop = false;
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 2f;
            source.maxDistance = SpotMaxDistance + 10f;
            source.outputAudioMixerGroup = ResolveMixerGroup();

            SpotEmitter emitter = new SpotEmitter
            {
                Source = source,
                Lowpass = obj.AddComponent<AudioLowPassFilter>(),
                FreeAt = 0f,
            };
            emitter.Lowpass.cutoffFrequency = ClearCutoffHz;
            Spots.Add(emitter);
            return emitter;
        }

        private static bool TryPickSpotPosition(PlayerControllerB local, out Vector3 position, out bool occluded)
        {
            position = Vector3.zero;
            occluded = false;

            List<GameObject> nodes = InsideNodes();
            if (nodes.Count == 0)
                return false;

            Vector3 ear = local.gameplayCamera != null
                ? local.gameplayCamera.transform.position
                : local.transform.position;
            int mask = ResolveOcclusionMask();

            Vector3 fallback = Vector3.zero;
            bool haveFallback = false;

            for (int i = 0; i < SpotCandidateTries; i++)
            {
                GameObject node = nodes[Random.Next(nodes.Count)];
                if (node == null)
                    continue;

                Vector3 candidate = node.transform.position;
                float distance = Vector3.Distance(ear, candidate);
                if (distance < SpotMinDistance || distance > SpotMaxDistance)
                    continue;

                bool blocked = Physics.Linecast(ear, candidate, mask, QueryTriggerInteraction.Ignore);
                if (blocked)
                {
                    // Preferred: something the player cannot see made the noise.
                    position = candidate;
                    occluded = true;
                    return true;
                }

                if (!haveFallback)
                {
                    fallback = candidate;
                    haveFallback = true;
                }
            }

            if (!haveFallback)
                return false;

            position = fallback;
            occluded = false;
            return true;
        }

        // --------------------------------------------------------------- stings

        /// <summary>
        /// Every second spawn wave swells the atmosphere instead of firing a separate
        /// drone clip (#361). The old drone layer was 2D pitched material doing the
        /// same job as atmos, so it was a second tonal voice competing with the bed
        /// for the same niche. Swelling the bed keeps the event and drops the clash:
        /// the swell cannot be in the wrong key, because it *is* what is playing.
        /// </summary>
        public static void OnSpawnWave()
        {
            if (!_roundActive || !Enabled.Value || !StingEnabled.Value)
                return;
            if (!LocalPlayerIsInterior())
                return;

            _spawnWaveCount++;
            if ((_spawnWaveCount % 2) != 0)
                return;

            _atmosSwellRising = true;
            _log?.LogInfo($"[CompanyAudio] Spawn wave {_spawnWaveCount}: atmosphere swell.");
        }

        public static void OnEnemyAggro(EnemyAI enemy)
        {
            if (!_roundActive || !Enabled.Value || enemy == null || enemy.isOutside)
                return;
            if (AggroPlayedEnemies.Contains(enemy))
                return;

            PlayerControllerB local = LocalPlayer();
            if (local == null || enemy.targetPlayer != local || !local.isInsideFactory)
                return;

            if (!StingEnabled.Value || StingClips.Count == 0)
            {
                // No sting to hide behind, but a monster is still on the player.
                DuckFor(EnemyDuckSeconds.Value);
                AggroPlayedEnemies.Add(enemy);
                return;
            }

            if (PlayNextSting())
                AggroPlayedEnemies.Add(enemy);
            else
                DuckFor(EnemyDuckSeconds.Value);
        }

        /// <summary>
        /// Start the pool at a random offset so a round does not always open on the
        /// same file, then walk it in order so every clip is heard before any repeats.
        /// </summary>
        private static void ResetCueIndexes()
        {
            int Start(List<AudioClip> clips) => clips.Count > 0 ? Random.Next(clips.Count) : 0;
            _stingIndex = Start(StingClips);
            _escalationLoopIndex = Start(EscalationLoopClips);
        }

        private static bool PlayNextSting()
        {
            if (StingClips.Count == 0)
                return false;

            float now = Time.time;
            if (!LocalPlayerIsInterior())
                return false;
            if (now - _lastStingAt < StingGlobalCooldownSeconds)
                return false;
            if (now - _lastAggroStingAt < StingAggroCooldownSeconds)
                return false;

            AudioClip clip = StingClips[_stingIndex % StingClips.Count];
            _stingIndex++;
            PlaySting(clip);

            _lastStingAt = now;
            _lastAggroStingAt = now;
            return true;
        }

        private static void PlaySting(AudioClip clip)
        {
            if (clip == null)
                return;

            GameObject obj = new GameObject($"Y4NGZCompany_Audio_Sting_{clip.name}");
            obj.transform.SetParent(EnsureRootTransform(), false);
            AudioSource source = obj.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0f;
            source.volume = Mathf.Clamp01(StingVolume.Value);
            source.clip = clip;
            // The old ReactiveAudio path left this null, so stings ignored the
            // in-game volume slider and kept playing at full level through the
            // deafness effect.
            source.outputAudioMixerGroup = ResolveMixerGroup();
            StingSources.Add(source);
            source.Play();

            // Stings play whole -- they are the one layer that carries information,
            // so they are never length-capped.
            float playbackLength = clip.length;

            // This is the integration that matters: ambience gets out of the way for
            // exactly as long as the sting is audible, rather than for a fixed window
            // off a trigger that usually produces no sting at all.
            DuckFor(Mathf.Max(playbackLength, EnemyDuckSeconds.Value));

            UnityEngine.Object.Destroy(obj, Mathf.Max(0.1f, playbackLength + 0.25f));
            PruneStingSources();
            _log?.LogInfo($"[CompanyAudio] Sting '{clip.name}' ({playbackLength:F1}s).");
        }

        private static void StopStingSources()
        {
            for (int i = StingSources.Count - 1; i >= 0; i--)
            {
                AudioSource source = StingSources[i];
                if (source == null)
                    continue;
                source.Stop();
                if (source.gameObject != null)
                    UnityEngine.Object.Destroy(source.gameObject);
            }
            StingSources.Clear();
        }

        private static void PruneStingSources()
        {
            for (int i = StingSources.Count - 1; i >= 0; i--)
            {
                AudioSource source = StingSources[i];
                if (source == null || !source.isPlaying)
                    StingSources.RemoveAt(i);
            }
        }

        // ----------------------------------------------------------------- music

        /// <summary>
        /// Pushed by the Stranger every frame it is alive, on every client. Read
        /// through a staleness window rather than a matching Clear call, so death,
        /// despawn, an owner change or the round ending all stop the cue on their
        /// own. <paramref name="hunting"/> means it has seen the player and is
        /// chasing, which is the cue's stop condition.
        /// </summary>
        public static void ReportStalker(PlayerControllerB target, float distance, bool hunting)
        {
            if (!_roundActive)
                return;
            _stalkerReportedAt = Time.time;
            _stalkerTargetsLocal = target != null && target == LocalPlayer();
            _stalkerDistance = distance;
            _stalkerHunting = hunting;
        }

        private static bool StalkerCueActive()
        {
            if (EscalationLoopClips.Count == 0 && EscalationApproachClips.Count == 0)
                return false;
            if (Time.time - _stalkerReportedAt > StalkerSignalTimeoutSeconds)
                return false;
            if (!_stalkerTargetsLocal || _stalkerHunting)
                return false;

            // Hysteresis. A stalker circling at exactly the range boundary would
            // otherwise flip the state every frame and restart the loop every frame
            // with it. Once the cue is up it holds until he is clearly leaving.
            float range = Mathf.Max(1f, EscalationMusicRange.Value);
            float threshold = _musicState == MusicState.Escalation ? range * 1.25f : range;
            return _stalkerDistance <= threshold;
        }

        private static MusicState ResolveMusicState(PlayerControllerB local)
        {
            if (!MusicEnabled.Value || !Enabled.Value || local == null)
                return MusicState.None;

            if (EscalationMusicEnabled.Value && StalkerCueActive())
                return MusicState.Escalation;

            return MusicState.None;
        }

        private static void UpdateMusic(PlayerControllerB local)
        {
            MusicState desired = ResolveMusicState(local);
            if (desired == MusicState.None && _musicState == MusicState.None && _musicGain <= 0f)
                return;

            EnsureMusicSources();
            if (_musicA == null || _musicB == null)
                return;

            if (desired != _musicState)
                EnterMusicState(desired);

            float crossfade = Mathf.Max(0.5f, MusicCrossfadeSeconds.Value);
            float step = Time.deltaTime / crossfade;
            _musicGain = Mathf.MoveTowards(_musicGain, _musicState == MusicState.None ? 0f : 1f, step);
            _musicFade = Mathf.MoveTowards(_musicFade, _musicUsingA ? 1f : 0f, step);

            // Constant power. Two independent linear ramps across decorrelated
            // material sag about 3 dB through the middle of the fade; sqrt holds it.
            float target = Mathf.Clamp01(MusicVolume.Value) * _musicGain;
            _musicA.volume = target * Mathf.Sqrt(Mathf.Clamp01(_musicFade));
            _musicB.volume = target * Mathf.Sqrt(Mathf.Clamp01(1f - _musicFade));

            if (_musicGain <= 0.001f)
            {
                if (_musicA.isPlaying)
                    _musicA.Stop();
                if (_musicB.isPlaying)
                    _musicB.Stop();
            }
        }

        private static void EnterMusicState(MusicState next)
        {
            MusicState previous = _musicState;
            _musicState = next;

            if (next == MusicState.None)
                return;

            AudioClip clip = PickEscalationLoopClip();
            if (clip == null)
            {
                _musicState = MusicState.None;
                return;
            }

            StartMusicClip(clip);

            if (next == MusicState.Escalation && previous != MusicState.Escalation)
                PlayApproachGesture();

            _log?.LogInfo($"[CompanyAudio] Music {previous} -> {next} on '{clip.name}'.");
        }

        private static void StartMusicClip(AudioClip clip)
        {
            if (clip == null || _musicA == null || _musicB == null)
                return;

            AudioSource incoming;
            if (!_musicA.isPlaying && !_musicB.isPlaying)
            {
                // Cold start: nothing to cross from, so land on A and let the master
                // gain do the fade in.
                incoming = _musicA;
                _musicFade = 1f;
                _musicUsingA = true;
            }
            else
            {
                incoming = _musicUsingA ? _musicB : _musicA;
                _musicUsingA = incoming == _musicA;
            }

            // Stop first: a second transition can land while the previous crossfade
            // is still running, and assigning clip to a playing source is ambiguous.
            incoming.Stop();
            incoming.clip = clip;
            incoming.time = 0f;
            incoming.volume = 0f;
            incoming.Play();

        }

        private static AudioClip PickEscalationLoopClip()
        {
            if (EscalationLoopClips.Count == 0)
                return null;
            AudioClip clip = EscalationLoopClips[_escalationLoopIndex % EscalationLoopClips.Count];
            _escalationLoopIndex++;
            return clip;
        }

        /// <summary>
        /// The arrival gesture, played once over the sustained loop. It is a one-shot
        /// on purpose: approaching_1_loop drops 21.8 dB across its final quarter
        /// second, so looping it pumps.
        /// </summary>
        private static void PlayApproachGesture()
        {
            if (EscalationApproachClips.Count == 0)
                return;
            if (Time.time - _escalationApproachAt < EscalationApproachCooldownSeconds)
                return;

            AudioClip clip = EscalationApproachClips[Random.Next(EscalationApproachClips.Count)];
            if (clip == null)
                return;
            _escalationApproachAt = Time.time;

            GameObject obj = new GameObject($"Y4NGZCompany_Audio_Approach_{clip.name}");
            obj.transform.SetParent(EnsureRootTransform(), false);
            AudioSource source = obj.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0f;
            source.volume = Mathf.Clamp01(MusicVolume.Value);
            source.clip = clip;
            source.outputAudioMixerGroup = ResolveMixerGroup();
            source.Play();

            // Tracked with the stings so round end and shutdown tear it down too.
            StingSources.Add(source);
            UnityEngine.Object.Destroy(obj, clip.length + 0.25f);
            PruneStingSources();
            _log?.LogInfo($"[CompanyAudio] Escalation approach '{clip.name}' ({clip.length:F1}s).");
        }

        private static void EnsureMusicSources()
        {
            if (_musicA != null && _musicB != null)
                return;
            EnsureRoot();
            _musicA = EnsureMusicSource(_musicA, "MusicA");
            _musicB = EnsureMusicSource(_musicB, "MusicB");
        }

        private static AudioSource EnsureMusicSource(AudioSource existing, string name)
        {
            if (existing != null)
                return existing;

            GameObject obj = new GameObject($"Y4NGZCompany_Audio_{name}");
            obj.transform.SetParent(_root.transform, false);
            AudioSource source = obj.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.volume = 0f;
            source.outputAudioMixerGroup = ResolveMixerGroup();
            return source;
        }

        private static void StopMusicSources()
        {
            _musicGain = 0f;
            _musicFade = 0f;

            foreach (AudioSource source in new[] { _musicA, _musicB })
            {
                if (source == null)
                    continue;
                source.Stop();
                source.volume = 0f;
                // Clip is pooled, so drop the reference without destroying it.
                source.clip = null;
            }
        }

        // ---------------------------------------------------------------- shared

        private static void DuckFor(float seconds)
        {
            if (seconds <= 0f)
                return;
            _duckUntil = Mathf.Max(_duckUntil, Time.time + seconds);
        }

        private static IEnumerator Tick()
        {
            int generation = _tickGeneration;
            while (_roundActive && generation == _tickGeneration)
            {
                PlayerControllerB local = LocalPlayer();
                bool inside = local != null && local.isInsideFactory;
                bool ducked = Time.time < _duckUntil;
                float duck = ducked ? EnemyDuckAmount.Value : 1f;

                // The pool is keyed off the DungeonFlow name, which only resolves
                // once generation has finished, so this retries until it lands.
                if (AmbienceEnabled.Value)
                    EnsureBedChosen();

                UpdateIsolation(local, inside);
                UpdateGround(inside, ducked);
                // Music takes precedence over atmos: _musicGain is the escalation
                // cue's own envelope, so atmos is out for exactly as long as the cue
                // is up, including its fades, without a second timer to keep in sync.
                UpdateAtmos(inside, ducked, _musicGain);

                if (inside && !_anchorsPlaced && AmbienceEnabled.Value
                    && MachineAnchorsEnabled.Value && MachineClips.Count > 0)
                    PlaceAnchors();

                UpdateAnchors(inside, duck);

                if (inside)
                    UpdateSpots(local, duck);

                // Outside the duck deliberately. The duck exists to clear a path for
                // a sting; music is a held state, not a foreground event, and it is
                // authored to sit under the stack rather than fight it.
                UpdateMusic(local);

                yield return null;
            }
        }

        private static void EnsureRoot()
        {
            if (_root != null)
                return;
            _root = new GameObject("Y4NGZCompany_CompanyAudio");
            UnityEngine.Object.DontDestroyOnLoad(_root);
        }

        private static Transform EnsureRootTransform()
        {
            EnsureRoot();
            return _root.transform;
        }

        /// <summary>
        /// Borrow the group vanilla's own ambience source sits on, so everything this
        /// mod plays obeys the in-game volume slider and the deafness ducking in
        /// SoundManager. A bare AudioSource with no group ignores both.
        /// </summary>
        private static AudioMixerGroup ResolveMixerGroup()
        {
            if (_mixerGroup != null)
                return _mixerGroup;

            SoundManager sound = SoundManager.Instance;
            if (sound == null)
                return null;

            if (sound.ambienceAudio != null && sound.ambienceAudio.outputAudioMixerGroup != null)
            {
                _mixerGroup = sound.ambienceAudio.outputAudioMixerGroup;
                return _mixerGroup;
            }

            if (sound.diageticMixer != null)
            {
                AudioMixerGroup[] groups = sound.diageticMixer.FindMatchingGroups(string.Empty);
                if (groups != null && groups.Length > 0)
                    _mixerGroup = groups[0];
            }

            if (_mixerGroup == null)
                _log?.LogWarning("[CompanyAudio] No diagetic mixer group resolved; audio will ignore the volume slider.");
            return _mixerGroup;
        }

        private static int ResolveOcclusionMask()
        {
            StartOfRound sor = StartOfRound.Instance;
            if (sor != null)
                return sor.collidersAndRoomMaskAndDefault;
            int room = LayerMask.NameToLayer("Room");
            return room >= 0 ? (1 << room) : ~0;
        }

        private static List<GameObject> InsideNodes()
        {
            GameObject[] nodes = RoundManager.Instance?.insideAINodes;
            if (nodes == null)
                return new List<GameObject>();
            return nodes.Where(n => n != null).ToList();
        }

        private static PlayerControllerB LocalPlayer()
        {
            return GameNetworkManager.Instance?.localPlayerController
                   ?? StartOfRound.Instance?.localPlayerController;
        }

        private static bool LocalPlayerIsInterior()
        {
            PlayerControllerB local = LocalPlayer();
            return local != null && local.isInsideFactory;
        }

        private static string ResolveCurrentDungeonFlowName()
        {
            try
            {
                var flow = RoundManager.Instance?.dungeonGenerator?.Generator?.DungeonFlow;
                return flow != null && !string.IsNullOrWhiteSpace(flow.name) ? flow.name : "unknown-flow";
            }
            catch
            {
                return "unknown-flow";
            }
        }
    }
}
