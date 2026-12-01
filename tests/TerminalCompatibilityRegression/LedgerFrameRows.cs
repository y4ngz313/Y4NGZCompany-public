using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Store;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    /// <summary>
    /// #1560 S3: STORE and SHIP UPGRADES render on one MOONS-style ledger. The shipped
    /// TerminalSession is loaded from the built DLL and driven without native rendering; fixtures
    /// use uninitialised sessions and, for credit balances, managed terminal fields. Every screen
    /// assertion reads the text a player would see, with only colour and mark tags removed.
    /// </summary>
    internal static class LedgerFrameRows
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const string Ns = "Y4NGZCompany.ShipSystems.";

        // The ledger is 60 columns: marker, NAME 36, gap, PRICE 8 (right-aligned), gap, STATUS 12, marker.
        private const int Width = 60;
        private const int NameColumn = 1;
        private const int NameWidth = 36;
        private const int PriceColumn = 38;
        private const int PriceWidth = 8;
        private const int StatusColumn = 47;
        private const int StatusWidth = 12;

        // STORE and SHIP UPGRADES keep their 31-line budget: blank, header, blank (3),
        // column header (1), blank (1), scroll line (1), 11 table rows, scroll line (1),
        // blank (1), top rule on line 19, seven detail lines, bottom rule, footer, gap and TAB.
        private const int ViewportRows = 11;
        private const int PanelRuleLine = 3 + 1 + 1 + 1 + ViewportRows + 1 + 1;
        private const int ScreenLines = PanelRuleLine + 1 + 7 + 1 + 1 + 1 + 1;
        private const int ColumnHeaderLine = 3;
        private const int UpScrollLine = 5;
        private const int FirstRowLine = 6;

        private const string ConfirmText = "You have requested to order a Shovel.\nTotal cost of items: $30.\n\nPlease CONFIRM or DENY.";
        private const string LockedReason = "Wider Ship can only be purchased while the ship is in orbit.";
        private const string ShipFuelSpriteMarkup = "<sprite name=\"ship_fuel\" tint=1>";
        private const string DefaultHomeTitle = "FORTUNE-93 // MAIN TERMINAL";

        private static Assembly _assembly;
        private static Type _sessionType;
        private static Type _entryType;
        private static Type _kindType;
        private static Type _refitType;
        private static Type _idType;
        private static Type _lguType;
        private static Type _glyphsType;

        internal static void Run()
        {
            var failures = new List<string>();
            Check("[1560-S3-R1 UpgradeSections]", UpgradeSections, failures);
            Check("[1560-S3-R2 StoreSections]", StoreSections, failures);
            Check("[1560-S3-R3 SectionsOpenExpanded]", SectionsOpenExpanded, failures);
            Check("[1560-S3-R4 StatusVocabulary]", StatusVocabulary, failures);
            Check("[1560-S3-R5 LockedReasonInPanel]", LockedReasonInPanel, failures);
            Check("[1560-S3-R6 ScrollNotPaging]", ScrollNotPaging, failures);
            Check("[1560-S3-R7 RefitDetailPanel]", RefitDetailPanel, failures);
            Check("[1560-S3-R8 ConfirmLineLast]", ConfirmLineLast, failures);
            Check("[1560-S3-R9 VanillaBuyBytes]", VanillaBuyBytes, failures);
            Check("[1560-S3-R10 VanillaSingleConfirm]", VanillaSingleConfirm, failures);
            Check("[1560-S3-R11 MissingModRefitHidden]", MissingModRefitHidden, failures);
            Check("[1560-S3-R12 TypographyOnce]", TypographyOnce, failures);
            Check("[1560-F2-R5 MoonsPageShape]", MoonsPageShape, failures);
            Check("[1560-D23-R3 MoonsSpecialSeparator]", MoonsSpecialSeparator, failures);
            Check("[1560-D23-R4 MoonsSpecialNavigation]", MoonsSpecialNavigation, failures);
            Check("[1560-D23-R6 PromotedMoonKeepsSourceLock]", PromotedMoonKeepsSourceLock, failures);
            Check("[1560-S3-R14 BeaconListedUnderShip]", BeaconListedUnderShip, failures);
            Check("[1560-T1-R1 HeaderBytes]", HeaderBytes, failures);
            Check("[1560-T1-R2 HeaderOnEveryPage]", HeaderOnEveryPage, failures);
            Check("[1560-T1-R3 HeaderRefresh]", HeaderRefresh, failures);
            Check("[1878-B3-12 ModUpgradesUnderShip]", ModUpgradesUnderShip, failures);
            Check("[1878-B3-13 MovedRowBuysByNoun]", MovedRowBuysByNoun, failures);
            Check("[1878-B3-14 NodeOnlyRowLoadsNode]", NodeOnlyRowLoadsNode, failures);
            if (failures.Count > 0)
                throw new Exception(string.Join(Environment.NewLine, failures));
        }

        // A failure line carries FAIL so a mutation proof can tell it from the PASS line of the same row.
        private static void Check(string row, Action test, List<string> failures)
        {
            LoadProduction();
            bool unicode = Unicode();
            try
            {
                Commit(true);
                test();
                Console.WriteLine(row + " PASS");
            }
            catch (Exception exception)
            {
                failures.Add(row + " FAIL: " + exception.GetBaseException().Message);
            }
            finally
            {
                Commit(unicode);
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
            _sessionType = _assembly.GetType(Ns + "ShipTerminal.TerminalSession", true);
            _entryType = _assembly.GetType(Ns + "Store.StoreEntry", true);
            _kindType = _assembly.GetType(Ns + "Store.StoreEntryKind", true);
            _refitType = _assembly.GetType(Ns + "ShipTerminal.ShipUpgradeRow", true);
            _idType = _assembly.GetType(Ns + "Layout.ShipUpgradeId", true);
            _lguType = _assembly.GetType(Ns + "Store.LguUpgradeRow", true);
            _glyphsType = _assembly.GetType(Ns + "ShipTerminal.TerminalGlyphs", true);
        }

        // ---- reflection helpers ----

        private static object Call(object target, string method, params object[] arguments)
        {
            MethodInfo info = target.GetType().GetMethod(method, Members);
            if (info == null)
                throw new MissingMethodException(_sessionType.FullName, method);
            try
            {
                return info.Invoke(target, arguments);
            }
            catch (TargetInvocationException exception)
            {
                ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
                throw;
            }
        }

        private static object CallStatic(Type type, string method, params object[] arguments)
        {
            MethodInfo info = type.GetMethod(method, Members);
            if (info == null)
                throw new MissingMethodException(type.FullName, method);
            try
            {
                return info.Invoke(null, arguments);
            }
            catch (TargetInvocationException exception)
            {
                ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
                throw;
            }
        }

        private static void Set(object value, string field, object contents)
            => value.GetType().GetField(field, Members).SetValue(value, contents);

        private static object Get(object value, string field)
            => value.GetType().GetField(field, Members).GetValue(value);

        private static bool Unicode()
            => (bool)_glyphsType.GetProperty("UnicodeEnabled", Members).GetValue(null);

        private static void Commit(bool unicode)
            => CallStatic(_glyphsType, "Commit", unicode);

        private static IList NewList(Type element, params object[] items)
        {
            IList list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(element));
            foreach (object item in items)
                list.Add(item);
            return list;
        }

        // ---- fixtures ----

        internal static object NewEntry(string kind, string name, string noun, int price,
            bool owned = false, bool inStorage = false, bool inStock = true)
        {
            LoadProduction();
            object entry = Activator.CreateInstance(_entryType, true);
            Set(entry, "Name", name);
            Set(entry, "Noun", noun);
            Set(entry, "SubmitText", "buy " + noun);
            Set(entry, "Kind", Enum.Parse(_kindType, kind));
            Set(entry, "Price", price);
            Set(entry, "Owned", owned);
            Set(entry, "InStorage", inStorage);
            Set(entry, "InStock", inStock);
            return entry;
        }

        // #1878: another mod's ship upgrade, listed under SHIP; a null noun is one sold only through its shop node.
        internal static object NewShipEntry(string name, string noun, int price, int unlockableId, bool owned = false)
        {
            object entry = NewEntry("Upgrade", name, noun, price, owned);
            Set(entry, "ListUnderShip", true);
            Set(entry, "ShipUnlockableId", unlockableId);
            if (noun == null)
                Set(entry, "SubmitText", null);
            return entry;
        }

        // The refits are shipped catalogue ids, so the page reads their real level counts and names.
        internal static object NewRefit(string id, string title, string description,
            int level, bool available, int cost, string lockedReason = "")
        {
            LoadProduction();
            object refit = Activator.CreateInstance(_refitType, true);
            Set(refit, "Id", Enum.Parse(_idType, id));
            Set(refit, "Title", title);
            Set(refit, "ShortDescription", description);
            Set(refit, "Level", level);
            Set(refit, "Available", available);
            Set(refit, "Cost", cost);
            Set(refit, "LockedReason", lockedReason);
            return refit;
        }

        internal static object NewBeaconRefit(int level)
        {
            Assert(ShipUpgradeCatalog.TryGet(ShipUpgradeId.Beacon, out ShipUpgradeDefinition definition),
                "The shipped catalogue must contain Brighter Floodlights.");
            return NewRefit(definition.Id.ToString(), definition.Title, definition.ShortDescription,
                level, true, RefitPricing.PriceFor(definition, definition.DefaultPrice, level, level + 1));
        }

        internal static object NewLgu(string name, int level, int maxLevel, int nextPrice, bool maxed)
        {
            LoadProduction();
            return Activator.CreateInstance(_lguType, Members, null,
                new object[] { name, level, maxLevel, nextPrice, maxed }, null);
        }

        internal static object NewUpgradeLedger(IList entries, IList refits, IList lgu)
        {
            LoadProduction();
            object session = RuntimeHelpers.GetUninitializedObject(_sessionType);
            Call(session, "RebuildUpgradeLedger", entries, refits, lgu);
            return session;
        }

        internal static object NewStoreLedger(IList entries)
        {
            LoadProduction();
            object session = RuntimeHelpers.GetUninitializedObject(_sessionType);
            Call(session, "RebuildStoreLedger", entries);
            return session;
        }

        internal static IList Entries(params object[] entries) => NewList(_entryType, entries);

        internal static IList Refits(params object[] refits) => NewList(_refitType, refits);

        internal static IList LguRows(params object[] rows) => NewList(_lguType, rows);

        // SHIP UPGRADES with every section: 4 headers + 2 + 3 + 2 + 2 entries = 13 rows, two more than fit.
        internal static object SectionsFixture(bool withLgu)
        {
            return NewUpgradeLedger(
                Entries(
                    NewEntry("Upgrade", "Teleporter", "teleporter", 375),
                    NewEntry("Upgrade", "Signal Translator", "signal translator", 255),
                    NewEntry("Furniture", "Vintage Record Player", "jukebox", 120),
                    NewEntry("Furniture", "Cozy Lights", "cozy lights", 140)),
                Refits(
                    NewRefit("FuelEfficiency", "FUEL EFFICIENCY", "Reduces route fuel costs by 10%, 20% or 30%.", 0, true, 400),
                    NewRefit("BatteryShield", "BATTERY SHIELD", "Projects a field that blunts attacks on the external battery.", 0, true, 400),
                    NewRefit("FlashlightShelf", "FLASHLIGHT SHELF", "Stocks four basic flashlights on a wall shelf.", 0, true, 200)),
                withLgu
                    ? LguRows(NewLgu("Strong Legs", 0, 4, 300, false), NewLgu("Walkie GPS", 0, 1, 350, false))
                    : LguRows());
        }

        // STORE: two items, one vehicle and one furniture entry (which belongs on SHIP UPGRADES).
        internal static object StoreFixture()
        {
            return NewStoreLedger(Entries(
                NewEntry("Item", "Shovel", "shovel", 30),
                NewEntry("Item", "Pro Flashlight", "pro-flashlight", 25),
                NewEntry("Vehicle", "Company Cruiser", "cruiser", 400),
                NewEntry("Furniture", "Cozy Lights", "cozy lights", 140)));
        }

        // SHIP UPGRADES with other mods' ship upgrades, two of them without a buy noun:
        // 4 headers + 1 + (1 refit + 3 mod upgrades) + 1 + 1 = 11 rows, all in view.
        internal static object ModShipFixture(object floodlights = null)
        {
            return NewUpgradeLedger(
                Entries(
                    NewEntry("Upgrade", "Teleporter", "teleporter", 375),
                    floodlights ?? NewShipEntry("Floodlights", "floodlights", 100, 34),
                    NewShipEntry("Ship Node Relay", null, 175, 35),
                    NewEntry("Furniture", "Cozy Lights", "cozy lights", 140),
                    NewShipEntry("Fumigator", null, 475, 38)),
                Refits(NewRefit("FuelEfficiency", "FUEL EFFICIENCY", "Reduces route fuel costs.", 0, true, 400)),
                LguRows(NewLgu("Strong Legs", 0, 4, 300, false)));
        }

        internal static object AttachTerminal(object session, int credits)
        {
            Type terminalType = _sessionType.GetField("_terminal", Members).FieldType;
            object terminal = RuntimeHelpers.GetUninitializedObject(terminalType);
            // Unity's managed null comparison only needs the live-object pointer. No native
            // component is called: screenText stays null, so Render only invalidates the frame.
            MarkAlive(terminal);
            Set(terminal, "groupCredits", credits);
            Set(session, "_terminal", terminal);
            return terminal;
        }

        private static void MarkAlive(object unityObject)
        {
            for (Type type = unityObject.GetType(); type != null; type = type.BaseType)
                type.GetField("m_CachedPtr", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(unityObject, new IntPtr(1));
        }

        private static object HeaderStatus(int credits, bool fuelShown, float fuel)
        {
            Type type = _sessionType.GetField("_header", Members).FieldType;
            return Activator.CreateInstance(type, Members, null, new object[] { credits, fuelShown, fuel }, null);
        }

        private static Action RefreshAction(object session, object header)
        {
            MethodInfo bind = typeof(LedgerFrameRows).GetMethod(nameof(BindHeaderRefresh), Members);
            return (Action)bind.MakeGenericMethod(header.GetType()).Invoke(null, new[] { session, header });
        }

        private static Action BindHeaderRefresh<T>(object session, object header)
        {
            var refresh = (Action<T>)_sessionType.GetMethod("RefreshHeader", Members).CreateDelegate(typeof(Action<T>), session);
            T current = (T)header;
            // Bind once so the allocation check exercises the real struct argument without reflection or boxing.
            return () => refresh(current);
        }

        private static void WithFuelSprite(bool installed, Action test)
        {
            Type sprite = _assembly.GetType(Ns + "Fuel.FuelTerminalSprite", true);
            FieldInfo asset = sprite.GetField("_asset", Members);
            object previous = asset.GetValue(null);
            try
            {
                object fixture = null;
                if (installed)
                {
                    fixture = RuntimeHelpers.GetUninitializedObject(asset.FieldType);
                    for (Type type = asset.FieldType; type != null; type = type.BaseType)
                        type.GetField("m_CachedPtr", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.NonPublic)
                            ?.SetValue(fixture, new IntPtr(1));
                }
                asset.SetValue(null, fixture);
                test();
            }
            finally
            {
                asset.SetValue(null, previous);
            }
        }

        private static void WithMenuTitle(string title, Action test)
        {
            Type bootstrap = _assembly.GetType("Y4NGZCompany.Bootstrap.ShipSystemsBootstrap", true);
            FieldInfo setting = bootstrap.GetField("TerminalMenuTitle", Members);
            object previous = setting.GetValue(null);
            Type configType = setting.FieldType.Assembly.GetType("BepInEx.Configuration.ConfigFile", true);
            ConstructorInfo constructor = configType.GetConstructors().First(candidate => candidate.GetParameters().Length >= 2
                && candidate.GetParameters()[0].ParameterType == typeof(string));
            object[] arguments = constructor.GetParameters().Select(parameter => parameter.DefaultValue).ToArray();
            arguments[0] = Path.Combine(Path.GetTempPath(), "TerminalHeader-" + Guid.NewGuid().ToString("N") + ".cfg");
            arguments[1] = false;
            object config = constructor.Invoke(arguments);
            configType.GetProperty("SaveOnConfigSet").SetValue(config, false);
            MethodInfo bind = configType.GetMethods().First(method => method.Name == "Bind" && method.IsGenericMethodDefinition
                && method.GetParameters().Length == 4 && method.GetParameters()[3].ParameterType == typeof(string));
            try
            {
                setting.SetValue(null, bind.MakeGenericMethod(typeof(string))
                    .Invoke(config, new object[] { "Terminal", "Title", title, "Header title fixture" }));
                test();
            }
            finally
            {
                setting.SetValue(null, previous);
            }
        }

        private static string ExpectedHeader(string title, string right)
        {
            int rightWidth = right.Replace(ShipFuelSpriteMarkup, "#").Length;
            return " <color=#FFFFFFFF>" + title + "</color>" + new string(' ', Width - title.Length - rightWidth - 2)
                + "<color=#FFFFFFFF>" + right + "</color> ";
        }

        private static void AssertHeaderRight(object session, string right, string message, string typed = null)
        {
            string header = Screen(session, typed)[1];
            Assert(header.EndsWith(right + " ", StringComparison.Ordinal), message + " Header: " + header);
        }

        private static void HeaderBytes()
        {
            Type text = _assembly.GetType(Ns + "ShipTerminal.TerminalText", true);
            void CheckHeader(string title, int credits, string fuel, string expected, string right)
            {
                string actual = (string)CallStatic(text, "Header", title, credits, fuel);
                Assert(actual == expected, "Header bytes must match the two white segments and their exact gap.\nExpected: "
                    + expected + "\nActual: " + actual);
                string visible = Plain(actual).Replace(ShipFuelSpriteMarkup, "#");
                Assert(visible.Length == 60 && visible[0] == ' ' && visible[59] == ' ',
                    "The header must occupy exactly 60 cells with single-cell edge padding.");
                string visibleRight = right.Replace(ShipFuelSpriteMarkup, "#");
                int rightStart = 59 - visibleRight.Length;
                Assert(visible.Substring(rightStart, visibleRight.Length) == visibleRight
                    && visible[rightStart - 1] == ' ' && visible[rightStart - 2] == ' ' && visible[58] != ' ',
                    "The status must end at column 58 with at least two spaces separating it from the title.");
            }

            WithFuelSprite(false, () =>
            {
                CheckHeader(DefaultHomeTitle, 60, null,
                    " <color=#FFFFFFFF>FORTUNE-93 // MAIN TERMINAL</color>" + new string(' ', 28)
                    + "<color=#FFFFFFFF>$60</color> ", "$60");
                CheckHeader("FORTUNE-93 // MOONS", 60, "42",
                    " <color=#FFFFFFFF>FORTUNE-93 // MOONS</color>" + new string(' ', 27)
                    + "<color=#FFFFFFFF>$60  FUEL 42</color> ", "$60  FUEL 42");
                CheckHeader(" \t ", 60, null, ExpectedHeader("TERMINAL", "$60"), "$60");
            });
            WithFuelSprite(true, () =>
            {
                CheckHeader("  fortune-93 // moons  ", 60, "42",
                    " <color=#FFFFFFFF>FORTUNE-93 // MOONS</color>" + new string(' ', 31)
                    + "<color=#FFFFFFFF>$60  <sprite name=\"ship_fuel\" tint=1>42</color> ",
                    "$60  " + ShipFuelSpriteMarkup + "42");
                CheckHeader(new string('A', 80), int.MaxValue, "42",
                    " <color=#FFFFFFFF>" + new string('A', 39) + ".</color>  "
                    + "<color=#FFFFFFFF>$2147483647  <sprite name=\"ship_fuel\" tint=1>42</color> ",
                    "$2147483647  " + ShipFuelSpriteMarkup + "42");
            });

            // A status too wide for the row must not throw: the gap stays two spaces and the title
            // keeps at least one visible cell.
            foreach (bool sprite in new[] { false, true })
            {
                WithFuelSprite(sprite, () =>
                {
                    string fuel = new string('9', 50);
                    string actual = (string)CallStatic(text, "Header", DefaultHomeTitle, int.MinValue, fuel);
                    string visible = Plain(actual).Replace(ShipFuelSpriteMarkup, "#");
                    string right = "$" + int.MinValue + "  " + (sprite ? "#" : "FUEL ") + fuel;
                    Assert(visible[0] == ' ' && visible.EndsWith(right + " ", StringComparison.Ordinal),
                        "An oversized status must still be drawn whole after the title. Visible: " + visible);
                    string body = visible.Substring(1, visible.Length - right.Length - 2);
                    string title = body.TrimEnd(' ');
                    Assert(body.Length - title.Length >= 2,
                        "An oversized status must keep two spaces after the title. Visible: " + visible);
                    Assert(title.Length >= 1, "An oversized status must leave the title one visible cell. Visible: " + visible);
                });
            }

            // The credits mark is "$" in both glyph sets, so the row keeps its 60 cells either way.
            Commit(false);
            WithFuelSprite(false, () => CheckHeader(DefaultHomeTitle, 60, null, ExpectedHeader(DefaultHomeTitle, "$60"), "$60"));
        }

        private static void HeaderOnEveryPage()
        {
            WithMenuTitle(DefaultHomeTitle, () => WithFuelSprite(false, () =>
            {
                foreach (int rows in new[] { 31, 24, 20, 15 })
                {
                    foreach (object session in new[] { HomePromptRows.NewListSession("Home", 3),
                        MoonsSession(), StoreFixture(), SectionsFixture(true),
                        HomePromptRows.NewListSession("Other", 3) })
                    {
                        object terminal = AttachTerminal(session, 642);
                        string view = Get(session, "_view").ToString();
                        bool home = view == "Home";
                        bool other = view == "Other";
                        string footer = home || other ? null : Screen(session)[28];
                        string page = view == "ShipUpgrades" ? "SHIP UPGRADES" : view.ToUpperInvariant();
                        string title = home ? DefaultHomeTitle : "FORTUNE-93 // " + page;
                        Set(session, "_screenRows", rows);
                        foreach (int credits in new[] { 642, 17 })
                        {
                            Set(terminal, "groupCredits", credits);
                            Set(session, "_header", HeaderStatus(credits, true, 42f));
                            Call(session, "Render");
                            foreach (string typed in new[] { null, "scan" })
                            {
                                string text = Raw(session, typed);
                                string[] lines = Lines(Plain(text));
                                string context = view + " at " + rows + " rows";
                                Assert(!text.Contains("CREDITS:", StringComparison.Ordinal),
                                    context + " must never draw a separate CREDITS row." + Dump(lines));
                                if (rows == 31)
                                {
                                    Assert(Lines(text)[1] == ExpectedHeader(title, "$" + credits + "  FUEL 42"),
                                        context + " must use the shared branded header on row 1." + Dump(lines));
                                    Assert(lines[2] == string.Empty, context + " must leave row 2 blank." + Dump(lines));
                                }
                                if (home)
                                {
                                    HomePromptRows.AssertHomeViewport(session, text, typed, rows, context);
                                }
                                else
                                {
                                    Assert(lines.Length == rows, context + " must keep its window budget." + Dump(lines));
                                    Assert(lines[rows - 2].Length == 0,
                                        context + " must keep the blank gap above its prompt." + Dump(lines));
                                    if (!other)
                                        Assert(lines[rows - 3] == footer,
                                            context + " must keep the footer above the gap." + Dump(lines));
                                    else
                                        Assert(lines.Any(line => line == "  Row 03"),
                                            context + " must retain the last OTHER list row." + Dump(lines));
                                    Assert(typed == null ? lines[rows - 1].Contains("[TAB]", StringComparison.Ordinal)
                                        : lines[rows - 1] == "> scan",
                                        context + " must keep the menu or typed prompt on the final row." + Dump(lines));
                                }
                                if (typed != null)
                                    Assert(text.EndsWith("> " + typed, StringComparison.Ordinal),
                                        context + " must keep the typed command as the final screen bytes.");
                            }
                        }
                    }
                }
            }));

            foreach (var title in new[]
            {
                (Configured: "  acme // local menu // second  ", Home: "ACME // LOCAL MENU // SECOND", Brand: "ACME"),
                (Configured: "Local menu", Home: "LOCAL MENU", Brand: "FORTUNE-93"),
                (Configured: " // Local menu", Home: "// LOCAL MENU", Brand: "FORTUNE-93")
            })
            {
                WithMenuTitle(title.Configured, () =>
                {
                    object home = HomePromptRows.NewListSession("Home", 3);
                    object other = HomePromptRows.NewListSession("Other", 3);
                    Assert(Lines(Raw(home))[1] == ExpectedHeader(title.Home, "$0"),
                        "HOME must keep the configured title, cleaned only for display.");
                    Assert(Lines(Raw(other))[1] == ExpectedHeader(title.Brand + " // OTHER", "$0"),
                        "Other pages must use the first nonempty // prefix, or FORTUNE-93 when it is absent.");
                });
            }
        }

        private static void HeaderRefresh()
        {
            Assert(HeaderStatus(60, true, 42f).Equals(HeaderStatus(60, true, 42.0001f)),
                "Sub-milli-unit fuel changes must compare as the same displayed header.");
            Assert(!HeaderStatus(60, true, 42f).Equals(HeaderStatus(60, true, 42.001f)),
                "A displayed milli-unit change must refresh the header.");
            Assert(HeaderStatus(60, false, 42f).Equals(HeaderStatus(60, false, 1f)),
                "Hidden fuel must not invalidate the header.");
            Assert(HeaderStatus(60, true, float.NaN).Equals(HeaderStatus(60, true, float.PositiveInfinity))
                && HeaderStatus(60, true, float.NaN).Equals(HeaderStatus(60, true, float.NegativeInfinity)),
                "All non-finite fuel values display the same unavailable amount.");
            Assert(!HeaderStatus(60, true, float.NaN).Equals(HeaderStatus(60, true, 42f)),
                "A finite fuel reading must replace the unavailable amount.");

            Type driver = _assembly.GetType(Ns + "ShipTerminal.TerminalInputDriver", true);
            object machine = driver.GetField("Machine", Members).GetValue(null);
            Type keyType = _assembly.GetType(Ns + "ShipTerminal.TerminalKey", true);
            Type outcomeType = _assembly.GetType(Ns + "ShipTerminal.TerminalSubmitOutcome", true);
            var savedState = machine.GetType().GetFields(Members).Where(field => !field.IsStatic)
                .Select(field => (Field: field, Value: field.GetValue(machine))).ToArray();
            try
            {
                WithFuelSprite(false, () =>
                {
                    foreach (object session in new[] { HomePromptRows.NewListSession("Home", 3), MoonsSession(),
                        StoreFixture(), SectionsFixture(true), HomePromptRows.NewListSession("Other", 3) })
                    {
                        object terminal = AttachTerminal(session, 642);
                        _sessionType.GetProperty("IsActive", Members).SetValue(session, true);
                        Call(machine, "Begin", true);
                        object initial = HeaderStatus(642, true, 42f);
                        Set(session, "_header", initial);
                        Raw(session);
                        Action refresh = RefreshAction(session, initial);
                        refresh();
                        long before = GC.GetAllocatedBytesForCurrentThread();
                        for (int i = 0; i < 1000; i++)
                            refresh();
                        Assert(GC.GetAllocatedBytesForCurrentThread() == before, "An unchanged header tick must not allocate.");

                        Set(terminal, "groupCredits", 17);
                        RefreshAction(session, HeaderStatus(17, true, 42f))();
                        AssertHeaderRight(session, "$17  FUEL 42",
                            "A credit sync while any custom page is open must refresh its visible header.");

                        Action fuelRefresh = RefreshAction(session, HeaderStatus(17, true, 41.5f));
                        fuelRefresh();
                        Assert(Get(session, "_frameBody") == null, "A fuel-only change must invalidate the displayed frame.");
                        AssertHeaderRight(session, "$17  FUEL 41.5", "A fuel-only change must update the visible amount.");
                        object rendered = Get(session, "_frameBody");
                        fuelRefresh();
                        Assert(ReferenceEquals(rendered, Get(session, "_frameBody")),
                            "The fuel change must redraw once, not invalidate the newly rendered frame again.");
                        RefreshAction(session, HeaderStatus(17, true, 41.5001f))();
                        Assert(ReferenceEquals(rendered, Get(session, "_frameBody")),
                            "A sub-milli-unit change must keep the existing frame.");

                        RefreshAction(session, HeaderStatus(17, false, 41.5f))();
                        AssertHeaderRight(session, "$17", "Disabling fuel gameplay must remove the fuel segment.");
                        Assert(!Screen(session)[1].Contains("FUEL", StringComparison.Ordinal),
                            "A hidden fuel segment must not leave its label behind.");

                        Call(machine, "Key", Enum.Parse(keyType, "Tab"), true);
                        Set(terminal, "groupCredits", 31);
                        RefreshAction(session, HeaderStatus(31, true, 41.5f))();
                        AssertHeaderRight(session, "$31  FUEL 41.5",
                            "Typing over a custom page must not freeze its header.", "scan");

                        Call(machine, "TypeChar", 's');
                        Call(machine, "Key", Enum.Parse(keyType, "Enter"), true);
                        Call(machine, "Resolve", Enum.Parse(outcomeType, "VanillaPage"));
                        Set(terminal, "groupCredits", 55);
                        Action deferred = RefreshAction(session, HeaderStatus(55, true, 12.25f));
                        deferred();
                        AssertHeaderRight(session, "$31  FUEL 41.5",
                            "A vanilla backdrop must not trigger a custom-frame refresh.");
                        Call(machine, "Begin", true);
                        Call(machine, "ExternalAppDetected");
                        deferred();
                        AssertHeaderRight(session, "$31  FUEL 41.5",
                            "A foreign input owner must not trigger a custom-frame refresh.");
                        Call(machine, "End");
                        deferred();
                        AssertHeaderRight(session, "$31  FUEL 41.5",
                            "An inactive input driver must not refresh the custom frame.");
                        Call(machine, "Begin", true);
                        _sessionType.GetProperty("IsActive", Members).SetValue(session, false);
                        deferred();
                        AssertHeaderRight(session, "$31  FUEL 41.5",
                            "An inactive session must not refresh even while the input driver is active.");
                        _sessionType.GetProperty("IsActive", Members).SetValue(session, true);
                        deferred();
                        AssertHeaderRight(session, "$55  FUEL 12.25",
                            "Returning to a custom page must pick up credit and fuel changes made during handoff.");
                    }
                });
            }
            finally
            {
                foreach (var saved in savedState)
                    saved.Field.SetValue(machine, saved.Value);
            }
        }

        // ---- reading the screen ----

        private static string Plain(string text)
            => Regex.Replace(text, "</?(?:color|mark)(?:=[^>]*)?>", string.Empty);

        private static string[] Lines(string text) => text.Replace("\r", string.Empty).Split('\n');

        internal static string Raw(object session, string typed = null)
            => (string)Call(session, "BuildScreenText", typed);

        private static string[] Screen(object session, string typed = null)
            => Lines(Plain(Raw(session, typed)));

        private static string Dump(string[] lines)
            => Environment.NewLine + string.Join(Environment.NewLine, lines.Select((line, index) => index.ToString("00") + "|" + line));

        private static bool IsRule(string line)
            => line.Length == Width && line.All(character => character == '─' || character == '-');

        private static int RuleLine(string[] lines)
        {
            int top = Array.FindIndex(lines, IsRule);
            Assert(top >= 0, "The detail panel's top rule is missing." + Dump(lines));
            return top;
        }

        // The detail panel's seven content lines, indent removed.
        private static string[] Panel(string[] lines)
        {
            int top = RuleLine(lines);
            Assert(top + 8 < lines.Length && IsRule(lines[top + 8]),
                "The detail panel must be seven lines between two rules." + Dump(lines));
            var panel = new string[7];
            for (int i = 0; i < 7; i++)
                panel[i] = lines[top + 1 + i].Substring(2);
            return panel;
        }

        private static string[] TableLines(string[] lines)
        {
            int top = RuleLine(lines);
            return lines.Skip(ColumnHeaderLine + 2).Take(top - ColumnHeaderLine - 3).ToArray();
        }

        private struct Cells
        {
            internal string Name;
            internal string Price;
            internal string Status;
        }

        private static Cells ReadCells(string line)
        {
            Assert(line.Length == Width, "A ledger row is " + Width + " columns, not " + line.Length + ": [" + line + "]");
            return new Cells
            {
                Name = line.Substring(NameColumn, NameWidth).Trim(),
                Price = line.Substring(PriceColumn, PriceWidth).Trim(),
                Status = line.Substring(StatusColumn, StatusWidth).Trim(),
            };
        }

        private static Cells FindRow(string[] lines, string name)
        {
            Cells[] rows = TableLines(lines)
                .Where(line => line.Length == Width)
                .Select(ReadCells)
                .Where(cells => cells.Name == name)
                .ToArray();
            Assert(rows.Length == 1, "Row '" + name + "' must be listed exactly once, found " + rows.Length + "." + Dump(lines));
            return rows[0];
        }

        internal static (string Name, string Price, string Status) ReadRefitColumns(object refit)
        {
            object session = NewUpgradeLedger(Entries(), Refits(refit), LguRows());
            Cells cells = FindRow(Screen(session), (string)Get(refit, "Title"));
            return (cells.Name, cells.Price, cells.Status);
        }

        private static bool HasRow(string[] lines, string name)
            => TableLines(lines).Any(line => line.Length == Width && ReadCells(line).Name == name);

        private static void ExpectRow(string[] lines, string name, string price, string status)
        {
            Cells row = FindRow(lines, name);
            Assert(row.Price == price && row.Status == status,
                "Row '" + name + "' must show PRICE [" + price + "] STATUS [" + status + "], not PRICE ["
                + row.Price + "] STATUS [" + row.Status + "]." + Dump(lines));
        }

        // The selected row is the one wrapped in <mark>; its markers replace the two edge columns.
        private static string SelectedName(object session)
        {
            string[] raw = Lines(Raw(session)).Where(line => line.Contains("<mark=", StringComparison.Ordinal)).ToArray();
            Assert(raw.Length == 1, "Exactly one table row must carry the selection bar, found " + raw.Length + ".");
            return ReadCells(Plain(raw[0])).Name;
        }

        private static void SelectRow(object session, string name)
        {
            for (int i = 0; i < 60; i++)
            {
                if (SelectedName(session) == name)
                    return;
                Call(session, "MoveSelection", 1);
            }
            throw new Exception("Could not select row '" + name + "'." + Dump(Screen(session)));
        }

        private static string Queued(object session)
        {
            object[] arguments = { null };
            return (bool)Call(session, "TryTakeQueuedSubmit", arguments) ? (string)arguments[0] : null;
        }

        private static void ExpectAbsent(string[] lines, params string[] forbidden)
        {
            string text = string.Join("\n", lines);
            foreach (string word in forbidden)
                Assert(!text.Contains(word, StringComparison.Ordinal), "'" + word + "' must not appear on the page." + Dump(lines));
        }

        private static string[] Headers(string[] lines)
            => TableLines(lines)
                .Where(line => line.Length == Width && (line.Substring(1, 3) == "[-]" || line.Substring(1, 3) == "[+]"))
                .Select(line => line.Substring(1, Width - 2).Trim())
                .ToArray();

        // ---- rows ----

        private static void BeaconListedUnderShip()
        {
            object beacon = NewBeaconRefit(0);
            object session = NewUpgradeLedger(
                Entries(NewEntry("Upgrade", "Teleporter", "teleporter", 375),
                    NewEntry("Furniture", "Cozy Lights", "cozy lights", 140)),
                Refits(beacon), LguRows());
            string[] lines = Screen(session);
            FindRow(lines, "BRIGHTER FLOODLIGHTS");
            string[] table = TableLines(lines);
            int ship = Array.FindIndex(table, line => line.Length == Width && ReadCells(line).Name == "[-] SHIP (1)");
            int refit = Array.FindIndex(table, line => line.Length == Width && ReadCells(line).Name == "BRIGHTER FLOODLIGHTS");
            int furniture = Array.FindIndex(table, line => line.Length == Width && ReadCells(line).Name == "[-] FURNITURE (1)");
            Assert(ship >= 0 && refit > ship && furniture > refit,
                "BRIGHTER FLOODLIGHTS must be listed beneath SHIP, before the next section." + Dump(lines));

            SelectRow(session, "[-] SHIP (1)");
            Call(session, "OpenSelected");
            lines = Screen(session);
            Assert(Headers(lines).Contains("[+] SHIP (1)") && !HasRow(lines, "BRIGHTER FLOODLIGHTS")
                   && HasRow(lines, "Teleporter") && HasRow(lines, "Cozy Lights"),
                "Collapsing SHIP must hide BRIGHTER FLOODLIGHTS without hiding the other sections." + Dump(lines));
            Call(session, "OpenSelected");
            lines = Screen(session);
            Assert(Headers(lines).Contains("[-] SHIP (1)") && HasRow(lines, "BRIGHTER FLOODLIGHTS"),
                "Reopening SHIP must list BRIGHTER FLOODLIGHTS again." + Dump(lines));
        }

        private static void ModUpgradesUnderShip()
        {
            string[] lines = Screen(ModShipFixture());
            string[] expected =
            {
                "[-] SYSTEMS (1)", "Teleporter",
                "[-] SHIP (4)", "FUEL EFFICIENCY", "Floodlights", "Ship Node Relay", "Fumigator",
                "[-] FURNITURE (1)", "Cozy Lights",
                "[-] LATEGAME UPGRADES (1)", "Strong Legs",
            };
            string[] names = TableLines(lines).Where(line => line.Length == Width).Select(line => ReadCells(line).Name)
                .Where(name => name.Length > 0).ToArray();
            Assert(names.SequenceEqual(expected),
                "SYSTEMS must keep the game's upgrades and SHIP must list the refits, then other mods' upgrades in discovery order, got ["
                + string.Join(" | ", names) + "]." + Dump(lines));
            ExpectRow(lines, "Floodlights", "$100", "");
            ExpectRow(lines, "Ship Node Relay", "$175", "");
            ExpectRow(lines, "Fumigator", "$475", "");

            string[] modOnly = Screen(NewUpgradeLedger(
                Entries(NewShipEntry("energy discharge system", "energydischargesystem", 400, 37),
                    NewShipEntry("Ship Node Relay", null, 175, 35, owned: true)),
                Refits(), LguRows()));
            Assert(Headers(modOnly).SequenceEqual(new[] { "[-] SHIP (2)" }),
                "SHIP must show for other mods' upgrades without refits, and SYSTEMS must not." + Dump(modOnly));
            ExpectRow(modOnly, "Energy Discharge System", "$400", "");
            ExpectRow(modOnly, "Ship Node Relay", "", "OWNED");
        }

        private static void MovedRowBuysByNoun()
        {
            object floodlights = NewShipEntry("Floodlights", "floodlights", 100, 34);
            object session = ModShipFixture(floodlights);
            SelectRow(session, "Floodlights");
            Call(session, "OpenSelected");
            string taken = Queued(session);
            Assert(taken == "buy floodlights" && ReferenceEquals(taken, Get(floodlights, "SubmitText")),
                "ENTER on a mod upgrade under SHIP must submit its own [buy floodlights], not [" + taken + "].");
            Call(session, "ApplyPurchaseReply", "You have requested to order Floodlights.\nTotal cost of items: $100.\n\nPlease CONFIRM or DENY.",
                true, "confirm", "deny");
            string[] lines = Screen(session);
            string[] panel = Panel(lines);
            Assert(panel[0].StartsWith("Floodlights", StringComparison.Ordinal) && panel[0].EndsWith("SHIP", StringComparison.Ordinal)
                && panel[2].TrimEnd() == "You have requested to order Floodlights."
                && panel[6].TrimEnd() == "[ENTER] confirm $100   [ESC] cancel",
                "The SHIP row's panel must show vanilla's confirmation and its confirm line." + Dump(lines));
            Call(session, "OpenSelected");
            Assert(Queued(session) == "confirm", "ENTER on the pending confirm must submit vanilla's confirm word.");

            session = ModShipFixture();
            SelectRow(session, "Floodlights");
            Call(session, "OpenSelected");
            Queued(session);
            Call(session, "ApplyPurchaseReply", "You could not afford these items!", false, null, null);
            lines = Screen(session);
            Assert(SelectedName(session) == "Floodlights" && Panel(lines)[2].TrimEnd() == "You could not afford these items!",
                "A refreshed page must keep the SHIP row selected with its answer." + Dump(lines));
        }

        private static void NodeOnlyRowLoadsNode()
        {
            object session = ModShipFixture();
            SelectRow(session, "Fumigator");
            Assert(Call(session, "OpenSelected") == null && Queued(session) == null,
                "ENTER on a row with no buy noun must queue no buy text: it loads the row's shop node.");
            string[] lines = Screen(session);
            Assert(SelectedName(session) == "Fumigator",
                "Refreshing after the answer must keep Fumigator selected, not the other row with no buy noun." + Dump(lines));
            Assert(Panel(lines)[2].TrimEnd() == "No answer from the terminal." && Panel(lines)[6].Trim().Length == 0,
                "With no terminal the shop node loads nothing, and the row says so." + Dump(lines));

            session = ModShipFixture();
            SelectRow(session, "Fumigator");
            Call(session, "OpenSelected");
            Call(session, "ApplyPurchaseReply", "You have requested to order Fumigator.\nTotal cost of items: $475.\n\nPlease CONFIRM or DENY.",
                true, "confirm", "deny");
            lines = Screen(session);
            string[] panel = Panel(lines);
            Assert(panel[0].StartsWith("Fumigator", StringComparison.Ordinal) && panel[0].EndsWith("SHIP", StringComparison.Ordinal)
                && panel[2].TrimEnd() == "You have requested to order Fumigator."
                && panel[6].TrimEnd() == "[ENTER] confirm $475   [ESC] cancel",
                "The shop node's confirmation must show like a buy noun's, at the node's price." + Dump(lines));
            Call(session, "OpenSelected");
            Assert(Queued(session) == "confirm", "ENTER on the pending confirm must submit vanilla's confirm word.");
        }

        private static void UpgradeSections()
        {
            string[] lines = Screen(SectionsFixture(withLgu: true));
            Assert(lines.Length == ScreenLines, "The page is " + ScreenLines + " lines like MOONS, not " + lines.Length + "." + Dump(lines));
            string header = lines[ColumnHeaderLine];
            Assert(header.Length == Width && header.IndexOf("NAME", StringComparison.Ordinal) == NameColumn
                && header.Substring(PriceColumn, PriceWidth) == "   PRICE"
                && header.IndexOf("STATUS", StringComparison.Ordinal) == StatusColumn,
                "The column header must put NAME at 1, PRICE right-aligned to column 46 and STATUS at 47." + Dump(lines));
            string[] expected = { "[-] SYSTEMS (2)", "[-] SHIP (3)", "[-] FURNITURE (2)", "[-] LATEGAME UPGRADES (2)" };
            string[] headers = Headers(lines);
            Assert(headers.SequenceEqual(expected),
                "Sections must be SYSTEMS, SHIP, FURNITURE, LATEGAME UPGRADES in that order, got [" + string.Join(" | ", headers) + "]." + Dump(lines));
            Assert(HasRow(lines, "Teleporter") && HasRow(lines, "Vintage Record Player") && HasRow(lines, "FUEL EFFICIENCY"),
                "Upgrades, furniture and refits must be listed under their sections." + Dump(lines));
            ExpectAbsent(lines, "REFITS", "Select a category", "ENTER selects", "returns", "BACK", "Page ", "LEFT / RIGHT");
            Assert(lines[ScreenLines - 3].Contains("ENTER install", StringComparison.Ordinal)
                && lines[ScreenLines - 2].Length == 0 && lines[ScreenLines - 1] == "  [TAB] type a command",
                "The footer must offer ENTER install on line 28, followed by a blank gap and TAB on line 30." + Dump(lines));
            Assert(RuleLine(lines) == PanelRuleLine && lines[FirstRowLine + ViewportRows].Trim() == "↓ 2 more",
                "Eleven table rows must leave two upgrade rows below the viewport and the detail top rule on line 19." + Dump(lines));

            string[] without = Screen(SectionsFixture(withLgu: false));
            Assert(Headers(without).SequenceEqual(expected.Take(3)),
                "Without Lategame Upgrades rows the page must list only its other sections." + Dump(without));
            ExpectAbsent(without, "LATEGAME");
        }

        private static void StoreSections()
        {
            string[] lines = Screen(StoreFixture());
            string[] headers = Headers(lines);
            Assert(headers.SequenceEqual(new[] { "[-] ITEMS (2)", "[-] VEHICLES (1)" }),
                "STORE must list ITEMS and VEHICLES only, got [" + string.Join(" | ", headers) + "]." + Dump(lines));
            Assert(HasRow(lines, "Shovel") && HasRow(lines, "Company Cruiser"),
                "STORE must list its items and vehicle." + Dump(lines));
            ExpectAbsent(lines, "FURNITURE", "Cozy Lights", "EQUIPMENT", "-----", "Page ", "LEFT / RIGHT");
            Assert(lines.Length == ScreenLines && lines[ScreenLines - 3].Contains("ENTER buy", StringComparison.Ordinal)
                && lines[ScreenLines - 2].Length == 0 && lines[ScreenLines - 1] == "  [TAB] type a command",
                "The footer must offer ENTER buy on line 28, followed by a blank gap and TAB on line 30." + Dump(lines));
        }

        private static void SectionsOpenExpanded()
        {
            object session = SectionsFixture(withLgu: true);
            string[] lines = Screen(session);
            Assert(Headers(lines).All(header => header.StartsWith("[-]", StringComparison.Ordinal)) && Headers(lines).Length == 4,
                "Every section must start expanded." + Dump(lines));
            Assert(SelectedName(session) == "Teleporter", "Opening must select the first entry row, not a header.");

            Call(session, "MoveSelection", -1);
            Assert(SelectedName(session) == "[-] SYSTEMS (2)", "Moving up from the first entry must reach its section header.");
            Call(session, "OpenSelected");
            lines = Screen(session);
            Assert(Headers(lines).First() == "[+] SYSTEMS (2)" && !HasRow(lines, "Teleporter") && !HasRow(lines, "Signal Translator"),
                "ENTER on an expanded header must collapse it, hiding its entries but keeping their count." + Dump(lines));
            Assert(HasRow(lines, "FUEL EFFICIENCY"), "Collapsing one section must not hide another." + Dump(lines));
            Assert(SelectedName(session) == "[+] SYSTEMS (2)", "Selection must stay on the toggled header." + Dump(lines));

            Call(session, "OpenSelected");
            lines = Screen(session);
            Assert(Headers(lines).First() == "[-] SYSTEMS (2)" && HasRow(lines, "Teleporter") && HasRow(lines, "Signal Translator"),
                "ENTER on a collapsed header must expand it again." + Dump(lines));
            Assert(SelectedName(session) == "[-] SYSTEMS (2)", "Selection must stay on the toggled header after expanding." + Dump(lines));

            Call(session, "OpenSelected");
            Call(session, "RebuildUpgradeLedger", Entries(NewEntry("Upgrade", "Teleporter", "teleporter", 375)), Refits(), LguRows());
            lines = Screen(session);
            Assert(Headers(lines).SequenceEqual(new[] { "[-] SYSTEMS (1)" }),
                "Opening the page again must expand every section." + Dump(lines));
        }

        private static void StatusVocabulary()
        {
            // Unlockables: owned, in storage, sold out, buyable. Four rows fit, so nothing scrolls out of view.
            string[] systems = Screen(NewUpgradeLedger(
                Entries(
                    NewEntry("Upgrade", "Teleporter", "teleporter", 375, owned: true),
                    NewEntry("Upgrade", "Signal Translator", "signal translator", 255, inStock: false),
                    NewEntry("Upgrade", "Loud Horn", "horn", 100),
                    NewEntry("Furniture", "Cozy Lights", "cozy lights", 140, inStorage: true),
                    NewEntry("Furniture", "Vintage Record Player", "jukebox", 120, owned: true, inStock: false)),
                Refits(), LguRows()));
            ExpectRow(systems, "Teleporter", "", "OWNED");
            ExpectRow(systems, "Signal Translator", "$255", "SOLD OUT");
            ExpectRow(systems, "Loud Horn", "$100", "");
            ExpectRow(systems, "Cozy Lights", "", "OWNED");
            ExpectRow(systems, "Vintage Record Player", "", "OWNED");

            string[] store = Screen(NewStoreLedger(Entries(
                NewEntry("Item", "Shovel", "shovel", 30),
                NewEntry("Item", "Pro Flashlight", "pro-flashlight", 25, inStock: false),
                NewEntry("Vehicle", "Company Cruiser", "cruiser", 400))));
            ExpectRow(store, "Shovel", "$30", "");
            ExpectRow(store, "Pro Flashlight", "$25", "SOLD OUT");
            ExpectRow(store, "Company Cruiser", "$400", "");

            string[] refits = Screen(NewUpgradeLedger(Entries(), Refits(
                NewRefit("BatteryShield", "BATTERY SHIELD", "d", 1, true, 400),
                NewRefit("FuelEfficiency", "FUEL EFFICIENCY", "d", 2, true, 640),
                NewRefit("WiderShip", "WIDER SHIP", "d", 0, false, 500, LockedReason),
                NewRefit("PaintJobs", "PAINT JOBS", "d", 0, true, 250),
                NewRefit("FlashlightShelf", "FLASHLIGHT SHELF", "d", 0, true, 200)), LguRows()));
            ExpectRow(refits, "BATTERY SHIELD", "", "OWNED");
            ExpectRow(refits, "FUEL EFFICIENCY", "$640", "LVL 2/3");
            ExpectRow(refits, "WIDER SHIP", "$500", "LOCKED");
            ExpectRow(refits, "PAINT JOBS", "$250", "");
            ExpectRow(refits, "FLASHLIGHT SHELF", "$200", "");

            string[] maxed = Screen(NewUpgradeLedger(Entries(), Refits(
                NewRefit("FuelEfficiency", "FUEL EFFICIENCY", "d", 3, true, 960),
                NewRefit("PaintJobs", "PAINT JOBS", "d", 2, true, 250)), LguRows()));
            ExpectRow(maxed, "FUEL EFFICIENCY", "", "LVL 3/3");
            ExpectRow(maxed, "PAINT JOBS", "", "OWNED");

            string[] locked = Screen(NewUpgradeLedger(Entries(), Refits(
                NewRefit("FuelEfficiency", "FUEL EFFICIENCY", "d", 1, false, 640, "Fuel Efficiency is not for sale.")), LguRows()));
            ExpectRow(locked, "FUEL EFFICIENCY", "$640", "LOCKED");

            string[] lategame = Screen(NewUpgradeLedger(Entries(), Refits(), LguRows(
                NewLgu("Strong Legs", 2, 4, 300, false),
                NewLgu("Fast Hands", 4, 4, 0, true),
                NewLgu("Walkie GPS", 1, 1, 0, true),
                NewLgu("Hunter", 0, 1, 700, false))));
            ExpectRow(lategame, "Strong Legs", "$300", "LVL 2/4");
            ExpectRow(lategame, "Fast Hands", "", "LVL 4/4");
            ExpectRow(lategame, "Walkie GPS", "", "OWNED");
            ExpectRow(lategame, "Hunter", "$700", "");

            foreach (string[] page in new[] { systems, store, refits, maxed, locked, lategame })
                ExpectAbsent(page, "OUT OF STOCK", "IN STORAGE", "MAX", "CURRENT", "MAXED", "Lv ");
        }

        private static void LockedReasonInPanel()
        {
            const string shortReason = "Not in orbit.";
            object session = NewUpgradeLedger(Entries(), Refits(
                NewRefit("BatteryShield", "BATTERY SHIELD", "Projects a field.", 0, true, 400),
                NewRefit("PaintJobs", "PAINT JOBS", "Fresh coats.", 0, false, 250, shortReason),
                NewRefit("WiderShip", "WIDER SHIP", "Expands the hull beam.", 0, false, 500, LockedReason)), LguRows());
            SelectRow(session, "WIDER SHIP");
            string[] lines = Screen(session);
            string[] panel = Panel(lines);
            string joined = (panel[5].Trim() + " " + panel[6].Trim()).Trim();
            Assert(joined == LockedReason,
                "A LOCKED refit's last two panel lines must show why: [" + LockedReason + "], not [" + joined + "]." + Dump(lines));
            Assert(Call(session, "OpenSelected") == null && Queued(session) == null,
                "ENTER on a LOCKED refit must not queue anything.");
            lines = Screen(session);
            Assert(!lines.Any(line => line.Contains("[ENTER] confirm", StringComparison.Ordinal)),
                "ENTER on a LOCKED refit must not show a confirm line." + Dump(lines));
            panel = Panel(lines);
            Assert((panel[5].Trim() + " " + panel[6].Trim()).Trim() == LockedReason,
                "The reason must stay on the last two panel lines after ENTER." + Dump(lines));

            SelectRow(session, "PAINT JOBS");
            lines = Screen(session);
            panel = Panel(lines);
            Assert(panel[6].Trim() == shortReason && panel[5].Trim().Length == 0,
                "A short reason must sit alone on the last line, not [" + panel[5].Trim() + "] / [" + panel[6].Trim() + "]." + Dump(lines));
        }

        private static void ScrollNotPaging()
        {
            object[] items = Enumerable.Range(1, 30)
                .Select(index => NewEntry("Item", "Item " + index.ToString("00"), "item" + index, 10 + index))
                .ToArray();
            object session = NewStoreLedger(Entries(items));
            string[] lines = Screen(session);
            int hidden = 31 - ViewportRows;
            Assert(lines.Length == ScreenLines, "The STORE page is " + ScreenLines + " lines like MOONS, not " + lines.Length + "." + Dump(lines));
            Assert(lines.Skip(FirstRowLine).Take(ViewportRows).All(line => line.Trim().Length > 0)
                && lines[FirstRowLine + ViewportRows].Trim() == "↓ " + hidden + " more" && lines[UpScrollLine].Trim().Length == 0,
                "At the top the viewport must show " + ViewportRows + " rows and '↓ " + hidden + " more'." + Dump(lines));
            Assert(RuleLine(lines) == PanelRuleLine, "The STORE detail panel's top rule must sit on line " + PanelRuleLine + "." + Dump(lines));
            ExpectAbsent(lines, "Page ", "LEFT / RIGHT");

            for (int i = 0; i < 29; i++)
                Call(session, "MoveSelection", 1);
            lines = Screen(session);
            Assert(SelectedName(session) == "Item 30", "Thirty downs must reach the last item.");
            Assert(lines.Length == ScreenLines && lines[UpScrollLine].Trim() == "↑ " + hidden + " more"
                && lines[FirstRowLine + ViewportRows].Trim().Length == 0,
                "At the end the viewport must show '↑ " + hidden + " more' and nothing below." + Dump(lines));
            Assert(RuleLine(lines) == PanelRuleLine, "Scrolling must not move the detail panel." + Dump(lines));
            ExpectAbsent(lines, "Page ", "LEFT / RIGHT");

            Commit(false);
            session = NewStoreLedger(Entries(items));
            lines = Screen(session);
            Assert(lines[FirstRowLine + ViewportRows].Trim() == "v " + hidden + " more",
                "Without the Unicode glyph set the arrow falls back to 'v'." + Dump(lines));
        }

        private static void RefitDetailPanel()
        {
            const string description = "Reduces route fuel costs by 10%, 20% or 30%.";
            object session = NewUpgradeLedger(Entries(), Refits(
                NewRefit("FuelEfficiency", "FUEL EFFICIENCY", description, 1, true, 640)), LguRows());
            string[] lines = Screen(session);
            string[] panel = Panel(lines);
            Assert(panel[0].Length == Width - 2 && panel[0].StartsWith("FUEL EFFICIENCY", StringComparison.Ordinal)
                && panel[0].EndsWith("SHIP", StringComparison.Ordinal),
                "The title line must carry the refit name left and SHIP right-aligned." + Dump(lines));
            int price = panel[1].IndexOf("PRICE $640", StringComparison.Ordinal);
            int level = panel[1].IndexOf("LEVEL 1/3", StringComparison.Ordinal);
            Assert(price == 0 && level > price, "The facts line must read PRICE $640 then LEVEL 1/3." + Dump(lines));
            string body = string.Join(" ", panel.Skip(2).Take(4).Select(line => line.Trim())).Trim();
            Assert(body == description,
                "The body must show the description alone." + Dump(lines));

            // The description takes all four body rows.
            string longDescription = string.Join(" ", Enumerable.Repeat("alpha", 36));
            string fullRow = string.Join(" ", Enumerable.Repeat("alpha", 9));
            lines = Screen(NewUpgradeLedger(Entries(), Refits(
                NewRefit("FuelEfficiency", "FUEL EFFICIENCY", longDescription, 1, true, 640)), LguRows()));
            Assert(Panel(lines).Skip(2).Take(4).All(line => line.Trim() == fullRow),
                "A long description must fill the four body rows whole." + Dump(lines));
        }

        private static void ConfirmLineLast()
        {
            object session = NewUpgradeLedger(
                Entries(NewEntry("Upgrade", "Teleporter", "teleporter", 375)),
                Refits(NewRefit("FuelEfficiency", "FUEL EFFICIENCY", "Reduces route fuel costs.", 1, true, 640)),
                LguRows());
            SelectRow(session, "FUEL EFFICIENCY");
            string[] before = Screen(session);
            string selected = SelectedName(session);
            Assert(Call(session, "OpenSelected") == null && Queued(session) == null,
                "ENTER on a buyable refit must send nothing until it is confirmed.");
            string[] pending = Screen(session);
            const string confirm = "[ENTER] confirm $640   [ESC] cancel";
            Assert(Panel(pending)[6].TrimEnd() == confirm,
                "The last panel line must be [" + confirm + "]." + Dump(pending));
            Assert(Panel(before)[6].Trim().Length == 0, "No confirm line may show before ENTER." + Dump(before));

            Call(session, "MoveSelection", 1);
            Call(session, "MoveSelection", -1);
            Call(session, "MoveSelection", -1);
            Assert(SelectedName(session) == selected && Panel(Screen(session))[6].TrimEnd() == confirm,
                "Up and down must be ignored while a confirm is pending.");

            string menu = Plain(Raw(session));
            string[] menuLines = Lines(menu);
            Assert(menuLines.Length == ScreenLines && menuLines[ScreenLines - 3].Contains("ENTER install", StringComparison.Ordinal)
                && menuLines[ScreenLines - 2].Length == 0 && menuLines[ScreenLines - 1] == "  [TAB] type a command",
                "A pending confirm must retain its footer on line 28, blank gap on 29 and TAB hint on 30." + Dump(menuLines));
            string typed = Raw(session, "tp Alice");
            string[] typedLines = Lines(Plain(typed));
            Assert(typedLines.Length == ScreenLines && typedLines[ScreenLines - 3].Contains("ENTER install", StringComparison.Ordinal)
                && typedLines[ScreenLines - 2].Length == 0 && typed.EndsWith("tp Alice", StringComparison.Ordinal)
                && typedLines[ScreenLines - 1] == "> tp Alice",
                "While a confirm is pending the footer and gap must remain above the final typed bar on line 30: ["
                + typed.Substring(Math.Max(0, typed.Length - 40)) + "]");

            Call(session, "Back");
            string[] cancelled = Screen(session);
            Assert(cancelled.SequenceEqual(before) && Queued(session) == null,
                "ESC must cancel the confirm locally and leave the page as it was." + Dump(cancelled));
        }

        // Fake keywords, discovered through the shipped catalogue rules, then handed to the session.
        private static IList DiscoverVanilla()
        {
            var keywords = new[]
            {
                new TerminalKeyword
                {
                    word = "buy", isVerb = true,
                    compatibleNouns = new[]
                    {
                        new CompatibleNoun(new TerminalKeyword { word = "shovel" }, new TerminalNode { buyItemIndex = 0 }),
                        new CompatibleNoun(new TerminalKeyword { word = "signal translator" }, new TerminalNode { shipUnlockableID = 4, itemCost = 255 }),
                        new CompatibleNoun(new TerminalKeyword { word = "cruiser" }, new TerminalNode { buyVehicleIndex = 0 }),
                    },
                },
            };
            var discovered = new List<StoreEntry>();
            StoreCatalog.Discover(keywords, new VanillaLookups(), StoreClassificationOverrides.Empty, discovered);
            // #1904: vanilla splits the typed "buy signal translator" at its space, so that ship upgrade loads its node instead.
            Assert(discovered.Count == 3 && discovered[0].SubmitText == "buy shovel" && discovered[1].SubmitText == null
                && discovered[2].SubmitText == "buy cruiser", "The fixture must discover a vanilla item, a ship upgrade and a vehicle.");
            LoadProduction();
            IList converted = NewList(_entryType);
            foreach (StoreEntry entry in discovered)
                converted.Add(ProductionEntry(entry));
            return converted;
        }

        // A shipped StoreEntry with a catalogue entry's fields; its Node stays unset, the catalogue's nodes being test types.
        private static object ProductionEntry(StoreEntry entry)
        {
            object copy = Activator.CreateInstance(_entryType, true);
            Set(copy, "Name", entry.Name);
            Set(copy, "Noun", entry.Noun);
            Set(copy, "SubmitText", entry.SubmitText);
            Set(copy, "Kind", Enum.ToObject(_kindType, (int)entry.Kind));
            Set(copy, "ListUnderShip", entry.ListUnderShip);
            Set(copy, "Price", entry.Price);
            Set(copy, "Owned", entry.Owned);
            Set(copy, "InStorage", entry.InStorage);
            Set(copy, "InStock", entry.InStock);
            Set(copy, "ShipUnlockableId", entry.ShipUnlockableId);
            Set(copy, "BuyItemIndex", entry.BuyItemIndex);
            Set(copy, "BuyVehicleIndex", entry.BuyVehicleIndex);
            return copy;
        }

        private sealed class VanillaLookups : IStoreLookups
        {
            public bool TryGetUnlockable(int unlockableId, TerminalNode node, out StoreUnlockableFacts facts)
            {
                facts = new StoreUnlockableFacts("Signal Translator", true, false, false, false, false, true);
                return unlockableId == 4;
            }

            public bool TryGetItem(int buyItemIndex, out StoreItemFacts facts)
            {
                facts = new StoreItemFacts("Shovel", 30);
                return buyItemIndex == 0;
            }

            public bool TryGetVehicle(int buyVehicleIndex, TerminalNode node, out StoreVehicleFacts facts)
            {
                facts = new StoreVehicleFacts("Company Cruiser", 400);
                return buyVehicleIndex == 0;
            }

            public int UnlockableCount => 0;

            public bool TryGetShopNode(int unlockableId, out TerminalNode shopNode, out bool alreadyUnlocked)
            {
                shopNode = null;
                alreadyUnlocked = false;
                return false;
            }
        }

        private static void VanillaBuyBytes()
        {
            IList entries = DiscoverVanilla();
            object translator = entries[1];
            object upgrades = NewUpgradeLedger(NewList(_entryType, translator), Refits(), LguRows());
            object store = NewStoreLedger(NewList(_entryType, entries[0], entries[2]));
            foreach ((object session, string row, object entry, string literal) in new[]
            {
                (store, "Shovel", entries[0], "buy shovel"),
                (upgrades, "Signal Translator", translator, null),
                (store, "Company Cruiser", entries[2], "buy cruiser"),
            })
            {
                SelectRow(session, row);
                Call(session, "OpenSelected");
                string taken = Queued(session);
                Assert(taken == literal, "ENTER on '" + row + "' must submit exactly [" + (literal ?? "nothing") + "], not [" + taken + "].");
                Assert(ReferenceEquals(taken, Get(entry, "SubmitText")),
                    "The submit for '" + row + "' must be the catalogue's own string, never rebuilt from the display name.");
            }
        }

        private static void VanillaSingleConfirm()
        {
            IList entries = DiscoverVanilla();
            object NewShovelStore()
            {
                object session = NewStoreLedger(NewList(_entryType, entries[0], entries[2]));
                SelectRow(session, "Shovel");
                Call(session, "OpenSelected");
                Assert(Queued(session) == "buy shovel", "ENTER on a vanilla row must queue its buy at once.");
                return session;
            }

            object confirming = NewShovelStore();
            string[] opened = Screen(confirming);
            Call(confirming, "ApplyPurchaseReply", ConfirmText, true, "confirm", "deny");
            string[] lines = Screen(confirming);
            Assert(lines[1] == opened[1] && lines[1].Contains("STORE", StringComparison.Ordinal),
                "The purchase must stay on the STORE page." + Dump(lines));
            Assert(!TableLines(lines).Any(line => line.Contains("CONFIRM", StringComparison.Ordinal) || line.Contains("DENY", StringComparison.Ordinal)),
                "Vanilla's confirmation must not become CONFIRM/DENY rows." + Dump(lines));
            string[] panel = Panel(lines);
            Assert(panel[2].TrimEnd() == "You have requested to order a Shovel." && panel[3].TrimEnd() == "Total cost of items: $30.",
                "The panel body must show vanilla's confirmation text." + Dump(lines));
            Assert(panel[6].TrimEnd() == "[ENTER] confirm $30   [ESC] cancel",
                "The last panel line must be the confirm line at the entry's price." + Dump(lines));
            Call(confirming, "OpenSelected");
            Assert(Queued(confirming) == "confirm", "ENTER on the pending confirm must submit vanilla's confirm word.");

            object denying = NewShovelStore();
            Call(denying, "ApplyPurchaseReply", ConfirmText, true, "confirm", "deny");
            Call(denying, "Back");
            Assert(Queued(denying) == "deny", "ESC on the pending confirm must submit vanilla's deny word.");

            object refused = NewShovelStore();
            Call(refused, "ApplyPurchaseReply", "You could not afford these items!", false, null, null);
            lines = Screen(refused);
            panel = Panel(lines);
            Assert(panel[2].TrimEnd() == "You could not afford these items!" && panel[6].Trim().Length == 0,
                "A reply that is not a confirmation must show as the result, with no confirm line." + Dump(lines));
            Assert(SelectedName(refused) == "Shovel", "The selection must stay on the entry that was bought." + Dump(lines));

            object silent = NewShovelStore();
            Call(silent, "ApplyPurchaseReply", null, false, null, null);
            lines = Screen(silent);
            Assert(Panel(lines)[2].TrimEnd() == "No answer from the terminal." && Panel(lines)[6].Trim().Length == 0,
                "A missing reply must read 'No answer from the terminal.'" + Dump(lines));
        }

        private static void MissingModRefitHidden()
        {
            // #429: exercise the listing, not just its mod-presence predicate.
            Type presence = _assembly.GetType(Ns + "Layout.RefitModPresence", true);
            Type adapter = _assembly.GetType(Ns + "ShipTerminal.ShipUpgradeAdapter", true);
            Type catalog = _assembly.GetType(Ns + "Layout.ShipUpgradeCatalog", true);
            Type definition = _assembly.GetType(Ns + "Layout.ShipUpgradeDefinition", true);
            Type result = _assembly.GetType(Ns + "Layout.ShipUpgradePurchaseResult", true);
            Type integration = _assembly.GetType(Ns + "Layout.ShipLayoutModIntegration", true);
            string wider = (string)integration.GetField("WiderShipModGuid", Members).GetRawConstantValue();
            object Definition(string id)
            {
                object[] arguments = { Enum.Parse(_idType, id), null };
                Assert((bool)CallStatic(catalog, "TryGet", arguments), "The fixture refit must exist in the catalogue.");
                return arguments[1];
            }

            Delegate ConstantReader(Type delegateType, object value)
            {
                MethodInfo invoke = delegateType.GetMethod("Invoke");
                var parameters = invoke.GetParameters()
                    .Select(parameter => System.Linq.Expressions.Expression.Parameter(parameter.ParameterType, parameter.Name))
                    .ToArray();
                return System.Linq.Expressions.Expression.Lambda(delegateType,
                    System.Linq.Expressions.Expression.Convert(
                        System.Linq.Expressions.Expression.Constant(value), invoke.ReturnType),
                    parameters).Compile();
            }

            // #1760 S3: Surge Guard stays offered alongside Battery Shield without layout mods.
            IList definitions = NewList(definition, Definition("WiderShip"), Definition("BatteryShield"), Definition("SurgeGuard"));
            IList rows = NewList(_refitType);
            MethodInfo append = adapter.GetMethod("AppendRefits", Members).MakeGenericMethod(typeof(object));
            ParameterInfo[] readers = append.GetParameters();
            object[] listingArguments =
            {
                rows, definitions, null,
                ConstantReader(readers[3].ParameterType, 0),
                ConstantReader(readers[4].ParameterType, 400),
                ConstantReader(readers[5].ParameterType, Enum.Parse(result, "Success")),
            };

            using (var absent = (IDisposable)CallStatic(presence, "OverrideForTests", (Func<string, bool>)(guid => guid != wider)))
            {
                append.Invoke(null, listingArguments);
                Assert(rows.Count == 2
                    && Get(rows[0], "Id").Equals(Enum.Parse(_idType, "BatteryShield"))
                    && Get(rows[1], "Id").Equals(Enum.Parse(_idType, "SurgeGuard")),
                    "The listing must omit the refit whose required mod is absent and retain Battery Shield and Surge Guard.");
            }
            using (var present = (IDisposable)CallStatic(presence, "OverrideForTests", (Func<string, bool>)(guid => true)))
            {
                rows.Clear();
                append.Invoke(null, listingArguments);
                Assert(rows.Count == 3
                    && Get(rows[0], "Id").Equals(Enum.Parse(_idType, "WiderShip"))
                    && Get(rows[1], "Id").Equals(Enum.Parse(_idType, "BatteryShield"))
                    && Get(rows[2], "Id").Equals(Enum.Parse(_idType, "SurgeGuard")),
                    "With the required mod present, all three offered refits must be listed in catalogue order.");
            }
        }

        private static void TypographyOnce()
        {
            Type type = _assembly.GetType(Ns + "ShipTerminal.TerminalTypography", true);
            object typography = Activator.CreateInstance(type, true);
            bool Apply(float size, float spacing, out float appliedSize, out float appliedSpacing)
            {
                object[] arguments = { size, spacing, 0f, 0f };
                bool applied = (bool)Call(typography, "TryApply", arguments);
                appliedSize = (float)arguments[2];
                appliedSpacing = (float)arguments[3];
                return applied;
            }
            bool Restore(out float restoredSize, out float restoredSpacing)
            {
                object[] arguments = { 0f, 0f };
                bool restored = (bool)Call(typography, "TryRestore", arguments);
                restoredSize = (float)arguments[0];
                restoredSpacing = (float)arguments[1];
                return restored;
            }

            Assert(Apply(40f, 0f, out float size, out float spacing) && Math.Abs(size - 32.8f) < 0.001f && spacing == -8f,
                "The first apply must compact 40/0 to 32.8/-8, got " + size + "/" + spacing + ".");
            Assert(!Apply(size, spacing, out _, out _), "A second apply must not compound the compaction.");
            Assert(Restore(out size, out spacing) && size == 40f && spacing == 0f,
                "Restore must return the captured 40/0, got " + size + "/" + spacing + ".");
            Assert(!Restore(out _, out _), "A second restore must do nothing.");
            Assert(Apply(40f, 0f, out size, out spacing) && Math.Abs(size - 32.8f) < 0.001f,
                "After a restore the next apply must capture and compact again.");
            Restore(out _, out _);
            Assert(Apply(8f, 0f, out size, out _) && size == 8f, "A font of 8 must floor at 8, got " + size + ".");
        }
        // ---- F2-R5: MOONS viewport and detail-panel shape ----

        private static object NewMoonRoute(string name, string risk, int routeIndex, int price, string description)
        {
            Type levelType = Assembly.Load("Assembly-CSharp").GetType("SelectableLevel", true);
            object level = RuntimeHelpers.GetUninitializedObject(levelType);
            Set(level, "PlanetName", name);
            Set(level, "riskLevel", risk);
            Set(level, "LevelDescription", description);
            object route = RuntimeHelpers.GetUninitializedObject(_assembly.GetType(Ns + "ShipTerminal.MoonRouteInfo", true));
            Set(route, "Level", level);
            Set(route, "RouteIndex", routeIndex);
            Set(route, "Price", price);
            return route;
        }

        private static object NewConstellation(string name, bool unlocked, bool fallback, params object[] routes)
        {
            Type type = _assembly.GetType(Ns + "ShipTerminal.ConstellationInfo", true);
            object constellation = Activator.CreateInstance(type, true);
            Set(constellation, "Name", name);
            Set(constellation, "Unlocked", unlocked);
            Set(constellation, "IsFallback", fallback);
            IList list = (IList)Get(constellation, "Routes");
            foreach (object route in routes)
                list.Add(route);
            return constellation;
        }

        // A MOONS page with the state RebuildMoonRows would leave for these routes: one table (#1904 S5).
        internal static object MoonsSession(bool specials = false, int routeLimit = 13)
        {
            object session = RuntimeHelpers.GetUninitializedObject(_sessionType);
            Type view = _sessionType.GetField("_view", Members).FieldType;
            Set(session, "_view", Enum.Parse(view, "Moons"));
            Type focus = _sessionType.GetField("_moonMenuFocus", Members).FieldType;
            Set(session, "_moonMenuFocus", Enum.Parse(focus, "Moons"));
            Type constellationType = _assembly.GetType(Ns + "ShipTerminal.ConstellationInfo", true);
            IList constellations = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(constellationType));
            string[] names = { "Experimentation", "Assurance", "Vow", "March", "Adamance", "Rend", "Dine", "Offense", "Titan", "Artifice", "Embrion", "Gordion", "Liquidation" };
            string[] risks = { "D", "D", "D", "D", "C", "S", "S+", "B", "S++", "A", "B", "D", "C" };
            object[] routes = names.Select((name, index) => NewMoonRoute(name, risks[index], -101 - index, index % 4 * 150,
                "A quiet moon with a long story.")).ToArray();
            if (specials)
                routes = new[] { routes[11], routes[10], routes[12] }
                    .Concat(routes.Take(10)).Take(routeLimit).ToArray();
            object flat = NewConstellation(null, true, true, routes);
            if (specials)
                Set(flat, "SpecialRouteCount", 3);
            constellations.Add(flat);
            // RebuildMoonRows discovers routes from a live Terminal, so it cannot consume
            // these managed fixtures. Apply its sizing formula using the production limits.
            int viewportRows = (int)_sessionType.GetField("MoonRouteViewportRows", Members).GetRawConstantValue();
            int longestTable = routes.Length + (specials && routes.Length > 3 ? 1 : 0);
            int unscrolledRows = (int)_sessionType.GetField("MoonRouteUnscrolledRows", Members).GetRawConstantValue();
            Set(session, "_moonTableRows", longestTable > unscrolledRows ? viewportRows : Math.Max(1, longestTable));
            Set(session, "_moonTableScrolls", longestTable > unscrolledRows);
            Set(session, "_constellations", constellations);
            Set(session, "_moonRoutesArePriced", true);
            Set(session, "_moonRoutesHaveContracts", false);
            Set(session, "_selectedMoonIndex", specials ? 3 : 1);
            Set(session, "_expandedMoonRouteIndex", -1);
            Set(session, "_inlineMoonResultRouteIndex", -1);
            object quotes = Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(int),
                _assembly.GetType(Ns + "Fuel.ShipFuelQuote", true)));
            Set(session, "_fuelQuotes", quotes);
            return session;
        }

        private static string MoonsText(bool specials = false, int routeLimit = 13)
            => Raw(MoonsSession(specials, routeLimit));

        private static void MoonsPageShape()
        {
            foreach (bool unicode in new[] { true, false })
            {
                Commit(unicode);
                string arrowDown = (string)_glyphsType.GetProperty("ArrowDown", Members).GetValue(null);
                string text = MoonsText();
                string[] lines = Lines(Plain(text));
                string evidence = Dump(lines) + Environment.NewLine + "Full text:" + Environment.NewLine + text;
                string rule = "MoonsPageShape" + (unicode ? " Unicode" : " ASCII");
                // The blank after the column header is gone, so the table starts on line 4 and the
                // detail is fifteen lines. #1904 S5 removed the constellation rail: the page is one table.
                const int upScroll = 4;
                int firstRow = upScroll + 1;
                int downScroll = firstRow + 7;
                int top = downScroll + 1;
                Assert(lines.Length == 31,
                    rule + ": four above-table + nine table + fifteen panel + footer + gap + TAB must total 31 lines." + evidence);
                Assert(lines[0].Length == 0 && lines[1] == Plain(ExpectedHeader("FORTUNE-93 // MOONS", "$0"))
                    && lines[2].Length == 0,
                    rule + ": blank/shared header/blank must remain above the column header." + evidence);
                Assert(lines[3].Length == 60 && lines[3].Contains("RISK", StringComparison.Ordinal)
                    && !lines[3].Contains("RSK", StringComparison.Ordinal),
                    rule + ": the 60-cell header must spell RISK, never RSK." + evidence);
                Assert(lines[upScroll].Length == 60 && lines[upScroll].Trim().Length == 0,
                    rule + ": the table must reserve its empty upper scroll line directly under the column header." + evidence);
                string[] visibleMoons = { "Experimentation", "Assurance", "Vow", "March", "Adamance", "Rend", "Dine" };
                for (int i = 0; i < visibleMoons.Length; i++)
                {
                    Assert(lines[firstRow + i].Length == 60
                        && lines[firstRow + i].Contains(visibleMoons[i], StringComparison.Ordinal),
                        rule + ": seven route rows must show the first seven moons; row " + i + " must show " + visibleMoons[i] + "." + evidence);
                }
                Assert(lines[downScroll].Length == 60 && lines[downScroll].Trim() == arrowDown + " 6 more",
                    rule + ": thirteen routes minus seven visible must leave the current glyph's '" + arrowDown + " 6 more' line." + evidence);
                Assert(Array.FindIndex(lines, IsRule) == top && IsRule(lines[27]),
                    rule + ": the detail panel must run immediately after the lower scroll row through bottom rule 27." + evidence);
                Assert(!lines.Skip(top + 1).Take(13).Any(line => line.Contains("ASSURANCE", StringComparison.OrdinalIgnoreCase)),
                    rule + ": the panel has no title row: the selected moon is named by its highlighted list row only." + evidence);
                // #1904 S8: value rows are three fixed blocks (label/value columns 2/10, 26/31, 38/47). This fixture has no
                // Contracted, so the REWARD place is blank; its level is a dead Unity object, so the weather reads Unknown.
                Assert(lines[top + 1].TrimEnd() == "  " + "RISK".PadRight(8) + "D".PadRight(16) + "COST $150"
                    && lines[top + 2].TrimEnd() == "  " + "WEATHER".PadRight(8) + "Unknown",
                    rule + ": RISK, COST, WEATHER stand in their fixed places on the first two panel rows, with blank REWARD and SECURITY places." + evidence);
                // #1760 D3: no assignment directory is registered here, so there is no brief (no NO CONTRACT, no
                // directive sentence): blank row 3, then the description straight from row 4.
                Assert(lines[top + 3].Trim().Length == 0,
                    rule + ": the row under the value rows stays blank." + evidence);
                Assert(lines[top + 4].Trim() == "A quiet moon with a long story."
                    && lines.Skip(top + 5).Take(7).All(line => line.Trim().Length == 0),
                    rule + ": a short moon description must remain unchanged and start on row 4, with blank rows down to the status rows." + evidence);
                Assert(lines[25].Trim().Length == 0 && lines[26].Trim().Length == 0,
                    rule + ": the last two body rows remain available for route status." + evidence);
                Assert(lines.Skip(top).Take(28 - top).All(line => line.Length == 60),
                    rule + ": every framed panel line must retain 60 visible cells." + evidence);
                Assert(lines[28].Contains("ENTER route", StringComparison.Ordinal)
                    && lines[28].Contains("ESC back", StringComparison.Ordinal)
                    && lines[29].Length == 0 && lines[30] == "  [TAB] type a command",
                    rule + ": key hints, a blank gap and the final TAB prompt must stay on lines 28, 29 and 30." + evidence);
            }
        }
        private static void MoonsSpecialSeparator()
        {
            foreach (bool unicode in new[] { true, false })
            {
                Commit(unicode);
                string mode = unicode ? " Unicode" : " ASCII";
                string[] standalone = Lines(Plain(MoonsText(specials: true)));
                string[] full = { "Gordion", "Embrion", "Liquidation" };
                for (int i = 0; i < full.Length; i++)
                    Assert(standalone[5 + i].Contains(full[i], StringComparison.Ordinal),
                        "Special overflowing route " + i + mode + "." + Dump(standalone));
                Assert(standalone[8].Length == 60 && standalone[8].Trim().Length == 0
                    && standalone[9].Contains("Experimentation", StringComparison.Ordinal)
                    && standalone[12].Contains("7 more", StringComparison.Ordinal),
                    "Scroll must reserve an unselectable blank between the special prefix and ordinary routes, without counting it as a moon." + mode + Dump(standalone));

                string[] unscrolled = Lines(Plain(MoonsText(specials: true, routeLimit: 7)));
                Assert(unscrolled[4].Contains("Gordion", StringComparison.Ordinal)
                    && unscrolled[7].Trim().Length == 0
                    && unscrolled[8].Contains("Experimentation", StringComparison.Ordinal)
                    && unscrolled[11].Contains("March", StringComparison.Ordinal)
                    && !unscrolled.Take(12).Any(line => line.Contains("more", StringComparison.Ordinal)),
                    "Seven routes and the separator must occupy eight rows without scroll arrows." + mode + Dump(unscrolled));
            }
        }

        private static void MoonsSpecialNavigation()
        {
            object special = MoonsSession(specials: true);
            Set(special, "_selectedMoonIndex", 2);
            Call(special, "MoveMoonMenuSelection", 1);
            Assert((int)Get(special, "_selectedMoonIndex") == 3
                && (int)Get(Call(special, "GetSelectedMoonRoute"), "RouteIndex") == -101,
                "Down from the final special must select Experimentation, never the blank separator.");
            Call(special, "MoveMoonMenuSelection", -1);
            Assert((int)Get(special, "_selectedMoonIndex") == 2
                && (int)Get(Call(special, "GetSelectedMoonRoute"), "RouteIndex") == -113,
                "Up from the first ordinary route must return to Liquidation without selecting the spacer.");

            Set(special, "_selectedMoonIndex", 9);
            string[] scrolled = Lines(Plain(Raw(special)));
            Assert((int)Get(special, "_moonRouteTop") == 4
                && scrolled[4].Contains("3 more", StringComparison.Ordinal)
                && scrolled[12].Contains("3 more", StringComparison.Ordinal)
                && (int)Get(Call(special, "GetSelectedMoonRoute"), "RouteIndex") == -107,
                "When the spacer scrolls out, arrow counts and selection must count actual routes only." + Dump(scrolled));
            Set(special, "_selectedMoonIndex", 12);
            // A real selection change calls Render; BuildScreenText otherwise returns
            // the previous cached frame even though the managed fixture changed fields.
            Call(special, "Render");
            string[] last = Lines(Plain(Raw(special)));
            Assert(last.Skip(5).Take(7).Any(line => line.Contains("Artifice", StringComparison.Ordinal))
                && (int)Get(Call(special, "GetSelectedMoonRoute"), "RouteIndex") == -110,
                "The final moon must remain visible and selectable across a physical spacer row." + Dump(last));
            Call(special, "MoveMoonMenuSelection", 1);
            Assert((int)Get(special, "_selectedMoonIndex") == 0
                && (int)Get(Call(special, "GetSelectedMoonRoute"), "RouteIndex") == -112,
                "Wrapping after the last route must return to Gordion rather than the spacer.");

            object ordinary = MoonsSession();
            Set(ordinary, "_selectedMoonIndex", 0);
            Call(ordinary, "MoveMoonMenuSelection", 1);
            string[] ordinaryRows = Lines(Plain(Raw(ordinary)));
            Assert((int)Get(ordinary, "_selectedMoonIndex") == 1
                && (int)Get(Call(ordinary, "GetSelectedMoonRoute"), "RouteIndex") == -102
                && ordinaryRows.Skip(5).Take(7).All(line => line.Trim().Length > 0)
                && ordinaryRows[5].Contains("Experimentation", StringComparison.Ordinal)
                && ordinaryRows[6].Contains("Assurance", StringComparison.Ordinal),
                "Without specials, ordinary routes have no inserted spacer and arrow keys follow their real indices." + Dump(ordinaryRows));
        }

        private static void PromotedMoonKeepsSourceLock()
        {
            object session = MoonsSession(specials: true);
            Set(session, "_selectedMoonIndex", 1);
            object route = Call(session, "GetSelectedMoonRoute");
            Set(route, "SourceConstellationLocked", true);
            Set(route, "LockedConstellationName", "Alpha");
            string[] lines = Lines(Plain(Raw(session)));
            Assert(lines[25].Contains("LOCKED: Alpha", StringComparison.Ordinal)
                && lines[26].Contains("This constellation has not been unlocked yet.", StringComparison.Ordinal),
                "Promoted moon must show its source-group lock reason in its detail." + Dump(lines));
            Call(session, "SubmitMoonMenuSelection");
            Assert((int)Get(session, "_expandedMoonRouteIndex") == -1
                && (int)Get(session, "_selectedMoonIndex") == 1,
                "Promoted source-locked moon must remain browsable but cannot preview or confirm a route.");

            Set(route, "SourceConstellationLocked", false);
            Call(session, "SubmitMoonMenuSelection");
            Assert((int)Get(session, "_expandedMoonRouteIndex") == (int)Get(route, "RouteIndex"),
                "Unlocked promoted moon must still enter normal two-step route preview.");
        }

    }
}
