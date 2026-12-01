using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using BepInEx.Configuration;
using HarmonyLib;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.ShipSystems.Fuel;
using Y4NGZCompany.ShipSystems.Fuel.Economy;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.TerminalCompatibility;
using static Checks;

// #883: Ship Systems' fuel cost on TerminalStuff Moons Plus rows, driven through real HarmonyX
// detours on a dynamic darmuhsTerminalStuff fixture, alongside Contracted's real row adapter.
internal static class Program
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic;
    private const string FuelLink = "y4ngz.moonsplus-fuel";
    private const string ContractLink = "y4ngz.moonsplus-contract";
    private const string Native = " (Rainy)</color>";
    // MoonCatalogueColumns.RenderFuel's edge pad on the anchored cost's measured width.
    private const float VanillaPad = 2f;
    private static readonly Regex OwnedFuel = new("<link=\"" + FuelLink + "\">(?<body>.*?)</link>");
    private static readonly Regex VanillaFuel = new("<pos=100%><space=-[0-9.]+><color=#EFB939>.*?</color>");
    private static readonly Regex AnchoredFuel = new("^<pos=(?<p>[0-9.]+)%><space=-(?<w>[0-9.]+)>(?<span><color=#EFB939>.*</color>)$");
    private static readonly Regex GoldSpan = new("<color=#EFB939>.*?</color>");
    private static Type _moon;
    private static MethodInfo _refresh;
    private static string _afterContract;

    // Modes: (none) full regression; --unsupported-rows / --unsupported-reels are the child
    // processes for a TerminalStuff build missing one reflected member.
    private static int Main(string[] args)
    {
        try
        {
            var harmony = new Harmony("tests.moonsplus.fuel");
            MoonsPlusFuelLabelPatch.Apply(harmony);
            MoonsPlusFuelLabelPatch.EnsurePatched(new Terminal());
            Check(!Harmony.GetAllPatchedMethods().Any() && ShipSystemsBootstrap.Log.Infos.Count == 0
                && ShipSystemsBootstrap.Log.Warnings.Count == 0,
                "(c) Absent TerminalStuff patches nothing, logs nothing and does not throw.");

            string unsupported = args.FirstOrDefault(a => a.StartsWith("--unsupported-", StringComparison.Ordinal));
            BuildTerminalStuffFixture(rows: unsupported != "--unsupported-rows", reels: unsupported != "--unsupported-reels");
            Terminal.Current = new Terminal();
            if (unsupported != null) return Unsupported(unsupported);

            // Ship Systems registers first on purpose: Harmony priority, not registration order,
            // must put the anchored fuel cost after Contracted's contract tag.
            MoonsPlusFuelLabelPatch.EnsurePatched(Terminal.Current);
            MoonsPlusFuelLabelPatch.EnsurePatched(Terminal.Current);
            MoonsPlusContractLabelPatch.Apply(harmony);
            MoonsPlusContractLabelPatch.EnsurePatched(Terminal.Current);
            Check(ShipSystemsBootstrap.Log.Infos.Count == 1 && ShipSystemsBootstrap.Log.Warnings.Count == 0,
                "A supported TerminalStuff binds once per assembly with one success line.");
            // Between Contracted's Last (0) and Ship Systems' Last - 100: the row as Contracted left it.
            harmony.Patch(_refresh, postfix: new HarmonyMethod(typeof(Program).GetMethod(nameof(AfterContract), Any | BindingFlags.Static)) { priority = Priority.Last - 50 });

            RowChecks();
            GateChecks();
            // Before the contract row: its compact cost would otherwise spend the once-per-session log.
            WidthChecks();
            ContractChecks();
            ReelChecks();
            Check(ShipSystemsBootstrap.Log.Warnings.Count == 0 && ContractsBootstrap.Log.Warnings.Count == 0,
                "Supported fixture renders every row without an adapter warning.");

            foreach (string mode in new[] { "--unsupported-rows", "--unsupported-reels" })
            {
                using var child = Process.Start(new ProcessStartInfo(Environment.ProcessPath, mode) { UseShellExecute = false, CreateNoWindow = true });
                Check(child.WaitForExit(30000) && child.ExitCode == 0, "Unsupported API process completes safely (" + mode + ").");
            }
            Console.WriteLine($"Moons Plus fuel: {Passed} checks passed (real Harmony; fixture API, not Unity).");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }

    // (a) one owned label with the row's own level's catalogue cost, right-anchored like vanilla's.
    private static void RowChecks()
    {
        var experimentation = Catalogued("41 Experimentation", new MoonFuelPrice(6f, MoonFuelPriceSource.TierDefault));
        object row = MakeMoon(experimentation, "Experimentation");
        Check(FuelTerminalSprite.Installs == 0, "Fixture starts before any terminal text installed the fuel icon.");
        Render(row);
        Check(Occurrences(Item(row).Suffix, FuelLink) == 1, "(a) One refresh appends exactly one owned fuel label.");
        Match anchored = AnchoredFuel.Match(Fuel(Item(row)));
        Check(Fuel(Item(row)) == Anchored(6f, false) && anchored.Groups["p"].Value == "100"
            && float.Parse(anchored.Groups["w"].Value, CultureInfo.InvariantCulture)
                == TestText.Measure(anchored.Groups["span"].Value) + VanillaPad,
            "(a) The label is the vanilla catalogue's icon and cost, anchored as vanilla anchors it (pos=100%, space=-(measured span + pad)), with the icon installed before it is read: " + Item(row).Suffix);
        Check(Item(row).Suffix.StartsWith(Native, StringComparison.Ordinal) && Item(row).Name == "Experimentation"
            && Item(row).Prefix == FixtureMenuItem.BasePrefix,
            "Name, price, affordability colour and the row's closing tag stay owned by Moons Plus.");

        // (b) No duplication, whether the renderer resets the suffix or caches it.
        string once = Item(row).Suffix;
        Render(row);
        Check(Item(row).Suffix == once && Occurrences(Item(row).Suffix, FuelLink) == 1, "(b) A second refresh still yields exactly one label.");
        Item(row).KeepSuffix = true;
        Render(row);
        Render(row);
        Check(Item(row).Suffix == once, "(b) A cached suffix is relabelled in place, never stacked.");
        Item(row).KeepSuffix = false;

        Entry(experimentation).Price = new MoonFuelPrice(8f, MoonFuelPriceSource.MoonOverride);
        Render(row);
        Check(Fuel(Item(row)) == Anchored(8f, false), "A changed catalogue price replaces the old one on the next render.");

        // Two packs printing the same name are priced by their own level, not by the row text.
        object first = MakeMoon(Catalogued("11 Modded Moon", new MoonFuelPrice(3f, MoonFuelPriceSource.TierDefault)), "Modded Moon");
        object second = MakeMoon(Catalogued("22 Modded Moon", new MoonFuelPrice(9f, MoonFuelPriceSource.TierDefault)), "Modded Moon");
        Render(second);
        Render(first);
        Check(Fuel(Item(first)) == Anchored(3f, false) && Fuel(Item(second)) == Anchored(9f, false),
            "Rows sharing a printed name carry their own level's cost.");

        // Vanilla parity: the vanilla catalogue never tags "* The Company building".
        object company = MakeMoon(Catalogued("71 Gordion", new MoonFuelPrice(0f, MoonFuelPriceSource.CompanyMoon)), "Gordion (Company)");
        Render(company);
        Check(Item(company).Suffix == Native, "The Company row gets no fuel label, as on the vanilla moon list.");

        object exempt = MakeMoon(Catalogued("9 Embrion", new MoonFuelPrice(0f, MoonFuelPriceSource.Blacklisted)), "Embrion");
        object zero = MakeMoon(Catalogued("8 Assurance", new MoonFuelPrice(0f, MoonFuelPriceSource.MoonOverride)), "Assurance");
        Render(exempt);
        Render(zero);
        Check(Fuel(Item(exempt)) == Anchored(0f, true) && Fuel(Item(zero)) == Anchored(0f, false)
            && Fuel(Item(exempt)) != Fuel(Item(zero)),
            "Exempt (blacklisted) and zero-priced moons render exactly as the vanilla catalogue renders them.");

        var late = new SelectableLevel { levelID = 120, PlanetName = "120 Late Moon" };
        MoonFuelCatalogue.Late.Add(new MoonFuelCatalogueEntry(late.PlanetName, new MoonFuelPrice(4f, MoonFuelPriceSource.TierDefault)));
        object lateRow = MakeMoon(late, "Late Moon");
        Render(lateRow);
        Check(Fuel(Item(lateRow)) == Anchored(4f, false), "A moon registered after Terminal.Start is priced on its first row.");
    }

    // (c) Disabled, gated, concealed or unpriced rows keep the suffix Moons Plus built.
    private static void GateChecks()
    {
        object row = MakeMoon(Catalogued("5 Adamance", new MoonFuelPrice(7f, MoonFuelPriceSource.TierDefault)), "Adamance");
        Render(row);
        Check(Occurrences(Item(row).Suffix, FuelLink) == 1, "Gate fixture row is labelled while every gate is open.");

        FixtureOptions.Enabled.Value = false;
        Render(row);
        Check(Item(row).Suffix == Native, "(c) Moons Plus disabled: the suffix is untouched.");
        FixtureOptions.Enabled.Value = true;

        ShipSystemsController.FuelEnabled = false;
        Render(row);
        Check(Item(row).Suffix == Native, "Effective host fuel disabled: local master enabled cannot show a fuel label.");
        ShipSystemsController.FuelEnabled = true;

        Y4NGZCompany.ShipSystems.Layout.Patches.ShowFuelOnMoonScreens = false;
        Render(row);
        Check(Item(row).Suffix == Native, "Moon-screen fuel hidden by config: no fuel label.");
        Y4NGZCompany.ShipSystems.Layout.Patches.ShowFuelOnMoonScreens = true;

        ShipSystemsBootstrap.Enabled.Value = false;
        Render(row);
        Check(Occurrences(Item(row).Suffix, FuelLink) == 1, "Host-enabled fuel remains labelled when this client's local master is off.");
        ShipSystemsBootstrap.Enabled.Value = true;

        foreach (string hidden in new[] { "[ ??? ]", "[ROUTE LOCKED]" })
        {
            Item(row).BaseName = hidden;
            Render(row);
            Check(Item(row).Suffix == Native, "Concealed route '" + hidden + "' gets no price hint.");
        }
        Item(row).KeepSuffix = true;
        Item(row).BaseName = "Adamance";
        Render(row);
        bool labelled = Occurrences(Item(row).Suffix, FuelLink) == 1;
        Item(row).BaseName = "[ ??? ]";
        Render(row);
        Check(labelled && Item(row).Suffix == Native, "A cached label is removed when the route becomes concealed.");
        Item(row).KeepSuffix = false;

        int builds = MoonFuelCatalogue.Builds;
        object unknown = MakeMoon(new SelectableLevel { levelID = 99, PlanetName = "99 Uncatalogued" }, "Uncatalogued");
        Render(unknown);
        Check(Item(unknown).Suffix == Native, "A moon the fuel catalogue does not know gets no label.");
        Render(unknown);
        Render(unknown);
        Check(MoonFuelCatalogue.Builds == builds + 1, "An uncatalogued moon triggers one rescan, not one per render.");
    }

    // (d) Contracted's real postfix runs first: its tag stays inline after the name, and the fuel
    // cost is measured against that row and appended last, the line's only anchored span.
    private static void ContractChecks()
    {
        var level = Catalogued("61 Titan", new MoonFuelPrice(5f, MoonFuelPriceSource.TierDefault));
        MoonContractState.Assignments[level] = ("Shadow Raid", "Raid");
        object row = MakeMoon(level, "Titan");
        Render(row);
        Check(_afterContract.StartsWith(Native, StringComparison.Ordinal) && Occurrences(_afterContract, ContractLink) == 1
            && Occurrences(_afterContract, FuelLink) == 0,
            "Contracted's postfix runs before Ship Systems' although Ship Systems registered first.");
        string final = Item(row).Suffix;
        Check(final == _afterContract + Owned(Anchored(5f, false)),
            "(d) Contract tag, then the fuel cost: the contract link is left byte-for-byte and the anchored cost is the line's last span: " + final);

        // A renderer that kept last render's suffix: each owner replaces only its own link, and
        // the fuel cost still ends the line.
        Item(row).KeepSuffix = true;
        Render(row);
        Check(Item(row).Suffix == final, "A cached suffix carrying both labels is relabelled in place, fuel cost last: " + Item(row).Suffix);
        Item(row).KeepSuffix = false;

        // ">>> $550 Titan (Rainy) [Raid]" is 29 wide. At 34 the tag fits Contracted's budget (32),
        // the anchored cost (29 + 4) does not, so only the compact cost follows the tag, although
        // the bare row (22) would have had room to anchor it.
        Width(34);
        Render(row);
        Check(Occurrences(_afterContract, ContractLink) == 1 && Item(row).Suffix == _afterContract + Owned(Gold(5f, false)),
            "The contract tag already in the row is measured: short of room, the fuel cost compacts after it.");
        Width(100);
    }

    // (e) The anchored cost, then the compact inline form, then omission.
    private static void WidthChecks()
    {
        object row = MakeMoon(Catalogued("20 Rend", new MoonFuelPrice(6f, MoonFuelPriceSource.TierDefault)), "Experimentation");
        int infos = ShipSystemsBootstrap.Log.Infos.Count;
        // ">>> $550 Experimentation (Rainy)" is 32 wide and the anchored cost 4 (icon, digit, pad);
        // the budget keeps two spaces of slack between the row's text and the anchored cost.
        Width(38);
        Render(row);
        Check(Fuel(Item(row)) == Anchored(6f, false) && RowEnd(Item(row)) + 2 <= LabelStart(Item(row), 38),
            "(e) A row with room for the two-space gap gets the anchored cost, clear of the row's text.");
        Check(ShipSystemsBootstrap.Log.Infos.Count == infos, "An anchored label logs nothing.");
        Width(37);
        Render(row);
        Check(Fuel(Item(row)) == Gold(6f, false) && Occurrences(Item(row).Suffix, FuelLink) == 1 && RowWidth(Item(row)) <= 37 - 2,
            "(e) One unit short of the gap, the compact icon+cost follows the row inline within the budget.");
        Width(35);
        Render(row);
        Check(Item(row).Suffix == Native, "(e) Too narrow even for the compact form: omitted, never wrapped.");
        Check(ShipSystemsBootstrap.Log.Infos.Count == infos + 1, "A compacted or omitted label is logged once per session.");
        Width(100);
    }

    // The reel pane is reserved only when this page's node carries a clip (as Contracted does),
    // and an anchored cost sits at that pane's edge, given as its share of the text area.
    private static void ReelChecks()
    {
        object row = MakeMoon(Catalogued("85 Artifice", new MoonFuelPrice(6f, MoonFuelPriceSource.TierDefault)), "Experimentation");
        object shortRow = MakeMoon(Catalogued("7 Dine", new MoonFuelPrice(6f, MoonFuelPriceSource.TierDefault)), "Dine");
        var screen = Terminal.Current.screenText.textComponent.rectTransform;
        screen.rect = new UnityEngine.Rect { width = 80, xMin = -40 };
        FixtureOptions.Reels.Value = true;
        Render(row);
        Check(Fuel(Item(row)) == Anchored(6f, false), "Reels enabled but no clip on this page: anchored at the full width.");

        FixtureOptions.Menu.MenuNode.displayVideo = new UnityEngine.Object();
        Render(row);
        Render(shortRow);
        Check(Fuel(Item(row)) == Gold(6f, false), "A reel page leaves 45% of the width: compact form.");
        // ">>> $550 Dine (Rainy)" is 21 wide: room to anchor in the 36-wide pane.
        Check(Fuel(Item(shortRow)) == AnchoredAt(6f, "45"), "A reel page anchors the cost at the reserved pane's edge: 45% of the text area.");

        FixtureOptions.Showing = true;
        Terminal.Current.terminalImage.rectTransform.LeftEdge = -5;
        Render(row);
        Render(shortRow);
        Check(Item(row).Suffix == Native, "A reel already up narrows the pane further: omitted rather than overlapping.");
        Check(Fuel(Item(shortRow)) == AnchoredAt(6f, "43.75"), "A reel already up anchors the cost at its left edge, 35 of the 80-wide area.");

        FixtureOptions.Reels.Value = false;
        Render(row);
        Check(Fuel(Item(row)) == Anchored(6f, false), "Reels disabled restores the full-width anchor even while ShowingReel is true.");

        FixtureOptions.Showing = false;
        FixtureOptions.Menu.MenuNode.displayVideo = null;
        Terminal.Current.terminalImage.rectTransform.LeftEdge = 0;
        screen.rect = new UnityEngine.Rect { width = 100, xMin = -50 };
    }

    private static int Unsupported(string mode)
    {
        MoonsPlusFuelLabelPatch.EnsurePatched(Terminal.Current);
        MoonsPlusFuelLabelPatch.EnsurePatched(Terminal.Current);
        string member = mode == "--unsupported-rows" ? "MoonInfo.AddToMenuName()" : "MoonsPlusConfig.ShowVideoReels";
        Check(ShipSystemsBootstrap.Log.Warnings.Count == 1 && ShipSystemsBootstrap.Log.Warnings[0].Contains(member)
            && ShipSystemsBootstrap.Log.Infos.Count == 0,
            "A missing " + member + " warns once, names it and patches nothing.");
        if (_refresh != null)
        {
            object row = MakeMoon(Catalogued("41 Experimentation", new MoonFuelPrice(6f, MoonFuelPriceSource.TierDefault)), "Experimentation");
            Render(row);
            Check(Item(row).Suffix == Native, "(c) An unsupported TerminalStuff leaves the suffix untouched.");
        }
        return 0;
    }

    private static void AfterContract(object __instance) => _afterContract = Item(__instance).Suffix;

    // What the vanilla catalogue renders for this price: the gold icon+cost anchored at 100%.
    private static string Anchored(float cost, bool exempt) => VanillaFuel.Match(MoonCatalogueColumns.RenderFuel(
        MoonFuelCatalogueTagFormatter.FormatFuelTag(MoonFuelCatalogueTagFormatter.FormatFuelBody(cost, exempt)),
        FuelTerminalSprite.Icon, TestText.Measure)).Value;
    private static string AnchoredAt(float cost, string percent) =>
        Anchored(cost, false).Replace("<pos=100%>", "<pos=" + percent + "%>");
    // The same gold span without the anchor: the compact inline form.
    private static string Gold(float cost, bool exempt) => GoldSpan.Match(Anchored(cost, exempt)).Value;
    private static string Owned(string body) => "<link=\"" + FuelLink + "\">" + body + "</link>";
    private static string Fuel(FixtureMenuItem item) => OwnedFuel.Match(item.Suffix ?? "").Groups["body"].Value;
    private static float RowWidth(FixtureMenuItem item) => TestText.Measure(">>> " + item.Prefix + item.Name + item.Suffix);
    private static float RowEnd(FixtureMenuItem item) =>
        TestText.Measure(">>> " + item.Prefix + item.Name + OwnedFuel.Replace(item.Suffix, ""));
    // Where TMP starts the anchored cost: P% of the text area, back by W.
    private static float LabelStart(FixtureMenuItem item, float area)
    {
        Match label = AnchoredFuel.Match(Fuel(item));
        return area * float.Parse(label.Groups["p"].Value, CultureInfo.InvariantCulture) / 100f
            - float.Parse(label.Groups["w"].Value, CultureInfo.InvariantCulture);
    }
    private static void Width(float width) => Terminal.Current.screenText.textComponent.rectTransform.rect
        = new UnityEngine.Rect { width = width, xMin = -width / 2 };
    private static int Occurrences(string text, string value) => (text.Length - text.Replace(value, "").Length) / value.Length;

    private static SelectableLevel Catalogued(string planetName, MoonFuelPrice price)
    {
        var level = new SelectableLevel { levelID = MoonFuelCatalogue.Moons.Count, PlanetName = planetName };
        MoonFuelCatalogue.Moons.Add(new MoonFuelCatalogueEntry(planetName, price));
        return level;
    }
    private static MoonFuelCatalogueEntry Entry(SelectableLevel level) =>
        MoonFuelCatalogue.Moons.Single(e => e.LookupKey == MoonFuelConfigKeys.NormalizeLookup(level.PlanetName));
    private static FixtureMenuItem Item(object moon) => (FixtureMenuItem)_moon.GetField("MenuItem", Any | BindingFlags.Instance).GetValue(moon);
    private static object MakeMoon(SelectableLevel level, string name)
    {
        object moon = Activator.CreateInstance(_moon);
        _moon.GetField("Level", Any | BindingFlags.Instance).SetValue(moon, level);
        _moon.GetField("MenuItem", Any | BindingFlags.Instance).SetValue(moon, new FixtureMenuItem { BaseName = name, moonInfo = moon });
        return moon;
    }
    private static void Render(object moon) => _refresh?.Invoke(moon, null);

    // Emit only the reflected TerminalStuff 3.10.3 surface, AFTER the first Apply. The real
    // detours wrap a resetting AddToMenuName, as MoonsPlusCompatibilityRegression's fixture does.
    private static void BuildTerminalStuffFixture(bool rows, bool reels)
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
        MethodBuilder footer = moonsPlus.DefineMethod("GetMoonsFooter", MethodAttributes.Assembly | MethodAttributes.Static, typeof(string), Type.EmptyTypes);
        footer.SetImplementationFlags(MethodImplAttributes.NoInlining);
        ILGenerator footerIl = footer.GetILGenerator();
        footerIl.Emit(OpCodes.Ldstr, "\nCurrently Orbiting: Experimentation\n");
        footerIl.Emit(OpCodes.Ret);
        moonsPlus.CreateType().GetField("MoonsPlusMenu", Any | BindingFlags.Static).SetValue(null, FixtureOptions.Menu);

        TypeBuilder commands = module.DefineType("TerminalStuff.Configs.Commands", TypeAttributes.Public);
        DefineSetting(commands, "TerminalMoonsPlus", nameof(FixtureOptions.Enabled));
        commands.CreateType();
        TypeBuilder config = module.DefineType("TerminalStuff.Configs.MoonsPlusConfig", TypeAttributes.Public);
        if (reels) DefineSetting(config, "ShowVideoReels", nameof(FixtureOptions.Reels));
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
}

// OpenLib 0.4.3 BetterMenu<MoonMenuItem> members the two adapters read.
public class FixtureBetterMenu
{
    public List<FixtureMenuBase> DisplayMenuItemsOfType = new();
    public TerminalNode MenuNode = new();
    public int ActiveSelection { get; set; }
}
public class FixtureMenuBase
{
    public string Prefix { get; set; }
    public string Suffix { get; set; }
}
public class FixtureMenuItem : FixtureMenuBase
{
    public const string BasePrefix = "<color=#00FF00>$550 ";
    public string BaseName;
    public string BaseSuffix = " (Rainy)</color>";
    /// <summary>Models a renderer that keeps the previous suffix instead of rebuilding it.</summary>
    public bool KeepSuffix;
    public object moonInfo;
    public string Name { get; set; }
    // TerminalStuff 3.10.3 MoonInfo.AddToMenuName resets Prefix/Suffix, then rebuilds them.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Rebuild()
    {
        Name = BaseName;
        Prefix = BasePrefix;
        if (!KeepSuffix || Suffix == null) Suffix = BaseSuffix;
    }
}
