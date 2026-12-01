using System;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R6-R): the engine-free twin of the visor rain shaders, the CPU reference the regression rows test and a later
    /// GPU check compares the real shaders with, pixel by pixel. It ports the mock's <c>Rain.height</c> (the dome of one
    /// drop, the trail capsule, the levels) and <c>Rain.composite</c> (fine beads, the bend, the turn, the ring, the glint
    /// and the final mix; <c>runtime-assets/source/ui-visor/preview-visor.py</c> 1527-1785) with the shader-side forms of
    /// design note R6R-design-gate.md section 5; the ring is darkest on the side away from the key light and a rim light
    /// brightens the side facing it. Plain float maths over "read this texture here" delegates, so no
    /// UnityEngine and nothing allocated per pixel; C# 9. Drop positions and distances are in frame heights (a U delta times
    /// the aspect) and uv is y up, like <see cref="VisorRainModel"/>; the mock's pixel space is y down, which only matters
    /// where <see cref="DropHeight"/> maps the angle.
    /// </summary>
    internal static class VisorRainLookModel
    {
        // Height target: blur and levels (the mock's RAIN_BLUR_SIGMA, RAIN_IN_BLACK, RAIN_OUT_BLACK, RAIN_OUT_WHITE).
        internal const float BlurSigma = 1f; // blur sigma over the height target, in half-size texels
        internal const float LevelsInBlack = VisorRainModel.LevelsInBlack; // height at or below this is dry (0); VisorRainModel holds the one value, which the trail's visible floor reads too
        internal const float LevelsInWhite = 1f; // height at this maps to the out-white
        internal const float LevelsOutBlack = 6f / 255f; // level just above the in-black
        internal const float LevelsOutWhite = 220f / 255f; // level at the in-white

        // A drop's outline: r(a) = r (1 + LobeA cos(2a + seed) + LobeB cos(3a + 1.7 seed) + sag cos(a)).
        internal const float LobeA = 0.10f; // amplitude of the first slow lobe (two humps)
        internal const float LobeB = 0.06f; // amplitude of the second slow lobe (three humps)
        internal const float LobeAFrequency = 2f; // humps of the first lobe: the angle's factor in 2a + seed
        internal const float LobeBFrequency = 3f; // humps of the second lobe: the angle's factor in 3a + 1.7 seed
        internal const float LobeBSeedFactor = 1.7f; // the second lobe's phase is this times the seed

        // Composite (the mock's RAIN_DISTORTION ... RAIN_GLINT_LUM).
        internal const float Distortion = 0.2f; // a bend of 1 moves the read this many frame heights
        internal const float SlopeScalePerReference = 3f; // slope scale at the reference stage height ...
        internal const float SlopeReferenceHeight = 520f; // ... the stock stage height, in pixels: scale = 3 x stage height / 520
        internal const float TileSpan = 0.55f; // the bead tile covers this many frame heights
        internal const float TileBend = 0.18f; // a fine bead bends the view this much of a large drop's bend
        internal const float Wipe = 14f; // water this high (1 / 14) has taken the fine beads with it
        internal const float ThresholdSoftness = 0.03f; // half width of the smoothstep a bead's threshold crosses
        internal const float DryFactor = 1.03f; // drying x this is the threshold the beads have dried below
        internal const float NoBeadCut = 0.985f; // a tile texel with a threshold from this up never holds a bead
        internal const float FootprintGain = 16f; // water = saturate(height x this): how much of a pixel a drop covers
        internal const float BendFullHeight = 0.6f; // water this high bends the view in full; lower water bends less
        internal const float LightGain = 2.5f; // a large drop is lit as if this much steeper than its height slope
        internal const float SteepCap = 0.999f; // the lit slope's length never reaches 1, so its z stays real
        internal const float RingFrom = 0.62f; // lit slope length where the dark ring starts
        internal const float RingTo = 0.97f; // lit slope length where the dark ring is full
        internal const float RingDark = 0.35f; // how dark the full ring is
        internal const float TileRing = 0.85f; // a fine bead's ring is this much of a large drop's
        internal const float RingSideFloor = 0.3f; // share of the dark ring on a drop's sides and on its side facing the key; the side facing away gets it in full
        internal const float KeySideFloor = 0.35f; // the key's lean across the screen counts as at least this long, so a key near the eye's axis lights no side in full
        internal const float RimLight = 0.5f; // the edge facing the key shows what is behind it up to this much brighter
        internal const float RimFloor = 0.08f; // the rim light brightens at least this colour, so an edge facing the key reads in the dark
        internal const float GlintPower = 48f; // sharpness of the glint
        internal const float GlintFloor = 0.12f; // the glint's share on black ground
        internal const float GlintLuminanceGain = 3f; // the glint grows with the bent colour's luminance, saturating at 1 / this
        internal const float GlintSteepGain = 6f; // the glint fades in over a lit slope this short: saturate(steep x this)
        internal const float TileSize = 512f; // bead tile edge in texels
        internal const float WetnessBase = 0.65f; // local wetness = wetness x (this + WetnessPatchGain x patch)
        internal const float WetnessPatchGain = 0.7f;
        internal const float TileFlat = 128f / 255f; // a flat texel's slope channel: decodes to exactly 0

        internal const float LumaR = 0.2126f; // luminance weights
        internal const float LumaG = 0.7152f;
        internal const float LumaB = 0.0722f;

        // The wetness patch: three sines of the helmet position in frame heights, no read. Each has a wave vector of length
        // 20 rad per frame height (wavelength 0.31, so patches about 0.2 across), at 15, 75 and 135 degrees, and a phase.
        // The shader copies these numbers.
        internal const float PatchKx1 = 19.318517f; // 20 cos 15
        internal const float PatchKy1 = 5.176381f; // 20 sin 15
        internal const float PatchPhase1 = 0.7f;
        internal const float PatchKx2 = 5.176381f; // 20 cos 75
        internal const float PatchKy2 = 19.318517f; // 20 sin 75
        internal const float PatchPhase2 = 2.9f;
        internal const float PatchKx3 = -14.142136f; // 20 cos 135
        internal const float PatchKy3 = 14.142136f; // 20 sin 135
        internal const float PatchPhase3 = 4.4f;

        // The reads the composite makes, and what it needs per frame.

        /// <summary>A colour, linear.</summary>
        internal readonly struct Rgb
        {
            public readonly float R;
            public readonly float G;
            public readonly float B;

            public Rgb(float r, float g, float b)
            {
                R = r;
                G = g;
                B = b;
            }
        }

        /// <summary>The camera frame at a screen uv.</summary>
        internal delegate Rgb ColorRead(float u, float v);

        /// <summary>A one-channel read: the rim mask at a screen uv, or the levelled height at a helmet uv.</summary>
        internal delegate float ScalarRead(float u, float v);

        /// <summary>The bead tile at a tile uv and an explicit mip level: slope in R and G (encoded), threshold in B.</summary>
        internal delegate Rgb TileRead(float u, float v, float lod);

        /// <summary>The four textures the composite reads.</summary>
        internal sealed class Sources
        {
            public readonly ColorRead Frame; // camera frame, screen uv
            public readonly ScalarRead Rim; // rim mask, screen uv: 1 on the helmet
            public readonly ScalarRead Height; // levelled height, helmet uv
            public readonly TileRead Tile; // bead tile, tile uv and mip

            public Sources(ColorRead frame, ScalarRead rim, ScalarRead height, TileRead tile)
            {
                Frame = frame;
                Rim = rim;
                Height = height;
                Tile = tile;
            }
        }

        /// <summary>The per-frame values the composite shader is given.</summary>
        internal struct Uniforms
        {
            public float Aspect; // stage width over height
            public float StageHeight; // stage height in pixels
            public float HeightTexelU; // one height texel in helmet uv
            public float HeightTexelV;
            public float HelmetOffsetU; // helmet offset from the frame centre, uv
            public float HelmetOffsetV;
            public float HelmetScale; // helmet scale on screen, 1 at rest; the twin clamps it (and the offset) like VisorHelmetSpaceModel
            public float Wetness; // 0..1.35 before the patch; see LocalWetness
            public float Dryness; // 0 wet .. 1 dry
            public bool LayerOn; // the bead layer is on this frame: BeadLayerOn(Wetness, Dryness)
            public float TileLod; // explicit tile mip: TileLod(StageHeight, HelmetScale)
            public float FrameTexelU; // one frame texel in screen uv (1 / frame width): bent reads keep half a texel inside 0..1
            public float FrameTexelV; // 1 / frame height
        }

        // The dome of one drop and of a trail.

        /// <summary>
        /// The dome of one GPU drop at an offset (dx, dy) from its centre, in frame heights, uv y up. Radius, Height, Angle,
        /// Stretch, Seed and Sag are the GPU fields. Angle is atan2(dirY, dirX) of the way the drop points; the mock's pixel
        /// space is y down, so along = d . dir and across = dx dirY - dy dirX (the mock's (along, across) of the pixel offset
        /// (dx, -dy) over the pointing (dirX, -dirY)). At rest a drop points straight down, so its fuller half (cos a &gt; 0,
        /// Sag) is the lower half on screen. Behind (along &lt; 0) a run is drawn out by Stretch.
        /// </summary>
        internal static float DropHeight(float dx, float dy, float radius, float height, float angle, float stretch, float seed, float sag)
        {
            float c = MathF.Cos(angle);
            float s = MathF.Sin(angle);
            float along = dx * c + dy * s;
            float across = dx * s - dy * c;
            if (along < 0f)
                along /= stretch;

            float a = MathF.Atan2(across, along);
            float rr = radius * (1f + LobeA * MathF.Cos(LobeAFrequency * a + seed)
                + LobeB * MathF.Cos(LobeBFrequency * a + LobeBSeedFactor * seed)
                + sag * MathF.Cos(a));
            return Dome(along * along + across * across, rr, height);
        }

        /// <summary>The sine and cosine of the two seed terms the trig-free form needs (the shader computes them per vertex).</summary>
        internal static void SeedTerms(float seed, out float sinSeed, out float cosSeed, out float sinSeed17, out float cosSeed17)
        {
            float seed17 = LobeBSeedFactor * seed;
            sinSeed = MathF.Sin(seed);
            cosSeed = MathF.Cos(seed);
            sinSeed17 = MathF.Sin(seed17);
            cosSeed17 = MathF.Cos(seed17);
        }

        /// <summary>
        /// <see cref="DropHeight"/> without a per-pixel trig call, as the shader computes it: (dirX, dirY) is the unit pointing
        /// (cos Angle, sin Angle) and the seed terms come from <see cref="SeedTerms"/>; cos(2a + s) and cos(3a + 1.7 s) come
        /// from the unit direction to the pixel by the multiple-angle identities.
        /// </summary>
        internal static float DropHeightTrigFree(float dx, float dy, float radius, float height, float dirX, float dirY,
            float stretch, float sag, float sinSeed, float cosSeed, float sinSeed17, float cosSeed17)
        {
            float along = dx * dirX + dy * dirY;
            float across = dx * dirY - dy * dirX;
            if (along < 0f)
                along /= stretch;

            float d2 = along * along + across * across;
            if (!(d2 > 0f))
                return radius > 0f ? height : 0f; // the centre: the dome's peak whatever the outline

            float inv = 1f / MathF.Sqrt(d2);
            float cs = along * inv; // cos a
            float sn = across * inv; // sin a
            float cos2 = cs * cs - sn * sn;
            float sin2 = 2f * cs * sn;
            float cos3 = cs * (4f * cs * cs - 3f);
            float sin3 = sn * (3f - 4f * sn * sn);
            float lobeA = cos2 * cosSeed - sin2 * sinSeed; // cos(2a + seed)
            float lobeB = cos3 * cosSeed17 - sin3 * sinSeed17; // cos(3a + 1.7 seed)
            float rr = radius * (1f + LobeA * lobeA + LobeB * lobeB + sag * cs);
            return Dome(d2, rr, height);
        }

        /// <summary>The trail capsule: height x sqrt(saturate(1 - d^2)), d the distance from p to the segment a-b in radii. No pixel-size floor on the radius.</summary>
        internal static float TrailHeight(float px, float py, float ax, float ay, float bx, float by, float radius, float height)
        {
            if (!(radius > 0f))
                return 0f;

            float vx = bx - ax;
            float vy = by - ay;
            float s = Clamp01(((px - ax) * vx + (py - ay) * vy) / MathF.Max(vx * vx + vy * vy, 1e-9f));
            float ex = px - ax - vx * s;
            float ey = py - ay - vy * s;
            float d2 = (ex * ex + ey * ey) / (radius * radius);
            return height * MathF.Sqrt(Clamp01(1f - d2));
        }

        private static float Dome(float distanceSquared, float outline, float height)
        {
            if (!(outline > 0f))
                return 0f;
            return height * MathF.Sqrt(Clamp01(1f - distanceSquared / (outline * outline)));
        }

        // Levels.

        /// <summary>The levels pass: 0 at or below the in-black, else out-black + saturate((h - in-black) / (in-white - in-black)) x (out-white - out-black).</summary>
        internal static float Levels(float h)
        {
            if (h <= LevelsInBlack)
                return 0f;
            return LevelsOutBlack + Clamp01((h - LevelsInBlack) / (LevelsInWhite - LevelsInBlack)) * (LevelsOutWhite - LevelsOutBlack);
        }

        /// <summary>
        /// True on the outermost texel ring of the levelled target (the shader writes 0 there), for a texel centre at (u, v)
        /// and a texel size (texelU, texelV). A texel size of 0 is off: never true.
        /// </summary>
        internal static bool LevelsEdge(float u, float v, float texelU, float texelV) =>
            u < texelU || u > 1f - texelU || v < texelV || v > 1f - texelV;

        // Fine beads.

        /// <summary>A bead tile slope channel from its encoded float (0..1): (value - 128/255) x 2, so a flat texel is exactly 0.</summary>
        internal static float TileSlope(float value) => (value - TileFlat) * 2f;

        /// <summary>A bead tile slope channel from its byte.</summary>
        internal static float TileSlope(byte value) => (value / 255f - TileFlat) * 2f;

        /// <summary>
        /// How wet this part of the glass is relative to the rest: three sines of the helmet position in frame heights (hu x
        /// aspect, hv), no read. 0.5 + (s1 + s2 + s3) / 6, so it lies in 0..1 with mean 0.5.
        /// </summary>
        internal static float Patch(float hu, float hv, float aspect)
        {
            float x = hu * aspect;
            float y = hv;
            float s1 = MathF.Sin(PatchKx1 * x + PatchKy1 * y + PatchPhase1);
            float s2 = MathF.Sin(PatchKx2 * x + PatchKy2 * y + PatchPhase2);
            float s3 = MathF.Sin(PatchKx3 * x + PatchKy3 * y + PatchPhase3);
            return 0.5f + (s1 + s2 + s3) / 6f;
        }

        /// <summary>wetness x (0.65 + 0.7 x patch).</summary>
        internal static float LocalWetness(float wetness, float patch) => wetness * (WetnessBase + WetnessPatchGain * patch);

        /// <summary>
        /// How much of a fine bead with this tile threshold shows: in once the local wetness passes the threshold, out once the
        /// drying passes it, never from the no-bead cut up, wiped by water of height 1 / 14.
        /// </summary>
        internal static float There(float threshold, float localWetness, float dryness, float height)
        {
            float wetIn = SmoothStep(-ThresholdSoftness, ThresholdSoftness, localWetness - threshold);
            float dryOut = SmoothStep(-ThresholdSoftness, ThresholdSoftness, threshold - dryness * DryFactor);
            float bead = threshold < NoBeadCut ? 1f : 0f;
            return wetIn * dryOut * bead * (1f - Clamp01(height * Wipe));
        }

        /// <summary>The bead layer is on while the glass is wet and not yet dry (one per-frame value); off, the shader never reads the tile.</summary>
        internal static bool BeadLayerOn(float wetness, float dryness) => wetness > 0f && dryness < 1f;

        /// <summary>The tile uv of a helmet position: (hu x aspect, hv) / 0.55. Fixed on the helmet, so the beads never move on the glass.</summary>
        internal static void TileUv(float hu, float hv, float aspect, out float tu, out float tv)
        {
            tu = hu * aspect / TileSpan;
            tv = hv / TileSpan;
        }

        /// <summary>The tile mip the composite reads: max(0, log2(512 / (0.55 x stage height x helmet scale))). Takes the CLAMPED helmet scale (<see cref="VisorHelmetSpaceModel.ClampScale"/>), the one the shader is sent.</summary>
        internal static float TileLod(float stageHeight, float helmetScale)
        {
            float texelsPerTile = TileSpan * stageHeight * helmetScale;
            if (!(texelsPerTile > 0f))
                return 0f;
            return MathF.Max(0f, MathF.Log(TileSize / texelsPerTile) / MathF.Log(2f));
        }

        // Helmet space.

        /// <summary>Screen uv to helmet uv (<see cref="VisorHelmetSpaceModel.HelmetCoordinate"/> on each axis).</summary>
        internal static void HelmetUv(float u, float v, float offsetU, float offsetV, float scale, out float hu, out float hv)
        {
            hu = VisorHelmetSpaceModel.HelmetCoordinate(u, offsetU, scale);
            hv = VisorHelmetSpaceModel.HelmetCoordinate(v, offsetV, scale);
        }

        // Light.

        /// <summary>Where a lit slope of length steep is steep enough for the ring and the rim light, 0..1; a fine bead's is <see cref="TileRing"/> of a large drop's.</summary>
        internal static float RingShape(float steep, float there) =>
            SmoothStep(RingFrom, RingTo, steep) * (1f - (1f - TileRing) * there);

        /// <summary>
        /// How much a lean across the screen (leanX, leanY) faces the key light's (keyX, keyY), -1 (away) to 1; the key's
        /// lean counts as at least <see cref="KeySideFloor"/> long. 0 for no lean.
        /// </summary>
        internal static float KeySide(float leanX, float leanY, float keyX, float keyY)
        {
            float keyLength = MathF.Max(MathF.Sqrt(keyX * keyX + keyY * keyY), KeySideFloor);
            float leanLength = MathF.Sqrt(leanX * leanX + leanY * leanY);
            return (leanX * keyX + leanY * keyY) / MathF.Max(leanLength * keyLength, 1e-9f);
        }

        /// <summary>The dark ring of a lit slope of length steep facing the key by side: in full on the side facing away, <see cref="RingSideFloor"/> of it elsewhere.</summary>
        internal static float Ring(float steep, float there, float side) =>
            RingShape(steep, there) * RingDark * (RingSideFloor + (1f - RingSideFloor) * Clamp01(-side));

        /// <summary>The rim light's share of a lit slope of length steep facing the key by side: up to <see cref="RimLight"/> on the side facing it, none away from it.</summary>
        internal static float RimGain(float steep, float there, float side) =>
            RingShape(steep, there) * RimLight * Clamp01(side);

        /// <summary>
        /// The glint of a capped lit slope (litX, litY) of length steep toward the unit key light (keyX, keyY, keyZ; screen
        /// space, x right, y up, z toward the eye), over a bent colour of this luminance.
        /// </summary>
        internal static float Glint(float litX, float litY, float steep, float luminance, float keyX, float keyY, float keyZ)
        {
            float litZ = MathF.Sqrt(1f - steep * steep);
            float facing = Clamp01(litX * keyX + litY * keyY + litZ * keyZ);
            return MathF.Pow(facing, GlintPower) * (GlintFloor + Clamp01(luminance * GlintLuminanceGain)) * Clamp01(steep * GlintSteepGain);
        }

        // The composite.

        /// <summary>
        /// One pixel of the rain composite at screen uv (u, v), lit by the unit key light (keyX, keyY, keyZ), in the shader's
        /// order with its early outs: frame, height; the tile when the layer is on; the frame unchanged when there is no water
        /// and no bead; the slope (4 height reads, only where the height is above 0); the bend and the turn (one rim read,
        /// one frame read, both clamped to the frame's texel centres); the ring, darkest on the side away from the key, the
        /// rim light (what is behind brightened, at least <see cref="RimFloor"/>) on the side facing it and the glint; the
        /// final rim read and the mix. It is the shader on flat glass under a white key: the dome's warp, bend and tilt and
        /// the key's colour are not modelled.
        /// <paramref name="reads"/> is the number of texture reads made: 2 (dry, layer off), 3 (between beads), 6 (a fine
        /// bead alone), 10 (a drop with the layer on).
        /// Flat rule: where the levelled height at the pixel is 0 the height normal is 0, with no neighbour reads, even if a
        /// neighbour texel has water; so a fine-bead pixel beside a drop's edge is bent and lit by the tile alone (6 reads).
        /// </summary>
        internal static Rgb Composite(in Uniforms f, Sources sources, float u, float v, float keyX, float keyY, float keyZ,
            out int reads)
        {
            reads = 0;
            Rgb frame = sources.Frame(u, v);
            reads++;
            // One clamped helmet offset and scale per call, for the helmet uv and the bend alike (the shader is sent the clamped ones).
            float helmetOffsetU = VisorHelmetSpaceModel.ClampOffset(f.HelmetOffsetU);
            float helmetOffsetV = VisorHelmetSpaceModel.ClampOffset(f.HelmetOffsetV);
            float helmetScale = VisorHelmetSpaceModel.ClampScale(f.HelmetScale);
            HelmetUv(u, v, helmetOffsetU, helmetOffsetV, helmetScale, out float hu, out float hv);
            float h = sources.Height(hu, hv);
            reads++;

            float tileX = 0f;
            float tileY = 0f;
            float there = 0f;
            if (f.LayerOn)
            {
                TileUv(hu, hv, f.Aspect, out float tu, out float tv);
                Rgb tile = sources.Tile(tu, tv, f.TileLod);
                reads++;
                tileX = TileSlope(tile.R);
                tileY = TileSlope(tile.G);
                float wet = LocalWetness(f.Wetness, Patch(hu, hv, f.Aspect));
                there = There(tile.B, wet, f.Dryness, h);
            }

            if (h <= 0f && there <= 0f)
                return frame;

            // Large drops: the slope of the height, four neighbours one height texel apart, halved.
            float nx = 0f;
            float ny = 0f;
            if (h > 0f)
            {
                float right = sources.Height(hu + f.HeightTexelU, hv);
                float left = sources.Height(hu - f.HeightTexelU, hv);
                float up = sources.Height(hu, hv + f.HeightTexelV);
                float down = sources.Height(hu, hv - f.HeightTexelV);
                reads += 4;
                float scale = SlopeScalePerReference * f.StageHeight / SlopeReferenceHeight;
                nx = -(right - left) * 0.5f * scale;
                ny = -(up - down) * 0.5f * scale;
                float inv = 1f / MathF.Sqrt(nx * nx + ny * ny + 1f);
                nx *= inv;
                ny *= inv;
            }

            // A drop bends the view in step with its height; a fine bead by its tile slope.
            float grip = Clamp01(h / BendFullHeight);
            float bendX = nx * grip + tileX * there * TileBend;
            float bendY = ny * grip + tileY * there * TileBend;
            float offsetU = bendX * Distortion / f.Aspect * helmetScale;
            float offsetV = bendY * Distortion * helmetScale;

            // A bead never shows the helmet: where the bent read would land on the rim, the bend turns round. Both bent reads
            // (the rim at the bent position, then the frame) keep to the frame's texel centres, as today's shader does.
            float bentU = ClampToTexelCentres(u - offsetU, f.FrameTexelU);
            float bentV = ClampToTexelCentres(v - offsetV, f.FrameTexelV);
            float turn = 1f - 2f * sources.Rim(bentU, bentV);
            reads++;
            Rgb bent = sources.Frame(
                ClampToTexelCentres(u - offsetU * turn, f.FrameTexelU),
                ClampToTexelCentres(v - offsetV * turn, f.FrameTexelV));
            reads++;

            // Light: the ring, darkest on the side away from the key, the rim light on the side facing it, and the glint.
            float litX = nx * LightGain + tileX * there;
            float litY = ny * LightGain + tileY * there;
            float length = MathF.Sqrt(litX * litX + litY * litY);
            float steep = MathF.Min(length, SteepCap);
            float cap = steep / MathF.Max(length, 1e-9f);
            litX *= cap;
            litY *= cap;
            float side = KeySide(litX, litY, keyX, keyY);
            float ring = Ring(steep, there, side);
            float rimGain = RimGain(steep, there, side);
            float luminance = bent.R * LumaR + bent.G * LumaG + bent.B * LumaB;
            float glint = Glint(litX, litY, steep, luminance, keyX, keyY, keyZ);

            float water = MathF.Max(Clamp01(h * FootprintGain), there);
            float rim = sources.Rim(u, v);
            reads++;
            float mix = water * (1f - rim);
            float keep = 1f - ring;
            return new Rgb(
                frame.R + (bent.R * keep + MathF.Max(bent.R, RimFloor) * rimGain + glint - frame.R) * mix,
                frame.G + (bent.G * keep + MathF.Max(bent.G, RimFloor) * rimGain + glint - frame.G) * mix,
                frame.B + (bent.B * keep + MathF.Max(bent.B, RimFloor) * rimGain + glint - frame.B) * mix);
        }

        // Shared maths.

        internal static float Clamp01(float x) => x < 0f ? 0f : x > 1f ? 1f : x;

        /// <summary>A uv coordinate kept to [0.5 texel, 1 - 0.5 texel]: the first and last texel centres of the frame.</summary>
        internal static float ClampToTexelCentres(float x, float texel)
        {
            float low = 0.5f * texel;
            float high = 1f - low;
            return x < low ? low : x > high ? high : x;
        }

        /// <summary>The standard cubic smoothstep, clamped (the shader's smoothstep).</summary>
        internal static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}
