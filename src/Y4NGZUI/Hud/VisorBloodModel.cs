using System;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R6-B): one blood map an event places, relative to the event's point in helmet space (frame heights, y up),
    /// with the runs it starts. Filled by <see cref="VisorBloodModel.OwnHit"/> and <see cref="VisorBloodModel.Gore"/>.
    /// </summary>
    internal struct VisorBloodMapRequest
    {
        internal int Map; // VisorBloodMaps index, 0..5
        internal float OffsetX; // from the event's point, frame heights, + right
        internal float OffsetY; // from the event's point, frame heights, + up
        internal float Size; // the map's width and height on the glass, frame heights
        internal float Rotation; // radians counter-clockwise: where the map's +u ends up
        internal float Strength; // the map's thickness is multiplied by it
        internal float SpreadSeconds; // the arrival front's time from 0 to its end
        internal float DelaySeconds; // after the event, before the front sets off
        internal int Runs; // runs it starts from its heaviest start points (at most the map's start count)
        internal float RunStrength; // the runs' mass scale
        internal float RunDelayMin; // a run sets off this long after the spread at the earliest...
        internal float RunDelayMax; // ...and this long at the latest (the first run at 0.3 of it)
    }

    /// <summary>#1882 (R6-B): the 0..1 rolls a nearby-gore event draws, one per random choice of pv's <c>spray</c>.</summary>
    internal struct VisorBloodGoreRolls
    {
        internal float Turn; // the main map's turn about the travel
        internal float MixedDrift; // a gib at arm's length: the mixed spray's drift across the travel
        internal float MixedTurn; // and its turn
        internal float FineDrift; // the fine spray's drift across the travel
        internal float FineTurn; // and its turn
    }

    /// <summary>#1882 (R6-B): one texel of the blood canvas (RGBA16f, helmet space).</summary>
    internal struct VisorBloodTexel
    {
        internal float Thickness; // R: kept blood, 0..1
        internal float Age; // G: seconds since fresh blood landed here, up to VisorBloodModel.AgeCap
        internal float Bead; // B: a moving run's live bead, redrawn every frame
        internal float Share; // A: the creature colour's share, 0 = human red, 1 = the creature's

        internal VisorBloodTexel(float thickness, float age, float bead, float share)
        {
            Thickness = thickness;
            Age = age;
            Bead = bead;
            Share = share;
        }

        /// <summary>A cleared canvas texel: no blood, age <see cref="VisorBloodModel.AgeCap"/> (pv:1204).</summary>
        internal static VisorBloodTexel Cleared => new VisorBloodTexel(0f, VisorBloodModel.AgeCap, 0f, 0f);
    }

    /// <summary>
    /// #1882 (R6-B): the pure rules of the visor blood, ported from the mock that rendered the approved clips
    /// (<c>runtime-assets/source/ui-visor/preview-visor.py</c>, "pv" below, with its line numbers). Which hits qualify and
    /// how strong they are; the events (which maps an own hit or nearby gore places, and the runs they start); the
    /// arrival front; the wear; rain; the age step; and CPU twins of the paint and composite passes on flat glass (the
    /// visor dome at Glass Depth 0, as the builder's GPU self-test draws them), written per texel so that self-test
    /// computes its reference through them. Places and sizes are in helmet space: x in frame
    /// heights from the left (helmet u x aspect), y in frame heights from the bottom; rotations are radians
    /// counter-clockwise. pv steps blood 60 times a second; a rule pv applies once per step is restated per second with
    /// <c>p = dt x 60</c> (<see cref="StepPower"/>). The regression rows and the bundle builder's GPU checks run it.
    /// </summary>
    internal static class VisorBloodModel
    {
        // Strength

        /// <summary>The strength of the weakest qualifying hit.</summary>
        internal const float MinStrength = 0.35f;

        /// <summary>A hit of at least this much damage lands at full strength.</summary>
        internal const int FullStrengthDamage = 50;

        // Own-hit place
        internal const float MinHitCentreU = 0.3f; // own-hit centre, fraction of the view width from the left, lower bound
        internal const float MaxHitCentreU = 0.7f; // same, upper bound
        internal const float MinHitCentreV = 0.35f; // own-hit centre, fraction of the view height from the bottom, lower bound
        internal const float MaxHitCentreV = 0.7f; // same, upper bound

        // Gore direction
        internal const float MinLateral = 0.25f; // a spray whose unit camera-space direction moves at least this much across the view travels along it

        // Events: the player's own hit (pv:1438-1447)
        internal const float OwnHeavyStrength = 0.9f; // an own hit of at least this strength lands the heavy impact
        internal const float OwnHeavyTurn = 0.17f; // the heavy impact turns at most this far either way, radians, so its runs hang down
        internal const float OwnSizeBase = 0.26f; // own-hit map size at the weakest hit, frame heights
        internal const float OwnSizePerStrength = 0.36f; // size added from the weakest to the strongest hit
        internal const float OwnStrengthBase = 0.75f; // own-hit map strength at the weakest hit
        internal const float OwnStrengthPerStrength = 0.25f; // strength added from the weakest to the strongest hit
        internal const float OwnSpreadSeconds = 0.33f; // own-hit arrival time
        internal const float RunCountBase = 0.2f; // runs = floor(RunCountBase + RunCountGain x k^RunCountPower)...
        internal const float RunCountGain = 5.6f; // ...k = 0 at the weakest hit, 1 at the strongest: none at 10 damage, one at 20, five at 50
        internal const float RunCountPower = 1.3f;
        internal const float OwnRunStrengthBase = 0.35f; // own-hit run mass scale at the weakest hit
        internal const float OwnRunStrengthPerStrength = 0.75f; // added from the weakest to the strongest hit
        internal const float OwnRunDelayMin = 0.1f; // own-hit runs set off this long after the spread at the earliest
        internal const float OwnRunDelayMax = 2.6f; // and this long at the latest

        // Events: nearby gore (pv:1449-1469); near is 1 at arm's length, 0 at the gib range
        internal const float SpraySize = 0.42f; // not a gib: the fine spray's size at near 0, frame heights
        internal const float SpraySizePerNear = 0.2f; // size added at near 1
        internal const float SprayTurn = 0.17f; // its turn about the travel, either way, radians
        internal const float SprayStrength = 0.8f;
        internal const float SpraySpreadSeconds = 0.12f;
        internal const float GibNear = 0.66f; // a gib nearer than this (near above it) throws the heavy spray and two follow-ups
        internal const float GibMiddle = 0.33f; // a gib nearer than this (near above it) and not near throws the mixed spray
        internal const float GibNearSize = 0.85f; // near gib: the heavy spray's size at near 0, frame heights
        internal const float GibNearSizePerNear = 0.10f;
        internal const float GibNearTurn = 0.1f;
        internal const float GibNearStrength = 1.0f;
        internal const float GibNearSpreadSeconds = 0.20f;
        internal const int GibNearRuns = 7;
        internal const float GibNearRunStrength = 0.8f; // run mass scale at near 0
        internal const float GibNearRunStrengthPerNear = 0.3f;
        internal const float GibNearRunDelayMin = 0.25f;
        internal const float GibNearRunDelayMax = 1.8f;
        internal const float GibMixedAlong = 0.42f; // the mixed follow-up lands this far along the travel, frame heights
        internal const float GibFineAlong = 0.80f; // the fine follow-up lands this far along the travel
        internal const float GibFollowDrift = 0.08f; // each follow-up drifts up to this far either way in y, frame heights
        internal const float GibFollowTurn = 0.3f; // and turns up to this far either way about the travel
        internal const float GibMixedSize = 0.8f;
        internal const float GibFineSize = 0.85f;
        internal const float GibFollowStrength = 0.9f;
        internal const float GibFollowSpreadSeconds = 0.16f;
        internal const float GibMixedDelaySeconds = 0.05f; // the mixed follow-up sets off this long after the heavy spray
        internal const float GibFineDelaySeconds = 0.10f; // the fine follow-up this long
        internal const float GibMiddleSize = 0.7f; // middle gib: the mixed spray's size at near 0
        internal const float GibMiddleSizePerNear = 0.5f;
        internal const float GibMiddleTurn = 0.15f;
        internal const float GibMiddleStrength = 0.95f;
        internal const float GibMiddleSpreadSeconds = 0.17f;
        internal const int GibMiddleRuns = 3;
        internal const float GibMiddleRunStrength = 0.6f;
        internal const float GibMiddleRunDelayMin = 0.3f;
        internal const float GibMiddleRunDelayMax = 1.6f;
        internal const float GibFarSize = 0.62f; // far gib: the fine spray's size at near 0
        internal const float GibFarSizePerNear = 0.4f;
        internal const float GibFarTurn = 0.15f;
        internal const float GibFarStrength = 0.9f;
        internal const float GibFarSpreadSeconds = 0.14f;
        internal const int MaxEventMaps = 3; // a gib at arm's length places three maps; no event places more

        // Arrival (pv:1041, :1282-1286, :1303)
        internal const float FrontSoft = 0.14f; // arrival-order units over which a texel fills once the front reaches it
        internal const float FrontEnd = 1f + FrontSoft; // the front's value at the spread time: past order 1 by the soft width, so every texel fills
        internal const float FrontPower = 0.85f; // front = FrontEnd x t^FrontPower: fast at first, as a splash spreads
        internal const float MapHoldSeconds = 1f / 30f; // a map is still painted this long past its spread time (pv: two 1/60 s steps, :1286)

        // Runs as the paint pass draws them (pv:1313-1345)
        internal const float DomeFloor = 0.34f; // a run's thickness at its contact line, as a share of its top (pv:1060)
        internal const float BeadTail = 1.45f; // a bead is drawn out this much above its centre: a teardrop (pv:1343)
        internal const float BeadThickness = 0.95f; // a bead's thickness at its top (pv:1322)

        // Wear: the three constants that set how long blood lasts (pv:1043). Blood of thickness T starts to wear away
        // at age GoneStart + GonePerThickness x T, eases in over GoneEase and then loses GoneRate per second.
        internal const float GoneStartSeconds = 3.2f;
        internal const float GonePerThicknessSeconds = 4.5f;
        internal const float GoneRatePerSecond = 0.45f;
        internal const float GoneEaseSeconds = 1f; // the wear's smoothstep width (pv:1216 smoothstep(0, 1, ...)); visor-blood-paint.shader writes the same literal in its wear (smoothstep(0.0, 1.0, ...)): change both together
        internal const float MaxThickness = 1f; // no stamp is thicker: a map's thickness x strength, a run's 0.8, a bead's 0.95

        /// <summary>
        /// Seconds after the last stamp by which the wear has taken any texel to 0: the wear runs at its full rate for every
        /// thickness from <c>GoneStart + GonePerThickness x MaxThickness + GoneEase</c> (8.7 s) and the full rate removes
        /// <see cref="MaxThickness"/> in <c>MaxThickness / GoneRate</c> (2.22 s): 10.92 s. Rain only removes blood sooner.
        /// </summary>
        internal const float ContentSeconds = GoneStartSeconds + GonePerThicknessSeconds * MaxThickness + GoneEaseSeconds + MaxThickness / GoneRatePerSecond;

        // Age
        internal const float AgeCap = 99f; // the age never counts past this; a cleared canvas holds it (pv:1204)
        internal const float AgeQuantum = 1f / 64f; // the age advances in whole multiples of this: a half float holds each exactly up to 32 s
        internal const float StepsPerSecond = 60f; // pv's paint steps per second (pv:1861-1862): p = dt x this restates its once-per-step rules
        internal const float AgeResetGain = 4f; // a stamp moves the age to 0 in proportion to saturate(kept x this) (pv:1042)
        internal const float AgeResetShare = 0.6f; // only where the stamp is at least this share of the blood there (pv:1226); visor-blood-paint.shader writes the same literal in its commit (0.6 * thickness): change both together
        internal const float LiveShareGain = 4f; // a live bead moves the creature share in proportion to saturate(live x this) (pv:1230)
        internal const float ShareFloor = 1e-4f; // kept blood thinner than this leaves the creature share alone (pv:1225); visor-blood-paint.shader writes the same literal in its commit (kept > 1e-4): change both together

        // Rain (pv:1044-1045)
        internal const float RainLow = 0.08f; // rain height at or below this does nothing to blood
        internal const float RainHigh = 0.6f; // rain height at or above this does all it can
        internal const float RainErasePerSecond = 0.35f; // thickness rain at full level washes away per second
        internal const float RainDragPerSecond = 0.22f; // frame heights per second blood under a full rain bead is carried down
        internal const float RainSagPerSecond = 0.012f; // frame heights per second blood sags on fully wet glass

        // Composite (pv:1047-1062, :1233-1270)
        internal const float WetHoldSeconds = 0.4f; // blood is fully wet this long...
        internal const float WetSpanSeconds = 1.6f; // ...then goes matte over this long...
        internal const float WetPerThicknessSeconds = 2.5f; // ...each later by this much per unit thickness
        internal const float DryStartSeconds = 0.8f; // blood starts to darken and brown here...
        internal const float DrySpanSeconds = 2.0f; // ...is fully dry this long later...
        internal const float DryPerThicknessSeconds = 3.0f; // ...each later by this much per unit thickness
        internal const float LiveFloor = 0.001f; // thickness or bead below this is bare glass for wetness (pv:1241-1242)
        internal const float Density = 4.2f; // optical depth of thickness 1
        internal const float HumanSigmaR = 0.55f; // absorption of human blood, red
        internal const float HumanSigmaG = 2.6f; // green
        internal const float HumanSigmaB = 2.9f; // blue
        internal const float HumanBodyR = 0.30f; // human blood's own colour under light, red: it is not a clear filter
        internal const float HumanBodyG = 0.012f; // green
        internal const float HumanBodyB = 0.010f; // blue
        internal const float DryDenser = 0.9f; // dry blood absorbs this much more
        internal const float DryBody = 0.45f; // and gives back this share of its colour...
        internal const float DryBrownR = 1.0f; // ...tinted toward brown, red
        internal const float DryBrownG = 1.9f; // green
        internal const float DryBrownB = 1.3f; // blue
        internal const float DryBodyR = DryBody * DryBrownR; // the dry body multiplier, red (0.45)
        internal const float DryBodyG = DryBody * DryBrownG; // green (0.855)
        internal const float DryBodyB = DryBody * DryBrownB; // blue (0.585)
        internal const float OverlapDark = 1.2f; // extra absorption where two colours share a pixel half and half (x 4 mix (1 - mix))
        internal const float BodyK = 2.2f; // the body shows as 1 - exp(-thickness x this)
        internal const float AmbientFloor = 0.30f; // the body is lit at least this much: blood reads in a dark room
        internal const float AmbientScene = 0.30f; // plus this much of the scene's luminance behind it
        internal const float BodyDeep = 0.55f; // thick blood gives back this much less of its colour: dark crimson, not paint...
        internal const float BodyDeepFrom = 0.45f; // ...easing in from this thickness to 1 (pv:1262)
        internal const float EdgeDark = 0.2f; // the contact line absorbs up to this much more (a meniscus)...
        internal const float EdgeSlopeGain = 2f; // ...at saturate(slope x this) (pv:1259)
        internal const float Distortion = 0.035f; // refraction: frame heights per unit of thickness slope, and its limit
        internal const float NormalGain = 5f; // the highlight's normal leans this much per unit of slope
        internal const float SpecGain = 1.2f;
        internal const float SpecPower = 220f;
        internal const float SpecFloor = 0.10f; // the highlight is scaled by this plus the scene's luminance
        internal const float SpecThicknessGain = 3f; // and by saturate(thickness x this) (pv:1268)
        internal const float SlopeTexels = 1.5f; // the four slope reads sit this many texels either side
        internal const float StockFrameHeight = 520f; // the slope is scaled by height / this, so the look holds at any resolution

        // Rec. 709 luminance weights (pv:1024).
        internal const float LumaR = 0.2126f;
        internal const float LumaG = 0.7152f;
        internal const float LumaB = 0.0722f;

        private const float TwoPi = 2f * (float)Math.PI;

        /// <summary>True only for the melee-type and gunshot causes: mauling, stabbing, scratching, bludgeoning, gunshots, snipping.</summary>
        internal static bool IsBloodCause(CauseOfDeath cause)
        {
            switch (cause)
            {
                case CauseOfDeath.Mauling:
                case CauseOfDeath.Stabbing:
                case CauseOfDeath.Scratching:
                case CauseOfDeath.Bludgeoning:
                case CauseOfDeath.Gunshots:
                case CauseOfDeath.Snipping:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>True for a hit that leaves blood: the row on, a blood cause and some damage. Each one is an own hit.</summary>
        internal static bool IsQualifyingHit(bool rowOn, int damageNumber, CauseOfDeath cause) =>
            rowOn && damageNumber > 0 && IsBloodCause(cause);

        /// <summary>The strength one hit lands: 0 for no damage, else <see cref="MinStrength"/> up to 1 at <see cref="FullStrengthDamage"/>.</summary>
        internal static float SplatStrength(int damageNumber)
        {
            if (damageNumber <= 0)
                return 0f;

            return Math.Min(1f, MinStrength + (1f - MinStrength) * damageNumber / FullStrengthDamage);
        }

        /// <summary>An own hit's centre u for a 0..1 roll: <see cref="MinHitCentreU"/> to <see cref="MaxHitCentreU"/>.</summary>
        internal static float HitCentreU(float roll) => MinHitCentreU + (MaxHitCentreU - MinHitCentreU) * Clamp01(roll);

        /// <summary>An own hit's centre v for a 0..1 roll: <see cref="MinHitCentreV"/> to <see cref="MaxHitCentreV"/>.</summary>
        internal static float HitCentreV(float roll) => MinHitCentreV + (MaxHitCentreV - MinHitCentreV) * Clamp01(roll);

        /// <summary>
        /// The on-screen travel angle of a spray whose unit direction in camera space is (<paramref name="camX"/>,
        /// <paramref name="camY"/>, z): true with <c>atan2(y, x)</c> when it moves at least <see cref="MinLateral"/>
        /// across the view, false (angle 0) for a spray coming more or less straight at the glass, or NaN.
        /// </summary>
        internal static bool TryScreenAngle(float camX, float camY, out float angle)
        {
            angle = 0f;
            float lateral = (float)Math.Sqrt(camX * camX + camY * camY);
            if (!(lateral >= MinLateral))
                return false;

            angle = (float)Math.Atan2(camY, camX);
            return true;
        }

        /// <summary>
        /// How near gore is, from its <paramref name="distanceMetres"/>: 1 at <paramref name="armMetres"/> or nearer, 0 at
        /// <paramref name="rangeMetres"/> or farther, linear between (pv:1451). NaN reads as far; a range not past the arm
        /// is a step at the arm.
        /// </summary>
        internal static float Near(float distanceMetres, float armMetres, float rangeMetres)
        {
            if (float.IsNaN(distanceMetres))
                return 0f;
            if (!(rangeMetres > armMetres))
                return distanceMetres <= armMetres ? 1f : 0f;

            return 1f - Clamp01((distanceMetres - armMetres) / (rangeMetres - armMetres));
        }

        /// <summary>Where an own hit's strength sits between <see cref="MinStrength"/> (0) and full strength (1); NaN reads as 0.</summary>
        internal static float StrengthAboveMin(float strength) => Clamp01((strength - MinStrength) / (1f - MinStrength));

        /// <summary>Runs an own hit starts at <paramref name="k"/> (<see cref="StrengthAboveMin"/>): <c>floor(0.2 + 5.6 k^1.3)</c>, 0 to 5.</summary>
        internal static int RunCount(float k) => (int)Math.Floor(RunCountBase + RunCountGain * Math.Pow(Clamp01(k), RunCountPower));

        /// <summary>
        /// The player's own hit of <paramref name="strength"/> (0.35..1), pv's <c>own_hit</c>: one map into
        /// <paramref name="into"/>[0] (which must hold <see cref="MaxEventMaps"/>), returns 1. From
        /// <see cref="OwnHeavyStrength"/> the heavy impact, turned at most <see cref="OwnHeavyTurn"/> either way by
        /// <paramref name="turnRoll"/>; below it impact 1 (<paramref name="mapRoll"/> under 0.5) or impact 2, at any turn.
        /// Size <c>0.26 + 0.36k</c>, strength <c>0.75 + 0.25k</c>, spread 0.33 s, <see cref="RunCount"/> runs of mass
        /// scale <c>0.35 + 0.75k</c>. Rolls are 0..1 and clamp.
        /// </summary>
        internal static int OwnHit(float strength, float mapRoll, float turnRoll, VisorBloodMapRequest[] into)
        {
            if (into == null || into.Length < MaxEventMaps)
                return 0;

            float k = StrengthAboveMin(strength);
            bool heavy = strength >= OwnHeavyStrength;
            into[0] = new VisorBloodMapRequest
            {
                Map = heavy ? VisorBloodMaps.ImpactHeavy : Clamp01(mapRoll) < 0.5f ? VisorBloodMaps.Impact1 : VisorBloodMaps.Impact2,
                Size = OwnSizeBase + OwnSizePerStrength * k,
                Rotation = heavy ? Turn(0f, OwnHeavyTurn, turnRoll) : TwoPi * Clamp01(turnRoll),
                Strength = OwnStrengthBase + OwnStrengthPerStrength * k,
                SpreadSeconds = OwnSpreadSeconds,
                Runs = RunCount(k),
                RunStrength = OwnRunStrengthBase + OwnRunStrengthPerStrength * k,
                RunDelayMin = OwnRunDelayMin,
                RunDelayMax = OwnRunDelayMax,
            };
            return 1;
        }

        /// <summary>
        /// Nearby gore travelling <paramref name="angle"/> radians across the glass at <paramref name="near"/> (see
        /// <see cref="Near"/>), pv's <c>spray</c>: fills <paramref name="into"/> (which must hold
        /// <see cref="MaxEventMaps"/>) and returns how many maps. Not a gib: the fine spray. A gib above
        /// <see cref="GibNear"/>: the heavy spray with seven runs, then the mixed spray 0.42 along the travel 0.05 s later and
        /// the fine spray 0.80 along 0.10 s later. A gib above <see cref="GibMiddle"/>: the mixed spray with three runs.
        /// Any other gib: the fine spray. Each turns about the travel by its roll.
        /// </summary>
        internal static int Gore(bool gib, float near, float angle, in VisorBloodGoreRolls rolls, VisorBloodMapRequest[] into)
        {
            if (into == null || into.Length < MaxEventMaps)
                return 0;

            float n = Clamp01(near);
            if (!gib)
            {
                into[0] = Spray(VisorBloodMaps.SprayFine, SpraySize + SpraySizePerNear * n, Turn(angle, SprayTurn, rolls.Turn),
                    SprayStrength, SpraySpreadSeconds);
                return 1;
            }

            if (n > GibNear)
            {
                VisorBloodMapRequest heavy = Spray(VisorBloodMaps.SprayHeavy, GibNearSize + GibNearSizePerNear * n,
                    Turn(angle, GibNearTurn, rolls.Turn), GibNearStrength, GibNearSpreadSeconds);
                heavy.Runs = GibNearRuns;
                heavy.RunStrength = GibNearRunStrength + GibNearRunStrengthPerNear * n;
                heavy.RunDelayMin = GibNearRunDelayMin;
                heavy.RunDelayMax = GibNearRunDelayMax;
                into[0] = heavy;
                into[1] = FollowUp(VisorBloodMaps.SprayMixed, angle, GibMixedAlong, GibMixedSize, GibMixedDelaySeconds, rolls.MixedDrift, rolls.MixedTurn);
                into[2] = FollowUp(VisorBloodMaps.SprayFine, angle, GibFineAlong, GibFineSize, GibFineDelaySeconds, rolls.FineDrift, rolls.FineTurn);
                return 3;
            }

            if (n > GibMiddle)
            {
                VisorBloodMapRequest mixed = Spray(VisorBloodMaps.SprayMixed, GibMiddleSize + GibMiddleSizePerNear * n,
                    Turn(angle, GibMiddleTurn, rolls.Turn), GibMiddleStrength, GibMiddleSpreadSeconds);
                mixed.Runs = GibMiddleRuns;
                mixed.RunStrength = GibMiddleRunStrength;
                mixed.RunDelayMin = GibMiddleRunDelayMin;
                mixed.RunDelayMax = GibMiddleRunDelayMax;
                into[0] = mixed;
                return 1;
            }

            into[0] = Spray(VisorBloodMaps.SprayFine, GibFarSize + GibFarSizePerNear * n, Turn(angle, GibFarTurn, rolls.Turn),
                GibFarStrength, GibFarSpreadSeconds);
            return 1;
        }

        /// <summary>
        /// The arrival front of a map <paramref name="ageSeconds"/> after it set off: 0 until it starts, then
        /// <c>FrontEnd x (age / spread)^0.85</c>, <see cref="FrontEnd"/> (1.14) from the spread time on. A spread not above
        /// 0 arrives at once.
        /// </summary>
        internal static float Front(float ageSeconds, float spreadSeconds)
        {
            if (!(ageSeconds > 0f))
                return 0f;
            if (!(spreadSeconds > 0f) || ageSeconds >= spreadSeconds)
                return FrontEnd;

            return FrontEnd * (float)Math.Pow(ageSeconds / spreadSeconds, FrontPower);
        }

        /// <summary>
        /// True while a map that has aged from <paramref name="ageBefore"/> to <paramref name="ageSeconds"/> this frame is
        /// still painted: below its spread time plus <see cref="MapHoldSeconds"/>, and always on the frame its front first
        /// reaches the end, so a slow frame never skips the full front.
        /// </summary>
        internal static bool MapHeld(float ageBefore, float ageSeconds, float spreadSeconds) =>
            ageSeconds < spreadSeconds + MapHoldSeconds || ageBefore < spreadSeconds;

        /// <summary>
        /// Where helmet-space (<paramref name="x"/>, <paramref name="y"/>) falls on a map stamped at
        /// (<paramref name="stampX"/>, <paramref name="stampY"/>), <paramref name="scale"/> across and turned
        /// <paramref name="rotation"/>: map UV (v up) out, and 1 when it lies on the map (0..1 both ways, edges included),
        /// else 0. A scale not above 0 covers nothing.
        /// </summary>
        internal static float MapLocalUv(float x, float y, float stampX, float stampY, float scale, float rotation, out float u, out float v)
        {
            float dx = x - stampX;
            float dy = y - stampY;
            float c = (float)Math.Cos(rotation);
            float s = (float)Math.Sin(rotation);
            float inverse = scale > 0f ? 1f / scale : 0f;
            u = (c * dx + s * dy) * inverse + 0.5f;
            v = (c * dy - s * dx) * inverse + 0.5f;
            return scale > 0f && u >= 0f && u <= 1f && v >= 0f && v <= 1f ? 1f : 0f;
        }

        /// <summary>
        /// The blood a map stamp leaves in one texel (pv:1303): the map's <paramref name="thickness"/> times the stamp's
        /// <paramref name="strength"/>, filled over <see cref="FrontSoft"/> of arrival order once the
        /// <paramref name="front"/> passes the texel's <paramref name="order"/>, times <paramref name="inside"/>.
        /// </summary>
        internal static float MapAmount(float thickness, float order, float strength, float front, float inside) =>
            thickness * strength * SmoothStep((front - order) / FrontSoft) * inside;

        /// <summary>
        /// pv's <c>blood_dome</c> (:1313-1315): a low dome of radius <paramref name="radius"/> at distance
        /// <paramref name="distance"/>, <see cref="DomeFloor"/> at its contact line and 1 at its top, with a one-pixel edge
        /// at a frame <paramref name="heightPixels"/> high.
        /// </summary>
        internal static float Dome(float distance, float radius, float heightPixels)
        {
            float d = distance / Math.Max(radius, 1e-9f);
            float q = Clamp01(1f - d * d);
            return (DomeFloor + (1f - DomeFloor) * (float)Math.Sqrt(q)) * Clamp01((radius - distance) * heightPixels + 0.5f);
        }

        /// <summary>
        /// The blood a run stamp leaves in one texel at helmet-space (<paramref name="x"/>, <paramref name="y"/>), pv's
        /// <c>CapsuleStamp</c> and <c>PoolStamp</c> (:1326-1358): the trail, a capsule of <paramref name="half"/> width
        /// from (x0, y0) to (x1, y1), is kept at <paramref name="thickness"/> x <see cref="Dome"/> (none at half 0); the
        /// bead at (x1, y1) is <paramref name="beadThickness"/> x <see cref="Dome"/> of <paramref name="bead"/> radius,
        /// widened <paramref name="flatness"/> across and drawn out <see cref="BeadTail"/> above (none at radius 0). A
        /// moving run's bead is live; a <paramref name="rest"/> stamp keeps it.
        /// </summary>
        internal static void RunAmount(
            float x,
            float y,
            float x0,
            float y0,
            float x1,
            float y1,
            float half,
            float thickness,
            float bead,
            float flatness,
            float beadThickness,
            bool rest,
            float heightPixels,
            out float kept,
            out float live)
        {
            float vx = x1 - x0;
            float vy = y1 - y0;
            float along = Clamp01(((x - x0) * vx + (y - y0) * vy) / Math.Max(vx * vx + vy * vy, 1e-12f));
            float ox = x - (x0 + vx * along);
            float oy = y - (y0 + vy * along);
            kept = half > 0f ? thickness * Dome((float)Math.Sqrt(ox * ox + oy * oy), half, heightPixels) : 0f;
            live = 0f;
            if (bead > 0f)
            {
                float ex = (x - x1) / (flatness > 0f ? flatness : 1f);
                float ey = y - y1;
                if (ey > 0f)
                    ey /= BeadTail;
                live = beadThickness * Dome((float)Math.Sqrt(ex * ex + ey * ey), bead, heightPixels);
            }

            if (rest)
            {
                kept = Math.Max(kept, live);
                live = 0f;
            }
        }

        /// <summary>
        /// The blood one packed stamp leaves in one texel at helmet-space (<paramref name="x"/>, <paramref name="y"/>), as
        /// the paint pass's stamp loop: a map stamp from the map's <paramref name="mapThickness"/> and
        /// <paramref name="mapOrder"/> read at <see cref="MapLocalUv"/> (with its <paramref name="mapInside"/>), a run or
        /// rest stamp from <see cref="RunAmount"/>. Its creature share is the stamp's mix (<c>Cx</c>).
        /// </summary>
        internal static void StampAmount(
            in VisorBloodStamp stamp,
            float x,
            float y,
            float mapThickness,
            float mapOrder,
            float mapInside,
            float heightPixels,
            out float kept,
            out float live)
        {
            if (stamp.Bx < 0.5f)
            {
                kept = MapAmount(mapThickness, mapOrder, stamp.Bz, stamp.Bw, mapInside);
                live = 0f;
                return;
            }

            RunAmount(x, y, stamp.Ax, stamp.Ay, stamp.Az, stamp.Aw, stamp.By, stamp.Bz, stamp.Bw, stamp.Cy, stamp.Cz,
                stamp.Bx > 1.5f, heightPixels, out kept, out live);
        }

        /// <summary>
        /// Thickness the wear removes in <paramref name="dt"/> seconds from blood of <paramref name="thickness"/> aged
        /// <paramref name="ageSeconds"/> (pv:1216): <see cref="GoneRatePerSecond"/> x dt, eased in over
        /// <see cref="GoneEaseSeconds"/> from age <c>GoneStart + GonePerThickness x thickness</c>. Thin blood goes first.
        /// </summary>
        internal static float WearAmount(float thickness, float ageSeconds, float dt) =>
            GoneRatePerSecond * NonNegative(dt) * SmoothStep((ageSeconds - GoneStartSeconds - GonePerThicknessSeconds * thickness) / GoneEaseSeconds);

        /// <summary><c>p</c> for a frame of <paramref name="dt"/> seconds: dt x <see cref="StepsPerSecond"/>, so a rule pv applies once per 1/60 s step is the same per second at any frame rate. 0 for a negative or NaN dt.</summary>
        internal static float StepPower(float dt) => NonNegative(dt) * StepsPerSecond;

        /// <summary>How hard rain of <paramref name="height"/> (the levelled rain height, 0..1) acts on blood: 0 at or below <see cref="RainLow"/>, 1 at or above <see cref="RainHigh"/>, linear between. NaN reads as dry.</summary>
        internal static float RainLevel(float height) => Clamp01((height - RainLow) / (RainHigh - RainLow));

        /// <summary>
        /// Frame heights blood is carried down in <paramref name="dt"/> seconds: <c>(0.22 x level + 0.012 x wet) x dt</c>
        /// (pv:1213). The paint pass reads the previous canvas this far up the dome's downhill from the texel: straight
        /// above it on flat glass.
        /// </summary>
        internal static float RainShift(float level, float wet, float dt) =>
            (RainDragPerSecond * Clamp01(level) + RainSagPerSecond * Clamp01(wet)) * NonNegative(dt);

        /// <summary>
        /// The UV the rain height is read at for helmet UV (<paramref name="helmetU"/>, <paramref name="helmetV"/>): that
        /// same UV. Since R6-R (#1882) the rain stage publishes its height in helmet space, as the canvas is (the texel at
        /// (u, v) holds the water at helmet (u, v)), so the read needs no transform and follows the helmet as it moves.
        /// <paramref name="offsetU"/>, <paramref name="offsetV"/> and <paramref name="scale"/> (the helmet's offset and
        /// scale) are accepted and deliberately ignored for that reason. They are a live contract, not a leftover: the blood
        /// builder's GPU checks call this with the helmet arguments to get their expected read. The shader's
        /// <c>RainHeightUv</c> is its twin.
        /// </summary>
        internal static void RainHeightCoordinate(float helmetU, float helmetV, float offsetU, float offsetV, float scale, out float u, out float v)
        {
            u = helmetU;
            v = helmetV;
        }

        /// <summary>1 where helmet UV (<paramref name="helmetU"/>, <paramref name="helmetV"/>) lies on the canvas (0..1 both ways, edges included), else 0: the composite reads no blood outside it.</summary>
        internal static float CanvasCoverage(float helmetU, float helmetV) =>
            helmetU >= 0f && helmetU <= 1f && helmetV >= 0f && helmetV <= 1f ? 1f : 0f;

        /// <summary>1 for a paint read of the previous canvas at helmet v <paramref name="readV"/> up to the top edge, 0 above it: nothing is carried in from above the top row.</summary>
        internal static float ReadKeep(float readV) => readV <= 1f ? 1f : 0f;

        /// <summary>
        /// The paint pass for one texel before its stamps (note section 1, Paint 1-5): <paramref name="read"/> is the
        /// previous canvas read at helmet v <paramref name="readV"/> (the texel's v plus <see cref="RainShift"/>), zero in
        /// every channel above the top row (<see cref="ReadKeep"/>); rain at <paramref name="level"/>
        /// (<see cref="RainLevel"/>) washes <c>level x 0.35 x dt</c> off; the wear (<see cref="WearAmount"/>, on the age
        /// just read) takes its share; the age advances by <paramref name="ageStep"/> up to <see cref="AgeCap"/>; the live
        /// bead starts at 0. Thickness never goes below 0.
        /// </summary>
        internal static VisorBloodTexel PaintBase(VisorBloodTexel read, float readV, float level, float dt, float ageStep)
        {
            float keep = ReadKeep(readV);
            float t = NonNegative(dt);
            float thickness = Math.Max(0f, read.Thickness * keep - Clamp01(level) * RainErasePerSecond * t);
            float age = read.Age * keep;
            thickness = Math.Max(0f, thickness - WearAmount(thickness, age, t));
            age = Math.Min(age + NonNegative(ageStep), AgeCap);
            return new VisorBloodTexel(thickness, age, 0f, read.Share * keep);
        }

        /// <summary>
        /// One stamp's commit into a texel (note section 1, Paint 7; pv:1225-1230), its three once-per-step rules restated
        /// per second with <paramref name="p"/> (<see cref="StepPower"/>): where <paramref name="kept"/> is above
        /// <see cref="ShareFloor"/> the creature share moves to <paramref name="mix"/> by <c>1 - (R / (R + kept))^p</c>; the
        /// age is multiplied by <c>(1 - saturate(4 kept) x [kept &gt;= 0.6 R])^p</c>; a <paramref name="live"/> bead moves
        /// the share by <c>1 - (1 - saturate(4 live))^p</c>; then <c>R = max(R, kept)</c> and <c>B = max(B, live)</c>. At
        /// 60 frames a second p is 1 and each rule is pv's own. The powers never give NaN (<see cref="GuardedPow"/>).
        /// </summary>
        internal static void Commit(ref VisorBloodTexel texel, float kept, float live, float mix, float p)
        {
            float r = texel.Thickness;
            if (kept > ShareFloor)
                texel.Share += (mix - texel.Share) * (1f - GuardedPow(r / Math.Max(r + kept, 1e-6f), p));
            float fresh = kept >= AgeResetShare * r ? Clamp01(AgeResetGain * kept) : 0f;
            texel.Age *= GuardedPow(1f - fresh, p);
            texel.Share += (mix - texel.Share) * (1f - GuardedPow(1f - Clamp01(LiveShareGain * live), p));
            texel.Thickness = Math.Max(r, kept);
            texel.Bead = Math.Max(texel.Bead, live);
        }

        /// <summary><paramref name="value"/> to the power <paramref name="p"/> for a base in 0..1: 1 when p is not above 0 (or NaN), 0 for a base not above 0, so neither gives NaN.</summary>
        internal static float GuardedPow(float value, float p)
        {
            if (!(p > 0f))
                return 1f;
            if (!(value > 0f))
                return 0f;
            return (float)Math.Pow(value, p);
        }

        /// <summary>The slope gain for a frame <paramref name="heightPixels"/> high: height / <see cref="StockFrameHeight"/> (1 at the game's 520-high stage).</summary>
        internal static float SlopeGain(float heightPixels) => heightPixels / StockFrameHeight;

        /// <summary>
        /// The composite's thickness slope from its four reads of <c>max(R, B)</c> at ±<see cref="SlopeTexels"/> texels
        /// (x left and right, y down and up), times <paramref name="gain"/> (<see cref="SlopeGain"/>): x right, y up
        /// (pv:1246-1248).
        /// </summary>
        internal static void Slope(float left, float right, float down, float up, float gain, out float gx, out float gy)
        {
            gx = (right - left) * gain;
            gy = (up - down) * gain;
        }

        /// <summary>How wet the blood in a texel looks (gloss and bend): 1 under a live bead; bare glass none; else 1 to <see cref="WetHoldSeconds"/> past its thickness's share, going matte over <see cref="WetSpanSeconds"/> (pv:1242).</summary>
        internal static float Wetness(in VisorBloodTexel texel)
        {
            if (texel.Bead > LiveFloor)
                return 1f;
            if (!(texel.Thickness > LiveFloor))
                return 0f;

            return 1f - SmoothStep((texel.Age - WetPerThicknessSeconds * texel.Thickness - WetHoldSeconds) / WetSpanSeconds);
        }

        /// <summary>How dry the blood in a texel looks (darker, denser, browner): 0 under a live bead, else 0 to <see cref="DryStartSeconds"/> past its thickness's share, fully dry <see cref="DrySpanSeconds"/> later (pv:1243).</summary>
        internal static float Dryness(in VisorBloodTexel texel)
        {
            if (texel.Bead > LiveFloor)
                return 0f;

            return SmoothStep((texel.Age - DryPerThicknessSeconds * texel.Thickness - DryStartSeconds) / DrySpanSeconds);
        }

        /// <summary>
        /// Where the composite reads the frame under a pixel, as an offset from it in frame heights (x right, y up): the
        /// slope times <see cref="Distortion"/> x wetness x <paramref name="keep"/> (1 - rim), each axis within
        /// ±<see cref="Distortion"/> (pv:1249-1251). Divide x by the aspect for screen UV. Under a full rim it is 0.
        /// </summary>
        internal static void BendOffset(float gx, float gy, float wetness, float keep, out float offsetX, out float offsetY)
        {
            float bend = Math.Max(0f, Distortion * wetness * keep);
            offsetX = Clamp(gx * bend, -Distortion, Distortion);
            offsetY = Clamp(gy * bend, -Distortion, Distortion);
        }

        /// <summary>
        /// The composite for one pixel (pv:1233-1270, with the slope scaled by <see cref="SlopeGain"/> for all three of its
        /// users and the output <c>src + (colour - src) x keep</c>): <paramref name="canvas"/> is the canvas read under the
        /// pixel (no blood outside it, <see cref="CanvasCoverage"/>), (<paramref name="gx"/>, <paramref name="gy"/>) its
        /// <see cref="Slope"/>, <paramref name="rim"/> the helmet's cover, and src the frame read at
        /// <see cref="BendOffset"/>. The blood absorbs by thickness (Beer-Lambert, by the mix of human and
        /// <paramref name="creature"/> absorption, darker where the two share a pixel), gives back its body colour lit by a
        /// floor plus the scene, and glints while wet under the key light (<paramref name="keyX"/>, <paramref name="keyY"/>,
        /// <paramref name="keyZ"/>: unit, toward the light in screen space, x right, y up, z toward the eye; the shader's
        /// <c>VisorKeyDirection</c>). Flat glass under a white key: the shader also tilts the highlight's normal by the
        /// dome's curve and tints the highlight by the key's colour, neither of which changes anything at Glass Depth 0
        /// without sun.
        /// </summary>
        internal static void Composite(
            in VisorBloodTexel canvas,
            float gx,
            float gy,
            float rim,
            float srcR,
            float srcG,
            float srcB,
            in VisorBloodOptics creature,
            float keyX,
            float keyY,
            float keyZ,
            out float r,
            out float g,
            out float b)
        {
            float keep = 1f - Clamp01(rim);
            float th = Math.Max(canvas.Thickness, canvas.Bead);
            float wet = Wetness(canvas);
            float dry = Dryness(canvas);
            float mix = Clamp01(canvas.Share);

            float overlap = OverlapDark * 4f * mix * (1f - mix);
            float sigmaR = HumanSigmaR + (creature.SigmaR - HumanSigmaR) * mix + overlap;
            float sigmaG = HumanSigmaG + (creature.SigmaG - HumanSigmaG) * mix + overlap;
            float sigmaB = HumanSigmaB + (creature.SigmaB - HumanSigmaB) * mix + overlap;
            float bodyR = (HumanBodyR + (creature.BodyR - HumanBodyR) * mix) * (1f + (DryBodyR - 1f) * dry);
            float bodyG = (HumanBodyG + (creature.BodyG - HumanBodyG) * mix) * (1f + (DryBodyG - 1f) * dry);
            float bodyB = (HumanBodyB + (creature.BodyB - HumanBodyB) * mix) * (1f + (DryBodyB - 1f) * dry);

            float slope = (float)Math.Sqrt(gx * gx + gy * gy);
            float depth = th * Density * (1f + DryDenser * dry) * (1f + EdgeDark * Clamp01(slope * EdgeSlopeGain));
            float luma = srcR * LumaR + srcG * LumaG + srcB * LumaB;
            float lit = (AmbientFloor + AmbientScene * luma)
                * (1f - (float)Math.Exp(-th * BodyK)) * (1f - BodyDeep * SmoothStep((th - BodyDeepFrom) / (1f - BodyDeepFrom)));

            Halfway(keyX, keyY, keyZ, out float hx, out float hy, out float hz);
            float nx = -gx * NormalGain;
            float ny = -gy * NormalGain;
            float nz = 1f / (float)Math.Sqrt(nx * nx + ny * ny + 1f);
            float ndh = Clamp01((nx * hx + ny * hy + hz) * nz);
            float spec = (float)Math.Pow(ndh, SpecPower) * SpecGain * wet * Clamp01(th * SpecThicknessGain) * (SpecFloor + luma);

            float colourR = srcR * (float)Math.Exp(-depth * sigmaR) + bodyR * lit + spec;
            float colourG = srcG * (float)Math.Exp(-depth * sigmaG) + bodyG * lit + spec;
            float colourB = srcB * (float)Math.Exp(-depth * sigmaB) + bodyB * lit + spec;
            r = srcR + (colourR - srcR) * keep;
            g = srcG + (colourG - srcG) * keep;
            b = srcB + (colourB - srcB) * keep;
        }

        /// <summary>
        /// The unit halfway vector (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>) between the key
        /// light (<paramref name="keyX"/>, <paramref name="keyY"/>, <paramref name="keyZ"/>, unit) and the view (0, 0, 1)
        /// (pv:1062): <see cref="Composite"/>'s highlight is brightest where the blood's normal points along it.
        /// </summary>
        internal static void Halfway(float keyX, float keyY, float keyZ, out float x, out float y, out float z)
        {
            double hx = keyX;
            double hy = keyY;
            double hz = keyZ + 1.0;
            double length = Math.Sqrt(hx * hx + hy * hy + hz * hz);
            x = (float)(hx / length);
            y = (float)(hy / length);
            z = (float)(hz / length);
        }

        // pv's rng.uniform about a centre: the centre turned up to `span` either way by a 0..1 roll.
        private static float Turn(float centre, float span, float roll) => centre + (Clamp01(roll) * 2f - 1f) * span;

        private static VisorBloodMapRequest Spray(int map, float size, float rotation, float strength, float spreadSeconds) =>
            new VisorBloodMapRequest
            {
                Map = map,
                Size = size,
                Rotation = rotation,
                Strength = strength,
                SpreadSeconds = spreadSeconds,
            };

        // A near gib's follow-up spray: `along` frame heights along the travel, drifted in y, later by `delay`.
        private static VisorBloodMapRequest FollowUp(int map, float angle, float along, float size, float delay, float driftRoll, float turnRoll)
        {
            VisorBloodMapRequest follow = Spray(map, size, Turn(angle, GibFollowTurn, turnRoll), GibFollowStrength, GibFollowSpreadSeconds);
            follow.OffsetX = (float)Math.Cos(angle) * along;
            follow.OffsetY = (float)Math.Sin(angle) * along + Turn(0f, GibFollowDrift, driftRoll);
            follow.DelaySeconds = delay;
            return follow;
        }

        private static float NonNegative(float value) => value > 0f ? value : 0f;

        // smoothstep(0, 1, t).
        private static float SmoothStep(float t)
        {
            float x = Clamp01(t);
            return x * x * (3f - 2f * x);
        }

        private static float Clamp(float value, float min, float max) => value < min ? min : value > max ? max : value;

        private static float Clamp01(float value)
        {
            if (float.IsNaN(value) || value <= 0f)
                return 0f;
            return value >= 1f ? 1f : value;
        }
    }
}
