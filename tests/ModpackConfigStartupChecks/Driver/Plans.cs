using System;
using System.Collections.Generic;

namespace ModpackConfigStartupDriver;

/// <summary>
/// One real startup call. A step marked engine-stop-allowed may end at a call into the Unity engine; a step marked
/// CSync-stop-allowed may end in CSync's registration of a synced config with the BepInEx plugin list.
/// </summary>
internal sealed class Step
{
    internal string Name { get; }
    internal bool EngineStopAllowed { get; }
    internal bool CSyncStopAllowed { get; }
    internal Action Run { get; }

    internal Step(string name, bool engineStopAllowed, Action run, bool csyncStopAllowed = false)
    {
        Name = name;
        EngineStopAllowed = engineStopAllowed;
        CSyncStopAllowed = csyncStopAllowed;
        Run = run;
    }
}

/// <summary>
/// The config startup each plugin runs in Awake, written as typed calls into its real code, in Awake order.
/// A plan resolves types by full or short name and must run on both the repo Debug DLL and the pinned DLL.
/// </summary>
internal static class Plans
{
    internal static readonly string[] Names =
        { "Contracted", "MonitorTakeover", "LethalCCTV", "Y4NGZShipSystems", "Y4NGZUI", "Y4NGZUpgrades" };

    internal static List<Step> For(string plugin, Launch l)
    {
        switch (plugin)
        {
            case "Contracted": return Contracted(l);
            case "MonitorTakeover": return MonitorTakeover(l);
            case "LethalCCTV": return LethalCCTV(l);
            case "Y4NGZShipSystems": return ShipSystems(l);
            case "Y4NGZUI": return Ui(l);
            case "Y4NGZUpgrades": return Upgrades(l);
            default: return null;
        }
    }

    private static List<Step> Contracted(Launch l) => new List<Step>
    {
        new Step("Y4NGZCompanyConfigMigration.MigrateConfigSafely", false,
            () => l.Call("Y4NGZCompanyConfigMigration", "MigrateConfigSafely", null, l.Config, l.Log)),
        // Every shipped row binds inside Initialize; the engine is first reached at the contract effect table's static constructor.
        new Step("ContractsBootstrap.Initialize", true,
            () => l.Call("ContractsBootstrap", "Initialize", null, l.Config, l.Log, null)),
    };

    private static List<Step> MonitorTakeover(Launch l) => new List<Step>
    {
        new Step("MonitorTakeoverConfigSchemaMigration.MigrateSafely", false,
            () => l.Call("MonitorTakeoverConfigSchemaMigration", "MigrateSafely", null, l.Config, l.Log)),
        new Step("QuotaProgressionRegistry.Initialize", true,
            () => l.Call("QuotaProgressionRegistry", "Initialize", null, l.Config, l.Log)),
    };

    private static List<Step> LethalCCTV(Launch l) => new List<Step>
    {
        new Step("CctvConfigSurfaceMigration.Migrate", false,
            () => l.Call("CctvConfigSurfaceMigration", "Migrate", null, l.Config, l.Log)),
        new Step("CctvModuleConfig.Bind", false,
            () => l.Call("CctvModuleConfig", "Bind", null, l.Config, l.Log)),
        new Step("new LethalCCTVConfig", true,
            () => l.New("LethalCCTVConfig", l.Config), csyncStopAllowed: true),
    };

    private static List<Step> ShipSystems(Launch l) => new List<Step>
    {
        new Step("ShipSystemsConfigPrune.PruneSafely", false,
            () => l.Call("ShipSystemsConfigPrune", "PruneSafely", null, l.Config)),
        new Step("ShipSystemsBootstrap.BindConfig", false,
            () => l.Call("ShipSystemsBootstrap", "BindConfig", null, l.Config)),
    };

    private static List<Step> Ui(Launch l)
    {
        var steps = new List<Step>
        {
            new Step("UiPlugin.MigrateLegacyUiThemeSection", false,
                () => l.Call("UiPlugin", "MigrateLegacyUiThemeSection", l.Plugin)),
        };
        foreach (string migration in new[] { "HudThemeConfigMigration", "StationHudConfigMigration", "UiConfigSectionMigration", "HudRetiredKeyMigration" })
            steps.Add(new Step(migration + ".MigrateSafely", false, () => l.Call(migration, "MigrateSafely", null, l.Config, l.Log)));
        // The binders of the shipped rows, in Awake order. Binding HUD Theme also publishes the theme state, which may reach the engine.
        foreach (string binder in new[]
                 {
                     "UiTheme", "ClockVisibilitySettings", "ControlTipsVisibility", "ReticleSettings",
                     "HudIdleFadeSettings", "VisorFogSettings", "HelmetSettings", "DangerHudSettings",
                 })
            steps.Add(new Step(binder + ".BindConfig", binder == "UiTheme", () => l.Call(binder, "BindConfig", null, l.Config)));
        return steps;
    }

    // Y4NGZUpgrades keeps its values in its own ConfigFile (Y4NGZUpgrades.cfg), opened by Y4NGZConfigFiles.Initialize.
    // The sequence skips the Unity host and the Late Game Upgrades bridge: the GUI binder runs on an uninitialized plugin object.
    private static List<Step> Upgrades(Launch l) => new List<Step>
    {
        new Step("Y4NGZConfigFiles.Initialize", false,
            () => l.Call("Y4NGZConfigFiles", "Initialize", null, l.Meta)),
        new Step("Gui.Plugin.ConfigScope = Y4NGZConfigFiles.PlayerMenu", false,
            () => l.SetStatic("Y4NGZUpgrades.Gui.Plugin", "ConfigScope", l.GetStatic("Y4NGZConfigFiles", "PlayerMenu"))),
        new Step("Gui.Plugin.ConfigSetup", false,
            () => l.Call("Y4NGZUpgrades.Gui.Plugin", "ConfigSetup", l.Uninitialized("Y4NGZUpgrades.Gui.Plugin"))),
        new Step("PerUpgradeConfig.Resolve lgu_jet_fuel", false, () => ResolvePrices(l, "lgu_jet_fuel")),
        new Step("PerUpgradeConfig.Resolve lgu_jetpack_thrusters", false, () => ResolvePrices(l, "lgu_jetpack_thrusters")),
        new Step("Y4NGZConfigFiles.MigrateXpSourceDefaults", false,
            () => l.Call("Y4NGZConfigFiles", "MigrateXpSourceDefaults", null)),
        new Step("Y4NGZConfigFiles.CompleteMigration", false,
            () => l.Call("Y4NGZConfigFiles", "CompleteMigration", null)),
    };

    private static void ResolvePrices(Launch l, string upgradeId)
    {
        object entry = l.Call("UpgradeCatalogTable", "Get", null, upgradeId);
        l.Call("PerUpgradeConfig", "Resolve", l.New("PerUpgradeConfig"), entry, false);
    }
}
