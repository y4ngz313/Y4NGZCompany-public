using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Y4NGZCompany.ShipSystems.ShipTerminal;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    /// <summary>
    /// #1904 S5: LethalConstellations 0.3.3 read live and routed through its own code. The shipped
    /// bridge runs from the built DLL against fixtures whose member names and types mirror the
    /// mod's <c>ClassMapper</c>, so the by-name mapping reads them exactly as it reads the mod's own
    /// objects. Data: the S0 survey profile (Wasteland's six moon names are stand-ins; the survey
    /// gives only their count and default).
    /// </summary>
    internal static class ConstellationBridgeRows
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const string BridgeTypeName = "Y4NGZCompany.ShipSystems.Layout.ConstellationsModBridge";

        private static Type _bridge;

        internal static void Run()
        {
            var failures = new List<string>();
            Check("[1904-S5-D1 MapsLiveConstellations]", MapsLiveConstellations, failures);
            Check("[1904-S5-D2 ListingFollowsTheMod]", ListingFollowsTheMod, failures);
            Check("[1904-S5-RT1 RouteCallsTheModsOwnRoute]", RouteCallsTheModsOwnRoute, failures);
            Check("[1904-S5-RT2 ModPageSuppressedOnlyDuringOurRoute]", ModPageSuppressedOnlyDuringOurRoute, failures);
            Check("[1904-S5-K1 ModCommandOpensMoonsPage]", ModCommandOpensMoonsPage, failures);
            Check("[1904-S5-F1 FuelOnlyTravelZeroesConstellationPrice]", FuelOnlyTravelZeroesConstellationPrice, failures);
            Check("[2095-W1-H1 HiddenMoonsStayMembers]", HiddenMoonsStayMembers, failures);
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

        private static void MapsLiveConstellations()
        {
            List<ClassMapper> survey = Survey();
            survey.Single(c => c.consName == "Argon").isLocked = true;
            IList mapped = Map(survey, "valley", PositionalPrice, name => name == "WMmines");

            EqualSequence(new[] { "Argon", "Bloody", "Canyon", "Fun", "MoonUnlockable", "Temple", "Valley", "Wasteland", "WMfacilities", "WMmines" },
                Names(mapped), "Every constellation must map, in the mod's order");

            object valley = Find(mapped, "Valley");
            EqualSequence(new[] { "Vow", "March", "Adamance", "Acidir", "Alcatras", "Crowd", "Faith", "Gloom", "Junic", "Release", "Roart" },
                Words(valley, "Moons"), "Valley must keep its eleven moons in order");
            EqualSequence(new[] { "Assurance", "Offense", "Descent", "Berunah", "Empra", "Etern", "Selector", "Utril" },
                Words(Find(mapped, "Canyon"), "Moons"), "Canyon must keep its eight moons in order");
            EqualSequence(new[] { "Chasm", "Core", "Infernis", "Lecaro", "Researcher_6_x1753B" },
                Words(Find(mapped, "WMmines"), "Moons"), "WMmines must keep its moon names verbatim");
            Equal(0, Words(Find(mapped, "Bloody"), "Moons").Length, "Bloody has no moons");

            Equal(220, Get<int>(valley, "Price"), "Valley's price is the mod's");
            Equal(1750, Get<int>(Find(mapped, "Canyon"), "Price"), "The price must be what the mod charges now, not its configured one");
            Equal(2200, Get<int>(Find(mapped, "Argon"), "Price"), "Argon's price is the mod's");
            Equal(0, Get<int>(Find(mapped, "Wasteland"), "Price"), "Wasteland is free");

            Equal("Gloom", Get<string>(valley, "DefaultMoon"), "Valley lands on Gloom");
            Equal(30, Get<int>(valley, "DefaultLevelId"), "Valley's default level id is Gloom's");
            Equal(31, Get<int>(Find(mapped, "Canyon"), "DefaultLevelId"), "Canyon's default level id is Selector's");
            Equal(0, Get<int>(Find(mapped, "Wasteland"), "DefaultLevelId"), "Level id 0 (Experimentation) is a real level");
            Equal(-1, Get<int>(Find(mapped, "Bloody"), "DefaultLevelId"), "A constellation without a level must read -1");
            Equal(string.Empty, Get<string>(Find(mapped, "Bloody"), "DefaultMoon"), "A constellation without moons has no default moon");

            object[] current = mapped.Cast<object>().Where(c => Get<bool>(c, "IsCurrent")).ToArray();
            Equal(1, current.Length, "Exactly one constellation must be current");
            Equal("Valley", Get<string>(current[0], "Name"), "The current constellation must match the mod's name ignoring case");
            survey.Add(Constellation("Valley", 0, "Gloom", 30, "Gloom"));
            Equal(1, Map(survey, "Valley", PositionalPrice, _ => false).Cast<object>().Count(c => Get<bool>(c, "IsCurrent")),
                "A repeated name must still give one current constellation");
            survey.RemoveAt(survey.Count - 1);
            Equal(0, Map(survey, string.Empty, PositionalPrice, _ => false).Cast<object>().Count(c => Get<bool>(c, "IsCurrent")),
                "No current name must give no current constellation");

            Assert(Get<bool>(Find(mapped, "Argon"), "IsLocked"), "The mod's isLocked must lock the constellation");
            Assert(Get<bool>(Find(mapped, "WMmines"), "IsLocked"), "Our quota lock must lock the constellation");
            Assert(!Get<bool>(valley, "IsLocked") && !Get<bool>(Find(mapped, "Canyon"), "IsLocked"),
                "An unlocked constellation must read unlocked");

            EqualSequence(new[] { "val", "vly" }, Words(valley, "Shortcuts"), "Route shortcuts must read lowercase and trimmed");
            Equal("Valley - Green\\n\\nLush moons.", Get<string>(valley, "InfoText"), "The info text must be the mod's");
            EqualSequence(new[] { "Release" }, Words(valley, "StayHiddenMoons"), "Moons kept hidden must map");
            EqualSequence(new[] { "Vow", "March", "Adamance", "Acidir", "Alcatras", "Crowd", "Faith", "Gloom", "Junic", "Roart" },
                Words(valley, "ShownMoons"), "A moon kept hidden must leave the shown moons and the rest stay in order");
            Assert(ReferenceEquals(Get<object>(Find(mapped, "Canyon"), "Moons"), Get<object>(Find(mapped, "Canyon"), "ShownMoons")),
                "Without hidden moons the shown moons must be the moon list itself");
            Assert(Get<bool>(valley, "CanRouteCompany"), "canRouteCompany must map");
            Assert(Get<bool>(Find(mapped, "WMfacilities"), "BuyOnce") && Get<bool>(Find(mapped, "WMfacilities"), "OneTimePurchase"),
                "buyOnce and oneTimePurchase must map");
            Assert(!Get<bool>(Find(mapped, "Canyon"), "BuyOnce"), "A constellation not bought once must read so");

            bool failed = false;
            try
            {
                Map(new[] { new IncompleteMapper() }, "Valley", _ => 0, _ => false);
            }
            catch (TargetInvocationException)
            {
                failed = true;
            }
            Assert(failed, "A mapper missing one of the mod's members must throw, so the bridge fails closed");
        }

        private static void ListingFollowsTheMod()
        {
            List<ClassMapper> survey = Survey();
            survey.Single(c => c.consName == "Wasteland").isHidden = true;
            IList mapped = Map(survey, "Valley", c => ((ClassMapper)c).constelPrice, _ => false);

            EqualSequence(new[] { "Argon", "Canyon", "Valley", "WMfacilities", "WMmines" }, Names(Listed(mapped, false, 1500, false)),
                "Hidden constellations and ones without moons must drop, in the mod's order");
            EqualSequence(new[] { "Canyon", "Valley", "WMfacilities", "WMmines" }, Names(Listed(mapped, true, 1500, false)),
                "HideUnaffordableConstellations must drop Argon (2200) at 1500 credits");
            EqualSequence(new[] { "Valley" }, Names(Listed(mapped, true, 100, false)),
                "The current constellation must stay listed even when the crew cannot afford it");
            EqualSequence(new[] { "Argon", "Canyon", "Valley", "WMfacilities", "WMmines" }, Names(Listed(mapped, true, 100, true)),
                "Fuel Only Travel makes every route affordable, so nothing is hidden as unaffordable");
        }

        private static void HiddenMoonsStayMembers()
        {
            List<ClassMapper> survey = Survey();
            survey.Single(c => c.consName == "Argon").stayHiddenMoons = new List<string> { " Xenphir " };
            survey.Single(c => c.consName == "Canyon").stayHiddenMoons = new List<string> { "selector" };
            IList mapped = Map(survey, "Valley", PositionalPrice, _ => false);

            object valley = Find(mapped, "Valley");
            Assert(Words(valley, "Moons").Contains("Release"), "A hidden moon must stay in the membership the routes use");
            Assert(!Words(valley, "ShownMoons").Contains("Release"), "A hidden moon must not be shown");

            object argon = Find(mapped, "Argon");
            EqualSequence(new[] { "Xenphir" }, Words(argon, "Moons"), "A constellation whose every moon is hidden keeps its membership");
            Equal(0, Words(argon, "ShownMoons").Length, "A constellation whose every moon is hidden must show none");
            Assert(Names(Listed(mapped, false, 1500, false)).Contains("Argon"),
                "A constellation whose every moon is hidden must stay listed");

            Equal(8, Words(Find(mapped, "Canyon"), "ShownMoons").Length,
                "The mod compares hidden moon names exactly, so a different case hides nothing");
        }

        private static void RouteCallsTheModsOwnRoute()
        {
            List<ClassMapper> survey = Survey();
            var route = new RouteProbe();
            object[] arguments = route.Arguments(survey, "canyon");
            Assert((bool)Bridge().GetMethod("RouteThrough", Members).Invoke(null, arguments), "Routing to Canyon must go through");
            Equal(null, arguments[7], "A route that went through has no failure text");

            Assert(ReferenceEquals(survey, route.Displayed), "The mod's own list must become its DisplayConstellations");
            Equal(1, route.TravelCalls, "The mod's travel must run once");
            Equal("Canyon", ((ClassMapper)route.Displayed[route.Index]).consName,
                "The travel index must point at the target in the list set as DisplayConstellations");
            Equal(1750, route.Price, "The travel price must be the mod's price for the target");
            Assert(route.SuppressedDuringTravel, "The mod's page must be suppressed during its travel call");
            Assert(!SuppressingModPage(), "The suppression must clear after the route");
            Assert(!route.AcceptAnything, "The mod's menu acceptAnything must go back to its previous value");

            route = new RouteProbe { Throw = true };
            bool threw = false;
            try
            {
                Bridge().GetMethod("RouteThrough", Members).Invoke(null, route.Arguments(survey, "Valley"));
            }
            catch (TargetInvocationException exception) when (exception.InnerException is InvalidOperationException)
            {
                threw = true;
            }
            Assert(threw, "A travel that throws must surface its exception");
            Assert(route.SuppressedDuringTravel, "The page must be suppressed while the failing travel ran");
            Assert(!SuppressingModPage(), "The suppression must clear after a travel that threw");
            Assert(!route.AcceptAnything, "acceptAnything must be restored after a travel that threw");

            route = new RouteProbe();
            arguments = route.Arguments(survey, "Bloody");
            Assert(!(bool)Bridge().GetMethod("RouteThrough", Members).Invoke(null, arguments), "A constellation without moons must not route");
            Assert(!string.IsNullOrEmpty((string)arguments[7]), "A refused route must say why");
            Equal(0, route.TravelCalls, "The mod's travel must not run for a constellation without moons");

            arguments = route.Arguments(survey, "Nowhere");
            Assert(!(bool)Bridge().GetMethod("RouteThrough", Members).Invoke(null, arguments), "An unknown constellation must not route");
            Equal(0, route.TravelCalls, "The mod's travel must not run for an unknown constellation");
        }

        private static void ModPageSuppressedOnlyDuringOurRoute()
        {
            MethodInfo prefix = Bridge().GetMethod("LoadSpecialPrefix", Members);
            Assert((bool)prefix.Invoke(null, null), "Outside our route the mod's LoadSpecial must run");

            bool? during = null;
            var route = new RouteProbe { DuringTravel = () => during = (bool)prefix.Invoke(null, null) };
            Assert((bool)Bridge().GetMethod("RouteThrough", Members).Invoke(null, route.Arguments(Survey(), "Valley")),
                "Routing to Valley must go through");
            Equal(false, during, "During our route the mod's LoadSpecial must be skipped");
            Assert((bool)prefix.Invoke(null, null), "After our route the mod's LoadSpecial must run again");
        }

        private static void ModCommandOpensMoonsPage()
        {
            List<ClassMapper> survey = Survey();
            survey.Single(c => c.consName == "Canyon").shortcutList = new List<string> { "CANYON", "help", "" };
            var words = (List<string>)Bridge().GetMethod("CommandWords", Members)
                .Invoke(null, new object[] { "Constellations", " Stars , ,cons,VAL", survey });
            EqualSequence(new[] { "constellations", "stars", "cons", "val", "canyon", "help", "vly" }, words,
                "The mod's command, configured shortcuts and route shortcuts must read lowercase, trimmed, non-empty and once");

            var keywords = new[]
            {
                new TerminalKeywordInfo("constellations", isVerb: false, hasDefaultVerb: false,
                    isCompatibleNoun: false, hasResult: true, accessesTerminalObject: false),
                new TerminalKeywordInfo("val", isVerb: false, hasDefaultVerb: false,
                    isCompatibleNoun: false, hasResult: true, accessesTerminalObject: false),
            };
            try
            {
                TerminalKeywordClassifier.SetMoonsPageAliases(null);
                Equal(TerminalMenuPage.Other, TerminalKeywordClassifier.PageForWord("constellations"),
                    "Without the hook the mod's command must not be a page word");
                Assert(!TerminalKeywordClassifier.IsMoonsPageAlias("constellations"), "Without the hook nothing is submitted as moons");
                TerminalKeywordCatalog without = TerminalKeywordClassifier.Classify(keywords, Array.Empty<string>(), false);
                Assert(!without.Has(TerminalMenuPage.Moons), "Without the hook the mod's command must not open MOONS");
                EqualSequence(new[] { "constellations", "val" }, without.Other, "Without the hook the mod's commands stay in OTHER");

                TerminalKeywordClassifier.SetMoonsPageAliases(words);
                Equal(TerminalMenuPage.Moons, TerminalKeywordClassifier.PageForWord("constellations"),
                    "The mod's command must map to the MOONS page");
                Equal(TerminalMenuPage.Moons, TerminalKeywordClassifier.PageForWord(" Val "),
                    "A route shortcut must map to the MOONS page");
                Assert(TerminalKeywordClassifier.IsMoonsPageAlias("CONSTELLATIONS ") && TerminalKeywordClassifier.IsMoonsPageAlias("stars"),
                    "Typed, the mod's words must be submitted as moons");
                Equal("moons", TerminalKeywordClassifier.MoonsWord, "A moons-page alias is submitted as vanilla's moons command");
                Assert(!TerminalKeywordClassifier.IsMoonsPageAlias("help"), "A vanilla word must never become a moons-page alias");
                TerminalKeywordCatalog with = TerminalKeywordClassifier.Classify(keywords, Array.Empty<string>(), false);
                Assert(with.Has(TerminalMenuPage.Moons), "With the hook the mod's command must open MOONS");
                EqualSequence(Array.Empty<string>(), with.Other, "With the hook the mod's commands must leave OTHER");

                TerminalKeywordClassifier.SetMoonsPageAliases(new[] { "store", "moons" });
                Equal(TerminalMenuPage.Store, TerminalKeywordClassifier.PageForWord("store"), "An alias must never take over another page");
                Assert(!TerminalKeywordClassifier.IsMoonsPageAlias("moons"), "Vanilla's own moons command is not an alias");
            }
            finally
            {
                TerminalKeywordClassifier.SetMoonsPageAliases(null);
            }
        }

        private static void FuelOnlyTravelZeroesConstellationPrice()
        {
            MethodInfo effective = Bridge().GetMethod("EffectivePrice", Members, null, new[] { typeof(int), typeof(bool) }, null);
            Equal(0, (int)effective.Invoke(null, new object[] { 1400, true }), "Fuel Only Travel must make a constellation route free");
            Equal(1400, (int)effective.Invoke(null, new object[] { 1400, false }), "Without Fuel Only Travel the mod's price stands");
            Equal(0, (int)effective.Invoke(null, new object[] { -5, false }), "A negative price must read as free");
        }

        // GetConstPrice with positional pricing: Canyon is further away now than configured.
        private static int PositionalPrice(object mapper)
        {
            var constellation = (ClassMapper)mapper;
            return constellation.consName == "Canyon" ? 1750 : constellation.constelPrice;
        }

        private static List<ClassMapper> Survey()
        {
            ClassMapper valley = Constellation("Valley", 220, "Gloom", 30,
                "Vow", "March", "Adamance", "Acidir", "Alcatras", "Crowd", "Faith", "Gloom", "Junic", "Release", "Roart");
            valley.shortcutList = new List<string> { "Val", " vly " };
            valley.infoText = "Valley - Green\\n\\nLush moons.";
            valley.stayHiddenMoons = new List<string> { "Release" };
            ClassMapper facilities = Constellation("WMfacilities", 360, "Dormant", 32, "Dormant", "Vindict");
            facilities.buyOnce = true;
            facilities.oneTimePurchase = true;
            return new List<ClassMapper>
            {
                Constellation("Argon", 2200, "Xenphir", 34, "Xenphir"),
                Constellation("Bloody", 0, string.Empty, -1),
                Constellation("Canyon", 1400, "Selector", 31,
                    "Assurance", "Offense", "Descent", "Berunah", "Empra", "Etern", "Selector", "Utril"),
                Constellation("Fun", 0, string.Empty, -1),
                Constellation("MoonUnlockable", 0, string.Empty, -1),
                Constellation("Temple", 0, string.Empty, -1),
                valley,
                Constellation("Wasteland", 0, "Experimentation", 0,
                    "Experimentation", "Dine", "Rend", "Titan", "Artifice", "Embrion"),
                facilities,
                Constellation("WMmines", 280, "Infernis", 33, "Chasm", "Core", "Infernis", "Lecaro", "Researcher_6_x1753B"),
            };
        }

        private static ClassMapper Constellation(string name, int price, string defaultMoon, int levelId, params string[] moons)
        {
            return new ClassMapper
            {
                consName = name,
                constelPrice = price,
                defaultMoon = defaultMoon,
                constelMoons = new List<string>(moons),
                canRouteCompany = true,
                shortcutList = new List<string>(),
                defaultMoonLevel = levelId < 0 ? null : new ExtendedLevel { SelectableLevel = new SelectableLevel { levelID = levelId } },
            };
        }

        private static IList Map(IEnumerable mappers, string current, Func<object, int> priceOf, Func<string, bool> lockedByUs)
        {
            return (IList)Bridge().GetMethod("Map", Members).Invoke(null, new object[] { mappers, current, priceOf, lockedByUs });
        }

        private static IList Listed(IList mapped, bool hideUnaffordable, int credits, bool fuelOnlyTravel)
        {
            return (IList)Bridge().GetMethod("Listed", Members).Invoke(null, new object[] { mapped, hideUnaffordable, credits, fuelOnlyTravel });
        }

        private static bool SuppressingModPage()
        {
            return (bool)Bridge().GetProperty("SuppressingModPage", Members).GetValue(null);
        }

        private static Type Bridge()
        {
            if (_bridge == null)
            {
                MoonsColumnRows.LoadProduction();
                _bridge = MoonsColumnRows._assembly.GetType(BridgeTypeName, true);
            }

            return _bridge;
        }

        private static object Find(IList mapped, string name)
        {
            return mapped.Cast<object>().Single(c => Get<string>(c, "Name") == name);
        }

        private static string[] Names(IList mapped)
        {
            return mapped.Cast<object>().Select(c => Get<string>(c, "Name")).ToArray();
        }

        private static string[] Words(object constellation, string property)
        {
            return ((IEnumerable<string>)constellation.GetType().GetProperty(property, Members).GetValue(constellation)).ToArray();
        }

        private static T Get<T>(object value, string property)
        {
            return (T)value.GetType().GetProperty(property, Members).GetValue(value);
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new Exception(message + "\nExpected: " + expected + "\nActual: " + actual);
        }

        private static void EqualSequence(IEnumerable<string> expected, IEnumerable<string> actual, string message)
        {
            string[] want = expected.ToArray();
            string[] got = actual.ToArray();
            if (!want.SequenceEqual(got))
                throw new Exception(message + "\nExpected: " + string.Join(", ", want) + "\nActual: " + string.Join(", ", got));
        }

        /// <summary>Stands in for the mod's travel, display-list and menu-state calls, and records them.</summary>
        private sealed class RouteProbe
        {
            internal bool Throw;
            internal Action DuringTravel;
            internal IList Displayed;
            internal int Price = -1;
            internal int Index = -1;
            internal int TravelCalls;
            internal bool SuppressedDuringTravel;
            internal bool AcceptAnything;

            internal object[] Arguments(IList constellations, string name)
            {
                return new object[]
                {
                    constellations,
                    name,
                    (Func<object, int>)PositionalPrice,
                    (Action<IList>)(list => Displayed = list),
                    (Action<int, int>)Travel,
                    (Func<bool>)(() => AcceptAnything),
                    (Action<bool>)(value => AcceptAnything = value),
                    null,
                };
            }

            private void Travel(int price, int index)
            {
                TravelCalls++;
                Price = price;
                Index = index;
                SuppressedDuringTravel = SuppressingModPage();
                DuringTravel?.Invoke();
                // The mod's TravelToNewConstellation leaves its menu accepting any key.
                AcceptAnything = true;
                if (Throw)
                    throw new InvalidOperationException("travel failed");
            }
        }

        // Mirrors LethalConstellations.PluginCore.ClassMapper 0.3.3: the same member names, types
        // and visibility. RelativePosition, originalDistance and positionalPriceMode (inputs only the
        // mod's own GetConstPrice reads) are left out.
        private sealed class ClassMapper
        {
            public string consName = "";
            public List<string> constelMoons = new List<string>();
            public List<string> stayHiddenMoons = new List<string>();
            public bool buyOnce;
            public int constelPrice;
            public string defaultMoon;
            public ExtendedLevel defaultMoonLevel;
            internal string menuText = "";
            internal string infoText = "";
            public bool isHidden;
            public string optionalParams = "";
            public bool isLocked;
            public bool oneTimePurchase;
            public bool canRouteCompany;
            internal List<string> shortcutList;
        }

        // Mirrors LethalLevelLoader's ExtendedLevel: its level is a property.
        private sealed class ExtendedLevel
        {
            public SelectableLevel SelectableLevel { get; set; }
        }

        // Mirrors vanilla SelectableLevel's levelID field.
        private sealed class SelectableLevel
        {
            public int levelID;
        }

        // A ClassMapper whose members are not 0.3.3's.
        private sealed class IncompleteMapper
        {
            public string consName = "Valley";
            public List<string> constelMoons = new List<string>();
        }
    }
}
