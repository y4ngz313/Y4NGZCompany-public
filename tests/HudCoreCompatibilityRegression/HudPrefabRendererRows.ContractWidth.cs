using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;
using ContractCardPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.ContractCardPath;

// #1523 P3: the contract card's plate fits its widest live line. P28 is the rule (HudContractCardWidth); P29 is the
// card applying it to the nodes that span the card, growing only until a rebind. The stub TMP measures ten card
// units a glyph, unwrapped; the prefab carries the Hairline card's authored geometry (card units, px / 0.75).
internal static partial class HudPrefabRendererRows
{
    private static void ContractCardWidthRuleClampsStepsAndGrows(Action<bool, string> check)
    {
        check(HudContractCardWidth.Compute(0f, 0f, true) == 320f && HudContractCardWidth.Compute(250f, 0f, true) == 320f
            && HudContractCardWidth.Compute(float.NaN, 0f, true) == 320f && HudContractCardWidth.Compute(-40f, 0f, true) == 320f,
            "P28: content under the floor (0, 250 px), negative or not a number must give the 320 px floor.");
        check(HudContractCardWidth.Compute(560f, 0f, true) == 560f && HudContractCardWidth.Compute(800f, 0f, true) == 560f
            && HudContractCardWidth.Compute(float.PositiveInfinity, 0f, true) == 560f,
            "P28: content at or over the 560 px plate (560, 800, infinite) must give the plate, never more.");
        check(HudContractCardWidth.Compute(321f, 0f, true) == 360f && HudContractCardWidth.Compute(360f, 0f, true) == 360f
            && HudContractCardWidth.Compute(360.5f, 0f, true) == 400f && HudContractCardWidth.Compute(521f, 0f, true) == 560f,
            "P28: content must round up to the next 40 px step (321 -> 360, 360 stays, 360.5 -> 400, 521 -> 560).");
        check(HudContractCardWidth.Compute(300f, 480f, false) == 480f && HudContractCardWidth.Compute(490f, 480f, false) == 520f
            && HudContractCardWidth.Compute(300f, 600f, false) == 560f && HudContractCardWidth.Compute(300f, float.NaN, false) == 320f,
            "P28: on the same card the width must never shrink (300 after 480 stays 480), must still grow (490 -> 520), and a previous width over the plate or not a number must not leak through.");
        check(HudContractCardWidth.Compute(300f, 480f, true) == 320f && HudContractCardWidth.Compute(400f, 480f, true) == 400f,
            "P28: a rebind must drop the previous width (300 after 480 gives 320, 400 gives 400).");
    }

    private static void ContractCardFitsItsPlateToTheWidestLiveLine(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.ContractCard, HudPrefabContract.ContractCard, prefab: WidthCardPrefab());
        fixture.Slot.Bind(fixture.StockObject.transform);
        var view = (IHudContractCardView)fixture.Slot.Attachment;
        GameObject instance = fixture.Instance;
        Vector2 rowsPosition = Rt(instance, ContractCardPath.Rows).anchoredPosition;

        // Card units: the header is icon 37.33, gap 10.67 and 14 glyphs (140); the row's 48 + 280 = 328 wins; plus
        // 2 x 18.67 padding = 365.33 cu = 274 px, under the floor: 320 px = 426.67 cu.
        view.SetTitle("WASTE DISPOSAL", null);
        view.SetObjective(0, "Locate the waste incinerator", HudCheckState.Open, true);
        _ = view.PreferredHeight;
        check(CardWidthIs(instance, 320f) && Rt(instance, ContractCardPath.Rows).anchoredPosition == rowsPosition
            && Rt(instance, ContractCardPath.Plate).anchoredPosition == Vector2.zero,
            $"P29: a one-line card must fit its 320 px floor: Plate, Frame and BeltDock 426.67 cu, Rows 389.33 cu at its authored right inset, HeaderDock 640 cu wider than the card; got {CardWidths(instance)}.");

        // 40 glyphs: 48 + 400 + 37.33 = 485.33 cu = 364 px -> 400 px.
        const string longer = "Collect the drill and return it to base.";
        view.SetObjective(1, longer, HudCheckState.Open, true);
        _ = view.PreferredHeight;
        bool grew = CardWidthIs(instance, 400f);
        view.SetObjective(1, longer, HudCheckState.Open, false);
        _ = view.PreferredHeight;
        check(grew && CardWidthIs(instance, 400f),
            $"P29: a longer row must widen the plate to its 400 px step, and closing that row on the same card must not narrow it; got {CardWidths(instance)}.");

        view.SetTitle("SHADOW RAID", null);
        _ = view.PreferredHeight;
        check(CardWidthIs(instance, 320f),
            $"P29: a new title is a new card: the width must fit afresh (320 px), not keep the old card's 400; got {CardWidths(instance)}.");

        view.SetObjective(2, new string('x', 100), HudCheckState.Open, true);
        _ = view.PreferredHeight;
        bool capped = CardWidthIs(instance, 560f) && NearCu(Rt(instance, ContractCardPath.HeaderDock).sizeDelta.x, 0f);
        view.SetObjective(2, new string('x', 100), HudCheckState.Open, false);
        view.SetTitle(string.Empty, null);
        _ = view.PreferredHeight;
        check(capped && CardWidthIs(instance, 320f),
            $"P29: a row wider than the plate must stop at the authored 560 px plate (HeaderDock back to the card's width), and Contracted's clear (an empty title) must start afresh at 320 px; got {CardWidths(instance)}.");

        // The title is a line too, and the OPTIONAL row's text starts past its label (198 cu, not 48).
        view.SetTitle(new string('T', 40), null);   // 37.33 + 10.67 + 400 + 37.33 = 485.33 cu = 364 px -> 400
        _ = view.PreferredHeight;
        bool header = CardWidthIs(instance, 400f);
        view.SetTitle("SHADOW RAID", null);
        view.SetSide(new string('s', 35), HudCheckState.Open, true);   // 198 + 350 + 37.33 = 585.33 cu = 439 px -> 440
        _ = view.PreferredHeight;
        check(header && CardWidthIs(instance, 440f),
            $"P29: a 40-glyph title must set a 400 px plate over a shorter row, and an OPTIONAL row must count its 198 cu inset (440 px); got {CardWidths(instance)}.");
        fixture.Slot.Unbind();

        // Through Hairline's reader: a new source is a rebind even with the same title and rows.
        var again = new PrefabFixture(HudSurface.ContractCard, HudPrefabContract.ContractCard, prefab: WidthCardPrefab());
        again.Slot.Bind(again.StockObject.transform);
        var reader = new HairlineContractCardReader(again.Slot.Attachment, again.StockObject.transform,
            new HairlineBeltDockRegistry<Transform>(), null, null);
        var source = new CardSource();
        source.Current.Title = "WASTE DISPOSAL";
        source.Current.Objectives.Add(new HudCheckRow("Locate the waste incinerator", HudCheckState.Open));
        source.Current.Objectives.Add(new HudCheckRow(longer, HudCheckState.Open));
        reader.BindSource(source);
        var card = (IHudContractCardView)again.Slot.Attachment;
        _ = card.PreferredHeight;
        bool wide = CardWidthIs(again.Instance, 400f);
        source.Current.Objectives.RemoveAt(1);
        source.Raise();
        _ = card.PreferredHeight;
        bool held = CardWidthIs(again.Instance, 400f);
        reader.BindSource(source);
        _ = card.PreferredHeight;
        check(wide && held && CardWidthIs(again.Instance, 320f),
            $"P29: through Hairline's reader a row closing must keep the 400 px width, and binding the source again must fit afresh at 320 px; got {CardWidths(again.Instance)}.");
        reader.Dispose();
        again.Slot.Unbind();
    }

    // #1523 P3 verifier round 1: the playtest's case, one objective growing on its one line. The text change alone (same
    // row, same activity) must refit the plate inside the PreferredHeight read, at the same height, BeltDock included:
    // Contracted's ResizeLiveCard then finds an unchanged size and must still re-measure its docked belt (LayoutAlertBelt).
    private static void ContractCardWidensAtTheSameHeight(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.ContractCard, HudPrefabContract.ContractCard, prefab: WidthCardPrefab());
        fixture.Slot.Bind(fixture.StockObject.transform);
        var view = (IHudContractCardView)fixture.Slot.Attachment;
        view.SetTitle("WASTE DISPOSAL", null);
        view.SetObjective(0, "Locate the waste incinerator", HudCheckState.Open, true);
        float before = view.PreferredHeight;
        bool narrow = CardWidthIs(fixture.Instance, 320f);

        // 40 glyphs on the same row: 48 + 400 + 37.33 = 485.33 cu = 364 px -> 400 px.
        view.SetObjective(0, "Collect the drill and return it to base.", HudCheckState.Open, true);
        float after = view.PreferredHeight;
        check(narrow && after == before && CardWidthIs(fixture.Instance, 400f),
            $"P31: an active row's text growing on its one line must widen Plate, Frame, BeltDock and Rows to 400 px inside the PreferredHeight read at the same height ({before:0.##} -> {after:0.##} cu); got {CardWidths(fixture.Instance)}.");
        fixture.Slot.Unbind();
    }

    // #1523 P3 skew: a pre-P3 card prefab (Header with its Icon and Title at the root, no HeaderDock) under this Core
    // must leave Contracted's card its own, never throw: the consumer then reads its stock height.
    private static void PreP3ContractCardPrefabLeavesTheCardVanilla(Action<bool, string> check)
    {
        GameObject prefab = WidthCardPrefab();
        Transform dock = prefab.transform.Find(ContractCardPath.HeaderDock);
        dock.Find("Header").SetParent(prefab.transform, false);
        dock.SetParent(null, false);
        string[] stockPaths = { "TitleText", "ObjectiveText" };
        var fixture = new PrefabFixture(HudSurface.ContractCard, HudPrefabContract.ContractCard, prefab: prefab, stockPaths: stockPaths);
        AddChild(fixture.StockObject, "TitleText");
        AddChild(fixture.StockObject, "ObjectiveText");
        int warnings = Debug.Warnings;
        int named = Logged("ContractCard: HeaderDock lacks RectTransform");
        bool bound = Runs(() => fixture.Slot.Bind(fixture.StockObject.transform));
        check(bound && !fixture.Slot.IsThemed && !(fixture.Slot.Attachment is IHudContractCardView) && !fixture.Renderer.IsComplete
            && HudSuppressionRegistry.SuppressedGroupCount == 0 && fixture.Source.Leases.Count == 1 && fixture.Source.Leases[0].Disposals == 1
            && Logged("ContractCard: HeaderDock lacks RectTransform") - named == 1 && Debug.Warnings - warnings == 6,
            $"P30: a pre-P3 ContractCard prefab (Header at the root) must bind without throwing, attach no card view, turn IsComplete false, hide no stock child and warn once per missing HeaderDock point (6), got {Debug.Warnings - warnings} warning(s).");
        fixture.Slot.Unbind();
    }

    // #1523 W8-2: the belt dock showing is a layout change, so Contracted's belt-only pass reads a height laid out again
    // (HeightIsProvisional until then). Hairline's reader replays SetBeltShown on every publish, so an unchanged call
    // must not dirty the card, or every height read would lay it out again.
    private static void ContractCardBeltShownDirtiesItsHeightOnce(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.ContractCard, HudPrefabContract.ContractCard, prefab: WidthCardPrefab());
        fixture.Slot.Bind(fixture.StockObject.transform);
        var view = (IHudContractCardView)fixture.Slot.Attachment;
        view.SetTitle("PEST CONTROL", null);
        view.SetObjective(0, "Lure a monster onto the platform and drop the cage", HudCheckState.Open, true);
        view.SetBeltShown(false);
        _ = view.PreferredHeight;
        bool clean = !view.HeightIsProvisional;

        view.SetBeltShown(true);
        bool shown = view.HeightIsProvisional;
        _ = view.PreferredHeight;
        bool laidOut = !view.HeightIsProvisional;

        view.SetBeltShown(true);
        bool repeated = view.HeightIsProvisional;
        check(clean && shown && laidOut && !repeated,
            $"P42 (#1523 W8-2): after a clean read the belt dock showing must make the card's height provisional until the next read lays it out, and showing it again must not (clean {clean}, shown {shown}, laid out {laidOut}, repeat dirtied {repeated}).");
        fixture.Slot.Unbind();
    }

    // #1523 W8-2, the playtest's first trigger: an inactive instance lays nothing out, so a read then returns the last
    // laid-out height, fits no width and reports the height provisional (never cached as final); the first read once the
    // instance is active lays the card out. Once the instance is gone nothing is provisional.
    private static void ContractCardReadWhileInactiveStaysProvisional(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.ContractCard, HudPrefabContract.ContractCard, prefab: WidthCardPrefab());
        fixture.Slot.Bind(fixture.StockObject.transform);
        var view = (IHudContractCardView)fixture.Slot.Attachment;
        view.SetTitle("WASTE DISPOSAL", null);
        view.SetObjective(0, "Locate the waste incinerator", HudCheckState.Open, true);
        _ = view.PreferredHeight;
        bool narrow = CardWidthIs(fixture.Instance, 320f) && !view.HeightIsProvisional;

        // Contracted's card root switched off (a hidden HUD), then a row that needs the 400 px step (P29) and a read.
        fixture.StockObject.SetActive(false);
        view.SetObjective(1, "Collect the drill and return it to base.", HudCheckState.Open, true);
        _ = view.PreferredHeight;
        bool pending = view.HeightIsProvisional && CardWidthIs(fixture.Instance, 320f);

        fixture.StockObject.SetActive(true);
        _ = view.PreferredHeight;
        bool provisional = view.HeightIsProvisional;
        check(narrow && pending && !provisional && CardWidthIs(fixture.Instance, 400f),
            $"P43 (#1523 W8-2): a read while the instance is inactive must report the height provisional and leave the plate at 320 px, and the first read once it is active must lay the card out at the 400 px step, no longer provisional (narrow {narrow}, pending {pending}, provisional after {provisional}); got {CardWidths(fixture.Instance)}.");

        view.SetObjective(2, "Find the key", HudCheckState.Open, true);
        bool dirty = view.HeightIsProvisional;
        fixture.Slot.Unbind();
        check(dirty && !view.HeightIsProvisional && view.PreferredHeight == 0f,
            $"P43 (#1523 W8-2): a card with a change pending must report no provisional height (and a height of 0) once its instance is gone (pending before {dirty}, after {view.HeightIsProvisional}).");
    }

    // The Hairline card's authored geometry: Plate, Frame and BeltDock 560 px wide from the right edge, Rows 14 px in
    // from each side, HeaderDock over the card, a 28 px icon 8 px before the title, the objective, fault and result
    // rows' text 48 cu in and the OPTIONAL row's 198 cu in.
    private static GameObject WidthCardPrefab()
    {
        GameObject prefab = PrefabFixture.BuildPrefab(HudPrefabContract.ContractCard, null, null, false);
        float plate = Cu(560f), pad = Cu(14f);
        Rt(prefab, ContractCardPath.Plate).sizeDelta = new Vector2(plate, 0f);
        Rt(prefab, ContractCardPath.Frame).sizeDelta = new Vector2(plate, 0f);
        Rt(prefab, ContractCardPath.BeltDock).sizeDelta = new Vector2(plate, Cu(34f));
        Rt(prefab, ContractCardPath.Rows).sizeDelta = new Vector2(plate - 2f * pad, 0f);
        Rt(prefab, ContractCardPath.Rows).anchoredPosition = new Vector2(-pad, -Cu(56f));
        Rt(prefab, ContractCardPath.Icon).sizeDelta = new Vector2(Cu(28f), Cu(28f));
        Get<HorizontalLayoutGroup>(prefab, ContractCardPath.Header).spacing = Cu(8f);
        for (int n = 0; n < ContractCardPath.ObjectiveCount; n++)
            RowPadding(prefab, ContractCardPath.Objective(n), 48);
        RowPadding(prefab, ContractCardPath.Side, 198);
        RowPadding(prefab, ContractCardPath.Fault, 48);
        RowPadding(prefab, ContractCardPath.Result, 48);
        return prefab;
    }

    private static void RowPadding(GameObject prefab, string row, int left) =>
        PrefabFixture.Node(prefab.transform, row).AddComponent<VerticalLayoutGroup>().padding = new RectOffset { left = left };

    private static float Cu(float px) => px / HudContractCardWidth.DockedScale;

    // Plate, Frame and BeltDock at widthPx, Rows that less the padding, HeaderDock twice the plate's shortfall.
    private static bool CardWidthIs(GameObject instance, float widthPx)
    {
        float width = Cu(widthPx);
        return NearCu(Rt(instance, ContractCardPath.Plate).sizeDelta.x, width)
            && NearCu(Rt(instance, ContractCardPath.Frame).sizeDelta.x, width)
            && NearCu(Rt(instance, ContractCardPath.BeltDock).sizeDelta.x, width)
            && NearCu(Rt(instance, ContractCardPath.Rows).sizeDelta.x, width - 2f * Cu(14f))
            && NearCu(Rt(instance, ContractCardPath.HeaderDock).sizeDelta.x, 2f * (Cu(560f) - width));
    }

    private static string CardWidths(GameObject instance) =>
        $"Plate {Rt(instance, ContractCardPath.Plate).sizeDelta.x:0.##}, Frame {Rt(instance, ContractCardPath.Frame).sizeDelta.x:0.##}, " +
        $"BeltDock {Rt(instance, ContractCardPath.BeltDock).sizeDelta.x:0.##}, Rows {Rt(instance, ContractCardPath.Rows).sizeDelta.x:0.##}, " +
        $"HeaderDock {Rt(instance, ContractCardPath.HeaderDock).sizeDelta.x:0.##} cu";

    private static bool NearCu(float actual, float expected) => Math.Abs(actual - expected) < 0.01f;
}
