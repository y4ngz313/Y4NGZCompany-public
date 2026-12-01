using System;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (S10): reads the notification queue into the prefab's three fixed card pools. The prefab
    /// owns layout and animation; the reader owns text, visibility, one-shot cue edges and the Status
    /// lane's PlayerInfo fade (amendment 28). Engine-free.
    ///
    /// <para><b>Status fade.</b> Vanilla fades the PlayerInfo element toward its target at 10 per second
    /// (<c>HUDManager.Update</c>), but under the Vitals prefab Core's claim holds the group that fade drives
    /// (the vitals root) at 0, so the reader is given vanilla's intended target and runs the same lerp
    /// itself, on the queue's clock, with the snap <c>NativePlayerHudController.FadePrefabVitals</c> uses on
    /// the Vitals prefab layer. A newly bound view starts at the target.</para>
    ///
    /// <para><b>Slots.</b> A pooled card keeps whatever alpha its last clip left: the card controllers'
    /// <c>Shown</c> and <c>Hidden</c> states have no motion and every state writes defaults off
    /// (<c>UiThemesGroup2Author.NotificationController</c>), so neither the default state nor a
    /// deactivation restores a card that played Hide. A slot is therefore shown until its Hide and again
    /// after its next Show (Warning ends shown and only follows Show), and a live, non-fading entry that
    /// lands on a hidden slot (shifted down by an arrival, moved up by an expiry, or brought back by a
    /// refresh after its Hide) plays Show there once, without Warning.</para>
    /// </summary>
    internal sealed class NotificationPrefabReplay
    {
        private readonly Lane[] _lanes =
        {
            new Lane(NotificationLane.Tip),
            new Lane(NotificationLane.Global),
            new Lane(NotificationLane.Status),
        };
        // HUDManager.Update's HUDElement lerp rate, and where the eased Status alpha lands on its target
        // (NativePlayerHudController's VanillaFadeRate and FadeSnapEpsilon).
        private const float VanillaFadeRate = 10f;
        private const float FadeSnapEpsilon = 0.001f;

        private readonly float _hideFallbackSeconds;
        private IHudNotificationView _view;
        // The Status lane's eased alpha and the queue time it was stepped at; NaN while no view is bound,
        // so a view's first replay starts at the target.
        private float _statusAlpha = float.NaN;
        private float _statusAt;
        // #1882 (R2b): the HUD opacity _statusAlpha carries (HudOpacity.Carry).
        private float _statusFactor = HudOpacity.Max;

        /// <param name="hideFallbackSeconds">
        /// Core's documented Hide length (<c>HudNotificationPrefabRenderer.HideFallbackSeconds</c>): each
        /// lane's Hide lead for a newly bound view until that view's first real Hide returns.
        /// </param>
        internal NotificationPrefabReplay(float hideFallbackSeconds)
        {
            _hideFallbackSeconds = hideFallbackSeconds;
        }

        internal bool Bound => _view != null;

        /// <summary>
        /// Replays all nine cards, including empty slots, through the one <c>SetCard</c> call. A new view
        /// primes existing entries without replaying their arrival, starts every slot shown (a fresh
        /// instance) and every lane's Hide lead at the fallback, then learns each lane's lead from every
        /// real Hide return. Returns whether any card is active. No text is formatted on an unchanged frame.
        /// </summary>
        /// <param name="statusTarget">
        /// Vanilla's intended PlayerInfo alpha (<c>VanillaHudElementAlpha</c>), never the live group, which a
        /// Vitals prefab's claim holds at 0 (#1523 amendment 28): vanilla's status text fades with that HUD
        /// element, so every replay of a bound view eases the Status lane toward it (see the class remarks).
        /// Tips and globals follow no element and keep their lane alpha. #1882 (R2b): it carries HUD opacity
        /// (<see cref="HudOpacity.Apply(float)"/>), and the eased value takes a change of it at once.
        /// </param>
        internal bool Replay(IHudNotificationView view, NotificationQueue queue, float statusTarget)
        {
            if (!ReferenceEquals(view, _view))
            {
                _view = view;
                _statusAlpha = float.NaN;
                for (int laneIndex = 0; laneIndex < _lanes.Length; laneIndex++)
                    _lanes[laneIndex].Reset(_hideFallbackSeconds);
            }
            if (view == null)
                return false;

            float now = queue.Now;
            var entries = view as IVisorNotificationEntries;
            view.SetLaneAlpha(HudNotificationLane.Status, StepStatusAlpha(statusTarget, now));
            bool shown = false;
            for (int laneIndex = 0; laneIndex < _lanes.Length; laneIndex++)
            {
                Lane lane = _lanes[laneIndex];
                NotificationLane id = lane.Cues.Lane;
                HudNotificationLane target = (HudNotificationLane)id;
                int count = queue.VisibleCount(id);
                lane.Cues.Begin(true);
                for (int index = 0; index < NotificationQueue.VisiblePerLane; index++)
                {
                    NotificationEntry entry = index < count ? queue.GetVisible(id, index) : null;
                    NotificationCardCue cue = lane.Cues.Step(index, entry, now, lane.HideSeconds);
                    bool active = entry != null && (id != NotificationLane.Status || !lane.Cues.HideFinished(index, now));
                    if (active && lane.SlotHidden[index] && !lane.Cues.Fading(index))
                        cue |= NotificationCardCue.Show;

                    ref CardText text = ref lane.Text[index];
                    if (entry != null)
                        text.Update(id, entry, index == 0 ? queue.Overflow(id) : 0);
                    entries?.SetEntry(target, index, entry);
                    view.SetCard(target, index, entry != null ? text.Header : string.Empty,
                        entry != null ? text.Body : string.Empty, entry != null && entry.Tier >= NotificationTier.Warning, active);
                    shown |= active;

                    // In play order, after SetCard has activated the card: an inactive Animator drops its trigger.
                    if ((cue & NotificationCardCue.Show) != 0)
                    {
                        lane.Cues.SetShowSeconds(index, view.PlayShow(target, index));
                        lane.SlotHidden[index] = false;
                    }
                    if ((cue & NotificationCardCue.Warning) != 0)
                        view.PlayWarning(target, index);
                    if ((cue & NotificationCardCue.Hide) != 0)
                    {
                        float seconds = view.PlayHide(target, index);
                        lane.HideSeconds = seconds > 0f ? seconds : 0f;
                        lane.Cues.SetHideSeconds(index, seconds);
                        lane.SlotHidden[index] = true;
                    }
                }
            }
            return shown;
        }

        // Mathf.Lerp(alpha, target, 10 * dt) on the queue's clock (Time.time, so a frame's step is that frame's
        // Time.deltaTime and a second replay in the same frame steps nothing), snapped to the target within 0.001.
        // #1882 (R2b): first brought to today's HUD opacity, so the ease never runs from a value that carries the old one.
        private float StepStatusAlpha(float target, float now)
        {
            _statusAlpha = HudOpacity.Carry(_statusAlpha, ref _statusFactor);
            float alpha = target;
            if (!float.IsNaN(_statusAlpha))
            {
                float t = Math.Min(Math.Max(VanillaFadeRate * (now - _statusAt), 0f), 1f);
                alpha = _statusAlpha + (target - _statusAlpha) * t;
            }
            if (Math.Abs(alpha - target) < FadeSnapEpsilon)
                alpha = target;
            _statusAlpha = alpha;
            _statusAt = now;
            return alpha;
        }

        private sealed class Lane
        {
            internal readonly NotificationLaneCues Cues;
            internal readonly CardText[] Text = new CardText[NotificationQueue.VisiblePerLane];
            // True while the slot's last clip was Hide (see the class remarks); a deactivation keeps it.
            internal readonly bool[] SlotHidden = new bool[NotificationQueue.VisiblePerLane];
            // The bound view's last real Hide return for this lane (0: the constant fade-out lead).
            internal float HideSeconds;

            internal Lane(NotificationLane lane)
            {
                Cues = new NotificationLaneCues(lane);
            }

            internal void Reset(float hideSeconds)
            {
                Cues.Reprime();
                Array.Clear(SlotHidden, 0, SlotHidden.Length);
                HideSeconds = hideSeconds;
            }
        }

        private struct CardText
        {
            private bool _set;
            private string _header;
            private string _body;
            private NotificationTier _tier;
            private int _overflow;
            internal string Header;
            internal string Body;

            internal void Update(NotificationLane lane, NotificationEntry entry, int overflow)
            {
                if (_set && ReferenceEquals(_header, entry.Header) && ReferenceEquals(_body, entry.Body)
                    && _tier == entry.Tier && _overflow == overflow)
                    return;

                _set = true;
                _header = entry.Header;
                _body = entry.Body;
                _tier = entry.Tier;
                _overflow = overflow;
                string line = NotificationThemeRules.HeaderLine(true, lane, true, entry.Tier, entry.Header, entry.Body) ?? string.Empty;
                if (overflow > 0)
                    line = line.Length == 0 ? "+" + overflow : line + NotificationThemeRules.LabelGap + "+" + overflow;
                // Global cards have only a Body field. Tip/status cards keep the queue's split text;
                // their warning art is the prefab's badge/tick, never a literal prefix in the header.
                Header = lane == NotificationLane.Global ? string.Empty : line;
                Body = lane == NotificationLane.Global ? line : entry.Body ?? string.Empty;
            }
        }
    }
}
