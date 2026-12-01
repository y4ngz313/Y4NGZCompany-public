using System;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using PickupRowsPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.PickupRowsPath;

// The drop-off rows on screen: the real PickupRows attachment over a stub prefab shaped as the Hairline bundle authors it
// (Rows scaled 506.25 / 1080 of the box, its bottom-right corner 230 px in from the box's right and 394 px up, the rows
// 390 x 48 on its bottom-left), under the theme canvas's scale, its 1.77 box and the HUD scale, at three resolutions.
// Every rect is measured in screen px from its world corners, on unscaled time stepped at 60 fps. DR5a-b: no two rows
// ever overlap and the names keep their px sizes; DR5c: a lane read from rects elsewhere on the canvas, in px above the
// rows.
internal static partial class HudPrefabRendererRows
{
    private const float PickupHeadAlpha = 0.85f;
    private const float PickupDim = 0.55f;
    // The theme canvas scales by min(width / 900, height / 450); its box fits inside at 1.77.
    private const float BoxAspect = 1.77f;
    // Box units per 1080p px: the box is 506.25 units tall at 16:9.
    private const float PxPerBoxUnit = 1080f / 506.25f;
    private const float RowsStart = 500f;

    private static readonly Vector3[] PickupCorners = new Vector3[4];

    internal static void RunPickupRowsLayout(Action<bool, string> check)
    {
        (int Width, int Height)[] screens = { (1920, 1080), (2560, 1440), (3440, 1440) };
        float[] hudScales = { 1f, 0.7f };
        foreach ((int width, int height) in screens)
        {
            foreach (float hudScale in hudScales)
                PickupRowsNeverOverlap(check, width, height, hudScale);
        }

        PickupLaneReadInPx(check, 1920, 1080, 1f);
        PickupLaneReadInPx(check, 3440, 1440, 0.7f);
    }

    // One to five drop-offs at once, each count on a fresh instance: the rows reveal one after another and a fifth waits for
    // the oldest's exit; every frame to the end of the last reveal, no two shown rows share a screen pixel row, and n posts
    // hold exactly n rows on screen at once (four at most).
    private static void PickupRowsNeverOverlap(Action<bool, string> check, int width, int height, float hudScale)
    {
        int overlaps = 0, seen = 0;
        var most = new int[5];
        float closest = float.MaxValue, name = float.NaN, small = float.NaN;
        bool held = true, fifth = false;
        for (int posts = 1; posts <= 5; posts++)
        {
            var fixture = new PrefabFixture(HudSurface.PickupRows, HudPrefabContract.PickupRows);
            fixture.Slot.Bind(fixture.StockObject.transform);
            var rows = (HudPickupRowsPrefabAttachment)fixture.Slot.Attachment;
            RectTransform instance = MountPickupRows(fixture, width, height, hudScale);

            Time.unscaledTime = RowsStart;
            IHudPickupRowsView view = rows;
            for (int i = 0; i < posts; i++)
            {
                string itemName = i == 1 ? new string('a', 23) : "Brass bell";
                view.Post(HudPickupRowItem.From(itemName, true, 60 + i, false, false, null));
            }

            for (int frame = 0; frame <= 4 * 60; frame++)
            {
                Time.unscaledTime = RowsStart + frame / 60f;
                rows.Step();
                int shown = 0;
                for (int a = 0; a < PickupRowsPath.RowCount; a++)
                {
                    RectTransform rowA = PickupRow(instance, a);
                    if (!rowA.gameObject.activeSelf)
                        continue;
                    shown++;
                    fifth |= posts == 5 && a == 4;
                    for (int b = a + 1; b < PickupRowsPath.RowCount; b++)
                    {
                        RectTransform rowB = PickupRow(instance, b);
                        if (!rowB.gameObject.activeSelf)
                            continue;
                        float gap = Math.Max(Corner(rowA, 0).y, Corner(rowB, 0).y) - Math.Min(Corner(rowA, 1).y, Corner(rowB, 1).y);
                        closest = Math.Min(closest, gap);
                        if (gap < 0f)
                            overlaps++;
                    }
                }

                seen |= 1 << shown;
                most[posts - 1] = Math.Max(most[posts - 1], shown);
            }

            held &= posts < 5 ? most[posts - 1] == posts : most[posts - 1] >= 4;
            if (posts == 5)
            {
                name = NameLabel(instance, 0).fontSize;
                small = NameLabel(instance, 1).fontSize;
            }

            fixture.Slot.Unbind();
        }

        check(overlaps == 0 && held && fifth,
            $"DR5a: at {width}x{height}, HUD scale {hudScale}, no two drop-off rows ever overlap on screen (1 to 5 posted: at most {most[0]}, {most[1]}, {most[2]}, {most[3]}, {most[4]} shown at once; frames held {ShownCounts(seen)} rows; {overlaps} overlapping frame pairs, closest gap {closest:0.##} px, fifth shown {fifth})");
        check(name == 22f && small == 18f,
            $"DR5b: at {width}x{height}, HUD scale {hudScale}, a name is 22 px and a long one 18 px of the rows' 1080p px (got {name:0.##} and {small:0.##})");
    }

    // The row counts some frame showed (bit n of seen: n rows on screen), as "1, 2, 3, 4".
    private static string ShownCounts(int seen)
    {
        var counts = new System.Collections.Generic.List<string>();
        for (int n = 1; n <= PickupRowsPath.RowCount; n++)
        {
            if ((seen & (1 << n)) != 0)
                counts.Add(n.ToString());
        }

        return string.Join(", ", counts);
    }

    // A floor 74.2 px and a ceiling 200 px above the rows' bottom edge, as rects beside the rows: the rows stand 20 px over
    // the floor, one row fits under the ceiling and the others wait.
    private static void PickupLaneReadInPx(Action<bool, string> check, int width, int height, float hudScale)
    {
        var fixture = new PrefabFixture(HudSurface.PickupRows, HudPrefabContract.PickupRows);
        fixture.Slot.Bind(fixture.StockObject.transform);
        var rows = (HudPickupRowsPrefabAttachment)fixture.Slot.Attachment;
        RectTransform instance = MountPickupRows(fixture, width, height, hudScale);
        RectTransform rowsRect = (RectTransform)instance.Find(PickupRowsPath.Rows);
        RectTransform floor = BesideRows(instance, rowsRect, 74.2f - 30f, 30f);
        RectTransform ceiling = BesideRows(instance, rowsRect, 200f, 30f);

        Time.unscaledTime = RowsStart;
        IHudPickupRowsView view = rows;
        view.SetLane(new FixedLane(floor, ceiling));
        for (int i = 0; i < 3; i++)
            view.Post(HudPickupRowItem.From("Brass bell", true, 60 + i, false, false, null));
        for (int frame = 0; frame <= 60; frame++)
        {
            Time.unscaledTime = RowsStart + frame / 60f;
            rows.Step();
        }

        float unit = (Corner(rowsRect, 1).y - Corner(rowsRect, 0).y) / HudPickupRowStack.RowHeight;
        int shown = 0;
        RectTransform first = null;
        for (int n = 0; n < PickupRowsPath.RowCount; n++)
        {
            RectTransform row = PickupRow(instance, n);
            if (!row.gameObject.activeSelf)
                continue;
            shown++;
            first = first ?? row;
        }

        float floorTop = Corner(floor, 1).y, ceilingBottom = Corner(ceiling, 0).y;
        bool standsOnFloor = first != null && Math.Abs(Corner(first, 0).y - (floorTop + HudPickupRowStack.LaneGap * unit)) < 0.01f;
        bool underCeiling = first != null && Corner(first, 1).y <= ceilingBottom - HudPickupRowStack.LaneGap * unit + 0.01f;
        check(shown == 1 && standsOnFloor && underCeiling,
            $"DR5c: at {width}x{height}, HUD scale {hudScale}, the lane is read in px: the row stands 20 px over the floor, under the ceiling's 20 px, and the other two wait ({shown} shown, bottom {(first != null ? Corner(first, 0).y : float.NaN):0.##} over a floor at {floorTop:0.##}, {unit:0.###} screen px a px)");
        fixture.Slot.Unbind();
    }

    // The screen (the theme canvas, scaled to it), its box, the HUD scale layer (the fixture's canvas) and the PickupRows
    // instance filling the box, shaped as authored; returns the instance.
    private static RectTransform MountPickupRows(PrefabFixture fixture, int width, int height, float hudScale)
    {
        float scale = Math.Min(width / 900f, height / 450f);
        var canvas = new Vector2(width / scale, height / scale);
        Vector2 box = canvas.x / canvas.y > BoxAspect ? new Vector2(canvas.y * BoxAspect, canvas.y) : new Vector2(canvas.x, canvas.x / BoxAspect);

        var screen = (RectTransform)new GameObject("Screen").transform;
        screen.localScale = new Vector3(scale, scale, 1f);
        screen.pivot = Vector2.zero;
        screen.sizeDelta = canvas;
        RectTransform boxRect = CentredIn(new GameObject("Box").transform, screen, box);
        RectTransform layer = CentredIn(fixture.Canvas, boxRect, box);
        layer.localScale = new Vector3(hudScale, hudScale, 1f);
        RectTransform instance = CentredIn(fixture.Instance.transform, layer, box);

        var rows = (RectTransform)instance.Find(PickupRowsPath.Rows);
        rows.anchorMin = rows.anchorMax = rows.pivot = new Vector2(1f, 0f);
        rows.localScale = new Vector3(1f / PxPerBoxUnit, 1f / PxPerBoxUnit, 1f);
        rows.sizeDelta = new Vector2(390f, HudPickupRowStack.RowHeight);
        rows.anchoredPosition = new Vector2((1690f - 1920f) / PxPerBoxUnit, (1080f - 686f) / PxPerBoxUnit);
        for (int n = 0; n < PickupRowsPath.RowCount; n++)
        {
            RectTransform row = PickupRow(instance, n);
            row.anchorMin = row.anchorMax = row.pivot = Vector2.zero;
            row.sizeDelta = new Vector2(390f, HudPickupRowStack.RowHeight);
        }

        return instance;
    }

    private static RectTransform CentredIn(Transform node, RectTransform parent, Vector2 size)
    {
        node.SetParent(parent, false);
        var rect = (RectTransform)node;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = Vector2.zero;
        return rect;
    }

    // A rect on the instance beside the rows, its bottom `above` px over the rows' bottom edge and `height` px tall.
    private static RectTransform BesideRows(RectTransform instance, RectTransform rows, float above, float height)
    {
        var rect = (RectTransform)new GameObject("Lane").transform;
        rect.SetParent(instance, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0f);
        rect.sizeDelta = new Vector2(390f / PxPerBoxUnit, height / PxPerBoxUnit);
        rect.anchoredPosition = new Vector2(rows.anchoredPosition.x, rows.anchoredPosition.y + above / PxPerBoxUnit);
        return rect;
    }

    private static RectTransform PickupRow(RectTransform instance, int n) => (RectTransform)instance.Find(PickupRowsPath.Row(n));

    private static TextMeshProUGUI NameLabel(RectTransform instance, int n) =>
        instance.Find(PickupRowsPath.Row(n) + "/" + PickupRowsPath.Name).GetComponent<TextMeshProUGUI>();

    // A world (screen px) corner: 0 bottom-left, 1 top-left.
    private static Vector3 Corner(RectTransform rect, int corner)
    {
        rect.GetWorldCorners(PickupCorners);
        return PickupCorners[corner];
    }

    private sealed class FixedLane : IHudPickupLane
    {
        private readonly RectTransform _floor;
        private readonly RectTransform _ceiling;

        internal FixedLane(RectTransform floor, RectTransform ceiling)
        {
            _floor = floor;
            _ceiling = ceiling;
        }

        public void Read(out RectTransform floor, out RectTransform ceiling)
        {
            floor = _floor;
            ceiling = _ceiling;
        }
    }
}
