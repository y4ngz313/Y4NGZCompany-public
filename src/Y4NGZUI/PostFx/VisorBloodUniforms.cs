using System;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R6-B): the visor blood shaders' uniforms, the one place that turns the simulation and the frame into the
    /// values <c>visor-blood-paint.shader</c> and <c>visor-blood-composite.shader</c> read, laid out as their headers
    /// document. Per frame it packs the stamps (<see cref="VisorBloodSimModel.GetStamp"/> into three fixed arrays of
    /// <see cref="VisorBloodSimModel.MaxStamps"/>) and the frame's vectors (<see cref="Pack"/>, <see cref="PackFrame"/>)
    /// and binds them (<see cref="BindPaint"/>, <see cref="BindComposite"/>); once per material it sets the models'
    /// constants and the six maps (<see cref="SetPaintConstants"/>, <see cref="SetCompositeConstants"/>). Every value is
    /// a member of <see cref="VisorBloodModel"/>, <see cref="VisorBloodColourModel"/>, <see cref="VisorHelmetSpaceModel"/>
    /// or the simulation. Shared by <c>VisorBloodStage</c> and the bundle builder's GPU checks (the builder compiles
    /// this file beside the engine-free models), so both bind the same values under the same names.
    /// Needs only UnityEngine; packing and binding allocate nothing.
    /// </summary>
    internal sealed class VisorBloodUniforms
    {
        /// <summary><c>_BloodStampA</c> by slot: map (x, y, scale, rotation), run (x0, y0, x1, y1); helmet space, frame heights. Slots past <see cref="StampCount"/> are zero.</summary>
        internal readonly Vector4[] StampA = new Vector4[VisorBloodSimModel.MaxStamps];

        /// <summary><c>_BloodStampB</c> by slot: map (kind 0, map index, strength, front), run (kind 1 moving or 2 rest, half width, thickness, bead radius).</summary>
        internal readonly Vector4[] StampB = new Vector4[VisorBloodSimModel.MaxStamps];

        /// <summary><c>_BloodStampC</c> by slot: (mix, bead flatness, bead thickness, 0).</summary>
        internal readonly Vector4[] StampC = new Vector4[VisorBloodSimModel.MaxStamps];

        /// <summary>Stamps packed, 0..<see cref="VisorBloodSimModel.MaxStamps"/>: the paint applies the first this many (<see cref="Frame"/>.w).</summary>
        internal int StampCount { get; private set; }

        /// <summary>Paint <c>_BloodFrame</c>: aspect, frame height in pixels, map texels, stamp count.</summary>
        internal Vector4 Frame { get; private set; }

        /// <summary>Paint <c>_BloodStep</c>: age step in seconds, dt in seconds, p = dt x 60, age cap.</summary>
        internal Vector4 Step { get; private set; }

        /// <summary>Paint <c>_BloodRainSag</c>: frame heights per second blood sags on glass this wet.</summary>
        internal float RainSag { get; private set; }

        /// <summary>Composite <c>_BloodTexel</c>: 1 / width, 1 / height, width, height of the canvas.</summary>
        internal Vector4 Texel { get; private set; }

        /// <summary>Composite <c>_BloodHelmet</c>: helmet offset u, offset v, scale (sanitised), slope gain.</summary>
        internal Vector4 CompositeHelmet { get; private set; }

        /// <summary>Composite <c>_BloodCreatureSigma</c>: the latest creature blood's absorption, rgb.</summary>
        internal Vector4 CreatureSigma { get; private set; }

        /// <summary>Composite <c>_BloodCreatureBody</c>: the latest creature blood's body colour, rgb linear.</summary>
        internal Vector4 CreatureBody { get; private set; }

        /// <summary>
        /// The stage's frame: the stamps, age step, dt and creature colour of the simulation's last
        /// <see cref="VisorBloodSimModel.Step"/>, the glass <paramref name="wetness"/> and the frame (see
        /// <see cref="PackFrame"/>).
        /// </summary>
        internal void Pack(VisorBloodSimModel sim, float wetness, int width, int height, float mapTexels, float helmetOffsetU,
            float helmetOffsetV, float helmetScale)
        {
            ClearStamps();
            int count = sim.StampCount;
            for (int i = 0; i < count; i++)
            {
                VisorBloodStamp stamp = sim.GetStamp(i);
                AddStamp(in stamp);
            }

            PackFrame(width, height, mapTexels, helmetOffsetU, helmetOffsetV, helmetScale, sim.AgeStep, sim.StepSeconds, wetness,
                sim.Creature);
        }

        /// <summary>
        /// Every per-frame vector but the stamps: a canvas of <paramref name="width"/> x <paramref name="height"/> (the
        /// frame's size, at least 1 each), the maps <paramref name="mapTexels"/> across (<see cref="MapTexels"/>), the
        /// helmet transform sanitised by <see cref="VisorHelmetSpaceModel.ClampOffset"/> and
        /// <see cref="VisorHelmetSpaceModel.ClampScale"/>, the canvas age step <paramref name="ageStep"/> and
        /// <paramref name="dt"/> in seconds, the glass <paramref name="wetness"/> and the <paramref name="creature"/>
        /// blood's optics. The stamp count stays as packed.
        /// </summary>
        internal void PackFrame(int width, int height, float mapTexels, float helmetOffsetU, float helmetOffsetV, float helmetScale,
            float ageStep, float dt, float wetness, in VisorBloodOptics creature)
        {
            int w = Math.Max(1, width);
            int h = Math.Max(1, height);
            float offsetU = VisorHelmetSpaceModel.ClampOffset(helmetOffsetU);
            float offsetV = VisorHelmetSpaceModel.ClampOffset(helmetOffsetV);
            float scale = VisorHelmetSpaceModel.ClampScale(helmetScale);

            Frame = new Vector4((float)w / h, h, mapTexels, StampCount);
            Step = new Vector4(ageStep, dt, VisorBloodModel.StepPower(dt), VisorBloodModel.AgeCap);
            // The sag part of RainShift over one second (no rain level): the shader adds the drag and multiplies by dt.
            RainSag = VisorBloodModel.RainShift(0f, wetness, 1f);

            Texel = new Vector4(1f / w, 1f / h, w, h);
            CompositeHelmet = new Vector4(offsetU, offsetV, scale, VisorBloodModel.SlopeGain(h));
            CreatureSigma = new Vector4(creature.SigmaR, creature.SigmaG, creature.SigmaB, 0f);
            CreatureBody = new Vector4(creature.BodyR, creature.BodyG, creature.BodyB, 0f);
        }

        /// <summary>No stamps: every slot zero, the count 0.</summary>
        internal void ClearStamps()
        {
            Array.Clear(StampA, 0, StampA.Length);
            Array.Clear(StampB, 0, StampB.Length);
            Array.Clear(StampC, 0, StampC.Length);
            StampCount = 0;
            Frame = new Vector4(Frame.x, Frame.y, Frame.z, 0f);
        }

        /// <summary>Packs <paramref name="stamp"/> into the next slot (its A, B and C in component order); false, and nothing packed, when all <see cref="VisorBloodSimModel.MaxStamps"/> are taken.</summary>
        internal bool AddStamp(in VisorBloodStamp stamp)
        {
            if (StampCount >= StampA.Length)
                return false;

            StampA[StampCount] = new Vector4(stamp.Ax, stamp.Ay, stamp.Az, stamp.Aw);
            StampB[StampCount] = new Vector4(stamp.Bx, stamp.By, stamp.Bz, stamp.Bw);
            StampC[StampCount] = new Vector4(stamp.Cx, stamp.Cy, stamp.Cz, stamp.Cw);
            StampCount++;
            Frame = new Vector4(Frame.x, Frame.y, Frame.z, StampCount);
            return true;
        }

        /// <summary>The paint's per-frame vectors, the sag and the three stamp arrays into its property block.</summary>
        internal void BindPaint(MaterialPropertyBlock block)
        {
            block.SetVector(Ids.Frame, Frame);
            block.SetVector(Ids.Step, Step);
            block.SetFloat(Ids.RainSag, RainSag);
            // Full length every frame: Unity fixes an array property's size on its first set.
            block.SetVectorArray(Ids.StampA, StampA);
            block.SetVectorArray(Ids.StampB, StampB);
            block.SetVectorArray(Ids.StampC, StampC);
        }

        /// <summary>The composite's per-frame vectors into its property block.</summary>
        internal void BindComposite(MaterialPropertyBlock block)
        {
            block.SetVector(Ids.Texel, Texel);
            block.SetVector(Ids.Helmet, CompositeHelmet);
            block.SetVector(Ids.CreatureSigma, CreatureSigma);
            block.SetVector(Ids.CreatureBody, CreatureBody);
        }

        /// <summary>
        /// The paint's constants and the six <paramref name="maps"/> (<see cref="VisorBloodMaps"/> order, the order of
        /// <see cref="VisorAssetAddresses.BloodMaps"/>), once per material: wear, rain and arrival.
        /// </summary>
        internal static void SetPaintConstants(Material paint, Texture[] maps)
        {
            if (maps == null || maps.Length != VisorBloodMaps.Count)
                throw new ArgumentException("the six blood maps in VisorBloodMaps order", nameof(maps));

            for (int i = 0; i < VisorBloodMaps.Count; i++)
                paint.SetTexture(Ids.Maps[i], maps[i]);
            paint.SetVector(Ids.Wear, new Vector4(
                VisorBloodModel.GoneStartSeconds, VisorBloodModel.GonePerThicknessSeconds, VisorBloodModel.GoneRatePerSecond,
                VisorBloodModel.AgeResetGain));
            paint.SetVector(Ids.Rain, new Vector4(
                VisorBloodModel.RainLow, VisorBloodModel.RainHigh, VisorBloodModel.RainErasePerSecond, VisorBloodModel.RainDragPerSecond));
            paint.SetVector(Ids.Arrive, new Vector4(
                VisorBloodModel.FrontSoft, VisorBloodModel.DomeFloor, VisorBloodModel.BeadTail, VisorBloodModel.LiveShareGain));
        }

        /// <summary>The composite's constants, once per material: wet and dry, human blood, optics, body and look.</summary>
        internal static void SetCompositeConstants(Material composite)
        {
            VisorBloodOptics human = VisorBloodColourModel.Human;
            composite.SetVector(Ids.Wet, new Vector4(
                VisorBloodModel.WetHoldSeconds, VisorBloodModel.WetSpanSeconds, VisorBloodModel.WetPerThicknessSeconds, 0f));
            composite.SetVector(Ids.Dry, new Vector4(
                VisorBloodModel.DryStartSeconds, VisorBloodModel.DrySpanSeconds, VisorBloodModel.DryPerThicknessSeconds,
                VisorBloodModel.SpecFloor));
            composite.SetVector(Ids.Sigma, new Vector4(human.SigmaR, human.SigmaG, human.SigmaB, 0f));
            composite.SetVector(Ids.Body, new Vector4(human.BodyR, human.BodyG, human.BodyB, 0f));
            composite.SetVector(Ids.Optics, new Vector4(
                VisorBloodModel.Density, VisorBloodModel.DryDenser, VisorBloodModel.EdgeDark, VisorBloodModel.OverlapDark));
            composite.SetVector(Ids.BodyLook, new Vector4(
                VisorBloodModel.BodyK, VisorBloodModel.AmbientFloor, VisorBloodModel.AmbientScene, VisorBloodModel.BodyDeep));
            composite.SetVector(Ids.DryBody, new Vector4(VisorBloodModel.DryBodyR, VisorBloodModel.DryBodyG, VisorBloodModel.DryBodyB, 0f));
            composite.SetVector(Ids.Look, new Vector4(
                VisorBloodModel.Distortion, VisorBloodModel.NormalGain, VisorBloodModel.SpecGain, VisorBloodModel.SpecPower));
        }

        /// <summary>Texels across the maps (<see cref="Frame"/>.z, the paint's mip choice): the widest of <paramref name="maps"/>, so no map is under-filtered.</summary>
        internal static float MapTexels(Texture[] maps)
        {
            int texels = 0;
            for (int i = 0; i < maps.Length; i++)
            {
                if (maps[i] != null)
                    texels = Math.Max(texels, maps[i].width);
            }

            return texels;
        }

        /// <summary>Shader property IDs of both blood shaders, resolved on first use so no constructor touches the Unity API.</summary>
        internal static class Ids
        {
            // Both shaders (the paint reads the previous canvas, the composite the latest)
            internal static readonly int Canvas = Shader.PropertyToID("_BloodCanvas");

            // visor-blood-paint.shader, per frame
            internal static readonly int RainHeight = Shader.PropertyToID("_BloodRainHeight");
            internal static readonly int Frame = Shader.PropertyToID("_BloodFrame");
            internal static readonly int Step = Shader.PropertyToID("_BloodStep");
            internal static readonly int RainSag = Shader.PropertyToID("_BloodRainSag");
            internal static readonly int StampA = Shader.PropertyToID("_BloodStampA");
            internal static readonly int StampB = Shader.PropertyToID("_BloodStampB");
            internal static readonly int StampC = Shader.PropertyToID("_BloodStampC");

            // visor-blood-paint.shader, once per material
            internal static readonly int Wear = Shader.PropertyToID("_BloodWear");
            internal static readonly int Rain = Shader.PropertyToID("_BloodRain");
            internal static readonly int Arrive = Shader.PropertyToID("_BloodArrive");

            /// <summary><c>_BloodMap0</c> .. <c>_BloodMap5</c>, by <see cref="VisorBloodMaps"/> index.</summary>
            internal static readonly int[] Maps =
            {
                Shader.PropertyToID("_BloodMap0"),
                Shader.PropertyToID("_BloodMap1"),
                Shader.PropertyToID("_BloodMap2"),
                Shader.PropertyToID("_BloodMap3"),
                Shader.PropertyToID("_BloodMap4"),
                Shader.PropertyToID("_BloodMap5"),
            };

            // visor-blood-composite.shader, per frame
            internal static readonly int Source = Shader.PropertyToID("_VisorSource");
            internal static readonly int SourceScale = Shader.PropertyToID("_VisorSourceScale");
            internal static readonly int RimMask = Shader.PropertyToID("_VisorRimMask");
            internal static readonly int Texel = Shader.PropertyToID("_BloodTexel");
            internal static readonly int Helmet = Shader.PropertyToID("_BloodHelmet");
            internal static readonly int CreatureSigma = Shader.PropertyToID("_BloodCreatureSigma");
            internal static readonly int CreatureBody = Shader.PropertyToID("_BloodCreatureBody");

            // visor-blood-composite.shader, once per material
            internal static readonly int Wet = Shader.PropertyToID("_BloodWet");
            internal static readonly int Dry = Shader.PropertyToID("_BloodDry");
            internal static readonly int Sigma = Shader.PropertyToID("_BloodSigma");
            internal static readonly int Body = Shader.PropertyToID("_BloodBody");
            internal static readonly int Optics = Shader.PropertyToID("_BloodOptics");
            internal static readonly int BodyLook = Shader.PropertyToID("_BloodBodyLook");
            internal static readonly int DryBody = Shader.PropertyToID("_BloodDryBody");
            internal static readonly int Look = Shader.PropertyToID("_BloodLook");
        }
    }
}
