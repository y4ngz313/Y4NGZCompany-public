using System;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R6-F): where the visor fog sits, as plain float math, engine-free so the regression rows run it. The fog
    /// arrives along an arrive order (0 fogs first) as the peak haze grows and clears along a clear order (0 clears
    /// first) as the haze falls below that peak. For weather fog both orders mix the live soft rim joined with the glass
    /// edge (the helmet and the glass edge fog first and dry last) with the authored map's character; steam arrives along the valve side's map. The
    /// static noise rags both fronts, so islands of dense noise arrive first and clear last. The source and its side
    /// latch only while the glass is clear. It also holds the steam bloom one shot, the breath front and the wet band on
    /// every fog front. The shader mirrors these term for term. Inputs are sanitised: NaN reads as 0 unless stated,
    /// inputs clamp, and an invalid step changes nothing.
    /// </summary>
    internal static class VisorFogFrontModel
    {
        internal const float FrontDepth = 0.5f; // order range behind the arrive front over which the fog thickens to full
        internal const float FrontEdge = 0.30f; // order range over which the leading edge fades in
        internal const float FrontEdgeOpacity = 0.35f; // fog amount right behind the leading edge, before it thickens
        internal const float FrontRagged = 0.12f; // how far the noise pushes a front, in order range
        internal const float ClearDepth = 0.35f; // order range behind the clear front over which the fog thins to nothing

        // Soft rim, glass edge and order mix (the helmet tie; rimNear is 1 at the helmet or the glass edge, 0 toward the glass centre)
        internal const float SoftRimGain = 1.4f; // soft rim to rimNear gain: about 0.89 on the glass touching the top band at the centre, 0.55 at 0.1 frame heights below it
        internal const float RimOrderShare = 0.65f; // share of the arrive and clear order that comes from the live rim; the rest is the authored map
        internal const float GlassEdgeReach = 0.40f; // frame heights from the glass edge at which the edge term has faded to 0
        internal const float GlassEdgeSideGap = 0.10f; // frame heights the glass runs on past the left and right edges of the view
        internal const float GlassEdgeBottomGap = 0.06f; // frame heights the glass runs on past the bottom edge of the view
        internal const float GlassEdgeTopGap = 0.03f; // frame heights the glass runs on past the top edge of the view

        // Steam bloom one shot (bloom seconds below 0: not playing)
        internal const float BloomRiseSeconds = 0.3f; // seconds for the bloom front to cross the glass
        internal const float BloomDrySeconds = 2.5f; // seconds for the bloom to dry back, thin edge first
        internal const float BloomSeconds = BloomRiseSeconds + BloomDrySeconds; // play time of the one shot, seconds
        internal const float BloomReach = 1f; // furthest order the bloom front reaches, in order range
        internal const float BloomOpacity = 0.9f; // fog density of the bloom where it is full
        internal const float BloomRearmIntensity = 0.3f; // steam intensity at or under which the one shot re-arms

        // Breath front on the breath order (0 at the mouth, 1 at and outside the patch edge)
        internal const float BreathReach = 1f; // furthest breath order the breath front reaches: order 1 never fogs
        internal const float BreathRectCentreU = 0.5f; // breath patch centre across, helmet UV
        internal const float BreathRectCentreV = 0.18f; // breath patch centre up, helmet UV: the lower part sits under the chin piece on purpose, so the patch comes out from behind it
        internal const float BreathRectWidth = 0.6f; // breath patch width, frame heights (0.363 in UV at 860 x 520)
        internal const float BreathRectHeight = 0.3f; // breath patch height, frame heights

        // Wet edge (a thin band on every fog front, read from the cover before the grain)
        internal const float EdgePeakCover = 0.20f; // fog cover where the wet band is strongest
        internal const float EdgeEndCover = 0.55f; // fog cover from which there is no band
        internal const float EdgeBendPerSlope = 0.0004f; // scene read offset per unit of cover slope (cover per frame height) at the band's peak, frame heights
        internal const float EdgeBendMax = 0.005f; // the most the band bends the scene read, frame heights
        internal const float EdgeHighlight = 0.15f; // highlight gain at the band's peak
        internal const float EdgeHighlightScene = 0.6f; // share of the blurred scene in the highlight (the glow adds in full)
        internal const float EdgeRimFadeStart = 0.5f; // rimNear where the offset and highlight start to fade
        internal const float EdgeRimFadeEnd = 0.85f; // rimNear from which the offset and highlight are 0

        /// <summary>
        /// The highest haze since the glass was last clear: holds while the haze falls and resets to 0 once the haze is
        /// at or under <see cref="VisorFogModel.ActiveEpsilon"/>.
        /// </summary>
        internal static float StepPeak(float peak, float haze)
        {
            haze = VisorFogModel.Clamp01(haze);
            return haze > VisorFogModel.ActiveEpsilon ? Math.Max(VisorFogModel.Clamp01(peak), haze) : 0f;
        }

        /// <summary>How far the haze has fallen from its peak: 0 at the peak, 1 with no haze left, 0 without a peak.</summary>
        internal static float ClearProgress(float peak, float haze)
        {
            peak = VisorFogModel.Clamp01(peak);
            if (!(peak > VisorFogModel.ActiveEpsilon))
                return 0f;
            return VisorFogModel.Clamp01(1f - VisorFogModel.Clamp01(haze) / peak);
        }

        /// <summary>The arrive front in order range: 0 at no peak, 1 + <see cref="FrontDepth"/> at full peak so every order thickens to full.</summary>
        internal static float ArriveFront(float peak) => VisorFogModel.Clamp01(peak) * (1f + FrontDepth);

        /// <summary>The clear front in order range: 0 at no clearing, 1 + <see cref="ClearDepth"/> when fully cleared so every order thins to nothing.</summary>
        internal static float ClearFront(float clearProgress) => VisorFogModel.Clamp01(clearProgress) * (1f + ClearDepth);

        /// <summary>An order pushed back by the noise: bright noise reaches the front later. Stays in [0, 1].</summary>
        internal static float RaggedOrder(float order, float noise) =>
            (VisorFogModel.Clamp01(order) + FrontRagged * VisorFogModel.Clamp01(noise)) / (1f + FrontRagged);

        /// <summary>
        /// How fogged an order is behind the arrive front: fades in over <see cref="FrontEdge"/> to
        /// <see cref="FrontEdgeOpacity"/>, then thickens to 1 over <see cref="FrontDepth"/>. Not arrived (0) for NaN.
        /// </summary>
        internal static float Arrived(float arriveFront, float raggedOrder)
        {
            float x = arriveFront - raggedOrder;
            return VisorFogModel.SmoothStep(0f, FrontEdge, x)
                * Lerp(FrontEdgeOpacity, 1f, VisorFogModel.SmoothStep(0f, FrontDepth, x));
        }

        /// <summary>How cleared an order is behind the clear front: thins to fully cleared over <see cref="ClearDepth"/>. Not cleared (0) for NaN.</summary>
        internal static float Cleared(float clearFront, float raggedOrder) =>
            VisorFogModel.SmoothStep(0f, ClearDepth, clearFront - raggedOrder);

        /// <summary>
        /// The fog amount at a pixel in [0, 1]: arrived along its arrive order and not yet cleared along its clear order.
        /// The noise rags the clear front the other way, so the islands that arrived first clear last.
        /// </summary>
        internal static float Amount(float arriveFront, float clearFront, float arriveOrder, float clearOrder, float noise)
        {
            noise = VisorFogModel.Clamp01(noise);
            return Arrived(arriveFront, RaggedOrder(arriveOrder, noise))
                * (1f - Cleared(clearFront, RaggedOrder(clearOrder, 1f - noise)));
        }

        /// <summary>Steam leads the arrival (side map) when it is above Foggy weather's haze, or above 0 without it.</summary>
        internal static bool SteamLeads(float steamIntensity, bool foggyHaze) =>
            VisorFogModel.Clamp01(steamIntensity) > (foggyHaze ? VisorFogModel.FoggyIntensity : 0f);

        /// <summary>The arrive source (true: the steam side map): follows <see cref="SteamLeads"/> while the glass is clear, held otherwise.</summary>
        internal static bool LatchSteamSource(bool current, float peak, float steamIntensity, bool foggyHaze) =>
            peak > VisorFogModel.ActiveEpsilon ? current : SteamLeads(steamIntensity, foggyHaze);

        /// <summary>The valve is on the right: dot(camera right, valve - camera) above 0. NaN is not.</summary>
        internal static bool ValveOnRight(float rightDot) => rightDot > 0f;

        /// <summary>The side map's mirror: follows the valve side while the glass is clear, held otherwise.</summary>
        internal static bool LatchMirror(bool current, float peak, bool valveOnRight) =>
            peak > VisorFogModel.ActiveEpsilon ? current : valveOnRight;

        /// <summary>The u the side map reads: mirrored for a valve on the right. u clamps to [0, 1].</summary>
        internal static float SideU(float u, bool mirrored)
        {
            u = VisorFogModel.Clamp01(u);
            return mirrored ? 1f - u : u;
        }

        /// <summary>
        /// How near the helmet edge a pixel is by the soft rim alone: the soft rim times <see cref="SoftRimGain"/>,
        /// clamped to [0, 1]; 0 toward the glass centre. The rimNear of rim source None, where the glass edge is not used.
        /// </summary>
        internal static float RimNear(float softRim) => VisorFogModel.Clamp01(softRim * SoftRimGain);

        /// <summary>
        /// How near the rim a pixel is with a rim source: the larger of the soft rim's <see cref="RimNear(float)"/> and the
        /// <see cref="GlassEdgeNear"/> at helmet UV (u, v), so neither source is ever undercut.
        /// </summary>
        internal static float RimNear(float softRim, float u, float v, float aspect) =>
            Math.Max(RimNear(softRim), GlassEdgeNear(u, v, aspect));

        /// <summary>
        /// How near the glass edge past the view a pixel is, needing no texture: d, the distance in frame heights to the
        /// nearest of the side, bottom and top glass edges (each beyond the view by its gap), gives
        /// (1 - Clamp01(d / <see cref="GlassEdgeReach"/>))², 0 from the reach on. (u, v) are helmet UV, v up; NaN reads as
        /// 0 and a non-positive or non-finite aspect as 1.
        /// </summary>
        internal static float GlassEdgeNear(float u, float v, float aspect)
        {
            if (float.IsNaN(u))
                u = 0f;
            if (float.IsNaN(v))
                v = 0f;
            if (!VisorFogModel.IsPositiveFinite(aspect))
                aspect = 1f;

            float side = Math.Min(u, 1f - u) * aspect + GlassEdgeSideGap;
            float bottom = v + GlassEdgeBottomGap;
            float top = 1f - v + GlassEdgeTopGap;
            float near = 1f - VisorFogModel.Clamp01(Math.Min(side, Math.Min(bottom, top)) / GlassEdgeReach);
            return near * near;
        }

        /// <summary>The live rim's share of the orders: <see cref="RimOrderShare"/> with a rim source, 0 without (the authored map alone).</summary>
        internal static float RimShare(bool hasRim) => hasRim ? RimOrderShare : 0f;

        /// <summary>
        /// The weather arrive order: 1 - rimNear mixed with the map by the rim share (clamped to [0, 1], NaN as 0), in
        /// [0, 1]. It falls toward the helmet edge, so the rim fogs first; at share 0 it is the map.
        /// </summary>
        internal static float ArriveOrder(float rimNear, float map, float rimShare)
        {
            float share = VisorFogModel.Clamp01(rimShare);
            return VisorFogModel.Clamp01((1f - VisorFogModel.Clamp01(rimNear)) * share + VisorFogModel.Clamp01(map) * (1f - share));
        }

        /// <summary>
        /// The clear order: rimNear mixed with the map by the rim share (clamped to [0, 1], NaN as 0), in [0, 1]. It rises
        /// toward the helmet edge, so the rim dries last; at share 0 it is the map.
        /// </summary>
        internal static float ClearOrder(float rimNear, float map, float rimShare)
        {
            float share = VisorFogModel.Clamp01(rimShare);
            return VisorFogModel.Clamp01(VisorFogModel.Clamp01(rimNear) * share + VisorFogModel.Clamp01(map) * (1f - share));
        }

        /// <summary>The steam bloom plays while its seconds are in [0, <see cref="BloomSeconds"/>); -1 (or NaN) is not playing.</summary>
        internal static bool BloomPlaying(float bloomSeconds) => bloomSeconds >= 0f && bloomSeconds < BloomSeconds;

        /// <summary>
        /// One step of the steam bloom one shot. Armed with steam at or above
        /// <see cref="VisorFogModel.DenseSteamIntensity"/>: disarms, starts at 0 and returns true. Otherwise a playing
        /// bloom advances by the step and ends (seconds -1) at <see cref="BloomSeconds"/>, and a disarmed, finished bloom
        /// re-arms once the steam is at or under <see cref="BloomRearmIntensity"/>. NaN steam reads as 0; an invalid step
        /// neither triggers, advances nor re-arms. Returns whether it triggered this step.
        /// </summary>
        internal static bool StepBloom(ref bool armed, ref float bloomSeconds, float steamIntensity, float deltaTime)
        {
            if (!BloomPlaying(bloomSeconds))
                bloomSeconds = -1f;
            if (!VisorFogModel.IsPositiveFinite(deltaTime))
                return false;

            steamIntensity = VisorFogModel.Clamp01(steamIntensity);
            if (armed && steamIntensity >= VisorFogModel.DenseSteamIntensity)
            {
                armed = false;
                bloomSeconds = 0f;
                return true;
            }

            if (bloomSeconds >= 0f)
            {
                bloomSeconds += deltaTime;
                if (!BloomPlaying(bloomSeconds))
                    bloomSeconds = -1f;
            }
            else if (!armed && steamIntensity <= BloomRearmIntensity)
            {
                armed = true;
            }

            return false;
        }

        /// <summary>
        /// The bloom front in order range: rises to <see cref="BloomReach"/> over <see cref="BloomRiseSeconds"/>, then
        /// falls back to 0 by <see cref="BloomSeconds"/>, so the far, thin edge dries first; 0 when not playing.
        /// </summary>
        internal static float BloomFront(float bloomSeconds) =>
            BloomPlaying(bloomSeconds)
                ? BloomReach * VisorFogModel.SmoothStep(0f, BloomRiseSeconds, bloomSeconds)
                    * (1f - VisorFogModel.SmoothStep(BloomRiseSeconds, BloomSeconds, bloomSeconds))
                : 0f;

        /// <summary>
        /// The breath front in breath-order range: rises to <see cref="BreathReach"/> by
        /// <see cref="VisorFogModel.BreathExhaleEnd"/>, then falls back to 0 by <see cref="VisorFogModel.BreathClearAt"/>,
        /// so the patch edge dries first and the mouth last. The phase clamps to [0, 1], NaN as 0.
        /// </summary>
        internal static float BreathFront(float breathPhase01)
        {
            float phase = VisorFogModel.Clamp01(breathPhase01);
            return BreathReach * VisorFogModel.SmoothStep(0f, VisorFogModel.BreathExhaleEnd, phase)
                * (1f - VisorFogModel.SmoothStep(VisorFogModel.BreathExhaleEnd, VisorFogModel.BreathClearAt, phase));
        }

        /// <summary>The breath patch's density where it is full: the envelope (clamped to [0, 1], NaN as 0) times <see cref="VisorFogModel.BreathStrength"/>.</summary>
        internal static float BreathWeight(float envelope) => VisorFogModel.Clamp01(envelope) * VisorFogModel.BreathStrength;

        /// <summary>
        /// The steam bloom's fog layer: <see cref="BloomOpacity"/> of how far the bloom front has arrived along the side
        /// order ragged by the noise, scaled by the strength and clamped to [0, 1].
        /// </summary>
        internal static float BloomLayer(float bloomFront, float sideOrder, float noise, float strength) =>
            VisorFogModel.Clamp01(VisorFogModel.Strength(strength) * BloomOpacity * Arrived(bloomFront, RaggedOrder(sideOrder, noise)));

        /// <summary>
        /// The breath patch's fog layer at helmet UV (u, v): inside <see cref="BreathRect"/>, the weight of how far the
        /// breath front has arrived along the breath order there (not ragged), scaled by the strength and clamped to
        /// [0, 1]; 0 outside the rect. <paramref name="breathOrder"/> is the breath order map's value at the cell.
        /// </summary>
        internal static float BreathLayer(float u, float v, float aspect, float breathOrder, float breathFront, float weight, float strength)
        {
            BreathRect(aspect, out float u0, out float v0, out float width, out float height);
            float cellU = (u - u0) / width;
            float cellV = (v - v0) / height;
            if (!(cellU >= 0f && cellU <= 1f && cellV >= 0f && cellV <= 1f))
                return 0f;
            return VisorFogModel.Clamp01(VisorFogModel.Strength(strength) * VisorFogModel.Clamp01(weight) * Arrived(breathFront, breathOrder));
        }

        /// <summary>
        /// The breath patch's helmet-UV rectangle: <see cref="BreathRectWidth"/> by <see cref="BreathRectHeight"/> frame
        /// heights, centred on (<see cref="BreathRectCentreU"/>, <see cref="BreathRectCentreV"/>). A non-positive or
        /// non-finite aspect reads as 1.
        /// </summary>
        internal static void BreathRect(float aspect, out float u0, out float v0, out float width, out float height)
        {
            width = BreathRectWidth / (VisorFogModel.IsPositiveFinite(aspect) ? aspect : 1f);
            height = BreathRectHeight;
            u0 = BreathRectCentreU - width / 2f;
            v0 = BreathRectCentreV - height / 2f;
        }

        /// <summary>
        /// The wet band on a fog front, read from the cover before the grain (<see cref="VisorFogModel.Cover"/>): 0 with no
        /// fog, strongest at <see cref="EdgePeakCover"/>, gone from <see cref="EdgeEndCover"/>, faded out below strength 1.
        /// NaN cover reads as 0.
        /// </summary>
        internal static float WetEdge(float cover, float strength) =>
            VisorFogModel.SmoothStep(0f, EdgePeakCover, cover)
            * (1f - VisorFogModel.SmoothStep(EdgePeakCover, EdgeEndCover, cover))
            * Math.Min(1f, VisorFogModel.Strength(strength));

        /// <summary>
        /// How far a full band bends the scene read for a cover slope (cover per frame height): the slope times
        /// <see cref="EdgeBendPerSlope"/>, at most <see cref="EdgeBendMax"/> frame heights; 0 for no (or a NaN) slope.
        /// </summary>
        internal static float EdgeBendLength(float slope) =>
            slope > 0f ? Math.Min(slope * EdgeBendPerSlope, EdgeBendMax) : 0f;

        /// <summary>
        /// The wet edge's scene read offset in frame heights: along the cover's gradient (cover per frame height), its
        /// length <see cref="EdgeBendLength"/> of the slope times the band and the rim fade (both clamped to [0, 1]).
        /// A zero or non-finite gradient gives no bend.
        /// </summary>
        internal static void EdgeBend(float gradientX, float gradientY, float band, float rimFade, out float bendX, out float bendY)
        {
            bendX = 0f;
            bendY = 0f;
            if (!VisorFogModel.IsFinite(gradientX) || !VisorFogModel.IsFinite(gradientY))
                return;

            float slope = (float)Math.Sqrt(gradientX * gradientX + gradientY * gradientY);
            if (!VisorFogModel.IsPositiveFinite(slope))
                return;

            float perGradient = EdgeBendLength(slope) * VisorFogModel.Clamp01(band) * VisorFogModel.Clamp01(rimFade) / slope;
            bendX = gradientX * perGradient;
            bendY = gradientY * perGradient;
        }

        /// <summary>
        /// The light the wet band catches, per colour channel: band times <see cref="EdgeHighlight"/> times
        /// (<see cref="EdgeHighlightScene"/> of the blurred scene plus the glow) times the rim fade. The band and the fade
        /// clamp to [0, 1]; a negative or NaN scene or glow reads as 0.
        /// </summary>
        internal static float EdgeLight(float band, float rimFade, float scene, float glow) =>
            VisorFogModel.Clamp01(band) * EdgeHighlight
            * (EdgeHighlightScene * (scene > 0f ? scene : 0f) + (glow > 0f ? glow : 0f))
            * VisorFogModel.Clamp01(rimFade);

        /// <summary>
        /// The wet edge's fade near the helmet: 1 up to <see cref="EdgeRimFadeStart"/>, 0 from <see cref="EdgeRimFadeEnd"/>,
        /// so the bend and the light stay off the glass right beside the helmet. NaN rimNear reads as 0.
        /// </summary>
        internal static float EdgeRimFade(float rimNear) =>
            1f - VisorFogModel.SmoothStep(EdgeRimFadeStart, EdgeRimFadeEnd, rimNear);

        private static float Lerp(float a, float b, float t) => a * (1f - t) + b * t;
    }
}
