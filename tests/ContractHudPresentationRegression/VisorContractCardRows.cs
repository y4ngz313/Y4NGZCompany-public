using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Contracts.Lgu;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Immersive;

// The Immersive frame's contract card, the checklist on a spine (VisorContractCardModel and its table): where the line,
// the texts, the boxes, the spine and the branches sit, what each line displays for the fields Contracted publishes, what a cut may
// take, the print over time, and the card's life (Intro, a Set during or after the print, an empty state, Bind). Every expected number
// is drawing L's, in frame px at 2560 x 1440, with the frame font's advance at 0.8 of a cap unless a row says otherwise, so the widths
// are round: n letters of a row are n * 11.84 wide, of the side row n * 10.8928, of a fault or belt line n * 10.9688, of the title
// n * 14.6256 + (n - 1) * 2.711. Every text starts at x 2089.644, 504.608 from the line's right end: 42 row letters fit (41 and the
// single-glyph ellipsis, whose dots reach 0.42 of a cap past the cell), 46 side letters (44 and the ellipsis), 46 fault or belt
// letters (44 and the ellipsis). Every message starts with its row id (VC-n:).
internal static class VisorContractCardRows
{
    private const float Advance = 0.8f;
    private const float TextLeft = 2089.644f;
    private const float SpineX = 2074.244f;
    private const string Title = "BLACKOUT AUDIT";
    private const string Long = "Lure a monster onto the platform and drop the cage"; // 50 letters
    private const string Letters = "Abcdefghijklmnopqrstuvwxyzabcdefghijklmnopqrstuvwx"; // 50 letters, no space to cut at
    private const string Fault = "FAILURE \u00b7 PAYLOAD HAUL: PAYLOAD \u00b7 WRITTEN OFF"; // 45 letters
    private const string PowerFault = "FAILURE \u00b7 SHIP POWER: Reset the panel and wait for the engineers"; // 64 letters
    private const string Side = "EXTRACTION: Treat the scavenger with a medkit"; // 45 letters
    // The belt's text as Contracted publishes it: each alert in its colour tag, upper case, joined by '   //   '; 46 letters without the tags.
    private const string Belt = "<color=#FF6600>BLACKSITE SHIP INBOUND</color>   //   <color=#FF6600>WEATHER \u00b7 STORMY</color>";
    private const string BeltShown = "BLACKSITE SHIP INBOUND   //   WEATHER \u00b7 STORMY";
    // 64 letters without the tags, 18 over the line.
    private const string Hunt = "<color=#FF6600>BLACKSITE \u00b7 TEAM INBOUND 2/4</color>   //   <color=#DB211A>STRANGER \u00b7 IT IS HUNTING YOU</color>";

    private static readonly HudCheckRow[] Most = { Done("Locate the breaker boxes 3/3"), Open("Reset the breaker boxes 1/3") };
    private const string MostGoal = "Reset the breaker boxes";
    private static readonly HudCheckRow[] Busiest =
        { Done("Locate the breaker boxes 3/3"), Done("Reset the breaker boxes 3/3"), Open("Restore the main breaker") };
    private const string BusiestGoal = "Restore the main breaker";

    internal static void Run(Action<bool, string> check)
    {
        LineEnds(check);
        Anchors(check);
        LinesTakeTheirPlaces(check);
        BoxesSpineAndBranches(check);
        MarksAndLooks(check);
        SheetSixStates(check);
        StepRowReadsTheStep(check);
        StepRowCuts(check);
        OtherLinesCut(check);
        TimerShownOrNot(check);
        PrintTimeline(check);
        LinesPrintInOrder(check);
        ChangeFlags(check);
        ClockTickKeepsTheDisplayedLines(check);
        IntroPrintsAndSetNeverRestarts(check);
        ContentOnAnEmptyCardIsWholeAndTheEmptyStateClears(check);
        BindShowsWholeWithoutPrint(check);
        CardWithNoTitleShowsItsLines(check);
        TitleAndTimerDoNotOverlap(check);
        CoverHoldsTheBusiestCard(check);
        ExorcismCardFromContractedsComposers(check);
        FailedRowsFromContractedsComposers(check);
        NoBeltClearsTheLine(check);
        BeltAloneIsContent(check);
        LineMeetsTheCompassLine(check);
        FiveLinesWanted(check);
        SixLinesWanted(check);
        AdvanceStagingAlone(check);
        AdvanceStagingWithLines(check);
    }

    private static void LineEnds(Action<bool, string> check)
    {
        float shift = VisorFrameLayout.TopLineShift;
        float left = VisorContractCardModel.LineY(2073.644f);
        float right = VisorContractCardModel.LineY(2594.252f);
        check(shift == -22f && Near(left, 114.767f + shift) && Near(right, 53.829f + shift)
            && Near(VisorContractCardModel.LineY(2333.948f), 84.298f + shift) && Math.Abs(VisorContractCardModel.Slope + 0.11705f) < 0.0001f,
            $"VC-9: the line runs straight from contract.fbx's (2073.644, 114.767) to (2594.252, 53.829), slope -0.11705 (y down), drawn 22 px higher with the top line; got y {left:0.###} and {right:0.###}, shift {shift}.");
    }

    private static void Anchors(Action<bool, string> check)
    {
        VisorContractCardModel.TitleAnchor(out float titleX, out float titleY);
        VisorContractCardModel.TimerAnchor(out float timerX, out float timerY);
        float spineTop = VisorContractCardModel.SpineTop;
        check(Near(VisorContractCardTable.TextLeft, TextLeft) && Near(VisorContractCardTable.SpineX, SpineX)
            && Near(titleX, TextLeft) && Near(titleY, Line(TextLeft) + 31.485f) && Near(timerX, 2594.252f) && Near(timerY, Line(2594.252f) + 38.594f)
            && Near(spineTop, Line(SpineX) + 9f),
            $"VC-10: the title starts 16 px right of the line's left end (x 2089.644), its baseline 31.485 below the line there; the timer's right edge is the line's right end, its baseline 38.594 below; the spine stands at x 2074.244 (the start tick carried down) from 9 below the line; got title {titleX:0.###},{titleY:0.###} timer {timerX:0.###},{timerY:0.###} spine top {spineTop:0.###}.");
    }

    // Each shown line takes the next place down: rows from 59 one 21 apart, the side row 19.95 above the next line, the fault and belt
    // lines 20.32 apart; a card with no title starts at 58.907.
    private static void LinesTakeTheirPlaces(Action<bool, string> check)
    {
        string got = string.Empty;
        bool all = true;
        all &= Places(ref got, "three rows and the side row", Card(rows: Busiest, goal: BusiestGoal, side: Side),
            59f, 80f, 101f, 122f, float.NaN, float.NaN);
        all &= Places(ref got, "one row with side, fault and belt", Card(rows: new[] { Open("Reset the breaker boxes 1/3") }, goal: MostGoal,
            side: Side, fault: Fault, belt: Belt), 59f, float.NaN, float.NaN, 80f, 99.95f, 120.27f);
        all &= Places(ref got, "fault only", Card(rows: Most, goal: MostGoal, fault: Fault),
            59f, 80f, float.NaN, float.NaN, 101f, float.NaN);
        all &= Places(ref got, "no rows", Card(fault: Fault, belt: Belt), float.NaN, float.NaN, float.NaN, float.NaN, 59f, 79.32f);
        all &= Places(ref got, "untitled", Card(title: null, rows: Most, goal: MostGoal, side: Side, fault: Fault, belt: Belt),
            float.NaN, float.NaN, float.NaN, 58.907f, 78.857f, 99.177f);
        VisorContractCardModel four = Card(rows: new[] { Done("A"), Done("B"), Open("C"), Open("D") }, goal: "C");
        bool most = four.Text(2) == "C" && four.Mark(VisorContractCardModel.SideLine) == VisorContractMark.None
            && VisorContractCardTable.MaxRows == 3;
        check(all && most,
            $"VC-11: each shown line takes the next place, its baseline below the line at x 2089.644: rows at 59, 80, 101; the side row 19.95 above the next line; fault and belt 20.32 apart; a card with no title has no rows and starts at 58.907; a fourth row is not shown (most {most};{got}).");
    }

    private static bool Places(ref string got, string at, VisorContractCardModel card, params float[] belows)
    {
        bool ok = true;
        for (int i = 0; i < VisorContractCardModel.Lines; i++)
        {
            bool shown = card.Mark(i) != VisorContractMark.None;
            card.LineAnchor(i, out float x, out float y);
            bool line = float.IsNaN(belows[i]) ? !shown : shown && Near(x, TextLeft) && Near(y, Line(TextLeft) + belows[i]);
            if (!line)
                got += $" [{at} line {i}: shown {shown}, {x:0.###},{y - Line(TextLeft):0.###} below]";
            ok &= line;
        }

        return ok;
    }

    // A box's side is centred on the spine, its bottom on its line's baseline there; the spine breaks 2 px above and below each box and
    // stops 2 px above a branch, which leaves the spine 0.38 of its line's cap above the baseline and runs 6.4 px along the line.
    private static void BoxesSpineAndBranches(Action<bool, string> check)
    {
        VisorContractCardModel card = Card(rows: Busiest, goal: BusiestGoal, side: Side);
        card.BoxOrigin(0, out float rowX, out float rowY);
        card.BoxOrigin(VisorContractCardModel.SideLine, out float sideX, out float sideY);
        card.SpineBreak(0, out float rowAbove, out float rowBelow);
        VisorContractCardModel faulted = Card(rows: new[] { Open("Reset the breaker boxes 1/3") }, goal: MostGoal, side: Side, fault: Fault, belt: Belt);
        faulted.Branch(VisorContractCardModel.FaultLine, out float x0, out float y0, out float x1, out float y1);
        faulted.SpineBreak(VisorContractCardModel.FaultLine, out float faultAbove, out float faultBelow);
        float branchY = Line(2073.644f) + 99.95f - 13.711f * 0.38f;
        bool boxes = Near(rowX, SpineX - 5.92f) && Near(rowY, Line(rowX) + 59f) && Near(sideX, SpineX - 5.445f) && Near(sideY, Line(sideX) + 122f)
            && Near(rowAbove, rowY - 11.84f - 2f) && Near(rowBelow, rowY + 2f)
            && VisorContractCardModel.BoxOf(0) == 11.84f && VisorContractCardModel.BoxOf(VisorContractCardModel.SideLine) == 10.89f
            && VisorContractCardModel.BoxOf(VisorContractCardModel.FaultLine) == 0f;
        bool branch = Near(x0, SpineX) && Near(y0, branchY) && Near(x1, SpineX + 6.4f) && Near(y1, branchY + VisorContractCardModel.Slope * 6.4f)
            && Near(faultAbove, branchY - 2f) && Near(faultBelow, branchY);
        check(boxes && branch,
            $"VC-12: a row's 11.84 box stands at x {SpineX - 5.92f:0.###}, the side row's 10.89 box at {SpineX - 5.445f:0.###}, bottoms on their baselines; the spine breaks 2 px around each box; the fault line's branch leaves the spine at y {branchY:0.###} and runs 6.4 px along the line, the spine stopping 2 px above it (got row box {rowX:0.###},{rowY:0.###}, side box {sideX:0.###},{sideY:0.###}, branch {x0:0.###},{y0:0.###} to {x1:0.###},{y1:0.###}).");
    }

    // The row the step is on, a later open row, a done one and a failed one each have their own box and text level; the side row's open
    // state is upcoming; the fault and belt lines branch; a failed row's text is in the warning ink.
    private static void MarksAndLooks(Action<bool, string> check)
    {
        VisorContractCardModel card = Card(rows: new[] { Done("Locate the payload cart"), Failed("Return the cart"), Open("Magnetize the cart") },
            goal: "Magnetize the cart", side: Side);
        VisorContractCardModel lines = Card(rows: new[] { Open("Magnetize the cart") }, goal: "Magnetize the cart", fault: Fault, belt: Belt);
        bool marks = card.Mark(0) == VisorContractMark.Done && card.Mark(1) == VisorContractMark.Failed && card.Mark(2) == VisorContractMark.Current
            && card.Mark(VisorContractCardModel.SideLine) == VisorContractMark.Upcoming && lines.Mark(VisorContractCardModel.FaultLine) == VisorContractMark.Branch
            && lines.Mark(VisorContractCardModel.BeltLine) == VisorContractMark.Branch;
        VisorContractCardModel upcoming = Card(rows: new[] { Open("Locate the laptop"), Open("Recover the survey database") }, goal: "Locate the laptop");
        bool open = upcoming.Mark(0) == VisorContractMark.Current && upcoming.Mark(1) == VisorContractMark.Upcoming;
        bool side = Card(side: Side, sideState: HudCheckState.Done).Mark(VisorContractCardModel.SideLine) == VisorContractMark.Done
            && Card(side: Side, sideState: HudCheckState.Failed).Mark(VisorContractCardModel.SideLine) == VisorContractMark.Failed;
        bool levels = VisorContractCardModel.BoxLevel(VisorContractMark.Current) == 1f && VisorContractCardModel.TextLevel(VisorContractMark.Current) == 0.92f
            && VisorContractCardModel.BoxLevel(VisorContractMark.Upcoming) == 0.55f && VisorContractCardModel.TextLevel(VisorContractMark.Upcoming) == 0.64f
            && VisorContractCardModel.BoxLevel(VisorContractMark.Done) == 0.8f && VisorContractCardModel.TextLevel(VisorContractMark.Done) == 0.45f
            && VisorContractCardModel.BoxLevel(VisorContractMark.Failed) == 1f && VisorContractCardModel.TextLevel(VisorContractMark.Failed) == 0.95f
            && VisorContractCardModel.BoxLevel(VisorContractMark.Branch) == 0f && VisorContractCardModel.TextLevel(VisorContractMark.Branch) == 0.64f;
        bool inks = SameInk(VisorContractCardModel.InkOf(VisorContractMark.Failed), ImmersiveStyle.Warning)
            && SameInk(VisorContractCardModel.InkOf(VisorContractMark.Current), ImmersiveStyle.Frame)
            && SameInk(VisorContractCardModel.InkOf(VisorContractMark.Branch), ImmersiveStyle.Frame);
        bool caps = VisorContractCardModel.CapOf(0) == 14.8f && VisorContractCardModel.CapOf(VisorContractCardModel.SideLine) == 13.616f
            && VisorContractCardModel.CapOf(VisorContractCardModel.FaultLine) == 13.711f && VisorContractCardModel.CapOf(VisorContractCardModel.BeltLine) == 13.711f;
        check(marks && open && side && levels && inks && caps,
            $"VC-13: the first open row is the current one (box 1, text 0.92), a later open row upcoming (0.55, 0.64), a done row done (0.8, 0.45), a failed row failed (1, 0.95, warning ink); the side row's state picks its look, open being upcoming; the fault and belt lines branch at text 0.64; caps 14.8, 13.616, 13.711 (marks {marks}, open {open}, side {side}, levels {levels}, inks {inks}, caps {caps}).");
    }

    // Sheet 6's states, as the frame reads them from today's card data: each line's text and mark.
    private static void SheetSixStates(Action<bool, string> check)
    {
        string got = string.Empty;
        bool all = true;
        all &= Card(title: null).Phase == VisorContractPhase.Empty || Row(ref got, "empty", false);
        all &= State(ref got, "one", Card(title: "DATA RETRIEVAL", rows: new[] { Open("Locate the laptop") }, goal: "Locate the laptop"),
            ("Locate the laptop", VisorContractMark.Current));
        all &= State(ref got, "marks", Card(rows: new[] { Open("Locate the breaker boxes 1/3"), Open("Reset the breaker boxes 0/3") },
                goal: "Locate the breaker boxes", done: 1, total: 3),
            ("Locate the breaker boxes 1/3", VisorContractMark.Current), ("Reset the breaker boxes 0/3", VisorContractMark.Upcoming));
        all &= State(ref got, "count", Card(title: "WASTE DISPOSAL", rows: new[] { Open("Load scrap into the chamber 4/12") },
                goal: "Load scrap into the chamber", done: 4, total: 12),
            ("Load scrap into the chamber 4/12", VisorContractMark.Current));
        VisorContractCardModel timer = Card(title: "SHADOW RAID", rows: new[] { Done("Drop the drill in front of the container"), Open("Wait for the drill to finish") },
            goal: "Wait for the drill to finish", context: "DRILL 62%", timer: "00:45");
        all &= State(ref got, "timer", timer, ("Drop the drill in front of the container", VisorContractMark.Done),
            ("Wait for the drill to finish \u00b7 DRILL 62%", VisorContractMark.Current)) && Row(ref got, "timer text", timer.Timer == "00:45");
        all &= State(ref got, "advance", Card(title: "PAYLOAD HAUL", rows: new[] { Done("Locate the payload cart"), Open("Return the cart to the Company Ship") },
                goal: "Return the cart to the Company Ship"),
            ("Locate the payload cart", VisorContractMark.Done), ("Return the cart to the Company Ship", VisorContractMark.Current));
        all &= State(ref got, "long", Card(title: "PEST CONTROL", rows: new[] { Open(Long) }, goal: Long),
            ("Lure a monster onto the platform and drop\u2026", VisorContractMark.Current));
        // Drawing L's "most" state wants five lines; at the cap of four its done row gives way (VC-34).
        VisorContractCardModel most = Card(rows: Most, goal: MostGoal, done: 1, total: 3, timer: "03:10", side: Side, fault: Fault, belt: Belt);
        all &= State(ref got, "most", most, ("Reset the breaker boxes 1/3", VisorContractMark.Current))
            && Row(ref got, "most lines", most.Text(VisorContractCardModel.SideLine) == Side && most.Mark(VisorContractCardModel.SideLine) == VisorContractMark.Upcoming
                && most.Text(VisorContractCardModel.FaultLine) == Fault && most.Text(VisorContractCardModel.BeltLine) == BeltShown);
        all &= State(ref got, "failed", Card(title: "PAYLOAD HAUL", rows: new[] { Failed("Return the cart to the Company Ship") },
                goal: "Return the cart to the Company Ship"),
            ("Return the cart to the Company Ship", VisorContractMark.Failed));
        all &= State(ref got, "complete", Card(title: "DATA RETRIEVAL", rows: new[] { Done("Objectives complete") }, goal: "Objectives complete"),
            ("Objectives complete", VisorContractMark.Done));
        check(all,
            $"VC-14: sheet 6's states read from today's data: no contract is empty; one objective, a counter of 2 to 8 and above 8, a timer and context, an advance, a long objective, the most lines (its done row giving way at the cap), a failed row and every objective done each show their rows with their marks (the untitled and printing states are VC-26 and VC-20) (failed:{got}).");
    }

    private static bool State(ref string got, string at, VisorContractCardModel card, params (string text, VisorContractMark mark)[] rows)
    {
        bool ok = true;
        for (int i = 0; i < VisorContractCardTable.MaxRows; i++)
        {
            string text = i < rows.Length ? rows[i].text : string.Empty;
            VisorContractMark mark = i < rows.Length ? rows[i].mark : VisorContractMark.None;
            bool line = card.Text(i) == text && card.Mark(i) == mark;
            if (!line)
                got += $" [{at} row {i}: '{card.Text(i)}' {card.Mark(i)}]";
            ok &= line;
        }

        return ok;
    }

    // The current row reads the step's words as given, ' k/n' for a counter of 2 or more, then ' · ' and the context; every other row its own text.
    private static void StepRowReadsTheStep(Action<bool, string> check)
    {
        HudCheckRow[] rows = { Done("Locate the pentagram"), Open("Place the ritual items 1/3") };
        VisorContractCardModel card = Card(rows: rows, goal: "Place the ritual items", context: "DRILL 62%", done: 1, total: 3);
        VisorContractCardModel one = Card(rows: new[] { Open("Collect the scrap") }, goal: "Collect the scrap", done: 0, total: 1);
        VisorContractCardModel over = Card(rows: new[] { Open("Exterminate the bugs 5/3") }, goal: "Exterminate the bugs", done: 5, total: 3);
        VisorContractCardModel under = Card(rows: new[] { Open("Exterminate the bugs") }, goal: "Exterminate the bugs", done: -1, total: 3);
        VisorContractCardModel noGoal = Card(rows: new[] { Open("Cut the wires 0/3") }, goal: null, done: 0, total: 3);
        bool step = card.Text(0) == "Locate the pentagram" && card.Text(1) == "Place the ritual items 1/3 \u00b7 DRILL 62%"
            && one.Text(0) == "Collect the scrap" && over.Text(0) == "Exterminate the bugs 3/3" && under.Text(0) == "Exterminate the bugs 0/3"
            && noGoal.Text(0) == "Cut the wires 0/3" && Card(rows: new[] { Open("DRIVE LOST") }, goal: "DRIVE LOST").Text(0) == "DRIVE LOST";
        check(step,
            $"VC-15: the current row reads the step's words as given, its counter (' 1/3', held to 0..total) when it totals 2 or more and the context; a step of 1 has no counter; a row without the step's words reads its own text; a done row reads its own (got '{card.Text(1)}', '{over.Text(0)}', '{under.Text(0)}', '{noGoal.Text(0)}').");
    }

    // A row fits 42 letters. In the current row only the words are cut, before the counter and the context, which are never cut; when those
    // alone take the line they are shown whole and the words are dropped.
    private static void StepRowCuts(Action<bool, string> check)
    {
        VisorContractCardModel cut = Card(rows: new[] { Open(Long) }, goal: Long);
        VisorContractCardModel dots = Card(rows: new[] { Open(Long) }, goal: Long, ellipsis: false);
        VisorContractCardModel counted = Card(rows: new[] { Open(Long) }, goal: Long, done: 3, total: 12);
        VisorContractCardModel name = Card(rows: new[] { Open("Locate the pentagram") }, goal: "Locate the pentagram", context: "DEMON \u00b7 ZEHOLIKATHEUNNAMABLE");
        string fits = Long.Substring(0, 42);
        bool words = cut.Text(0) == "Lure a monster onto the platform and drop\u2026" && cut.Text(0).Length == 42
            && dots.Text(0) == "Lure a monster onto the platform and dr..." && dots.Text(0).Length == 42
            && Card(rows: new[] { Open(fits) }, goal: fits).Text(0) == fits
            && counted.Text(0) == "Lure a monster onto the platform and\u2026 3/12"
            && name.Text(0) == "Locate the\u2026 \u00b7 DEMON \u00b7 ZEHOLIKATHEUNNAMABLE" && name.Text(0).Length == 42
            && TextLeft + 41 * 11.84f + 0.42f * 14.8f <= 2594.252f && TextLeft + 43 * 11.84f > 2594.252f;
        string c39 = Context(39), c38 = Context(38), c37 = Context(37);
        bool tail = Card(rows: new[] { Open("Cut the wires") }, goal: "Cut the wires", context: c39).Text(0) == c39
            && Card(rows: new[] { Open("Cut the wires") }, goal: "Cut the wires", context: c38).Text(0) == c38
            && Card(rows: new[] { Open("Locate") }, goal: "Locate the pentagram", context: c37).Text(0) == "L\u2026 \u00b7 " + c37
            && Card(rows: new[] { Open("Cut") }, goal: "Exterminate the bugs", context: c37, done: 3, total: 12).Text(0) == "3/12 \u00b7 " + c37;
        check(words && tail,
            $"VC-16: a 50-letter step is cut to 41 letters and the ellipsis (39 and three dots without the glyph); a 42-letter one stays whole; a counter and a 20-letter demon name stay whole while the words give way; a context that leaves no room for a word letter is shown alone, with its counter (got '{cut.Text(0)}', '{counted.Text(0)}', '{name.Text(0)}').");
    }

    // Every other line HEADER · NAME: words keeps its header to ': ' and cuts only the words, at its own cap: a row 42 letters, the side row
    // and a fault or belt line 46 (45 with the single-glyph ellipsis).
    private static void OtherLinesCut(Action<bool, string> check)
    {
        VisorContractCardModel fault = Card(fault: PowerFault);
        VisorContractCardModel dots = Card(fault: PowerFault, ellipsis: false);
        bool plain = fault.Text(VisorContractCardModel.FaultLine) == "FAILURE \u00b7 SHIP POWER: Reset the panel and wa\u2026"
            && dots.Text(VisorContractCardModel.FaultLine) == "FAILURE \u00b7 SHIP POWER: Reset the panel and w..."
            && Card(fault: Letters).Text(VisorContractCardModel.FaultLine) == Letters.Substring(0, 44) + "\u2026"
            && Card(fault: Letters + ": go").Text(VisorContractCardModel.FaultLine) == Letters + ":"
            && Card(fault: Fault).Text(VisorContractCardModel.FaultLine) == Fault;
        VisorContractCardModel belt = Card(belt: Hunt);
        bool belts = belt.Text(VisorContractCardModel.BeltLine) == "BLACKSITE \u00b7 TEAM INBOUND 2/4   //   STRANGER\u2026"
            && Card(belt: Hunt, ellipsis: false).Text(VisorContractCardModel.BeltLine) == "BLACKSITE \u00b7 TEAM INBOUND 2/4   //   STRANGE..."
            && Card(belt: Belt).Text(VisorContractCardModel.BeltLine) == BeltShown;
        bool side = Card(side: Letters).Text(VisorContractCardModel.SideLine) == Letters.Substring(0, 44) + "\u2026"
            && Card(side: Side).Text(VisorContractCardModel.SideLine) == Side;
        VisorContractCardModel rows = Card(rows: new[] { Done(Letters), Open("Go") }, goal: "Go");
        bool row = rows.Text(0) == Letters.Substring(0, 41) + "\u2026" && Card(title: "CONTAINMENT BREACH").Title == "CONTAINMENT BREACH";
        check(plain && belts && side && row,
            $"VC-17: a long fault keeps 'FAILURE \u00b7 SHIP POWER: ' and cuts its words at 45 letters with the ellipsis, 46 with dots; without ': ' it is cut at its end; a header that takes the line stays whole; the belt line is cut at its end; the side row at 45; another row at 42; the title is never cut (plain {plain}, belts {belts}, side {side}, row {row}; got '{fault.Text(VisorContractCardModel.FaultLine)}', '{belt.Text(VisorContractCardModel.BeltLine)}').");
    }

    private static void TimerShownOrNot(Action<bool, string> check)
    {
        VisorContractCardModel running = Card(timer: "04:12");
        VisorContractCardModel unknown = Card(timer: "--:--");
        VisorContractCardModel none = Card(timer: null);
        VisorContractCardModel untitled = Card(title: null, timer: "04:12", fault: Fault);
        check(running.Timer == "04:12" && unknown.Timer == "--:--" && none.Timer == string.Empty && untitled.Timer == string.Empty,
            $"VC-18: the timer is the clock's text as Contracted formats it ('04:12', '--:--'), nothing with no clock, and nothing on a card with no title ('{running.Timer}', '{unknown.Timer}', '{none.Timer}', '{untitled.Timer}').");
    }

    // DATA RETRIEVAL is 14 letters, 'Locate the laptop' 17.
    private static void PrintTimeline(Action<bool, string> check)
    {
        VisorContractCardModel card = Card(title: "DATA RETRIEVAL", rows: new[] { Open("Locate the laptop") }, goal: "Locate the laptop", timer: "04:12");
        card.Intro();
        string got = string.Empty;
        bool all = true;

        VisorContractFrame f = card.At(0f);
        all &= Row(ref got, "0", f.LineShare == 0f && !f.EndTick && f.TitleChars == 0 && !f.TitleCaret && !f.Timer && f.Printed == 0
            && !f.LineCaret && !f.Settled && !card.MarkShown(0, f));

        f = card.At(0.15f);
        float caretX = TextLeft + 3 * 14.6256f + 2 * 2.711f + 5.423f;
        all &= Row(ref got, "0.15", Near(f.LineShare, 0.3333f, 0.001f) && !f.EndTick && f.TitleChars == 3 && f.TitleCaret
            && Near(f.TitleCaretX, caretX) && Near(f.TitleCaretY, Line(caretX) + 31.485f) && !f.Timer && !f.LineCaret);

        f = card.At(0.45f);
        all &= Row(ref got, "0.45", f.LineShare == 1f && f.EndTick && f.TitleChars == 11 && f.TitleCaret);

        f = card.At(0.6f);
        all &= Row(ref got, "0.60", f.TitleChars == 14 && !f.TitleCaret && !f.Timer);

        f = card.At(0.9f);
        all &= Row(ref got, "0.90", f.Timer && f.Printed == 0 && !f.LineCaret && !f.Settled);

        f = card.At(1.05f);
        all &= Row(ref got, "1.05", f.Printed == 0 && f.LineCaret && Near(f.LineCaretX, TextLeft + 4.338f) && Near(f.LineCaretY, Line(TextLeft) + 59f)
            && !card.MarkShown(0, f));

        f = card.At(1.2f);
        float end = TextLeft + 4 * 11.84f;
        all &= Row(ref got, "1.20", f.Printed == 4 && card.CharsOf(0, f.Printed) == 4 && f.LineCaret && Near(f.LineCaretX, end + 4.338f)
            && Near(f.LineCaretY, Line(end) + 59f) && card.MarkShown(0, f));

        f = card.At(1.65f);
        end = TextLeft + 17 * 11.84f;
        all &= Row(ref got, "1.65", f.Printed == 17 && f.LineCaret && Near(f.LineCaretX, end + 4.338f) && !f.Settled);

        f = card.At(1.7f);
        all &= Row(ref got, "1.70", f.Settled && f.LineShare == 1f && f.EndTick && f.TitleChars == 14 && f.Printed == 17 && f.Timer
            && !f.TitleCaret && !f.LineCaret && card.MarkShown(0, f));

        check(all,
            $"VC-19: the print runs 0 s: nothing; 0.15 s: a third of the line, 3 title letters and the caret after them; 0.45: the line whole with its end tick; 0.60: the title whole, no caret; 0.90: timer; 1.05: the line caret at the row's start, no box yet; 1.20: 4 letters, the box and the caret 4.338 after them; 1.65: all 17, the caret still there; 1.70: settled, no carets (failed:{got}).");
    }

    // The rows, the side row, the fault line and the belt line print in that order on one budget.
    private static void LinesPrintInOrder(Action<bool, string> check)
    {
        VisorContractCardModel card = Card(rows: new[] { Open(BusiestGoal) }, goal: BusiestGoal, side: Side, fault: Fault, belt: Belt);
        int total = 0;
        for (int i = 0; i < VisorContractCardModel.Lines; i++)
            total += card.Text(i).Length;
        card.Intro();
        VisorContractFrame f = card.At(1.37f); // 0.5333 * 160 = 85.33 -> 85: the row (24), the side row (45) and 16 fault letters
        int fault = VisorContractCardModel.FaultLine, belt = VisorContractCardModel.BeltLine, side = VisorContractCardModel.SideLine;
        card.LineAnchor(fault, out _, out float faultY);
        float end = TextLeft + 16 * 10.9688f;
        bool order = total == 160 && f.Printed == 85 && card.CharsOf(0, f.Printed) == 24 && card.CharsOf(side, f.Printed) == 45
            && card.CharsOf(fault, f.Printed) == 16 && card.CharsOf(belt, f.Printed) == 0 && card.MarkShown(side, f) && card.MarkShown(fault, f)
            && !card.MarkShown(belt, f) && f.LineCaret && Near(f.LineCaretX, end + 4.338f) && Near(f.LineCaretY, Line(end) + faultY - Line(TextLeft));
        VisorContractFrame rest = card.At(1.7f);
        bool settled = rest.Settled && card.CharsOf(belt, rest.Printed) == 46 && card.MarkShown(belt, rest) && !rest.LineCaret;
        check(order && settled,
            $"VC-20: a row, the side row, the fault line and the belt line (160 letters) print on one budget in line order: at 1.37 s the row and the side row whole and 16 fault letters, the fault line's branch shown and the belt's not, the caret on the fault line; whole at 1.70 s (order {order}, settled {settled}; total {total}, printed {f.Printed}).");
    }

    private static void ChangeFlags(Action<bool, string> check)
    {
        HudCheckRow[] first = { Open("Locate the laptop"), Open("Recover the survey database") };
        HudCheckRow[] second = { Done("Locate the laptop"), Open("Recover the survey database") };
        VisorContractFields row0 = VisorContractCardModel.LineField(0), row1 = VisorContractCardModel.LineField(1);
        VisorContractFields faultField = VisorContractCardModel.LineField(VisorContractCardModel.FaultLine);
        VisorContractFields sideField = VisorContractCardModel.LineField(VisorContractCardModel.SideLine);
        VisorContractCardModel card = Card(rows: first, goal: "Locate the laptop", timer: "04:12", fault: Fault);
        bool tick = Put(card, rows: first, goal: "Locate the laptop", timer: "04:11", fault: Fault) == VisorContractFields.Timer && card.Timer == "04:11";
        bool same = Put(card, rows: first, goal: "Locate the laptop", timer: "04:11", fault: Fault) == VisorContractFields.None;
        bool advance = Put(card, rows: second, goal: "Recover the survey database", timer: "04:11", fault: Fault) == (row0 | row1)
            && card.Mark(0) == VisorContractMark.Done && card.Mark(1) == VisorContractMark.Current;
        bool cleared = Put(card, rows: second, goal: "Recover the survey database", timer: "04:11") == faultField
            && card.Text(VisorContractCardModel.FaultLine) == string.Empty;
        bool side = Put(card, rows: second, goal: "Recover the survey database", timer: "04:11", side: Side) == sideField;
        bool title = Put(card, title: "DATA AUDIT", rows: second, goal: "Recover the survey database", timer: "04:11", side: Side) == VisorContractFields.Title;
        bool clock = Put(card, title: "DATA AUDIT", rows: second, goal: "Recover the survey database", side: Side) == VisorContractFields.Timer
            && card.Timer == string.Empty;
        check(tick && same && advance && cleared && side && title && clock,
            $"VC-21: Set reports what changed in what is displayed: a clock tick only the timer ({tick}), an identical Set nothing ({same}), an advance the two rows whose marks moved ({advance}), a cleared fault only the fault line ({cleared}), a side row arriving below the rows only the side row ({side}), a new title only the title ({title}), a stopped clock only the timer ({clock}).");
    }

    // A clock tick rebuilds no line: every displayed text stays the very string the last Set built.
    private static void ClockTickKeepsTheDisplayedLines(Action<bool, string> check)
    {
        VisorContractCardModel card = Card(rows: new[] { Done(Letters), Open(Long) }, goal: Long, context: "SERIAL \u00b7 AB12", timer: "04:59",
            fault: PowerFault, belt: Hunt);
        string[] before = new string[VisorContractCardModel.Lines];
        for (int i = 0; i < before.Length; i++)
            before[i] = card.Text(i);
        VisorContractFields tick = Put(card, rows: new[] { Done(Letters), Open(Long) }, goal: Long, context: "SERIAL \u00b7 AB12", timer: "04:58",
            fault: PowerFault, belt: new string(Hunt.ToCharArray()));
        bool kept = tick == VisorContractFields.Timer;
        for (int i = 0; i < before.Length; i++)
            kept &= ReferenceEquals(card.Text(i), before[i]);
        check(kept,
            $"VC-22: a clock tick, with the same rows in new arrays and the same belt text in a new string, reports the timer alone and keeps every displayed line as the same string ({tick}).");
    }

    private static void IntroPrintsAndSetNeverRestarts(Action<bool, string> check)
    {
        HudCheckRow[] rows = { Open("Locate the laptop") };
        VisorContractCardModel card = Card(title: "DATA RETRIEVAL", rows: rows, goal: "Locate the laptop");
        card.Intro();
        bool printing = card.Phase == VisorContractPhase.Printing && card.At(0f).TitleChars == 0 && card.At(0.15f).TitleChars == 3;

        Put(card, title: "DATA RETRIEVAL", rows: new[] { Open("Cut the wires") }, goal: "Cut the wires", timer: "04:11");
        bool inPlace = card.Phase == VisorContractPhase.Printing && card.At(0.15f).TitleChars == 3 && card.At(1.65f).Printed == 13
            && card.Text(0) == "Cut the wires" && !card.At(0.15f).Settled;

        card.Settle();
        VisorContractFrame rest = card.At(0f);
        bool settled = card.Phase == VisorContractPhase.Rest && rest.Settled && rest.LineShare == 1f && rest.EndTick && rest.TitleChars == 14
            && rest.Printed == 13 && rest.Timer && !rest.TitleCaret && !rest.LineCaret && card.MarkShown(0, rest);

        bool afterwards = Put(card, title: "DATA RETRIEVAL", rows: rows, goal: "Locate the laptop", timer: "04:10")
                == (VisorContractCardModel.LineField(0) | VisorContractFields.Timer)
            && card.Phase == VisorContractPhase.Rest && card.At(0f).Printed == 17;

        card.Intro();
        bool again = card.Phase == VisorContractPhase.Printing && card.At(0.15f).TitleChars == 3 && !card.MarkShown(0, card.At(0.15f));

        var empty = new VisorContractCardModel();
        empty.SetAdvance(Advance);
        empty.Intro();
        bool dataLater = Put(empty, title: "DATA RETRIEVAL", rows: rows, goal: "Locate the laptop") != VisorContractFields.None
            && empty.Phase == VisorContractPhase.Printing && empty.At(0.15f).TitleChars == 3;

        check(printing && inPlace && settled && afterwards && again && dataLater,
            $"VC-23: Intro prints from zero (3 title letters at 0.15 s) and keeps the clock for data that arrives later; a Set during the print swaps the text in place and the print goes on, and one after it changes the card whole without a print; Settle leaves the whole card with its box and no caret; only the next Intro prints again (printing {printing}, inPlace {inPlace}, settled {settled}, afterwards {afterwards}, again {again}, dataLater {dataLater}).");
    }

    // The Hide cue does nothing to the model: a card holds until its state is empty. Content on an empty card is whole at once.
    private static void ContentOnAnEmptyCardIsWholeAndTheEmptyStateClears(Action<bool, string> check)
    {
        HudCheckRow[] rows = { Open("Locate the laptop") };
        var card = new VisorContractCardModel();
        card.SetAdvance(Advance);
        bool fresh = card.Phase == VisorContractPhase.Empty && card.At(1f).LineShare == 0f && !card.At(1f).Settled;

        Put(card, rows: rows, goal: "Locate the laptop", fault: Fault);
        VisorContractFrame f = card.At(0f);
        bool late = card.Phase == VisorContractPhase.Rest && f.Settled && f.LineShare == 1f && f.TitleChars == 14 && f.Printed == 17 + 45
            && !f.TitleCaret && !f.LineCaret;
        bool holds = Put(card, rows: rows, goal: "Locate the laptop", fault: Fault) == VisorContractFields.None && card.Phase == VisorContractPhase.Rest;

        VisorContractFields cleared = Put(card, title: null, rows: rows, goal: "Locate the laptop");
        bool empty = cleared == (VisorContractFields.Title | VisorContractCardModel.LineField(0)
                | VisorContractCardModel.LineField(VisorContractCardModel.FaultLine))
            && card.Title == string.Empty && card.Text(0) == string.Empty && card.Mark(0) == VisorContractMark.None
            && card.Text(VisorContractCardModel.FaultLine) == string.Empty && card.Phase == VisorContractPhase.Empty && card.At(0.5f).LineShare == 0f;
        bool again = Put(card, title: null, rows: rows, goal: "Locate the laptop") == VisorContractFields.None;

        VisorContractCardModel printing = Card(rows: rows, goal: "Locate the laptop", fault: Fault);
        printing.Intro();
        Put(printing, title: null);
        bool printEnds = printing.Phase == VisorContractPhase.Empty && printing.Text(VisorContractCardModel.FaultLine) == string.Empty;

        check(fresh && late && holds && empty && again && printEnds,
            $"VC-24: content set on an empty card shows whole at once, with no print; the same content again changes nothing; a card with no title and no side, fault or belt line clears every field, reports the changed ones and empties, also during a print; rows without a title are no content (fresh {fresh}, late {late}, holds {holds}, empty {empty}, again {again}, printEnds {printEnds}).");
    }

    private static void BindShowsWholeWithoutPrint(Action<bool, string> check)
    {
        var fresh = new VisorContractCardModel();
        fresh.SetAdvance(Advance);
        fresh.Bind();
        bool none = fresh.Phase == VisorContractPhase.Empty && !fresh.At(0f).Settled;

        VisorContractCardModel card = Card(rows: Most, goal: MostGoal, timer: "04:12");
        card.Bind();
        VisorContractFrame f = card.At(0f);
        bool whole = card.Phase == VisorContractPhase.Rest && f.Settled && f.LineShare == 1f && f.TitleChars == 14 && f.Timer
            && card.MarkShown(0, f) && card.MarkShown(1, f) && !f.TitleCaret && !f.LineCaret;

        VisorContractCardModel printing = Card(rows: Most, goal: MostGoal);
        printing.Intro();
        printing.Bind();
        bool mid = printing.Phase == VisorContractPhase.Rest && printing.At(0.15f).Settled;

        VisorContractCardModel sections = Card(title: null, fault: Fault);
        sections.Intro();
        sections.Bind();
        check(none && whole && mid && sections.Phase == VisorContractPhase.Rest,
            $"VC-25: Bind shows a card that has content whole at once, its boxes shown, with no print and no caret, whatever it was doing; with none it stays empty (none {none}, whole {whole}, mid {mid}, sections {sections.Phase}).");
    }

    // A card with no title (sections only): the line, its ticks, the side row, the fault line and the belt line from 58.907; no rows, no timer.
    private static void CardWithNoTitleShowsItsLines(Action<bool, string> check)
    {
        VisorContractCardModel card = Card(title: null, rows: Most, goal: MostGoal, timer: "04:12", side: Side, fault: Fault, belt: Belt);
        VisorContractFrame rest = card.At(0f);
        card.LineAnchor(VisorContractCardModel.SideLine, out float x, out float y);
        bool shown = card.Phase == VisorContractPhase.Rest && card.Title == string.Empty && card.Timer == string.Empty && card.Text(0) == string.Empty
            && card.Mark(0) == VisorContractMark.None && card.Text(VisorContractCardModel.SideLine) == Side && Near(x, TextLeft)
            && Near(y, Line(TextLeft) + 58.907f) && rest.LineShare == 1f && rest.EndTick && rest.TitleChars == 0 && rest.Settled;

        VisorContractCardModel fault = Card(title: null, fault: Fault);
        fault.Intro();
        VisorContractFrame f = fault.At(1.3f); // 0.25 / 0.6 * 45 = 18.75 -> 19
        float end = TextLeft + 19 * 10.9688f;
        bool prints = f.Printed == 19 && f.LineCaret && Near(f.LineCaretX, end + 4.338f) && Near(f.LineCaretY, Line(end) + 58.907f) && !fault.At(0.15f).TitleCaret;
        check(shown && prints && Card(title: null, rows: Most, goal: MostGoal).Phase == VisorContractPhase.Empty,
            $"VC-26: a card with no title shows the line, its side, fault and belt lines from 58.907 below the line, no rows and no timer; it prints its lines with the caret there; rows alone are empty (shown {shown}, prints {prints}).");
    }

    // At the measured advance 0.86: the longest title against a running clock.
    private static void TitleAndTimerDoNotOverlap(Action<bool, string> check)
    {
        VisorContractCardModel card = Card(title: "CONTAINMENT BREACH", rows: new[] { Open("Survive wave 2") }, goal: "Survive wave 2", timer: "04:12",
            advance: 0.86f);
        float titleRight = TextLeft + card.Width(card.Title.Length, 18.282f, 2.711f);
        float timerLeft = 2594.252f - card.Width(card.Timer.Length, 27.422f, 0f);
        check(Near(titleRight, 2418.736f, 0.01f) && Near(timerLeft, 2476.337f, 0.01f) && timerLeft - titleRight > 50f,
            $"VC-27: at advance 0.86 CONTAINMENT BREACH ends at x 2418.74 and its clock starts at 2476.34 (gap 57.60): the title, moved 16 px right, still clears the timer (got {titleRight:0.###}, {timerLeft:0.###}).");
    }

    private static void CoverHoldsTheBusiestCard(Action<bool, string> check)
    {
        // The lowest a line sits: the fourth line of a card with three rows. A card that wants more lines than the cap sits higher.
        VisorContractCardModel card = Card(rows: Busiest, goal: BusiestGoal, belt: Belt);
        card.LineAnchor(VisorContractCardModel.BeltLine, out _, out float lowest);
        Card(rows: Busiest, goal: BusiestGoal, side: Side, fault: Fault, belt: Belt).LineAnchor(VisorContractCardModel.BeltLine, out _, out float crowded);
        card.BoxOrigin(0, out float boxX, out _);
        float shift = VisorFrameLayout.TopLineShift;
        float left = VisorContractCardTable.CoverLeft, top = VisorContractCardTable.CoverTop, bottom = VisorContractCardTable.CoverBottom;
        check(Near(left, 2056.324f) && Near(top, 39.3f + shift) && Near(VisorContractCardTable.CoverRight, 2606.3f) && Near(bottom, 254f + shift)
            && left <= boxX - 12f + 0.001f && top <= Line(2594.252f) - 14.5f && Near(lowest, Line(TextLeft) + 122f) && crowded <= lowest
            && bottom >= lowest + 13.711f * 0.3f + 14.5f,
            $"VC-28: the light's box is x 2056.324 to 2606.3 and contract.fbx's y 39.3 to 254 moved with the line ({shift}): it holds a box's 12 px halo left of the spine, the line's ends with their halo and the lowest line (the fourth, under three rows, 122 below the line) with its descenders and 14.5 px halo; a card wanting six lines sits no lower (got x {left:0.###}, y {top:0.##} to {bottom:0.##}, lowest baseline {lowest:0.###}, six wanted {crowded:0.###}).");
    }

    // An Exorcism card as Contracted publishes it, read as the renderer reads it: the step 'Place the ritual items' 1 of 3 with the status
    // DEMON · ZEHOLIKA as its context and the fault row as Contracted composes it; then the first step with a 20-letter demon name.
    private static void ExorcismCardFromContractedsComposers(Action<bool, string> check)
    {
        var objectives = new List<MoonContractObjective>
        {
            new MoonContractObjective("Locate the pentagram", 1, 1, key: "exorcism.locate"),
            new MoonContractObjective("Place the ritual items", 1, 3, key: "exorcism.place"),
            new MoonContractObjective("DEMON \u00b7 ZEHOLIKA", 0, 1, false, MoonContractObjectiveKind.Status, key: "exorcism.demon"),
        };
        string fault = ContractHudCardRows.Fault("Ship power", new HudCheckRow("Reset the panel", HudCheckState.Open));
        HudContractCardState state = Published(MoonContractType.LguExorcism, "EXORCISM", objectives, fault);
        VisorContractCardModel card = ReadInto(state);
        int current = FirstOpen(state.Objectives);
        bool exorcism = card.Title == "EXORCISM" && state.Goal == "Place the ritual items" && state.GoalContext == "DEMON \u00b7 ZEHOLIKA" && current >= 0
            && card.Text(current) == "Place the ritual i\u2026 1/3 \u00b7 DEMON \u00b7 ZEHOLIKA" && card.Mark(current) == VisorContractMark.Current
            && card.Timer == string.Empty && card.Text(VisorContractCardModel.FaultLine) == fault && RowsMatch(card, state);

        var locate = new List<MoonContractObjective>
        {
            new MoonContractObjective("Locate the pentagram", 0, 1, key: "exorcism.locate"),
            new MoonContractObjective("DEMON \u00b7 ZEHOLIKATHEUNNAMABLE", 0, 1, false, MoonContractObjectiveKind.Status, key: "exorcism.demon"),
        };
        HudContractCardState first = Published(MoonContractType.LguExorcism, "EXORCISM", locate, null);
        VisorContractCardModel longName = ReadInto(first);
        int step = FirstOpen(first.Objectives);
        bool name = step >= 0 && longName.Text(step) == "Locate the\u2026 \u00b7 DEMON \u00b7 ZEHOLIKATHEUNNAMABLE";
        check(exorcism && name,
            $"VC-29: an Exorcism card from Contracted's composers reads 'EXORCISM', its current row 'Place the ritual i\u2026 1/3 \u00b7 DEMON \u00b7 ZEHOLIKA' (the row's 42 letters keep the counter and the name whole), every other staged row its own text and state, no timer and its fault line; the first step with a 20-letter name keeps the name whole and cuts only 'Locate the\u2026' (got '{card.Title}' / row {current} '{(current >= 0 ? card.Text(current) : string.Empty)}' / '{(step >= 0 ? longName.Text(step) : string.Empty)}').");
    }

    // A failed row is Contracted's own: a detonated Defusal (S10-CS14) and a lost drive (S10-CS21) stage one, a running Defusal none.
    private static void FailedRowsFromContractedsComposers(Action<bool, string> check)
    {
        HudContractCardState detonated = Staged(MoonContractType.LguDefusal, LguContractObjectiveLines.Defusal(true, "AB12",
            LguContractObjectiveLines.DetonationText(true, false, 0f), false, 1, 3, true));
        HudContractCardState running = Staged(MoonContractType.LguDefusal, LguContractObjectiveLines.Defusal(true, "AB12",
            LguContractObjectiveLines.DetonationText(false, false, 299.5f), false, 0, 3, false));
        HudContractCardState drive = Staged(MoonContractType.ShadowRaid, new List<MoonContractObjective>
        {
            new MoonContractObjective("DRIVE LOST", 0, 1, true, MoonContractObjectiveKind.Status, key: "shadow.blacksite", lost: true),
            new MoonContractObjective("Recover the hard drive", 0, 1, true, key: "shadow.drive"),
        });
        VisorContractCardModel detonatedCard = ReadInto(detonated), runningCard = ReadInto(running), driveCard = ReadInto(drive);
        bool rows = RowsMatch(detonatedCard, detonated) && RowsMatch(runningCard, running) && RowsMatch(driveCard, drive);
        bool failed = AnyMark(detonatedCard, VisorContractMark.Failed) && AnyMark(driveCard, VisorContractMark.Failed)
            && !AnyMark(runningCard, VisorContractMark.Failed);
        check(rows && failed,
            $"VC-30: a detonated Defusal and a lost drive draw their failed row with the failed box and the warning ink; a running Defusal draws none; every staged row keeps its own state's look (rows {rows}, failed {failed}).");
    }

    // Contracted publishes no belt when its strip hides; a fading hide drops the belt alone (PublishBeltHidden).
    private static void NoBeltClearsTheLine(Action<bool, string> check)
    {
        int beltLine = VisorContractCardModel.BeltLine;
        VisorContractCardModel card = Card(fault: Fault, belt: Belt);
        bool line = Put(card, fault: Fault) == VisorContractCardModel.LineField(beltLine) && card.Text(beltLine) == string.Empty
            && card.Mark(beltLine) == VisorContractMark.None && card.Phase == VisorContractPhase.Rest;

        VisorContractCardModel only = Card(title: null, belt: Belt);
        bool empty = Put(only, title: null) == VisorContractCardModel.LineField(beltLine) && only.Phase == VisorContractPhase.Empty;

        var source = new ContractHudCardSource();
        source.Publish(MoonContractType.LguExorcism, "EXORCISM", true, new HudCheckRow(Side, HudCheckState.Open), null, null, Belt, true);
        var fading = new VisorContractCardModel();
        fading.SetAdvance(Advance);
        Read(fading, source.Current);
        bool drawn = fading.Text(beltLine) == BeltShown && fading.Text(VisorContractCardModel.SideLine) == Side;
        source.PublishBeltHidden();
        bool dropped = drawn && Read(fading, source.Current) == VisorContractCardModel.LineField(beltLine) && fading.Text(beltLine) == string.Empty
            && fading.Title == "EXORCISM" && fading.Text(VisorContractCardModel.SideLine) == Side;
        check(line && empty && dropped,
            $"VC-31: a card state with no belt clears the belt line alone and the card holds; a card whose only content was the belt empties; Contracted's fading hide drops the belt line and keeps the title and side row (line {line}, empty {empty}, dropped {dropped}).");
    }

    // A card with no title but a belt (an escalation over a sections-only card): the line, its ticks and the belt line on its branch.
    private static void BeltAloneIsContent(Action<bool, string> check)
    {
        int beltLine = VisorContractCardModel.BeltLine;
        VisorContractCardModel card = Card(title: null, rows: Most, goal: MostGoal, timer: "04:12", belt: Belt);
        card.LineAnchor(beltLine, out float x, out float y);
        bool shown = card.Text(beltLine) == BeltShown && card.Mark(beltLine) == VisorContractMark.Branch && card.Phase == VisorContractPhase.Rest
            && Near(x, TextLeft) && Near(y, Line(TextLeft) + 58.907f) && card.At(0f).Printed == 46;

        card.Intro();
        VisorContractFrame f = card.At(1.35f); // 0.5 * 46 = 23
        float end = TextLeft + 23 * 10.9688f;
        bool prints = f.Printed == 23 && card.MarkShown(beltLine, f) && !card.MarkShown(beltLine, card.At(1.05f)) && Near(f.LineCaretX, end + 4.338f)
            && Near(f.LineCaretY, Line(end) + 58.907f);
        card.Bind();
        check(shown && prints && card.Phase == VisorContractPhase.Rest,
            $"VC-32: a belt with no title is content: the line, its ticks and the belt line on its branch at 58.907 below the line; the branch shows with its first letter and the caret follows it; Bind shows it whole (shown {shown}, prints {prints}).");
    }

    // The card's line and the compass baseline are one line: the card's line, run on to the strip's right end, meets the baseline there.
    private static void LineMeetsTheCompassLine(Action<bool, string> check)
    {
        float x = VisorFrameLayout.StripRight;
        float line = Line(x);
        float compass = VisorFrameLayout.CompassBaseY(x);
        check(Near(line, compass, 1.5f),
            $"VC-33: the card's line run on to the compass strip's right end x {x} meets the compass baseline within 1.5 px; got line y {line:0.##}, compass y {compass:0.##}, gap {compass - line:0.##}.");
    }

    // The cap: at most MaxLines lines under the title. The side, fault and belt lines and the current row always show; the other rows
    // give way, done rows first (oldest first), then upcoming rows (latest first), then failed rows (oldest first).
    private static void FiveLinesWanted(Action<bool, string> check)
    {
        string got = string.Empty;
        VisorContractCardModel most = Card(rows: Most, goal: MostGoal, done: 1, total: 3, side: Side, fault: Fault, belt: Belt);
        VisorContractCardModel upcoming = Card(rows: new[] { Open("Locate the laptop"), Open("Recover the survey database") }, goal: "Locate the laptop",
            side: Side, fault: Fault, belt: Belt);
        VisorContractCardModel failed = Card(rows: new[] { Failed("Return the cart"), Open("Magnetize the cart"), Done("Locate the payload cart") },
            goal: "Magnetize the cart", side: Side, fault: Fault);
        bool all = State(ref got, "most", most, ("Reset the breaker boxes 1/3", VisorContractMark.Current)) && Shown(most) == VisorContractCardTable.MaxLines;
        all &= State(ref got, "upcoming", upcoming, ("Locate the laptop", VisorContractMark.Current)) && Shown(upcoming) == VisorContractCardTable.MaxLines;
        all &= State(ref got, "failed kept", failed, ("Return the cart", VisorContractMark.Failed), ("Magnetize the cart", VisorContractMark.Current))
            && Shown(failed) == VisorContractCardTable.MaxLines;
        check(all && VisorContractCardTable.MaxLines == 4,
            $"VC-34: a card wanting five lines shows the cap's four: sheet 6's most state drops its done row, a step with an upcoming row and the side, fault and belt lines drops the upcoming row, and a failed, a current and a done row with the side and fault lines drop the done row and keep the failed one above the current one (cap {VisorContractCardTable.MaxLines};{got}).");
    }

    private static void SixLinesWanted(Action<bool, string> check)
    {
        string got = string.Empty;
        VisorContractCardModel busiest = Card(rows: Busiest, goal: BusiestGoal, side: Side, fault: Fault, belt: Belt);
        VisorContractCardModel both = Card(rows: new[] { Done("Locate the payload cart"), Open("Return the cart"), Open("Magnetize the cart") },
            goal: "Return the cart", side: Side, fault: Fault, belt: Belt);
        VisorContractCardModel failed = Card(rows: new[] { Failed("Return the cart"), Failed("Defuse the bomb"), Open("Magnetize the cart") },
            goal: "Magnetize the cart", side: Side, fault: Fault, belt: Belt);
        bool all = State(ref got, "busiest", busiest, ("Restore the main breaker", VisorContractMark.Current)) && Shown(busiest) == VisorContractCardTable.MaxLines;
        all &= State(ref got, "done and upcoming", both, ("Return the cart", VisorContractMark.Current)) && Shown(both) == VisorContractCardTable.MaxLines;
        all &= State(ref got, "failed", failed, ("Magnetize the cart", VisorContractMark.Current)) && Shown(failed) == VisorContractCardTable.MaxLines;
        all &= Row(ref got, "lines", busiest.Text(VisorContractCardModel.SideLine) == Side && busiest.Text(VisorContractCardModel.FaultLine) == Fault
            && busiest.Text(VisorContractCardModel.BeltLine) == BeltShown);
        check(all && VisorContractCardTable.MaxLines == 4,
            $"VC-35: a card wanting six lines shows the current row and the side, fault and belt lines: two done rows give way, a done row and then an upcoming one give way, and failed rows give way last (cap {VisorContractCardTable.MaxLines};{got}).");
    }

    // Contracted's Advance staging on a Blackout Audit: the completed Locate row, then the Blackout pair typed under it.
    private static void AdvanceStagingAlone(Action<bool, string> check)
    {
        string got = string.Empty;
        HudContractCardState alone = Advanced(false, null, null), side = Advanced(true, null, null);
        VisorContractCardModel aloneCard = ReadInto(alone), sideCard = ReadInto(side);
        bool all = Row(ref got, "staged", alone.Objectives.Count == 3);
        all &= State(ref got, "alone", aloneCard, ("Locate the breaker boxes 3/3", VisorContractMark.Done), ("Locate the breaker boxes 3/3", VisorContractMark.Done),
            ("Reset the breaker boxes 0/3", VisorContractMark.Current));
        all &= State(ref got, "with the side row", sideCard, ("Locate the breaker boxes 3/3", VisorContractMark.Done),
            ("Locate the breaker boxes 3/3", VisorContractMark.Done), ("Reset the breaker boxes 0/3", VisorContractMark.Current))
            && Row(ref got, "side", sideCard.Text(VisorContractCardModel.SideLine) == Side) && Shown(sideCard) == VisorContractCardTable.MaxLines;
        check(all,
            $"VC-36: Contracted's Advance staging (the completed row and the Blackout pair under it) shows its three rows whole alone and with the side row, four lines (failed:{got}).");
    }

    private static void AdvanceStagingWithLines(Action<bool, string> check)
    {
        string got = string.Empty;
        VisorContractCardModel sideFault = ReadInto(Advanced(true, Fault, null)), faultBelt = ReadInto(Advanced(false, Fault, Belt));
        VisorContractCardModel every = ReadInto(Advanced(true, Fault, Belt));
        bool all = State(ref got, "side and fault", sideFault, ("Locate the breaker boxes 3/3", VisorContractMark.Done), ("Reset the breaker boxes 0/3", VisorContractMark.Current))
            && Shown(sideFault) == VisorContractCardTable.MaxLines;
        all &= State(ref got, "fault and belt", faultBelt, ("Locate the breaker boxes 3/3", VisorContractMark.Done), ("Reset the breaker boxes 0/3", VisorContractMark.Current))
            && Shown(faultBelt) == VisorContractCardTable.MaxLines;
        all &= State(ref got, "side, fault and belt", every, ("Reset the breaker boxes 0/3", VisorContractMark.Current)) && Shown(every) == VisorContractCardTable.MaxLines
            && Row(ref got, "every line", every.Text(VisorContractCardModel.SideLine) == Side && every.Text(VisorContractCardModel.FaultLine) == Fault
                && every.Text(VisorContractCardModel.BeltLine) == BeltShown);
        check(all && VisorContractCardTable.MaxLines == 4,
            $"VC-37: the Advance staging with two of the side, fault and belt lines drops its oldest done row; with all three it drops both done rows and keeps the current one (cap {VisorContractCardTable.MaxLines};{got}).");
    }

    private static HudContractCardState Advanced(bool side, string fault, string belt)
    {
        var objectives = new List<MoonContractObjective>
        {
            new MoonContractObjective("Locate the breaker boxes", 3, 3, key: "blackout.locate"),
            new MoonContractObjective("Reset the breaker boxes", 0, 3, key: "blackout.breakers"),
        };
        var source = new ContractHudCardSource();
        source.Step = ContractHudCardRows.Advance(objectives[0], true, MoonContractType.BlackoutAudit, objectives, source.Rows);
        source.Publish(MoonContractType.BlackoutAudit, Title, side, side ? Open(Side) : default, fault, null, belt, false);
        return source.Current;
    }

    private static int Shown(VisorContractCardModel card)
    {
        int shown = 0;
        for (int i = 0; i < VisorContractCardModel.Lines; i++)
        {
            if (card.Mark(i) != VisorContractMark.None)
                shown++;
        }

        return shown;
    }

    // The card source's rows and step as ContractHUDManager's live beat stages them, then published.
    private static HudContractCardState Staged(MoonContractType kind, IReadOnlyList<MoonContractObjective> objectives) =>
        Published(kind, "DEFUSAL", objectives, null);

    private static HudContractCardState Published(MoonContractType kind, string title, IReadOnlyList<MoonContractObjective> objectives, string fault)
    {
        var source = new ContractHudCardSource();
        source.Step = ContractHudCardRows.Live(kind, objectives, source.Rows);
        source.Publish(kind, title, false, default, fault, null, null, false);
        return source.Current;
    }

    private static VisorContractCardModel ReadInto(HudContractCardState state)
    {
        var card = new VisorContractCardModel();
        card.SetAdvance(Advance);
        Read(card, state);
        return card;
    }

    // The card state the frame draws into the model, as the renderer reads it.
    private static VisorContractFields Read(VisorContractCardModel card, HudContractCardState state) =>
        card.Set(state.Title, state.Objectives, state.Goal, state.GoalContext, state.MarksDone, state.MarksTotal, state.Timer, state.HasSide,
            state.Side, state.Fault, state.BeltText, true);

    // Every staged row the card shows has its state's look; every row but the current one reads its own text.
    private static bool RowsMatch(VisorContractCardModel card, HudContractCardState state)
    {
        int current = FirstOpen(state.Objectives);
        int count = Math.Min(state.Objectives.Count, VisorContractCardTable.MaxRows);
        for (int i = 0; i < count; i++)
        {
            HudCheckRow row = state.Objectives[i];
            VisorContractMark mark = row.State == HudCheckState.Done ? VisorContractMark.Done
                : row.State == HudCheckState.Failed ? VisorContractMark.Failed
                : i == current ? VisorContractMark.Current : VisorContractMark.Upcoming;
            if (card.Mark(i) != mark || (i != current || string.IsNullOrEmpty(state.Goal)) && card.Text(i) != row.Text)
                return false;
        }

        for (int i = count; i < VisorContractCardTable.MaxRows; i++)
        {
            if (card.Mark(i) != VisorContractMark.None)
                return false;
        }

        return true;
    }

    private static int FirstOpen(IReadOnlyList<HudCheckRow> rows)
    {
        for (int i = 0; i < Math.Min(rows.Count, VisorContractCardTable.MaxRows); i++)
        {
            if (rows[i].State == HudCheckState.Open)
                return i;
        }

        return -1;
    }

    private static bool AnyMark(VisorContractCardModel card, VisorContractMark mark)
    {
        for (int i = 0; i < VisorContractCardModel.Lines; i++)
        {
            if (card.Mark(i) == mark)
                return true;
        }

        return false;
    }

    private static VisorContractFields Put(VisorContractCardModel card, string title = Title, HudCheckRow[] rows = null, string goal = null,
        string context = null, int done = 0, int total = 0, string timer = null, string side = null, HudCheckState sideState = HudCheckState.Open,
        string fault = null, string belt = null, bool ellipsis = true) =>
        card.Set(title, rows, goal, context, done, total, timer, side != null, new HudCheckRow(side, sideState), fault, belt, ellipsis);

    private static VisorContractCardModel Card(string title = Title, HudCheckRow[] rows = null, string goal = null, string context = null,
        int done = 0, int total = 0, string timer = null, string side = null, HudCheckState sideState = HudCheckState.Open, string fault = null,
        string belt = null, bool ellipsis = true, float advance = Advance)
    {
        var card = new VisorContractCardModel();
        card.SetAdvance(advance);
        Put(card, title, rows, goal, context, done, total, timer, side, sideState, fault, belt, ellipsis);
        return card;
    }

    private static HudCheckRow Open(string text) => new HudCheckRow(text, HudCheckState.Open);

    private static HudCheckRow Done(string text) => new HudCheckRow(text, HudCheckState.Done);

    private static HudCheckRow Failed(string text) => new HudCheckRow(text, HudCheckState.Failed);

    // "DEMON · " and the name's letters: a context of exactly the given length.
    private static string Context(int length) => "DEMON \u00b7 " + new string('N', length - 8);

    private static bool SameInk(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

    // The line's y at x, the model's (VC-9 pins it).
    private static float Line(float x) => VisorContractCardModel.LineY(x);

    private static bool Near(float a, float b, float tolerance = 0.01f) => Math.Abs(a - b) <= tolerance;

    private static bool Row(ref string failed, string at, bool ok)
    {
        if (!ok)
            failed += " " + at;
        return ok;
    }
}
