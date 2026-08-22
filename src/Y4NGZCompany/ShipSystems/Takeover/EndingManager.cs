using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using TMPro;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Takeover
{
    internal sealed class EndingManager : MonoBehaviour
    {
        private const string ArmedSaveKey = "Y4NGZ_FinalEndingArmed";
        private const string MSG_SPEECH = "LGUMonitorTakeover.EndingSpeech";
        private const string MSG_TIMER = "LGUMonitorTakeover.EndingTimer";
        private const string MSG_SUCCESS = "LGUMonitorTakeover.EndingSuccess";
        private const string MSG_FAIL = "LGUMonitorTakeover.EndingFail";
        private const string MSG_SOFT_RESET = "LGUMonitorTakeover.EndingSoftReset";
        private const string StadiumJumbotronToken = "Y4NGZ_JUMBOTRON_SCREEN";
        private const string ObsoleteQuadboxToken = "Quadbox_Screen_";

        private enum EndingState
        {
            Idle,
            OrbitTakeover,
            Routing,
            WaitingForLanding,
            WaitingForCrewExit,
            Speech,
            Survival,
            Victory,
            Failure,
            Resetting
        }

        internal static EndingManager Instance { get; private set; }

        private EndingState _state = EndingState.Idle;
        private bool _routeLocked;
        private bool _autoRouting;
        private bool _messagesRegistered;
        private NetworkManager _registeredNetworkManager;
        private int _targetLevelIndex = -1;
        private int _nextMessageSeq = 1;
        private int _lastSpeechSeq = -1;
        private int _lastTimerSeq = -1;
        private int _lastSuccessSeq = -1;
        private int _lastFailSeq = -1;
        private int _lastResetSeq = -1;
        private Coroutine _hostRoutine;
        private Coroutine _screenRoutine;
        private Coroutine _timerRoutine;
        private float _survivalTimeRemaining;
        private float _spawnAccumulator;
        private bool _loggedStadiumSpawnSuppression;

        private readonly List<(MeshRenderer renderer, Texture[] main, Texture[] baseColor, Texture[] emissive, Color[] emissiveColor)> _savedRenderers
            = new List<(MeshRenderer, Texture[], Texture[], Texture[], Color[])>();
        private readonly List<(RawImage image, Texture original)> _savedRawImages
            = new List<(RawImage, Texture)>();

        private RenderTexture _screenTexture;
        private VideoPlayer _screenVideoPlayer;
        private AudioSource _speechSource;
        private GameObject _timerCanvas;
        private TextMeshProUGUI _timerText;
        private GameObject _fadeCanvas;

        internal static void EnsureInstance()
        {
            if (Instance != null) return;
            var go = new GameObject("Y4NGZ_EndingManager");
            go.AddComponent<EndingManager>();
        }

        internal static bool RouteLocked => Instance != null && Instance._routeLocked;
        internal static bool IsAutoRouting => Instance != null && Instance._autoRouting;
        internal static bool IsSequenceBusy => Instance != null &&
            (Instance._routeLocked || Instance._state != EndingState.Idle);

        internal static bool TryArmFromQuotaSync(string source)
        {
            if (!TakeoverBootstrap.CfgFinalEndingEnabled.Value) return false;

            try
            {
                var tod = TimeOfDay.Instance;
                int fulfilled = tod != null ? tod.timesFulfilledQuota : -1;
                int triggerQuota = Mathf.Max(1, TakeoverBootstrap.CfgFinalEndingQuota.Value);

                if (fulfilled < triggerQuota) return false;

                // #416: the finale moon is no longer shipped. Arming without it would lock
                // the route to a destination that does not exist, so decline quietly here
                // rather than fail somewhere further down the sequence.
                if (!FinaleRoutePolicy.IsFinaleTargetAvailable()) return false;

                TakeoverBootstrap.FinalEndingPending = true;
                TakeoverBootstrap.QuotaJustCompleted = false;
                TakeoverBootstrap.MaskManPending = false;
                EnsureInstance();
                Instance?._routeLocked = true;
                SaveArmedFlag(true);

                TakeoverBootstrap.Log.LogInfo(
                    $"[EndingManager] Final ending armed from {source}: timesFulfilledQuota={fulfilled}, trigger={triggerQuota}.");
                return true;
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[EndingManager] TryArmFromQuotaSync failed: {ex.Message}");
                return false;
            }
        }

        internal static bool IsSaveArmed()
        {
            try
            {
                var saveName = GameNetworkManager.Instance?.currentSaveFileName;
                return !string.IsNullOrEmpty(saveName)
                    && ES3.Load<bool>(ArmedSaveKey, saveName, defaultValue: false);
            }
            catch
            {
                return false;
            }
        }

        internal static void SaveArmedFlag(bool value)
        {
            try
            {
                var saveName = GameNetworkManager.Instance?.currentSaveFileName;
                if (!string.IsNullOrEmpty(saveName))
                    ES3.Save<bool>(ArmedSaveKey, value, saveName);
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[EndingManager] Failed to save armed flag: {ex.Message}");
            }
        }

        internal static void ClearSaveFlagsForCurrentSave()
        {
            TakeoverBootstrap.FinalEndingPending = false;
            if (Instance != null)
                Instance.ResetLocalState();
            SaveArmedFlag(false);
        }

        internal static bool ShouldBlockRouteAttempt(int requestedLevelIndex)
        {
            return FinaleRoutePolicy.ShouldBlockRouteAttempt(requestedLevelIndex);
        }

        internal static bool ShouldBlockShipStart()
        {
            if (!RouteLocked || Instance == null) return false;

            var sor = StartOfRound.Instance;
            if (sor == null) return false;

            int target = Instance.ResolveTargetLevelIndex();
            if (target < 0) return false;

            if (Instance._state == EndingState.Speech ||
                Instance._state == EndingState.Survival ||
                Instance._state == EndingState.Victory ||
                Instance._state == EndingState.Failure ||
                Instance._state == EndingState.Resetting)
            {
                return true;
            }

            return sor.inShipPhase && (sor.currentLevelID != target || sor.travellingToNewLevel);
        }

        internal static bool ShouldBlockShipDeparture()
        {
            if (!RouteLocked || Instance == null) return false;
            return Instance._state == EndingState.WaitingForCrewExit
                || Instance._state == EndingState.Speech
                || Instance._state == EndingState.Survival
                || Instance._state == EndingState.Victory
                || Instance._state == EndingState.Resetting;
        }

        internal static void ShowRouteLockedMessage(int requestedLevelIndex)
        {
            try
            {
                string requested = GetLevelName(requestedLevelIndex);
                HUDManager.Instance?.DisplayTip(
                    FinaleRoutePolicy.IsFinaleActive ? "AUTOPILOT LOCKED" : "ROUTE UNAVAILABLE",
                    FinaleRoutePolicy.GetRouteDenialText(requestedLevelIndex),
                    isWarning: true);
                TakeoverBootstrap.Log.LogInfo(
                    $"[EndingManager] Blocked route to {requested}: {FinaleRoutePolicy.GetRouteDenialText(requestedLevelIndex)}");
            }
            catch { }
        }

        internal void BeginFinalOrbitSequence(bool skipOrbitDelay = false)
        {
            if (!TakeoverBootstrap.CfgFinalEndingEnabled.Value) return;
            if (_state != EndingState.Idle && _state != EndingState.WaitingForLanding) return;
            // #416: never lock the route when the finale moon is absent. See IsFinaleTargetAvailable.
            if (!FinaleRoutePolicy.IsFinaleTargetAvailable()) return;

            _routeLocked = true;
            _state = EndingState.OrbitTakeover;
            _targetLevelIndex = ResolveTargetLevelIndex();
            SaveArmedFlag(true);

            if (_hostRoutine != null) StopCoroutine(_hostRoutine);
            _hostRoutine = StartCoroutine(FinalOrbitRoutine(skipOrbitDelay));
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            FinaleRoutePolicy.InitializeDawnFilter();
#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
            QuotaTakeoverDebugController.EnsureAttached(gameObject);
#endif
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                UnregisterMessages();
                RestoreCustomScreens();
                DestroyTimerHud();
                Instance = null;
            }
        }

        private void Update()
        {
            TryRegisterMessages();

            if (_routeLocked && _state == EndingState.Routing)
            {
                var sor = StartOfRound.Instance;
                if (sor != null && sor.inShipPhase && !sor.travellingToNewLevel && sor.currentLevelID == _targetLevelIndex)
                {
                    _state = EndingState.WaitingForLanding;
                    TakeoverBootstrap.Log.LogInfo("[EndingManager] Final moon route arrived; waiting for landing.");
                }
            }

            if (_routeLocked && _state == EndingState.WaitingForLanding)
            {
                var sor = StartOfRound.Instance;
                if (sor != null && sor.shipHasLanded && !sor.inShipPhase && sor.currentLevelID == _targetLevelIndex)
                {
                    _state = EndingState.WaitingForCrewExit;
                    TakeoverBootstrap.Log.LogInfo("[EndingManager] Final moon landed; waiting for all living players to leave the ship.");
                }
            }

            if (_routeLocked && _state == EndingState.WaitingForCrewExit && IsServer())
            {
                if (AllActivePlayersDead())
                {
                    TriggerFailureReset();
                    return;
                }

                if (AllLivingPlayersOutsideShip())
                    BeginSpeechFromHost();
            }

            if (_state == EndingState.Survival && IsServer())
            {
                if (AllActivePlayersDead())
                {
                    TriggerFailureReset();
                    return;
                }

                _spawnAccumulator += Time.deltaTime;
                if (_spawnAccumulator >= Mathf.Max(1f, TakeoverBootstrap.CfgFinalEnemySpawnInterval.Value))
                {
                    _spawnAccumulator = 0f;
                    if (IsCurrentStadiumLevel())
                    {
                        if (!_loggedStadiumSpawnSuppression)
                        {
                            _loggedStadiumSpawnSuppression = true;
                            TakeoverBootstrap.Log.LogInfo(
                                "[EndingManager] Stadium survival enemy bursts are suppressed until the separate endgame boss phase is implemented.");
                        }
                    }
                    else
                    {
                        SpawnSurvivalBurst();
                    }
                }
            }
        }

        private IEnumerator FinalOrbitRoutine(bool skipOrbitDelay)
        {
            TakeoverManager.EnsureInstance();

            bool takeoverFinished = false;
            if (TakeoverManager.Instance != null)
            {
                TakeoverManager.Instance.BeginFinalOrbitTakeover(
                    () => takeoverFinished = true,
                    skipOrbitDelay);
                float timeout = (skipOrbitDelay ? 0f : TakeoverBootstrap.CfgOrbitDelay.Value)
                    + TakeoverBootstrap.CfgTakeoverDuration.Value + 8f;
                float elapsed = 0f;
                while (!takeoverFinished && elapsed < timeout)
                {
                    elapsed += Time.deltaTime;
                    yield return null;
                }
            }
            else if (!skipOrbitDelay)
            {
                yield return new WaitForSeconds(TakeoverBootstrap.CfgOrbitDelay.Value);
            }

            _state = EndingState.Routing;

            if (IsServer())
                RouteToFinalMoon();

            _hostRoutine = null;
        }

        private void RouteToFinalMoon()
        {
            var sor = StartOfRound.Instance;
            if (sor == null) return;

            _targetLevelIndex = ResolveTargetLevelIndex();
            if (_targetLevelIndex < 0)
            {
                // Info, not error: since #416 a missing finale moon is the normal install
                // shape, not a fault. The arming gates should have stopped this already.
                TakeoverBootstrap.Log.LogInfo("[EndingManager] Could not resolve final ending moon. Route lock released to avoid trapping the save.");
                ResetLocalState();
                return;
            }

            if (sor.currentLevelID == _targetLevelIndex && !sor.travellingToNewLevel)
            {
                TakeoverBootstrap.Log.LogInfo($"[EndingManager] Already orbiting final moon {GetLevelName(_targetLevelIndex)}.");
                _state = EndingState.WaitingForLanding;
                return;
            }

            var terminal = FindObjectOfType<Terminal>();
            int credits = terminal != null ? terminal.groupCredits : 0;

            TakeoverBootstrap.Log.LogInfo($"[EndingManager] Auto-routing ship to final moon {GetLevelName(_targetLevelIndex)} ({_targetLevelIndex}).");
            _autoRouting = true;
            try
            {
                sor.ChangeLevelServerRpc(_targetLevelIndex, credits);
            }
            finally
            {
                _autoRouting = false;
            }
        }

        private bool IsCurrentStadiumLevel()
        {
            if (IsStadiumSceneLoaded())
                return true;

            var sor = StartOfRound.Instance;
            var levels = sor?.levels;
            int current = sor != null ? sor.currentLevelID : -1;
            return levels != null
                && current >= 0
                && current < levels.Length
                && FinaleRoutePolicy.IsStadiumLevel(levels[current]);
        }

        private static bool IsStadiumSceneLoaded()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (FinaleRoutePolicy.IsStadiumScene(scene))
                    return true;
            }

            return false;
        }

        private void BeginSpeechFromHost()
        {
            if (_state == EndingState.Speech) return;

            CloseAndLockDoorsLocal();

            float speechSeconds = GetFinalSpeechDuration();
            int seq = NextSeq();
            HandleSpeech(seq, speechSeconds);
            SendSpeech(seq, speechSeconds);

            if (_hostRoutine != null) StopCoroutine(_hostRoutine);
            _hostRoutine = StartCoroutine(HostSpeechThenSurvival(speechSeconds));
        }

        private IEnumerator HostSpeechThenSurvival(float speechSeconds)
        {
            float elapsed = 0f;
            while (elapsed < speechSeconds)
            {
                if (AllActivePlayersDead())
                {
                    TriggerFailureReset();
                    yield break;
                }
                elapsed += Time.deltaTime;
                yield return null;
            }

            float duration = Mathf.Max(10f, TakeoverBootstrap.CfgFinalSurvivalDuration.Value);
            int seq = NextSeq();
            HandleTimer(seq, duration);
            SendTimer(seq, duration);

            elapsed = 0f;
            while (elapsed < duration)
            {
                if (AllActivePlayersDead())
                {
                    TriggerFailureReset();
                    yield break;
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            TriggerVictory();
        }

        private void TriggerVictory()
        {
            if (_state == EndingState.Victory || _state == EndingState.Resetting) return;

            _state = EndingState.Victory;
            int seq = NextSeq();
            HandleSuccess(seq);
            SendSuccess(seq);
        }

        private void TriggerFailureReset()
        {
            if (_state == EndingState.Failure || _state == EndingState.Resetting) return;
            _state = EndingState.Failure;

            int seq = NextSeq();
            HandleFail(seq);
            SendFail(seq);

            if (!IsServer()) return;

            SaveArmedFlag(false);
            var sor = StartOfRound.Instance;
            if (sor != null)
            {
                TakeoverBootstrap.Log.LogInfo("[EndingManager] All players died during ending survival; firing normal quota-failure reset.");
                sor.FirePlayersAfterDeadlineClientRpc(BuildEndStats(), abridgedVersion: false);
            }
        }

        private void HandleSpeech(int seq, float seconds)
        {
            if (_lastSpeechSeq == seq) return;
            _lastSpeechSeq = seq;
            _state = EndingState.Speech;
            _routeLocked = true;
            CloseAndLockDoorsLocal();
            StartScreenBroadcast(
                TakeoverBootstrap.FinalSpeechVideoClip ?? TakeoverBootstrap.TakeoverVideoClip,
                TakeoverBootstrap.FinalSpeechAudioClip,
                seconds,
                "Y4NGZ FINAL BROADCAST");
        }

        private void HandleTimer(int seq, float seconds)
        {
            if (_lastTimerSeq == seq) return;
            _lastTimerSeq = seq;
            _state = EndingState.Survival;
            _routeLocked = true;
            _spawnAccumulator = TakeoverBootstrap.CfgFinalEnemySpawnInterval.Value;
            _loggedStadiumSpawnSuppression = false;
            RestoreCustomScreens();
            StartTimerHud(seconds);
            HUDManager.Instance?.DisplayTip("SURVIVE", "The ship is sealed. Hold out until the timer ends.", isWarning: true);
        }

        private void HandleSuccess(int seq)
        {
            if (_lastSuccessSeq == seq) return;
            _lastSuccessSeq = seq;
            _state = EndingState.Victory;
            DestroyTimerHud();
            RestoreCustomScreens();
            OpenAndUnlockDoorsLocal();
            HUDManager.Instance?.DisplayTip("SURVIVED", "The ship doors have reopened.", isWarning: false);

            if (_hostRoutine != null) StopCoroutine(_hostRoutine);
            _hostRoutine = StartCoroutine(VictoryCongratulationsThenReset());
        }

        private void HandleFail(int seq)
        {
            if (_lastFailSeq == seq) return;
            _lastFailSeq = seq;
            _state = EndingState.Failure;
            _routeLocked = false;
            DestroyTimerHud();
            RestoreCustomScreens();
        }

        private IEnumerator VictoryCongratulationsThenReset()
        {
            AudioClip audio = TakeoverBootstrap.MaskManCongratsAudioClip ?? TakeoverBootstrap.MaskManAudioClip;
            VideoClip video = TakeoverBootstrap.MaskManCongratsVideoClip ?? TakeoverBootstrap.MaskManVideoClip ?? TakeoverBootstrap.TakeoverVideoClip;
            float duration = audio != null
                ? Mathf.Max(1f, audio.length + TakeoverBootstrap.CfgMaskManTailBuffer.Value)
                : Mathf.Max(1f, TakeoverBootstrap.CfgMaskManCongratsFallbackDuration.Value);

            StartScreenBroadcast(video, audio, duration, "MASKED MAN");
            yield return new WaitForSeconds(duration);
            RestoreCustomScreens();

            if (IsServer())
            {
                int seq = NextSeq();
                int[] stats = BuildEndStats();
                HandleSoftReset(seq, stats);
                SendSoftReset(seq, stats);
            }

            _hostRoutine = null;
        }

        private void HandleSoftReset(int seq, int[] stats)
        {
            if (_lastResetSeq == seq) return;
            _lastResetSeq = seq;
            _state = EndingState.Resetting;
            _routeLocked = false;
            TakeoverBootstrap.FinalEndingPending = false;
            SaveArmedFlag(false);
            DestroyTimerHud();
            RestoreCustomScreens();
            StartCoroutine(SoftResetNoEjection(stats));
        }

        private IEnumerator SoftResetNoEjection(int[] stats)
        {
            FadeToBlack();
            yield return new WaitForSeconds(1.2f);

            if (stats != null && stats.Length >= 4 && HUDManager.Instance != null)
            {
                HUDManager.Instance.EndOfRunStatsText.text =
                    $"Days on the job: {stats[0]}\n" +
                    $"Scrap value collected: {stats[1]}\n" +
                    $"Deaths: {stats[2]}\n" +
                    $"Steps taken: {stats[3]}";
                HUDManager.Instance.ShowPlayersFiredScreen(show: true);
            }

            var sor = StartOfRound.Instance;
            if (IsServer())
                GameNetworkManager.Instance?.ResetSavedGameValues();

            if (sor != null)
            {
                try { sor.ResetShip(); } catch (Exception ex) { TakeoverBootstrap.Log.LogWarning($"[EndingManager] ResetShip failed: {ex.Message}"); }
            }

            var terminal = FindObjectOfType<Terminal>();
            if (terminal != null)
            {
                try { terminal.ClearBoughtItems(); } catch { }
                try { terminal.SetItemSales(); } catch { }
            }

            yield return new WaitForSeconds(4f);

            if (IsServer() && sor != null)
                sor.EndPlayersFiredSequenceClientRpc();

            yield return new WaitForSeconds(2.5f);
            FadeFromBlackAndDestroy();
            ResetLocalState();
        }

        private void StartScreenBroadcast(VideoClip video, AudioClip audio, float duration, string label)
        {
            if (_screenRoutine != null)
                StopCoroutine(_screenRoutine);
            _screenRoutine = StartCoroutine(ScreenBroadcastRoutine(video, audio, duration, label));
        }

        private IEnumerator ScreenBroadcastRoutine(VideoClip video, AudioClip audio, float duration, string label)
        {
            RestoreCustomScreens();

            Texture texture = null;
            if (video != null)
            {
                _screenTexture = new RenderTexture(1920, 1080, 0, RenderTextureFormat.ARGB32);
                _screenTexture.Create();
                _screenVideoPlayer = gameObject.AddComponent<VideoPlayer>();
                _screenVideoPlayer.clip = video;
                _screenVideoPlayer.renderMode = VideoRenderMode.RenderTexture;
                _screenVideoPlayer.targetTexture = _screenTexture;
                _screenVideoPlayer.audioOutputMode = VideoAudioOutputMode.None;
                _screenVideoPlayer.isLooping = true;
                _screenVideoPlayer.playOnAwake = false;
                _screenVideoPlayer.Prepare();

                float prep = 0f;
                while (!_screenVideoPlayer.isPrepared && prep < 4f)
                {
                    prep += Time.deltaTime;
                    yield return null;
                }
                _screenVideoPlayer.Play();
                yield return new WaitForEndOfFrame();
                texture = _screenTexture;
            }
            else
            {
                texture = CreateSolidTexture(Color.black);
            }

            OverrideCustomMonitors(texture);
            PlayBroadcastAudio(audio);

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }

            TakeoverBootstrap.Log.LogInfo($"[EndingManager] Finished screen broadcast: {label}");
            _screenRoutine = null;
        }

        private void OverrideCustomMonitors(Texture texture)
        {
            string[] tokens = GetMonitorTokens();
            if (tokens.Length == 0 || texture == null) return;

            foreach (var renderer in Resources.FindObjectsOfTypeAll<MeshRenderer>())
            {
                if (renderer == null || renderer.gameObject == null) continue;
                if (!renderer.gameObject.scene.IsValid()) continue;
                string path = GetPath(renderer.transform);
                if (!MatchesAnyToken(path, tokens)) continue;

                try
                {
                    if (string.Equals(renderer.gameObject.name, StadiumJumbotronToken, StringComparison.OrdinalIgnoreCase)
                        && (renderer.sharedMaterials == null || renderer.sharedMaterials.Length != 1))
                    {
                        TakeoverBootstrap.Log.LogError(
                            $"[EndingManager] Refused jumbotron override '{path}': {StadiumJumbotronToken} must have exactly one material slot.");
                        continue;
                    }

                    var mats = renderer.materials;
                    if (mats == null || mats.Length == 0) continue;

                    var main = new Texture[mats.Length];
                    var baseColor = new Texture[mats.Length];
                    var emissive = new Texture[mats.Length];
                    var emissiveColor = new Color[mats.Length];

                    for (int i = 0; i < mats.Length; i++)
                    {
                        var mat = mats[i];
                        if (mat == null) continue;
                        main[i] = mat.mainTexture;
                        if (mat.HasProperty("_BaseColorMap")) baseColor[i] = mat.GetTexture("_BaseColorMap");
                        if (mat.HasProperty("_EmissiveColorMap")) emissive[i] = mat.GetTexture("_EmissiveColorMap");
                        if (mat.HasProperty("_EmissiveColor")) emissiveColor[i] = mat.GetColor("_EmissiveColor");

                        mat.mainTexture = texture;
                        if (mat.HasProperty("_BaseColorMap")) mat.SetTexture("_BaseColorMap", texture);
                        if (mat.HasProperty("_EmissiveColorMap")) mat.SetTexture("_EmissiveColorMap", texture);
                        if (mat.HasProperty("_EmissiveColor")) mat.SetColor("_EmissiveColor", Color.white);
                        mat.EnableKeyword("_EMISSION");
                    }

                    _savedRenderers.Add((renderer, main, baseColor, emissive, emissiveColor));
                }
                catch (Exception ex)
                {
                    TakeoverBootstrap.Log.LogWarning($"[EndingManager] Failed monitor override '{path}': {ex.Message}");
                }
            }

            foreach (var image in Resources.FindObjectsOfTypeAll<RawImage>())
            {
                if (image == null || image.gameObject == null) continue;
                if (!image.gameObject.scene.IsValid()) continue;
                string path = GetPath(image.transform);
                if (!MatchesAnyToken(path, tokens)) continue;

                _savedRawImages.Add((image, image.texture));
                image.texture = texture;
                image.enabled = true;
            }

            TakeoverBootstrap.Log.LogInfo(
                $"[EndingManager] Custom monitor override targets: renderers={_savedRenderers.Count}, rawImages={_savedRawImages.Count}.");
        }

        private void RestoreCustomScreens()
        {
            if (_screenRoutine != null)
            {
                StopCoroutine(_screenRoutine);
                _screenRoutine = null;
            }

            foreach (var saved in _savedRenderers)
            {
                try
                {
                    if (saved.renderer == null) continue;
                    var mats = saved.renderer.materials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var mat = mats[i];
                        if (mat == null) continue;
                        if (i < saved.main.Length) mat.mainTexture = saved.main[i];
                        if (mat.HasProperty("_BaseColorMap") && i < saved.baseColor.Length) mat.SetTexture("_BaseColorMap", saved.baseColor[i]);
                        if (mat.HasProperty("_EmissiveColorMap") && i < saved.emissive.Length) mat.SetTexture("_EmissiveColorMap", saved.emissive[i]);
                        if (mat.HasProperty("_EmissiveColor") && i < saved.emissiveColor.Length) mat.SetColor("_EmissiveColor", saved.emissiveColor[i]);
                    }
                }
                catch { }
            }
            _savedRenderers.Clear();

            foreach (var saved in _savedRawImages)
            {
                try { if (saved.image != null) saved.image.texture = saved.original; }
                catch { }
            }
            _savedRawImages.Clear();

            if (_speechSource != null)
            {
                Destroy(_speechSource.gameObject);
                _speechSource = null;
            }

            if (_screenVideoPlayer != null)
            {
                Destroy(_screenVideoPlayer);
                _screenVideoPlayer = null;
            }

            if (_screenTexture != null)
            {
                _screenTexture.Release();
                Destroy(_screenTexture);
                _screenTexture = null;
            }
        }

        private void PlayBroadcastAudio(AudioClip audio)
        {
            if (audio == null) return;

            var go = new GameObject("Y4NGZ_EndingBroadcastAudio");
            DontDestroyOnLoad(go);
            var sor = StartOfRound.Instance;
            if (sor?.speakerAudioSource != null)
                go.transform.position = sor.speakerAudioSource.transform.position;
            else if (sor != null)
                go.transform.position = sor.transform.position;

            _speechSource = go.AddComponent<AudioSource>();
            _speechSource.spatialBlend = 0f;
            _speechSource.volume = 1f;
            _speechSource.loop = false;
            _speechSource.playOnAwake = false;
            _speechSource.PlayOneShot(audio);
        }

        private void StartTimerHud(float seconds)
        {
            DestroyTimerHud();
            _survivalTimeRemaining = seconds;

            _timerCanvas = new GameObject("Y4NGZ_EndingTimerCanvas");
            DontDestroyOnLoad(_timerCanvas);
            var canvas = _timerCanvas.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 12000;

            var scaler = _timerCanvas.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            var textGO = new GameObject("TimerText");
            textGO.transform.SetParent(_timerCanvas.transform, false);
            _timerText = textGO.AddComponent<TextMeshProUGUI>();
            _timerText.alignment = TextAlignmentOptions.Center;
            _timerText.fontSize = 40f;
            _timerText.color = new Color(0.67f, 1f, 0.72f, 1f);
            _timerText.text = FormatTimer(seconds);
            TryAssignFont(_timerText);

            var rect = _timerText.rectTransform;
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -54f);
            rect.sizeDelta = new Vector2(420f, 70f);

            _timerRoutine = StartCoroutine(TimerHudRoutine(seconds));
        }

        private IEnumerator TimerHudRoutine(float seconds)
        {
            _survivalTimeRemaining = seconds;
            while (_survivalTimeRemaining > 0f && _timerText != null)
            {
                _timerText.text = FormatTimer(_survivalTimeRemaining);
                _survivalTimeRemaining -= Time.deltaTime;
                yield return null;
            }
            if (_timerText != null)
                _timerText.text = "SURVIVED";
        }

        private void DestroyTimerHud()
        {
            if (_timerRoutine != null)
            {
                StopCoroutine(_timerRoutine);
                _timerRoutine = null;
            }
            if (_timerCanvas != null)
            {
                Destroy(_timerCanvas);
                _timerCanvas = null;
                _timerText = null;
            }
        }

        private void SpawnSurvivalBurst()
        {
            var rm = RoundManager.Instance;
            if (rm == null || !rm.IsServer) return;
            if (ActiveEnemyCount(rm) >= TakeoverBootstrap.CfgFinalMaxSpawnedEnemies.Value) return;

            int burst = Mathf.Max(1, TakeoverBootstrap.CfgFinalEnemyBurstCount.Value);
            for (int i = 0; i < burst; i++)
            {
                if (UnityEngine.Random.value < 0.65f)
                {
                    if (!TrySpawnInside(rm))
                        TrySpawnOutside(rm);
                }
                else
                {
                    if (!TrySpawnOutside(rm))
                        TrySpawnInside(rm);
                }
            }
        }

        private static bool TrySpawnInside(RoundManager rm)
        {
            if (rm.currentLevel == null || rm.currentLevel.Enemies == null || rm.currentLevel.Enemies.Count == 0)
                return false;

            EnemyType enemy = PickEnemy(rm.currentLevel.Enemies);
            if (enemy == null) return false;

            try { rm.RefreshEnemyVents(); } catch { }

            Vector3 position = Vector3.zero;
            float yRot = 0f;
            bool hasPosition = false;

            if (rm.allEnemyVents != null && rm.allEnemyVents.Length > 0)
            {
                var vent = rm.allEnemyVents[UnityEngine.Random.Range(0, rm.allEnemyVents.Length)];
                if (vent != null && vent.floorNode != null)
                {
                    position = vent.floorNode.position;
                    yRot = vent.floorNode.eulerAngles.y;
                    hasPosition = true;
                    try { vent.OpenVentClientRpc(); } catch { }
                }
            }

            if (!hasPosition)
            {
                if (rm.insideAINodes == null || rm.insideAINodes.Length == 0)
                    rm.insideAINodes = GameObject.FindGameObjectsWithTag("AINode");
                if (rm.insideAINodes == null || rm.insideAINodes.Length == 0)
                    return false;
                var node = rm.insideAINodes[UnityEngine.Random.Range(0, rm.insideAINodes.Length)];
                position = rm.GetRandomNavMeshPositionInBoxPredictable(node.transform.position, 8f, default(NavMeshHit), new System.Random(UnityEngine.Random.Range(0, int.MaxValue)), rm.GetLayermaskForEnemySizeLimit(enemy));
                yRot = UnityEngine.Random.Range(0f, 360f);
            }

            SpawnEnemy(rm, enemy, position, yRot);
            return true;
        }

        private static bool TrySpawnOutside(RoundManager rm)
        {
            if (rm.currentLevel == null || rm.currentLevel.OutsideEnemies == null || rm.currentLevel.OutsideEnemies.Count == 0)
                return false;

            EnemyType enemy = PickEnemy(rm.currentLevel.OutsideEnemies);
            if (enemy == null) return false;

            if (rm.outsideAINodes == null || rm.outsideAINodes.Length == 0)
                rm.outsideAINodes = GameObject.FindGameObjectsWithTag("OutsideAINode");
            var nodes = rm.outsideAINodes;
            if (nodes == null || nodes.Length == 0)
                return false;

            var random = new System.Random(UnityEngine.Random.Range(0, int.MaxValue));
            var node = nodes[random.Next(0, nodes.Length)];
            Vector3 position = rm.GetRandomNavMeshPositionInBoxPredictable(
                node.transform.position,
                12f,
                default(NavMeshHit),
                random,
                rm.GetLayermaskForEnemySizeLimit(enemy));
            SpawnEnemy(rm, enemy, position, UnityEngine.Random.Range(0f, 360f));
            return true;
        }

        private static void SpawnEnemy(RoundManager rm, EnemyType enemy, Vector3 position, float yRot)
        {
            try
            {
                rm.SpawnEnemyGameObject(position, yRot, -1, enemy);
                enemy.numberSpawned++;
                TakeoverBootstrap.Log.LogInfo($"[EndingManager] Spawned survival enemy: {enemy.enemyName}");
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[EndingManager] Survival enemy spawn failed: {ex.Message}");
            }
        }

        private static EnemyType PickEnemy(List<SpawnableEnemyWithRarity> enemies)
        {
            var candidates = enemies
                .Where(e => e?.enemyType != null && e.enemyType.enemyPrefab != null && !e.enemyType.spawningDisabled)
                .ToList();
            if (candidates.Count == 0) return null;

            int total = 0;
            foreach (var candidate in candidates)
                total += Mathf.Max(1, candidate.rarity);

            int roll = UnityEngine.Random.Range(0, total);
            foreach (var candidate in candidates)
            {
                roll -= Mathf.Max(1, candidate.rarity);
                if (roll < 0) return candidate.enemyType;
            }
            return candidates[candidates.Count - 1].enemyType;
        }

        private static int ActiveEnemyCount(RoundManager rm)
        {
            int count = 0;
            foreach (var enemy in rm.SpawnedEnemies)
            {
                if (enemy != null && !enemy.isEnemyDead)
                    count++;
            }
            return count;
        }

        private bool AllLivingPlayersOutsideShip()
        {
            var sor = StartOfRound.Instance;
            if (sor?.allPlayerScripts == null) return false;

            int livingActive = 0;
            foreach (var player in sor.allPlayerScripts)
            {
                if (!IsActivePlayer(player) || player.isPlayerDead) continue;
                livingActive++;
                if (player.isInHangarShipRoom || player.isInElevator)
                    return false;
            }
            return livingActive > 0;
        }

        private bool AllActivePlayersDead()
        {
            var sor = StartOfRound.Instance;
            if (sor?.allPlayerScripts == null) return false;

            int active = 0;
            foreach (var player in sor.allPlayerScripts)
            {
                if (!IsActivePlayer(player)) continue;
                active++;
                if (!player.isPlayerDead)
                    return false;
            }
            return active > 0;
        }

        private static bool IsActivePlayer(PlayerControllerB player)
        {
            return player != null
                && !player.disconnectedMidGame
                && (player.isPlayerControlled || player.isPlayerDead);
        }

        private void CloseAndLockDoorsLocal()
        {
            var sor = StartOfRound.Instance;
            try
            {
                var door = FindObjectOfType<HangarShipDoor>();
                if (door != null)
                {
                    door.overheated = false;
                    door.doorPower = 1f;
                    door.SetDoorButtonsEnabled(false);
                    if (door.triggerScript != null)
                        door.triggerScript.interactable = false;
                    door.PlayDoorAnimation(closed: true);
                }
                if (sor != null)
                {
                    sor.shipDoorsEnabled = false;
                    sor.shipDoorsAnimator.SetBool("Closed", true);
                    sor.SetShipDoorsClosed(closed: true);
                }
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[EndingManager] CloseAndLockDoorsLocal failed: {ex.Message}");
            }
        }

        private void OpenAndUnlockDoorsLocal()
        {
            var sor = StartOfRound.Instance;
            try
            {
                var door = FindObjectOfType<HangarShipDoor>();
                if (door != null)
                {
                    door.overheated = false;
                    door.doorPower = 1f;
                    door.SetDoorButtonsEnabled(true);
                    if (door.triggerScript != null)
                        door.triggerScript.interactable = true;
                    door.PlayDoorAnimation(closed: false);
                }
                if (sor != null)
                {
                    sor.shipDoorsEnabled = true;
                    sor.shipDoorsAnimator.SetBool("Closed", false);
                    sor.SetShipDoorsClosed(closed: false);
                }
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[EndingManager] OpenAndUnlockDoorsLocal failed: {ex.Message}");
            }
        }

        private int ResolveTargetLevelIndex()
        {
            return FinaleRoutePolicy.ResolveTargetLevelIndex();
        }

        private static string Normalize(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var chars = value.ToLowerInvariant()
                .Where(c => char.IsLetterOrDigit(c))
                .ToArray();
            return new string(chars);
        }

        private static string GetLevelName(int levelIndex)
        {
            var levels = StartOfRound.Instance?.levels;
            if (levels == null || levelIndex < 0 || levelIndex >= levels.Length || levels[levelIndex] == null)
                return "the final moon";
            return levels[levelIndex].PlanetName;
        }

        private float GetFinalSpeechDuration()
        {
            if (TakeoverBootstrap.FinalSpeechAudioClip != null)
                return Mathf.Max(1f, TakeoverBootstrap.FinalSpeechAudioClip.length);
            return Mathf.Max(1f, TakeoverBootstrap.CfgFinalSpeechFallbackDuration.Value);
        }

        private int NextSeq() => _nextMessageSeq++;

        private void SendSpeech(int seq, float seconds)
        {
            var mgr = NetworkManager.Singleton?.CustomMessagingManager;
            if (mgr == null) return;
            using (var writer = new FastBufferWriter(sizeof(int) + sizeof(float), Allocator.Temp))
            {
                writer.WriteValueSafe(seq);
                writer.WriteValueSafe(seconds);
                mgr.SendNamedMessageToAll(MSG_SPEECH, writer);
            }
        }

        private void SendTimer(int seq, float seconds)
        {
            var mgr = NetworkManager.Singleton?.CustomMessagingManager;
            if (mgr == null) return;
            using (var writer = new FastBufferWriter(sizeof(int) + sizeof(float), Allocator.Temp))
            {
                writer.WriteValueSafe(seq);
                writer.WriteValueSafe(seconds);
                mgr.SendNamedMessageToAll(MSG_TIMER, writer);
            }
        }

        private void SendSuccess(int seq)
        {
            SendSeqOnly(MSG_SUCCESS, seq);
        }

        private void SendFail(int seq)
        {
            SendSeqOnly(MSG_FAIL, seq);
        }

        private void SendSoftReset(int seq, int[] stats)
        {
            var mgr = NetworkManager.Singleton?.CustomMessagingManager;
            if (mgr == null) return;
            using (var writer = new FastBufferWriter(sizeof(int) * 5, Allocator.Temp))
            {
                writer.WriteValueSafe(seq);
                for (int i = 0; i < 4; i++)
                    writer.WriteValueSafe(stats != null && stats.Length > i ? stats[i] : 0);
                mgr.SendNamedMessageToAll(MSG_SOFT_RESET, writer);
            }
        }

        private void SendSeqOnly(string messageName, int seq)
        {
            var mgr = NetworkManager.Singleton?.CustomMessagingManager;
            if (mgr == null) return;
            using (var writer = new FastBufferWriter(sizeof(int), Allocator.Temp))
            {
                writer.WriteValueSafe(seq);
                mgr.SendNamedMessageToAll(messageName, writer);
            }
        }

        private void TryRegisterMessages()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || nm.CustomMessagingManager == null || !nm.IsListening) return;
            if (_messagesRegistered && ReferenceEquals(_registeredNetworkManager, nm)) return;
            if (_messagesRegistered) UnregisterMessages();

            nm.CustomMessagingManager.RegisterNamedMessageHandler(MSG_SPEECH, OnSpeechMessage);
            nm.CustomMessagingManager.RegisterNamedMessageHandler(MSG_TIMER, OnTimerMessage);
            nm.CustomMessagingManager.RegisterNamedMessageHandler(MSG_SUCCESS, OnSuccessMessage);
            nm.CustomMessagingManager.RegisterNamedMessageHandler(MSG_FAIL, OnFailMessage);
            nm.CustomMessagingManager.RegisterNamedMessageHandler(MSG_SOFT_RESET, OnSoftResetMessage);
            _messagesRegistered = true;
            _registeredNetworkManager = nm;
        }

        private void UnregisterMessages()
        {
            if (!_messagesRegistered || _registeredNetworkManager == null || _registeredNetworkManager.CustomMessagingManager == null)
            {
                _messagesRegistered = false;
                _registeredNetworkManager = null;
                return;
            }

            var mgr = _registeredNetworkManager.CustomMessagingManager;
            try { mgr.UnregisterNamedMessageHandler(MSG_SPEECH); } catch { }
            try { mgr.UnregisterNamedMessageHandler(MSG_TIMER); } catch { }
            try { mgr.UnregisterNamedMessageHandler(MSG_SUCCESS); } catch { }
            try { mgr.UnregisterNamedMessageHandler(MSG_FAIL); } catch { }
            try { mgr.UnregisterNamedMessageHandler(MSG_SOFT_RESET); } catch { }
            _messagesRegistered = false;
            _registeredNetworkManager = null;
        }

        private void OnSpeechMessage(ulong sender, FastBufferReader reader)
        {
            if (!IsServerMessage(sender)) return;

            reader.ReadValueSafe(out int seq);
            reader.ReadValueSafe(out float seconds);
            HandleSpeech(seq, seconds);
        }

        private void OnTimerMessage(ulong sender, FastBufferReader reader)
        {
            if (!IsServerMessage(sender)) return;

            reader.ReadValueSafe(out int seq);
            reader.ReadValueSafe(out float seconds);
            HandleTimer(seq, seconds);
        }

        private void OnSuccessMessage(ulong sender, FastBufferReader reader)
        {
            if (!IsServerMessage(sender)) return;

            reader.ReadValueSafe(out int seq);
            HandleSuccess(seq);
        }

        private void OnFailMessage(ulong sender, FastBufferReader reader)
        {
            if (!IsServerMessage(sender)) return;

            reader.ReadValueSafe(out int seq);
            HandleFail(seq);
        }

        private void OnSoftResetMessage(ulong sender, FastBufferReader reader)
        {
            if (!IsServerMessage(sender)) return;

            reader.ReadValueSafe(out int seq);
            int[] stats = new int[4];
            for (int i = 0; i < stats.Length; i++)
                reader.ReadValueSafe(out stats[i]);
            HandleSoftReset(seq, stats);
        }

        private static bool IsServer()
        {
            return NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;
        }

        private static bool IsServerMessage(ulong senderClientId)
        {
            return senderClientId == NetworkManager.ServerClientId;
        }

        private static int[] BuildEndStats()
        {
            var stats = StartOfRound.Instance?.gameStats;
            return new[]
            {
                stats != null ? stats.daysSpent : 0,
                stats != null ? stats.scrapValueCollected : 0,
                stats != null ? stats.deaths : 0,
                stats != null ? stats.allStepsTaken : 0
            };
        }

        private string[] GetMonitorTokens()
        {
            string raw = TakeoverBootstrap.CfgFinalMonitorNameContains.Value ?? string.Empty;
            // BepInEx keeps existing config values when defaults change, so explicitly
            // discard the canceled quadbox token before selecting any scene renderer.
            IEnumerable<string> tokens = raw.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim())
                .Where(x => x.Length > 0)
                .Where(x => !string.Equals(x, ObsoleteQuadboxToken, StringComparison.OrdinalIgnoreCase));

            if (IsCurrentStadiumLevel())
                tokens = tokens.Concat(new[] { StadiumJumbotronToken });

            return tokens.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        private static bool MatchesAnyToken(string path, string[] tokens)
        {
            foreach (string token in tokens)
            {
                if (string.Equals(token, StadiumJumbotronToken, StringComparison.OrdinalIgnoreCase))
                {
                    if (string.Equals(path, token, StringComparison.OrdinalIgnoreCase)
                        || path.EndsWith("/" + token, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }

                    continue;
                }

                if (path.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static string GetPath(Transform transform)
        {
            if (transform == null) return string.Empty;
            var parts = new Stack<string>();
            var cur = transform;
            while (cur != null)
            {
                parts.Push(cur.name);
                cur = cur.parent;
            }
            return string.Join("/", parts.ToArray());
        }

        private static Texture2D CreateSolidTexture(Color color)
        {
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixel(0, 0, color);
            tex.Apply();
            return tex;
        }

        private static string FormatTimer(float seconds)
        {
            seconds = Mathf.Max(0f, seconds);
            int whole = Mathf.CeilToInt(seconds);
            return $"SURVIVE {whole / 60:00}:{whole % 60:00}";
        }

        private static void TryAssignFont(TextMeshProUGUI text)
        {
            try
            {
                if (HUDManager.Instance?.clockNumber?.font != null)
                    text.font = HUDManager.Instance.clockNumber.font;
            }
            catch { }
        }

        private void FadeToBlack()
        {
            if (_fadeCanvas != null) Destroy(_fadeCanvas);
            _fadeCanvas = new GameObject("Y4NGZ_EndingFade");
            DontDestroyOnLoad(_fadeCanvas);
            var canvas = _fadeCanvas.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20000;
            var group = _fadeCanvas.AddComponent<CanvasGroup>();
            group.alpha = 0f;

            var imageGO = new GameObject("Black");
            imageGO.transform.SetParent(_fadeCanvas.transform, false);
            var image = imageGO.AddComponent<Image>();
            image.color = Color.black;
            var rect = image.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            StartCoroutine(FadeCanvasGroup(group, 0f, 1f, 1f, destroyAfter: false));
        }

        private void FadeFromBlackAndDestroy()
        {
            if (_fadeCanvas == null) return;
            var group = _fadeCanvas.GetComponent<CanvasGroup>();
            if (group == null)
            {
                Destroy(_fadeCanvas);
                _fadeCanvas = null;
                return;
            }
            StartCoroutine(FadeCanvasGroup(group, group.alpha, 0f, 1f, destroyAfter: true));
        }

        private IEnumerator FadeCanvasGroup(CanvasGroup group, float from, float to, float duration, bool destroyAfter)
        {
            float elapsed = 0f;
            while (elapsed < duration && group != null)
            {
                elapsed += Time.deltaTime;
                group.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(elapsed / duration));
                yield return null;
            }
            if (group != null)
                group.alpha = to;
            if (destroyAfter && _fadeCanvas != null)
            {
                Destroy(_fadeCanvas);
                _fadeCanvas = null;
            }
        }

        private void ResetLocalState()
        {
            _routeLocked = false;
            _autoRouting = false;
            _targetLevelIndex = -1;
            _state = EndingState.Idle;
            _spawnAccumulator = 0f;
            _loggedStadiumSpawnSuppression = false;
            if (_hostRoutine != null)
            {
                StopCoroutine(_hostRoutine);
                _hostRoutine = null;
            }
            DestroyTimerHud();
            RestoreCustomScreens();
        }
    }
}
