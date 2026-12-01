using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace ScanRendererRegression
{
    /// <summary>
    /// #1523 (S10) rows G2-S1 to G2-S5: the Scan prefab reader. G2-S1 and G2-S5 run the real
    /// <see cref="ScanPrefabRules"/>, G2-S2 the real controller with the fake overlay reporting a bound
    /// prefab view, G2-S3 the real <see cref="ScanWaveTint"/> over stub colours and G2-S3b (S11) its bloom
    /// strengths over stub parameters, G2-S4 the real class mapping. Each failure message starts with its row id.
    /// </summary>
    internal static class PrefabScanRows
    {
        private const float Tolerance = 0.01f;

        // HudPrefabContract.ScanPath.NodeCount: the Scan prefab's node pool (Core's contract is not linked here).
        private const int PrefabNodes = 16;

        // playerScreenRectTransform's corners in frame units for a 16:9 box (900 x 506.25 u), centred on the
        // crosshair, in GetWorldCorners order: bottom-left, top-left, top-right, bottom-right.
        private static readonly Vector2[] Screen =
        {
            new Vector2(-450f, -253.125f),
            new Vector2(-450f, 253.125f),
            new Vector2(450f, 253.125f),
            new Vector2(450f, -253.125f),
        };

        internal static void Run()
        {
            Program.Row("G2-S1", ScreenBoxProjection);
            Program.Row("G2-S2", OverflowKeepsStock);
            Program.Row("G2-S3", WaveRetint);
            Program.Row("G2-S3b", WaveBloom);
            Program.Row("G2-S4", ClassMapping);
            Program.Row("G2-S5", PrefabTexts);
        }

        private static void Check(bool condition, string message) => Program.That(condition, message);

        private static void ScreenBoxProjection()
        {
            // A box in front of the camera, centred on screen: its near face spans viewport 0.44..0.56 x 0.38..0.62, its
            // far face less. The box is the extent of all 8 corners, the near face's, mapped through the player screen's
            // corners exactly as vanilla maps a node.
            Vector3[] centred = Perspective(0.44f, 0.56f, 0.38f, 0.62f, 0.46f, 0.54f, 0.40f, 0.60f);
            Check(ScanPrefabRules.ScreenBox(centred, 8, Screen, false, out Vector2 min, out Vector2 max)
                && Near(min, -54f, -60.75f) && Near(max, 54f, 60.75f),
                "G2-S1: a centred box must project to its near face (-54, -60.75)..(54, 60.75 u), got " + Text(min) + ".." + Text(max) + ".");

            // Off-centre to the right: vanilla's flipCamera mirrors x, so the box lands on the other side, min still below max.
            Vector3[] right = Perspective(0.6f, 0.7f, 0.5f, 0.6f, 0.62f, 0.68f, 0.52f, 0.58f);
            Check(ScanPrefabRules.ScreenBox(right, 8, Screen, false, out min, out max) && Near(min, 90f, 0f) && Near(max, 180f, 50.625f),
                "G2-S1: an off-centre box must map through the player screen's corners as vanilla maps a node, got " + Text(min) + ".." + Text(max) + ".");
            Check(ScanPrefabRules.ScreenBox(right, 8, Screen, true, out min, out max) && Near(min, -180f, 0f) && Near(max, -90f, 50.625f),
                "G2-S1: a flipped camera must mirror the box across the crosshair, got " + Text(min) + ".." + Text(max) + ".");

            // Partly behind the camera, on its plane or not a number: no box, so the caller falls back.
            Vector3[] behind = Perspective(0.44f, 0.56f, 0.38f, 0.62f, 0.46f, 0.54f, 0.40f, 0.60f);
            behind[5] = new Vector3(0.7f, 0.2f, -0.5f);
            Check(!ScanPrefabRules.ScreenBox(behind, 8, Screen, false, out min, out max) && Near(min, 0f, 0f) && Near(max, 0f, 0f),
                "G2-S1: a box with a corner behind the camera must give no box.");
            behind[5] = new Vector3(0.5f, 0.5f, 0f);
            Check(!ScanPrefabRules.ScreenBox(behind, 8, Screen, false, out min, out max),
                "G2-S1: a corner exactly on the camera plane (z = 0) must give no box either.");
            behind[5] = new Vector3(float.NaN, 0.5f, 3f);
            Check(!ScanPrefabRules.ScreenBox(behind, 8, Screen, false, out min, out max),
                "G2-S1: a corner that is not a number must give no box.");
            Check(!ScanPrefabRules.ScreenBox(null, 8, Screen, false, out min, out max),
                "G2-S1: no object box must give no box.");

            // Vanilla's Lerp clamps the viewport; the box does not, so one running off screen keeps its real size.
            Check(ScanPrefabRules.ScreenBox(Flat(0.9f, 1.4f, 0.5f, 0.55f, 5f), 8, Screen, false, out min, out max)
                && Near(min, 360f, 0f) && Near(max, 810f, 25.3125f),
                "G2-S1: a box past the right edge must keep its unclamped extent (360..810 u), got " + Text(min) + ".." + Text(max) + ".");
        }

        private static void OverflowKeepsStock()
        {
            // A 20-element pool under the Scan prefab: its 16 nodes draw slots 0..15, the rest stay stock.
            Scenario s = Scenario.Start(HudTheme.Hairline, 20);
            HudFixture f = s.Fixture;
            s.Overlay.DrawnSlots = PrefabNodes;
            int[] assigned = { 0, 15, 16, 19 };
            foreach (int i in assigned)
                s.Assign(i, Scenario.NewNode(2), "Item " + i, "Value: $" + i);
            Check(s.Frame() == ScanSurfaceRole.Rendered, "G2-S2: the surface must render for the overflow rows.");
            Check(!HudFixture.Rendered(f.Elements[0]) && !HudFixture.Rendered(f.Elements[15]),
                "G2-S2: slots 0..15 must stay concealed while the prefab draws them.");
            Check(HudFixture.Rendered(f.Elements[16]) && HudFixture.Rendered(f.Elements[19])
                && HudFixture.ComponentCount<ScanStockConcealer>(f.Elements[16]) == 0
                && HudFixture.ComponentCount<Canvas>(f.Elements[19]) == 0,
                "G2-S2: slots 16 and up must keep their stock element, with no concealer or Canvas.");
            Check(!HudFixture.Rendered(f.Total.transform) && ScanStockConcealer.Conceals(f.Hud),
                "G2-S2: the stock total must stay concealed while the prefab draws its own.");

            // An overlay that draws every slot (no prefab view bound) conceals the overflow too.
            s.Overlay.DrawnSlots = int.MaxValue;
            s.Frame();
            Check(!HudFixture.Rendered(f.Elements[16]) && !HudFixture.Rendered(f.Elements[19]),
                "G2-S2: an overlay drawing every slot must conceal slots 16 and up.");

            // Back to the prefab: the overflow is restored to stock, the drawn slots keep one concealer each.
            s.Overlay.DrawnSlots = PrefabNodes;
            s.Frame();
            bool single = true;
            for (int i = 0; i < 16; i++)
                single &= HudFixture.ComponentCount<ScanStockConcealer>(f.Elements[i]) == 1;
            Check(HudFixture.Rendered(f.Elements[16]) && HudFixture.Rendered(f.Elements[19])
                && HudFixture.ComponentCount<ScanStockConcealer>(f.Elements[17]) == 0 && single,
                "G2-S2: switching back to the prefab must restore slots 16 and up and keep exactly one concealer on 0..15.");

            // A hand-back reveals everything.
            s.HandBackToVanilla();
            Check(s.Frame() == ScanSurfaceRole.Stock, "G2-S2: switching to Vanilla must hand the scan back.");
            Check(HudFixture.Rendered(f.Elements[0]) && HudFixture.Rendered(f.Elements[15]) && HudFixture.Rendered(f.Elements[16]),
                "G2-S2: the hand-back must reveal the drawn slots and leave the overflow stock.");

            // Vanilla's 13-element pool fits the prefab: every element is concealed.
            Scenario small = Scenario.Start(HudTheme.Hairline);
            small.Overlay.DrawnSlots = PrefabNodes;
            small.Assign(12, Scenario.NewNode(1), "Hoarding bug", "");
            small.Frame();
            Check(!HudFixture.Rendered(small.Fixture.Elements[12]),
                "G2-S2: a 13-element pool must be fully concealed under the prefab.");
        }

        private static void WaveRetint()
        {
            // v81's wave colours (level3): ScanSphere _BaseColor, ScanVolume Bloom.tint and Vignette.color.
            Color sphereVanilla = new Color(0f, 0.05f, 1f, 0.2627451f);
            Color bloomVanilla = new Color(0.10276699f, 0f, 1f, 1f);
            Color vignetteVanilla = new Color(0f, 0.5943396f, 0.3027058f, 1f);
            var sphere = new Cell(sphereVanilla);
            var bloom = new Cell(bloomVanilla);
            var vignette = new Cell(vignetteVanilla);
            var tint = new ScanWaveTint();
            tint.Retarget(new IScanWaveColor[] { sphere, bloom, vignette });

            // Hairline binds: white ink, each colour's own alpha kept (the decal's captured 0.2627451).
            tint.Follow(ScanWaveTint.HairlineInk);
            Check(sphere.Value == new Color(1f, 1f, 1f, sphereVanilla.a) && bloom.Value == new Color(1f, 1f, 1f, 1f)
                && vignette.Value == new Color(1f, 1f, 1f, 1f),
                "G2-S3: a bound prefab view must tint the wave white with each colour's own alpha (decal 0.2627451).");

            // A second bind (a package resync) must not read the ink as the original.
            int writes = sphere.Writes;
            tint.Follow(ScanWaveTint.HairlineInk);
            Check(sphere.Writes == writes, "G2-S3: tinting twice must write nothing more.");

            // A theme switch away from the prefab restores the exact vanilla values.
            tint.Follow(null);
            Check(sphere.Value == sphereVanilla && bloom.Value == bloomVanilla && vignette.Value == vignetteVanilla,
                "G2-S3: a theme switch away from the prefab must restore the exact vanilla colours.");

            // Restoring again, or without a tint, leaves another writer's colour alone.
            var foreign = new Color(0.3f, 0.3f, 0.3f, 0.5f);
            sphere.Value = foreign;
            writes = sphere.Writes;
            tint.Follow(null);
            Check(sphere.Writes == writes && sphere.Value == foreign, "G2-S3: restoring without a tint must write nothing.");
            sphere.Value = sphereVanilla;

            // Re-bind then unbind (hand-back, overlay destroy): exact again.
            tint.Follow(ScanWaveTint.HairlineInk);
            tint.Follow(null);
            Check(sphere.Value == sphereVanilla && bloom.Value == bloomVanilla && vignette.Value == vignetteVanilla,
                "G2-S3: an unbind must restore the exact vanilla colours.");

            // A new HUD while tinted: the old wave is restored, the new one stays vanilla until the next follow.
            tint.Follow(ScanWaveTint.HairlineInk);
            var nextSphere = new Cell(sphereVanilla);
            tint.Retarget(new IScanWaveColor[] { nextSphere });
            Check(sphere.Value == sphereVanilla && bloom.Value == bloomVanilla && nextSphere.Writes == 0 && !tint.Tinted,
                "G2-S3: a retarget must restore the old wave and leave the new one untouched.");
            tint.Follow(ScanWaveTint.HairlineInk);
            Check(nextSphere.Value == new Color(1f, 1f, 1f, sphereVanilla.a), "G2-S3: the new wave must tint on the next follow.");

            // The wave destroyed under a tint (scene unload) is skipped on restore.
            nextSphere.Alive = false;
            writes = nextSphere.Writes;
            tint.Follow(null);
            Check(nextSphere.Writes == writes && !tint.Tinted, "G2-S3: a destroyed wave colour must not be written on restore.");
        }

        private static void WaveBloom()
        {
            // v81's ScanVolume Bloom (level3): tint 0.103, 0, 1; intensity 0.431, a 0..1 ClampedFloatParameter;
            // lens dirt 352.08, a MinFloatParameter. HDRP: strength 2^0.431 - 1 = 0.348 times the tint's peak
            // channel over its luminance (13.44) is 4.68 in blue. White (gain 1) asks log2(1 + 4.68) = 2.506,
            // stored as 1 (strength 1); the dirt, scaled by the same strength, takes the 4.68 x shortfall.
            Color tintVanilla = new Color(0.10276699f, 0f, 1f, 1f);
            const float intensityVanilla = 0.431f;
            const float dirtVanilla = 352.08f;
            var intensity = new Strength(intensityVanilla, 1f);
            var dirt = new Strength(dirtVanilla, float.MaxValue);
            var bloom = new Cell(tintVanilla) { BloomIntensity = intensity, BloomDirt = dirt };
            var tint = new ScanWaveTint();
            tint.Retarget(new IScanWaveColor[] { bloom });

            tint.Follow(ScanWaveTint.HairlineInk);
            Check(bloom.Value == Color.white && intensity.Value == 1f && Close(dirt.Value, 1647.64f, 0.05f),
                $"G2-S3b: the white bloom must store intensity 1 and dirt 1647.64 (352.08 x 4.68), got {intensity.Value} and {dirt.Value}.");

            // A second bind must not raise them again from the raised values.
            int writes = intensity.Writes + dirt.Writes;
            tint.Follow(ScanWaveTint.HairlineInk);
            Check(intensity.Writes + dirt.Writes == writes && intensity.Value == 1f && Close(dirt.Value, 1647.64f, 0.05f),
                "G2-S3b: tinting twice must not compound the bloom.");

            tint.Follow(null);
            Check(bloom.Value == tintVanilla && intensity.Value == intensityVanilla && dirt.Value == dirtVanilla,
                "G2-S3b: an unbind must restore the exact vanilla tint, intensity and dirt.");

            // An intensity with room asks the full match, and the dirt needs no make-up.
            var open = new Strength(intensityVanilla, float.MaxValue);
            var openDirt = new Strength(dirtVanilla, float.MaxValue);
            tint.Retarget(new IScanWaveColor[] { new Cell(tintVanilla) { BloomIntensity = open, BloomDirt = openDirt } });
            tint.Follow(ScanWaveTint.HairlineInk);
            Check(Close(open.Value, 2.50582f, 0.0005f) && Close(openDirt.Value, dirtVanilla, 0.05f),
                $"G2-S3b: an unclamped intensity must reach log2(1 + 0.348 x 13.44) = 2.506 with the dirt unchanged, got {open.Value} and {openDirt.Value}.");

            // A retarget while tinted restores the old bloom exactly.
            tint.Retarget(new IScanWaveColor[] { bloom });
            Check(open.Value == intensityVanilla && openDirt.Value == dirtVanilla && !tint.Tinted,
                "G2-S3b: a retarget must restore the old bloom exactly.");

            // A strength destroyed under a tint is skipped on restore; the rest is restored.
            tint.Follow(ScanWaveTint.HairlineInk);
            intensity.Alive = false;
            writes = intensity.Writes;
            tint.Follow(null);
            Check(intensity.Writes == writes && dirt.Value == dirtVanilla && bloom.Value == tintVanilla,
                "G2-S3b: a destroyed intensity must not be written on restore, and the dirt and tint must be restored.");

            // White has a gain of 1, and so has black (HDRP draws a zero-luminance tint white): nothing to make up.
            var white = new Strength(intensityVanilla, 1f);
            var black = new Strength(intensityVanilla, 1f);
            var blackDirt = new Strength(dirtVanilla, float.MaxValue);
            var neutral = new ScanWaveTint();
            neutral.Retarget(new IScanWaveColor[]
            {
                new Cell(Color.white) { BloomIntensity = white },
                new Cell(Color.black) { BloomIntensity = black, BloomDirt = blackDirt },
            });
            neutral.Follow(ScanWaveTint.HairlineInk);
            Check(Close(white.Value, intensityVanilla, 0.00001f) && Close(black.Value, intensityVanilla, 0.00001f)
                && Close(blackDirt.Value, dirtVanilla, 0.01f),
                "G2-S3b: a white or black tint must keep the bloom's intensity and dirt.");
        }

        private static void ClassMapping()
        {
            // The prefab contract's classes: scrap -> 0, enemy -> 2, utility -> 1 (vanilla nodeType 2/1/0 -> 0/2/1).
            Check(ScanLabelClasses.ToPrefabClass(ScanLabelClasses.FromNodeType(2)) == 0,
                "G2-S4: scrap (nodeType 2) must map to contract class 0.");
            Check(ScanLabelClasses.ToPrefabClass(ScanLabelClasses.FromNodeType(1)) == 2,
                "G2-S4: an enemy (nodeType 1) must map to contract class 2.");
            Check(ScanLabelClasses.ToPrefabClass(ScanLabelClasses.FromNodeType(0)) == 1,
                "G2-S4: a utility or location node (nodeType 0) must map to contract class 1.");
            Check(ScanLabelClasses.ToPrefabClass(ScanLabelClasses.FromNodeType(5)) == 1
                && ScanLabelClasses.ToPrefabClass(ScanLabelClasses.FromNodeType(-1)) == 1,
                "G2-S4: an unknown node type must map to contract class 1, never scrap or enemy.");
        }

        private static void PrefabTexts()
        {
            Check(ScanPrefabRules.TotalText("$79") == "TOTAL $79", "G2-S5: the total must read TOTAL $79.");
            Check(ScanPrefabRules.TotalText(string.Empty) == string.Empty && ScanPrefabRules.TotalText(null) == string.Empty,
                "G2-S5: an empty or null total must stay empty, with no bare TOTAL.");
        }

        // A box's 8 viewport corners: the near face (z 4) at the first extents, the far face (z 6) at the second.
        private static Vector3[] Perspective(float nx0, float nx1, float ny0, float ny1, float fx0, float fx1, float fy0, float fy1)
        {
            return Corners(nx0, nx1, ny0, ny1, 4f, fx0, fx1, fy0, fy1, 6f);
        }

        // A box seen face-on at depth z: both faces at the same viewport extents.
        private static Vector3[] Flat(float x0, float x1, float y0, float y1, float z)
        {
            return Corners(x0, x1, y0, y1, z, x0, x1, y0, y1, z + 1f);
        }

        private static Vector3[] Corners(float nx0, float nx1, float ny0, float ny1, float nz,
            float fx0, float fx1, float fy0, float fy1, float fz)
        {
            return new[]
            {
                new Vector3(nx0, ny0, nz), new Vector3(nx1, ny0, nz), new Vector3(nx0, ny1, nz), new Vector3(nx1, ny1, nz),
                new Vector3(fx0, fy0, fz), new Vector3(fx1, fy0, fz), new Vector3(fx0, fy1, fz), new Vector3(fx1, fy1, fz),
            };
        }

        private static bool Near(Vector2 point, float x, float y)
        {
            return Math.Abs(point.x - x) < Tolerance && Math.Abs(point.y - y) < Tolerance;
        }

        private static string Text(Vector2 point) => $"({point.x}, {point.y})";

        private static bool Close(float value, float expected, float tolerance) => Math.Abs(value - expected) <= tolerance;

        /// <summary>One wave colour: the material property or volume parameter as the tint sees it.</summary>
        private sealed class Cell : IScanWaveColor
        {
            internal Color Value;
            internal int Writes;

            internal Cell(Color value)
            {
                Value = value;
            }

            public bool Alive { get; set; } = true;

            public IScanWaveValue BloomIntensity { get; set; }

            public IScanWaveValue BloomDirt { get; set; }

            public Color Read() => Value;

            public void Write(Color color)
            {
                Value = color;
                Writes++;
            }
        }

        /// <summary>One bloom strength: a float parameter whose setter clamps to its ceiling, as HDRP's Bloom.intensity (0..1) does.</summary>
        private sealed class Strength : IScanWaveValue
        {
            private readonly float _max;
            internal float Value;
            internal int Writes;

            internal Strength(float value, float max)
            {
                Value = value;
                _max = max;
            }

            public bool Alive { get; set; } = true;

            public float Read() => Value;

            public void Write(float value)
            {
                Value = Math.Min(value, _max);
                Writes++;
            }
        }
    }
}
