using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>#1523 (H2): the theme motion cues one notification card plays this frame, in play order.</summary>
    [Flags]
    internal enum NotificationCardCue
    {
        None = 0,

        /// <summary>The card shows an entry the lane did not show last frame: <see cref="HudMotionCue.Show"/>.</summary>
        Show = 1,

        /// <summary>Right after <see cref="Show"/>, for a Warning or Danger tier entry: <see cref="HudMotionCue.Warning"/>.</summary>
        Warning = 2,

        /// <summary>The entry's fade-out began: <see cref="HudMotionCue.Hide"/>.</summary>
        Hide = 4,
    }

    /// <summary>
    /// #1523 (S4, H2): the notification cards' timing and themed header-line rules. Engine-free (no
    /// Unity call), so the rows run them.
    /// </summary>
    internal static class NotificationThemeRules
    {
        /// <summary>A tip or global card's fade-in, from its creation.</summary>
        internal const float FadeInSeconds = 0.12f;

        /// <summary>A tip or global card's fade-out, over the end of its life.</summary>
        internal const float FadeOutSeconds = 0.25f;

        /// <summary>A status card mirrors StatusEffectIndicate: held this long after its last refresh, then faded to expiry.</summary>
        internal const float StatusHoldSeconds = 2.2f;

        /// <summary>Between an announcement's label and its body on a labelled line.</summary>
        internal const string LabelGap = "  ";

        /// <summary>
        /// The card's alpha at <paramref name="now"/>. <paramref name="showSeconds"/> and
        /// <paramref name="hideSeconds"/> are the lengths a theme's Show and Hide cues returned; 0 keeps
        /// the card's own: a tip or global card fades in over <see cref="FadeInSeconds"/> from its
        /// creation and out over its last <see cref="FadeOutSeconds"/>, a status card shows at once and
        /// fades from the end of its hold to its expiry. A theme's Hide length fades the card over its
        /// last <paramref name="hideSeconds"/>, and a theme's Show length fades any lane in from creation.
        /// </summary>
        internal static float Alpha(NotificationLane lane, NotificationEntry entry, float now, float showSeconds, float hideSeconds)
        {
            float fadeOut;
            if (hideSeconds > 0f)
                fadeOut = Clamp01((entry.ExpiresAt - now) / hideSeconds);
            else if (lane == NotificationLane.Status)
                fadeOut = StatusFade(entry, now);
            else
                fadeOut = Clamp01((entry.ExpiresAt - now) / FadeOutSeconds);

            // Fade-in follows CreatedAt, so a dedupe refresh never fades a card in again.
            if (showSeconds > 0f)
                return Min(Clamp01((now - entry.CreatedAt) / showSeconds), fadeOut);
            if (lane == NotificationLane.Status)
                return fadeOut;
            return Min(Clamp01((now - entry.CreatedAt) / FadeInSeconds), fadeOut);
        }

        /// <summary>
        /// True once the card's own fade-out has begun: past a status card's hold, inside a tip or global
        /// card's last <see cref="FadeOutSeconds"/>. A refresh (a dedupe repost) ends it again.
        /// </summary>
        internal static bool FadingOut(NotificationLane lane, NotificationEntry entry, float now)
        {
            if (lane == NotificationLane.Status)
                return now > entry.LastPostAt + StatusHoldSeconds;
            return entry.ExpiresAt - now < FadeOutSeconds;
        }

        /// <summary>
        /// The text a themed card's header line shows. Unlabelled it is the consumer's own pick, the very
        /// string vanilla wrote: the header, or on a one-line card with no header the body. A look that
        /// labels announcements (<paramref name="labelled"/>) turns a Global-lane card into one line: its
        /// label, <see cref="LabelGap"/>, then its body, the label being the entry's header when it has
        /// one and else its tier's word (NOTICE for Info and Global, WARNING, DANGER). Only a labelled
        /// line allocates; the consumer asks when the header, body or tier changed, never per frame.
        /// </summary>
        internal static string HeaderLine(bool labelled, NotificationLane lane, bool hasBody, NotificationTier tier,
            string header, string body)
        {
            if (labelled && lane == NotificationLane.Global)
            {
                string label = string.IsNullOrEmpty(header) ? TierLabel(tier) : header;
                return string.IsNullOrEmpty(body) ? label : label + LabelGap + body;
            }
            return hasBody || !string.IsNullOrEmpty(header) ? header : body;
        }

        /// <summary>
        /// The word an announcement with no header of its own is labelled with: NOTICE for Info and
        /// Global, WARNING, DANGER; a literal, so it never allocates. #1523 (T2): internal so a theme that
        /// draws the label apart from the line reads the very same words.
        /// </summary>
        internal static string TierLabel(NotificationTier tier)
        {
            switch (tier)
            {
                case NotificationTier.Warning:
                    return "WARNING";
                case NotificationTier.Danger:
                    return "DANGER";
                default:
                    return "NOTICE";
            }
        }

        private static float StatusFade(NotificationEntry entry, float now)
        {
            float holdEnd = entry.LastPostAt + StatusHoldSeconds;
            if (now <= holdEnd)
                return 1f;
            float span = entry.ExpiresAt - holdEnd;
            return span > 0f ? Clamp01((entry.ExpiresAt - now) / span) : 0f;
        }

        // Mathf.Clamp01 and Mathf.Min, written out so the rows need no engine.
        private static float Clamp01(float value)
        {
            if (value < 0f)
                return 0f;
            return value > 1f ? 1f : value;
        }

        private static float Min(float a, float b) => a < b ? a : b;
    }

    /// <summary>
    /// #1523 (H2): the notification renderer's one <see cref="HudSurfaceSlot"/> for
    /// <see cref="HudSurface.Notifications"/> and when it may bind. <see cref="Set"/> binds the root on
    /// the edge where Y4NGZUI comes to own the surface and unbinds on the edge where it loses it (call it
    /// before the stock claims hand back, so the attachment restores the cards first); every other
    /// call is one bool compare. <see cref="SyncIfBound"/> is the <c>HudThemePackages.Changed</c>
    /// handler, the only place the bound slot re-resolves. <see cref="Release"/> is teardown.
    /// Vanilla and a third-party owner never bind. Engine-free.
    /// </summary>
    internal sealed class NotificationThemeBinding
    {
        private bool _bound;

        internal NotificationThemeBinding(HudSurface surface)
        {
            Slot = new HudSurfaceSlot(surface);
        }

        /// <summary>The slot the cards' theme attachment lives in; bind and unbind only through this binding.</summary>
        internal HudSurfaceSlot Slot { get; }

        /// <summary>True between the owned edge and the loss (or teardown) edge.</summary>
        internal bool Bound => _bound;

        /// <summary>
        /// <paramref name="ownedByUs"/> is whether Y4NGZUI owns the surface now. Binds
        /// <paramref name="root"/> when that rose, unbinds when it fell, and does nothing otherwise, so a
        /// root the slot released (destroyed) is not bound again on the next owned frame.
        /// </summary>
        internal void Set(bool ownedByUs, Transform root)
        {
            if (ownedByUs == _bound)
                return;

            _bound = ownedByUs;
            if (ownedByUs)
                Slot.Bind(root);
            else
                Slot.Unbind();
        }

        /// <summary>Releases the attachment before handing stock panels back, in the same ownership update.</summary>
        internal void Apply<T>(bool ownedByUs, Transform root, NotificationIntake<T> intake, T tip, T global, T status) where T : class
        {
            Set(ownedByUs, root);
            intake.SetOwnership(ownedByUs, tip, global, status);
        }

        /// <summary>The active theme or its renderers changed: the bound slot re-resolves; an unbound one has nothing to resolve.</summary>
        internal void SyncIfBound()
        {
            if (_bound)
                Slot.SyncIfChanged();
        }

        /// <summary>Teardown: the attachment restores the cards before the stock hand-back and the destroy.</summary>
        internal void Release()
        {
            _bound = false;
            Slot.Unbind();
        }
    }

    /// <summary>
    /// #1523 (H2): one lane's theme cues. The renderer paints a lane's visible cards in order each
    /// frame; this follows each entry across the lane's cards by its sequence (a new entry shifts the
    /// older ones down a card), so a card plays <see cref="NotificationCardCue.Show"/> once per entry
    /// it shows for the first time, <see cref="NotificationCardCue.Hide"/> once per fade-out, never per
    /// frame, and keeps the fade lengths the theme returned for that entry. Unthemed it plays nothing
    /// and every fade keeps its constants. Engine-free.
    /// </summary>
    internal sealed class NotificationLaneCues
    {
        private readonly Card[] _cards = new Card[NotificationQueue.VisiblePerLane];
        private readonly Card[] _previous = new Card[NotificationQueue.VisiblePerLane];
        private int _count;
        private int _previousCount;
        private bool _themed;
        private bool _priming;

        internal NotificationLaneCues(NotificationLane lane)
        {
            Lane = lane;
        }

        internal NotificationLane Lane { get; }

        /// <summary>
        /// Starts one paint of the lane. Unthemed, the lane forgets every card: nothing plays and every
        /// fade uses the constants. The first themed paint after that primes: it records the cards on
        /// screen without a cue, so a theme that arrives mid-display never replays them.
        /// </summary>
        internal void Begin(bool themed)
        {
            if (!themed)
            {
                Forget();
                return;
            }

            _priming = !_themed;
            _themed = true;
            for (int i = 0; i < _count; i++)
                _previous[i] = _cards[i];
            _previousCount = _count;
            _count = 0;
        }

        /// <summary>Forgets every card, so the next themed paint primes again (a new attachment).</summary>
        internal void Reprime()
        {
            Forget();
        }

        /// <summary>
        /// Card <paramref name="index"/> shows <paramref name="entry"/> this paint; call for the visible
        /// cards in order after <see cref="Begin"/>. Returns the cues to play for it now: Show (then
        /// Warning for a Warning or Danger tier) when the lane did not show the entry last paint, Hide
        /// when its fade-out began since. A negative <paramref name="hideSeconds"/> keeps the constant
        /// fade-outs (<see cref="NotificationThemeRules.FadingOut"/>). A prefab lane passes its Hide clip
        /// length (0: <see cref="NotificationThemeRules.FadeOutSeconds"/>): a tip or global card then
        /// fades from that long before its expiry, a status card from the end of its hold.
        /// </summary>
        internal NotificationCardCue Step(int index, NotificationEntry entry, float now, float hideSeconds = -1f)
        {
            if (!_themed || entry == null || (uint)index >= (uint)_cards.Length)
                return NotificationCardCue.None;

            NotificationCardCue cue = NotificationCardCue.None;
            int carried = FindPrevious(entry.Sequence);
            Card card;
            if (carried >= 0)
            {
                card = _previous[carried];
            }
            else
            {
                card = new Card { Sequence = entry.Sequence };
                if (!_priming)
                {
                    cue = NotificationCardCue.Show;
                    if (entry.Tier >= NotificationTier.Warning)
                        cue |= NotificationCardCue.Warning;
                }
            }

            float lead = 0f;
            bool fadingOut;
            if (hideSeconds < 0f)
            {
                fadingOut = NotificationThemeRules.FadingOut(Lane, entry, now);
            }
            else if (Lane == NotificationLane.Status)
            {
                fadingOut = now >= entry.LastPostAt + NotificationThemeRules.StatusHoldSeconds;
            }
            else
            {
                // A hidden card keeps the lead it hid with, so a shorter clip learned since never ends
                // its fade early; only a refresh that moves its expiry does.
                lead = card.Hidden ? card.HideLead : hideSeconds > 0f ? hideSeconds : NotificationThemeRules.FadeOutSeconds;
                fadingOut = now >= entry.ExpiresAt - lead;
            }

            if (fadingOut)
            {
                if (!card.Hidden)
                {
                    card.Hidden = true;
                    card.HideStartedAt = now;
                    card.HideLead = lead;
                    if (!_priming)
                        cue |= NotificationCardCue.Hide;
                }
            }
            else if (card.Hidden)
            {
                // A refresh brought the card back: its next fade-out plays Hide again.
                card.Hidden = false;
                card.HideSeconds = 0f;
            }

            _cards[index] = card;
            if (index >= _count)
                _count = index + 1;
            return cue;
        }

        /// <summary>The seconds the theme's Show returned for card <paramref name="index"/>'s entry: its fade-in length (0 keeps the constant).</summary>
        internal void SetShowSeconds(int index, float seconds)
        {
            if ((uint)index < (uint)_count)
                _cards[index].ShowSeconds = seconds > 0f ? seconds : 0f;
        }

        /// <summary>The seconds the theme's Hide returned for card <paramref name="index"/>'s entry: its fade-out length (0 keeps the constant).</summary>
        internal void SetHideSeconds(int index, float seconds)
        {
            if ((uint)index < (uint)_count)
                _cards[index].HideSeconds = seconds > 0f ? seconds : 0f;
        }

        /// <summary>True while card <paramref name="index"/>'s entry is past the start of its fade-out.</summary>
        internal bool Fading(int index)
        {
            return (uint)index < (uint)_count && _cards[index].Hidden;
        }

        /// <summary>
        /// A prefab status card retires once its Hide clip has run (from the fade's first paint, for the
        /// length that Hide returned); zero keeps it to the queue's vanilla expiry.
        /// </summary>
        internal bool HideFinished(int index, float now)
        {
            return (uint)index < (uint)_count && _cards[index].Hidden && _cards[index].HideSeconds > 0f
                && now >= _cards[index].HideStartedAt + _cards[index].HideSeconds;
        }

        /// <summary>Card <paramref name="index"/>'s alpha for <paramref name="entry"/>: the theme's fade lengths for it, else the constants.</summary>
        internal float Alpha(int index, NotificationEntry entry, float now)
        {
            if ((uint)index < (uint)_count && _cards[index].Sequence == entry.Sequence)
            {
                Card card = _cards[index];
                return NotificationThemeRules.Alpha(Lane, entry, now, card.ShowSeconds, card.HideSeconds);
            }
            return NotificationThemeRules.Alpha(Lane, entry, now, 0f, 0f);
        }

        private int FindPrevious(long sequence)
        {
            for (int i = 0; i < _previousCount; i++)
            {
                if (_previous[i].Sequence == sequence)
                    return i;
            }
            return -1;
        }

        private void Forget()
        {
            _themed = false;
            _priming = false;
            _count = 0;
            _previousCount = 0;
        }

        /// <summary>
        /// One entry on screen: its sequence (0 for none), whether its fade-out began, its theme fade
        /// lengths, and for a prefab lane when that fade began and how long before expiry it was due.
        /// </summary>
        private struct Card
        {
            internal long Sequence;
            internal bool Hidden;
            internal float ShowSeconds;
            internal float HideSeconds;
            internal float HideStartedAt;
            internal float HideLead;
        }
    }
}
