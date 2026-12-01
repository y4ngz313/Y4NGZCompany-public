using System;
using Y4NGZCompany.Contracts._Shared;

// The Vanilla card styles fit the card to the widest line (ContractHudCardWidth and its grow-only tracker),
// and each presentation's padding and rhythm (ContractHudCardMetrics). Text widths here are an APPROXIMATION of the
// vanilla HUD's monospaced font at about .6 em a character (19.2 units at the title's 32, 13.2 at the row's 22), for
// the arithmetic only; they are not TMP measurements.
internal static class CardWidthChecks
{
    private const float TitleAdvance = 19.2f;
    private const float RowAdvance = 13.2f;
    // The card font's documented advance (3270-Regular SDF at .54 em, docs/ui-presentation/02-contract-copy.md), from
    // which the copy budget's 36-character row column comes; an assumption like the .6 em above, not a TMP measurement.
    private const float DocumentedRowAdvance = 22f * .54f;

    internal static void Run(Action<bool, string> check)
    {
        FitsContent(check);
        CopyColumn(check);
        PayloadReturnRow(check);
        StepBoundaries(check);
        GrowOnly(check);
        LineExtents(check);
        Metrics(check);
    }

    private static float TitleLine(string title) => ContractHudCardStackComposer.LineExtent(ContractHudStackLine.Title, title.Length * TitleAdvance);

    private static float MainLine(string row) => ContractHudCardStackComposer.LineExtent(ContractHudStackLine.Main, row.Length * RowAdvance);

    private static float Fresh(float widest, ContractCardPresentation presentation)
        => ContractHudCardWidth.Compute(widest, ContractHudCardMetrics.For(presentation).SidePadding, 0f, true);

    private static void FitsContent(Action<bool, string> check)
    {
        // SALVAGE (title 178.4) over Collect the scrap (256.4): the floor in every style.
        float salvage = Math.Max(TitleLine("SALVAGE"), MainLine("Collect the scrap"));
        check(Fresh(salvage, ContractCardPresentation.Minimal) == 320f && Fresh(salvage, ContractCardPresentation.Bracket) == 320f
                && Fresh(salvage, ContractCardPresentation.Framed) == 320f,
            "#1684 width: the salvage card sits at the 320 floor");

        // Locate the armed explosive: 375.2 + 2 x 8 = 391.2 rounds up to 400; with Framed's 20 a side, 415.2 to 440.
        float locate = MainLine("Locate the armed explosive");
        check(Fresh(locate, ContractCardPresentation.Minimal) == 400f && Fresh(locate, ContractCardPresentation.Framed) == 440f,
            "#1684 width: a row between the floor and the cap rounds up to the next 40-unit step; got "
                + Fresh(locate, ContractCardPresentation.Minimal) + "/" + Fresh(locate, ContractCardPresentation.Framed));

        // A long objective row is about 745 wide: capped, and its text has 452 units before it wraps.
        float longest = MainLine("Bring the marked crate to the ship before the deadline");
        check(Fresh(longest, ContractCardPresentation.Minimal) == ContractHudCardWidth.MaxUnits
                && ContractHudCardWidth.TextRoom(ContractHudCardWidth.MaxUnits, 8f, ContractHudCardStackComposer.RowIndentUnits) == 452f,
            "#1684 width: a line past the cap holds the card at 500 and wraps inside its inner width less the indent");

        check(Fresh(float.NaN, ContractCardPresentation.Minimal) == 320f && Fresh(-40f, ContractCardPresentation.Minimal) == 320f
                && ContractHudCardWidth.Compute(float.NaN, float.NaN, float.NaN, false) == 320f,
            "#1684 width: a NaN or negative measurement reads as an empty card, 320");
    }

    private static void CopyColumn(Action<bool, string> check)
    {
        // A main row filling the copy budget's column: 36 x 11.88 = 427.68 of text, 459.68 with the indent.
        float column = 36 * DocumentedRowAdvance;
        float line = ContractHudCardStackComposer.LineExtent(ContractHudStackLine.Main, column);
        float indent = ContractHudCardStackComposer.RowIndentUnits;
        float minimal = Fresh(line, ContractCardPresentation.Minimal);
        float framed = Fresh(line, ContractCardPresentation.Framed);
        check(minimal == 480f && Fresh(line, ContractCardPresentation.Bracket) == 480f
                && ContractHudCardWidth.TextRoom(minimal, ContractHudCardMetrics.For(ContractCardPresentation.Minimal).SidePadding, indent) >= column
                && framed == ContractHudCardWidth.MaxUnits
                && ContractHudCardWidth.TextRoom(framed, ContractHudCardMetrics.For(ContractCardPresentation.Framed).SidePadding, indent) >= column,
            "#1684 width: at the documented .54 em, a row filling the 36-character copy column measures the 40-step above it "
                + "(480) on Minimal and Bracket, and stays on one line in every style; got " + minimal + "/" + framed);
    }

    private static void PayloadReturnRow(Action<bool, string> check)
    {
        // Payload's return row: 35 x 11.88 = 415.8 of text, 447.8 with the indent. Minimal and Bracket pad 8 a side
        // (463.8), the 40-step above is 480 with 432 of text room; Framed pads 20 a side (487.8 steps to 520), capped at
        // 500 with 428 of text room. Both rooms hold the 415.8, so the row is one line in every style.
        const string row = "Return the cart to the Company Ship";
        float text = row.Length * DocumentedRowAdvance;
        float line = ContractHudCardStackComposer.LineExtent(ContractHudStackLine.Main, text);
        float indent = ContractHudCardStackComposer.RowIndentUnits;
        float side = ContractHudCardMetrics.For(ContractCardPresentation.Minimal).SidePadding;
        float framedSide = ContractHudCardMetrics.For(ContractCardPresentation.Framed).SidePadding;
        float minimal = Fresh(line, ContractCardPresentation.Minimal);
        float bracket = Fresh(line, ContractCardPresentation.Bracket);
        float framed = Fresh(line, ContractCardPresentation.Framed);
        check(row.Length <= 36 && minimal == 480f && bracket == 480f
                && minimal - ContractHudCardWidth.StepUnits < line + 2f * side
                && ContractHudCardWidth.TextRoom(minimal, side, indent) >= text
                && framed == ContractHudCardWidth.MaxUnits
                && ContractHudCardWidth.TextRoom(framed, framedSide, indent) >= text,
            "#1684 width: at the documented .54 em, the Payload row `Return the cart to the Company Ship` measures the 40-step "
                + "above it (480) on Minimal and Bracket and fits one line there and at Framed's 500; got "
                + minimal + "/" + bracket + "/" + framed);
    }

    private static void StepBoundaries(Action<bool, string> check)
    {
        check(ContractHudCardWidth.Compute(304f, 8f, 0f, true) == 320f && ContractHudCardWidth.Compute(305f, 8f, 0f, true) == 360f,
            "#1684 width: content of exactly 320 stays 320, a unit more steps to 360");
        check(ContractHudCardWidth.Compute(344f, 8f, 0f, true) == 360f && ContractHudCardWidth.Compute(344.5f, 8f, 0f, true) == 400f,
            "#1684 width: content on a step keeps it, content past it rounds up to the next");
        check(ContractHudCardWidth.Compute(600f, 8f, 0f, true) == 500f && ContractHudCardWidth.Compute(300f, 8f, 540f, false) == 500f,
            "#1684 width: no width, measured or held, passes the 500 cap");
    }

    private static void GrowOnly(Action<bool, string> check)
    {
        float salvage = MainLine("Collect the scrap");
        float locate = MainLine("Locate the armed explosive");
        var tracker = new ContractHudCardWidthTracker();
        check(tracker.Current == 320f && tracker.Next(salvage, 8f) == 320f,
            "#1684 width: a new tracker fits its first content from the floor");
        check(tracker.Next(locate, 8f) == 400f && tracker.Next(salvage, 8f) == 400f && tracker.Current == 400f,
            "#1684 width: the card grows for a wider row and holds that width when the row shortens");
        check(tracker.Next(float.NaN, 8f) == 400f,
            "#1684 width: a NaN measurement mid-showing never shrinks the card");
        check(tracker.Next(452f, 8f) == 480f,
            "#1684 width: a still wider row grows the held width again");
        tracker.Rebound();
        check(tracker.Next(salvage, 8f) == 320f && tracker.Next(salvage, 8f) == 320f,
            "#1684 width: after Rebound (new contract, style change) the card fits its content again, smaller");
        check(ContractHudCardWidth.Compute(locate, 8f, 480f, false) == 480f && ContractHudCardWidth.Compute(locate, 8f, 480f, true) == 400f,
            "#1684 width: Compute holds the previous width unless rebound");
    }

    private static void LineExtents(Action<bool, string> check)
    {
        check(ContractHudCardStackComposer.LineExtent(ContractHudStackLine.Title, 100f) == 144f
                && ContractHudCardStackComposer.LineExtent(ContractHudStackLine.Main, 100f) == 132f
                && ContractHudCardStackComposer.LineExtent(ContractHudStackLine.Status, 100f) == 132f
                && ContractHudCardStackComposer.LineExtent(ContractHudStackLine.SubHeader, 100f) == 132f
                && ContractHudCardStackComposer.LineExtent(ContractHudStackLine.SubRow, 100f) == 164f
                && ContractHudCardStackComposer.LineExtent(ContractHudStackLine.SubCompact, 100f) == 164f,
            "#1684 width: line extents add the icon and gap (44) to the title, 32 to main/status/sub header, 64 to sub rows");
        check(ContractHudCardStackComposer.LineExtent(ContractHudStackLine.SubRow, float.NaN) == 64f,
            "#1684 width: an unmeasured line counts its indent only");
    }

    private static void Metrics(Action<bool, string> check)
    {
        ContractHudCardMetrics themed = ContractHudCardMetrics.For(ContractCardPresentation.Themed);
        ContractHudCardMetrics framed = ContractHudCardMetrics.For(ContractCardPresentation.Framed);
        ContractHudCardMetrics minimal = ContractHudCardMetrics.For(ContractCardPresentation.Minimal);
        ContractHudCardMetrics bracket = ContractHudCardMetrics.For(ContractCardPresentation.Bracket);
        // The legacy card's side, top and bottom padding, title height and gap, section top padding and minimum
        // heights: a theme's card and Framed keep them.
        check(Reads(themed, 20f, 16f, 40f, 12f, 10f, 14f, 176f, 112f) && Reads(framed, 20f, 16f, 40f, 12f, 10f, 14f, 176f, 112f)
                && ContractHudCardWidth.ThemedCardWidth == 500f,
            "#1684 metrics: a theme's card and Framed keep the legacy padding, rhythm, minimum heights and 500 width");
        check(Reads(minimal, 8f, 8f, 40f, 16f, 10f, 8f, 0f, 0f) && Reads(bracket, 8f, 8f, 40f, 10f, 10f, 8f, 0f, 0f),
            "#1684 metrics: Minimal and Bracket pad 8 and follow their content; Minimal leaves 16 under the title for its rule");
    }

    private static bool Reads(ContractHudCardMetrics m, float side, float top, float title, float titleGap, float blockGap,
        float bottom, float minHeight, float compactMinHeight)
        => m.SidePadding == side && m.TopPadding == top && m.TitleHeight == title && m.TitleGap == titleGap
            && m.BlockGap == blockGap && m.BottomPadding == bottom && m.MinHeight == minHeight
            && m.CompactMinHeight == compactMinHeight;
}
