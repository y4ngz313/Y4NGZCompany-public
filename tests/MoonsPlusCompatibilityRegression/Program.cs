using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Diagnostics;
using System.Text.RegularExpressions;
using HarmonyLib;
using BepInEx.Configuration;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts._Shared;

internal static class Program
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic;
    private static int _checks;
    private static Type _moon;
    private static MethodInfo _refresh, _footer;
    private static readonly FixtureBetterMenu Menu = FixtureOptions.Menu;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        _checks++;
    }

    // Modes: (none) full regression; --screenshot-pages prints the #1219 screenshot pages;
    // --unsupported / --unsupported-footer are the child processes for missing APIs;
    // --itapi-shape <shape> is the child process for one absent or reshaped ITAPI/LGU install.
    private static int Main(string[] args)
    {
        try
        {
            ItapiShape? itapiShape = LguTakeoverRows.RequestedShape(args);
            if (itapiShape != null)
            {
                LguTerminalFixture.Install(itapiShape.Value);
                MoonContractLguTerminalTakeover.Apply(new Harmony("tests.moonsplus.contracts"));
                LguTakeoverRows.Unsupported(itapiShape.Value);
                return 0;
            }

            var harmony = new Harmony("tests.moonsplus.contracts");
            MoonsPlusContractLabelPatch.Apply(harmony);
            Check(ContractsBootstrap.Log.Warnings.Count == 0, "Absent TerminalStuff must quietly skip patching.");
            bool unsupported = args.Contains("--unsupported");
            bool unsupportedFooter = args.Contains("--unsupported-footer");
            BuildTerminalStuffFixture(rows: !unsupported, footer: !unsupported && !unsupportedFooter);
            Terminal.Current = new Terminal();
            MoonsPlusContractLabelPatch.EnsurePatched(Terminal.Current);
            MoonsPlusContractLabelPatch.EnsurePatched(Terminal.Current);
            if (unsupported)
            {
                Check(ContractsBootstrap.Log.Warnings.Count == 1 && ContractsBootstrap.Log.Warnings[0].Contains("moon rows and footer"),
                    "Unsupported installed API warns once without throwing.");
                return 0;
            }
            if (unsupportedFooter)
            {
                var level = new SelectableLevel { levelID = 5, PlanetName = "5 Adamance" };
                MoonContractState.Assignments[level] = ("Pest Control", "Pest");
                object row = MakeMoon(level, "Adamance");
                Render(row);
                Check(ContractsBootstrap.Log.Warnings.Count == 1 && ContractsBootstrap.Log.Warnings[0].Contains("(footer)"),
                    "A missing footer API warns once and names the skipped channel.");
                Check(Item(row).Suffix.Contains("[Pest]"), "The inline channel still works when only the footer API is missing.");
                return 0;
            }
            if (args.Contains("--screenshot-pages")) return PrintScreenshotPages();

            // #1219 H2: the 'contracts' takeover in the same Harmony instance as the Moons Plus
            // adapter, the way ContractsBootstrap applies both; ITAPI patches its parser first.
            LguTerminalFixture.Install(ItapiShape.Supported);
            MoonContractLguTerminalTakeover.Apply(harmony);
            RowChecks();
            ReelChecks();
            FooterChecks();
            FormatterChecks();
            LguTakeoverRows.Supported();
            _checks++;
            Check(ContractsBootstrap.Log.Warnings.Count == 0, "Supported fixture produces no adapter warnings.");

            foreach (string mode in new[] { "--unsupported", "--unsupported-footer" })
            {
                using var child = Process.Start(new ProcessStartInfo(Environment.ProcessPath, mode) { UseShellExecute = false, CreateNoWindow = true });
                Check(child.WaitForExit(30000) && child.ExitCode == 0, "Unsupported API process completes safely (" + mode + ").");
            }
            LguTakeoverRows.RunUnsupportedShapes();
            _checks++;
            Console.WriteLine($"Moons Plus compatibility: {_checks} checks passed (real Harmony; fixture API, not Unity).");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }

    private static void RowChecks()
    {
        var first = new SelectableLevel { levelID = 77, PlanetName = "11 Modded Moon" };
        var second = new SelectableLevel { levelID = 77, PlanetName = "22 Modded Moon" };
        MoonContractState.Assignments[first] = ("Waste Disposal", "Disposal");
        MoonContractState.Assignments[second] = ("Shadow Raid", "Raid");
        var firstRow = MakeMoon(first, "Modded Moon");
        var secondRow = MakeMoon(second, "Modded Moon");
        Item(secondRow).BaseSuffix = FixtureMenuItem.ClearSuffix;
        // This duplicates the failure: setup saw no objects and row refresh resets names.
        Render(secondRow);
        Render(firstRow);
        Check(Item(firstRow).Suffix.Contains("[Disposal]") && !Item(firstRow).Suffix.Contains("Waste Disposal"),
            "A row carries the short contract name (#874).");
        Check(Item(secondRow).Suffix.Contains("[Raid]") && !Item(secondRow).Suffix.Contains("Shadow"),
            "Duplicate names/IDs resolve by level object.");
        Check(Item(firstRow).Name == "Modded Moon" && Item(firstRow).Prefix == FixtureMenuItem.BasePrefix,
            "Moon name, price, affordability color and route identity are unchanged.");
        Check(Item(firstRow).Suffix.StartsWith(FixtureMenuItem.WeatherSuffix), "Weather, orbit markers and foreign info remain intact.");
        Check(Item(firstRow).Selection == FixtureMenuItem.RouteAction, "Routing callback remains owned by Moons Plus.");
        Render(firstRow);
        Check(Occurrences(Item(firstRow).Suffix, "y4ngz.moonsplus-contract") == 1, "Repeated page rebuild never stacks labels.");
        MoonContractState.Assignments[first] = ("Containment Breach", "Containment");
        Render(firstRow);
        Check(Item(firstRow).Suffix.Contains("[Containment]") && !Item(firstRow).Suffix.Contains("Disposal"),
            "An incoming assignment/next orbit replaces the old title on the next render.");

        FixtureOptions.Enabled.Value = false;
        Render(firstRow);
        Check(Item(firstRow).Suffix == FixtureMenuItem.WeatherSuffix, "Disabled Moons Plus is untouched.");
        FixtureOptions.Enabled.Value = true;
        foreach (string hidden in new[] { "[ ??? ]", "[ROUTE LOCKED]" })
        {
            Item(firstRow).BaseName = hidden;
            Render(firstRow);
            Check(Item(firstRow).Suffix == FixtureMenuItem.WeatherSuffix, "Concealed route receives no contract hint.");
        }
        Item(firstRow).BaseName = "Gordion (Company)";
        MoonContractState.Assignments[first] = ("None", "None");
        Render(firstRow);
        Check(Item(firstRow).Suffix == FixtureMenuItem.WeatherSuffix, "Company is not mislabeled Salvage.");
    }

    // The 45 % pane is reserved only when FilterView actually chose a reel for this page
    // (MenuNode.displayVideo), never from a reel left up by the previous page (#1219).
    private static void ReelChecks()
    {
        var level = new SelectableLevel { levelID = 90, PlanetName = "90 Modded Moon" };
        MoonContractState.Assignments[level] = ("Shadow Raid", "Raid");
        object row = MakeMoon(level, "Modded Moon");
        Item(row).BaseSuffix = FixtureMenuItem.ClearSuffix;
        var image = Terminal.Current.terminalImage.rectTransform;

        FixtureOptions.Reels.Value = true;
        Menu.MenuNode.displayVideo = new UnityEngine.Object();
        FixtureOptions.Showing = false;
        Render(row);
        Check(!Item(row).Suffix.Contains('\n'), "Configured reels never wrap a label onto another line.");
        Check(RowWidth(Item(row)) <= 43.01f || !Item(row).Suffix.Contains("y4ngz.moonsplus-contract"),
            "A labelled row fits the reserved reel-free pane before the first video is shown.");

        Check(Drops() == 0 && Item(row).Suffix.Contains("[Raid]"), "A tag that fits the reserved pane is shown and not logged.");
        FixtureOptions.Showing = true;
        image.LeftEdge = -22;
        Render(row);
        Check(Item(row).Suffix == FixtureMenuItem.ClearSuffix,
            "Actual reel geometry leaves no room: the row keeps its own text instead of wrapping.");
        string log = ContractsBootstrap.Log.Infos.Single(i => i.Contains("did not fit"));
        Check(log.Contains("row 42") && log.Contains("budget 26") && log.Contains("short 'Raid'"),
            "The drop log carries row width, budget and short name: " + log);
        Render(row);
        Check(Drops() == 1, "A dropped inline tag is logged once per surface per session.");

        Menu.MenuNode.displayVideo = null;
        Render(row);
        Check(Item(row).Suffix.Contains("[Raid]"),
            "A page without a reel gets the full width even while the previous reel is still up.");
        Menu.MenuNode.displayVideo = new UnityEngine.Object();
        FixtureOptions.Reels.Value = false;
        Render(row);
        Check(Item(row).Suffix.Contains("[Raid]") && !Item(row).Suffix.Contains('\n'),
            "Disabling reels restores the inline name even if ShowingReel was still true.");

        Menu.MenuNode.displayVideo = null;
        FixtureOptions.Showing = false;
        image.LeftEdge = 0;
    }

    private static void FooterChecks()
    {
        List<object> moons = BuildCatalogue();
        FixtureOptions.Reels.Value = true;

        // Selection zero: FilterView leaves HoveredMoon null, so no reel and the full width.
        string text = LoadPage(moons, 1, 0);
        Check(FooterLine(text) == "Contract: Payload Haul \u2014 Experimentation",
            "Selection zero names the first displayed moon, not HoveredMoon: " + FooterLine(text));
        Check(text.IndexOf("Contract:", StringComparison.Ordinal) < text.IndexOf("Currently Orbiting", StringComparison.Ordinal),
            "The contract line sits before Currently Orbiting.");
        Check(text.Contains("Page [LeftArrow] < 1/3 > [RightArrow]"), "The native page counter and key hints stay intact.");
        Check(Row(text, "Experimentation").Contains("[Payload]"), "A reel-less page gives the highlighted row the full budget.");

        foreach (var (page, index, line) in new[]
        {
            (1, 8, "Contract: Pest Control \u2014 Offense"),
            (2, 12, "Contract: Pest Control \u2014 Deluge"),
            (2, 13, "Contract: Payload Haul \u2014 Collateral"),
        })
        {
            text = LoadPage(moons, page, index);
            Check(FooterLine(text) == line, "Footer for the highlighted moon: expected '" + line + "', got '" + FooterLine(text) + "'.");
            Check(text.Contains(">>> ") && Selected(text).Contains(line.Substring(line.LastIndexOf(' ') + 1)),
                "The footer names the row marked >>>.");
        }
        Check(!Row(text, "Collateral").Contains("[Payload]"),
            "Screenshot case: Collateral's inline tag does not fit beside the reel.");
        Check(FooterLine(text).Contains("Payload Haul"), "... and the footer carries Collateral's contract instead.");

        // Page change keeps the old absolute selection until OpenLib clamps it; the footer
        // follows the clamped selection, i.e. the row that is actually highlighted.
        text = LoadPage(moons, 3, 13);
        Check(FooterLine(text) != null && Selected(text).Contains(FooterLine(text).Substring(FooterLine(text).LastIndexOf(' ') + 1)),
            "After a page change the footer follows the highlighted row: " + FooterLine(text));

        // A reel-less highlighted moon restores the full budget on the same page.
        text = LoadPage(moons, 2, 14);
        Check(Row(text, "Collateral").Contains("[Payload]"),
            "A reel-less hovered moon gives every row the full budget even right after a reel page.");

        text = LoadPage(moons, 1, 3);
        Check(FooterLine(text) == null, "Company (None) gets no contract line.");
        foreach (string hidden in new[] { "[ ??? ]", "[ROUTE LOCKED]" })
        {
            Item(moons[20]).BaseName = hidden;
            text = LoadPage(moons, 3, 20);
            Check(FooterLine(text) == null && !text.Contains("Payload Haul") && !Row(text, hidden).Contains("[Payload"),
                "A concealed highlighted route leaks neither name nor assignment.");
        }
        Item(moons[20]).BaseName = "Filler 21";

        FixtureOptions.Enabled.Value = false;
        text = LoadPage(moons, 1, 8);
        Check(FooterLine(text) == null && text.EndsWith(FixtureOptions.FooterText()), "Disabled Moons Plus footer is untouched.");
        FixtureOptions.Enabled.Value = true;

        Menu.DisplayMenuItemsOfType = new List<FixtureMenuBase> { new FixtureMenuBase() };
        Menu.ActiveSelection = 0;
        Check(Footer() == FixtureOptions.FooterText(), "A non-moon highlighted item leaves the footer untouched.");
        Menu.DisplayMenuItemsOfType = new List<FixtureMenuBase>();
        Check(Footer() == FixtureOptions.FooterText(), "An empty listing leaves the footer untouched.");
        FixtureOptions.Reels.Value = false;
        Menu.MenuNode.displayVideo = null;
        FixtureOptions.Showing = false;
    }

    // Offline proof for the two #1219 screenshots (page 1/3 and page 2/3, reels on, width
    // scaled so the reel pane holds ~21 characters). Names other than the screenshot moons are fixture fillers.
    private static int PrintScreenshotPages()
    {
        List<object> moons = BuildCatalogue();
        FixtureOptions.Reels.Value = true;
        foreach (var (page, index) in new[] { (1, 0), (1, 8), (2, 12), (2, 13) })
        {
            string text = LoadPage(moons, page, index);
            Console.WriteLine($"=== page {page}/3, cursor on {Item(moons[index]).Name}, reel {(Menu.MenuNode.displayVideo != null ? "shown" : "none")} ===");
            Console.WriteLine(Regex.Replace(text, "<[^>]+>", "").TrimEnd());
            Console.WriteLine();
        }
        return 0;
    }

    private static List<object> BuildCatalogue()
    {
        var screen = Terminal.Current.screenText.textComponent.rectTransform;
        screen.rect = new UnityEngine.Rect { width = 52, xMin = -26 };
        var moons = new List<object>();
        void Add(string name, string title, string compact, string weather = "", bool reel = true)
        {
            var level = new SelectableLevel { levelID = moons.Count, PlanetName = moons.Count + " " + name,
                videoReel = reel ? new UnityEngine.Object() : null };
            MoonContractState.Assignments[level] = (title, compact);
            object moon = MakeMoon(level, name);
            Item(moon).RowPrefix = "<color=#00FF00>$0 ";
            Item(moon).BaseSuffix = weather + "</color>";
            moons.Add(moon);
        }
        Add("Experimentation", "Payload Haul", "Payload");
        foreach (string name in new[] { "Assurance", "Vow" }) Add(name, "Salvage", "Salvage");
        Add("Gordion (Company)", "None", "None", reel: false);
        foreach (string name in new[] { "March", "Adamance", "Rend", "Dine" }) Add(name, "Salvage", "Salvage");
        Add("Offense", "Pest Control", "Pest");
        Add("Titan", "Salvage", "Salvage");
        Add("Artifice", "Salvage", "Salvage");
        Add("Embrion", "Salvage", "Salvage");
        Add("Deluge", "Pest Control", "Pest");
        Add("Collateral", "Payload Haul", "Payload", " (Rainy)");
        Add("Filler 15 Long Name", "Salvage", "Salvage", reel: false);
        for (int i = 16; i <= 25; i++) Add("Filler " + i, i == 21 ? "Payload Haul" : "Salvage", i == 21 ? "Payload" : "Salvage");
        Terminal.Current.terminalImage.rectTransform.LeftEdge = 0;
        FixtureOptions.Showing = false;
        return moons;
    }

    // Mirrors OpenLib 0.4.3 BetterMenu.GetPageText + FilterView.UpdateSorting + TerminalStuff Bools:
    // reel chosen from the unclamped selection (only above zero), selection clamped to the page,
    // every displayed row's OnPageLoad, footer, then next frame the reel dimensions follow displayVideo.
    private static string LoadPage(List<object> moons, int page, int selection)
    {
        Menu.DisplayMenuItemsOfType = moons.Select(m => (FixtureMenuBase)Item(m)).ToList();
        int count = moons.Count;
        Menu.CurrentPage = Cycle(page, 1, (int)Math.Ceiling(count / (double)Menu.PageSize));
        object hovered = selection > 0 && selection < count ? moons[selection] : null;
        Menu.MenuNode.displayVideo = hovered == null ? null : Level(hovered).videoReel;
        int start = (Menu.CurrentPage - 1) * Menu.PageSize, end = Math.Min(start + Menu.PageSize, count);
        Menu.ActiveSelection = Cycle(selection, start, end - 1);
        foreach (object moon in moons) Render(moon);
        var text = new System.Text.StringBuilder();
        for (int i = start; i < end; i++)
        {
            FixtureMenuItem item = Item(moons[i]);
            text.Append((i == Menu.ActiveSelection ? ">>> " : "") + item.Prefix + item.Name + item.Suffix + "\n");
        }
        text.Append(Footer());
        FixtureOptions.Showing = FixtureOptions.Reels.Value && Menu.MenuNode.displayVideo != null;
        var screen = Terminal.Current.screenText.textComponent.rectTransform.rect;
        Terminal.Current.terminalImage.rectTransform.LeftEdge = FixtureOptions.Showing ? screen.xMin + screen.width * 0.45f : 0;
        return text.ToString();
    }

    private static int Cycle(int value, int min, int max) => value < min ? max : value > max ? min : value;
    private static string Footer() => (string)_footer.Invoke(null, null);
    private static string FooterLine(string text) => Regex.Replace(text, "<[^>]+>", "").Split('\n')
        .FirstOrDefault(l => l.StartsWith("Contract: ", StringComparison.Ordinal));
    private static string Selected(string text) => text.Split('\n').First(l => l.StartsWith(">>> ", StringComparison.Ordinal));
    private static string Row(string text, string name) => Regex.Replace(text, "<[^>]+>", "").Split('\n')
        .First(l => l.Contains(" " + name, StringComparison.Ordinal));
    private static int Drops() => ContractsBootstrap.Log.Infos.Count(i => i.Contains("did not fit"));

    private static void FormatterChecks()
    {
        const string compact = "Containment";
        string Suffix(float width, string previous) => MoonsPlusContractLabelFormatter.AddLabel(
            "$700 ", "Titan", previous, compact, width, TestText.Measure, out _, out _, out _);
        var natives = new[] { " (Foggy)", " (Rainy/Foggy)", " (Meteor Shower)", " (Locked)", "", " (A) [SALE]" };
        for (int width = 10; width < 90; width++)
        {
            foreach (string native in natives)
            {
                string output = MoonsPlusContractLabelFormatter.AddLabel("$700 ", "Titan", native, compact, width,
                    TestText.Measure, out bool dropped, out float rowWidth, out float budget);
                string row = ">>> $700 Titan" + output;
                Check(!output.Contains('\n'), "A label never wraps at width " + width + " for '" + native + "'.");
                Check(TestText.Measure(row) <= width - 2 + .011f || output == native,
                    "A labelled row fits the column budget at width " + width + " in '" + row + "'.");
                Check(output.StartsWith(native, StringComparison.Ordinal), "Native suffix stays first at width " + width + ".");
                Check(dropped == (output == native) && budget == width - 2 && (!dropped || rowWidth > budget),
                    "A dropped tag is reported with the row it needed and the fit budget at width " + width + ".");
                if (TestText.Measure(">>> $700 Titan" + native + " [" + compact + "]") <= width - 2)
                    Check(output.Contains("[" + compact + "]"),
                        "A row with room for the short name is never left unlabelled at width " + width + ".");
            }
        }

        string inline = Suffix(100, " (Foggy)");
        Check(inline == Suffix(100, inline), "Cached suffix decoration is idempotent independently of native row reset.");
        string changed = MoonsPlusContractLabelFormatter.AddLabel("$700 ", "Titan", inline, "Salvage", 100, TestText.Measure, out _, out _, out _);
        Check(changed.Contains("[Salvage]") && !changed.Contains("Containment"), "Explicit no-contract assignment replaces the old tag.");
        Check(MoonsPlusContractLabelFormatter.RemoveLabel(inline) == " (Foggy)", "Owned tag removes without damaging foreign suffix.");
        foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, 0f, -5f })
        {
            string output = MoonsPlusContractLabelFormatter.AddLabel("$700 ", "Titan", " (Foggy)", compact, invalid,
                TestText.Measure, out bool dropped, out float rowWidth, out float budget);
            Check(output == " (Foggy)", "Invalid width " + invalid + " does not emit unsafe layout.");
            Check(dropped && rowWidth == TestText.Measure(">>> $700 Titan (Foggy) [" + compact + "]")
                && (float.IsFinite(invalid) ? budget == invalid - 2 : !float.IsFinite(budget)),
                "Impossible width " + invalid + " still reports a drop with the measured row and actual budget.");
        }
        Check(!MoonsPlusContractLabelFormatter.AddLabel("$700 ", "Titan", " (Foggy)", "", 100, TestText.Measure, out bool none, out _, out _)
            .Contains("y4ngz") && !none, "No short name is not a drop.");

        string footer = FixtureOptions.FooterText();
        string added = MoonsPlusContractLabelFormatter.AddFooterLine(footer, "Pest Control", "Offense");
        Check(added.Replace(Regex.Match(added, "<color=[^>]*>Contract: Pest Control \u2014 Offense</color>\n").Value, "") == footer,
            "The footer line is inserted before Currently Orbiting without altering native footer text.");
        Check(MoonsPlusContractLabelFormatter.AddFooterLine("Page 1/1\n", "Pest Control", "Offense").EndsWith("Page 1/1\n")
            && MoonsPlusContractLabelFormatter.AddFooterLine("Page 1/1\n", "Pest Control", "Offense").Contains("Contract: Pest Control"),
            "A footer without Currently Orbiting still gets the contract line.");
        Check(MoonsPlusContractLabelFormatter.AddFooterLine(footer, " ", "Offense") == footer, "A blank contract adds nothing.");
    }

    private static float RowWidth(FixtureMenuItem item) => TestText.Measure(">>> " + item.Prefix + item.Name + item.Suffix);
    private static int Occurrences(string text, string value) => (text.Length - text.Replace(value, "").Length) / value.Length;
    private static FixtureMenuItem Item(object moon) => (FixtureMenuItem)_moon.GetField("MenuItem", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(moon);
    private static SelectableLevel Level(object moon) => (SelectableLevel)_moon.GetField("Level", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(moon);
    private static object MakeMoon(SelectableLevel level, string name)
    {
        object moon = Activator.CreateInstance(_moon);
        _moon.GetField("Level", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(moon, level);
        _moon.GetField("MenuItem", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(moon, new FixtureMenuItem { BaseName = name, moonInfo = moon });
        return moon;
    }
    private static void Render(object moon) => _refresh?.Invoke(moon, null);

    // Emit only the reflected TerminalStuff surface AFTER the first Apply. Fields and properties
    // match installed 3.10.3 (identical in 3.10.4); real detours wrap a resetting AddToMenuName
    // and a native GetMoonsFooter.
    private static void BuildTerminalStuffFixture(bool rows, bool footer)
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("darmuhsTerminalStuff"), AssemblyBuilderAccess.Run);
        ModuleBuilder module = assembly.DefineDynamicModule("TerminalStuff");
        TypeBuilder moon = module.DefineType("TerminalStuff.MoonsTweaks.MoonInfo", TypeAttributes.Public);
        moon.DefineDefaultConstructor(MethodAttributes.Public);
        moon.DefineField("Level", typeof(SelectableLevel), FieldAttributes.Assembly);
        FieldBuilder item = moon.DefineField("MenuItem", typeof(FixtureMenuItem), FieldAttributes.Assembly);
        if (rows)
        {
            MethodBuilder refresh = moon.DefineMethod("AddToMenuName", MethodAttributes.Public, typeof(void), Type.EmptyTypes);
            refresh.SetImplementationFlags(MethodImplAttributes.NoInlining);
            ILGenerator il = refresh.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldfld, item);
            il.Emit(OpCodes.Callvirt, typeof(FixtureMenuItem).GetMethod(nameof(FixtureMenuItem.Rebuild)));
            il.Emit(OpCodes.Ret);
        }
        _moon = moon.CreateType();
        _refresh = _moon.GetMethod("AddToMenuName");

        TypeBuilder moonsPlus = module.DefineType("TerminalStuff.MoonsTweaks.MoonsPlus", TypeAttributes.Public);
        moonsPlus.DefineField("MoonsPlusMenu", typeof(FixtureBetterMenu), FieldAttributes.Assembly | FieldAttributes.Static);
        DefineSetting(moonsPlus, "ShowingReel", nameof(FixtureOptions.Showing));
        if (footer)
        {
            MethodBuilder build = moonsPlus.DefineMethod("GetMoonsFooter", MethodAttributes.Assembly | MethodAttributes.Static, typeof(string), Type.EmptyTypes);
            build.SetImplementationFlags(MethodImplAttributes.NoInlining);
            ILGenerator il = build.GetILGenerator();
            il.Emit(OpCodes.Call, typeof(FixtureOptions).GetMethod(nameof(FixtureOptions.FooterText)));
            il.Emit(OpCodes.Ret);
        }
        Type created = moonsPlus.CreateType();
        created.GetField("MoonsPlusMenu", Any | BindingFlags.Static).SetValue(null, Menu);
        _footer = created.GetMethod("GetMoonsFooter", Any | BindingFlags.Static);

        TypeBuilder commands = module.DefineType("TerminalStuff.Configs.Commands", TypeAttributes.Public);
        DefineSetting(commands, "TerminalMoonsPlus", nameof(FixtureOptions.Enabled));
        commands.CreateType();
        TypeBuilder config = module.DefineType("TerminalStuff.Configs.MoonsPlusConfig", TypeAttributes.Public);
        DefineSetting(config, "ShowVideoReels", nameof(FixtureOptions.Reels));
        config.CreateType();
    }
    private static void DefineSetting(TypeBuilder type, string propertyName, string fieldName)
    {
        FieldInfo field = typeof(FixtureOptions).GetField(fieldName);
        PropertyBuilder property = type.DefineProperty(propertyName, PropertyAttributes.None, field.FieldType, null);
        MethodBuilder get = type.DefineMethod("get_" + propertyName, MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.SpecialName, field.FieldType, Type.EmptyTypes);
        ILGenerator il = get.GetILGenerator(); il.Emit(OpCodes.Ldsfld, field); il.Emit(OpCodes.Ret);
        property.SetGetMethod(get);
    }
}

public static class FixtureOptions
{
    public static ConfigEntry<bool> Enabled = new() { Value = true };
    public static ConfigEntry<bool> Reels = new() { Value = false };
    public static bool Showing;
    public static readonly FixtureBetterMenu Menu = new();

    // TerminalStuff 3.10.3 MoonsPlus.GetMoonsFooter shape.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static string FooterText()
    {
        int pages = (int)Math.Ceiling(Menu.DisplayMenuItemsOfType.Count / (double)Menu.PageSize);
        return "\n\nCurrently Orbiting: 71 Gordion (Company)\n\n"
            + $"Page [LeftArrow] < {Menu.CurrentPage}/{pages} > [RightArrow]\n"
            + "Back Menu: [BackSpace]    Select Moon: [Enter]\n\n";
    }
}
// OpenLib 0.4.3 BetterMenu<MoonMenuItem> members the adapter reads.
public class FixtureBetterMenu
{
    public List<FixtureMenuBase> DisplayMenuItemsOfType = new();
    public TerminalNode MenuNode = new();
    public int CurrentPage = 1;
    public int PageSize = 10;
    public int ActiveSelection { get; set; }
}
public class FixtureMenuBase
{
    public string Prefix { get; set; }
    public string Suffix { get; set; }
}
public class FixtureMenuItem : FixtureMenuBase
{
    public const string BasePrefix = "<color=#00FF00>$550 <<";
    public const string WeatherSuffix = ">> (Stormy) (A) [SALE]</color>";
    public const string ClearSuffix = ">> (A) [SALE]</color>";
    public static readonly Action RouteAction = () => { };
    public string BaseName;
    public string RowPrefix = BasePrefix;
    public string BaseSuffix = WeatherSuffix;
    public object moonInfo;
    public string Name { get; set; }
    public Action Selection = RouteAction;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Rebuild() { Name = BaseName; Prefix = RowPrefix; Suffix = BaseSuffix; }
}
