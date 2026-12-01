using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using static Y4NGZCompany.Tests.TerminalCompatibilityRegression.MoonsColumnRows;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    /// <summary>
    /// #1904 S5: the MOONS page with LethalConstellations, run on the built DLL. The page reads the mod
    /// through its seams (<c>_constellationSnapshotSource</c>, <c>_levelFuelQuoteSource</c>,
    /// <c>_fuelOnlyTravelSource</c>, <c>_constellationRouteCall</c>), fed the S0 survey as the approved mock
    /// lists it; left unset, they ask the real bridge, which finds no mod here. RebuildMoonRows needs a live
    /// Terminal, so these rows skip it (and count the calls); the moon list is LedgerFrameRows' fixture. The
    /// host's route locks are Core's own capabilities (finale route policy, quota unlock gate), published in the
    /// loaded Core for a row as Monitor Takeover publishes them.
    /// </summary>
    internal static class ConstellationPageRows
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const string BridgeTypeName = "Y4NGZCompany.ShipSystems.Layout.ConstellationsModBridge";

        private static int _rebuilds;

        internal static void Run()
        {
            var failures = new List<string>();
            LoadProduction();
            LedgerFrameRows.LoadProduction();
            var harmony = new Harmony("Y4NGZCompany.Tests.ConstellationPageRows.Rebuild");
            harmony.Patch(_sessionType.GetMethod("RebuildMoonRows", Members),
                prefix: new HarmonyMethod(typeof(ConstellationPageRows), nameof(SkipRebuild)));
            try
            {
                Check("[1904-S5-L1 ConstellationListKeepsS4Columns]", ConstellationListKeepsS4Columns, failures);
                Check("[1904-S5-L2 MoonPanelIsWholeWithTheMod]", MoonPanelIsWholeWithTheMod, failures);
                Check("[1904-S5-L3 LongestNamesAreNotCut]", LongestNamesAreNotCut, failures);
                Check("[1904-S5-L4 OnlyOneInOrbit]", OnlyOneInOrbit, failures);
                Check("[1904-S5-R1 PriceShownBeforeSecondEnter]", PriceShownBeforeSecondEnter, failures);
                Check("[1904-S5-R2 UnaffordableConstellationRefusedInS4Words]", UnaffordableConstellationRefusedInS4Words, failures);
                Check("[1904-S5-R3 LockedConstellationRefused]", LockedConstellationRefused, failures);
                Check("[1904-S5-R4 FuelOnlyTravelShowsNoCreditCost]", FuelOnlyTravelShowsNoCreditCost, failures);
                Check("[1904-S5-R5 CurrentConstellationIsNotRouted]", CurrentConstellationIsNotRouted, failures);
                Check("[1904-S5-R6 FuelShortConstellationRefused]", FuelShortConstellationRefused, failures);
                Check("[1904-S5-R7 BlockedArrivalMoonRefused]", BlockedArrivalMoonRefused, failures);
                Check("[1904-S5-R8 HostSaysRoutedOnlyWhenTheShipMoves]", HostSaysRoutedOnlyWhenTheShipMoves, failures);
                Check("[1904-S5-K2 ModWordOpensOnConstellationList]", ModWordOpensOnConstellationList, failures);
                Check("[1904-S5-N1 WithoutTheModThePageIsS4]", WithoutTheModThePageIsS4, failures);
                Check("[1904-S8-C1 ConstellationArriveLeftCostMiddle]", ConstellationArriveLeftCostMiddle, failures);
                Check("[1904-S8-C2 ConstellationPanelHasNoTitleOrInOrbit]", ConstellationPanelHasNoTitleOrInOrbit, failures);
                Check("[2095-W1-H1 HiddenMoonsAreNeitherNamedNorCounted]", HiddenMoonsAreNeitherNamedNorCounted, failures);
                Check("[2095-W1-H2 RosterLeavesOutHiddenMoons]", RosterLeavesOutHiddenMoons, failures);
                Check("[2095-W1-F1 RequestSentWithoutFuelSaysShipAuthorization]", RequestSentWithoutFuelSaysShipAuthorization, failures);
                Check("[2095-W1-F2 RequestSentWithFuelSaysShipFuelAuthorization]", RequestSentWithFuelSaysShipFuelAuthorization, failures);
            }
            finally
            {
                harmony.UnpatchSelf();
            }
            if (failures.Count > 0)
                throw new Exception(string.Join(Environment.NewLine, failures));
        }

        private static void Check(string row, Action test, List<string> failures)
        {
            try
            {
                test();
                Console.WriteLine(row + " PASS");
            }
            catch (Exception exception)
            {
                failures.Add(row + " FAIL: " + exception.GetBaseException().Message);
            }
        }

        private static bool SkipRebuild()
        {
            _rebuilds++;
            return false;
        }

        // ---- L1 ----

        // The constellation list keeps S4's table: 60 columns with the two marker columns, COST and FUEL in the
        // moon table's places (labels at 49 and 55, cells 47-52 and 54-58), IN ORBIT and LOCKED right-aligned over
        // both, LOCKED in Warning; without FUEL, COST ends at the right edge like the moon table's.
        private static void ConstellationListKeepsS4Columns()
        {
            const string rule = "L1";
            WithFuelSprite(false, () =>
            {
                Page page = SurveyPage();
                object session = page.Session;
                Invoke(session, "SwitchMoonMenuFocus", 1);
                Set(session, "_moonFuelShown", true);
                string header = (string)Invoke(session, "FormatConstellationHeader");
                string moonHeader = (string)Invoke(session, "FormatMoonPanelHeader");
                Assert(header.Length == 59 && header.IndexOf("CONSTELLATION", StringComparison.Ordinal) == 1
                    && header.IndexOf("MOONS", StringComparison.Ordinal) == 18
                    && header.IndexOf("ARRIVE AT", StringComparison.Ordinal) == 25
                    && header.IndexOf("COST", StringComparison.Ordinal) == 49 && header.IndexOf("FUEL", StringComparison.Ordinal) == 55
                    && moonHeader.IndexOf("COST", StringComparison.Ordinal) == 49 && moonHeader.IndexOf("FUEL", StringComparison.Ordinal) == 55,
                    rule + ": the header must read CONSTELLATION 1, MOONS 18, ARRIVE AT 25 and COST/FUEL at the moon table's 49/55, got ["
                        + header + "] beside [" + moonHeader + "].");

                string canyon = Row(session, "Canyon", false);
                Assert(canyon.Length == 60 && canyon[0] == ' ' && canyon[59] == ' '
                    && canyon.Substring(1, 16) == "Canyon".PadRight(16) && canyon.Substring(18, 5) == "    8"
                    && canyon.Substring(25, 15) == "Selector".PadRight(15)
                    && canyon.Substring(47, 6) == " $1400" && canyon.Substring(54, 5) == "   26",
                    rule + ": Canyon must read name 1-16, 8 moons right-aligned at 18-22, Selector at 25, $1400 in COST and 26 in FUEL, got ["
                        + canyon + "].");
                string valley = Row(session, "Valley", false);
                Assert(valley.Length == 60 && valley.Substring(1, 16) == "[Valley]".PadRight(16) && valley.Substring(18, 5) == "   10"
                    && valley.Substring(25, 15) == "Gloom".PadRight(15) && valley.Substring(47, 12) == "    IN ORBIT",
                    rule + ": the current constellation must keep its [brackets] and say IN ORBIT over COST and FUEL, got [" + valley + "].");
                string wasteland = Row(session, "Wasteland", false);
                Assert(wasteland.Substring(47, 12) == new string(' ', 11) + "6",
                    rule + ": a free route must leave COST blank and keep its fuel, got [" + wasteland + "].");
                string murica = Row(session, "Murica", true);
                Assert(Visible(murica).Substring(47, 12) == "      LOCKED" && murica.Contains(PaletteText("      LOCKED", "Warning"), StringComparison.Ordinal),
                    rule + ": a locked constellation must say LOCKED over COST and FUEL, in Warning, got [" + murica + "].");
                Assert(Row(session, "Canyon", true).StartsWith(" " + Prefix("Accent") + "Canyon", StringComparison.Ordinal),
                    rule + ": an unselected row's cells must be Accent, like a moon row's.");

                Select(session, "Canyon");
                IList table = (IList)Invoke(session, "BuildConstellationListLines");
                string selected = table.Cast<object>().Select(PanelText).Single(line => line.Contains("<mark=", StringComparison.Ordinal));
                Assert(Visible(selected).Length == 60 && Visible(selected).Substring(1, 58) == canyon.Substring(1, 58)
                    && selected.Contains(Prefix("White"), StringComparison.Ordinal),
                    rule + ": the selected row must be the same 60 cells, one White highlighted block, got [" + selected + "].");

                Set(session, "_moonFuelShown", false);
                header = (string)Invoke(session, "FormatConstellationHeader");
                Assert(header.Length == 59 && header.IndexOf("COST", StringComparison.Ordinal) == 55 && !header.Contains("FUEL", StringComparison.Ordinal)
                    && Row(session, "Canyon", false).Substring(47, 12) == "       $1400",
                    rule + ": without FUEL, COST must end at the right edge, got [" + header + "] and [" + Row(session, "Canyon", false) + "].");
            });
        }

        // ---- L2 ----

        // With the mod the moon list is S4's table and 15-line panel, line for line; line 2 holds the two tabs,
        // the footer is the two-list footer, and switching lists moves neither the panel nor the footer.
        private static void MoonPanelIsWholeWithTheMod()
        {
            const string rule = "L2";
            object s4 = LedgerFrameRows.MoonsSession();
            string[] plain = ScreenOf(s4);
            Page page = SurveyPage();
            object session = page.Session;
            string[] moons = ScreenOf(session);
            string footer = (string)Invoke(null, "MoonKeyHintFooter", false);
            Assert(moons.Length == 31 && Shown(moons[2]) == " VALLEY MOONS   CONSTELLATIONS"
                && moons[2] == " <u>" + PaletteText("VALLEY MOONS", "White") + "</u>   " + PaletteText("CONSTELLATIONS", "Accent")
                && IsRule(Shown(moons[13])) && IsRule(Shown(moons[27])) && moons[28] == footer
                && moons[29].Length == 0 && Shown(moons[30]) == "  [TAB] type a command",
                rule + ": the moon list must keep 31 lines, its open tab White and underlined on line 2, rules 13 and 27 and the two-list footer."
                    + Dump(moons));
            for (int i = 3; i <= 27; i++)
                Assert(moons[i] == plain[i], rule + ": line " + i + " of the moon list must be S4's, byte for byte." + Dump(moons) + Dump(plain));
            Assert(Shown(moons[13 + 4]).Trim() == "A quiet moon with a long story."
                && Enumerable.Range(13 + 5, 7).All(i => Shown(moons[i]).Trim().Length == 0),
                rule + ": the moon panel must start its description on row 4 (no brief) with blank rows below it." + Dump(moons));

            Invoke(session, "SwitchPanel", 1);
            string[] constellations = ScreenOf(session);
            Assert(constellations.Length == 31
                && constellations[2] == " " + PaletteText("VALLEY MOONS", "Accent") + "   <u>" + PaletteText("CONSTELLATIONS", "White") + "</u>"
                && Shown(constellations[3]).StartsWith(" CONSTELLATION", StringComparison.Ordinal)
                && IsRule(Shown(constellations[13])) && IsRule(Shown(constellations[27])) && constellations[28] == footer
                && Shown(constellations[14]) == Visible(Expected(Left("ARRIVE", "Gloom", "White"), Right("MOONS", "10", "White"))),
                rule + ": RIGHT must open the constellation list in the same places, its panel 15 lines on Valley (Release is hidden, so 10 moons)." + Dump(constellations));
            Invoke(session, "SwitchPanel", -1);
            Assert(ScreenOf(session).SequenceEqual(moons), rule + ": LEFT must bring back the same moon list." + Dump(ScreenOf(session)));
        }

        // ---- L3 ----

        // The longest real names fit whole: [WMfacilities] in orbit, Experimentation and Duckstroid-14 as
        // arrivals, and WMmines' roster with Researcher_6_x1753B on one panel row, nothing cut with "...".
        private static void LongestNamesAreNotCut()
        {
            const string rule = "L3";
            Page page = SurveyPage(current: "WMfacilities");
            object session = page.Session;
            Set(session, "_moonFuelShown", true);
            foreach (Cons constellation in page.Survey)
            {
                string row = Row(session, constellation.Name, false);
                string name = constellation.Name == "WMfacilities" ? "[WMfacilities]" : constellation.Name;
                Assert(row.Substring(1, 16).TrimEnd() == name && row.Substring(25, 15).TrimEnd() == constellation.Arrive,
                    rule + ": " + constellation.Name + " must show its name and arrival whole, got [" + row + "].");
            }
            Assert(Shown(ScreenOf(session)[2]) == " WMFACILITIES MOONS   CONSTELLATIONS",
                rule + ": the moon list's tab must name the current constellation whole.");

            Invoke(session, "SwitchMoonMenuFocus", 1);
            Select(session, "WMmines");
            string[] box = PanelOf(session).Select(Visible).ToArray();
            Assert(box[4] == "  " + "MOONS: Chasm, Core, Infernis, Lecaro, Researcher_6_x1753B".PadRight(58)
                && box.All(line => !line.Contains("...", StringComparison.Ordinal)),
                rule + ": WMmines' roster must fit one row whole." + Dump(box));
            Select(session, "Valley");
            box = PanelOf(session).Select(Visible).ToArray();
            Assert(box[4] == "  " + "MOONS: Vow, March, Adamance, Acidir, Alcatras, Crowd,".PadRight(58)
                && box[5] == "  " + "Faith, Gloom, Junic, Roart".PadRight(58)
                && box.All(line => !line.Contains("...", StringComparison.Ordinal)),
                rule + ": Valley's ten shown moons must wrap whole onto two rows, without the hidden Release." + Dump(box));
            Assert(PanelOf(session)[4].StartsWith("  " + Prefix("Accent") + "MOONS:", StringComparison.Ordinal),
                rule + ": the roster's label must be Accent, like a description label.");
        }

        // ---- L4 ----

        // Exactly one row is in orbit: the mod's current constellation, bracketed, with IN ORBIT in its list row;
        // its panel leaves the COST place empty and quotes no fuel.
        private static void OnlyOneInOrbit()
        {
            const string rule = "L4";
            Page page = SurveyPage();
            object session = page.Session;
            Set(session, "_moonFuelShown", true);
            string[] rows = page.Survey.Select(constellation => Row(session, constellation.Name, false)).ToArray();
            Assert(rows.Count(row => row.Contains("IN ORBIT", StringComparison.Ordinal)) == 1
                && rows.Count(row => row.Contains("[", StringComparison.Ordinal)) == 1
                && rows[2].Contains("[Valley]", StringComparison.Ordinal) && rows[2].Contains("IN ORBIT", StringComparison.Ordinal),
                rule + ": only Valley may be bracketed and IN ORBIT." + Dump(rows));

            Invoke(session, "SwitchMoonMenuFocus", 1);
            string[] box = PanelOf(session);
            Assert(box[1] == Expected(Left("ARRIVE", "Gloom", "White"), Right("MOONS", "10", "White"))
                && !Visible(box[2]).Contains("FUEL", StringComparison.Ordinal)
                && !box.Any(line => Visible(line).Contains("IN ORBIT", StringComparison.Ordinal)),
                rule + ": the current constellation's panel must leave the COST place empty, say no IN ORBIT and quote no fuel." + Dump(box));
        }

        // ---- C1 ----

        // The panel fills the moon panel's blocks: ARRIVE over WEATHER on the left (the arrival moon whole, even Experimentation's
        // fifteen letters), COST over FUEL in the middle with LOCKED in the COST place, MOONS on the right.
        private static void ConstellationArriveLeftCostMiddle()
        {
            const string rule = "S8-C1";
            WithFuelSprite(false, () => WithShip(round =>
            {
                Type weatherType = _levelType.GetField("currentWeather", Members).FieldType;
                Array levels = Array.CreateInstance(_levelType, 2);
                foreach ((int index, int id, string name, string weather) in new[] { (0, 0, "Experimentation", "None"), (1, 31, "Selector", "Eclipsed") })
                {
                    object level = LiveUnityObject(_levelType);
                    Set(level, "levelID", id);
                    Set(level, "PlanetName", name);
                    Set(level, "currentWeather", Enum.Parse(weatherType, weather));
                    levels.SetValue(level, index);
                }
                Set(round, "levels", levels);

                Page page = SurveyPage();
                object session = page.Session;
                Set(session, "_moonFuelShown", true);
                Invoke(session, "SwitchMoonMenuFocus", 1);

                Select(session, "Canyon");
                string[] box = PanelOf(session);
                Assert(box[1] == Expected(Left("ARRIVE", "Selector", "White"), Mid("COST", "$1400", "White"), Right("MOONS", "8", "White"))
                    && box[2] == Expected(Left("WEATHER", "Eclipsed", "Warning"), Mid("FUEL", "26", "White")),
                    rule + ": ARRIVE and WEATHER must stand at 2/10, COST and FUEL at 26/31, MOONS at 38/47." + Dump(box));

                Select(session, "Wasteland");
                box = PanelOf(session);
                Assert(box[1] == Expected(Left("ARRIVE", "Experimentation", "White"), Right("MOONS", "6", "White"))
                    && box[2] == Expected(Left("WEATHER", "Clear", "White"), Mid("FUEL", "6", "White")),
                    rule + ": a fifteen-letter arrival must stay whole, with a free route's COST place blank." + Dump(box));

                Select(session, "Murica");
                box = PanelOf(session);
                Assert(Visible(box[1]).IndexOf("LOCKED", StringComparison.Ordinal) == 26
                    && box[1] == Expected(Left("ARRIVE", "Repress", "White"), new[] { (24, "LOCKED", "Warning") }, Right("MOONS", "1", "White"))
                    && !Visible(box[2]).Contains("FUEL", StringComparison.Ordinal),
                    rule + ": a locked constellation must say LOCKED in the COST place, in Warning, and quote no fuel." + Dump(box));
            }));
        }

        // ---- C2 ----

        // The panel has no title row (the selected list row names the constellation) and no IN ORBIT: row 1 is the
        // ARRIVE row, row 3 is blank and the roster starts on row 4. The constellation the ship is in leaves the
        // middle block empty while its list row keeps [brackets] and IN ORBIT; a locked one keeps LOCKED.
        private static void ConstellationPanelHasNoTitleOrInOrbit()
        {
            const string rule = "S8-C2";
            Page page = SurveyPage();
            object session = page.Session;
            Set(session, "_moonFuelShown", true);
            Invoke(session, "SwitchMoonMenuFocus", 1);

            foreach (string name in new[] { "Canyon", "Valley", "Murica" })
            {
                Select(session, name);
                string[] box = PanelOf(session);
                string[] shown = box.Select(Visible).ToArray();
                Assert(shown[1].StartsWith("  ARRIVE", StringComparison.Ordinal) && shown[3].Trim().Length == 0
                    && shown[4].StartsWith("  MOONS:", StringComparison.Ordinal),
                    rule + ": " + name + "'s panel must run ARRIVE on row 1, a blank row 3 and the roster from row 4." + Dump(box));
                Assert(!shown.Any(line => line.Contains(name, StringComparison.OrdinalIgnoreCase)),
                    rule + ": the name " + name + " must appear nowhere in its panel." + Dump(box));
            }

            Select(session, "Valley");
            string[] current = PanelOf(session);
            string valley = Row(session, "Valley", false);
            Assert(valley.Substring(1, 16) == "[Valley]".PadRight(16) && valley.Substring(47, 12) == "    IN ORBIT"
                && current[1] == Expected(Left("ARRIVE", "Gloom", "White"), Right("MOONS", "10", "White"))
                && !current.Any(line => Visible(line).Contains("IN ORBIT", StringComparison.Ordinal)),
                rule + ": the current constellation keeps [Valley] and IN ORBIT in its list row, and its panel has a blank middle block." + Dump(current));

            Select(session, "Murica");
            string[] locked = PanelOf(session);
            Assert(Visible(locked[1]).IndexOf("LOCKED", StringComparison.Ordinal) == 26 && locked[1].Contains(Prefix("Warning") + "LOCKED", StringComparison.Ordinal),
                rule + ": a locked constellation's panel must still say LOCKED in the COST place, in Warning." + Dump(locked));
        }

        // ---- R1 ----

        // The first ENTER arms a constellation and says what it costs (credits now, fuel on landing at its default
        // moon); only the second ENTER routes, through the mod, once, and only when the ship can take a route.
        // ESC clears the prompt and keeps the page.
        private static void PriceShownBeforeSecondEnter()
        {
            const string rule = "R1";
            WithFuelSprite(true, () => WithFuelSystem(true, () => WithShip(round =>
            {
                Page page = SurveyPage();
                object session = page.Session;
                Invoke(session, "SwitchMoonMenuFocus", 1);
                Select(session, "Canyon");
                Set(session, "_moonFuelShown", true);
                Set(round, "inShipPhase", true);

                Invoke(session, "SubmitMoonMenuSelection");
                string armed = "ENTER AGAIN TO ROUTE TO CANYON: $1400 NOW, FUEL " + SpriteMarkup + "26 ON LANDING AT SELECTOR.";
                Assert(Text(session) == armed && Armed(session) && !Refused(session) && page.Routed.Count == 0,
                    rule + ": the first ENTER must only arm, with the price and the fuel, got [" + Text(session) + "].");
                string[] box = PanelOf(session);
                Assert(Visible(box[12]) == "  " + "ENTER AGAIN TO ROUTE TO CANYON: $1400 NOW, FUEL #26 ON".PadRight(58)
                    && Visible(box[13]) == "  " + "LANDING AT SELECTOR.".PadRight(58)
                    && box[12].StartsWith("  " + Prefix("White"), StringComparison.Ordinal)
                    && box[12].Contains(SpriteMarkup + "26", StringComparison.Ordinal),
                    rule + ": the status rows must carry the whole prompt in White, the sprite as one cell." + Dump(box));

                Invoke(session, "Back");
                Assert(Get(session, "_view").ToString() == "Moons" && Text(session) == null && !Armed(session),
                    rule + ": the first ESC must clear the prompt and stay on the page.");

                Invoke(session, "SubmitMoonMenuSelection");
                Set(round, "inShipPhase", false);
                Invoke(session, "SubmitMoonMenuSelection");
                Assert(Text(session) == "The ship cannot change route right now." && !Armed(session) && page.Routed.Count == 0,
                    rule + ": out of orbit the second ENTER must be refused in a moon route's words, got [" + Text(session) + "].");

                Set(round, "inShipPhase", true);
                Invoke(session, "SubmitMoonMenuSelection");
                Assert(Armed(session) && page.Routed.Count == 0, rule + ": ENTER must arm again before routing.");
                int rebuilds = _rebuilds;
                Invoke(session, "SubmitMoonMenuSelection");
                Assert(page.Routed.SequenceEqual(new[] { "Canyon" }) && !Armed(session) && !Refused(session)
                    && Text(session) == "Route request sent for Selector. Awaiting ship fuel authorization."
                    && _rebuilds == rebuilds + 1,
                    rule + ": the second ENTER must route Canyon through the mod once and read the moon list again, got ["
                        + Text(session) + "], routed [" + string.Join(",", page.Routed) + "].");

                page.RouteFailure = "LethalConstellations refused the route.";
                Invoke(session, "SubmitMoonMenuSelection");
                Invoke(session, "SubmitMoonMenuSelection");
                Assert(page.Routed.Count == 2 && Text(session) == page.RouteFailure,
                    rule + ": a route the mod refuses must show the mod's answer, got [" + Text(session) + "].");
            })));
        }

        // ---- R2 ----

        // A constellation the crew cannot pay for is refused at every ENTER in S4's words, in Warning, and nothing
        // is sent; with the credits it arms.
        private static void UnaffordableConstellationRefusedInS4Words()
        {
            const string rule = "R2";
            object moons = LedgerFrameRows.MoonsSession();
            Set(Invoke(moons, "GetSelectedMoonRoute"), "Price", 2200);
            LedgerFrameRows.AttachTerminal(moons, 1500);
            Invoke(moons, "SubmitMoonMenuSelection");
            string s4 = Text(moons);

            Page page = SurveyPage();
            object session = page.Session;
            Invoke(session, "SwitchMoonMenuFocus", 1);
            Select(session, "Argon");
            for (int enter = 0; enter < 2; enter++)
            {
                Invoke(session, "SubmitMoonMenuSelection");
                Assert(Text(session) == "NOT ENOUGH CREDITS: THIS ROUTE COSTS $2200, YOU HAVE $1500." && Text(session) == s4
                    && Refused(session) && !Armed(session) && page.Routed.Count == 0,
                    rule + ": ENTER " + (enter + 1) + " on Argon at $1500 must be refused like S4's moon route [" + s4 + "], got [" + Text(session) + "].");
            }
            string[] box = PanelOf(session);
            Assert(box[12].StartsWith("  " + Prefix("Warning") + "NOT ENOUGH CREDITS", StringComparison.Ordinal),
                rule + ": the refusal must be Warning." + Dump(box));

            Set(page.Terminal, "groupCredits", 2200);
            Invoke(session, "SubmitMoonMenuSelection");
            Assert(Armed(session) && Text(session) == "ENTER AGAIN TO ROUTE TO ARGON: $2200 NOW." && page.Routed.Count == 0,
                rule + ": with $2200 the same ENTER must arm, got [" + Text(session) + "].");
        }

        // ---- R3 ----

        private static void LockedConstellationRefused()
        {
            const string rule = "R3";
            Page page = SurveyPage();
            object session = page.Session;
            Invoke(session, "SwitchMoonMenuFocus", 1);
            Select(session, "Murica");
            for (int enter = 0; enter < 2; enter++)
            {
                Invoke(session, "SubmitMoonMenuSelection");
                Assert(Text(session) == "MURICA IS LOCKED." && Refused(session) && !Armed(session) && page.Routed.Count == 0,
                    rule + ": ENTER " + (enter + 1) + " on locked Murica (affordable at $1500) must be refused, got [" + Text(session) + "].");
            }
            string[] box = PanelOf(session);
            Assert(box[12].StartsWith("  " + Prefix("Warning") + "MURICA IS LOCKED.", StringComparison.Ordinal)
                && Visible(box[1]).IndexOf("LOCKED", StringComparison.Ordinal) == 26
                && box[1].Contains(Prefix("Warning") + "LOCKED", StringComparison.Ordinal),
                rule + ": the panel must say LOCKED in the COST place and the refusal in Warning." + Dump(box));
        }

        // ---- R4 ----

        // Fuel Only Travel: no constellation costs credits (blank COST in the row and the panel, no "$ NOW" in the
        // prompt, no credit refusal), and none is hidden as unaffordable.
        private static void FuelOnlyTravelShowsNoCreditCost()
        {
            const string rule = "R4";
            WithFuelSprite(false, () =>
            {
                Page page = SurveyPage(credits: 100, hideUnaffordable: true);
                object session = page.Session;
                Assert(!Names(session).Contains("Argon") && !Names(session).Contains("Canyon") && Names(session).Contains("Valley"),
                    rule + ": without Fuel Only Travel the mod's HideUnaffordable rule must drop Argon and Canyon at $100.");
                page.FuelOnlyTravel = true;
                Invoke(session, "ReadConstellationList");
                Assert(Names(session).Contains("Argon") && Names(session).Contains("Canyon"),
                    rule + ": under Fuel Only Travel nothing may be hidden as unaffordable.");

                Invoke(session, "SwitchMoonMenuFocus", 1);
                Select(session, "Canyon");
                string[] screen = ScreenOf(session);
                string canyon = screen.Select(Shown).Single(line => line.Contains("Canyon", StringComparison.Ordinal));
                Assert((bool)Get(session, "_moonFuelOnlyTravel") && canyon.Substring(47, 12).Trim().Length == 0,
                    rule + ": the Canyon row must show no credit cost, got [" + canyon + "]." + Dump(screen));
                Set(session, "_moonFuelShown", true);
                string row = Row(session, "Canyon", false);
                Assert(row.Substring(47, 6).Trim().Length == 0 && row.Substring(54, 5) == "   26",
                    rule + ": with FUEL shown COST must be blank and FUEL 26, got [" + row + "].");
                string[] box = PanelOf(session);
                Assert(!Visible(box[1]).Contains("COST", StringComparison.Ordinal) && Visible(box[1]).Contains("ARRIVE", StringComparison.Ordinal),
                    rule + ": the panel must leave the COST place empty." + Dump(box));

                Invoke(session, "SubmitMoonMenuSelection");
                Assert(Armed(session) && Text(session) == "ENTER AGAIN TO ROUTE TO CANYON: FUEL 26 ON LANDING AT SELECTOR.",
                    rule + ": at $100 the prompt must arm with the fuel alone, got [" + Text(session) + "].");
            });
        }

        // ---- R5 ----

        private static void CurrentConstellationIsNotRouted()
        {
            const string rule = "R5";
            Page page = SurveyPage();
            object session = page.Session;
            Invoke(session, "SwitchMoonMenuFocus", 1);
            Select(session, "Valley");
            for (int enter = 0; enter < 2; enter++)
            {
                Invoke(session, "SubmitMoonMenuSelection");
                Assert(Text(session) == "ALREADY IN VALLEY." && !Refused(session) && !Armed(session) && page.Routed.Count == 0,
                    rule + ": ENTER " + (enter + 1) + " on the current constellation must route nothing, got [" + Text(session) + "].");
            }
            Assert(PanelOf(session)[12].StartsWith("  " + Prefix("White") + "ALREADY IN VALLEY.", StringComparison.Ordinal),
                rule + ": the answer must be White.");
        }

        // ---- R6 ----

        // A constellation the ship cannot fuel is refused at the first ENTER, with the host gate's quote for its
        // default moon (by level id) and the gate's own words, or a moon route's when the gate gives none.
        private static void FuelShortConstellationRefused()
        {
            const string rule = "R6";
            const string denial = "NOT ENOUGH FUEL: SELECTOR NEEDS 26, THE TANK HOLDS 10.";
            Page page = SurveyPage();
            object session = page.Session;
            Invoke(session, "SwitchMoonMenuFocus", 1);
            Select(session, "Canyon");
            page.Quotes[31] = Quote(26f, false, denial);
            page.Asked.Clear();
            Invoke(session, "SubmitMoonMenuSelection");
            Assert(Text(session) == denial && Refused(session) && !Armed(session) && page.Routed.Count == 0 && page.Asked.Contains(31),
                rule + ": Canyon must be refused with the gate's words for Selector's level 31, got [" + Text(session) + "], asked ["
                    + string.Join(",", page.Asked) + "].");
            Assert(PanelOf(session)[12].StartsWith("  " + Prefix("Warning") + "NOT ENOUGH FUEL", StringComparison.Ordinal),
                rule + ": the refusal must be Warning.");

            page.Quotes[31] = Quote(26f, false, string.Empty);
            ClearQuotes(session);
            Invoke(session, "SubmitMoonMenuSelection");
            Assert(Text(session) == "Insufficient ship fuel for that route." && Refused(session) && page.Routed.Count == 0,
                rule + ": a gate refusal without words must read as a moon route's, got [" + Text(session) + "].");

            page.Quotes[31] = Quote(26f, true, string.Empty);
            ClearQuotes(session);
            Invoke(session, "SubmitMoonMenuSelection");
            Assert(Armed(session) && !Refused(session), rule + ": with the fuel the same ENTER must arm.");
        }

        // ---- R7 ----

        // A route the host would refuse at its arrival moon is refused at both ENTERs, an armed one's second
        // included, in Warning, unarmed, and nothing is sent: under a forced route to Desolation (level 41) Canyon
        // gets the moon route's own answer for Selector (level 31), and a quota-locked Selector gets the moon route's
        // words for a locked route. A locked constellation still says so first and the lock comes before the
        // credits; the forced moon routes while quota-locked, as the host lets it through.
        private static void BlockedArrivalMoonRefused()
        {
            const string rule = "R7";
            const string denial = "COMPANY ORDERS: ROUTE LOCKED TO DESOLATION. LAND THERE ONCE TO UNLOCK OTHER ROUTES.";
            WithShip(round =>
            {
                Page page = SurveyPage();
                object session = page.Session;
                Invoke(session, "SwitchMoonMenuFocus", 1);
                Set(round, "inShipPhase", true);
                FinaleRoutePolicyProxy policy = Proxy<FinaleRoutePolicyProxy>("Y4NGZCore.Modules.Routes.IFinaleRoutePolicy");
                policy.Target = 41;
                policy.Denial = denial;
                QuotaUnlockGateProxy gate = Proxy<QuotaUnlockGateProxy>("Y4NGZCore.Modules.Quota.IQuotaUnlockGate");
                gate.LockedMoons = new[] { "Selector", "Desolation" };

                Select(session, "Canyon");
                Invoke(session, "SubmitMoonMenuSelection");
                Assert(Armed(session), rule + ": without a lock Canyon must arm, got [" + Text(session) + "].");
                WithCapability("FinaleRoutePolicy", policy, () =>
                {
                    string moonRoute = MoonRouteAnswer(page.Terminal, 31);
                    Assert(moonRoute == denial, rule + ": the moon route to Selector must answer with the lock's words, got [" + moonRoute + "].");
                    for (int enter = 0; enter < 2; enter++)
                    {
                        Invoke(session, "SubmitMoonMenuSelection");
                        Assert(Text(session) == moonRoute && Refused(session) && !Armed(session) && page.Routed.Count == 0,
                            rule + ": " + (enter == 0 ? "the armed second ENTER" : "a first ENTER") + " on Canyon under a forced route to Desolation"
                                + " must be refused like the moon route to Selector, got [" + Text(session) + "], routed ["
                                + string.Join(",", page.Routed) + "].");
                    }
                    Assert(PanelOf(session)[12].StartsWith("  " + Prefix("Warning") + "COMPANY ORDERS", StringComparison.Ordinal),
                        rule + ": the refusal must be Warning." + Dump(PanelOf(session)));

                    Select(session, "Argon");
                    Invoke(session, "SubmitMoonMenuSelection");
                    Assert(Text(session) == denial && Refused(session),
                        rule + ": the lock must come before Argon's credits ($2200 at $1500), got [" + Text(session) + "].");
                    Select(session, "Murica");
                    Invoke(session, "SubmitMoonMenuSelection");
                    Assert(Text(session) == "MURICA IS LOCKED.", rule + ": a locked constellation must still say so first, got [" + Text(session) + "].");
                    WithCapability("QuotaUnlocks", gate, () =>
                    {
                        Select(session, "Dungeon");
                        Invoke(session, "SubmitMoonMenuSelection");
                        Assert(Armed(session) && !Refused(session) && Text(session).StartsWith("ENTER AGAIN TO ROUTE TO DUNGEON", StringComparison.Ordinal),
                            rule + ": Dungeon, landing on the forced Desolation, must arm though Desolation is quota-locked, got [" + Text(session) + "].");
                    });
                });

                Select(session, "Canyon");
                Invoke(session, "SubmitMoonMenuSelection");
                Assert(Armed(session), rule + ": with the lock gone Canyon must arm again, got [" + Text(session) + "].");
                WithCapability("QuotaUnlocks", gate, () =>
                {
                    string locked = MoonRouteText("RouteLocked", "Selector", 31);
                    Assert(locked == "That route is currently unavailable.", rule + ": a moon route's locked words, got [" + locked + "].");
                    for (int enter = 0; enter < 2; enter++)
                    {
                        Invoke(session, "SubmitMoonMenuSelection");
                        Assert(Text(session) == locked && Refused(session) && !Armed(session) && page.Routed.Count == 0,
                            rule + ": " + (enter == 0 ? "the armed second ENTER" : "a first ENTER") + " on Canyon with Selector quota-locked must be"
                                + " refused in a moon route's words [" + locked + "], got [" + Text(session) + "], routed ["
                                + string.Join(",", page.Routed) + "].");
                    }
                    Assert(PanelOf(session)[12].StartsWith("  " + Prefix("Warning") + "That route", StringComparison.Ordinal),
                        rule + ": the refusal must be Warning." + Dump(PanelOf(session)));
                    Select(session, "Wasteland");
                    Invoke(session, "SubmitMoonMenuSelection");
                    Assert(Armed(session), rule + ": Wasteland, landing on an open moon, must still arm, got [" + Text(session) + "].");
                });
            });
        }

        // ---- R8 ----

        // As host the mod's call runs vanilla's ChangeLevelServerRpc at once, so the second ENTER says the autopilot
        // is routing only when the ship is travelling after the call; when a host prefix refused the level change the
        // ship stays in orbit and the answer is a moon route's declined route. A client's answer is R1's.
        private static void HostSaysRoutedOnlyWhenTheShipMoves()
        {
            const string rule = "R8";
            WithShip(round =>
            {
                Page page = SurveyPage();
                object session = page.Session;
                Invoke(session, "SwitchMoonMenuFocus", 1);
                Select(session, "Canyon");
                Set(round, "inShipPhase", true);
                SetServer(round, true);

                Invoke(session, "SubmitMoonMenuSelection");
                Invoke(session, "SubmitMoonMenuSelection");
                string declined = MoonRouteText("RouteRejected", "Selector", -1);
                Assert(page.Routed.SequenceEqual(new[] { "Canyon" }) && !Armed(session) && !Refused(session)
                    && Text(session) == declined && declined == "That route was declined by a terminal or progression rule.",
                    rule + ": a host route that leaves the ship in orbit must answer as a declined moon route [" + declined + "], got ["
                        + Text(session) + "].");

                page.OnRoute = () => Set(round, "travellingToNewLevel", true);
                Invoke(session, "SubmitMoonMenuSelection");
                Invoke(session, "SubmitMoonMenuSelection");
                Assert(page.Routed.Count == 2 && Text(session) == MoonRouteText("Success", "Selector", -1)
                    && Text(session) == "Autopilot routing to Selector.",
                    rule + ": a host route that sets the ship travelling must say the autopilot is routing, got [" + Text(session) + "].");
            });
        }

        // ---- K2 ----

        // Opened by one of the mod's words the page opens on the constellation list, its cursor on the current
        // constellation; by MOONS it opens on the moon list; without the mod's list a mod word opens S4's page.
        private static void ModWordOpensOnConstellationList()
        {
            const string rule = "K2";
            Page page = SurveyPage();
            object session = page.Session;
            PropertyInfo word = _sessionType.GetProperty("MoonsOpenedByConstellationWord", Members);
            word.SetValue(session, true);
            Invoke(session, "OpenMoons");
            string[] screen = ScreenOf(session);
            Assert(Get(session, "_moonMenuFocus").ToString() == "Constellations" && SelectedName(session) == "Valley"
                && screen[2] == " " + PaletteText("VALLEY MOONS", "Accent") + "   <u>" + PaletteText("CONSTELLATIONS", "White") + "</u>"
                && Shown(screen[7]).Contains("[Valley]", StringComparison.Ordinal) && screen[7].Contains("<mark=", StringComparison.Ordinal),
                rule + ": the mod's word must open the constellation list on Valley." + Dump(screen));

            word.SetValue(session, false);
            Invoke(session, "OpenMoons");
            Assert(Get(session, "_moonMenuFocus").ToString() == "Moons"
                && ScreenOf(session)[2] == " <u>" + PaletteText("VALLEY MOONS", "White") + "</u>   " + PaletteText("CONSTELLATIONS", "Accent"),
                rule + ": MOONS must open the moon list." + Dump(ScreenOf(session)));

            page.Snapshot = null;
            word.SetValue(session, true);
            Invoke(session, "OpenMoons");
            Assert(Get(session, "_moonMenuFocus").ToString() == "Moons" && ScreenOf(session)[2].Length == 0,
                rule + ": a mod word without the mod's list must open S4's page." + Dump(ScreenOf(session)));
        }

        // ---- N1 ----

        // Without LethalConstellations (the real bridge, no seams) the page OpenMoons draws is S4's byte for byte,
        // even when opened by a mod word: line 2 blank, S4's footer, and LEFT/RIGHT change nothing.
        private static void WithoutTheModThePageIsS4()
        {
            const string rule = "N1";
            object s4 = LedgerFrameRows.MoonsSession();
            Set(s4, "_selectedMoonIndex", 0);
            LedgerFrameRows.AttachTerminal(s4, 1500);
            string expected = LedgerFrameRows.Raw(s4);

            object opened = LedgerFrameRows.MoonsSession();
            LedgerFrameRows.AttachTerminal(opened, 1500);
            _sessionType.GetProperty("MoonsOpenedByConstellationWord", Members).SetValue(opened, true);
            Invoke(opened, "OpenMoons");
            string actual = LedgerFrameRows.Raw(opened);
            string[] lines = Split(actual);
            Assert(actual == expected, rule + ": the page must be S4's byte for byte." + Dump(lines) + Dump(Split(expected)));
            Assert(lines[2].Length == 0 && lines[28] == (string)Invoke(null, "MoonKeyHintFooter", true)
                && !actual.Contains("CONSTELLATIONS", StringComparison.Ordinal) && !actual.Contains("<u>", StringComparison.Ordinal),
                rule + ": no tabs, and S4's three-key footer." + Dump(lines));

            foreach (int direction in new[] { 1, -1 })
            {
                Invoke(opened, "SwitchPanel", direction);
                Assert(LedgerFrameRows.Raw(opened) == expected && Get(opened, "_moonMenuFocus").ToString() == "Moons",
                    rule + ": " + (direction > 0 ? "RIGHT" : "LEFT") + " must change nothing without the mod.");
            }
        }

        // ---- H1 ----

        // A moon the mod keeps hidden is neither named nor counted: Argon hides its only moon, so its list row and
        // panel count 0, its panel has no MOONS: row, and it stays listed and routable (price, arrival).
        private static void HiddenMoonsAreNeitherNamedNorCounted()
        {
            const string rule = "2095-W1-H1";
            Page page = SurveyPage();
            object session = page.Session;
            Set(session, "_moonFuelShown", true);
            Assert(Names(session).Contains("Argon"), rule + ": a constellation whose every moon is hidden must stay listed.");
            string argon = Row(session, "Argon", false);
            Assert(argon.Substring(18, 5) == "    0" && argon.Substring(25, 15) == "Xenphir".PadRight(15),
                rule + ": Argon's list row must count 0 moons and keep its arrival, got [" + argon + "].");

            Invoke(session, "SwitchMoonMenuFocus", 1);
            Select(session, "Argon");
            string[] box = PanelOf(session);
            Assert(box[1] == Expected(Left("ARRIVE", "Xenphir", "White"), Mid("COST", "$2200", "White"), Right("MOONS", "0", "White"))
                && !box.Any(line => Visible(line).Contains("MOONS:", StringComparison.Ordinal)),
                rule + ": Argon's panel must count 0 and carry no MOONS: row." + Dump(box));
        }

        // ---- H2 ----

        // The roster names the shown moons only; with none, it has no MOONS: row and the info text starts at the
        // top, without the blank separator that otherwise follows the roster.
        private static void RosterLeavesOutHiddenMoons()
        {
            const string rule = "2095-W1-H2";
            Cons[] survey = Survey();
            Cons valley = survey.Single(constellation => constellation.Name == "Valley");
            Cons argon = survey.Single(constellation => constellation.Name == "Argon");

            var rows = (List<(string Text, int LabelLength)>)Invoke(null, "BuildConstellationRoster", Live(valley, false, "Lush moons."));
            Assert(rows.Count == 4 && rows[0].Text.StartsWith("MOONS: Vow, March", StringComparison.Ordinal) && rows[0].LabelLength == 6
                && rows.Take(2).All(row => !row.Text.Contains("Release", StringComparison.Ordinal))
                && rows[1].Text.TrimEnd() == "Faith, Gloom, Junic, Roart" && rows[2].Text.Length == 0 && rows[3].Text.TrimEnd() == "Lush moons.",
                rule + ": Valley's roster must leave out Release and keep the blank row before the info text, got ["
                    + string.Join("|", rows.Select(row => row.Text)) + "].");

            rows = (List<(string Text, int LabelLength)>)Invoke(null, "BuildConstellationRoster", Live(argon, false, "Lush moons."));
            Assert(rows.Count == 1 && rows[0].Text.TrimEnd() == "Lush moons." && rows[0].LabelLength == 0,
                rule + ": a constellation with every moon hidden must start its info text on the first row, got ["
                    + string.Join("|", rows.Select(row => row.Text)) + "].");

            rows = (List<(string Text, int LabelLength)>)Invoke(null, "BuildConstellationRoster", Live(argon, false, string.Empty));
            Assert(rows.Count == 0, rule + ": a constellation with every moon hidden and no info text must have no roster rows.");
        }

        // ---- F1 ----

        // A client's route request waits on the host's authorization: with the fuel system off, no fuel is named.
        private static void RequestSentWithoutFuelSaysShipAuthorization()
        {
            const string rule = "2095-W1-F1";
            WithFuelSystem(false, () =>
            {
                string text = MoonRouteText("RequestSent", "Selector", -1);
                Assert(text == "Route request sent for Selector. Awaiting ship authorization.",
                    rule + ": with the fuel system off the request must await ship authorization, got [" + text + "].");
            });
        }

        // ---- F2 ----

        // With the fuel system on the host's fuel gate is what the request waits on, and the line says so.
        private static void RequestSentWithFuelSaysShipFuelAuthorization()
        {
            const string rule = "2095-W1-F2";
            WithFuelSystem(true, () =>
            {
                string text = MoonRouteText("RequestSent", "Selector", -1);
                Assert(text == "Route request sent for Selector. Awaiting ship fuel authorization.",
                    rule + ": with the fuel system on the request must await ship fuel authorization, got [" + text + "].");
            });
        }

        // ---- fixtures ----

        private sealed class Cons
        {
            internal string Name;
            internal string[] Moons;
            internal string[] Hidden;
            internal string Arrive;
            internal int Level;
            internal int Price;
            internal float Fuel;
            internal bool Locked;
        }

        private sealed class Page
        {
            internal object Session;
            internal object Terminal;
            internal Cons[] Survey;
            internal object Snapshot;
            internal bool FuelOnlyTravel;
            internal string RouteFailure;
            // Runs inside the route call, as the host's own ChangeLevelServerRpc would.
            internal Action OnRoute;
            internal readonly List<string> Routed = new List<string>();
            internal readonly List<int> Asked = new List<int>();
            internal readonly Dictionary<int, object> Quotes = new Dictionary<int, object>();
        }

        private static Cons C(string name, int level, int price, float fuel, string arrive, params string[] moons)
            => new Cons { Name = name, Level = level, Price = price, Fuel = fuel, Arrive = arrive, Moons = moons };

        // The S0 survey as the approved mock lists it (s5_mock.py CONS): the mod's order, the nine constellations
        // without moons left out, Murica locked. Level ids stand in for each default moon's; fuel is its whole bill.
        // Valley keeps Release hidden and Argon hides its only moon, as the mod's stayHiddenMoons does.
        private static Cons[] Survey()
        {
            Cons[] survey =
            {
                C("Wasteland", 0, 0, 6, "Experimentation", "Experimentation", "Hyve", "Dreck", "Dune", "Fission-C", "Trite"),
                C("Canyon", 31, 1400, 26, "Selector", "Assurance", "Offense", "Descent", "Berunah", "Empra", "Etern", "Selector", "Utril"),
                C("Valley", 30, 220, 18, "Gloom", "Vow", "March", "Adamance", "Acidir", "Alcatras", "Crowd", "Faith", "Gloom", "Junic", "Release", "Roart"),
                C("Argon", 34, 2200, 34, "Xenphir", "Xenphir"),
                C("Duck", 40, 1271, 26, "Duckstroid-14", "Duckstroid-14", "Spine"),
                C("Dungeon", 41, 510, 26, "Desolation", "Cosmocos", "Desolation"),
                C("Marsh", 42, 1500, 34, "Artifice", "Artifice", "Galetry", "Narcotic"),
                C("Murica", 43, 1250, 34, "Repress", "Repress"),
                C("Ocean", 44, 1200, 6, "Demetrica", "Atlantica", "Demetrica", "Gratar", "Thalasso"),
                C("Rocky", 45, 0, 18, "Calist", "Embrion", "Asteroid-13", "Calist", "Cubatres", "Hyx", "Oldred"),
                C("Tundra", 46, 650, 26, "Polarus", "Rend", "Dine", "Titan", "Extort", "Filitrios", "Motra", "Polarus"),
                C("Unknown", 47, 0, 34, "End", "End"),
                C("WMcarnival", 48, 1600, 34, "Carnate", "Carnate"),
                C("WMfacilities", 32, 360, 26, "Dormant", "Dormant", "Vindict"),
                C("WMlabs", 49, 2100, 34, "Glimmer", "Centrus", "Glimmer", "Glace"),
                C("WMmines", 33, 280, 18, "Infernis", "Chasm", "Core", "Infernis", "Lecaro", "Researcher_6_x1753B"),
                C("WMsewer", 50, 0, 6, "Heap", "Heap"),
            };
            survey.Single(constellation => constellation.Name == "Murica").Locked = true;
            survey.Single(constellation => constellation.Name == "Valley").Hidden = new[] { "Release" };
            survey.Single(constellation => constellation.Name == "Argon").Hidden = new[] { "Xenphir" };
            return survey;
        }

        // The MOONS page over LedgerFrameRows' moon fixture, reading the survey through the seams, with the mod's
        // list read once as OpenMoons does.
        private static Page SurveyPage(string current = "Valley", int credits = 1500, bool hideUnaffordable = false)
        {
            LoadProduction();
            LedgerFrameRows.LoadProduction();
            var page = new Page { Survey = Survey() };
            page.Snapshot = Snapshot(page.Survey, current, hideUnaffordable);
            foreach (Cons constellation in page.Survey)
                page.Quotes[constellation.Level] = Quote(constellation.Fuel, true, string.Empty);

            page.Session = LedgerFrameRows.MoonsSession();
            page.Terminal = LedgerFrameRows.AttachTerminal(page.Session, credits);
            Type snapshotType = Bridge().GetNestedType("LiveSnapshot", Members);
            Type quoteType = _assembly.GetType("Y4NGZCompany.ShipSystems.Fuel.ShipFuelQuote", true);
            object missing = Activator.CreateInstance(quoteType);
            SetSeam(page.Session, "_constellationSnapshotSource",
                Generic(nameof(From), snapshotType, (Func<object>)(() => page.Snapshot)));
            SetSeam(page.Session, "_levelFuelQuoteSource",
                Generic(nameof(Lookup), quoteType, (Func<int, object>)(level =>
                {
                    page.Asked.Add(level);
                    return page.Quotes.TryGetValue(level, out object quote) ? quote : missing;
                })));
            SetSeam(page.Session, "_fuelOnlyTravelSource", (Func<bool>)(() => page.FuelOnlyTravel));
            SetSeam(page.Session, "_constellationRouteCall", (Func<string, string>)(name =>
            {
                page.Routed.Add(name);
                page.OnRoute?.Invoke();
                return page.RouteFailure;
            }));
            Invoke(page.Session, "ReadConstellationList");
            return page;
        }

        /// <summary>The survey page for MoonMenuFormatRows' header row, on either list.</summary>
        internal static object SurveySession(bool constellationsOpen)
        {
            object session = SurveyPage().Session;
            if (constellationsOpen)
                Invoke(session, "SwitchMoonMenuFocus", 1);
            return session;
        }

        private static object Snapshot(Cons[] survey, string current, bool hideUnaffordable)
        {
            Type live = Bridge().GetNestedType("LiveConstellation", Members);
            IList constellations = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(live));
            foreach (Cons constellation in survey)
                constellations.Add(Live(constellation, constellation.Name == current, string.Empty));
            return Activator.CreateInstance(Bridge().GetNestedType("LiveSnapshot", Members), Members, null,
                new object[] { constellations, current, hideUnaffordable, "constellations" }, null);
        }

        private static object Live(Cons constellation, bool isCurrent, string infoText)
        {
            return Activator.CreateInstance(Bridge().GetNestedType("LiveConstellation", Members), Members, null, new object[]
            {
                constellation.Name, constellation.Moons, constellation.Hidden, constellation.Price, false, constellation.Locked,
                constellation.Arrive, constellation.Level, isCurrent, true, false, false,
                infoText, null,
            }, null);
        }

        private static object Quote(float fuel, bool affordable, string denial)
            => Activator.CreateInstance(_assembly.GetType("Y4NGZCompany.ShipSystems.Fuel.ShipFuelQuote", true), Members, null,
                new object[] { true, affordable, false, affordable ? 200f : 10f, 200f, 0f, 0f, fuel, "route", "system", "system", denial }, null);

        // The seams' delegate types name DLL-internal types, so they are built by generic instantiation.
        private static Func<T> From<T>(Func<object> source) => () => (T)source();

        private static Func<int, T> Lookup<T>(Func<int, object> source) => key => (T)source(key);

        private static Delegate Generic(string method, Type type, object source)
            => (Delegate)typeof(ConstellationPageRows).GetMethod(method, Members).MakeGenericMethod(type).Invoke(null, new[] { source });

        private static void SetSeam(object session, string field, Delegate value)
            => _sessionType.GetField(field, Members).SetValue(session, value);

        // A live StartOfRound for the ship-side route checks (MoonsColumnRows.WithCurrentRoute's fixture).
        private static void WithShip(Action<object> test)
        {
            WithCurrentRoute(30, () =>
            {
                Type roundType = _levelType.Assembly.GetType("StartOfRound", true);
                FieldInfo instance = roundType.GetField("Instance", Members) ?? roundType.GetField("<Instance>k__BackingField", Members);
                test(instance.GetValue(null));
            });
        }

        // The host flag through NetworkBehaviour.IsServer's own setter (an auto-property in the shipped NGO), which
        // the page's StartOfRound.IsServer reads.
        private static void SetServer(object round, bool server)
        {
            for (Type type = round.GetType(); type != null; type = type.BaseType)
            {
                PropertyInfo flag = type.GetProperty("IsServer", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (flag == null)
                    continue;
                Assert(flag.CanWrite, "NetworkBehaviour.IsServer must be settable.");
                flag.SetValue(round, server);
                return;
            }
            throw new Exception("StartOfRound must have an IsServer flag.");
        }

        private static bool _fuelSystemOn;

        // Runs `test` with the ship's fuel state fixed: the answer ShipSystemsController.IsFuelSystemEnabled gives
        // ShipSystemsApi, which the terminal header and the route words both ask. No controller or lobby exists here.
        private static void WithFuelSystem(bool enabled, Action test)
        {
            LoadProduction();
            var harmony = new Harmony("Y4NGZCompany.Tests.ConstellationPageRows.FuelSystem");
            harmony.Patch(_assembly.GetType("Y4NGZCompany.ShipSystems.Layout.ShipSystemsController", true).GetMethod("IsFuelSystemEnabled", Members),
                prefix: new HarmonyMethod(typeof(ConstellationPageRows), nameof(FuelSystemAnswer)));
            _fuelSystemOn = enabled;
            try
            {
                test();
            }
            finally
            {
                harmony.UnpatchSelf();
            }
        }

        private static bool FuelSystemAnswer(ref bool __result)
        {
            __result = _fuelSystemOn;
            return false;
        }

        // Publishes `service` in the loaded Core under ModuleCapabilities.<capability> for the test, as Monitor
        // Takeover publishes its route lock and quota gate, then puts back what was there.
        private static void WithCapability(string capability, object service, Action test)
        {
            Assembly core = Assembly.Load("Y4NGZCore");
            Type registry = core.GetType("Y4NGZCore.Modules.ModuleCapabilityRegistry", true);
            string key = (string)core.GetType("Y4NGZCore.Modules.ModuleCapabilities", true).GetField(capability).GetRawConstantValue();
            object previous = registry.GetMethod("Get").MakeGenericMethod(typeof(object)).Invoke(null, new object[] { key });
            registry.GetMethod("Register").Invoke(null, new[] { key, service });
            try
            {
                test();
            }
            finally
            {
                registry.GetMethod("Unregister").Invoke(null, new[] { key, service });
                if (previous != null)
                    registry.GetMethod("Register").Invoke(null, new[] { key, previous });
            }
        }

        private static T Proxy<T>(string contract) where T : DispatchProxy
            => (T)typeof(DispatchProxy).GetMethod(nameof(DispatchProxy.Create), Type.EmptyTypes)
                .MakeGenericMethod(Assembly.Load("Y4NGZCore").GetType(contract, true), typeof(T)).Invoke(null, null);

        // The moon route's own answer for a route to `levelId` (MoonDataProvider.AttemptRoute on a live route), a
        // refusal before vanilla's purchase step. Needs WithShip's StartOfRound.
        private static string MoonRouteAnswer(object terminal, int levelId)
        {
            object[] arguments = { terminal, LiveRoute(levelId, levelId, true), null };
            object result = _assembly.GetType("Y4NGZCompany.ShipSystems.ShipTerminal.MoonDataProvider", true)
                .GetMethod("AttemptRoute", Members).Invoke(null, arguments);
            Assert(result.ToString() == "RouteLocked", "the moon route to level " + levelId + " must be refused as locked, got " + result + ".");
            return (string)arguments[2];
        }

        // A moon route's words for `result` (MoonDataProvider.RouteResultToText by destination name).
        private static string MoonRouteText(string result, string destination, int levelId)
        {
            Type resultType = _assembly.GetType("Y4NGZCompany.ShipSystems.ShipTerminal.RouteResult", true);
            return (string)_assembly.GetType("Y4NGZCompany.ShipSystems.ShipTerminal.MoonDataProvider", true)
                .GetMethod("RouteResultToText", Members, null, new[] { resultType, typeof(string), typeof(int) }, null)
                .Invoke(null, new object[] { Enum.Parse(resultType, result), destination, levelId });
        }

        private static Type Bridge() => _assembly.GetType(BridgeTypeName, true);

        private static object Get(object value, string field) => value.GetType().GetField(field, Members).GetValue(value);

        private static string NameOf(object constellation)
            => (string)constellation.GetType().GetProperty("Name", Members).GetValue(constellation);

        private static List<string> Names(object session)
            => ((IList)Get(session, "_listedConstellations")).Cast<object>().Select(NameOf).ToList();

        private static string SelectedName(object session) => Names(session)[(int)Get(session, "_selectedListedConstellation")];

        private static void Select(object session, string name)
        {
            int index = Names(session).IndexOf(name);
            Assert(index >= 0, name + " must be listed.");
            Set(session, "_selectedListedConstellation", index);
        }

        // One constellation row as FormatConstellationRow draws it.
        private static string Row(object session, string name, bool colorize)
        {
            object constellation = ((IList)Get(session, "_listedConstellations")).Cast<object>().Single(value => NameOf(value) == name);
            return (string)Invoke(session, "FormatConstellationRow", constellation, colorize);
        }

        private static string[] PanelOf(object session)
            => ((IList)Invoke(session, "BuildMoonDetailBoxLines")).Cast<object>().Select(PanelText).ToArray();

        private static string Text(object session) => (string)Get(session, "_lastResultText");

        private static bool Armed(object session) => (bool)Get(session, "_constellationRouteArmed");

        private static bool Refused(object session) => (bool)Get(session, "_moonResultIsRefusal");

        private static void ClearQuotes(object session) => ((IDictionary)Get(session, "_fuelQuotes")).Clear();

        private static string Prefix(string role) => PaletteText("X", role).Split('X')[0];

        // The screen a player sees after the page redraws, raw (colour, mark and underline tags kept).
        private static string[] ScreenOf(object session)
        {
            Invoke(session, "Render");
            return Split(LedgerFrameRows.Raw(session));
        }

        private static string[] Split(string text) => text.Replace("\r", string.Empty).Split('\n');

        // Visible text: colour, mark and underline tags removed, the fuel sprite as its one cell.
        private static string Shown(string text)
            => Regex.Replace(text.Replace(SpriteMarkup, "#"), "</?(?:mark|color|u)(?:=[^>]*)?>", string.Empty);

        private static bool IsRule(string line) => line.Length == 60 && line.All(character => character == '─' || character == '-');

        private static string Dump(string[] lines)
            => Environment.NewLine + string.Join(Environment.NewLine, lines.Select((line, index) => index.ToString("00") + "|" + line));
    }

    /// <summary>Monitor Takeover's forced route as Core's finale contract sees it: every route but <see cref="Target"/>'s is refused.</summary>
    public class FinaleRoutePolicyProxy : DispatchProxy
    {
        internal int Target;
        internal string Denial;

        protected override object Invoke(MethodInfo method, object[] arguments)
        {
            switch (method.Name)
            {
                case "get_IsFinaleActive":
                    return true;
                case "TryGetForcedRoute":
                    arguments[0] = Target;
                    arguments[1] = "ASSIGNED ROUTE";
                    return true;
                case "ShouldBlockRouteAttempt":
                    return (int)arguments[0] != Target;
                case "GetRouteDenialText":
                    return (int)arguments[0] != Target ? Denial : string.Empty;
            }
            throw new NotSupportedException("Unexpected finale route operation: " + method.Name);
        }
    }

    /// <summary>A quota milestone that still holds back the moons in <see cref="LockedMoons"/>, and nothing else.</summary>
    public class QuotaUnlockGateProxy : DispatchProxy
    {
        internal string[] LockedMoons;

        protected override object Invoke(MethodInfo method, object[] arguments)
        {
            switch (method.Name)
            {
                case "IsFeatureUnlocked":
                    return (string)arguments[0] != "moon" || Array.IndexOf(LockedMoons, (string)arguments[1]) < 0;
                case "TryGetUnlockQuota":
                    arguments[2] = 0;
                    return false;
            }
            throw new NotSupportedException("Unexpected quota gate operation: " + method.Name);
        }
    }
}
