using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using ScanPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.ScanPath;

// #1523 K1: the Scan prefab's sweep ring and quota bar, and the node's distance, against the prefab built from the
// real contract table. Every message starts with its row id (K1-C1:) so a failure names its row. The stub rect has
// no anchor stretch, so the rows size the instance root themselves (1600 x 900: 900 / 1080 root units per 1080p px).
internal static partial class HudPrefabRendererRows
{
    private const float ScanRootWidth = 1600f;
    private const float ScanRootHeight = 900f;

    // K1-C1: the node and pin keep what they are built with; the distance orders the tag layout, nearest first, and is
    // never drawn.
    private static void ScanNodeCarriesItsDistance(Action<bool, string> check)
    {
        var centre = new Vector2(10f, 20f);
        var size = new Vector2(200f, 100f);
        var node = new HudScanNode(centre, size, "Thumper x2", 7, "12 m", 0, 4, 3, true, false, 12.5f);
        check(node.Centre == centre && node.Size == size && node.Header == "Thumper x2" && node.HeaderTail == 7 && node.Sub == "12 m"
            && node.AccentStart == 0 && node.AccentEnd == 4 && node.Barcode == 3 && node.Visible && !node.Merged && node.Distance == 12.5f,
            "K1-C1: HudScanNode must keep every field it is built with.");
        var pin = new HudScanPin(new Vector2(1f, 2f), "KEY", "30 m", 0, 2, 6, 0.5f, true, 90f);
        check(pin.Point == new Vector2(1f, 2f) && pin.Name == "KEY" && pin.Sub == "30 m" && pin.AccentStart == 0 && pin.AccentEnd == 2
            && pin.Barcode == 6 && pin.Alpha == 0.5f && pin.Edge && pin.Angle == 90f,
            "K1-C1: HudScanPin must keep every field it is built with.");

        var fixture = new PrefabFixture(HudSurface.Scan, HudPrefabContract.Scan);
        fixture.Slot.Bind(fixture.StockObject.transform);
        GameObject instance = fixture.Instance;
        var view = (IHudScanView)fixture.Slot.Attachment;
        var root = (RectTransform)instance.transform;
        root.sizeDelta = new Vector2(ScanRootWidth, ScanRootHeight);

        // Two nodes on one box: the nearer (node 1) takes the spot above the box, the farther goes beside it.
        view.SetNodeCount(2);
        view.SetNode(0, ScanBox(centre, size, "Thumper", "12 m", 20f));
        view.SetNode(1, ScanBox(centre, size, "Thumper", "12 m", 5f));
        view.PlayNodeAppear(0);
        view.PlayNodeAppear(1);
        view.Advance(1f);
        view.Advance(1.5f);
        Vector2 tag0 = ScanTagTopLeft(instance, ScanPath.Node(0), centre);
        Vector2 tag1 = ScanTagTopLeft(instance, ScanPath.Node(1), centre);

        // "Thumper" is 7 glyphs at the stub's 10 units each; the tag is two 21 px lines.
        var box = new Rect(centre.x - 0.5f * size.x, centre.y - 0.5f * size.y, size.x, size.y);
        var tagSize = new Vector2(70f, 2f * 21f * ScanTagPx);
        var nearestFirst = new HudScanTagLayout();
        nearestFirst.Set(0, box, true, tagSize);
        nearestFirst.Set(1, box, true, tagSize);
        nearestFirst.Place(new[] { 1, 0 }, 2, root.rect, ScanTagPx);
        var byIndex = new HudScanTagLayout();
        byIndex.Set(0, box, true, tagSize);
        byIndex.Set(1, box, true, tagSize);
        byIndex.Place(new[] { 0, 1 }, 2, root.rect, ScanTagPx);
        check(tag0 == nearestFirst.TopLeft(0) && tag1 == nearestFirst.TopLeft(1) && !(tag1 == byIndex.TopLeft(1)),
            $"K1-C1: two nodes on one box must lay their tags out nearest first (node 1 at 5 m above the box, node 0 at 20 m beside it), got ({tag0.x}, {tag0.y}) and ({tag1.x}, {tag1.y}).");

        TextMeshProUGUI name0 = Get<TextMeshProUGUI>(instance, ScanPath.Node(0) + "/" + ScanPath.Name);
        TextMeshProUGUI name1 = Get<TextMeshProUGUI>(instance, ScanPath.Node(1) + "/" + ScanPath.Name);
        TextMeshProUGUI sub0 = Get<TextMeshProUGUI>(instance, ScanPath.Node(0) + "/" + ScanPath.Sub);
        TextMeshProUGUI sub1 = Get<TextMeshProUGUI>(instance, ScanPath.Node(1) + "/" + ScanPath.Sub);
        check(name0.text == name1.text && sub0.text == sub1.text && ScanPlain(sub0.text) == "12 m" && ScanPlain(name0.text) == "Thumper",
            "K1-C1: nodes differing only in distance must draw the same Name and Sub text (the distance is not drawn).");
        fixture.Slot.Unbind();
    }

    // K1-C2: the sweep ring, built on the first in-range call as the root's first child.
    private static void ScanSweepRingFollowsTheProgress(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Scan, HudPrefabContract.Scan);
        fixture.Slot.Bind(fixture.StockObject.transform);
        GameObject instance = fixture.Instance;
        var view = (IHudScanView)fixture.Slot.Attachment;
        var root = (RectTransform)instance.transform;
        root.sizeDelta = new Vector2(ScanRootWidth, ScanRootHeight);

        int built = ScanDescendants(root);
        view.SetSweep(-1f);
        view.SetSweep(float.NaN);
        view.SetSweep(1.5f);
        check(ScanDescendants(root) == built && (object)root.Find("Sweep") == null,
            "K1-C2: before the first in-range SetSweep the instance hierarchy must be unchanged, whatever the out-of-range values.");

        view.SetSweep(0.5f);
        Transform sweep = root.Find("Sweep");
        bool ringBuilt = (object)sweep != null && ScanDescendants(root) == built + 1 && ReferenceEquals(root.GetChild(0), sweep);
        check(ringBuilt && sweep.gameObject.activeSelf,
            "K1-C2: SetSweep(0.5) must build one active ring object as the root's first child.");
        if (!ringBuilt)
        {
            fixture.Slot.Unbind();
            return;
        }

        HudScanSweepRing ring = sweep.GetComponent<HudScanSweepRing>();
        CanvasGroup group = sweep.GetComponent<CanvasGroup>();
        float end = 0.5f * (float)Math.Sqrt(ScanRootWidth * ScanRootWidth + ScanRootHeight * ScanRootHeight) * 1.05f;
        float pixel = ScanRootHeight / 1080f;
        check((object)ring != null && Math.Abs(ring.Radius - 0.5f * end) < 0.01f,
            $"K1-C2: at progress 0.5 the ring radius must be half the end radius ({0.5f * end}), got {ring?.Radius}.");
        check((object)ring != null && Math.Abs(ring.Thickness - 1.5f * pixel) < 1e-4f,
            $"K1-C2: the ring stroke must be 1.5 px at the 1080p reference ({1.5f * pixel} root units), got {ring?.Thickness}.");
        check((object)ring != null && ScanColourIs(ring.color, PrefabFixture.ScanInk) && !ring.raycastTarget,
            "K1-C2: the ring must draw in the renderer's ink and take no raycasts.");
        check((object)group != null && !ReferenceEquals(group, instance.GetComponent<CanvasGroup>()) && Near(group.alpha, 0.3f)
            && !group.ignoreParentGroups && !group.interactable && !group.blocksRaycasts,
            $"K1-C2: the ring must fade on its own CanvasGroup, 0.3 at progress 0.5 and still dimmed by the HUD's groups, got {group?.alpha}.");

        int dirtied = ring.VerticesDirtied;
        int alphaWrites = group.AlphaWrites;
        view.SetSweep(0.5f);
        check(ring.VerticesDirtied == dirtied && group.AlphaWrites == alphaWrites,
            "K1-C2: repeating the same progress must not dirty the ring's mesh or write its alpha again.");

        view.SetSweep(0.75f);
        check(ring.VerticesDirtied > dirtied && Near(group.alpha, 0.15f) && Math.Abs(ring.Radius - 0.75f * end) < 0.01f,
            $"K1-C2: a new progress must regrow the ring (radius {0.75f * end}) and fade it (alpha 0.15), got radius {ring.Radius} alpha {group.alpha}.");

        view.SetSweep(-1f);
        bool negative = !sweep.gameObject.activeSelf;
        view.SetSweep(0.25f);
        bool shownAgain = sweep.gameObject.activeSelf;
        view.SetSweep(1.5f);
        bool over = !sweep.gameObject.activeSelf;
        view.SetSweep(0.25f);
        view.SetSweep(float.NaN);
        check(negative && shownAgain && over && !sweep.gameObject.activeSelf && ScanDescendants(root) == built + 1,
            "K1-C2: SetSweep(-1), SetSweep(1.5) and SetSweep(NaN) must hide the ring, a progress in range must show it again, and none may build a second ring.");

        GameObject ringObject = sweep.gameObject;
        fixture.Slot.Unbind();
        check(ringObject == null && ring == null, "K1-C2: disposing the attachment must destroy the ring with the instance.");
        check(Runs(() => view.SetSweep(0.5f)), "K1-C2: SetSweep after the instance is destroyed must do nothing and not throw.");
    }

    // K1-C3: the quota bar, a code-built child of the Total.
    private static void ScanTotalBarFillsTheFraction(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Scan, HudPrefabContract.Scan);
        fixture.Slot.Bind(fixture.StockObject.transform);
        GameObject instance = fixture.Instance;
        var view = (IHudScanView)fixture.Slot.Attachment;
        var root = (RectTransform)instance.transform;
        root.sizeDelta = new Vector2(ScanRootWidth, ScanRootHeight);
        Transform total = root.Find(HudPrefabContract.ScanPath.Total);
        view.SetTotal("TOTAL $412", true);

        int built = ScanDescendants(root);
        view.SetTotalBar(-1f);
        view.SetTotalBar(float.NaN);
        check(ScanDescendants(root) == built && (object)total.Find("QuotaBar") == null,
            "K1-C3: a hidden fraction before the first shown one must build no bar.");

        view.SetTotalBar(0.25f);
        Transform bar = total.Find("QuotaBar");
        Transform fill = (object)bar == null ? null : bar.Find("Fill");
        bool barBuilt = (object)bar != null && (object)fill != null && ReferenceEquals(bar.parent, total) && bar.gameObject.activeSelf;
        check(barBuilt, "K1-C3: SetTotalBar(0.25) must show a QuotaBar track with a Fill under the Total.");
        if (!barBuilt)
        {
            fixture.Slot.Unbind();
            return;
        }

        var track = (RectTransform)bar;
        var fillRect = (RectTransform)fill;
        Color ink = PrefabFixture.ScanInk;
        Image trackImage = bar.GetComponent<Image>();
        Image fillImage = fill.GetComponent<Image>();
        check(track.anchorMin.x == 0f && track.anchorMax.x == 1f && track.pivot == new Vector2(1f, 1f)
            && fillRect.anchorMin.x == 0f && Near(fillRect.anchorMax.x, 0.25f),
            $"K1-C3: the track must span the Total's width, pivoted on its top-right corner so the show draws it in from the right, and the fill 25 % of it from the left, got fill {fillRect.anchorMin.x}..{fillRect.anchorMax.x}.");
        check(ScanColourIs(trackImage.color, new Color(ink.r, ink.g, ink.b, ink.a * 0.2f)) && ScanColourIs(fillImage.color, ink)
            && !trackImage.raycastTarget && !fillImage.raycastTarget,
            "K1-C3: the track must draw at 0.2 of the ink alpha and the fill at full ink, neither taking raycasts.");
        check(Near(track.sizeDelta.y, ScanRootHeight / 1080f),
            $"K1-C3: the bar must be 1 px at the 1080p reference ({ScanRootHeight / 1080f} root units) tall, got {track.sizeDelta.y}.");
        int trackColours = trackImage.ColorWrites;
        int fillColours = fillImage.ColorWrites;

        view.SetTotalBar(2f);
        check(Near(fillRect.anchorMax.x, 1f) && bar.gameObject.activeSelf, "K1-C3: a fraction above 1 must clamp to a full fill.");

        view.SetTotalBar(0f);
        check(bar.gameObject.activeSelf && fillRect.anchorMax.x == 0f && Near(trackImage.color.a, ink.a * 0.2f),
            "K1-C3: a zero fraction must show the track with an empty fill.");

        view.SetTotalBar(-1f);
        bool negative = !bar.gameObject.activeSelf;
        view.SetTotalBar(0.5f);
        bool shownAgain = bar.gameObject.activeSelf && Near(fillRect.anchorMax.x, 0.5f);
        view.SetTotalBar(float.NaN);
        check(negative && shownAgain && !bar.gameObject.activeSelf && ScanDescendants(root) == built + 2,
            "K1-C3: a fraction of -1 or NaN must hide the bar, a fraction in range must show it again, and none may build a second bar.");

        // The bar is the Total's child, so hiding the Total's group hides it too.
        view.SetTotalBar(0.5f);
        view.SetTotal("TOTAL $412", false);
        CanvasGroup totalGroup = total.GetComponent<CanvasGroup>();
        check(totalGroup.alpha == 0f && ReferenceEquals(bar.parent, total),
            "K1-C3: SetTotal(text, false) must hide the Total's group with the bar inside it.");
        view.SetTotal("TOTAL $412", true);
        check(totalGroup.alpha == 1f && bar.gameObject.activeSelf, "K1-C3: SetTotal(text, true) must show the Total and its bar again.");
        check(trackImage.ColorWrites == trackColours && fillImage.ColorWrites == fillColours,
            "K1-C3: the track and fill take the ink once when built; later fractions and the Total's visibility must write no colour.");
        fixture.Slot.Unbind();

        var noTotal = new PrefabFixture(HudSurface.Scan, HudPrefabContract.Scan, prefab: ScanPrefabWithout(ScanPath.Total));
        noTotal.Slot.Bind(noTotal.StockObject.transform);
        GameObject bare = noTotal.Instance;
        var bareView = (IHudScanView)noTotal.Slot.Attachment;
        int bareBuilt = ScanDescendants(bare.transform);
        check(Runs(() => { bareView.SetTotalBar(0.5f); bareView.SetTotalBar(-1f); bareView.SetTotalBar(2f); })
            && ScanDescendants(bare.transform) == bareBuilt && (object)bare.transform.Find("QuotaBar") == null,
            "K1-C3: a prefab without a Total must ignore SetTotalBar, without an exception and without building a bar.");
        noTotal.Slot.Unbind();
    }

    private static int ScanDescendants(Transform node)
    {
        int count = 0;
        for (int i = 0; i < node.childCount; i++)
            count += 1 + ScanDescendants(node.GetChild(i));
        return count;
    }

    private static bool ScanColourIs(Color actual, Color expected) =>
        Math.Abs(actual.r - expected.r) < 1e-4f && Math.Abs(actual.g - expected.g) < 1e-4f
        && Math.Abs(actual.b - expected.b) < 1e-4f && Math.Abs(actual.a - expected.a) < 1e-4f;
}
