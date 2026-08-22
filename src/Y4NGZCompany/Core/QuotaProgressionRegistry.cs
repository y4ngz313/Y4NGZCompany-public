using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using Y4NGZCompany.ShipSystems.Layout;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

using Y4NGZCompany.Contracts._Shared;
namespace Y4NGZCompany.Core
{
    public readonly struct QuotaTokenGrantRequest
    {
        public readonly int CompletedQuota;
        public readonly int TokensPerPlayer;
        public readonly string ActionId;

        /// <summary>
        /// True when this request re-delivers a milestone that already landed in the host ledger,
        /// for example after a late joiner connects. Providers must treat replays as idempotent.
        /// Additive since token-grant protocol v1; older providers simply ignore the field.
        /// </summary>
        public readonly bool IsReplay;

        public QuotaTokenGrantRequest(int completedQuota, int tokensPerPlayer, string actionId)
            : this(completedQuota, tokensPerPlayer, actionId, false)
        {
        }

        public QuotaTokenGrantRequest(int completedQuota, int tokensPerPlayer, string actionId, bool isReplay)
        {
            CompletedQuota = completedQuota;
            TokensPerPlayer = tokensPerPlayer;
            ActionId = actionId ?? string.Empty;
            IsReplay = isReplay;
        }
    }

    public static class QuotaProgressionApi
    {
        /// <summary>
        /// Version of the token-grant contract: the shape of <see cref="QuotaTokenGrantRequest"/> and
        /// the handler registration surface. Providers read this reflectively and refuse to register on
        /// mismatch. A provider that cannot find this constant is talking to a pre-handshake build and
        /// must treat it as version 1. Bump only on a breaking change (removed/renamed/retyped field).
        /// </summary>
        public const int TokenGrantProtocolVersion = 1;

        private static Func<QuotaTokenGrantRequest, bool> _tokenGrantHandler;

        public static void RegisterTokenGrantHandler(Func<QuotaTokenGrantRequest, bool> handler) => _tokenGrantHandler = handler;
        public static void UnregisterTokenGrantHandler(Func<QuotaTokenGrantRequest, bool> handler)
        {
            if (_tokenGrantHandler == handler) _tokenGrantHandler = null;
        }

        internal static bool TryGrantTokens(QuotaTokenGrantRequest request) => _tokenGrantHandler != null && _tokenGrantHandler(request);
        public static bool IsTokenGrantCapabilityAvailable => _tokenGrantHandler != null;
    }

    internal readonly struct QuotaTakeoverPayload
    {
        internal readonly int Quota;
        internal readonly string Dialogue;
        internal readonly string MediaFile;
        internal readonly string MediaHash;
        internal readonly int SelectionId;
        // Loose-file audio overrides for the quota takeover only. Both list
        // fields are comma-joined and index-aligned; an entry is only present
        // when the host resolved and hashed the file itself.
        internal readonly string AlarmAudioFile;
        internal readonly string AlarmAudioHash;
        internal readonly string MumbleAudioFiles;
        internal readonly string MumbleAudioHashes;

        internal QuotaTakeoverPayload(int quota, string dialogue, string mediaFile, string mediaHash, int selectionId)
            : this(quota, dialogue, mediaFile, mediaHash, selectionId, string.Empty, string.Empty, string.Empty, string.Empty)
        {
        }

        internal QuotaTakeoverPayload(
            int quota,
            string dialogue,
            string mediaFile,
            string mediaHash,
            int selectionId,
            string alarmAudioFile,
            string alarmAudioHash,
            string mumbleAudioFiles,
            string mumbleAudioHashes)
        {
            Quota = quota;
            Dialogue = dialogue ?? string.Empty;
            MediaFile = mediaFile ?? string.Empty;
            MediaHash = mediaHash ?? string.Empty;
            SelectionId = selectionId;
            AlarmAudioFile = alarmAudioFile ?? string.Empty;
            AlarmAudioHash = alarmAudioHash ?? string.Empty;
            MumbleAudioFiles = mumbleAudioFiles ?? string.Empty;
            MumbleAudioHashes = mumbleAudioHashes ?? string.Empty;
        }

        internal QuotaTakeoverPayload WithDialogue(string dialogue, int selectionId) =>
            new QuotaTakeoverPayload(Quota, dialogue, MediaFile, MediaHash, selectionId,
                AlarmAudioFile, AlarmAudioHash, MumbleAudioFiles, MumbleAudioHashes);
    }

    // A takeover audio file that has been resolved to an absolute path inside
    // the takeover media directory and verified against the host's hash.
    internal readonly struct TakeoverAudioOverrideFile
    {
        internal readonly string Path;
        internal readonly string Hash;

        internal TakeoverAudioOverrideFile(string path, string hash)
        {
            Path = path ?? string.Empty;
            Hash = hash ?? string.Empty;
        }

        internal bool IsValid => !string.IsNullOrEmpty(Path);
        internal string CacheKey => (Path ?? string.Empty) + "|" + (Hash ?? string.Empty);
    }

    internal sealed class QuotaMilestoneConfig
    {
        internal readonly int Quota;
        internal readonly ConfigEntry<bool> Enable;
        internal readonly ConfigEntry<string> Dialogue;
        internal readonly ConfigEntry<string> DialogueFile;
        internal readonly ConfigEntry<string> MediaFile;
        internal readonly ConfigEntry<string> UnlockContracts;
        internal readonly ConfigEntry<string> UnlockShipUpgradePurchases;
        internal readonly ConfigEntry<string> UnlockConstellations;
        internal readonly ConfigEntry<string> UnlockSuits;
        internal readonly ConfigEntry<string> UnlockStoreItems;
        internal readonly ConfigEntry<int> GrantTokensPerPlayer;
        internal readonly ConfigEntry<int> GrantGroupCredits;
        internal readonly ConfigEntry<float> GrantShipFuel;

        internal QuotaMilestoneConfig(ConfigFile config, int quota)
        {
            Quota = quota;
            string section = $"70 - Quota Progression - Quota {quota:00}";
            Enable = config.Bind(section, "Enable", true, "Enable this quota milestone.");
            Dialogue = config.Bind(section, "Dialogue", string.Empty, "Inline takeover dialogue. Use \\n for line breaks; blank uses built-in dialogue.");
            DialogueFile = config.Bind(section, "DialogueFile", string.Empty, "Optional UTF-8 .txt file under BepInEx/config/Y4NGZCompany/MonitorTakeovers.");
            MediaFile = config.Bind(section, "MediaFile", string.Empty, "Optional PNG, JPG, or MP4 filename in BepInEx/config/Y4NGZCompany/MonitorTakeovers used for this quota's takeover. Every player in the lobby needs an identical copy or that player falls back to the built-in media.");
            UnlockContracts = config.Bind(section, "UnlockContracts", string.Empty, "Comma-separated stable contract IDs that begin rolling at this quota.");
            UnlockShipUpgradePurchases = config.Bind(section, "UnlockShipUpgradePurchases", string.Empty, "Comma-separated stable ship-upgrade IDs unlocked for purchase at this quota.");
            UnlockConstellations = config.Bind(section, "UnlockConstellations", string.Empty, "Comma-separated constellation names unlocked at this quota.");
            UnlockSuits = config.Bind(section, "UnlockSuits", string.Empty, "Comma-separated suit unlockable names (as in StartOfRound.unlockablesList, e.g. Green suit) hidden from the suit rack until this quota.");
            UnlockStoreItems = config.Bind(section, "UnlockStoreItems", string.Empty, "Comma-separated store item names (as in Terminal.buyableItemsList, e.g. Pro-flashlight) unavailable for purchase until this quota.");
            GrantTokensPerPlayer = config.Bind(section, "GrantTokensPerPlayer", 3,
                new ConfigDescription("Tokens granted once per eligible player through Y4NGZUpgrades.", new AcceptableValueRange<int>(0, 1000)));
            GrantGroupCredits = config.Bind(section, "GrantGroupCredits", 0,
                new ConfigDescription("Group credits granted once when this quota completes.", new AcceptableValueRange<int>(0, 100000)));
            GrantShipFuel = config.Bind(section, "GrantShipFuel", 0f,
                new ConfigDescription("Ship fuel granted once when this quota completes.", new AcceptableValueRange<float>(0f, 1000f)));
        }

        internal IEnumerable<string> Contracts => Split(UnlockContracts.Value);
        internal IEnumerable<string> Upgrades => Split(UnlockShipUpgradePurchases.Value);
        internal IEnumerable<string> Constellations => Split(UnlockConstellations.Value);
        internal IEnumerable<string> Suits => Split(UnlockSuits.Value);
        internal IEnumerable<string> StoreItems => Split(UnlockStoreItems.Value);

        private static IEnumerable<string> Split(string value) => (value ?? string.Empty)
            .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(item => item.Trim())
            .Where(item => item.Length > 0);
    }

    internal static class QuotaProgressionRegistry
    {
        private const string LedgerSaveKey = "Y4NGZCompany.QuotaProgressionLedger.v1";
        // v2 added the loose-file audio override fields. The identifier is bumped
        // rather than extended in place so a v1 peer never reads a v2 buffer.
        private const string PayloadMessage = "Y4NGZCompany.QuotaTakeoverPayload.v2";
        private const string GateSnapshotMessage = "Y4NGZCompany.QuotaProgressionSnapshot.v2";
        private static readonly Dictionary<int, QuotaMilestoneConfig> Milestones = new Dictionary<int, QuotaMilestoneConfig>();
        private static readonly string[] MediaExtensions = { ".png", ".jpg", ".jpeg", ".mp4" };
        private static readonly string[] AudioExtensions = { ".mp3", ".wav", ".ogg" };
        // Per-filename truncation matches the media field; the count and joined
        // caps keep both index-aligned lists inside their payload fields so a
        // truncation on the wire can never shift a hash onto the wrong file.
        private const int MaxOverrideFileNameChars = 120;
        private const int MaxMumbleOverrideClips = 12;
        private const int MaxMumbleOverrideNameChars = 1000;
        private const int MaxMumbleOverrideHashChars = 1000;
        private static ConfigEntry<bool> _enabled;
        private static ConfigEntry<bool> _retryPending;
        private static ConfigEntry<bool> _randomizeDialogue;
        private static ConfigEntry<bool> _randomizeWithoutReplacement;
        private static ConfigEntry<string> _defaultMediaFile;
        private static ConfigEntry<string> _mumbleAudioFiles;
        private static ConfigEntry<string> _alarmAudioFile;
        private static ConfigEntry<bool> _loopMedia;
        private static ConfigEntry<bool> _enableMediaAudio;
        private static ConfigEntry<bool> _enableUnlockAnnouncement;
        private static ConfigEntry<float> _unlockAnnouncementSeconds;
        private static ConfigEntry<bool> _announceOnBothMonitors;
        private static ConfigEntry<bool> _rewardsCeremonyEnabled;
        private static ConfigEntry<bool> _ceremonyMirrorBothMonitors;
        private static ConfigEntry<float> _ceremonyTypewriterSecondsPerChar;
        private static ConfigEntry<bool> _ceremonyLineConfirmSting;
        private static ConfigEntry<bool> _ceremonyRestoreStatic;
        private static ManualLogSource _log;
        // #435: registration is latched on the CustomMessagingManager - NGO makes a new one for
        // every StartHost/StartClient while NetworkManager.Singleton persists, so a
        // NetworkManager-keyed guard skips registration in a session's second lobby. The
        // NetworkManager itself is still tracked so the OnClientConnectedCallback subscription
        // can be detached from the manager it was attached to.
        private static CustomMessagingManager _registeredMessaging;
        private static NetworkManager _registeredNetworkManager;
        private static QuotaTakeoverPayload _currentPayload;
        private static bool _hasCurrentPayload;
        private static bool _hasAuthoritativeUpgradeSnapshot;
        private static readonly HashSet<string> AuthoritativeUnlockedUpgrades = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, int> AuthoritativeConstellationUnlockQuotas = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, int> AuthoritativeSuitUnlockQuotas = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, int> AuthoritativeStoreItemUnlockQuotas = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static int _authoritativeQuota;
        private static float _nextSnapshotAt;
        private static string _activeSaveName = string.Empty;
        private static string _cachedLedgerSave = string.Empty;
        private static HashSet<string> _cachedLedger;
        private static Action<ulong> _clientConnectedHandler;
        private static float _nextTokenReplayAt;
        private static int _tokenReplayAttemptsRemaining;
        private const float TokenReplayFirstDelaySeconds = 6f;
        private const float TokenReplayIntervalSeconds = 6f;
        private const int TokenReplayAttempts = 3;

        internal static string MediaDirectory => Path.Combine(Y4NGZCompanyPaths.LocalDataDir, "MonitorTakeovers");
        internal static bool RandomizeDialogue => _randomizeDialogue?.Value == true;
        internal static bool LoopMedia => _loopMedia?.Value != false;
        internal static bool EnableMediaAudio => _enableMediaAudio?.Value == true;
        internal static bool EnableUnlockAnnouncement => _enableUnlockAnnouncement?.Value != false;
        internal static float UnlockAnnouncementSeconds => _unlockAnnouncementSeconds?.Value ?? 4.5f;
        internal static bool AnnounceOnBothMonitors => _announceOnBothMonitors?.Value == true;
        internal static bool RewardsCeremonyEnabled => _rewardsCeremonyEnabled?.Value != false;
        internal static bool CeremonyMirrorBothMonitors => _ceremonyMirrorBothMonitors?.Value != false;
        internal static float CeremonyTypewriterSecondsPerChar =>
            Mathf.Clamp(_ceremonyTypewriterSecondsPerChar?.Value ?? 0.03f, 0.005f, 0.2f);
        internal static bool CeremonyLineConfirmSting => _ceremonyLineConfirmSting?.Value != false;
        internal static bool CeremonyRestoreStatic => _ceremonyRestoreStatic?.Value != false;

        internal static void Initialize(ConfigFile config, ManualLogSource log)
        {
            _log = log;
            _enabled = config.Bind("70 - Quota Progression - Shared", "EnableQuotaProgression", true,
                "Enable quota-based unlock gates, rewards, and takeover presentation.");
            _retryPending = config.Bind("70 - Quota Progression - Shared", "RetryPendingOptionalRewards", true,
                "Retry optional rewards such as tokens when their provider becomes available later.");
            _randomizeDialogue = config.Bind("71 - Monitor Takeover - Shared", "RandomizeDialogue", false,
                "Choose configured dialogue from any enabled quota instead of attaching dialogue to its quota.");
            _randomizeWithoutReplacement = config.Bind("71 - Monitor Takeover - Shared", "RandomizeWithoutReplacement", true,
                "When randomizing, use every available passage once before the deterministic pool repeats.");
            _defaultMediaFile = config.Bind("71 - Monitor Takeover - Shared", "DefaultMediaFile", string.Empty,
                "Optional PNG, JPG, or MP4 filename in BepInEx/config/Y4NGZCompany/MonitorTakeovers used when a quota has no MediaFile. Every player in the lobby needs an identical copy or that player falls back to the built-in media.");
            _mumbleAudioFiles = config.Bind("71 - Monitor Takeover - Shared", "MumbleAudioFiles", string.Empty,
                "Comma-separated MP3, WAV, or OGG filenames in BepInEx/config/Y4NGZCompany/MonitorTakeovers that replace the quota takeover's mumble voice clips. Every player in the lobby needs an identical copy or that player falls back to the built-in audio.");
            _alarmAudioFile = config.Bind("71 - Monitor Takeover - Shared", "AlarmAudioFile", string.Empty,
                "Single MP3, WAV, or OGG filename in BepInEx/config/Y4NGZCompany/MonitorTakeovers that replaces the quota takeover's alarm sound. Every player in the lobby needs an identical copy or that player falls back to the built-in audio.");
            _loopMedia = config.Bind("71 - Monitor Takeover - Shared", "LoopMedia", true,
                "Loop configured MP4 media for the duration of the takeover.");
            _enableMediaAudio = config.Bind("71 - Monitor Takeover - Shared", "EnableMediaAudio", false,
                "Play the configured MP4 audio track. Disabled by default so it does not compete with takeover speech.");
            _enableUnlockAnnouncement = config.Bind("71 - Monitor Takeover - Shared", "EnableUnlockAnnouncement", true,
                "After the takeover ends, show the quota's new unlocks and grants on the left large ship monitor.");
            _unlockAnnouncementSeconds = config.Bind("71 - Monitor Takeover - Shared", "UnlockAnnouncementSeconds", 4.5f,
                new ConfigDescription("Seconds the unlock announcement stays on the monitor.", new AcceptableValueRange<float>(2f, 15f)));
            _announceOnBothMonitors = config.Bind("71 - Monitor Takeover - Shared", "AnnounceOnBothMonitors", false,
                "Also show the unlock announcement on the right large ship monitor.");
            _rewardsCeremonyEnabled = config.Bind("71 - Monitor Takeover - Shared", "RewardsCeremonyEnabled", true,
                "Present the unlock announcement as a ceremony: each reward line types out with a tick per step and a confirm when it lands, and the display hold starts after typing finishes.");
            _ceremonyMirrorBothMonitors = config.Bind("71 - Monitor Takeover - Shared", "CeremonyMirrorBothMonitors", true,
                "During the rewards ceremony, mirror the announcement onto the right large ship monitor as well.");
            _ceremonyTypewriterSecondsPerChar = config.Bind("71 - Monitor Takeover - Shared", "CeremonyTypewriterSecondsPerChar", 0.03f,
                new ConfigDescription("Seconds each typed character takes during the rewards ceremony.", new AcceptableValueRange<float>(0.005f, 0.2f)));
            _ceremonyLineConfirmSting = config.Bind("71 - Monitor Takeover - Shared", "CeremonyLineConfirmSting", true,
                "Play a confirm sting as each reward line finishes typing.");
            _ceremonyRestoreStatic = config.Bind("71 - Monitor Takeover - Shared", "CeremonyRestoreStatic", true,
                "End the rewards ceremony with a brief CRT static burst before the monitors return to their normal views instead of a hard cut.");

            Directory.CreateDirectory(MediaDirectory);
            Milestones.Clear();
            for (int quota = 1; quota <= 9; quota++)
                Milestones[quota] = new QuotaMilestoneConfig(config, quota);
            WriteEffectiveAudit();
        }

        internal static void Tick()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening || nm.CustomMessagingManager == null) return;
            string saveName = CurrentSaveName();
            if (!string.Equals(_activeSaveName, saveName, StringComparison.Ordinal))
            {
                _activeSaveName = saveName;
                _hasCurrentPayload = false;
                _hasAuthoritativeUpgradeSnapshot = false;
                AuthoritativeUnlockedUpgrades.Clear();
                AuthoritativeConstellationUnlockQuotas.Clear();
                AuthoritativeSuitUnlockQuotas.Clear();
                AuthoritativeStoreItemUnlockQuotas.Clear();
                _authoritativeQuota = 0;
                _cachedLedger = null;
                _cachedLedgerSave = string.Empty;
                _tokenReplayAttemptsRemaining = 0;
            }
            CustomMessagingManager messaging = nm.CustomMessagingManager;
            if (!ReferenceEquals(messaging, _registeredMessaging))
            {
                if (_registeredMessaging != null)
                {
                    try { _registeredMessaging.UnregisterNamedMessageHandler(PayloadMessage); } catch { }
                    try { _registeredMessaging.UnregisterNamedMessageHandler(GateSnapshotMessage); } catch { }
                }
                if (_registeredNetworkManager != null && _clientConnectedHandler != null)
                {
                    try { _registeredNetworkManager.OnClientConnectedCallback -= _clientConnectedHandler; } catch { }
                }
                messaging.RegisterNamedMessageHandler(PayloadMessage, OnPayloadMessage);
                messaging.RegisterNamedMessageHandler(GateSnapshotMessage, OnGateSnapshotMessage);
                _clientConnectedHandler = OnClientConnected;
                try { nm.OnClientConnectedCallback += _clientConnectedHandler; }
                catch (Exception ex) { _log?.LogWarning($"Quota progression client-connect hook failed: {ex.Message}"); }
                _registeredMessaging = messaging;
                _registeredNetworkManager = nm;
                _nextSnapshotAt = 0f;
                _tokenReplayAttemptsRemaining = 0;
                if (!nm.IsServer) _hasAuthoritativeUpgradeSnapshot = false;
            }

            if (nm.IsServer && Time.realtimeSinceStartup >= _nextSnapshotAt)
            {
                _nextSnapshotAt = Time.realtimeSinceStartup + 5f;
                SendGateSnapshot();
                if (_retryPending?.Value == true && TimeOfDay.Instance != null && TimeOfDay.Instance.timesFulfilledQuota > 0)
                    ApplyRewardsThroughQuota(TimeOfDay.Instance.timesFulfilledQuota);
            }

            if (nm.IsServer && _tokenReplayAttemptsRemaining > 0 && Time.realtimeSinceStartup >= _nextTokenReplayAt)
            {
                _tokenReplayAttemptsRemaining--;
                _nextTokenReplayAt = Time.realtimeSinceStartup + TokenReplayIntervalSeconds;
                ReplayLedgeredTokenGrants();
            }
        }

        /// <summary>
        /// Host-side late-joiner hook. A milestone that already landed in the ledger will never be
        /// re-offered by <see cref="ApplyRewardsThroughQuota"/>, so a player who joins after that
        /// milestone completed would never see its token grant. Schedule a replay pass; the provider
        /// is responsible for de-duplicating per player save.
        /// </summary>
        private static void OnClientConnected(ulong clientId)
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer) return;
            if (clientId == nm.LocalClientId) return;
            if (_enabled?.Value != true) return;

            _tokenReplayAttemptsRemaining = TokenReplayAttempts;
            _nextTokenReplayAt = Time.realtimeSinceStartup + TokenReplayFirstDelaySeconds;
        }

        private static void ReplayLedgeredTokenGrants()
        {
            if (_enabled?.Value != true || NetworkManager.Singleton?.IsServer != true) return;
            if (!QuotaProgressionApi.IsTokenGrantCapabilityAvailable) return;

            int completedQuota = TimeOfDay.Instance != null ? Math.Max(0, TimeOfDay.Instance.timesFulfilledQuota) : 0;
            if (completedQuota < 1) return;

            HashSet<string> ledger = LoadLedger();
            int replayed = 0;
            foreach (QuotaMilestoneConfig milestone in Milestones.Values
                .Where(m => m.Enable.Value && m.Quota <= completedQuota && m.GrantTokensPerPlayer.Value > 0)
                .OrderBy(m => m.Quota))
            {
                string tokenId = $"q{milestone.Quota}:tokens";
                if (!ledger.Contains(tokenId)) continue;
                if (QuotaProgressionApi.TryGrantTokens(
                        new QuotaTokenGrantRequest(milestone.Quota, milestone.GrantTokensPerPlayer.Value, tokenId, true)))
                    replayed++;
            }

            if (replayed > 0)
                _log?.LogInfo($"Replayed {replayed} ledgered quota token grant(s) for connected players.");
        }

        internal static void OnQuotaCompleted()
        {
            if (_enabled?.Value != true || NetworkManager.Singleton?.IsServer != true) return;
            int quota = TimeOfDay.Instance != null ? Math.Max(0, TimeOfDay.Instance.timesFulfilledQuota) : 0;
            _currentPayload = BuildPayload(quota);
            _hasCurrentPayload = true;
            SendPayload(_currentPayload);
            ApplyRewardsThroughQuota(quota);
            QuotaProgressionSuitGate.OnUnlockStateMaybeChanged(quota);
        }

        internal static QuotaTakeoverPayload GetCurrentPayload(string[] builtInDialogue)
        {
            int quota = TimeOfDay.Instance != null ? Math.Max(0, TimeOfDay.Instance.timesFulfilledQuota) : 0;
            QuotaTakeoverPayload payload = _hasCurrentPayload && _currentPayload.Quota == quota ? _currentPayload : BuildPayload(quota);
            if (string.IsNullOrWhiteSpace(payload.Dialogue) && builtInDialogue != null && builtInDialogue.Length > 0)
            {
                int index = RandomizeDialogue
                    ? GetRandomizedIndex(builtInDialogue.Length, quota, "built-in")
                    : Math.Max(0, quota - 1) % builtInDialogue.Length;
                payload = payload.WithDialogue(builtInDialogue[index], index);
            }
            return payload;
        }

        internal static void PrepareHostTakeoverPayload(string[] builtInDialogue)
        {
            if (NetworkManager.Singleton?.IsServer != true) return;
            QuotaTakeoverPayload payload = GetCurrentPayload(builtInDialogue);
            _currentPayload = payload;
            _hasCurrentPayload = true;
            SendPayload(payload);
        }

        internal static bool IsContractUnlocked(MoonContractType contract, int completedQuotas)
        {
            return IsNamedUnlockSatisfied(contract.ToString(), completedQuotas, milestone => milestone.Contracts);
        }

        internal static bool IsShipUpgradePurchaseUnlocked(ShipUpgradeId upgrade, int completedQuotas)
        {
            if (NetworkManager.Singleton != null && !NetworkManager.Singleton.IsServer && _hasAuthoritativeUpgradeSnapshot)
                return AuthoritativeUnlockedUpgrades.Contains(Normalize(upgrade.ToString()));
            return IsNamedUnlockSatisfied(upgrade.ToString(), completedQuotas, milestone => milestone.Upgrades);
        }

        internal static bool IsConstellationUnlocked(string name, int completedQuotas)
        {
            return IsNamedUnlockSatisfied(name, completedQuotas, milestone => milestone.Constellations);
        }

        internal static bool TryGetConstellationUnlockQuota(string name, out int quota)
        {
            quota = 0;
            if (_enabled?.Value != true || string.IsNullOrWhiteSpace(name)) return false;
            if (NetworkManager.Singleton != null && !NetworkManager.Singleton.IsServer && _hasAuthoritativeUpgradeSnapshot)
                return AuthoritativeConstellationUnlockQuotas.TryGetValue(Normalize(name), out quota);
            foreach (QuotaMilestoneConfig milestone in Milestones.Values.Where(m => m.Enable.Value).OrderBy(m => m.Quota))
            {
                if (!milestone.Constellations.Any(item => Normalize(item) == Normalize(name))) continue;
                quota = milestone.Quota;
                return true;
            }
            return false;
        }

        internal static bool IsSuitUnlocked(string name)
        {
            return IsRuleUnlocked(name, AuthoritativeSuitUnlockQuotas, milestone => milestone.Suits);
        }

        internal static bool IsStoreItemUnlocked(string name)
        {
            return IsRuleUnlocked(name, AuthoritativeStoreItemUnlockQuotas, milestone => milestone.StoreItems);
        }

        private static bool IsRuleUnlocked(string name, Dictionary<string, int> authoritative, Func<QuotaMilestoneConfig, IEnumerable<string>> selector)
        {
            if (_enabled?.Value != true || string.IsNullOrWhiteSpace(name)) return true;
            if (NetworkManager.Singleton != null && !NetworkManager.Singleton.IsServer && _hasAuthoritativeUpgradeSnapshot)
                return !authoritative.TryGetValue(Normalize(name), out int required) || _authoritativeQuota >= required;
            int completedQuotas = TimeOfDay.Instance != null ? Math.Max(0, TimeOfDay.Instance.timesFulfilledQuota) : 0;
            return IsNamedUnlockSatisfied(name, completedQuotas, selector);
        }

        internal sealed class QuotaMilestoneSummary
        {
            internal int Quota;
            internal bool Enabled;
            internal IReadOnlyList<string> Contracts;
            internal IReadOnlyList<string> ShipUpgrades;
            internal IReadOnlyList<string> Constellations;
            internal IReadOnlyList<string> Suits;
            internal IReadOnlyList<string> StoreItems;
            internal int TokensPerPlayer;
            internal int GroupCredits;
            internal float ShipFuel;
        }

        internal static QuotaMilestoneSummary GetMilestoneSummary(int quota)
        {
            if (!Milestones.TryGetValue(quota, out QuotaMilestoneConfig milestone) || milestone == null) return null;
            return new QuotaMilestoneSummary
            {
                Quota = milestone.Quota,
                Enabled = milestone.Enable.Value,
                Contracts = milestone.Contracts.ToArray(),
                ShipUpgrades = milestone.Upgrades.ToArray(),
                Constellations = milestone.Constellations.ToArray(),
                Suits = milestone.Suits.ToArray(),
                StoreItems = milestone.StoreItems.ToArray(),
                TokensPerPlayer = milestone.GrantTokensPerPlayer.Value,
                GroupCredits = milestone.GrantGroupCredits.Value,
                ShipFuel = milestone.GrantShipFuel.Value
            };
        }

        private static bool IsNamedUnlockSatisfied(string name, int completedQuotas, Func<QuotaMilestoneConfig, IEnumerable<string>> selector)
        {
            if (_enabled?.Value != true || string.IsNullOrWhiteSpace(name)) return true;
            int? required = null;
            foreach (QuotaMilestoneConfig milestone in Milestones.Values.Where(m => m.Enable.Value).OrderBy(m => m.Quota))
            {
                if (selector(milestone).Any(item => Normalize(item) == Normalize(name)))
                {
                    required = milestone.Quota;
                    break;
                }
            }
            return !required.HasValue || completedQuotas >= required.Value;
        }

        private static QuotaTakeoverPayload BuildPayload(int quota)
        {
            QuotaMilestoneConfig selected = Milestones.TryGetValue(quota, out QuotaMilestoneConfig exact) && exact.Enable.Value ? exact : null;
            List<QuotaMilestoneConfig> dialoguePool = Milestones.Values
                .Where(item => item.Enable.Value && !string.IsNullOrWhiteSpace(ReadDialogue(item)))
                .OrderBy(item => item.Quota)
                .ToList();
            if (RandomizeDialogue && dialoguePool.Count > 0)
            {
                int index = GetRandomizedIndex(dialoguePool.Count, quota, "configured");
                selected = dialoguePool[index];
            }
            string dialogue = selected != null ? ReadDialogue(selected) : string.Empty;
            string media = Milestones.TryGetValue(quota, out QuotaMilestoneConfig mediaMilestone) && mediaMilestone.Enable.Value
                ? mediaMilestone.MediaFile.Value
                : string.Empty;
            if (string.IsNullOrWhiteSpace(media)) media = _defaultMediaFile?.Value ?? string.Empty;
            string mediaHash = TryResolveMediaFile(media, out string mediaPath) ? ComputeSha256(mediaPath) : string.Empty;
            BuildAudioOverrideFields(
                out string alarmAudio, out string alarmAudioHash,
                out string mumbleAudio, out string mumbleAudioHashes);
            return new QuotaTakeoverPayload(quota, dialogue, media, mediaHash, selected?.Quota ?? 0,
                alarmAudio, alarmAudioHash, mumbleAudio, mumbleAudioHashes);
        }

        // Host-side only: an override is published solely when this machine can
        // resolve and hash the file, so a client never receives a name with an
        // empty hash it would have to trust blindly.
        private static void BuildAudioOverrideFields(
            out string alarmAudio, out string alarmAudioHash,
            out string mumbleAudio, out string mumbleAudioHashes)
        {
            alarmAudio = string.Empty;
            alarmAudioHash = string.Empty;
            string configuredAlarm = TruncateFixed((_alarmAudioFile?.Value ?? string.Empty).Trim(), MaxOverrideFileNameChars);
            if (configuredAlarm.Length > 0 && TryResolveAudioFile(configuredAlarm, out string alarmPath))
            {
                string hash = ComputeSha256(alarmPath);
                if (hash.Length > 0) { alarmAudio = configuredAlarm; alarmAudioHash = hash; }
            }

            var names = new List<string>();
            var hashes = new List<string>();
            int nameChars = 0;
            int hashChars = 0;
            foreach (string entry in SplitList(_mumbleAudioFiles?.Value))
            {
                if (names.Count >= MaxMumbleOverrideClips) break;
                string name = TruncateFixed(entry, MaxOverrideFileNameChars);
                if (!TryResolveAudioFile(name, out string clipPath)) continue;
                string hash = ComputeSha256(clipPath);
                if (hash.Length == 0) continue;
                int nextNameChars = nameChars + name.Length + (names.Count > 0 ? 1 : 0);
                int nextHashChars = hashChars + hash.Length + (hashes.Count > 0 ? 1 : 0);
                if (nextNameChars > MaxMumbleOverrideNameChars || nextHashChars > MaxMumbleOverrideHashChars) break;
                names.Add(name);
                hashes.Add(hash);
                nameChars = nextNameChars;
                hashChars = nextHashChars;
            }
            mumbleAudio = string.Join(",", names);
            mumbleAudioHashes = string.Join(",", hashes);
        }

        private static string ReadDialogue(QuotaMilestoneConfig milestone)
        {
            if (milestone == null) return string.Empty;
            if (!string.IsNullOrWhiteSpace(milestone.DialogueFile.Value) && TryResolveFile(milestone.DialogueFile.Value, ".txt", out string path))
            {
                try
                {
                    if (new FileInfo(path).Length > 64 * 1024)
                    {
                        _log?.LogWarning($"Quota {milestone.Quota} dialogue file exceeds 64 KB; using inline/built-in dialogue.");
                    }
                    else return File.ReadAllText(path).Trim();
                }
                catch (Exception ex) { _log?.LogWarning($"Quota {milestone.Quota} dialogue file failed: {ex.Message}"); }
            }
            return (milestone.Dialogue.Value ?? string.Empty).Replace("\\n", "\n").Trim();
        }

        internal static bool TryResolveMediaFile(string configured, out string path)
        {
            return TryResolveFile(configured, MediaExtensions, out path);
        }

        internal static bool TryResolveMediaFile(string configured, string expectedHash, out string path)
        {
            return TryResolveVerifiedFile(configured, MediaExtensions, expectedHash, "media", out path);
        }

        internal static bool TryResolveAudioFile(string configured, out string path)
        {
            return TryResolveFile(configured, AudioExtensions, out path);
        }

        internal static bool TryResolveAudioFile(string configured, string expectedHash, out string path)
        {
            return TryResolveVerifiedFile(configured, AudioExtensions, expectedHash, "audio", out path);
        }

        private static bool TryResolveVerifiedFile(string configured, string[] extensions, string expectedHash, string kind, out string path)
        {
            if (!TryResolveFile(configured, extensions, out path)) return false;
            if (string.IsNullOrWhiteSpace(expectedHash)) return true;
            if (string.Equals(ComputeSha256(path), expectedHash, StringComparison.OrdinalIgnoreCase)) return true;
            _log?.LogWarning($"Configured takeover {kind} hash mismatch for '{Path.GetFileName(path)}'; using bundled fallback.");
            path = null;
            return false;
        }

        private static bool TryResolveFile(string configured, string extension, out string path) =>
            TryResolveFile(configured, new[] { extension }, out path);

        private static bool TryResolveFile(string configured, string[] extensions, out string path)
        {
            path = null;
            if (string.IsNullOrWhiteSpace(configured)) return false;
            string root = Path.GetFullPath(MediaDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string candidate = Path.GetFullPath(Path.Combine(root, configured.Trim()));
            if (!candidate.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(candidate)) return false;
            if (!extensions.Contains(Path.GetExtension(candidate), StringComparer.OrdinalIgnoreCase)) return false;
            long maxBytes = Path.GetExtension(candidate).Equals(".mp4", StringComparison.OrdinalIgnoreCase)
                ? 512L * 1024L * 1024L
                : 32L * 1024L * 1024L;
            if (new FileInfo(candidate).Length > maxBytes)
            {
                _log?.LogWarning($"Configured takeover media '{Path.GetFileName(candidate)}' exceeds the size limit.");
                return false;
            }
            path = candidate;
            return true;
        }

        // ── Loose-file takeover audio overrides ───────────────────────────────
        // Same sandbox as the image/video override: names resolve inside the
        // takeover media directory only, and a client accepts a file only when
        // its SHA-256 matches the hash the host published with the payload.

        internal static TakeoverAudioOverrideFile ResolveTakeoverAlarmAudio(QuotaTakeoverPayload payload)
        {
            if (string.IsNullOrWhiteSpace(payload.AlarmAudioFile)) return default;
            if (TryResolveAudioFile(payload.AlarmAudioFile, payload.AlarmAudioHash, out string path))
                return new TakeoverAudioOverrideFile(path, payload.AlarmAudioHash);
            _log?.LogWarning($"Takeover alarm audio override '{payload.AlarmAudioFile}' is missing or does not match the host copy; using the built-in alarm.");
            return default;
        }

        internal static List<TakeoverAudioOverrideFile> ResolveTakeoverMumbleAudio(QuotaTakeoverPayload payload)
        {
            var resolved = new List<TakeoverAudioOverrideFile>();
            string[] names = SplitList(payload.MumbleAudioFiles);
            string[] hashes = SplitList(payload.MumbleAudioHashes);
            if (names.Length == 0) return resolved;
            int rejected = 0;
            for (int index = 0; index < names.Length; index++)
            {
                string hash = index < hashes.Length ? hashes[index] : string.Empty;
                if (TryResolveAudioFile(names[index], hash, out string path))
                    resolved.Add(new TakeoverAudioOverrideFile(path, hash));
                else rejected++;
            }
            if (rejected > 0)
                _log?.LogWarning($"{rejected} of {names.Length} takeover mumble audio overrides are missing or do not match the host copies; those slots use the built-in clips.");
            return resolved;
        }

        private static string[] SplitList(string value) => (value ?? string.Empty)
            .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(item => item.Trim())
            .Where(item => item.Length > 0)
            .ToArray();

        private static void ApplyRewardsThroughQuota(int completedQuota)
        {
            HashSet<string> ledger = LoadLedger();
            foreach (QuotaMilestoneConfig milestone in Milestones.Values.Where(m => m.Enable.Value && m.Quota <= completedQuota).OrderBy(m => m.Quota))
            {
                ApplyReward(ledger, milestone, "credits", milestone.GrantGroupCredits.Value, amount => GrantCredits((int)amount));
                // Left unledgered rather than granted-as-zero, so re-enabling fuel
                // later still pays out the milestones already passed.
                if (ShipSystemsController.IsFuelSystemEnabled())
                    ApplyReward(ledger, milestone, "fuel", milestone.GrantShipFuel.Value, amount => ShipSystemsController.Instance != null && ShipSystemsController.Instance.AddFuel(amount, $"quota {milestone.Quota} milestone") >= 0f);
                string tokenId = $"q{milestone.Quota}:tokens";
                if (milestone.GrantTokensPerPlayer.Value > 0 && !ledger.Contains(tokenId))
                {
                    bool applied = QuotaProgressionApi.TryGrantTokens(new QuotaTokenGrantRequest(milestone.Quota, milestone.GrantTokensPerPlayer.Value, tokenId));
                    if (applied) ledger.Add(tokenId);
                    else if (_retryPending?.Value == true) _log?.LogInfo($"Quota {milestone.Quota} token reward remains pending; no compatible provider accepted it.");
                }
            }
            SaveLedger(ledger);
        }

        private static void ApplyReward(HashSet<string> ledger, QuotaMilestoneConfig milestone, string kind, float amount, Func<float, bool> apply)
        {
            if (amount <= 0f) return;
            string id = $"q{milestone.Quota}:{kind}";
            if (ledger.Contains(id)) return;
            if (apply(amount)) ledger.Add(id);
        }

        private static bool GrantCredits(int amount)
        {
            Terminal terminal = UnityEngine.Object.FindObjectOfType<Terminal>();
            if (terminal == null) return false;
            terminal.groupCredits = Math.Max(0, terminal.groupCredits + amount);
            terminal.SyncGroupCreditsServerRpc(terminal.groupCredits, terminal.numberOfItemsInDropship);
            return true;
        }

        private static HashSet<string> LoadLedger()
        {
            string saveName = CurrentSaveName();
            if (_cachedLedger != null && string.Equals(_cachedLedgerSave, saveName, StringComparison.Ordinal))
                return _cachedLedger;
            try
            {
                string raw = ES3.Load<string>(LedgerSaveKey, saveName, string.Empty);
                _cachedLedger = new HashSet<string>((raw ?? string.Empty).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
            }
            catch { _cachedLedger = new HashSet<string>(StringComparer.Ordinal); }
            _cachedLedgerSave = saveName;
            return _cachedLedger;
        }

        private static void SaveLedger(HashSet<string> ledger)
        {
            _cachedLedger = ledger;
            _cachedLedgerSave = CurrentSaveName();
            try { ES3.Save(LedgerSaveKey, string.Join(";", ledger.OrderBy(item => item, StringComparer.Ordinal)), _cachedLedgerSave); }
            catch (Exception ex) { _log?.LogWarning($"Quota progression ledger save failed: {ex.Message}"); }
        }

        private static void SendPayload(QuotaTakeoverPayload payload)
        {
            CustomMessagingManager manager = NetworkManager.Singleton?.CustomMessagingManager;
            if (manager == null) return;
            using (var writer = new FastBufferWriter(20480, Allocator.Temp))
            {
                writer.WriteValueSafe(payload.Quota);
                writer.WriteValueSafe(payload.SelectionId);
                FixedString4096Bytes dialogue = TruncateFixed(payload.Dialogue, 1000);
                FixedString512Bytes media = TruncateFixed(payload.MediaFile, MaxOverrideFileNameChars);
                FixedString128Bytes mediaHash = payload.MediaHash;
                FixedString512Bytes alarmAudio = TruncateFixed(payload.AlarmAudioFile, MaxOverrideFileNameChars);
                FixedString128Bytes alarmAudioHash = payload.AlarmAudioHash;
                FixedString4096Bytes mumbleAudio = TruncateFixed(payload.MumbleAudioFiles, MaxMumbleOverrideNameChars);
                FixedString4096Bytes mumbleAudioHashes = TruncateFixed(payload.MumbleAudioHashes, MaxMumbleOverrideHashChars);
                writer.WriteValueSafe(dialogue);
                writer.WriteValueSafe(media);
                writer.WriteValueSafe(mediaHash);
                writer.WriteValueSafe(alarmAudio);
                writer.WriteValueSafe(alarmAudioHash);
                writer.WriteValueSafe(mumbleAudio);
                writer.WriteValueSafe(mumbleAudioHashes);
                manager.SendNamedMessageToAll(PayloadMessage, writer);
            }
        }

        private static void OnPayloadMessage(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId) return;
            reader.ReadValueSafe(out int quota);
            reader.ReadValueSafe(out int selectionId);
            reader.ReadValueSafe(out FixedString4096Bytes dialogue);
            reader.ReadValueSafe(out FixedString512Bytes media);
            reader.ReadValueSafe(out FixedString128Bytes mediaHash);
            reader.ReadValueSafe(out FixedString512Bytes alarmAudio);
            reader.ReadValueSafe(out FixedString128Bytes alarmAudioHash);
            reader.ReadValueSafe(out FixedString4096Bytes mumbleAudio);
            reader.ReadValueSafe(out FixedString4096Bytes mumbleAudioHashes);
            _currentPayload = new QuotaTakeoverPayload(quota, dialogue.ToString(), media.ToString(), mediaHash.ToString(), selectionId,
                alarmAudio.ToString(), alarmAudioHash.ToString(), mumbleAudio.ToString(), mumbleAudioHashes.ToString());
            _hasCurrentPayload = true;
        }

        private static void SendGateSnapshot()
        {
            CustomMessagingManager manager = NetworkManager.Singleton?.CustomMessagingManager;
            if (manager == null || NetworkManager.Singleton?.IsServer != true) return;
            int quota = TimeOfDay.Instance != null ? Math.Max(0, TimeOfDay.Instance.timesFulfilledQuota) : 0;
            string unlocked = string.Join(",", Enum.GetValues(typeof(ShipUpgradeId)).Cast<ShipUpgradeId>()
                .Where(id => id != ShipUpgradeId.None && IsNamedUnlockSatisfied(id.ToString(), quota, milestone => milestone.Upgrades))
                .Select(id => Normalize(id.ToString())));
            string constellationRules = BuildRuleString(milestone => milestone.Constellations);
            string suitRules = BuildRuleString(milestone => milestone.Suits);
            string storeItemRules = BuildRuleString(milestone => milestone.StoreItems);
            using (var writer = new FastBufferWriter(17408, Allocator.Temp))
            {
                writer.WriteValueSafe(quota);
                FixedString4096Bytes values = TruncateFixed(unlocked, 1000);
                FixedString4096Bytes constellationValues = TruncateFixed(constellationRules, 1000);
                FixedString4096Bytes suitValues = TruncateFixed(suitRules, 1000);
                FixedString4096Bytes storeItemValues = TruncateFixed(storeItemRules, 1000);
                writer.WriteValueSafe(values);
                writer.WriteValueSafe(constellationValues);
                writer.WriteValueSafe(suitValues);
                writer.WriteValueSafe(storeItemValues);
                manager.SendNamedMessageToAll(GateSnapshotMessage, writer);
            }
            QuotaProgressionSuitGate.OnUnlockStateMaybeChanged(quota);
        }

        private static string BuildRuleString(Func<QuotaMilestoneConfig, IEnumerable<string>> selector)
        {
            return string.Join(";", Milestones.Values
                .Where(m => m.Enable.Value)
                .OrderBy(m => m.Quota)
                .SelectMany(m => selector(m).Select(name => Normalize(name) + "=" + m.Quota))
                .GroupBy(entry => entry.Substring(0, entry.IndexOf('=')), StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First()));
        }

        private static void ParseRuleString(string rules, Dictionary<string, int> target)
        {
            target.Clear();
            foreach (string entry in (rules ?? string.Empty).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int separator = entry.IndexOf('=');
                if (separator <= 0 || !int.TryParse(entry.Substring(separator + 1), out int requiredQuota)) continue;
                target[Normalize(entry.Substring(0, separator))] = requiredQuota;
            }
        }

        private static void OnGateSnapshotMessage(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId) return;
            reader.ReadValueSafe(out int quota);
            reader.ReadValueSafe(out FixedString4096Bytes values);
            reader.ReadValueSafe(out FixedString4096Bytes constellationValues);
            reader.ReadValueSafe(out FixedString4096Bytes suitValues);
            reader.ReadValueSafe(out FixedString4096Bytes storeItemValues);
            AuthoritativeUnlockedUpgrades.Clear();
            foreach (string value in values.ToString().Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                AuthoritativeUnlockedUpgrades.Add(Normalize(value));
            ParseRuleString(constellationValues.ToString(), AuthoritativeConstellationUnlockQuotas);
            ParseRuleString(suitValues.ToString(), AuthoritativeSuitUnlockQuotas);
            ParseRuleString(storeItemValues.ToString(), AuthoritativeStoreItemUnlockQuotas);
            _authoritativeQuota = Math.Max(0, quota);
            _hasAuthoritativeUpgradeSnapshot = true;
            QuotaProgressionSuitGate.OnUnlockStateMaybeChanged(_authoritativeQuota);
        }

        private static string Normalize(string value) => new string((value ?? string.Empty).ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        private static string CurrentSaveName() => GameNetworkManager.Instance?.currentSaveFileName ?? "unsaved";
        private static int StableHash(string value)
        {
            unchecked
            {
                int hash = 17;
                foreach (char c in value ?? string.Empty) hash = hash * 31 + c;
                return hash == int.MinValue ? 0 : hash;
            }
        }

        private static void WriteEffectiveAudit()
        {
            try
            {
                string path = Y4NGZCompanyPaths.LocalDataFile("quota-progression-effective.tsv");
                var lines = new List<string>
                {
                    "quota\tenabled\tdialogue\tmedia\tcontracts\tupgrades\tconstellations\tsuits\tstore_items\ttokens_per_player\tgroup_credits\tship_fuel"
                };
                foreach (QuotaMilestoneConfig milestone in Milestones.Values.OrderBy(m => m.Quota))
                {
                    string dialogueSource = !string.IsNullOrWhiteSpace(milestone.DialogueFile.Value)
                        ? "file:" + milestone.DialogueFile.Value
                        : (!string.IsNullOrWhiteSpace(milestone.Dialogue.Value) ? "inline" : "built-in");
                    lines.Add(string.Join("\t", new[]
                    {
                        milestone.Quota.ToString(),
                        milestone.Enable.Value.ToString(),
                        EscapeAudit(dialogueSource),
                        EscapeAudit(milestone.MediaFile.Value),
                        EscapeAudit(string.Join(",", milestone.Contracts)),
                        EscapeAudit(string.Join(",", milestone.Upgrades)),
                        EscapeAudit(string.Join(",", milestone.Constellations)),
                        EscapeAudit(string.Join(",", milestone.Suits)),
                        EscapeAudit(string.Join(",", milestone.StoreItems)),
                        milestone.GrantTokensPerPlayer.Value.ToString(),
                        milestone.GrantGroupCredits.Value.ToString(),
                        milestone.GrantShipFuel.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    }));
                }
                // Shared takeover keys are not per-quota, so they follow the
                // milestone table as a second two-column block.
                lines.Add(string.Empty);
                lines.Add("shared_key\tvalue");
                lines.Add("DefaultMediaFile\t" + EscapeAudit(_defaultMediaFile?.Value));
                lines.Add("MumbleAudioFiles\t" + EscapeAudit(_mumbleAudioFiles?.Value));
                lines.Add("AlarmAudioFile\t" + EscapeAudit(_alarmAudioFile?.Value));
                File.WriteAllLines(path, lines);
                _log?.LogInfo($"Quota progression effective audit written to '{path}' ({Milestones.Count} milestones).");
            }
            catch (Exception ex) { _log?.LogWarning($"Quota progression effective audit failed: {ex.Message}"); }
        }

        private static string EscapeAudit(string value) => (value ?? string.Empty).Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n");

        private static string TruncateFixed(string value, int maxChars)
        {
            value = value ?? string.Empty;
            return value.Length <= maxChars ? value : value.Substring(0, maxChars);
        }

        private static int GetRandomizedIndex(int count, int quota, string salt)
        {
            if (count <= 1) return 0;
            if (_randomizeWithoutReplacement?.Value != true)
                return Math.Abs(StableHash(CurrentSaveName() + ":" + salt + ":" + quota)) % count;

            var order = Enumerable.Range(0, count).ToArray();
            var random = new System.Random(Math.Abs(StableHash(CurrentSaveName() + ":" + salt)));
            for (int i = order.Length - 1; i > 0; i--)
            {
                int swap = random.Next(0, i + 1);
                int value = order[i];
                order[i] = order[swap];
                order[swap] = value;
            }
            return order[Math.Max(0, quota - 1) % count];
        }

        private static string ComputeSha256(string path)
        {
            try
            {
                using (SHA256 sha = SHA256.Create())
                using (FileStream stream = File.OpenRead(path))
                    return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty).ToLowerInvariant();
            }
            catch { return string.Empty; }
        }
    }
}
