// TakeoverManager.cs — LGUMonitorTakeover
//
// MonoBehaviour that runs the full Y4NGZ monitor takeover sequence.

using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZCompany.ShipSystems.Takeover
{
    internal class TakeoverManager : MonoBehaviour
    {
        // ── Singleton ──────────────────────────────────────────────────────────
        internal static TakeoverManager Instance { get; private set; }

        // ── Active flag + coroutine ────────────────────────────────────────────
        private Coroutine _takeoverCoroutine;
        private Coroutine _flashCoroutine;
        private bool _takeoverActive = false;
        private string[] _activeDialoguePool;
        private Action _onTakeoverFinished;

        // Raised after a takeover sequence has fully restored the ship and the
        // onFinished callback has run. Fires for every variant (standard,
        // Mask Man, final orbit) but never from ForceRestore.
        public static event Action OnTakeoverEnded;

        // ── Saved monitor state ───────────────────────────────────────────────
        // Quota/deadline graphics we switched off for the duration of the
        // takeover. This is a list rather than four bools because the graphic
        // that is actually visible on the monitor face is not always the vanilla
        // StartOfRound reference — GeneralImprovements clones the quota/deadline
        // UI onto the physical wall ('ProfitQuotaBG5', 'DeadlineBG6', …) and
        // ShipMonitorStyler binds to those clones. We disable both the vanilla
        // originals and whatever clone is live, then restore each one's state.
        private readonly List<(Behaviour graphic, bool wasEnabled)> _disabledMonitorGraphics
            = new List<(Behaviour, bool)>();
        private bool _levelDescWasEnabled;

        private VideoClip _savedVideoClip;
        private bool _savedVideoLooping;
        private bool _savedVideoPlaying;

        private readonly List<(MeshRenderer renderer, Texture originalTexture)> _overriddenRenderers
            = new List<(MeshRenderer, Texture)>();

        // HDRP/Lit requires writing _BaseColorMap (not _MainTex) for the material
        // to display a texture. Save these originals per renderer so RestoreAll
        // can revert the HDRP-specific properties alongside mainTexture.
        // Per-slot saved state. Cube.001 has multiple material slots (OBC uses
        // index 2 for the body-cam screen, slot 0 is the bottom-left mapScreen,
        // and the frame submesh is yet another slot). mr.material only touches
        // slot 0 — we have to iterate mr.materials to cover them all.
        private readonly Dictionary<MeshRenderer,
            (bool overridden, Texture mainTex, Texture baseColor, Texture unlitColor, Texture emissive, Color emissiveColor, bool hadEmissionKW, bool hadEmissiveMapKW)[]>
            _savedHDRPState = new Dictionary<MeshRenderer,
                (bool, Texture, Texture, Texture, Texture, Color, bool, bool)[]>();

        // Top monitor RawImage overlays (one per Canvas) — kept for fallback
        private readonly List<RawImage> _topMonitorOverlayImages = new List<RawImage>();

        // Bottom-left: the RawImage that displays MapScreenVideo
        private RawImage _videoReelRawImage;
        private Texture  _savedVideoReelTexture;

        // ── Saved HUD state ───────────────────────────────────────────────────
        // We hide CanvasGroups instead of SetActive(false) to avoid triggering the
        // HUDAnimator, which causes the blurry transition on restore. #451: the
        // alpha/interactable/blocksRaycasts snapshot is no longer ours —
        // HudSuppressionRegistry owns it, refcounted, so the round-end report can
        // suppress the same groups without either side restoring the other's
        // zeroed state as if it were the original.
        private readonly List<CanvasGroup> _suppressedHUDGroups = new List<CanvasGroup>();

        // CanvasGroups we *added* to HUD nodes that didn't already have one so we
        // could hide them. Remembered so we can destroy them on restore rather than
        // leaving stray components behind.
        private readonly List<CanvasGroup> _addedHUDGroups = new List<CanvasGroup>();

        // Hotbar item-slot GameObjects we deactivated for the takeover. We can't
        // hide the whole hotbar canvas because it's the shared root with the
        // player viewport (would black out the screen). Instead we toggle each
        // individual icon/frame off; activeSelf is restored through the same
        // refcounted registry on cleanup.
        private readonly List<GameObject> _hiddenHotbarObjects = new List<GameObject>();

        // #451: HideHUD is reached from both TakeoverSequence and MaskManSequence,
        // and a queued takeover can restart the sequence before RestoreHUD has run.
        // A live hide must never be re-snapshotted.
        private bool _hudHidden;

        // Bottom-left monitor RT blit target — a coroutine blits our RT into this
        // every frame so whatever game mesh reads MapScreenVideo shows Y4NGZ.
        private RenderTexture _mapScreenRT;
        private Coroutine _mapBlitCoroutine;

        // ── Saved light state ─────────────────────────────────────────────────
        private readonly List<(Light light, float origIntensity, Color origColor)> _savedLights
            = new List<(Light, float, Color)>();

        // ── Saved speaker volume (to suppress orbital PA announcement) ─────────
        private float _savedSpeakerVolume = 1f;
        private bool _speakerVolumeSaved = false;

        // ManualCameraRenderer components disabled during takeover
        private readonly List<(Behaviour component, bool wasEnabled)> _disabledComponents
            = new List<(Behaviour, bool)>();

        // ── Temp runtime objects (destroyed on cleanup) ───────────────────────
        private VideoPlayer _videoPlayer;
        private RenderTexture _renderTexture;
        private AudioSource _mumbleSource;
        private AudioSource _alarmSource;
        private AudioSource _droneSource;
        private GameObject _dialogueCanvasGO;
        private Texture2D _customImageTexture;
#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
        private bool _useQuotaProgressionPayload;
#endif

        // ── Dialogue pool ─────────────────────────────────────────────────────
        private static readonly string[] DialoguePool =
        {
            "First satisfactory output from this crew.\nClean execution. I had the over on you\nfinishing this one alive, paid out nicely.\nReinvesting immediately. I want you to know\nI don't celebrate. Celebration implies surprise.\nI'm not surprised. I'm confirmed.",
            "Consistent output. I respect the margins\non this run. Reminds me of when I wrote\nTech Talk — calculated, efficient, no wasted\nbars. Every word in that track had a function.\nEvery syllable was load-bearing. That's what\nI need from you. Load-bearing performance.\nNo filler. No ad-libs. Just execution.",
            "You're demonstrating real value. I moved\nsome numbers around on the back end,\nnothing you need to worry about. Just keep\nperforming. I restructured some of the internal\nmetrics to better reflect what I'm seeing out\nthere. Again, not your concern. Your concern\nis scrap. My concern is everything else.",
            "I was in New York closing something.\nCan't say what. Point is, I had action on\nfour different outcomes this week and every\nsingle one hit. You were one of them.\nCongratulations. I sat in a steakhouse in\nMurray Hill afterward and ate alone. Not\nbecause I had to. Because the booth across\nfrom me was occupied by a version of me\nwho didn't need to eat. We didn't speak.",
            "I want you to understand something.\nJuice WRLD recorded hundreds of songs that\nnever came out. Hundreds. That's not waste.\nThat's pipeline. You are pipeline. Keep moving.\nPeople called him prolific. I call him\noperationally sound. He understood throughput.\nMost artists don't. Most crews don't either.",
            "I've been running the numbers on crew\nsurvivability and I'll be honest, you're\noutperforming the model. I don't like when\nthings outperform the model. It means the\nmodel is wrong. I'll adjust. I've already\nstarted recalibrating. By tomorrow morning\nthe model will expect exactly what you\ndelivered today. You'll have to do better.\nThat's not a threat. That's forecasting.",
            "Wrote Bruises about a very specific feeling.\nNot pain exactly. More like the moment you\nrealize pain is just overhead. You account\nfor it. You build it into the forecast.\nQuota's done. People thought that song was\nabout a relationship. It was about depreciation.\nPhysical, emotional, structural. Everything\nbruises. The question is whether you write\nit off or capitalize it.",
            "I placed a parlay — crew survival, scrap\ntotal, and whether anyone would cry on the\nship. Two out of three hit. I won't say which\none missed. The book I use doesn't ask\nquestions. I like that about them. They\nunderstand that a bet is just a belief with\ncollateral. I believe in very specific things.\nYou should find that comforting.",
            "Took a red-eye to New York. Sat in a booth\nat a restaurant in Midtown for four hours.\nDidn't order anything. Waitress asked if I was\nokay. I said 'Yeah what.' She didn't ask again.\nGood trip overall. Flew back the same night.\nDidn't sleep. Wrote half a verse on the plane\nabout lunar rotation cycles. Scrapped it.\nToo honest.",
            "I'm going to be transparent with you\nbecause I think you've earned it. Magic Trik\nisn't about magic. It's about making people\nlook where you want them to look. That's all\nmanagement is. Misdirection with benefits.\nI learned that in New York. I learned it again\non Titan. Some lessons you have to learn in\ntwo places before they stick.",
            "I have a spreadsheet. You're on it.\nEveryone's on it. The columns are labeled\nbut I won't share what the labels mean.\nYour column is trending upward. Be grateful\nfor that. I update it manually. Not because\nI have to. The automation works fine. I just\nlike the feeling of typing the numbers myself.\nIt keeps me connected to the data. The data\nkeeps me connected to you.",
            "Juice never made it this far. Different\ncontext. But I think about it. I think about\nwhat it means to keep going past the point\nwhere someone else stopped. Not better.\nJust still here. Still filing. Still submitting.\nThere's a version of Rockstar Status I never\nreleased where the second verse is just me\nreading quarterly projections over an 808.\nIt goes harder than you'd think.",
            "I shorted three crews this cycle. Not yours.\nYours I'm long on. That's not loyalty.\nThat's positioning. Rockstar Status was about\npositioning. Nobody understood that. They\nheard the hook and thought it was about fame.\nIt was about leverage. Every bar in that song\nis a hedge against irrelevance. I don't write\nmusic. I write instruments. Financial ones.",
            "I stood in the ship hallway for forty-five\nminutes this morning. Not thinking. Not\nwaiting. Just auditing. Internally. Everything\nchecks out. Everything always checks out.\nThat's what concerns me. When the numbers\nare too clean it means something isn't being\nmeasured. I've started measuring things that\ndon't have units yet. I'll name the units later.\nOne of them might be named after you.",
            "Someone asked me what Y4NGZ stands for.\nI told them it doesn't stand for anything.\nThey said everything has to mean something.\nI fired them. Not from a job. Just in general.\nFrom everything. They still exist but in a\nreduced capacity. I think about that interaction\nwhen I'm trying to fall asleep. Not because\nit bothers me. Because it's the only thing\nthat's quiet enough.",
            "The line on the next quota is steep but\nI've seen your work and frankly the house\nis wrong. The house is always wrong.\nI am the house. I am wrong. This is fine.\nI built the odds myself. Used a model I wrote\non a napkin in JFK. The napkin is framed in\nmy studio now. It's the most important thing\nI've ever written and it's just numbers.",
            "New York again. Times Square. I looked up\nat one of those billboards and for a second\nit said something meant only for me. Then it\nwent back to normal. I placed a bet on whether\nit would happen again. It did. I'm up on the\nyear. I'm up on the lifetime. The problem is\nI don't know what I'm winning. The money goes\nsomewhere. I go somewhere. We never end up\nin the same place.",
            "I don't have anything to say right now.\nBut I'm choosing to be here. That's worse\nand I need you to understand that. Silence\nfrom me isn't empty. It's full. It's a room\nwith no furniture that still feels crowded.\nThat's what the next album sounds like.\nYou'll never hear it.",
            "The next song is called Margin Call.\nIt's three minutes of silence over an 808.\nThe silence is the point. The 808 is for the\nshareholders. I played it for someone once\nand they left the room. Not because it was\nbad. Because they understood it. Understanding\nis the most violent thing you can do to\na person.",
            "I ran the numbers on your life expectancy.\nBet the under. Nothing personal. Everything\npersonal. Quota's done. I have a policy of\nnever apologizing for a position I've taken.\nThe position is the apology. The odds are the\nexplanation. If you survive long enough I'll\nclose the bet at a loss and I will feel nothing\nabout it. That's not cold. That's solvent.",
            "Every moon is New York if you think about\nit long enough. I have thought about it long\nenough. The same grid. The same strangers.\nThe same feeling that you're being watched\nby something that doesn't care about you\nspecifically but cares about what you represent\nstatistically. I wrote a hook about it.\nIt goes hard. You'll never hear it.",
        };

        private static readonly string[] FinalOrbitDialoguePool =
        {
            "Ten quotas is not a milestone.\nMilestones are for roads. This is a ledger.\nYou kept writing numbers in it until the page\nstarted writing back. I respect that.\nThe ship has accepted a new route.\nDo not correct it. Do not negotiate with it.\nThe next moon is not a choice.",
            "You finished the tenth quota.\nThat is not freedom. That is eligibility.\nI moved the ship while you were celebrating.\nSmall adjustment. Large implication.\nThe autopilot belongs to me for the remainder\nof the exercise. Sit with that. Briefly.\nThen stand up.",
            "I had a long position on your survival\nand an even longer position on your confusion.\nBoth printed. Good work.\nThe route is locked now. The terminal may\npretend it has options. It does not.\nNeither do I, at this point.\nThat is how you know the math is honest.",
            "Quota ten is where the model stops being\npredictive and starts being personal.\nI need to see what happens when there is\nnothing left to buy and nowhere else to go.\nThe ship is turning. The monitor is telling\nyou because I wanted you to watch it happen.",
            "This is the part of the run where everyone\nstarts using words like final and impossible.\nThose are morale words. I deal in operational\nlanguage. Route locked. Doors pending.\nFive minutes, eventually.\nTry not to make it sentimental before then."
        };

        // ─────────────────────────────────────────────────────────────────────
        // Lifecycle
        // ─────────────────────────────────────────────────────────────────────

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                ForceRestore("OnDestroy");
                Instance = null;
            }
        }

        internal static void EnsureInstance()
        {
            if (Instance != null) return;
            var go = new GameObject("Y4NGZ_TakeoverManager");
            go.AddComponent<TakeoverManager>();
        }

        internal static bool IsActive => Instance != null && Instance._takeoverActive;

        // True while the final-orbit takeover variant is the active/most recent
        // sequence. Still true when OnTakeoverEnded fires for that sequence, so
        // listeners (e.g. QuotaUnlockAnnouncement) can tell the ending flow
        // apart from a normal quota takeover. Cleared when another variant runs.
        internal static bool IsFinalOrbitTakeover => Instance != null && Instance._finalOrbitVariant;

        private bool _finalOrbitVariant;

        // ─────────────────────────────────────────────────────────────────────
        // Public API
        // ─────────────────────────────────────────────────────────────────────

        internal void BeginTakeover(bool skipOrbitDelay = false)
        {
            if (_takeoverActive) return;
            _finalOrbitVariant = false;
#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
            _useQuotaProgressionPayload = true;
            Y4NGZCompany.Core.QuotaProgressionRegistry.PrepareHostTakeoverPayload(DialoguePool);
            // Start decoding any loose-file audio overrides now: the orbit delay
            // is the only headroom before the alarm needs a clip.
            TakeoverAudioOverrides.Prepare(this, DialoguePool);
#endif
            _activeDialoguePool = DialoguePool;
            _onTakeoverFinished = null;
            if (_takeoverCoroutine != null) StopCoroutine(_takeoverCoroutine);
            _takeoverCoroutine = StartCoroutine(TakeoverSequence(
                skipOrbitDelay ? 0f : TakeoverBootstrap.CfgOrbitDelay.Value));
        }

        internal void BeginFinalOrbitTakeover(Action onFinished, bool skipOrbitDelay = false)
        {
            if (_takeoverActive) return;
            _finalOrbitVariant = true;
#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
            _useQuotaProgressionPayload = false;
#endif
            _activeDialoguePool = FinalOrbitDialoguePool;
            _onTakeoverFinished = onFinished;
            if (_takeoverCoroutine != null) StopCoroutine(_takeoverCoroutine);
            _takeoverCoroutine = StartCoroutine(TakeoverSequence(
                skipOrbitDelay ? 0f : TakeoverBootstrap.CfgOrbitDelay.Value));
        }

        // Mask Man variant entry point. Same gating as BeginTakeover so two
        // simultaneous sequences can't stomp each other; ForceRestore tracks
        // the same _currentCoroutine field, so cleanup paths are unchanged.
        internal void BeginMaskManTakeover(
            bool skipOrbitDelay = false,
            bool persistCompletion = true)
        {
            if (_takeoverActive) return;
            _finalOrbitVariant = false;
#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
            _useQuotaProgressionPayload = false;
#endif
            _activeDialoguePool = DialoguePool;
            _onTakeoverFinished = null;
            if (TakeoverBootstrap.MaskManVideoClip == null || TakeoverBootstrap.MaskManAudioClip == null)
            {
                TakeoverBootstrap.Log.LogError(
                    $"[TakeoverManager] BeginMaskManTakeover: missing assets " +
                    $"(video={(TakeoverBootstrap.MaskManVideoClip != null)}, audio={(TakeoverBootstrap.MaskManAudioClip != null)}). Aborting.");
                return;
            }
            if (_takeoverCoroutine != null) StopCoroutine(_takeoverCoroutine);
            _takeoverCoroutine = StartCoroutine(MaskManSequence(
                skipOrbitDelay ? 0f : TakeoverBootstrap.CfgOrbitDelay.Value,
                persistCompletion));
        }

        internal void ForceRestore(string reason)
        {
            if (!_takeoverActive) return;
            QuotaUnlockAnnouncement.ClearDebugReplay();
            TakeoverBootstrap.Log.LogInfo($"[TakeoverManager] ForceRestore: {reason}");
            if (_takeoverCoroutine != null) { StopCoroutine(_takeoverCoroutine); _takeoverCoroutine = null; }
            if (_flashCoroutine != null) { StopCoroutine(_flashCoroutine); _flashCoroutine = null; }
            _onTakeoverFinished = null;
            _activeDialoguePool = DialoguePool;
            RestoreAll(immediate: true);
        }

        // ─────────────────────────────────────────────────────────────────────
        // Master Sequence
        // ─────────────────────────────────────────────────────────────────────

        private IEnumerator TakeoverSequence(float orbitDelay)
        {
            _takeoverActive = true;

            if (orbitDelay > 0f)
                yield return new WaitForSeconds(orbitDelay);

            if (StartOfRound.Instance == null || !StartOfRound.Instance.inShipPhase)
            {
                _takeoverActive = false;
                yield break;
            }

            // Mute the ship's speakerAudioSource so the game's orbital PA
            // announcement ("route the ship back to the company") doesn't talk
            // over our takeover. We restore its volume at the end.
            var sor = StartOfRound.Instance;
            if (sor.speakerAudioSource != null)
            {
                _savedSpeakerVolume = sor.speakerAudioSource.volume;
                sor.speakerAudioSource.volume = 0f;
                _speakerVolumeSaved = true;
            }

            float duration = TakeoverBootstrap.CfgTakeoverDuration.Value;
            float elapsed  = 0f;

#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
            // Second chance for a client whose payload landed after BeginTakeover.
            if (_useQuotaProgressionPayload)
                TakeoverAudioOverrides.Prepare(this, DialoguePool);
#endif

            // Atmosphere: power-down whine as ship systems go dark
            TakeoverBootstrap.Log.LogInfo("[TakeoverManager] Seq: calling PlayPowerDownWhine.");
            PlayPowerDownWhine();

            // Step 1 — Dim lights + klaxon alarm + emergency flash
            if (TakeoverBootstrap.CfgDimLights.Value)
            {
                yield return StartCoroutine(DimLights());
                _flashCoroutine = StartCoroutine(FlashLightsLoop());
            }
            else
                PlayAlarm();

            // Atmosphere: ominous bass drone throughout sequence
            TakeoverBootstrap.Log.LogInfo("[TakeoverManager] Seq: calling StartDrone.");
            StartDrone();
            TakeoverBootstrap.Log.LogInfo(
                $"[TakeoverManager] Seq: StartDrone returned. _droneSource={(_droneSource != null ? "OK" : "NULL")} " +
                $"clip={(_droneSource != null && _droneSource.clip != null ? _droneSource.clip.name : "<none>")} " +
                $"isPlaying={(_droneSource != null && _droneSource.isPlaying)}");

            // Step 2 — Hide HUD (no SetActive — avoids HUDAnimator blur)
            if (TakeoverBootstrap.CfgHideHUD.Value)
                HideHUD();

            // Step 3 — Prepare video, then override monitors
            // Suppress OpenBodyCams BodyCamComponent on Cube.001 — its
            // UpdateScreenMaterial replaces material slot 2 with its own
            // HDRP/Unlit material, orphaning our _BaseColorMap write.
            OpenBodyCamsCompat.Suppress();
            SetupVideo();
            yield return StartCoroutine(WaitForVideoPrepared());
            TakeoverBootstrap.Log.LogInfo(
                $"[Diag/RT] at OverrideMonitors: _renderTexture id={(_renderTexture != null ? _renderTexture.GetInstanceID().ToString() : "NULL")} " +
                $"VP.targetTexture id={(_videoPlayer?.targetTexture != null ? _videoPlayer.targetTexture.GetInstanceID().ToString() : "NULL")} " +
                $"match={_videoPlayer?.targetTexture == _renderTexture}");
            // Handed off immediately before the override: BeginExternalMonitorTakeover
            // makes ShipMonitorStyler drop its physical quota/deadline surfaces and
            // re-enable the underlying canvas graphics, so anything but a same-frame
            // handoff leaves the vanilla quota readout on screen (video prep alone
            // can take ~4.5s).
            ShipSystemsTakeoverBridge.BeginExternalMonitorTakeover(_renderTexture);
            OverrideMonitors();
            StartCoroutine(DiagVideoStateLoop());
            StartCoroutine(DiagRTReadbackAfterDelay(3f));

            // Step 4 — Mumble audio through dedicated speaker AudioSource
            TakeoverBootstrap.Log.LogInfo("[TakeoverManager] Seq: starting PlayMumbleSequence coroutine.");
            StartCoroutine(PlayMumbleSequence());

            // Step 5 — Typewriter dialogue
            var dialoguePool = _activeDialoguePool ?? DialoguePool;
            string passage;
#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
            if (_useQuotaProgressionPayload)
                passage = Y4NGZCompany.Core.QuotaProgressionRegistry.GetCurrentPayload(DialoguePool).Dialogue;
            else
#endif
                passage = dialoguePool[UnityEngine.Random.Range(0, dialoguePool.Length)];
            StartCoroutine(ShowDialogue(passage));

            // Hold for configured duration
            while (elapsed < duration) { elapsed += Time.deltaTime; yield return null; }

            // Stop emergency flash
            if (_flashCoroutine != null) { StopCoroutine(_flashCoroutine); _flashCoroutine = null; }

            // Step 6 — CRT channel-change transition
            yield return StartCoroutine(CRTTransition());

            // Step 7 — Restore
            yield return StartCoroutine(RestoreCoroutine());
            _takeoverActive = false;
            _takeoverCoroutine = null;

            var onFinished = _onTakeoverFinished;
            _onTakeoverFinished = null;
            _activeDialoguePool = DialoguePool;

            try { onFinished?.Invoke(); }
            catch (Exception ex) { TakeoverBootstrap.Log.LogWarning($"[TakeoverManager] onFinished callback failed: {ex.Message}"); }

            RaiseTakeoverEnded();
        }

        // Fires only on normal completion paths, not from ForceRestore.
        private static void RaiseTakeoverEnded()
        {
            try { OnTakeoverEnded?.Invoke(); }
            catch (Exception ex) { TakeoverBootstrap.Log.LogWarning($"[TakeoverManager] OnTakeoverEnded handler failed: {ex.Message}"); }
        }

        // ─────────────────────────────────────────────────────────────────────
        // Mask Man Sequence (quota 3, one-shot)
        // ─────────────────────────────────────────────────────────────────────
        // Mirrors TakeoverSequence structurally but:
        //   • plays TakeoverBootstrap.MaskManVideoClip in place of TakeoverVideoClip,
        //   • plays TakeoverBootstrap.MaskManAudioClip ONCE (no mumble loop, no typewriter),
        //   • duration is driven by audio.length + CfgMaskManTailBuffer.
        // Same lights/HUD/monitor override + OBC suppress as the regular path.
        private IEnumerator MaskManSequence(float orbitDelay, bool persistCompletion)
        {
            _takeoverActive = true;

            if (orbitDelay > 0f)
                yield return new WaitForSeconds(orbitDelay);

            if (StartOfRound.Instance == null || !StartOfRound.Instance.inShipPhase)
            {
                _takeoverActive = false;
                _takeoverCoroutine = null;
                yield break;
            }

            // Null guard — if assets vanished between Begin and now, restore any
            // state we already touched and bail cleanly.
            if (TakeoverBootstrap.MaskManVideoClip == null || TakeoverBootstrap.MaskManAudioClip == null)
            {
                TakeoverBootstrap.Log.LogError("[TakeoverManager] MaskManSequence: assets null at runtime — aborting.");
                RestoreAll(immediate: true);
                _takeoverActive = false;
                _takeoverCoroutine = null;
                yield break;
            }

            // Mute the ship PA so the orbital announcement doesn't talk over us.
            var sor = StartOfRound.Instance;
            if (sor.speakerAudioSource != null)
            {
                _savedSpeakerVolume = sor.speakerAudioSource.volume;
                sor.speakerAudioSource.volume = 0f;
                _speakerVolumeSaved = true;
            }

            // Duration scales to the Mask Man audio clip + a small tail buffer.
            float duration = TakeoverBootstrap.MaskManAudioClip.length + TakeoverBootstrap.CfgMaskManTailBuffer.Value;
            float elapsed  = 0f;
            TakeoverBootstrap.Log.LogInfo(
                $"[TakeoverManager] MaskMan: duration={duration:F2}s " +
                $"(audio={TakeoverBootstrap.MaskManAudioClip.length:F2}s + buffer={TakeoverBootstrap.CfgMaskManTailBuffer.Value:F2}s).");

            // Atmosphere — power-down whine
            PlayPowerDownWhine();

            // Step 1 — Lights + alarm
            if (TakeoverBootstrap.CfgDimLights.Value)
            {
                yield return StartCoroutine(DimLights());
                _flashCoroutine = StartCoroutine(FlashLightsLoop());
            }
            else
                PlayAlarm();

            // Atmosphere — drone (uses CfgTakeoverDuration internally for length;
            // since our sequence is longer, the drone may end before we do —
            // that's fine, the alarm + audio carry the rest).
            StartDrone();

            // Step 2 — Hide HUD
            if (TakeoverBootstrap.CfgHideHUD.Value)
                HideHUD();

            // Step 3 — Video + monitor override (suppress OBC like the Y4NGZ path)
            OpenBodyCamsCompat.Suppress();
            SetupVideoFor(TakeoverBootstrap.MaskManVideoClip, looping: true);
            yield return StartCoroutine(WaitForVideoPrepared());
            // Same-frame handoff as the Y4NGZ path — see TakeoverSequence.
            ShipSystemsTakeoverBridge.BeginExternalMonitorTakeover(_renderTexture);
            OverrideMonitors();

            // Step 4 — Mask Man dialogue audio. Single PlayOneShot, NO loop and
            // NO typewriter — Mask Man's words are baked into the clip itself.
            var maskAudioGO = new GameObject("MaskMan_Audio");
            DontDestroyOnLoad(maskAudioGO);
            _mumbleSource = maskAudioGO.AddComponent<AudioSource>();
            if (sor?.speakerAudioSource != null)
                maskAudioGO.transform.position = sor.speakerAudioSource.transform.position;
            else if (sor != null)
                maskAudioGO.transform.position = sor.transform.position;
            _mumbleSource.spatialBlend = 0f;        // 2D — heard ship-wide
            _mumbleSource.volume       = 1f;        // dry, full — no degraded-speaker filter
            _mumbleSource.loop         = false;
            _mumbleSource.playOnAwake  = false;
            _mumbleSource.PlayOneShot(TakeoverBootstrap.MaskManAudioClip);
            TakeoverBootstrap.Log.LogInfo(
                $"[TakeoverManager] MaskMan: PlayOneShot '{TakeoverBootstrap.MaskManAudioClip.name}' " +
                $"({TakeoverBootstrap.MaskManAudioClip.length:F2}s) isPlaying={_mumbleSource.isPlaying}.");

            // Persist the per-save one-shot flag now that video + audio are
            // both confirmed running. Doing it here (rather than at trigger
            // time in Patches.cs) means an aborted takeover does NOT lock the
            // player out for the rest of the save. Debug replays skip it.
            if (persistCompletion)
            {
                try
                {
                    var saveName = GameNetworkManager.Instance?.currentSaveFileName;
                    if (!string.IsNullOrEmpty(saveName))
                    {
                        ES3.Save<bool>("Y4NGZ_MaskManFired", true, saveName);
                        TakeoverBootstrap.Log.LogInfo(
                            $"[TakeoverManager] Persisted Y4NGZ_MaskManFired=true to save '{saveName}'.");
                    }
                    else
                    {
                        TakeoverBootstrap.Log.LogWarning(
                            "[TakeoverManager] Could not persist Y4NGZ_MaskManFired — currentSaveFileName is null.");
                    }
                }
                catch (System.Exception ex)
                {
                    TakeoverBootstrap.Log.LogWarning(
                        $"[TakeoverManager] Failed to persist Y4NGZ_MaskManFired: {ex.Message}");
                }
            }

            // Hold for the computed duration
            while (elapsed < duration) { elapsed += Time.deltaTime; yield return null; }

            // Stop the emergency flash before CRT transition
            if (_flashCoroutine != null) { StopCoroutine(_flashCoroutine); _flashCoroutine = null; }

            // Step 5 — CRT channel-change transition (same as Y4NGZ path)
            yield return StartCoroutine(CRTTransition());

            // Step 6 — Restore (same path as Y4NGZ — handles MaskMan state too)
            yield return StartCoroutine(RestoreCoroutine());
            _takeoverActive = false;
            _takeoverCoroutine = null;

            RaiseTakeoverEnded();
        }

        // ─────────────────────────────────────────────────────────────────────
        // Step 1 — Lights + Alarm
        // ─────────────────────────────────────────────────────────────────────

        private IEnumerator DimLights()
        {
            _savedLights.Clear();

            GameObject shipGO = GameObject.Find("Environment/HangarShip")
                             ?? GameObject.Find("HangarShip");
            Light[] lights = shipGO != null
                ? shipGO.GetComponentsInChildren<Light>(true)
                : FindObjectsOfType<Light>();

            foreach (var l in lights)
            {
                if (l == null || !l.gameObject.activeInHierarchy) continue;
                _savedLights.Add((l, l.intensity, l.color));
            }

            PlayAlarm();

            float dimDuration = 1.5f;
            float elapsed     = 0f;
            float target      = TakeoverBootstrap.CfgLightDimIntensity.Value;

            while (elapsed < dimDuration)
            {
                elapsed += Time.deltaTime;
                float s = Mathf.SmoothStep(0f, 1f, elapsed / dimDuration);
                foreach (var (l, origI, origC) in _savedLights)
                {
                    if (l == null) continue;
                    l.intensity = Mathf.Lerp(origI, origI * target, s);
                    l.color     = Color.Lerp(origC,
                        new Color(Mathf.Min(origC.r + 0.15f, 1f), origC.g * 0.7f, origC.b * 0.7f, origC.a), s);
                }
                yield return null;
            }
        }

        // Rapid red emergency flashing — mimics the ejection sequence lights.
        // Alternates between bright red and near-blackout at ~3 Hz.
        private IEnumerator FlashLightsLoop()
        {
            float halfPeriod = 1f / 6f; // 3 full on/off cycles per second
            bool bright = false;

            while (_takeoverActive)
            {
                bright = !bright;
                foreach (var (l, origI, origC) in _savedLights)
                {
                    if (l == null) continue;
                    if (bright)
                    {
                        l.intensity = origI * 0.6f;
                        l.color = new Color(0.1f, 1f, 0.1f, origC.a);   // bright green flash
                    }
                    else
                    {
                        l.intensity = origI * 0.03f;
                        l.color = new Color(0f, 0.4f, 0f, origC.a);     // dark green
                    }
                }
                yield return new WaitForSeconds(halfPeriod);
            }
        }

        private void PlayAlarm()
        {
            // Priority: 0) configured AlarmAudioFile (quota takeover only, once it
            // has decoded), 1) bundle Y4NGZ_Klaxon, 2) in-game alarm (rejected if
            // <1s), 3) procedural klaxon.
            AudioClip alarmClip = null;
            string source = null;

#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
            // Quota takeover only, and only once the file has finished decoding —
            // a half-loaded override falls back rather than delaying the sequence.
            if (_useQuotaProgressionPayload)
            {
                alarmClip = TakeoverAudioOverrides.GetAlarmClip();
                if (alarmClip != null)
                {
                    source = "config:" + alarmClip.name;
                    TakeoverBootstrap.Log.LogInfo(
                        $"[TakeoverManager] PlayAlarm: using configured clip '{alarmClip.name}' ({alarmClip.length:F2}s).");
                }
            }

#endif

            if (alarmClip == null && TakeoverBootstrap.AlarmClip != null)
            {
                alarmClip = TakeoverBootstrap.AlarmClip;
                source = "bundle:Y4NGZ_Klaxon";
                TakeoverBootstrap.Log.LogInfo(
                    $"[TakeoverManager] PlayAlarm: using bundle clip '{alarmClip.name}' ({alarmClip.length:F2}s).");
            }
            else if (alarmClip == null)
            {
                var scene = FindGameAlarmClip();
                if (scene != null && scene.length < 1f)
                {
                    TakeoverBootstrap.Log.LogWarning(
                        $"[TakeoverManager] PlayAlarm: rejecting scene clip '{scene.name}' ({scene.length:F2}s) — shorter than 1s threshold.");
                    scene = null;
                }
                if (scene != null)
                {
                    alarmClip = scene;
                    source = "scene:" + scene.name;
                    TakeoverBootstrap.Log.LogInfo(
                        $"[TakeoverManager] PlayAlarm: using scene clip '{scene.name}' ({scene.length:F2}s).");
                }
                else
                {
                    alarmClip = CreateKlaxonClip();
                    source = "procedural";
                    TakeoverBootstrap.Log.LogInfo("[TakeoverManager] PlayAlarm: falling back to procedural klaxon.");
                }
            }

            if (alarmClip == null) { TakeoverBootstrap.Log.LogWarning("[TakeoverManager] PlayAlarm: alarmClip null after fallback — aborting."); return; }
            TakeoverBootstrap.Log.LogInfo($"[TakeoverManager] Alarm source: {alarmClip.name} (from {source})");

            var sor = StartOfRound.Instance;
            Vector3 pos = (sor?.speakerAudioSource != null)
                ? sor.speakerAudioSource.transform.position
                : (sor != null ? sor.transform.position : Vector3.zero);

            var alarmGO = new GameObject("Y4NGZ_Alarm");
            DontDestroyOnLoad(alarmGO);
            _alarmSource = alarmGO.AddComponent<AudioSource>();
            _alarmSource.transform.position = pos;
            _alarmSource.spatialBlend       = 0f;   // 2D — heard ship-wide
            _alarmSource.volume             = 0.9f;
            _alarmSource.clip               = alarmClip;
            _alarmSource.loop               = true;   // sustained ejection-style klaxon for the whole sequence
            _alarmSource.Play();
            // Cleaned up in RestoreAll — no auto-destroy
        }

        // Search ALL loaded AudioClips in the game for the ejection alarm.
        // Minimum accepted length: 1.0s — anything shorter is a UI beep / cord
        // pull / slide-whistle and is the WRONG clip for a sustained takeover alarm.
        private const float MinAlarmLength = 1.0f;

        private static AudioClip FindGameAlarmClip()
        {
            TakeoverBootstrap.Log.LogDebug("[TakeoverManager] FindGameAlarmClip: beginning scan.");

            // ── Verbose dump: every AudioSource in scene + its clip + length ──
            // Dev-only. This walked ~6300 sources and wrote 200 Info lines on every
            // takeover; the clip choice below never reads it. Both the scan and the
            // dump are now skipped entirely unless Verbose Logging is on.
            if (TakeoverBootstrap.CfgVerboseLogging?.Value == true)
            {
                try
                {
                    var allSources = Resources.FindObjectsOfTypeAll<AudioSource>();
                    TakeoverBootstrap.Log.LogInfo($"[TakeoverManager]   scene AudioSources found: {allSources.Length}");
                    int printed = 0;
                    foreach (var src in allSources)
                    {
                        if (src == null) continue;
                        string clipName = src.clip != null ? src.clip.name : "<null>";
                        float  clipLen  = src.clip != null ? src.clip.length : 0f;
                        string goPath   = src.gameObject != null ? src.gameObject.name : "<no-go>";
                        TakeoverBootstrap.Log.LogInfo(
                            $"[TakeoverManager]     AudioSource on '{goPath}' clip='{clipName}' len={clipLen:F2}s spatial={src.spatialBlend:F2}");
                        if (++printed > 200) { TakeoverBootstrap.Log.LogInfo("[TakeoverManager]     (truncated AudioSource list at 200)"); break; }
                    }
                }
                catch (Exception ex)
                {
                    TakeoverBootstrap.Log.LogWarning($"[TakeoverManager] AudioSource dump failed: {ex.Message}");
                }
            }

            var allClips = Resources.FindObjectsOfTypeAll<AudioClip>();
            TakeoverBootstrap.Log.LogDebug($"[TakeoverManager]   loaded AudioClips found: {allClips.Length}");

            // Priority 1: exact names known from LC decompiled source.
            // Iterate NAMES outer / clips inner so priority order is deterministic
            // (previous bug: clip order was nondeterministic, so short ShipAlarmCord
            //  could win over long ShipAlarmHornConstant).
            string[] exactNames = {
                "ShipAlarmHornConstant",   // THE ship ejection alarm horn (2.9s)
                "0DaysLeftAlert",          // zero-days-left quota warning (17.1s)
                "DeadlineAlarm",           // quota deadline alarm (9.4s)
                "FireAlarm",               // fire alarm (4.2s)
                "ShipAlarm", "RedAlarmSFX", "ShipAlarmSFX", "EjectAlarm",
                "ShipAlarmCord"            // last — short cord-pull sound
            };
            foreach (var name in exactNames)
            {
                foreach (var clip in allClips)
                {
                    if (clip == null) continue;
                    if (!clip.name.Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
                    if (clip.length < MinAlarmLength)
                    {
                        TakeoverBootstrap.Log.LogDebug(
                            $"[TakeoverManager]   exact '{clip.name}' matched but rejected ({clip.length:F2}s < {MinAlarmLength:F2}s).");
                        continue;
                    }
                    TakeoverBootstrap.Log.LogInfo(
                        $"[TakeoverManager]   exact MATCH '{clip.name}' ({clip.length:F2}s) via keyword '{name}'.");
                    return clip;
                }
            }

            // Priority 2: keyword search — prefer longer clips (sustained alarm, not UI beep).
            TakeoverBootstrap.Log.LogDebug("[TakeoverManager]   no exact match — falling to keyword search.");
            AudioClip bestMatch = null;
            string    bestKeyword = null;
            foreach (var clip in allClips)
            {
                if (clip == null || clip.length < MinAlarmLength) continue;
                string n = clip.name.ToLower();
                // Skip enemy clips (Siren Head chatter/footsteps, etc.)
                if (n.Contains("chatter") || n.Contains("foot") || n.Contains("spot") ||
                    n.Contains("siren") || n.Contains("tentacle") || n.Contains("insanity") ||
                    n.Contains("bomb") || n.Contains("lrad") || n.Contains("extension") ||
                    n.Contains("controller"))
                    continue;

                string matched = null;
                if      (n.Contains("alarm"))     matched = "alarm";
                else if (n.Contains("klaxon"))    matched = "klaxon";
                else if (n.Contains("eject"))     matched = "eject";
                else if (n.Contains("alert"))     matched = "alert";
                else if (n.Contains("emergency")) matched = "emergency";
                if (matched == null) continue;

                TakeoverBootstrap.Log.LogDebug(
                    $"[TakeoverManager]   keyword candidate '{clip.name}' ({clip.length:F2}s) matched='{matched}'.");
                if (bestMatch == null || clip.length > bestMatch.length)
                {
                    bestMatch   = clip;
                    bestKeyword = matched;
                }
            }

            if (bestMatch != null)
            {
                TakeoverBootstrap.Log.LogInfo(
                    $"[TakeoverManager]   keyword WINNER '{bestMatch.name}' ({bestMatch.length:F2}s) via '{bestKeyword}'.");
                return bestMatch;
            }

            TakeoverBootstrap.Log.LogWarning("[TakeoverManager] FindGameAlarmClip: no suitable clip — caller will fall back.");
            return null;
        }

        // Aggressive square-wave klaxon — much harsher than the old sine-wave
        // "whistle." Combines a square wave with an octave harmonic for bite.
        private static AudioClip CreateKlaxonClip()
        {
            int   sampleRate   = 44100;
            float cycleSecs    = 0.5f;     // faster sweep = more urgent
            int   cycleSamples = (int)(sampleRate * cycleSecs);
            int   cycles       = 5;
            int   totalSamples = cycleSamples * cycles;

            float[] data   = new float[totalSamples];
            float   phase1 = 0f, phase2 = 0f;

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)(i % cycleSamples) / cycleSamples;

                // Frequency sweeps 400 → 800 Hz (lower, more menacing than before)
                float freq = (t < 0.5f)
                    ? Mathf.Lerp(400f, 800f, t * 2f)
                    : Mathf.Lerp(800f, 400f, (t - 0.5f) * 2f);

                phase1 += freq / sampleRate;
                phase2 += (freq * 2f) / sampleRate;  // octave harmonic

                // Square wave (harsh) + sine overtone for body
                float square = Mathf.Sin(phase1 * 2f * Mathf.PI) > 0f ? 1f : -1f;
                float sine   = Mathf.Sin(phase2 * 2f * Mathf.PI);
                float wave   = square * 0.6f + sine * 0.25f;

                // Brief fade-in to avoid click
                float env = (i < sampleRate * 0.01f)
                    ? (float)i / (sampleRate * 0.01f)
                    : 1f;

                data[i] = wave * env * 0.8f;
            }

            var clip = AudioClip.Create("Y4NGZ_Klaxon", totalSamples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Step 1b — Atmosphere Audio
        // ─────────────────────────────────────────────────────────────────────

        // Electrical-fault burst — noise through a low-pass with a sub-bass thump.
        // Replaces the old descending sine sweep which sounded like a slide whistle.
        // No pitched tones; purely static + rumble so it reads as "something broke"
        // rather than "someone's blowing a whistle".
        private void PlayPowerDownWhine()
        {
            int   sampleRate = 44100;
            float duration   = 1.4f;
            int   samples    = (int)(sampleRate * duration);
            float[] data     = new float[samples];

            // One-pole low-pass ~400 Hz cutoff to darken the noise.
            const float lpCoef = 0.057f;
            float lpState = 0f;
            float thumpPhase = 0f;

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / samples;

                // Filtered noise — the "fault" crackle.
                float white = UnityEngine.Random.value * 2f - 1f;
                lpState += lpCoef * (white - lpState);
                float noise = lpState * 1.8f;

                // Sub-bass thump at start (~45 Hz, quick decay) — the "clunk" of
                // a breaker tripping. Short, so no sweep impression.
                thumpPhase += 45f / sampleRate;
                float thumpEnv = Mathf.Exp(-t * 6f);
                float thump = Mathf.Sin(thumpPhase * 2f * Mathf.PI) * thumpEnv * 0.6f;

                // Overall fade out across the full duration.
                float env = Mathf.Clamp01(1f - t * t);
                data[i] = (noise * 0.4f + thump) * env * 0.45f;
            }

            var clip = AudioClip.Create("Y4NGZ_PowerDown", samples, 1, sampleRate, false);
            clip.SetData(data, 0);

            var go  = new GameObject("Y4NGZ_PowerDown");
            var src = go.AddComponent<AudioSource>();
            src.spatialBlend = 0f;
            src.volume       = 0.55f;
            src.PlayOneShot(clip);
            Destroy(go, duration + 0.5f);
        }

        // Low ominous bass drone — sustained A1 (55 Hz) + E2 (82.5 Hz) fifth
        // with slow amplitude pulsing, layered with a filtered mid-band hiss so
        // there's audible atmosphere even on speakers/headphones that can't
        // reproduce the sub-bass fundamentals. Runs for the full takeover
        // duration. Previously pure-tone bass alone was inaudible on small
        // laptop speakers — the mid-band hiss (one-pole LP around 500 Hz with
        // slow modulation) gives the sequence a felt "dead air" presence.
        private void StartDrone()
        {
            int   sampleRate = 44100;
            float duration   = TakeoverBootstrap.CfgTakeoverDuration.Value + 4f; // outlast the sequence
            int   samples    = (int)(sampleRate * duration);
            float[] data     = new float[samples];
            float phase1 = 0f, phase2 = 0f;

            // One-pole low-pass for the hiss layer: y += a * (x - y).
            // coef ≈ 2π * fc / fs; for fc ≈ 500 Hz at 44100: 0.0712.
            float lpState = 0f;
            const float lpCoef = 0.0712f;

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / samples;
                phase1 += 55f  / sampleRate;   // A1 — deep bass
                phase2 += 82.5f / sampleRate;  // E2 — ominous fifth

                float bass = Mathf.Sin(phase1 * 2f * Mathf.PI) * 0.5f
                           + Mathf.Sin(phase2 * 2f * Mathf.PI) * 0.3f;

                // Mid-band filtered noise — "dead ship" wind/hiss.
                float white = UnityEngine.Random.value * 2f - 1f;
                lpState += lpCoef * (white - lpState);
                // Slow 0.4 Hz amplitude wobble on the hiss so it breathes.
                float hissAmp = 0.35f + 0.25f * Mathf.Sin(t * duration * 2f * Mathf.PI * 0.4f);
                float hiss    = lpState * hissAmp;

                float wave  = bass + hiss;

                // Slow amplitude pulse on the whole bed (~1.5 Hz)
                float pulse = 0.7f + 0.3f * Mathf.Sin(t * duration * 2f * Mathf.PI * 1.5f);

                // Fade in 0.5s, fade out 1.5s
                float env = 1f;
                if (i < sampleRate * 0.5f)
                    env = (float)i / (sampleRate * 0.5f);
                if (i > samples - (int)(sampleRate * 1.5f))
                    env = (float)(samples - i) / (sampleRate * 1.5f);

                data[i] = wave * pulse * env * 0.5f;
            }

            var clip = AudioClip.Create("Y4NGZ_Drone", samples, 1, sampleRate, false);
            clip.SetData(data, 0);

            var droneGO = new GameObject("Y4NGZ_Drone");
            DontDestroyOnLoad(droneGO);
            _droneSource = droneGO.AddComponent<AudioSource>();
            if (_droneSource == null)
            {
                TakeoverBootstrap.Log.LogWarning("[TakeoverManager] StartDrone: AddComponent<AudioSource> returned null.");
                return;
            }
            _droneSource.spatialBlend = 0f;   // 2D — must be 0 or orbit has no 3D listener
            _droneSource.volume       = 0.7f;
            _droneSource.clip         = clip;
            _droneSource.loop         = false;
            if (_droneSource.clip == null)
                TakeoverBootstrap.Log.LogWarning("[TakeoverManager] StartDrone: clip not assigned to source.");
            _droneSource.Play();
            TakeoverBootstrap.Log.LogInfo(
                $"[TakeoverManager] StartDrone: playing '{clip.name}' len={clip.length:F2}s " +
                $"spatial={_droneSource.spatialBlend:F2} vol={_droneSource.volume:F2} isPlaying={_droneSource.isPlaying}");
        }

        // ─────────────────────────────────────────────────────────────────────
        // Step 2 — HUD
        // ─────────────────────────────────────────────────────────────────────

        private void HideHUD()
        {
            if (HUDManager.Instance == null) return;

            // #451: re-entrancy guard. Both sequence variants call HideHUD, and a
            // takeover queued while one is running used to re-enter here and clear
            // the tracking lists — snapshotting the already-hidden HUD as the state
            // to restore. The registry owns the snapshot now, but a second walk
            // would still leak claims, so a live hide simply re-asserts instead.
            if (_hudHidden)
            {
                TakeoverBootstrap.Log.LogInfo(
                    $"[TakeoverManager] HideHUD: already hidden ({_suppressedHUDGroups.Count} groups, " +
                    $"{_addedHUDGroups.Count} added, {_hiddenHotbarObjects.Count} hotbar objects) — re-asserting.");
                ReassertHiddenHUD();
                return;
            }

            _hudHidden = true;
            try
            {
                _suppressedHUDGroups.Clear();
                _addedHUDGroups.Clear();

                // Walk the whole HUD canvas — not just HUDContainer. Elements like
                // the hotbar parent and third-party HUD overlays (ShadowStep's
                // [G] cooldown label, etc.) hang directly off the canvas root as
                // siblings of HUDContainer, so scoping to HUDContainer left them
                // visible during takeover.
                Transform scanRoot = HUDManager.Instance.HUDContainer != null
                    ? HUDManager.Instance.HUDContainer.transform.parent   // canvas root
                    : (HUDManager.Instance.playerScreenTexture != null
                        ? HUDManager.Instance.playerScreenTexture.canvas?.transform
                        : null);
                if (scanRoot == null) scanRoot = HUDManager.Instance.HUDContainer?.transform;
                if (scanRoot == null) return;

                // Hide every existing CanvasGroup under the canvas.
                foreach (var cg in scanRoot.GetComponentsInChildren<CanvasGroup>(true))
                {
                    HudSuppressionRegistry.Suppress(cg, HudSuppressionHolders.MonitorTakeover);
                    _suppressedHUDGroups.Add(cg);
                }

                // Some HUD roots (including third-party overlays) don't carry a
                // CanvasGroup. Add one temporarily so they hide too — recorded in
                // _addedHUDGroups and destroyed on restore.
                // Skip any child that is an ancestor of playerScreenTexture —
                // in stock LC, PST sits at Canvas/Panel/GameObject/PlayerScreen,
                // so adding a zeroed CG to 'Panel' blacks out the 3D viewport.
                Transform pstForSkip = HUDManager.Instance.playerScreenTexture != null
                    ? HUDManager.Instance.playerScreenTexture.transform : null;
                foreach (Transform child in scanRoot)
                {
                    if (child == null) continue;
                    if (child.GetComponent<CanvasGroup>() != null) continue;
                    if (pstForSkip != null && IsAncestorOrSelf(child, pstForSkip))
                    {
                        TakeoverBootstrap.Log.LogInfo(
                            $"[TakeoverManager] HideHUD: skipping '{child.name}' (ancestor of playerScreenTexture).");
                        continue;
                    }
                    var cg = child.gameObject.AddComponent<CanvasGroup>();
                    HudSuppressionRegistry.Suppress(cg, HudSuppressionHolders.MonitorTakeover);
                    _addedHUDGroups.Add(cg);
                }

                // Belt-and-suspenders for the item hotbar / toolbar: walk up from
                // itemSlotIconFrames[0] to the first ancestor with a Canvas and
                // add a zeroed CanvasGroup on it. Needed because the hotbar lives
                // on a Canvas that is not always a descendant of scanRoot
                // (varies by LC version / installed mods).
                try
                {
                    var frames = HUDManager.Instance.itemSlotIconFrames;
                    if (frames != null && frames.Length > 0)
                    {
                        foreach (var img in frames)
                        {
                            if (img == null) continue;
                            Transform walk = img.transform;
                            while (walk != null && walk.GetComponent<Canvas>() == null)
                                walk = walk.parent;
                            if (walk == null) continue;
                            // The hotbar frequently shares the same root Canvas as
                            // HUDContainer. That same Canvas also renders
                            // HUDManager.playerScreenTexture (the RawImage that
                            // displays the player camera's RenderTexture — i.e. the
                            // 3D game view). Adding a zeroed CanvasGroup to the
                            // shared root hides the entire viewport, leaving only
                            // our separately-created dialogue overlay visible.
                            // Skip when walk == scanRoot; the per-CanvasGroup pass
                            // above has already hidden the hotbar's own siblings.
                            if (walk == scanRoot)
                            {
                                TakeoverBootstrap.Log.LogInfo(
                                    "[TakeoverManager] HideHUD: hotbar canvas is the shared root — skipping to preserve player view.");
                                break;
                            }
                            HideHUDAncestor(walk);
                            break;   // one hotbar canvas is enough
                        }
                    }
                }
                catch (Exception ex2)
                {
                    TakeoverBootstrap.Log.LogWarning($"[TakeoverManager] HideHUD hotbar: {ex2.Message}");
                }

                // Per-icon hotbar hide: toggle each item slot icon + frame
                // GameObject off individually. This is the safe way to make
                // the hotbar disappear — the canvas itself is shared with the
                // player viewport, so we can't zero it as a whole. #451: the
                // round-end report deactivates these exact GameObjects too, so
                // activeSelf is snapshotted and restored by the shared registry
                // rather than by whichever of us releases last.
                try
                {
                    _hiddenHotbarObjects.Clear();
                    var hud = HUDManager.Instance;
                    if (hud != null)
                    {
                        if (hud.itemSlotIcons != null)
                        {
                            foreach (var img in hud.itemSlotIcons)
                            {
                                if (img == null) continue;
                                var go = img.gameObject;
                                HudSuppressionRegistry.SuppressObject(go, HudSuppressionHolders.MonitorTakeover);
                                _hiddenHotbarObjects.Add(go);
                            }
                        }
                        if (hud.itemSlotIconFrames != null)
                        {
                            foreach (var img in hud.itemSlotIconFrames)
                            {
                                if (img == null) continue;
                                var go = img.gameObject;
                                HudSuppressionRegistry.SuppressObject(go, HudSuppressionHolders.MonitorTakeover);
                                _hiddenHotbarObjects.Add(go);
                            }
                        }
                        TakeoverBootstrap.Log.LogInfo(
                            $"[TakeoverManager] HideHUD: hid {_hiddenHotbarObjects.Count} hotbar icon GameObjects.");
                    }
                }
                catch (Exception ex3)
                {
                    TakeoverBootstrap.Log.LogWarning($"[TakeoverManager] HideHUD hotbar icons: {ex3.Message}");
                }
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[TakeoverManager] HideHUD: {ex.Message}");
            }
        }

        // Re-entry path: everything we claimed is still claimed, so only the
        // hide itself needs re-applying (vanilla HUDManager lerps alphas back up
        // and re-activates hotbar icons on its own schedule).
        private void ReassertHiddenHUD()
        {
            try
            {
                foreach (var cg in _suppressedHUDGroups)
                    HudSuppressionRegistry.Suppress(cg, HudSuppressionHolders.MonitorTakeover);
                foreach (var cg in _addedHUDGroups)
                    HudSuppressionRegistry.Suppress(cg, HudSuppressionHolders.MonitorTakeover);
                foreach (var go in _hiddenHotbarObjects)
                    HudSuppressionRegistry.SuppressObject(go, HudSuppressionHolders.MonitorTakeover);
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[TakeoverManager] ReassertHiddenHUD: {ex.Message}");
            }
        }

        private static bool IsAncestorOrSelf(Transform potentialAncestor, Transform t)
        {
            for (Transform w = t; w != null; w = w.parent)
                if (w == potentialAncestor) return true;
            return false;
        }

        private static string GetTransformPath(Transform t)
        {
            if (t == null) return "<null>";
            var sb = new System.Text.StringBuilder(t.name);
            for (Transform p = t.parent; p != null; p = p.parent)
                sb.Insert(0, p.name + "/");
            return sb.ToString();
        }

        // Zero-out a CanvasGroup on the given transform, tracking it in the same
        // saved/added lists that RestoreHUD reads. Idempotent per-transform: if
        // a CG is already tracked (either saved or added), no duplicate entry.
        private void HideHUDAncestor(Transform t)
        {
            if (t == null) return;
            var existing = t.GetComponent<CanvasGroup>();
            if (existing != null)
            {
                if (_suppressedHUDGroups.Contains(existing)) return;   // already claimed
                HudSuppressionRegistry.Suppress(existing, HudSuppressionHolders.MonitorTakeover);
                _suppressedHUDGroups.Add(existing);
                TakeoverBootstrap.Log.LogInfo($"[TakeoverManager] HideHUD: hid existing CanvasGroup on '{t.name}'.");
            }
            else
            {
                var cg = t.gameObject.AddComponent<CanvasGroup>();
                HudSuppressionRegistry.Suppress(cg, HudSuppressionHolders.MonitorTakeover);
                _addedHUDGroups.Add(cg);
                TakeoverBootstrap.Log.LogInfo($"[TakeoverManager] HideHUD: added CanvasGroup to '{t.name}'.");
            }
        }

        // Unwinds unconditionally — not gated on HUDManager.Instance, because the
        // claims are direct component references and a takeover that ends across a
        // scene change must still hand every one of them back (#451).
        private void RestoreHUD()
        {
            if (!_hudHidden
                && _suppressedHUDGroups.Count == 0
                && _addedHUDGroups.Count == 0
                && _hiddenHotbarObjects.Count == 0)
                return;

            int groupsRestored = 0;
            int addedDestroyed = 0;
            int hotbarRestored = 0;
            try
            {
                foreach (var cg in _suppressedHUDGroups)
                {
                    if (HudSuppressionRegistry.Release(cg, HudSuppressionHolders.MonitorTakeover))
                        groupsRestored++;
                }
                _suppressedHUDGroups.Clear();

                // Strip the CanvasGroups we added so the underlying HUD roots are
                // left exactly as we found them — but only once nobody else holds
                // them, or the report's suppression would restore onto a destroyed
                // component.
                foreach (var cg in _addedHUDGroups)
                {
                    if (cg == null) continue;
                    HudSuppressionRegistry.Release(cg, HudSuppressionHolders.MonitorTakeover);
                    if (HudSuppressionRegistry.IsSuppressed(cg)) continue;
                    Destroy(cg);
                    addedDestroyed++;
                }
                _addedHUDGroups.Clear();

                // Restore hotbar item-slot GameObjects to their original
                // activeSelf state (we toggled them off individually in HideHUD).
                foreach (var go in _hiddenHotbarObjects)
                {
                    if (HudSuppressionRegistry.ReleaseObject(go, HudSuppressionHolders.MonitorTakeover))
                        hotbarRestored++;
                }
                _hiddenHotbarObjects.Clear();
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[TakeoverManager] RestoreHUD: {ex.Message}");
            }
            finally
            {
                // Whatever the registry still holds is somebody else's claim, so
                // the takeover is out of the picture either way.
                HudSuppressionRegistry.ReleaseAll(HudSuppressionHolders.MonitorTakeover);
                HudSuppressionRegistry.ReleaseAllObjects(HudSuppressionHolders.MonitorTakeover);
                _suppressedHUDGroups.Clear();
                _addedHUDGroups.Clear();
                _hiddenHotbarObjects.Clear();
                _hudHidden = false;
            }

            TakeoverBootstrap.Log.LogInfo(
                $"[TakeoverManager] RestoreHUD: groups restored={groupsRestored}, " +
                $"added groups destroyed={addedDestroyed}, hotbar objects restored={hotbarRestored}, " +
                $"still suppressed by others: groups={HudSuppressionRegistry.SuppressedGroupCount}, " +
                $"objects={HudSuppressionRegistry.SuppressedObjectCount}.");
        }

        // ─────────────────────────────────────────────────────────────────────
        // Step 3 — Video + Monitors
        // ─────────────────────────────────────────────────────────────────────

        private void SetupVideo()
        {
#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
            if (_useQuotaProgressionPayload)
            {
                var payload = Y4NGZCompany.Core.QuotaProgressionRegistry.GetCurrentPayload(DialoguePool);
                if (Y4NGZCompany.Core.QuotaProgressionRegistry.TryResolveMediaFile(payload.MediaFile, payload.MediaHash, out string path))
                {
                    string extension = System.IO.Path.GetExtension(path);
                    if (extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase))
                    {
                        SetupVideoForUrl(path, looping: Y4NGZCompany.Core.QuotaProgressionRegistry.LoopMedia);
                        return;
                    }
                    if (SetupImage(path)) return;
                }
            }
#endif
            SetupVideoFor(TakeoverBootstrap.TakeoverVideoClip, looping: true);
        }

        private void SetupVideoForUrl(string path, bool looping)
        {
            _renderTexture = new RenderTexture(1920, 1080, 0, RenderTextureFormat.ARGB32);
            _renderTexture.Create();
            _videoPlayer = gameObject.AddComponent<VideoPlayer>();
            _videoPlayer.source = VideoSource.Url;
            _videoPlayer.url = path;
            _videoPlayer.renderMode = VideoRenderMode.RenderTexture;
            _videoPlayer.targetTexture = _renderTexture;
            _videoPlayer.isLooping = looping;
#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
            _videoPlayer.audioOutputMode = Y4NGZCompany.Core.QuotaProgressionRegistry.EnableMediaAudio
                ? VideoAudioOutputMode.Direct
                : VideoAudioOutputMode.None;
#else
            _videoPlayer.audioOutputMode = VideoAudioOutputMode.None;
#endif
            _videoPlayer.playOnAwake = false;
            _videoPlayer.Prepare();
            TakeoverBootstrap.Log.LogInfo($"[TakeoverManager] Preparing configured MP4 '{System.IO.Path.GetFileName(path)}'.");
        }

        private bool SetupImage(string path)
        {
            try
            {
                byte[] bytes = System.IO.File.ReadAllBytes(path);
                if (bytes.Length > 32 * 1024 * 1024)
                {
                    TakeoverBootstrap.Log.LogWarning("[TakeoverManager] Configured image exceeds the 32 MB limit; using bundled video.");
                    return false;
                }
                _customImageTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!_customImageTexture.LoadImage(bytes, markNonReadable: false))
                    return false;
                _customImageTexture.name = "Y4NGZ_CustomTakeoverImage";
                _renderTexture = new RenderTexture(1920, 1080, 0, RenderTextureFormat.ARGB32);
                _renderTexture.Create();
                Graphics.Blit(_customImageTexture, _renderTexture);
                TakeoverBootstrap.Log.LogInfo($"[TakeoverManager] Loaded configured image '{System.IO.Path.GetFileName(path)}'.");
                return true;
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[TakeoverManager] Configured image failed: {ex.Message}");
                return false;
            }
        }

        // Shared video-setup path so the Mask Man sequence can reuse the same
        // RT/VideoPlayer plumbing with a different clip and looping behaviour.
        private void SetupVideoFor(VideoClip clip, bool looping)
        {
            if (clip == null) return;

            _renderTexture = new RenderTexture(1920, 1080, 0, RenderTextureFormat.ARGB32);
            _renderTexture.Create();
            TakeoverBootstrap.Log.LogInfo(
                $"[Diag/RT] constructed: id={_renderTexture.GetInstanceID()} " +
                $"size={_renderTexture.width}x{_renderTexture.height} fmt={_renderTexture.format} name='{_renderTexture.name}'");

            _videoPlayer = gameObject.AddComponent<VideoPlayer>();
            _videoPlayer.clip            = clip;
            _videoPlayer.renderMode      = VideoRenderMode.RenderTexture;
            _videoPlayer.targetTexture   = _renderTexture;
            _videoPlayer.isLooping       = looping;
            _videoPlayer.audioOutputMode = VideoAudioOutputMode.None;
            _videoPlayer.playOnAwake     = false;
            TakeoverBootstrap.Log.LogInfo(
                $"[Diag/RT] VP.targetTexture id={(_videoPlayer.targetTexture != null ? _videoPlayer.targetTexture.GetInstanceID().ToString() : "NULL")} " +
                $"match={_videoPlayer.targetTexture == _renderTexture} clip='{(_videoPlayer.clip != null ? _videoPlayer.clip.name : "null")}'");
            _videoPlayer.Prepare();
        }

        // Wait for the VideoPlayer to decode its first frame into the RT.
        // WaitForEndOfFrame ensures the render pipeline has fully flushed before
        // we hand the RT off to monitor materials (plain yield return null fires
        // before rendering completes, leaving the RT empty/green).
        private IEnumerator WaitForVideoPrepared()
        {
            if (_videoPlayer == null) yield break;

            float timeout = 4f, elapsed = 0f;
            while (!_videoPlayer.isPrepared && elapsed < timeout)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }

            if (!_videoPlayer.isPrepared)
            {
                TakeoverBootstrap.Log.LogWarning("[TakeoverManager] Configured video did not prepare in time; using bundled takeover video.");
                Destroy(_videoPlayer);
                _videoPlayer = null;
                if (_renderTexture != null)
                {
                    _renderTexture.Release();
                    Destroy(_renderTexture);
                    _renderTexture = null;
                }
                SetupVideoFor(TakeoverBootstrap.TakeoverVideoClip, looping: true);
                if (_videoPlayer == null) yield break;
                elapsed = 0f;
                while (!_videoPlayer.isPrepared && elapsed < timeout)
                {
                    elapsed += Time.deltaTime;
                    yield return null;
                }
                if (!_videoPlayer.isPrepared) yield break;
            }

            _videoPlayer.Play();

            // Give the VideoPlayer time to actually render frames into the RT.
            // WaitForEndOfFrame alone isn't always sufficient on slower hardware —
            // the extra 0.5s guarantees actual pixel data is present before we
            // hand the RT to monitor materials (otherwise the RT shows as green).
            yield return new WaitForEndOfFrame();
            yield return new WaitForSeconds(0.5f);
        }

        private void OverrideMonitors()
        {
            _overriddenRenderers.Clear();
            _savedHDRPState.Clear();
            _topMonitorOverlayImages.Clear();
            _disabledComponents.Clear();
            _disabledMonitorGraphics.Clear();
            _videoReelRawImage = null;

            var sor = StartOfRound.Instance;
            if (sor == null || _renderTexture == null) return;

            // ── A) Top monitors ────────────────────────────────────────────────────
            // The top monitors are WorldSpace canvas elements. The BG Image components
            // (profitQuotaMonitorBGImage, deadlineMonitorBGImage) are RectTransforms
            // that are sized and positioned to match EXACTLY the physical screen face
            // of each monitor. We place a RawImage at the same RectTransform as each BG
            // so the video fits pixel-perfectly within the monitor boundaries.
            //
            // We do NOT override the Cube mesh mainTexture because that mesh covers the
            // full bezel/surround area, causing the video to bleed outside the screen face.
            try
            {
                // Resolve what is actually ON the monitor face. With
                // GeneralImprovements installed the visible quota/deadline
                // graphics are clones ('ProfitQuotaBG5', …), not the vanilla
                // StartOfRound references — disabling only the vanilla ones
                // left the quota counter reading through the whole takeover.
                Image profitBG            = ResolveVisibleMonitorGraphic(sor, sor.profitQuotaMonitorBGImage, "ProfitQuotaBG");
                Image deadlineBG          = ResolveVisibleMonitorGraphic(sor, sor.deadlineMonitorBGImage,    "DeadlineBG");
                TextMeshProUGUI profitTx  = ResolveVisibleMonitorGraphic(sor, sor.profitQuotaMonitorText,    "ProfitQuotaText");
                TextMeshProUGUI deadlineTx = ResolveVisibleMonitorGraphic(sor, sor.deadlineMonitorText,      "DeadlineText");

                DisableMonitorGraphic(sor.profitQuotaMonitorText);
                DisableMonitorGraphic(sor.profitQuotaMonitorBGImage);
                DisableMonitorGraphic(sor.deadlineMonitorText);
                DisableMonitorGraphic(sor.deadlineMonitorBGImage);
                DisableMonitorGraphic(profitTx);
                DisableMonitorGraphic(profitBG);
                DisableMonitorGraphic(deadlineTx);
                DisableMonitorGraphic(deadlineBG);

                _topMonitorOverlayImages.Clear();

                // Place a video RawImage exactly where each BG Image sits.
                // CopyRectTransform clones anchorMin/Max, pivot, anchoredPosition, sizeDelta.
                // Anchor to the VISIBLE graphic — the vanilla rect may be a
                // hidden off-face canvas when clones are in play.
                AddOverlayMatchingBG(profitBG);
                AddOverlayMatchingBG(deadlineBG);
                if (profitBG != sor.profitQuotaMonitorBGImage)
                    AddOverlayMatchingBG(sor.profitQuotaMonitorBGImage);
                if (deadlineBG != sor.deadlineMonitorBGImage)
                    AddOverlayMatchingBG(sor.deadlineMonitorBGImage);

                TakeoverBootstrap.Log.LogInfo(
                    $"[TakeoverManager] Top monitor overlays added: {_topMonitorOverlayImages.Count} " +
                    $"(profit='{(profitBG != null ? profitBG.name : "<none>")}', " +
                    $"deadline='{(deadlineBG != null ? deadlineBG.name : "<none>")}', " +
                    $"graphics disabled: {_disabledMonitorGraphics.Count}).");
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[TakeoverManager] Top monitor override: {ex.Message}");
            }

            // ── B) Bottom-left: pin MapScreenVideo RT to our Y4NGZ content ───────
            // Previous attempts (stopping VP, swapping its clip, redirecting a
            // RawImage) all failed — the bottom-left monitor consistently showed
            // green. Green means the RT contents never became our video.
            //
            // New approach: stop the VP entirely and Graphics.Blit our RT into
            // MapScreenVideo on every LateUpdate via a coroutine. Whatever reads
            // MapScreenVideo (RawImage, mesh instance material, etc.) will then
            // display Y4NGZ without us needing to know which path drives the mesh.
            try
            {
                _levelDescWasEnabled = SetEnabled(sor.screenLevelDescription, false);

                if (sor.screenLevelVideoReel != null)
                {
                    var vr = sor.screenLevelVideoReel;
                    _savedVideoClip    = vr.clip;
                    _savedVideoLooping = vr.isLooping;
                    _savedVideoPlaying = vr.isPlaying;

                    // Capture the VP's target RT before stopping so we can blit into it.
                    _mapScreenRT = vr.targetTexture;
                    vr.Stop();
                }

                if (_mapScreenRT != null && _renderTexture != null)
                {
                    _mapBlitCoroutine = StartCoroutine(BlitMapScreenLoop());
                    TakeoverBootstrap.Log.LogInfo(
                        $"[TakeoverManager] Pinning MapScreenVideo RT ({_mapScreenRT.width}x{_mapScreenRT.height}) to Y4NGZ via per-frame Blit.");
                }

                // Belt-and-suspenders: if a RawImage explicitly references
                // MapScreenVideo (by name), redirect it to our RT as well.
                var mapScreenUI = GameObject.Find("Systems/GameSystems/ItemSystems/MapScreenUI");
                if (mapScreenUI != null)
                {
                    foreach (var ri in mapScreenUI.GetComponentsInChildren<RawImage>(true))
                    {
                        if (ri.texture != null && ri.texture.name == "MapScreenVideo")
                        {
                            _videoReelRawImage      = ri;
                            _savedVideoReelTexture   = ri.texture;
                            ri.texture               = _renderTexture;
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[TakeoverManager] Bottom-left override: {ex.Message}");
            }

            // ── MonitorWall hierarchy dump ─────────────────────────────────────
            // Print every descendant of MonitorWall so we can verify exact names
            // of each monitor mesh (top-left/right, bottom-left/right, 5th screen).
            try
            {
                var mwDump = GameObject.Find("Environment/HangarShip/ShipModels2b/MonitorWall");
                if (mwDump != null)
                {
                    TakeoverBootstrap.Log.LogInfo("[TakeoverManager] --- MonitorWall hierarchy dump ---");
                    DumpHierarchy(mwDump.transform, 0);
                    TakeoverBootstrap.Log.LogInfo("[TakeoverManager] --- end MonitorWall dump ---");
                }
                else
                    TakeoverBootstrap.Log.LogWarning("[TakeoverManager] MonitorWall not found for hierarchy dump.");
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[TakeoverManager] MonitorWall dump: {ex.Message}");
            }

            // ── C) Bottom-left: Cube.001 mesh (mapScreen) ────────────────────────
            // The mapScreen is driven by a ManualCameraRenderer that rewrites
            // mesh material.mainTexture every frame. We must disable that MCR
            // BEFORE overriding the texture, otherwise it reassigns the camera's
            // RT on the very next Update and wins.
            try
            {
                var cube001 = GameObject.Find(
                    "Environment/HangarShip/ShipModels2b/MonitorWall/Cube.001");
                if (cube001 != null)
                {
                    var mr = cube001.GetComponent<MeshRenderer>();
                    if (mr != null && !AlreadyOverridden(mr))
                    {
                        // Disable the mapScreen MCR (the one that drives Cube.001).
                        // Track in _disabledComponents for restore-time re-enable.
                        if (sor != null && sor.mapScreen != null)
                        {
                            _disabledComponents.Add((sor.mapScreen, sor.mapScreen.enabled));
                            sor.mapScreen.enabled = false;
                            TakeoverBootstrap.Log.LogInfo(
                                $"[TakeoverManager] Cube.001: disabled sor.mapScreen MCR on '{sor.mapScreen.gameObject.name}'.");
                        }
                        else
                        {
                            TakeoverBootstrap.Log.LogInfo("[TakeoverManager] Cube.001: sor.mapScreen null — relying on global MCR disable.");
                        }

                        Texture origTex = mr.sharedMaterial != null ? mr.sharedMaterial.mainTexture : null;
                        _overriddenRenderers.Add((mr, origTex));
                        ApplyMonitorOverride(mr);
                        TakeoverBootstrap.Log.LogInfo("[TakeoverManager] Cube.001 overridden via HDRP write.");
                    }
                }
                else
                    TakeoverBootstrap.Log.LogWarning("[TakeoverManager] Cube.001 not found.");
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[TakeoverManager] Bottom-left override: {ex.Message}");
            }

            // ── C2) SingleScreen by path (confirmed by MonitorDebugger) ────────────
            // This is the remaining monitor mesh in MonitorWall, identified as
            // "SingleScreen" (not Cube.002/003 as originally expected).
            try
            {
                var singleScreen = GameObject.Find(
                    "Environment/HangarShip/ShipModels2b/MonitorWall/SingleScreen");
                if (singleScreen != null)
                {
                    var mr = singleScreen.GetComponent<MeshRenderer>();
                    if (mr != null && !AlreadyOverridden(mr))
                    {
                        Texture origTex = mr.sharedMaterial != null ? mr.sharedMaterial.mainTexture : null;
                        _overriddenRenderers.Add((mr, origTex));
                        ApplyMonitorOverride(mr);
                        TakeoverBootstrap.Log.LogInfo("[TakeoverManager] SingleScreen overridden.");
                    }
                }
                else
                    TakeoverBootstrap.Log.LogWarning("[TakeoverManager] SingleScreen not found.");
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[TakeoverManager] SingleScreen override: {ex.Message}");
            }

            // ── D) MonitorWall brute-force: catches any remaining screens ────────
            // Cube, Cube.001, and SingleScreen are already handled above.
            // The top-right and bottom-left mesh faces are siblings inside MonitorWall
            // (likely Cube.002, Cube.003, etc.) — override ALL MeshRenderers there.
            // Also catches OpenBodyCams BodyCamOverlayMesh and any mod-injected overlays.
            // Gated on CfgOverrideFifthMonitor so users can disable if it grabs too much.
            try
            {
                var monitorWall = GameObject.Find(
                    "Environment/HangarShip/ShipModels2b/MonitorWall");

                if (monitorWall != null && TakeoverBootstrap.CfgOverrideFifthMonitor.Value)
                {
                    foreach (var r in monitorWall.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        if (r == null || AlreadyOverridden(r)) continue;
                        if (!IsMonitorScreen(r)) continue;   // skip buttons, BodyCam overlay, etc.
                        if (!MatchesAdditionalMonitorFilter(r)) continue;
                        try
                        {
                            Texture origTex = r.sharedMaterial != null ? r.sharedMaterial.mainTexture : null;
                            _overriddenRenderers.Add((r, origTex));
                            ApplyMonitorOverride(r);
                            TakeoverBootstrap.Log.LogInfo(
                                $"[TakeoverManager] Fifth monitor override: {GetHierarchyPath(r.transform)}");
                        }
                        catch { }
                    }
                }
                else if (monitorWall != null)
                {
                    TakeoverBootstrap.Log.LogInfo("[TakeoverManager] Fifth-monitor pass skipped (CfgOverrideFifthMonitor=false).");
                }

                // Ship-wide RT scan REMOVED — it was hitting BodyCamOverlayMesh(Clone)
                // (an OpenBodyCams overlay) whose custom shader renders black when
                // fed our RenderTexture, and which overlays the bottom-left monitor
                // region, causing all monitors to appear black during takeover.
                // If we ever need to catch a different RT-backed overlay again, add
                // an explicit allow-list here rather than a generic "any RT" scan.
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[TakeoverManager] MonitorWall/RT scan: {ex.Message}");
            }

            // ── E) Disable ManualCameraRenderer components entirely ────────────
            // Disabling just the cameras wasn't enough — the component's
            // Update/LateUpdate keeps resetting mesh material.mainTexture to the
            // camera's targetTexture every frame, overwriting our overrides.
            // Disabling the entire MonoBehaviour stops all of that.
            // NOTE: do NOT clear _disabledComponents here — section C may already
            // have recorded sor.mapScreen with its original enabled state.
            try
            {
                int added = 0;
                foreach (var mcr in FindObjectsOfType<ManualCameraRenderer>())
                {
                    if (mcr == null) continue;
                    if (AlreadyDisabled(mcr)) { mcr.enabled = false; continue; }
                    _disabledComponents.Add((mcr, mcr.enabled));
                    mcr.enabled = false;
                    added++;
                }
                TakeoverBootstrap.Log.LogInfo(
                    $"[TakeoverManager] Disabled {_disabledComponents.Count} ManualCameraRenderer components (+{added} this pass).");
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[TakeoverManager] MCR disable: {ex.Message}");
            }

            // Post-override summary — flat list of every renderer we're driving.
            try
            {
                var names = new List<string>();
                foreach (var (r, _) in _overriddenRenderers)
                    if (r != null) names.Add(r.gameObject.name);
                TakeoverBootstrap.Log.LogInfo(
                    $"[TakeoverManager] Override summary: {string.Join(", ", names)}");
            }
            catch { }

            TakeoverBootstrap.Log.LogInfo(
                $"[TakeoverManager] Override complete. MeshRenderers: {_overriddenRenderers.Count}, " +
                $"Canvas overlays: {_topMonitorOverlayImages.Count}, " +
                $"VideoReel RawImage: {(_videoReelRawImage != null ? "found" : "missing")}");

            StartCoroutine(VerifyOverridesAfterDelay());
        }

        private IEnumerator DiagVideoStateLoop()
        {
            if (_videoPlayer == null) yield break;
            while (_takeoverActive && _videoPlayer != null)
            {
                TakeoverBootstrap.Log.LogInfo(
                    $"[Diag/Video] isPrepared={_videoPlayer.isPrepared} isPlaying={_videoPlayer.isPlaying} " +
                    $"isPaused={_videoPlayer.isPaused} frame={_videoPlayer.frame}/{_videoPlayer.frameCount} " +
                    $"time={_videoPlayer.time:F2} clip='{(_videoPlayer.clip != null ? _videoPlayer.clip.name : "null")}' " +
                    $"url='{_videoPlayer.url}' targetTex-id={(_videoPlayer.targetTexture != null ? _videoPlayer.targetTexture.GetInstanceID().ToString() : "NULL")} " +
                    $"rt-id={(_renderTexture != null ? _renderTexture.GetInstanceID().ToString() : "NULL")}");
                yield return new WaitForSeconds(1f);
            }
        }

        private IEnumerator DiagRTReadbackAfterDelay(float delay)
        {
            yield return new WaitForSeconds(delay);
            if (_renderTexture == null)
            {
                TakeoverBootstrap.Log.LogInfo("[Diag/RT] readback: _renderTexture is null");
                yield break;
            }
            yield return new WaitForEndOfFrame();
            try
            {
                var prev = RenderTexture.active;
                RenderTexture.active = _renderTexture;
                var sample = new Texture2D(4, 4, TextureFormat.RGB24, false);
                sample.ReadPixels(new Rect(0, 0, 4, 4), 0, 0);
                sample.Apply();
                RenderTexture.active = prev;

                Color avg = Color.black;
                var pixels = sample.GetPixels();
                foreach (var p in pixels) avg += p;
                avg /= pixels.Length;
                Destroy(sample);

                string diagnosis =
                    (avg.r > 0.9f && avg.g > 0.9f && avg.b > 0.9f) ? "WHITE (RT empty — video not decoding)" :
                    (avg.r < 0.05f && avg.g < 0.05f && avg.b < 0.05f) ? "BLACK (RT cleared/uninitialized)" :
                    "HAS COLOR (video decoding into RT)";
                TakeoverBootstrap.Log.LogInfo(
                    $"[Diag/RT] readback at t={delay}s: avg=({avg.r:F3},{avg.g:F3},{avg.b:F3}) — {diagnosis}");
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[Diag/RT] readback failed: {ex.Message}");
            }
        }

        private IEnumerator VerifyOverridesAfterDelay()
        {
            yield return new WaitForSeconds(2.0f);
            foreach (var (r, _) in _overriddenRenderers)
            {
                if (r == null) continue;
                Material mat;
                try { mat = r.material; } catch { continue; }
                if (mat == null) continue;
                Texture bc = mat.HasProperty("_BaseColorMap") ? mat.GetTexture("_BaseColorMap") : null;
                Texture em = mat.HasProperty("_EmissiveColorMap") ? mat.GetTexture("_EmissiveColorMap") : null;
                Texture mt = mat.mainTexture;
                bool bcIsOurs = bc == _renderTexture;
                bool emIsOurs = em == _renderTexture;
                TakeoverBootstrap.Log.LogInfo(
                    $"[Diag/Post] '{r.gameObject.name}' shader='{mat.shader.name}' " +
                    $"_BaseColorMap={(bc != null ? bc.name : "null")} (ours={bcIsOurs}) " +
                    $"_EmissiveColorMap={(em != null ? em.name : "null")} (ours={emIsOurs}) " +
                    $"mainTex={(mt != null ? mt.name : "null")}");
            }
        }

        // Switch a quota/deadline graphic off for the takeover, remembering its
        // previous state. Ignores duplicates so passing both the vanilla
        // reference and a clone that resolved to the same object is harmless.
        private void DisableMonitorGraphic(Behaviour graphic)
        {
            if (graphic == null) return;
            for (int i = 0; i < _disabledMonitorGraphics.Count; i++)
                if (_disabledMonitorGraphics[i].graphic == graphic) return;

            _disabledMonitorGraphics.Add((graphic, graphic.enabled));
            graphic.enabled = false;
        }

        // Mirrors ShipMonitorStyler.ResolveDisplaySources: prefer the visible
        // monitor-wall clone (GeneralImprovements names them 'ProfitQuotaBG5',
        // 'DeadlineText6', …) over the vanilla StartOfRound reference, falling
        // back to the vanilla one when no clone exists. Kept local rather than
        // calling into ShipSystems.Layout so the takeover stays reflection-only
        // coupled to that assembly, like ShipSystemsTakeoverBridge.
        private static T ResolveVisibleMonitorGraphic<T>(StartOfRound sor, T fallback, string namePrefix)
            where T : Behaviour
        {
            try
            {
                Transform container = sor != null && sor.profitQuotaMonitorBGImage != null
                    ? sor.profitQuotaMonitorBGImage.transform.parent
                    : null;
                if (container == null) return fallback;

                T best = null;
                int bestScore = int.MinValue;
                foreach (var candidate in container.GetComponentsInChildren<T>(true))
                {
                    if (candidate == null || candidate == fallback ||
                        !candidate.name.StartsWith(namePrefix, StringComparison.OrdinalIgnoreCase))
                        continue;

                    int score = 0;
                    if (candidate.gameObject.activeInHierarchy) score += 4;
                    if (candidate.gameObject.activeSelf)        score += 2;
                    if (candidate.enabled)                      score += 1;
                    if (score > bestScore) { best = candidate; bestScore = score; }
                }

                return best != null ? best : fallback;
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning(
                    $"[TakeoverManager] Monitor clone resolve for '{namePrefix}' failed: {ex.Message}");
                return fallback;
            }
        }

        // Creates a RawImage child positioned and sized to exactly match a source
        // Image component's RectTransform — used to overlay video on each top monitor
        // face without bleeding onto the bezel.
        private void AddOverlayMatchingBG(Image bgImage)
        {
            if (bgImage == null || _renderTexture == null) return;
            var srcRect = bgImage.rectTransform;

            var overlayGO = new GameObject("Y4NGZ_MonitorOverlay");
            overlayGO.transform.SetParent(srcRect.parent, false);

            var rt = overlayGO.AddComponent<RectTransform>();
            rt.anchorMin        = srcRect.anchorMin;
            rt.anchorMax        = srcRect.anchorMax;
            rt.pivot            = srcRect.pivot;
            rt.anchoredPosition = srcRect.anchoredPosition;
            rt.sizeDelta        = srcRect.sizeDelta;
            rt.localScale       = Vector3.one;

            var ri = overlayGO.AddComponent<RawImage>();
            ri.texture = _renderTexture;
            ri.color   = Color.white;
            _topMonitorOverlayImages.Add(ri);
        }

        // Bind the takeover RT to every property a monitor material might sample
        // from. The ship's monitors use HDRP/Lit, which reads _BaseColorMap (not
        // _MainTex). We also write emissive so the screens self-illuminate in
        // dim lighting — unlit HDRP albedo reads near-black in the dimmed ship.
        //
        // Saves originals the first time per renderer into _savedHDRPState so
        // RestoreAll can revert cleanly.
        private void ApplyMonitorOverride(MeshRenderer mr)
        {
            if (mr == null || _renderTexture == null) return;

            // Override every material slot — this is what gives us 10/10 monitor
            // coverage on Cube.001 (multi-screen mesh). Slot-filtering by name
            // breaks coverage because the other screen submeshes don't share
            // the literal "TerminalTex" name on their material.
            Material[] mats;
            try { mats = mr.materials; } catch { return; }
            if (mats == null || mats.Length == 0) return;

            // ── Diagnostic: dump per-slot material + main texture identity. ──
            // Non-destructive. Used to figure out which slots are screens vs.
            // chassis/frame, so we can write a precise filter for the white-
            // mesh issue without losing monitor coverage.
            try
            {
                var shared = mr.sharedMaterials;
                TakeoverBootstrap.Log.LogInfo($"[Diag/Slots] '{mr.name}' slotCount={mats.Length}");
                for (int i = 0; i < mats.Length; i++)
                {
                    string smName = (shared != null && i < shared.Length && shared[i] != null) ? shared[i].name : "<null>";
                    var m = mats[i];
                    string mName = m != null ? m.name : "<null>";
                    string shader = (m != null && m.shader != null) ? m.shader.name : "<null>";
                    Texture origMain = null;
                    try { if (shared != null && i < shared.Length && shared[i] != null) origMain = shared[i].mainTexture; } catch { }
                    Texture origBC = null;
                    try { if (shared != null && i < shared.Length && shared[i] != null && shared[i].HasProperty("_BaseColorMap")) origBC = shared[i].GetTexture("_BaseColorMap"); } catch { }
                    string mainName = origMain != null ? $"{origMain.GetType().Name}:{origMain.name}" : "<none>";
                    string bcName   = origBC   != null ? $"{origBC.GetType().Name}:{origBC.name}"     : "<none>";
                    TakeoverBootstrap.Log.LogInfo($"[Diag/Slots]   slot[{i}] sharedMat='{smName}' instMat='{mName}' shader='{shader}' mainTex={mainName} _BaseColorMap={bcName}");
                }
            }
            catch (Exception ex) { TakeoverBootstrap.Log.LogWarning($"[Diag/Slots] dump failed for '{mr.name}': {ex.Message}"); }

            if (!_savedHDRPState.ContainsKey(mr))
            {
                var saved = new (bool, Texture, Texture, Texture, Texture, Color, bool, bool)[mats.Length];
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null) continue;
                    // Slots 1/2 (HDRP/Unlit camera screens) have their own
                    // mainTexture (mapTexture / shipScreen1 / shipScreen2) —
                    // we must save it per-slot so RestoreAll can rebind the
                    // correct camera RT instead of reverting them all to the
                    // slot-0 sharedMaterial texture.
                    Texture origMain = null;
                    try { origMain = m.mainTexture; } catch { }
                    Texture origBC  = m.HasProperty("_BaseColorMap")     ? m.GetTexture("_BaseColorMap")     : null;
                    Texture origUC  = m.HasProperty("_UnlitColorMap")    ? m.GetTexture("_UnlitColorMap")    : null;
                    Texture origEm  = m.HasProperty("_EmissiveColorMap") ? m.GetTexture("_EmissiveColorMap") : null;
                    Color   origEmC = m.HasProperty("_EmissiveColor")    ? m.GetColor("_EmissiveColor")      : Color.black;
                    bool hadEmission    = m.IsKeywordEnabled("_EMISSION");
                    bool hadEmissiveMap = m.IsKeywordEnabled("_EMISSIVE_COLOR_MAP");
                    saved[i] = (true, origMain, origBC, origUC, origEm, origEmC, hadEmission, hadEmissiveMap);
                }
                _savedHDRPState[mr] = saved;
            }

            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                if (m == null) continue;

                // The white frame surrounding the monitors comes from bezel
                // triangles in slot 0 (HDRP/Lit "TerminalTex") sampling bright
                // pixels of the Y4NGZ video. The bezel and the small in-frame
                // monitors share that submesh, so we can't skip slot 0
                // entirely without losing coverage.
                //
                // Trick: on HDRP/Lit slots, leave _BaseColorMap (the surface's
                // visible albedo) UNTOUCHED — that's what carries the chassis/
                // bezel art. We only paint the video into _EmissiveColorMap
                // with a moderate emissive multiplier. Result: bezel stays
                // looking like vanilla ship metal, and the small TerminalTex
                // screens still glow with the Y4NGZ feed via emissive.
                //
                // HDRP/Unlit slots (slots 1/2 on Cube.001 / Cube / SingleScreen)
                // are the actual large monitor TV screens — those still get the
                // full mainTexture + _BaseColorMap + bright emissive override
                // so they remain crisp and bright.
                string shaderName = (m.shader != null) ? m.shader.name : string.Empty;
                bool isHDRPLit = shaderName.IndexOf("HDRP/Lit", StringComparison.Ordinal) >= 0;
                bool isShipSystemsPowerMaterial = IsShipSystemsPowerMaterial(m);

                if (isHDRPLit && !isShipSystemsPowerMaterial)
                {
                    // Skip HDRP/Lit slot 0 entirely — that submesh contains
                    // both the bezel/chassis triangles AND the small Terminal-
                    // Tex monitor screens, sharing one material. Any emissive
                    // we write here makes the bezel UVs bloom white because
                    // they sample bright pixels of the Y4NGZ video. The unlit
                    // slots (slots 1/2 of Cube/Cube.001/SingleScreen) carry
                    // the actual large-monitor TV screens, and the top-
                    // monitor RawImage overlays cover the remaining screens.
                    // Net result: clean vanilla bezel, no white frame.
                    //
                    // saved[i].overridden was set true above; flip it false
                    // so RestoreAll doesn't try to write back state we never
                    // touched (it'd be a no-op but keeps the audit clean).
                    if (_savedHDRPState.TryGetValue(mr, out var savedSlots) &&
                        savedSlots != null && i < savedSlots.Length)
                    {
                        var s = savedSlots[i];
                        s.overridden = false;
                        savedSlots[i] = s;
                    }
                }
                else
                {
                    // Unlit (large monitor) — full takeover.
                    try { m.mainTexture = _renderTexture; } catch { }
                    if (m.HasProperty("_BaseColorMap"))     m.SetTexture("_BaseColorMap", _renderTexture);
                    if (m.HasProperty("_UnlitColorMap"))    m.SetTexture("_UnlitColorMap", _renderTexture);
                    if (m.HasProperty("_EmissiveColorMap")) m.SetTexture("_EmissiveColorMap", _renderTexture);
                    if (m.HasProperty("_EmissiveColor"))    m.SetColor("_EmissiveColor", Color.white * 1.5f);
                    m.EnableKeyword("_EMISSION");
                    m.EnableKeyword("_EMISSIVE_COLOR_MAP");
                }
            }
        }

        private bool AlreadyOverridden(MeshRenderer r)
        {
            foreach (var (existing, _) in _overriddenRenderers)
                if (existing == r) return true;
            return false;
        }

        private bool AlreadyDisabled(Behaviour b)
        {
            foreach (var (existing, _) in _disabledComponents)
                if (existing == b) return true;
            return false;
        }

        // True only for renderers that actually look like monitor screens —
        // i.e. their shared material is "TerminalTex" (the shared LC monitor
        // material). This excludes the red/grey buttons, their wood trim cubes,
        // and the OpenBodyCams BodyCamOverlayMesh(Clone).
        private static bool IsShipSystemsPowerMaterial(Material material)
        {
            if (material == null) return false;

            string materialName = material.name ?? string.Empty;
            if (materialName.IndexOf("LGUShipPower", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            Texture main = null;
            try { main = material.mainTexture; } catch { }
            if (IsShipSystemsPowerTexture(main)) return true;

            if (material.HasProperty("_BaseColorMap") && IsShipSystemsPowerTexture(material.GetTexture("_BaseColorMap")))
                return true;
            if (material.HasProperty("_UnlitColorMap") && IsShipSystemsPowerTexture(material.GetTexture("_UnlitColorMap")))
                return true;
            if (material.HasProperty("_EmissiveColorMap") && IsShipSystemsPowerTexture(material.GetTexture("_EmissiveColorMap")))
                return true;

            return false;
        }

        private static bool IsShipSystemsPowerTexture(Texture texture)
        {
            return texture != null
                && string.Equals(texture.name, "LGUShipSystems_PowerMonitorRT", StringComparison.Ordinal);
        }

        // Internal, not private: the ceremony's camera-monitor binding applies
        // the same exclusion when it scans the wall, and two hand-maintained
        // copies of this list would drift apart.
        internal static bool IsShipSystemsClaimOwnedMaterial(Material material)
        {
            if (material == null) return false;

            string materialName = material.name ?? string.Empty;
            if (materialName.IndexOf("LGUShipPower", StringComparison.OrdinalIgnoreCase) >= 0 ||
                materialName.IndexOf("LGUShipSystems_MonitorRowFace", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            Texture main = null;
            try { main = material.mainTexture; } catch { }
            string textureName = main != null ? main.name ?? string.Empty : string.Empty;
            return string.Equals(textureName, "LGUShipSystems_PowerMonitorRT", StringComparison.Ordinal) ||
                   string.Equals(textureName, "LGUShipSystems_MonitorRowStripRT", StringComparison.Ordinal);
        }

        private static bool IsMonitorScreen(MeshRenderer r)
        {
            if (r == null) return false;
            var mat = r.sharedMaterial;
            if (mat == null) return false;

            // These face-only renderers are painted by the ShipSystems claim
            // handoff. Returning false here is an explicit recognition path,
            // preventing the brute-force pass from saving or overriding them a
            // second time.
            if (IsShipSystemsClaimOwnedMaterial(mat)) return false;

            var name = r.gameObject.name;
            if (name.Contains("BodyCam") || name.Contains("Button") ||
                name.Contains("Overlay")) return false;
            if (IsShipSystemsPowerMaterial(mat)) return true;
            // Material instances get an "(Instance)" suffix; StartsWith handles both.
            return mat.name.StartsWith("TerminalTex", StringComparison.Ordinal);
        }

        private static bool MatchesAdditionalMonitorFilter(MeshRenderer renderer)
        {
            string configured = TakeoverBootstrap.CfgAdditionalMonitorNameTokens?.Value;
            if (string.IsNullOrWhiteSpace(configured)) return true;

            string path = GetHierarchyPath(renderer.transform);
            string[] tokens = configured.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < tokens.Length; i++)
            {
                string token = tokens[i].Trim();
                if (token.Length > 0 && path.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }

            return false;
        }

        private static void DumpHierarchy(Transform t, int depth)
        {
            if (t == null || depth > 6) return;
            string indent = new string(' ', depth * 2);
            var mr = t.GetComponent<MeshRenderer>();
            string texName = "<none>";
            string texType = "";
            if (mr != null && mr.sharedMaterial != null && mr.sharedMaterial.mainTexture != null)
            {
                texName = mr.sharedMaterial.mainTexture.name;
                texType = " " + mr.sharedMaterial.mainTexture.GetType().Name;
            }
            TakeoverBootstrap.Log.LogInfo(
                $"[TakeoverManager]   {indent}{t.name}  (MR={(mr != null ? "Y" : "N")} tex={texName}{texType})");
            for (int i = 0; i < t.childCount; i++)
                DumpHierarchy(t.GetChild(i), depth + 1);
        }

        private static string GetHierarchyPath(Transform t)
        {
            if (t == null) return "<null>";
            var stack = new List<string>();
            while (t != null) { stack.Add(t.name); t = t.parent; }
            stack.Reverse();
            return string.Join("/", stack);
        }

        // ─────────────────────────────────────────────────────────────────────
        // Step 3b — MapScreenVideo RT pinning
        // ─────────────────────────────────────────────────────────────────────

        // Every end-of-frame, blit our Y4NGZ RT into the game's MapScreenVideo RT
        // so the bottom-left monitor mesh (and any RawImage referencing the RT)
        // shows Y4NGZ content. Runs until the takeover ends; VP is stopped, so
        // nothing else is writing to MapScreenVideo during the blit window.
        private IEnumerator BlitMapScreenLoop()
        {
            var eof = new WaitForEndOfFrame();
            bool logged = false;
            while (_takeoverActive && _mapScreenRT != null && _renderTexture != null)
            {
                yield return eof;
                if (!logged)
                {
                    TakeoverBootstrap.Log.LogInfo(
                        $"[Diag/Blit] first blit: src=_renderTexture(id={_renderTexture.GetInstanceID()} {_renderTexture.width}x{_renderTexture.height}) " +
                        $"dst=_mapScreenRT(id={_mapScreenRT.GetInstanceID()} {_mapScreenRT.width}x{_mapScreenRT.height})");
                    logged = true;
                }
                try { Graphics.Blit(_renderTexture, _mapScreenRT); }
                catch { }
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // Step 4 — Mumble Audio
        // ─────────────────────────────────────────────────────────────────────

        private IEnumerator PlayMumbleSequence()
        {
            // Pool is chosen once per takeover: an override that finishes
            // decoding mid-sequence waits for the next takeover rather than
            // swapping voices halfway through this one.
            AudioClip[] mumbleClips = TakeoverBootstrap.MumbleClips;
            string mumbleSource = "bundle";
#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
            if (_useQuotaProgressionPayload)
            {
                AudioClip[] configured = TakeoverAudioOverrides.GetMumbleClips();
                if (configured.Length > 0) { mumbleClips = configured; mumbleSource = "config"; }
            }
#endif

            TakeoverBootstrap.Log.LogInfo(
                $"[TakeoverManager] PlayMumbleSequence: entered. MumbleClips.Length={mumbleClips.Length} (source={mumbleSource})");
            if (mumbleClips.Length == 0)
            {
                TakeoverBootstrap.Log.LogWarning("[TakeoverManager] PlayMumbleSequence: no mumble clips loaded — yielding break.");
                yield break;
            }

            var sor = StartOfRound.Instance;
            if (sor == null)
                TakeoverBootstrap.Log.LogWarning("[TakeoverManager] PlayMumbleSequence: StartOfRound.Instance is null — position will default.");

            // Dedicated AudioSource — separate from speakerAudioSource to avoid
            // competing with the game's orbital PA announcements.
            var mumbleGO = new GameObject("Y4NGZ_MumbleAudio");
            DontDestroyOnLoad(mumbleGO);
            _mumbleSource = mumbleGO.AddComponent<AudioSource>();
            if (_mumbleSource == null)
            {
                TakeoverBootstrap.Log.LogWarning("[TakeoverManager] PlayMumbleSequence: AddComponent<AudioSource> returned null — abort.");
                yield break;
            }

            // Position at the ship speaker mount so it radiates from the ceiling.
            if (sor?.speakerAudioSource != null)
                mumbleGO.transform.position = sor.speakerAudioSource.transform.position;
            else if (sor != null)
                mumbleGO.transform.position = sor.transform.position;

            _mumbleSource.spatialBlend = 0f;    // 2D — heard equally throughout ship
            // Boost volume to compensate for the filtering that follows.
            _mumbleSource.volume       = Mathf.Min(TakeoverBootstrap.CfgMumbleVolume.Value * 1.6f, 1f);
            _mumbleSource.loop         = false;
            _mumbleSource.playOnAwake  = false;

            // ── Degraded-speaker filter chain ─────────────────────────────────
            // Together these recreate the sound of audio pushed through a cheap,
            // damaged ship intercom: narrow frequency band + light overdrive.

            // 1. High-pass at 300 Hz — old/small speakers can't reproduce deep bass.
            //    Removes the low-end weight that makes audio sound "clean".
            var hpf = mumbleGO.AddComponent<AudioHighPassFilter>();
            hpf.cutoffFrequency     = 300f;
            hpf.highpassResonanceQ  = 1.0f;

            // 2. Low-pass at 2200 Hz — cuts the top end down to telephone/intercom range.
            //    The default was 3500 Hz (AM radio quality); 2200 Hz is more degraded.
            var lpf = mumbleGO.AddComponent<AudioLowPassFilter>();
            lpf.cutoffFrequency    = 2200f;
            lpf.lowpassResonanceQ  = 1.5f;  // slight resonance peak adds "buzz"

            // 3. Distortion at 0.3 — light overdrive gives speaker crackle.
            //    Keep this low (< 0.4) or the voice becomes unintelligible.
            var dist = mumbleGO.AddComponent<AudioDistortionFilter>();
            dist.distortionLevel   = 0.3f;

            TakeoverBootstrap.Log.LogInfo(
                $"[TakeoverManager] PlayMumbleSequence: source ready. spatial={_mumbleSource.spatialBlend:F2} " +
                $"vol={_mumbleSource.volume:F2} clips={mumbleClips.Length} (source={mumbleSource}). Entering loop.");

            // Keep playing random clips until the takeover sequence ends.
            // Short random gaps between clips simulate natural speech cadence.
            while (_takeoverActive && _mumbleSource != null && mumbleClips.Length > 0)
            {
                var clip = mumbleClips[UnityEngine.Random.Range(0, mumbleClips.Length)];
                if (clip == null)
                {
                    TakeoverBootstrap.Log.LogWarning("[TakeoverManager] PlayMumbleSequence: picked null clip — skipping frame.");
                    yield return null;
                    continue;
                }

                _mumbleSource.clip = clip;
                _mumbleSource.Play();
                TakeoverBootstrap.Log.LogInfo(
                    $"[TakeoverManager] PlayMumbleSequence: playing '{clip.name}' ({clip.length:F2}s) isPlaying={_mumbleSource.isPlaying}");

                // Wait for the clip to finish (bail early if sequence ended)
                float elapsed = 0f;
                while (elapsed < clip.length && _takeoverActive)
                {
                    elapsed += Time.deltaTime;
                    yield return null;
                }

                if (!_takeoverActive || _mumbleSource == null) break;

                // Brief pause between clips (0.4–1.2 s)
                float gap = UnityEngine.Random.Range(0.4f, 1.2f);
                float gapElapsed = 0f;
                while (gapElapsed < gap && _takeoverActive)
                {
                    gapElapsed += Time.deltaTime;
                    yield return null;
                }
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // Step 5 — Dialogue Typewriter
        // ─────────────────────────────────────────────────────────────────────

        private IEnumerator ShowDialogue(string passage)
        {
            _dialogueCanvasGO = new GameObject("Y4NGZ_DialogueCanvas");
            DontDestroyOnLoad(_dialogueCanvasGO);

            var canvas = _dialogueCanvasGO.AddComponent<Canvas>();
            canvas.renderMode  = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;

            var scaler = _dialogueCanvasGO.AddComponent<CanvasScaler>();
            scaler.uiScaleMode         = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution  = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight   = 1f;

            _dialogueCanvasGO.AddComponent<GraphicRaycaster>();

            var textGO = new GameObject("Y4NGZ_DialogueText");
            textGO.transform.SetParent(_dialogueCanvasGO.transform, false);

            var tmp = textGO.AddComponent<TextMeshProUGUI>();
            tmp.fontSize           = 28f;
            tmp.color              = new Color(0f, 1f, 0.255f, 1f);   // #00FF41
            tmp.alignment          = TextAlignmentOptions.Bottom;
            tmp.enableWordWrapping  = true;
            tmp.richText            = false;
            tmp.overflowMode       = TextOverflowModes.Overflow;
            tmp.text               = "";
            AssignVanillaFont(tmp);

            var rect = tmp.rectTransform;
            rect.anchorMin = new Vector2(0.1f, 0.02f);
            rect.anchorMax = new Vector2(0.9f, 0.30f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            float charDelay = TakeoverBootstrap.CfgTypewriterSpeed.Value;

            // Typewriter tick sound — short procedural click for each character.
            // Fixed at 0.8 volume independent of mumble volume: at the previous
            // setting (≤0.55 × mumble), the tick was getting swallowed by the
            // degraded-speaker mumble and atmospheric drone.
            var tickClip = TypewriterAudio.CreateTick();
            var tickGO   = new GameObject("Y4NGZ_TypewriterTick");
            tickGO.transform.SetParent(_dialogueCanvasGO.transform); // destroyed with canvas
            var tickSrc  = tickGO.AddComponent<AudioSource>();
            tickSrc.spatialBlend = 0f;
            tickSrc.volume       = 0.8f;
            tickSrc.playOnAwake  = false;

            string built = "";
            foreach (char c in passage)
            {
                if (tmp == null) yield break;
                built    += c;
                tmp.text  = built;
                if (!char.IsWhiteSpace(c))
                {
                    if (tickSrc != null)
                        tickSrc.PlayOneShot(tickClip);
                    yield return new WaitForSeconds(charDelay);
                }
            }

            // After the full passage is revealed, the text stays on screen for the
            // remainder of the takeover — no mid-sequence fade. RestoreAll() destroys
            // the canvas at the end of the sequence, so the dialogue and the sequence
            // end together rather than leaving dead air after a single passage fades.
            // The coroutine simply holds here until the canvas is destroyed externally.
            while (_dialogueCanvasGO != null)
                yield return null;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Step 6 — CRT Channel-Change Transition
        // ─────────────────────────────────────────────────────────────────────

        // Classic old-TV channel change: kill audio/dialogue → white phosphor
        // flash → static snow → black → then RestoreAll brings back the original
        // monitor content. Monitors stay black during the 1.5s light restore,
        // then pop back on — like the tube warming up again.
        private IEnumerator CRTTransition()
        {
            // Kill audio and dialogue — the "TV" is shutting off
            if (_dialogueCanvasGO != null) { Destroy(_dialogueCanvasGO); _dialogueCanvasGO = null; }
            if (_mumbleSource != null) _mumbleSource.Stop();
            if (_alarmSource != null) _alarmSource.Stop();
            if (_droneSource != null) _droneSource.Stop();

            var white = CRTStatic.CreateSolidTexture(Color.white);
            var black = CRTStatic.CreateSolidTexture(Color.black);
            var noise = CRTStatic.CreateNoiseTexture(256, 256);

            // Static burst audio — TV snow sound
            PlayStaticBurst();

            // White phosphor flash
            SetAllMonitorTexture(white);
            yield return new WaitForSeconds(0.06f);

            // Static / snow
            SetAllMonitorTexture(noise);
            yield return new WaitForSeconds(0.25f);

            // Black (tube off)
            SetAllMonitorTexture(black);
            yield return new WaitForSeconds(0.15f);

            // Delayed cleanup — textures stay valid through RestoreAll
            Destroy(white, 5f);
            Destroy(black, 5f);
            Destroy(noise, 5f);
        }

        // Sets every overridden monitor surface to a given texture.
        private void SetAllMonitorTexture(Texture tex)
        {
            ShipSystemsTakeoverBridge.UpdateExternalMonitorTakeoverTexture(tex);

            foreach (var img in _topMonitorOverlayImages)
                if (img != null) img.texture = tex;

            if (_videoReelRawImage != null)
                _videoReelRawImage.texture = tex;

            foreach (var (r, _) in _overriddenRenderers)
            {
                try
                {
                    if (r == null) continue;
                    // Iterate all material slots — slot 0 is the HDRP/Lit
                    // bezel/TerminalTex submesh, slots 1+ are the unlit large
                    // monitor screens. r.material only updates slot 0; we need
                    // every slot to flash white/snow/black for the CRT effect.
                    var mats = r.materials;
                    if (mats == null) continue;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var m = mats[i];
                        if (m == null) continue;
                        try { m.mainTexture = tex; } catch { }
                        if (m.HasProperty("_BaseColorMap"))     m.SetTexture("_BaseColorMap", tex);
                        if (m.HasProperty("_UnlitColorMap"))    m.SetTexture("_UnlitColorMap", tex);
                        if (m.HasProperty("_EmissiveColorMap")) m.SetTexture("_EmissiveColorMap", tex);
                    }
                }
                catch { }
            }
        }

        // Short white-noise burst — the crackle of a TV between channels.
        private void PlayStaticBurst()
        {
            var clip = CRTStatic.CreateBurstClip();

            var go  = new GameObject("Y4NGZ_StaticBurst");
            var src = go.AddComponent<AudioSource>();
            src.spatialBlend = 0f;
            src.volume       = 0.5f;
            src.PlayOneShot(clip);
            Destroy(go, 1.5f);
        }

        // ─────────────────────────────────────────────────────────────────────
        // Step 7 — Restore
        // ─────────────────────────────────────────────────────────────────────

        private IEnumerator RestoreCoroutine()
        {
            if (TakeoverBootstrap.CfgDimLights.Value && _savedLights.Count > 0)
                yield return StartCoroutine(RestoreLights());
            RestoreAll(immediate: false);
        }

        private IEnumerator RestoreLights()
        {
            var snapshot = new List<(Light l, float curI, Color curC, float targI, Color targC)>();
            foreach (var (l, origI, origC) in _savedLights)
            {
                if (l != null)
                    snapshot.Add((l, l.intensity, l.color, origI, origC));
            }

            float duration = 1.5f, elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float s = Mathf.SmoothStep(0f, 1f, elapsed / duration);
                foreach (var (l, cI, cC, tI, tC) in snapshot)
                {
                    if (l == null) continue;
                    l.intensity = Mathf.Lerp(cI, tI, s);
                    l.color     = Color.Lerp(cC, tC, s);
                }
                yield return null;
            }
            foreach (var (l, _, _, tI, tC) in snapshot)
            {
                if (l != null) { l.intensity = tI; l.color = tC; }
            }
            _savedLights.Clear();
        }

        private void RestoreAll(bool immediate)
        {
            var sor = StartOfRound.Instance;

            // Restore HUD (alpha-based — no animator triggered)
            RestoreHUD();

            // Restore top monitor UI components. Not gated on StartOfRound —
            // the list holds direct component references (vanilla + clones), so
            // it must unwind even if the round object has already gone away.
            try
            {
                foreach (var (graphic, wasEnabled) in _disabledMonitorGraphics)
                    SetEnabled(graphic, wasEnabled);
            }
            catch { }
            _disabledMonitorGraphics.Clear();

            // Restore video reel
            if (sor != null)
            {
                try
                {
                    var vr = sor.screenLevelVideoReel;
                    if (vr != null)
                    {
                        vr.Stop();
                        vr.clip      = _savedVideoClip;
                        vr.isLooping = _savedVideoLooping;
                        if (_savedVideoPlaying && _savedVideoClip != null) vr.Play();
                    }
                    SetEnabled(sor.screenLevelDescription, _levelDescWasEnabled);
                }
                catch { }
            }

            // Restore the MapScreenVideo RawImage
            if (_videoReelRawImage != null)
            {
                try { _videoReelRawImage.texture = _savedVideoReelTexture; }
                catch { }
                _videoReelRawImage    = null;
                _savedVideoReelTexture = null;
            }

            // Detach top-monitor overlays synchronously. Object.Destroy is
            // deferred until end-of-frame; leaving an enabled RawImage bound
            // to the soon-to-be-released takeover RT produces the bright-green
            // rectangles seen during restore.
            foreach (var img in _topMonitorOverlayImages)
            {
                if (img == null) continue;
                try
                {
                    img.enabled = false;
                    img.texture = null;
                    img.gameObject.SetActive(false);
                    Destroy(img.gameObject);
                }
                catch { }
            }
            _topMonitorOverlayImages.Clear();

            // Re-enable ManualCameraRenderer components BEFORE restoring textures.
            // Order matters: the MCR's OnEnable/Update sets material.mainTexture back to
            // its camera's RT. If we restore textures first, the MCR's next frame
            // overwrites them anyway. Re-enabling first, then force-restoring
            // non-MCR textures below, gives MCR-driven meshes their live camera feed
            // back and leaves other meshes with their original textures.
            foreach (var (component, wasEnabled) in _disabledComponents)
            {
                try { if (component != null) component.enabled = wasEnabled; }
                catch { }
            }
            _disabledComponents.Clear();

            // Restore all monitor materials (runs after MCR re-enable so MCR-owned
            // meshes get a final pass from the live camera, not our saved stub).
            foreach (var (r, origTex) in _overriddenRenderers)
            {
                try
                {
                    if (r == null) continue;
                    var mats = r.materials;
                    if (r.sharedMaterial != null) r.sharedMaterial.mainTexture = origTex;

                    _savedHDRPState.TryGetValue(r, out var savedSlots);
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var m = mats[i];
                        if (m == null) continue;
                        // Only restore slots we actually overrode. Frame/chassis
                        // slots were skipped on apply — leave them alone.
                        if (savedSlots == null || i >= savedSlots.Length) continue;
                        var s = savedSlots[i];
                        if (!s.overridden) continue;

                        // Restore the per-slot mainTexture (camera RT for slot
                        // 1/2 — mapTexture / shipScreen1 / shipScreen2). Using
                        // the renderer-level origTex here would clobber slot
                        // 1/2 with the slot-0 ComputerTerminalTexture and
                        // leave the camera screens scrambled after restore.
                        try { m.mainTexture = s.mainTex; } catch { }
                        if (m.HasProperty("_BaseColorMap"))     m.SetTexture("_BaseColorMap",     s.baseColor);
                        if (m.HasProperty("_UnlitColorMap"))    m.SetTexture("_UnlitColorMap",    s.unlitColor);
                        if (m.HasProperty("_EmissiveColorMap")) m.SetTexture("_EmissiveColorMap", s.emissive);
                        if (m.HasProperty("_EmissiveColor"))    m.SetColor("_EmissiveColor",      s.emissiveColor);
                        if (s.hadEmissionKW)    m.EnableKeyword("_EMISSION");    else m.DisableKeyword("_EMISSION");
                        if (s.hadEmissiveMapKW) m.EnableKeyword("_EMISSIVE_COLOR_MAP"); else m.DisableKeyword("_EMISSIVE_COLOR_MAP");
                    }
                    r.SetPropertyBlock(null);
                }
                catch { }
            }
            _overriddenRenderers.Clear();
            _savedHDRPState.Clear();

            // Snap lights if immediate
            if (immediate)
            {
                foreach (var (l, origI, origC) in _savedLights)
                {
                    try { if (l != null) { l.intensity = origI; l.color = origC; } }
                    catch { }
                }
                _savedLights.Clear();
            }

            // Restore speaker volume
            if (_speakerVolumeSaved && sor?.speakerAudioSource != null)
            {
                sor.speakerAudioSource.volume = _savedSpeakerVolume;
                _speakerVolumeSaved = false;
            }

            // MCR re-enable already happened before texture restore (see above).

            // Stop flash if still running (safety — normally stopped before CRT)
            if (_flashCoroutine != null) { StopCoroutine(_flashCoroutine); _flashCoroutine = null; }

            // Stop MapScreenVideo pin-blit so the VP can resume naturally
            if (_mapBlitCoroutine != null) { StopCoroutine(_mapBlitCoroutine); _mapBlitCoroutine = null; }
            _mapScreenRT = null;

            // Destroy temp objects
            if (_videoPlayer  != null) { Destroy(_videoPlayer);  _videoPlayer = null; }
            if (_alarmSource  != null) { Destroy(_alarmSource.gameObject); _alarmSource = null; }
            if (_droneSource  != null) { Destroy(_droneSource.gameObject); _droneSource = null; }
            if (_mumbleSource != null) { Destroy(_mumbleSource.gameObject); _mumbleSource = null; }
            if (_dialogueCanvasGO != null) { Destroy(_dialogueCanvasGO); _dialogueCanvasGO = null; }
            // Restore OpenBodyCams first, preserving its original ordering
            // relative to the physical-surface bridge. Both must detach from
            // takeover state before that render texture is released.
            OpenBodyCamsCompat.Restore();
            // Claim-owned ticker/fuel surfaces must restore their saved feed
            // bindings before the takeover RT is released. A released RT is
            // rendered as bright green by Unity.
            ShipSystemsTakeoverBridge.EndExternalMonitorTakeover();
            if (_renderTexture != null)
            {
                _renderTexture.Release();
                Destroy(_renderTexture);
                _renderTexture = null;
            }
            if (_customImageTexture != null)
            {
                Destroy(_customImageTexture);
                _customImageTexture = null;
            }
            _savedVideoClip = null;

        }

        // ─────────────────────────────────────────────────────────────────────
        // Helpers
        // ─────────────────────────────────────────────────────────────────────

        private static bool SetEnabled(Behaviour component, bool enabled)
        {
            if (component == null) return false;
            bool was = component.enabled;
            component.enabled = enabled;
            return was;
        }

        private static void AssignVanillaFont(TextMeshProUGUI tmp)
        {
            try
            {
                if (HUDManager.Instance?.clockNumber?.font != null)
                {
                    tmp.font = HUDManager.Instance.clockNumber.font;
                    return;
                }
            }
            catch { }

            try
            {
                var fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
                foreach (var f in fonts)
                {
                    if (f.name.Contains("3270") || f.name.Contains("edunline") ||
                        f.name.Contains("EdgeOf") || f.name.Contains("Consolas"))
                    {
                        tmp.font = f;
                        return;
                    }
                }
            }
            catch { }
        }
    }
}
