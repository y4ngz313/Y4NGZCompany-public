using UnityEngine;

namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal enum BlacksiteAwarenessConfidence : byte
    {
        None = 0,
        Approximate = 1,
        Exact = 2
    }

    // #314 locality model. A soldier acts on what he personally knows, not on what the squad
    // knows. He is Exact about a contact he sensed himself and about one a member close enough
    // to read -- inside ShareRadius he can see who they are pointing and shooting at. Gunfire or
    // a bark heard from further off only makes him Alerted: an Approximate anchor on the source,
    // never on the target, which raises his stance and biases his search but never makes him
    // fire-eligible. With no live track he is unaware, and unaware members keep working the
    // objective while the rest of the squad fights.
    internal sealed class BlacksiteSoldierAwareness
    {
        internal const float ShareRadius = 14f;
        internal const float GunfireAlertRadius = 35f;
        internal const float VoiceAlertRadius = 20f;
        internal const float MonsterPriorityRange = 6f;

        // Tuned against BlacksiteThreatMemory's confidence decay (~15.2s to a dead search point).
        // Widening the gap leaves the squad issuing search orders nobody is still aware enough to
        // execute, so the two numbers move together or not at all.
        private const float ExactLifetimeSeconds = 14f;
        private const float ApproximateLifetimeSeconds = 8f;

        private struct Track
        {
            internal Vector3 Anchor;
            internal float ExpiresAt;
            internal bool Live;
        }

        private Track _player;
        private Track _monster;
        private Track _alert;

        internal bool HasExactPlayer => _player.Live;
        internal bool HasExactMonster => _monster.Live;
        internal bool HasExactContact => _player.Live || _monster.Live;
        internal bool IsAlerted => _alert.Live;
        internal bool IsAware => HasExactContact || _alert.Live;

        // Warned but blind: he heard the squad open up without ever seeing what they shot at.
        internal bool IsAlertedWithoutContact => _alert.Live && !HasExactContact;

        internal void Reset()
        {
            _player = default;
            _monster = default;
            _alert = default;
        }

        internal void Tick(float now)
        {
            Expire(ref _player, now);
            Expire(ref _monster, now);
            Expire(ref _alert, now);
        }

        internal void ReportExact(BlacksiteThreatKind kind, Vector3 position)
        {
            if (kind == BlacksiteThreatKind.Player)
                Stamp(ref _player, position, ExactLifetimeSeconds);
            else if (kind == BlacksiteThreatKind.Monster)
                Stamp(ref _monster, position, ExactLifetimeSeconds);
        }

        internal void ReportAlert(Vector3 sourceAnchor)
        {
            Stamp(ref _alert, sourceAnchor, ApproximateLifetimeSeconds);
        }

        internal bool IsExactAbout(BlacksiteThreatKind kind)
        {
            if (kind == BlacksiteThreatKind.Player)
                return _player.Live;
            return kind == BlacksiteThreatKind.Monster && _monster.Live;
        }

        // Player track wins unless a monster is close enough to be the immediate problem; this is
        // what stops a squad from staring at a distant hawk while a player shoots them.
        internal bool PrefersMonsterTrack(Vector3 observer)
        {
            if (!_monster.Live)
                return false;
            if (!_player.Live)
                return true;
            return Vector3.Distance(observer, _monster.Anchor) <= MonsterPriorityRange;
        }

        internal bool TryGetAlertAnchor(out Vector3 anchor)
        {
            anchor = _alert.Anchor;
            return _alert.Live;
        }

        private static void Stamp(ref Track track, Vector3 anchor, float lifetime)
        {
            track.Anchor = anchor;
            track.ExpiresAt = Time.time + lifetime;
            track.Live = true;
        }

        private static void Expire(ref Track track, float now)
        {
            if (track.Live && now > track.ExpiresAt)
                track = default;
        }
    }
}
