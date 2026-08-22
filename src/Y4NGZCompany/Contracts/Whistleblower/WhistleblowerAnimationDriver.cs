using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

using Y4NGZCompany.Contracts._Shared;

namespace Y4NGZCompany.Contracts.Whistleblower
{
    internal enum WhistleblowerAnimationMode
    {
        Hiding,
        Cornered,
        Escape,
        LastStand,
    }

    internal enum WhistleblowerAnimationAction
    {
        PunchLeft,
        PunchRight,
        Evade,
        HeadHit,
        BodyHit,
        RibHit,
        KnockdownFront,
        KnockdownBack,
        StepBack,
        Stumble,
        Death,
    }

    internal sealed class WhistleblowerAnimationDriver : MonoBehaviour
    {
        private const int LocomotionNervousIdle = 0;
        private const int LocomotionCombatIdle = 1;
        private const int LocomotionBreathingIdle = 2;
        private const int LocomotionWalk = 3;
        private const int LocomotionRun = 4;
        private const int LocomotionBoxForward = 5;
        private const int LocomotionBoxBackward = 6;
        private const int LocomotionBoxLeft = 7;
        private const int LocomotionBoxRight = 8;
        private const int LocomotionCount = 9;

        private const int ActionPunchLeft = 0;
        private const int ActionPunchRight = 1;
        private const int ActionEvade = 2;
        private const int ActionHeadHit = 3;
        private const int ActionBodyHit = 4;
        private const int ActionRibHit = 5;
        private const int ActionFallFront = 6;
        private const int ActionFallBack = 7;
        private const int ActionCrawl = 8;
        private const int ActionGetUpFront = 9;
        private const int ActionGetUpBack = 10;
        private const int ActionStepBack = 11;
        private const int ActionStumble = 12;
        private const int ActionDeath = 13;
        private const int ActionCount = 14;

        private const float ActionFadeIn = 0.15f;
        private const float ActionFadeOut = 0.25f;
        private const float ActionCrossFade = 0.22f;

        // Locomotion blend/selection tuning.
        private const float LocomotionBlendRate = 6f;
        // Combat bursts are short, so the boxing slots have to reach full weight
        // inside the burst instead of spending most of it mid-blend.
        private const float BoxingBlendRate = 10f;
        private const float LocomotionMoveThreshold = 0.08f;
        private const float LocomotionMinDwell = 0.25f;
        private const float LocomotionIdleDemoteDelay = 0.15f;
        // A new dominant axis must beat the held one by this factor before the
        // boxing shuffle switches between the forward/back and left/right pairs.
        private const float BoxingAxisMargin = 1.25f;
        private const float BoxingSignFlipThreshold = 0.25f;

        // Authored ground speed of each moving clip when played at its entry in
        // LocomotionPlaybackRates, in metres per second. The active moving clip's
        // playable speed is scaled by actualSpeed / reference so the feet track the
        // NavMeshAgent instead of floating. Zero means "never stride-scaled".
        private const float WalkReferenceSpeed = 1.5f;
        private const float RunReferenceSpeed = 4.4f;
        private const float BoxingReferenceSpeed = 0.85f;
        private const float StrideScaleMin = 0.6f;
        private const float StrideScaleMax = 1.6f;
        private const float StrideScaleRate = 3f;
        // Transform scale of the prefab the reference speeds above were measured
        // against. Root motion is off, so visual foot travel scales with the model
        // transform while the NavMeshAgent's world speed does not: a variant at a
        // different scale needs its references rescaled to match.
        private const float StrideReferenceModelScale = 1.52f;

        // WhistleblowerEnemyAI scales its punch impact delay by this, so the punch
        // entries in ActionPlaybackRates must stay expressed through the const.
        internal const float PunchPlaybackRate = 1.25f;

        // Playback multipliers applied to the clip playables. Every weight-timing
        // duration derived from a clip length must be divided by the matching rate,
        // otherwise the blend windows drift away from what the graph actually plays.
        private static readonly float[] LocomotionPlaybackRates =
        {
            1f,     // LocomotionNervousIdle
            1f,     // LocomotionCombatIdle
            1f,     // LocomotionBreathingIdle
            1f,     // LocomotionWalk
            1.15f,  // LocomotionRun
            1.45f,  // LocomotionBoxForward
            1.45f,  // LocomotionBoxBackward
            1.45f,  // LocomotionBoxLeft
            1.45f,  // LocomotionBoxRight
        };

        private static readonly float[] ActionPlaybackRates =
        {
            PunchPlaybackRate, // ActionPunchLeft
            PunchPlaybackRate, // ActionPunchRight
            1.2f,              // ActionEvade
            1.15f,             // ActionHeadHit
            1.15f,             // ActionBodyHit
            1.15f,             // ActionRibHit
            1f,                // ActionFallFront
            1f,                // ActionFallBack
            1f,                // ActionCrawl
            1.15f,             // ActionGetUpFront
            1.15f,             // ActionGetUpBack
            1.35f,             // ActionStepBack
            1.15f,             // ActionStumble
            1f,                // ActionDeath
        };

        private Animator _animator;
        private RuntimeAnimatorController _savedController;
        private PlayableGraph _graph;
        private AnimationMixerPlayable _rootMixer;
        private AnimationMixerPlayable _locomotionMixer;
        private AnimationMixerPlayable _actionMixer;
        private AnimationClipPlayable[] _actionPlayables = Array.Empty<AnimationClipPlayable>();
        private AnimationClipPlayable[] _locomotionPlayables = Array.Empty<AnimationClipPlayable>();
        private AnimationClip[] _actionClips = Array.Empty<AnimationClip>();
        private int _activeLocomotion = -1;
        private int _activeAction = -1;
        private int _previousAction = -1;
        private float _actionSwitchedAt;
        private int[] _actionSequence = Array.Empty<int>();
        private int _sequenceCursor;
        private float _actionStartedAt;
        private float _actionDuration;
        private float _lastLocomotionPhase;
        private float _movementSpeed;
        private float[] _locomotionWeights = Array.Empty<float>();
        private float _locomotionSelectedAt;
        private float _idleCandidateSince = -1f;
        private WhistleblowerAnimationMode _lastMode;
        private bool _hasMode;
        private int _strideLocomotion = -1;
        private float _strideScale = 1f;
        private float _strideModelScale = 1f;
        private bool _deathLocked;
        private bool _ready;

        internal event Action<float> Footstep;

        internal bool IsReady => _ready && _graph.IsValid();
        internal bool IsKnockdownPlaying =>
            IsReady
            && _actionSequence.Length > 0
            && !_deathLocked;
        internal bool IsCrawling => IsKnockdownPlaying && _activeAction == ActionCrawl;
        internal float StumbleDuration =>
            DurationFor(ContractAssetLoader.WhistleblowerStumbleClip, 0.8f) / ActionPlaybackRate(ActionStumble);

        internal void Configure(Animator animator)
        {
            if (animator != null)
                _animator = animator;

            EnsureGraph();
        }

        internal void SetMovement(
            float normalizedSpeed,
            Vector3 worldVelocity,
            WhistleblowerAnimationMode mode,
            bool dead)
        {
            if (!EnsureGraph())
                return;

            if (dead && !_deathLocked)
                ApplyAction(WhistleblowerAnimationAction.Death);

            _movementSpeed = normalizedSpeed;
            float delta = Mathf.Max(Time.deltaTime, 0.001f);
            int locomotion = ChooseLocomotion(normalizedSpeed, worldVelocity, mode, dead);
            if (_activeLocomotion != locomotion)
            {
                // The stored phase belongs to the outgoing clip. Comparing it against
                // the incoming clip's phase can cross a footfall mark that neither
                // clip actually played, firing a footstep on the switch frame.
                _lastLocomotionPhase = -1f;
                _activeLocomotion = locomotion;
            }

            float blendRate = LocomotionBlendRateNow() * delta;
            float sum = 0f;
            for (int i = 0; i < LocomotionCount; i++)
            {
                float target = i == _activeLocomotion ? 1f : 0f;
                float weight = Mathf.MoveTowards(_locomotionMixer.GetInputWeight(i), target, blendRate);
                _locomotionWeights[i] = weight;
                sum += weight;
            }

            // AnimationMixerPlayable does not normalize its inputs. Retargeting a
            // blend mid-transition leaves the nine weights summing to less than one,
            // which bleeds the bind pose in and reads as a one-frame teleport.
            float scale = sum > 0.0001f && Mathf.Abs(sum - 1f) > 0.0001f ? 1f / sum : 1f;
            for (int i = 0; i < LocomotionCount; i++)
                _locomotionMixer.SetInputWeight(i, _locomotionWeights[i] * scale);

            UpdateStride(worldVelocity.magnitude, delta);
        }

        private float LocomotionBlendRateNow()
        {
            if (IsBoxingLocomotion(_activeLocomotion))
                return BoxingBlendRate;

            for (int i = LocomotionBoxForward; i <= LocomotionBoxRight; i++)
            {
                if (_locomotionMixer.GetInputWeight(i) > 0.001f)
                    return BoxingBlendRate;
            }

            return LocomotionBlendRate;
        }

        // Only the active moving clip is stride-scaled; the outgoing one returns to
        // its authored rate so a fading clip never drifts further out of phase.
        private void UpdateStride(float actualSpeed, float delta)
        {
            if (_strideLocomotion != _activeLocomotion)
            {
                RestoreLocomotionRate(_strideLocomotion);
                _strideLocomotion = _activeLocomotion;
                _strideScale = 1f;
                RestoreLocomotionRate(_activeLocomotion);
            }

            float reference = LocomotionReferenceSpeed(_activeLocomotion) * _strideModelScale;
            if (reference <= 0f
                || _activeLocomotion < 0
                || _activeLocomotion >= _locomotionPlayables.Length
                || !_locomotionPlayables[_activeLocomotion].IsValid())
                return;

            float target = Mathf.Clamp(actualSpeed / reference, StrideScaleMin, StrideScaleMax);
            _strideScale = Mathf.MoveTowards(_strideScale, target, StrideScaleRate * delta);
            _locomotionPlayables[_activeLocomotion].SetSpeed(
                LocomotionPlaybackRate(_activeLocomotion) * _strideScale);
        }

        private void RestoreLocomotionRate(int index)
        {
            if (index < 0 || index >= _locomotionPlayables.Length || !_locomotionPlayables[index].IsValid())
                return;

            _locomotionPlayables[index].SetSpeed(LocomotionPlaybackRate(index));
        }

        // A model authored at a different transform scale covers proportionally more
        // or less ground per cycle, so the measured references are rescaled to it
        // once per graph build. An unreadable or absurd scale falls back to the
        // baseline rather than driving the playback rate to an extreme.
        private void RefreshStrideModelScale()
        {
            float scale = _animator != null ? Mathf.Abs(_animator.transform.lossyScale.y) : 0f;
            _strideModelScale = scale > 0.01f && scale < 100f
                ? scale / StrideReferenceModelScale
                : 1f;
        }

        private static float LocomotionReferenceSpeed(int locomotion)
        {
            switch (locomotion)
            {
                case LocomotionWalk:
                    return WalkReferenceSpeed;
                case LocomotionRun:
                    return RunReferenceSpeed;
                case LocomotionBoxForward:
                case LocomotionBoxBackward:
                case LocomotionBoxLeft:
                case LocomotionBoxRight:
                    return BoxingReferenceSpeed;
                default:
                    return 0f;
            }
        }

        private static bool IsBoxingLocomotion(int locomotion)
        {
            return locomotion >= LocomotionBoxForward && locomotion <= LocomotionBoxRight;
        }

        private static bool IsIdleLocomotion(int locomotion)
        {
            return locomotion >= LocomotionNervousIdle && locomotion <= LocomotionBreathingIdle;
        }

        internal void ApplyAction(WhistleblowerAnimationAction action)
        {
            if (!EnsureGraph())
                return;

            switch (action)
            {
                case WhistleblowerAnimationAction.PunchLeft:
                    PlaySingle(ActionPunchLeft);
                    break;
                case WhistleblowerAnimationAction.PunchRight:
                    PlaySingle(ActionPunchRight);
                    break;
                case WhistleblowerAnimationAction.Evade:
                    PlaySingle(ActionEvade);
                    break;
                case WhistleblowerAnimationAction.HeadHit:
                    PlaySingle(ActionHeadHit);
                    break;
                case WhistleblowerAnimationAction.BodyHit:
                    PlaySingle(ActionBodyHit);
                    break;
                case WhistleblowerAnimationAction.RibHit:
                    PlaySingle(ActionRibHit);
                    break;
                case WhistleblowerAnimationAction.KnockdownFront:
                    PlaySequence(ActionFallFront, ActionCrawl, ActionGetUpFront);
                    break;
                case WhistleblowerAnimationAction.KnockdownBack:
                    // The authored back fall/get-up poses do not join the mandatory crawl
                    // without a severe snap. Keep the hit-direction event distinct, but use
                    // the continuity-safe front chain for both directions.
                    PlaySequence(ActionFallFront, ActionCrawl, ActionGetUpFront);
                    break;
                case WhistleblowerAnimationAction.StepBack:
                    PlaySingle(ActionStepBack);
                    break;
                case WhistleblowerAnimationAction.Stumble:
                    PlaySingle(ActionStumble);
                    break;
                case WhistleblowerAnimationAction.Death:
                    PlayDeath();
                    break;
            }
        }

        internal static float KnockdownDuration(bool hitFromFront)
        {
            _ = hitFromFront;
            return FallDuration()
                + CrawlDuration()
                + GetUpDuration();
        }

        internal static float CrawlStartTime(bool hitFromFront)
        {
            _ = hitFromFront;
            return FallDuration();
        }

        internal static float CrawlEndTime(bool hitFromFront)
        {
            return CrawlStartTime(hitFromFront) + CrawlDuration();
        }

        // The server-side knockdown timeline is built from these three helpers and the
        // knockdown sequence plays the exact same values, so both sides stay in sync.
        private static float FallDuration()
        {
            return DurationFor(ContractAssetLoader.WhistleblowerFallingDownClip, 1.1f)
                / ActionPlaybackRate(ActionFallFront);
        }

        private static float GetUpDuration()
        {
            return DurationFor(ContractAssetLoader.WhistleblowerGetUpFrontClip, 1.2f)
                / ActionPlaybackRate(ActionGetUpFront);
        }

        private static float CrawlDuration()
        {
            return Mathf.Clamp(DurationFor(ContractAssetLoader.WhistleblowerCrawlBackwardsClip, 1.4f), 1f, 2.4f)
                / ActionPlaybackRate(ActionCrawl);
        }

        private static float ActionPlaybackRate(int index)
        {
            return index >= 0 && index < ActionPlaybackRates.Length
                ? ActionPlaybackRates[index]
                : 1f;
        }

        private static float LocomotionPlaybackRate(int index)
        {
            return index >= 0 && index < LocomotionPlaybackRates.Length
                ? LocomotionPlaybackRates[index]
                : 1f;
        }

        private void Awake()
        {
            ResolveAnimator();
            EnsureGraph();
        }

        private void OnEnable()
        {
            ResolveAnimator();
            EnsureGraph();
        }

        private void LateUpdate()
        {
            UpdateActionWeights();
            UpdateFootsteps();
        }

        private void UpdateFootsteps()
        {
            if (!IsReady || _deathLocked || Footstep == null)
                return;

            float intensity = FootstepIntensity(_activeLocomotion);
            if (intensity <= 0f
                || _movementSpeed < 0.06f
                || _rootMixer.GetInputWeight(1) > 0.5f
                || _locomotionMixer.GetInputWeight(_activeLocomotion) < 0.35f)
            {
                _lastLocomotionPhase = -1f;
                return;
            }

            AnimationClipPlayable playable = _locomotionPlayables[_activeLocomotion];
            AnimationClip clip = playable.IsValid() ? playable.GetAnimationClip() : null;
            if (clip == null || clip.length <= 0.05f)
                return;

            float phase = (float)(playable.GetTime() % clip.length) / clip.length;
            if (_lastLocomotionPhase >= 0f && PhaseCrossedFootfall(_lastLocomotionPhase, phase))
                Footstep(intensity);
            _lastLocomotionPhase = phase;
        }

        // Mixamo walk/run cycles land one foot near the cycle start and the other
        // near the midpoint.
        private static bool PhaseCrossedFootfall(float previous, float current)
        {
            return PhaseCrossed(previous, current, 0.04f) || PhaseCrossed(previous, current, 0.54f);
        }

        private static bool PhaseCrossed(float previous, float current, float mark)
        {
            if (previous <= current)
                return previous < mark && current >= mark;
            return previous < mark || current >= mark;
        }

        private static float FootstepIntensity(int locomotion)
        {
            switch (locomotion)
            {
                case LocomotionRun:
                    return 1f;
                case LocomotionWalk:
                    return 0.62f;
                case LocomotionBoxForward:
                case LocomotionBoxBackward:
                case LocomotionBoxLeft:
                case LocomotionBoxRight:
                    return 0.45f;
                default:
                    return 0f;
            }
        }

        private void OnDisable()
        {
            DestroyGraph();
        }

        private void OnDestroy()
        {
            DestroyGraph();
        }

        private bool EnsureGraph()
        {
            if (IsReady)
                return true;

            ResolveAnimator();
            if (_animator == null || !ContractAssetLoader.WhistleblowerAnimationClipsReady)
                return false;
            if (!gameObject.scene.IsValid())
                return false;

            DestroyGraph();

            if (_savedController == null)
                _savedController = _animator.runtimeAnimatorController;
            _animator.runtimeAnimatorController = null;
            _animator.applyRootMotion = false;
            _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _animator.enabled = true;

            _graph = PlayableGraph.Create("WhistleblowerAnimationDriver");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);

            _rootMixer = AnimationMixerPlayable.Create(_graph, 2);
            _locomotionMixer = AnimationMixerPlayable.Create(_graph, LocomotionCount);
            _actionMixer = AnimationMixerPlayable.Create(_graph, ActionCount);

            _locomotionWeights = new float[LocomotionCount];
            _locomotionPlayables = new AnimationClipPlayable[LocomotionCount];
            _locomotionPlayables[LocomotionNervousIdle] = ConnectClip(_locomotionMixer, LocomotionNervousIdle, ContractAssetLoader.WhistleblowerNervousIdleClip, loop: true);
            _locomotionPlayables[LocomotionCombatIdle] = ConnectClip(_locomotionMixer, LocomotionCombatIdle, ContractAssetLoader.WhistleblowerCombatIdleClip, loop: true);
            _locomotionPlayables[LocomotionBreathingIdle] = ConnectClip(_locomotionMixer, LocomotionBreathingIdle, ContractAssetLoader.WhistleblowerBreathingIdleClip, loop: true);
            _locomotionPlayables[LocomotionWalk] = ConnectClip(_locomotionMixer, LocomotionWalk, ContractAssetLoader.WhistleblowerWalkingClip, loop: true);
            _locomotionPlayables[LocomotionRun] = ConnectClip(_locomotionMixer, LocomotionRun, ContractAssetLoader.WhistleblowerRunningClip, loop: true);
            _locomotionPlayables[LocomotionBoxForward] = ConnectClip(_locomotionMixer, LocomotionBoxForward, ContractAssetLoader.WhistleblowerBoxingForwardClip, loop: true);
            _locomotionPlayables[LocomotionBoxBackward] = ConnectClip(_locomotionMixer, LocomotionBoxBackward, ContractAssetLoader.WhistleblowerBoxingBackwardClip, loop: true);
            _locomotionPlayables[LocomotionBoxLeft] = ConnectClip(_locomotionMixer, LocomotionBoxLeft, ContractAssetLoader.WhistleblowerBoxingLeftClip, loop: true);
            _locomotionPlayables[LocomotionBoxRight] = ConnectClip(_locomotionMixer, LocomotionBoxRight, ContractAssetLoader.WhistleblowerBoxingRightClip, loop: true);

            // Locomotion playables are never restarted, so their rate is applied once
            // here. Action playables get theirs on every StartAction instead.
            for (int i = 0; i < LocomotionCount; i++)
            {
                if (_locomotionPlayables[i].IsValid())
                    _locomotionPlayables[i].SetSpeed(LocomotionPlaybackRate(i));
            }

            _actionClips = new[]
            {
                ContractAssetLoader.WhistleblowerPunchLeftClip,
                ContractAssetLoader.WhistleblowerPunchRightClip,
                ContractAssetLoader.WhistleblowerEvadeClip,
                ContractAssetLoader.WhistleblowerHeadHitClip,
                ContractAssetLoader.WhistleblowerBodyHitClip,
                ContractAssetLoader.WhistleblowerRibHitClip,
                ContractAssetLoader.WhistleblowerFallingDownClip,
                ContractAssetLoader.WhistleblowerFallFlatClip,
                ContractAssetLoader.WhistleblowerCrawlBackwardsClip,
                ContractAssetLoader.WhistleblowerGetUpFrontClip,
                ContractAssetLoader.WhistleblowerGetUpBackClip,
                ContractAssetLoader.WhistleblowerStepBackClip,
                ContractAssetLoader.WhistleblowerStumbleClip,
                ContractAssetLoader.WhistleblowerDeathClip,
            };

            _actionPlayables = new AnimationClipPlayable[ActionCount];
            for (int i = 0; i < ActionCount; i++)
                _actionPlayables[i] = ConnectClip(_actionMixer, i, _actionClips[i], loop: i == ActionCrawl);

            _graph.Connect(_locomotionMixer, 0, _rootMixer, 0);
            _graph.Connect(_actionMixer, 0, _rootMixer, 1);
            _rootMixer.SetInputWeight(0, 1f);
            _rootMixer.SetInputWeight(1, 0f);
            _activeLocomotion = LocomotionNervousIdle;
            _locomotionSelectedAt = Time.time;
            _idleCandidateSince = -1f;
            _hasMode = false;
            _strideLocomotion = _activeLocomotion;
            _strideScale = 1f;
            RefreshStrideModelScale();
            for (int i = 0; i < LocomotionCount; i++)
                _locomotionMixer.SetInputWeight(i, i == _activeLocomotion ? 1f : 0f);
            ClearActionWeights();

            var output = AnimationPlayableOutput.Create(_graph, "WhistleblowerAnimationOutput", _animator);
            output.SetSourcePlayable(_rootMixer);
            _graph.Play();
            _ready = true;
            return true;
        }

        private AnimationClipPlayable ConnectClip(AnimationMixerPlayable mixer, int input, AnimationClip clip, bool loop)
        {
            var playable = AnimationClipPlayable.Create(_graph, clip);
            playable.SetApplyFootIK(false);
            playable.SetApplyPlayableIK(false);
            // A finite duration marks the playable done (and pauses it) after one pass,
            // freezing looping locomotion mid-cycle and making one-shots unplayable a
            // second time. Looping comes from the clip's import settings; one-shots are
            // faded out by weight, so the playables themselves must never expire.
            playable.SetDuration(double.MaxValue);
            playable.SetTime(0);
            playable.SetSpeed(1);
            _ = loop;

            _graph.Connect(playable, 0, mixer, input);
            mixer.SetInputWeight(input, 0f);
            return playable;
        }

        private int ChooseLocomotion(
            float normalizedSpeed,
            Vector3 worldVelocity,
            WhistleblowerAnimationMode mode,
            bool dead)
        {
            int desired = PickLocomotion(normalizedSpeed, worldVelocity, mode, dead);
            bool forced = dead || !_hasMode || mode != _lastMode || _activeLocomotion < 0;
            _lastMode = mode;
            _hasMode = true;

            if (forced)
            {
                _locomotionSelectedAt = Time.time;
                _idleCandidateSince = -1f;
                return desired;
            }

            if (desired == _activeLocomotion)
            {
                _idleCandidateSince = -1f;
                return desired;
            }

            // Dropping to an idle has to hold: a burst ending or a one-frame steering
            // stutter would otherwise flash idle in the middle of combat footwork.
            if (IsIdleLocomotion(desired) && !IsIdleLocomotion(_activeLocomotion))
            {
                if (_idleCandidateSince < 0f)
                    _idleCandidateSince = Time.time;
                if (Time.time - _idleCandidateSince < LocomotionIdleDemoteDelay)
                    return _activeLocomotion;
            }
            else
            {
                _idleCandidateSince = -1f;
            }

            if (Time.time - _locomotionSelectedAt < LocomotionMinDwell)
                return _activeLocomotion;

            _locomotionSelectedAt = Time.time;
            return desired;
        }

        private int PickLocomotion(
            float normalizedSpeed,
            Vector3 worldVelocity,
            WhistleblowerAnimationMode mode,
            bool dead)
        {
            if (dead)
                return LocomotionBreathingIdle;

            switch (mode)
            {
                case WhistleblowerAnimationMode.Hiding:
                    return LocomotionNervousIdle;
                case WhistleblowerAnimationMode.Escape:
                    return normalizedSpeed > LocomotionMoveThreshold ? LocomotionRun : LocomotionNervousIdle;
                case WhistleblowerAnimationMode.LastStand:
                    return normalizedSpeed > LocomotionMoveThreshold ? LocomotionWalk : LocomotionBreathingIdle;
                case WhistleblowerAnimationMode.Cornered:
                    if (normalizedSpeed <= LocomotionMoveThreshold || worldVelocity.sqrMagnitude <= 0.01f)
                        return LocomotionCombatIdle;

                    return PickBoxingLocomotion(transform.InverseTransformDirection(worldVelocity.normalized));
                default:
                    return LocomotionNervousIdle;
            }
        }

        private int PickBoxingLocomotion(Vector3 local)
        {
            float lateral = Mathf.Abs(local.x);
            float forward = Mathf.Abs(local.z);

            bool useLateral;
            if (_activeLocomotion == LocomotionBoxLeft || _activeLocomotion == LocomotionBoxRight)
                useLateral = forward <= lateral * BoxingAxisMargin;
            else if (_activeLocomotion == LocomotionBoxForward || _activeLocomotion == LocomotionBoxBackward)
                useLateral = lateral > forward * BoxingAxisMargin;
            else
                useLateral = lateral > forward;

            // Near the axis the sign is noise, so a shuffle already on this axis holds
            // its direction until the component is unambiguous.
            if (useLateral)
            {
                if ((_activeLocomotion == LocomotionBoxLeft || _activeLocomotion == LocomotionBoxRight)
                    && lateral < BoxingSignFlipThreshold)
                    return _activeLocomotion;
                return local.x < 0f ? LocomotionBoxLeft : LocomotionBoxRight;
            }

            if ((_activeLocomotion == LocomotionBoxForward || _activeLocomotion == LocomotionBoxBackward)
                && forward < BoxingSignFlipThreshold)
                return _activeLocomotion;
            return local.z < 0f ? LocomotionBoxBackward : LocomotionBoxForward;
        }

        private void PlaySingle(int action)
        {
            if (_deathLocked)
                return;
            if (IsKnockdownPlaying && action != ActionDeath)
                return;

            _actionSequence = Array.Empty<int>();
            _sequenceCursor = 0;
            StartAction(action, DurationFor(ActionClip(action), 0.7f) / ActionPlaybackRate(action), lockAction: false);
        }

        private void PlaySequence(params int[] actions)
        {
            if (_deathLocked || actions == null || actions.Length == 0)
                return;

            _actionSequence = actions;
            _sequenceCursor = 0;
            StartSequenceAction();
        }

        private void StartSequenceAction()
        {
            if (_sequenceCursor < 0 || _sequenceCursor >= _actionSequence.Length)
            {
                _actionSequence = Array.Empty<int>();
                _sequenceCursor = 0;
                _activeAction = -1;
                return;
            }

            int action = _actionSequence[_sequenceCursor];
            float duration = action == ActionCrawl
                ? CrawlDuration()
                : DurationFor(ActionClip(action), 1f) / ActionPlaybackRate(action);
            StartAction(action, duration, lockAction: false);
        }

        private void PlayDeath()
        {
            // Dying mid-knockdown must not snap him upright into the standing death
            // clip: freeze the fall/crawl pose he is already in instead.
            bool downed = IsKnockdownPlaying
                && (_activeAction == ActionFallFront
                    || _activeAction == ActionFallBack
                    || _activeAction == ActionCrawl);
            _actionSequence = Array.Empty<int>();
            _sequenceCursor = 0;

            if (downed && _activeAction >= 0 && _activeAction < _actionPlayables.Length)
            {
                _deathLocked = true;
                AnimationClipPlayable playable = _actionPlayables[_activeAction];
                if (playable.IsValid())
                    playable.SetSpeed(0);
                UpdateActionWeights(force: true);
                return;
            }

            StartAction(ActionDeath, 999f, lockAction: true);
        }

        private void StartAction(int index, float duration, bool lockAction)
        {
            if (!EnsureGraph() || index < 0 || index >= _actionPlayables.Length)
                return;

            _previousAction = _activeAction;
            _actionSwitchedAt = Time.time;
            _activeAction = index;
            _deathLocked = lockAction;
            _actionStartedAt = Time.time;
            _actionDuration = Mathf.Max(0.2f, duration);

            AnimationClipPlayable playable = _actionPlayables[index];
            if (playable.IsValid())
            {
                playable.SetDone(false);
                playable.SetTime(0);
                // Re-setting the rate here also un-freezes a playable that PlayDeath
                // previously parked at speed 0.
                playable.SetSpeed(ActionPlaybackRate(index));
                playable.Play();
            }

            UpdateActionWeights(force: true);
        }

        private void UpdateActionWeights(bool force = false)
        {
            if (!IsReady)
                return;

            if (_activeAction < 0)
            {
                _rootMixer.SetInputWeight(0, 1f);
                _rootMixer.SetInputWeight(1, 0f);
                ClearActionWeights();
                return;
            }

            float elapsed = Mathf.Max(0f, Time.time - _actionStartedAt);
            if (!_deathLocked && !force && elapsed >= _actionDuration)
            {
                if (_actionSequence.Length > 0 && _sequenceCursor + 1 < _actionSequence.Length)
                {
                    _sequenceCursor++;
                    StartSequenceAction();
                    return;
                }

                _actionSequence = Array.Empty<int>();
                _sequenceCursor = 0;
                _activeAction = -1;
                UpdateActionWeights(force: true);
                return;
            }

            float weight;
            if (_deathLocked)
            {
                weight = 1f;
            }
            else
            {
                float fadeIn = Mathf.Clamp01(elapsed / ActionFadeIn);
                bool hasFollowingAction = _actionSequence.Length > 0
                    && _sequenceCursor + 1 < _actionSequence.Length;
                float fadeOut = hasFollowingAction
                    ? 1f
                    : Mathf.Clamp01((_actionDuration - elapsed) / ActionFadeOut);
                weight = Mathf.Min(fadeIn, fadeOut);
            }

            _rootMixer.SetInputWeight(0, 1f - weight);
            _rootMixer.SetInputWeight(1, weight);

            // Cross-fade inside the action mixer so sequence steps (fall -> crawl ->
            // get up) and interrupting one-shots blend instead of snapping.
            float crossFade = _previousAction >= 0
                ? Mathf.Clamp01((Time.time - _actionSwitchedAt) / ActionCrossFade)
                : 1f;
            for (int i = 0; i < _actionPlayables.Length; i++)
            {
                float target = 0f;
                if (i == _activeAction)
                    target = crossFade;
                else if (i == _previousAction)
                    target = 1f - crossFade;
                _actionMixer.SetInputWeight(i, target);
            }
            if (crossFade >= 1f)
                _previousAction = -1;
        }

        private void ClearActionWeights()
        {
            if (!_actionMixer.IsValid())
                return;

            for (int i = 0; i < ActionCount; i++)
                _actionMixer.SetInputWeight(i, 0f);
        }

        private AnimationClip ActionClip(int index)
        {
            return index >= 0 && index < _actionClips.Length
                ? _actionClips[index]
                : null;
        }

        private static float DurationFor(AnimationClip clip, float fallback)
        {
            return clip != null && clip.length > 0.05f
                ? clip.length
                : fallback;
        }

        private void ResolveAnimator()
        {
            if (_animator == null)
                _animator = GetComponentInChildren<Animator>(true);
        }

        private void DestroyGraph()
        {
            if (_graph.IsValid())
                _graph.Destroy();

            _ready = false;
            _activeLocomotion = -1;
            _activeAction = -1;
            _previousAction = -1;
            _lastLocomotionPhase = -1f;
            _actionSequence = Array.Empty<int>();
            _sequenceCursor = 0;
            _deathLocked = false;
            _idleCandidateSince = -1f;
            _hasMode = false;
            _strideLocomotion = -1;
            _strideScale = 1f;
            _strideModelScale = 1f;
            _locomotionWeights = Array.Empty<float>();
            _actionPlayables = Array.Empty<AnimationClipPlayable>();
            _locomotionPlayables = Array.Empty<AnimationClipPlayable>();
            _actionClips = Array.Empty<AnimationClip>();

            if (_animator != null && _savedController != null && _animator.runtimeAnimatorController == null)
                _animator.runtimeAnimatorController = _savedController;
        }
    }
}
