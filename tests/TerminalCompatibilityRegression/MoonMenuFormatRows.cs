using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using static Y4NGZCompany.Tests.TerminalCompatibilityRegression.MoonsColumnRows;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    /// <summary>
    /// #1904 S4: one row per rule of the MOONS page's single value format. Each row builds its own fixture and
    /// fails when its rule is taken out of the source.
    /// Value rows are read by their visible page columns: label/value at 2/10 (RISK, WEATHER), 26/31 (COST, FUEL)
    /// and 38/47 (REWARD, SECURITY); the moon list is NAME 1, WEATHER 17, CONTRACT 29, RISK 41, COST 47, FUEL 54.
    /// </summary>
    internal static class MoonMenuFormatRows
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const string Ns = "Y4NGZCompany.ShipSystems.";

        private static string _weatherOverride;

        internal static void Run()
        {
            var failures = new List<string>();
            Check("[1904-S4-F1 HeaderAndPanelGlyphsTouchTheirNumbers]", HeaderAndPanelGlyphsTouchTheirNumbers, failures);
            Check("[1904-S4-F2 EveryPanelValueHasAWordLabel]", EveryPanelValueHasAWordLabel, failures);
            Check("[1904-S4-F3 ZeroCostAndZeroFuelAreBlank]", ZeroCostAndZeroFuelAreBlank, failures);
            Check("[1904-S4-F4 CurrentMoonSaysInOrbit]", CurrentMoonSaysInOrbit, failures);
            Check("[1904-S4-F6 NoAssignmentFlagBlanksTheContract]", NoAssignmentFlagBlanksTheContract, failures);
            Check("[1904-S4-F7 ListColumnsNeverCutTheirWords]", ListColumnsNeverCutTheirWords, failures);
            Check("[1904-S4-F8 TableHeaderIsAccent]", TableHeaderIsAccent, failures);
            Check("[1904-S4-F9 CompanyShowsNoRisk]", CompanyShowsNoRisk, failures);
            Check("[1904-S4-F10 CatalogueNumberPrefixIsDropped]", CatalogueNumberPrefixIsDropped, failures);
            Check("[1904-S4-F11 UnaffordableRouteIsRefusedAtFirstEnter]", UnaffordableRouteIsRefusedAtFirstEnter, failures);
            Check("[1904-S4-R1 LabelsAreAccentValuesAreWhite]", LabelsAreAccentValuesAreWhite, failures);
            Check("[1904-S4-R2 ValuesKeepFixedPlaces]", ValuesKeepFixedPlaces, failures);
            Check("[1904-S4-R3 DescriptionAndBriefRenderWhole]", DescriptionAndBriefRenderWhole, failures);
            Check("[1904-S4-R3b DescriptionLabelNeverOutrunsItsFirstLine]", DescriptionLabelNeverOutrunsItsFirstLine, failures);
            Check("[1904-S8-R1 RiskWeatherLeftCostFuelMiddle]", RiskWeatherLeftCostFuelMiddle, failures);
            Check("[1904-S8-R2 LongestValuesAreWhole]", LongestValuesAreWhole, failures);
            Check("[1904-S8-R3 BlankRowsSeparateBriefAndDescription]", BlankRowsSeparateBriefAndDescription, failures);
            Check("[1904-S8-R4 PanelHasNoTitleOrInOrbit]", PanelHasNoTitleOrInOrbit, failures);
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
                failures.Add(row + " " + exception.GetBaseException().Message);
            }
        }

        // ---- fixtures ----

        private static Type QuoteType() => _assembly.GetType(Ns + "Fuel.ShipFuelQuote", true);

        private static object Quote(bool affordable, float entry, float moon)
            => Activator.CreateInstance(QuoteType(), Members, null,
                new object[] { true, affordable, false, affordable ? 200f : 10f, 200f, 0f, entry, moon, "route", "system", "system", "" }, null);

        private static int RouteIndexOf(object route) => (int)_routeType.GetField("RouteIndex", Members).GetValue(route);

        private static object LevelOf(object route) => _routeType.GetField("Level", Members).GetValue(route);

        private static void SetQuote(object session, int routeIndex, object quote)
            => ((IDictionary)_sessionType.GetField("_fuelQuotes", Members).GetValue(session))[routeIndex] = quote;

        // A detail-box session for one route; `fuel` is the route's whole fuel bill, or null for no fuel column.
        private static object Detail(object route, float? fuel = null, bool affordable = true)
        {
            object session = NewDetailSession(route, fuel.HasValue);
            if (fuel.HasValue)
                SetQuote(session, RouteIndexOf(route), Quote(affordable, 0f, fuel.Value));
            return session;
        }

        private static string[] Box(object session)
            => ((IList)Invoke(session, "BuildMoonDetailBoxLines")).Cast<object>().Select(PanelText).ToArray();

        // One moon list row: the page's own FormatMoonPanelRouteLine, plain text.
        private static string ListRow(object route, float? fuel = null, bool current = false, bool contracts = true)
        {
            object session = NewSession(priced: true, contracts: contracts, fuel: fuel.HasValue);
            if (fuel.HasValue)
                SetQuote(session, RouteIndexOf(route), Quote(true, 0f, fuel.Value));
            return (string)Invoke(session, "FormatMoonPanelRouteLine", route, current, false);
        }

        private static void SetWeather(object route, string weather)
        {
            object level = LevelOf(route);
            Type weatherType = _levelType.GetField("currentWeather", Members).FieldType;
            Set(level, "currentWeather", Enum.Parse(weatherType, weather));
        }

        private static string Prefix(string role) => PaletteText("X", role).Split('X')[0];

        private static string[] ScreenLines(object session)
            => ((string)Invoke(session, "BuildScreenText", new object[] { null })).Replace("\r", string.Empty).Split('\n');

        private static string Body(string boxLine) => Visible(boxLine).Substring(2);

        private static void AssertAt(string rule, string boxLine, string label, int labelColumn, string value, int valueColumn)
        {
            string visible = Visible(boxLine);
            Assert(visible.Length == 60 && visible.IndexOf(label, StringComparison.Ordinal) == labelColumn
                && visible.Substring(valueColumn).StartsWith(value, StringComparison.Ordinal),
                rule + ": " + label + " must start at page column " + labelColumn + " and its value [" + value + "] at "
                    + valueColumn + ", got [" + visible + "].");
        }

        private static void AssertBlank(string rule, string boxLine, int from, int width, string place)
            => Assert(Visible(boxLine).Substring(from, width).Trim().Length == 0,
                rule + ": the " + place + " place must be empty, got [" + Visible(boxLine) + "].");

        // The CONTRACT cell of a moon list row, found from the header (the column moves with the others).
        private static string ContractCell(object session, string name, int routeIndex)
        {
            int column = ((string)Invoke(session, "FormatMoonPanelHeader")).IndexOf("CONTRACT", StringComparison.Ordinal);
            return Row(session, name, routeIndex).Substring(column, 11);
        }

        // ---- F1 ----

        // Lawson: no space between a glyph and its number, everywhere. The header draws the plain "$" credit mark
        // and the fuel sprite touching its number (the text fallback keeps its word and one space); the panel
        // shows FUEL, a space, then the sprite touching the number.
        private static void HeaderAndPanelGlyphsTouchTheirNumbers()
        {
            const string rule = "F1";
            LoadProduction();
            MethodInfo header = _assembly.GetType(Ns + "ShipTerminal.TerminalText", true).GetMethod("Header", Members);
            WithFuelSprite(true, () =>
            {
                string visible = Visible((string)header.Invoke(null, new object[] { "FORTUNE-93 // MOONS", 60, "100" }));
                Assert(visible.Length == 60 && visible.EndsWith("$60  #100 ", StringComparison.Ordinal),
                    rule + ": the header status must read '$60  <sprite>100' with the sprite touching its number, got [" + visible + "].");
            });
            WithFuelSprite(false, () =>
            {
                string visible = Visible((string)header.Invoke(null, new object[] { "FORTUNE-93 // MOONS", 60, "100" }));
                Assert(visible.Length == 60 && visible.EndsWith("$60  FUEL 100 ", StringComparison.Ordinal),
                    rule + ": without the sprite the header keeps the word and one space ('$60  FUEL 100'), got [" + visible + "].");
            });
            WithFuelSprite(true, () =>
            {
                string[] box = Box(Detail(ContractRoute("Titan", "S++", -107), 26f));
                Assert(Body(box[2]).Substring(24).StartsWith("FUEL #26 ", StringComparison.Ordinal),
                    rule + ": the panel's fuel value must read 'FUEL <sprite>26', got [" + Visible(box[2]) + "].");
            });
        }

        // ---- F2 ----

        private static void EveryPanelValueHasAWordLabel()
        {
            const string rule = "F2";
            WithFuelSprite(false, () =>
            {
                string[] box = Box(Detail(ContractRoute("Titan", "S++", -107), 26f));
                string visible = Visible(box[2]);
                Assert(visible.IndexOf("FUEL ", StringComparison.Ordinal) == 26
                    && visible.IndexOf("WEATHER ", StringComparison.Ordinal) == 2,
                    rule + ": row 2 must label its values 'FUEL ' and 'WEATHER ', got [" + visible + "].");
            });
        }

        // ---- F3 ----

        private static void ZeroCostAndZeroFuelAreBlank()
        {
            const string rule = "F3";
            WithFuelSprite(false, () =>
            {
                object free = ContractRoute("Titan", "S++", -107);
                Set(free, "Price", 0);
                string row = ListRow(free, fuel: 0f);
                Assert(row.Length == 60 && row.Substring(47, 6).Trim().Length == 0 && row.Substring(54, 5).Trim().Length == 0,
                    rule + ": a zero price and a zero fuel bill must leave their list cells blank, got [" + row + "].");
                object priced = ContractRoute("Titan", "S++", -107);
                Set(priced, "Price", 150);
                row = ListRow(priced, fuel: 26f);
                Assert(row.Substring(47, 6).Trim() == "$150" && row.Substring(54, 5).Trim() == "26",
                    rule + ": a real price and fuel bill must still show, got [" + row + "].");

                string[] box = Box(Detail(free, 0f));
                Assert(!Visible(box[1]).Contains("COST", StringComparison.Ordinal)
                    && !Visible(box[2]).Contains("FUEL", StringComparison.Ordinal),
                    rule + ": a zero price and zero fuel must leave their panel places empty, label included, got ["
                        + Visible(box[1]) + "] and [" + Visible(box[2]) + "].");
                box = Box(Detail(priced, 26f));
                Assert(Visible(box[1]).Contains("COST $150", StringComparison.Ordinal)
                    && Visible(box[2]).Contains("FUEL 26", StringComparison.Ordinal),
                    rule + ": a real price and fuel bill must still show in the panel.");
            });
        }

        // ---- F4 ----

        // The moon in orbit keeps its [brackets] and says IN ORBIT where cost and fuel would be: right-aligned over
        // the COST+FUEL span in the list (only when both columns exist). Its panel leaves the COST place empty.
        private static void CurrentMoonSaysInOrbit()
        {
            const string rule = "F4";
            WithCurrentRoute(1560, () => WithFuelSprite(false, () =>
            {
                object route = ContractRoute("March", "S++", 1560);
                string row = ListRow(route, fuel: 26f, current: true);
                Assert(row.Length == 60 && row.Substring(1, 15).TrimEnd() == "[March]"
                    && row.Substring(47, 12) == "    IN ORBIT" && row[58] == 'T',
                    rule + ": the list keeps [March] and ends IN ORBIT in the last FUEL cell, got [" + row + "].");
                string costOnly = ListRow(route, current: true);
                Assert(costOnly.Substring(1, 15).TrimEnd() == "[March]" && !costOnly.Contains("IN ORBIT", StringComparison.Ordinal),
                    rule + ": without both the COST and FUEL columns only the brackets remain, got [" + costOnly + "].");
                string[] box = Box(Detail(route, 26f));
                Assert(Visible(box[1]) == Visible(Expected(Left("RISK", "S++", "Risk")))
                    && !Visible(box[2]).Contains("FUEL", StringComparison.Ordinal),
                    rule + ": the panel leaves COST (label included) and FUEL empty for the moon in orbit, got ["
                        + Visible(box[1]) + "] and [" + Visible(box[2]) + "].");
            }));
        }

        // ---- F6 ----

        // Contracted's Salvage entry carries the owner's NoAssignment verdict (and text the page must not print).
        private static void NoAssignmentFlagBlanksTheContract()
        {
            const string rule = "F6";
            ResetSpecialMoonRule();
            WithFuelSprite(false, () => WithContract(() => WithSecurity(() =>
            {
                object session = NewSession(priced: true, contracts: true, fuel: false);
                Assert(ContractCell(session, "Acidir", 1563) == new string(' ', 11)
                    && ContractCell(session, "Titan", 1560) == "Containment",
                    rule + ": the list cell of a NoAssignment moon must be blank while a real contract keeps its word.");

                object route = LiveRoute(1563, 1563, spawns: true);
                Set(LevelOf(route), "PlanetName", "Acidir");
                string[] box = Box(Detail(route));
                for (int i = 4; i <= 6; i++)
                    Assert(i == 4 ? Body(box[i]).Trim() == NoSurveyNotes : Visible(box[i]).Trim().Length == 0,
                        rule + ": with no brief the description starts at row 4 and the rows below it are blank, row " + i
                            + " got [" + Visible(box[i]) + "].");
                Assert(Visible(box[1]) == Visible(Expected(Left("RISK", "S++", "Risk"), Mid("COST", "$700", "White"))),
                    rule + ": REWARD must be blank (no label), got [" + Visible(box[1]) + "].");
                Assert(Visible(box[2]) == Visible(Expected(Left("WEATHER", "Eclipsed", "Warning"), Right("SECURITY", "POSSIBLE", "White"))),
                    rule + ": SECURITY must still show for a NoAssignment moon, got [" + Visible(box[2]) + "].");
                Assert(!box.Any(line => Visible(line).Contains("Recover the sealed cargo", StringComparison.Ordinal)
                        || Visible(line).Contains("QUOTA", StringComparison.Ordinal)),
                    rule + ": neither the brief nor the reward text of a NoAssignment moon may be printed.");
            }, "B", true, 55, levelId: 1563), "Recover the sealed cargo.", "QUOTA -10%", "QUOTA +15%", noAssignment: true));
        }

        // ---- F7 ----

        private static void WeatherPostfix(ref string __result) => __result = _weatherOverride;

        private static void ListColumnsNeverCutTheirWords()
        {
            const string rule = "F7";
            LoadProduction();
            var harmony = new Harmony("Y4NGZCompany.Tests.MoonMenuFormatRows.Weather");
            harmony.Patch(_assembly.GetType(Ns + "ShipTerminal.MoonDataProvider", true).GetMethod("FormatWeather", Members),
                postfix: new HarmonyMethod(typeof(MoonMenuFormatRows), nameof(WeatherPostfix)));
            try
            {
                _weatherOverride = "Earthquakes";
                WithContract(() =>
                {
                    object route = ContractRoute("Experimentation", "S++++", 1560);
                    string row = ListRow(route, fuel: 0f);
                    Assert(row.Length == 60 && row.Substring(1, 15) == "Experimentation"
                        && row.Substring(17, 11) == "Earthquakes" && row.Substring(29, 11) == "Containment"
                        && row.Substring(41, 5) == "S++++",
                        rule + ": the standalone list must show Experimentation, Earthquakes, Containment and S++++ uncut, got [" + row + "].");
                });
            }
            finally
            {
                harmony.UnpatchSelf();
            }
        }

        // ---- F8 / R1 (header) ----

        private static void TableHeaderIsAccent()
        {
            const string rule = "F8";
            LoadProduction();
            LedgerFrameRows.LoadProduction();
            string accent = Prefix("Accent");
            string moons = ScreenLines(LedgerFrameRows.MoonsSession())[3];
            Assert(moons.StartsWith(accent + " MOON", StringComparison.Ordinal),
                rule + ": the moon table header (MOON, like WEATHER) must be one Accent run, got [" + moons + "].");
            // #1904 S5: with LethalConstellations the constellation list's header is Accent too.
            string constellations = ScreenLines(ConstellationPageRows.SurveySession(constellationsOpen: true))[3];
            Assert(constellations.StartsWith(accent + " CONSTELLATION", StringComparison.Ordinal),
                rule + ": the constellation list's header must be one Accent run, got [" + constellations + "].");
        }

        // ---- F9 ----

        private static void CompanyShowsNoRisk()
        {
            const string rule = "F9";
            foreach ((string name, string risk) in new[] { ("Titan", "Safe"), ("Titan", ""), ("71 Gordion", "S++") })
            {
                object route = ContractRoute(name, risk, 1560);
                string row = ListRow(route, fuel: 0f);
                Assert(row.Substring(41, 5).Trim().Length == 0,
                    rule + ": " + name + " with risk [" + risk + "] must leave its list RISK cell blank, got [" + row + "].");
                string[] box = Box(Detail(route));
                Assert(!box.Any(line => Visible(line).Contains("RISK", StringComparison.Ordinal))
                    && (name == "71 Gordion" || Visible(box[1]) == Visible(Expected(Mid("COST", "$700", "White")))),
                    rule + ": " + name + " with risk [" + risk + "] must show no RISK cell in the panel, got [" + Visible(box[1]) + "].");
            }
            object ordinary = ContractRoute("Titan", "D", 1560);
            Assert(ListRow(ordinary, fuel: 0f).Substring(41, 5).TrimEnd() == "D",
                rule + ": an ordinary moon must keep its list RISK.");
            AssertAt(rule + " ordinary moon", Box(Detail(ordinary))[1], "RISK", 2, "D", 10);
        }

        // ---- F10 ----

        private static void CatalogueNumberPrefixIsDropped()
        {
            const string rule = "F10";
            LoadProduction();
            foreach ((string given, string shown) in new[]
            {
                ("84-2 Roart", "Roart"), ("-42 Hyx", "Hyx"), ("141-2 Centrus", "Centrus"),
                ("41 Experimentation", "Experimentation"), ("Asteroid-13", "Asteroid-13"),
                ("Fission-C", "Fission-C"), ("Researcher_6_x1753B", "Researcher_6_x1753B"), ("13", "13"),
            })
            {
                string display = (string)_routeType.GetProperty("DisplayName", Members).GetValue(NewRoute(given, "D", 1560));
                Assert(display == shown, rule + ": [" + given + "] must display as [" + shown + "], got [" + display + "].");
            }

            // A Special Moons config entry spelled with the hyphenated catalogue number must still match the
            // display name (the config normalizer drops the same prefix): Roart is ranked after Bbb.
            IReadOnlyList<string>[] routes =
            {
                new[] { "84-2 Roart", "Roart", "roart" },
                new[] { "Aaa", "Aaa", "aaa" },
                new[] { "Bbb", "Bbb", "bbb" },
            };
            List<int> order = Y4NGZCompany.ShipSystems.ShipTerminal.MoonCatalogueGrouping.OrderSpecials(
                routes, new bool[routes.Length], "Bbb, 84-2 Roart");
            Assert(order.Count == 2 && order[0] == 2 && order[1] == 0,
                rule + ": the config entry '84-2 Roart' must order the Roart route after Bbb, got [" + string.Join(",", order) + "].");
        }

        // ---- F11 ----

        // The first Enter on a route the crew cannot pay for does not arm it: the status rows say so, in Warning.
        // With enough credits the same route arms and asks for the second Enter.
        private static void UnaffordableRouteIsRefusedAtFirstEnter()
        {
            const string rule = "F11";
            LoadProduction();
            LedgerFrameRows.LoadProduction();
            FieldInfo expanded = _sessionType.GetField("_expandedMoonRouteIndex", Members);
            string refusal = "NOT ENOUGH CREDITS: THIS ROUTE COSTS $550, YOU HAVE $60.";

            object session = LedgerFrameRows.MoonsSession();
            Set(Invoke(session, "GetSelectedMoonRoute"), "Price", 550);
            object terminal = LedgerFrameRows.AttachTerminal(session, 60);
            Invoke(session, "SubmitMoonMenuSelection");
            Assert((int)expanded.GetValue(session) == -1, rule + ": a $550 route with $60 must not arm.");
            Invoke(session, "Render");
            string[] lines = ScreenLines(session);
            Assert(lines.Any(line => line.Contains(Prefix("Warning") + refusal, StringComparison.Ordinal)),
                rule + ": the status rows must read the refusal in Warning, got " + string.Join("|", lines));

            // Like a vanilla result, the first ESC clears the refusal and stays on the page.
            Invoke(session, "Back");
            lines = ScreenLines(session);
            Assert(_sessionType.GetField("_view", Members).GetValue(session).ToString() == "Moons"
                && !lines.Any(line => Visible(line).Contains("NOT ENOUGH CREDITS", StringComparison.Ordinal)),
                rule + ": the first ESC after a refusal must clear it and stay on the MOONS page, got " + string.Join("|", lines));

            Set(terminal, "groupCredits", 600);
            Invoke(session, "SubmitMoonMenuSelection");
            Assert((int)expanded.GetValue(session) != -1, rule + ": a $550 route with $600 must arm.");
            Invoke(session, "Render");
            lines = ScreenLines(session);
            Assert(lines.Any(line => Visible(line).Contains("ENTER AGAIN TO CONFIRM ROUTE", StringComparison.Ordinal))
                && !lines.Any(line => Visible(line).Contains("NOT ENOUGH CREDITS", StringComparison.Ordinal)),
                rule + ": an affordable route must ask for the second Enter, with no refusal, got " + string.Join("|", lines));

            // A refusal never survives leaving the page without ESC (a typed command or TAB). OpenMoons needs a
            // live Terminal for its catalogue, so it may throw after its resets here; the state it leaves is what
            // counts: no refusal flag, no stale text, nothing armed, so the first ESC leaves MOONS (Back only
            // stays on the page for an armed route or a refusal).
            object left = LedgerFrameRows.MoonsSession();
            Set(Invoke(left, "GetSelectedMoonRoute"), "Price", 550);
            LedgerFrameRows.AttachTerminal(left, 60);
            Invoke(left, "SubmitMoonMenuSelection");
            FieldInfo flag = _sessionType.GetField("_moonResultIsRefusal", Members);
            FieldInfo text = _sessionType.GetField("_lastResultText", Members);
            Assert((bool)flag.GetValue(left) && text.GetValue(left) != null, rule + ": the refusal must be showing before the page is left.");
            Set(left, "_view", Enum.Parse(_sessionType.GetField("_view", Members).FieldType, "Home"));
            try
            {
                Invoke(left, "OpenMoons");
            }
            catch (Exception)
            {
                // RebuildMoonRows has no live Terminal here; the resets run before it.
            }
            Assert(!(bool)flag.GetValue(left) && text.GetValue(left) == null && (int)expanded.GetValue(left) == -1,
                rule + ": reopening MOONS after leaving it without ESC must drop the refusal flag and its text.");
        }

        // ---- R1 ----

        // Labels green (Accent), values White; the exceptions: RISK its tier colour, a flagged weather and an
        // unaffordable fuel bill Warning.
        private static void LabelsAreAccentValuesAreWhite()
        {
            const string rule = "R1";
            ResetSpecialMoonRule();
            foreach ((string weather, string shown, string weatherRole, bool affordable, string fuelRole) in new[]
            {
                ("Eclipsed", "Eclipsed", "Warning", false, "Warning"),
                ("None", "Clear", "White", true, "White"),
            })
            {
                WithFuelSprite(true, () => WithContract(() => WithSecurity(() =>
                {
                    object route = LiveRoute(1560, 1560, spawns: true);
                    SetWeather(route, weather);
                    string[] box = Box(Detail(route, 34f, affordable));
                    Assert(box[1] == Expected(Left("RISK", "S++", "Risk"), Mid("COST", "$700", "White"), Right("REWARD", "QUOTA -10%", "White")),
                        rule + " " + shown + ": row 1 needs Accent labels, White COST and REWARD, and the RISK tier colour, got [" + box[1] + "].");
                    Assert(box[2] == Expected(Left("WEATHER", shown, weatherRole), Mid("FUEL", SpriteMarkup + "34", fuelRole),
                            Right("SECURITY", "POSSIBLE", "White")),
                        rule + " " + shown + ": row 2 needs Accent labels, a " + fuelRole + " fuel, a " + weatherRole
                            + " weather and a White SECURITY, got [" + box[2] + "].");
                }, "B", true, 55), "Recover the sealed cargo.", "QUOTA -10%", "QUOTA +15%"));
            }
        }

        // ---- R2 ----

        // Three moons with different value lengths, and one with most values missing: every label and value starts at
        // its block's columns, and an absent value leaves its whole place empty without moving the others.
        private static void ValuesKeepFixedPlaces()
        {
            const string rule = "R2";
            ResetSpecialMoonRule();
            foreach (var moon in new[]
            {
                (Name: "short", Price: 150, Risk: "D", Reward: "QUOTA -10%", Fuel: (float?)14f, Weather: "Eclipsed", ShownWeather: "Eclipsed",
                    Tier: "B", Enabled: true, Security: "POSSIBLE"),
                (Name: "long", Price: 3000, Risk: "S++", Reward: "+$500 CREDITS", Fuel: (float?)120f, Weather: "None", ShownWeather: "Clear",
                    Tier: "D", Enabled: false, Security: "NONE"),
                (Name: "missing", Price: 0, Risk: "Safe", Reward: (string)null, Fuel: (float?)null, Weather: "Eclipsed", ShownWeather: "Eclipsed",
                    Tier: (string)null, Enabled: false, Security: (string)null),
            })
            {
                string label = rule + " " + moon.Name;
                WithFuelSprite(false, () => WithContract(() => WithSecurity(() =>
                {
                    object route = LiveRoute(1560, 1560, spawns: true);
                    Set(route, "Price", moon.Price);
                    Set(LevelOf(route), "riskLevel", moon.Risk);
                    SetWeather(route, moon.Weather);
                    string[] box = Box(Detail(route, moon.Fuel));
                    string row1 = box[1];
                    string row2 = box[2];
                    if (moon.Risk != "Safe")
                        AssertAt(label, row1, "RISK", 2, moon.Risk, 10);
                    else
                        AssertBlank(label, row1, 2, 24, "RISK");
                    if (moon.Price > 0)
                        AssertAt(label, row1, "COST", 26, "$" + moon.Price, 31);
                    else
                        AssertBlank(label, row1, 26, 12, "COST");
                    if (moon.Reward != null)
                        AssertAt(label, row1, "REWARD", 38, moon.Reward, 47);
                    else
                        AssertBlank(label, row1, 38, 22, "REWARD");
                    AssertAt(label, row2, "WEATHER", 2, moon.ShownWeather, 10);
                    if (moon.Fuel.HasValue)
                        AssertAt(label, row2, "FUEL", 26, ((int)moon.Fuel.Value).ToString(), 31);
                    else
                        AssertBlank(label, row2, 26, 12, "FUEL");
                    if (moon.Security != null)
                    {
                        AssertAt(label, row2, "SECURITY", 38, moon.Security, 47);
                        Assert(Visible(row2).Substring(47).Trim() == moon.Security,
                            label + ": SECURITY must be the word only, got [" + Visible(row2).Substring(47).Trim() + "] in [" + Visible(row2) + "].");
                    }
                    else
                    {
                        AssertBlank(label, row2, 38, 22, "SECURITY");
                    }
                }, moon.Tier, moon.Enabled, 55), "Recover the sealed cargo.", moon.Reward));
            }
        }

        // ---- R3 ----

        private const string TitanDescription = "POPULATION: None\nCONDITIONS: Frozen, rocky. This moon was mined for resources. It's easy to get lost here.\n"
            + "FAUNA: Dangerous entities have been rumored to take residence in the vast network of tunnels.";

        private const string ExorcismBrief = "Find the pentagram and run 'demon <name>' on the terminal for its item list. Place those items on it. "
            + "A wrong item fails the ritual and calls ghost girls.";

        // Titan's real three-paragraph description fills the five standalone description rows and the Exorcism brief
        // fills its three rows, so the two fill all eight text rows with no blank row between them: neither is cut
        // with '...'. A paragraph's leading label is Accent, the rest White.
        private static void DescriptionAndBriefRenderWhole()
        {
            const string rule = "R3";
            ResetSpecialMoonRule();
            WithContract(() =>
            {
                object route = LiveRoute(1560, 1560, spawns: true);
                Set(LevelOf(route), "LevelDescription", TitanDescription);
                string[] box = Box(Detail(route));
                Assert(box.Length == 15, rule + ": the standalone box is 15 lines, got " + box.Length + ".");
                Assert(!box.Any(line => Visible(line).Contains("...", StringComparison.Ordinal)),
                    rule + ": no row of the box may end in the '...' mark, got " + string.Join("|", box.Select(Visible)));
                Assert(Visible(box[3]).Trim().Length == 0,
                    rule + ": panel row 3 must be blank under the value rows, got [" + Visible(box[3]) + "].");

                string brief = string.Join(" ", Enumerable.Range(4, 3).Select(i => Body(box[i]).Trim()));
                Assert(Enumerable.Range(4, 3).All(i => Body(box[i]).Trim().Length > 0) && brief == ExorcismBrief,
                    rule + ": the Exorcism brief must fill its three rows whole, got [" + brief + "].");

                string description = string.Join(" ", Enumerable.Range(7, 5).Select(i => Body(box[i]).Trim()));
                Assert(Enumerable.Range(7, 5).All(i => Body(box[i]).Trim().Length > 0)
                    && description == TitanDescription.Replace("\n", " "),
                    rule + ": Titan's description must fill its five rows whole, got [" + description + "].");

                foreach (string label in new[] { "POPULATION:", "CONDITIONS:", "FAUNA:" })
                    Assert(box.Skip(7).Take(5).Any(line => line.Contains(PaletteText(label, "Accent"), StringComparison.Ordinal)),
                        rule + ": the paragraph label " + label + " must be Accent.");
                Assert(box.Skip(7).Take(5).Any(line => line.Contains(PaletteText(" None", "White"), StringComparison.Ordinal)),
                    rule + ": the rest of a paragraph must be White.");
            }, ExorcismBrief);
        }

        // A description label read off the whole paragraph could be longer than the first wrapped line (an all-caps
        // run past 58 cells before its colon, or a spaced label glued to a long word) and threw while drawing.
        // The label is now read off the first wrapped line: the panel draws and no character is lost.
        private static void DescriptionLabelNeverOutrunsItsFirstLine()
        {
            const string rule = "R3b";
            ResetSpecialMoonRule();
            foreach (string text in new[]
            {
                "WARNING ALL PERSONNEL ARE ADVISED TO AVOID THE NORTHERN RIDGE AT NIGHT: stay inside.",
                "FAUNA AND FLORA:" + new string('x', 70),
            })
            {
                WithContract(() =>
                {
                    object route = LiveRoute(1560, 1560, spawns: true);
                    Set(LevelOf(route), "LevelDescription", text);
                    string[] box = Box(Detail(route));
                    string shown = string.Join(string.Empty, Enumerable.Range(4, 5).Select(i => Body(box[i]).Trim())).Replace(" ", string.Empty);
                    Assert(shown == text.Replace(" ", string.Empty),
                        rule + ": [" + text + "] must draw whole, got [" + shown + "].");
                    Assert(!box.Any(line => Visible(line).Contains("...", StringComparison.Ordinal)),
                        rule + ": [" + text + "] fits its five rows and must not end in '...'.");
                });
            }
        }

        // ---- S8 R1 ----

        // The pair present most often leads: RISK over WEATHER on the left, COST over FUEL in the middle, REWARD over
        // SECURITY on the right, at visible columns 2/10, 26/31 and 38/47.
        private static void RiskWeatherLeftCostFuelMiddle()
        {
            const string rule = "S8-R1";
            ResetSpecialMoonRule();
            WithFuelSprite(false, () => WithContract(() => WithSecurity(() =>
            {
                object route = LiveRoute(1560, 1560, spawns: true);
                Set(route, "Price", 150);
                Set(LevelOf(route), "riskLevel", "D");
                SetWeather(route, "Eclipsed");
                string[] box = Box(Detail(route, 26f));
                AssertAt(rule + " RISK", box[1], "RISK", 2, "D", 10);
                AssertAt(rule + " COST", box[1], "COST", 26, "$150", 31);
                AssertAt(rule + " REWARD", box[1], "REWARD", 38, "QUOTA -10%", 47);
                AssertAt(rule + " WEATHER", box[2], "WEATHER", 2, "Eclipsed", 10);
                AssertAt(rule + " FUEL", box[2], "FUEL", 26, "26", 31);
                AssertAt(rule + " SECURITY", box[2], "SECURITY", 38, "POSSIBLE", 47);
            }, "B", true, 55), "Recover the sealed cargo.", "QUOTA -10%", "QUOTA +15%"));
        }

        // ---- S8 R2 ----

        // The longest values fit their blocks whole, with no trailing '.' cut: the left block's 15 cells (DustClouds,
        // Eclipsed, S++++, a 15-letter risk), the middle block's six ($99999, the sprite and 100.5) and the right
        // block's 13 (+$500 CREDITS).
        private static void LongestValuesAreWhole()
        {
            const string rule = "S8-R2";
            ResetSpecialMoonRule();
            string fifteenRisk = "S" + new string('+', 14);
            foreach ((string weather, string risk) in new[] { ("DustClouds", "S++++"), ("Eclipsed", fifteenRisk) })
            {
                string label = rule + " " + weather + "/" + risk;
                WithFuelSprite(true, () => WithContract(() =>
                {
                    object route = LiveRoute(1560, 1560, spawns: true);
                    Set(route, "Price", 99999);
                    Set(LevelOf(route), "riskLevel", risk);
                    SetWeather(route, weather);
                    string[] box = Box(Detail(route, 100.5f));
                    AssertAt(label + " RISK", box[1], "RISK", 2, risk, 10);
                    AssertAt(label + " COST", box[1], "COST", 26, "$99999", 31);
                    AssertAt(label + " REWARD", box[1], "REWARD", 38, "+$500 CREDITS", 47);
                    AssertAt(label + " WEATHER", box[2], "WEATHER", 2, weather, 10);
                    AssertAt(label + " FUEL", box[2], "FUEL", 26, "#100.5", 31);
                    Assert(!Visible(box[1]).Contains("..", StringComparison.Ordinal) && !Visible(box[2]).Contains("..", StringComparison.Ordinal),
                        label + ": no value may end in a cut mark, got [" + Visible(box[1]) + "] and [" + Visible(box[2]) + "].");
                }, "Recover the sealed cargo.", "+$500 CREDITS", ""));
            }

            WithCurrentRoute(1560, () => WithFuelSprite(false, () =>
            {
                string[] box = Box(Detail(ContractRoute("March", "S++", 1560), 26f));
                Assert(!box.Any(line => Visible(line).Contains("IN ORBIT", StringComparison.Ordinal)
                        || Visible(line).Contains("COST", StringComparison.Ordinal)),
                    rule + ": the moon in orbit's panel has no IN ORBIT and no COST label, got " + string.Join("|", box.Select(Visible)));
            }));
        }

        // ---- S8 R3 ----

        private static string[] Rows(char first, int count)
            => Enumerable.Range(0, count).Select(i => new string((char)(first + i), 58)).ToArray();

        private static string[] Blank(int count) => Enumerable.Repeat(string.Empty, count).ToArray();

        private static string[] Stack(params IEnumerable<string>[] parts) => parts.SelectMany(part => part).ToArray();

        // The panel of a moon with this brief and description; `arrange` may change the session before it is drawn.
        private static string[] PackedBox(string brief, string description, Action<object> arrange = null)
        {
            string[] box = null;
            ResetSpecialMoonRule();
            WithContract(() =>
            {
                object route = LiveRoute(1560, 1560, spawns: true);
                Set(LevelOf(route), "LevelDescription", description);
                object session = Detail(route);
                arrange?.Invoke(session);
                box = Box(session);
            }, brief);
            return box;
        }

        // Panel row 3 is blank. The brief (0-3 rows) and the description (up to 5) share rows 4-11, with one blank row
        // between them only when both exist and fit the eight rows with it; nothing is padded or reserved for a
        // missing brief, and the status rows stay on 12-13.
        private static void BlankRowsSeparateBriefAndDescription()
        {
            const string rule = "S8-R3";
            string[] brief = { "Recover the sealed cargo." };

            string[] box = PackedBox(brief[0], string.Join(" ", Rows('D', 4)));
            ExpectDetailLines(box, 3, Stack(Blank(1), brief, Blank(1), Rows('D', 4), Blank(2)),
                rule + " (a) a one-row brief and a four-row description are set apart by a blank row");

            string[] reply = { new string('R', 58), new string('S', 20) };
            box = PackedBox(string.Join(" ", Rows('A', 3)), string.Join(" ", Rows('D', 5)), session =>
            {
                Set(session, "_inlineMoonResultRouteIndex", 1560);
                Set(session, "_lastResultText", reply[0] + " " + reply[1]);
            });
            ExpectDetailLines(box, 3, Stack(Blank(1), Rows('A', 3), Rows('D', 5), reply),
                rule + " (b) a three-row brief and a five-row description fill rows 4-11 whole, the status stays on 12-13");
            Assert(!box.Any(line => Visible(line).Contains("...", StringComparison.Ordinal)),
                rule + " (b): nothing may be cut, got " + string.Join("|", box.Select(Visible)));

            box = PackedBox(string.Empty, "Frozen and hostile.");
            ExpectDetailLines(box, 3, Stack(Blank(1), new[] { "Frozen and hostile." }, Blank(7)),
                rule + " (c) with no brief the description starts at row 4");

            box = PackedBox(string.Join(" ", Rows('A', 3)), string.Join(" ", Rows('D', 4)));
            ExpectDetailLines(box, 3, Stack(Blank(1), Rows('A', 3), Blank(1), Rows('D', 4)),
                rule + " (d) a three-row brief and a four-row description just fit eight rows with the blank one");

            box = PackedBox(string.Join(" ", Rows('A', 2)), string.Join(" ", Rows('D', 5)));
            ExpectDetailLines(box, 3, Stack(Blank(1), Rows('A', 2), Blank(1), Rows('D', 5)),
                rule + " (e) a two-row brief and a five-row description just fit eight rows with the blank one");
        }

        // ---- S8 R4 ----

        // The panel has no title row (the list's highlighted row names the selection) and no IN ORBIT: the moon under
        // the ship leaves its COST place empty, while its list row keeps its [brackets] and IN ORBIT.
        private static void PanelHasNoTitleOrInOrbit()
        {
            const string rule = "S8-R4";
            ResetSpecialMoonRule();
            WithFuelSprite(false, () => WithContract(() =>
            {
                object session = NewSession(priced: true, contracts: true, fuel: false);
                Assert(ContractCell(session, "Titan", 1560) == "Containment",
                    rule + ": the list cell must still read 'Containment'.");
                string[] box = Box(Detail(ContractRoute("Titan", "S++", 1560)));
                Assert(Visible(box[1]) == Visible(Expected(Left("RISK", "S++", "Risk"), Mid("COST", "$700", "White"))),
                    rule + ": panel row 1 must be the first value row, got [" + Visible(box[1]) + "].");
                Assert(!box.Any(line => Visible(line).Contains("TITAN", StringComparison.OrdinalIgnoreCase)
                        || Visible(line).Contains("CONTAINMENT", StringComparison.OrdinalIgnoreCase)),
                    rule + ": neither the moon name nor the contract word may appear in the panel, got "
                        + string.Join("|", box.Select(Visible)));
            }, "Recover the sealed cargo."));

            WithCurrentRoute(1560, () => WithFuelSprite(false, () =>
            {
                object route = ContractRoute("March", "S++", 1560);
                string row = ListRow(route, fuel: 26f, current: true);
                Assert(row.Substring(1, 15).TrimEnd() == "[March]" && row.Contains("IN ORBIT", StringComparison.Ordinal),
                    rule + ": the moon in orbit's list row must keep [March] and IN ORBIT, got [" + row + "].");
                string[] box = Box(Detail(route, 26f));
                Assert(!box.Any(line => Visible(line).Contains("IN ORBIT", StringComparison.Ordinal)
                        || Visible(line).Contains("COST", StringComparison.Ordinal)
                        || Visible(line).Contains("MARCH", StringComparison.OrdinalIgnoreCase)),
                    rule + ": the moon in orbit's panel must have no IN ORBIT, no COST and no title, got "
                        + string.Join("|", box.Select(Visible)));
                Assert(Visible(box[1]) == Visible(Expected(Left("RISK", "S++", "Risk"))),
                    rule + ": panel row 1 must be the RISK value alone, got [" + Visible(box[1]) + "].");
            }));
        }
    }
}
