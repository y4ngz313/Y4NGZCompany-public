using System;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

// The HUD's flicker under the stock fear screen effect, on the pure model (HudFlickerModel, its per-frame Step over a
// HudFlickerInput) with the sound driver stood in for (Sound): nothing below a filter weight of 0.2 (not a number
// included); from the step the filter is visible the fear loop plays once, looping, on the fear voice; its dips are the
// loop's table read where the voice is heard, never at a time of the model's own, as deep as r = FearRise(weight) makes
// them, on both routes (the frame's per-surface multipliers, each surface its own delay and share, and the stock route's
// one factor); the fade once the fear ends, every hard stop, the switches (the light, helmet immersion), a clip that does
// not load and no allocation. HudOpacityRows run the stock factor through HUD opacity. Every row steps the model by hand
// at 144 Hz with no surface showing, so no flutter runs. Every message starts with its row id.
internal static class HudFearFlickerRows
{
    private const int Count = HudFlickerModel.SurfaceCount;
    private const float Frame = 1f / 144f;
    private const float Tolerance = 1e-4f;
    private const float Full = 1f;

    private static readonly bool[] Routes = { true, false };

    private static string Name(bool frame) => frame ? "frame" : "stock";

    private static HudSoundDipTable Loop => HudSoundDips.FearLoop;

    /// <summary>
    /// The sound driver's stand-in for the flicker rows: Play succeeds while <see cref="Loads"/>; a playing voice is heard
    /// at the position <see cref="Hear"/> set (below 0: playing, nothing heard yet, as after each Play) or, following the
    /// clock, at <see cref="Now"/> less the play's time in its clip's samples, a loop wrapping and a one-shot heard to
    /// <see cref="PadSeconds"/> past its end and then stopped; TryHeard is false only while the voice plays nothing. Every
    /// Play and Stop is counted per voice; nothing allocates.
    /// </summary>
    internal sealed class Sound : IHudSoundOut
    {
        internal const float PadSeconds = 0.25f;
        private const int Voices = 5;

        internal bool Loads = true;
        internal float Now;
        private readonly bool _follow;
        private readonly int[] _heard = new int[Voices];
        private readonly bool[] _playing = new bool[Voices];
        private readonly bool[] _looping = new bool[Voices];
        private readonly HudSound[] _clip = new HudSound[Voices];
        private readonly float[] _gain = new float[Voices];
        private readonly float[] _playedAt = new float[Voices];
        private readonly int[] _plays = new int[Voices];
        private readonly int[] _stops = new int[Voices];

        internal Sound(bool follow)
        {
            _follow = follow;
        }

        /// <summary>The dip table of <paramref name="sound"/>, the fear loop or an insanity burst.</summary>
        internal static HudSoundDipTable Table(HudSound sound) =>
            sound == HudSound.FearLoop ? HudSoundDips.FearLoop : HudSoundDips.Burst(sound - HudSound.InsanityBurst1a);

        internal int Played(HudVoice voice) => _plays[(int)voice];

        internal int Stopped(HudVoice voice) => _stops[(int)voice];

        internal bool Playing(HudVoice voice) => _playing[(int)voice];

        internal bool Looping(HudVoice voice) => _looping[(int)voice];

        internal HudSound Clip(HudVoice voice) => _clip[(int)voice];

        internal float Gain(HudVoice voice) => _gain[(int)voice];

        /// <summary>Where the playing voice is heard from now on, below 0 for nothing heard yet.</summary>
        internal void Hear(HudVoice voice, int samples) => _heard[(int)voice] = samples;

        /// <summary>The voice stops on its own, as a torn-down driver's would.</summary>
        internal void Silence(HudVoice voice) => _playing[(int)voice] = false;

        public bool Play(HudVoice voice, HudSound sound, bool loop)
        {
            int v = (int)voice;
            _plays[v]++;
            _playing[v] = Loads;
            if (!Loads)
                return false;

            _clip[v] = sound;
            _looping[v] = loop;
            _gain[v] = 1f;
            _playedAt[v] = Now;
            _heard[v] = -1;
            return true;
        }

        public bool PlayOneShot(HudVoice voice, HudSound sound) => Loads;

        public void SetGain(HudVoice voice, float gain) => _gain[(int)voice] = gain;

        public void Stop(HudVoice voice)
        {
            _stops[(int)voice]++;
            _playing[(int)voice] = false;
        }

        public bool TryHeard(HudVoice voice, out int samples, out int length)
        {
            int v = (int)voice;
            samples = 0;
            length = 0;
            if (!_playing[v])
                return false;

            HudSoundDipTable table = Table(_clip[v]);
            length = table.Samples;
            if (!_follow)
            {
                samples = _heard[v];
                return true;
            }

            long heard = (long)((double)(Now - _playedAt[v]) * table.Frequency);
            if (_looping[v])
            {
                heard %= table.Samples;
            }
            else if (heard >= table.Samples + (long)(PadSeconds * table.Frequency))
            {
                _playing[v] = false;
                return false;
            }

            samples = (int)heard;
            return true;
        }
    }

    // A model stepped by hand with its own sound stand-in, every step recorded: the lowest level seen (the lowest multiplier
    // of any surface or the stock factor) and the steps that changed a surface.
    private sealed class Sim
    {
        internal readonly HudFlickerModel Model;
        internal readonly Sound Sound;
        internal HudFlickerInput Input;
        internal float Now = 1f;
        internal float Lowest = 1f;
        internal int ChangedSteps;

        internal Sim(uint seed, bool frame, float fear, bool follow = false)
        {
            Sound = new Sound(follow);
            Model = new HudFlickerModel(seed, Sound);
            Input = new HudFlickerInput
            {
                Alive = true,
                HudShown = true,
                FrameRoute = frame,
                Theme = frame ? HudTheme.Immersive : HudTheme.Vanilla,
                RoundLive = true,
                Immersion = true,
                Light = 1f,
                HitBrightness = 1f,
                FearWeight = fear,
            };
        }

        internal float Level()
        {
            float level = Model.StockFactor;
            for (int s = 1; s < Count; s++)
                level = Math.Min(level, Model.Multiplier((HudFlickerSurface)s));
            return level;
        }

        internal void Step()
        {
            Sound.Now = Now;
            Model.Step(Now, Input);
            if (Model.Changed != 0)
                ChangedSteps++;
            Lowest = Math.Min(Lowest, Level());
            Now += Frame;
        }

        // One step with the fear loop heard at samples.
        internal void Step(int samples)
        {
            Sound.Hear(HudVoice.Fear, samples);
            Step();
        }

        internal void Run(float seconds)
        {
            int steps = (int)(seconds / Frame);
            for (int i = 0; i < steps; i++)
                Step();
        }

        // Forgets what the recording saw so far, not the model.
        internal void ClearRecord()
        {
            Lowest = 1f;
            ChangedSteps = 0;
        }
    }

    internal static void Run(Action<bool, string> check)
    {
        LoopStartsOnce(check);
        Threshold(check);
        FollowsTheTable(check);
        DepthAtLightAndFullFear(check);
        NoClockOfItsOwn(check);
        NothingUnheard(check);
        MissingClip(check);
        FadesOut(check);
        BackDuringTheFade(check);
        HardStops(check);
        Switches(check);
        FirstPass(check);
        NeverGone(check);
        AllocatesNothing(check);
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    private static bool Near(float actual, float expected, float tolerance = 1e-6f) => Math.Abs(actual - expected) <= tolerance;

    /// <summary>The depth of a sound dip of <paramref name="level"/> (none below 0) at strength <paramref name="r"/>.</summary>
    internal static float Depth(float level, float r) =>
        level < 0f
            ? 0f
            : Lerp(Lerp(HudFlickerModel.DepthMinAtOnset, HudFlickerModel.DepthMinAtFull, r),
                Lerp(HudFlickerModel.DepthMaxAtOnset, HudFlickerModel.DepthMaxAtFull, r), level);

    /// <summary>The first sample of <paramref name="table"/>'s curve index <paramref name="cs"/> (100 a second).</summary>
    internal static int Sample(HudSoundDipTable table, int cs) => (int)(((long)cs * table.Frequency + 99) / 100);

    private static bool AllMultipliersOne(HudFlickerModel model)
    {
        for (int s = 0; s < Count; s++)
        {
            if (model.Multiplier((HudFlickerSurface)s) != 1f)
                return false;
        }

        return true;
    }

    // The loop's position samples less the delay, wrapped into the loop.
    private static int Wrap(int samples) => ((samples % Loop.Samples) + Loop.Samples) % Loop.Samples;

    // True when the route shows the loop heard at samples at strength r and gain: the stock factor 1 - depth x gain, or each
    // surface 1 - depth at what is heard less its delay x its share x gain with the stock factor at 1. Before the loop has
    // wrapped, what is heard less a delay below 0 reads nothing; after, it wraps to the loop's tail.
    private static bool Shows(Sim sim, int samples, float r, float gain, bool wrapped)
    {
        HudFlickerModel model = sim.Model;
        if (!sim.Input.FrameRoute)
            return Near(model.StockFactor, 1f - Depth(Loop.LevelAt(samples), r) * gain) && AllMultipliersOne(model);

        bool all = model.StockFactor == 1f && model.Multiplier(HudFlickerSurface.None) == 1f;
        for (int s = 1; s < Count; s++)
        {
            var surface = (HudFlickerSurface)s;
            int at = samples - model.FearDelay(surface);
            float level = Loop.LevelAt(wrapped ? Wrap(at) : at);
            all &= Near(model.Multiplier(surface), 1f - Depth(level, r) * model.FearShare(surface) * gain);
        }

        return all;
    }

    /// <summary>The fear loop's strongest dip.</summary>
    internal static int Strongest()
    {
        int strongest = 0;
        for (int i = 1; i < Loop.Count; i++)
        {
            if (Loop.Level(i) > Loop.Level(strongest))
                strongest = i;
        }

        return strongest;
    }

    /// <summary>A position inside the fear loop's strongest dip that every surface's delay (at most 6 curve indices) still reads inside it.</summary>
    internal static int InDip()
    {
        int strongest = Strongest();
        return Sample(Loop, Loop.StartCs(strongest) + (Loop.EndCs(strongest) - Loop.StartCs(strongest) + 6) / 2);
    }

    // FEAR-LOOP: at weight 0 nothing plays; raised to 0.8 the fear loop plays on the fear voice, looping, on that step and
    // never again while the fear lasts (30 s, heard throughout and dipping), and the fear starts no burst.
    private static void LoopStartsOnce(Action<bool, string> check)
    {
        foreach (bool frame in Routes)
        {
            var sim = new Sim(11u, frame, 0f, follow: true);
            int stops = sim.Sound.Stopped(HudVoice.Fear);
            sim.Run(5f);
            bool quiet = sim.Sound.Played(HudVoice.Fear) == 0 && sim.Lowest == 1f && sim.ChangedSteps == 0;

            sim.Input.FearWeight = 0.8f;
            sim.Step();
            bool started = sim.Sound.Played(HudVoice.Fear) == 1 && sim.Sound.Playing(HudVoice.Fear)
                && sim.Sound.Clip(HudVoice.Fear) == HudSound.FearLoop && sim.Sound.Looping(HudVoice.Fear);
            sim.Run(30f);
            bool once = sim.Sound.Played(HudVoice.Fear) == 1 && sim.Sound.Stopped(HudVoice.Fear) == stops
                && sim.Sound.Playing(HudVoice.Fear) && sim.Lowest < 1f;
            bool noBurst = sim.Model.Bursts == 0 && sim.Sound.Played(HudVoice.Burst) == 0;
            check(quiet && started && once && noBurst,
                $"FEAR-LOOP: on the {Name(frame)} route weight 0 plays nothing (quiet {quiet}); raised to 0.8 the fear loop plays looping on the fear voice that step (started {started}) and is never played again or stopped over 30 s of fear while its dips show (once {once}, lowest {sim.Lowest}), and the fear starts no burst (bursts {sim.Model.Bursts}).");
        }
    }

    // FEAR-THRESHOLD: below 0.2 (0.1, 0.19, 0.1999, not a number, negative, 0, minus infinity) no loop, no multiplier below 1
    // and no change over 60 s; at exactly 0.2 the loop plays and dips.
    private static void Threshold(Action<bool, string> check)
    {
        foreach (bool frame in Routes)
        {
            foreach (float weight in new[] { 0.1f, 0.19f, 0.1999f, float.NaN, -1f, 0f, float.NegativeInfinity })
            {
                var sim = new Sim(5u, frame, weight, follow: true);
                sim.Run(60f);
                check(sim.Sound.Played(HudVoice.Fear) == 0 && sim.Lowest == 1f && sim.ChangedSteps == 0 && sim.Model.StockFactor == 1f,
                    $"FEAR-THRESHOLD: on the {Name(frame)} route weight {weight} plays no loop and gives no dip and no change over 60 s (plays {sim.Sound.Played(HudVoice.Fear)}, lowest {sim.Lowest}, changed steps {sim.ChangedSteps}).");
            }

            var visible = new Sim(5u, frame, HudFlickerModel.FearVisibleWeight, follow: true);
            visible.Run(60f);
            check(visible.Sound.Played(HudVoice.Fear) == 1 && visible.Lowest < 1f,
                $"FEAR-THRESHOLD: on the {Name(frame)} route weight {HudFlickerModel.FearVisibleWeight} plays the loop once and dips (plays {visible.Sound.Played(HudVoice.Fear)}, lowest {visible.Lowest}).");
        }
    }

    // FEAR-TABLE: at full fear, with the loop heard at each curve index of its first pass: the stock factor is
    // 1 - depth(level) exactly where the loop's table has a dip and 1 between, each dip starting at its start sample (1 one
    // sample before it, after a gap) and over at its end; on the frame route each surface reads the table at what is heard
    // less its own delay (0 to 60 ms of the loop's samples; nothing before the loop's start on this first pass) at its own
    // share (0.7 to 1), its dip starting its delay after the dip's start sample, and the vitals report their bit on every
    // step they move.
    private static void FollowsTheTable(Action<bool, string> check)
    {
        HudSoundDipTable loop = Loop;
        foreach (bool frame in Routes)
        {
            var sim = new Sim(21u, frame, Full);
            sim.Step();
            bool matches = true;
            bool reported = true;
            int shown = 0;
            int table = 0;
            float previous = 1f;
            for (int cs = 0; ; cs++)
            {
                int p = Sample(loop, cs);
                if (p >= loop.Samples)
                    break;

                sim.Step(p);
                matches &= Shows(sim, p, 1f, 1f, false);
                table += loop.LevelAt(p) >= 0f ? 1 : 0;
                shown += sim.Model.StockFactor < 1f ? 1 : 0;
                float vitals = sim.Model.Multiplier(HudFlickerSurface.Vitals);
                if (vitals != previous)
                    reported &= (sim.Model.Changed & HudFlickerModel.Bit(HudFlickerSurface.Vitals)) != 0;
                previous = vitals;
            }

            bool edges = true;
            int surfaces = frame ? Count : 2;
            for (int i = 0; i < loop.Count; i++)
            {
                bool gapBefore = i == 0 || loop.EndCs(i - 1) < loop.StartCs(i);
                bool gapAfter = i == loop.Count - 1 || loop.StartCs(i + 1) > loop.EndCs(i);
                for (int s = 1; s < surfaces; s++)
                {
                    var surface = (HudFlickerSurface)s;
                    int delay = frame ? sim.Model.FearDelay(surface) : 0;
                    float share = frame ? sim.Model.FearShare(surface) : 1f;
                    float down = 1f - Depth(loop.Level(i), 1f) * share;
                    int start = Wrap(Sample(loop, loop.StartCs(i)) + delay);
                    sim.Step(start);
                    edges &= Near(frame ? sim.Model.Multiplier(surface) : sim.Model.StockFactor, down);
                    if (gapBefore)
                    {
                        sim.Step(Wrap(start - 1));
                        edges &= (frame ? sim.Model.Multiplier(surface) : sim.Model.StockFactor) == 1f;
                    }

                    if (gapAfter)
                    {
                        sim.Step(Wrap(Sample(loop, loop.EndCs(i)) + delay));
                        edges &= (frame ? sim.Model.Multiplier(surface) : sim.Model.StockFactor) == 1f;
                    }
                }
            }

            bool draws = true;
            int fewest = int.MaxValue;
            int most = 0;
            for (int s = 1; s < Count && frame; s++)
            {
                var surface = (HudFlickerSurface)s;
                int delay = sim.Model.FearDelay(surface);
                float share = sim.Model.FearShare(surface);
                draws &= delay >= 0 && delay <= HudFlickerModel.SurfaceDelayMax * loop.Frequency
                    && share >= HudFlickerModel.ShareMin && share <= HudFlickerModel.ShareMax;
                fewest = Math.Min(fewest, delay);
                most = Math.Max(most, delay);
            }

            bool spread = !frame || most - fewest >= loop.Frequency / 100;
            bool counted = frame || (shown == table && table > 0);
            check(matches && edges && reported && draws && spread && counted,
                $"FEAR-TABLE: on the {Name(frame)} route at full fear the loop heard at every curve index of a pass shows its table's dips exactly (matches {matches}, {table} indices in a dip, {shown} stock steps below 1), every dip starts at its start sample{(frame ? " plus the surface's delay" : "")} and is over at its end (edges {edges}){(frame ? $", the delays from {fewest} to {most} samples within 60 ms and the shares within 0.7 to 1 (draws {draws}), and the vitals report their bit whenever they move (reported {reported})" : "")}.");
        }
    }

    // FEAR-DEPTH: the loop's strongest dip at the light fear (weight 0.2, r 0) and the full fear (weight 1, r 1): the stock
    // factor is 1 - depth, the vitals 1 - depth x their share, with depth lerp(lerp(0.2, 0.45, r), lerp(0.3, 0.8, r),
    // level): 0.3 and 0.8 for a level-1 dip.
    private static void DepthAtLightAndFullFear(Action<bool, string> check)
    {
        int strongest = Strongest();
        float level = Loop.Level(strongest);
        foreach (bool frame in Routes)
        {
            foreach (float weight in new[] { HudFlickerModel.FearVisibleWeight, Full })
            {
                var sim = new Sim(31u, frame, weight);
                sim.Step();
                int delay = frame ? sim.Model.FearDelay(HudFlickerSurface.Vitals) : 0;
                sim.Step(Wrap(Sample(Loop, Loop.StartCs(strongest)) + delay));
                float r = HudFlickerModel.FearRise(weight);
                float depth = frame
                    ? (1f - sim.Model.Multiplier(HudFlickerSurface.Vitals)) / sim.Model.FearShare(HudFlickerSurface.Vitals)
                    : 1f - sim.Model.StockFactor;
                float knot = r == 0f ? HudFlickerModel.DepthMaxAtOnset : HudFlickerModel.DepthMaxAtFull;
                check(Near(depth, Depth(level, r), 1e-5f) && (level != 1f || Near(depth, knot, 1e-5f)),
                    $"FEAR-DEPTH: on the {Name(frame)} route at weight {weight} (r {r}) the loop's strongest dip (level {level}) is {depth:0.0000} deep before the share, the contract's {Depth(level, r):0.0000} ({knot} at level 1).");
            }
        }
    }

    // FEAR-CLOCK: the dips have no clock of their own: the loop heard at one position while the time runs on for 2 s keeps
    // every level exactly and reports no change; the position running through a pass while the time stands still moves the
    // levels as the table does.
    private static void NoClockOfItsOwn(Action<bool, string> check)
    {
        foreach (bool frame in Routes)
        {
            var sim = new Sim(41u, frame, Full);
            sim.Step();
            int p = InDip();
            sim.Step(p);
            var held = new float[Count];
            for (int s = 0; s < Count; s++)
                held[s] = sim.Model.Multiplier((HudFlickerSurface)s);
            float factor = sim.Model.StockFactor;
            bool dipped = sim.Level() < 1f;
            bool frozen = true;
            for (int i = 0; i < 288; i++)
            {
                sim.Step(p);
                frozen &= sim.Model.Changed == 0 && sim.Model.StockFactor == factor;
                for (int s = 0; s < Count; s++)
                    frozen &= sim.Model.Multiplier((HudFlickerSurface)s) == held[s];
            }

            float stand = sim.Now;
            bool follows = true;
            int moves = 0;
            float last = sim.Level();
            for (int cs = 0; ; cs++)
            {
                int q = Sample(Loop, cs);
                if (q >= Loop.Samples)
                    break;

                sim.Now = stand;
                sim.Step(q);
                follows &= Shows(sim, q, 1f, 1f, true);
                if (sim.Level() != last)
                    moves++;
                last = sim.Level();
            }

            check(dipped && frozen && follows && moves >= 2 * Loop.Count,
                $"FEAR-CLOCK: on the {Name(frame)} route the loop heard at one position in a dip for 2 s of time keeps every level and reports no change (frozen {frozen}), and its position running through a pass at one time moves the levels {moves} times as the table does (follows {follows}).");
        }
    }

    // FEAR-UNHEARD: no dip comes from anywhere but the loop: full fear for 60 s with the loop playing but nothing of it heard
    // yet dips nothing, changes nothing and starts no burst.
    private static void NothingUnheard(Action<bool, string> check)
    {
        foreach (bool frame in Routes)
        {
            var sim = new Sim(51u, frame, Full);
            sim.Run(60f);
            check(sim.Sound.Played(HudVoice.Fear) == 1 && sim.Sound.Playing(HudVoice.Fear) && sim.Lowest == 1f && sim.ChangedSteps == 0
                    && sim.Model.StockFactor == 1f && sim.Model.Bursts == 0 && sim.Sound.Played(HudVoice.Burst) == 0,
                $"FEAR-UNHEARD: on the {Name(frame)} route 60 s of full fear with the loop playing but not heard yet dip nothing (lowest {sim.Lowest}, changed steps {sim.ChangedSteps}) and start no burst (bursts {sim.Model.Bursts}).");
        }
    }

    // FEAR-MISSING: a loop whose clip does not load: tried once when the fear becomes visible, no dip and no new try over
    // 30 s of fear; the fear falling and becoming visible again tries once more, and with the clip loaded it plays and dips.
    private static void MissingClip(Action<bool, string> check)
    {
        foreach (bool frame in Routes)
        {
            var sim = new Sim(61u, frame, Full, follow: true);
            sim.Sound.Loads = false;
            sim.Run(30f);
            bool once = sim.Sound.Played(HudVoice.Fear) == 1 && !sim.Sound.Playing(HudVoice.Fear);
            bool none = sim.Lowest == 1f && sim.ChangedSteps == 0;
            sim.Input.FearWeight = 0.1f;
            sim.Step();
            sim.Input.FearWeight = Full;
            sim.Sound.Loads = true;
            sim.Step();
            bool again = sim.Sound.Played(HudVoice.Fear) == 2 && sim.Sound.Playing(HudVoice.Fear);
            sim.Run(10f);
            check(once && none && again && sim.Lowest < 1f,
                $"FEAR-MISSING: on the {Name(frame)} route a fear loop that does not load is tried once (once {once}) and gives no dip over 30 s (none {none}); the fear visible again tries once more (again {again}) and the loaded loop dips (lowest {sim.Lowest}).");
        }
    }

    // FEAR-FADE: the fear ending mid-dip by its weight (0.1) or by its switch (frame: the light at 0; stock: helmet
    // immersion off) fades: the loop keeps playing, its gain half at 0.3 s and every dip times that gain, and at 0.6 s the
    // fear voice stops, every level at 1, nothing dipping after.
    private static void FadesOut(Action<bool, string> check)
    {
        foreach (bool frame in Routes)
        {
            foreach (bool bySwitch in new[] { false, true })
            {
                var sim = new Sim(71u, frame, Full);
                sim.Step();
                int p = InDip();
                sim.Step(p);
                bool dipped = sim.Level() < 1f;
                int stops = sim.Sound.Stopped(HudVoice.Fear);
                if (!bySwitch)
                    sim.Input.FearWeight = 0.1f;
                else if (frame)
                    sim.Input.Light = 0f;
                else
                    sim.Input.Immersion = false;
                float r = bySwitch ? 1f : 0f;
                float ended = sim.Now;
                sim.Step(p);
                bool held = sim.Sound.Playing(HudVoice.Fear) && sim.Sound.Stopped(HudVoice.Fear) == stops && Shows(sim, p, r, 1f, false);

                sim.Now = ended + 0.3f;
                sim.Step(p);
                float half = sim.Sound.Gain(HudVoice.Fear);
                bool halved = Near(half, 0.5f, Tolerance) && Shows(sim, p, r, half, false) && sim.Sound.Playing(HudVoice.Fear);
                sim.Now = ended + 0.45f;
                sim.Step(p);
                bool falling = sim.Sound.Gain(HudVoice.Fear) < half && Shows(sim, p, r, sim.Sound.Gain(HudVoice.Fear), false);

                sim.Now = ended + HudFlickerModel.FearFadeSeconds + 0.001f;
                sim.Step(p);
                bool stopped = sim.Sound.Stopped(HudVoice.Fear) == stops + 1 && !sim.Sound.Playing(HudVoice.Fear)
                    && sim.Model.StockFactor == 1f && AllMultipliersOne(sim.Model);
                sim.ClearRecord();
                for (int i = 0; i < 720; i++)
                    sim.Step(p);
                bool after = sim.Lowest == 1f && sim.Sound.Played(HudVoice.Fear) == 1;
                check(dipped && held && halved && falling && stopped && after,
                    $"FEAR-FADE: on the {Name(frame)} route the fear ending by its {(bySwitch ? "switch" : "weight")} mid-dip fades: the loop plays on at gain 1 that step (held {held}), at 0.3 s its gain is {half:0.0000} and every dip times it (halved {halved}), lower at 0.45 s (falling {falling}), and at 0.6 s the fear voice stops with every level at 1 (stopped {stopped}), nothing dipping for 5 s after (after {after}).");
            }
        }
    }

    // FEAR-FADE-BACK: the fear visible again half way through the fade puts the gain back at 1 and the dips at their full
    // depth, the loop playing on, never played again or stopped over the next 2 s.
    private static void BackDuringTheFade(Action<bool, string> check)
    {
        foreach (bool frame in Routes)
        {
            var sim = new Sim(72u, frame, Full);
            sim.Step();
            int p = InDip();
            sim.Step(p);
            int stops = sim.Sound.Stopped(HudVoice.Fear);
            sim.Input.FearWeight = 0.1f;
            float ended = sim.Now;
            sim.Step(p);
            sim.Now = ended + 0.3f;
            sim.Step(p);
            bool fading = Near(sim.Sound.Gain(HudVoice.Fear), 0.5f, Tolerance);
            sim.Input.FearWeight = Full;
            sim.Step(p);
            bool back = sim.Sound.Gain(HudVoice.Fear) == 1f && Shows(sim, p, 1f, 1f, false);
            for (int i = 0; i < 288; i++)
                sim.Step(p);
            bool kept = sim.Sound.Played(HudVoice.Fear) == 1 && sim.Sound.Stopped(HudVoice.Fear) == stops
                && sim.Sound.Playing(HudVoice.Fear) && Shows(sim, p, 1f, 1f, false);
            check(fading && back && kept,
                $"FEAR-FADE-BACK: on the {Name(frame)} route the fear visible again half way through the fade puts the gain and the dips back at full (fading {fading}, back {back}) and the loop plays on, never replayed or stopped over 2 s (kept {kept}).");
        }
    }

    // FEAR-STOP-DEATH, -HIDDEN, -ROUND, -RESET, -ROUTE, -THEME: each hard stop in the middle of a fear dip stops the fear
    // and the burst voices that step, every multiplier and the stock factor at 1 (the frame route reporting the surfaces
    // that moved). Dead, hidden or the round over, nothing plays or dips after (the frame route's insanity flicker going on
    // while the round is not live); after a reset, a route change or a theme switch (stock: Vanilla to Hairline) the fear
    // still visible plays the loop again from its start.
    private static void HardStops(Action<bool, string> check)
    {
        string[] names = { "DEATH", "HIDDEN", "ROUND", "RESET", "ROUTE", "THEME" };
        string[] cases = { "the player dying", "the HUD hiding", "the round ending", "a reset", "the route changing", "the theme switching" };
        foreach (bool frame in Routes)
        {
            for (int c = 0; c < names.Length; c++)
            {
                var sim = new Sim(81u, frame, Full);
                sim.Step();
                int p = InDip();
                sim.Step(p);
                bool dipped = sim.Level() < 1f;
                int fear = sim.Sound.Stopped(HudVoice.Fear);
                int burst = sim.Sound.Stopped(HudVoice.Burst);
                int changed;
                switch (c)
                {
                    case 0: sim.Input.Alive = false; break;
                    case 1: sim.Input.HudShown = false; break;
                    case 2: sim.Input.RoundLive = false; break;
                    case 4: sim.Input.FrameRoute = !frame; break;
                    case 5: sim.Input.Theme = HudTheme.Hairline; break;
                }

                if (c == 3)
                {
                    changed = sim.Model.Reset(99u);
                }
                else
                {
                    sim.Step(p);
                    changed = sim.Model.Changed;
                }

                bool stopped = sim.Sound.Stopped(HudVoice.Fear) == fear + 1 && sim.Sound.Stopped(HudVoice.Burst) == burst + 1;
                bool clear = sim.Model.StockFactor == 1f && AllMultipliersOne(sim.Model) && (!frame || changed != 0);
                bool after;
                if (c < 3)
                {
                    if (c == 2 && frame)
                        sim.Input.Insanity = 0.9f;
                    sim.ClearRecord();
                    sim.Run(10f);
                    after = !sim.Sound.Playing(HudVoice.Fear) && sim.Sound.Played(HudVoice.Fear) == 1 && sim.Lowest == 1f
                        && (c != 2 || !frame || sim.Sound.Played(HudVoice.Burst) >= 1);
                }
                else
                {
                    if (c == 3)
                        sim.Step(p);
                    after = sim.Sound.Played(HudVoice.Fear) == 2 && sim.Sound.Playing(HudVoice.Fear);
                }

                check(dipped && stopped && clear && after,
                    $"FEAR-STOP-{names[c]}: on the {Name(frame)} route {cases[c]} mid-dip stops the fear and burst voices that step (stopped {stopped}) with every multiplier and the stock factor at 1 (clear {clear}, changed {changed}); after it {(c < 3 ? "the fear loop neither plays nor dips for 10 s" + (c == 2 && frame ? " while the insanity flicker goes on, its burst sound playing" : "") : "the fear still visible plays the loop again")} (after {after}).");
            }
        }
    }

    // FEAR-SWITCHES: on the frame route the light at 0 and on the stock route helmet immersion off take the fear flicker
    // away whole, its loop with it; with the light barely on, or immersion on, it plays and dips. The frame route ignores
    // helmet immersion.
    private static void Switches(Action<bool, string> check)
    {
        var dark = new Sim(61u, true, Full, follow: true);
        dark.Input.Light = 0f;
        dark.Run(60f);
        var faint = new Sim(61u, true, Full, follow: true);
        faint.Input.Light = 0.05f;
        faint.Run(60f);
        check(dark.Sound.Played(HudVoice.Fear) == 0 && dark.Lowest == 1f && dark.ChangedSteps == 0
                && faint.Sound.Played(HudVoice.Fear) == 1 && faint.Lowest < 1f,
            $"FEAR-SWITCHES: on the frame route the light at 0 gives no fear loop and no dip at full fear (plays {dark.Sound.Played(HudVoice.Fear)}, lowest {dark.Lowest}, changed steps {dark.ChangedSteps}) and the light at 0.05 does (lowest {faint.Lowest}).");

        var off = new Sim(62u, false, Full, follow: true);
        off.Input.Immersion = false;
        off.Run(60f);
        var on = new Sim(62u, false, Full, follow: true);
        on.Run(60f);
        check(off.Sound.Played(HudVoice.Fear) == 0 && off.Lowest == 1f && off.Model.StockFactor == 1f
                && on.Sound.Played(HudVoice.Fear) == 1 && on.Lowest < 1f,
            $"FEAR-SWITCHES: on the stock route helmet immersion off gives no fear loop and no dip at full fear (plays {off.Sound.Played(HudVoice.Fear)}, lowest {off.Lowest}) and on it does (lowest {on.Lowest}).");

        var ignored = new Sim(63u, true, Full, follow: true);
        ignored.Input.Immersion = false;
        ignored.Run(30f);
        check(ignored.Sound.Played(HudVoice.Fear) == 1 && ignored.Lowest < 1f,
            $"FEAR-SWITCHES: the frame route's fear flicker does not read helmet immersion (plays {ignored.Sound.Played(HudVoice.Fear)}, lowest {ignored.Lowest}).");
    }

    // FEAR-FIRSTPASS: on the frame route, on the loop's first pass, heard below 0 (playing, nothing heard yet) nothing
    // dips, and heard from 0 up to a surface's delay that surface reads nothing, even where the loop's tail (its last dip,
    // 5.17 to 5.21 s) lies that delay back; once the loop has wrapped (heard near its end, then at its start again) the
    // same positions read the tail, its dip included. The seed is the first whose loop draws a surface delay reaching into
    // that dip from heard 0.
    private static void FirstPass(Action<bool, string> check)
    {
        HudSoundDipTable loop = Loop;
        int tail = loop.Count - 1;
        int fromStart = loop.Samples - Sample(loop, loop.StartCs(tail));
        int fromEnd = loop.Samples - Sample(loop, loop.EndCs(tail));
        Sim sim = null;
        var deep = HudFlickerSurface.None;
        uint seed = 0u;
        while (deep == HudFlickerSurface.None && seed < 200u)
        {
            sim = new Sim(++seed, true, Full);
            sim.Step();
            for (int s = 1; s < Count && deep == HudFlickerSurface.None; s++)
            {
                int delay = sim.Model.FearDelay((HudFlickerSurface)s);
                if (delay > fromEnd && delay <= fromStart)
                    deep = (HudFlickerSurface)s;
            }
        }

        if (deep == HudFlickerSurface.None)
        {
            check(false, $"FEAR-FIRSTPASS: no seed up to {seed} draws a surface delay between {fromEnd} and {fromStart} samples, so the row has nothing to read.");
            return;
        }

        int reach = sim.Model.FearDelay(deep);
        int stride = loop.Frequency / 1000;
        float tailDip = 1f - Depth(loop.Level(tail), 1f) * sim.Model.FearShare(deep);
        sim.Step(-loop.Frequency / 100);
        bool unheard = sim.Level() == 1f && sim.Model.Changed == 0;
        bool first = true;
        for (int p = 0; p < reach; p += stride)
        {
            sim.Step(p);
            first &= sim.Model.Multiplier(deep) == 1f && Shows(sim, p, 1f, 1f, false);
        }

        sim.Step(loop.Samples - stride);
        sim.Step(0);
        float atZero = sim.Model.Multiplier(deep);
        bool tailAtZero = Near(atZero, tailDip);
        bool wrapped = true;
        for (int p = 0; p < reach; p += stride)
        {
            sim.Step(p);
            wrapped &= Shows(sim, p, 1f, 1f, true);
        }

        check(unheard && first && tailAtZero && wrapped,
            $"FEAR-FIRSTPASS: with seed {seed} the {deep} surface ({reach} samples behind) shows nothing while the loop is heard below 0 (unheard {unheard}) or, on its first pass, from 0 to its delay (first {first}); after the loop wraps it reads the loop's tail there, its last dip at heard 0 ({atZero} against {tailDip}: {tailAtZero}), every surface as the wrapped table has it (wrapped {wrapped}).");
    }

    // FEAR-NEVERGONE: full fear for 120 s with the loop heard as it plays dips, and no multiplier or the stock factor is
    // ever below 1 - DepthMaxAtFull, or 0.
    private static void NeverGone(Action<bool, string> check)
    {
        float floor = 1f - HudFlickerModel.DepthMaxAtFull;
        foreach (bool frame in Routes)
        {
            var sim = new Sim(41u, frame, Full, follow: true);
            sim.Run(120f);
            check(sim.Lowest < 1f && sim.Lowest >= floor - Tolerance && sim.Lowest > 0f,
                $"FEAR-NEVERGONE: 120 s of full fear on the {Name(frame)} route dips (lowest {sim.Lowest}) but never below {floor} nor to 0.");
        }
    }

    // FEAR-ALLOC: 10 000 steps of the driver's entry allocate nothing, idle, with the fear loop heard and, on the frame
    // route, with insanity bursts heard, on each route.
    private static void AllocatesNothing(Action<bool, string> check)
    {
        foreach (bool frame in Routes)
        {
            foreach (float fear in new[] { 0f, Full })
            {
                foreach (float insanity in frame ? new[] { 0f, 1f } : new[] { 0f })
                {
                    var sim = new Sim(3u, frame, fear, follow: true);
                    sim.Input.Insanity = insanity;
                    sim.Run(15f);
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    for (int i = 0; i < 10000; i++)
                        sim.Step();
                    long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                    int loops = sim.Sound.Played(HudVoice.Fear);
                    int bursts = sim.Sound.Played(HudVoice.Burst);
                    bool ran = loops == (fear > 0f ? 1 : 0) && (insanity == 0f || fear > 0f || bursts > 10);
                    check(allocated == 0 && ran,
                        $"FEAR-ALLOC: 10 000 steps on the {Name(frame)} route at fear {fear} and insanity {insanity} must allocate nothing (got {allocated} bytes; loops played {loops}, bursts played {bursts}).");
                }
            }
        }
    }
}
