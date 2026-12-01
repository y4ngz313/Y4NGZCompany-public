using System;
using System.Runtime.InteropServices;

namespace Y4NGZUI
{
    /// <summary>What a rain drop is doing: resting on the glass, hanging under the brow's edge, or running down.</summary>
    internal enum VisorRainDropState
    {
        Rest = 0,
        Hang = 1,
        Run = 2,
    }

    /// <summary>One drop as the GPU height pass reads it; mirrored by the HLSL struct <c>VisorRainGpuDrop</c> (32 bytes, this field order).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct VisorRainGpuDrop
    {
        internal float X, Y;        // centre, helmet UV (y up)
        internal float Radius;      // frame heights: the drop's radius x (1 + LandSpread x (1 - landed)), x doom / ShedDieSeconds when doomed
        internal float Height;      // dome peak 0..1: saturate(radius / PeakRadius)^PeakShape x (0.5 + 0.5 x landed) of the unwidened radius, x the same doom share
        internal float Angle;       // atan2(dirY, dirX) of the way the drop points (frame-height units, y up); straight down (0, -1) unless it runs or pools on the chin edge (along the edge toward its lower side)
        internal float Stretch;     // 1 + StretchPerSpeed x speed for a run, PoolStretch for a pool on the chin edge (drawn out behind), exactly 1 otherwise
        internal float Seed;        // the drop's own seed, 0..100, drawn once when the drop is made
        internal float Sag;         // RestSag (a fuller lower half) unless it runs, 0 for a run
    }

    /// <summary>One wet-trail capsule segment, one per run per step plus storm streaks; mirrored by the HLSL struct <c>VisorRainGpuTrail</c> (32 bytes).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct VisorRainGpuTrail
    {
        internal float X0, Y0;      // run centre before this Step, or the streak's start (helmet UV)
        internal float X1, Y1;      // run centre after this Step, or the landing point
        internal float Radius;      // half width of the wet streak, frame-height units
        internal float Height;      // stamp height 0..1 (the GPU trail RT keeps max(trail, stamp))
        internal float Pad0, Pad1;
    }

    /// <summary>What the rain simulation reads each step.</summary>
    internal struct VisorRainSimInput
    {
        internal float DeltaTime;      // seconds; the model clamps to [0, 0.1]
        internal bool Landing;         // drops may land: row on, rain weather, outdoors, not under cover, alive and controlled
        internal bool Stormy;          // the storm row of the weather table
        internal float LookUpDot;      // dot(view.forward, up)
        internal float GravityX, GravityY; // screen-space down, unit, y up
        internal float Aspect;         // frame width / height (> 0)
        internal bool Sprinting;       // local isSprinting
        internal float MoveInputSqr;   // local moveInputVector.sqrMagnitude
        internal float CondensationRate; // fog beads per second the fog stage asks for (R6-F); ignored while Landing, so rain runs exactly as without it
        internal bool DryGlass;        // the Rain row is off: wetness and dryness are held at 0 (no fine beads); drops and fog beads are untouched
    }

    internal enum VisorRainPublishChange
    {
        None = 0,
        Publish = 1,
        Unpublish = 2,
    }

    /// <summary>
    /// #1789 (W5-R): the rule the rain stage applies to <c>VisorPostFxHost.RainHeight</c> and (R6-R #1882)
    /// <c>VisorPostFxHost.RainWetness</c>. The height RT is published on the first frame the stage draws it, left alone
    /// while it keeps drawing, and unpublished the first frame it does not draw (or on Reset, Dispose or going inactive),
    /// so blood only ever reads a height that was drawn. The wetness travels with it: <see cref="Wetness"/> is the
    /// glass wetness of the last drawn frame (0..1, finite) while the height is published and exactly 0 otherwise, so a
    /// non-zero wetness is never published without the height; the stage forwards what this says.
    /// Engine-free; keep it in a field, it mutates.
    /// </summary>
    internal struct VisorRainHeightPublication
    {
        internal bool Published { get; private set; }

        /// <summary>The wetness to publish beside the height: the last drawn frame's glass wetness clamped to 0..1 (NaN is 0) while published, 0 otherwise.</summary>
        internal float Wetness { get; private set; }

        /// <summary>
        /// Publish on the first true, None while the answer is unchanged, Unpublish on false after a publish. A drawn
        /// frame takes <paramref name="glassWetness"/> (wetness x (1 - dryness) of the simulation) as <see cref="Wetness"/>;
        /// a frame that draws nothing sets it to 0.
        /// </summary>
        internal VisorRainPublishChange Step(bool drewHeightThisFrame, float glassWetness)
        {
            if (drewHeightThisFrame)
            {
                Wetness = !(glassWetness > 0f) ? 0f : glassWetness < 1f ? glassWetness : 1f;
                if (Published)
                    return VisorRainPublishChange.None;

                Published = true;
                return VisorRainPublishChange.Publish;
            }

            return Clear();
        }

        /// <summary>Reset / Dispose / inactive: the wetness is 0, and Unpublish if a height is published, else None.</summary>
        internal VisorRainPublishChange Clear()
        {
            Wetness = 0f;
            if (!Published)
                return VisorRainPublishChange.None;

            Published = false;
            return VisorRainPublishChange.Unpublish;
        }
    }

    /// <summary>
    /// #1789 (W5-R; R6-F, R6-R #1882): the engine-free simulation of the visor rain stage, the approved mock's drop rule
    /// (<c>preview-visor.py</c> <c>Rain.step</c>, <c>touching</c>, <c>run</c>). Drops land (a power law of sizes, a
    /// storm streak, merging onto a drop they touch), rest and evaporate, hold once past their own run radius and then
    /// run: stick and slip, stray, thin, leave trail and residue, take up what they touch, and end on the chin piece's
    /// edge, out of view or thinned to a stop. Beads hang in a row under the brow, fed by its own water and by drops that
    /// land on it or just under its edge, and let go one by one. Drops that reach the chin piece's edge, or land just
    /// above it, pool there, spread back along it and drain; a large one slides off it. Runs go along gravity turned by
    /// the wind. The glass wets while drops land and dries over <see cref="DrySeconds"/> once
    /// they stop. A sprint start sheds the glass. While no drop lands and the fog stage asks for condensation, fog beads
    /// land by the same rule. The stage uploads <see cref="WriteDrops"/> and <see cref="WriteTrailStamps"/> to the GPU
    /// height pass. The rules are <see cref="VisorRainModel"/>'s; this class owns the state.
    /// <para>
    /// Coordinates: helmet UV (0..1, x left to right, y bottom to top, the convention of the frame's gravity). Lengths,
    /// speeds and offsets are in frame-height units, so a horizontal distance in height units is a U delta times the
    /// aspect. One fixed array of <see cref="GpuCapacity"/> drops (a drop never changes slot) and one
    /// <see cref="Random"/>, created in the constructor: a step, a drop write and a stamp write allocate nothing. New
    /// drops that do not run are made only while fewer than <see cref="RestingCapacity"/> exist; at most
    /// <see cref="RunnerCapacity"/> run, and a drop due to run while that many do waits.
    /// </para>
    /// </summary>
    internal sealed class VisorRainSimModel
    {
        internal const int RestingCapacity = 384;   // new drops that do not run are made only below this many
        internal const int RunnerCapacity = 16;     // running drops
        internal const int GpuCapacity = RestingCapacity + RunnerCapacity; // 400: the slot array and the drop ComputeBuffer size
        internal const int TrailCapacity = RunnerCapacity + (int)VisorRainModel.MaxLandingCarry; // 24 stamps per Step: one per run and one per storm landing
        internal const float TrailDecaySeconds = VisorRainModel.TrailDecaySeconds;
        internal const float DrySeconds = VisorRainModel.DrySeconds;

        private const float TinyTrailLevel = 1e-4f; // below this the trail level counts as gone
        private const float MinStep = 1e-9f; // a run that moved less than this points along the run direction
        private const float MinGravity = 1e-4f; // below this gravity input is degenerate and falls back to screen-down
        private const float MinAspect = 0.01f; // smaller aspects count as square
        private const float NoEdge = -1f; // an edge function's answer where there is no piece
        private const float DownAngle = -MathF.PI * 0.5f; // atan2(-1, 0): a drop that does not run points straight down

        /// <summary>One drop slot. Internal so the regression rows can read it and set what a test seam placed.</summary>
        internal struct Drop
        {
            internal bool Alive;
            internal bool Born;            // made by this step's drop loop (a residue): it is not stepped until the next step
            internal VisorRainDropState State;
            internal bool OnEdge;          // sits (pools) on the chin piece's edge
            internal float X;
            internal float Y;
            internal float Radius;
            internal float Seed;           // drawn once when the drop is made; never changes
            internal float Age;            // seconds since it landed (the landing pop)
            internal float Crit;           // past this radius it holds, then runs; NeverRuns for residue, a stopped run, the chin edge
            internal float Hold;           // seconds left to hold once past Crit
            internal float LetGo;          // a brow bead runs at this radius
            internal float Doom;           // > 0: seconds left after a shed
            internal float Speed;          // a run's speed, frame heights per second
            internal float PrevX;          // a run's centre before its last move
            internal float PrevY;
            internal float DirX;           // the way a run points (frame-height units, y up); (0, -1) until it moves; a pool
            internal float DirY;           // points along the chin edge toward its lower side
            internal float EdgeSeconds;    // seconds a pool has sat on the chin edge
            internal float Gone;           // frame heights it has run
            internal float NextResidue;    // frame heights left to its next residue chance
            internal int Parent;           // a residue's run (its slot) while that run runs, which never takes it up; -1 for none
        }

        private readonly Random _random;
        private readonly Drop[] _drops = new Drop[GpuCapacity];
        private readonly VisorRainGpuTrail[] _stamps = new VisorRainGpuTrail[TrailCapacity];
        private VisorRainModel.ShedState _shed;
        private int _restingCount;
        private int _runnerCount;
        private int _lowestFree; // every slot below it is alive
        private int _stampCount;
        private bool _bornThisStep;
        private float _carry;
        private float _ramp;
        private float _browTimer = VisorRainModel.BrowFirstSeconds;
        private double _time;
        private float _wind;
        private float _wetness;
        private float _dryness;
        private float _dryClock; // seconds since drops stopped landing and fog beads stopped forming
        private float _trailLevel;
        private bool _landing;
        private float _condensationCarry;
        private bool _condensing;
        private bool _hasCondensation;
        private float _aspect = 1f;
        private float _downX;
        private float _downY = -1f;
        private float _runX; // this step's run direction (frame-height units, y up): gravity turned by the wind
        private float _runY = -1f;

        /// <summary>Test hook: scales the landing rate; 0 stops landings while the glass still counts as in the rain.</summary>
        internal float TestLandingScale = 1f;

        /// <summary>Drops landed since construction or the last <see cref="Reset"/>, those that merged on landing included.</summary>
        internal int LandedTotal { get; private set; }

        /// <summary>Landings owed but skipped because <see cref="RestingCapacity"/> drops already rested.</summary>
        internal int RefusedLandings { get; private set; }

        /// <summary>Fog beads formed since construction or the last <see cref="Reset"/>, those that merged on landing included.</summary>
        internal int CondensedTotal { get; private set; }

        /// <summary>
        /// Brow beads the brow's own water formed since construction or the last <see cref="Reset"/>; a drop caught by the
        /// brow as it lands counts in <see cref="LandedTotal"/> only.
        /// </summary>
        internal int BrowTotal { get; private set; }

        /// <summary>
        /// R6-F (#1882): the chance in 0..1 that a fog bead may form at stage UV (u right, v up); null is 1 everywhere.
        /// The stage sets it once. Sim UV is helmet UV (u = X right, v = Y up), so the weight is read at the bead's own spot.
        /// </summary>
        internal Func<float, float, float> CondensationWeight { get; set; }

        /// <summary>
        /// R6-R (#1882): the lower edge of the helmet's top band: helmet U in, the edge's V in helmet UV out, a negative
        /// number where there is no band; null is no band anywhere. Set once from outside.
        /// </summary>
        internal Func<float, float> BrowEdge { get; set; }

        /// <summary>
        /// R6-R (#1882): the upper edge of the helmet's chin piece: helmet U in, the edge's V in helmet UV out, a negative
        /// number where there is no piece; null is no piece anywhere. Set once from outside.
        /// </summary>
        internal Func<float, float> ChinEdge { get; set; }

        internal VisorRainSimModel(int seed)
            : this(new Random(seed))
        {
        }

        /// <summary>Test seam: a model drawing every random number from <paramref name="random"/> (a row's fixed stream).</summary>
        internal VisorRainSimModel(Random random)
        {
            _random = random ?? new Random(0);
        }

        /// <summary>Landing, condensing, or any live drop, a trail above the visible floor or the bead layer: the stage has something to draw.</summary>
        internal bool IsActive => _landing || _condensing || HoldsWater;

        /// <summary>Drops may neither land nor condense but water remains: the glass is drying.</summary>
        internal bool Drying => !_landing && !_condensing && HoldsWater;

        /// <summary>True from the first fog bead until the glass holds no water or <see cref="Reset"/> runs.</summary>
        internal bool HasCondensation => _hasCondensation;

        internal int LiveCount => _restingCount + _runnerCount;

        /// <summary>Live drops that do not run (resting and hanging).</summary>
        internal int RestingCount => _restingCount;

        internal int RunnerCount => _runnerCount;

        /// <summary>How wet the glass is, 0..1: the fine beads appear in threshold order as it rises.</summary>
        internal float Wetness => _wetness;

        /// <summary>How far the glass has dried, 0..1: the fine beads leave in threshold order as it rises.</summary>
        internal float Dryness => _dryness;

        /// <summary>Radians runs are turned from gravity; it keeps its last value while no drop lands.</summary>
        internal float Wind => _wind;

        /// <summary>The fine-bead layer shows: the glass is wet and not yet dry.</summary>
        internal bool BeadLayerOn => _wetness > 0f && _dryness < 1f;

        /// <summary>Wetness x (1 - dryness): how wet the glass reads, 0 once it is dry.</summary>
        internal float GlassWetness => _wetness * (1f - _dryness);

        /// <summary>The strongest trail stamp left, 1 right after any stamp, decayed exactly like the GPU trail RT.</summary>
        internal float TrailLevel => _trailLevel;

        // Any live drop, a trail above the visible floor, or the fine-bead layer.
        private bool HoldsWater => LiveCount > 0 || _trailLevel > VisorRainModel.TrailVisibleFloor || BeadLayerOn;

        /// <summary>exp(-dt / <see cref="TrailDecaySeconds"/>): the factor the GPU multiplies the trail RT by each frame.</summary>
        internal static float TrailKeep(float deltaTime) =>
            deltaTime > 0f ? MathF.Exp(-deltaTime / TrailDecaySeconds) : 1f;

        /// <summary>No drops, no trail, no wetness or dryness, no wind or clock, no carries, no landing ramp, the brow timer and the shed memory back at their start, no totals and no step landing.</summary>
        internal void Reset()
        {
            Array.Clear(_drops, 0, _drops.Length);
            _shed = default;
            _restingCount = 0;
            _runnerCount = 0;
            _lowestFree = 0;
            _stampCount = 0;
            _bornThisStep = false;
            _carry = 0f;
            _ramp = 0f;
            _browTimer = VisorRainModel.BrowFirstSeconds;
            _time = 0.0;
            _wind = 0f;
            _wetness = 0f;
            _dryness = 0f;
            _dryClock = 0f;
            _trailLevel = 0f;
            _landing = false;
            _condensationCarry = 0f;
            _condensing = false;
            _hasCondensation = false;
            LandedTotal = 0;
            RefusedLandings = 0;
            CondensedTotal = 0;
            BrowTotal = 0;
        }

        /// <summary>
        /// Advances the glass by one frame, in the mock's order: wind, wetness and drying, a sprint-start shed, landings
        /// and brow beads (or fog beads), every live drop by slot, then the trail. Rain wins: while drops land the bead
        /// request is ignored, so the step and the random stream are exactly the rain step's.
        /// </summary>
        internal void Step(in VisorRainSimInput input)
        {
            float dt = input.DeltaTime;
            dt = dt > 0f ? (dt < VisorRainModel.MaxStepSeconds ? dt : VisorRainModel.MaxStepSeconds) : 0f;
            _stampCount = 0;
            _landing = input.Landing;
            _condensing = !_landing && input.CondensationRate > 0f;
            if (!_condensing)
                _condensationCarry = 0f;
            float lookWeight = LookWeightOf(input.LookUpDot);

            if (dt > 0f)
            {
                _time += dt;
                if (_landing)
                    _wind = VisorRainModel.WindAngle(_time, input.Stormy);
                if (!input.DryGlass)
                    StepWetness(lookWeight, input.Stormy, dt);
                StepDryClock(dt);
            }

            // The Rain row is off: no fine beads at once, whatever lands or condenses.
            if (input.DryGlass)
            {
                _wetness = 0f;
                _dryness = 0f;
            }

            ReadFrame(in input);

            if (VisorRainModel.StepShed(ref _shed, input.Sprinting, input.MoveInputSqr, dt))
                Shed();

            if (!(dt > 0f))
                return;

            if (_landing)
            {
                _ramp = Math.Min(1f, _ramp + VisorRainModel.LandingRampPerSecond * dt);
                Land(lookWeight, input.Stormy, dt);
                Brow(input.Stormy, dt);
            }
            else
            {
                _ramp = 0f;
                _carry = 0f;
                if (_condensing)
                    Condense(input.CondensationRate, dt);
            }

            // Under a roof runs keep the light rain's top speed, whatever the last weather was.
            float topSpeed = _landing ? VisorRainModel.Weather(input.Stormy).TopSpeed : VisorRainModel.Light.TopSpeed;
            float restEvaporation = _landing ? VisorRainModel.EvaporationWet
                : _condensing ? VisorRainModel.FogBeadEvaporation : VisorRainModel.EvaporationDry;
            for (int slot = 0; slot < GpuCapacity; slot++)
                StepDrop(slot, dt, topSpeed, restEvaporation);

            if (_bornThisStep)
            {
                for (int slot = 0; slot < GpuCapacity; slot++)
                    _drops[slot].Born = false;
                _bornThisStep = false;
            }

            _trailLevel *= TrailKeep(dt);
            if (_stampCount > 0)
                _trailLevel = 1f;
            else if (_trailLevel < TinyTrailLevel)
                _trailLevel = 0f;

            if (_hasCondensation && !HoldsWater)
                _hasCondensation = false;
        }

        /// <summary>Writes every live drop, by slot, into <paramref name="buffer"/> and returns how many.</summary>
        internal int WriteDrops(VisorRainGpuDrop[] buffer)
        {
            if (buffer == null)
                return 0;

            int count = 0;
            for (int slot = 0; slot < GpuCapacity && count < buffer.Length; slot++)
            {
                ref Drop drop = ref _drops[slot];
                if (drop.Alive)
                    WriteDrop(ref buffer[count++], in drop);
            }

            return count;
        }

        /// <summary>Writes the trail stamps the last <see cref="Step"/> made (storm streaks first, then runs by slot) and returns how many.</summary>
        internal int WriteTrailStamps(VisorRainGpuTrail[] buffer)
        {
            if (buffer == null)
                return 0;

            int count = _stampCount < buffer.Length ? _stampCount : buffer.Length;
            Array.Copy(_stamps, buffer, count);
            return count;
        }

        /// <summary>
        /// Test seam: puts a landed drop (no landing pop) in <paramref name="state"/> into the lowest free slot, as the
        /// rule makes them: Seed <paramref name="seed"/>, a run's first residue gap ahead, pointing down. It never runs
        /// or lets go on its own (Crit and LetGo are <see cref="VisorRainModel.NeverRuns"/>); a run starts at
        /// <see cref="VisorRainModel.RunMinSpeed"/>. Set the rest through <see cref="Slot"/>. Returns the slot, or -1
        /// when that state's cap is reached or every slot is taken.
        /// </summary>
        internal int PlaceDrop(VisorRainDropState state, float x, float y, float radius, float seed = 0f)
        {
            bool running = state == VisorRainDropState.Run;
            if (LiveCount >= GpuCapacity || (running ? _runnerCount >= RunnerCapacity : _restingCount >= RestingCapacity))
                return -1;

            int slot = Allocate(state, x, y, radius, seed);
            ref Drop drop = ref _drops[slot];
            drop.Age = VisorRainModel.LandSeconds;
            drop.Crit = VisorRainModel.NeverRuns;
            drop.LetGo = VisorRainModel.NeverRuns;
            if (running)
                drop.Speed = VisorRainModel.RunMinSpeed;
            return slot;
        }

        /// <summary>Test seam: the drop slot at <paramref name="index"/>. Change neither Alive nor State through it: the counts follow the rule and <see cref="PlaceDrop"/>.</summary>
        internal ref Drop Slot(int index) => ref _drops[index];

        private static float LookWeightOf(float lookUpDot)
        {
            float clamped = lookUpDot < -1f ? -1f : (lookUpDot > 1f ? 1f : lookUpDot);
            return VisorRainModel.LookWeight(MathF.Acos(clamped) * (180f / MathF.PI));
        }

        private void ReadFrame(in VisorRainSimInput input)
        {
            _aspect = input.Aspect > MinAspect ? input.Aspect : 1f;
            float gx = input.GravityX;
            float gy = input.GravityY;
            float length = MathF.Sqrt(gx * gx + gy * gy);
            if (length > MinGravity)
            {
                _downX = gx / length;
                _downY = gy / length;
            }
            else
            {
                _downX = 0f;
                _downY = -1f;
            }

            // Gravity turned by the wind (counter-clockwise, y up), so straight down and a positive wind lean runs to the right.
            float windCos = MathF.Cos(_wind);
            float windSin = MathF.Sin(_wind);
            _runX = _downX * windCos - _downY * windSin;
            _runY = _downX * windSin + _downY * windCos;
        }

        /// <summary>
        /// Wetness moves to the weather's target while drops land (up at the weather's rise, down at
        /// <see cref="VisorRainModel.WetFallPerSecond"/>) and dryness falls at the rise. Otherwise wet glass dries over
        /// <see cref="DrySeconds"/>; at dry the glass starts over (wetness and dryness 0) and, unless the fog condenses,
        /// every drop that does not run is gone. Dry glass (wetness 0) holds dryness at 0.
        /// </summary>
        private void StepWetness(float lookWeight, bool stormy, float dt)
        {
            if (_landing)
            {
                float target = VisorRainModel.WetTarget(lookWeight, stormy);
                float rise = VisorRainModel.Weather(stormy).WetRise;
                _wetness = _wetness < target
                    ? Math.Min(target, _wetness + rise * dt)
                    : Math.Max(target, _wetness - VisorRainModel.WetFallPerSecond * dt);
                _dryness = Math.Max(0f, _dryness - rise * dt);
                return;
            }

            if (!(_wetness > 0f))
            {
                _dryness = 0f;
                return;
            }

            _dryness = Math.Min(1f, _dryness + dt / DrySeconds);
            if (_dryness < 1f)
                return;

            _wetness = 0f;
            _dryness = 0f;
            if (!_condensing)
                ClearResting();
        }

        // DrySeconds after drops stopped landing and fog beads stopped forming every drop that does not run is gone, wet
        // glass or not (fog beads never wet it, so its dryness alone would never clear them).
        private void StepDryClock(float dt)
        {
            if (_landing || _condensing)
            {
                _dryClock = 0f;
                return;
            }

            if (_dryClock >= DrySeconds)
                return;

            _dryClock += dt;
            if (_dryClock >= DrySeconds)
                ClearResting();
        }

        private void ClearResting()
        {
            for (int slot = 0; slot < GpuCapacity; slot++)
            {
                ref Drop drop = ref _drops[slot];
                if (drop.Alive && drop.State != VisorRainDropState.Run)
                    Remove(slot);
            }
        }

        /// <summary>
        /// Landings at the weather's rate (x the landing ramp), at most <see cref="VisorRainModel.MaxLandingCarry"/> a
        /// step. A landing owed while <see cref="RestingCapacity"/> drops rest is skipped before any draw. Else: its
        /// radius, spot, a storm streak along the wind, then the brow catches it (<see cref="CatchOnBrow"/>), or the chin
        /// edge does (<see cref="CatchOnChin"/>), or it merges into a drop it touches, or it rests as a new drop.
        /// </summary>
        private void Land(float lookWeight, bool stormy, float dt)
        {
            float rate = VisorRainModel.DropsPerSecond(lookWeight, stormy) * _ramp * TestLandingScale;
            _carry = Math.Min(_carry + rate * dt, VisorRainModel.MaxLandingCarry);
            float streak = VisorRainModel.Weather(stormy).Streak;
            while (_carry >= 1f)
            {
                _carry -= 1f;
                if (_restingCount >= RestingCapacity)
                {
                    RefusedLandings++;
                    continue;
                }

                float radius = VisorRainModel.LandingRadius(NextFloat(), stormy);
                float x = NextFloat();
                float y = NextFloat();
                if (streak > 0f && radius > VisorRainModel.StreakMinRadius)
                {
                    float length = Range(VisorRainModel.StreakMinLength, VisorRainModel.StreakMaxLength) * streak;
                    Stamp(x - _runX * length / _aspect, y - _runY * length, x, y,
                        VisorRainModel.TrailShare * radius, VisorRainModel.StreakHeight);
                }

                LandedTotal++;

                if (!CatchOnBrow(x, y, radius) && !CatchOnChin(x, y, radius) && !MergeOnto(x, y, radius))
                    NewRestingDrop(x, y, radius);
            }
        }

        /// <summary>
        /// The brow's own water: after exponential gaps (the weather's mean) it tries a random U in
        /// <see cref="VisorRainModel.BrowMinU"/>..<see cref="VisorRainModel.BrowMaxU"/>, and where the brow has an edge and
        /// no bead hangs within <see cref="VisorRainModel.BrowSpacing"/> a new bead forms there, so a row of beads gathers
        /// along the edge.
        /// </summary>
        private void Brow(bool stormy, float dt)
        {
            _browTimer -= dt;
            if (_browTimer > 0f)
                return;

            _browTimer = (float)(-VisorRainModel.Weather(stormy).BrowGap * Math.Log(1.0 - _random.NextDouble()));
            float u = Range(VisorRainModel.BrowMinU, VisorRainModel.BrowMaxU);
            float edge = Edge(BrowEdge, u);
            if (!(edge > 0f) || _restingCount >= RestingCapacity || HangingNear(u) >= 0)
                return;

            NewBrowBead(u, edge, Range(VisorRainModel.HangMinStartRadius, VisorRainModel.HangMaxStartRadius));
            BrowTotal++;
        }

        /// <summary>
        /// A drop landing on the brow piece or within <see cref="VisorRainModel.BrowCatch"/> under its edge runs to the
        /// edge: the bead hanging within <see cref="VisorRainModel.BrowSpacing"/> there takes it in, else it hangs there as
        /// a new bead of its own size. False where the brow has no edge or the drop lands farther down. The caller has
        /// checked the resting cap.
        /// </summary>
        private bool CatchOnBrow(float x, float y, float radius)
        {
            float edge = Edge(BrowEdge, x);
            if (!(edge > 0f) || y < edge - VisorRainModel.BrowCatch)
                return false;

            if (!TakeIn(HangingNear(x), radius))
                NewBrowBead(x, edge, radius);
            return true;
        }

        /// <summary>
        /// A drop landing within <see cref="VisorRainModel.ChinCatch"/> above the chin piece's edge runs down onto it: a
        /// drop it touches there takes it in, else it pools on the edge as a new drop of its own size that never runs.
        /// False where the chin has no edge or the drop lands farther up or on the chin piece. The caller has checked the
        /// resting cap.
        /// </summary>
        private bool CatchOnChin(float x, float y, float radius)
        {
            float edge = Edge(ChinEdge, x);
            if (edge < 0f || y < edge || y > edge + VisorRainModel.ChinCatch)
                return false;

            float sitY = edge + radius * VisorRainModel.ChinSit;
            if (!TakeIn(Touching(x, sitY, radius), radius))
            {
                int slot = Allocate(VisorRainDropState.Rest, x, sitY, radius, Range(0f, VisorRainModel.SeedRange));
                ref Drop pool = ref _drops[slot];
                pool.OnEdge = true;
                pool.Crit = VisorRainModel.NeverRuns;
            }

            return true;
        }

        // A new bead hanging under the brow's edge at u, with its own seed and let-go radius and no landing pop. It hangs by
        // its radius (HangSit), as every step after puts it.
        private void NewBrowBead(float u, float edge, float radius)
        {
            int slot = Allocate(VisorRainDropState.Hang, u, edge - radius * VisorRainModel.HangSit, radius,
                Range(0f, VisorRainModel.SeedRange));
            ref Drop bead = ref _drops[slot];
            bead.LetGo = Range(VisorRainModel.HangMinLetGo, VisorRainModel.HangMaxLetGo);
            bead.Age = VisorRainModel.LandSeconds;
        }

        // The hanging bead nearest u, less than BrowSpacing frame heights from it along the brow; -1 when none.
        private int HangingNear(float u)
        {
            int nearest = -1;
            float best = VisorRainModel.BrowSpacing;
            for (int slot = 0; slot < GpuCapacity; slot++)
            {
                ref Drop drop = ref _drops[slot];
                if (!drop.Alive || drop.State != VisorRainDropState.Hang)
                    continue;

                float gap = Math.Abs(drop.X - u) * _aspect;
                if (gap < best)
                {
                    best = gap;
                    nearest = slot;
                }
            }

            return nearest;
        }

        /// <summary>
        /// Fog beads (R6-F, #1882): <paramref name="rate"/> beads per second with their own carry, each where
        /// <see cref="CondensationWeight"/> accepts one of <see cref="VisorRainModel.FogBeadSpawnTries"/> spots (a bead
        /// with no accepted spot is given up). A bead lands by the landing rule: into a drop it touches, else as a new
        /// resting drop. No streak, no brow bead, no wetness. With <see cref="RestingCapacity"/> drops resting the carry
        /// waits.
        /// </summary>
        private void Condense(float rate, float dt)
        {
            _condensationCarry = Math.Min(_condensationCarry + rate * dt, VisorRainModel.MaxSpawnCarry);
            while (_condensationCarry >= 1f && _restingCount < RestingCapacity)
            {
                _condensationCarry -= 1f;
                if (!TryBeadSpot(out float x, out float y))
                    continue;

                float size = NextFloat();
                float radius = VisorRainModel.FogBeadMinRadius
                    + (VisorRainModel.FogBeadMaxRadius - VisorRainModel.FogBeadMinRadius) * size * size;
                CondensedTotal++;
                _hasCondensation = true;
                if (!MergeOnto(x, y, radius))
                    NewRestingDrop(x, y, radius);
            }
        }

        // Rejection sampling against the fog's spawn weight. Sim UV is stage UV: u = x (left to right), v = y (bottom to
        // top); the height pass draws sim (x, y) into the texel the composites read at stage UV (x, y).
        private bool TryBeadSpot(out float x, out float y)
        {
            Func<float, float, float> weight = CondensationWeight;
            for (int attempt = 0; attempt < VisorRainModel.FogBeadSpawnTries; attempt++)
            {
                x = NextFloat();
                y = NextFloat();
                if (weight == null || NextFloat() < weight(x, y))
                    return true;
            }

            x = 0f;
            y = 0f;
            return false;
        }

        // A landing drop touching one that does not run is one drop with it now.
        private bool MergeOnto(float x, float y, float radius) => TakeIn(Touching(x, y, radius), radius);

        // The drop in `slot` (none when negative) takes in a landing drop of `radius`: the larger volume, popping again.
        private bool TakeIn(int slot, float radius)
        {
            if (slot < 0)
                return false;

            ref Drop drop = ref _drops[slot];
            drop.Radius = VisorRainModel.MergedRadius(drop.Radius, radius);
            drop.Age = Math.Min(drop.Age, VisorRainModel.LandingRepopAge);
            return true;
        }

        // A new landed drop with its own seed, run radius and hold.
        private void NewRestingDrop(float x, float y, float radius)
        {
            int slot = Allocate(VisorRainDropState.Rest, x, y, radius, Range(0f, VisorRainModel.SeedRange));
            ref Drop drop = ref _drops[slot];
            drop.Crit = VisorRainModel.CritRadius * Range(VisorRainModel.CritMinScale, VisorRainModel.CritMaxScale);
            drop.Hold = Range(VisorRainModel.MinHoldSeconds, VisorRainModel.MaxHoldSeconds);
        }

        private void StepDrop(int slot, float dt, float topSpeed, float restEvaporation)
        {
            ref Drop drop = ref _drops[slot];
            if (!drop.Alive || drop.Born)
                return;

            drop.Age += dt;
            if (drop.Doom > 0f)
            {
                drop.Doom -= dt;
                if (drop.Doom <= 0f)
                {
                    Remove(slot);
                    return;
                }
            }

            switch (drop.State)
            {
                case VisorRainDropState.Hang:
                    StepHang(slot, dt);
                    break;
                case VisorRainDropState.Rest:
                    StepRest(slot, dt, restEvaporation);
                    break;
                default:
                    StepRun(slot, dt, topSpeed);
                    break;
            }
        }

        // A brow bead grows while drops land and hangs under the edge; under a roof it evaporates. At its let-go radius
        // it runs once a run slot is free, waiting at that radius until then.
        private void StepHang(int slot, float dt)
        {
            ref Drop drop = ref _drops[slot];
            if (_landing)
                drop.Radius += VisorRainModel.HangGrowth * dt;
            float edge = Edge(BrowEdge, drop.X);
            if (edge > 0f)
                drop.Y = edge - drop.Radius * VisorRainModel.HangSit;
            if (!_landing)
                drop.Radius -= VisorRainModel.EvaporationDry * dt;

            if (drop.Radius >= drop.LetGo)
            {
                if (_runnerCount < RunnerCapacity)
                    StartRun(ref drop, VisorRainModel.RunMinSpeed);
                else
                    drop.Radius = drop.LetGo;
            }
            else if (drop.Radius < VisorRainModel.DropGoneRadius)
            {
                Remove(slot);
            }
        }

        // A resting drop evaporates, but a pool on the chin edge, fed by the glass above, does not while drops land. On the
        // chin edge it points along the edge toward the lower side and drains once it has sat ChinDrainAfter seconds, and a
        // large one slides that way and falls off the end; elsewhere one past its Crit holds, then runs once fewer than
        // RunnerCapacity run.
        private void StepRest(int slot, float dt, float evaporation)
        {
            ref Drop drop = ref _drops[slot];
            if (!drop.OnEdge || !_landing)
                drop.Radius -= evaporation * dt;
            if (drop.OnEdge)
            {
                drop.EdgeSeconds += dt;
                if (drop.EdgeSeconds > VisorRainModel.ChinDrainAfter)
                    drop.Radius -= VisorRainModel.ChinDrainRate * dt;
            }

            if (drop.Radius < VisorRainModel.DropGoneRadius)
            {
                Remove(slot);
                return;
            }

            if (drop.OnEdge)
            {
                float probe = VisorRainModel.EdgeProbe / _aspect;
                float left = Edge(ChinEdge, drop.X - probe);
                float right = Edge(ChinEdge, drop.X + probe);
                bool slides = drop.Radius > VisorRainModel.EdgeSlideRadius;
                if (left < 0f || right < 0f)
                {
                    if (slides)
                        Remove(slot);
                    return;
                }

                // Along the edge toward its lower side, in frame-height units.
                float toward = right > left ? -1f : 1f;
                float alongX = 2f * VisorRainModel.EdgeProbe;
                float alongY = right - left;
                float length = MathF.Sqrt(alongX * alongX + alongY * alongY);
                drop.DirX = toward * alongX / length;
                drop.DirY = toward * alongY / length;
                if (!slides)
                    return;

                drop.X += toward * VisorRainModel.EdgeSlideSpeed * dt / _aspect;
                float edge = Edge(ChinEdge, drop.X);
                if (edge < 0f)
                {
                    Remove(slot);
                    return;
                }

                drop.Y = edge + drop.Radius * VisorRainModel.ChinSit;
            }
            else if (drop.Radius > drop.Crit)
            {
                drop.Hold -= dt;
                if (drop.Hold <= 0f && _runnerCount < RunnerCapacity)
                    StartRun(ref drop, VisorRainModel.RunMinSpeed);
            }
        }

        // The mock's run(), along gravity turned by the wind: stick and slip, stray, thinning, the trail stamp, taking up
        // what it touches, residue, then its end on the chin edge, out of view or thinned to a stop.
        private void StepRun(int slot, float dt, float topSpeed)
        {
            ref Drop drop = ref _drops[slot];
            float grip = VisorRainModel.Grip(drop.Seed, drop.Gone);
            float target = VisorRainModel.RunTargetSpeed(drop.Radius, topSpeed, grip);
            drop.Speed += (target - drop.Speed) * Math.Min(1f, dt * VisorRainModel.RunResponse);
            float stray = VisorRainModel.Stray(drop.Seed, drop.Gone);
            float vx = _runX * drop.Speed - _runY * stray * drop.Speed;
            float vy = _runY * drop.Speed + _runX * stray * drop.Speed;
            drop.PrevX = drop.X;
            drop.PrevY = drop.Y;
            drop.X += vx * dt / _aspect;
            drop.Y += vy * dt;
            float step = MathF.Sqrt(vx * vx + vy * vy) * dt;
            if (step > MinStep)
            {
                drop.DirX = vx * dt / step;
                drop.DirY = vy * dt / step;
            }
            else
            {
                drop.DirX = _runX;
                drop.DirY = _runY;
            }

            drop.Gone += step;
            drop.Radius -= VisorRainModel.RunThinning * step;
            Stamp(drop.PrevX, drop.PrevY, drop.X, drop.Y, VisorRainModel.TrailShare * drop.Radius,
                VisorRainModel.TrailStampHeight);

            // It takes up what it meets and shifts toward it by that drop's share of the water.
            int other = Touching(drop.X, drop.Y, drop.Radius, slot);
            while (other >= 0)
            {
                ref Drop taken = ref _drops[other];
                double takenVolume = (double)taken.Radius * taken.Radius * taken.Radius;
                double ownVolume = (double)drop.Radius * drop.Radius * drop.Radius;
                drop.X += (taken.X - drop.X) * (float)(takenVolume / (takenVolume + ownVolume));
                drop.Radius = VisorRainModel.MergedRadius(taken.Radius, drop.Radius);
                Remove(other);
                other = Touching(drop.X, drop.Y, drop.Radius, slot);
            }

            // How the run ends this step (it does not move again): on the chin edge, out of view or thinned to a stop.
            float chin = Edge(ChinEdge, drop.X);
            float margin = VisorRainModel.ViewMargin / _aspect;
            bool sits = chin >= 0f && drop.Y - drop.Radius * VisorRainModel.ChinSit <= chin;
            bool leaves = !sits && (drop.Y < -VisorRainModel.ViewMargin || drop.X < -margin || drop.X > 1f + margin);
            bool stops = !sits && !leaves && drop.Radius < VisorRainModel.RunStopRadius;

            drop.NextResidue -= step;
            if (drop.NextResidue <= 0f)
            {
                drop.NextResidue = Range(VisorRainModel.ResidueMinGap, VisorRainModel.ResidueMaxGap);
                if (NextFloat() < VisorRainModel.ResidueChance && _restingCount < RestingCapacity)
                {
                    float x = drop.PrevX
                        + Range(-VisorRainModel.ResidueSpread, VisorRainModel.ResidueSpread) * drop.Radius / _aspect;
                    float radius = Range(VisorRainModel.ResidueMinRadius, VisorRainModel.ResidueMaxRadius);
                    float seed = Range(0f, VisorRainModel.SeedRange);
                    // The mock's run takes back, two 30 Hz steps later, a residue it has not cleared, unless it ended
                    // first; then it is one drop with it again, larger by its volume.
                    if (sits || leaves || stops || VisorRainModel.ResidueClears(drop.Speed, drop.Radius, radius))
                    {
                        int residue = Allocate(VisorRainDropState.Rest, x, drop.PrevY, radius, seed);
                        ref Drop left = ref _drops[residue];
                        left.Age = VisorRainModel.LandSeconds;
                        left.Crit = VisorRainModel.NeverRuns;
                        left.Parent = slot;
                        left.Born = true;
                        _bornThisStep = true;
                    }
                    else
                    {
                        drop.Radius = VisorRainModel.MergedRadius(radius, drop.Radius);
                    }
                }
            }

            if (sits)
            {
                drop.Y = chin + drop.Radius * VisorRainModel.ChinSit;
                StopRun(slot);
                drop.OnEdge = true;
                drop.EdgeSeconds = 0f;
            }
            else if (leaves)
            {
                Remove(slot);
            }
            else if (stops)
            {
                StopRun(slot);
            }
        }

        /// <summary>
        /// A sprint start: resting and hanging drops under <see cref="VisorRainModel.ShedMinRadius"/> are doomed to go within
        /// <see cref="VisorRainModel.ShedDieSeconds"/>; larger ones start to run at <see cref="VisorRainModel.ShedSpeed"/>
        /// while a run slot is free (else they stay), runs gain that speed, every drop not doomed is nudged sideways,
        /// then the glass kicks every drop along gravity. Wetness and dryness do not react.
        /// </summary>
        private void Shed()
        {
            float kickX = _downX * VisorRainModel.ShedKick;
            float kickY = _downY * VisorRainModel.ShedKick * _aspect;
            for (int slot = 0; slot < GpuCapacity; slot++)
            {
                ref Drop drop = ref _drops[slot];
                if (!drop.Alive)
                    continue;

                if (drop.State == VisorRainDropState.Run)
                {
                    drop.Speed += VisorRainModel.ShedSpeed;
                    drop.X += Range(-VisorRainModel.ShedJitter, VisorRainModel.ShedJitter) / _aspect;
                }
                else if (VisorRainModel.ShedDooms(drop.Radius))
                {
                    if (!(drop.Doom > 0f))
                        drop.Doom = VisorRainModel.ShedDieSeconds;
                }
                else
                {
                    if (_runnerCount < RunnerCapacity)
                        StartRun(ref drop, VisorRainModel.ShedSpeed);
                    drop.X += Range(-VisorRainModel.ShedJitter, VisorRainModel.ShedJitter) / _aspect;
                }

                drop.X += kickX;
                drop.Y += kickY;
            }
        }

        // The first drop that does not run touching a drop of `radius` at (x, y), by slot; -1 when none. The run in slot
        // `runner` (-1 for a landing) skips the residue it left.
        private int Touching(float x, float y, float radius, int runner = -1)
        {
            for (int slot = 0; slot < GpuCapacity; slot++)
            {
                ref Drop other = ref _drops[slot];
                if (!other.Alive || other.State == VisorRainDropState.Run || (runner >= 0 && other.Parent == runner))
                    continue;
                if (VisorRainModel.Touches((other.X - x) * _aspect, other.Y - y, other.Radius, radius))
                    return slot;
            }

            return -1;
        }

        private void StartRun(ref Drop drop, float speed)
        {
            drop.State = VisorRainDropState.Run;
            drop.Speed = speed;
            drop.OnEdge = false;
            drop.Parent = -1; // a drop that runs is no run's residue any more
            _restingCount--;
            _runnerCount++;
        }

        // No resting cap here, as in the mock: a run that stops or sits on the chin while 384 rest goes past it (16 run at most, so 400 slots hold).
        private void StopRun(int slot)
        {
            ref Drop drop = ref _drops[slot];
            drop.State = VisorRainDropState.Rest;
            drop.Crit = VisorRainModel.NeverRuns;
            drop.Speed = 0f;
            _runnerCount--;
            _restingCount++;
            ReleaseResidues(slot);
        }

        // The run in `slot` stopped or is gone: any drop may take up its residues now, a later run in that slot too.
        private void ReleaseResidues(int slot)
        {
            for (int i = 0; i < GpuCapacity; i++)
            {
                if (_drops[i].Parent == slot)
                    _drops[i].Parent = -1;
            }
        }

        private void Stamp(float fromX, float fromY, float toX, float toY, float radius, float height)
        {
            if (_stampCount >= TrailCapacity)
                return;

            _stamps[_stampCount++] = new VisorRainGpuTrail
            {
                X0 = fromX,
                Y0 = fromY,
                X1 = toX,
                Y1 = toY,
                Radius = radius,
                Height = height,
            };
        }

        private static void WriteDrop(ref VisorRainGpuDrop output, in Drop drop)
        {
            float landed = VisorRainModel.Landed(drop.Age);
            float doom = drop.Doom > 0f ? Math.Min(1f, drop.Doom / VisorRainModel.ShedDieSeconds) : 1f;
            bool running = drop.State == VisorRainDropState.Run;
            output.X = drop.X;
            output.Y = drop.Y;
            output.Radius = VisorRainModel.PoppedRadius(drop.Radius, landed) * doom;
            output.Height = VisorRainModel.Peak(drop.Radius, landed) * doom;
            output.Angle = running || drop.OnEdge ? MathF.Atan2(drop.DirY, drop.DirX) : DownAngle;
            output.Stretch = running ? 1f + VisorRainModel.StretchPerSpeed * drop.Speed
                : drop.OnEdge ? VisorRainModel.PoolStretch(drop.EdgeSeconds) : 1f;
            output.Seed = drop.Seed;
            output.Sag = running ? 0f : VisorRainModel.RestSag;
        }

        // Fills the lowest free slot with a new drop in `state`; the caller has checked that state's cap, so one is free.
        private int Allocate(VisorRainDropState state, float x, float y, float radius, float seed)
        {
            int slot = _lowestFree;
            while (_drops[slot].Alive)
                slot++;

            _lowestFree = slot + 1;
            _drops[slot] = new Drop
            {
                Alive = true,
                State = state,
                X = x,
                Y = y,
                Radius = radius,
                Seed = seed,
                Crit = VisorRainModel.CritRadius,
                PrevX = x,
                PrevY = y,
                DirY = -1f,
                NextResidue = VisorRainModel.ResidueFirstGap,
                Parent = -1,
            };
            if (state == VisorRainDropState.Run)
                _runnerCount++;
            else
                _restingCount++;
            return slot;
        }

        private void Remove(int slot)
        {
            ref Drop drop = ref _drops[slot];
            drop.Alive = false;
            if (drop.State == VisorRainDropState.Run)
            {
                _runnerCount--;
                ReleaseResidues(slot);
            }
            else
            {
                _restingCount--;
            }
            if (slot < _lowestFree)
                _lowestFree = slot;
        }

        // The edge's V at helmet U, or NoEdge where it has no piece (a negative or NaN answer, or no function).
        private static float Edge(Func<float, float> edge, float u)
        {
            if (edge == null)
                return NoEdge;

            float v = edge(u);
            return v >= 0f ? v : NoEdge;
        }

        private float NextFloat() => (float)_random.NextDouble();

        private float Range(float min, float max) => min + (max - min) * NextFloat();
    }
}
