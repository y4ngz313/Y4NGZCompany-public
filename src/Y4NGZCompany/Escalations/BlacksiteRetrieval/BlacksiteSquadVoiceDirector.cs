using System;
using System.Collections.Generic;
using UnityEngine;

using Y4NGZCompany.Contracts._Shared;
namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal sealed class BlacksiteSquadVoiceDirector
    {
        private const float ChannelTailSeconds = 0.4f;
        private const float OrdinaryIntervalMin = 10f;
        private const float OrdinaryIntervalMax = 18f;
        private const float AmbientIntervalMin = 30f;
        private const float AmbientIntervalMax = 55f;
        private const float NoncriticalWindowSeconds = 20f;
        private const int MaxNoncriticalLinesPerWindow = 2;
        private const int RecentClipHistorySize = 3;

        private sealed class PendingVoice
        {
            internal BlacksiteVoiceEvent Event;
            internal BlacksiteSoldierAI PreferredSpeaker;
            internal bool Critical;
            internal bool Ambient;
            internal bool Transition;
            internal long TransitionKey;
            internal float Volume;
            internal float ExpiresAt;
        }

        private readonly BlacksiteSquadDirector _squad;
        private readonly List<BlacksiteSoldierAI> _speakerScratch = new List<BlacksiteSoldierAI>(8);
        private readonly List<int> _clipIndexScratch = new List<int>(8);
        private readonly Queue<string> _recentClipIds = new Queue<string>(RecentClipHistorySize);
        private readonly HashSet<string> _recentClipSet = new HashSet<string>(StringComparer.Ordinal);
        private readonly Queue<float> _noncriticalStarts = new Queue<float>(MaxNoncriticalLinesPerWindow + 1);
        private readonly HashSet<long> _scheduledTransitions = new HashSet<long>();

        private PendingVoice _queued;
        private float _channelBusyUntil;
        private float _nextOrdinaryAt;
        private float _nextAmbientAt;

        internal BlacksiteSquadVoiceDirector(BlacksiteSquadDirector squad)
        {
            _squad = squad ?? throw new ArgumentNullException(nameof(squad));
            ResetCadence();
        }

        internal bool IsChannelBusy => Time.time < _channelBusyUntil;

        internal void Reset()
        {
            _queued = null;
            _channelBusyUntil = 0f;
            _recentClipIds.Clear();
            _recentClipSet.Clear();
            _noncriticalStarts.Clear();
            _scheduledTransitions.Clear();
            ResetCadence();
        }

        internal void UpdateServer()
        {
            if (!_squad.IsServerVoiceAuthority)
                return;

            PruneNoncriticalWindow();
            if (IsChannelBusy)
                return;

            if (_queued != null)
            {
                PendingVoice pending = _queued;
                if (Time.time > pending.ExpiresAt)
                {
                    LogSuppression(pending, "queued request expired");
                    _queued = null;
                }
                else if (TryPlay(pending))
                {
                    _queued = null;
                    return;
                }
            }

            if (_queued == null && Time.time >= _nextAmbientAt)
            {
                _nextAmbientAt = Time.time + UnityEngine.Random.Range(AmbientIntervalMin, AmbientIntervalMax);
                Request(
                    BlacksiteVoiceEvent.TacticalAction,
                    preferredSpeaker: null,
                    critical: false,
                    transition: false,
                    transitionToken: 0,
                    volume: 0.56f,
                    ambient: true);
            }
        }

        internal void Request(
            BlacksiteVoiceEvent voiceEvent,
            BlacksiteSoldierAI preferredSpeaker,
            bool critical = false,
            bool transition = false,
            int transitionToken = 0,
            float volume = 0.76f,
            bool ambient = false,
            bool immediate = false)
        {
            if (!_squad.IsServerVoiceAuthority)
                return;

            critical |= BlacksiteVoiceEventRules.IsCritical(voiceEvent);
            long transitionKey = transition ? ComposeTransitionKey(voiceEvent, transitionToken) : 0L;
            if (transition && _scheduledTransitions.Contains(transitionKey))
            {
                if (BlacksiteDiagnostics.Enabled)
                {
                    BlacksiteDiagnostics.LogRateLimited(
                        $"voice.duplicate.{transitionKey}",
                        5f,
                        "Voice",
                        $"event={voiceEvent} suppressed: transition {transitionToken} was already scheduled.");
                }
                return;
            }

            var pending = new PendingVoice
            {
                Event = voiceEvent,
                PreferredSpeaker = preferredSpeaker,
                Critical = critical,
                Ambient = ambient,
                Transition = transition,
                TransitionKey = transitionKey,
                Volume = Mathf.Clamp01(volume),
                ExpiresAt = Time.time + (critical ? 12f : transition ? 25f : 8f),
            };

            if (transition)
                _scheduledTransitions.Add(transitionKey);

            // #314 D5: an immediate request is one whose meaning expires -- a grenade warning has
            // to beat its own fuse -- so it cuts the channel instead of queueing behind it.
            if (IsChannelBusy && !immediate)
            {
                if (critical || _queued == null)
                {
                    if (BlacksiteDiagnostics.Enabled)
                    {
                        string action = _queued == null ? "queued" : "replaced queued request";
                        BlacksiteDiagnostics.Log(
                            "Voice",
                            $"event={voiceEvent} {action}; critical={critical}, channelRemaining={Mathf.Max(0f, _channelBusyUntil - Time.time):0.00}s.");
                    }
                    _queued = pending;
                }
                else
                {
                    LogSuppression(pending, "channel busy with another queued request");
                }
                return;
            }

            if (TryPlay(pending))
                return;

            if (critical || transition)
                _queued = pending;
        }

        private bool TryPlay(PendingVoice pending)
        {
            if (pending == null || Time.time > pending.ExpiresAt)
                return LogSuppression(pending, "request expired");
            if (!pending.Critical)
            {
                if (!pending.Ambient && Time.time < _nextOrdinaryAt)
                    return LogSuppression(pending, "ordinary cadence lock");
                PruneNoncriticalWindow();
                if (_noncriticalStarts.Count >= MaxNoncriticalLinesPerWindow)
                    return LogSuppression(pending, "noncritical 20-second cap");
            }

            AudioClip[] clips = ContractAssetLoader.GetBlacksiteVoiceClips(pending.Event);
            if (clips == null || clips.Length == 0)
                return LogSuppression(pending, "no bundled clips");
            int clipIndex = SelectClipIndex(pending.Event, clips, pending.Critical);
            if (clipIndex < 0)
                return LogSuppression(pending, "recent-clip exclusion left no candidate");

            BlacksiteSoldierAI speaker = SelectSpeaker(pending.PreferredSpeaker);
            if (speaker == null)
                return LogSuppression(pending, "no eligible speaker");

            float pitch = UnityEngine.Random.Range(0.98f, 1.02f);
            AudioClip clip = clips[clipIndex];
            speaker.PresentSquadVoiceServer(pending.Event, clipIndex, pending.Volume, pitch);
            // Never shorten the channel: a line starting while a longer one is still playing must
            // extend the busy window, not stomp it and let a third line talk over both.
            _channelBusyUntil = Mathf.Max(
                _channelBusyUntil,
                Time.time + Mathf.Max(0.1f, clip.length / pitch) + ChannelTailSeconds);
            RememberClip(BuildClipId(pending.Event, clip));

            if (!pending.Critical)
                _noncriticalStarts.Enqueue(Time.time);
            if (!pending.Ambient)
                _nextOrdinaryAt = Time.time + UnityEngine.Random.Range(OrdinaryIntervalMin, OrdinaryIntervalMax);
            if (pending.Ambient)
                _nextAmbientAt = Time.time + UnityEngine.Random.Range(AmbientIntervalMin, AmbientIntervalMax);

            if (BlacksiteDiagnostics.Enabled)
            {
                BlacksiteDiagnostics.Log(
                    "Voice",
                    $"event={pending.Event}, speaker={speaker.MemberIndex}, clip={clip.name}, duration={clip.length:0.00}s, critical={pending.Critical}, ambient={pending.Ambient}.");
            }
            return true;
        }

        private BlacksiteSoldierAI SelectSpeaker(BlacksiteSoldierAI preferred)
        {
            _speakerScratch.Clear();
            _squad.CollectEligibleVoiceSpeakers(_speakerScratch);
            if (_speakerScratch.Count == 0)
                return null;
            if (preferred != null && preferred.IsEligibleForSquadVoice && _speakerScratch.Contains(preferred))
                return preferred;
            return _speakerScratch[UnityEngine.Random.Range(0, _speakerScratch.Count)];
        }

        private int SelectClipIndex(BlacksiteVoiceEvent voiceEvent, AudioClip[] clips, bool critical)
        {
            _clipIndexScratch.Clear();
            for (int i = 0; i < clips.Length; i++)
            {
                AudioClip clip = clips[i];
                if (clip != null && !_recentClipSet.Contains(BuildClipId(voiceEvent, clip)))
                    _clipIndexScratch.Add(i);
            }

            if (_clipIndexScratch.Count > 0)
                return _clipIndexScratch[UnityEngine.Random.Range(0, _clipIndexScratch.Count)];
            if (!critical)
                return -1;

            string mostRecent = _recentClipIds.Count > 0 ? LastQueuedValue(_recentClipIds) : string.Empty;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null && BuildClipId(voiceEvent, clips[i]) != mostRecent)
                    return i;
            }
            return clips.Length > 0 && clips[0] != null ? 0 : -1;
        }

        private static bool LogSuppression(PendingVoice pending, string reason)
        {
            if (pending != null && BlacksiteDiagnostics.Enabled)
            {
                BlacksiteDiagnostics.LogRateLimited(
                    $"voice.suppressed.{pending.Event}.{reason}",
                    2f,
                    "Voice",
                    $"event={pending.Event} suppressed: {reason}; critical={pending.Critical}, ambient={pending.Ambient}.");
            }
            return false;
        }

        private void RememberClip(string clipId)
        {
            if (string.IsNullOrEmpty(clipId))
                return;
            while (_recentClipIds.Count >= RecentClipHistorySize)
            {
                string removed = _recentClipIds.Dequeue();
                _recentClipSet.Remove(removed);
            }
            _recentClipIds.Enqueue(clipId);
            _recentClipSet.Add(clipId);
        }

        private void PruneNoncriticalWindow()
        {
            float cutoff = Time.time - NoncriticalWindowSeconds;
            while (_noncriticalStarts.Count > 0 && _noncriticalStarts.Peek() <= cutoff)
                _noncriticalStarts.Dequeue();
        }

        private void ResetCadence()
        {
            _nextOrdinaryAt = Time.time + UnityEngine.Random.Range(OrdinaryIntervalMin, OrdinaryIntervalMax);
            _nextAmbientAt = Time.time + UnityEngine.Random.Range(AmbientIntervalMin, AmbientIntervalMax);
        }

        private static long ComposeTransitionKey(BlacksiteVoiceEvent voiceEvent, int transitionToken)
        {
            return ((long)(int)voiceEvent << 32) | (uint)transitionToken;
        }

        private static string BuildClipId(BlacksiteVoiceEvent voiceEvent, AudioClip clip)
        {
            return clip == null ? string.Empty : ((int)voiceEvent).ToString() + ":" + clip.name;
        }

        private static string LastQueuedValue(Queue<string> values)
        {
            string last = string.Empty;
            foreach (string value in values)
                last = value;
            return last;
        }
    }
}
