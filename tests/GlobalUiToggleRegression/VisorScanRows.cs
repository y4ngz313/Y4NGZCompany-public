using System;
using System.Globalization;
using UnityEngine;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The scan under the Immersive frame: each kind's marker and label, the places a label takes, keeps and eases to, its
    /// clearance to the visor's ink and the picture's usable edge, its leader, a node behind the camera or outside the view,
    /// the ring and the reveal order, the fades, each node's HUD light box, the scan total's words and held entry on the
    /// pickup line, and the model's allocation-free steady scan. The rig feeds a model the frames the game would, Advance as
    /// the attachment's Present runs it and Place as its canvas callback does; times are seconds, places frame px on the
    /// 2560 x 1440 canvas, the screen 16:9 with its centre at (1280, 720).
    /// </summary>
    internal static class VisorScanRows
    {
        private const float Coarse = 1e-3f; // an alpha or a size
        private const float Fade = 0.01f; // an alpha read between two frames of the rig
        private const float Aspect = 16f / 9f;

        internal static void Run(Action<bool, string> assert)
        {
            Markers(assert);
            Labels(assert);
            SubLines(assert);
            SideOfALabel(assert);
            StepsOfLabels(assert);
            HoldOfALabel(assert);
            LeaderEnds(assert);
            StillScan(assert);
            EasedMoves(assert);
            InkClearance(assert);
            UsableEdge(assert);
            NoClearPlace(assert);
            LeadersRefused(assert);
            GlassInk(assert);
            HiddenLabelHoldsBack(assert);
            BehindTheCamera(assert);
            OutsideTheView(assert);
            BehindHidesAtOnce(assert);
            UnassignedNode(assert);
            RingOverTime(assert);
            RevealOrder(assert);
            FadeTimes(assert);
            TotalWords(assert);
            HeldEntry(assert);
            PickupOverHeld(assert);
            HeldReturns(assert);
            HoldDuringRelease(assert);
            ReleasedAtOnce(assert);
            NodeLights(assert);
            NoLightOffView(assert);
            SteadyScanAllocatesNothing(assert);
        }

        // ------------------------------------------------------------------------------------------------- the rig

        private static VisorScanModel Model(int slots)
        {
            var model = new VisorScanModel(slots);
            model.View(1280f, 720f, 1f, 1f, Aspect);
            return model;
        }

        // What the game feeds a slot in one frame: a node in front of the camera at (x, y).
        private static void Put(VisorScanModel model, int slot, int node, ScanLabelClass kind, bool twoLines, float x, float y, float nameWidth, float secondWidth)
        {
            model.Feed(slot, node, kind, twoLines);
            model.Widths(slot, nameWidth, secondWidth);
            model.Point(slot, 0.5f, 0.5f, 5f, x, y);
        }

        // One game frame: Advance as the attachment's Present runs it, Place as its canvas callback does at the final pose.
        private static void Frame(VisorScanModel model, float now)
        {
            model.Advance(now);
            model.Place(now);
        }

        // A general node's label alone, 100 px wide, at (x, y) in slot 0.
        private static void Lone(VisorScanModel model, float x, float y) => Put(model, 0, 1, ScanLabelClass.Location, false, x, y, 100f, 0f);

        private static bool Is(Color32 colour, byte r, byte g, byte b) => colour.r == r && colour.g == g && colour.b == b && colour.a == 255;

        private static bool Near(float a, float b, float tolerance) => Math.Abs(a - b) <= tolerance;

        private static string F(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------------------------------------- VS-M1..M3

        private static void Markers(Action<bool, string> assert)
        {
            VisorScanModel model = Model(3);
            Put(model, 0, 1, ScanLabelClass.Scrap, true, 1000f, 500f, 100f, 60f);
            Put(model, 1, 2, ScanLabelClass.Location, false, 1000f, 600f, 100f, 0f);
            Put(model, 2, 3, ScanLabelClass.Enemy, false, 1000f, 700f, 100f, 0f);
            model.Advance(0f);

            ScanLabelClass scrap = model.Kind(0);
            assert(VisorScanTable.PartName(scrap) == "scan-ring"
                && Near(VisorScanTable.PartLevel(scrap), 0.9f, Coarse) && VisorScanTable.PartDrop(scrap) == 0f,
                "VS-M1: a scrap node must draw the scan-ring part at level 0.9, centred on its point.");

            ScanLabelClass general = model.Kind(1);
            assert(VisorScanTable.PartName(general) == "scan-diamond"
                && Near(VisorScanTable.PartLevel(general), 0.9f, Coarse) && VisorScanTable.PartDrop(general) == 0f,
                "VS-M2: a general node must draw the scan-diamond part at level 0.9, centred on its point.");

            ScanLabelClass enemy = model.Kind(2);
            assert(VisorScanTable.PartName(enemy) == "warning-triangle"
                && Near(VisorScanTable.PartLevel(enemy), 1f, Coarse) && Near(VisorScanTable.PartDrop(enemy), 8.125f, Coarse),
                "VS-M3: an enemy node must draw the warning-triangle part at level 1, its origin 8.125 px under the node point.");
        }

        // ------------------------------------------------------------------------------------------------- VS-L1..L3

        private static void Labels(Action<bool, string> assert)
        {
            VisorScanModel model = Model(3);
            Put(model, 0, 1, ScanLabelClass.Scrap, true, 1000f, 500f, 100f, 60f);
            Put(model, 1, 2, ScanLabelClass.Enemy, false, 1000f, 600f, 80f, 0f);
            Put(model, 2, 3, ScanLabelClass.Location, false, 1000f, 700f, 80f, 0f);
            model.Advance(0f);

            VisorScanTable.TextBox(1, 100f, true, 0, out float left, out float top, out float right, out float bottom);
            VisorScanTable.LabelBox(1, 100f, true, 0, out float gl, out float gt, out float gr, out float gb);
            assert(model.TwoLines(0) && VisorScanTable.NameText("Gold bar") == "GOLD BAR" && VisorScanTable.ValueText(56) == "$56"
                && Near(VisorScanTable.NameBaseline(true, 0), -3f, Coarse) && Near(VisorScanTable.ValueBaselineAt(0), 17f, Coarse)
                && Near(VisorScanTable.NameBaseline(true, 2), -11f, Coarse) && Near(VisorScanTable.ValueBaselineAt(2), 9f, Coarse)
                && Near(VisorScanTable.NameLevel(true), 0.92f, Coarse) && Near(VisorScanTable.ValueLevel, 1f, Coarse)
                && Near(VisorScanTable.NameCap, 13f, Coarse) && Near(VisorScanTable.ValueCap, 16f, Coarse) && Near(VisorScanTable.NameSpacing, 1.5f, Coarse)
                && Is(VisorScanTable.NameColour(ScanLabelClass.Scrap), 190, 229, 251)
                && Near(left, 20f, Coarse) && Near(right, 120f, Coarse) && Near(top, -16f, Coarse) && Near(bottom, 17f, Coarse)
                && Near(gl, 16f, Coarse) && Near(gt, -20f, Coarse) && Near(gr, 124f, Coarse) && Near(gb, 21f, Coarse),
                "VS-L1: a scrap label must read the name in capitals over '$56', the name's baseline at -3 and the value's at +17 (box -16 to +17, 4 px more each side as the label box) about the marker, the name at level 0.92 cap 13 and the value at level 1 cap 16, in the frame's ink; got a box " 
                + F(top) + " to " + F(bottom) + " and a label box " + F(gl) + ", " + F(gt) + ", " + F(gr) + ", " + F(gb) + ".");

            VisorScanTable.TextBox(1, 80f, false, 0, out left, out top, out right, out bottom);
            assert(!model.TwoLines(1) && VisorScanTable.NameText("Hoarding bug") == "HOARDING BUG"
                && Near(VisorScanTable.NameBaseline(false, 0), 5f, Coarse) && Near(VisorScanTable.NameLevel(false), 1f, Coarse)
                && Is(VisorScanTable.NameColour(ScanLabelClass.Enemy), 255, 194, 26)
                && Near(left, 20f, Coarse) && Near(right, 100f, Coarse) && Near(top, -8f, Coarse) && Near(bottom, 5f, Coarse),
                "VS-L2: an enemy label must be its name alone in the warning colour #FFC21A at level 1, its baseline at +5 (box -8 to +5); got a box " + F(top) + " to " + F(bottom) + ".");

            VisorScanTable.TextBox(-1, 80f, false, 0, out left, out top, out right, out bottom);
            assert(!model.TwoLines(2) && VisorScanTable.NameText("Main entrance") == "MAIN ENTRANCE" && VisorScanTable.NameText(null) == string.Empty
                && Is(VisorScanTable.NameColour(ScanLabelClass.Location), 190, 229, 251) && Near(VisorScanTable.NameLevel(false), 1f, Coarse)
                && Near(VisorScanTable.NameBaseline(false, 0), 5f, Coarse)
                && Near(left, -100f, Coarse) && Near(right, -20f, Coarse),
                "VS-L3: a general label must be its name alone in the frame's ink at level 1, baseline +5, and on the left end 20 px left of the marker (right-aligned); got " + F(left) + " to " + F(right) + ".");
        }

        // ------------------------------------------------------------------------------------------------- VS-L8

        private static void SubLines(Action<bool, string> assert)
        {
            bool rule = VisorScanTable.TwoLines(ScanLabelClass.Enemy, "Hostile") && VisorScanTable.TwoLines(ScanLabelClass.Location, "Ship")
                && !VisorScanTable.TwoLines(ScanLabelClass.Enemy, "") && !VisorScanTable.TwoLines(ScanLabelClass.Location, null)
                && !VisorScanTable.TwoLines(ScanLabelClass.Location, " \t") && VisorScanTable.TwoLines(ScanLabelClass.Scrap, null)
                && VisorScanTable.SubText("Hostile") == "HOSTILE" && VisorScanTable.SubText(" ") == string.Empty && VisorScanTable.SubText(null) == string.Empty;
            bool style = Near(VisorScanTable.NameBaseline(true, 0), -3f, Coarse) && Near(VisorScanTable.ValueBaselineAt(0), 17f, Coarse)
                && Near(VisorScanTable.NameBaseline(false, 0), 5f, Coarse) && Near(VisorScanTable.NameLevel(false), 1f, Coarse)
                && Near(VisorScanTable.SubLevel, 0.92f, Coarse) && Near(VisorScanTable.NameCap, 13f, Coarse) && Near(VisorScanTable.NameSpacing, 1.5f, Coarse);
            assert(rule && style,
                "VS-L8 lines: an enemy's or a general node's sub text, in capitals, must stand under its name, the name at level 1 on baseline -3 and the sub line at cap 13, spacing 1.5, level 0.92 on baseline +17; an empty, blank or missing sub text leaves the name alone at +5, and a scrap label always has its value line (rule "
                + rule + ", style " + style + ").");

            VisorScanTable.TextBox(1, 120f, true, 0, out float left, out float top, out float right, out float bottom);
            VisorScanTable.LabelBox(1, 120f, true, 0, out float gl, out float gt, out float gr, out float gb);
            bool box = Near(left, 20f, Coarse) && Near(right, 140f, Coarse) && Near(top, -16f, Coarse) && Near(bottom, 17f, Coarse)
                && Near(gl, 16f, Coarse) && Near(gt, -20f, Coarse) && Near(gr, 144f, Coarse) && Near(gb, 21f, Coarse);

            // Ink past the name's end (80 px) but over the wider sub line (120 px), and ink 15 px under the name alone (a new
            // place needs 12) but 3 px under a second line.
            bool wide = MovedByInk(ScanLabelClass.Enemy, true, 1130f, 470f, 1140f, 530f);
            bool wideAlone = MovedByInk(ScanLabelClass.Enemy, false, 1130f, 470f, 1140f, 530f);
            bool low = MovedByInk(ScanLabelClass.Location, true, 1020f, 520f, 1030f, 530f);
            bool lowAlone = MovedByInk(ScanLabelClass.Location, false, 1020f, 520f, 1030f, 530f);
            assert(box && wide && !wideAlone && low && !lowAlone,
                "VS-L8 box: a name over a sub line must take the two-line box as a scrap label does (-16 to +17, as wide as the wider line, 4 px more each side), so ink over only the wider sub line or only the second line moves it and the same ink leaves a name alone in place (box "
                + box + ", wide " + wide + ", wide alone " + wideAlone + ", low " + low + ", low alone " + lowAlone + ").");
        }

        // Whether ink moves a new label at (1000, 500) off home: a name 80 px wide over a 120 px second line, or alone.
        private static bool MovedByInk(ScanLabelClass kind, bool twoLines, float left, float top, float right, float bottom)
        {
            VisorScanModel model = Model(1);
            model.AddInk(left, top, right, bottom);
            Put(model, 0, 1, kind, twoLines, 1000f, 500f, 80f, twoLines ? 120f : 0f);
            Frame(model, 0f);
            return model.Side(0) != 1 || model.Step(0) != 0;
        }

        // ------------------------------------------------------------------------------------------------- VS-L4

        private static void SideOfALabel(Action<bool, string> assert)
        {
            VisorScanModel model = Model(1);
            Lone(model, 1000f, 500f);
            Frame(model, 0f);
            bool home = model.Side(0) == 1 && model.Step(0) == 0 && model.Placed(0);
            int layout = model.Layout(0);

            // Ink over the right text (1020..1120 across, 492..505 down) and its next nine steps; the left text (880..980) is
            // clear, 140 px across the marker; step 10 is 40 px up.
            model.AddInk(1040f, 480f, 1090f, 520f);
            bool held = true;
            foreach (float now in new[] { 0.1f, 0.15f, 0.19f })
            {
                Lone(model, 1000f, 500f);
                Frame(model, now);
                held &= model.Side(0) == 1 && model.Step(0) == 0;
            }

            Lone(model, 1000f, 500f);
            Frame(model, 0.21f);
            bool nearest = model.Side(0) == 1 && model.Step(0) == 10 && model.Layout(0) == layout;
            assert(home && held && nearest,
                "VS-L4: a new label with its right text clear must stand at home (step 0 right); covered, it must keep its place for AwayHold (0.1 s: still home at 0.19 s) and then take the nearest clear place, step 10 on its own side (40 px) rather than the left (140 px across), with the layout number unchanged (home "
                + home + ", held " + held + ", nearest " + nearest + ", side " + model.Side(0) + ", step " + model.Step(0) + ").");
        }

        // ------------------------------------------------------------------------------------------------- VS-L5

        private static void StepsOfLabels(Action<bool, string> assert)
        {
            // Three alike labels on one point: home, then up the right side until each label box clears the one below (21 px
            // tall, steps of 4: step 6, then 12), nearer than the left side 140 px across.
            VisorScanModel three = Model(3);
            for (int i = 0; i < 3; i++)
                Put(three, i, i + 1, ScanLabelClass.Location, false, 1000f, 500f, 100f, 0f);
            Frame(three, 0f);
            bool order = three.Side(0) == 1 && three.Step(0) == 0 && three.Side(1) == 1 && three.Step(1) == 6 && three.Side(2) == 1 && three.Step(2) == 12;
            assert(order,
                "VS-L5 order: three overlapping nodes must take the nearest clear places to home in slot order, steps 0, 6 and 12 on the right; got "
                + three.Step(0) + "/" + three.Side(0) + ", " + three.Step(1) + "/" + three.Side(1) + " and " + three.Step(2) + "/" + three.Side(2) + ".");

            // A label box that only touches another label's is clear: the second right box starts where the first ends (1124).
            VisorScanModel touching = Model(2);
            Put(touching, 0, 1, ScanLabelClass.Location, false, 1000f, 500f, 100f, 0f);
            Put(touching, 1, 2, ScanLabelClass.Location, false, 1108f, 500f, 100f, 0f);
            Frame(touching, 0f);
            assert(touching.Side(1) == 1 && touching.Step(1) == 0,
                "VS-L5 touching: a label whose box only touches an earlier label's must keep step 0 right (strict overlap moves it); got step " + touching.Step(1) + ", side " + touching.Side(1) + ".");

            // Ink over both step-0 texts but clear of the leaders' columns: step 10 is the first whose text keeps 12 px above it.
            VisorScanModel inked = TwoSidedInk();
            assert(inked.Side(0) == 1 && inked.Step(0) == 10,
                "VS-L5 ink: ink over both sides' texts must push a new label up to the first step whose text keeps InkClear and InkSway (12 px) clear, 10 right; got step " + inked.Step(0) + ", side " + inked.Side(0) + ".");
        }

        // A new label at (500, 300) with ink over its right text (520..620) and its left text (380..480), 280..310 down,
        // neither within 12.8 px of a leader's column (512..516 right, 484..488 left).
        private static VisorScanModel TwoSidedInk()
        {
            VisorScanModel model = Model(1);
            model.AddInk(530f, 280f, 650f, 310f);
            model.AddInk(350f, 280f, 470f, 310f);
            Lone(model, 500f, 300f);
            Frame(model, 0f);
            return model;
        }

        // ------------------------------------------------------------------------------------------------- VS-L6

        private static void HoldOfALabel(Action<bool, string> assert)
        {
            VisorScanModel model = Model(1);
            Hold(model, 0f, 0f);
            bool home = model.Side(0) == 1 && model.Step(0) == 0;
            int layout = model.Layout(0);

            // Covered at 0.1 s: up to step 10 once AwayHold has passed.
            Hold(model, 0.1f, 1040f);
            Hold(model, 0.25f, 1040f);
            bool away = model.Side(0) == 1 && model.Step(0) == 10;

            // Ink 10 px right of the text: step 10 stays clear, the steps nearer home are short of the 16 px a return needs.
            bool stays = true;
            for (int i = 3; i <= 12; i++)
            {
                Hold(model, i * 0.1f, 1130f);
                stays &= model.Side(0) == 1 && model.Step(0) == 10;
            }

            // Freed at 1.3 s: no move before 0.35 s clear, then one step a frame back home.
            Hold(model, 1.3f, 0f);
            Hold(model, 1.5f, 0f);
            bool before = model.Step(0) == 10;
            Hold(model, 1.64f, 0f);
            bool justBefore = model.Step(0) == 10;
            Hold(model, 1.66f, 0f);
            bool oneStep = model.Step(0) == 9;
            for (int k = 1; k <= 9; k++)
            {
                Hold(model, 1.66f + k * 0.01f, 0f);
                oneStep &= model.Side(0) == 1 && model.Step(0) == 9 - k;
            }

            assert(home && away && stays && before && justBefore && oneStep,
                "VS-L6 hold: a covered label moves after AwayHold; places nearer home only 10 px clear (a return needs 16) must not be taken; a freed place must be taken only after 0.35 s clear (freed at 1.3 s: step 10 at 1.5 and 1.64 s), then one step a frame (9 at 1.66 s, 0 at 1.75 s) (home "
                + home + ", away " + away + ", stays " + stays + ", before " + before + ", just before " + justBefore + ", one step " + oneStep + ", step " + model.Step(0) + ").");

            // Only the positions and places change: the layout does not.
            bool steady = model.Layout(0) == layout;
            for (int i = 0; i < 10; i++)
            {
                model.ClearInk();
                Lone(model, 1000f + 3f * i, 500f);
                Frame(model, 2f + i * 0.05f);
                steady &= model.Layout(0) == layout;
            }

            assert(steady,
                "VS-L6 layout: moves to other places and frames in which only the node's point moves must leave the layout number alone; it was " + layout + " and is " + model.Layout(0) + ".");
        }

        // A frame of the label at (1000, 500) with ink 60 px wide from inkLeft over 480..520 down, none at 0.
        private static void Hold(VisorScanModel model, float now, float inkLeft)
        {
            model.ClearInk();
            if (inkLeft > 0f)
                model.AddInk(inkLeft, 480f, inkLeft + 60f, 520f);
            Lone(model, 1000f, 500f);
            Frame(model, now);
        }

        // ------------------------------------------------------------------------------------------------- VS-L7

        private static void LeaderEnds(Action<bool, string> assert)
        {
            VisorScanTable.Leader(1, false, 2, out float fx, out float fy, out float tx, out float ty);
            bool right = Near(fx, 13f, Coarse) && Near(fy, -6f, Coarse) && Near(tx, 15f, Coarse) && Near(ty, -9.5f, Coarse);
            VisorScanTable.Leader(-1, true, 3, out float lfx, out float lfy, out float ltx, out float lty);
            bool left = Near(lfx, -13f, Coarse) && Near(lfy, -6f, Coarse) && Near(ltx, -15f, Coarse) && Near(lty, -11.5f, Coarse);

            // A label the model stepped: its leader leaves the marker and ends at the text box's middle, 10 steps up.
            VisorScanModel inked = TwoSidedInk();
            VisorScanTable.Leader(inked.Side(0), inked.TwoLines(0), inked.Step(0), out float mfx, out float mfy, out float mtx, out float mty);
            bool stepped = VisorScanTable.HasLeader(inked.Step(0)) && Near(mfx, 13f, Coarse) && Near(mfy, -6f, Coarse) && Near(mtx, 15f, Coarse) && Near(mty, -41.5f, Coarse);

            // A label sliding between steps: the leader ends at the drawn text's middle, 2.5 steps up.
            VisorScanTable.Leader(1, false, 2.5f, out _, out _, out _, out float sty);
            bool sliding = Near(sty, -11.5f, Coarse) && VisorScanTable.HasLeader(0.5f);

            assert(right && left && stepped && sliding && !VisorScanTable.HasLeader(0) && VisorScanTable.HasLeader(1)
                && Near(VisorScanTable.LeaderWidth, 1.6f, Coarse) && Near(VisorScanTable.LeaderLevel, 0.5f, Coarse),
                "VS-L7: a stepped label's leader must run from (13, -6) to 5 px short of the text start on the right, from (-13, -6) to 5 px past the text end on the left, ending at the text box's vertical middle where the text is drawn (a fraction of a step while it slides), 1.6 wide at level 0.5; a label at step 0 has none (right "
                + right + ", left " + left + ", stepped " + stepped + ", sliding " + sliding + ", got " + F(tx) + ", " + F(ty) + " and " + F(ltx) + ", " + F(lty) + ").");
        }

        // ------------------------------------------------------------------------------------------------- VS-L9

        private static void StillScan(Action<bool, string> assert)
        {
            const int Slots = 13;
            const float Dt = 1f / 60f;
            VisorScanModel model = Model(Slots);
            var side = new int[Slots];
            var step = new int[Slots];
            var placed = new bool[Slots];
            var drawnSide = new int[Slots];
            var lift = new float[Slots];
            var label = new float[Slots];
            bool still = true;
            for (int frame = 0; frame <= 420; frame++)
            {
                // Slot 0's ink 20 px right of its text while the scan settles, then 10 px: enough to stay (8), not to arrive (12).
                StillFrame(model, frame * Dt, frame <= 120 ? 1140f : 1130f);
                for (int slot = 0; slot < Slots; slot++)
                {
                    if (frame == 120)
                    {
                        side[slot] = model.Side(slot);
                        step[slot] = model.Step(slot);
                        placed[slot] = model.Placed(slot);
                        drawnSide[slot] = model.DrawnSide(slot);
                        lift[slot] = model.Lift(slot);
                        label[slot] = model.LabelAlpha(slot);
                    }
                    else if (frame > 120)
                    {
                        still &= side[slot] == model.Side(slot) && step[slot] == model.Step(slot) && placed[slot] == model.Placed(slot)
                            && drawnSide[slot] == model.DrawnSide(slot) && lift[slot] == model.Lift(slot) && label[slot] == model.LabelAlpha(slot);
                    }
                }
            }

            bool home = model.Side(0) == 1 && model.Step(0) == 0 && model.Placed(0);
            assert(still && home,
                "VS-L9: 300 identical frames of a settled 13-node scan with ink and an edge must leave every label's place, side, step, drawn side, lift and label alpha exactly as they were, with a label 10 px from an ink box kept at home (still "
                + still + ", home " + home + ").");
        }

        // A frame of a 13-node scan: slot 0 at (1000, 500) with ink from nearLeft, twelve nodes in three rows under it with
        // ink between the rows, the picture 0..2560 x 0..1440, a flat brow at 100 and chin at 1340.
        private static void StillFrame(VisorScanModel model, float now, float nearLeft)
        {
            model.ClearInk();
            model.AddInk(nearLeft, 480f, nearLeft + 60f, 520f);
            for (int k = 0; k < 5; k++)
                model.AddInk(250f + k * 450f, 860f, 380f + k * 450f, 900f);
            model.Edge(0f, 0f, 2560f, 1440f);
            model.AddRim(0f, 100f, 0f, 1340f);
            model.AddRim(2560f, 100f, 2560f, 1340f);
            Lone(model, 1000f, 500f);
            for (int slot = 1; slot < model.Count; slot++)
                Put(model, slot, slot + 1, (ScanLabelClass)(slot % 3), (slot & 1) == 1, 200f + ((slot - 1) % 4) * 600f, 800f + ((slot - 1) / 4) * 150f, 90f + slot, 60f);
            Frame(model, now);
        }

        // ------------------------------------------------------------------------------------------------- VS-L10

        private static void EasedMoves(Action<bool, string> assert)
        {
            const float Dt = 1f / 60f;
            VisorScanModel model = Model(1);
            float lastLift = 0f;
            int lastSide = 1;
            float most = 0f;
            bool slides = true;
            bool unseen = true;
            bool reached = false;
            bool crossedAtTen = false;
            for (int frame = 0; frame <= 120; frame++)
            {
                // From frame 6 ink covers the right text to step 9 (the label goes up to 10); from frame 60 ink covers every
                // right step (it goes across to the nearest clear place, step 10 on the left, then back down that side to
                // step 0).
                model.ClearInk();
                if (frame >= 6)
                    model.AddInk(1040f, 480f, 1090f, 520f);
                if (frame >= 60)
                    model.AddInk(1030f, 0f, 1100f, 1000f);
                Lone(model, 1000f, 500f);
                Frame(model, frame * Dt);

                float lift = model.Lift(0);
                most = Math.Max(most, Math.Abs(lift - lastLift) * VisorScanTable.StepPx);
                if (frame < 60)
                    slides &= model.LabelAlpha(0) == 1f && model.DrawnSide(0) == 1;
                if (frame == 59)
                    reached = lift == 10f && model.Step(0) == 10;
                if (model.DrawnSide(0) != lastSide)
                {
                    unseen &= model.LabelAlpha(0) == 0f;
                    crossedAtTen = model.Lift(0) == 10f;
                }

                lastLift = lift;
                lastSide = model.DrawnSide(0);
            }

            bool across = crossedAtTen && model.Side(0) == -1 && model.Step(0) == 0 && model.DrawnSide(0) == -1 && model.Lift(0) == 0f && model.LabelAlpha(0) == 1f;
            float bound = VisorScanTable.MoveSpeed * Dt;
            assert(reached && slides && most > 0f && most <= bound + 1e-3f && unseen && across,
                "VS-L10: a label moving up its side must slide at most MoveSpeed (" + F(bound) + " px a frame at 60 fps) at full label alpha and arrive; a label changing side must fade out, change side only while unseen at its new place (step 10 left), fade in there and slide back down that side to step 0 (reached "
                + reached + ", slides " + slides + ", most " + F(most) + " px, unseen " + unseen + ", across " + across + ", side " + model.Side(0) + ", step " + model.Step(0) + ", lift " + F(model.Lift(0)) + ").");
        }

        // ------------------------------------------------------------------------------------------------- VS-L11

        private static void InkClearance(Action<bool, string> assert)
        {
            // A new label: ink 12 px right of its text (1120) leaves it home; 11 px sends it up past the ink.
            bool twelve = NewNearInk(1132f, out int sideTwelve, out int stepTwelve) && sideTwelve == 1 && stepTwelve == 0;
            bool eleven = NewNearInk(1131f, out int sideEleven, out int stepEleven) && sideEleven == 1 && stepEleven == 10;

            // A label at home: ink comes to 9 px and it stays; to 7 px and it leaves once AwayHold has passed.
            VisorScanModel model = Model(1);
            Hold(model, 0f, 0f);
            bool stays = true;
            for (int i = 1; i <= 10; i++)
            {
                Hold(model, i * 0.1f, 1129f);
                stays &= model.Side(0) == 1 && model.Step(0) == 0;
            }

            Hold(model, 1.1f, 1127f);
            bool held = model.Step(0) == 0;
            Hold(model, 1.25f, 1127f);
            bool leaves = model.Side(0) == 1 && model.Step(0) == 10;
            assert(twelve && eleven && stays && held && leaves,
                "VS-L11: a new place needs InkClear and InkSway (12 px) to the ink and a held place InkClear (8 px): ink 12 px off a new label's text leaves it home and 11 px moves it; ink 9 px off a label at home leaves it there and 7 px moves it after AwayHold (twelve "
                + twelve + ", eleven " + eleven + ", stays " + stays + ", held " + held + ", leaves " + leaves + ").");
        }

        private static bool NewNearInk(float inkLeft, out int side, out int step)
        {
            VisorScanModel model = Model(1);
            model.AddInk(inkLeft, 480f, inkLeft + 60f, 520f);
            Lone(model, 1000f, 500f);
            Frame(model, 0f);
            side = model.Side(0);
            step = model.Step(0);
            return model.Placed(0);
        }

        // ------------------------------------------------------------------------------------------------- VS-L12

        private static void UsableEdge(Action<bool, string> assert)
        {
            // The picture's right edge: a text ending 10 px from it goes left; 20 px from it stays.
            bool rightEdge = EdgePlace(2430f, 700f, false, out int side, out int step) && side == -1 && step == 0;
            bool rightClear = EdgePlace(2420f, 700f, false, out side, out step) && side == 1 && step == 0;

            // The brow dips to 160 over the right text (1020..1120) of a label whose text top is 167: it goes left, where the
            // brow is at 100; the same label further right, clear of the dip, stays home.
            bool brow = EdgePlace(1000f, 175f, true, out side, out step) && side == -1 && step == 0;
            bool browClear = EdgePlace(1300f, 175f, true, out side, out step) && side == 1 && step == 0;

            // The chin at 1340: a text bottom at 1335 steps up until it keeps 12 px over the chin, step 2.
            bool chin = EdgePlace(500f, 1330f, true, out side, out step) && side == 1 && step == 2;
            assert(rightEdge && rightClear && brow && browClear && chin,
                "VS-L12: a label's text keeps InkClear (and a new place InkSway) inside the picture and under the brow, over the chin, wherever the rim lines reach over the text's width (right edge "
                + rightEdge + ", right clear " + rightClear + ", brow " + brow + ", brow clear " + browClear + ", chin " + chin + ").");
        }

        // A new label at (x, y) inside the picture 0..2560 x 0..1440 with the brow at 100 (dipping to 160 at x 1060 with
        // dip) and the chin at 1340.
        private static bool EdgePlace(float x, float y, bool dip, out int side, out int step)
        {
            VisorScanModel model = Model(1);
            Rim(model, 100f, dip);
            Lone(model, x, y);
            Frame(model, 0f);
            side = model.Side(0);
            step = model.Step(0);
            return model.Placed(0);
        }

        private static void Rim(VisorScanModel model, float brow, bool dip)
        {
            model.Edge(0f, 0f, 2560f, 1440f);
            model.AddRim(0f, brow, 0f, 1340f);
            if (dip)
            {
                model.AddRim(1000f, brow, 1000f, 1340f);
                model.AddRim(1060f, brow + 60f, 1060f, 1340f);
                model.AddRim(1120f, brow, 1120f, 1340f);
            }

            model.AddRim(2560f, brow, 2560f, 1340f);
        }

        // ------------------------------------------------------------------------------------------------- VS-L13

        private static void NoClearPlace(Action<bool, string> assert)
        {
            // A new label whose text top (111) is short of the 12 px it needs under a flat brow at 100: no place anywhere.
            VisorScanModel model = Model(1);
            Rim(model, 100f, false);
            Lone(model, 1600f, 119f);
            Frame(model, 0f);
            bool none = !model.Placed(0) && model.LabelAlpha(0) == 0f;
            Rim(model, 100f, false);
            Lone(model, 1600f, 119f);
            Frame(model, 0.2f);
            bool marker = Near(model.Alpha(0), 1f, Coarse) && !model.Placed(0) && model.LabelAlpha(0) == 0f;

            // The brow rises to 90: the label takes home and fades in over LabelFade.
            Rim(model, 90f, false);
            Lone(model, 1600f, 119f);
            Frame(model, 0.3f);
            bool back = model.Placed(0) && model.Side(0) == 1 && model.Step(0) == 0 && model.LabelAlpha(0) > 0f && model.LabelAlpha(0) < 1f;
            Rim(model, 90f, false);
            Lone(model, 1600f, 119f);
            Frame(model, 0.45f);
            back &= model.LabelAlpha(0) == 1f;

            // A label at home whose every place goes bad: after AwayHold it fades out where it was; its marker stays.
            VisorScanModel held = Model(1);
            foreach (float now in new[] { 0f, 0.2f })
            {
                Rim(held, 100f, false);
                Lone(held, 1600f, 125f);
                Frame(held, now);
            }

            bool placed = held.Placed(0) && held.Step(0) == 0;
            float[] times = { 0.3f, 0.35f, 0.45f, 0.6f };
            bool keeps = true;
            for (int i = 0; i < times.Length; i++)
            {
                Rim(held, 112f, false);
                Lone(held, 1600f, 125f);
                Frame(held, times[i]);
                if (i < 2)
                    keeps &= held.Placed(0) && held.LabelAlpha(0) == 1f;
            }

            bool gone = !held.Placed(0) && held.LabelAlpha(0) == 0f && Near(held.Alpha(0), 1f, Coarse);
            assert(none && marker && back && placed && keeps && gone,
                "VS-L13: with no clear place the label is not drawn (label alpha 0) while its marker shows, takes a place and fades in once one is clear, and a held label whose places all go bad fades out after AwayHold, never drawn at a covered place (none "
                + none + ", marker " + marker + ", back " + back + ", placed " + placed + ", keeps " + keeps + ", gone " + gone + ").");
        }

        // ------------------------------------------------------------------------------------------------- VS-L14

        private static void LeadersRefused(Action<bool, string> assert)
        {
            // Ink over the right text to step 9 and a thin ink column beside the marker over the right leader's way up (its
            // text stays 14 px clear): every right step is refused for text or leader, so the label sits left at step 0.
            VisorScanModel model = Model(1);
            Lone(model, 1000f, 500f);
            Frame(model, 0f);
            foreach (float now in new[] { 0.1f, 0.25f })
            {
                model.ClearInk();
                model.AddInk(1040f, 480f, 1090f, 520f);
                model.AddInk(1004f, 300f, 1006f, 470f);
                Lone(model, 1000f, 500f);
                Frame(model, now);
            }

            bool besideInk = model.Side(0) == -1 && model.Step(0) == 0;

            // A label at (990, 500) stands home; one at (1000, 560) with ink over both its step-0 texts would clear that label's
            // box at step 21 right, but its leader would run up through it: it takes step 10 on the left.
            VisorScanModel two = Model(2);
            two.AddInk(1040f, 540f, 1090f, 580f);
            two.AddInk(860f, 540f, 960f, 580f);
            Put(two, 0, 1, ScanLabelClass.Location, false, 990f, 500f, 100f, 0f);
            Put(two, 1, 2, ScanLabelClass.Location, false, 1000f, 560f, 100f, 0f);
            Frame(two, 0f);
            bool besideLabel = two.Side(0) == 1 && two.Step(0) == 0 && two.Side(1) == -1 && two.Step(1) == 10;
            assert(besideInk && besideLabel,
                "VS-L14: a leader crosses no ink box and no earlier label: places whose leader would are refused, so a covered label sits at its marker on the other side, and a new label beside another's box goes to the left rather than up through it (beside ink "
                + besideInk + ", side " + model.Side(0) + ", step " + model.Step(0) + "; beside label " + besideLabel + ", side " + two.Side(1) + ", step " + two.Step(1) + ").");
        }

        // ------------------------------------------------------------------------------------------------- VS-L15

        private static void GlassInk(Action<bool, string> assert)
        {
            // The glass swayed and turned a little: its frame's four corners land on the resting plane here.
            VisorPlaneMap map = VisorPlaneMap.Fit(2560f, 1440f, 30f, -10f, 2595f, -4f, 2588f, 1436f, 24f, 1428f);
            bool corners = Lands(map, 0f, 0f, 30f, -10f) && Lands(map, 2560f, 0f, 2595f, -4f) && Lands(map, 2560f, 1440f, 2588f, 1436f) && Lands(map, 0f, 1440f, 24f, 1428f);
            map.Map(1000f, 500f, out float mx, out float my);
            bool back = Lands(map.Inverse(), mx, my, 1000f, 500f);
            bool rest = Lands(VisorPlaneMap.Fit(2560f, 1440f, 0f, 0f, 2560f, 0f, 2560f, 1440f, 0f, 1440f), 1234f, 567f, 1234f, 567f);

            // Ink over a label's home on a glass shifted 200 px right shows 200 px right of it on the resting plane: the
            // label stays home, where the same box unshifted would move it.
            VisorPlaneMap shift = VisorPlaneMap.Fit(2560f, 1440f, 200f, 0f, 2760f, 0f, 2760f, 1440f, 200f, 1440f);
            shift.MapBox(1040f, 480f, 1090f, 520f, out float left, out float top, out float right, out float bottom);
            bool box = Near(left, 1240f, 0.01f) && Near(top, 480f, 0.01f) && Near(right, 1290f, 0.01f) && Near(bottom, 520f, 0.01f);
            VisorScanModel model = Model(1);
            model.AddInk(left, top, right, bottom);
            Lone(model, 1000f, 500f);
            Frame(model, 0f);
            bool mapped = model.Side(0) == 1 && model.Step(0) == 0;
            bool raw = MovedByInk(ScanLabelClass.Location, false, 1040f, 480f, 1090f, 520f);
            assert(corners && back && rest && box && mapped && raw,
                "VS-L15: the visor's ink is tested where it shows on the resting plane: the glass's map takes the frame's corners where they land and back again, is the identity at rest, carries a box to the box round its corners, and a label is placed against the carried box (corners "
                + corners + ", back " + back + ", rest " + rest + ", box " + box + ", mapped " + mapped + ", raw " + raw + ").");
        }

        private static bool Lands(VisorPlaneMap map, float x, float y, float toX, float toY)
        {
            map.Map(x, y, out float mx, out float my);
            return Near(mx, toX, 0.01f) && Near(my, toY, 0.01f);
        }

        // ------------------------------------------------------------------------------------------------- VS-L16

        private static void HiddenLabelHoldsBack(Action<bool, string> assert)
        {
            const float Dt = 1f / 60f;
            VisorScanModel model = Model(1);
            Over(model, 0f, 400f);
            Over(model, 0.2f, 400f);
            bool seated = model.Placed(0) && model.Side(0) == 1 && model.Step(0) == 0;

            // For 3 s ink across the picture down to 482, 10 px over the text's top (492), sways 6 px up and down at 2 Hz:
            // each cycle it comes within the 8 px a held place keeps (the label leaves every place after AwayHold) and goes
            // back to the 12 px a first place needs, but never keeps the 16 px a return needs for HoldSeconds.
            int changes = 0;
            bool shown = model.Placed(0);
            for (int frame = 1; frame <= 180; frame++)
            {
                float t = frame * Dt;
                Over(model, 0.2f + t, 482f + 6f * MathF.Sin(4f * MathF.PI * t));
                if (model.Placed(0) != shown)
                {
                    changes++;
                    shown = model.Placed(0);
                }
            }

            // The ink gone from 3.3 s: home again only once that place has been clear for HoldSeconds.
            Over(model, 3.3f, 400f);
            Over(model, 3.5f, 400f);
            bool waits = !model.Placed(0);
            Over(model, 3.66f, 400f);
            bool back = model.Placed(0) && model.Side(0) == 1 && model.Step(0) == 0;
            assert(seated && changes == 1 && waits && back,
                "VS-L16: a label that lost every place takes one again only once it has been clear with HoldSpare for HoldSeconds: under ink swaying 6 px at 2 Hz across the threshold it goes hidden once in 3 s and stays so, and once the ink is gone it comes back home after HoldSeconds, not before (seated "
                + seated + ", changes " + changes + ", waits " + waits + ", back " + back + ").");
        }

        // A frame of the label at (1000, 500) under ink across the picture from far above down to lowerEdge.
        private static void Over(VisorScanModel model, float now, float lowerEdge)
        {
            model.ClearInk();
            model.AddInk(0f, -1000f, 2560f, lowerEdge);
            Lone(model, 1000f, 500f);
            Frame(model, now);
        }

        // ------------------------------------------------------------------------------------------------- VS-B1..B3

        private static void BehindTheCamera(Action<bool, string> assert)
        {
            // The viewport point lies inside 0..1 (a mirrored projection does), the z does not: the sweep passes it and nothing may draw.
            VisorScanModel model = Model(1);
            model.Ping(0f);
            bool drew = false;
            for (int i = 0; i <= 40; i++)
            {
                model.Feed(0, 1, ScanLabelClass.Scrap, true);
                model.Widths(0, 100f, 60f);
                model.Point(0, 0.5f, 0.5f, i % 2 == 0 ? 0f : -3f, 1380f, 720f);
                model.Advance(i * 0.05f);
                drew |= model.Alpha(0) != 0f;
            }

            VisorScanModel front = Model(1);
            front.Ping(0f);
            for (int i = 0; i <= 40; i++)
            {
                Put(front, 0, 1, ScanLabelClass.Scrap, true, 1380f, 720f, 100f, 60f);
                front.Advance(i * 0.05f);
            }

            assert(!drew && Near(front.Alpha(0), 1f, Coarse)
                && !VisorScanModel.InView(0.5f, 0.5f, 0f) && !VisorScanModel.InView(0.5f, 0.5f, -1f) && !VisorScanModel.InView(0.5f, 0.5f, float.NaN)
                && VisorScanModel.InView(0.5f, 0.5f, 1f),
                "VS-B1: a node behind the camera draws nothing: with z at or under 0 and u, v inside 0..1 its alpha must be 0 at every time, through a ping and after it, while the same node in front of the camera draws at 1 (drew "
                + drew + ", in front " + F(front.Alpha(0)) + ").");
        }

        private static void OutsideTheView(Action<bool, string> assert)
        {
            VisorScanModel model = Model(3);
            bool drew = false;
            for (int i = 0; i <= 20; i++)
            {
                for (int slot = 0; slot < 3; slot++)
                {
                    model.Feed(slot, slot + 1, ScanLabelClass.Location, false);
                    model.Widths(slot, 100f, 0f);
                }

                model.Point(0, 1.2f, 0.5f, 5f, 1000f, 500f);
                model.Point(1, 0.5f, -0.1f, 5f, 1000f, 600f);
                model.Point(2, float.NaN, 0.5f, 5f, 1000f, 700f);
                model.Advance(i * 0.05f);
                drew |= model.Alpha(0) != 0f || model.Alpha(1) != 0f || model.Alpha(2) != 0f;
            }

            assert(!drew && VisorScanModel.InView(0f, 1f, 1f) && VisorScanModel.InView(1f, 0f, 1f)
                && !VisorScanModel.InView(1.001f, 0.5f, 1f) && !VisorScanModel.InView(0.5f, -0.001f, 1f) && !VisorScanModel.InView(0.5f, 1.001f, 1f),
                "VS-B2: a node whose u or v is outside 0..1 (or not a number) must draw nothing, and the viewport's edges themselves are inside (drew " + drew + ").");

            // A shown node leaving the side of the view fades out where it projects, past the picture's edge, not clamped to it.
            VisorScanModel leaving = Model(1);
            Put(leaving, 0, 1, ScanLabelClass.Location, false, 2400f, 600f, 100f, 0f);
            Frame(leaving, 0f);
            Frame(leaving, 0.2f);
            for (int i = 0; i < 2; i++)
            {
                leaving.Feed(0, 1, ScanLabelClass.Location, false);
                leaving.Widths(0, 100f, 0f);
                leaving.Point(0, 1.05f, 0.5f, 5f, i == 0 ? 2620f : 2700f, 600f);
                Frame(leaving, i == 0 ? 0.3f : 0.415f);
            }

            assert(Near(leaving.Alpha(0), 0.5f, Fade) && Near(leaving.X(0), 2700f, Coarse) && Near(leaving.Y(0), 600f, Coarse),
                "VS-B2 place: a shown node leaving the side of the view must fade out following its projected point (2700, 600), past the picture's edge rather than held at its last place in view (alpha "
                + F(leaving.Alpha(0)) + ", place " + F(leaving.X(0)) + ", " + F(leaving.Y(0)) + ").");
        }

        private static void BehindHidesAtOnce(Action<bool, string> assert)
        {
            // Shown, then behind the camera in Present: hidden in that frame, with no fade.
            VisorScanModel model = Model(1);
            foreach (float now in new[] { 0f, 0.2f })
            {
                Lone(model, 1000f, 500f);
                Frame(model, now);
            }

            bool shown = Near(model.Alpha(0), 1f, Coarse);
            model.Feed(0, 1, ScanLabelClass.Location, false);
            model.Point(0, 0.5f, 0.5f, -2f, 1000f, 500f);
            model.Advance(0.21f);
            bool hidden = model.Alpha(0) == 0f && !model.Active;

            // Shown in Present, behind the camera at the frame's final pose: hidden by Place in the same frame.
            VisorScanModel late = Model(1);
            foreach (float now in new[] { 0f, 0.2f })
            {
                Lone(late, 1000f, 500f);
                Frame(late, now);
            }

            Lone(late, 1000f, 500f);
            late.Advance(0.21f);
            bool before = Near(late.Alpha(0), 1f, Coarse);
            late.Point(0, 0.5f, 0.5f, -2f, 1000f, 500f);
            late.Place(0.21f);
            bool hiddenLate = late.Alpha(0) == 0f;
            assert(shown && hidden && before && hiddenLate,
                "VS-B4: a shown node that goes behind the camera must be hidden in that frame, with no fade, whether Present or the frame's final pose finds it there (shown "
                + shown + ", hidden " + hidden + ", shown in Present " + before + ", hidden at the final pose " + hiddenLate + ").");
        }

        private static void UnassignedNode(Action<bool, string> assert)
        {
            VisorScanModel model = Model(1);
            bool neverFed = model.Alpha(0) == 0f;
            Put(model, 0, 7, ScanLabelClass.Scrap, true, 1000f, 500f, 100f, 60f);
            model.Advance(0f);
            model.Advance(0.2f);
            bool shown = Near(model.Alpha(0), 1f, Coarse);

            // The game stops assigning the node at 1 s; its point keeps arriving.
            model.Feed(0, 0, ScanLabelClass.Scrap, true);
            model.Point(0, 0.5f, 0.5f, 5f, 1100f, 500f);
            model.Advance(1f);
            bool start = Near(model.Alpha(0), 1f, Coarse);
            model.Advance(1.115f);
            bool half = Near(model.Alpha(0), 0.5f, Fade) && Near(model.X(0), 1100f, Coarse);
            model.Advance(1.25f);
            bool gone = model.Alpha(0) == 0f;
            model.Advance(2f);
            gone &= model.Alpha(0) == 0f && !model.Active;
            assert(neverFed && shown && start && half && gone,
                "VS-B3: a node the game no longer assigns must fade out over 0.23 s (1 at 1 s, 0.5 at 1.115 s) at its last place, following its points, and then draw nothing (never fed " + neverFed
                + ", shown " + shown + ", start " + start + ", half " + half + ", gone " + gone + ").");

            // Another node in the slot starts again from 0.
            VisorScanModel swap = Model(1);
            Put(swap, 0, 7, ScanLabelClass.Scrap, true, 1000f, 500f, 100f, 60f);
            swap.Advance(0f);
            swap.Advance(0.2f);
            Put(swap, 0, 9, ScanLabelClass.Scrap, true, 1000f, 500f, 100f, 60f);
            swap.Advance(1f);
            bool zero = swap.Alpha(0) == 0f;
            swap.Advance(1.06f);
            assert(zero && Near(swap.Alpha(0), 0.5f, Fade),
                "VS-B3 swap: a slot whose node id changes must restart from alpha 0 and fade in over 0.12 s (0 at once, 0.5 at 0.06 s; got " + F(swap.Alpha(0)) + " after).");
        }

        // ------------------------------------------------------------------------------------------------- VS-S1..S3

        private static void RingOverTime(Action<bool, string> assert)
        {
            VisorScanModel model = Model(1);
            bool never = !model.RingShown(5f);
            model.Ping(1f);
            float half = VisorScanTable.HalfDiagonal(Aspect);
            bool radius = Near(model.RingRadius(1f), 339f, 0.01f) && Near(model.RingRadius(1.6f), half, 0.05f)
                && Near(model.RingRadius(1.3f), (339f + half) / 2f, 0.05f) && Near(half, 1468.60f, 0.05f);
            bool level = Near(model.RingLevel(1f), 0.6f, Coarse) && Near(model.RingLevel(1.3f), 0.3f, Coarse) && model.RingLevel(1.61f) == 0f;
            bool shown = !model.RingShown(0.99f) && model.RingShown(1f) && model.RingShown(1.59f) && !model.RingShown(1.61f);
            model.View(1280f, 720f, 1f, 1f, 21f / 9f);
            bool wide = Near(model.RingRadius(1.6f), 1827.78f, 0.1f);
            assert(never && radius && level && shown && wide && ScanPrefabRules.SweepSeconds == VisorScanTable.SweepSeconds
                && Near(VisorScanTable.SweepWidth, 1.6f, Coarse),
                "VS-S1: the ring must run 339 screen px at 0 s to the screen's half diagonal (1468.6 at 16:9, 1827.8 at 21:9) at 0.6 s, linearly, at level 0.6 x (1 - progress) and width 1.6, not shown before a ping or after 0.6 s, over the sweep length the scan prefab uses (never "
                + never + ", radius " + radius + ", level " + level + ", shown " + shown + ", wide " + wide + ").");
        }

        private static void RevealOrder(Action<bool, string> assert)
        {
            const int Slots = 4;
            float[] distance = { 300f, 600f, 1200f, 1200f };
            VisorScanModel model = Model(Slots);
            float[] first = { -1f, -1f, -1f };
            model.Ping(0f);
            for (int i = 0; i <= 40; i++)
            {
                float now = i * 0.02f;
                for (int slot = 0; slot < 3; slot++)
                    Put(model, slot, slot + 1, ScanLabelClass.Location, false, 1280f + distance[slot], 720f, 50f, 0f);
                model.Advance(now);
                for (int slot = 0; slot < 3; slot++)
                {
                    if (first[slot] < 0f && model.Alpha(slot) > 0f)
                        first[slot] = now;
                }
            }

            // The ring reaches 600 px at 0.139 s and 1200 px at 0.457 s; a node is revealed on the first frame after, and then fades in.
            bool order = Near(first[0], 0.02f, 0.005f) && Near(first[1], 0.16f, 0.005f) && Near(first[2], 0.48f, 0.005f);

            // A node already showing stays through a new ping; a node that arrives with it waits for the ring.
            model.Ping(1f);
            float lowest = 1f;
            float waiting = -1f;
            float shown = -1f;
            for (int i = 0; i <= 40; i++)
            {
                float now = 1f + i * 0.02f;
                for (int slot = 0; slot < 3; slot++)
                    Put(model, slot, slot + 1, ScanLabelClass.Location, false, 1280f + distance[slot], 720f, 50f, 0f);
                Put(model, 3, 4, ScanLabelClass.Location, false, 1280f + distance[3], 800f, 50f, 0f);
                model.Advance(now);
                for (int slot = 0; slot < 3; slot++)
                    lowest = Math.Min(lowest, model.Alpha(slot));
                if (i == 10)
                    waiting = model.Alpha(3);
                if (i == 40)
                    shown = model.Alpha(3);
            }

            assert(order && lowest > 0.999f && waiting == 0f && Near(shown, 1f, Coarse),
                "VS-S2: with the ring started, nodes 300, 600 and 1200 screen px from the centre must appear at once, when the ring reaches 600 and when it reaches 1200 (first alpha at " + F(first[0]) + ", " + F(first[1]) + " and " + F(first[2])
                + " s, not 0.02, 0.16 and 0.48); a node showing must stay at full alpha through a new ping (lowest " + F(lowest) + "), and a node that arrives with it must wait for the ring (" + F(waiting) + " at 0.2 s) and show once it ends ("
                + F(shown) + ").");
        }

        private static void FadeTimes(Action<bool, string> assert)
        {
            // No ring: fade-in from the frame the node is revealed, 0.12 s; fade-out 0.23 s.
            VisorScanModel model = Model(1);
            Put(model, 0, 1, ScanLabelClass.Location, false, 1000f, 500f, 100f, 0f);
            model.Advance(5f);
            bool zero = model.Alpha(0) == 0f;
            model.Advance(5.06f);
            bool halfIn = Near(model.Alpha(0), 0.5f, Fade);
            model.Advance(5.12f);
            bool fullIn = Near(model.Alpha(0), 1f, Fade);
            model.Feed(0, 0, ScanLabelClass.Location, false);
            model.Advance(6f);
            bool fullOut = Near(model.Alpha(0), 1f, Coarse);
            model.Advance(6.115f);
            bool halfOut = Near(model.Alpha(0), 0.5f, Fade);
            model.Advance(6.3f);
            bool gone = model.Alpha(0) == 0f;

            // Revealed by the ring: the fade-in starts at the frame the ring passes the node.
            VisorScanModel ringed = Model(1);
            ringed.Ping(0f);
            Put(ringed, 0, 1, ScanLabelClass.Location, false, 2480f, 720f, 50f, 0f);
            ringed.Advance(0.44f);
            bool waiting = ringed.Alpha(0) == 0f;
            ringed.Advance(0.46f);
            bool passed = ringed.Alpha(0) == 0f;
            ringed.Advance(0.52f);
            bool ringHalf = Near(ringed.Alpha(0), 0.5f, Fade);
            ringed.Advance(0.58f);
            bool ringFull = Near(ringed.Alpha(0), 1f, Fade);

            assert(zero && halfIn && fullIn && fullOut && halfOut && gone && waiting && passed && ringHalf && ringFull,
                "VS-S3: a node must fade in over 0.12 s from the moment it is revealed (0, 0.5, 1 at 0, 0.06, 0.12 s; with the ring, revealed at 0.46 s and 0.5 at 0.52 s) and out over 0.23 s (1, 0.5, 0 at 0, 0.115, 0.23 s) (in "
                + zero + "/" + halfIn + "/" + fullIn + ", out " + fullOut + "/" + halfOut + "/" + gone + ", ring " + waiting + "/" + passed + "/" + ringHalf + "/" + ringFull + ").");
        }

        // ------------------------------------------------------------------------------------------------- VS-T1..T6

        private static void TotalWords(Action<bool, string> assert)
        {
            assert(VisorScanTable.TotalWords(9) == "TOTAL \u00B7 9 ITEMS" && VisorScanTable.TotalWords(1) == "TOTAL \u00B7 1 ITEM" && VisorScanTable.TotalWords(12) == "TOTAL \u00B7 12 ITEMS",
                "VS-T1: the total's words must read 'TOTAL · 9 ITEMS' and, for one, 'TOTAL · 1 ITEM'; got '" + VisorScanTable.TotalWords(9) + "' and '" + VisorScanTable.TotalWords(1) + "'.");
        }

        private static void HeldEntry(Action<bool, string> assert)
        {
            string words = VisorScanTable.TotalWords(9);
            var line = new VisorPickupLine();
            line.Hold("$1006", words, 2f);
            bool appears = line.Active && Near(line.Alpha(2f), 0f, Coarse) && Near(line.Alpha(2.06f), 0.5f, Fade) && Near(line.Alpha(2.12f), 1f, Fade)
                && Near(line.Rise(2f), 8.13f, Fade) && line.Value == "$1006" && line.Name == words && !line.Done(2.5f);

            // Other texts change the texts alone.
            line.Hold("$1100", VisorScanTable.TotalWords(12), 3f);
            bool updates = Near(line.Alpha(3f), 1f, Coarse) && Near(line.Rise(3f), 0f, Coarse) && line.Value == "$1100" && line.Name == VisorScanTable.TotalWords(12);

            line.Release(5f);
            bool releases = Near(line.Alpha(5f), 1f, Coarse) && Near(line.Alpha(5.2f), 0.5f, Fade) && !line.Done(5.39f) && Near(line.Alpha(5.4f), 0f, Coarse) && line.Done(5.41f);
            assert(appears && updates && releases,
                "VS-T2: a held entry must fade in over 0.12 s and rise from 8.13 px low, take other texts with no new fade, and after Release fade out over 0.4 s and be done (appears " + appears + ", updates " + updates
                + ", releases " + releases + ").");
        }

        private static void PickupOverHeld(Action<bool, string> assert)
        {
            var line = new VisorPickupLine();
            line.Hold("$1006", VisorScanTable.TotalWords(9), 1f);
            bool held = Near(line.Alpha(2f), 1f, Coarse);
            line.Show("Value: $42", "Large axle collected!", 4f);
            bool replaced = line.Value == "+42" && line.Name == "LARGE AXLE" && Near(line.Alpha(4f), 0f, Coarse) && Near(line.Alpha(4.06f), 0.5f, Fade)
                && Near(line.Rise(4f), 8.13f, Fade) && Near(line.Alpha(6f), 1f, Coarse);
            assert(held && replaced,
                "VS-T3: a pickup during a held entry must replace it at once, with the pickup's own texts and its own fade-in (held " + held + ", replaced " + replaced + ").");
        }

        private static void HeldReturns(Action<bool, string> assert)
        {
            string words = VisorScanTable.TotalWords(9);
            var line = new VisorPickupLine();
            line.Hold("$1006", words, 1f);
            line.Show("Value: $42", "Large axle collected!", 4f);
            bool during = !line.Done(7.39f) && line.Value == "+42";

            // The pickup ends 3.4 s after its cue (7.4 s); the held entry then fades in again from that moment.
            bool back = Near(line.Alpha(7.41f), 0.083f, 0.02f) && line.Value == "$1006" && line.Name == words && Near(line.Alpha(7.46f), 0.5f, Fade)
                && !line.Done(7.46f) && Near(line.Alpha(7.6f), 1f, Fade) && !line.Done(30f) && line.Active;

            // Released while the pickup is up: nothing returns.
            var released = new VisorPickupLine();
            released.Hold("$1006", words, 1f);
            released.Show("Value: $42", "Large axle collected!", 4f);
            released.Release(5f);
            bool gone = released.Done(7.5f) && released.Alpha(7.5f) == 0f;

            assert(during && back && gone,
                "VS-T4: when a pickup over a held entry is done the held entry must show again, fading in from the pickup's end, and the line is not done while it is held; a release during the pickup leaves nothing to return (during "
                + during + ", back " + back + ", released " + gone + ").");
        }

        private static void HoldDuringRelease(Action<bool, string> assert)
        {
            string words = VisorScanTable.TotalWords(9);
            var line = new VisorPickupLine();
            line.Hold("$1006", words, 1f);
            line.Release(3f);
            bool fading = Near(line.Alpha(3.2f), 0.5f, Fade);

            // The game's flag comes back mid-fade: the entry climbs back from 0.5 at the fade-in's rate, standing where it was.
            line.Hold("$1006", words, 3.2f);
            bool resumes = Near(line.Alpha(3.2f), 0.5f, Fade) && Near(line.Rise(3.2f), 0f, Coarse) && Near(line.Alpha(3.23f), 0.75f, Fade)
                && Near(line.Rise(3.23f), 0f, Coarse) && Near(line.Alpha(3.26f), 1f, Fade) && line.Value == "$1006" && line.Name == words && !line.Done(10f);
            assert(fading && resumes,
                "VS-T5: a hold during the release fade must climb back from the alpha it had (0.5 at 3.2 s, 0.75 at 3.23 s, 1 at 3.26 s) with no new rise, and stay (fading "
                + fading + ", resumes " + resumes + ").");
        }

        private static void ReleasedAtOnce(Action<bool, string> assert)
        {
            string words = VisorScanTable.TotalWords(9);
            var line = new VisorPickupLine();
            line.Hold("$1006", words, 1f);
            line.ReleaseNow();
            bool gone = !line.Active && line.Alpha(2f) == 0f && line.Done(2f);

            // Handed back during the game's own release fade: gone at once too.
            var fading = new VisorPickupLine();
            fading.Hold("$1006", words, 1f);
            fading.Release(3f);
            bool midFade = Near(fading.Alpha(3.2f), 0.5f, Fade);
            fading.ReleaseNow();
            midFade &= !fading.Active && fading.Alpha(3.2f) == 0f;

            // A pickup up keeps showing, and nothing returns after it.
            var under = new VisorPickupLine();
            under.Hold("$1006", words, 1f);
            under.Show("Value: $42", "Large axle collected!", 2f);
            under.ReleaseNow();
            bool pickup = under.Active && under.Value == "+42" && Near(under.Alpha(3f), 1f, Coarse) && under.Done(5.5f) && under.Alpha(5.5f) == 0f;
            assert(gone && midFade && pickup,
                "VS-T6: the scan handed back must take the held total off the line at once, during its release fade too, while a pickup up keeps showing with nothing after it (gone "
                + gone + ", mid-fade " + midFade + ", pickup " + pickup + ").");
        }

        // ------------------------------------------------------------------------------------------------- VS-C1

        private static void NodeLights(Action<bool, string> assert)
        {
            const int Nodes = 13;
            const float Dt = 1f / 60f;

            // A pan: every node's box (300 x 130) moves 500 px/s for 2 s.
            var pan = new VisorScanLights(Nodes);
            int mostAFrame = 0;
            int secondSecond = 0;
            bool lit = true;
            for (int frame = 0; frame < 120; frame++)
            {
                for (int n = 0; n < Nodes; n++)
                {
                    float x = 100f + (n % 5) * 450f + 500f * frame * Dt;
                    float y = 200f + (n / 5) * 400f;
                    pan.Want(n, x, y, x + 300f, y + 130f);
                }

                int laid = pan.Decide();
                mostAFrame = Math.Max(mostAFrame, laid);
                if (frame >= 60)
                    secondSecond += laid;
                for (int n = 0; n < Nodes && frame >= 4; n++)
                    lit &= pan.Lit(n);
            }

            // A still scan, its boxes 0.01 px off either way frame to frame: laid in the first frames, then never again.
            var still = new VisorScanLights(Nodes);
            int later = 0;
            for (int frame = 0; frame < 120; frame++)
            {
                float noise = frame % 2 == 0 ? 0.01f : -0.01f;
                for (int n = 0; n < Nodes; n++)
                {
                    float x = 100f + (n % 5) * 450f + noise;
                    float y = 200f + (n / 5) * 400f + noise;
                    still.Want(n, x, y, x + 300f, y + 130f);
                }

                int laid = still.Decide();
                if (frame >= 5)
                    later += laid;
            }

            // Node 0 wants 100..400 x 200..330: padded and given slack, snapped outward.
            const float grow = VisorScanTable.LightPad + VisorScanTable.LightSlack;
            const float snap = VisorScanTable.LightSnap;
            still.Box(0, out float left, out float top, out float right, out float bottom);
            bool box = left == MathF.Floor((100.01f - grow) / snap) * snap && top == MathF.Floor((200.01f - grow) / snap) * snap
                && right == MathF.Ceiling((399.99f + grow) / snap) * snap && bottom == MathF.Ceiling((329.99f + grow) / snap) * snap;
            bool dropped = still.Drop(0) && !still.Lit(0) && !still.Drop(0);
            assert(mostAFrame <= VisorScanTable.LightMovesPerFrame && secondSecond > 0 && secondSecond <= Nodes * 12 && lit && later == 0 && box && dropped,
                "VS-C1: each drawn node has its own light, laid over its box grown by LightPad and LightSlack and snapped outward to LightSnap, at most LightMovesPerFrame a frame: a 13-node pan at 500 px/s lays at most 3 a frame and 156 a second with every node lit after the first frames, a still scan lays none after them, and a node that stops drawing gives its light back once (most a frame "
                + mostAFrame + ", second second " + secondSecond + ", lit " + lit + ", still later " + later + ", box " + box + ", dropped " + dropped + ").");
        }

        // ------------------------------------------------------------------------------------------------- VS-C2

        private static void NoLightOffView(Action<bool, string> assert)
        {
            VisorScanModel model = Model(1);
            Lone(model, 1000f, 500f);
            Frame(model, 0f);
            Lone(model, 1000f, 500f);
            Frame(model, 0.2f);
            bool inView = model.InkBox(0, out _, out _, out _, out _);

            // Just in front of the camera and far off the side of the view: the node fades at its projected point, 1e5 px
            // out, and has no ink box for a light.
            model.Feed(0, 1, ScanLabelClass.Location, false);
            model.Widths(0, 100f, 0f);
            model.Point(0, 40f, 0.5f, 0.01f, 100000f, 500f);
            Frame(model, 0.3f);
            bool offView = model.Alpha(0) > 0f && !model.Seen(0) && !model.InkBox(0, out _, out _, out _, out _);

            // A box with an edge that is not a finite number, or wider or taller than the picture, is no light's: refused,
            // and the slot gives back the light it had.
            var lights = new VisorScanLights(1);
            bool kept = lights.Want(0, 0f, 0f, 2560f, 1440f) && lights.Decide() == 1 && lights.Lit(0);
            bool refused = !lights.Want(0, 0f, 0f, 2561f, 10f) && !lights.Want(0, 0f, 0f, 10f, 1441f)
                && !lights.Want(0, float.NaN, 0f, 10f, 10f) && !lights.Want(0, float.PositiveInfinity, 0f, 10f, 10f)
                && !lights.Want(0, 0f, 0f, 10f, float.NegativeInfinity) && lights.Decide() == 0 && lights.Drop(0) && !lights.Lit(0);
            assert(inView && offView && kept && refused,
                "VS-C2: a node out of the view, fading at a projected point far off the picture, must have no ink box for a light, and a light box with an edge that is not a finite number or larger than the picture must be refused (in view "
                + inView + ", off view " + offView + ", picture-sized kept " + kept + ", refused " + refused + ").");
        }

        // ------------------------------------------------------------------------------------------------- VS-A1

        private static void SteadyScanAllocatesNothing(Action<bool, string> assert)
        {
            const int Slots = 13;
            VisorScanModel model = Model(Slots);
            var lights = new VisorScanLights(Slots);
            model.Ping(0f);
            long before = 0;
            int laid = 0;
            for (int frame = 0; frame < 1300; frame++)
            {
                if (frame == 300)
                    before = GC.GetAllocatedBytesForCurrentThread();

                float wobble = (frame % 50) * 0.4f;
                for (int slot = 0; slot < Slots; slot++)
                {
                    float x = 400f + (slot % 5) * 350f + wobble;
                    float y = 300f + (slot / 5) * 250f;
                    model.Feed(slot, slot + 1, (ScanLabelClass)(slot % 3), (slot & 1) == 1);
                    model.Widths(slot, 90f + slot, 60f);
                    model.Point(slot, 0.5f, 0.5f, 5f, x, y);
                }

                model.Advance(frame * 0.016f);

                // The canvas callback: the glass's map, its ink carried onto the resting plane, the edge, the places and lights.
                VisorPlaneMap toUnder = VisorPlaneMap.Fit(2560f, 1440f, wobble, 0f, 2560f + wobble, 0f, 2560f + wobble, 1440f, wobble, 1440f);
                VisorPlaneMap toPlane = toUnder.Inverse();
                model.ClearInk();
                for (int k = 0; k < 6; k++)
                {
                    toUnder.MapBox(300f + k * 300f, 200f, 420f + k * 300f, 260f, out float l, out float t, out float r, out float b);
                    model.AddInk(l, t, r, b);
                }

                model.Edge(0f, 0f, 2560f, 1440f);
                for (int k = 0; k <= 65; k++)
                    model.AddRim(k * 2560f / 65f, 60f + (k % 7), k * 2560f / 65f, 1380f - (k % 5));
                model.Place(frame * 0.016f);
                for (int slot = 0; slot < Slots; slot++)
                {
                    if (model.InkBox(slot, out float l, out float t, out float r, out float b))
                    {
                        toPlane.MapBox(l, t, r, b, out l, out t, out r, out b);
                        if (lights.Want(slot, l, t, r, b))
                            continue;
                    }

                    lights.Drop(slot);
                }

                laid += lights.Decide();
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            bool steady = model.Active && laid > 0;
            for (int slot = 0; slot < Slots; slot++)
                steady &= Near(model.Alpha(slot), 1f, Coarse) && lights.Lit(slot);
            assert(allocated == 0 && steady,
                $"VS-A1: 1000 frames of a steady 13-node scan with moving points, Feed, Widths, Advance, the glass's map, ink, edge, rim, Place and the node lights must allocate nothing after warm-up ({allocated} bytes, every node showing and lit {steady}).");
        }
    }
}
