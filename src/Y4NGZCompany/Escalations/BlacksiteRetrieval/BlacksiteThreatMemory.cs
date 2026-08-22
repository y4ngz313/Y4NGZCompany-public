using UnityEngine;

namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal enum BlacksiteThreatKind : byte
    {
        None = 0,
        Player = 1,
        Monster = 2,
        Drive = 3,
        Sound = 4,
        DamageDirection = 5,
        Explosion = 6
    }

    internal sealed class BlacksiteThreatMemory
    {
        private const float VisualReportLifetime = 2.5f;
        private const float EngagedSearchLifetime = 40f;
        private const float StimulusSearchLifetime = 12f;
        private const float RecentlyEngagedSeconds = 8f;
        private const float RecentlyEngagedDecayMultiplier = 0.5f;
        // Full confidence decays out in ~15.2s with the recently-engaged half rate applied first.
        // That is tuned against BlacksiteSoldierAwareness.ExactLifetimeSeconds (14s); widening the
        // gap leaves search orders standing that no soldier is still aware enough to execute.
        private const float ConfidenceDecayPerSecond = 0.085f;

        private Object _exactTarget;
        private BlacksiteThreatKind _kind;
        private Vector3 _lastKnownPosition;
        private float _confidence;
        private float _uncertaintyRadius;
        private float _exactUntil;
        private float _searchUntil;
        private float _lastUpdatedAt;
        private float _lastVisualAt = float.NegativeInfinity;
        private int _priority;

        internal BlacksiteThreatKind Kind => _kind;
        internal Vector3 LastKnownPosition => _lastKnownPosition;
        internal float Confidence => _confidence;
        internal float UncertaintyRadius => _uncertaintyRadius;
        internal bool HasExactContact => _exactTarget != null && Time.time <= _exactUntil;
        internal bool HasSearchPoint => _confidence > 0.05f && Time.time <= _searchUntil;

        internal void Reset()
        {
            _exactTarget = null;
            _kind = BlacksiteThreatKind.None;
            _lastKnownPosition = Vector3.zero;
            _confidence = 0f;
            _uncertaintyRadius = 0f;
            _exactUntil = 0f;
            _searchUntil = 0f;
            _lastUpdatedAt = Time.time;
            _lastVisualAt = float.NegativeInfinity;
            _priority = 0;
        }

        internal void ReportVisual(
            Object target,
            BlacksiteThreatKind kind,
            Vector3 position,
            int priority)
        {
            if (target == null || kind == BlacksiteThreatKind.None)
                return;

            bool currentExact = HasExactContact;
            if (currentExact && target != _exactTarget && priority < _priority)
                return;

            _exactTarget = target;
            _kind = kind;
            _lastKnownPosition = position;
            _confidence = 1f;
            _uncertaintyRadius = 0f;
            _exactUntil = Time.time + VisualReportLifetime;
            _searchUntil = Time.time + EngagedSearchLifetime;
            _lastUpdatedAt = Time.time;
            _lastVisualAt = Time.time;
            _priority = priority;
        }

        internal void ReportStimulus(
            BlacksiteThreatKind kind,
            Vector3 position,
            float confidence,
            float uncertaintyRadius,
            int priority)
        {
            if (kind == BlacksiteThreatKind.None)
                return;

            if (HasExactContact)
            {
                _searchUntil = Mathf.Max(
                    _searchUntil,
                    Time.time + StimulusSearchLifetime);
                return;
            }

            _exactTarget = null;
            _kind = kind;
            _lastKnownPosition = position;
            _confidence = Mathf.Clamp01(confidence);
            _uncertaintyRadius = Mathf.Max(0.5f, uncertaintyRadius);
            _exactUntil = 0f;
            _searchUntil = Mathf.Max(
                _searchUntil,
                Time.time + StimulusSearchLifetime);
            _lastUpdatedAt = Time.time;
            _priority = priority;
        }

        internal void Tick(float now)
        {
            float elapsed = Mathf.Max(0f, now - _lastUpdatedAt);
            _lastUpdatedAt = now;

            if (_exactTarget == null || now > _exactUntil)
            {
                _exactTarget = null;
                float decayMultiplier = now - _lastVisualAt < RecentlyEngagedSeconds
                    ? RecentlyEngagedDecayMultiplier
                    : 1f;
                _confidence = Mathf.Max(
                    0f,
                    _confidence - elapsed * ConfidenceDecayPerSecond * decayMultiplier);
                _uncertaintyRadius = Mathf.Min(18f, _uncertaintyRadius + elapsed * 0.8f);
                _priority = Mathf.Max(0, _priority - Mathf.CeilToInt(elapsed * 4f));
            }

            if (now > _searchUntil || _confidence <= 0.05f)
                Reset();
        }

        internal bool TryGetExactTarget<T>(out T target) where T : Object
        {
            target = HasExactContact ? _exactTarget as T : null;
            return target != null;
        }

        internal bool TryGetSearchPoint(out Vector3 position, out float confidence, out float uncertaintyRadius)
        {
            position = _lastKnownPosition;
            confidence = _confidence;
            uncertaintyRadius = _uncertaintyRadius;
            return HasSearchPoint;
        }
    }
}
