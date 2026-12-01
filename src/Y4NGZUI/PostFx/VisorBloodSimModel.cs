using System;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R6-B): one blood event waiting in the visor blood queue, at a viewport point (u right, v up, 0..1) of the
    /// frame it was raised in. Built by <see cref="OwnHit"/> or <see cref="Splash"/>.
    /// </summary>
    internal struct VisorBloodRequest
    {
        internal float U; // viewport u, fraction of the view width from the left
        internal float V; // viewport v, fraction of the view height from the bottom
        internal bool Gore; // true: BloodVFX gore nearby; false: the local player's own hit (human red)
        internal float Strength; // own hit: 0.35..1 (VisorBloodModel.SplatStrength)
        internal float Near; // gore: VisorBloodModel.Near, 1 at arm's length to 0 at the gib range
        internal bool Gib; // gore: a gib burst
        internal bool HasAngle; // gore: it travels across the view...
        internal float Angle; // ...at this angle, radians counter-clockwise from +u; without one the sim rolls any angle
        internal float TintR; // gore: BloodVFX's tint as the caller gives it (what pure red becomes)
        internal float TintG;
        internal float TintB;
        internal float TintA; // alpha 0 or less, or NaN: the authored red
        internal float EnqueuedAt; // Time.unscaledTime when it was queued

        /// <summary>The local player's own hit of <paramref name="strength"/> (0.35..1) at (<paramref name="u"/>, <paramref name="v"/>).</summary>
        internal static VisorBloodRequest OwnHit(float u, float v, float strength, float enqueuedAt) =>
            new VisorBloodRequest
            {
                U = u,
                V = v,
                Strength = strength,
                EnqueuedAt = enqueuedAt,
            };

        /// <summary>
        /// BloodVFX gore at (<paramref name="u"/>, <paramref name="v"/>), <paramref name="near"/> as
        /// <see cref="VisorBloodModel.Near"/> gives it, a gib or not, travelling <paramref name="angle"/> across the view
        /// when <paramref name="hasAngle"/>, with BloodVFX's tint (alpha 0 or less is the authored red).
        /// </summary>
        internal static VisorBloodRequest Splash(
            float u,
            float v,
            float near,
            bool gib,
            bool hasAngle,
            float angle,
            float tintR,
            float tintG,
            float tintB,
            float tintA,
            float enqueuedAt) =>
            new VisorBloodRequest
            {
                U = u,
                V = v,
                Gore = true,
                Near = near,
                Gib = gib,
                HasAngle = hasAngle,
                Angle = angle,
                TintR = tintR,
                TintG = tintG,
                TintB = tintB,
                TintA = tintA,
                EnqueuedAt = enqueuedAt,
            };
    }

    /// <summary>
    /// #1882 (R6-B): one stamp for the paint pass, three float4s (<c>_BloodStampA</c>, <c>_BloodStampB</c>,
    /// <c>_BloodStampC</c>) in component order. Places are helmet space: x in frame heights from the left, y in frame
    /// heights from the bottom.
    /// <para>Map: A = (x, y, size, rotation), B = (kind 0, map index 0..5, strength, front), C = (mix, 0, 0, 0).</para>
    /// <para>Run: A = (x0, y0, x1, y1), B = (kind 1 moving or 2 rest, half width, thickness, bead radius),
    /// C = (mix, bead flatness, bead thickness, 0).</para>
    /// </summary>
    internal struct VisorBloodStamp
    {
        internal const int KindMap = 0; // a blood map arriving
        internal const int KindRun = 1; // a moving run: trail kept, bead live
        internal const int KindRest = 2; // a run that stops here: trail and bead kept

        internal float Ax;
        internal float Ay;
        internal float Az;
        internal float Aw;
        internal float Bx;
        internal float By;
        internal float Bz;
        internal float Bw;
        internal float Cx;
        internal float Cy;
        internal float Cz;
        internal float Cw; // unused, always 0

        /// <summary>The stamp's kind, <see cref="KindMap"/>, <see cref="KindRun"/> or <see cref="KindRest"/>.</summary>
        internal int Kind => (int)(Bx + 0.5f);

        /// <summary>A map stamp: map <paramref name="map"/> at (x, y), <paramref name="size"/> across, turned <paramref name="rotation"/>, with its front.</summary>
        internal static VisorBloodStamp ForMap(float x, float y, float size, float rotation, int map, float strength, float front, float mix) =>
            new VisorBloodStamp
            {
                Ax = x,
                Ay = y,
                Az = size,
                Aw = rotation,
                Bx = KindMap,
                By = map,
                Bz = strength,
                Bw = front,
                Cx = mix,
                Cw = 0f,
            };

        /// <summary>A run stamp from (x0, y0) to (x1, y1), <see cref="KindRun"/> or <see cref="KindRest"/>.</summary>
        internal static VisorBloodStamp ForRun(
            float x0,
            float y0,
            float x1,
            float y1,
            bool rest,
            float half,
            float thickness,
            float bead,
            float mix,
            float flatness,
            float beadThickness) =>
            new VisorBloodStamp
            {
                Ax = x0,
                Ay = y0,
                Az = x1,
                Aw = y1,
                Bx = rest ? KindRest : KindRun,
                By = half,
                Bz = thickness,
                Bw = bead,
                Cx = mix,
                Cy = flatness,
                Cz = beadThickness,
                Cw = 0f,
            };
    }

    /// <summary>#1882 (R6-B): one run of blood down the glass (pv <c>BloodRun</c>), helmet space, frame heights.</summary>
    internal struct VisorBloodRun
    {
        internal float StartX; // where it set off
        internal float StartY;
        internal float X; // its head
        internal float Y;
        internal float Mass; // blood it carries; it leaves VisorBloodSimModel.RunLoss per frame height behind
        internal float Delay; // seconds before it is due to set off
        internal float Mix; // its creature share
        internal float Seed; // its lane's noise seed: the same lane gives the same crooked path
        internal float Speed; // frame heights per second: down the glass, or along the chin edge (+ right)
        internal bool OnChin; // it has reached the chin piece's edge and creeps along it
        internal bool Started; // it holds a stamp slot
        internal bool Alive;
    }

    /// <summary>
    /// #1882 (R6-B): the visor blood simulation behind <c>VisorBloodStage</c>, pv's <c>BloodSim</c> and <c>BloodRun</c>
    /// (<c>runtime-assets/source/ui-visor/preview-visor.py:1361-1524</c>). A ring of event requests; maps waiting and
    /// arriving; runs waiting, moving (stick and slip, mass loss, a wobble), creeping along the chin edge and coming to
    /// rest; the 12-stamp cap; the merge of runs that meet; the canvas age step; the wipe. Each <see cref="Step"/> hands
    /// out at most <see cref="MaxStamps"/> stamps for the frame's paint draw. Requests arrive in viewport space and land
    /// in helmet space with the helmet offset and scale of the frame they land in. Runs move in sub-steps of at most
    /// 1/60 s, pv's step, so a run travels as far at any frame rate. Engine-free and allocation-free after construction;
    /// its <see cref="Random"/> is seeded, so the regression rows drive it deterministically.
    /// </summary>
    internal sealed class VisorBloodSimModel
    {
        /// <summary>Stamps one paint draw takes: maps arriving plus runs moving (pv:1039).</summary>
        internal const int MaxStamps = 12;

        /// <summary>Requests the ring holds; a further one drops the oldest.</summary>
        internal const int MaxQueued = 8;

        /// <summary>Maps waiting or arriving at once. A map placed while all are taken is dropped with the runs it would start.</summary>
        internal const int MaxMaps = 16;

        /// <summary>Runs alive at once. A run started while all are taken is dropped; its map still lands.</summary>
        internal const int MaxRuns = 32;

        /// <summary>Requests older than this when their frame drains them are dropped (Show Visor off, a fault, no camera).</summary>
        internal const float MaxRequestAgeSeconds = 0.5f;

        /// <summary>
        /// A gap longer than this between two reads of the stage's <c>IsActive</c> means the host stopped running the
        /// stages (Show Visor off, no camera, ImmersiveVisor, a faulted pass): what was on the glass is wiped, never
        /// frozen and shown again later.
        /// </summary>
        internal const float MaxTickGapSeconds = 1f;

        /// <summary>The longest frame the blood advances by, as the rain sim's step: a hitch never flings runs or skips the wear.</summary>
        internal const float MaxFrameSeconds = 0.1f;

        // Runs (pv:1066-1074, :1429-1436, :1365-1419). Every rule multiplies by the step's dt, so it holds at any sub-step.
        internal const float RunSpeed = 0.26f; // frame heights per second a full run reaches at full grip
        internal const float RunSpeedPower = 0.7f; // a run of mass m reaches RunSpeed x m^this (pv:1379)
        internal const float RunResponse = 2.2f; // how fast a run takes up its speed, per second
        internal const float RunLoss = 2.4f; // mass a run leaves behind per frame height travelled
        internal const float RunStop = 0.07f; // a run with less mass than this stops and leaves its bead
        internal const float HalfAtNoMass = 0.0030f; // trail half width at no mass, frame heights
        internal const float HalfAtFullMass = 0.0046f; // and at full mass
        internal const float BeadAtNoMass = 0.0062f; // bead radius at no mass, frame heights
        internal const float BeadAtFullMass = 0.0125f; // and at full mass
        internal const float Wobble = 0.010f; // how far a run strays sideways from its lane, frame heights
        internal const float WobbleRamp = 12f; // the stray grows in over 1/this frame heights of travel (pv:1382)
        internal const float GripBase = 0.30f; // grip by place on the glass: this at the stickiest... (pv:1378)
        internal const float GripSpan = 0.70f; // ...plus this at the slipperiest, along the lane's noise
        internal const float GripSeedOffset = 31f; // the grip's noise lane, apart from the wobble's (pv:1378)
        internal const float GripLaneScale = 1.7f; // and its rate along the run's height
        internal const float HalfLaneGain = 0.3f; // the trail's width varies this much either way along the lane (pv:1384)
        internal const float HalfSeedOffset = 7f; // on its own noise lane
        internal const float HalfLaneScale = 2.3f; // at this rate along the run's height
        internal const float TrailThickness = 0.3f; // a trail's thickness at no mass... (pv:1389, :1396, :1398)
        internal const float TrailThicknessPerMass = 0.3f; // ...plus this at full mass
        internal const float ChinContact = 0.4f; // a run meets the chin edge when its head is this many bead radii above it (pv:1386)
        internal const float ContactFlatPerMass = 1.6f; // where it meets the edge its bead widens to 1 + this x mass: a pool (pv:1389)
        internal const float StopBeadShare = 0.9f; // a run that stops, or is ended, keeps a bead this share of its radius (pv:1396, :1419)
        internal const float OffGlassY = -0.03f; // a run whose head falls below this has run off the view: it ends (pv:1391)
        internal const float EdgeSpeed = 0.10f; // along the chin edge, frame heights per second per unit of slope...
        internal const float EdgeSpeedGain = 3f; // ...times this and the run's mass (pv:1406)
        internal const float EdgeProbe = 0.01f; // the edge's slope is read this far either side, frame heights (pv:1401)
        internal const float EdgeLossGain = 2.5f; // along the edge a run loses RunLoss x this per frame height... (pv:1409)
        internal const float EdgeLossPerSecond = 0.05f; // ...plus this per second, soaking into the edge
        internal const float EdgeStopShare = 0.6f; // it stops on the edge below this share of RunStop (pv:1410)
        internal const float EdgeHalf = 0.0050f; // a run on the edge draws this half width... (pv:1414)
        internal const float EdgeThickness = 0.8f; // ...this thick...
        internal const float EdgeFlat = 1.5f; // ...with its bead this much wider
        internal const float EdgeRestHalf = 0.0046f; // and comes to rest at this half width (pv:1412)
        internal const float EdgeRestFlat = 1.8f; // in a pool this much wider
        internal const float MergeReach = 1.2f; // runs whose heads come this many bead radii close merge (pv:1074)
        internal const float MergedMassCap = 1.4f; // a merged run carries at most this (pv:1520)
        internal const float FirstRunMass = 1.15f; // the first run of a map carries this share of its mass... (pv:1434)
        internal const float OtherRunMassMin = 0.15f; // ...the others a share rolled between this...
        internal const float OtherRunMassMax = 0.8f; // ...and this
        internal const float RunMassCap = 1.3f; // a run sets off with at most this mass (pv:1435)
        internal const float FirstRunDelayShare = 0.3f; // the first run's delay roll is this share of the others': it sets off sooner (pv:1435)
        internal const float SeedRange = 100f; // lane seeds are rolled in 0..this (pv:1436)

        private const float SubStepSeconds = 1f / VisorBloodModel.StepsPerSecond; // pv's step: runs advance in sub-steps no longer than this
        private const float LaneScale = 14f; // lane noise: one random value every 1/this frame heights (pv:1122)
        private const float TwoPi = 2f * (float)Math.PI;

        private readonly VisorBloodRequest[] _queue = new VisorBloodRequest[MaxQueued];
        private readonly MapSlot[] _maps = new MapSlot[MaxMaps];
        private readonly VisorBloodRun[] _runs = new VisorBloodRun[MaxRuns];
        private readonly RunFrame[] _runFrames = new RunFrame[MaxRuns];
        private readonly VisorBloodStamp[] _stamps = new VisorBloodStamp[MaxStamps];
        private readonly VisorBloodMapRequest[] _event = new VisorBloodMapRequest[VisorBloodModel.MaxEventMaps];
        private readonly Random _random;
        private int _queueHead;
        private int _queueCount;
        private int _mapCount;
        private int _runCount;
        private int _stampCount;
        private float _ageCarry;
        private float _sinceStamp = VisorBloodModel.ContentSeconds;
        private bool _clearPending = true;
        private VisorBloodOptics _creature = VisorBloodColourModel.Human;

        /// <param name="seed">Seeds every roll (map choice, turns, run masses, delays and lanes); tests pass a fixed one.</param>
        internal VisorBloodSimModel(int seed)
        {
            _random = new Random(seed);
        }

        /// <summary>
        /// True when <paramref name="lastTick"/> is a real read (at or above 0; a negative value means none yet) and
        /// <paramref name="now"/> is more than <see cref="MaxTickGapSeconds"/> after it. Unscaled seconds; NaN reads as no gap.
        /// </summary>
        internal static bool IsStaleGap(float lastTick, float now) => lastTick >= 0f && now - lastTick > MaxTickGapSeconds;

        /// <summary>
        /// Active: a request queued, a map waiting or arriving, a run waiting or moving, or less than
        /// <see cref="VisorBloodModel.ContentSeconds"/> since the last stamp went to the paint pass (by then the wear has
        /// taken any blood to 0). Dormant, the stage draws nothing.
        /// </summary>
        internal bool HasContent =>
            _queueCount > 0 || _mapCount > 0 || _runCount > 0 || _sinceStamp < VisorBloodModel.ContentSeconds;

        /// <summary>Set at construction, by <see cref="Wipe"/> and when the blood goes dormant: the stage clears its canvas before its next use, then calls <see cref="AcknowledgeClear"/>.</summary>
        internal bool ClearPending => _clearPending;

        /// <summary>Requests waiting in the ring.</summary>
        internal int QueuedCount => _queueCount;

        /// <summary>Maps waiting or arriving.</summary>
        internal int MapCount => _mapCount;

        /// <summary>Runs alive (waiting, moving or on the chin edge); index them with <see cref="GetRun"/>.</summary>
        internal int RunCount => _runCount;

        /// <summary>Stamps the last <see cref="Step"/> handed out, at most <see cref="MaxStamps"/>; index them with <see cref="GetStamp"/>.</summary>
        internal int StampCount => _stampCount;

        /// <summary>The frame time the last <see cref="Step"/> advanced by: its dt, clamped to 0..<see cref="MaxFrameSeconds"/>. The paint pass's dt.</summary>
        internal float StepSeconds { get; private set; }

        /// <summary>The last step's <c>p</c> (<see cref="VisorBloodModel.StepPower"/> of <see cref="StepSeconds"/>).</summary>
        internal float StepPower { get; private set; }

        /// <summary>The canvas age the last <see cref="Step"/> handed out: a whole number of <see cref="VisorBloodModel.AgeQuantum"/>, carrying the rest to the next frame.</summary>
        internal float AgeStep { get; private set; }

        /// <summary>The optics of the latest tinted splash (human blood until one lands): <c>_BloodCreatureSigma</c> and <c>_BloodCreatureBody</c>.</summary>
        internal VisorBloodOptics Creature => _creature;

        /// <summary>Stamp <paramref name="index"/> of the last step, 0 ≤ index &lt; <see cref="StampCount"/>; a copy, no allocation.</summary>
        internal VisorBloodStamp GetStamp(int index) => _stamps[index];

        /// <summary>Run <paramref name="index"/>, 0 ≤ index &lt; <see cref="RunCount"/>; a copy, no allocation.</summary>
        internal VisorBloodRun GetRun(int index) => _runs[index];

        /// <summary>A run's bead radius at <paramref name="mass"/>: <see cref="BeadAtNoMass"/> to <see cref="BeadAtFullMass"/> at mass 1 and above.</summary>
        internal static float BeadRadius(float mass) => BeadAtNoMass + (BeadAtFullMass - BeadAtNoMass) * Math.Min(1f, mass);

        /// <summary>
        /// pv's <c>lane_noise</c> (:1120-1129): smooth noise in -1..1 along a run's lane, one value every 1/14 frame heights
        /// of <paramref name="y"/>, eased between. The same <paramref name="seed"/> and y always give the same value.
        /// </summary>
        internal static float LaneNoise(float seed, float y)
        {
            double at = (double)y * LaneScale;
            double i = Math.Floor(at);
            double t = at - i;
            t = t * t * (3.0 - 2.0 * t);
            return (float)(LaneHash(seed, i) * (1.0 - t) + LaneHash(seed, i + 1.0) * t);
        }

        /// <summary>Queues <paramref name="request"/>, dropping the oldest when the ring is full. False (nothing queued) for a NaN place, an own hit with no strength, or gore with a NaN nearness.</summary>
        internal bool Enqueue(in VisorBloodRequest request)
        {
            if (float.IsNaN(request.U) || float.IsNaN(request.V))
                return false;
            if (request.Gore ? float.IsNaN(request.Near) : !(request.Strength > 0f))
                return false;

            if (_queueCount == MaxQueued)
            {
                _queueHead = (_queueHead + 1) % MaxQueued;
                _queueCount--;
            }

            _queue[(_queueHead + _queueCount) % MaxQueued] = request;
            _queueCount++;
            return true;
        }

        /// <summary>
        /// Adds a map waiting <paramref name="delaySeconds"/> before its front sets off, at helmet-space (x, y). False when
        /// all <see cref="MaxMaps"/> slots are taken (the map is dropped).
        /// </summary>
        internal bool AddMap(int map, float x, float y, float size, float rotation, float strength, float spreadSeconds, float delaySeconds, float mix)
        {
            if (_mapCount == MaxMaps)
                return false;

            _maps[_mapCount++] = new MapSlot
            {
                Map = map,
                X = x,
                Y = y,
                Size = size,
                Rotation = rotation,
                Strength = strength,
                Spread = spreadSeconds,
                Mix = mix,
                Age = -Math.Max(0f, delaySeconds),
                Alive = true,
            };
            return true;
        }

        /// <summary>Adds a run due <paramref name="delaySeconds"/> from now at helmet-space (x, y). False when all <see cref="MaxRuns"/> slots are taken (the run is dropped).</summary>
        internal bool AddRun(float x, float y, float mass, float delaySeconds, float mix, float seed)
        {
            if (_runCount == MaxRuns)
                return false;

            _runs[_runCount++] = new VisorBloodRun
            {
                StartX = x,
                StartY = y,
                X = x,
                Y = y,
                Mass = mass,
                Delay = delaySeconds,
                Mix = mix,
                Seed = seed,
                Alive = true,
            };
            return true;
        }

        /// <summary>
        /// One frame of <paramref name="deltaTime"/> seconds (clamped to 0..<see cref="MaxFrameSeconds"/>; NaN is 0), pv's
        /// <c>BloodSim.step</c>. The queued requests land first: each one older than <see cref="MaxRequestAgeSeconds"/> at
        /// <paramref name="now"/> is dropped; the rest become their event's maps and runs at the helmet-space place of
        /// their viewport point under this frame's helmet offset and scale, with the helmet rig's sway
        /// (<paramref name="rigOffsetX"/>, <paramref name="rigOffsetY"/>, frame heights) and roll
        /// (<paramref name="rigRoll"/>, radians, counter-clockwise) taken off first, as the composite reads the canvas.
        /// Then the cap: a map arriving and a run moving keep their slots; a due map takes a free slot, or, finding none,
        /// ends the lightest moving run (whose stamp this frame is a rest stamp) and begins next frame, or waits when every
        /// slot is a map; a due run takes a free slot or waits. Moving runs advance in sub-steps of at most 1/60 s, merging
        /// after each, and each hands out one stamp spanning its motion this frame (a run that reaches the chin edge or
        /// stops ends its frame on that rest stamp). Runs on the glass slide straight down. Also hands out the age step, dt
        /// and <c>p</c>.
        /// </summary>
        internal void Step(float deltaTime, float now, float aspect, float helmetOffsetU, float helmetOffsetV, float helmetScale,
            float rigOffsetX = 0f, float rigOffsetY = 0f, float rigRoll = 0f)
        {
            float dt = deltaTime > 0f ? Math.Min(deltaTime, MaxFrameSeconds) : 0f;
            float frameAspect = aspect > 0f && !float.IsInfinity(aspect) ? aspect : 1f;
            bool hadContent = HasContent;
            StepSeconds = dt;
            StepPower = VisorBloodModel.StepPower(dt);
            AdvanceAge(dt);
            _stampCount = 0;

            Drain(now, frameAspect, helmetOffsetU, helmetOffsetV, helmetScale, rigOffsetX, rigOffsetY, rigRoll);

            int room = MaxStamps;
            for (int i = 0; i < _runCount; i++)
            {
                _runFrames[i] = default;
                if (_runs[i].Started)
                    room--;
            }

            for (int i = 0; i < _mapCount; i++)
            {
                if (_maps[i].Age > 0f)
                    room--;
            }

            for (int i = 0; i < _mapCount; i++)
            {
                ref MapSlot map = ref _maps[i];
                if (map.Age > 0f)
                {
                    Advance(ref map, dt);
                }
                else if (map.Age + dt <= 0f)
                {
                    map.Age += dt;
                }
                else if (room > 0)
                {
                    room--;
                    Advance(ref map, dt);
                }
                else
                {
                    EndLightestMovingRun();
                }
            }

            for (int i = 0; i < _mapCount; i++)
            {
                ref MapSlot map = ref _maps[i];
                if (map.Alive && map.Age > 0f)
                    _stamps[_stampCount++] = VisorBloodStamp.ForMap(map.X, map.Y, map.Size, map.Rotation, map.Map, map.Strength,
                        VisorBloodModel.Front(map.Age, map.Spread), map.Mix);
            }

            for (int i = 0; i < _runCount; i++)
            {
                ref VisorBloodRun run = ref _runs[i];
                ref RunFrame frame = ref _runFrames[i];
                if (frame.Ended)
                {
                    // pv BloodRun.finish: the run stops where it is and its bead is written into the canvas.
                    run.Alive = false;
                    SetStamp(ref frame, run.X, run.Y, run.X, run.Y, true, 0f, 0f, BeadRadius(run.Mass) * StopBeadShare, 1f);
                    continue;
                }

                if (!run.Started)
                {
                    if (run.Delay > 0f)
                    {
                        run.Delay -= dt;
                        continue;
                    }

                    if (room <= 0)
                        continue;
                    room--;
                    run.Started = true;
                }

                frame.Stepping = true;
                frame.X0 = run.X;
                frame.Y0 = run.Y;
            }

            int subSteps = Math.Max(1, (int)Math.Ceiling(dt / SubStepSeconds - 1e-4f));
            float h = dt / subSteps;
            for (int step = 0; step < subSteps; step++)
            {
                for (int i = 0; i < _runCount; i++)
                {
                    if (_runFrames[i].Stepping && !_runFrames[i].Halted && _runs[i].Alive)
                        StepRun(ref _runs[i], ref _runFrames[i], h, frameAspect);
                }

                Merge();
            }

            for (int i = 0; i < _runCount; i++)
            {
                ref RunFrame frame = ref _runFrames[i];
                if (frame.Kind == 0)
                    continue;
                _stamps[_stampCount++] = VisorBloodStamp.ForRun(frame.X0, frame.Y0, frame.X1, frame.Y1, frame.Kind == VisorBloodStamp.KindRest,
                    frame.Half, frame.Thickness, frame.Bead, _runs[i].Mix, frame.Flatness, VisorBloodModel.BeadThickness);
            }

            Compact();

            _sinceStamp = _stampCount > 0 ? 0f : Math.Min(VisorBloodModel.ContentSeconds, _sinceStamp + dt);
            if (hadContent && !HasContent)
                _clearPending = true;
        }

        /// <summary>The stage cleared its canvas.</summary>
        internal void AcknowledgeClear() => _clearPending = false;

        /// <summary>Empties the queue, the maps and the runs, ends the content, zeroes the age clock, sets the creature colour back to human blood and asks for a canvas clear.</summary>
        internal void Wipe()
        {
            _queueHead = 0;
            _queueCount = 0;
            _mapCount = 0;
            _runCount = 0;
            _stampCount = 0;
            _ageCarry = 0f;
            AgeStep = 0f;
            StepSeconds = 0f;
            StepPower = 0f;
            _sinceStamp = VisorBloodModel.ContentSeconds;
            _creature = VisorBloodColourModel.Human;
            _clearPending = true;
        }

        // Every queued request, oldest first: stale ones are dropped, the rest land.
        private void Drain(float now, float aspect, float offsetU, float offsetV, float scale, float rigX, float rigY, float rigRoll)
        {
            while (_queueCount > 0)
            {
                VisorBloodRequest request = _queue[_queueHead];
                _queueHead = (_queueHead + 1) % MaxQueued;
                _queueCount--;
                if (!(now - request.EnqueuedAt <= MaxRequestAgeSeconds))
                    continue;

                Land(in request, aspect, offsetU, offsetV, scale, rigX, rigY, rigRoll);
            }
        }

        // pv own_hit / spray: the event's maps at the request's helmet-space place, and their runs. A tinted splash sets the
        // creature colour and its blood takes it (mix 1); an own hit and an untinted splash are human red (mix 0). The
        // viewport point is first put in the helmet's rest pose (the composite's VisorRigHelmetUv): the rig's sway taken
        // off, then its roll undone about the frame centre, in frame heights.
        private void Land(in VisorBloodRequest request, float aspect, float offsetU, float offsetV, float scale, float rigX, float rigY, float rigRoll)
        {
            float dx = (request.U - 0.5f) * aspect - rigX;
            float dy = request.V - 0.5f - rigY;
            float c = (float)Math.Cos(rigRoll);
            float s = (float)Math.Sin(rigRoll);
            float x = VisorHelmetSpaceModel.HelmetCoordinate(0.5f + (c * dx + s * dy) / aspect, offsetU, scale) * aspect;
            float y = VisorHelmetSpaceModel.HelmetCoordinate(0.5f + c * dy - s * dx, offsetV, scale);
            float mix = 0f;
            int count;
            if (request.Gore)
            {
                if (VisorBloodColourModel.TryCreature(request.TintR, request.TintG, request.TintB, request.TintA, out VisorBloodOptics optics))
                {
                    _creature = optics;
                    mix = 1f;
                }

                float angle = request.HasAngle && !float.IsNaN(request.Angle) ? request.Angle : Roll() * TwoPi;
                var rolls = new VisorBloodGoreRolls
                {
                    Turn = Roll(),
                    MixedDrift = Roll(),
                    MixedTurn = Roll(),
                    FineDrift = Roll(),
                    FineTurn = Roll(),
                };
                count = VisorBloodModel.Gore(request.Gib, request.Near, angle, in rolls, _event);
            }
            else
            {
                count = VisorBloodModel.OwnHit(request.Strength, Roll(), Roll(), _event);
            }

            for (int i = 0; i < count; i++)
                PlaceMap(in _event[i], x, y, mix);
        }

        // pv add_runs: the map, then one run from each of its heaviest start points up to the event's count. The first run
        // carries the most and sets off soonest; the rest carry a rolled share and set off within the event's range.
        private void PlaceMap(in VisorBloodMapRequest request, float x, float y, float mix)
        {
            float mapX = x + request.OffsetX;
            float mapY = y + request.OffsetY;
            if (!AddMap(request.Map, mapX, mapY, request.Size, request.Rotation, request.Strength, request.SpreadSeconds, request.DelaySeconds, mix))
                return;

            int runs = Math.Min(request.Runs, VisorBloodMaps.StartCount(request.Map));
            for (int n = 0; n < runs; n++)
            {
                int index = VisorBloodMaps.StartByWeight(request.Map, n);
                VisorBloodMaps.StartPosition(request.Map, index, mapX, mapY, request.Size, request.Rotation, out float startX, out float startY, out float weight);
                float share = n == 0 ? FirstRunMass : Uniform(OtherRunMassMin, OtherRunMassMax);
                // A start point's weight (0..1) sets half its run's mass.
                float mass = Math.Min(RunMassCap, request.RunStrength * (0.5f + 0.5f * Math.Min(1f, weight)) * share);
                float delay = request.DelaySeconds + request.SpreadSeconds
                    + Uniform(request.RunDelayMin, request.RunDelayMax) * (n == 0 ? FirstRunDelayShare : 1f);
                AddRun(startX, startY, mass, delay, mix, Uniform(0f, SeedRange));
            }
        }

        // pv MapStamp.step: the map ages by dt and stays while VisorBloodModel.MapHeld.
        private static void Advance(ref MapSlot map, float dt)
        {
            float before = map.Age;
            map.Age += dt;
            map.Alive = VisorBloodModel.MapHeld(before, map.Age, map.Spread);
        }

        // A due map found no slot: the lightest run that was moving at the start of this frame and is not already ended
        // ends now (the first of equal masses). With none, the map waits.
        private void EndLightestMovingRun()
        {
            int lightest = -1;
            for (int i = 0; i < _runCount; i++)
            {
                if (!_runs[i].Started || !_runs[i].Alive || _runFrames[i].Ended)
                    continue;
                if (lightest < 0 || _runs[i].Mass < _runs[lightest].Mass)
                    lightest = i;
            }

            if (lightest >= 0)
                _runFrames[lightest].Ended = true;
        }

        // pv BloodRun.step for one sub-step of h seconds. Each pv stamp it would emit becomes this frame's stamp, from where
        // the run was at the start of the frame; a rest stamp (on reaching the chin edge, or stopping) ends its frame.
        private static void StepRun(ref VisorBloodRun run, ref RunFrame frame, float h, float aspect)
        {
            float m = Math.Min(1f, run.Mass);
            float r = BeadRadius(run.Mass);
            if (!run.OnChin)
            {
                // Stick and slip: the run holds, lets go, holds again, by where it is on the glass.
                float grip = GripBase + GripSpan * (0.5f + 0.5f * LaneNoise(run.Seed + GripSeedOffset, run.Y * GripLaneScale));
                float target = RunSpeed * (float)Math.Pow(Math.Max(0f, m), RunSpeedPower) * grip;
                run.Speed += (target - run.Speed) * Math.Min(1f, h * RunResponse);
                // Straight down (a unit step in frame heights), wobbling about the lane it set off on.
                float travel = run.Speed * h;
                run.Y -= travel;
                run.X = run.StartX + Wobble * LaneNoise(run.Seed, run.Y) * Math.Min(1f, (run.StartY - run.Y) * WobbleRamp);
                run.Mass -= travel * RunLoss;
                float half = (HalfAtNoMass + (HalfAtFullMass - HalfAtNoMass) * m)
                    * (1f + HalfLaneGain * LaneNoise(run.Seed + HalfSeedOffset, run.Y * HalfLaneScale));
                float thickness = TrailThickness + TrailThicknessPerMass * m;
                float edge = VisorGlassEdgeModel.ChinAt(run.X, aspect);
                if (run.Y - r * ChinContact <= edge)
                {
                    run.Y = edge + r * ChinContact;
                    run.OnChin = true;
                    SetStamp(ref frame, frame.X0, frame.Y0, run.X, run.Y, true, half, thickness, r, 1f + ContactFlatPerMass * m);
                    frame.Halted = true;
                    return;
                }

                if (run.Y < OffGlassY)
                {
                    run.Alive = false;
                    frame.Halted = true;
                    return;
                }

                if (run.Mass < RunStop)
                {
                    run.Alive = false;
                    SetStamp(ref frame, frame.X0, frame.Y0, run.X, run.Y, true, half, thickness, r * StopBeadShare, 1f);
                    frame.Halted = true;
                    return;
                }

                SetStamp(ref frame, frame.X0, frame.Y0, run.X, run.Y, false, half, thickness, r, 1f);
                return;
            }

            // On the chin piece: creep down along its edge and leave a line of blood on it.
            float e0 = VisorGlassEdgeModel.ChinAt(run.X - EdgeProbe, aspect);
            float e1 = VisorGlassEdgeModel.ChinAt(run.X + EdgeProbe, aspect);
            if (e0 < 0f || e1 < 0f)
            {
                run.Alive = false;
                frame.Halted = true;
                return;
            }

            float slope = (e1 - e0) / (2f * EdgeProbe);
            run.Speed += (-slope * EdgeSpeed * EdgeSpeedGain * m - run.Speed) * Math.Min(1f, h * RunResponse);
            run.X += run.Speed * h;
            run.Y = VisorGlassEdgeModel.ChinAt(run.X, aspect) + r * ChinContact;
            run.Mass -= (Math.Abs(run.Speed) * RunLoss * EdgeLossGain + EdgeLossPerSecond) * h;
            if (run.Mass < RunStop * EdgeStopShare || run.Y < 0f)
            {
                run.Alive = false;
                SetStamp(ref frame, frame.X0, frame.Y0, run.X, run.Y, true, EdgeRestHalf, EdgeThickness, r, EdgeRestFlat);
                frame.Halted = true;
                return;
            }

            SetStamp(ref frame, frame.X0, frame.Y0, run.X, run.Y, false, EdgeHalf, EdgeThickness, r, EdgeFlat);
        }

        // pv's merge (:1514-1523), after every sub-step: a run whose head comes within MergeReach bead radii of another's
        // (both due, both on the glass or both on the chin edge) is taken up by the lower one. Only runs still alive count,
        // so a run ended or taken up earlier in this step is skipped.
        private void Merge()
        {
            for (int i = 0; i < _runCount; i++)
            {
                for (int j = i + 1; j < _runCount; j++)
                {
                    ref VisorBloodRun a = ref _runs[i];
                    ref VisorBloodRun b = ref _runs[j];
                    if (!a.Alive || !b.Alive || a.Delay > 0f || b.Delay > 0f || a.OnChin != b.OnChin)
                        continue;

                    float dx = a.X - b.X;
                    float dy = a.Y - b.Y;
                    float reach = MergeReach * Math.Max(BeadRadius(a.Mass), BeadRadius(b.Mass));
                    if (dx * dx + dy * dy >= reach * reach)
                        continue;

                    if (a.Y < b.Y)
                        TakeUp(ref a, ref b);
                    else
                        TakeUp(ref b, ref a);
                }
            }
        }

        private static void TakeUp(ref VisorBloodRun lead, ref VisorBloodRun tail)
        {
            lead.Mass = Math.Min(MergedMassCap, lead.Mass + tail.Mass);
            if (lead.Mix != tail.Mix)
                lead.Mix = (lead.Mix + tail.Mix) * 0.5f;
            tail.Alive = false;
        }

        private static void SetStamp(ref RunFrame frame, float x0, float y0, float x1, float y1, bool rest, float half, float thickness, float bead, float flatness)
        {
            frame.Kind = rest ? VisorBloodStamp.KindRest : VisorBloodStamp.KindRun;
            frame.X0 = x0;
            frame.Y0 = y0;
            frame.X1 = x1;
            frame.Y1 = y1;
            frame.Half = half;
            frame.Thickness = thickness;
            frame.Bead = bead;
            frame.Flatness = flatness;
        }

        // Drops the maps that finished and the runs that ended; both lists stay in order.
        private void Compact()
        {
            int kept = 0;
            for (int i = 0; i < _mapCount; i++)
            {
                if (!_maps[i].Alive)
                    continue;
                if (kept != i)
                    _maps[kept] = _maps[i];
                kept++;
            }

            _mapCount = kept;
            kept = 0;
            for (int i = 0; i < _runCount; i++)
            {
                if (!_runs[i].Alive)
                    continue;
                if (kept != i)
                    _runs[kept] = _runs[i];
                kept++;
            }

            _runCount = kept;
        }

        // Carries the frame time and hands out whole AgeQuanta, so the canvas age is exact at any frame rate.
        private void AdvanceAge(float dt)
        {
            _ageCarry += dt;
            AgeStep = (float)Math.Floor(_ageCarry / VisorBloodModel.AgeQuantum) * VisorBloodModel.AgeQuantum;
            _ageCarry -= AgeStep;
        }

        private float Roll() => (float)_random.NextDouble();

        private float Uniform(float min, float max) => min + (max - min) * Roll();

        // pv lane_noise's h(k): a hash of the seed and the cell to -1..1 (Python's % 1.0 is the fraction, also for negatives).
        private static double LaneHash(float seed, double cell)
        {
            double value = Math.Sin(seed * 12.9898 + cell * 78.233) * 43758.5453;
            return (value - Math.Floor(value)) * 2.0 - 1.0;
        }

        // One map: waiting while Age is 0 or below, arriving above.
        private struct MapSlot
        {
            internal int Map;
            internal float X;
            internal float Y;
            internal float Size;
            internal float Rotation;
            internal float Strength;
            internal float Spread;
            internal float Mix;
            internal float Age;
            internal bool Alive;
        }

        // One run's part of this frame: whether it steps, its stamp so far (kind 0 is none) and whether it stopped stepping.
        private struct RunFrame
        {
            internal bool Ended; // ended this frame to free its slot for a due map
            internal bool Stepping;
            internal bool Halted;
            internal int Kind;
            internal float X0;
            internal float Y0;
            internal float X1;
            internal float Y1;
            internal float Half;
            internal float Thickness;
            internal float Bead;
            internal float Flatness;
        }
    }
}
