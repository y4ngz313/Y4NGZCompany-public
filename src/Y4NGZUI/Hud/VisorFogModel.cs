using System;

namespace Y4NGZUI
{
    /// <summary>
    /// #1789 (W5-F), #1882 (R6-F, R6-C): the rules of the post-process visor fog stage as plain float math, engine-free so
    /// the regression rows run them: the haze target from steam and Foggy weather (the effect flag or the level
    /// weather), its asymmetric rise and fall, the static noise layers and the slow thickness change in place, the
    /// fog's opacity and blur for a front amount (<see cref="VisorFogFrontModel"/>) scaled by Fog Strength, thicker,
    /// more blurred and shaded toward the helmet rim, the droplet grain's scatter, the long-exposure frost that melts
    /// faster in the rain stage's own rain and the front its crystals grow to (the melt look is <see cref="VisorFrostMelt"/>),
    /// the breath envelope and phase while the player stands still indoors, the colour and glow constants and the
    /// stage's activity test. Inputs are sanitised: NaN reads as 0 unless stated, infinities clamp, and a non-positive,
    /// NaN or infinite step changes nothing.
    /// </summary>
    internal static class VisorFogModel
    {
        // Sources
        internal const int FoggyEffectIndex = 3; // vanilla LevelWeatherType maps Foggy = 3 to this effect index
        internal const int FoggyWeather = 3; // vanilla LevelWeatherType.Foggy; weather mods can leave the vanilla effect flag false
        internal const float SteamRange = 10f; // vanilla SteamValveHazard.cs:83 measures player-to-valveAudio distance within 10 m
        internal const float FoggyIntensity = 0.4f; // haze intensity outdoors on a Foggy moon

        // Haze response (asymmetric: fog billows in fast and clears slowly)
        internal const float FogInSeconds = 2.5f; // seconds for the haze to rise from 0 to 1
        internal const float FogOutSeconds = 12f; // seconds for the haze to fall from 1 to 0 in open air
        internal const float ShipClearMultiplier = 2f; // fall-rate multiplier while in the ship room: the glass clears in warm air
        internal const float SprintClearMultiplier = 0.6f; // fall-rate multiplier while sprinting: hard breathing keeps the glass fogged

        // Noise layers (static grain in helmet space, no drift; tiling in tiles per frame height)
        internal const float NoiseHiTiling = 1.75f; // fine noise layer: tiles per frame height
        internal const float NoiseMidTiling = 1.0f; // middle noise layer: tiles per frame height
        internal const float NoiseLoTiling = 0.5f; // coarse noise layer: tiles per frame height
        internal const float NoiseHiWeight = 0.25f; // fine noise layer's share of the blended noise
        internal const float NoiseMidWeight = 0.35f; // middle noise layer's share of the blended noise
        internal const float NoiseLoWeight = 0.40f; // coarse noise layer's share of the blended noise
        internal const float NoiseDepth = 0.25f; // how much the blended noise thins the fog at its darkest (0 = flat fog)
        internal const float NoiseContrast = 2f; // steepness of the noise around its midpoint before it thins the fog

        // Thickness (the fog thins and thickens slowly in place)
        internal const float ThicknessPeriodSeconds = 9f; // seconds per thickness cycle
        internal const float ThicknessDepth = 0.12f; // the most the fog thins, as a share of its amount

        // Droplet grain scatter (condensation normal)
        internal const float CondensationTiling = 3.6f; // condensation normal tiles per frame height (about six across an 860 x 520 frame)
        internal const float ScatterStrength = 0.004f; // scene read offset at full cover and unit grain, in frame heights

        // Opacity and blur (the blur reads the cover before the grain and the thickness change thin it)
        internal const float MaxOpacity = 0.92f; // the most the fog covers the view at full amount, clear noise and strength 1
        internal const float FrostedDensity = 0.12f; // blur cover where the view starts to move from sharp to the near (half) blur
        internal const float FrostedDensityFull = 0.60f; // blur cover where the near blur is full and the wide (quarter) blur starts
        internal const float WideBlurFull = 0.95f; // blur cover where the wide (quarter) blur is full

        // Toward the rim (rimNear: 1 at the helmet or the glass edge, 0 toward the glass centre)
        internal const float CentreThickness = 0.8f; // fog amount at the glass centre relative to the rim
        internal const float RimBlur = 0.3f; // extra blur cover at the rim, as a share of the cover

        // Strength (config Fog Strength)
        internal const float StrengthDefault = 1f; // Fog Strength multiplier by default: the tuned look
        internal const float StrengthMin = 0f; // lowest Fog Strength multiplier: fog, steam, breath and frost off
        internal const float StrengthMax = 2f; // highest Fog Strength multiplier: twice the tuned density

        // Frost (long exposure)
        internal const float FrostMax = 0.45f; // the most frost can cover the glass
        internal const float FrostDelaySeconds = 6f; // seconds of continuous exposure before frost starts to build
        internal const float FrostBuildSeconds = 20f; // seconds for frost to build from 0 to FrostMax once it starts
        internal const float FrostDecaySeconds = 12f; // seconds for frost to melt from FrostMax to 0 indoors or dry
        internal const float FrostRainDecaySeconds = 4f; // seconds for frost to melt from FrostMax to 0 outdoors in rain
        internal const float DenseSteamIntensity = 0.6f; // steam intensity from which the glass counts as exposed to dense fog and the steam bloom plays
        internal const float ExposureFallPerSecond = 2f; // exposure seconds lost per second spent out of the fog
        internal const float FrostOpacity = 0.92f; // the most the thickest ice hides of the view at strength 1; the frost crystals map says where ice lies
        internal const float FrostMeltThreshold = 0.01f; // frost the value must fall below its highest since it last rose for the melt look to turn on, or rise above its lowest since for it to turn off
        internal const float FrostMeltSeconds = 0.4f; // seconds for the melt look to move fully on or off once the frost turns

        // Breath
        internal const float StillThresholdSqr = 0.01f; // move input below this squared length counts as standing still
        internal const float BreathRisePerSecond = 1f; // envelope gained per second while still indoors: breathing shows after about a second
        internal const float BreathFallPerSecond = 2f; // envelope lost per second otherwise: moving clears it within half a second
        internal const float BreathPeriodSeconds = 3.2f; // seconds per breath at rest
        internal const float BreathWindedPeriodSeconds = 1.6f; // seconds per breath while winded
        internal const float WindedSprintMeter = 0.3f; // sprint meter below this counts as winded
        internal const float BreathExhaleEnd = 0.08f; // breath phase where the exhale peaks: the breath front is at its furthest
        internal const float BreathClearAt = 0.6f; // breath phase where the breath patch has dried again
        internal const float BreathStrength = 0.80f; // fog density of the breath patch where it is full, with the envelope full

        // Rim shadow, colour, glow
        internal const float RimShadowStart = 0.55f; // rimNear where the rim starts to shade fogged glass
        internal const float RimShadowFull = 1.0f; // rimNear where the rim's shade is full
        internal const float RimShadowFloor = 0.20f; // rim shadow darkness with no haze (frost or breath alone), before the cover it shades scales it
        internal const float RimShadowGain = 0.25f; // extra rim shadow darkness at full haze: the rim shades dense fog most
        internal const float FogGrey = 0.5f; // linear grey of dense fog
        internal const float GreyMix = 0.35f; // how far the fog colour moves from the ambient light toward FogGrey
        internal const float NightCap = 1.2f; // fog is never brighter than ambient times this plus the glow
        internal const float GlowThreshold = 0.45f; // linear brightness above which a light glows through the fog
        internal const float GlowGain = 1.5f; // strength of the glow through the fog

        // Activity
        internal const float ActiveEpsilon = 0.001f; // haze, peak, frost or breath envelope at or under this counts as none: the stage stays off and the peak resets

        internal static float SteamIntensity(float distance)
        {
            if (float.IsNaN(distance) || distance >= SteamRange)
                return 0f;
            if (distance <= 0f)
                return 1f;

            float t = 1f - distance / SteamRange;
            return t * t * (3f - 2f * t);
        }

        /// <summary>Foggy weather: the vanilla Foggy effect flag, or the level weather Foggy (weather mods leave the flag false).</summary>
        internal static bool IsFoggyWeather(bool foggyEffectEnabled, int currentLevelWeather) =>
            foggyEffectEnabled || currentLevelWeather == FoggyWeather;

        internal static bool FoggyHaze(bool rowOn, bool foggyWeather, bool insideLighting) =>
            rowOn && foggyWeather && !insideLighting;

        /// <summary>
        /// Rain on the helmet outdoors, by the rain stage's own weather rule (<see cref="VisorRainModel.IsStormWeather"/>
        /// feeding <see cref="VisorRainModel.IsRainWeather"/>, as the rain gate reads it); never under inside lighting.
        /// </summary>
        internal static bool RainingOutdoors(bool rainyEffectEnabled, bool stormyEffectEnabled, int currentLevelWeather,
            bool insideLighting) =>
            !insideLighting
            && VisorRainModel.IsRainWeather(rainyEffectEnabled,
                VisorRainModel.IsStormWeather(stormyEffectEnabled, currentLevelWeather), currentLevelWeather);

        internal static float TargetIntensity(bool rowOn, bool playerAlive, bool playerControlled,
            float steamIntensity, bool foggyHaze) =>
            rowOn && playerAlive && playerControlled
                ? Math.Max(Clamp01(steamIntensity), foggyHaze ? FoggyIntensity : 0f)
                : 0f;

        /// <summary>
        /// The haze one step closer to its target. Rises at 1 / <see cref="FogInSeconds"/> per second; falls at
        /// 1 / <see cref="FogOutSeconds"/>, doubled in the ship and slowed while sprinting. Never overshoots; both ends
        /// clamp to [0, 1] with NaN as 0; an invalid step keeps the clamped current.
        /// </summary>
        internal static float StepIntensity(float current, float target, float deltaTime, bool inShip, bool sprinting)
        {
            current = Clamp01(current);
            target = Clamp01(target);
            if (!IsPositiveFinite(deltaTime))
                return current;

            if (current < target)
                return Math.Min(target, current + deltaTime / FogInSeconds);

            float fallPerSecond = 1f / FogOutSeconds
                * (inShip ? ShipClearMultiplier : 1f)
                * (sprinting ? SprintClearMultiplier : 1f);
            return Math.Max(target, current - fallPerSecond * deltaTime);
        }

        /// <summary>
        /// The monotonic fog clock in seconds: adds a positive finite step. A non-finite or negative clock restarts at 0.
        /// </summary>
        internal static double StepFogTime(double fogTime, float deltaTime)
        {
            if (double.IsNaN(fogTime) || double.IsInfinity(fogTime) || fogTime < 0.0)
                return 0.0;
            return IsPositiveFinite(deltaTime) ? fogTime + deltaTime : fogTime;
        }

        /// <summary>
        /// The thickness cycle's phase: frac(fogTime / <see cref="ThicknessPeriodSeconds"/>) computed in double so it
        /// stays precise at hours of uptime, returned in [0, 1). Non-finite time reads as 0.
        /// </summary>
        internal static float ThicknessPhase(double fogTime)
        {
            if (double.IsNaN(fogTime) || double.IsInfinity(fogTime))
                return 0f;

            double cycles = fogTime / ThicknessPeriodSeconds;
            float result = (float)(cycles - Math.Floor(cycles));
            return result >= 1f || result < 0f ? 0f : result;
        }

        /// <summary>
        /// The share of the fog's amount present at a pixel: 1 - <see cref="ThicknessDepth"/> * (0.5 - 0.5 cos(2 pi
        /// (phase + noise))), in [1 - <see cref="ThicknessDepth"/>, 1]. The static noise shifts each pixel's cycle, so the
        /// fog thins and thickens in place rather than pulsing as one. A non-finite phase reads as 0; the noise clamps.
        /// </summary>
        internal static float Thickness(float phase01, float noise)
        {
            if (!IsFinite(phase01))
                phase01 = 0f;
            double angle = 2.0 * Math.PI * ((double)phase01 + Clamp01(noise));
            return 1f - ThicknessDepth * (float)(0.5 - 0.5 * Math.Cos(angle));
        }

        /// <summary>The noise's thinning of the fog: 1 - <see cref="NoiseDepth"/> for dark noise up to 1 for bright noise. NaN reads as 0.5.</summary>
        internal static float NoiseFactor(float noise)
        {
            if (float.IsNaN(noise))
                noise = 0.5f;
            return 1f - NoiseDepth * (1f - Clamp01((noise - 0.5f) * NoiseContrast + 0.5f));
        }

        /// <summary>The configured Fog Strength: NaN reads as <see cref="StrengthDefault"/>; clamped to [<see cref="StrengthMin"/>, <see cref="StrengthMax"/>].</summary>
        internal static float Strength(float configured)
        {
            if (float.IsNaN(configured))
                return StrengthDefault;
            return configured < StrengthMin ? StrengthMin : configured > StrengthMax ? StrengthMax : configured;
        }

        /// <summary>
        /// The live fog's cover before the grain and the thickness change thin it: the front amount (clamped to [0, 1],
        /// NaN as 0) scaled by the strength, clamped to [0, 1]. <see cref="Opacity"/> builds on it.
        /// </summary>
        internal static float LiveCover(float amount, float strength) => Clamp01(Strength(strength) * Clamp01(amount));

        /// <summary>
        /// The live fog's opacity for a front amount and a noise value: <see cref="MaxOpacity"/> times the amount thinned by
        /// the noise, as a <see cref="LiveCover"/>, so it is scaled by the strength and clamped to [0, 1].
        /// </summary>
        internal static float Opacity(float amount, float noise, float strength) =>
            LiveCover(MaxOpacity * Clamp01(amount) * NoiseFactor(noise), strength);

        /// <summary>Fog layers stacked as veils: 1 - (1 - live)(1 - bloom)(1 - breath), each clamped to [0, 1], NaN as 0.</summary>
        internal static float Join(float live, float bloom, float breath) =>
            1f - (1f - Clamp01(live)) * (1f - Clamp01(bloom)) * (1f - Clamp01(breath));

        /// <summary>
        /// The fog cover before the grain and the thickness change thin it: the <see cref="LiveCover"/> joined with the
        /// bloom and breath layers (<see cref="VisorFogFrontModel.BloomLayer"/>, <see cref="VisorFogFrontModel.BreathLayer"/>).
        /// The wet edge and the blur read it.
        /// </summary>
        internal static float Cover(float amount, float bloom, float breath, float strength) =>
            Join(LiveCover(amount, strength), bloom, breath);

        /// <summary>
        /// The fog density the fog colour is laid on with: the live fog's <see cref="Opacity"/> after the thickness change,
        /// the rim thickness and the grain, joined with the same bloom and breath layers as the <see cref="Cover"/>.
        /// </summary>
        internal static float Density(float amount, float thickness, float rimThickness, float noise, float bloom, float breath,
            float strength) =>
            Join(Opacity(amount * thickness * rimThickness, noise, strength), bloom, breath);

        /// <summary>How far the view moves from sharp to the near (half) blur under a blur cover: 0 up to <see cref="FrostedDensity"/>, 1 from <see cref="FrostedDensityFull"/>.</summary>
        internal static float BlurWeight(float blurCover) => SmoothStep(FrostedDensity, FrostedDensityFull, blurCover);

        /// <summary>How far the near blur moves on to the wide (quarter) blur under a blur cover: 0 up to <see cref="FrostedDensityFull"/>, 1 from <see cref="WideBlurFull"/>.</summary>
        internal static float WideBlurWeight(float blurCover) => SmoothStep(FrostedDensityFull, WideBlurFull, blurCover);

        /// <summary>The fog amount's share at a rimNear: <paramref name="centreThickness"/> (clamped to [0, 1], NaN as 0) at the glass centre up to 1 at the helmet or glass edge.</summary>
        internal static float RimThickness(float rimNear, float centreThickness)
        {
            float centre = Clamp01(centreThickness);
            return centre + (1f - centre) * Clamp01(rimNear);
        }

        /// <summary>The cover the blur reads: the cover raised by up to <see cref="RimBlur"/> of itself toward the helmet or glass edge, clamped to [0, 1].</summary>
        internal static float BlurCover(float cover, float rimNear) =>
            Clamp01(Clamp01(cover) * (1f + RimBlur * Clamp01(rimNear)));

        /// <summary>The droplet grain's scene read offset at unit grain, in frame heights: <see cref="ScatterStrength"/> times the cover, faded out below strength 1.</summary>
        internal static float Scatter(float cover, float strength) =>
            ScatterStrength * Clamp01(cover) * Math.Min(1f, Strength(strength));

        /// <summary>How much the rim shades fogged glass at a rimNear: 0 up to <see cref="RimShadowStart"/>, full from <see cref="RimShadowFull"/>. NaN reads as 0.</summary>
        internal static float RimShadow(float rimNear) => SmoothStep(RimShadowStart, RimShadowFull, rimNear);

        /// <summary>Whether the glass counts as exposed to dense fog: Foggy haze or steam at or above <see cref="DenseSteamIntensity"/>.</summary>
        internal static bool FrostExposed(bool foggyHaze, float steamIntensity) =>
            foggyHaze || steamIntensity >= DenseSteamIntensity;

        /// <summary>
        /// Seconds of continuous exposure: grows while exposed, falls at <see cref="ExposureFallPerSecond"/> otherwise,
        /// never negative. NaN or negative exposure reads as 0; an invalid step keeps the sanitised exposure.
        /// </summary>
        internal static float StepExposure(float exposureSeconds, bool exposed, float deltaTime)
        {
            if (!(exposureSeconds > 0f) || float.IsInfinity(exposureSeconds))
                exposureSeconds = 0f;
            if (!IsPositiveFinite(deltaTime))
                return exposureSeconds;

            return exposed
                ? exposureSeconds + deltaTime
                : Math.Max(0f, exposureSeconds - ExposureFallPerSecond * deltaTime);
        }

        /// <summary>
        /// The frost one step on: builds once exposure has lasted <see cref="FrostDelaySeconds"/>, melts otherwise
        /// (faster outdoors in rain). Clamped to [0, <see cref="FrostMax"/>]; an invalid step keeps the clamped frost.
        /// </summary>
        internal static float StepFrost(float frost, float exposureSeconds, bool exposed, bool rainingOutdoors, float deltaTime)
        {
            frost = !(frost > 0f) ? 0f : Math.Min(frost, FrostMax);
            if (!IsPositiveFinite(deltaTime))
                return frost;

            if (exposed && exposureSeconds >= FrostDelaySeconds)
                return Math.Min(FrostMax, frost + FrostMax / FrostBuildSeconds * deltaTime);
            return Math.Max(0f, frost - FrostMax / (rainingOutdoors ? FrostRainDecaySeconds : FrostDecaySeconds) * deltaTime);
        }

        /// <summary>
        /// The frost front the composite grows the crystals to: frost / <see cref="FrostMax"/> clamped to [0, 1]. NaN or
        /// frost at or under 0 gives 0, where every frost term of the composite is 0.
        /// </summary>
        internal static float FrostFront(float frost) => Clamp01(frost / FrostMax);

        /// <summary>Breathing shows only while the player stands still indoors.</summary>
        internal static bool BreathActive(bool still, bool indoors) => still && indoors;

        /// <summary>
        /// The breath envelope: rises at <see cref="BreathRisePerSecond"/> while <see cref="BreathActive"/>, falls at
        /// <see cref="BreathFallPerSecond"/> otherwise, clamped to [0, 1]. NaN current reads as 0; a non-positive or NaN
        /// step keeps the clamped current.
        /// </summary>
        internal static float StepBreathEnvelope(float current, bool still, bool indoors, float deltaTime)
        {
            current = Clamp01(current);
            if (!(deltaTime > 0f))
                return current;

            return BreathActive(still, indoors)
                ? Math.Min(1f, current + BreathRisePerSecond * deltaTime)
                : Math.Max(0f, current - BreathFallPerSecond * deltaTime);
        }

        /// <summary>Winded: sprinting, or the sprint meter below <see cref="WindedSprintMeter"/> (NaN meter is not winded unless sprinting).</summary>
        internal static bool IsWinded(bool sprinting, float sprintMeter) =>
            sprinting || sprintMeter < WindedSprintMeter;

        /// <summary>Seconds per breath: faster while winded.</summary>
        internal static float BreathPeriod(bool winded) =>
            winded ? BreathWindedPeriodSeconds : BreathPeriodSeconds;

        /// <summary>
        /// The normalised breath phase in [0, 1): advances by deltaTime over the current period while the envelope is
        /// above zero, and is 0 once the envelope is gone so every still spell starts on an inhale. Normalised, so a
        /// change of period never jumps the phase. An invalid step keeps the wrapped phase.
        /// </summary>
        internal static float StepBreathPhase(float phase01, float envelope, float deltaTime, bool winded)
        {
            if (!(envelope > 0f) || !IsFinite(phase01))
                return 0f;
            if (IsPositiveFinite(deltaTime))
                phase01 += deltaTime / BreathPeriod(winded);

            float wrapped = phase01 - (float)Math.Floor(phase01);
            return wrapped >= 1f || wrapped < 0f ? 0f : wrapped;
        }

        /// <summary>The rim shadow's darkness: the floor with no haze plus the gain at full haze, faded out below strength 1.</summary>
        internal static float RimShadowDarkness(float haze, float strength) =>
            (RimShadowFloor + RimShadowGain * Clamp01(haze)) * Math.Min(1f, Strength(strength));

        /// <summary>
        /// Whether the stage has anything to draw: a strength above 0 and haze, frost or breath envelope above
        /// <see cref="ActiveEpsilon"/> (NaN counts as 0) or a playing steam bloom.
        /// </summary>
        internal static bool AnyFog(float haze, float frost, float breathEnvelope, bool bloomPlaying, float strength) =>
            Strength(strength) > 0f
            && (haze > ActiveEpsilon || frost > ActiveEpsilon || breathEnvelope > ActiveEpsilon || bloomPlaying);

        /// <summary>Hermite step of x from edge0 to edge1, clamped to [0, 1]; NaN x reads as the lower edge.</summary>
        internal static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        /// <summary>The value clamped to [0, 1]; NaN reads as 0.</summary>
        internal static float Clamp01(float value)
        {
            if (!(value > 0f))
                return 0f;
            return value > 1f ? 1f : value;
        }

        /// <summary>Neither NaN nor infinite.</summary>
        internal static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        /// <summary>Above 0 and finite: a valid step.</summary>
        internal static bool IsPositiveFinite(float value) => value > 0f && !float.IsInfinity(value);
    }

    /// <summary>
    /// #1882 (R6-C): whether the frost is falling and the melt look that follows it, engine-free so the regression rows
    /// run it. The flag has hysteresis: it turns on once the frost has fallen <see cref="VisorFogModel.FrostMeltThreshold"/>
    /// below its highest value since it last rose (<see cref="Mark"/>), and off once it has risen that much above its
    /// lowest value since, so a frost value that turns every frame while drifting one way does not flicker the look.
    /// <see cref="Melt"/> then moves toward 1 while falling and 0 otherwise over <see cref="VisorFogModel.FrostMeltSeconds"/>;
    /// it is a function of time, not of drawn frames. Frost at or under 0 (or NaN) clears everything in the same step.
    /// </summary>
    internal struct VisorFrostMelt
    {
        /// <summary>The frost is falling: the melt look moves on.</summary>
        internal bool Falling;

        /// <summary>The frost's highest value since it last rose (not falling) or its lowest since it began to fall (falling).</summary>
        internal float Mark;

        /// <summary>The melt look in [0, 1]: 0 crisp, growing ice, 1 wet, melting ice.</summary>
        internal float Melt;

        /// <summary>
        /// One step after <see cref="VisorFogModel.StepFrost"/> with its frost (0 to <see cref="VisorFogModel.FrostMax"/>).
        /// Frost at or under 0 or NaN clears the state; otherwise the flag and the mark follow the frost, and the melt
        /// moves by deltaTime / <see cref="VisorFogModel.FrostMeltSeconds"/> toward the flag only for a positive, finite
        /// step. The melt stays in [0, 1].
        /// </summary>
        internal void Step(float frost, float deltaTime)
        {
            if (!(frost > 0f))
            {
                Clear();
                return;
            }

            if (Falling)
            {
                Mark = Math.Min(Mark, frost);
                if (frost > Mark + VisorFogModel.FrostMeltThreshold)
                {
                    Falling = false;
                    Mark = frost;
                }
            }
            else
            {
                Mark = Math.Max(Mark, frost);
                if (frost < Mark - VisorFogModel.FrostMeltThreshold)
                {
                    Falling = true;
                    Mark = frost;
                }
            }

            float melt = VisorFogModel.Clamp01(Melt);
            if (VisorFogModel.IsPositiveFinite(deltaTime))
            {
                float step = deltaTime / VisorFogModel.FrostMeltSeconds;
                melt = Falling ? Math.Min(1f, melt + step) : Math.Max(0f, melt - step);
            }

            Melt = melt;
        }

        /// <summary>No frost: not falling, no mark, no melt.</summary>
        internal void Clear()
        {
            Falling = false;
            Mark = 0f;
            Melt = 0f;
        }
    }

    /// <summary>
    /// Gate for the fog stage's flip line: a flip logs when its foggy, indoors and ship context differs from the context
    /// the same direction (on or off) last logged, so walking and stopping in one place logs one on and one off line, not
    /// one per breath. The flips it held back since the last logged line are counted for that line.
    /// </summary>
    internal struct VisorFogFlipLog
    {
        private int _onContext; // 0 until the first logged on-flip, else 1 + the context bits
        private int _offContext; // same for off-flips
        private int _skipped;

        /// <summary>True when this flip should log; <paramref name="skipped"/> is then the flips held back since the last logged one.</summary>
        internal bool ShouldLog(bool active, bool foggy, bool indoors, bool ship, out int skipped)
        {
            int context = 1 + (foggy ? 1 : 0) + (indoors ? 2 : 0) + (ship ? 4 : 0);
            if ((active ? _onContext : _offContext) == context)
            {
                _skipped++;
                skipped = 0;
                return false;
            }

            if (active)
            {
                _onContext = context;
            }
            else
            {
                _offContext = context;
            }

            skipped = _skipped;
            _skipped = 0;
            return true;
        }
    }
}
