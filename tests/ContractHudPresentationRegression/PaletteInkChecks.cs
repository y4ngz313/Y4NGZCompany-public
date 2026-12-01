using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Experience.UITheme;

// Contracted's mod-built inks read the authored palette tables over Core's real theme state: the contract card
// (ContractHudInkPolicy) takes the effective preset's accent under the Vanilla HUD theme, so Colour preset Vanilla draws
// the stock stamina meter's orange, and Hairline keeps its clock ink; the report row (PerformanceReportInks) draws the
// stock report colour whenever the effective preset is Vanilla and reads each other preset's own table, with the Hairline
// prefab report keeping its white title and table-accent notes. ContractUiTheme and the report's cells stay game-only.
internal static class PaletteInkChecks
{
    // Vanilla's SprintMeter Image.color as the game serializes it, #FF7600.
    private static readonly Color Meter = new Color(1f, 0.46264225f, 0f, 1f);

    // A live clock tint a theme drew. Pure magenta at a stray alpha, so a row notices it leaking or keeping its alpha.
    private static readonly Color Clock = new Color(1f, 0f, 1f, 0.5f);

    private static readonly HudColorPreset[] Presets =
        { HudColorPreset.Default, HudColorPreset.Green, HudColorPreset.Blue, HudColorPreset.Signal, HudColorPreset.Mint };

    private static readonly UiPalette[] Tables =
        { UiPalette.Vanilla, UiPalette.Green, UiPalette.Blue, UiPalette.Signal, UiPalette.Mint };

    private static bool Same(Color a, Color b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

    private static string Hex(Color color) => ColorUtility.ToHtmlStringRGBA(color);

    internal static void Run(Action<bool, string> check)
    {
        HudThemePackages.ResetForTests();
        UiThemeState.ResetForTests();
        try
        {
            CardInk(check);
            ReportInks(check);
            StockReportInks(check);
        }
        finally
        {
            HudThemePackages.ResetForTests();
            UiThemeState.ResetForTests();
        }

        ThemeSwitchBackToVanillaRepaints(check);
    }

    private static void CardInk(Action<bool, string> check)
    {
        UiThemeState.Publish(HudColorPreset.Default);
        Color stock = ContractHudInkPolicy.Resolve(Clock);
        check(!ContractHudInkPolicy.KeepsThemeInk && Same(stock, UiPalette.Vanilla.Accent)
                && Same(ContractHudInkPolicy.Resolve(null), UiPalette.Vanilla.Accent) && Hex(stock) == Hex(Meter),
            $"#1523 S1 Vanilla HUD + Colour preset Vanilla: the card ink is the Vanilla table's accent, the stock SprintMeter #FF7600 (got #{Hex(stock)})");

        bool ownAccent = true;
        for (int i = 1; i < Presets.Length; i++)
        {
            UiThemeState.Publish(Presets[i]);
            ownAccent &= Same(ContractHudInkPolicy.Resolve(Clock), Tables[i].Accent) && !Same(Tables[i].Accent, UiPalette.Vanilla.Accent);
        }
        check(ownAccent, "#1523 S1 / #1882 Green, Blue, Signal and Mint give the card their own table's accent, never the clock");

        // A theme forces Core's effective preset to Default, so the requested Blue must not reach the card either.
        var package = new CardThemePackage(HudTheme.Hairline);
        HudThemePackages.Register(package);
        UiThemeState.Publish(HudColorPreset.Blue);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        Color themed = ContractHudInkPolicy.Resolve(Clock);
        Color accent = UiPalette.Vanilla.Accent;
        check(ContractHudInkPolicy.KeepsThemeInk
                && themed.r == Clock.r && themed.g == Clock.g && themed.b == Clock.b && themed.a == accent.a
                && Same(ContractHudInkPolicy.Resolve(null), accent),
            "#1523 S1 Hairline keeps its clock ink at the accent's alpha, and the accent without a clock");
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        HudThemePackages.Unregister(package);
    }

    private static void ReportInks(Action<bool, string> check)
    {
        for (int i = 1; i < Presets.Length; i++)
        {
            UiThemeState.Publish(Presets[i]);
            UiPalette table = Tables[i];
            check(Same(PerformanceReportInks.Accent, table.Accent) && Same(PerformanceReportInks.Dim, table.Dim)
                    && Same(PerformanceReportInks.Muted, table.Muted) && Same(PerformanceReportInks.Danger, table.Danger)
                    && Same(PerformanceReportInks.Panel, table.Panel) && Same(PerformanceReportInks.White, table.White),
                $"#1523 S1 the report row's Accent/Dim/Muted/Danger/Panel/White are the {Presets[i]} preset's own table");
            check(Same(PerformanceReportInks.Value(ReportValence.Lead), table.White)
                    && Same(PerformanceReportInks.Value(ReportValence.Benefit), table.Accent)
                    && Same(PerformanceReportInks.Value(ReportValence.Penalty), table.Danger)
                    && Same(PerformanceReportInks.Value(ReportValence.Neutral), table.Muted)
                    && Same(PerformanceReportInks.Value(ReportValence.Auto), table.Muted),
                $"#1523 S1 under the {Presets[i]} preset the lead value is white, benefit accent, penalty danger, the rest muted");
        }
    }

    private static bool IsStock(Color color) => Same(color, PerformanceReportInks.Stock);

    // Under the stock look every hue is the stock report colour but the white lead value and the danger penalty.
    private static bool StockInks() =>
        PerformanceReportInks.UsesStockInk && IsStock(PerformanceReportInks.Accent) && IsStock(PerformanceReportInks.Dim)
        && IsStock(PerformanceReportInks.Muted) && IsStock(PerformanceReportInks.Title(false))
        && IsStock(PerformanceReportInks.Note(false)) && IsStock(PerformanceReportInks.Value(ReportValence.Benefit))
        && IsStock(PerformanceReportInks.Value(ReportValence.Neutral)) && IsStock(PerformanceReportInks.Value(ReportValence.Auto));

    private static void StockReportInks(Action<bool, string> check)
    {
        check(Hex(PerformanceReportInks.Stock) == "FF3200FF",
            $"S6 the stock report colour is #FF3200 at full alpha (got #{Hex(PerformanceReportInks.Stock)})");

        UiPalette vanilla = UiPalette.Vanilla;
        UiThemeState.Publish(HudColorPreset.Default);
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        check(StockInks()
                && Same(PerformanceReportInks.Danger, vanilla.Danger) && Same(PerformanceReportInks.Panel, vanilla.Panel)
                && Same(PerformanceReportInks.White, vanilla.White)
                && Same(PerformanceReportInks.Value(ReportValence.Lead), vanilla.White)
                && Same(PerformanceReportInks.Value(ReportValence.Penalty), vanilla.Danger)
                && !Same(PerformanceReportInks.Value(ReportValence.Lead), vanilla.Muted)
                && !Same(PerformanceReportInks.Value(ReportValence.Benefit), vanilla.Muted)
                && !Same(PerformanceReportInks.Value(ReportValence.Penalty), vanilla.Muted)
                && !Same(PerformanceReportInks.Value(ReportValence.Neutral), vanilla.Muted)
                && !Same(PerformanceReportInks.Value(ReportValence.Auto), vanilla.Muted),
            "S6 under the Vanilla HUD theme with Colour preset Vanilla the report draws the stock colour: lead white, benefit, neutral and auto stock, penalty danger, never the table's gray");

        UiThemeState.ResetForTests();
        check(StockInks(), "S6 with no theme state published the report draws the stock colour");

        var package = new CardThemePackage(HudTheme.Hairline);
        HudThemePackages.Register(package);
        UiThemeState.Publish(HudColorPreset.Blue);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        check(Same(PerformanceReportInks.Title(prefab: true), vanilla.White)
                && Same(PerformanceReportInks.Note(prefab: true), vanilla.Accent) && Hex(PerformanceReportInks.Note(prefab: true)) == Hex(Meter),
            $"S6 the Hairline prefab report keeps the white title and the table's #FF7600 notes (title #{Hex(PerformanceReportInks.Title(prefab: true))}, notes #{Hex(PerformanceReportInks.Note(prefab: true))})");
        check(StockInks(), "S6 the legacy report under Hairline (a lobby of more than four) draws the stock colour");
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        HudThemePackages.Unregister(package);

        bool ownInks = true;
        for (int i = 1; i < Presets.Length; i++)
        {
            UiThemeState.Publish(Presets[i]);
            ownInks &= !PerformanceReportInks.UsesStockInk && Same(PerformanceReportInks.Title(false), Tables[i].White)
                && Same(PerformanceReportInks.Note(false), Tables[i].Accent);
        }
        check(ownInks, "S6 under Green, Blue, Signal and Mint the report title is white and the notes are the table's accent");
    }

    // A switch between Vanilla and a theme keeps Core's effective preset at Default, so it raises no ThemeChanged and the
    // preset repaint never runs. The card binding asks for the repaint once the old theme's belt and card attachments
    // have restored their stock (ContractHUDManager.RepaintCardInks), so the repaint is the last colour write; a
    // package change that keeps the drawn theme asks for nothing.
    private static void ThemeSwitchBackToVanillaRepaints(Action<bool, string> check)
    {
        HudThemePackages.ResetForTests();
        UiThemeState.ResetForTests();
        var order = new List<string>();
        var package = new CardThemePackage(HudTheme.Hairline)
            .With(HudSurface.ContractCard, new RecordingRenderer("hairline card", order))
            .With(HudSurface.EscalationBelt, new RecordingRenderer("hairline belt", order));
        HudThemePackages.Register(package);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        var binding = new ContractHudThemeBinding();
        binding.ThemeSwitched = () => order.Add("repaint");
        binding.Subscribe();
        binding.BindCard(new Transform());
        binding.BindBelt(new Transform());

        order.Clear();
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        string fromHairline = string.Join(", ", order);
        order.Clear();
        HudThemePackages.Unregister(package);
        HudThemePackages.Register(package);
        bool keptVanillaQuiet = order.Count == 0;
        binding.Unsubscribe();
        HudThemePackages.ResetForTests();
        UiThemeState.ResetForTests();

        check(fromHairline == "hairline belt dispose, hairline card dispose, repaint" && keptVanillaQuiet,
            "#1523 W7-F a HUD theme switch back to Vanilla repaints the card ink");
    }
}
