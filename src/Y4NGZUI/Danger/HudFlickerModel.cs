using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Immersive;

namespace Y4NGZUI
{
    /// <summary>The Immersive frame's surfaces that dip when the HUD flickers; <see cref="None"/> is every surface that never does.</summary>
    internal enum HudFlickerSurface
    {
        None = 0,
        /// <summary>The vitals' lines and the oxygen row under their root.</summary>
        Vitals,
        /// <summary>The perk row.</summary>
        Perk,
        /// <summary>The clock and the compass the clock carries.</summary>
        Clock,
        ContractCard,
        MoonCard,
        /// <summary>The hotbar and the utility slot, which draws at the hotbar's alpha.</summary>
        Hotbar,
        Chat,
        ControlTips,
        Notices,
        /// <summary>The pickup line.</summary>
        Pickup,
        Radar,
    }

    /// <summary>
    /// What <see cref="HudFlickerModel.Step(float, in HudFlickerInput)"/> needs of the game for one frame, read by the
    /// driver. The fields of the route not taken are ignored.
    /// </summary>
    internal struct HudFlickerInput
    {
        /// <summary>There is a local player and it is not dead.</summary>
        public bool Alive;
        /// <summary>The gameplay HUD shows (not hidden by a hold or a station).</summary>
        public bool HudShown;
        /// <summary>The Immersive frame draws the HUD: the surfaces dip. False is the stock route: HUD opacity's flicker factor dips.</summary>
        public bool FrameRoute;
        /// <summary>The active HUD theme; a change ends everything, as a change of route does.</summary>
        public HudTheme Theme;
        /// <summary>The round runs on a moon; the fear flicker exists only then.</summary>
        public bool RoundLive;
        /// <summary>The stock fear screen filter's weight.</summary>
        public float FearWeight;
        /// <summary>Stock route: helmet immersion is on, the one switch of the fear flicker there.</summary>
        public bool Immersion;
        /// <summary>Frame route: the insanity share.</summary>
        public float Insanity;
        /// <summary>Frame route: the light's strength.</summary>
        public float Light;
        /// <summary>Frame route: the display brightness the local hit's flicker asks for, 1 for none.</summary>
        public float HitBrightness;
        /// <summary>Frame route: the surfaces that show now, <see cref="HudFlickerModel.Bit"/> each.</summary>
        public int Showing;
        /// <summary>Frame route: the insanity HUD dropout's lead-in runs.</summary>
        public bool LeadIn;
    }

    /// <summary>
    /// The HUD flicker's one table of numbers and its per-frame steps: a multiplier for each <see cref="HudFlickerSurface"/>,
    /// 1 - max(hit dip, the surface's burst dip, the surface's fear dip, the surface's flutter dip), so the deepest dip
    /// wins and none ever stacks on another, and on the stock route one factor for HUD opacity (<see cref="StockFactor"/>).
    /// Engine-free: time, the light strength, the hit's display brightness, the fear filter's weight, the surfaces that
    /// exist and where the sound driver's voices are heard (<see cref="IHudSoundOut"/>) come in as arguments, so the test
    /// projects link it.
    /// <para>A sound's dips are its <see cref="HudSoundDipTable"/> read at the sample position the listener hears
    /// (<see cref="IHudSoundOut.TryHeard"/>), never at a time of the model's own: a voice not heard yet dips nothing, and a
    /// dip of level l at strength r in 0..1 is <c>lerp(lerp(<see cref="DepthMinAtOnset"/>, <see cref="DepthMinAtFull"/>, r),
    /// lerp(<see cref="DepthMaxAtOnset"/>, <see cref="DepthMaxAtFull"/>, r), l)</c> deep.</para>
    /// <para>The insanity flicker is nothing below <see cref="OnsetInsanity"/> (not a number included) and while the light
    /// is off. Above it, with r = (x - onset) / (1 - onset) in 0..1, a burst is due every <c>lerp(<see cref="GapSlowSeconds"/>,
    /// <see cref="GapFastSeconds"/>, r)</c> seconds on average, start to start, each gap scaled by a draw from
    /// [<see cref="GapJitterMin"/>, <see cref="GapJitterMax"/>]. A phase accumulator advances by dt over that mean gap and
    /// a burst is due when it passes the draw, so a change of x acts at once, and a burst never starts inside another. A
    /// due burst draws its dip count (<see cref="DipCount"/>) and plays the insanity burst sound whose dips are nearest that
    /// count (<see cref="HudSoundDips.PickBurst"/>) on <see cref="HudVoice.Burst"/>; its dips are that sound's table at r,
    /// every surface reading it its own delay (up to <see cref="SurfaceDelayMax"/>) behind what is heard and taking its own
    /// share of each dip's depth, so the surfaces never go down as one slab, and only while the sound is heard short of its
    /// end. The burst ends with its sound. A sound that does not play leaves its burst empty, and the schedule goes on.</para>
    /// <para>The stock game's fear screen filter is visible from a weight of <see cref="FearVisibleWeight"/>, and from there
    /// r = <see cref="FearRise"/>(weight). While it is visible and its switch is on (the frame route: the light on; the stock
    /// route: helmet immersion), the fear loop plays on <see cref="HudVoice.Fear"/>, started the step the fear becomes
    /// visible, and its dips are the loop's table, on the frame route each surface with its own delay and share at the
    /// larger of the fear's r and, with the insanity flicker on, the insanity's (a delay reaching back before the loop's
    /// start reads nothing until the loop has wrapped once, and the loop's tail after), on the stock route at the fear's r
    /// as 1 - <see cref="StockFactor"/>. While the loop plays no burst sound plays (a running one stops when the loop starts)
    /// and no burst dips, the schedule going on. Once the fear ends the loop fades out over <see cref="FearFadeSeconds"/>,
    /// its gain and every one of its dips falling from 1 to 0, and stops; the fear back during the fade puts the gain back
    /// at 1. A loop that does not play gives no fear dips until the fear next becomes visible.</para>
    /// <para><see cref="Step(float, in HudFlickerInput)"/> is the driver's entry: it ends everything, both voices stopped
    /// and every multiplier and <see cref="StockFactor"/> back at 1 under a new seed, the step the local player is gone or
    /// dead, the HUD hides, the round stops being live, or the route or the theme changes, and runs the frame or the stock
    /// step otherwise, with the fear only while the round is live.</para>
    /// <para>The insanity HUD dropout's lead-in (the <c>leadIn</c> of the frame step) runs silent bursts whatever the light
    /// and the insanity share: at r = 1, the next starting as soon as the last ends, each a few rectangular dips drawn from
    /// the burst table (their count, length, gap and depth lerp with r between their onset and full ranges) with each
    /// surface's delay and share; no burst sound starts during it. Its dips are alphas as the insanity flicker's are, so the
    /// light at 0 gives the same lead-in, and no multiplier is ever held at 0. The step the flag falls ends a burst the
    /// lead-in started, starts the phase over (so the next insanity burst is a whole gap draw away) and writes every
    /// multiplier again; the hit dip, the fear and the flutter go on as they were.</para>
    /// <para>While the light is on, one flutter dips a single surface that has a member, drawn at random, to
    /// <c>1 - <see cref="FlutterDim"/> x strength</c> of its display brightness for
    /// [<see cref="FlutterMinSeconds"/>, <see cref="FlutterMaxSeconds"/>] seconds; the next starts a draw from
    /// [<see cref="FlutterGapMin"/>, <see cref="FlutterGapMax"/>] seconds after the last one's start (after the first step
    /// with the light on, for the first), so it is never periodic. The light at 0 drops the schedule and any flutter. The hit
    /// dip is the display brightness the hit flicker asks for, the same on every surface.</para>
    /// <para>The hit's and the flutter's display brightness go through <see cref="VisorHudLightPlan.SurfaceAlpha"/>, the
    /// alpha a surface draws at so its ink shows that brightness under the light's overlay; the burst and fear dips are
    /// alpha numbers as they are. Every draw is an integer hash of (seed, index, salt), so a seed, the step times and the
    /// heard positions fix the output, and nothing allocates.</para>
    /// </summary>
    internal sealed class HudFlickerModel
    {
        internal const int SurfaceCount = 12;

        /// <summary>The insanity share below which the insanity flicker does not exist, and from which r is 0.</summary>
        internal const float OnsetInsanity = 0.4f;
        internal const float GapSlowSeconds = 8f; // mean start-to-start gap at the onset
        internal const float GapFastSeconds = 2f; // and at full insanity
        internal const float GapJitterMin = 0.75f;
        internal const float GapJitterMax = 1.25f;

        /// <summary>
        /// The stock fear screen filter's weight from which the fear flicker exists: half of 0.4, the weakest weight the
        /// stock game holds the filter at while fear drives it.
        /// </summary>
        internal const float FearVisibleWeight = 0.2f;

        /// <summary>Unscaled seconds the fear loop and its dips take to fade from gain 1 to 0 once the fear ends.</summary>
        internal const float FearFadeSeconds = 0.6f;

        internal const int MaxDips = 5;
        internal const float DipsMinAtOnset = 1f;
        internal const float DipsMinAtFull = 2f;
        internal const float DipsMaxAtOnset = 1f;
        internal const float DipsMaxAtFull = MaxDips;

        internal const float DipSecondsMinAtOnset = 0.05f;
        internal const float DipSecondsMinAtFull = 0.04f;
        internal const float DipSecondsMaxAtOnset = 0.08f;
        internal const float DipSecondsMaxAtFull = 0.12f;

        internal const float DipGapMinSeconds = 0.04f; // between two dips of one burst
        internal const float DipGapMaxSeconds = 0.12f;

        internal const float DepthMinAtOnset = 0.2f;
        internal const float DepthMinAtFull = 0.45f;
        internal const float DepthMaxAtOnset = 0.3f;
        internal const float DepthMaxAtFull = 0.8f;

        internal const float SurfaceDelayMax = 0.06f; // each surface's own delay into a burst or the fear loop
        internal const float ShareMin = 0.7f; // each surface's own share of a dip's depth
        internal const float ShareMax = 1f;

        internal const float FlutterDim = 0.2f; // display brightness a flutter takes away at strength 1
        internal const float FlutterGapMin = 10f; // start to start
        internal const float FlutterGapMax = 20f;
        internal const float FlutterMinSeconds = 0.03f;
        internal const float FlutterMaxSeconds = 0.07f;

        private const int SaltGap = 1;
        private const int SaltCount = 2;
        private const int SaltPick = 3;
        private const int SaltDip = 16; // + 4 per dip: length, gap, depth
        private const int SaltDelay = 128; // + the surface
        private const int SaltShare = 192; // + the surface
        private const int SaltFlutterGap = 256;
        private const int SaltFlutterSurface = 257;
        private const int SaltFlutterLength = 258;
        private const int SaltFearDelay = 320; // + the surface
        private const int SaltFearShare = 384; // + the surface
        private const int RouteFrame = 1;
        private const int RouteStock = 2;

        private readonly IHudSoundOut _sound;
        private readonly float[] _multiplier = new float[SurfaceCount];
        private readonly float[] _delay = new float[SurfaceCount];
        private readonly float[] _share = new float[SurfaceCount];
        private readonly int[] _fearDelay = new int[SurfaceCount];
        private readonly float[] _fearShare = new float[SurfaceCount];
        // The running lead-in burst's dips, seconds from its start.
        private readonly float[] _dipStart = new float[MaxDips];
        private readonly float[] _dipEnd = new float[MaxDips];
        private readonly float[] _dipDepth = new float[MaxDips];

        private uint _seed;
        private int _bursts;
        private float _threshold;
        private float _phase;
        private float _lastNow;
        private bool _on;
        private bool _burstActive;
        private float _burstStart;
        private float _burstEnd;
        private int _dipCount;
        // The running burst's sound (null for a lead-in burst) and where it is heard this step (below 0: nothing yet).
        private HudSoundDipTable _burstTable;
        private int _burstAt;
        private bool _dirty;
        private int _changed;
        // The next flutter's start (-infinity: none scheduled), how many have started, and the running one.
        private float _flutterNext;
        private int _flutters;
        private bool _flutterActive;
        private float _flutterEnd;
        private int _flutterSurface;
        private float _flutterDip;
        // The last step ran the dropout's lead-in, and the running burst is one the lead-in started.
        private bool _leadIn;
        private bool _leadInBurst;
        // The fear filter was visible with its switch on at the last step; the fear loop plays (its fade included) at that
        // gain, the fade began then, the loops started so far (the index of their draws), where it is heard this step (below
        // 0: nothing yet, or no loop) and whether it has wrapped since it started (before that, a surface whose delay
        // reaches back before the loop's start reads nothing).
        private bool _afraid;
        private bool _fearLoop;
        private float _fearGain;
        private float _fadeStart;
        private int _fears;
        private int _fearAt = -1;
        private bool _fearWrapped;
        // Which route (0 none yet), theme and round state the last driver step ran.
        private int _route;
        private HudTheme _theme;
        private bool _roundLive;

        /// <summary>A model whose sounds never play: the schedules run, and no sound dips.</summary>
        internal HudFlickerModel(uint seed)
            : this(seed, Silent.Instance)
        {
        }

        internal HudFlickerModel(uint seed, IHudSoundOut sound)
        {
            _sound = sound;
            Reset(seed);
        }

        /// <summary>Bursts due since the last <see cref="Reset"/>, played or not.</summary>
        internal int Bursts => _bursts;

        /// <summary>The surfaces (a bit each, <see cref="Bit"/>) whose multiplier the last step or <see cref="Reset"/> changed.</summary>
        internal int Changed => _changed;

        /// <summary>The factor HUD opacity's flicker takes on the stock route, in (0, 1]: 1 - the fear loop's dip, 1 while none shows.</summary>
        internal float StockFactor { get; private set; }

        /// <summary>The bit of <paramref name="surface"/> in <see cref="Changed"/>.</summary>
        internal static int Bit(HudFlickerSurface surface) => 1 << (int)surface;

        /// <summary>The multiplier of <paramref name="surface"/>, in (0, 1]: 1 for <see cref="HudFlickerSurface.None"/> and any value out of range.</summary>
        internal float Multiplier(HudFlickerSurface surface)
        {
            int index = (int)surface;
            return (uint)index < SurfaceCount ? _multiplier[index] : 1f;
        }

        /// <summary>The delay of <paramref name="surface"/> into the last burst, seconds.</summary>
        internal float BurstDelay(HudFlickerSurface surface) => _delay[(int)surface];

        /// <summary>The share of the last burst's depth <paramref name="surface"/> takes.</summary>
        internal float BurstShare(HudFlickerSurface surface) => _share[(int)surface];

        /// <summary>The delay of <paramref name="surface"/> behind what is heard of the fear loop, clip samples, drawn each time the loop starts.</summary>
        internal int FearDelay(HudFlickerSurface surface) => _fearDelay[(int)surface];

        /// <summary>The share of the fear loop's depth <paramref name="surface"/> takes, drawn each time the loop starts.</summary>
        internal float FearShare(HudFlickerSurface surface) => _fearShare[(int)surface];

        /// <summary>The share r in 0..1 of the way from the onset to full insanity; 0 at or below the onset and for not a number.</summary>
        internal static float Rise(float insanity01)
        {
            float r = (insanity01 - OnsetInsanity) / (1f - OnsetInsanity);
            return r > 0f ? (r < 1f ? r : 1f) : 0f;
        }

        /// <summary>The share r in 0..1 of the way from <see cref="FearVisibleWeight"/> to a full filter; 0 at or below the weight and for not a number.</summary>
        internal static float FearRise(float weight)
        {
            float r = (weight - FearVisibleWeight) / (1f - FearVisibleWeight);
            return r > 0f ? (r < 1f ? r : 1f) : 0f;
        }

        /// <summary>
        /// The dip count burst <paramref name="burst"/> draws under <paramref name="seed"/> at strength <paramref name="r"/>:
        /// from <c>lerp(<see cref="DipsMinAtOnset"/>, <see cref="DipsMinAtFull"/>, r)</c> to
        /// <c>lerp(<see cref="DipsMaxAtOnset"/>, <see cref="DipsMaxAtFull"/>, r)</c>, each rounded.
        /// </summary>
        internal static int DipCount(uint seed, int burst, float r)
        {
            int fewest = (int)(Lerp(DipsMinAtOnset, DipsMinAtFull, r) + 0.5f);
            int most = (int)(Lerp(DipsMaxAtOnset, DipsMaxAtFull, r) + 0.5f);
            int count = fewest + (int)(Draw(seed, burst, SaltCount) * (most - fewest + 1));
            return count < most ? count : most;
        }

        /// <summary>
        /// Forgets everything and starts over from <paramref name="seed"/>, both voices stopped and every multiplier at 1;
        /// returns the surfaces whose multiplier that changed (also <see cref="Changed"/>).
        /// </summary>
        internal int Reset(uint seed)
        {
            _sound.Stop(HudVoice.Fear);
            _sound.Stop(HudVoice.Burst);
            int changed = 0;
            for (int s = 0; s < SurfaceCount; s++)
            {
                if (_multiplier[s] != 1f)
                    changed |= 1 << s;
                _multiplier[s] = 1f;
            }

            _seed = seed;
            _bursts = 0;
            _threshold = Jitter(0);
            _phase = 0f;
            _on = false;
            _burstActive = false;
            _burstTable = null;
            _dirty = false;
            _flutterNext = float.NegativeInfinity;
            _flutters = 0;
            _flutterActive = false;
            _leadIn = false;
            _leadInBurst = false;
            _afraid = false;
            _fearLoop = false;
            _fears = 0;
            _fearAt = -1;
            StockFactor = 1f;
            return _changed = changed;
        }

        /// <summary>
        /// One frame of the frame route at <paramref name="now"/> (unscaled seconds). <paramref name="light"/> is the light's
        /// strength (0 is off; the flutter, the insanity flicker and the fear flicker exist only above 0),
        /// <paramref name="insanity01"/> the insanity share, <paramref name="hitBrightness"/> (0..1, 1 for none) the display
        /// brightness the local hit's flicker asks for, and <paramref name="showing"/> the surfaces that show now
        /// (<see cref="Bit"/> each; a flutter lands only on one of them). <paramref name="leadIn"/> runs silent bursts back to
        /// back at full strength, whatever the light and the share. <paramref name="fear"/> is the stock fear filter's weight.
        /// Idle, with nothing running and no flutter due, it is a few comparisons.
        /// </summary>
        internal void Step(float now, float insanity01, float light, float hitBrightness, int showing, bool leadIn = false, float fear = 0f)
        {
            _changed = 0;
            float strength = VisorHudLightModel.ClampStrength(light);
            if (strength > 0f)
            {
                if (_flutterActive && now >= _flutterEnd)
                    _flutterActive = false;
                if (now >= _flutterNext)
                    Flutter(now, strength, showing);
            }
            else if (_flutterActive || _flutterNext != float.NegativeInfinity)
            {
                _flutterActive = false;
                _flutterNext = float.NegativeInfinity;
            }

            float hit = hitBrightness < 1f ? 1f - VisorHudLightPlan.SurfaceAlpha(hitBrightness, strength) : 0f;
            if (_leadIn && !leadIn)
                EndLeadIn();
            _leadIn = leadIn;
            bool insane = strength > 0f && insanity01 >= OnsetInsanity;
            float insanityRise = insane ? Rise(insanity01) : 0f;
            Fear(now, strength > 0f && fear >= FearVisibleWeight);
            bool on = leadIn || insane;
            if (!on && hit == 0f && !_flutterActive && !_dirty && !_fearLoop)
            {
                _on = false;
                EndBurst();
                return;
            }

            if (on)
            {
                Advance(now, leadIn ? 1f : insanityRise, leadIn);
            }
            else
            {
                _on = false;
                EndBurst();
                _phase = 0f;
            }

            float fearRise = FearRise(fear);
            if (insanityRise > fearRise)
                fearRise = insanityRise;
            HudSoundDipTable loop = HudSoundDips.FearLoop;
            bool dirty = false;
            for (int s = 1; s < SurfaceCount; s++)
            {
                float burst = BurstDip(s, now, insanityRise);
                float dip = hit > burst ? hit : burst;
                if (_fearAt >= 0)
                {
                    int at = _fearAt - _fearDelay[s];
                    float afraid = Depth(loop.LevelAt(at < 0 && _fearWrapped ? at + loop.Samples : at), fearRise) * _fearShare[s] * _fearGain;
                    if (afraid > dip)
                        dip = afraid;
                }

                if (_flutterActive && s == _flutterSurface && _flutterDip > dip)
                    dip = _flutterDip;
                float multiplier = 1f - dip;
                if (multiplier != _multiplier[s])
                {
                    _multiplier[s] = multiplier;
                    _changed |= 1 << s;
                }

                dirty |= dip > 0f;
            }

            _dirty = dirty;
        }

        /// <summary>
        /// One frame from the game at <paramref name="now"/>: everything ends at once under a new seed, both voices stopped
        /// (<see cref="Changed"/> tells the surfaces that moved), when the player is gone or dead, the HUD is hidden, the round
        /// stopped being live, or the route or the theme changed since the last step, and a model that is not quiet; then,
        /// with a player and a shown HUD, the frame step or the stock step runs. The fear weight counts only while the round
        /// is live, and on the stock route only with helmet immersion on.
        /// </summary>
        internal void Step(float now, in HudFlickerInput input)
        {
            int route = input.FrameRoute ? RouteFrame : RouteStock;
            bool moved = route != _route || input.Theme != _theme || (_roundLive && !input.RoundLive);
            _route = route;
            _theme = input.Theme;
            _roundLive = input.RoundLive;
            bool absent = !input.Alive || !input.HudShown;
            int reset = 0;
            if ((absent || moved) && !Quiet)
                reset = Reset(Mix(unchecked(_seed + 0x9E3779B9u)));
            if (absent)
            {
                _changed = reset;
                return;
            }

            float fear = input.RoundLive ? input.FearWeight : 0f;
            if (input.FrameRoute)
                Step(now, input.Insanity, input.Light, input.HitBrightness, input.Showing, input.LeadIn, fear);
            else
                StepStock(now, fear, input.Immersion);
            _changed |= reset;
        }

        // Nothing runs, plays or is scheduled: a reset would change nothing.
        private bool Quiet =>
            !_burstActive && !_dirty && !_on && !_afraid && !_fearLoop && !_flutterActive && _flutterNext == float.NegativeInfinity
            && !_leadIn && StockFactor == 1f;

        // One frame of the stock route: the fear loop from the filter's weight while helmet immersion (on) lets it show,
        // StockFactor 1 - its dip at the fear's r, no delay and no share.
        private void StepStock(float now, float fear, bool on)
        {
            _changed = 0;
            Fear(now, on && fear >= FearVisibleWeight);
            StockFactor = _fearAt >= 0 ? 1f - Depth(HudSoundDips.FearLoop.LevelAt(_fearAt), FearRise(fear)) * _fearGain : 1f;
        }

        // The fear visible with its switch on (afraid) or not this step: the loop starts the step the fear becomes visible
        // (one that does not play is tried again only the next time), its fade starts the step the fear ends and stops it
        // at gain 0, and the fear back during the fade puts the gain back at 1; _fearAt is where the loop is heard now, and
        // a heard position below the last one is the loop wrapping.
        private void Fear(float now, bool afraid)
        {
            if (afraid && !_afraid)
            {
                if (_fearLoop)
                {
                    _fearGain = 1f;
                    _sound.SetGain(HudVoice.Fear, 1f);
                }
                else
                {
                    StartFear();
                }
            }
            else if (!afraid && _fearLoop)
            {
                if (_afraid)
                    _fadeStart = now;
                float gain = 1f - (now - _fadeStart) / FearFadeSeconds;
                if (gain <= 0f)
                {
                    _sound.Stop(HudVoice.Fear);
                    _fearLoop = false;
                }
                else if (gain != _fearGain)
                {
                    _fearGain = gain;
                    _sound.SetGain(HudVoice.Fear, gain);
                }
            }

            _afraid = afraid;
            int last = _fearAt;
            _fearAt = _fearLoop && _sound.TryHeard(HudVoice.Fear, out int heard, out _) ? heard : -1;
            if (_fearAt >= 0 && _fearAt < last)
                _fearWrapped = true;
        }

        // Plays the fear loop and, when it plays, draws each surface's delay (in the loop's samples) and share and ends a
        // burst whose sound runs: the loop takes over.
        private void StartFear()
        {
            _fearLoop = _sound.Play(HudVoice.Fear, HudSound.FearLoop, true);
            if (!_fearLoop)
                return;

            _fearGain = 1f;
            _fearWrapped = false;
            int index = _fears++;
            float samples = SurfaceDelayMax * HudSoundDips.FearLoop.Frequency;
            for (int s = 1; s < SurfaceCount; s++)
            {
                _fearDelay[s] = (int)(samples * Unit(index, SaltFearDelay + s));
                _fearShare[s] = Lerp(ShareMin, ShareMax, Unit(index, SaltFearShare + s));
            }

            if (_burstTable != null)
                EndBurst();
        }

        // A flutter is due (or, with none scheduled, the light has just come on): starts it on a showing surface and schedules
        // the next; with no surface showing the flutter is skipped and the next is drawn as usual.
        private void Flutter(float now, float strength, int showing)
        {
            if (_flutterNext != float.NegativeInfinity)
            {
                int index = _flutters++;
                _flutterSurface = PickSurface(index, showing);
                _flutterActive = _flutterSurface != 0;
                if (_flutterActive)
                {
                    _flutterDip = 1f - VisorHudLightPlan.SurfaceAlpha(1f - FlutterDim * strength, strength);
                    _flutterEnd = now + Lerp(FlutterMinSeconds, FlutterMaxSeconds, Unit(index, SaltFlutterLength));
                }
            }

            _flutterNext = now + Lerp(FlutterGapMin, FlutterGapMax, Unit(_flutters, SaltFlutterGap));
        }

        // The flutter's surface: a draw among the set bits of showing (never None), 0 when there is none.
        private int PickSurface(int index, int showing)
        {
            int count = 0;
            for (int s = 1; s < SurfaceCount; s++)
                count += (showing >> s) & 1;
            if (count == 0)
                return 0;

            int pick = (int)(Unit(index, SaltFlutterSurface) * count);
            if (pick >= count)
                pick = count - 1;
            for (int s = 1; s < SurfaceCount; s++)
            {
                if (((showing >> s) & 1) != 0 && pick-- == 0)
                    return s;
            }

            return 0;
        }

        // The lead-in flag fell: its burst ends, the phase starts over from this step (Advance restarts it from 0), and
        // _dirty makes this step's loop write every multiplier; the hit dip, the fear and the flutter are left as they are.
        private void EndLeadIn()
        {
            if (_leadInBurst)
                _burstActive = false;
            _leadInBurst = false;
            _on = false;
            _phase = 0f;
            _dirty = true;
        }

        // backToBack starts the next (silent) burst as soon as the last ends, with no wait on the phase.
        private void Advance(float now, float r, bool backToBack)
        {
            if (!_on)
            {
                _on = true;
                _phase = 0f;
                _lastNow = now;
            }

            float dt = now - _lastNow;
            _lastNow = now;
            if (dt > 0f)
                _phase += dt / (GapSlowSeconds + (GapFastSeconds - GapSlowSeconds) * r);
            if (_burstTable != null)
                HearBurst();
            else if (_burstActive && now - _burstStart >= _burstEnd)
                _burstActive = false;
            if (_burstActive || (!backToBack && _phase < _threshold))
                return;

            if (backToBack)
                StartBurst(now, r);
            else
                SoundBurst(r);
            _leadInBurst = backToBack;
        }

        // Where the running burst's sound is heard (_burstAt, below 0 while nothing of it is heard yet); the burst ends once its
        // sound is heard at or past its end, or its voice plays nothing.
        private void HearBurst()
        {
            if (_sound.TryHeard(HudVoice.Burst, out _burstAt, out _) && _burstAt < _burstTable.Samples)
                return;

            _burstAt = -1;
            _burstTable = null;
            _burstActive = false;
        }

        // The running burst ends now; its sound, while it plays, stops with it.
        private void EndBurst()
        {
            if (_burstTable != null)
            {
                _sound.Stop(HudVoice.Burst);
                _burstTable = null;
            }

            _burstActive = false;
        }

        // A burst is due outside the lead-in: the schedule moves on and, unless the fear loop plays, the insanity burst sound
        // whose dips are nearest the drawn count plays; the burst runs while its sound does, and one that does not play
        // leaves the burst empty.
        private void SoundBurst(float r)
        {
            int burst = Schedule();
            if (_fearLoop)
                return;

            int pick = HudSoundDips.PickBurst(DipCount(_seed, burst, r), Unit(burst, SaltPick));
            if (!_sound.Play(HudVoice.Burst, HudSounds.Burst(pick), false))
                return;

            DrawSurfaces(burst);
            _burstTable = HudSoundDips.Burst(pick);
            _burstAt = -1;
            _burstActive = true;
        }

        // The lead-in's silent burst: its dips drawn from the burst table at r.
        private void StartBurst(float now, float r)
        {
            int burst = Schedule();
            _dipCount = DipCount(_seed, burst, r);
            float shortest = Lerp(DipSecondsMinAtOnset, DipSecondsMinAtFull, r);
            float longest = Lerp(DipSecondsMaxAtOnset, DipSecondsMaxAtFull, r);
            float shallow = Lerp(DepthMinAtOnset, DepthMinAtFull, r);
            float deep = Lerp(DepthMaxAtOnset, DepthMaxAtFull, r);
            float cursor = 0f;
            for (int i = 0; i < _dipCount; i++)
            {
                int salt = SaltDip + 4 * i;
                _dipStart[i] = cursor;
                cursor += Lerp(shortest, longest, Unit(burst, salt));
                _dipEnd[i] = cursor;
                _dipDepth[i] = Lerp(shallow, deep, Unit(burst, salt + 2));
                cursor += Lerp(DipGapMinSeconds, DipGapMaxSeconds, Unit(burst, salt + 1));
            }

            _burstEnd = _dipEnd[_dipCount - 1] + SurfaceDelayMax;
            DrawSurfaces(burst);
            _burstStart = now;
            _burstActive = true;
        }

        // A burst is due: its index, the next gap's draw and the phase over.
        private int Schedule()
        {
            int burst = _bursts;
            _bursts = burst + 1;
            _threshold = Jitter(_bursts);
            _phase = 0f;
            return burst;
        }

        // Each surface's delay into burst b and its share of the burst's depth.
        private void DrawSurfaces(int burst)
        {
            for (int s = 1; s < SurfaceCount; s++)
            {
                _delay[s] = SurfaceDelayMax * Unit(burst, SaltDelay + s);
                _share[s] = Lerp(ShareMin, ShareMax, Unit(burst, SaltShare + s));
            }
        }

        // The running burst's dip on surface s: a lead-in burst's at the time since its start, a sound burst's at what is
        // heard less the surface's delay, at the insanity's r.
        private float BurstDip(int s, float now, float r)
        {
            if (!_burstActive)
                return 0f;
            if (_burstTable == null)
                return DipDepth(now - _burstStart - _delay[s]) * _share[s];
            if (_burstAt < 0)
                return 0f;
            return Depth(_burstTable.LevelAt(_burstAt - (int)(_delay[s] * _burstTable.Frequency)), r) * _share[s];
        }

        // The depth of the lead-in burst's dip at t seconds from its start, 0 between dips.
        private float DipDepth(float t)
        {
            for (int i = 0; i < _dipCount; i++)
            {
                if (t >= _dipStart[i] && t < _dipEnd[i])
                    return _dipDepth[i];
            }

            return 0f;
        }

        // The depth of a sound dip of level (0..1; below 0, between dips, none) at strength r.
        private static float Depth(float level, float r) =>
            level < 0f ? 0f : Lerp(Lerp(DepthMinAtOnset, DepthMinAtFull, r), Lerp(DepthMaxAtOnset, DepthMaxAtFull, r), level);

        // The draw that scales burst b's mean gap.
        private float Jitter(int burst) => Lerp(GapJitterMin, GapJitterMax, Unit(burst, SaltGap));

        private static float Lerp(float a, float b, float t) => a + (b - a) * t;

        // A draw in [0, 1) fixed by the seed, the index and the salt.
        private float Unit(int index, int salt) => Draw(_seed, index, salt);

        /// <summary>A draw in [0, 1) fixed by <paramref name="seed"/>, <paramref name="index"/> and <paramref name="salt"/>.</summary>
        internal static float Draw(uint seed, int index, int salt)
        {
            unchecked
            {
                uint h = Mix((seed ^ 0x9E3779B9u) + (uint)index * 0x85EBCA6Bu);
                h = Mix(h + (uint)salt * 0xC2B2AE35u);
                return (h >> 8) * (1f / 16777216f);
            }
        }

        private static uint Mix(uint h)
        {
            unchecked
            {
                h ^= h >> 16;
                h *= 0x7FEB352Du;
                h ^= h >> 15;
                h *= 0x846CA68Bu;
                h ^= h >> 16;
                return h;
            }
        }

        // The out of a model with no sound driver: nothing plays and nothing is heard.
        private sealed class Silent : IHudSoundOut
        {
            internal static readonly Silent Instance = new Silent();

            public bool Play(HudVoice voice, HudSound sound, bool loop) => false;

            public bool PlayOneShot(HudVoice voice, HudSound sound) => false;

            public void SetGain(HudVoice voice, float gain)
            {
            }

            public void Stop(HudVoice voice)
            {
            }

            public bool TryHeard(HudVoice voice, out int samples, out int length)
            {
                samples = 0;
                length = 0;
                return false;
            }
        }
    }
}
