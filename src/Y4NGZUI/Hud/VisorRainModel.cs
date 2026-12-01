using System;

namespace Y4NGZUI
{
    /// <summary>Why the visor rain does or does not land; see <see cref="VisorRainModel.Gate"/> for the priority.</summary>
    internal enum VisorRainGateReason
    {
        Raining = 0,
        RowOff = 1,
        Dead = 2,
        NotControlled = 3,
        Indoors = 4,
        NoRainWeather = 5,
        Covered = 6,
    }

    /// <summary>
    /// R6-R (#1882): one weather's rain on the visor (the mock's <c>RAIN_LIGHT</c> and <c>RAIN_STORM</c>). Light is
    /// Rainy and Flooded, Storm is Stormy (<see cref="VisorRainModel.IsStormWeather"/>).
    /// </summary>
    internal readonly struct VisorRainWeather
    {
        internal readonly float DropsPerSecond; // landings per second looking level; scaled by look weight / LookWeightFloor
        internal readonly float WindTilt;       // radians the run direction is turned from gravity
        internal readonly float WindGust;       // radians the gust swings around the tilt at most
        internal readonly float Wetness;        // wetness the glass reaches looking up
        internal readonly float WetRise;        // wetness gained (and dryness lost) per second while drops land
        internal readonly float BrowGap;        // mean seconds between tries to form a brow bead (exponential gaps)
        internal readonly float Size;           // landing radius factor
        internal readonly float TopSpeed;       // fastest run while drops land, frame heights per second
        internal readonly float Streak;         // streak length factor of a landing drop; 0 makes no streaks

        internal VisorRainWeather(float dropsPerSecond, float windTilt, float windGust, float wetness, float wetRise,
            float browGap, float size, float topSpeed, float streak)
        {
            DropsPerSecond = dropsPerSecond;
            WindTilt = windTilt;
            WindGust = windGust;
            Wetness = wetness;
            WetRise = wetRise;
            BrowGap = browGap;
            Size = size;
            TopSpeed = topSpeed;
            Streak = streak;
        }
    }

    /// <summary>
    /// #1789 (S3, W4-D; W5-R; R6-F, R6-R #1882): the engine-free rules of the visor rain: when it rains on the visor
    /// (the gate), the two weathers, how large a landing drop is, when a drop runs and how (stick and slip, stray), how
    /// two drops merge, how the glass wets and dries, what a sprint start sheds and what a fog condensation bead is.
    /// The values follow the approved mock (<c>runtime-assets/source/ui-visor/preview-visor.py</c>, v4 rain) and drive
    /// <see cref="VisorRainSimModel"/>, the simulation behind the rain stage of the visor post-process. Positions are
    /// in helmet UV (0..1, y up); sizes, speeds and distances are in frame-height units (a U delta times the aspect),
    /// so 0.024 is 12.5 px at 520 p. Linked into the regression rows and copied into a Unity Editor folder, so no
    /// Unity and C# 9 here.
    /// </summary>
    internal static class VisorRainModel
    {
        // Weather
        internal const int RainyEffectIndex = 1; // vanilla LevelWeatherType.cs:5-6 maps Rainy to this effect index
        internal const int StormyEffectIndex = 2; // and Stormy to this one
        internal const int FloodedWeather = 4; // vanilla LevelWeatherType.Flooded; the reference mod treats it as rain
        // Weather mods such as WeatherRegistry drive their own effects, so the vanilla effect flags can stay false;
        // insideLighting already handles indoors.
        internal const int RainyWeather = 1; // vanilla LevelWeatherType.Rainy
        internal const int StormyWeather = 2; // vanilla LevelWeatherType.Stormy

        // Gate
        internal const float CoverProbeInterval = 0.75f; // seconds between the upward cover linecasts
        internal const float CoverProbeDistance = 100f; // metres of the upward cover linecast
        internal const float MaxVisorGapSqr = 1f; // squared metres between the helmet and the eye beyond which the visor counts as moved away (v1's rule)

        // Landing
        internal const float LookWeightFloor = 0.35f; // share of the landing rate kept while looking level or down
        internal const float LandingRampPerSecond = 2f; // landing intensity gained per second once drops may land (it drops to 0 at once when they may not)
        internal const float MaxLandingCarry = 8f; // rain landings owed at most after a hitch, so at most this many land (and streak) in one step
        internal const float MaxSpawnCarry = 3f; // fog beads owed at most after a hitch (fractional carry cap)
        internal const float MaxStepSeconds = 0.1f; // longest simulation step; a hitch does not fling the drops

        // The two weathers: landings, wind tilt and gust, wetness looking up and its rise, brow gap, size, top run speed, streak
        internal static readonly VisorRainWeather Light = new VisorRainWeather(8f, 0.04f, 0.03f, 0.65f, 0.10f, 0.25f, 1f, 0.85f, 0f);
        internal static readonly VisorRainWeather Storm = new VisorRainWeather(14f, 0.30f, 0.12f, 1f, 0.25f, 0.15f, 1.25f, 1.25f, 1f);
        internal const double WindFrequency = 0.9; // radians per second of the gust's first sine
        internal const double GustFrequency = 0.37; // radians per second of the gust's second sine
        internal const double GustPhase = 1.0; // radians the second sine starts at

        // Wetness and drying (the fine-bead layer)
        internal const float WetLevelShare = 0.6f; // the wetness target's share of the weather's wetness, before the look adds to it
        internal const float WetLookGain = 0.2f; // added to that share per look weight / LookWeightFloor (0.8 looking level, capped at 1)
        internal const float WetFallPerSecond = 0.02f; // wetness lost per second while it is above its target
        internal const float DrySeconds = 8f; // seconds from the last landing to dry glass; dryness rises 1 / DrySeconds per second

        // Drops
        internal const float DropMinRadius = 0.0075f; // smallest landing radius, frame heights
        internal const float DropMaxRadius = 0.024f; // largest landing radius, before the weather's size factor
        internal const float DropRadiusShape = 2.6f; // power law of the landing radius: many small drops, few large
        internal const float DropGoneRadius = 0.0045f; // a drop that evaporates below this radius is gone
        internal const float MergedRadiusCap = 0.034f; // no drop grows past this radius by merging
        internal const float CritRadius = 0.0175f; // a drop past this radius cannot hold on (x CritMinScale..CritMaxScale per drop)
        internal const float CritMinScale = 0.9f;
        internal const float CritMaxScale = 1.2f;
        internal const float NeverRuns = 1f; // the Crit of residue, a stopped run and a drop on the chin edge: no drop reaches it
        internal const float MinHoldSeconds = 0.2f; // shortest hold of a drop past its Crit before it runs
        internal const float MaxHoldSeconds = 1.2f; // longest hold
        internal const float EvaporationWet = 0.0004f; // radius a resting drop loses per second while drops land
        internal const float EvaporationDry = 0.0035f; // radius a resting or hanging drop loses per second while none land
        internal const float LandSeconds = 0.09f; // a landing drop is wider and flatter for this long
        internal const float LandSpread = 0.5f; // how much wider a drop is the moment it lands
        internal const float LandingRepopAge = LandSeconds * 0.5f; // a drop a landing merges into pops again from this age
        internal const float MergeReach = 0.85f; // two drops touch closer than this share of their summed radii
        internal const float SeedRange = 100f; // a drop's seed is drawn once in 0..SeedRange

        // Run
        internal const float RunMinSpeed = 0.10f; // a run starts at, and never aims below, this speed (frame heights per second)
        internal const float RunBaseSpeed = 0.20f; // target speed of a run of radius RunBaseRadius
        internal const float RunBaseRadius = 0.012f;
        internal const float RunSpeedPerRadius = 22f; // target speed gained per frame height of radius
        internal const float RunResponse = 5f; // per second: how fast the speed moves to its target
        internal const float GripFloor = 0.35f; // least grip of stick and slip; the lane noise adds up to 1 - GripFloor
        internal const float GripLane = 0.65f; // lane noise distance per frame height run, for the grip
        internal const float RunStray = 0.25f; // sideways speed as a share of the run's speed, at most
        internal const float StrayLane = 0.5f; // lane noise distance per frame height run, for the stray
        internal const float StraySeed = 5f; // the stray reads the lane noise at the run's seed plus this
        internal const float LaneSteps = 14f; // lattice points of the lane noise per unit of lane distance
        internal const float RunThinning = 0.012f; // radius a run leaves behind per frame height travelled
        internal const float RunStopRadius = 0.0105f; // a run thinner than this stops and rests for good
        internal const float ViewMargin = 0.05f; // a run this far (frame heights) past the bottom or a side has left the view

        // Residue
        internal const float ResidueFirstGap = 0.03f; // frame heights a drop runs before its first residue chance
        internal const float ResidueMinGap = 0.020f; // shortest run between residue chances, frame heights
        internal const float ResidueMaxGap = 0.050f; // longest run between residue chances
        internal const float ResidueChance = 0.6f; // chance a residue chance leaves a droplet
        internal const float ResidueMinRadius = 0.0055f;
        internal const float ResidueMaxRadius = 0.0085f;
        internal const float ResidueSpread = 0.3f; // a residue sits at most this share of the run's radius to either side of its lane
        // The mock steps at 30 Hz (CLIP_FPS), and a run takes back a residue it has not cleared two steps later: the
        // residue sits where the run was before the step that made it, and two steps on it is still in the run's reach
        // unless the run moves faster than this. Testing against it keeps the residue count the same at any frame rate.
        internal const float ResidueClearSeconds = 2f / 30f;

        // Trail and streaks
        internal const float TrailShare = 0.55f; // a stamp's half width, share of the run's (or landing drop's) radius
        internal const float TrailStampHeight = 0.42f; // height of a run's trail stamp
        internal const float TrailDecaySeconds = 1.2f; // time constant of the trail's decay
        internal const float LevelsInBlack = 0.10f; // the levels pass shows no water at or below this height; the one source (VisorRainLookModel.LevelsInBlack is this)
        // Below this relative trail level (1 after any stamp) no trail can be above the levels in-black, so the stage may go dormant.
        internal const float TrailVisibleFloor = LevelsInBlack / TrailStampHeight;
        internal const float StreakMinLength = 0.02f; // a storm landing streaks this far along the wind at least, frame heights
        internal const float StreakMaxLength = 0.06f;
        internal const float StreakHeight = 0.16f; // height of a streak stamp
        internal const float StreakMinRadius = 0.009f; // only landing drops larger than this streak

        // Edges (the brow's lower edge and the chin piece's upper edge as the player sees them, given to the simulation from
        // outside)
        internal const float BrowFirstSeconds = 1f; // seconds of landing before the brow first tries a bead
        internal const float BrowMinU = 0.12f; // the brow's own beads form between these helmet U
        internal const float BrowMaxU = 0.88f;
        internal const float BrowSpacing = 0.09f; // frame heights along the brow within which a hanging bead takes the water
        internal const float BrowCatch = 0.02f; // a drop landing this far under the brow's edge, or on the brow, runs to it
        internal const float HangMinStartRadius = 0.008f; // a bead the brow's own water forms starts at a radius between these
        internal const float HangMaxStartRadius = 0.011f;
        internal const float HangSit = 0.8f; // a brow bead hangs this share of its radius under the edge: its top tucks just under the brow
        internal const float HangGrowth = 0.0003f; // radius a brow bead gains per second while drops land
        internal const float HangMinLetGo = 0.012f; // a brow bead lets go at a radius between these
        internal const float HangMaxLetGo = 0.015f;
        internal const float ChinSit = 0.75f; // a drop on the chin edge sits this share of its radius above it: most of it shows over the chin
        internal const float ChinCatch = 0.1f; // a drop landing this far above the chin piece's edge runs down onto it
        internal const float ChinSpreadSeconds = 3f; // seconds a pool on the chin edge takes to spread to its full length
        internal const float ChinSpreadStretch = 6f; // a full pool is drawn out this many radii back along the edge
        internal const float ChinDrainAfter = 20f; // seconds a pool sits on the chin edge before it drains
        internal const float ChinDrainRate = 0.003f; // radius a draining pool loses per second
        internal const float EdgeSlideRadius = 0.024f; // a drop on the chin edge larger than this slides along it
        internal const float EdgeSlideSpeed = 0.12f; // frame heights per second it slides toward the lower side
        internal const float EdgeProbe = 0.01f; // frame heights to either side where it reads the edge's slope

        // GPU drop
        internal const float PeakRadius = 0.028f; // a drop this large is a full-height dome; smaller ones are lower
        // A smaller drop's peak is (radius / PeakRadius)^PeakShape: small drops are rounder, so after the blur and the levels
        // even the smallest landing drop is steep enough at its edge for the ring and the rim light.
        internal const float PeakShape = 0.3f;
        internal const float StretchPerSpeed = 1.4f; // a run is drawn out behind by this per unit of speed
        internal const float RestSag = 0.07f; // the fuller lower half of a drop that does not run

        // Shed
        internal const float ShedMinRadius = 0.0105f; // a sprint start dooms resting and hanging drops smaller than this (the size a run stops at)
        internal const float ShedDieSeconds = 0.3f; // seconds a doomed drop has left
        internal const float ShedSpeed = 0.685f; // run speed a sprint start adds to every other drop
        internal const float ShedJitter = 0.02f; // largest random horizontal nudge a sprint start gives each drop it does not doom, frame heights
        internal const float ShedCooldown = 1.5f; // seconds after a shed before a sprint start sheds again
        internal const float ShedKick = 0.006f; // glass kick on a shed: every drop shifts this far along gravity, frame-width fraction
        internal const float ShedMoveInputSqr = 0.01f; // squared move input above which sprinting counts as moving

        // Fog beads (R6-F, #1882): condensation the fog stage asks for while no rain lands
        internal const float FogBeadMinRadius = 0.01f; // smallest condensation bead radius, frame heights
        internal const float FogBeadMaxRadius = 0.018f; // largest condensation bead radius, frame heights
        internal const float FogBeadEvaporation = 0.0009f; // radius a resting drop loses per second while the fog condenses
        internal const int FogBeadSpawnTries = 8; // spots a forming bead tries against the fog's spawn weight before it is given up

        /// <summary>The sprint-start detector's memory: the previous frame's moving sprint and the shed cooldown left.</summary>
        internal struct ShedState
        {
            internal bool WasSprinting;
            internal float Cooldown;
        }

        /// <summary>
        /// True when the level's weather puts rain on the visor: the rainy or stormy effect flag is enabled, or the level
        /// weather is Rainy (<see cref="RainyWeather"/>), Stormy (<see cref="StormyWeather"/>) or Flooded (<see cref="FloodedWeather"/>).
        /// </summary>
        internal static bool IsRainWeather(bool rainyEffectEnabled, bool stormyEffectEnabled, int currentLevelWeather) =>
            rainyEffectEnabled || stormyEffectEnabled || currentLevelWeather == RainyWeather
            || currentLevelWeather == StormyWeather || currentLevelWeather == FloodedWeather;

        /// <summary>The stormy effect flag is on, or the level weather is Stormy (weather mods leave the vanilla flag false).</summary>
        internal static bool IsStormWeather(bool stormyEffectEnabled, int currentLevelWeather) =>
            stormyEffectEnabled || currentLevelWeather == StormyWeather;

        /// <summary>
        /// The visor rain gate: the first failing condition in the order row off, dead, not controlled, indoors, no rain
        /// weather, covered; <see cref="VisorRainGateReason.Raining"/> when none fails.
        /// </summary>
        internal static VisorRainGateReason Gate(bool rowOn, bool alive, bool controlled, bool insideLighting,
            bool rainWeather, bool covered)
        {
            if (!rowOn)
                return VisorRainGateReason.RowOff;
            if (!alive)
                return VisorRainGateReason.Dead;
            if (!controlled)
                return VisorRainGateReason.NotControlled;
            if (insideLighting)
                return VisorRainGateReason.Indoors;
            if (!rainWeather)
                return VisorRainGateReason.NoRainWeather;
            if (covered)
                return VisorRainGateReason.Covered;

            return VisorRainGateReason.Raining;
        }

        /// <summary>True when drops may land under <paramref name="reason"/>: only while it is raining on the visor.</summary>
        internal static bool Lands(VisorRainGateReason reason) => reason == VisorRainGateReason.Raining;

        /// <summary>
        /// True when the glass is cleared at once with no drying: the row is off, the player is dead or the player is not
        /// controlled. Indoors, no rain weather and covered let the drops dry off instead.
        /// </summary>
        internal static bool ClearsAtOnce(VisorRainGateReason reason) =>
            reason == VisorRainGateReason.RowOff || reason == VisorRainGateReason.Dead
            || reason == VisorRainGateReason.NotControlled;

        /// <summary>
        /// R6-F (#1882): the gate reason once the fog's beads are counted. With <paramref name="fogBeads"/>,
        /// <see cref="VisorRainGateReason.RowOff"/> reads as <see cref="VisorRainGateReason.NoRainWeather"/>, so the stage
        /// runs for the beads and dries normally; every other reason is unchanged.
        /// </summary>
        internal static VisorRainGateReason WithFogBeads(VisorRainGateReason reason, bool fogBeads) =>
            fogBeads && reason == VisorRainGateReason.RowOff ? VisorRainGateReason.NoRainWeather : reason;

        /// <summary>
        /// True while the first-person visor is shown: its helmet renderer is enabled (owners that hide the visor clear
        /// <c>enabled</c>) and the helmet sits less than 1 m from the eye (<see cref="MaxVisorGapSqr"/>; vanilla parks it
        /// away on death, a monitor focus moves the camera). NaN counts as moved away.
        /// </summary>
        internal static bool VisorShown(bool helmetRendererEnabled, float helmetEyeGapSqr) =>
            helmetRendererEnabled && helmetEyeGapSqr < MaxVisorGapSqr;

        /// <summary>The share of the landing rate at <paramref name="angleFromUpDegrees"/> from straight up: 1 looking up, easing down to <see cref="LookWeightFloor"/> at 90 degrees and beyond; NaN gives the floor.</summary>
        internal static float LookWeight(float angleFromUpDegrees)
        {
            if (float.IsNaN(angleFromUpDegrees) || angleFromUpDegrees >= 90f)
                return LookWeightFloor;
            if (angleFromUpDegrees <= 0f)
                return 1f;

            float t = angleFromUpDegrees / 90f;
            float s = t * t * (3f - 2f * t);
            return 1f - (1f - LookWeightFloor) * s;
        }

        /// <summary>The weather table row: <see cref="Storm"/> or <see cref="Light"/>.</summary>
        internal static VisorRainWeather Weather(bool stormy) => stormy ? Storm : Light;

        /// <summary>
        /// Drops landing per second: the weather's rate x <paramref name="lookWeight"/> / <see cref="LookWeightFloor"/>,
        /// so looking level lands the table's rate. The look weight clamps to [0, 1]; NaN lands none.
        /// </summary>
        internal static float DropsPerSecond(float lookWeight, bool stormy) =>
            Weather(stormy).DropsPerSecond * (Clamp01(lookWeight) / LookWeightFloor);

        /// <summary>
        /// The wetness the glass moves to while drops land: the weather's wetness x min(1, <see cref="WetLevelShare"/> +
        /// <see cref="WetLookGain"/> x look / floor). Light rain 0.52 looking level and 0.65 looking up, a storm 0.80 and 1.00.
        /// </summary>
        internal static float WetTarget(float lookWeight, bool stormy) =>
            Weather(stormy).Wetness * Math.Min(1f, WetLevelShare + WetLookGain * (Clamp01(lookWeight) / LookWeightFloor));

        /// <summary>The wind angle at <paramref name="time"/> seconds: tilt + gust x sin(0.9 t) x sin(0.37 t + 1), radians.</summary>
        internal static float WindAngle(double time, bool stormy)
        {
            VisorRainWeather weather = Weather(stormy);
            double gust = Math.Sin(time * WindFrequency) * Math.Sin(time * GustFrequency + GustPhase);
            return weather.WindTilt + weather.WindGust * (float)gust;
        }

        /// <summary>
        /// The radius of a landing drop for a uniform draw <paramref name="u"/> in [0, 1): min(<see cref="DropMaxRadius"/>,
        /// <see cref="DropMinRadius"/> x (1 - u)^(-1 / <see cref="DropRadiusShape"/>)) x the weather's size. NaN reads as 0.
        /// </summary>
        internal static float LandingRadius(float u, bool stormy)
        {
            double share = 1.0 - Clamp01(u);
            float radius = share > 0.0
                ? (float)(DropMinRadius * Math.Pow(share, -1.0 / DropRadiusShape))
                : DropMaxRadius;
            return (radius < DropMaxRadius ? radius : DropMaxRadius) * Weather(stormy).Size;
        }

        /// <summary>
        /// Smooth 1D noise along a run's lane, in [-1, 1): the same seed and distance give the same value, so a lane gives
        /// the same crooked path. The hash's fractional part is <c>x - floor(x)</c>, never negative (the mock's <c>% 1.0</c>).
        /// </summary>
        internal static float LaneNoise(float seed, float along)
        {
            double y = along * (double)LaneSteps;
            double i = Math.Floor(y);
            double t = y - i;
            t = t * t * (3.0 - 2.0 * t);
            return (float)(LaneHash(seed, i) * (1.0 - t) + LaneHash(seed, i + 1.0) * t);
        }

        /// <summary>A run's stick and slip at <paramref name="gone"/> frame heights run: <see cref="GripFloor"/>..1.</summary>
        internal static float Grip(float seed, float gone) =>
            GripFloor + (1f - GripFloor) * (0.5f + 0.5f * LaneNoise(seed, gone * GripLane));

        /// <summary>A run's sideways speed as a share of its speed, in ±<see cref="RunStray"/>.</summary>
        internal static float Stray(float seed, float gone) =>
            RunStray * LaneNoise(seed + StraySeed, gone * StrayLane);

        /// <summary>
        /// The speed a run of <paramref name="radius"/> moves to: min(<paramref name="topSpeed"/>, max(<see cref="RunMinSpeed"/>,
        /// <see cref="RunBaseSpeed"/> + <see cref="RunSpeedPerRadius"/> x (radius - <see cref="RunBaseRadius"/>))) x grip.
        /// </summary>
        internal static float RunTargetSpeed(float radius, float topSpeed, float grip) =>
            Math.Min(topSpeed, Math.Max(RunMinSpeed, RunBaseSpeed + RunSpeedPerRadius * (radius - RunBaseRadius))) * grip;

        /// <summary>
        /// True when two drops whose centres are (<paramref name="du"/>, <paramref name="dv"/>) frame heights apart touch:
        /// closer than <see cref="MergeReach"/> of their summed radii. NaN never touches.
        /// </summary>
        internal static bool Touches(float du, float dv, float r1, float r2)
        {
            float reach = (r1 + r2) * MergeReach;
            if (!(reach > 0f))
                return false;

            return du * du + dv * dv < reach * reach;
        }

        /// <summary>The radius holding both drops' volume, cbrt(r1³ + r2³), capped at <see cref="MergedRadiusCap"/>; a NaN or negative radius counts as none.</summary>
        internal static float MergedRadius(float r1, float r2)
        {
            double a = NonNegative(r1);
            double b = NonNegative(r2);
            float merged = (float)Math.Cbrt(a * a * a + b * b * b);
            return merged < MergedRadiusCap ? merged : MergedRadiusCap;
        }

        /// <summary>
        /// True when a run at <paramref name="speed"/> clears a residue of <paramref name="residueRadius"/> it leaves at
        /// <paramref name="runRadius"/>: in <see cref="ResidueClearSeconds"/> it moves at least <see cref="MergeReach"/>
        /// of their summed radii, so the mock's run would not take it back. NaN never clears.
        /// </summary>
        internal static bool ResidueClears(float speed, float runRadius, float residueRadius) =>
            speed * ResidueClearSeconds >= MergeReach * (runRadius + residueRadius);

        /// <summary>How far a drop has landed, 0..1: its age over <see cref="LandSeconds"/>.</summary>
        internal static float Landed(float age) => Clamp01(age / LandSeconds);

        /// <summary>The drawn radius of a drop <paramref name="landed"/> 0..1: wider by <see cref="LandSpread"/> the moment it lands.</summary>
        internal static float PoppedRadius(float radius, float landed) => radius * (1f + LandSpread * (1f - landed));

        /// <summary>A drop's dome peak: saturate(radius / <see cref="PeakRadius"/>)^<see cref="PeakShape"/> x (0.5 + 0.5 x landed).</summary>
        internal static float Peak(float radius, float landed) => MathF.Pow(Clamp01(radius / PeakRadius), PeakShape) * (0.5f + 0.5f * landed);

        /// <summary>
        /// How far a pool on the chin edge is drawn out back along it after <paramref name="seconds"/> there: round (1),
        /// spreading evenly to <see cref="ChinSpreadStretch"/> over <see cref="ChinSpreadSeconds"/>.
        /// </summary>
        internal static float PoolStretch(float seconds) => 1f + (ChinSpreadStretch - 1f) * Clamp01(seconds / ChinSpreadSeconds);

        /// <summary>
        /// Steps the sprint-start detector. True on the frame the player starts sprinting while moving (the rising edge
        /// of sprinting with a move input above <see cref="ShedMoveInputSqr"/>), unless a shed happened less than
        /// <see cref="ShedCooldown"/> seconds ago; a start inside the cooldown is dropped, not queued. A non-positive or
        /// NaN step leaves the cooldown as it is.
        /// </summary>
        internal static bool StepShed(ref ShedState state, bool sprinting, float moveInputSqrMagnitude, float deltaTime)
        {
            if (deltaTime > 0f)
                state.Cooldown = state.Cooldown > deltaTime ? state.Cooldown - deltaTime : 0f;

            bool moving = sprinting && moveInputSqrMagnitude > ShedMoveInputSqr;
            bool started = moving && !state.WasSprinting;
            state.WasSprinting = moving;
            if (!started || state.Cooldown > 0f)
                return false;

            state.Cooldown = ShedCooldown;
            return true;
        }

        /// <summary>True when a shed dooms a resting or hanging drop of <paramref name="radius"/>: smaller than <see cref="ShedMinRadius"/>, or NaN.</summary>
        internal static bool ShedDooms(float radius) => !(radius >= ShedMinRadius);

        // The lane noise's hash at lattice point k, in [-1, 1).
        private static double LaneHash(float seed, double k)
        {
            double value = Math.Sin(seed * 12.9898 + k * 78.233) * 43758.5453;
            return (value - Math.Floor(value)) * 2.0 - 1.0;
        }

        private static float NonNegative(float value) => value > 0f ? value : 0f;

        private static float Clamp01(float value)
        {
            if (!(value > 0f))
                return 0f;
            return value > 1f ? 1f : value;
        }
    }
}
