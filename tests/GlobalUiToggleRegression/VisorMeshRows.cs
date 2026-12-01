using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The Immersive frame's authored meshes and dark edge, engine-free: a group's fill and rest parts under a value (0,
    /// a tenth, full, the straddled cell at and between cuts, clamps, a draining bar's cut steps, rest as the fill's
    /// complement), the under and light streams' band order, a group with nothing to fill building once, the placement
    /// through the glass pose; one part's bytes at another level, alone and under the value, in another ink colour and
    /// back, and its reshape before the placement (a step at its middle, held in proportion, along x or y); the stroke
    /// edge's band and alpha by level, the tick edge's write, the label outline's width and alpha, the icon edge's copies
    /// before the icon, and the top line's glow run (hidden until set, scaled and capped) beside a part without one.
    /// </summary>
    internal static class VisorMeshRows
    {
        private const double Tolerance = 1e-4;
        private const double PlaneTolerance = 1e-3; // plane px near 1,200 keep about 1e-4 in a float
        private const int Cells = 4; // places 0, 0.25, 0.5, 0.75, 1
        private const float BarLeft = 40f;
        private const float CellPx = 8f;
        private const float BarHeight = 6f;
        private const float FillY = 100f;
        private const float RestY = 200f;
        private const int AllColumns = (1 << (Cells + 1)) - 1;
        private const float RingPx = 2.2f; // a block's dark edge past its ink; its halo twice that

        private static readonly Color32 EdgeColour = new Color32(0, 0, 0, 184);
        private static readonly Color32 InkColour = new Color32(190, 229, 251, 242);
        private static readonly Color32 HaloColour = new Color32(190, 229, 251, 61);

        internal static void Run(Action<bool, string> assert)
        {
            FillShowsNothingAtZeroATenthAndAllAtFull(assert);
            StraddledCellFadesAcrossInBothParts(assert);
            ValueClampsToZeroAndFull(assert);
            DrainingBarStepsOnlyAcrossCuts(assert);
            RestIsTheFillsComplement(assert);
            UnderDrawsEdgesThenHalosAndLightTheInk(assert);
            GroupWithNothingToFillBuildsOnce(assert);
            PlacementOffsetsShearsAndScales(assert);
            LevelScalesInkAndHaloAndKeepsTheEdgeToItsKnee(assert);
            PartAuthoredOpenKeepsItsBytesAtItsLevel(assert);
            LevelKeepsWhatTheValueHides(assert);
            InkTakesAColourAndGivesItBack(assert);
            ReshapeShiftsAndStretchesOnePartBeforePlacement(assert);
            HeldReshapeStretchesInProportionFromRest(assert);
            VerticalReshapeMovesTheTopEndUp(assert);
            VerticalStepMovesWhatIsBelowTheInksMiddle(assert);
            StrokeEdgeBandWidensAndFadesBelowItsLevel(assert);
            TickEdgeIsBlackAtTheClampedLevel(assert);
            TextEdgeWidthFollowsTheCap(assert);
            IconEdgeCopiesComeBeforeTheIcon(assert);
            GlowShowsOnlyWhenSetAndAPartWithoutItKeepsItsBytes(assert);
            ReCutAndGlowAllocateNothing(assert);
        }

        private static void FillShowsNothingAtZeroATenthAndAllAtFull(Action<bool, string> assert)
        {
            VisorMeshGroup group = Bar("vitals-health");
            string zero = Shown(group);
            bool tenth = group.SetValue(0.1f);
            string atTenth = Shown(group);
            bool full = group.SetValue(1f);
            string atFull = Shown(group);
            assert(zero == Masks(0, AllColumns) && tenth && atTenth == Masks(0b00001, 0b11110) && full
                    && atFull == Masks(AllColumns, 0b10000),
                $"VM-FILL: at 0 no fill shows and all the rest; at 0.1 the fill's empty end and the rest past the first cut; full all the fill and the rest's full end (got {zero}, {atTenth} changed {tenth}, {atFull} changed {full}).");
        }

        private static void StraddledCellFadesAcrossInBothParts(Action<bool, string> assert)
        {
            VisorMeshGroup group = Bar("vitals-health");
            group.SetValue(0.6f);
            string between = Shown(group);
            int betweenCut = group.Cut;
            group.SetValue(0.5f);
            string at = Shown(group);
            assert(between == Masks(0b00111, 0b11000) && at == Masks(0b00111, 0b11100) && betweenCut == 7 && group.Cut == 6,
                $"VM-CUT: between cuts 0.5 and 0.75 the fill shows to 0.5 and the rest from 0.75, so the cell between fades across in both; on the cut 0.5 both show it (got {between} cut {betweenCut}, {at} cut {group.Cut}).");
        }

        private static void ValueClampsToZeroAndFull(Action<bool, string> assert)
        {
            VisorMeshGroup group = Bar("vitals-health");
            group.SetValue(0.5f);
            bool below = group.SetValue(-3f);
            string atBelow = Shown(group);
            bool zero = group.SetValue(0f);
            bool nan = group.SetValue(float.NaN);
            bool above = group.SetValue(7f);
            string atAbove = Shown(group);
            bool one = group.SetValue(1f);
            assert(below && atBelow == Masks(0, AllColumns) && !zero && !nan && above && atAbove == Masks(AllColumns, 0b10000) && !one,
                $"VM-CLAMP: a value below 0 (or NaN) shows as 0 and one above 1 as full, so 0 and 1 after them change nothing (got {atBelow} {below}/{zero}/{nan}, {atAbove} {above}/{one}).");
        }

        private static void DrainingBarStepsOnlyAcrossCuts(Action<bool, string> assert)
        {
            VisorMeshGroup group = Bar("vitals-stamina");
            float[] values = { 1f, 0.99f, 0.9f, 0.8f, 0.75f, 0.74f, 0.6f };
            bool[] expected = { true, true, false, false, true, true, false };
            int[] cuts = { 10, 9, 9, 9, 8, 7, 7 };
            bool same = true;
            string got = string.Empty;
            for (int i = 0; i < values.Length; i++)
            {
                int version = group.Version;
                bool changed = group.SetValue(values[i]);
                same &= changed == expected[i] && group.Cut == cuts[i] && (group.Version != version) == changed;
                got += $" {values[i]}:{changed}/{group.Cut}";
            }

            assert(same,
                $"VM-STEP: stamina full then draining steps the cut index once at each cut it leaves or reaches, and a value on the same cut reports no change and keeps the version (got{got}).");
        }

        private static void RestIsTheFillsComplement(Action<bool, string> assert)
        {
            VisorMeshGroup group = Bar("vitals-health");
            bool complement = true;
            string got = string.Empty;
            foreach (float value in new[] { 0.1f, 0.3f, 0.6f, 0.9f })
            {
                group.SetValue(value);
                Mask(group.Light, FillY, out int fill);
                Mask(group.Light, RestY, out int rest);
                complement &= (fill ^ rest) == AllColumns && (fill & rest) == 0;
                got += $" {value}:{fill}/{rest}";
            }

            group.SetValue(0.5f);
            Mask(group.Light, FillY, out int fillAt);
            Mask(group.Light, RestY, out int restAt);
            assert(complement && (fillAt & restAt) == 1 << 2 && (fillAt | restAt) == AllColumns,
                $"VM-REST: between cuts every place shows in exactly one of fill and rest; on a cut both show it (got{got}, at 0.5 {fillAt}/{restAt}).");
        }

        private static void UnderDrawsEdgesThenHalosAndLightTheInk(Action<bool, string> assert)
        {
            var group = new VisorMeshGroup(Part("vitals-static", FillY), Part("vitals-static", RestY));
            int[] under = group.Under.Indices;
            int edges = 0;
            int halos = 0;
            int lastEdge = -1;
            int firstHalo = int.MaxValue;
            bool other = false;
            for (int t = 0; t < under.Length / 3; t++)
            {
                Color32 colour = group.Under.Colours[under[3 * t]];
                if (Same(colour, EdgeColour))
                {
                    edges++;
                    lastEdge = t;
                }
                else if (Same(colour, HaloColour))
                {
                    halos++;
                    firstHalo = Math.Min(firstHalo, t);
                }
                else
                {
                    other = true;
                }
            }

            bool ink = group.Light.Indices.Length == 2 * 2 * Cells * 3;
            for (int i = 0; i < group.Light.Count; i++)
                ink &= Same(group.Light.Colours[i], InkColour);
            assert(edges == 2 * 2 * Cells && halos == 2 * 2 * Cells && lastEdge < firstHalo && !other && ink,
                $"VM-BAND: the under stream draws both parts' dark edges, then both parts' halos, whatever the source order; the light stream only the ink (got {edges} edge and {halos} halo triangles, last edge {lastEdge}, first halo {firstHalo}, other {other}, light ink {ink}).");
        }

        private static void GroupWithNothingToFillBuildsOnce(Action<bool, string> assert)
        {
            var group = new VisorMeshGroup(Part("vitals-static", FillY));
            int built = group.Version;
            bool changed = group.SetValue(0.5f) | group.SetValue(1f) | group.SetValue(0f) | group.Place(0f, 0f, 0f);
            string shown = Mask(group.Under, FillY, out int under) + "/" + Mask(group.Light, FillY, out int light);
            bool moved = group.Place(12f, 0f, 0f);
            assert(built == 1 && !changed && group.Version == 2 && moved && group.Cut == 0 && under == AllColumns && light == AllColumns,
                $"VM-STATIC: a group without fill or rest parts builds once and shows whole: no value changes it, nor the placement it already has; a new placement rebuilds it (got built {built}, changed {changed}, version {group.Version}, shown {shown} {under}/{light}).");
        }

        private static void PlacementOffsetsShearsAndScales(Action<bool, string> assert)
        {
            var part = new VisorMeshPart("utility-outline",
                new[] { new Vector3(0f, 0f, 0f), new Vector3(10f, -5f, 0f), new Vector3(0f, -5f, 0f) },
                new[] { InkColour, InkColour, InkColour },
                new[] { new Vector2(0f, VisorMeshPart.InkBand), new Vector2(0f, VisorMeshPart.InkBand), new Vector2(0f, VisorMeshPart.InkBand) },
                new[] { 0, 1, 2 });
            var group = new VisorMeshGroup(part);
            bool atRest = At(group.Light, 1, 10f, 5f);
            group.Place(100f, 200f, 0.1f);
            bool sheared = At(group.Light, 0, 100f, 200f) && At(group.Light, 1, 110f, 206f);
            group.Place(100f, 200f, 0.1f, 0.9f);
            bool scaled = At(group.Light, 0, 100f, 200f) && At(group.Light, 1, 109f, 205.4f);
            assert(atRest && sheared && scaled,
                $"VM-PLACE: a part sits at its own frame px until placed; placed, frame x = offset + scale x and frame y = offset + scale y + shear times the scaled x, through the glass pose (got rest {atRest}, sheared {sheared}, scaled {scaled}).");
        }

        private static void LevelScalesInkAndHaloAndKeepsTheEdgeToItsKnee(Action<bool, string> assert)
        {
            var group = new VisorMeshGroup(Part("hotbar-charge", FillY, 242, 184, 20), Part("vitals-static", RestY));
            float[] levels = { 0.28f, 0.72f, 1f, 0f };
            string[] expected = { "68/147/6", "174/184/14", "242/184/20", "0/0/0" };
            bool same = true;
            string got = string.Empty;
            for (int i = 0; i < levels.Length; i++)
            {
                bool changed = group.SetLevel(0, levels[i]);
                string shown = Alphas(group, FillY);
                string other = Alphas(group, RestY);
                same &= changed && shown == expected[i] && other == "242/184/61";
                got += $" {levels[i]}:{shown} other {other} {changed}";
            }

            int version = group.Version;
            bool again = group.SetLevel(0, 0f) | group.SetLevel(0, -1f) | group.SetLevel(0, float.NaN);
            assert(same && !again && group.Version == version,
                $"VM-LEVEL: a part authored at 1 (ink 242, edge 184, halo 20) reads ink/edge/halo 68/147/6 at 0.28 (the edge at its strength 0.28 / 0.35), 174/184/14 at 0.72, its own bytes again at 1 and 0/0/0 at 0, while the other part keeps 242/184/61; 0 again, or below 0 or NaN, changes nothing and keeps the version (got{got}, again {again}).");
        }

        private static void PartAuthoredOpenKeepsItsBytesAtItsLevel(Action<bool, string> assert)
        {
            VisorMeshPart open = Part("hotbar-charge", FillY, 73, 157, 6);
            var group = new VisorMeshGroup(open);
            bool changed = group.SetLevel(0, 0.30f);
            string atOpen = Alphas(group, FillY);
            group.SetLevel(0, 0.15f);
            string atHalf = Alphas(group, FillY);
            group.SetLevel(0, open.Level);
            string atOwn = Alphas(group, FillY);
            assert(Math.Abs(open.Level - 0.30) <= 0.005 && changed && atOpen == "73/157/6" && atHalf == "36/79/3" && atOwn == "73/157/6",
                $"VM-LEVEL-OPEN: a part authored at 0.30 (ink 73, edge 157, halo 6) reads its level from its ink and keeps its bytes at 0.30; at 0.15 ink 73 x 0.15 / (73 / 242.25) = 36.34 reads 36, the edge 157 x (0.15 / 0.35) / (157 / 183.6) = 78.69 reads 79 and the halo 2.99 reads 3; back at its own level its bytes again (got level {open.Level}, {atOpen} changed {changed}, {atHalf}, {atOwn}).");
        }

        private static void LevelKeepsWhatTheValueHides(Action<bool, string> assert)
        {
            VisorMeshGroup group = Bar("vitals-health");
            group.SetValue(0.6f);
            bool changed = group.SetLevel(0, 0.5f);
            string shown = Shown(group);
            string fill = Alphas(group, FillY);
            string rest = Alphas(group, RestY);
            group.SetValue(1f);
            string full = Shown(group);
            string fillFull = Alphas(group, FillY);
            assert(changed && shown == Masks(0b00111, 0b11000) && fill == "121/184/31" && rest == "242/184/61"
                    && full == Masks(AllColumns, 0b10000) && fillFull == "121/184/31",
                $"VM-LEVEL-FILL: a fill at level 0.5 under value 0.6 keeps the columns the value hides at 0 and draws the shown ones at the level's bytes (ink 121, edge 184, halo 31), the rest part its own; filled to full, every fill column draws the level's bytes (got {shown} {fill} rest {rest} changed {changed}, full {full} {fillFull}).");
        }

        private static void InkTakesAColourAndGivesItBack(Action<bool, string> assert)
        {
            var group = new VisorMeshGroup(Part("hotbar-charge", FillY), Part("vitals-static", RestY));
            group.SetLevel(0, 0.5f);
            var under = (Color32[])group.Under.Colours.Clone();
            var light = (Color32[])group.Light.Colours.Clone();
            int version = group.Version;
            Color32 warning = ImmersiveStyle.Warning;
            bool changed = group.SetInk(0, warning);
            bool tinted = Tinted(group.Under, under, warning) && Tinted(group.Light, light, warning) && group.Version != version;
            int tintedVersion = group.Version;
            bool again = group.SetInk(0, warning);
            bool kept = group.Version == tintedVersion;
            int inkAlpha = Alpha(group.Light, FillY, false);
            group.SetLevel(0, 0.25f);
            bool levelled = Tinted(group.Light, light, warning, false) && Alpha(group.Light, FillY, false) < inkAlpha;
            group.SetLevel(0, 0.5f);
            bool restored = group.SetInk(0, null) && Unchanged(group.Under, under) && Unchanged(group.Light, light);
            bool restoredAgain = group.SetInk(0, null);
            assert(changed && tinted && !again && kept && levelled && restored && !restoredAgain,
                $"VM-INK: a part at level 0.5 drawn in the warning colour takes it on its ink and halo with every alpha kept, its dark edge and the other part untouched, and moves the version ({tinted}); the same colour again changes nothing ({again}, version kept {kept}); a new level keeps the colour ({levelled}); null gives back the authored bytes ({restored}), and null again changes nothing ({restoredAgain}).");
        }

        // Whether the stream's ink and halo vertices of the bar at FillY draw ink's colour, at their alphas in before while
        // alphas, with every other vertex (its dark edge, the other part) as in before, its alpha too while alphas.
        private static bool Tinted(VisorMeshStream stream, Color32[] before, Color32 ink, bool alphas = true)
        {
            bool any = false;
            for (int i = 0; i < stream.Count; i++)
            {
                Color32 was = before[i], now = stream.Colours[i];
                bool rgb = now.r == was.r && now.g == was.g && now.b == was.b;
                if (!InBar(stream, i, FillY) || was.r == 0 && was.g == 0 && was.b == 0)
                {
                    if (!rgb || alphas && now.a != was.a)
                        return false;
                    continue;
                }

                any = true;
                if (now.r != ink.r || now.g != ink.g || now.b != ink.b || alphas && now.a != was.a)
                    return false;
            }

            return any;
        }

        // Whether every vertex of the stream draws its bytes in before.
        private static bool Unchanged(VisorMeshStream stream, Color32[] before)
        {
            for (int i = 0; i < stream.Count; i++)
            {
                if (!Same(stream.Colours[i], before[i]))
                    return false;
            }

            return true;
        }

        private static void ReshapeShiftsAndStretchesOnePartBeforePlacement(Action<bool, string> assert)
        {
            var group = new VisorMeshGroup(Block(0f, 26.5f, FillY), Block(0f, 26.5f, RestY));
            int built = group.Version;
            bool reshaped = group.Reshape(0, 31.5f, -10f);
            int version = group.Version;
            bool again = group.Reshape(0, 31.5f, -10f);
            bool ink = Spans(group.Light, 0, 31.5f, 48f, FillY);
            bool edge = Spans(group.Under, 0, 31.5f - RingPx, 48f + RingPx, FillY - RingPx);
            bool halo = Spans(group.Under, 8, 31.5f - 2f * RingPx, 48f + 2f * RingPx, FillY - 2f * RingPx);
            bool still = Spans(group.Light, 4, 0f, 26.5f, RestY) && Spans(group.Under, 4, -RingPx, 26.5f + RingPx, RestY - RingPx);
            group.Place(100f, 200f, 0f, 0.9f);
            bool placed = Spans(group.Light, 0, 100f + 0.9f * 31.5f, 100f + 0.9f * 48f, 200f + 0.9f * FillY);
            float width = group.Light.X[1] - group.Light.X[0];
            assert(reshaped && version == built + 1 && !again && group.Version == version + 1 && ink && edge && halo && still && placed
                    && Math.Abs(width - 0.9 * 16.5) <= PlaneTolerance,
                $"VM-RESHAPE: shifted 31.5 and stretched -10, a block's ink 0..26.5 spans 31.5..48 with its edge still {RingPx} px and its halo {2f * RingPx} px past each end, the other block unmoved; the same reshape again changes nothing; placed at scale 0.9 the ink keeps the reshape, 0.9 x 16.5 px wide on the plane (got changed {reshaped}/{again}, ink {ink}, edge {edge}, halo {halo}, other still {still}, placed {placed}, width {width}).");
        }

        private static void HeldReshapeStretchesInProportionFromRest(Action<bool, string> assert)
        {
            var group = new VisorMeshGroup(Block(new[] { 0f, 50f, 100f, 120f }, new[] { FillY, FillY + BarHeight }));
            int[] ink = { Find(group.Light, 0f, FillY), Find(group.Light, 50f, FillY), Find(group.Light, 100f, FillY), Find(group.Light, 120f, FillY) };
            int ring = Find(group.Under, 120f + RingPx, FillY - RingPx);
            bool forty = group.Reshape(0, 0f, 40f, VisorMeshAxis.X, cut: 100f, hold: 0f);
            string atForty = Frames(group.Light, VisorMeshAxis.X, ink);
            bool movedForty = At(group.Light, ink[0], 0f, FillY) && At(group.Light, ink[1], 70f, FillY) && At(group.Light, ink[2], 140f, FillY)
                && At(group.Light, ink[3], 160f, FillY) && At(group.Under, ring, 160f + RingPx, FillY - RingPx);
            bool ten = group.Reshape(0, 0f, 10f, VisorMeshAxis.X, cut: 100f, hold: 0f);
            string atTen = Frames(group.Light, VisorMeshAxis.X, ink);
            bool movedTen = At(group.Light, ink[0], 0f, FillY) && At(group.Light, ink[1], 55f, FillY) && At(group.Light, ink[2], 110f, FillY)
                && At(group.Light, ink[3], 130f, FillY) && At(group.Under, ring, 130f + RingPx, FillY - RingPx);
            int version = group.Version;
            bool again = group.Reshape(0, 0f, 10f, VisorMeshAxis.X, cut: 100f, hold: 0f);
            assert(forty && movedForty && ten && movedTen && !again && group.Version == version,
                $"VM-RESHAPE-HOLD: stretched 40 held at x 0 with its cut at 100, a strip's ink at x 0, 50, 100 and 120 moves 0, 20, 40 and 40 and its edge stays {RingPx} px past the right end; stretched 10 instead it moves 0, 5, 10 and 10 from rest, not from the last reshape; the same reshape again changes nothing (got x {atForty} changed {forty}, {atTen} changed {ten}, ring {movedForty}/{movedTen}, again {again}).");
        }

        private static void VerticalReshapeMovesTheTopEndUp(Action<bool, string> assert)
        {
            var group = new VisorMeshGroup(Block(new[] { 10f, 14f }, new[] { 0f, 30f, 60f }));
            int top = Find(group.Light, 10f, 0f), topRight = Find(group.Light, 14f, 0f), middle = Find(group.Light, 10f, 30f), bottom = Find(group.Light, 10f, 60f);
            int ringTop = Find(group.Under, 10f - RingPx, -RingPx), ringBottom = Find(group.Under, 10f - RingPx, 60f + RingPx);
            bool grown = group.Reshape(0, 0f, -36f, VisorMeshAxis.Y, cut: 10f, hold: 50f);
            string got = Frames(group.Light, VisorMeshAxis.Y, top, topRight, middle, bottom) + " ring " + Frames(group.Under, VisorMeshAxis.Y, ringTop, ringBottom);
            bool moved = At(group.Light, top, 10f, -36f) && At(group.Light, topRight, 14f, -36f) && At(group.Light, middle, 10f, 12f)
                && At(group.Light, bottom, 10f, 60f) && At(group.Under, ringTop, 10f - RingPx, -36f - RingPx)
                && At(group.Under, ringBottom, 10f - RingPx, 60f + RingPx);
            group.Place(100f, 200f, 0.1f, 1f);
            bool placed = At(group.Light, top, 110f, 200f - 36f + 0.1f * 10f) && At(group.Light, topRight, 114f, 200f - 36f + 0.1f * 14f)
                && At(group.Light, bottom, 110f, 260f + 0.1f * 10f);
            assert(grown && moved && placed,
                $"VM-RESHAPE-Y: stretched -36 along frame y with its cut at 10 and its hold at 50, a stroke's ink from y 0 to 60 has its top at -36, its middle (30) at 12 and its bottom still at 60, its edge still {RingPx} px above the top, no x moved; placed at (100, 200) with shear 0.1, the top sits at 200 - 36 + 0.1 times its x (got y {got} changed {grown}, moved {moved}, placed {placed}).");
        }

        private static void VerticalStepMovesWhatIsBelowTheInksMiddle(Action<bool, string> assert)
        {
            VisorMeshPart stroke = Block(new[] { 10f, 14f }, new[] { 0f, 30f, 60f });
            var group = new VisorMeshGroup(stroke);
            int top = Find(group.Light, 10f, 0f), middle = Find(group.Light, 10f, 30f), bottom = Find(group.Light, 10f, 60f);
            int ringTop = Find(group.Under, 10f - RingPx, -RingPx), ringBottom = Find(group.Under, 10f - RingPx, 60f + RingPx);
            bool stepped = group.Reshape(0, 0f, 24f, VisorMeshAxis.Y);
            string got = Frames(group.Light, VisorMeshAxis.Y, top, middle, bottom) + " ring " + Frames(group.Under, VisorMeshAxis.Y, ringTop, ringBottom);
            bool moved = At(group.Light, top, 10f, 0f) && At(group.Light, middle, 10f, 30f) && At(group.Light, bottom, 10f, 84f)
                && At(group.Under, ringTop, 10f - RingPx, -RingPx) && At(group.Under, ringBottom, 10f - RingPx, 84f + RingPx);
            bool back = group.Reshape(0, 0f, 0f) && At(group.Light, bottom, 10f, 60f) && At(group.Under, ringBottom, 10f - RingPx, 60f + RingPx);
            assert(stroke.CentreY == 30f && stepped && moved && back,
                $"VM-RESHAPE-STEP-DOWN: with no cut or hold along y the cut is the ink's middle (y 30): stretched 24, the ink below it moves to 84 with its edge, the top and the vertex on the middle stay; a reshape along x then puts the stroke back at rest (got centre {stroke.CentreY}, y {got} changed {stepped}, moved {moved}, back {back}).");
        }

        private static void StrokeEdgeBandWidensAndFadesBelowItsLevel(Action<bool, string> assert)
        {
            VisorFrameEdge.Band(VisorFrameEdge.HalfWidth(2.4f), out float inner, out float outer);
            VisorFrameEdge.Band(1.2f, out float inkInner, out float inkOuter);
            float widened = (inner + outer) / 2f - (inkInner + inkOuter) / 2f;
            float full = VisorFrameEdge.Alpha(1f);
            float knee = VisorFrameEdge.Alpha(0.35f);
            float faint = VisorFrameEdge.Alpha(0.2f);
            assert(Near(inner, 2.9) && Near(outer, 3.9) && Near(widened, 2.2) && Near(full, 0.72) && Near(knee, 0.72)
                    && Near(faint, 0.72 * 0.2 / 0.35) && VisorFrameEdge.Alpha(0f) == 0f && VisorFrameEdge.Alpha(float.NaN) == 0f,
                $"DE-BAND: a 2.4 px stroke's edge band is solid to 2.9 px and clear at 3.9 px, its 1 px feather's midpoint 2.2 px past the ink's; alpha 0.72 at levels 1 and 0.35, in proportion below (got {inner}..{outer}, +{widened}, alpha {full}/{knee}/{faint}).");
        }

        private static void TickEdgeIsBlackAtTheClampedLevel(Action<bool, string> assert)
        {
            float weight = VisorFrameEdge.Alpha(1f) * 255f; // a solid tick edge vertex as captured at level 1
            Color32 full = VisorFrameEdge.TickColour(weight, 1f);
            Color32 bright = VisorFrameEdge.TickColour(weight, 0.8f);
            Color32 knee = VisorFrameEdge.TickColour(weight, 0.35f);
            Color32 faint = VisorFrameEdge.TickColour(weight, 0.2f);
            Color32 clear = VisorFrameEdge.TickColour(0f, 1f);
            assert(Same(full, EdgeColour) && Same(bright, EdgeColour) && Same(knee, EdgeColour) && Same(faint, new Color32(0, 0, 0, 105))
                    && clear.a == 0,
                $"DE-TICK: a tick edge vertex is black at its shape's alpha, full from level 0.35 up (not linear in the level as the tick's ink) and in proportion below (got a {full.a}/{bright.a}/{knee.a}/{faint.a}, rgb {faint.r},{faint.g},{faint.b}).");
        }

        private static void TextEdgeWidthFollowsTheCap(Action<bool, string> assert)
        {
            float large = VisorFrameEdge.TextWidth(28f);
            float clock = VisorFrameEdge.TextWidth(23f);
            float small = VisorFrameEdge.TextWidth(13f);
            const float edgePerDilate = 2f;
            float outline = VisorFrameEdge.Outline(small, edgePerDilate);
            float labelAlpha = VisorFrameEdge.OutlineColour.a * ImmersiveStyle.InkAlphaMax;
            const double tenthOfFontSize = 0.1 * 13.0 / 0.698; // font size = cap / 0.698
            const double atlasLimit = 9.0 / 86.0 / 0.698; // the font's padding 9 at sampling 86, per cap px
            assert(Near(large, 2.2) && Near(clock, 2.2) && Near(small, tenthOfFontSize) && Near(2f * outline * edgePerDilate, small)
                    && small <= atlasLimit * 13.0 && VisorFrameEdge.TextWidth(15.4f) <= atlasLimit * 15.4
                    && VisorFrameEdge.OutlineColour.r == 0f && Near(labelAlpha, 0.72),
                $"DE-TEXT: a label's edge is 2.2 px at caps 28 and 23 and a tenth of its font size (cap / 0.698) below, within the font's padding; its outline spans that width outside the face once the dilate rises by the same amount; a level-1 label's outline lands on 0.72 (got {large}/{clock}/{small}, outline {outline}, alpha {labelAlpha}).");

            // The padding in frame px per cap px: 9 atlas px at sampling 86 (Plex Mono) or 90 (the fallback fonts), a font size of cap / 0.698.
            const double plexPadding = 9.0 / 86.0 / 0.698;
            const double fallbackPadding = 9.0 / 90.0 / 0.698;
            float heavy = ImmersiveStyle.HeavyEdgePx;
            double share = ImmersiveStyle.TextEdgePaddingShare;
            bool fits = true, cut = true, light = true;
            string rows = string.Empty;
            foreach (double perCap in new[] { plexPadding, fallbackPadding })
            {
                foreach (float cap in new[] { 14f, 15f, 17f })
                {
                    float edge = VisorFrameEdge.TextFit(cap, heavy, (float)(perCap * cap));
                    double reach = edge + heavy;
                    fits &= reach <= share * perCap * cap + Tolerance;
                    cut &= edge < VisorFrameEdge.TextWidth(cap) && Near(reach, share * perCap * cap);
                    rows += $" {(perCap == plexPadding ? "plex" : "fallback")} cap {cap}: edge {edge:0.###} reach {reach:0.###} of {share * perCap * cap:0.###};";
                }

                foreach (float cap in new[] { 28f, 27.4f, 23f })
                    light &= Near(VisorFrameEdge.TextFit(cap, 0f, (float)(perCap * cap)), 2.2);
            }

            foreach (float cap in new[] { 13f, 14f, 15f, 15.4f, 17f })
                light &= Near(VisorFrameEdge.TextFit(cap, 0f, (float)(plexPadding * cap)), VisorFrameEdge.TextWidth(cap));
            assert(fits && cut && light && Near(heavy, 1.0 / 3.0) && VisorFrameEdge.TextFit(2f, heavy, 0.1f) == 0f,
                $"DE-TEXT heavy: a heavy label's glyph step ({heavy:0.###} px) plus its edge stays within {share} of the font's padding (Plex Mono 9 at 86, the fallbacks 9 at 90) at caps 14, 15 and 17, the edge cut to exactly that and never below 0; Plex Mono's light labels (caps 13 to 17) keep the edge the cap asks for and every light label at caps 23 to 28 keeps 2.2 px, the health number's 27.4 included (got fits {fits}, cut {cut}, light {light};{rows}).");
        }

        private static void IconEdgeCopiesComeBeforeTheIcon(Action<bool, string> assert)
        {
            var tint = new Color32(190, 229, 251, 199);
            bool ring = true;
            var seen = new HashSet<long>();
            for (int copy = 0; copy < VisorFrameEdge.IconCopies; copy++)
            {
                VisorFrameEdge.IconCopy(copy, tint, out float x, out float y, out Color32 colour);
                double angle = Math.Atan2(y, x) * 180.0 / Math.PI;
                ring &= Near(Math.Sqrt(x * x + y * y), ImmersiveStyle.IconEdgePx) && Same(colour, EdgeColour)
                    && seen.Add((long)Math.Round((angle + 360.0) % 360.0 / 45.0) % 8);
            }

            VisorFrameEdge.IconCopy(VisorFrameEdge.IconCopies, tint, out float iconX, out float iconY, out Color32 icon);
            assert(VisorFrameEdge.IconCopies == 8 && ring && seen.Count == 8 && iconX == 0f && iconY == 0f && Same(icon, tint),
                $"DE-ICON: copies 0 to 7 are black at 0.72, ImmersiveStyle.IconEdgePx ({ImmersiveStyle.IconEdgePx}) px out at eight headings 45 degrees apart, and the icon itself comes last, unmoved in its tint (got ring {ring}, {seen.Count} headings, icon at {iconX},{iconY} a {icon.a}).");
        }

        // The top line's glow (band 3) sits between the edges and the halos as one run of the under stream's indices, the run
        // the frame mesh leaves out while the glow does not show; it draws nothing until SetGlow, then its authored alpha times
        // the factor, at most the cap. A part from a bundle without the glow band (an old bundle's vitals) has no run, and
        // SetGlow changes nothing about it.
        private static void GlowShowsOnlyWhenSetAndAPartWithoutItKeepsItsBytes(Action<bool, string> assert)
        {
            const byte authored = 200;
            var group = new VisorMeshGroup(Part("vitals-static", FillY, InkColour.a, EdgeColour.a, HaloColour.a, authored));
            VisorMeshStream under = group.Under;
            bool runIsTheGlow = under.GlowTo - under.GlowFrom == 2 * Cells * 3;
            for (int i = 0; i < under.Indices.Length; i++)
                runIsTheGlow &= (i >= under.GlowFrom && i < under.GlowTo) == (under.Colours[under.Indices[i]].a == 0);
            bool edgesFirst = under.GlowFrom == 2 * Cells * 3;
            bool hidden = !under.GlowShown;
            int built = group.Version;

            bool set = group.SetGlow(1f, 0.6f);
            int atCap = GlowAlpha(under);
            bool same = !group.SetGlow(1f, 0.6f) && group.Version == built + 1;
            group.SetGlow(0.5f, 1f);
            int half = GlowAlpha(under);
            group.SetGlow(0f, 0.6f);
            int off = GlowAlpha(under);
            assert(runIsTheGlow && edgesFirst && hidden && set && atCap == 153 && same && half == 100 && off == 0 && !under.GlowShown,
                $"VM-GLOW: the glow is one run of the under stream after the edges, drawing nothing and not shown until SetGlow; factor 1 under cap 0.6 draws 153 of the authored 200, a repeat changes nothing, factor 0.5 draws 100 and factor 0 hides it again (got run {runIsTheGlow}, after edges {edgesFirst}, {atCap}, {half}, {off}).");

            var old = new VisorMeshGroup(Part("vitals-static", FillY));
            var before = (Color32[])old.Under.Colours.Clone();
            int oldVersion = old.Version;
            bool oldChanged = old.SetGlow(1f, 0.6f);
            bool bytesKept = true;
            for (int i = 0; i < before.Length; i++)
                bytesKept &= Same(old.Under.Colours[i], before[i]);
            assert(old.Under.GlowFrom == old.Under.GlowTo && !oldChanged && old.Version == oldVersion && bytesKept && !old.Under.GlowShown,
                $"VM-GLOW: a part without the glow band (an old bundle's) has no glow run, and SetGlow neither reports a change nor touches a byte (got run {old.Under.GlowTo - old.Under.GlowFrom}, changed {oldChanged}, bytes kept {bytesKept}).");
        }

        // The stamina bar re-cuts every frame while the player sprints, and the light's strength can move every frame: once
        // built, neither a value nor a glow change allocates.
        private static void ReCutAndGlowAllocateNothing(Action<bool, string> assert)
        {
            var group = new VisorMeshGroup(Part("vitals-stamina-fill", FillY, InkColour.a, EdgeColour.a, HaloColour.a, 200),
                Part("vitals-stamina-rest", RestY, InkColour.a, EdgeColour.a, HaloColour.a, 200));
            group.SetValue(0.3f);
            group.SetGlow(0.7f, 0.5f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int frame = 0; frame < 1000; frame++)
            {
                group.SetValue(frame % 101 / 100f);
                group.SetGlow(frame % 7 / 6f, 0.6f);
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            assert(allocated == 0, $"VM-ALLOC: a thousand re-cuts and glow changes of a built bar must allocate nothing (got {allocated} bytes).");
        }

        // The one alpha every glow vertex of the stream shows, or -1 when they differ.
        private static int GlowAlpha(VisorMeshStream stream)
        {
            int alpha = stream.Colours[stream.Indices[stream.GlowFrom]].a;
            for (int i = stream.GlowFrom; i < stream.GlowTo; i++)
            {
                if (stream.Colours[stream.Indices[i]].a != alpha)
                    return -1;
            }

            return alpha;
        }

        // A health or stamina bar: its fill part at FillY and its rest part at RestY, the same columns.
        private static VisorMeshGroup Bar(string name) => new VisorMeshGroup(Part(name + "-fill", FillY), Part(name + "-rest", RestY));

        // A bar part of Cells cells, its halo, ink and edge bands in that source order, each a strip of quads whose
        // columns carry the places 0 to 1.
        private static VisorMeshPart Part(string name, float frameY) => Part(name, frameY, InkColour.a, EdgeColour.a, HaloColour.a);

        // The bar part with its ink, edge and halo vertices at those alphas, and with glow above 0 a glow band (the top
        // line's) at that alpha in the halo's colour, first in source order.
        private static VisorMeshPart Part(string name, float frameY, byte ink, byte edge, byte halo, byte glow = 0)
        {
            int[] bands = glow > 0
                ? new[] { VisorMeshPart.GlowBand, VisorMeshPart.HaloBand, VisorMeshPart.InkBand, VisorMeshPart.EdgeBand }
                : new[] { VisorMeshPart.HaloBand, VisorMeshPart.InkBand, VisorMeshPart.EdgeBand };
            int count = bands.Length * (Cells + 1) * 2;
            var positions = new Vector3[count];
            var colours = new Color32[count];
            var channel = new Vector2[count];
            var triangles = new List<int>();
            int v = 0;
            foreach (int band in bands)
            {
                int first = v;
                for (int k = 0; k <= Cells; k++)
                {
                    for (int row = 0; row < 2; row++)
                    {
                        positions[v] = new Vector3(BarLeft + k * CellPx, -(frameY + row * BarHeight), 0f);
                        Color32 colour = band == VisorMeshPart.EdgeBand ? EdgeColour : band == VisorMeshPart.InkBand ? InkColour : HaloColour;
                        colour.a = band == VisorMeshPart.EdgeBand ? edge : band == VisorMeshPart.InkBand ? ink : band == VisorMeshPart.GlowBand ? glow : halo;
                        colours[v] = colour;
                        channel[v] = new Vector2(k / (float)Cells, band);
                        v++;
                    }
                }

                for (int k = 0; k < Cells; k++)
                {
                    int a = first + 2 * k;
                    triangles.AddRange(new[] { a, a + 1, a + 2, a + 2, a + 1, a + 3 });
                }
            }

            return new VisorMeshPart(name, positions, colours, channel, triangles.ToArray());
        }

        // A block of edge, ink and halo in that source order, each over the ink's columns xs and rows ys (frame px, y
        // down), the edge's outer columns and rows RingPx further out and the halo's twice that. Each band's vertices row
        // by row; with two columns and two rows its two triangles first reach them in that order too.
        private static VisorMeshPart Block(float[] xs, float[] ys)
        {
            int[] bands = { VisorMeshPart.EdgeBand, VisorMeshPart.InkBand, VisorMeshPart.HaloBand };
            int grid = xs.Length * ys.Length;
            var positions = new Vector3[grid * bands.Length];
            var colours = new Color32[positions.Length];
            var channel = new Vector2[positions.Length];
            var triangles = new List<int>();
            for (int b = 0; b < bands.Length; b++)
            {
                int band = bands[b];
                float ring = band == VisorMeshPart.EdgeBand ? RingPx : band == VisorMeshPart.HaloBand ? 2f * RingPx : 0f;
                for (int r = 0; r < ys.Length; r++)
                {
                    float y = ys[r] + (r == 0 ? -ring : r == ys.Length - 1 ? ring : 0f);
                    for (int c = 0; c < xs.Length; c++)
                    {
                        int v = b * grid + r * xs.Length + c;
                        float x = xs[c] + (c == 0 ? -ring : c == xs.Length - 1 ? ring : 0f);
                        positions[v] = new Vector3(x, -y, 0f);
                        colours[v] = band == VisorMeshPart.EdgeBand ? EdgeColour : band == VisorMeshPart.InkBand ? InkColour : HaloColour;
                        channel[v] = new Vector2(0f, band);
                    }
                }

                for (int r = 0; r + 1 < ys.Length; r++)
                {
                    for (int c = 0; c + 1 < xs.Length; c++)
                    {
                        int a = b * grid + r * xs.Length + c;
                        int below = a + xs.Length;
                        triangles.AddRange(new[] { a, a + 1, below, below, a + 1, below + 1 });
                    }
                }
            }

            return new VisorMeshPart("hotbar-charge", positions, colours, channel, triangles.ToArray());
        }

        // A block whose ink spans left..right from frame y top, BarHeight tall: its corners top left, top right, bottom
        // left, bottom right in each band.
        private static VisorMeshPart Block(float left, float right, float top) => Block(new[] { left, right }, new[] { top, top + BarHeight });

        // The columns of the bar at barY that show in both streams, as "fill/rest" masks; "mixed" when the streams or a
        // column's vertices disagree.
        private static string Shown(VisorMeshGroup group)
        {
            string under = Mask(group.Under, FillY, out int fill) + Mask(group.Under, RestY, out int rest);
            string light = Mask(group.Light, FillY, out int lightFill) + Mask(group.Light, RestY, out int lightRest);
            return under + light == string.Empty && fill == lightFill && rest == lightRest ? fill + "/" + rest : "mixed";
        }

        private static string Masks(int fill, int rest) => fill + "/" + rest;

        // A bit per column of the bar at barY with its vertices shown; empty when every column's vertices agree.
        private static string Mask(VisorMeshStream stream, float barY, out int mask)
        {
            mask = 0;
            int hidden = 0;
            VisorGlassPoseModel.FramePoint(0f, 0f, out float originX, out _);
            for (int i = 0; i < stream.Count; i++)
            {
                if (!InBar(stream, i, barY))
                    continue;
                int column = (int)Math.Round((stream.X[i] - originX - BarLeft) / CellPx);
                if (stream.Colours[i].a > 0)
                    mask |= 1 << column;
                else
                    hidden |= 1 << column;
            }

            return (mask & hidden) == 0 ? string.Empty : "split";
        }

        // The bar at barY's ink, dark edge and halo alphas (Alpha) as "ink/edge/halo".
        private static string Alphas(VisorMeshGroup group, float barY) =>
            $"{Alpha(group.Light, barY, false)}/{Alpha(group.Under, barY, true)}/{Alpha(group.Under, barY, false)}";

        // The alpha the shown vertices of the bar at barY share among the stream's black (dark edge) or coloured ones: 0
        // when none shows, -1 when they disagree.
        private static int Alpha(VisorMeshStream stream, float barY, bool black)
        {
            int alpha = 0;
            for (int i = 0; i < stream.Count; i++)
            {
                Color32 colour = stream.Colours[i];
                if (InBar(stream, i, barY) && colour.a > 0 && (colour.r == 0) == black)
                    alpha = alpha == 0 || alpha == colour.a ? colour.a : -1;
            }

            return alpha;
        }

        // Whether the stream's vertex i lies in the bar at barY, frame px.
        private static bool InBar(VisorMeshStream stream, int i, float barY)
        {
            VisorGlassPoseModel.FramePoint(0f, 0f, out _, out float originY);
            float y = originY - stream.Y[i];
            return y >= barY - 1f && y <= barY + BarHeight + 1f;
        }

        private static bool At(VisorMeshStream stream, int vertex, float frameX, float frameY)
        {
            VisorGlassPoseModel.FramePoint(frameX, frameY, out float x, out float y);
            return vertex >= 0 && Math.Abs(stream.X[vertex] - x) <= PlaneTolerance && Math.Abs(stream.Y[vertex] - y) <= PlaneTolerance;
        }

        // The stream's vertex at frame px (frameX, frameY); -1 when none is.
        private static int Find(VisorMeshStream stream, float frameX, float frameY)
        {
            for (int i = 0; i < stream.Count; i++)
            {
                if (At(stream, i, frameX, frameY))
                    return i;
            }

            return -1;
        }

        // The frame px along axis (y down) of the stream's vertices at indices, as "a/b/..", for a row's message.
        private static string Frames(VisorMeshStream stream, VisorMeshAxis axis, params int[] indices)
        {
            VisorGlassPoseModel.FramePoint(0f, 0f, out float originX, out float originY);
            var frames = new string[indices.Length];
            for (int k = 0; k < indices.Length; k++)
            {
                int i = indices[k];
                frames[k] = i < 0 ? "none" : $"{(axis == VisorMeshAxis.X ? stream.X[i] - originX : originY - stream.Y[i]):0.##}";
            }

            return string.Join("/", frames);
        }

        // The quad whose corners start at the stream's vertex first spans left..right along its top edge at frame y top.
        private static bool Spans(VisorMeshStream stream, int first, float left, float right, float top) =>
            At(stream, first, left, top) && At(stream, first + 1, right, top);

        private static bool Same(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

        private static bool Near(double actual, double expected) => Math.Abs(actual - expected) <= Tolerance;
    }
}
