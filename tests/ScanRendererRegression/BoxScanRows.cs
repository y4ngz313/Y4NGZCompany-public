using System;
using System.Globalization;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace ScanRendererRegression
{
    /// <summary>
    /// #2066 (S3) rows G2-S6 to G2-S13: the Hairline scan node's box. They run the real <see cref="ScanPrefabRules"/>
    /// (the projected box, its clamp and clip, the bounds filter and join, the tag texts, the scrap count and the prefab-view
    /// lookup) and the real <see cref="ScanBoxMerge"/> and <see cref="ScanSweep"/>. Each failure message starts with its row id.
    /// </summary>
    internal static class BoxScanRows
    {
        private const float Tolerance = 0.005f;

        // playerScreenRectTransform's corners in frame units for a 16:9 box (900 x 506.25 u), as PrefabScanRows has them.
        private static readonly Vector2[] Screen =
        {
            new Vector2(-450f, -253.125f),
            new Vector2(-450f, 253.125f),
            new Vector2(450f, 253.125f),
            new Vector2(450f, -253.125f),
        };

        // A merge box's side in the merge rows; two boxes of it a dx apart have IoU (Side - dx) / (Side + dx).
        private const float Side = 100f;

        internal static void Run()
        {
            Program.Row("G2-S6", BoxClampAndScreenClip);
            Program.Row("G2-S7", MergeSameClassSameNameAboveIoU);
            Program.Row("G2-S8", TagText);
            Program.Row("G2-S9", MergeAllocatesNothing);
            Program.Row("G2-S10", BoundsFilterAndJoin);
            Program.Row("G2-S11", MergeLeavesTotal);
            Program.Row("G2-S12", ImmersiveGetsNoPrefabCalls);
            Program.Row("G2-S13", MergeHoldsThroughTheHide);
        }

        private static void Check(bool condition, string message) => Program.That(condition, message);

        /// <summary>A Scan root and the player screen over it: the root's height sets the units per pixel.</summary>
        private sealed class Stage
        {
            internal readonly float Pixel;
            internal readonly Vector2 ScreenMin;
            internal readonly Vector2 ScreenMax;
            internal readonly float Lane;

            internal Stage(float screenWidthPx, float rootHeight)
            {
                Pixel = rootHeight / 1080f;
                ScreenMin = new Vector2(-screenWidthPx * Pixel * 0.5f, -rootHeight * 0.5f);
                ScreenMax = new Vector2(screenWidthPx * Pixel * 0.5f, rootHeight * 0.5f);
                Lane = -rootHeight * 0.5f + ScanPrefabRules.LaneRootUnits;
            }

            // The clamped box of a projected box of widthPx x heightPx about (x, y) in root units.
            internal void Clamp(float x, float y, float widthPx, float heightPx, out Vector2 centre, out Vector2 size)
            {
                float halfW = widthPx * Pixel * 0.5f;
                float halfH = heightPx * Pixel * 0.5f;
                ScanPrefabRules.ClampBox(new Vector2(x - halfW, y - halfH), new Vector2(x + halfW, y + halfH), Pixel,
                    ScreenMin, ScreenMax, Lane, out centre, out size);
            }
        }

        // 1080p: a 1920 px screen over a 506.25 u root; 2560x1080: 2560 px over a 450 u root.
        private static readonly Stage Hd = new Stage(1920f, 506.25f);
        private static readonly Stage Wide = new Stage(2560f, 450f);

        private static void BoxClampAndScreenClip()
        {
            Check(Near(Hd.Pixel, 0.46875f) && Near(Wide.Pixel, 450f / 1080f) && Near(Hd.Lane, -164.0625f),
                "G2-S6: the stage must read 0.46875 u per px at 1080p and a lane 89.0625 u above the root's bottom (-164.0625).");

            foreach (Stage stage in new[] { Hd, Wide })
            {
                string at = stage == Hd ? " at root height 506.25" : " at root height 450";
                float min = 40f * stage.Pixel;
                float max = 720f * stage.Pixel;
                stage.Clamp(20f, 30f, 10f, 10f, out Vector2 centre, out Vector2 size);
                Check(Near(size.x, min) && Near(size.y, min) && Near(centre.x, 20f) && Near(centre.y, 30f),
                    "G2-S6: a 10 px object must become a 40 px box about its centre" + at + ", got " + Text(centre) + " size " + Text(size) + ".");
                stage.Clamp(0f, 30f, 2000f, 2000f, out centre, out size);
                Check(Near(size.x, max) && Near(size.y, max) && Near(centre.x, 0f) && Near(centre.y, 30f),
                    "G2-S6: a 2000 px object must become a 720 px box about its centre" + at + ", got " + Text(centre) + " size " + Text(size) + ".");
                stage.Clamp(0f, 30f, 40f, 720f, out centre, out size);
                Check(Near(size.x, min) && Near(size.y, max),
                    "G2-S6: a box exactly at 40 and 720 px must keep both sides" + at + ".");
                stage.Clamp(0f, 30f, 39f, 721f, out centre, out size);
                Check(Near(size.x, min) && Near(size.y, max),
                    "G2-S6: a 39 px side reads 40 and a 721 px side 720" + at + ".");
            }

            // The clamp comes first, the clip after: a 2000 px wide box 100 px from the right edge is 720 px about its centre,
            // then cut at the edge's 8 px inset (clipping first would leave a box centred on the screen).
            Hd.Clamp(403.125f, 30f, 2000f, 100f, out Vector2 c, out Vector2 s);
            Check(Near(s.x, 211.875f) && Near(c.x, 340.3125f) && Near(s.y, 46.875f) && Near(c.y, 30f),
                "G2-S6: a box wider than 720 px beside an edge must clamp about its centre and then clip, got " + Text(c) + " size " + Text(s) + ".");

            // The 8 px inset (3.75 u) from the right edge, and from the left.
            Hd.Clamp(430f, 0f, 100f, 100f, out c, out s);
            Check(Near(c.x + s.x * 0.5f, 446.25f) && Near(s.x, 39.6875f) && Near(s.y, 46.875f),
                "G2-S6: a box over the right edge must stop 8 px inside it (446.25 u), got " + Text(c) + " size " + Text(s) + ".");
            Hd.Clamp(-430f, 0f, 100f, 100f, out c, out s);
            Check(Near(c.x - s.x * 0.5f, -446.25f) && Near(s.x, 39.6875f),
                "G2-S6: a box over the left edge must stop 8 px inside it (-446.25 u), got " + Text(c) + " size " + Text(s) + ".");

            // The lane: the bottom never falls under it; a sliver left above it grows back to 40 px.
            Hd.Clamp(0f, -170f, 200f, 200f, out c, out s);
            Check(Near(c.y - s.y * 0.5f, -164.0625f) && Near(s.y, 40.9375f) && Near(s.x, 93.75f),
                "G2-S6: a box over the lane must lose its bottom to it (bottom -164.0625 u, height 40.9375), got " + Text(c) + " size " + Text(s) + ".");
            Hd.Clamp(0f, -170f, 100f, 100f, out c, out s);
            Check(Near(s.y, 18.75f) && Near(c.y - s.y * 0.5f, -164.0625f) && Near(c.y, -154.6875f),
                "G2-S6: a sliver above the lane must read 40 px with its bottom on the lane, got " + Text(c) + " size " + Text(s) + ".");
            Wide.Clamp(0f, -200f, 100f, 100f, out c, out s);
            Check(c.y - s.y * 0.5f >= Wide.Lane - Tolerance && Near(s.y, 40f * Wide.Pixel),
                "G2-S6: the lane must hold at root height 450 (-135.9375 u), got " + Text(c) + " size " + Text(s) + ".");

            // A box clipped under 40 px, or wholly past an edge, is pushed back out to 40 px hugging that edge.
            Hd.Clamp(460f, 0f, 100f, 100f, out c, out s);
            Check(Near(s.x, 18.75f) && Near(c.x, 436.875f),
                "G2-S6: a box mostly past the right edge must be a 40 px box hugging it (centre 436.875 u), got " + Text(c) + " size " + Text(s) + ".");
            Hd.Clamp(700f, 0f, 100f, 100f, out c, out s);
            Check(Near(s.x, 18.75f) && Near(c.x, 436.875f),
                "G2-S6: a box wholly past the right edge must hug it, got " + Text(c) + " size " + Text(s) + ".");
            Hd.Clamp(-460f, 0f, 100f, 100f, out c, out s);
            Check(Near(s.x, 18.75f) && Near(c.x, -436.875f),
                "G2-S6: a box mostly past the left edge must hug it (centre -436.875 u), got " + Text(c) + " size " + Text(s) + ".");
            Hd.Clamp(0f, 270f, 100f, 100f, out c, out s);
            Check(Near(s.y, 18.75f) && Near(c.y, 240f),
                "G2-S6: a box mostly above the top edge must hug it (centre 240 u), got " + Text(c) + " size " + Text(s) + ".");

            // Behind the camera: 720 px about the point, clipped like any box (the lane cuts the bottom).
            ScanPrefabRules.FallbackBox(new Vector2(0f, 0f), Hd.Pixel, Hd.ScreenMin, Hd.ScreenMax, Hd.Lane, out c, out s);
            Check(Near(s.x, 337.5f) && Near(s.y, 332.8125f) && Near(c.x, 0f) && Near(c.y, 2.34375f),
                "G2-S6: the behind-the-camera box must be 720 px about its point, cut by the lane, got " + Text(c) + " size " + Text(s) + ".");
            ScanPrefabRules.FallbackBox(new Vector2(440f, 100f), Hd.Pixel, Hd.ScreenMin, Hd.ScreenMax, Hd.Lane, out c, out s);
            Check(Near(s.x, 175f) && Near(c.x, 358.75f) && Near(s.y, 318.125f) && Near(c.y, 90.3125f),
                "G2-S6: the behind-the-camera box at the corner must clip to the right and top insets, got " + Text(c) + " size " + Text(s) + ".");
            ScanPrefabRules.FallbackBox(new Vector2(0f, -500f), Hd.Pixel, Hd.ScreenMin, Hd.ScreenMax, Hd.Lane, out c, out s);
            Check(c.y - s.y * 0.5f >= Hd.Lane - Tolerance && Near(s.y, 18.75f),
                "G2-S6: a behind-the-camera point under the lane must still give a 40 px box on the lane, got " + Text(c) + " size " + Text(s) + ".");

            // ScreenBox: the extent of the 8 corners through the player screen's corners.
            Check(ScanPrefabRules.ScreenBox(Flat(0.4f, 0.6f, 0.4f, 0.6f, 5f), 8, Screen, false, out Vector2 lo, out Vector2 hi)
                && Near(lo, -90f, -50.625f) && Near(hi, 90f, 50.625f),
                "G2-S6: a centred box must give (-90, -50.625)..(90, 50.625), got " + Text(lo) + ".." + Text(hi) + ".");
            Check(ScanPrefabRules.ScreenBox(Flat(0.4f, 0.6f, 0.1f, 0.9f, 5f), 8, Screen, false, out lo, out hi)
                && Near(lo, -90f, -202.5f) && Near(hi, 90f, 202.5f),
                "G2-S6: a tall box must give both its edges, got " + Text(lo) + ".." + Text(hi) + ".");
            Check(ScanPrefabRules.ScreenBox(Flat(0.1f, 0.9f, 0.4f, 0.45f, 5f), 8, Screen, false, out lo, out hi)
                && Near(lo, -360f, -50.625f) && Near(hi, 360f, -25.3125f),
                "G2-S6: a wide box must give both its edges, got " + Text(lo) + ".." + Text(hi) + ".");
            Vector3[] right = Flat(0.6f, 0.7f, 0.5f, 0.6f, 5f);
            Check(ScanPrefabRules.ScreenBox(right, 8, Screen, false, out lo, out hi) && Near(lo, 90f, 0f) && Near(hi, 180f, 50.625f),
                "G2-S6: an off-centre box must map through the player screen's corners, got " + Text(lo) + ".." + Text(hi) + ".");
            Check(ScanPrefabRules.ScreenBox(right, 8, Screen, true, out lo, out hi) && Near(lo, -180f, 0f) && Near(hi, -90f, 50.625f),
                "G2-S6: a flipped camera must mirror the box across the crosshair with min below max, got " + Text(lo) + ".." + Text(hi) + ".");

            Vector3[] behind = Flat(0.4f, 0.6f, 0.4f, 0.6f, 5f);
            behind[5] = new Vector3(0.5f, 0.5f, -0.5f);
            Check(!ScanPrefabRules.ScreenBox(behind, 8, Screen, false, out lo, out hi) && Near(lo, 0f, 0f) && Near(hi, 0f, 0f),
                "G2-S6: a corner behind the camera must give no box.");
            behind[5] = new Vector3(0.5f, 0.5f, 0f);
            Check(!ScanPrefabRules.ScreenBox(behind, 8, Screen, false, out lo, out hi),
                "G2-S6: a corner on the camera plane must give no box.");
            behind[5] = new Vector3(float.NaN, 0.5f, 3f);
            Check(!ScanPrefabRules.ScreenBox(behind, 8, Screen, false, out lo, out hi),
                "G2-S6: a corner that is not a number must give no box.");
            Check(!ScanPrefabRules.ScreenBox(null, 8, Screen, false, out lo, out hi)
                && !ScanPrefabRules.ScreenBox(Flat(0.4f, 0.6f, 0.4f, 0.6f, 5f), 8, null, false, out lo, out hi),
                "G2-S6: a missing corner list or screen must give no box.");

            // A box running past the screen keeps its real size out of ScreenBox; ClampBox then cuts it.
            Check(ScanPrefabRules.ScreenBox(Flat(0.9f, 1.4f, 0.5f, 0.55f, 5f), 8, Screen, false, out lo, out hi)
                && Near(lo, 360f, 0f) && Near(hi, 810f, 25.3125f),
                "G2-S6: a box past the right edge must keep its unclamped extent (360..810 u), got " + Text(lo) + ".." + Text(hi) + ".");
            ScanPrefabRules.ClampBox(lo, hi, Hd.Pixel, Hd.ScreenMin, Hd.ScreenMax, Hd.Lane, out c, out s);
            Check(Near(s.x, 30f) && Near(c.x, 431.25f) && Near(s.y, 25.3125f),
                "G2-S6: that box must clamp to 720 px about its centre (585 u) and then be cut at 446.25 u, got " + Text(c) + " size " + Text(s) + ".");
        }

        // Puts a slot's merge box at (x, y), Side square.
        private static void Put(ScanBoxMerge merge, int slot, float x, float y, int classId, string key, int order)
        {
            merge.Add(slot, new Vector2(x, y), new Vector2(x + Side, y + Side), classId, key, order);
        }

        // The x offset of a second box whose IoU with a box at 0 is iou.
        private static float Offset(float iou) => Side * (1f - iou) / (1f + iou);

        // One frame of two boxes of one class and key a dx apart; slot 0 at 0, slot 1 at dx.
        private static void Pair(ScanBoxMerge merge, float dx)
        {
            merge.Begin();
            Put(merge, 0, 0f, 0f, 0, "Axle", 0);
            Put(merge, 1, dx, 0f, 0, "Axle", 1);
            merge.Solve();
        }

        private static bool Joined(ScanBoxMerge merge) => merge.RepresentativeOf(1) == 0 && merge.MemberCount(0) == 2;

        private static void MergeSameClassSameNameAboveIoU()
        {
            Check(Near(ScanBoxMerge.Iou(new Vector2(0f, 0f), new Vector2(100f, 100f), new Vector2(Offset(0.7f), 0f), new Vector2(100f + Offset(0.7f), 100f)), 0.7f)
                && ScanBoxMerge.Iou(new Vector2(0f, 0f), new Vector2(0f, 100f), new Vector2(0f, 0f), new Vector2(0f, 100f)) == 0f
                && ScanBoxMerge.Iou(new Vector2(0f, 0f), new Vector2(100f, 100f), new Vector2(200f, 0f), new Vector2(300f, 100f)) == 0f,
                "G2-S7: IoU must be intersection over union, and 0 for a box with no area or no overlap.");

            ScanBoxMerge merge = new ScanBoxMerge();
            Pair(merge, Offset(0.7f));
            Check(Joined(merge) && merge.RepresentativeOf(0) == 0 && merge.Member(0, 0) == 0 && merge.Member(0, 1) == 1
                && merge.MemberCount(1) == 0,
                "G2-S7: two boxes of one class and name at IoU 0.7 must merge into slot 0's group.");
            Check(Near(merge.UnionMin(0), 0f, 0f) && Near(merge.UnionMax(0), 100f + Offset(0.7f), 100f),
                "G2-S7: the group's box must be the union of its members' boxes.");

            merge = new ScanBoxMerge();
            Pair(merge, Offset(0.55f));
            Check(!Joined(merge) && merge.RepresentativeOf(1) == 1 && merge.MemberCount(0) == 1 && merge.MemberCount(1) == 1,
                "G2-S7: two boxes at IoU 0.55 that were not merged must stay apart (a join needs more than 0.6).");
            Pair(merge, Offset(0.59f));
            Check(!Joined(merge), "G2-S7: IoU 0.59 must not join.");
            Pair(merge, Offset(0.61f));
            Check(Joined(merge), "G2-S7: IoU 0.61 must join.");

            // Hysteresis: merged, the pair holds down to 0.5 and splits below; split, it needs 0.6 again.
            Pair(merge, Offset(0.55f));
            Check(Joined(merge), "G2-S7: a merged pair must hold at IoU 0.55.");
            Pair(merge, Offset(0.51f));
            Check(Joined(merge), "G2-S7: a merged pair must hold at IoU 0.51.");
            Pair(merge, Offset(0.49f));
            Check(!Joined(merge), "G2-S7: a merged pair must split at IoU 0.49.");
            Pair(merge, Offset(0.45f));
            Check(!Joined(merge), "G2-S7: a pair split at 0.45 must stay split.");
            Pair(merge, Offset(0.55f));
            Check(!Joined(merge), "G2-S7: a split pair must not merge again at IoU 0.55.");
            Pair(merge, Offset(0.7f));
            Check(Joined(merge), "G2-S7: a split pair must merge again at IoU 0.7.");

            // Forget and Clear drop the pair's hysteresis.
            Pair(merge, Offset(0.55f));
            Check(Joined(merge), "G2-S7: the pair must hold at 0.55 before Forget.");
            merge.Forget(1);
            Pair(merge, Offset(0.55f));
            Check(!Joined(merge), "G2-S7: Forget must clear the pair, so IoU 0.55 does not hold it.");
            Pair(merge, Offset(0.7f));
            merge.Forget(0);
            Pair(merge, Offset(0.55f));
            Check(!Joined(merge), "G2-S7: Forget of the other slot must clear the pair too.");
            Pair(merge, Offset(0.7f));
            merge.Clear();
            Pair(merge, Offset(0.55f));
            Check(!Joined(merge), "G2-S7: Clear must drop every pair.");

            // Another class or another name never merges, even on the same box.
            merge = new ScanBoxMerge();
            merge.Begin();
            Put(merge, 0, 0f, 0f, 0, "Axle", 0);
            Put(merge, 1, 0f, 0f, 1, "Axle", 1);
            Put(merge, 2, 0f, 0f, 0, "Gear", 2);
            Put(merge, 3, 0f, 0f, 0, "axle", 3);
            merge.Solve();
            Check(merge.MemberCount(0) == 1 && merge.MemberCount(1) == 1 && merge.MemberCount(2) == 1 && merge.MemberCount(3) == 1,
                "G2-S7: identical boxes of another class, another name or another case of the name must never merge.");

            // Two different creatures both shown as UNKNOWN ENTITY: the key is the vanilla header, so they stay apart.
            merge.Begin();
            Put(merge, 0, 0f, 0f, 1, "Hoarding bug", 0);
            Put(merge, 1, 0f, 0f, 1, "Bracken", 1);
            Put(merge, 2, 0f, 0f, 1, "Hoarding bug", 2);
            merge.Solve();
            Check(merge.RepresentativeOf(1) == 1 && merge.RepresentativeOf(2) == 0 && merge.MemberCount(0) == 2,
                "G2-S7: two unscanned creatures of different vanilla names must not merge, two of one name must.");

            // A chain A-B-C merges transitively though A and C do not overlap enough.
            float step = Offset(0.7f);
            merge = new ScanBoxMerge();
            merge.Begin();
            Put(merge, 0, 0f, 0f, 0, "Axle", 0);
            Put(merge, 1, step, 0f, 0, "Axle", 1);
            Put(merge, 2, step * 2f, 0f, 0, "Axle", 2);
            merge.Solve();
            Check(ScanBoxMerge.Iou(new Vector2(0f, 0f), new Vector2(Side, Side), new Vector2(step * 2f, 0f), new Vector2(Side + step * 2f, Side)) < 0.5f
                && merge.MemberCount(0) == 3 && merge.RepresentativeOf(2) == 0
                && Near(merge.UnionMax(0), 100f + step * 2f, 100f),
                "G2-S7: a chain whose ends barely overlap must still merge as one group with the union of all three boxes.");

            // The earliest appearance draws the group, not the lowest slot; a tie goes to the lower slot.
            merge.Begin();
            Put(merge, 0, 0f, 0f, 0, "Axle", 5);
            Put(merge, 1, step, 0f, 0, "Axle", 2);
            Put(merge, 2, step * 2f, 0f, 0, "Axle", 9);
            merge.Solve();
            Check(merge.RepresentativeOf(0) == 1 && merge.RepresentativeOf(2) == 1 && merge.MemberCount(1) == 3
                && merge.MemberCount(0) == 0 && merge.Member(1, 0) == 0 && merge.Member(1, 2) == 2,
                "G2-S7: the group's representative must be its member with the lowest appear order (slot 1, order 2).");
            merge.Begin();
            Put(merge, 0, 0f, 0f, 0, "Axle", 4);
            Put(merge, 1, step, 0f, 0, "Axle", 4);
            merge.Solve();
            Check(merge.RepresentativeOf(1) == 0, "G2-S7: an equal appear order must go to the lower slot.");

            // A member leaving shrinks the group; the representative stays, the version changes once, and only then.
            merge = new ScanBoxMerge();
            Group(merge, true);
            int version = merge.Version(0);
            Check(merge.MemberCount(0) == 3, "G2-S7: the three-box group must form before a member leaves.");
            Group(merge, true);
            Check(merge.Version(0) == version, "G2-S7: the version must not change while the member set holds.");
            Group(merge, false);
            Check(merge.RepresentativeOf(0) == 0 && merge.MemberCount(0) == 2 && merge.RepresentativeOf(2) == -1
                && merge.Version(0) != version && Near(merge.UnionMax(0), 100f + step, 100f),
                "G2-S7: a member leaving must shrink the group to two, keep slot 0 drawing, change its version and its union box.");
            version = merge.Version(0);
            Group(merge, false);
            Check(merge.Version(0) == version, "G2-S7: the version must stay once the smaller group holds.");
            Group(merge, true);
            Check(merge.MemberCount(0) == 3 && merge.Version(0) != version,
                "G2-S7: a member returning must grow the group and change its version.");

            // A member that moves away splits off and draws its own box.
            merge.Begin();
            Put(merge, 0, 0f, 0f, 0, "Axle", 0);
            Put(merge, 1, step, 0f, 0, "Axle", 1);
            Put(merge, 2, 400f, 0f, 0, "Axle", 2);
            merge.Solve();
            Check(merge.RepresentativeOf(2) == 2 && merge.MemberCount(2) == 1 && merge.MemberCount(0) == 2,
                "G2-S7: a member moving away must split off as its own group.");

            // A slot outside the pool is ignored.
            merge.Begin();
            Put(merge, 16, 0f, 0f, 0, "Axle", 0);
            Put(merge, -1, 0f, 0f, 0, "Axle", 0);
            merge.Solve();
            Check(merge.RepresentativeOf(16) == -1 && merge.MemberCount(16) == 0 && merge.Member(0, 0) == -1,
                "G2-S7: a slot outside the 16-slot pool must be ignored.");
        }

        // The chain of three at IoU 0.7 steps; withThird false leaves slot 2 out of the frame.
        private static void Group(ScanBoxMerge merge, bool withThird)
        {
            float step = Offset(0.7f);
            merge.Begin();
            Put(merge, 0, 0f, 0f, 0, "Axle", 0);
            Put(merge, 1, step, 0f, 0, "Axle", 1);
            if (withThird)
                Put(merge, 2, step * 2f, 0f, 0, "Axle", 2);
            merge.Solve();
        }

        // The slots of the chain of three that draw a box: those not absorbed into another slot's.
        private static int DrawnOf(ScanBoxMerge merge) =>
            (merge.Absorbed(0) ? 0 : 1) + (merge.Absorbed(1) ? 0 : 1) + (merge.Absorbed(2) ? 0 : 1);

        // A pile whose nodes vanilla drops on one frame hides as one box: no slot is added on the hide's frames, so each
        // keeps the answer it had while merged (slot 0 draws the group, slots 1 and 2 nothing) until it takes a new node
        // (Forget) or the view starts over (Clear).
        private static void MergeHoldsThroughTheHide()
        {
            ScanBoxMerge merge = new ScanBoxMerge();
            Group(merge, true);
            Check(merge.MemberCount(0) == 3 && !merge.Absorbed(0) && merge.Absorbed(1) && merge.Absorbed(2) && DrawnOf(merge) == 1,
                "G2-S13: a group of three must draw one box, slot 0's, with slots 1 and 2 absorbed.");

            bool one = true;
            for (int frame = 0; frame < 6; frame++)
            {
                merge.Begin();
                merge.Solve();
                one &= DrawnOf(merge) == 1 && !merge.Absorbed(0) && merge.MemberCount(0) == 0 && merge.RepresentativeOf(1) == -1;
            }

            Check(one, "G2-S13: a group whose nodes all go on one frame must still draw exactly one box, slot 0's, on every frame of the hide.");

            // A member leaving alone keeps drawing nothing; the representative leaving alone steps aside too, so the next
            // member draws the group at once and the pile never shows two boxes.
            Group(merge, true);
            Group(merge, false);
            Check(merge.Absorbed(2) && merge.MemberCount(0) == 2 && DrawnOf(merge) == 1,
                "G2-S13: a member leaving its group alone must stay absorbed through its hide.");
            Group(merge, true);
            merge.Begin();
            Put(merge, 1, Offset(0.7f), 0f, 0, "Axle", 1);
            Put(merge, 2, Offset(0.7f) * 2f, 0f, 0, "Axle", 2);
            merge.Solve();
            Check(merge.Absorbed(0) && !merge.Absorbed(1) && merge.Absorbed(2) && merge.RepresentativeOf(1) == 1 && merge.MemberCount(1) == 2 && DrawnOf(merge) == 1,
                "G2-S13: the representative leaving a pile alone must read absorbed while the next member draws the group, one box.");
            merge.Begin();
            Put(merge, 1, Offset(0.7f), 0f, 0, "Axle", 1);
            Put(merge, 2, Offset(0.7f) * 2f, 0f, 0, "Axle", 2);
            merge.Solve();
            Check(merge.Absorbed(0) && DrawnOf(merge) == 1, "G2-S13: the representative that left must stay absorbed on the frames after it left.");

            // A new node in the slot, or a new view, forgets the answer; an added slot always gets this frame's.
            Group(merge, true);
            merge.Begin();
            merge.Solve();
            merge.Forget(1);
            Check(!merge.Absorbed(1) && merge.Absorbed(2), "G2-S13: Forget must clear only its own slot's absorbed answer.");
            merge.Clear();
            Check(!merge.Absorbed(2) && DrawnOf(merge) == 3, "G2-S13: Clear must clear every absorbed answer.");
            Group(merge, true);
            merge.Begin();
            Put(merge, 2, 400f, 0f, 0, "Axle", 2);
            merge.Solve();
            Check(!merge.Absorbed(2) && merge.Absorbed(1), "G2-S13: a slot added on its own must read not absorbed at once.");
            Check(!merge.Absorbed(16) && !merge.Absorbed(-1), "G2-S13: a slot outside the pool must read not absorbed.");
        }

        private static void TagText()
        {
            // Ten values: two lines of five, highest first, the distance on the last line, the values the accent.
            int[] values = { 12, 53, 3, 55, 47, 50, 53, 40, 51, 48 };
            int[] scratch = new int[16];
            string stack = ScanPrefabRules.ScrapStackText(values, 10, scratch, 4, true, out int start, out int end);
            Check(stack == "$55 $53 $53 $51 $50\n$48 $47 $40 $12 $3 \u00B7 4 m",
                "G2-S8: ten values must read two lines of five, highest first, with ' \u00B7 4 m' on the last, got '" + Escaped(stack) + "'.");
            Check(start == 0 && stack.Substring(start, end - start) == "$55 $53 $53 $51 $50\n$48 $47 $40 $12 $3",
                "G2-S8: the stack's accent must be the values part, got " + start + ".." + end + ".");
            int sum = 0;
            foreach (string part in stack.Substring(start, end - start).Split(' ', '\n'))
                sum += int.Parse(part.Substring(1), CultureInfo.InvariantCulture);
            Check(sum == 12 + 53 + 3 + 55 + 47 + 50 + 53 + 40 + 51 + 48 && values[0] == 12 && values[9] == 48,
                "G2-S8: the listed values must sum to the inputs, and the input list must stay as it was.");

            stack = ScanPrefabRules.ScrapStackText(values, 10, scratch, 4, false, out start, out end);
            Check(stack == "$55 $53 $53 $51 $50\n$48 $47 $40 $12 $3" && start == 0 && end == stack.Length,
                "G2-S8: a stack with the distance off must end on its last value, got '" + Escaped(stack) + "'.");
            stack = ScanPrefabRules.ScrapStackText(values, 10, scratch, -1, true, out start, out end);
            Check(end == stack.Length && stack.IndexOf('m') < 0, "G2-S8: an unknown distance must print none on a stack.");

            // The five-per-line break: five values are one line, six are five and one, eleven are three lines.
            Check(ScanPrefabRules.ScrapStackText(new[] { 5, 4, 3, 2, 1 }, 5, scratch, 2, true, out start, out end) == "$5 $4 $3 $2 $1 \u00B7 2 m",
                "G2-S8: five values must stay on one line.");
            Check(ScanPrefabRules.ScrapStackText(new[] { 6, 5, 4, 3, 2, 1 }, 6, scratch, 2, true, out start, out end) == "$6 $5 $4 $3 $2\n$1 \u00B7 2 m",
                "G2-S8: the sixth value must start a second line.");
            Check(ScanPrefabRules.ScrapStackText(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 }, 11, scratch, 0, false, out start, out end)
                == "$11 $10 $9 $8 $7\n$6 $5 $4 $3 $2\n$1",
                "G2-S8: eleven values must read three lines, five, five and one.");
            Check(ScanPrefabRules.ScrapStackText(new[] { -5, 7 }, 2, scratch, 0, false, out start, out end) == "$7 $0"
                && ScanPrefabRules.ScrapStackText(values, 0, scratch, 1, true, out start, out end) == string.Empty && start == 0 && end == 0,
                "G2-S8: a negative value must read $0 and no values must read empty.");

            // The second line of a single node by kind.
            string line = ScanPrefabRules.SecondLine(ScanLabelClass.Scrap, 62, "Value: $62", 23, true, out start, out end);
            Check(line == "$62 \u00B7 23 m" && start == 0 && end == 3,
                "G2-S8: a scrap tag must read '$62 \u00B7 23 m' with the accent on $62, got '" + line + "' " + start + ".." + end + ".");
            line = ScanPrefabRules.SecondLine(ScanLabelClass.Scrap, 62, "Value: $62", 23, false, out start, out end);
            Check(line == "$62" && start == 0 && end == 3, "G2-S8: a scrap tag with the distance off must read $62 alone.");
            line = ScanPrefabRules.SecondLine(ScanLabelClass.Scrap, -4, null, -1, true, out start, out end);
            Check(line == "$0" && end == 2, "G2-S8: a negative scrap value must read $0.");
            line = ScanPrefabRules.SecondLine(ScanLabelClass.Enemy, 0, "Danger", 9, true, out start, out end);
            Check(line == "9 m" && start == 0 && end == 3, "G2-S8: a creature tag must read its distance alone, all accent, got '" + line + "'.");
            line = ScanPrefabRules.SecondLine(ScanLabelClass.Enemy, 0, null, 9, false, out start, out end);
            Check(line.Length == 0 && start == 0 && end == 0, "G2-S8: a creature tag with the distance off must read empty.");
            line = ScanPrefabRules.SecondLine(ScanLabelClass.Location, 0, string.Empty, 9, true, out start, out end);
            Check(line == "9 m" && start == 0 && end == 3, "G2-S8: a point of interest with no subtext must read like a creature.");
            line = ScanPrefabRules.SecondLine(ScanLabelClass.Location, 0, null, 9, false, out start, out end);
            Check(line.Length == 0 && start == end, "G2-S8: a point of interest with no subtext and no distance must read empty.");
            line = ScanPrefabRules.SecondLine(ScanLabelClass.Location, 0, "Danger: High", 38, true, out start, out end);
            Check(line == "Danger: High \u00B7 38 m" && line.Substring(start, end - start) == "38 m" && end == line.Length,
                "G2-S8: a point of interest with a modded subtext must read 'subtext \u00B7 38 m' with the accent on '38 m', got '" + line + "' " + start + ".." + end + ".");
            line = ScanPrefabRules.SecondLine(ScanLabelClass.Location, 0, "Danger: High", 38, false, out start, out end);
            Check(line == "Danger: High" && start == end,
                "G2-S8: a point of interest with a subtext and no distance must read the subtext with no accent.");
            line = ScanPrefabRules.SecondLine(ScanLabelClass.Location, 0, "<color=red>Hot</color> zone", 38, true, out start, out end);
            Check(line == "Hot zone \u00B7 38 m" && line.Substring(start, end - start) == "38 m",
                "G2-S8: a subtext's rich-text tags must be stripped and its text kept, got '" + line + "' " + start + ".." + end + ".");
            line = ScanPrefabRules.SecondLine(ScanLabelClass.Location, 0, "<b></b>", 9, true, out start, out end);
            Check(line == "9 m" && start == 0 && end == 3, "G2-S8: a subtext of tags alone must read as none, got '" + line + "'.");
            line = ScanPrefabRules.SecondLine(ScanLabelClass.Location, 0, "<i>Hot</i>", 9, false, out start, out end);
            Check(line == "Hot" && start == end, "G2-S8: a tagged subtext with no distance must read its text alone, with no accent.");
            line = ScanPrefabRules.SecondLine(ScanLabelClass.Location, 0, "a < b", 9, false, out start, out end);
            Check(line == "a < b", "G2-S8: a < with no closing > must stay as it is.");

            // The pin.
            line = ScanPrefabRules.PinText(62, 23, true, out start, out end);
            Check(line == "PINNED \u00B7 $62 \u00B7 23 m" && line.Substring(start, end - start) == "$62",
                "G2-S8: a pin must read 'PINNED \u00B7 $62 \u00B7 23 m' with the accent on $62, got '" + line + "'.");
            line = ScanPrefabRules.PinText(62, 23, false, out start, out end);
            Check(line == "PINNED \u00B7 $62" && line.Substring(start, end - start) == "$62" && end == line.Length,
                "G2-S8: a pin with the distance off must read 'PINNED \u00B7 $62'.");

            // The header: upper case, count, 24-glyph cut, the tail.
            string header = ScanPrefabRules.HeaderText("Large axle", 1, out int tail);
            Check(header == "[LARGE AXLE]" && tail == header.Length, "G2-S8: a single tag must read [LARGE AXLE] with no count, got '" + header + "'.");
            header = ScanPrefabRules.HeaderText("Large axle", 10, out tail);
            Check(header == "[LARGE AXLE] \u00D710" && tail == 12 && header[tail] == ' ',
                "G2-S8: a stack must read '[LARGE AXLE] \u00D710' with the tail on the space (12), got '" + header + "' " + tail + ".");
            header = ScanPrefabRules.HeaderText("Large axle", 2, out tail);
            Check(header == "[LARGE AXLE] \u00D72", "G2-S8: a count of 2 must print \u00D72.");
            header = ScanPrefabRules.HeaderText("Large axle", 0, out tail);
            Check(header == "[LARGE AXLE]", "G2-S8: a count of 0 must print no count.");
            header = ScanPrefabRules.HeaderText("abcdefghijklmnopqrstuvwxy", 1, out tail);
            Check(header == "[ABCDEFGHIJKLMNOPQRSTUVW\u2026]" && tail == header.Length,
                "G2-S8: a 25-glyph name must be cut to 23 glyphs and the ellipsis, got '" + header + "'.");
            header = ScanPrefabRules.HeaderText("abcdefghijklmnopqrstuvwx", 3, out tail);
            Check(header == "[ABCDEFGHIJKLMNOPQRSTUVWX] \u00D73" && tail == 26,
                "G2-S8: a 24-glyph name must stay whole, got '" + header + "'.");
            header = ScanPrefabRules.HeaderText("abcdefghijklmnopqrstuv\uD83D\uDE00xyz", 1, out tail);
            Check(header == "[ABCDEFGHIJKLMNOPQRSTUV\u2026]", "G2-S8: a cut must not split a surrogate pair, got '" + header + "'.");
            Check(ScanPrefabRules.HeaderText(null, 1, out tail) == "[]" && tail == 2 && ScanPrefabRules.HeaderText(string.Empty, 1, out tail) == "[]",
                "G2-S8: an empty or null name must read [].");

            // A name that already holds brackets is wrapped, never stripped: the tail still follows the closing bracket.
            header = ScanPrefabRules.HeaderText("[TAG] axle", 1, out tail);
            Check(header == "[[TAG] AXLE]" && tail == 12 && tail == header.Length,
                "G2-S8: a name holding brackets must read '[[TAG] AXLE]' with the tail at its end (12), got '" + header + "' " + tail + ".");
            header = ScanPrefabRules.HeaderText("[TAG] axle", 2, out tail);
            Check(header == "[[TAG] AXLE] \u00D72" && tail == 12 && header[tail] == ' ',
                "G2-S8: a stack of a name holding brackets must read '[[TAG] AXLE] \u00D72' with the tail on the space (12), got '" + header + "' " + tail + ".");
            header = ScanPrefabRules.HeaderText("[axle", 1, out tail);
            Check(header == "[[AXLE]" && tail == 7,
                "G2-S8: a name holding only an opening bracket must keep it, reading '[[AXLE]' (tail 7), got '" + header + "' " + tail + ".");

            CultureInfo saved = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
                Check(ScanPrefabRules.HeaderText("title", 1, out tail) == "[TITLE]",
                    "G2-S8: the header must be upper-cased with the invariant culture (a Turkish i stays I).");
            }
            catch (CultureNotFoundException)
            {
                // No Turkish culture data on this machine: the invariant rule is checked by the other cases.
            }
            finally
            {
                CultureInfo.CurrentCulture = saved;
            }
        }

        // A merge hides boxes, never scrap: the total counts every scrap slot, merged or not, and its tally still holds back
        // the scrap a running sweep has not revealed.
        private static void MergeLeavesTotal()
        {
            ScanBoxMerge merge = new ScanBoxMerge();
            merge.Begin();
            for (int i = 0; i < 10; i++)
                Put(merge, i, 0f, 0f, 2, "Gold bar", i);
            Put(merge, 10, 300f, 0f, 1, "Bracken", 10);
            Put(merge, 11, 600f, 0f, 1, "Bracken", 11);
            Put(merge, 12, 900f, 0f, 0, "Main entrance", 12);
            merge.Solve();
            Check(merge.MemberCount(0) == 10 && merge.RepresentativeOf(9) == 0 && merge.MemberCount(10) == 1 && merge.MemberCount(12) == 1,
                "G2-S11: ten stacked scrap boxes must merge into one group of ten, and the others stay single.");

            int[] types = new int[16];
            for (int i = 0; i < types.Length; i++)
                types[i] = i < 10 ? 2 : i < 12 ? 1 : i == 12 ? 0 : -1;
            int items = ScanPrefabRules.CountScrap(types, 16);
            Check(items == 10, "G2-S11: the ten merged scrap slots must all count, got " + items + ".");
            merge.Clear();
            Check(ScanPrefabRules.CountScrap(types, 16) == 10,
                "G2-S11: the scrap count must not depend on the merge.");
            Check(ScanPrefabRules.CountScrap(types, 8) == 8 && ScanPrefabRules.CountScrap(types, 0) == 0 && ScanPrefabRules.CountScrap(null, 16) == 0,
                "G2-S11: the count must cover only the slots given, and none without a list.");

            ScanSweep sweep = new ScanSweep(16);
            Check(ScanPrefabRules.TallyText(sweep.TallyValue(467), sweep.TallyItems(items)) == "TOTAL $467 \u00B7 10 ITEMS",
                "G2-S11: with no sweep the total must read TOTAL $467 \u00B7 10 ITEMS.");
            sweep.Arm(0f);
            int held = 0;
            for (int i = 0; i < 4; i++)
            {
                if (!sweep.Schedule(i, 30f, true, 40, 0f))
                    held++;
            }

            Check(held == 4 && ScanPrefabRules.TallyText(sweep.TallyValue(467), sweep.TallyItems(items)) == "TOTAL $307 \u00B7 6 ITEMS",
                "G2-S11: four scrap boxes the sweep still holds must come off the total, which reads TOTAL $307 \u00B7 6 ITEMS, got "
                + ScanPrefabRules.TallyText(sweep.TallyValue(467), sweep.TallyItems(items)) + ".");
            Check(ScanPrefabRules.TotalText("$467") == "TOTAL $467", "G2-S11: the plain total must read TOTAL $467.");
        }

        // The overlay calls the prefab view only through what PrefabViewOf returns, which is nothing for the Immersive frame's
        // model-view attachment (ScanOverlay itself needs Unity and Harmony, so this suite reaches the seam, not the overlay).
        private static void ImmersiveGetsNoPrefabCalls()
        {
            ModelAttachment immersive = new ModelAttachment();
            IHudScanView none = ScanPrefabRules.PrefabViewOf(immersive);
            Check(none == null && ScanPrefabRules.PrefabViewOf(null) == null,
                "G2-S12: an attachment that draws from the model, and no attachment, must give no prefab view.");
            if (none != null)
                none.Advance(0f);
            Check(immersive.Calls == 0, "G2-S12: the Immersive attachment must receive no prefab-view call.");

            ViewAttachment hairline = new ViewAttachment();
            IHudScanView view = ScanPrefabRules.PrefabViewOf(hairline);
            Check(ReferenceEquals(view, hairline) && hairline.Calls == 0,
                "G2-S12: Hairline's prefab attachment must be returned as it is, with nothing called by the lookup.");
            view.SetNodeCount(16);
            view.Advance(1f);
            Check(hairline.Calls == 2, "G2-S12: the prefab attachment must receive exactly the calls made through the view.");
        }

        /// <summary>The Immersive frame's attachment: it draws the mirrored model itself and has no prefab view.</summary>
        private sealed class ModelAttachment : HudSurfaceAttachment, IScanModelView
        {
            internal int Calls;

            public void Present(ScanViewModel model) => Calls++;

            public override void Dispose()
            {
            }
        }

        /// <summary>A prefab attachment that counts the calls it receives.</summary>
        private sealed class ViewAttachment : HudSurfaceAttachment, IHudScanView
        {
            internal int Calls;

            public void SetScreen(Vector2 min, Vector2 max) => Calls++;

            public void SetNodeCount(int active) => Calls++;

            public void SetNode(int index, in HudScanNode node) => Calls++;

            public void SetNodeClass(int index, int nodeClass) => Calls++;

            public void PlayNodeAppear(int index) => Calls++;

            public void HideNode(int index) => Calls++;

            public void CutNode(int index) => Calls++;

            public void SetSweep(float progress) => Calls++;

            public void SetNodeThreat(int index, bool threat) => Calls++;

            public void SetThreatPulse(float alpha) => Calls++;

            public void SetPin(int index, in HudScanPin pin) => Calls++;

            public void SetTotal(string text, bool visible) => Calls++;

            public void SetTotalBar(float fraction) => Calls++;

            public void PlayShow() => Calls++;

            public void PlayHide() => Calls++;

            public void Advance(float now) => Calls++;

            public override void Dispose()
            {
            }
        }

        private static void MergeAllocatesNothing()
        {
            // 16 boxes in four clusters of four that breathe: member k of a cluster sits k x 120 x b apart from the first,
            // b swinging 0..1, so a cluster is one spot (IoU 1, one group) and then pulls apart (no overlap): groups form
            // and split by IoU every few frames. The keys are fixed, so no merge key is ever new.
            ScanBoxMerge merge = new ScanBoxMerge();
            string[] keys = { "Axle", "Gear", "Bell", "Cog" };
            Frame(merge, keys, 0);
            for (int i = 0; i < 16; i++)
                merge.Forget(i);
            Frame(merge, keys, 1);

            long before = GC.GetAllocatedBytesForCurrentThread();
            int groupedFrames = 0;
            int apartFrames = 0;
            for (int frame = 2; frame < 602; frame++)
            {
                Frame(merge, keys, frame);
                if (merge.MemberCount(0) > 1)
                    groupedFrames++;
                else
                    apartFrames++;
                if (frame % 50 == 0)
                    merge.Forget(frame % 16);
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Check(allocated == 0, "G2-S9: 600 frames of 16 moving boxes must allocate 0 bytes, allocated " + allocated + ".");
            Check(groupedFrames > 50 && apartFrames > 50,
                "G2-S9: the boxes must form and split groups during the run (grouped " + groupedFrames + " frames, apart " + apartFrames + ").");
        }

        // One frame of the 16 breathing boxes; no allocation.
        private static void Frame(ScanBoxMerge merge, string[] keys, int frame)
        {
            merge.Begin();
            for (int cluster = 0; cluster < 4; cluster++)
            {
                float breathe = 0.5f + 0.5f * (float)Math.Sin(frame * 0.05f + cluster);
                for (int member = 0; member < 4; member++)
                {
                    int slot = cluster * 4 + member;
                    merge.Add(slot, new Vector2(cluster * 400f + member * 120f * breathe, 0f),
                        new Vector2(cluster * 400f + member * 120f * breathe + Side, Side), 0, keys[cluster], slot);
                }
            }

            merge.Solve();
            for (int slot = 0; slot < 16; slot++)
            {
                int rep = merge.RepresentativeOf(slot);
                if (rep == slot)
                {
                    merge.UnionMin(rep);
                    merge.UnionMax(rep);
                    merge.Version(rep);
                }
            }
        }

        private static void BoundsFilterAndJoin()
        {
            // The filter keeps one combination: a mesh or skinned renderer with a mesh, enabled, active, off the radar
            // layer and not under a canvas. Each flag flipped alone drops it.
            Check(ScanPrefabRules.IsBoundsRenderer(true, true, true, true, false, false),
                "G2-S10: an enabled mesh renderer with a mesh on an active object must join.");
            Check(!ScanPrefabRules.IsBoundsRenderer(false, true, true, true, false, false),
                "G2-S10: a particle, line or trail renderer (not mesh or skinned) must not join.");
            Check(!ScanPrefabRules.IsBoundsRenderer(true, false, true, true, false, false),
                "G2-S10: a renderer with no mesh must not join.");
            Check(!ScanPrefabRules.IsBoundsRenderer(true, true, false, true, false, false),
                "G2-S10: a disabled renderer must not join.");
            Check(!ScanPrefabRules.IsBoundsRenderer(true, true, true, false, false, false),
                "G2-S10: a renderer on an inactive object must not join.");
            Check(!ScanPrefabRules.IsBoundsRenderer(true, true, true, true, true, false),
                "G2-S10: a renderer on the map-radar layer must not join.");
            Check(!ScanPrefabRules.IsBoundsRenderer(true, true, true, true, false, true),
                "G2-S10: a renderer under a canvas must not join.");

            // The join of three boxes is their union.
            Vector3[] mins = { new Vector3(0f, 0f, 0f), new Vector3(1f, -2f, 0.5f), new Vector3(-1f, 1f, 1f) };
            Vector3[] maxs = { new Vector3(2f, 1f, 1f), new Vector3(3f, 0f, 2f), new Vector3(0f, 4f, 1.5f) };
            Check(ScanPrefabRules.JoinBounds(mins, maxs, 3, out Vector3 min, out Vector3 max)
                && Near(min, -1f, -2f, 0f) && Near(max, 3f, 4f, 2f),
                "G2-S10: the join of three boxes must be their union (-1, -2, 0)..(3, 4, 2), got " + Text(min) + ".." + Text(max) + ".");
            Check(ScanPrefabRules.JoinBounds(mins, maxs, 2, out min, out max) && Near(min, 0f, -2f, 0f) && Near(max, 3f, 1f, 2f),
                "G2-S10: only the first count boxes must join.");

            // A NaN entry is skipped, not poisoning the union.
            Vector3[] nanMins = { mins[0], new Vector3(float.NaN, 0f, 0f), mins[2] };
            Vector3[] nanMaxs = { maxs[0], maxs[1], new Vector3(0f, float.NaN, 1.5f) };
            Check(ScanPrefabRules.JoinBounds(nanMins, nanMaxs, 3, out min, out max) && Near(min, 0f, 0f, 0f) && Near(max, 2f, 1f, 1f),
                "G2-S10: entries with a NaN must be skipped, leaving the first box, got " + Text(min) + ".." + Text(max) + ".");

            // Nothing left, or no size on any axis: false, and nothing written.
            Check(!ScanPrefabRules.JoinBounds(mins, maxs, 0, out min, out max) && Near(min, 0f, 0f, 0f) && Near(max, 0f, 0f, 0f),
                "G2-S10: no boxes must give no bounds.");
            Check(!ScanPrefabRules.JoinBounds(new[] { new Vector3(float.NaN, 0f, 0f) }, new[] { new Vector3(1f, 1f, 1f) }, 1, out min, out max),
                "G2-S10: only NaN entries must give no bounds.");
            Check(!ScanPrefabRules.JoinBounds(new[] { new Vector3(1f, 2f, 3f) }, new[] { new Vector3(1f, 2f, 3f) }, 1, out min, out max),
                "G2-S10: a union with no size on any axis must give no bounds.");
            Check(ScanPrefabRules.JoinBounds(new[] { new Vector3(0f, 0f, 1f) }, new[] { new Vector3(2f, 3f, 1f) }, 1, out min, out max)
                && Near(max, 2f, 3f, 1f),
                "G2-S10: a flat box (no depth) must still join.");
            Check(!ScanPrefabRules.JoinBounds(null, maxs, 3, out min, out max) && !ScanPrefabRules.JoinBounds(mins, null, 3, out min, out max),
                "G2-S10: missing lists must give no bounds.");

            // Nine eligible renderers keep the eight largest; the smallest drops.
            float[] volumes = { 5f, 9f, 1f, 7f, 3f, 8f, 2f, 6f, 4f };
            int[] picked = new int[ScanPrefabRules.BoundsKeep];
            int kept = ScanPrefabRules.KeepLargest(volumes, 9, ScanPrefabRules.BoundsKeep, picked);
            Check(kept == 8 && ScanPrefabRules.BoundsKeep == 8 && Array.IndexOf(picked, 2) < 0
                && picked[0] == 1 && picked[1] == 5 && picked[2] == 3 && picked[3] == 7 && picked[4] == 0 && picked[5] == 8 && picked[6] == 4 && picked[7] == 6,
                "G2-S10: nine volumes must keep the eight largest, largest first, dropping index 2, got " + string.Join(",", picked) + ".");

            // Ties go to the lower index.
            float[] equal = { 4f, 4f, 4f, 4f, 4f, 4f, 4f, 4f, 4f };
            kept = ScanPrefabRules.KeepLargest(equal, 9, 8, picked);
            Check(kept == 8 && picked[0] == 0 && picked[7] == 7 && Array.IndexOf(picked, 8) < 0,
                "G2-S10: equal volumes must keep the eight lowest indices, got " + string.Join(",", picked) + ".");

            // Fewer than the limit, none, a NaN volume, and a count under the array's length.
            kept = ScanPrefabRules.KeepLargest(new[] { 1f, 3f, 2f }, 3, 8, picked);
            Check(kept == 3 && picked[0] == 1 && picked[1] == 2 && picked[2] == 0, "G2-S10: three volumes must keep all three, largest first.");
            Check(ScanPrefabRules.KeepLargest(volumes, 0, 8, picked) == 0 && ScanPrefabRules.KeepLargest(null, 3, 8, picked) == 0,
                "G2-S10: no volumes must keep none.");
            kept = ScanPrefabRules.KeepLargest(new[] { 1f, float.NaN, 2f }, 3, 8, picked);
            Check(kept == 2 && picked[0] == 2 && picked[1] == 0, "G2-S10: a NaN volume must never be kept.");
            kept = ScanPrefabRules.KeepLargest(volumes, 4, 2, picked);
            Check(kept == 2 && picked[0] == 1 && picked[1] == 3, "G2-S10: only the first count volumes must compete, and keep must limit the result.");
        }

        private static Vector3[] Flat(float x0, float x1, float y0, float y1, float z)
        {
            return new[]
            {
                new Vector3(x0, y0, z), new Vector3(x1, y0, z), new Vector3(x0, y1, z), new Vector3(x1, y1, z),
                new Vector3(x0, y0, z + 1f), new Vector3(x1, y0, z + 1f), new Vector3(x0, y1, z + 1f), new Vector3(x1, y1, z + 1f),
            };
        }

        private static bool Near(float value, float expected) => Math.Abs(value - expected) <= Tolerance;

        private static bool Near(Vector2 point, float x, float y) => Near(point.x, x) && Near(point.y, y);

        private static bool Near(Vector3 point, float x, float y, float z) => Near(point.x, x) && Near(point.y, y) && Near(point.z, z);

        private static string Text(Vector2 point) => "(" + point.x.ToString(CultureInfo.InvariantCulture) + ", " + point.y.ToString(CultureInfo.InvariantCulture) + ")";

        private static string Text(Vector3 point) => "(" + point.x.ToString(CultureInfo.InvariantCulture) + ", " + point.y.ToString(CultureInfo.InvariantCulture)
            + ", " + point.z.ToString(CultureInfo.InvariantCulture) + ")";

        // A message form of a two-line text.
        private static string Escaped(string text) => text.Replace("\n", "\\n");
    }
}
