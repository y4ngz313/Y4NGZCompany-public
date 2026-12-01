using System;
using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.Turret;
using Y4NGZCompany.ShipSystems.Upgrades.PaintJobs;

namespace Y4NGZCompany.Tests.ShipTurretRegression
{
    // #1560 S7e/S7f: rows R32-R34 and R38-R39, the PAINT JOBS palette and level notification, the turret's paint slots
    // and their steel look, and its status lamp.
    internal static class PaintChecks
    {
        internal static void PaintScheme()
        {
            AssertTint(2, 180, 87, 30, "Hazard Orange");
            AssertTint(3, 36, 57, 86, "Deep Navy");
            AssertTint(4, 37, 40, 43, "Matte Black");
            AssertTint(5, 50, 84, 44, "Forest Green");
            AssertTint(6, 184, 192, 198, "Arctic White");
            AssertTint(7, 150, 30, 40, "Crimson Red");
            AssertTint(8, 194, 164, 30, "Safety Yellow");
            foreach (int level in new[] { 0, 1, 9, -1 })
                Check.That(!ShipPaintScheme.TryGetTint(level, out _), "level " + level + " has no palette tint");

            var raised = new List<int>();
            Action<int> listener = raised.Add;
            ShipPaintScheme.NotifyApplied(0);
            ShipPaintScheme.AppliedLevelChanged += listener;
            try
            {
                ShipPaintScheme.NotifyApplied(2);
                Check.Equal(1, raised.Count, "the first level change must raise AppliedLevelChanged once");
                Check.Equal(2, raised[0], "the event must carry the new level");
                Check.Equal(2, ShipPaintScheme.AppliedLevel, "AppliedLevel must follow NotifyApplied");
                ShipPaintScheme.NotifyApplied(2);
                Check.Equal(1, raised.Count, "repeating the same level must not raise the event");
                ShipPaintScheme.NotifyApplied(3);
                Check.Equal(2, raised.Count, "a different level must raise the event again");
                Check.Equal(3, ShipPaintScheme.AppliedLevel, "AppliedLevel must follow the second change");
            }
            finally
            {
                ShipPaintScheme.AppliedLevelChanged -= listener;
                ShipPaintScheme.NotifyApplied(0);
            }

            Check.Equal(0, ShipPaintScheme.AppliedLevel, "the row must leave the scheme at level 0 for the others");
        }

        internal static void PaintSlots()
        {
            var slots = NewSlots(out FakeMaterial.Counters counters);
            var paint = new FakeMaterial("M_ShipTurret_Paint");
            var metal = new FakeMaterial("M_ShipTurret_Metal");
            var metalOnlyWrites = new List<FakeMaterial[]>();
            Check.That(!slots.Register(new[] { metal }, metalOnlyWrites.Add), "a renderer with only metal must not register");
            Check.Equal(0, slots.RendererCount, "a refused renderer must not be counted");

            var writes = new List<FakeMaterial[]>();
            Check.That(slots.Register(new[] { paint, metal }, CopyInto(writes)), "a renderer with a paint slot must register");
            Check.Equal(1, slots.RendererCount, "one registered renderer");

            slots.Apply(3);
            Check.Equal(1, writes.Count, "Apply(3) must write the renderer once");
            FakeMaterial clone = writes[0][0];
            Check.That(!ReferenceEquals(clone, paint), "the paint slot must hold a clone, never the authored material");
            Check.Equal(2, writes[0].Length, "the written array keeps its slot count");
            Check.That(ReferenceEquals(metal, writes[0][1]), "the metal slot must stay authored");
            Check.Equal("M_ShipTurret_Paint", clone.Name, "the clone keeps the authored name");
            AssertColour(clone, 36, 57, 86, "the clone must be tinted Deep Navy");
            Check.That(!paint.Looked, "the authored shared material must never be re-looked");
            Check.Equal(1, slots.CloneCount, "one clone for the one paint material");

            slots.Apply(3);
            Check.Equal(1, writes.Count, "Apply(3) again must write nothing");

            slots.Apply(4);
            Check.Equal(1, slots.CloneCount, "Apply(4) must reuse the clone");
            Check.That(ReferenceEquals(clone, writes[writes.Count - 1][0]) && !clone.Destroyed, "Apply(4) must keep the same live clone on the renderer");
            AssertColour(clone, 37, 40, 43, "Apply(4) must re-tint the same clone Matte Black");

            int writesBeforeLevelOne = writes.Count;
            slots.Apply(1);
            Check.Equal(writesBeforeLevelOne, writes.Count, "Apply(1) must write nothing: the paint slot already holds the clone");
            Check.That(ReferenceEquals(clone, writes[writes.Count - 1][0]), "Apply(1) must keep the same clone in slot 0");
            AssertLook(clone, ExpectedSteel(), "Apply(1) must give the clone the steel look");
            Check.Equal(1, slots.CloneCount, "the clone stays cached at level 1");

            slots.Apply(2);
            Check.That(ReferenceEquals(clone, writes[writes.Count - 1][0]), "Apply(2) must reuse the cached clone");
            Check.Equal(1, slots.CloneCount, "Apply(2) must not create another clone");
            AssertColour(clone, 180, 87, 30, "Apply(2) must tint the clone Hazard Orange");
            Check.Equal(1, counters.Clones, "the authored material was cloned exactly once over the whole sequence");

            slots.Release();
            FakeMaterial[] released = writes[writes.Count - 1];
            Check.That(ReferenceEquals(paint, released[0]) && ReferenceEquals(metal, released[1]), "Release must write the authored array back");
            Check.That(clone.Destroyed, "Release must destroy the clone");
            Check.Equal(1, clone.DestroyCount, "Release must destroy the clone exactly once");
            Check.Equal(0, slots.CloneCount, "Release forgets the clones");
            Check.Equal(0, slots.RendererCount, "Release forgets the renderers");

            int writesAfter = writes.Count;
            slots.Apply(3);
            Check.Equal(writesAfter, writes.Count, "Apply after Release must write nothing");
            Check.Equal(1, clone.DestroyCount, "Apply after Release must not destroy again");

            // Two renderers sharing one authored material share one clone.
            var shared = NewSlots(out FakeMaterial.Counters sharedCounters);
            var housing = new FakeMaterial("M_ShipTurret_Paint_Housing");
            var firstWrites = new List<FakeMaterial[]>();
            var secondWrites = new List<FakeMaterial[]>();
            Check.That(shared.Register(new[] { housing }, CopyInto(firstWrites)), "a paint-prefixed name registers");
            Check.That(shared.Register(new[] { housing }, CopyInto(secondWrites)), "a second renderer on the same material registers");
            shared.Apply(2);
            Check.Equal(1, shared.CloneCount, "renderers sharing an authored material share one clone");
            Check.That(ReferenceEquals(firstWrites[0][0], secondWrites[0][0]), "both renderers must hold the same clone");
            Check.Equal(1, sharedCounters.Clones, "the shared material is cloned once");
        }

        internal static void PaintLookPerLevel()
        {
            var steel = new ShipTurretPaintLook(new ShipPaintScheme.Rgb(124, 125, 126), 0.628f, 0.194f);
            foreach (int level in new[] { 0, 1, 9, -1 })
                AssertLookValue(steel, ShipTurretPaintLook.ForLevel(level), "level " + level + " must show steel");

            AssertLookValue(ExpectedPainted(180, 87, 30), ShipTurretPaintLook.ForLevel(2), "level 2 must show Hazard Orange with the authored remaps");
            AssertLookValue(ExpectedPainted(36, 57, 86), ShipTurretPaintLook.ForLevel(3), "level 3 must show Deep Navy with the authored remaps");
            AssertLookValue(ExpectedPainted(37, 40, 43), ShipTurretPaintLook.ForLevel(4), "level 4 must show Matte Black with the authored remaps");
            AssertLookValue(ExpectedPainted(50, 84, 44), ShipTurretPaintLook.ForLevel(5), "level 5 must show Forest Green with the authored remaps");
            AssertLookValue(ExpectedPainted(184, 192, 198), ShipTurretPaintLook.ForLevel(6), "level 6 must show Arctic White with the authored remaps");
            AssertLookValue(ExpectedPainted(150, 30, 40), ShipTurretPaintLook.ForLevel(7), "level 7 must show Crimson Red with the authored remaps");
            AssertLookValue(ExpectedPainted(194, 164, 30), ShipTurretPaintLook.ForLevel(8), "level 8 must show Safety Yellow with the authored remaps");
            foreach (int level in new[] { 2, 3, 4, 5, 6, 7, 8 })
            {
                ShipTurretPaintLook look = ShipTurretPaintLook.ForLevel(level);
                Check.Near(0f, look.MetallicRemapMin, 1e-6f, "level " + level + " keeps the authored metallic remap min");
                Check.Near(0f, look.SmoothnessRemapMin, 1e-6f, "level " + level + " keeps the authored smoothness remap min");
            }
        }

        internal static void SteelUntilPainted()
        {
            var slots = NewSlots(out FakeMaterial.Counters counters);
            var paint = new FakeMaterial("M_ShipTurret_Paint");
            var metal = new FakeMaterial("M_ShipTurret_Metal");
            var writes = new List<FakeMaterial[]>();
            Check.That(slots.Register(new[] { paint, metal }, CopyInto(writes)), "a renderer with a paint slot must register");

            slots.Apply(0);
            Check.Equal(1, writes.Count, "Apply(0) must write the renderer once");
            FakeMaterial clone = writes[0][0];
            Check.That(!ReferenceEquals(clone, paint), "level 0 must show steel, not the authored orange: slot 0 must be a clone");
            Check.That(ReferenceEquals(metal, writes[0][1]), "the metal slot must stay authored");
            AssertLook(clone, ExpectedSteel(), "level 0 must show steel");
            Check.That(!paint.Looked, "level 0 must show steel, not the authored orange: the authored paint must never be looked");

            slots.Apply(1);
            Check.Equal(1, writes.Count, "Apply(1) must write nothing");
            Check.That(ReferenceEquals(clone, writes[writes.Count - 1][0]), "Apply(1) must keep the same clone");
            AssertLook(clone, ExpectedSteel(), "level 1 (Company Standard) must show steel");

            slots.Apply(3);
            Check.Equal(1, writes.Count, "Apply(3) must write nothing");
            Check.That(ReferenceEquals(clone, writes[writes.Count - 1][0]), "Apply(3) must keep the same clone");
            AssertLook(clone, ExpectedPainted(36, 57, 86), "level 3 must show Deep Navy with the authored remaps");

            slots.Apply(0);
            Check.Equal(1, writes.Count, "Apply(0) after a tint must write nothing");
            Check.That(ReferenceEquals(clone, writes[writes.Count - 1][0]), "Apply(0) after a tint must keep the same clone");
            AssertLook(clone, ExpectedSteel(), "switching back from a tint must restore the steel, not the orange");
            Check.Equal(1, slots.CloneCount, "one clone over the whole sequence");
            Check.Equal(1, counters.Clones, "the authored paint was cloned exactly once");

            // A first Apply at level 1 also starts on steel.
            var fresh = NewSlots(out _);
            var freshPaint = new FakeMaterial("M_ShipTurret_Paint");
            var freshWrites = new List<FakeMaterial[]>();
            Check.That(fresh.Register(new[] { freshPaint }, CopyInto(freshWrites)), "a renderer with a paint slot must register");
            fresh.Apply(1);
            Check.Equal(1, freshWrites.Count, "a first Apply(1) must write the renderer once");
            Check.That(!ReferenceEquals(freshPaint, freshWrites[0][0]), "a first Apply(1) must put a clone on the paint slot");
            AssertLook(freshWrites[0][0], ExpectedSteel(), "a first Apply(1) must show steel");
        }

        internal static void StatusLamp()
        {
            Check.Equal(ShipTurretLampState.Ready, ShipTurretLampRules.Resolve(true, true, 0f), "unlocked, available, idle is Ready");
            Check.Equal(ShipTurretLampState.Cooling, ShipTurretLampRules.Resolve(true, true, 2f), "available with a cooldown is Cooling");
            Check.Equal(ShipTurretLampState.Fault, ShipTurretLampRules.Resolve(true, false, 0f), "unlocked but unavailable is Fault");
            Check.Equal(ShipTurretLampState.Fault, ShipTurretLampRules.Resolve(true, false, 2f), "Fault beats Cooling");
            Check.Equal(ShipTurretLampState.Off, ShipTurretLampRules.Resolve(false, false, 0f), "a turret that is not unlocked is Off");

            AssertLamp(ShipTurretLampState.Ready, 0.10f, 0.80f, 0.12f);
            AssertLamp(ShipTurretLampState.Cooling, 0.85f, 0.38f, 0.04f);
            AssertLamp(ShipTurretLampState.Fault, 0.90f, 0.06f, 0.03f);
            AssertLamp(ShipTurretLampState.Off, 0f, 0f, 0f);
        }

        private static void AssertLamp(ShipTurretLampState state, float r, float g, float b)
        {
            ShipTurretLampRules.Colour(state, out float rr, out float gg, out float bb);
            Check.Near(r, rr, 1e-6f, state + " lamp red");
            Check.Near(g, gg, 1e-6f, state + " lamp green");
            Check.Near(b, bb, 1e-6f, state + " lamp blue");
        }

        private static void AssertTint(int level, byte r, byte g, byte b, string name)
        {
            Check.That(ShipPaintScheme.TryGetTint(level, out ShipPaintScheme.Rgb tint), "level " + level + " (" + name + ") must have a tint");
            Check.Equal((int)r, (int)tint.R, name + " R");
            Check.Equal((int)g, (int)tint.G, name + " G");
            Check.Equal((int)b, (int)tint.B, name + " B");
        }

        private static void AssertColour(FakeMaterial material, byte r, byte g, byte b, string message)
        {
            Check.That(material.Looked && material.R == r && material.G == g && material.B == b,
                message + " (got " + material.R + "," + material.G + "," + material.B + ")");
        }

        // Expected looks are literal survey values (steel 124,125,126 = steel / paint mean 0.5806 (#1760 W14-F) / 0.628 / 0.194;
        // the tints keep the bundle's remap minima 0 and 0), never read back from production code.
        private static ShipTurretPaintLook ExpectedSteel()
        {
            return new ShipTurretPaintLook(new ShipPaintScheme.Rgb(124, 125, 126), 0.628f, 0.194f);
        }

        private static ShipTurretPaintLook ExpectedPainted(byte r, byte g, byte b)
        {
            return new ShipTurretPaintLook(new ShipPaintScheme.Rgb(r, g, b), 0f, 0f);
        }

        private static void AssertLook(FakeMaterial material, ShipTurretPaintLook look, string message)
        {
            Check.That(material.Looked
                && material.R == look.BaseColor.R && material.G == look.BaseColor.G && material.B == look.BaseColor.B
                && Math.Abs(material.MetallicRemapMin - look.MetallicRemapMin) <= 1e-6f
                && Math.Abs(material.SmoothnessRemapMin - look.SmoothnessRemapMin) <= 1e-6f,
                message + " (got " + material.R + "," + material.G + "," + material.B + " metallic min " + material.MetallicRemapMin
                + " smoothness min " + material.SmoothnessRemapMin + ", wanted " + look.BaseColor.R + "," + look.BaseColor.G + ","
                + look.BaseColor.B + " metallic min " + look.MetallicRemapMin + " smoothness min " + look.SmoothnessRemapMin + ")");
        }

        private static void AssertLookValue(ShipTurretPaintLook expected, ShipTurretPaintLook actual, string message)
        {
            Check.That(actual.BaseColor.R == expected.BaseColor.R && actual.BaseColor.G == expected.BaseColor.G
                && actual.BaseColor.B == expected.BaseColor.B
                && Math.Abs(actual.MetallicRemapMin - expected.MetallicRemapMin) <= 1e-6f
                && Math.Abs(actual.SmoothnessRemapMin - expected.SmoothnessRemapMin) <= 1e-6f,
                message + " (got " + actual.BaseColor.R + "," + actual.BaseColor.G + "," + actual.BaseColor.B + " metallic min "
                + actual.MetallicRemapMin + " smoothness min " + actual.SmoothnessRemapMin + ")");
        }

        // Like Unity's renderer.sharedMaterials = array, the writer copies: ShipTurretPaintSlots reuses the array it passes.
        private static Action<FakeMaterial[]> CopyInto(List<FakeMaterial[]> writes)
        {
            return array => writes.Add((FakeMaterial[])array.Clone());
        }

        private static ShipTurretPaintSlots<FakeMaterial> NewSlots(out FakeMaterial.Counters counters)
        {
            var c = new FakeMaterial.Counters();
            counters = c;
            return new ShipTurretPaintSlots<FakeMaterial>(
                m => m.Name,
                m =>
                {
                    c.Clones++;
                    return new FakeMaterial(m.Name);
                },
                (m, look) =>
                {
                    m.Looked = true;
                    m.R = look.BaseColor.R;
                    m.G = look.BaseColor.G;
                    m.B = look.BaseColor.B;
                    m.MetallicRemapMin = look.MetallicRemapMin;
                    m.SmoothnessRemapMin = look.SmoothnessRemapMin;
                },
                m =>
                {
                    m.Destroyed = true;
                    m.DestroyCount++;
                });
        }

        private sealed class FakeMaterial
        {
            internal sealed class Counters
            {
                internal int Clones;
            }

            internal readonly string Name;
            internal bool Looked;
            internal byte R, G, B;
            internal float MetallicRemapMin, SmoothnessRemapMin;
            internal bool Destroyed;
            internal int DestroyCount;

            internal FakeMaterial(string name)
            {
                Name = name;
            }
        }
    }
}
