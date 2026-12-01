using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using HarmonyLib;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    public class MoonAssignmentDirectoryProxy : DispatchProxy
    {
        internal Dictionary<int, object> Presentations;

        protected override object Invoke(MethodInfo method, object[] arguments)
        {
            if (method.Name == "TryGetByLevelIndex" || method.Name == "TryGetByLevelId")
            {
                bool found = Presentations.TryGetValue((int)arguments[0], out object presentation);
                arguments[1] = presentation;
                return found;
            }
            throw new NotSupportedException("Unexpected assignment directory operation: " + method.Name);
        }
    }

    public class MoonSecurityDirectoryProxy : DispatchProxy
    {
        internal int LevelId;
        internal object Security;

        protected override object Invoke(MethodInfo method, object[] arguments)
        {
            if (method.Name == "TryGet")
            {
                bool found = (int)arguments[0] == LevelId;
                arguments[1] = found ? Security : Activator.CreateInstance(Security.GetType());
                return found;
            }
            throw new NotSupportedException("Unexpected security directory operation: " + method.Name);
        }
    }

    internal static class MoonsColumnRows
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        internal static readonly string SpriteMarkup = "<sprite name=\"ship_fuel\" tint=1>";
        internal static Assembly _assembly;
        internal static Type _sessionType;
        internal static Type _routeType;
        internal static Type _levelType;
        private static Type _quoteType;

        internal static void Run()
        {
            var failures = new List<string>();
            Check("[S1-R1 CustomTerminalBoundDefaultAndPersistedOff]", CustomTerminalDefaultRow.Run, failures);
            Check("[S1-R2 StandaloneColumnGeometry]", StandaloneColumnGeometry, failures);
            Check("[S1-R4 SafeRiskAndSPlusPlus]", SafeRiskAndSPlusPlus, failures);
            Check("[S1-R5 FixedFuelSpriteAndFallback]", FixedFuelSpriteAndFallback, failures);
            Check("[1560-F2-R1 ContractWrapsToThreeLines]", ContractWrapsToThreeLines, failures);
            Check("[1560-F2-R2 DescriptionWrapsToFiveLines]", DescriptionWrapsToFiveLines, failures);
            Check("[1560-F2-R3 StatusLinesReserved]", StatusLinesReserved, failures);
            Check("[1702-S2a-R5 SummaryOnlyPresentationIsNotAnAssignment]", SummaryOnlyPresentationIsNotAnAssignment, failures);
            Check("[1760-S6-R2 DisabledSecurityShowsNone]", DisabledSecurityShowsNone, failures);
            Check("[1760-W14A-R1 CostRewardFuelSecurityRows]", CostRewardFuelSecurityRows, failures);
            Check("[1760-W14A-R2 NoContractedLeavesRewardBlank]", NoContractedLeavesRewardBlank, failures);
            Check("[1760-W14A-R3 UnknownSecurityLeavesSlotBlank]", UnknownSecurityLeavesSlotBlank, failures);
            Check("[1760-W14A-R4 FuelValueColours]", FuelValueColours, failures);
            Check("[1760-W14A-R5 LongRewardTrimsInItsPlace]", LongRewardTrimsInItsPlace, failures);
            Check("[1955-S10-R1 RewardCellShowsFirstRewardPlusCount]", RewardCellShowsFirstRewardPlusCount, failures);
            Check("[1760-W14A-R6 EmptyContractCellIsBlank]", EmptyContractCellIsBlank, failures);
            Check("[1760-D2-R7 DiscoverRoutesDropsHiddenRoutes]", DiscoverRoutesDropsHiddenRoutes, failures);
            Check("[1760-W14A-R14 DashAssignmentLeavesBlankCellAndBrief]", DashAssignmentLeavesBlankCellAndBrief, failures);
            Check("[1760-D3-R1 NoDirectoryKeepsPanelAndOmitsCompanyDirective]", NoDirectoryKeepsPanelAndOmitsCompanyDirective, failures);
            Check("[1760-W15D-R1 FixedCellColumns]", FixedCellColumns, failures);
            Check("[1760-W15D-R2 HostVerdictDecidesNoContract]", HostVerdictDecidesNoContract, failures);
            Check("[1760-W15D-R3 LocalSpecialRuleWithoutContracted]", LocalSpecialRuleWithoutContracted, failures);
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

        internal static void LoadProduction()
        {
            if (_assembly != null)
                return;

            string pluginDirectory = Path.Combine(AppContext.BaseDirectory, "ShipSystemsUnderTest");
            string gameDirectory = Environment.GetEnvironmentVariable("GameManagedDir")
                ?? @"C:\Program Files (x86)\Steam\steamapps\common\Lethal Company\Lethal Company_Data\Managed";
            AssemblyLoadContext.Default.Resolving += (_, name) =>
            {
                foreach (string directory in new[] { pluginDirectory, gameDirectory })
                {
                    string path = Path.Combine(directory, name.Name + ".dll");
                    if (File.Exists(path))
                        return AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
                }
                return null;
            };
            _assembly = Assembly.LoadFrom(Path.Combine(pluginDirectory, "Y4NGZShipSystems.dll"));
            _sessionType = _assembly.GetType("Y4NGZCompany.ShipSystems.ShipTerminal.TerminalSession", true);
            _routeType = _assembly.GetType("Y4NGZCompany.ShipSystems.ShipTerminal.MoonRouteInfo", true);
            _quoteType = _assembly.GetType("Y4NGZCompany.ShipSystems.Fuel.ShipFuelQuote", true);
            _levelType = Assembly.Load("Assembly-CSharp").GetType("SelectableLevel", true);
        }

        internal static object NewSession(bool priced, bool contracts, bool fuel)
        {
            LoadProduction();
            object session = RuntimeHelpers.GetUninitializedObject(_sessionType);
            Set(session, "_moonRoutesArePriced", priced);
            Set(session, "_moonRoutesHaveContracts", contracts);
            Set(session, "_moonFuelShown", fuel);
            object quotes = Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(int), _quoteType));
            Set(session, "_fuelQuotes", quotes);
            if (fuel)
            {
                MethodInfo addQuote = quotes.GetType().GetMethod("Add");
                object unavailable = Activator.CreateInstance(_quoteType);
                addQuote.Invoke(quotes, new[] { (object)1560, unavailable });
                addQuote.Invoke(quotes, new[] { (object)1561, unavailable });
            }
            return session;
        }

        internal static object NewRoute(string name, string risk, int routeIndex)
        {
            object level = RuntimeHelpers.GetUninitializedObject(_levelType);
            Set(level, "PlanetName", name);
            Set(level, "riskLevel", risk);
            object route = RuntimeHelpers.GetUninitializedObject(_routeType);
            Set(route, "Level", level);
            Set(route, "RouteIndex", routeIndex);
            Set(route, "Price", 700);
            return route;
        }

        internal static void WithContract(
            Action test, string gameplayDescription = "", string rewardSummary = null,
            string penaltySummary = null, bool summariesOnly = false, bool dashAssignment = false, bool noAssignment = false)
        {
            LoadProduction();
            Assembly core = Assembly.Load("Y4NGZCore");
            Type directoryType = core.GetType("Y4NGZCore.Modules.Objectives.IMoonAssignmentDirectory", true);
            Type presentationType = core.GetType("Y4NGZCore.Modules.Objectives.MoonAssignmentPresentation", true);
            Type registry = core.GetType("Y4NGZCore.Modules.ModuleCapabilityRegistry", true);
            Type capabilities = core.GetType("Y4NGZCore.Modules.ModuleCapabilities", true);
            string key = (string)capabilities.GetField("MoonAssignments").GetRawConstantValue();
            object previous = registry.GetMethod("Get").MakeGenericMethod(directoryType).Invoke(null, new object[] { key });
            object directory = typeof(DispatchProxy).GetMethod(nameof(DispatchProxy.Create), Type.EmptyTypes)
                .MakeGenericMethod(directoryType, typeof(MoonAssignmentDirectoryProxy)).Invoke(null, null);
            object presentation = rewardSummary == null && penaltySummary == null
                ? Activator.CreateInstance(presentationType,
                    "Containment Breach", "Containment", "Containment Breach", "", gameplayDescription, "")
                : Activator.CreateInstance(presentationType,
                    summariesOnly ? "" : "Containment Breach", summariesOnly ? "" : "Containment",
                    summariesOnly ? "" : "Containment Breach", "", gameplayDescription, "", rewardSummary, penaltySummary);
            var presentations = new Dictionary<int, object>
            {
                [1560] = presentation,
                [1561] = Activator.CreateInstance(presentationType,
                    "Minefield", "Minefield", "Minefield", "", "", "")
            };
            // What Contracted publishes for a special moon (#1817): "-" names, nothing else; HasContent is true.
            if (dashAssignment)
                presentations[1562] = Activator.CreateInstance(presentationType, "-", "-", "", "", "", "");
            // #1904 S4: Contracted's Salvage entry, published with the owner's NoAssignment verdict (and a brief and
            // reward a consumer must therefore blank).
            if (noAssignment)
                presentations[1563] = Activator.CreateInstance(presentationType,
                    "Salvage", "Salvage", "Salvage", "", "Recover the sealed cargo.", "", "QUOTA -10%", "QUOTA +15%", true);
            ((MoonAssignmentDirectoryProxy)directory).Presentations = presentations;
            registry.GetMethod("Register").Invoke(null, new[] { key, directory });
            try
            {
                test();
            }
            finally
            {
                registry.GetMethod("Unregister").Invoke(null, new[] { key, directory });
                if (previous != null)
                    registry.GetMethod("Register").Invoke(null, new[] { key, previous });
            }
        }

        internal static void WithSecurity(
            Action test, string riskTier = null, bool enabledForTier = false,
            int activationChancePercent = 0, int levelId = 1560)
        {
            LoadProduction();
            Assembly core = Assembly.Load("Y4NGZCore");
            Type directoryType = core.GetType("Y4NGZCore.Modules.Security.IMoonSecurityDirectory", true);
            Type securityType = core.GetType("Y4NGZCore.Modules.Security.MoonSecurity", true);
            Type registry = core.GetType("Y4NGZCore.Modules.ModuleCapabilityRegistry", true);
            Type capabilities = core.GetType("Y4NGZCore.Modules.ModuleCapabilities", true);
            string key = (string)capabilities.GetField("MoonSecurityDirectory").GetRawConstantValue();
            object previous = registry.GetMethod("Get").MakeGenericMethod(directoryType).Invoke(null, new object[] { key });
            object directory = null;
            if (riskTier != null)
            {
                directory = typeof(DispatchProxy).GetMethod(nameof(DispatchProxy.Create), Type.EmptyTypes)
                    .MakeGenericMethod(directoryType, typeof(MoonSecurityDirectoryProxy)).Invoke(null, null);
                ((MoonSecurityDirectoryProxy)directory).LevelId = levelId;
                ((MoonSecurityDirectoryProxy)directory).Security = Activator.CreateInstance(securityType,
                    riskTier, enabledForTier, activationChancePercent);
                registry.GetMethod("Register").Invoke(null, new[] { key, directory });
            }
            else if (previous != null)
            {
                registry.GetMethod("Unregister").Invoke(null, new[] { key, previous });
            }
            try
            {
                test();
            }
            finally
            {
                if (directory != null)
                    registry.GetMethod("Unregister").Invoke(null, new[] { key, directory });
                if (previous != null)
                    registry.GetMethod("Register").Invoke(null, new[] { key, previous });
            }
        }

        internal static object ContractRoute(string name, string risk, int routeIndex)
        {
            object route = NewRoute(name, risk, routeIndex);
            object level = _routeType.GetField("Level", Members).GetValue(route);
            Type weatherType = _levelType.GetField("currentWeather", Members).FieldType;
            Set(level, "currentWeather", Enum.Parse(weatherType, "Eclipsed"));
            return route;
        }

        internal static string Row(object session, string name, int routeIndex)
            => (string)Invoke(session, "FormatMoonPanelRouteLine",
                ContractRoute(name, "S++", routeIndex), false, false);

        internal static void WithHurricaneWeather(Action test)
        {
            var harmony = new Harmony("Y4NGZCompany.Tests.MoonsColumnRows.HurricaneWeather");
            Type provider = _assembly.GetType("Y4NGZCompany.ShipSystems.ShipTerminal.MoonDataProvider", true);
            MethodInfo formatWeather = provider.GetMethod("FormatWeather", Members);
            harmony.Patch(formatWeather,
                postfix: new HarmonyMethod(typeof(MoonsColumnRows), nameof(HurricaneWeatherPostfix)));
            try
            {
                test();
            }
            finally
            {
                harmony.UnpatchSelf();
            }
        }

        private static void HurricaneWeatherPostfix(ref string __result)
            => __result = "Hurricane";

        internal static object Invoke(object session, string method, params object[] arguments)
            => _sessionType.GetMethod(method, Members).Invoke(session, arguments);

        internal static void Set(object value, string field, object contents)
            => value.GetType().GetField(field, Members).SetValue(value, contents);

        private static void StandaloneColumnGeometry()
        {
            WithContract(() => WithHurricaneWeather(() =>
            {
                object session = NewSession(priced: true, contracts: true, fuel: true);
                string containment = Row(session, "Titan", 1560);
                string minefield = Row(session, "Rend", 1561);
                string longName = Row(session, "ABCDEFGHIJKLMNOPQRSTUVWXYZ", 1560);
                Assert(containment.Length == 60 && containment.Substring(1, 15).TrimEnd() == "Titan"
                    && minefield.Substring(1, 15).TrimEnd() == "Rend"
                    && containment.Substring(17, 11) == "Hurricane  "
                    && containment.Substring(29, 11) == "Containment"
                    && minefield.Substring(29, 11).TrimEnd() == "Minefield"
                    && containment.Substring(41, 5) == "S++  "
                    && longName.Substring(1, 15) == "ABCDEFGHIJKLMN."
                    && longName.Substring(17, 11) == "Hurricane  "
                    && longName.Substring(29, 11) == "Containment",
                    "Standalone routes must use NAME=15, WEATHER=11, CONTRACT=11 and RISK=5; only an overlong moon name truncates at 15.");
                string header = (string)Invoke(session, "FormatMoonPanelHeader");
                Assert(header.Length == 59 && header.IndexOf("MOON", StringComparison.Ordinal) == 1
                    && header.IndexOf("WEATHER", StringComparison.Ordinal) == 17
                    && header.IndexOf("CONTRACT", StringComparison.Ordinal) == 29
                    && header.IndexOf("RISK", StringComparison.Ordinal) == 41
                    && !header.Contains("RSK", StringComparison.Ordinal)
                    && header.IndexOf("COST", StringComparison.Ordinal) == 49
                    && header.IndexOf("FUEL", StringComparison.Ordinal) == 55,
                    "Standalone header must align WEATHER/CONTRACT/RISK=5/COST/FUEL inside a 60-column route row.");
                string current = (string)Invoke(session, "FormatMoonPanelRouteLine",
                    ContractRoute("Titan", "S++", 1560), true, false);
                Assert(current.Length == 60 && current.Substring(1, 15).TrimEnd() == "[Titan]"
                    && current.Substring(41, 5) == "S++  " && current.Substring(47, 12) == "    IN ORBIT",
                    "Current moon must keep its [brackets] and S++ intact, and end IN ORBIT in the last FUEL cell without shifting columns.");
            }));
        }

        private static void SafeRiskAndSPlusPlus()
        {
            object session = NewSession(priced: false, contracts: false, fuel: false);
            string safe = (string)Invoke(null, "FormatRiskCell", NewRoute("71 Gordion", "S++", -110), false, 4);
            string risky = (string)Invoke(null, "FormatRiskCell", NewRoute("Titan", "S++", -111), false, 4);
            Assert(safe == "    " && risky == "S++ ",
                "Company Safe must render a blank cell and S++ must remain untruncated, both padded within RISK=4.");
        }

        private static void FixedFuelSpriteAndFallback()
        {
            object session = NewSession(priced: true, contracts: true, fuel: true);
            object route = NewRoute("Titan", "S++", -107);
            object quotes = Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(int), _quoteType));
            Set(session, "_fuelQuotes", quotes);
            object quote = Activator.CreateInstance(_quoteType, Members, null,
                new object[] { true, true, false, 200f, 200f, 0f, 20f, 14f, "route", "system", "system", "" }, null);
            quotes.GetType().GetMethod("Add").Invoke(quotes, new[] { (object)(-107), quote });
            Type sprite = _assembly.GetType("Y4NGZCompany.ShipSystems.Fuel.FuelTerminalSprite", true);
            FieldInfo asset = sprite.GetField("_asset", Members);
            object previous = asset.GetValue(null);
            try
            {
                asset.SetValue(null, null);
                string fallback = (string)Invoke(session, "FormatMoonPanelRouteLine", route, false, false);
                Assert(fallback.Length == 60 && fallback.Substring(54, 5) == "   34"
                    && !fallback.Contains("<pos=", StringComparison.Ordinal),
                    "Without a sprite, the FUEL cell must show only right-aligned digits, not a page-position tag.");

                // Unity's Object != null checks only this native-pointer field; none of the
                // sprite's native methods are invoked. Restore the static field in finally.
                object fakeAsset = RuntimeHelpers.GetUninitializedObject(asset.FieldType);
                for (Type type = asset.FieldType; type != null; type = type.BaseType)
                    type.GetField("m_CachedPtr", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.NonPublic)
                        ?.SetValue(fakeAsset, new IntPtr(1));
                asset.SetValue(null, fakeAsset);
                string decorated = (string)Invoke(session, "FormatMoonPanelRouteLine", route, false, false);
                string visible = decorated.Replace(SpriteMarkup, "#");
                Assert(decorated.Contains(SpriteMarkup, StringComparison.Ordinal)
                    && !decorated.Contains("lgu_fuel", StringComparison.Ordinal)
                    && !decorated.Contains("<pos=", StringComparison.Ordinal)
                    && visible.Length == 60 && visible.Substring(54, 5) == "  #34",
                    "Ship fuel icon must occupy one cell before the digits, right-aligned inside FUEL width five.");
                Type constellationType = _assembly.GetType("Y4NGZCompany.ShipSystems.ShipTerminal.ConstellationInfo", true);
                object constellation = Activator.CreateInstance(constellationType, true);
                Set(constellation, "Unlocked", true);
                ((IList)constellationType.GetField("Routes", Members).GetValue(constellation)).Add(route);
                FieldInfo focus = _sessionType.GetField("_moonMenuFocus", Members);
                focus.SetValue(session, Enum.Parse(focus.FieldType, "Moons"));
                Set(session, "_moonTableRows", 1);
                IList panel = (IList)Invoke(session, "BuildMoonPanelLines", constellation);
                string selected = (string)panel[0].GetType().GetField("Text", Members).GetValue(panel[0]);
                string displayed = Regex.Replace(selected.Replace(SpriteMarkup, "#"), "</?(?:mark|color)(?:=[^>]*)?>", "");
                Assert(selected.Contains(SpriteMarkup + "34", StringComparison.Ordinal)
                    && displayed.Length == 60 && displayed.Substring(54, 5) == "  #34",
                    "The final selected route must retain the entire ship_fuel sprite and digits within 60 visible cells."
                        + $" Visible length={displayed.Length}; raw=[{selected}]; visible=[{displayed}].");
                string current = (string)Invoke(session, "FormatMoonPanelRouteLine", route, true, false);
                Assert(current.Substring(47, 12) == "    IN ORBIT" && !current.Contains(SpriteMarkup, StringComparison.Ordinal),
                    "Current route must not render a fuel quote or icon: IN ORBIT stands over the COST and FUEL columns.");
            }
            finally
            {
                asset.SetValue(null, previous);
            }
        }

        internal static object NewDetailSession(object route, bool fuel = false)
        {
            object session = NewSession(priced: true, contracts: true, fuel: fuel);
            Type constellationType = _assembly.GetType("Y4NGZCompany.ShipSystems.ShipTerminal.ConstellationInfo", true);
            object constellation = Activator.CreateInstance(constellationType, true);
            Set(constellation, "Unlocked", true);
            ((IList)constellationType.GetField("Routes", Members).GetValue(constellation)).Add(route);
            IList constellations = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(constellationType));
            constellations.Add(constellation);
            Set(session, "_constellations", constellations);
            FieldInfo focus = _sessionType.GetField("_moonMenuFocus", Members);
            focus.SetValue(session, Enum.Parse(focus.FieldType, "Moons"));
            Set(session, "_expandedMoonRouteIndex", -1);
            Set(session, "_inlineMoonResultRouteIndex", -1);
            return session;
        }

        internal static string PanelText(object line)
            => (string)line.GetType().GetField("Text", Members).GetValue(line);

        internal static string Visible(string text)
            => Regex.Replace(text.Replace(SpriteMarkup, "#"), "</?(?:mark|color)(?:=[^>]*)?>", "");

        private static string[] DetailLines(object session, string rule)
        {
            IList panel = (IList)Invoke(session, "BuildMoonDetailBoxLines");
            int framedLines = (int)_sessionType.GetField("MoonDetailFramedLines", Members).GetRawConstantValue();
            Assert(framedLines == 15 && panel.Count == framedLines,
                rule + ": the detail panel must be 15 framed lines, got " + panel.Count + ".");
            var lines = new string[panel.Count];
            for (int i = 0; i < lines.Length; i++)
            {
                lines[i] = PanelText(panel[i]);
                Assert(Visible(lines[i]).Length == 60,
                    rule + ": panel line " + i + " must fit 60 visible cells (2 indent + 58 content): [" + lines[i] + "].");
            }
            Type glyphs = _assembly.GetType("Y4NGZCompany.ShipSystems.ShipTerminal.TerminalGlyphs", true);
            string border = (string)glyphs.GetMethod("Rule", Members).Invoke(null, new object[] { 60 });
            Assert(Visible(lines[0]) == border && Visible(lines[lines.Length - 1]) == border,
                rule + ": the top and bottom rules must enclose all body lines.");
            for (int i = 1; i < lines.Length - 1; i++)
                Assert(!Visible(lines[i]).Contains("TITAN", StringComparison.Ordinal),
                    rule + ": the panel has no title row, but line " + i + " names the moon: [" + Visible(lines[i]) + "].");
            Assert(Visible(lines[3]).Trim().Length == 0,
                rule + ": panel line 3 must be the blank row under the value rows, got [" + Visible(lines[3]) + "].");
            return lines;
        }

        // First of the two status rows: the box ends with them and the closing rule.
        private static int StatusRow(string[] lines) => lines.Length - 3;

        internal static void ExpectDetailLines(string[] lines, int first, string[] expected, string rule)
        {
            for (int i = 0; i < expected.Length; i++)
            {
                // Padded to the whole 58-cell body: the fixed cells' trailing blanks are part of the match.
                string content = Visible(lines[first + i]).Substring(2);
                Assert(content == expected[i].PadRight(58),
                    rule + ": detail line " + (first + i) + " must be [" + expected[i]
                        + "] within 58 visible cells, got [" + content + "].");
            }
        }

        internal const string NoSurveyNotes = "No survey notes are available.";

        private static void ContractWrapsToThreeLines()
        {
            const string rule = "ContractWrapsToThreeLines";
            string longText = new string('A', 58) + " " + new string('B', 58) + " "
                + new string('C', 58) + " Contract overflow.";
            // The brief comes first, then one blank row, then the moon description (here the
            // placeholder line: the fixture moon has none).
            foreach ((string description, string[] expected) in new[]
            {
                (longText, new[] { new string('A', 58), new string('B', 58), new string('C', 55) + "...", "", NoSurveyNotes }),
                ("Recover the sealed cargo.", new[] { "Recover the sealed cargo.", "", NoSurveyNotes }),
            })
            {
                WithContract(() =>
                {
                    object session = NewDetailSession(ContractRoute("Titan", "S++", 1560));
                    string[] lines = DetailLines(session, rule);
                    ExpectDetailLines(lines, 4, expected, rule + " brief below the value rows, cut at three lines");
                    ExpectDetailLines(lines, StatusRow(lines), new[] { "", "" }, rule + " reserved status positions");
                }, description);
            }
        }

        private static void DescriptionWrapsToFiveLines()
        {
            const string rule = "DescriptionWrapsToFiveLines";
            string longText = new string('A', 58) + " " + new string('B', 58) + " "
                + new string('C', 58) + " " + new string('D', 58) + " " + new string('E', 58)
                + " Description overflow.";
            WithContract(() =>
            {
                object route = ContractRoute("Titan", "S++", 1560);
                object level = _routeType.GetField("Level", Members).GetValue(route);
                FieldInfo description = _levelType.GetField("LevelDescription", Members);
                object previous = description.GetValue(level);
                object session = NewDetailSession(route);
                try
                {
                    foreach ((string text, string[] expected) in new[]
                    {
                        (longText, new[] { new string('A', 58), new string('B', 58), new string('C', 58), new string('D', 58),
                            new string('E', 55) + "..." }),
                        ("Frozen and hostile.", new[] { "Frozen and hostile.", "", "", "", "" }),
                    })
                    {
                        description.SetValue(level, text);
                        string[] lines = DetailLines(session, rule);
                        ExpectDetailLines(lines, 4, new[] { "Recover the sealed cargo.", "" },
                            rule + " brief, then one blank row before the moon description");
                        ExpectDetailLines(lines, 6, expected, rule + " five description lines after the blank row");
                        ExpectDetailLines(lines, 11, new[] { "" }, rule + " blank row above the status rows");
                        ExpectDetailLines(lines, StatusRow(lines), new[] { "", "" },
                            rule + " reserved status positions");
                    }
                }
                finally
                {
                    description.SetValue(level, previous);
                }
            }, "Recover the sealed cargo.");
        }

        private static void StatusLinesReserved()
        {
            const string rule = "StatusLinesReserved";
            WithContract(() =>
            {
                object route = ContractRoute("Titan", "S++", 1560);
                Set(_routeType.GetField("Level", Members).GetValue(route), "LevelDescription", "Frozen and hostile.");
                object session = NewDetailSession(route);
                string[] baseline = DetailLines(session, rule);
                int status = StatusRow(baseline);
                Assert(status == 12, rule + ": the standalone status rows start at line 12, got " + status + ".");
                ExpectDetailLines(baseline, 4, new[] { "Recover the sealed cargo.", "", "Frozen and hostile.", "", "", "", "", "" },
                    rule + " brief, blank row and description positions");
                ExpectDetailLines(baseline, status, new[] { "", "" }, rule + " initial status reservation");
                try
                {
                    Set(session, "_inlineMoonResultRouteIndex", 1560);
                    Set(session, "_lastResultText", new string('R', 58) + " " + new string('S', 58) + " Route result overflow.");
                    string[] result = DetailLines(session, rule);
                    ExpectDetailLines(result, status, new[] { new string('R', 58), new string('S', 55) + "..." },
                        rule + " route result uses only the last two body lines");

                    Set(session, "_inlineMoonResultRouteIndex", -1);
                    Set(session, "_lastResultText", null);
                    Invoke(session, "SubmitMoonMenuSelection");
                    string[] pending = DetailLines(session, rule);
                    ExpectDetailLines(pending, status, new[] { "ENTER AGAIN TO CONFIRM ROUTE", "" },
                        rule + " first ENTER uses one status line and preserves the second");
                    for (int i = 0; i < baseline.Length; i++)
                    {
                        if (i == status || i == status + 1)
                            continue;
                        Assert(result[i] == baseline[i] && pending[i] == baseline[i],
                            rule + ": route results and pending confirmation must not move or replace panel line " + i + ".");
                    }
                }
                finally
                {
                    Set(session, "_inlineMoonResultRouteIndex", -1);
                    Set(session, "_expandedMoonRouteIndex", -1);
                    Set(session, "_lastResultText", null);
                }
            }, "Recover the sealed cargo.");
        }

        private static object NewSummaryDetailSession(bool byLevelId = false, bool fuel = false)
        {
            // byLevelId exercises level-id precedence over a different route's assignment.
            int routeIndex = byLevelId ? 1561 : 1560;
            object route = ContractRoute("Titan", "S++", routeIndex);
            object level = _routeType.GetField("Level", Members).GetValue(route);
            for (Type type = _levelType; type != null; type = type.BaseType)
                type.GetField("m_CachedPtr", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.SetValue(level, new IntPtr(1));
            Set(level, "levelID", byLevelId ? 1560 : -1);
            // Core's real SpecialMoonRule reads this live level: a level that spawns nothing counts as
            // special, which would strip REWARD and SECURITY, so these fixtures stay ordinary moons.
            Set(level, "spawnEnemiesAndScrap", true);
            Set(level, "LevelDescription", new string('D', 58) + " " + new string('E', 58) + " "
                + new string('F', 58) + " " + new string('G', 58) + " Description overflow.");
            object session = NewDetailSession(route, fuel: fuel);
            if (fuel)
            {
                // An affordable cross-constellation quote: entry 20 + moon 14 = 34.
                object quote = Activator.CreateInstance(_quoteType, Members, null,
                    new object[] { true, true, false, 200f, 200f, 0f, 20f, 14f, "route", "system", "system", "" }, null);
                ((IDictionary)_sessionType.GetField("_fuelQuotes", Members).GetValue(session))[routeIndex] = quote;
            }
            Set(session, "_inlineMoonResultRouteIndex", routeIndex);
            Set(session, "_lastResultText", new string('R', 58) + " " + new string('S', 58) + " Route result overflow.");
            return session;
        }

        private static string[] SummaryDetailLines(object session, string rule, bool assigned = true)
        {
            string[] lines = DetailLines(session, rule);
            // Rows 3-11: the blank row, then the brief (when assigned), one blank row and the five
            // description rows; or the description alone from row 4. Blank rows fill the rest.
            ExpectDetailLines(lines, 3, assigned
                ? new[] { "", "Recover the sealed cargo.", "", new string('D', 58), new string('E', 58), new string('F', 58),
                    new string('G', 58), "Description overflow.", "" }
                : new[] { "", new string('D', 58), new string('E', 58), new string('F', 58), new string('G', 58),
                    "Description overflow.", "", "", "" },
                rule + " brief and description rows");
            ExpectDetailLines(lines, StatusRow(lines), new[] { new string('R', 58), new string('S', 55) + "..." },
                rule + " both status rows remain visible");
            return lines;
        }

        // #1904 S4/S8: the value rows are three fixed blocks (RISK/WEATHER at body columns 0/8, COST/FUEL at 24/29,
        // REWARD/SECURITY at 36/45): every label Accent, every value White except the RISK tier colour and a
        // flagged (Warning) weather; fuel is the one total; SECURITY is a word; no PENALTY row. The level-id
        // fixture has levelID 1560 but RouteIndex 1561, and the security publisher answers only the level
        // id, so an index lookup cannot pass this row.
        private static void CostRewardFuelSecurityRows()
        {
            const string rule = "CostRewardFuelSecurityRows";
            const string reward = "QUOTA -10%";
            WithFuelSprite(true, () => WithContract(() => WithSecurity(() =>
            {
                string[] lines = SummaryDetailLines(NewSummaryDetailSession(byLevelId: true, fuel: true), rule);
                Assert(lines.Length == 15, rule + ": the box is 15 lines.");
                string row1 = Expected(Left("RISK", "S++", "Risk"), Mid("COST", "$700", "White"), Right("REWARD", reward, "White"));
                string row2 = Expected(Left("WEATHER", "Eclipsed", "Warning"), Mid("FUEL", SpriteMarkup + "34", "White"),
                    Right("SECURITY", "POSSIBLE", "White"));
                // Lines 0 and 14 are the rules, asserted by DetailLines.
                ExpectDetailLines(lines, 1, new[]
                {
                    Plain(row1), Plain(row2), "",
                    "Recover the sealed cargo.", "",
                    new string('D', 58), new string('E', 58), new string('F', 58), new string('G', 58), "Description overflow.",
                    "",
                    new string('R', 58), new string('S', 55) + "..."
                }, rule + " the whole detail block between the rules");
                Assert(lines[1] == row1,
                    rule + ": COST/RISK/REWARD labels must be Accent, COST and REWARD White, RISK its tier colour, got [" + lines[1] + "].");
                Assert(lines[2] == row2,
                    rule + ": the one fuel total (sprite touching its number), a Warning flagged weather and SECURITY as a word, got [" + lines[2] + "].");
                foreach (string line in lines)
                    Assert(!Visible(line).Contains("PENALTY", StringComparison.Ordinal)
                        && !Visible(line).Contains("QUOTA +15%", StringComparison.Ordinal)
                        && !Visible(line).Contains("%)", StringComparison.Ordinal),
                        rule + ": a supplied penalty summary and a security percentage must not be printed.");
            }, "B", true, 55), "Recover the sealed cargo.", " \tQUOTA   -10%\r\n ", "QUOTA +15%"));
        }

        // Without Contracted there is no reward to quote and the REWARD place stays empty: no label, no
        // dash (#1760 W15-D). The security row works without Contracted as well, on a moon Core's
        // special-moon rule keeps ordinary (NewSummaryDetailSession spawns enemies and scrap).
        private static void NoContractedLeavesRewardBlank()
        {
            const string rule = "NoContractedLeavesRewardBlank";
            ResetSpecialMoonRule();
            WithoutDirectory(() => WithSecurity(() =>
            {
                string[] lines = DetailLines(NewSummaryDetailSession(byLevelId: true), rule);
                string row1 = Expected(Left("RISK", "S++", "Risk"), Mid("COST", "$700", "White"));
                string row2 = Expected(Left("WEATHER", "Eclipsed", "Warning"), Right("SECURITY", "POSSIBLE", "White"));
                ExpectDetailLines(lines, 1, new[]
                {
                    Plain(row1), Plain(row2), "",
                    new string('D', 58), new string('E', 58), new string('F', 58), new string('G', 58), "Description overflow.",
                    "", "", "",
                    new string('R', 58), new string('S', 55) + "..."
                }, rule + " blank reward place, security, no brief and five description rows from row 4");
                Assert(lines[1] == row1,
                    rule + ": the REWARD place must be plain spaces, no label and no dash, got [" + lines[1] + "].");
            }, "S", true, 85));
        }

        // An absent publisher and a level the publisher does not know both mean "no security
        // information": the right place stays empty, with no orphan label.
        private static void UnknownSecurityLeavesSlotBlank()
        {
            const string rule = "UnknownSecurityLeavesSlotBlank";
            WithFuelSprite(false, () => WithContract(() =>
            {
                foreach (bool publisherForOtherLevel in new[] { false, true })
                {
                    Action check = () =>
                    {
                        string[] lines = SummaryDetailLines(NewSummaryDetailSession(byLevelId: true, fuel: true), rule);
                        Assert(lines[2] == Expected(Left("WEATHER", "Eclipsed", "Warning"), Mid("FUEL", "34", "White")),
                            rule + ": the fuel total and the weather must stand in their places with the right block blank, got [" + lines[2] + "].");
                        foreach (string line in lines)
                            Assert(!Visible(line).Contains("SECURITY", StringComparison.Ordinal),
                                rule + ": no SECURITY text without security information.");
                    };
                    if (publisherForOtherLevel)
                        WithSecurity(check, "B", true, 55, levelId: 1562);
                    else
                        WithSecurity(check);
                }
            }, "Recover the sealed cargo.", "QUOTA -10%", "QUOTA +15%"));
        }

        private static void DisabledSecurityShowsNone()
        {
            const string rule = "DisabledSecurityShowsNone";
            WithContract(() => WithSecurity(() =>
            {
                string[] lines = SummaryDetailLines(NewSummaryDetailSession(byLevelId: true), rule);
                Assert(lines[2] == Expected(Left("WEATHER", "Eclipsed", "Warning"), Right("SECURITY", "NONE", "White")),
                    rule + ": disabled security says NONE (White, behind an Accent label), got [" + lines[2] + "].");
            }, "D", false, 0), "Recover the sealed cargo.", "QUOTA -10%", "QUOTA +15%");
        }

        // A reward too long for its place loses its tail inside the place, never COST: with or without COST the
        // REWARD label stays at body column 36 and the value is trimmed to the 13 cells from column 45.
        private static void LongRewardTrimsInItsPlace()
        {
            const string rule = "LongRewardTrimsInItsPlace";
            string trimmed = new string('A', 12) + ".";
            foreach ((int price, string cost) in new[] { (700, "$700"), (0, null) })
            {
                WithContract(() =>
                {
                    object route = ContractRoute("Titan", "S++", 1560);
                    Set(route, "Price", price);
                    string[] lines = DetailLines(NewDetailSession(route), rule);
                    Assert(lines[1] == Expected(Left("RISK", "S++", "Risk"), Mid("COST", cost, "White"), Right("REWARD", trimmed, "White")),
                        rule + " price " + price + ": the reward must be trimmed to 13 cells at column 45, got [" + lines[1] + "].");
                    Assert(Visible(lines[1]).IndexOf("REWARD ", StringComparison.Ordinal) == 38,
                        rule + ": the REWARD label must sit at body column 36 (visible 38) with price " + price + ".");
                }, "Recover the sealed cargo.", new string('A', 60), "");
            }
        }

        // A reward list too long for its place shows the first reward and how many more, never half a number.
        private static void RewardCellShowsFirstRewardPlusCount()
        {
            const string rule = "RewardCellShowsFirstRewardPlusCount";
            WithContract(() =>
            {
                object route = ContractRoute("Titan", "S++", 1560);
                Set(route, "Price", 700);
                string[] lines = DetailLines(NewDetailSession(route), rule);
                Assert(lines[1] == Expected(Left("RISK", "S++", "Risk"), Mid("COST", "$700", "White"), Right("REWARD", "QUOTA -20% +1", "White")),
                    rule + ": the cell must read the first reward and +1, got [" + lines[1] + "].");
            }, "Recover the sealed cargo.", "QUOTA -20%, HAZARD PAY: QUOTA -10%", "");
        }

        // #1760 + #1904 S4: a moon Contracted has no assignment for shows a blank CONTRACT cell, never "-", "None"
        // or "NO CONTRACT"; its panel names no contract. An assigned moon is untouched.
        private static void EmptyContractCellIsBlank()
        {
            const string rule = "EmptyContractCellIsBlank";
            WithContract(() =>
            {
                // No fuel column, so no fuel quote is needed; the CONTRACT column is found from the header.
                object session = NewSession(priced: true, contracts: true, fuel: false);
                int column = ((string)Invoke(session, "FormatMoonPanelHeader")).IndexOf("CONTRACT", StringComparison.Ordinal);
                Assert(Row(session, "Titan", 1599).Substring(column, 11) == new string(' ', 11),
                    rule + ": the CONTRACT cell of an unassigned moon must be blank, got [" + Row(session, "Titan", 1599) + "].");
                Assert(Row(session, "Titan", 1560).Substring(column, 11) == "Containment",
                    rule + ": an assigned moon keeps its tag.");

                DetailLines(NewDetailSession(ContractRoute("Titan", "S++", 1599)), rule);
            });
        }

        // #1760 W14-A (#1817): Contracted publishes a "-" placeholder for a special moon (tag and
        // display name "-", no title, briefing or description; HasContent true). It reads like
        // an unassigned moon: a blank CONTRACT cell, no brief (the moon description starts at row 4),
        // and no directive sentence anywhere. An unassigned moon with Contracted loaded reads the same.
        private static void DashAssignmentLeavesBlankCellAndBrief()
        {
            const string rule = "DashAssignmentLeavesBlankCellAndBrief";
            WithContract(() =>
            {
                object session = NewSession(priced: true, contracts: true, fuel: false);
                int column = ((string)Invoke(session, "FormatMoonPanelHeader")).IndexOf("CONTRACT", StringComparison.Ordinal);
                Assert(Row(session, "Titan", 1562).Substring(column, 11) == new string(' ', 11),
                    rule + ": the CONTRACT cell of a dash assignment must be blank, got [" + Row(session, "Titan", 1562) + "].");

                foreach (int routeIndex in new[] { 1562, 1599 })
                {
                    string[] lines = DetailLines(NewDetailSession(ContractRoute("Titan", "S++", routeIndex)), rule);
                    ExpectDetailLines(lines, 3, new[] { "", NoSurveyNotes, "" },
                        rule + " route " + routeIndex + " has no brief: the description starts at row 4");
                    foreach (string line in lines)
                        Assert(!Visible(line).Contains("No additional Company directive", StringComparison.Ordinal),
                            rule + ": route " + routeIndex + " must not show the directive sentence, got [" + Visible(line) + "].");
                }
            }, dashAssignment: true);
        }

        // A summary-only presentation is not an assignment: its reward is not quoted (the REWARD
        // place stays empty) and its penalty is never printed.
        private static void SummaryOnlyPresentationIsNotAnAssignment()
        {
            const string rule = "SummaryOnlyPresentationIsNotAnAssignment";
            WithContract(() =>
            {
                string[] lines = SummaryDetailLines(NewSummaryDetailSession(), rule, assigned: false);
                ExpectDetailLines(lines, 1, new[]
                {
                    Plain(Expected(Left("RISK", "S++", "Risk"), Mid("COST", "$700", "White"))),
                    Plain(Expected(Left("WEATHER", "Eclipsed", "Warning")))
                }, rule + " no assignment, no reward");
                ExpectDetailLines(lines, 4, new[]
                {
                    new string('D', 58), new string('E', 58), new string('F', 58), new string('G', 58), "Description overflow."
                }, rule + " five description rows from row 4");
                foreach (string line in lines)
                    Assert(!Visible(line).Contains("+$100 CREDITS", StringComparison.Ordinal)
                        && !Visible(line).Contains("QUOTA", StringComparison.Ordinal)
                        && !Visible(line).Contains("PENALTY", StringComparison.Ordinal),
                        rule + ": a summary-only presentation must not invent outcome text.");
            }, rewardSummary: "+$100 CREDITS", penaltySummary: "QUOTA +20%", summariesOnly: true);
        }

        // #1760 D3 + #1904 S4: with no directory registered (no Contracted) and with one but no
        // assignment the panel has no brief. The rows stay blank and the panel keeps its height.
        private static void NoDirectoryKeepsPanelAndOmitsCompanyDirective()
        {
            const string rule = "NoDirectoryKeepsPanelAndOmitsCompanyDirective";
            const string directive = "No additional Company directive";
            string[] withDirectory = null;
            WithContract(() =>
                withDirectory = DetailLines(NewDetailSession(ContractRoute("Titan", "S++", 1599)), rule));

            string[] withoutDirectory = null;
            WithoutDirectory(() =>
                withoutDirectory = DetailLines(NewDetailSession(ContractRoute("Titan", "S++", 1599)), rule));
            Assert(withoutDirectory.Length == withDirectory.Length,
                rule + ": the panel height must not change with the directory.");
            foreach (string[] panel in new[] { withDirectory, withoutDirectory })
            {
                ExpectDetailLines(panel, 3, new[] { "", NoSurveyNotes, "" }, rule + " no brief box");
                foreach (string line in panel)
                    Assert(!Visible(line).Contains(directive, StringComparison.Ordinal),
                        rule + ": no Company directive sentence with or without a directory.");
            }
            for (int i = 0; i < withDirectory.Length; i++)
            {
                Assert(withoutDirectory[i] == withDirectory[i],
                    rule + ": panel line " + i + " must not move when the directory is absent.");
            }
        }

        private static void WithoutDirectory(Action test)
        {
            LoadProduction();
            Assembly core = Assembly.Load("Y4NGZCore");
            Type directoryType = core.GetType("Y4NGZCore.Modules.Objectives.IMoonAssignmentDirectory", true);
            Type registry = core.GetType("Y4NGZCore.Modules.ModuleCapabilityRegistry", true);
            Type capabilities = core.GetType("Y4NGZCore.Modules.ModuleCapabilities", true);
            string key = (string)capabilities.GetField("MoonAssignments").GetRawConstantValue();
            object previous = registry.GetMethod("Get").MakeGenericMethod(directoryType).Invoke(null, new object[] { key });
            if (previous != null)
                registry.GetMethod("Unregister").Invoke(null, new[] { key, previous });
            try
            {
                test();
            }
            finally
            {
                if (previous != null)
                    registry.GetMethod("Register").Invoke(null, new[] { key, previous });
            }
        }

        // #1760 D2: the MOONS page lists MoonDataProvider.BuildConstellations, which starts from
        // DiscoverRoutes. Real DLL, real game types; only the visibility owner's answer
        // is replaced, through MoonRouteVisibility's seam (its own rules are the 1760-D2-R1..R6 and
        // 1760-W14A rows). Beta (hidden by one owner) is dropped and its owner named; Delta spawns
        // nothing and only LLL IsRouteHidden hides it, so Core's SpecialMoonRule keeps it and says so;
        // Epsilon spawns nothing too but DawnLib also hides it (the live End case), so it is dropped.
        private static void DiscoverRoutesDropsHiddenRoutes()
        {
            const string rule = "DiscoverRoutesDropsHiddenRoutes";
            LoadProduction();
            // Core's rule is static state shared with other rows: no configured list, so only level data decides.
            Assembly.Load("Y4NGZCore").GetType("Y4NGZCompany.Core.SpecialMoonRule", true)
                .GetMethod("Configure", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { null });
            Assembly game = _levelType.Assembly;
            Type nodeType = game.GetType("TerminalNode", true);
            Type keywordType = game.GetType("TerminalKeyword", true);
            Type nounType = game.GetType("CompatibleNoun", true);
            Type nodesListType = game.GetType("TerminalNodesList", true);
            Type terminalType = game.GetType("Terminal", true);
            Type roundType = game.GetType("StartOfRound", true);
            Type provider = _assembly.GetType("Y4NGZCompany.ShipSystems.ShipTerminal.MoonDataProvider", true);
            Type visibility = _assembly.GetType("Y4NGZCompany.ShipSystems.ShipTerminal.MoonRouteVisibility", true);

            string[] names = { "Alpha", "Beta", "Gamma", "Delta", "Epsilon" };
            Array levels = Array.CreateInstance(_levelType, names.Length);
            Array nouns = Array.CreateInstance(nounType, names.Length);
            for (int i = 0; i < names.Length; i++)
            {
                object level = LiveUnityObject(_levelType);
                Set(level, "PlanetName", names[i]);
                Set(level, "levelID", i);
                // An uninitialized level spawns nothing, which Core's SpecialMoonRule counts as special:
                // only Delta and Epsilon are meant to be (#1760 W14-A), so every other level spawns.
                Set(level, "spawnEnemiesAndScrap", i < 3);
                levels.SetValue(level, i);
                object node = LiveUnityObject(nodeType);
                Set(node, "buyRerouteToMoon", i);
                object noun = LiveUnityObject(keywordType);
                Set(noun, "word", names[i].ToLowerInvariant());
                object pair = RuntimeHelpers.GetUninitializedObject(nounType);
                Set(pair, "noun", noun);
                Set(pair, "result", node);
                nouns.SetValue(pair, i);
            }
            object routeVerb = LiveUnityObject(keywordType);
            Set(routeVerb, "word", "route");
            Set(routeVerb, "isVerb", true);
            Set(routeVerb, "compatibleNouns", nouns);
            Array keywords = Array.CreateInstance(keywordType, 1);
            keywords.SetValue(routeVerb, 0);
            object nodesList = RuntimeHelpers.GetUninitializedObject(nodesListType);
            Set(nodesList, "allKeywords", keywords);
            object terminal = RuntimeHelpers.GetUninitializedObject(terminalType);
            Set(terminal, "terminalNodes", nodesList);
            object round = RuntimeHelpers.GetUninitializedObject(roundType);
            Set(round, "levels", levels);

            FieldInfo instance = roundType.GetField("Instance", Members)
                ?? roundType.GetField("<Instance>k__BackingField", Members);
            PropertyInfo seam = visibility.GetProperty("IsHiddenOverrideForTests", Members);
            Type hidersType = _assembly.GetType("Y4NGZCompany.ShipSystems.ShipTerminal.RouteHiders", true);
            MethodInfo discover = provider.GetMethod("DiscoverRoutes", Members);
            MethodInfo buildConstellations = provider.GetMethod("BuildConstellations", Members);
            Type constellationType = _assembly.GetType("Y4NGZCompany.ShipSystems.ShipTerminal.ConstellationInfo", true);
            FieldInfo constellationRoutes = constellationType.GetField("Routes", Members);
            FieldInfo routeLevel = _routeType.GetField("Level", Members);
            object previousInstance = instance.GetValue(null);
            object previousSeam = seam.GetValue(null);
            try
            {
                instance.SetValue(null, round);
                Type predicate = typeof(Func<,>).MakeGenericType(_levelType, hidersType);
                System.Linq.Expressions.ParameterExpression parameter = System.Linq.Expressions.Expression.Parameter(_levelType);
                MethodInfo ownerBits = typeof(MoonsColumnRows).GetMethod(nameof(HiddenOwnerBits), BindingFlags.NonPublic | BindingFlags.Static);

                seam.SetValue(null, System.Linq.Expressions.Expression.Lambda(predicate, System.Linq.Expressions.Expression.Convert(
                    System.Linq.Expressions.Expression.Call(
                        ownerBits, System.Linq.Expressions.Expression.Convert(parameter, typeof(object))), hidersType), parameter).Compile());
                object[] arguments = { terminal, null };
                IList routes = (IList)discover.Invoke(null, arguments);
                var listed = new List<string>();
                foreach (object route in routes)
                    listed.Add((string)_levelType.GetField("PlanetName", Members).GetValue(routeLevel.GetValue(route)));
                Assert(string.Join(",", listed) == "Alpha,Gamma,Delta",
                    rule + ": the route the owner hides must not be listed, a special one it hides must be, got [" + string.Join(",", listed) + "].");
                Assert((string)arguments[1] ==
                    "[Moons] Not listing 2 moon(s) without a usable route: Beta (hidden by LethalLevelLoader IsRouteHidden); Epsilon (hidden by LethalLevelLoader IsRouteHidden and DawnLib HiddenPurchaseResult)."
                    + " [Moons] Listing 1 special moon(s) a route owner hides: Delta (LethalLevelLoader IsRouteHidden; special NonSpawning; route noun delta).",
                    rule + ": the skip log must name the hidden moons with their owners and report the kept special one, got [" + arguments[1] + "].");

                object[] catalogArguments = { terminal, null, Type.Missing };
                IList constellations = (IList)buildConstellations.Invoke(null, catalogArguments);
                var catalogNames = new HashSet<string>(StringComparer.Ordinal);
                foreach (object constellation in constellations)
                {
                    if (constellation == null || constellationRoutes.GetValue(constellation) is not IList members)
                        continue;

                    foreach (object route in members)
                    {
                        object level = route == null ? null : routeLevel.GetValue(route);
                        if (level == null)
                            continue;

                        catalogNames.Add((string)_levelType.GetField("PlanetName", Members).GetValue(level));
                    }
                }
                Assert(catalogNames.SetEquals(new[] { "Alpha", "Gamma", "Delta" }),
                    rule + ": the published constellation routes must omit Beta and Epsilon and retain Alpha, Gamma and the special Delta, got ["
                        + string.Join(",", catalogNames) + "].");

                seam.SetValue(null, null);
                seam.SetValue(null, System.Linq.Expressions.Expression.Lambda(predicate,
                    System.Linq.Expressions.Expression.Constant(Enum.ToObject(hidersType, 0), hidersType), parameter).Compile());
                arguments = new object[] { terminal, null };
                routes = (IList)discover.Invoke(null, arguments);
                Assert(routes.Count == 5 && arguments[1] == null,
                    rule + ": with nothing hidden every resolved route is listed, got " + routes.Count + ".");
            }
            finally
            {
                seam.SetValue(null, previousSeam);
                instance.SetValue(null, previousInstance);
            }
        }

        // The seam's answer as RouteHiders bits: Beta is hidden by LethalLevelLoader, Delta by LethalLevelLoader
        // alone, Epsilon by both owners.
        private static int HiddenOwnerBits(object level)
        {
            string name = (string)level.GetType().GetField("PlanetName", Members).GetValue(level);
            return name == "Beta" || name == "Delta" ? 1 : name == "Epsilon" ? 1 | 4 : 0;
        }

        // A Unity object the engine counts as alive without a native side: the same m_CachedPtr
        // stand-in NewSummaryDetailSession uses, so `== null` checks in production code see it.
        internal static object LiveUnityObject(Type type)
        {
            object value = RuntimeHelpers.GetUninitializedObject(type);
            for (Type t = type; t != null; t = t.BaseType)
                t.GetField("m_CachedPtr", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.SetValue(value, new IntPtr(1));
            return value;
        }

        internal static string PaletteText(string text, string name)
        {
            Type palette = _assembly.GetType("Y4NGZCompany.ShipSystems.ShipTerminal.TerminalPalette", true);
            string color = (string)palette.GetProperty(name, Members).GetValue(null);
            return (string)palette.GetMethod("Colorize", Members).Invoke(null, new object[] { text, color });
        }

        internal static void WithFuelSprite(bool available, Action test)
        {
            Type sprite = _assembly.GetType("Y4NGZCompany.ShipSystems.Fuel.FuelTerminalSprite", true);
            FieldInfo asset = sprite.GetField("_asset", Members);
            object previous = asset.GetValue(null);
            try
            {
                object fakeAsset = available ? RuntimeHelpers.GetUninitializedObject(asset.FieldType) : null;
                if (available)
                {
                    for (Type type = asset.FieldType; type != null; type = type.BaseType)
                        type.GetField("m_CachedPtr", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.NonPublic)
                            ?.SetValue(fakeAsset, new IntPtr(1));
                }
                asset.SetValue(null, fakeAsset);
                test();
            }
            finally
            {
                asset.SetValue(null, previous);
            }
        }

        // The three fixed value blocks of a value row (#1904 S4/S8), as (body column, text, colour role)
        // pieces: the Accent label and the value. An absent value gives no pieces, label included.
        // Body columns: label/value at 0/8 (RISK, WEATHER, ARRIVE), 24/29 (COST, FUEL), 36/45 (REWARD, SECURITY, MOONS).
        internal static (int Col, string Text, string Role)[] Left(string label, string value, string role)
            => Block(0, 8, label, value, role);

        internal static (int Col, string Text, string Role)[] Mid(string label, string value, string role)
            => Block(24, 29, label, value, role);

        internal static (int Col, string Text, string Role)[] Right(string label, string value, string role)
            => Block(36, 45, label, value, role);

        private static (int Col, string Text, string Role)[] Block(int labelColumn, int valueColumn, string label, string value, string role)
            => string.IsNullOrEmpty(value)
                ? new (int, string, string)[0]
                : new[] { (labelColumn, label, "Accent"), (valueColumn, value, role) };

        // One whole detail value row as the page draws it: 2 indent, the coloured pieces, blanks to 58 cells.
        // Role "Risk" is the RiskTier colour of the text; any other role names a TerminalPalette colour.
        internal static string Expected(params (int Col, string Text, string Role)[][] blocks)
        {
            var row = new System.Text.StringBuilder("  ");
            int used = 0;
            foreach ((int Col, string Text, string Role)[] block in blocks)
            {
                foreach ((int Col, string Text, string Role) piece in block)
                {
                    row.Append(' ', piece.Col - used);
                    row.Append(piece.Role == "Risk" ? RiskText(piece.Text) : PaletteText(piece.Text, piece.Role));
                    used = piece.Col + piece.Text.Replace(SpriteMarkup, "#").Length;
                }
            }
            row.Append(' ', 58 - used);
            return row.ToString();
        }

        // The visible 58-cell body of an Expected row.
        private static string Plain(string expectedRow) => Visible(expectedRow).Substring(2);

        private static string RiskText(string text)
        {
            Type palette = _assembly.GetType("Y4NGZCompany.ShipSystems.ShipTerminal.TerminalPalette", true);
            string color = (string)palette.GetMethod("RiskTier", Members).Invoke(null, new object[] { text });
            return (string)palette.GetMethod("Colorize", Members).Invoke(null, new object[] { text, color });
        }

        // Core's rule is static state shared with other rows: no configured list, so only level data decides.
        internal static void ResetSpecialMoonRule()
        {
            LoadProduction();
            Assembly.Load("Y4NGZCore").GetType("Y4NGZCompany.Core.SpecialMoonRule", true)
                .GetMethod("Configure", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { null });
        }

        // #1760 D1 + #1904 S4: the fuel value sits in the FUEL place of value row 2 behind an Accent label, one number
        // (entry charge included) touching its sprite, White when affordable and Warning when not. Unavailable
        // and zero fuel are blank places: no label either.
        private static void FuelValueColours()
        {
            LoadProduction();
            foreach (var sample in new[]
            {
                (Name: "same constellation", Sprite: true, Available: true, Affordable: true, Current: true, Entry: 0f, Moon: 14f, Value: SpriteMarkup + "14", Color: "White"),
                (Name: "cross constellation", Sprite: true, Available: true, Affordable: true, Current: false, Entry: 20f, Moon: 14f, Value: SpriteMarkup + "34", Color: "White"),
                (Name: "unaffordable", Sprite: true, Available: true, Affordable: false, Current: false, Entry: 20f, Moon: 14f, Value: SpriteMarkup + "34", Color: "Warning"),
                (Name: "missing sprite", Sprite: false, Available: true, Affordable: true, Current: true, Entry: 0f, Moon: 14f, Value: "14", Color: "White"),
                (Name: "cross constellation without sprite", Sprite: false, Available: true, Affordable: true, Current: false, Entry: 20f, Moon: 14f, Value: "34", Color: "White"),
                (Name: "unavailable with sprite", Sprite: true, Available: false, Affordable: false, Current: false, Entry: 0f, Moon: 14f, Value: (string)null, Color: "White"),
                (Name: "unavailable without sprite", Sprite: false, Available: false, Affordable: false, Current: false, Entry: 0f, Moon: 14f, Value: (string)null, Color: "White"),
                (Name: "zero bill", Sprite: true, Available: true, Affordable: true, Current: false, Entry: 0f, Moon: 0f, Value: (string)null, Color: "White"),
            })
            {
                // No security publisher: the right block of the row stays empty.
                WithFuelSprite(sample.Sprite, () => WithSecurity(() =>
                {
                    const int routeIndex = -107;
                    object route = NewRoute("Titan", "S++", routeIndex);
                    object session = NewDetailSession(route, fuel: true);
                    // ShipFuelQuote stores the supplied entry cost unchanged; current-constellation
                    // quotes must explicitly supply zero. The page cache is keyed by RouteIndex.
                    object quote = Activator.CreateInstance(_quoteType, Members, null,
                        new object[] { sample.Available, sample.Affordable, sample.Current, sample.Affordable ? 200f : 10f,
                            200f, 0f, sample.Entry, sample.Moon, "route", "system", "system", "" }, null);
                    IDictionary quotes = (IDictionary)_sessionType.GetField("_fuelQuotes", Members).GetValue(session);
                    quotes[routeIndex] = quote;
                    IList panel = (IList)Invoke(session, "BuildMoonDetailBoxLines");
                    string actual = PanelText(panel[2]);
                    // The fixture's level is a dead Unity object, so its weather reads "Unknown" (White).
                    string expected = Expected(Left("WEATHER", "Unknown", "White"), Mid("FUEL", sample.Value, sample.Color));
                    string rule = "FuelValueColours " + sample.Name;
                    Assert(actual == expected,
                        rule + ": the single " + sample.Color + " fuel value must retain exact markup and padding."
                            + " Expected [" + expected + "], got [" + actual + "].");
                    Assert(Visible(actual).Length == 60,
                        rule + ": the fuel sprite must count as one cell in the 58-cell body.");
                    Assert(sample.Value != null || !Visible(actual).Contains("FUEL", StringComparison.Ordinal),
                        rule + ": an unavailable or zero fuel bill leaves its whole place empty, label included.");
                    Assert(!actual.Contains("SECURITY", StringComparison.Ordinal)
                        && !actual.Contains("TANK", StringComparison.OrdinalIgnoreCase)
                        && !actual.Contains("jump", StringComparison.OrdinalIgnoreCase)
                        && !actual.Contains("land", StringComparison.OrdinalIgnoreCase),
                        rule + ": only the fuel cost belongs in this place, never TANK, jump, land or a security label.");
                }));
            }
        }

        // #1760 W15-D + #1904 S4/S8 (Lawson): the two value rows are three fixed blocks. RISK/WEATHER label at body
        // column 0 (visible 2) and value at 8; COST/FUEL at 24/29; REWARD/SECURITY at 36/45. A label never
        // moves with another block or its own value, and a missing value leaves its whole place blank: no
        // label, no dash, no `a + b = c` fuel sum.
        private static void FixedCellColumns()
        {
            const string rule = "FixedCellColumns";
            ResetSpecialMoonRule();

            // (a) Every category: contract + reward, cost, the crossing fuel total, security.
            WithFuelSprite(true, () => WithContract(() => WithSecurity(() =>
            {
                string[] lines = SummaryDetailLines(NewSummaryDetailSession(byLevelId: true, fuel: true), rule + " (a)");
                AssertFixedCells(rule + " (a) every category", lines,
                    "$700", "S++", "QUOTA -10%", "#34", "Eclipsed", "POSSIBLE");
            }, "B", true, 55), "Recover the sealed cargo.", "QUOTA -10%", "QUOTA +15%"));

            // (b) The route under the ship: an empty COST place, no fuel quote, on a special moon with no
            // Contracted (no reward, no security although the publisher answers for its level id).
            WithFuelSprite(true, () => WithoutDirectory(() => WithSecurity(() => WithCurrentRoute(1560, () =>
            {
                object route = LiveRoute(1560, 1560, spawns: false);
                Assert(CurrentRoute(route) && LocalRuleSaysSpecial(route),
                    rule + " (b): the fixture must be the current route and a moon the local rule flags.");
                string[] lines = DetailLines(NewDetailSession(route, fuel: true), rule + " (b)");
                AssertFixedCells(rule + " (b) none", lines, null, "S++", null, null, "Eclipsed", null);
            }), "B", true, 55, levelId: 1560)));

            // (c) A 60-cell reward is trimmed inside its own place; its label does not move.
            WithContract(() =>
            {
                string[] lines = DetailLines(NewDetailSession(ContractRoute("Titan", "S++", 1560)), rule + " (c)");
                AssertFixedCells(rule + " (c) long reward", lines,
                    "$700", "S++", new string('A', 12) + ".", null, "Unknown", null);
            }, "Recover the sealed cargo.", new string('A', 60), "");

            // (d) A constellation-crossing quote (entry 20 + moon 14) is one total, with no contract rows.
            WithFuelSprite(true, () => WithoutDirectory(() => WithSecurity(() =>
            {
                string[] lines = SummaryDetailLines(NewSummaryDetailSession(byLevelId: true, fuel: true), rule + " (d)", assigned: false);
                AssertFixedCells(rule + " (d) crossing fuel", lines, "$700", "S++", null, "#34", "Eclipsed", null);
            })));

            // (e) A moon the security publisher does not know leaves the whole SECURITY place blank.
            WithFuelSprite(true, () => WithContract(() => WithSecurity(() =>
            {
                string[] lines = SummaryDetailLines(NewSummaryDetailSession(byLevelId: true, fuel: true), rule + " (e)");
                AssertFixedCells(rule + " (e) no security", lines,
                    "$700", "S++", "QUOTA -10%", "#34", "Eclipsed", null);
            }, "B", true, 55, levelId: 1562), "Recover the sealed cargo.", "QUOTA -10%", "QUOTA +15%"));
        }

        // #1760 W15-D: Contracted's placeholder carries the HOST's verdict, so a client does not re-decide it
        // from its own rule, and a real assignment is never hidden by the local rule.
        private static void HostVerdictDecidesNoContract()
        {
            const string rule = "HostVerdictDecidesNoContract";
            ResetSpecialMoonRule();

            // (i) The host says no contract (placeholder at 1562) on a moon the local rule would NOT flag.
            WithContract(() => WithSecurity(() =>
            {
                object route = LiveRoute(1562, 1562, spawns: true);
                Assert(!LocalRuleSaysSpecial(route), rule + " (i): the fixture moon must be one the local rule keeps ordinary.");
                string[] lines = DetailLines(NewDetailSession(route), rule + " (i)");
                AssertFixedCells(rule + " (i) placeholder", lines, "$700", "S++", null, null, "Eclipsed", null);
            }, "B", true, 55, levelId: 1562), dashAssignment: true);

            // (ii) A real assignment on a moon the local rule DOES flag keeps its reward and security.
            WithContract(() => WithSecurity(() =>
            {
                object route = LiveRoute(1560, 1560, spawns: false);
                Assert(LocalRuleSaysSpecial(route), rule + " (ii): the fixture moon must be one the local rule flags.");
                string[] lines = DetailLines(NewDetailSession(route), rule + " (ii)");
                AssertFixedCells(rule + " (ii) real contract", lines,
                    "$700", "S++", "QUOTA -10%", null, "Eclipsed", "POSSIBLE");
            }, "B", true, 55, levelId: 1560), "Recover the sealed cargo.", "QUOTA -10%", "QUOTA +15%");
        }

        // #1760 W15-D: with no Contracted (no host verdict) the local SpecialMoonRule decides SECURITY.
        private static void LocalSpecialRuleWithoutContracted()
        {
            const string rule = "LocalSpecialRuleWithoutContracted";
            ResetSpecialMoonRule();
            foreach (bool spawns in new[] { false, true })
            {
                WithoutDirectory(() => WithSecurity(() =>
                {
                    object route = LiveRoute(1560, 1560, spawns);
                    Assert(LocalRuleSaysSpecial(route) == !spawns, rule + ": the fixture must follow spawnEnemiesAndScrap.");
                    string[] lines = DetailLines(NewDetailSession(route), rule);
                    AssertFixedCells(rule + (spawns ? " ordinary moon" : " special moon"), lines,
                        "$700", "S++", null, null, "Eclipsed", spawns ? "POSSIBLE" : null);
                }, "B", true, 55, levelId: 1560));
            }
        }

        // Asserts both value rows (exact text, trailing blanks included): each argument is the plain value of
        // one block, or null for an absent value, whose whole place (label included) must be spaces. The
        // label and value columns follow from the rows.
        private static void AssertFixedCells(
            string rule, string[] lines, string cost, string risk, string reward, string fuel,
            string weather, string security)
        {
            string row1 = Visible(Expected(Left("RISK", risk, "White"),
                Mid("COST", cost, "White"), Right("REWARD", reward, "White")));
            string row2 = Visible(Expected(Left("WEATHER", weather, "White"),
                Mid("FUEL", fuel, "White"), Right("SECURITY", security, "White")));
            Assert(Visible(lines[1]) == row1,
                rule + ": line 1 must be exactly [" + row1 + "], got [" + Visible(lines[1]) + "].");
            Assert(Visible(lines[2]) == row2,
                rule + ": line 2 must be exactly [" + row2 + "], got [" + Visible(lines[2]) + "].");

            foreach (string line in lines)
            {
                string visible = Visible(line);
                Assert(!visible.Contains("REWARD -", StringComparison.Ordinal)
                    && !visible.Contains(" + ", StringComparison.Ordinal)
                    && !visible.Contains(" = ", StringComparison.Ordinal),
                    rule + ": no dash reward and no fuel sum may be printed, got [" + visible + "].");
            }
        }

        // A route whose level is a live Unity object, so Core's SpecialMoonRule reads its data; `spawns` is the
        // level data the local rule keys on (a level that spawns nothing counts as special).
        internal static object LiveRoute(int routeIndex, int levelId, bool spawns)
        {
            object route = ContractRoute("Titan", "S++", routeIndex);
            object level = _routeType.GetField("Level", Members).GetValue(route);
            for (Type type = _levelType; type != null; type = type.BaseType)
                type.GetField("m_CachedPtr", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.SetValue(level, new IntPtr(1));
            Set(level, "levelID", levelId);
            Set(level, "spawnEnemiesAndScrap", spawns);
            return route;
        }

        private static bool LocalRuleSaysSpecial(object route)
        {
            object level = _routeType.GetField("Level", Members).GetValue(route);
            return (bool)Assembly.Load("Y4NGZCore").GetType("Y4NGZCompany.Core.SpecialMoonRule", true)
                .GetMethod("IsSpecial", new[] { _levelType }).Invoke(null, new[] { level });
        }

        private static bool CurrentRoute(object route)
            => (bool)_assembly.GetType("Y4NGZCompany.ShipSystems.ShipTerminal.MoonDataProvider", true)
                .GetMethod("IsCurrentRoute", Members).Invoke(null, new[] { route });

        // The ship's current moon: a live StartOfRound whose currentLevelID is `routeIndex`, restored afterwards.
        internal static void WithCurrentRoute(int routeIndex, Action test)
        {
            LoadProduction();
            Type roundType = _levelType.Assembly.GetType("StartOfRound", true);
            FieldInfo instance = roundType.GetField("Instance", Members)
                ?? roundType.GetField("<Instance>k__BackingField", Members);
            object previous = instance.GetValue(null);
            object round = LiveUnityObject(roundType);
            Set(round, "currentLevelID", routeIndex);
            instance.SetValue(null, round);
            try
            {
                test();
            }
            finally
            {
                instance.SetValue(null, previous);
            }
        }
    }
}
