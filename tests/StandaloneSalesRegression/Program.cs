using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Y4NGZCore;
using Y4NGZCore.Modules.Sales;
using Y4NGZCompany.ShipSystems.ShipTerminal;

// Real Core startup, registry, sales facade, provider, arithmetic and Harmony patches;
// only game/Unity/BepInEx surfaces are stubbed. No TerminalUpgrades assembly is loaded.
internal static class Program
{
    private static int _checks;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        var terminal = new Terminal(3, 2) { itemSalesPercentages = new[] { 100, 80, 70, 60, 50 } };
        Terminal.Current = terminal;
        // Installed FuelPumpRegistry's append-then-ensure call, with no provider.
        Array.Resize(ref terminal.buyableItemsList, 4);
        terminal.buyableItemsList[3] = new Item();
        Check(!SalesCapacity.EnsureCapacityForAppendedItem(3, 2), "Baseline has no provider.");
        bool reachedOrbit = false;
        try { terminal.SetItemSales(); reachedOrbit = true; }
        catch (IndexOutOfRangeException) { }
        Check(!reachedOrbit, "Baseline must reproduce the day-rollover abort.");
        Console.WriteLine("Reproduced: absent provider + shop append aborts sale-day rollover.");

        // Run the actual plugin entry point: catches an accidental missing startup call.
        typeof(CorePlugin).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(new CorePlugin(), null);
        Check(SalesCapacity.IsAvailable, "Core startup must register sales without TerminalUpgrades.");
        var method = typeof(Terminal).GetMethod(nameof(Terminal.SetItemSales));
        Check(Harmony.GetPatchInfo(method).Prefixes.Count(p => p.owner == CorePlugin.PluginGuid + ".sales") == 1,
            "Core must own exactly one real Harmony guard.");
        terminal.SetItemSales();
        Check(terminal.itemSalesPercentages.Length == 6, "Guard repairs the baseline short table.");

        // A fresh session; provider must resolve a replacement for a destroyed Unity object.
        Check(SalesCapacity.CurrentCapacity == 6, "Prime the provider's terminal cache.");
        terminal.Destroyed = true;
        terminal = new Terminal(3, 2) { itemSalesPercentages = new[] { 90, 80, 70, 60, 50 } };
        Terminal.Current = terminal;
        Array.Resize(ref terminal.buyableItemsList, 4);
        terminal.buyableItemsList[3] = new Item();
        Check(SalesCapacity.EnsureCapacityForAppendedItem(3, 2), "Pump append now resizes through Core.");
        Check(terminal.itemSalesPercentages.SequenceEqual(new[] { 90, 80, 70, 100, 60, 50 }),
            "Insertion must retain item and vehicle discounts.");
        terminal.SetItemSales();

        // Another feature appends a drill using the same published facade.
        Array.Resize(ref terminal.buyableItemsList, 5);
        terminal.buyableItemsList[4] = new Item();
        Check(SalesCapacity.EnsureCapacityForAppendedItem(4, 2), "Second item append is supported.");
        Check(SalesCapacity.CurrentCapacity == 7, "Every item and vehicle has a slot.");
        terminal.SetItemSales();

        // A third-party appender that never calls our service is covered at rollover.
        Array.Resize(ref terminal.buyableItemsList, 6);
        terminal.buyableItemsList[5] = new Item();
        terminal.SetItemSales();
        Check(terminal.itemSalesPercentages.Length == 8, "Rollover backstop covers uncooperative appenders.");
        TerminalSalesCapacity.Initialize();
        Check(Harmony.GetPatchInfo(method).Prefixes.Count(p => p.owner == CorePlugin.PluginGuid + ".sales") == 1,
            "Repeated initialization must not duplicate the patch.");
        terminal.Destroyed = true;
        Terminal.Current = null;
        Check(!SalesCapacity.EnsureCapacity(1, 0), "No terminal yet is safe.");
        Terminal.Current = new Terminal(1, 0);
        Check(SalesCapacity.EnsureCapacity(1, 0), "A later terminal is discovered.");
        Check(Terminal.Current.itemSalesPercentages.SequenceEqual(new[] { 100 }), "Null sales initialize at full price.");
        Terminal.Current.SetItemSales();
        Console.WriteLine($"PASS: {_checks} checks; patched rollover completes without TerminalUpgrades.");
    }
}

public sealed class Item { public int highestSalePercentage = 80; }
public sealed class Terminal : UnityEngine.Object
{
    public static Terminal Current;
    public Item[] buyableItemsList;
    public object[] buyableVehicles;
    public int[] itemSalesPercentages;
    public Terminal(int items, int vehicles)
    {
        buyableItemsList = Enumerable.Range(0, items).Select(_ => new Item()).ToArray();
        buyableVehicles = new object[vehicles];
    }

    // Vanilla v81 sales indexing, including its null/empty-only initialization and
    // sale-day RNG gate. Pick a deterministic seed that takes the sale branch.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void SetItemSales()
    {
        if (itemSalesPercentages == null || itemSalesPercentages.Length == 0)
            itemSalesPercentages = Enumerable.Repeat(100, buyableItemsList.Length + buyableVehicles.Length).ToArray();
        int seed = 0;
        while (new Random(seed + 90).Next(-10, 5) <= 0) seed++;
        var random = new Random(seed + 90);
        int sales = Math.Max(random.Next(-10, 5), 0);
        if (sales <= 0) return;
        var list = new List<int>();
        for (int i = 0; i < buyableItemsList.Length; i++)
        { list.Add(i); itemSalesPercentages[i] = 100; }
        for (int j = 0; j < buyableVehicles.Length; j++)
        { list.Add(j); itemSalesPercentages[j + buyableItemsList.Length] = 100; }
        for (int k = 0; k < sales && list.Count > 0; k++)
        {
            int index = random.Next(0, list.Count);
            int max = index < buyableItemsList.Length ? Math.Clamp(buyableItemsList[index].highestSalePercentage, 0, 90) : 80;
            int discount = 100 - random.Next(0, max);
            itemSalesPercentages[index] = (int)Math.Round(discount / 10f) * 10;
            list.RemoveAt(index);
        }
    }
}
