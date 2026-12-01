using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using ScanPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.ScanPath;

// #1523 K2: the Scan prefab's threat corners, pulse and pin markers, against the prefab built from the real contract
// table. Every message starts with its row id (K2-C1:) so a failure names its row. The stub rect has no anchor
// stretch, so the rows size the instance root themselves (as the K1 rows do).
internal static partial class HudPrefabRendererRows
{
    // K2-C1: the threat corners are authored under each box; only a node set as a threat shows them, from the next Advance.
    private static void ScanThreatCornersMarkOnlyThreatNodes(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Scan, HudPrefabContract.Scan);
        fixture.Slot.Bind(fixture.StockObject.transform);
        GameObject instance = fixture.Instance;
        var view = (IHudScanView)fixture.Slot.Attachment;
        var root = (RectTransform)instance.transform;
        root.sizeDelta = new Vector2(ScanRootWidth, ScanRootHeight);
        view.SetNodeCount(2);
        view.SetNode(0, ScanBox(new Vector2(10f, 20f), new Vector2(80f, 120f), "Thumper", "12 m"));
        view.SetNode(1, ScanBox(new Vector2(-300f, 5f), new Vector2(40f, 30f), "Gold bar", "7 m"));
        view.PlayNodeAppear(0);
        view.PlayNodeAppear(1);
        view.Advance(1f);

        GameObject threat0 = Node(instance, ScanPath.Node(0) + "/" + ScanPath.Threat);
        GameObject threat1 = Node(instance, ScanPath.Node(1) + "/" + ScanPath.Threat);
        int built = ScanDescendants(root);
        view.SetNodeThreat(1, false);
        view.SetNodeThreat(16, true);
        view.SetNodeThreat(-1, true);
        view.Advance(1.1f);
        check(!threat0.activeSelf && !threat1.activeSelf && ScanDescendants(root) == built,
            "K2-C1: the authored Box/Threat must be off on a node never set as a threat, and SetNodeThreat(false) or an index outside 0..15 must change nothing.");

        view.SetNodeThreat(0, true);
        bool stored = !threat0.activeSelf;
        view.Advance(1.2f);
        check(stored && threat0.activeSelf && !threat1.activeSelf && ScanDescendants(root) == built,
            "K2-C1: SetNodeThreat(0, true) must turn node 0's authored Box/Threat on at the next Advance, building nothing and leaving node 1's off.");

        view.SetNodeThreat(0, false);
        view.Advance(1.3f);
        bool off = !threat0.activeSelf;
        view.SetNodeThreat(0, true);
        view.Advance(1.4f);
        check(off && threat0.activeSelf && ScanDescendants(root) == built,
            "K2-C1: SetNodeThreat(0, false) must turn the corners off and SetNodeThreat(0, true) on again, without building anything.");

        fixture.Slot.Unbind();
        check(Runs(() => { view.SetNodeThreat(0, true); view.Advance(2f); }),
            "K2-C1: SetNodeThreat and Advance after the instance is destroyed must do nothing and not throw.");
    }

    // K2-C2: the pulse is written on each threat node's Box/Threat group at the next Advance; the box and tag keep theirs.
    private static void ScanThreatPulseWritesOnlyThreatCorners(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Scan, HudPrefabContract.Scan);
        fixture.Slot.Bind(fixture.StockObject.transform);
        GameObject instance = fixture.Instance;
        var view = (IHudScanView)fixture.Slot.Attachment;
        var root = (RectTransform)instance.transform;
        root.sizeDelta = new Vector2(ScanRootWidth, ScanRootHeight);
        view.SetNodeCount(2);
        view.SetNode(0, ScanBox(new Vector2(10f, 20f), new Vector2(80f, 120f), "Thumper", "12 m"));
        view.SetNode(1, ScanBox(new Vector2(-300f, 5f), new Vector2(40f, 30f), "Gold bar", "7 m"));
        view.PlayNodeAppear(0);
        view.PlayNodeAppear(1);
        view.Advance(1f);
        view.Advance(1.5f);

        CanvasGroup threat0 = Get<CanvasGroup>(instance, ScanPath.Node(0) + "/" + ScanPath.Threat);
        CanvasGroup threat1 = Get<CanvasGroup>(instance, ScanPath.Node(1) + "/" + ScanPath.Threat);
        CanvasGroup box0 = Get<CanvasGroup>(instance, ScanPath.Node(0) + "/" + ScanPath.Box);
        CanvasGroup tag0 = Get<CanvasGroup>(instance, ScanPath.Node(0) + "/" + ScanPath.Tag);
        view.SetThreatPulse(0.7f);
        view.Advance(1.6f);
        check(threat0.AlphaWrites == 0 && threat1.AlphaWrites == 0, "K2-C2: with no threat node, the pulse must write no group.");

        view.SetNodeThreat(0, true);
        view.Advance(1.7f);
        check(Near(threat0.alpha, 0.7f) && threat1.AlphaWrites == 0 && box0.alpha == 1f && tag0.alpha == 1f
            && (object)Node(instance, ScanPath.Node(0)).GetComponent<CanvasGroup>() == null,
            $"K2-C2: SetThreatPulse(0.7) must write 0.7 on the threat node's Box/Threat group only (node 1's corners, node 0's box and tag keep their alpha, no group is added to the node), got {threat0.alpha}.");

        int writes = threat0.AlphaWrites;
        view.SetThreatPulse(0.7f);
        view.Advance(1.8f);
        check(threat0.AlphaWrites == writes, "K2-C2: repeating the same pulse must not write the group again.");

        view.SetThreatPulse(1.7f);
        view.Advance(1.9f);
        bool over = Near(threat0.alpha, 1f);
        view.SetThreatPulse(-0.3f);
        view.Advance(2f);
        bool under = threat0.alpha == 0f;
        view.SetThreatPulse(float.NaN);
        view.Advance(2.1f);
        check(over && under && Near(threat0.alpha, 1f),
            "K2-C2: a pulse above 1 must clamp to 1, below 0 to 0, and NaN must read as 1.");

        view.SetThreatPulse(0.7f);
        view.SetNodeThreat(1, true);
        view.Advance(2.2f);
        check(Near(threat1.alpha, 0.7f), "K2-C2: a node turned into a threat must take the current pulse at the next Advance.");

        view.SetNodeThreat(0, false);
        view.SetThreatPulse(0.4f);
        writes = threat0.AlphaWrites;
        view.Advance(2.3f);
        check(!threat0.gameObject.activeSelf && threat0.AlphaWrites == writes && Near(threat1.alpha, 0.4f),
            "K2-C2: SetNodeThreat(false) must turn the node's corners off and later pulses must skip them.");

        fixture.Slot.Unbind();
    }

    // K2-C3: an on-screen pin draws its authored bracket and dot on the point, grows them with its decode, puts its tag
    // where the layout puts it against the bracket and its barcode under the bracket.
    private static void ScanPinDrawsItsBracketTagAndBarcode(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Scan, HudPrefabContract.Scan);
        fixture.Slot.Bind(fixture.StockObject.transform);
        GameObject instance = fixture.Instance;
        var view = (IHudScanView)fixture.Slot.Attachment;
        var root = (RectTransform)instance.transform;
        root.sizeDelta = new Vector2(ScanRootWidth, ScanRootHeight);

        var stray = new HudScanPin(Vector2.zero, "X", string.Empty, 0, 0, -1, 1f, false, 0f);
        bool noThrow = Runs(() => view.SetPin(HudScanPin.MaxCount, stray)) & Runs(() => view.SetPin(-1, stray));
        view.SetPin(0, default);
        view.Advance(1f);
        check(noThrow && ActiveIndices(instance, ScanPath.PinCount, ScanPath.Pin) == "",
            "K2-C3: a default (hidden) pin must stay off, and an index outside 0..3 must be ignored without an exception.");

        string pin0 = ScanPath.Pin(0);
        GameObject pinObject = Node(instance, pin0);
        RectTransform corners = Rt(instance, pin0 + "/" + ScanPath.Corners);
        RectTransform dot = Rt(instance, pin0 + "/" + ScanPath.Dot);
        GameObject chevron = Node(instance, pin0 + "/" + ScanPath.Chevron);
        CanvasGroup pinGroup = Get<CanvasGroup>(instance, pin0);
        CanvasGroup tagGroup = Get<CanvasGroup>(instance, pin0 + "/" + ScanPath.Tag);
        Image barcode = Get<Image>(instance, pin0 + "/" + ScanPath.Barcode);
        Sprite own = Get<Image>(instance, ScanPath.BarcodeSprite(5)).sprite;
        var point = new Vector2(120f, -40f);
        var gold = new HudScanPin(point, "GOLD BAR", "$58 12m", 0, 3, 5, 1f, false, 0f);
        view.SetPin(0, gold);
        bool stored = !pinObject.activeSelf;
        view.Advance(2f);
        float authored = barcode.color.a;
        check(stored && pinObject.activeSelf && Rt(instance, pin0).anchoredPosition == point && pinGroup.alpha == 1f
            && corners.gameObject.activeSelf && dot.gameObject.activeSelf && !chevron.activeSelf
            && corners.sizeDelta == Vector2.zero && dot.sizeDelta == Vector2.zero && tagGroup.alpha == 0f && !barcode.enabled,
            "K2-C3: a shown pin must draw from the next Advance: Pin0 on the point at its alpha, Corners and Dot on at size 0, the Chevron off, the tag and barcode not yet started.");

        // The 28 px bracket and 4 px dot grow with the pin; from +50 ms the barcode swaps patterns at 0.55 of its alpha.
        view.Advance(2.06f);
        bool swapping = barcode.enabled && (object)barcode.sprite != null && !ReferenceEquals(barcode.sprite, own)
            && Near(barcode.color.a, authored * 0.55f);
        view.Advance(2.075f);
        bool growing = ScanNear(corners.sizeDelta.x, 28f * ScanTagPx * 0.875f) && ScanNear(corners.sizeDelta.y, 28f * ScanTagPx * 0.875f)
            && ScanNear(dot.sizeDelta.x, 4f * ScanTagPx * 0.875f);
        view.Advance(2.15f);
        check(swapping && growing && ScanNear(corners.sizeDelta.x, 28f * ScanTagPx) && ScanNear(dot.sizeDelta.y, 4f * ScanTagPx),
            $"K2-C3: the bracket and dot must grow to 0.875 at +75 ms and to 28 px and 4 px at +150 ms, and the barcode must swap patterns at 0.55 of its alpha once the tag starts, got {corners.sizeDelta.x}.");

        view.Advance(2.5f);
        TextMeshProUGUI name = Get<TextMeshProUGUI>(instance, pin0 + "/" + ScanPath.Name);
        TextMeshProUGUI sub = Get<TextMeshProUGUI>(instance, pin0 + "/" + ScanPath.Sub);
        Image tick = Get<Image>(instance, pin0 + "/" + ScanPath.Tick);
        check(name.text == "<alpha=#FF>GOLD BAR" && sub.text == "<color=#33E64D><alpha=#FF>$58<color=#FAF7F5><alpha=#D9> 12m"
            && tick.enabled && ScanColourIs(tick.color, PrefabFixture.ScanClassColours[0]) && tagGroup.alpha == 1f,
            $"K2-C3: a settled pin tag must read its name at full alpha and its second line with the accent run in the scrap class colour, its tick on in that colour, got '{name.text}' and '{sub.text}'.");
        RectTransform barcodeRect = barcode.rectTransform;
        check(barcode.enabled && ReferenceEquals(barcode.sprite, own) && Near(barcode.color.a, authored)
            && ScanNear(barcodeRect.anchoredPosition.x, -14f * ScanTagPx) && ScanNear(barcodeRect.anchoredPosition.y, -19f * ScanTagPx),
            "K2-C3: the settled barcode must show its own pattern (Sprites/Barcode5) at its authored alpha with its top-left 5 px under the bracket's bottom-left corner.");

        // "GOLD BAR" is 8 glyphs at the stub's 10 units each; the tag is two 21 px lines against the 28 px bracket.
        float half = 14f * ScanTagPx;
        var reference = new HudScanTagLayout();
        reference.Set(ScanPath.NodeCount, new Rect(point.x - half, point.y - half, 2f * half, 2f * half), false, new Vector2(80f, 2f * 21f * ScanTagPx));
        reference.Place(new[] { ScanPath.NodeCount }, 1, root.rect, ScanTagPx);
        Vector2 tag = ScanTagTopLeft(instance, pin0, point);
        check(tag == reference.TopLeft(ScanPath.NodeCount),
            $"K2-C3: the pin's tag must go where the layout puts it against the bracket, got ({tag.x}, {tag.y}).");

        int nameWrites = name.CharArrayWrites;
        view.SetPin(0, gold);
        view.Advance(2.6f);
        check(name.CharArrayWrites == nameWrites && ScanNear(corners.sizeDelta.x, 28f * ScanTagPx),
            "K2-C3: repeating the same pin must restart nothing and write no text.");

        // A new second line (the metres ticking) or alpha redraws at once; a new name restarts the grow and decode.
        view.SetPin(0, new HudScanPin(point, "GOLD BAR", "$58 11m", 0, 3, 5, 0.4f, false, 0f));
        view.Advance(2.7f);
        bool retext = ScanPlain(sub.text) == "$58 11m" && ScanNear(corners.sizeDelta.x, 28f * ScanTagPx) && Near(pinGroup.alpha, 0.4f);
        view.SetPin(0, new HudScanPin(new Vector2(5f, 6f), "KEY", "$12 11m", 0, 3, 5, 1f, false, 0f));
        view.Advance(2.8f);
        check(retext && corners.sizeDelta == Vector2.zero && tagGroup.alpha == 0f && Rt(instance, pin0).anchoredPosition == new Vector2(5f, 6f),
            "K2-C3: a changed second line or alpha must redraw the same marker without a restart, and a new name must restart its grow and decode on the new point.");

        view.SetPin(0, default);
        view.Advance(3f);
        bool hidden = !pinObject.activeSelf;
        view.SetPin(0, new HudScanPin(point, "KEY", string.Empty, 0, 0, -1, 0f, false, 0f));
        view.Advance(3.1f);
        bool zero = !pinObject.activeSelf;
        view.SetPin(0, new HudScanPin(point, "KEY", string.Empty, 0, 0, -1, float.NaN, false, 0f));
        view.Advance(3.2f);
        bool nan = !pinObject.activeSelf;
        view.SetPin(0, new HudScanPin(point, "KEY", string.Empty, 0, 0, -1, 1f, false, 0f));
        view.Advance(3.3f);
        bool restarted = pinObject.activeSelf && corners.sizeDelta == Vector2.zero;
        view.Advance(3.7f);
        check(hidden && zero && nan && restarted && !barcode.enabled,
            "K2-C3: an alpha of 0, NaN or default must hide the pin, showing it again must restart its grow, and a pattern below 0 must draw no barcode.");

        fixture.Slot.Unbind();
        check(Runs(() => { view.SetPin(0, gold); view.Advance(4f); }),
            "K2-C3: SetPin and Advance after the instance is destroyed must do nothing and not throw.");
    }

    // K2-C4: an edge pin draws the authored chevron on the tip, turned toward the node, with its tag 24 px inward of the
    // tip and kept 4 px inside the screen, and no bracket, dot, tick or barcode.
    private static void ScanEdgePinPutsItsTagInward(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Scan, HudPrefabContract.Scan);
        fixture.Slot.Bind(fixture.StockObject.transform);
        GameObject instance = fixture.Instance;
        var view = (IHudScanView)fixture.Slot.Attachment;
        var root = (RectTransform)instance.transform;
        root.sizeDelta = new Vector2(ScanRootWidth, ScanRootHeight);

        string pin1 = ScanPath.Pin(1);
        RectTransform chevron = Rt(instance, pin1 + "/" + ScanPath.Chevron);
        GameObject corners = Node(instance, pin1 + "/" + ScanPath.Corners);
        GameObject dot = Node(instance, pin1 + "/" + ScanPath.Dot);
        Image tick = Get<Image>(instance, pin1 + "/" + ScanPath.Tick);
        Image barcode = Get<Image>(instance, pin1 + "/" + ScanPath.Barcode);
        RectTransform tag = Rt(instance, pin1 + "/" + ScanPath.Tag);
        var tip = new Vector2(790f, 0f);
        view.SetPin(1, new HudScanPin(tip, "KEY", "30m", 0, 0, 2, 1f, true, 0f));
        view.Advance(1f);
        view.Advance(1.5f);
        check(Node(instance, pin1).activeSelf && Rt(instance, pin1).anchoredPosition == tip && chevron.gameObject.activeSelf
            && !corners.activeSelf && !dot.activeSelf && !tick.enabled && !barcode.enabled,
            "K2-C4: an edge pin must sit on the tip with the Chevron on and the Corners, Dot, tick and barcode off (a pattern set or not).");

        // "KEY" and "30m" are 30 units wide at the stub's 10 per glyph; the tag is two 21 px lines.
        float reach = 24f * ScanTagPx;
        float width = 30f;
        float height = 2f * 21f * ScanTagPx;
        check(Near(chevron.localEulerAngles.z, 0f) && ScanNear(tag.anchoredPosition.x, -reach - width) && ScanNear(tag.anchoredPosition.y, 0.5f * height),
            $"K2-C4: at angle 0 the tag must end 24 px left of the tip, centred on it vertically, got ({tag.anchoredPosition.x}, {tag.anchoredPosition.y}).");

        view.SetPin(1, new HudScanPin(new Vector2(-790f, 0f), "KEY", "30m", 0, 0, 2, 1f, true, 180f));
        view.Advance(1.6f);
        check(Near(chevron.localEulerAngles.z, 180f) && ScanNear(tag.anchoredPosition.x, reach) && ScanNear(tag.anchoredPosition.y, 0.5f * height),
            $"K2-C4: at angle 180 the chevron must turn 180 degrees and the tag start 24 px right of the tip, got ({tag.anchoredPosition.x}, {tag.anchoredPosition.y}).");

        view.SetPin(1, new HudScanPin(new Vector2(0f, 440f), "KEY", "30m", 0, 0, 2, 1f, true, 90f));
        view.Advance(1.7f);
        check(Near(chevron.localEulerAngles.z, 90f) && ScanNear(tag.anchoredPosition.x, -0.5f * width) && ScanNear(tag.anchoredPosition.y, -reach),
            $"K2-C4: at angle 90 the tag must be centred under the tip with its top 24 px below it, got ({tag.anchoredPosition.x}, {tag.anchoredPosition.y}).");

        // SetScreen's rect bounds it: a tag that would cross its top stays 4 px inside.
        view.SetScreen(new Vector2(-400f, -200f), new Vector2(400f, 200f));
        view.SetPin(1, new HudScanPin(new Vector2(395f, 199f), "KEY", "30m", 0, 0, 2, 1f, true, 0f));
        view.Advance(1.8f);
        check(ScanNear(tag.anchoredPosition.x, -reach - width) && ScanNear(tag.anchoredPosition.y, 200f - 4f * ScanTagPx - 199f),
            $"K2-C4: an edge tag past the top of the SetScreen rect must be held 4 px inside it, got ({tag.anchoredPosition.x}, {tag.anchoredPosition.y}).");

        view.SetPin(1, new HudScanPin(new Vector2(200f, 100f), "KEY", "30m", 0, 0, 2, 1f, false, 0f));
        view.Advance(1.9f);
        check(!chevron.gameObject.activeSelf && corners.activeSelf && dot.activeSelf && tick.enabled && barcode.enabled
            && ReferenceEquals(barcode.sprite, Get<Image>(instance, ScanPath.BarcodeSprite(2)).sprite),
            "K2-C4: a pin back on screen must swap the Chevron for its bracket, dot, tick and barcode.");

        fixture.Slot.Unbind();
    }
}
