using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>Where the insanity HUD dropout stands (<see cref="HudDropoutModel"/>).</summary>
    internal enum HudDropoutPhase
    {
        /// <summary>No dropout: the HUD as it is without one.</summary>
        Idle,

        /// <summary>The lead-in flicker, <see cref="HudDropoutModel.LeadInSeconds"/> long.</summary>
        LeadIn,

        /// <summary>The HUD gone, held at alpha 0 for the drawn length.</summary>
        Gone,
    }

    /// <summary>One frame of the game as the insanity HUD dropout sees it; <c>HudDropout</c> fills it.</summary>
    internal struct HudDropoutInput
    {
        /// <summary><c>[Theme] Insanity HUD Dropout</c>.</summary>
        internal bool Enabled;

        /// <summary>The local player and the HUD exist.</summary>
        internal bool HasLocal;

        /// <summary>The local player is alive (not <c>isPlayerDead</c>).</summary>
        internal bool Alive;

        /// <summary>The local player is controlled (<c>isPlayerControlled</c>).</summary>
        internal bool Controlled;

        /// <summary>
        /// The round runs on a moon (<see cref="HudDropoutModel.RoundLive(bool, bool, bool)"/>): not
        /// <c>StartOfRound.inShipPhase</c>, not <c>shipIsLeaving</c>, and <c>TimeOfDay.currentDayTimeStarted</c>.
        /// </summary>
        internal bool RoundLive;

        /// <summary>A gameplay gate term other than the dropout's own shuts the HUD (the pause menu, the terminal, the Hide HUD key...).</summary>
        internal bool OtherTermHides;

        /// <summary>The Immersive frame draws the HUD (<c>HudFlicker.Drives</c>); false is the stock route.</summary>
        internal bool FrameRoute;

        /// <summary>The active HUD theme.</summary>
        internal HudTheme Theme;

        /// <summary>The local player's insanity share, 0..1 (<c>InsanityMeterReader.Share</c>).</summary>
        internal float Share;
    }

    /// <summary>
    /// Every decision of the insanity HUD dropout; <c>HudDropout</c> only applies its outputs. Two events start one: the
    /// insanity share reaching <see cref="OnsetInsanity"/> while the onset arm is set (it re-sets below
    /// <see cref="OnsetRearm"/>), and reaching <see cref="MaxInsanity"/> while the max arm is set (it re-sets below
    /// <see cref="MaxRearm"/>); both in one step are one dropout. The first dropout since a reset is normal, every later
    /// one <see cref="Longer"/>. A dropout is a lead-in of <see cref="LeadInSeconds"/>, then the HUD gone for a drawn
    /// [<see cref="GoneMinSeconds"/>, <see cref="GoneMaxSeconds"/>) seconds, or [<see cref="LongerMinSeconds"/>,
    /// <see cref="LongerMaxSeconds"/>) when longer, then back at once.
    /// <para>An event while a dropout runs is dropped and its arm used up, so nothing chains. While a dropout cannot start
    /// (the toggle off, no local player, dead, not controlled, another gate term hiding the HUD) an event waits with its arm
    /// still set, and a share below a re-arm level still re-arms. A running dropout ends at once, everything back, on any
    /// of those, on the round not live, and when the route or the theme differs from the one it started on. A reset (the
    /// round not live, <see cref="Reset"/>, a new model) clears both arms and makes the next dropout normal; each arm sets
    /// again on the first step its share is below its re-arm level, so a landing (share 0) arms both at once and a reset
    /// with the share held high starts nothing until the share falls and rises through the level again.
    /// <see cref="End"/> and <see cref="Reset"/> are the hooks' ways out.</para>
    /// <para>The lead-in on the stock route is a faulty bulb (<see cref="StockFactor"/>), drawn once at the start from the
    /// seed: on stretches near 1 that shrink toward the end, faults of [<see cref="FaultMinSeconds"/>,
    /// <see cref="FaultMaxSeconds"/>] seconds that cut to <see cref="HudOpacity.DropoutMin"/> or dip into
    /// [<see cref="DipLevelMin"/>, <see cref="DipLevelMax"/>], the first fault a dip and the last a cut that ends exactly at
    /// <see cref="LeadInSeconds"/>. On the frame route the lead-in is the flicker model's (<see cref="LeadInFrame"/>).</para>
    /// <para>Engine-free and client-local: time comes in as an argument, every draw is <see cref="HudFlickerModel.Draw"/>
    /// of the seed, so a seed and the step times fix the outputs. Idle, a step is a few comparisons; nothing ever
    /// allocates.</para>
    /// </summary>
    internal sealed class HudDropoutModel
    {
        internal const float OnsetInsanity = HudFlickerModel.OnsetInsanity;
        internal const float OnsetRearm = 0.35f;
        internal const float MaxInsanity = 0.99f;
        internal const float MaxRearm = 0.9f;

        internal const float LeadInSeconds = 1.5f;
        internal const float GoneMinSeconds = 3f;
        internal const float GoneMaxSeconds = 4f;
        internal const float LongerMinSeconds = 7f;
        internal const float LongerMaxSeconds = 8f;

        internal const float FaultMinSeconds = 0.03f;
        internal const float FaultMaxSeconds = 0.15f;
        internal const float OnLongestSeconds = 0.25f; // an on stretch's mean length at the lead-in's start
        internal const float OnShortestSeconds = 0.04f; // and at its end
        internal const float OnJitterMin = 0.6f; // each on stretch's mean scaled by a draw from this range
        internal const float OnJitterMax = 1.4f;
        internal const float OnLevelMin = 0.9f; // an on stretch's level, a draw up to 1
        internal const float DipLevelMin = 0.25f;
        internal const float DipLevelMax = 0.6f;
        internal const float CutShare = 0.5f; // of the faults between the first and the last

        /// <summary>The most stretches one lead-in holds; the shortest pair is 54 ms, so 1.5 s needs fewer than 60.</summary>
        internal const int MaxSegments = 64;

        private const int SaltGone = 1;
        private const int SaltLastCut = 2;
        private const int SaltLength = 3;
        private const int SaltLevel = 4;
        private const int SaltKind = 5;

        private readonly float[] _segmentEnd = new float[MaxSegments];
        private readonly float[] _segmentLevel = new float[MaxSegments];
        private int _segments;
        private int _segment;

        private uint _seed;
        private int _dropouts;
        private bool _onsetArmed;
        private bool _maxArmed;
        private bool _longerNext;
        private float _start;
        private float _goneEnd;
        private bool _route;
        private HudTheme _theme;

        internal HudDropoutModel(uint seed)
        {
            Reset(seed);
        }

        internal HudDropoutPhase Phase { get; private set; }

        /// <summary>The running (or last) dropout is a longer one.</summary>
        internal bool Longer { get; private set; }

        /// <summary>The HUD is gone: the holds and the gate term on, the HUD's sounds silent.</summary>
        internal bool Gone => Phase == HudDropoutPhase.Gone;

        /// <summary>The lead-in runs on the frame route: the flicker model takes it.</summary>
        internal bool LeadInFrame => Phase == HudDropoutPhase.LeadIn && _route;

        /// <summary>The faulty bulb's value during a stock-route lead-in, for HUD opacity's dropout factor; exactly 1 otherwise.</summary>
        internal float StockFactor { get; private set; } = 1f;

        /// <summary>How long the running (or last) dropout's HUD stays gone, seconds.</summary>
        internal float GoneSeconds { get; private set; }

        /// <summary>Dropouts started since the last <see cref="Reset"/>.</summary>
        internal int Dropouts => _dropouts;

        /// <summary>The faulty bulb's stretches of the running (or last) dropout.</summary>
        internal int Segments => _segments;

        /// <summary>The end of stretch <paramref name="index"/>, seconds into the lead-in.</summary>
        internal float SegmentEnd(int index) => _segmentEnd[index];

        /// <summary>The level of stretch <paramref name="index"/>.</summary>
        internal float SegmentLevel(int index) => _segmentLevel[index];

        /// <summary>
        /// The round runs on a moon: not in the ship phase, the ship not leaving (vanilla clears the day clock only at the
        /// round's end, after the takeoff) and the day clock started (vanilla holds insanity at 0 before it).
        /// </summary>
        internal static bool RoundLive(bool inShipPhase, bool shipIsLeaving, bool dayStarted) =>
            !inShipPhase && !shipIsLeaving && dayStarted;

        /// <summary>
        /// One frame at <paramref name="now"/> (unscaled seconds): ends a dropout that may no longer run, moves a running
        /// one through its phases, then re-arms and starts one on an event.
        /// </summary>
        internal void Step(float now, in HudDropoutInput input)
        {
            if (!input.RoundLive)
            {
                if (Phase != HudDropoutPhase.Idle)
                    End();
                _onsetArmed = false;
                _maxArmed = false;
                _longerNext = false;
                return;
            }

            bool can = input.Enabled && input.HasLocal && input.Alive && input.Controlled && !input.OtherTermHides;
            if (Phase != HudDropoutPhase.Idle)
            {
                if (!can || input.FrameRoute != _route || input.Theme != _theme)
                    End();
                else
                    Advance(now);
            }

            float share = input.Share;
            if (share < OnsetRearm)
                _onsetArmed = true;
            if (share < MaxRearm)
                _maxArmed = true;
            bool onset = _onsetArmed && share >= OnsetInsanity;
            bool max = _maxArmed && share >= MaxInsanity;
            if (!onset && !max)
                return;
            if (Phase == HudDropoutPhase.Idle && !can)
                return;

            if (onset)
                _onsetArmed = false;
            if (max)
                _maxArmed = false;
            if (Phase == HudDropoutPhase.Idle)
                Begin(now, input);
        }

        /// <summary>Ends a running dropout at once, everything back; the arms and the first-dropout flag stay.</summary>
        internal void End()
        {
            StockFactor = 1f;
            Phase = HudDropoutPhase.Idle;
        }

        /// <summary>
        /// Ends a running dropout and starts over from <paramref name="seed"/>: both arms clear until the share is below
        /// their re-arm levels, the next dropout normal.
        /// </summary>
        internal void Reset(uint seed)
        {
            End();
            _seed = seed;
            _dropouts = 0;
            _onsetArmed = false;
            _maxArmed = false;
            _longerNext = false;
        }

        private void Begin(float now, in HudDropoutInput input)
        {
            uint seed = unchecked(_seed + (uint)_dropouts * 0x9E3779B9u);
            _dropouts++;
            Longer = _longerNext;
            _longerNext = true;
            GoneSeconds = Longer
                ? Lerp(LongerMinSeconds, LongerMaxSeconds, HudFlickerModel.Draw(seed, 0, SaltGone))
                : Lerp(GoneMinSeconds, GoneMaxSeconds, HudFlickerModel.Draw(seed, 0, SaltGone));
            _route = input.FrameRoute;
            _theme = input.Theme;
            _start = now;
            _goneEnd = now + LeadInSeconds + GoneSeconds;
            FillBulb(seed);
            Phase = HudDropoutPhase.LeadIn;
            Advance(now);
        }

        private void Advance(float now)
        {
            if (Phase == HudDropoutPhase.LeadIn)
            {
                float seconds = now - _start;
                if (seconds < LeadInSeconds)
                {
                    StockFactor = _route ? 1f : Bulb(seconds);
                    return;
                }

                StockFactor = 1f;
                Phase = HudDropoutPhase.Gone;
            }

            if (now >= _goneEnd)
                End();
        }

        // The stretch holding seconds, found from the last one read: a lead-in's time only moves on.
        private float Bulb(float seconds)
        {
            while (_segment < _segments - 1 && seconds >= _segmentEnd[_segment])
                _segment++;
            return _segmentLevel[_segment];
        }

        // On stretches and faults in turn up to the last cut's start, then the last cut to LeadInSeconds.
        private void FillBulb(uint seed)
        {
            float lastCut = LeadInSeconds - Lerp(FaultMinSeconds, FaultMaxSeconds, HudFlickerModel.Draw(seed, 0, SaltLastCut));
            float cursor = 0f;
            int count = 0;
            while (count < MaxSegments - 1)
            {
                float length;
                float level;
                if ((count & 1) == 0)
                {
                    float mean = Lerp(OnLongestSeconds, OnShortestSeconds, cursor / LeadInSeconds);
                    length = mean * Lerp(OnJitterMin, OnJitterMax, HudFlickerModel.Draw(seed, count, SaltLength));
                    level = Lerp(OnLevelMin, 1f, HudFlickerModel.Draw(seed, count, SaltLevel));
                }
                else
                {
                    length = Lerp(FaultMinSeconds, FaultMaxSeconds, HudFlickerModel.Draw(seed, count, SaltLength));
                    bool cut = count > 1 && HudFlickerModel.Draw(seed, count, SaltKind) < CutShare;
                    level = cut ? HudOpacity.DropoutMin : Lerp(DipLevelMin, DipLevelMax, HudFlickerModel.Draw(seed, count, SaltLevel));
                }

                cursor += length;
                bool last = cursor >= lastCut;
                _segmentEnd[count] = last ? lastCut : cursor;
                _segmentLevel[count] = level;
                count++;
                if (last)
                    break;
            }

            _segmentEnd[count] = LeadInSeconds;
            _segmentLevel[count] = HudOpacity.DropoutMin;
            _segments = count + 1;
            _segment = 0;
        }

        private static float Lerp(float a, float b, float t) => a + (b - a) * t;
    }
}
