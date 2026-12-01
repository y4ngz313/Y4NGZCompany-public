using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.Fonts;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Hairline;
using ContractCardPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.ContractCardPath;
using ScanPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.ScanPath;

// #1523 S8: the group 2 prefab renderers (Scan, Notifications, ControlTips, ContractCard) and the
// source seam, against prefabs built from the real contract table. Every message starts with its row id
// (P13:) so a failure names its row. The pooled roots, rows and optional sections are authored inactive.
internal static partial class HudPrefabRendererRows
{
    private static void ScanDrawsPooledNodesFromConsumerPoints(Action<bool, string> check)
    {
        int acquired = VanillaFonts.Acquired;
        int released = VanillaFonts.Released;
        var fixture = new PrefabFixture(HudSurface.Scan, HudPrefabContract.Scan);
        fixture.Slot.Bind(fixture.StockObject.transform);
        GameObject instance = fixture.Instance;
        var view = fixture.Slot.Attachment as IHudScanView;
        check(AttachedAndHidden(fixture) && view != null,
            "P13: binding a stock Scan view must instantiate the prefab once under the theme canvas, rent it once, expose IHudScanView and hide the stock group (alpha and HUDElement target 0).");
        bool rich = Get<TextMeshProUGUI>(instance, ScanPath.Total).richText;
        for (int t = 0; t < ScanTagCount; t++)
        {
            rich &= Get<TextMeshProUGUI>(instance, ScanTagOwner(t) + "/" + ScanPath.Name).richText
                && Get<TextMeshProUGUI>(instance, ScanTagOwner(t) + "/" + ScanPath.Sub).richText;
        }
        check(rich, "P13: Scan must enable rich text at bind on every node's and pin's Tag/Name and Tag/Sub and on the Total.");
        check(VanillaFonts.Acquired == acquired,
            "P13: with no HUD clock to copy the underlay from, binding Scan must take no underlay copy.");
        var root = (RectTransform)instance.transform;
        root.sizeDelta = new Vector2(ScanRootWidth, ScanRootHeight);

        // The setters store and Advance draws: a node needs PlayNodeAppear and the next Advance before it shows.
        string node0 = ScanPath.Node(0);
        GameObject nodeObject0 = Node(instance, node0);
        RectTransform box0 = Rt(instance, node0 + "/" + ScanPath.Box);
        CanvasGroup boxGroup0 = Get<CanvasGroup>(instance, node0 + "/" + ScanPath.Box);
        CanvasGroup tagGroup0 = Get<CanvasGroup>(instance, node0 + "/" + ScanPath.Tag);
        var centre = new Vector2(30f, 40f);
        var size = new Vector2(60f, 20f);
        view.SetNodeCount(1);
        view.SetNode(0, ScanBox(centre, size, "Head", "Sub"));
        view.Advance(0.5f);
        bool rest = !nodeObject0.activeSelf;
        view.PlayNodeAppear(0);
        bool stored = !nodeObject0.activeSelf;
        view.Advance(1f);
        check(rest && stored && nodeObject0.activeSelf && Rt(instance, node0).anchoredPosition == centre && box0.sizeDelta == Vector2.zero
            && boxGroup0.alpha == 0f && tagGroup0.alpha == 0f,
            "P13: a stored node must stay off until PlayNodeAppear and the next Advance, which puts Node0 on the centre (30,40) with Box at size 0 and the box and tag at alpha 0.");

        // The box grows from the centre over 150 ms (out-cubic) and fades in over the first 50 ms.
        view.Advance(1.075f);
        bool half = ScanNear(box0.sizeDelta.x, 52.5f) && ScanNear(box0.sizeDelta.y, 17.5f) && boxGroup0.alpha == 1f
            && box0.anchoredPosition == Vector2.zero;
        view.Advance(1.15f);
        check(half && ScanNear(box0.sizeDelta.x, 60f) && ScanNear(box0.sizeDelta.y, 20f) && box0.anchoredPosition == Vector2.zero,
            $"P13: Box must grow on the node's centre to 0.875 of the 60 x 20 size at +75 ms (alpha 1 from +50 ms) and to the full size at +150 ms, got {box0.sizeDelta.x} x {box0.sizeDelta.y}.");

        // The settled tag: the name in Ink, the second line in the ink at 0.85.
        TextMeshProUGUI name0 = Get<TextMeshProUGUI>(instance, node0 + "/" + ScanPath.Name);
        TextMeshProUGUI sub0 = Get<TextMeshProUGUI>(instance, node0 + "/" + ScanPath.Sub);
        Image tick0 = Get<Image>(instance, node0 + "/" + ScanPath.Tick);
        RectTransform tickRect0 = tick0.rectTransform;
        view.Advance(1.4f);
        check(name0.text == "<alpha=#FF>Head" && sub0.text == "<color=#FAF7F5><alpha=#D9>Sub" && tagGroup0.alpha == 1f,
            $"P13: a settled tag must read the header at full alpha on Tag/Name and the second line in the ink at 0.85 on Tag/Sub, got '{name0.text}' and '{sub0.text}'.");
        check(ScanNear(tickRect0.anchoredPosition.x, -7f * ScanTagPx) && ScanNear(tickRect0.anchoredPosition.y, (16f - 2f * 21f) * ScanTagPx),
            "P13: the tick must sit 7 px left of the tag's text with its top 16 px above the bottom of the tag's two 21 px lines.");

        // The header's tail draws at 0.85; the accent run takes the class colour at full alpha, the tick too.
        view.SetNodeClass(0, 0);
        view.SetNode(0, new HudScanNode(centre, size, "GOLD BAR x3", 8, "$58 12m", 0, 3, -1, true, false, -1f));
        view.Advance(1.45f);
        bool scrap = name0.text == "<alpha=#FF>GOLD BAR<alpha=#D9> x3"
            && sub0.text == "<color=#33E64D><alpha=#FF>$58<color=#FAF7F5><alpha=#D9> 12m"
            && ScanColourIs(tick0.color, PrefabFixture.ScanClassColours[0]);
        view.SetNodeClass(0, 2);
        view.Advance(1.5f);
        bool enemy = sub0.text == "<color=#FF3333><alpha=#FF>$58<color=#FAF7F5><alpha=#D9> 12m"
            && ScanColourIs(tick0.color, PrefabFixture.ScanClassColours[2]);
        view.SetNodeClass(0, 3);
        view.SetNodeClass(0, -1);
        view.Advance(1.55f);
        check(scrap && enemy && sub0.text == "<color=#FF3333><alpha=#FF>$58<color=#FAF7F5><alpha=#D9> 12m"
            && ScanColourIs(tick0.color, PrefabFixture.ScanClassColours[2]),
            $"P13: the header's tail must draw at 0.85, and SetNodeClass must tint the accent run and the tick in the class colour (scrap, then enemy) while a class with no colour changes nothing, got '{name0.text}' and '{sub0.text}'.");

        // A stack's second line draws each of its lines with its own runs and drops an empty one, and the tick follows
        // the last drawn line (three under the name here); with no second line it sits by the name.
        view.SetNode(0, new HudScanNode(centre, size, "STACK x3", 5, "$58 12m\n$40\n\n$30", 0, 3, -1, true, false, -1f));
        view.Advance(1.6f);
        bool stack = sub0.text == "<color=#FF3333><alpha=#FF>$58<color=#FAF7F5><alpha=#D9> 12m\n<color=#FAF7F5><alpha=#D9>$40\n<color=#FAF7F5><alpha=#D9>$30"
            && ScanNear(tickRect0.anchoredPosition.y, (16f - 4f * 21f) * ScanTagPx);
        view.SetNode(0, ScanBox(centre, size, "Head", null));
        view.Advance(1.65f);
        check(stack && sub0.text == string.Empty && ScanNear(tickRect0.anchoredPosition.y, (16f - 21f) * ScanTagPx),
            $"P13: a second line holding line breaks must draw each line with its own runs and drop the empty one, and the tick must follow the last line (or the name with no second line), got '{sub0.text}'.");

        // Visible, Merged, the count and a non-finite box each keep the node off while its clock runs.
        view.SetNode(0, new HudScanNode(centre, size, "Head", -1, "Sub", 0, 0, -1, false, false, -1f));
        view.Advance(1.7f);
        bool hidden = !nodeObject0.activeSelf;
        view.SetNode(0, new HudScanNode(centre, size, "Head", -1, "Sub", 0, 0, -1, true, true, -1f));
        view.Advance(1.75f);
        bool merged = !nodeObject0.activeSelf;
        view.SetNode(0, ScanBox(centre, size, "Head", "Sub"));
        view.SetNodeCount(0);
        view.Advance(1.8f);
        bool past = !nodeObject0.activeSelf;
        view.SetNodeCount(1);
        view.SetNode(0, ScanBox(new Vector2(float.NaN, 0f), size, "Head", "Sub"));
        view.Advance(1.85f);
        bool nonFinite = !nodeObject0.activeSelf;
        view.SetNode(0, ScanBox(centre, size, "Head", "Sub"));
        view.Advance(1.9f);
        check(hidden && merged && past && nonFinite && nodeObject0.activeSelf,
            "P13: a node that is not Visible, is Merged, lies past the count or has a non-finite box must be off, and on again once none holds.");

        // Every node with a running clock draws inside the count only.
        view.SetNodeCount(ScanPath.NodeCount);
        for (int n = 1; n < ScanPath.NodeCount; n++)
        {
            view.SetNode(n, ScanBox(new Vector2(-700f + 90f * n, -300f), new Vector2(40f, 30f), "N", "s"));
            view.PlayNodeAppear(n);
        }
        view.Advance(2f);
        bool all = ActiveIndices(instance, ScanPath.NodeCount, ScanPath.Node) == "0,1,2,3,4,5,6,7,8,9,10,11,12,13,14,15";
        view.SetNodeCount(5);
        view.Advance(2.05f);
        bool five = ActiveIndices(instance, ScanPath.NodeCount, ScanPath.Node) == "0,1,2,3,4";
        view.SetNodeCount(20);
        view.Advance(2.1f);
        bool clamped = ActiveIndices(instance, ScanPath.NodeCount, ScanPath.Node) == "0,1,2,3,4,5,6,7,8,9,10,11,12,13,14,15";
        view.SetNodeCount(2);
        view.Advance(2.15f);
        bool two = ActiveIndices(instance, ScanPath.NodeCount, ScanPath.Node) == "0,1";
        view.SetNodeCount(-3);
        view.Advance(2.2f);
        check(all && five && clamped && two && ActiveIndices(instance, ScanPath.NodeCount, ScanPath.Node) == "",
            "P13: SetNodeCount must let exactly Node0..Node<count-1> draw (16 all, 5 -> 0..4, 20 clamps to all 16, 2 turns the rest off, -3 clamps to none).");

        // An index outside the pools is ignored, never wrapped into another node or pin, and never throws.
        view.SetNodeCount(ScanPath.NodeCount);
        view.Advance(3f);
        string before = ScanState(instance);
        HudScanNode stray = ScanBox(new Vector2(77f, 88f), new Vector2(10f, 10f), "STRAY", "stray");
        var strayPin = new HudScanPin(new Vector2(5f, 5f), "STRAY", "stray", 0, 0, 1, 1f, false, 0f);
        bool noThrow = Runs(() => view.SetNode(16, stray)) & Runs(() => view.SetNode(-1, stray))
            & Runs(() => view.SetNode(int.MaxValue, stray)) & Runs(() => view.SetNodeClass(16, 2))
            & Runs(() => view.SetNodeClass(-1, 2)) & Runs(() => view.PlayNodeAppear(16))
            & Runs(() => view.PlayNodeAppear(-1)) & Runs(() => view.HideNode(16)) & Runs(() => view.HideNode(-1))
            & Runs(() => view.CutNode(16)) & Runs(() => view.CutNode(-1))
            & Runs(() => view.SetNodeThreat(16, true)) & Runs(() => view.SetNodeThreat(-1, true))
            & Runs(() => view.SetPin(HudScanPin.MaxCount, strayPin)) & Runs(() => view.SetPin(-1, strayPin));
        view.Advance(3.5f);
        check(noThrow && ScanState(instance) == before,
            "P13: SetNode, SetNodeClass, PlayNodeAppear, HideNode, CutNode, SetNodeThreat and SetPin with an index outside their pool must not throw and must change no node or pin.");

        // A cut puts the settled node at rest at the next Advance with no hide; held, it stays off, and its next appear
        // grows from size 0 (a replay would still be shrinking from the full size).
        view.CutNode(0);
        bool cutWaits = nodeObject0.activeSelf;
        view.Advance(3.6f);
        bool cutOff = !nodeObject0.activeSelf;
        view.Advance(3.7f);
        bool held = !nodeObject0.activeSelf;
        view.PlayNodeAppear(0);
        view.Advance(3.8f);
        bool fromNothing = nodeObject0.activeSelf && box0.sizeDelta == Vector2.zero && boxGroup0.alpha == 0f;
        view.Advance(3.875f);
        check(cutWaits && cutOff && held && fromNothing && ScanNear(box0.sizeDelta.x, 52.5f) && ScanNear(box0.sizeDelta.y, 17.5f),
            $"P13: CutNode must turn a settled node off at the next Advance with no hide and keep it off while held, and its next PlayNodeAppear must grow from size 0 (0.875 of 60 x 20 at +75 ms) instead of replaying a shrink, got {box0.sizeDelta.x} x {box0.sizeDelta.y}.");

        // The hide starts at the next Advance: the box shrinks to its centre, the tag fades, and the node goes off at 100 ms.
        view.HideNode(0);
        bool waiting = nodeObject0.activeSelf;
        view.Advance(4f);
        view.Advance(4.05f);
        bool shrinking = nodeObject0.activeSelf && ScanNear(box0.sizeDelta.x, 52.5f) && ScanNear(box0.sizeDelta.y, 17.5f)
            && ScanNear(tagGroup0.alpha, 0.5f);
        view.Advance(4.11f);
        check(waiting && shrinking && !nodeObject0.activeSelf,
            $"P13: HideNode must start at the next Advance, shrink the box to 0.875 of its size with the tag at 0.5 at +50 ms and turn the node off by +100 ms, got {box0.sizeDelta.x} x {box0.sizeDelta.y}.");

        view.SetTotal("7 items", true);
        view.Advance(5f);
        bool total = ScanPlain(Get<TextMeshProUGUI>(instance, ScanPath.Total).text) == "7 items"
            && Get<CanvasGroup>(instance, ScanPath.Total).alpha == 1f;
        view.SetTotal(string.Empty, false);
        check(total && Get<CanvasGroup>(instance, ScanPath.Total).alpha == 0f,
            "P13: SetTotal's text must reach the Total by the next Advance and its visibility must write the Total's alpha at once (1 visible, 0 hidden).");

        fixture.Slot.Unbind();
        check(HandedBack(fixture, instance) && VanillaFonts.Released == released,
            "P13: Unbind must destroy the Scan instance before disposing its lease once, hand the stock group back (alpha 0.6, target 0.6, nothing suppressed) and give back no underlay it never took.");
        check(Runs(() =>
            {
                view.SetNodeCount(4);
                view.SetNode(0, stray);
                view.PlayNodeAppear(0);
                view.SetPin(0, strayPin);
                view.PlayShow();
                view.SetTotal("x", true);
                view.Advance(6f);
            }),
            "P13: Scan setters, cues and Advance must do nothing, and not throw, once the instance is destroyed.");

        // With the HUD clock, every tag text on the tags' shared material takes one underlaid copy, given back on Unbind.
        GameObject prefab = PrefabFixture.BuildPrefab(HudPrefabContract.Scan, null, null, false);
        var tagMaterial = new Material();
        var ownMaterial = new Material();
        string odd = ScanPath.Pin(3) + "/" + ScanPath.Sub;
        for (int t = 0; t < ScanTagCount; t++)
        {
            Get<TextMeshProUGUI>(prefab, ScanTagOwner(t) + "/" + ScanPath.Name).fontSharedMaterial = tagMaterial;
            Get<TextMeshProUGUI>(prefab, ScanTagOwner(t) + "/" + ScanPath.Sub).fontSharedMaterial = tagMaterial;
        }
        Get<TextMeshProUGUI>(prefab, odd).fontSharedMaterial = ownMaterial;
        var lit = new PrefabFixture(HudSurface.Scan, HudPrefabContract.Scan, prefab: prefab);
        HUDManager.Instance.clockNumber = ScanClock();
        acquired = VanillaFonts.Acquired;
        released = VanillaFonts.Released;
        lit.Slot.Bind(lit.StockObject.transform);
        GameObject litInstance = lit.Instance;
        Material copy = Get<TextMeshProUGUI>(litInstance, node0 + "/" + ScanPath.Name).fontSharedMaterial;
        bool shared = (object)copy != null && !ReferenceEquals(copy, tagMaterial);
        for (int t = 0; t < ScanTagCount; t++)
        {
            foreach (string line in new[] { ScanPath.Name, ScanPath.Sub })
            {
                string path = ScanTagOwner(t) + "/" + line;
                if (path == odd)
                    continue;
                TextMeshProUGUI text = Get<TextMeshProUGUI>(litInstance, path);
                shared &= ReferenceEquals(text.fontSharedMaterial, copy) && text.MeshPaddingUpdates == 1;
            }
        }
        TextMeshProUGUI oddText = Get<TextMeshProUGUI>(litInstance, odd);
        check(VanillaFonts.Acquired == acquired + 1 && VanillaFonts.Released == released && shared
            && ReferenceEquals(oddText.fontSharedMaterial, ownMaterial) && oddText.MeshPaddingUpdates == 0,
            "P13: with the HUD clock, binding Scan must take one underlay copy and put it, with its mesh padding, on every tag text sharing Node0's name material, leaving a text on another material alone.");
        lit.Slot.Unbind();
        check(VanillaFonts.Released == released + 1 && VanillaFonts.Acquired == acquired + 1,
            "P13: Unbind must give the Scan's underlay copy back exactly once.");
    }

    private static void NotificationsStackPooledCardsAndReportLaneClipLengths(Action<bool, string> check)
    {
        // The Tip lane's controller carries the contract's three clips; Global's carries only look-alikes.
        GameObject prefab = PrefabFixture.BuildPrefab(HudPrefabContract.Notifications, null, null, false);
        SetClips(prefab, HudPrefabContract.NotificationPath.Tip(0),
            Clip("Notifications.Tip.Show", 0.33f), Clip("tip_HIDE", 0.4f), Clip("Warning", 1.1f));
        SetClips(prefab, HudPrefabContract.NotificationPath.Global(0), Clip("Reshow", 9f), Clip("Idle", 5f), Clip("Hidden", 7f));
        var fixture = new PrefabFixture(HudSurface.Notifications, HudPrefabContract.Notifications, prefab: prefab);
        fixture.Slot.Bind(fixture.StockObject.transform);
        GameObject instance = fixture.Instance;
        var view = fixture.Slot.Attachment as IHudNotificationView;
        check(AttachedAndHidden(fixture) && view != null,
            "P14: binding a stock Notifications view must instantiate the prefab once under the theme canvas, rent it once, expose IHudNotificationView and hide the stock group.");
        for (int n = 0; n < HudPrefabContract.NotificationPath.CardCount; n++)
        {
            string tip = HudPrefabContract.NotificationPath.Tip(n);
            string global = HudPrefabContract.NotificationPath.Global(n);
            string status = HudPrefabContract.NotificationPath.Status(n);
            check(Get<TextMeshProUGUI>(instance, tip + "/Header").richText && Get<TextMeshProUGUI>(instance, tip + "/Body").richText
                && Get<TextMeshProUGUI>(instance, global + "/Body").richText
                && Get<TextMeshProUGUI>(instance, status + "/Header").richText && Get<TextMeshProUGUI>(instance, status + "/Body").richText,
                "P14: #1523 P5 Notifications must enable rich text at bind for every written header and body: " + n + ".");
        }

        // Cards are authored inactive; a bad address changes nothing and never lands on a neighbouring slot.
        string before = NotificationState(instance);
        bool noThrow = Runs(() => view.SetCard(HudNotificationLane.Tip, 3, "x", "x", true, true))
            & Runs(() => view.SetCard(HudNotificationLane.Tip, -1, "x", "x", true, true))
            & Runs(() => view.SetCard((HudNotificationLane)3, 0, "x", "x", true, true))
            & Runs(() => view.SetCard((HudNotificationLane)(-1), 0, "x", "x", true, true));
        view.PlayShow(HudNotificationLane.Tip, 3);
        view.PlayHide(HudNotificationLane.Tip, -1);
        view.PlayWarning((HudNotificationLane)3, 0);
        check(noThrow && NotificationState(instance) == before && AllNotificationCalls(instance) == 0,
            "P14: Notifications card index 3 (the next lane's first card), -1 and an undefined lane must not throw and must change no card or trigger.");

        string tip1 = HudPrefabContract.NotificationPath.Tip(1);
        view.SetCard(HudNotificationLane.Tip, 1, "Heads up", "Careful", false, true);
        bool unwarned = Near(Get<CanvasGroup>(instance, tip1 + "/Badge").alpha, 0f);
        view.SetCard(HudNotificationLane.Tip, 1, "Heads up", "Careful", true, true);
        check(unwarned && NotificationActive(instance) == tip1
            && Near(Get<CanvasGroup>(instance, tip1 + "/Badge").alpha, 1f)
            && Get<TextMeshProUGUI>(instance, tip1 + "/Header").text == "Heads up"
            && Get<TextMeshProUGUI>(instance, tip1 + "/Body").text == "Careful",
            "P14: SetCard(Tip,1,...,warning,active) must activate only Tips/Tip1, write its header and body and show the Badge only while warning.");

        string global0 = HudPrefabContract.NotificationPath.Global(0);
        bool globalThrew = !Runs(() => view.SetCard(HudNotificationLane.Global, 0, "ignored header", "Global body", true, true));
        check(!globalThrew && NotificationActive(instance) == tip1 + "," + global0
            && Get<TextMeshProUGUI>(instance, global0 + "/Body").text == "Global body" && TextsOf(instance, global0, "ignored header") == 0,
            "P14: a Global card has no header: SetCard must activate Globals/Global0, write only its body and not throw or write the header anywhere.");

        view.SetCard(HudNotificationLane.Status, 2, "Status head", "Status body", false, true);
        string status2 = HudPrefabContract.NotificationPath.Status(2);
        view.SetCard(HudNotificationLane.Tip, 1, "Heads up", "Careful", true, false);
        check(NotificationActive(instance) == global0 + "," + status2
            && Get<TextMeshProUGUI>(instance, status2 + "/Header").text == "Status head",
            "P14: SetCard(active:false) must deactivate only that card and a Status card must take its header and body.");

        // The trigger lands on the addressed live card's Animator only; an inactive card gets none.
        view.SetCard(HudNotificationLane.Tip, 1, "Heads up", "Careful", true, true);
        List<string> cards = NotificationCardPaths();
        view.PlayShow(HudNotificationLane.Tip, 1);
        bool tipShow = Same(Calls(instance, tip1), "Show") && OtherCalls(instance, cards, tip1) == 0;
        view.PlayWarning(HudNotificationLane.Status, 2);
        view.PlayHide(HudNotificationLane.Global, 0);
        view.PlayShow(HudNotificationLane.Tip, 0);
        check(tipShow && Same(Calls(instance, status2), "Warning") && Same(Calls(instance, global0), "Hide")
            && Same(Calls(instance, tip1), "Show") && AllNotificationCalls(instance) == 3,
            "P14: PlayShow, PlayHide and PlayWarning must trigger Show, Hide and Warning on the addressed card's Animator only (never the root's, another card's or an inactive card's).");

        // Lane lengths come from the lane's own controller; a lane without a matching clip uses the contract's fallback.
        bool tipLane = view.PlayShow(HudNotificationLane.Tip, 1) == 0.33f && view.PlayHide(HudNotificationLane.Tip, 1) == 0.4f
            && view.PlayWarning(HudNotificationLane.Tip, 1) == 1.1f;
        bool lookAlikes = view.PlayShow(HudNotificationLane.Global, 0) == 0.20f && view.PlayHide(HudNotificationLane.Global, 0) == 0.25f
            && view.PlayWarning(HudNotificationLane.Global, 0) == 0.90f;
        bool noClips = view.PlayShow(HudNotificationLane.Status, 2) == 0.20f && view.PlayHide(HudNotificationLane.Status, 2) == 0.25f
            && view.PlayWarning(HudNotificationLane.Status, 2) == 0.90f;
        check(tipLane && lookAlikes && noClips,
            "P14: a lane with clips Notifications.Tip.Show 0.33, tip_HIDE 0.4 and Warning 1.1 must report those lengths; a lane whose clips only look alike (Reshow, Hidden) or that has none must report 0.20, 0.25 and 0.90, each lane by its own controller.");
        check(view.PlayShow(HudNotificationLane.Tip, 0) == 0.33f,
            "P14: an inactive card must still report its lane's length so the consumer's queue keeps the theme's timing.");

        fixture.Slot.Unbind();
        check(HandedBack(fixture, instance),
            "P14: Unbind must destroy the Notifications instance before disposing its lease once and hand the stock group back.");
        check(Runs(() => view.SetCard(HudNotificationLane.Tip, 0, "x", "x", true, true)) && view.PlayShow(HudNotificationLane.Tip, 0) == 0.33f,
            "P14: after Unbind SetCard must do nothing and not throw, and the lane lengths must still be reported.");
    }

    // #1523 amendment 28: a lane parent's group carries a vanilla HUD element's fade (the reader: Status follows PlayerInfo).
    private static void NotificationLaneAlphaWritesOnlyItsLaneGroup(Action<bool, string> check)
    {
        // The prefab authors a group on Statuses (reused at bind) and none on Tips or Globals (added at bind).
        GameObject prefab = PrefabFixture.BuildPrefab(HudPrefabContract.Notifications, null, null, false);
        prefab.transform.Find(HudPrefabContract.NotificationPath.Statuses).gameObject.AddComponent<CanvasGroup>().alpha = 0.8f;
        var fixture = new PrefabFixture(HudSurface.Notifications, HudPrefabContract.Notifications, prefab: prefab);
        fixture.Slot.Bind(fixture.StockObject.transform);
        GameObject instance = fixture.Instance;
        var view = fixture.Slot.Attachment as IHudNotificationView;
        CanvasGroup tips = Get<CanvasGroup>(instance, HudPrefabContract.NotificationPath.Tips);
        CanvasGroup globals = Get<CanvasGroup>(instance, HudPrefabContract.NotificationPath.Globals);
        CanvasGroup statuses = Get<CanvasGroup>(instance, HudPrefabContract.NotificationPath.Statuses);
        check(AttachedAndHidden(fixture) && view != null && (object)tips != null && (object)globals != null && (object)statuses != null
            && Near(tips.alpha, 1f) && Near(globals.alpha, 1f) && Near(statuses.alpha, 0.8f),
            "P20: binding Notifications must give Tips and Globals a CanvasGroup at alpha 1 and leave the prefab's own Statuses group at its authored 0.8.");

        // Status writes the prefab's own Statuses group (a second group added there would leave it at 0.8).
        int tipWrites = tips.AlphaWrites;
        int globalWrites = globals.AlphaWrites;
        int cardWrites = NotificationCardAlphaWrites(instance);
        view.SetLaneAlpha(HudNotificationLane.Status, 0.4f);
        check(Near(statuses.alpha, 0.4f) && tips.AlphaWrites == tipWrites && globals.AlphaWrites == globalWrites
            && NotificationCardAlphaWrites(instance) == cardWrites,
            "P20: SetLaneAlpha(Status, 0.4) must write the prefab's own Statuses group only, never the Tips or Globals lane group or any card's or badge's own CanvasGroup.");

        int statusWrites = statuses.AlphaWrites;
        view.SetLaneAlpha(HudNotificationLane.Status, 0.4f);
        bool unchanged = statuses.AlphaWrites == statusWrites;
        bool noThrow = Runs(() => view.SetLaneAlpha(HudNotificationLane.Status, float.NaN))
            & Runs(() => view.SetLaneAlpha((HudNotificationLane)3, 0f))
            & Runs(() => view.SetLaneAlpha((HudNotificationLane)(-1), 0f));
        check(unchanged && noThrow && statuses.AlphaWrites == statusWrites && tips.AlphaWrites == tipWrites
            && globals.AlphaWrites == globalWrites && NotificationCardAlphaWrites(instance) == cardWrites && Near(statuses.alpha, 0.4f),
            "P20: an equal Status alpha must not be written again, and NaN or an undefined lane (3, -1) must not throw or write any group.");

        view.SetLaneAlpha(HudNotificationLane.Status, 2f);
        bool high = Near(statuses.alpha, 1f);
        view.SetLaneAlpha(HudNotificationLane.Status, -1f);
        bool low = Near(statuses.alpha, 0f);
        view.SetLaneAlpha(HudNotificationLane.Global, 0.5f);
        check(high && low && Near(globals.alpha, 0.5f) && tips.AlphaWrites == tipWrites && Near(statuses.alpha, 0f)
            && NotificationCardAlphaWrites(instance) == cardWrites,
            "P20: SetLaneAlpha must clamp to 0..1 (2 -> 1, -1 -> 0), and a Global write must reach the Globals group only.");

        statusWrites = statuses.AlphaWrites;
        fixture.Slot.Unbind();
        check(HandedBack(fixture, instance) && Runs(() => view.SetLaneAlpha(HudNotificationLane.Status, 0.7f))
            && statuses.AlphaWrites == statusWrites,
            "P20: Unbind must hand the Notifications instance back as before (its lane groups go with it), and SetLaneAlpha must do nothing, and not throw, once the instance is gone.");
    }

    private static void ControlTipsDrawLinesAndTheGrabCursor(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.ControlTips, HudPrefabContract.ControlTips);
        fixture.Slot.Bind(fixture.StockObject.transform);
        GameObject instance = fixture.Instance;
        var view = fixture.Slot.Attachment as IHudControlTipsView;
        check(AttachedAndHidden(fixture) && view != null,
            "P15: binding a stock ControlTips view must instantiate the prefab once under the theme canvas, rent it once, expose IHudControlTipsView and hide the stock group.");
        for (int n = 0; n < HudPrefabContract.ControlTipsPath.LineCount; n++)
        {
            check(Get<TextMeshProUGUI>(instance, HudPrefabContract.ControlTipsPath.Line(n) + "/" + HudPrefabContract.ControlTipsPath.Text).richText,
                "P15: #1523 P5 ControlTips must enable rich text at bind for each line: " + n + ".");
        }
        check(Get<TextMeshProUGUI>(instance, HudPrefabContract.ControlTipsPath.CursorText).richText,
            "P15: #1523 P5 ControlTips must enable rich text at bind for its cursor text.");

        string before = ControlTipsState(instance);
        bool noThrow = Runs(() => view.SetLine(HudPrefabContract.ControlTipsPath.LineCount, "x", 1f, true))
            & Runs(() => view.SetLine(-1, "x", 1f, true)) & Runs(() => view.SetLine(int.MaxValue, "x", 1f, true));
        check(noThrow && ControlTipsState(instance) == before,
            "P15: ControlTips SetLine with an index outside 0..11 must not throw and must change no line.");

        string line2 = HudPrefabContract.ControlTipsPath.Line(2);
        view.SetLine(2, "[E] Grab", 0.5f, true);
        check(ActiveIndices(instance, HudPrefabContract.ControlTipsPath.LineCount, HudPrefabContract.ControlTipsPath.Line) == "2"
            && Near(Get<CanvasGroup>(instance, line2).alpha, 0.5f)
            && Get<TextMeshProUGUI>(instance, line2 + "/" + HudPrefabContract.ControlTipsPath.Text).text == "[E] Grab",
            "P15: SetLine(2,..,0.5,true) must activate Lines/Line2 only, write its text and set its alpha to 0.5.");
        view.SetLine(2, "[E] Grab", 2f, true);
        bool clamped = Near(Get<CanvasGroup>(instance, line2).alpha, 1f);
        view.SetLine(2, "[E] Grab", 0.5f, false);
        check(clamped && ActiveIndices(instance, HudPrefabContract.ControlTipsPath.LineCount, HudPrefabContract.ControlTipsPath.Line) == "",
            "P15: SetLine must clamp alpha to 0..1 and deactivate its line for active:false.");

        // Cursor: the pose is written only on a change, and a hidden cursor is alpha 0, not inactive.
        CanvasGroup cursor = Get<CanvasGroup>(instance, HudPrefabContract.ControlTipsPath.Cursor);
        RectTransform cursorRect = Rt(instance, HudPrefabContract.ControlTipsPath.Cursor);
        Image hold = Get<Image>(instance, HudPrefabContract.ControlTipsPath.CursorHold);
        TextMeshProUGUI tip = Get<TextMeshProUGUI>(instance, HudPrefabContract.ControlTipsPath.CursorText);
        view.SetCursor(false, new Vector2(10f, 20f), 0.4f, "Grab : [E]");
        bool hiddenFirst = cursor.alpha == 0f;
        view.SetCursor(true, new Vector2(10f, 20f), 0.4f, "Grab : [E]");
        check(hiddenFirst && cursor.alpha == 1f && cursorRect.anchoredPosition == new Vector2(10f, 20f)
            && Near(hold.fillAmount, 0.4f) && tip.text == "Grab : [E]",
            "P15: SetCursor(true,(10,20),0.4,\"Grab : [E]\") must show the Cursor (alpha 1), place it at (10,20), fill Hold to 0.4 and write the tip text.");
        view.SetCursor(true, new Vector2(float.NaN, 5f), 1.5f, "Grab : [E]");
        bool nan = cursorRect.anchoredPosition == new Vector2(10f, 20f) && Near(hold.fillAmount, 1f);
        view.SetCursor(true, new Vector2(30f, float.PositiveInfinity), -2f, "");
        bool infinite = cursorRect.anchoredPosition == new Vector2(10f, 20f) && Near(hold.fillAmount, 0f) && tip.text == "";
        view.SetCursor(false, new Vector2(10f, 20f), 0f, "");
        check(nan && infinite && cursor.alpha == 0f,
            "P15: SetCursor must skip a non-finite point instead of writing it, clamp Hold to 0..1 and hide the Cursor with alpha 0 for visible:false.");

        fixture.Slot.Unbind();
        check(HandedBack(fixture, instance),
            "P15: Unbind must destroy the ControlTips instance before disposing its lease once and hand the stock group back.");
        check(Runs(() => { view.SetLine(0, "x", 1f, true); view.SetCursor(true, Vector2.zero, 0f, "x"); }),
            "P15: ControlTips setters must do nothing, and not throw, once the instance is destroyed.");
    }

    private static void ContractCardHangsUnderItsRootAndHidesOnlyNamedChildren(Action<bool, string> check)
    {
        // The prefab's root as authored: anchored to its own middle with a margin, which the card must stretch.
        GameObject prefab = PrefabFixture.BuildPrefab(HudPrefabContract.ContractCard, null, null, false);
        var authored = (RectTransform)prefab.transform;
        authored.anchorMin = new Vector2(0.5f, 0.5f);
        authored.anchorMax = new Vector2(0.5f, 0.5f);
        authored.offsetMin = new Vector2(5f, 6f);
        authored.offsetMax = new Vector2(-7f, -8f);
        // The belt chrome the prefab authors in BeltDock is the instance's own, never handed to the card root.
        PrefabFixture.Node(prefab.transform, HudPrefabContract.ContractCardPath.BeltDock + "/Plate");

        string[] stockPaths = { "TitleText", "ObjectiveText", "BorderFrame", "AlertBelt", "BatteryFailureRow" };
        var fixture = new PrefabFixture(HudSurface.ContractCard, HudPrefabContract.ContractCard, prefab: prefab, stockPaths: stockPaths);
        GameObject card = fixture.StockObject;
        GameObject title = AddChild(card, "TitleText");
        CanvasGroup titleGroup = title.AddComponent<CanvasGroup>();
        titleGroup.alpha = 0.9f;
        GameObject objective = AddChild(card, "ObjectiveText");
        GameObject border = AddChild(card, "BorderFrame");
        GameObject belt = AddChild(card, "AlertBelt");
        belt.AddComponent<Canvas>();

        fixture.Slot.Bind(card.transform);
        GameObject instance = fixture.Instance;
        var view = fixture.Slot.Attachment as IHudContractCardView;
        bool bound = fixture.Slot.IsThemed && view != null && (object)instance != null && fixture.Source.Rents == 1
            && UnityEngine.Object.Instantiated.Count == 1;
        var rect = (RectTransform)instance.transform;
        check(bound && ReferenceEquals(rect.parent, card.transform) && fixture.Canvas.childCount == 0
            && rect.anchorMin == Vector2.zero && rect.anchorMax == Vector2.one
            && rect.offsetMin == Vector2.zero && rect.offsetMax == Vector2.zero,
            "P16: the ContractCard instance must hang under the card root itself (not the theme canvas), stretched with anchors 0..1 and zero offsets whatever its authored rect.");
        check(Get<TextMeshProUGUI>(instance, ContractCardPath.Title).richText
            && Get<TextMeshProUGUI>(instance, ContractCardPath.Side + "/" + ContractCardPath.Text).richText
            && Get<TextMeshProUGUI>(instance, ContractCardPath.Fault + "/" + ContractCardPath.Text).richText
            && Get<TextMeshProUGUI>(instance, ContractCardPath.Result + "/" + ContractCardPath.Text).richText,
            "P16: #1523 P5 ContractCard must enable rich text at bind for its title, side, fault and result text.");
        for (int n = 0; n < ContractCardPath.ObjectiveCount; n++)
        {
            check(Get<TextMeshProUGUI>(instance, ContractCardPath.Objective(n) + "/" + ContractCardPath.Text).richText,
                "P16: #1523 P5 ContractCard must enable rich text at bind for each objective text: " + n + ".");
        }
        check(!Get<TextMeshProUGUI>(instance, ContractCardPath.Side + "/" + ContractCardPath.Label).richText,
            "P16: #1523 P5 ContractCard's authored-only side label must keep its rich text setting.");

        // Only the named stock children go dark; the root's group, the belt's canvas and the instance stay.
        check(titleGroup.alpha == 0f && Group(objective) != null && Group(objective).alpha == 0f
            && Group(border) != null && Group(border).alpha == 0f && HudSuppressionRegistry.SuppressedGroupCount == 3,
            "P16: TitleText, ObjectiveText and BorderFrame must be hidden through their CanvasGroups (one is added where there is none), and nothing else claimed.");
        check(fixture.Stock.alpha == 0.6f && fixture.Element.targetAlpha == 0.6f && (object)Group(belt) == null
            && instance.GetComponent<CanvasGroup>().alpha == 1f,
            "P16: the card root's own group, the Canvas-carrying AlertBelt (no CanvasGroup added) and the instance's own group must stay as they were.");

        // A child the consumer builds later is hidden by the next Refresh, not before.
        GameObject battery = AddChild(card, "BatteryFailureRow");
        bool pending = (object)Group(battery) == null && HudSuppressionRegistry.SuppressedGroupCount == 3;
        fixture.Slot.Refresh();
        check(pending && Group(battery) != null && Group(battery).alpha == 0f && HudSuppressionRegistry.SuppressedGroupCount == 4
            && (object)Group(belt) == null,
            "P16: a stock child created after the bind (BatteryFailureRow) must be hidden by the next Refresh, and the belt still left alone.");

        // The belt rides in BeltDock while themed and comes home, alive, when the theme lets go.
        RectTransform dock = view.BeltDock;
        bool isDock = (object)dock != null && ReferenceEquals(dock, instance.transform.Find(HudPrefabContract.ContractCardPath.BeltDock));
        GameObject chrome = dock.Find("Plate").gameObject;
        belt.transform.SetParent(dock, false);
        bool docked = ReferenceEquals(belt.transform.parent, dock) && dock.childCount == 2;

        // Objective rows, authored inactive; an index outside the pool is ignored.
        string before = ContractCardState(instance);
        bool noThrow = Runs(() => view.SetObjective(HudPrefabContract.ContractCardPath.ObjectiveCount, "x", HudCheckState.Done, true))
            & Runs(() => view.SetObjective(-1, "x", HudCheckState.Done, true));
        check(noThrow && ContractCardState(instance) == before,
            "P16: ContractCard SetObjective with an index outside 0..3 must not throw and must change no row.");

        string row1 = HudPrefabContract.ContractCardPath.Objective(1);
        view.SetObjective(1, "Find the key", HudCheckState.Open, true);
        check(Group01(instance, row1) == "00"
            && ActiveIndices(instance, HudPrefabContract.ContractCardPath.ObjectiveCount, HudPrefabContract.ContractCardPath.Objective) == "1"
            && Get<TextMeshProUGUI>(instance, row1 + "/" + HudPrefabContract.ContractCardPath.Text).text == "Find the key",
            "P16: SetObjective(1,..,Open,true) must activate Objective1 only, write its text and show neither check mark.");

        string side = HudPrefabContract.ContractCardPath.Side;
        string fault = HudPrefabContract.ContractCardPath.Fault;
        string result = HudPrefabContract.ContractCardPath.Result;
        view.SetSide("Optional", HudCheckState.Done, true);
        bool sideOn = Node(instance, side).activeSelf && Group01(instance, side) == "10"
            && Get<TextMeshProUGUI>(instance, side + "/" + HudPrefabContract.ContractCardPath.Text).text == "Optional"
            && !Node(instance, fault).activeSelf && !Node(instance, result).activeSelf;
        view.SetFault("Battery failing", true);
        view.SetResult("Complete", true);
        bool rowsOn = Node(instance, fault).activeSelf && Node(instance, result).activeSelf
            && Get<TextMeshProUGUI>(instance, fault + "/" + HudPrefabContract.ContractCardPath.Text).text == "Battery failing"
            && Get<TextMeshProUGUI>(instance, result + "/" + HudPrefabContract.ContractCardPath.Text).text == "Complete";
        view.SetSide("Optional", HudCheckState.Done, false);
        view.SetFault("Battery failing", false);
        check(sideOn && rowsOn && !Node(instance, side).activeSelf && !Node(instance, fault).activeSelf && Node(instance, result).activeSelf,
            "P16: SetSide, SetFault and SetResult must each switch only their own row on and off and write its text.");

        var sprite = new Sprite();
        Image icon = Get<Image>(instance, HudPrefabContract.ContractCardPath.Icon);
        view.SetTitle("Salvage", sprite);
        bool withIcon = Get<TextMeshProUGUI>(instance, HudPrefabContract.ContractCardPath.Title).text == "Salvage"
            && icon.enabled && ReferenceEquals(icon.sprite, sprite);
        view.SetTitle("Salvage II", null);
        check(withIcon && Get<TextMeshProUGUI>(instance, HudPrefabContract.ContractCardPath.Title).text == "Salvage II" && !icon.enabled && icon.sprite == null,
            "P16: SetTitle must write the title and show the Icon only while it has a sprite (SetTitle(text, null) disables it).");

        CanvasGroup dockGroup = dock.GetComponent<CanvasGroup>();
        view.SetBeltShown(true);
        bool beltShown = dockGroup.alpha == 1f;
        view.SetBeltShown(false);
        check(beltShown && dockGroup.alpha == 0f && ReferenceEquals(belt.transform.parent, dock),
            "P16: SetBeltShown must write BeltDock's group alpha (1 shown, 0 hidden) and leave the belt in the dock.");

        view.PlayIntro();
        bool intro = Same(instance.GetComponent<Animator>().Calls, "Intro");
        view.PlayHide();
        check(intro && Same(instance.GetComponent<Animator>().Calls, "Intro", "Hide"),
            "P16: PlayIntro and PlayHide must trigger Intro and Hide on the instance's root Animator.");

        fixture.Slot.Unbind();
        check(isDock && docked && (object)belt != null && belt != null && ReferenceEquals(belt.transform.parent, card.transform)
            && instance == null && (object)view.BeltDock == null && (object)chrome != null && chrome == null,
            "P16: Unbind must move the consumer's belt out of BeltDock back under the card root alive before the instance is destroyed, leave the dock's authored Plate to go down with the instance, and BeltDock must read null afterwards.");
        check(view.PreferredHeight == 0f,
            "P16: PreferredHeight must read 0 once the instance is gone.");
        check(titleGroup.alpha == 0.9f && ReferenceEquals(Group(title), titleGroup) && (object)Group(objective) == null
            && (object)Group(border) == null && (object)Group(battery) == null && (object)Group(belt) == null
            && fixture.Stock.alpha == 0.6f && fixture.Element.targetAlpha == 0.6f && HudSuppressionRegistry.SuppressedGroupCount == 0
            && fixture.Source.Leases.Count == 1 && fixture.Source.Leases[0].Disposals == 1 && fixture.Source.Leases[0].LiveAtDispose == 0,
            "P16: Unbind must restore every claimed group (TitleText back to 0.9), remove each CanvasGroup the card added, leave nothing suppressed and dispose the lease once after the instance.");

        // A name that resolves into the theme's own instance is never hidden.
        var inner = new PrefabFixture(HudSurface.ContractCard, HudPrefabContract.ContractCard,
            stockPaths: new[] { HudPrefabContract.ContractCard + "/" + HudPrefabContract.ContractCardPath.Title });
        inner.Slot.Bind(inner.StockObject.transform);
        GameObject own = inner.Instance;
        bool untouched = (object)own != null && (object)Group(Node(own, HudPrefabContract.ContractCardPath.Title)) == null
            && HudSuppressionRegistry.SuppressedGroupCount == 0;
        inner.Slot.Unbind();
        check(untouched,
            "P16: a stock path that resolves into the theme's own instance must never be hidden.");
    }

    // Core draws no fade: a Done or Failed mark follows the state in the call that writes it (a theme that wants the
    // arrival gradual paints it itself), so nothing waits on a canvas render.
    private static void ContractMarksLandAtOnce(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.ContractCard, HudPrefabContract.ContractCard);
        fixture.Slot.Bind(fixture.StockObject.transform);
        var view = (IHudContractCardView)fixture.Slot.Attachment;
        GameObject instance = fixture.Instance;
        string row0 = ContractCardPath.Objective(0);
        string row1 = ContractCardPath.Objective(1);
        view.SetObjective(0, "Find the key", HudCheckState.Open, true);
        view.SetObjective(1, "Keep it intact", HudCheckState.Open, true);
        view.SetSide("Optional", HudCheckState.Open, true);
        bool open = Group01(instance, row0) == "00" && Group01(instance, row1) == "00" && Group01(instance, ContractCardPath.Side) == "00";
        view.SetObjective(0, "Find the key", HudCheckState.Done, true);
        view.SetObjective(1, "Keep it intact", HudCheckState.Failed, true);
        view.SetSide("Optional", HudCheckState.Done, true);
        check(open && Group01(instance, row0) == "10" && Group01(instance, row1) == "01"
            && Group01(instance, ContractCardPath.Side) == "10" && Canvas.RenderSubscriberCount == 0,
            "P16-F1: an Open-to-Done or Open-to-Failed write (the side objective too) must show its mark at full alpha in the same call and take no canvas render callback: marks land at once.");

        view.SetObjective(0, "Next objective", HudCheckState.Open, true);
        view.SetObjective(1, "Next objective", HudCheckState.Open, true);
        bool cleared = Group01(instance, row0) == "00" && Group01(instance, row1) == "00";
        view.SetObjective(2, "Not yet shown", HudCheckState.Done, false);
        view.PlayHide();
        check(cleared && Group01(instance, ContractCardPath.Objective(2)) == "10" && Group01(instance, ContractCardPath.Side) == "10"
            && Canvas.RenderSubscriberCount == 0,
            "P16-F2: returning to Open must clear both marks at once, a row's marks must follow its state whether it is shown or not, and Hide must leave them as the state says.");
        fixture.Slot.Unbind();
    }

    private static void HairlineReaderMarksFollowTheSourceAtOnce(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.ContractCard, HudPrefabContract.ContractCard);
        fixture.Slot.Bind(fixture.StockObject.transform);
        var reader = new HairlineContractCardReader(fixture.Slot.Attachment, fixture.StockObject.transform,
            new HairlineBeltDockRegistry<Transform>(), null, null);
        var first = new CardSource();
        first.Current.Objectives.Add(new HudCheckRow("Find the key", HudCheckState.Open));
        reader.BindSource(first);
        string row = ContractCardPath.Objective(0);
        bool wasOpen = Group01(fixture.Instance, row) == "00";
        first.Current.Objectives[0] = new HudCheckRow("Find the key", HudCheckState.Done);
        first.Raise();
        bool completed = Group01(fixture.Instance, row) == "10";

        var replacement = new CardSource();
        replacement.Current.Objectives.Add(new HudCheckRow("Already failed", HudCheckState.Failed));
        reader.BindSource(replacement);
        bool replaced = Group01(fixture.Instance, row) == "01";
        reader.BindSource(replacement);
        check(wasOpen && completed && replaced && Group01(fixture.Instance, row) == "01" && Canvas.RenderSubscriberCount == 0,
            "P16-F3: through Hairline's reader a source's Open-to-Done change and a replacement source's Failed row must show their marks in the same call, a rebind must leave them, and no render callback may be taken.");
        reader.Dispose();
        fixture.Slot.Unbind();
    }

    // The row texts (the title not) draw with the HUD clock's underlay on one shared copy; Unbind gives it back once.
    private static void ContractRowTextsTakeTheHudUnderlay(Action<bool, string> check)
    {
        GameObject prefab = PrefabFixture.BuildPrefab(HudPrefabContract.ContractCard, null, null, false);
        var shared = new Material();
        var own = new Material();
        string[] rowTexts = RowTextPaths();
        foreach (string path in rowTexts)
            Get<TextMeshProUGUI>(prefab, path).fontSharedMaterial = shared;
        Get<TextMeshProUGUI>(prefab, ContractCardPath.Title).fontSharedMaterial = shared;
        string odd = ContractCardPath.Result + "/" + ContractCardPath.Text;
        Get<TextMeshProUGUI>(prefab, odd).fontSharedMaterial = own;

        var bare = new PrefabFixture(HudSurface.ContractCard, HudPrefabContract.ContractCard, prefab: prefab);
        int acquired = VanillaFonts.Acquired;
        bare.Slot.Bind(bare.StockObject.transform);
        bool untouched = VanillaFonts.Acquired == acquired
            && ReferenceEquals(Get<TextMeshProUGUI>(bare.Instance, rowTexts[0]).fontSharedMaterial, shared);
        bare.Slot.Unbind();

        var lit = new PrefabFixture(HudSurface.ContractCard, HudPrefabContract.ContractCard, prefab: prefab);
        HUDManager.Instance.clockNumber = ScanClock();
        acquired = VanillaFonts.Acquired;
        int released = VanillaFonts.Released;
        lit.Slot.Bind(lit.StockObject.transform);
        GameObject instance = lit.Instance;
        Material copy = Get<TextMeshProUGUI>(instance, rowTexts[0]).fontSharedMaterial;
        bool underlaid = (object)copy != null && !ReferenceEquals(copy, shared);
        foreach (string path in rowTexts)
        {
            TextMeshProUGUI text = Get<TextMeshProUGUI>(instance, path);
            underlaid &= path == odd
                ? ReferenceEquals(text.fontSharedMaterial, own) && text.MeshPaddingUpdates == 0
                : ReferenceEquals(text.fontSharedMaterial, copy) && text.MeshPaddingUpdates == 1;
        }
        TextMeshProUGUI title = Get<TextMeshProUGUI>(instance, ContractCardPath.Title);
        check(untouched && underlaid && VanillaFonts.Acquired == acquired + 1 && VanillaFonts.Released == released
            && ReferenceEquals(title.fontSharedMaterial, shared) && title.MeshPaddingUpdates == 0,
            "P16-U1: with the HUD clock, binding the card must take one underlay copy and put it, with its mesh padding, on every row text (the side label included) sharing Objective0's material, leaving the title and a text on another material alone; with no clock it takes none.");
        lit.Slot.Unbind();
        check(VanillaFonts.Released == released + 1 && VanillaFonts.Acquired == acquired + 1,
            "P16-U1: Unbind must give the card's underlay copy back exactly once.");
    }

    // Objective0..3's Text, Side's Text and Label, Fault's and Result's Text.
    private static string[] RowTextPaths()
    {
        var paths = new List<string>();
        for (int n = 0; n < ContractCardPath.ObjectiveCount; n++)
            paths.Add(ContractCardPath.Objective(n) + "/" + ContractCardPath.Text);
        paths.Add(ContractCardPath.Side + "/" + ContractCardPath.Text);
        paths.Add(ContractCardPath.Side + "/" + ContractCardPath.Label);
        paths.Add(ContractCardPath.Fault + "/" + ContractCardPath.Text);
        paths.Add(ContractCardPath.Result + "/" + ContractCardPath.Text);
        return paths.ToArray();
    }

    // #1523 W7-2: Contracted types the OPTIONAL row in on the prefab card through its visible character count, which a
    // rebind, a theme rebuild (a fresh instance replaying the retained source) and a Changed replay all keep.
    private static void HairlineSideRevealCountSurvivesRebindAndRebuild(Action<bool, string> check)
    {
        const string Row = "W7B side reveal: a rebind or rebuild during the reveal preserves the side visible-character count";
        var fixture = new PrefabFixture(HudSurface.ContractCard, HudPrefabContract.ContractCard);
        fixture.Slot.Bind(fixture.StockObject.transform);
        var view = (IHudContractCardView)fixture.Slot.Attachment;
        TextMeshProUGUI text = Get<TextMeshProUGUI>(fixture.Instance, ContractCardPath.Side + "/" + ContractCardPath.Text);
        view.SetSide("Photograph the statue 0/2", HudCheckState.Open, true);
        view.SetSideVisibleCharacters(0);
        int none = text.maxVisibleCharacters;
        view.SetSideVisibleCharacters(3);
        int three = text.maxVisibleCharacters;
        view.SetSideVisibleCharacters(-1);
        int all = text.maxVisibleCharacters;
        view.SetSideVisibleCharacters(3);
        view.SetSide("Photograph the statue 1/2", HudCheckState.Open, true);
        bool kept = text.maxVisibleCharacters == 3 && text.text == "Photograph the statue 1/2";
        check(none == 0 && three == 3 && all == int.MaxValue && kept,
            $"{Row}: SetSideVisibleCharacters(0/3/-1) must write the side text's maxVisibleCharacters 0/3/int.MaxValue, and a later SetSide text write must keep 3 (got {none}/{three}/{all}, kept {kept}).");
        fixture.Slot.Unbind();

        // Hairline's reader over a source mid-reveal at 4; binding it again changes nothing.
        fixture.Slot.Bind(fixture.StockObject.transform);
        var reader = new HairlineContractCardReader(fixture.Slot.Attachment, fixture.StockObject.transform,
            new HairlineBeltDockRegistry<Transform>(), null, null);
        var source = new CardSource();
        source.Current.HasSide = true;
        source.Current.Side = new HudCheckRow("Photograph the statue 0/2", HudCheckState.Open);
        source.Current.SideVisibleCharacters = 4;
        reader.BindSource(source);
        reader.BindSource(source);
        bool rebound = SideVisibleCharacters(fixture.Instance) == 4;

        // The theme rebuild: the reader and its instance go, a fresh instance (authored to show all) binds and the
        // retained source is replayed into it.
        reader.Dispose();
        fixture.Slot.Unbind();
        fixture.Slot.Bind(fixture.StockObject.transform);
        GameObject rebuilt = fixture.Instance;
        int authored = SideVisibleCharacters(rebuilt);
        reader = new HairlineContractCardReader(fixture.Slot.Attachment, fixture.StockObject.transform,
            new HairlineBeltDockRegistry<Transform>(), null, null);
        reader.BindSource(source);
        int replayed = SideVisibleCharacters(rebuilt);

        // The next stock tick: the same text, one more character.
        source.Current.SideVisibleCharacters = 5;
        source.Raise();
        int ticked = SideVisibleCharacters(rebuilt);
        string shown = Get<TextMeshProUGUI>(rebuilt, ContractCardPath.Side + "/" + ContractCardPath.Text).text;
        check(rebound && authored != 4 && replayed == 4 && ticked == 5 && shown == "Photograph the statue 0/2",
            $"{Row}: a rebind must keep 4, a rebuilt instance must replay the source's 4 (not all), and a Changed with the same text at 5 must reach it as 5 (rebound {rebound}, authored {authored}, replayed {replayed}, ticked {ticked}, text '{shown}').");
        reader.Dispose();
        fixture.Slot.Unbind();
    }

    // #1523 W7-2: a live Vanilla -> Hairline -> Vanilla -> Hairline switch while the stock is mid-reveal must resume the
    // reveal at the stock's current count: not restart at 0, not skip to all.
    private static void HairlineSideRevealSurvivesLiveThemeSwitch(Action<bool, string> check)
    {
        const string Row = "W7B side reveal: a live Vanilla -> Hairline -> Vanilla -> Hairline switch mid-reveal neither restarts nor skips the side reveal";
        var fixture = new PrefabFixture(HudSurface.ContractCard, HudPrefabContract.ContractCard);
        var source = new CardSource();
        source.Current.HasSide = true;
        source.Current.Side = new HudCheckRow("Photograph the statue 0/2", HudCheckState.Open);
        source.Current.SideVisibleCharacters = 3;

        // Vanilla: the slot is unbound and no reader exists; Hairline switches in at count 3.
        fixture.Slot.Bind(fixture.StockObject.transform);
        var reader = new HairlineContractCardReader(fixture.Slot.Attachment, fixture.StockObject.transform,
            new HairlineBeltDockRegistry<Transform>(), null, null);
        reader.BindSource(source);
        int fresh = SideVisibleCharacters(fixture.Instance);

        source.Current.SideVisibleCharacters = 4;
        source.Raise();
        int ticked = SideVisibleCharacters(fixture.Instance);

        // Back to Vanilla; the stock keeps typing while unthemed.
        reader.Dispose();
        fixture.Slot.Unbind();
        bool unthemedThrew = false;
        try
        {
            source.Current.SideVisibleCharacters = 5;
            source.Raise();
            source.Current.SideVisibleCharacters = 6;
            source.Raise();
        }
        catch (Exception)
        {
            unthemedThrew = true;
        }

        // Hairline again: a fresh instance picks the reveal up at 6.
        fixture.Slot.Bind(fixture.StockObject.transform);
        reader = new HairlineContractCardReader(fixture.Slot.Attachment, fixture.StockObject.transform,
            new HairlineBeltDockRegistry<Transform>(), null, null);
        reader.BindSource(source);
        int resumed = SideVisibleCharacters(fixture.Instance);

        source.Current.SideVisibleCharacters = -1;
        source.Raise();
        int ended = SideVisibleCharacters(fixture.Instance);
        check(fresh == 3 && ticked == 4 && !unthemedThrew && resumed == 6 && ended == int.MaxValue,
            $"{Row}: the first Hairline bind must show 3, a tick 4, unthemed ticks must not throw, the second bind must show 6 (not 0 restarted, not {int.MaxValue} skipped), and the reveal ending must show all (fresh {fresh}, ticked {ticked}, unthemed threw {unthemedThrew}, resumed {resumed}, ended {ended}).");
        reader.Dispose();
        fixture.Slot.Unbind();
    }

    private static int SideVisibleCharacters(GameObject instance) =>
        Get<TextMeshProUGUI>(instance, ContractCardPath.Side + "/" + ContractCardPath.Text).maxVisibleCharacters;

    private static void SurfaceSourceReachesEveryAttachment(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        var renderer = new SourceRecordingRenderer();
        HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline).WithRenderer(HudSurface.ContractCard, renderer));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        var slot = new HudSurfaceSlot(HudSurface.ContractCard);
        var source = new StubSurfaceSource();
        var other = new StubSurfaceSource();

        slot.SetSource(source);
        slot.Bind(new Transform());
        SourceRecordingAttachment first = renderer.Attachments.Count == 1 ? renderer.Attachments[0] : null;
        check(first != null && SourcesOf(first, source) && ReferenceEquals(slot.Source, source),
            "P17: SetSource before Bind must hand the source to the new attachment exactly once.");

        slot.SetSource(other);
        bool replaced = SourcesOf(first, source, other) && ReferenceEquals(slot.Source, other);
        slot.SetSource(null);
        check(replaced && SourcesOf(first, source, other, null) && slot.Source == null,
            "P17: SetSource after Bind must hand the live attachment each new source in turn, null included.");

        slot.SetSource(other);
        slot.Unbind();
        bool gone = SourcesOf(first, source, other, null, other);
        slot.Bind(new Transform());
        SourceRecordingAttachment second = renderer.Attachments.Count == 2 ? renderer.Attachments[1] : null;
        check(gone && second != null && SourcesOf(second, other) && ReferenceEquals(slot.Source, other) && SourcesOf(first, source, other, null, other),
            "P17: after Unbind then Bind the new attachment must receive the still-registered source once, and the disposed attachment must hear nothing more.");

        slot.SetSource(null);
        slot.Unbind();
        slot.Bind(new Transform());
        SourceRecordingAttachment third = renderer.Attachments.Count == 3 ? renderer.Attachments[2] : null;
        check(third != null && third.Received.Count == 0 && SourcesOf(second, other, null),
            "P17: a slot whose source was withdrawn must attach with no source call at all.");

        // The attachment keeps the view even when it cannot take the source.
        slot.Unbind();
        renderer.Throwing = true;
        int warnings = Debug.Warnings;
        slot.SetSource(source);
        bool attachedDespite = Runs(() => slot.Bind(new Transform())) && slot.IsThemed;
        bool oneWarning = Debug.Warnings == warnings + 1 && Debug.Messages[Debug.Messages.Count - 1].Contains("failed to bind its source: source refused");
        bool setDespite = Runs(() => slot.SetSource(other)) && slot.IsThemed && ReferenceEquals(slot.Source, other);
        slot.Unbind();
        slot.SetSource(null);
        check(attachedDespite && oneWarning && setDespite && Debug.Warnings == warnings + 2,
            "P17: a BindSource that throws must keep the attachment bound and log one warning per failure instead of throwing into the consumer.");
    }

    // #1523 W0b: Scan's total plate (the Total and the two rules under it) is the table's only optional section. A
    // prefab without it still attaches, the renderer says so once in its log, and the view's total setters and cues
    // write nothing; a required point stays required.
    private static void OptionalPointAbsentAttachesAndItsSetterDoesNothing(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Scan, HudPrefabContract.Scan, prefab: ScanPrefabWithout(ScanPath.Total));
        int warnings = Debug.Warnings;
        int logs = LogLines("optional Total");
        fixture.Slot.Bind(fixture.StockObject.transform);
        var view = fixture.Slot.Attachment as IHudScanView;
        GameObject instance = fixture.Instance;
        check(AttachedAndHidden(fixture) && view != null && fixture.Renderer.IsComplete
            && (object)instance != null && (object)instance.transform.Find(HudPrefabContract.ScanPath.Total) == null
            && Debug.Warnings == warnings,
            "P21: a Scan prefab without Total must attach and theme the slot, keep IsComplete true and log no warning.");
        check(LogLines("optional Total") - logs == 1,
            $"P21: binding a Scan prefab without Total must log exactly one line naming 'optional Total', got {LogLines("optional Total") - logs}.");
        check(Runs(() => view.SetTotal("TOTAL 4,200", true)) && Runs(() => view.SetTotal(string.Empty, false))
            && Runs(() => { view.SetTotalBar(0.5f); view.PlayShow(); view.Advance(1f); view.PlayHide(); view.Advance(1.2f); }),
            "P21: SetTotal, SetTotalBar, PlayShow, PlayHide and Advance on a Scan prefab without Total must do nothing and never throw.");

        fixture.Slot.Unbind();
        fixture.Slot.Bind(fixture.StockObject.transform);
        var again = fixture.Slot.Attachment as IHudScanView;
        check(fixture.Slot.IsThemed && again != null && fixture.Renderer.IsComplete && fixture.Source.Rents == 2
            && Debug.Warnings == warnings && Runs(() => again.SetTotal("TOTAL 7", true)),
            "P21: unbinding and binding the same renderer again must attach again with no warning.");
        check(LogLines("optional Total") - logs == 1,
            $"P21: the absent optional point must be logged once per renderer, not once per bind, got {LogLines("optional Total") - logs} line(s).");
        fixture.Slot.Unbind();

        // Node0/Box is required: it is left out with the threat corners under it, so the renderer finds every component
        // of both missing. An instance that is never adopted takes no underlay copy, even with the HUD clock there.
        string box = ScanPath.Node(0) + "/" + ScanPath.Box;
        string threat = ScanPath.Node(0) + "/" + ScanPath.Threat;
        GameObject gap = ScanPrefabWithout(box);
        Get<TextMeshProUGUI>(gap, ScanPath.Node(0) + "/" + ScanPath.Name).fontSharedMaterial = new Material();
        var rejected = new PrefabFixture(HudSurface.Scan, HudPrefabContract.Scan, prefab: gap);
        HUDManager.Instance.clockNumber = ScanClock();
        int acquired = VanillaFonts.Acquired;
        int gapWarnings = Debug.Warnings;
        int rectBefore = Logged(box + " lacks RectTransform");
        int groupBefore = Logged(box + " lacks CanvasGroup");
        int threatBefore = Logged(threat + " lacks");
        int optionalBefore = LogLines("optional");
        rejected.Slot.Bind(rejected.StockObject.transform);
        check(!rejected.Slot.IsThemed && !rejected.Renderer.IsComplete && rejected.Stock.alpha == 0.6f
            && rejected.Canvas.childCount == 0 && rejected.Source.Leases.Count == 1 && rejected.Source.Leases[0].Disposals == 1
            && Debug.Warnings - gapWarnings == 4 && Logged(box + " lacks RectTransform") - rectBefore == 1
            && Logged(box + " lacks CanvasGroup") - groupBefore == 1 && Logged(threat + " lacks") - threatBefore == 2
            && LogLines("optional") == optionalBefore && VanillaFonts.Acquired == acquired,
            "P21: a Scan prefab missing the required Node0/Box must not attach, must turn IsComplete false, must warn once per gap naming Node0/Box and Node0/Box/Threat, with no optional-point log line, and must take no underlay copy.");
        rejected.Slot.Unbind();
    }

    // #1523 wave 1 (H1): the Chat prefab hides vanilla's plate and log, and only the input field's visuals, so
    // vanilla keeps writing the log and the field keeps typing and submitting; detaching hands every visual back.
    private static void ChatHidesOnlyItsPlateAndLogAndKeepsTheFieldWorking(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Chat, HudPrefabContract.Chat);
        HUDManager hud = HUDManager.Instance;
        GameObject plate = Node(fixture.StockObject, "Image");
        TextMeshProUGUI log = hud.chatText;
        TMP_InputField field = hud.chatTextField;
        Image background = field.GetComponent<Image>();
        RectTransform viewport = field.textViewport;
        fixture.Slot.Bind(fixture.StockObject.transform);
        var view = fixture.Slot.Attachment as IHudChatView;
        GameObject instance = fixture.Instance;
        CanvasGroup viewportGroup = viewport.GetComponent<CanvasGroup>();
        check(fixture.Slot.IsThemed && view != null && (object)instance != null
            && Group(plate) != null && Group(plate).alpha == 0f && Group(log.gameObject) != null && Group(log.gameObject).alpha == 0f
            && !background.enabled && (object)viewportGroup != null && viewportGroup.alpha == 0f
            && fixture.Stock.alpha == 0.6f && fixture.Element.targetAlpha == 0.6f && HudSuppressionRegistry.SuppressedGroupCount == 2,
            "P22: binding Chat must hide vanilla's plate and ChatText through their CanvasGroups, disable the input field's background and fade its text viewport to 0, leaving BottomLeftCorner's own group alone.");
        check(Get<TextMeshProUGUI>(instance, HudPrefabContract.ChatPath.Log).richText
            && Get<TextMeshProUGUI>(instance, HudPrefabContract.ChatPath.Hint).richText
            && Get<TextMeshProUGUI>(instance, HudPrefabContract.ChatPath.Input).richText,
            "P22: #1523 P5 Chat must enable rich text at bind for its log, hint and compose line (#1523 C2: the compose line's name colour; Y4NGZUI escapes typed text).");

        // Vanilla's writes still land, and nothing on the field or above it stops typing, raycasts or submit.
        log.text = "Ann: hi";
        int submits = field.Submits;
        field.SendSubmit();
        check(log.text == "Ann: hi" && field.IsInteractable() && RaycastsReach(field.transform)
            && viewportGroup.interactable && viewportGroup.blocksRaycasts && field.Submits == submits + 1,
            "P22: while Chat is bound a write to chatText.text must land, and the input field must stay interactable (every CanvasGroup on it and its parents allowing interaction and raycasts) and still submit.");

        // Vanilla raising a hidden visual is undone by the next Refresh.
        background.enabled = true;
        viewportGroup.alpha = 1f;
        fixture.Slot.Refresh();
        check(!background.enabled && viewportGroup.alpha == 0f && ReferenceEquals(viewport.GetComponent<CanvasGroup>(), viewportGroup),
            "P22: Refresh must hide the field's background and text viewport again after vanilla raised them, reusing its own group.");

        fixture.Slot.Unbind();
        check(instance == null && (object)Group(plate) == null && (object)Group(log.gameObject) == null && background.enabled
            && (object)viewport.GetComponent<CanvasGroup>() == null && fixture.Stock.alpha == 0.6f
            && HudSuppressionRegistry.SuppressedGroupCount == 0 && field.IsInteractable(),
            "P22: Unbind must remove the CanvasGroups added to the plate, ChatText and the text viewport and re-enable the field's background.");
        check(Runs(() => { view.SetLog("x"); view.SetHint("x", true); view.SetInput("x", true); view.SetAlpha(1f); }),
            "P22: Chat setters must do nothing, and not throw, once the instance is destroyed.");

        // A viewport group and a background state vanilla authored itself come back exactly as they were.
        var authored = new PrefabFixture(HudSurface.Chat, HudPrefabContract.Chat);
        TMP_InputField ownField = HUDManager.Instance.chatTextField;
        Image ownBackground = ownField.GetComponent<Image>();
        ownBackground.enabled = false;
        CanvasGroup ownGroup = ownField.textViewport.gameObject.AddComponent<CanvasGroup>();
        ownGroup.alpha = 0.7f;
        authored.Slot.Bind(authored.StockObject.transform);
        bool reused = ownGroup.alpha == 0f && !ownBackground.enabled;
        authored.Slot.Unbind();
        check(reused && ReferenceEquals(ownField.textViewport.GetComponent<CanvasGroup>(), ownGroup) && ownGroup.alpha == 0.7f
            && !ownBackground.enabled,
            "P22: a text viewport group the field already had must be faded in place and restored to its alpha 0.7, and a background that was disabled must stay disabled.");
    }

    // #1523 wave 1 (V1): a Vitals prefab with the optional Mic takes over vanilla's push-to-talk icon while bound
    // and hands it back on detach, also after the HUD went down; without Mic the icon is never touched.
    private static void VitalsMicHidesTheStockPushToTalkIconOnlyWhileBound(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Vitals, HudPrefabContract.Vitals);
        Image ptt = HUDManager.Instance.PTTIcon;
        fixture.Slot.Bind(fixture.StockObject.transform);
        var view = fixture.Slot.Attachment as IHudVitalsView;
        Image mic = Get<Image>(fixture.Instance, HudPrefabContract.VitalsPath.Mic);
        bool hidden = !ptt.gameObject.activeSelf && HudSuppressionRegistry.SuppressedObjectCount == 1;
        // Vanilla keeps toggling the icon's enabled for push-to-talk while it is hidden, and reads it back.
        ptt.enabled = false;
        bool landed = !ptt.enabled;
        ptt.enabled = true;
        view.SetMic(true);
        bool on = mic.enabled;
        view.SetMic(false);
        check(view != null && hidden && landed && ptt.enabled && on && !mic.enabled,
            "P23: with Mic bound the stock PTTIcon must be hidden (its GameObject off, vanilla's enabled writes still landing) and SetMic(true/false) must toggle Mic.enabled.");

        ptt.gameObject.SetActive(true);
        fixture.Slot.Refresh();
        bool reHidden = !ptt.gameObject.activeSelf;
        fixture.Slot.Unbind();
        check(reHidden && ptt.gameObject.activeSelf && ptt.enabled && HudSuppressionRegistry.SuppressedObjectCount == 0,
            "P23: Refresh must hide a raised PTTIcon again, and Unbind must hand it back active with nothing left suppressed.");

        // The HUD went down while bound: the dead icon's claim is dropped without throwing.
        var torn = new PrefabFixture(HudSurface.Vitals, HudPrefabContract.Vitals);
        torn.Slot.Bind(torn.StockObject.transform);
        bool tornHidden = !HUDManager.Instance.PTTIcon.gameObject.activeSelf;
        UnityEngine.Object.DestroyImmediate(HUDManager.Instance.PTTIcon.gameObject);
        check(tornHidden && Runs(() => torn.Slot.Refresh()) && Runs(() => torn.Slot.Unbind())
            && HudSuppressionRegistry.SuppressedObjectCount == 0,
            "P23: a PTTIcon destroyed with the HUD while hidden must not make Refresh or Unbind throw, and must leave nothing suppressed.");

        // Without Mic the stock icon stays vanilla's, and SetMic does nothing.
        var absent = new PrefabFixture(HudSurface.Vitals, HudPrefabContract.Vitals, HudPrefabContract.VitalsPath.Mic);
        Image stockIcon = HUDManager.Instance.PTTIcon;
        absent.Slot.Bind(absent.StockObject.transform);
        var absentView = absent.Slot.Attachment as IHudVitalsView;
        bool untouched = absent.Slot.IsThemed && absentView != null && stockIcon.gameObject.activeSelf
            && HudSuppressionRegistry.SuppressedObjectCount == 0;
        absent.Slot.Refresh();
        untouched &= stockIcon.gameObject.activeSelf && Runs(() => { absentView.SetMic(true); absentView.SetMic(false); });
        absent.Slot.Unbind();
        check(untouched && stockIcon.gameObject.activeSelf && stockIcon.enabled && HudSuppressionRegistry.SuppressedObjectCount == 0,
            "P23: a Vitals prefab without Mic must never hide the stock PTTIcon, and SetMic must do nothing and not throw.");

        MicLightFollowsTheLocalVoiceInBothModes(check);
    }

    // The mic icon's rule over both voice modes: push to talk lights while transmitting, voice activation while vanilla's
    // speaking test holds or the walkie transmits, and a disabled or muted mic never lights.
    private static void MicLightFollowsTheLocalVoiceInBothModes(Action<bool, string> check)
    {
        check(HudMicLight.Lit(true, false, true, false, false, 0f) && !HudMicLight.Lit(true, true, true, false, false, 0f),
            "MIC-PTT: push to talk with the key held (comms not muted) must light the mic, and with comms muted it must be off.");
        check(HudMicLight.Lit(true, false, false, false, true, 0.02f) && !HudMicLight.Lit(true, false, false, false, true, HudMicLight.SpeechAmplitude)
            && !HudMicLight.Lit(true, false, false, false, false, 0.5f),
            "MIC-VA: voice activation must light for speech at amplitude 0.02, stay off at exactly 0.005 and off when not speaking even at amplitude 0.5.");
        check(!HudMicLight.Lit(false, false, false, false, true, 0.5f) && !HudMicLight.Lit(true, true, false, false, true, 0.5f)
            && !HudMicLight.Lit(false, false, true, true, true, 0.5f) && !HudMicLight.Lit(true, true, false, true, true, 0.5f),
            "MIC-OFF: a disabled mic or muted comms must stay off even while speaking or on the walkie.");
        check(HudMicLight.Lit(true, false, false, true, false, 0f),
            "MIC-WALKIE: voice activation with no speech detected must light the mic while the walkie transmits.");
    }

    // True when no CanvasGroup on node or its parents (up to one that ignores its parents) blocks raycasts.
    private static bool RaycastsReach(Transform node)
    {
        for (Transform current = node; (object)current != null; current = current.parent)
        {
            CanvasGroup group = current.GetComponent<CanvasGroup>();
            if ((object)group == null)
                continue;
            if (!group.blocksRaycasts)
                return false;
            if (group.ignoreParentGroups)
                break;
        }
        return true;
    }

    private static int LogLines(string text)
    {
        int count = 0;
        foreach (string line in Debug.Logs)
        {
            if (line != null && line.Contains(text, StringComparison.Ordinal))
                count++;
        }
        return count;
    }

    // ---- fixture checks shared by the group 2 rows ----

    private static bool AttachedAndHidden(PrefabFixture fixture) =>
        fixture.Slot.IsThemed && fixture.Canvas.childCount == 1 && UnityEngine.Object.Instantiated.Count == 1
        && fixture.Source.Rents == 1 && fixture.Stock.alpha == 0f && fixture.Element.targetAlpha == 0f;

    private static bool HandedBack(PrefabFixture fixture, GameObject instance) =>
        instance == null && fixture.Canvas.childCount == 0 && fixture.Source.Leases.Count == 1
        && fixture.Source.Leases[0].Disposals == 1 && fixture.Source.Leases[0].LiveAtDispose == 0
        && fixture.Stock.alpha == 0.6f && fixture.Element.targetAlpha == 0.6f && HudSuppressionRegistry.SuppressedGroupCount == 0;

    private static bool Runs(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static RectTransform Rt(GameObject instance, string path) => (RectTransform)instance.transform.Find(path);

    private static CanvasGroup Group(GameObject node) => node.GetComponent<CanvasGroup>();

    private static GameObject AddChild(GameObject parent, string name)
    {
        var child = new GameObject(name);
        child.transform.SetParent(parent.transform, false);
        return child;
    }

    // "0,1,2": the indices whose node is active, in order.
    private static string ActiveIndices(GameObject instance, int count, Func<int, string> path)
    {
        var active = new StringBuilder();
        for (int n = 0; n < count; n++)
        {
            if (Node(instance, path(n)).activeSelf)
                active.Append(active.Length == 0 ? "" : ",").Append(n);
        }
        return active.ToString();
    }

    private static List<string> Calls(GameObject instance, string path) => Get<Animator>(instance, path).Calls;

    // How many trigger calls every listed card or node recorded apart from the one at except.
    private static int OtherCalls(GameObject instance, List<string> paths, string except)
    {
        int calls = 0;
        foreach (string path in paths)
        {
            if (path != except)
                calls += Calls(instance, path).Count;
        }
        return calls;
    }

    private static List<string> ScanNodePaths()
    {
        var paths = new List<string>();
        for (int n = 0; n < HudPrefabContract.ScanPath.NodeCount; n++)
            paths.Add(HudPrefabContract.ScanPath.Node(n));
        return paths;
    }

    // Lane by lane (Tips, Globals, Statuses), card 0 first.
    private static List<string> NotificationCardPaths()
    {
        var paths = new List<string>();
        for (int n = 0; n < HudPrefabContract.NotificationPath.CardCount; n++)
            paths.Add(HudPrefabContract.NotificationPath.Tip(n));
        for (int n = 0; n < HudPrefabContract.NotificationPath.CardCount; n++)
            paths.Add(HudPrefabContract.NotificationPath.Global(n));
        for (int n = 0; n < HudPrefabContract.NotificationPath.CardCount; n++)
            paths.Add(HudPrefabContract.NotificationPath.Status(n));
        return paths;
    }

    private static int AllNotificationCalls(GameObject instance) => OtherCalls(instance, NotificationCardPaths(), null) + instance.GetComponent<Animator>().Calls.Count;

    private static string NotificationActive(GameObject instance)
    {
        var active = new StringBuilder();
        foreach (string path in NotificationCardPaths())
        {
            if (Node(instance, path).activeSelf)
                active.Append(active.Length == 0 ? "" : ",").Append(path);
        }
        return active.ToString();
    }

    // A fingerprint of everything a rejected call could have touched: each node's activity, centre, box size, threat
    // corners, tag texts and tick colour, and each pin's activity.
    private static string ScanState(GameObject instance)
    {
        var state = new StringBuilder();
        foreach (string path in ScanNodePaths())
        {
            RectTransform node = Rt(instance, path);
            RectTransform box = Rt(instance, path + "/" + ScanPath.Box);
            state.Append(node.gameObject.activeSelf).Append('|').Append(node.anchoredPosition.x).Append(',').Append(node.anchoredPosition.y)
                .Append('|').Append(box.sizeDelta.x).Append(',').Append(box.sizeDelta.y)
                .Append('|').Append(Node(instance, path + "/" + ScanPath.Threat).activeSelf)
                .Append('|').Append(Get<TextMeshProUGUI>(instance, path + "/" + ScanPath.Name).text)
                .Append('|').Append(Get<TextMeshProUGUI>(instance, path + "/" + ScanPath.Sub).text)
                .Append('|').Append(ColorUtility.ToHtmlStringRGBA(Get<Image>(instance, path + "/" + ScanPath.Tick).color)).Append(';');
        }
        for (int p = 0; p < ScanPath.PinCount; p++)
            state.Append(Node(instance, ScanPath.Pin(p)).activeSelf).Append(';');
        return state.ToString();
    }

    private static string NotificationState(GameObject instance)
    {
        var state = new StringBuilder();
        foreach (string path in NotificationCardPaths())
        {
            state.Append(Node(instance, path).activeSelf);
            foreach (TextMeshProUGUI text in TextsIn(instance, path))
                state.Append('|').Append(text.text);
            state.Append(';');
        }
        return state.ToString();
    }

    // Alpha writes on every card's and Tip badge's own CanvasGroup, so a lane write can prove it touched none.
    private static int NotificationCardAlphaWrites(GameObject instance)
    {
        int writes = 0;
        foreach (string path in NotificationCardPaths())
            writes += Get<CanvasGroup>(instance, path).AlphaWrites;
        for (int n = 0; n < HudPrefabContract.NotificationPath.CardCount; n++)
            writes += Get<CanvasGroup>(instance, HudPrefabContract.NotificationPath.Tip(n) + "/" + HudPrefabContract.NotificationPath.Badge).AlphaWrites;
        return writes;
    }

    private static string ControlTipsState(GameObject instance)
    {
        var state = new StringBuilder();
        for (int n = 0; n < HudPrefabContract.ControlTipsPath.LineCount; n++)
        {
            string line = HudPrefabContract.ControlTipsPath.Line(n);
            state.Append(Node(instance, line).activeSelf).Append('|').Append(Get<CanvasGroup>(instance, line).alpha)
                .Append('|').Append(Get<TextMeshProUGUI>(instance, line + "/" + HudPrefabContract.ControlTipsPath.Text).text).Append(';');
        }
        return state.ToString();
    }

    private static string ContractCardState(GameObject instance)
    {
        var state = new StringBuilder();
        for (int n = 0; n < HudPrefabContract.ContractCardPath.ObjectiveCount; n++)
        {
            string row = HudPrefabContract.ContractCardPath.Objective(n);
            state.Append(Node(instance, row).activeSelf).Append('|').Append(Group01(instance, row))
                .Append('|').Append(Get<TextMeshProUGUI>(instance, row + "/" + HudPrefabContract.ContractCardPath.Text).text).Append(';');
        }
        return state.ToString();
    }

    // The Done and Failed alphas of a check row as "10" (Done shown), "01" (Failed shown) or "00".
    private static string Group01(GameObject instance, string row) =>
        (Get<CanvasGroup>(instance, row + "/" + HudPrefabContract.ContractCardPath.Done).alpha == 1f ? "1" : "0")
        + (Get<CanvasGroup>(instance, row + "/" + HudPrefabContract.ContractCardPath.Failed).alpha == 1f ? "1" : "0");

    private static IEnumerable<TextMeshProUGUI> TextsIn(GameObject instance, string path)
    {
        Transform node = instance.transform.Find(path);
        var texts = new List<TextMeshProUGUI>();
        Collect(node, texts);
        return texts;
    }

    private static void Collect(Transform node, List<TextMeshProUGUI> texts)
    {
        TextMeshProUGUI text = node.GetComponent<TextMeshProUGUI>();
        if ((object)text != null)
            texts.Add(text);
        for (int i = 0; i < node.childCount; i++)
            Collect(node.GetChild(i), texts);
    }

    // How many texts at or under path read exactly value.
    private static int TextsOf(GameObject instance, string path, string value)
    {
        int count = 0;
        foreach (TextMeshProUGUI text in TextsIn(instance, path))
        {
            if (text.text == value)
                count++;
        }
        return count;
    }

    private static AnimationClip Clip(string name, float length) => new AnimationClip { name = name, length = length };

    // The lane controller's clips, set on the card the renderer reads them from.
    private static void SetClips(GameObject prefab, string cardPath, params AnimationClip[] clips) =>
        prefab.transform.Find(cardPath).GetComponent<Animator>().runtimeAnimatorController.animationClips = clips;

    private static bool SourcesOf(SourceRecordingAttachment attachment, params IHudSurfaceSource[] expected)
    {
        if ((object)attachment == null || attachment.Received.Count != expected.Length)
            return false;
        for (int i = 0; i < expected.Length; i++)
        {
            if (!ReferenceEquals(attachment.Received[i], expected[i]))
                return false;
        }
        return true;
    }

    private sealed class CardSource : IHudContractCardSource
    {
        public HudContractCardState Current { get; } = new HudContractCardState();

        public event Action Changed;

        internal void Raise() => Changed?.Invoke();
    }

    // A consumer source that never changes; the rows only care who is handed it.
    private sealed class StubSurfaceSource : IHudSurfaceSource
    {
        public event Action Changed
        {
            add { }
            remove { }
        }
    }

    private sealed class SourceRecordingRenderer : HudSurfaceRenderer
    {
        internal readonly List<SourceRecordingAttachment> Attachments = new List<SourceRecordingAttachment>();

        internal bool Throwing { get; set; }

        public override HudSurfaceAttachment Attach(Transform root)
        {
            var attachment = new SourceRecordingAttachment(Throwing);
            Attachments.Add(attachment);
            return attachment;
        }
    }

    private sealed class SourceRecordingAttachment : HudSurfaceAttachment
    {
        private readonly bool _throwing;

        internal SourceRecordingAttachment(bool throwing)
        {
            _throwing = throwing;
        }

        internal readonly List<IHudSurfaceSource> Received = new List<IHudSurfaceSource>();

        public override void BindSource(IHudSurfaceSource source)
        {
            Received.Add(source);
            if (_throwing)
                throw new InvalidOperationException("source refused");
        }

        public override void Dispose()
        {
        }
    }
}
