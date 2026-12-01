using System;
using System.Linq;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Immersive;

// Vanilla's battery readout as the frame hotbar claims it while it draws its bars (VisorBatteryStock over the real
// VisorStockLeaves and suppression registry): the lit icon and meter and the unlit gauge BatteriesOff under the corner go
// and come back together. The renderer's own condition (the bars drawing) and HUDManager are plugin-only. Every message
// starts with its row id (BS1:).
internal static class ImmersiveBatteryStockRows
{
    internal static void Run(Action<bool, string> check)
    {
        NodeListIsPinned(check);
        ClaimHidesAndHandsBackTheWholeReadout(check);
        ClaimWithoutTheGaugeStillHidesTheLitPair(check);
    }

    // Icon, meter, then the unlit gauge under the corner: dropping the gauge from the list or from Find leaves vanilla's
    // dim gauge on the glass.
    private static void NodeListIsPinned(Action<bool, string> check)
    {
        Transform corner = new GameObject("Corner").transform;
        Transform gauge = new GameObject(VisorBatteryStock.GaugePath).transform;
        gauge.SetParent(corner, false);
        Transform icon = new GameObject("Icon").transform;
        Transform meter = new GameObject("Meter").transform;

        bool names = VisorBatteryStock.Names.SequenceEqual(new[] { "BatteryIcon", "BatteryMeter", "BatteriesOff" });
        bool count = VisorBatteryStock.Count == 3 && VisorBatteryStock.Count == VisorBatteryStock.Names.Length;
        bool path = VisorBatteryStock.GaugePath == "BatteriesOff";
        bool finds = ReferenceEquals(VisorBatteryStock.Find(VisorBatteryStock.Icon, icon, meter, corner), icon)
            && ReferenceEquals(VisorBatteryStock.Find(VisorBatteryStock.Meter, icon, meter, corner), meter)
            && ReferenceEquals(VisorBatteryStock.Find(VisorBatteryStock.Gauge, icon, meter, corner), gauge)
            && VisorBatteryStock.Find(-1, icon, meter, corner) == null
            && VisorBatteryStock.Find(VisorBatteryStock.Count, icon, meter, corner) == null;
        check(names && count && path && finds,
            $"BS1: the battery readout's nodes must be exactly the icon, the meter and the unlit gauge BatteriesOff (three, named so), and Find must return the icon, the meter and the corner's BatteriesOff child for them and nothing out of range (names {names}, count {count}, path {path}, finds {finds}).");
    }

    // The three nodes sit under one claim: each is suppressed to alpha 0 while held, and the claim's end gives back the
    // state each had: no group left on the icon or meter, the gauge's own group at its own alpha, every node's active and
    // enabled state as written.
    private static void ClaimHidesAndHandsBackTheWholeReadout(Action<bool, string> check)
    {
        var stock = new Stock(withGauge: true);
        int baseline = HudSuppressionRegistry.SuppressedGroupCount;
        var claim = new VisorStockLeaves(stock.Root, VisorBatteryStock.Count, (root, i) => VisorBatteryStock.Find(i, stock.Icon, stock.Meter, stock.Corner));

        bool counted = HudSuppressionRegistry.SuppressedGroupCount == baseline + 3;
        bool hidden = HiddenAtZero(stock.Icon) && HiddenAtZero(stock.Meter) && HiddenAtZero(stock.Gauge);
        bool stateHeld = stock.StateAsWritten();

        claim.Dispose();
        bool back = HudSuppressionRegistry.SuppressedGroupCount == baseline
            && stock.Icon.GetComponent<CanvasGroup>() == null
            && stock.Meter.GetComponent<CanvasGroup>() == null
            && stock.Gauge.GetComponent<CanvasGroup>() == stock.GaugeGroup
            && !HudSuppressionRegistry.IsSuppressed(stock.GaugeGroup)
            && stock.GaugeGroup.alpha == Stock.GaugeAlpha;
        bool stateBack = stock.StateAsWritten();

        check(counted && hidden && stateHeld && back && stateBack,
            $"BS2: one claim over the battery readout must hide the lit icon, the lit meter and the unlit gauge together (three groups suppressed, each at alpha 0), then hand all three back: no group left on the icon or meter, the gauge's own group back at alpha {Stock.GaugeAlpha}, and every node's active and enabled state as written, while held and after (counted {counted}, hidden {hidden}, stateHeld {stateHeld}, back {back}, stateBack {stateBack}).");
    }

    // A corner without the gauge, or no corner: the lit pair is still hidden and handed back, with nothing thrown.
    private static void ClaimWithoutTheGaugeStillHidesTheLitPair(Action<bool, string> check)
    {
        var stock = new Stock(withGauge: false);
        int baseline = HudSuppressionRegistry.SuppressedGroupCount;
        bool threw = false;
        bool noGauge = false;
        bool noCorner = false;
        try
        {
            var claim = new VisorStockLeaves(stock.Root, VisorBatteryStock.Count, (root, i) => VisorBatteryStock.Find(i, stock.Icon, stock.Meter, stock.Corner));
            noGauge = HudSuppressionRegistry.SuppressedGroupCount == baseline + 2
                && HiddenAtZero(stock.Icon) && HiddenAtZero(stock.Meter) && stock.StateAsWritten();
            claim.Refresh();
            noGauge &= HudSuppressionRegistry.SuppressedGroupCount == baseline + 2;
            claim.Dispose();
            noGauge &= HudSuppressionRegistry.SuppressedGroupCount == baseline
                && stock.Icon.GetComponent<CanvasGroup>() == null
                && stock.Meter.GetComponent<CanvasGroup>() == null
                && stock.StateAsWritten();

            var cornerless = new VisorStockLeaves(stock.Root, VisorBatteryStock.Count, (root, i) => VisorBatteryStock.Find(i, stock.Icon, stock.Meter, null));
            noCorner = HudSuppressionRegistry.SuppressedGroupCount == baseline + 2
                && HiddenAtZero(stock.Icon) && HiddenAtZero(stock.Meter);
            cornerless.Dispose();
            noCorner &= HudSuppressionRegistry.SuppressedGroupCount == baseline
                && stock.Icon.GetComponent<CanvasGroup>() == null
                && stock.Meter.GetComponent<CanvasGroup>() == null
                && stock.StateAsWritten();
        }
        catch (Exception)
        {
            threw = true;
        }

        check(!threw && noGauge && noCorner,
            $"BS3: when the corner has no BatteriesOff, or there is no corner, the claim must still hide the lit icon and meter (two groups suppressed) without throwing, and hand both back with no group left and their state as written (threw {threw}, noGauge {noGauge}, noCorner {noCorner}).");
    }

    private static bool HiddenAtZero(Transform node)
    {
        CanvasGroup group = node.GetComponent<CanvasGroup>();
        return group != null && HudSuppressionRegistry.IsSuppressed(group) && group.alpha == 0f;
    }

    // Vanilla's readout shape: the corner holds the lit copy's parent (the icon and the meter, no groups of their own)
    // and, when withGauge, BatteriesOff, which carries its own CanvasGroup. The root is the HUD's, apart from every node.
    // The icon's graphic is on, the meter's off with its node inactive, as vanilla writes them with no battery held.
    private sealed class Stock
    {
        internal const float GaugeAlpha = 0.8f;

        private readonly UnityEngine.UI.Image _iconImage;
        private readonly UnityEngine.UI.Image _meterImage;

        internal Stock(bool withGauge)
        {
            Root = new GameObject("HUD").transform;
            Corner = new GameObject("TopLeftCorner").transform;
            Corner.SetParent(Root, false);
            Transform lit = new GameObject("Batteries").transform;
            lit.SetParent(Corner, false);
            Icon = new GameObject("BatteryIcon").transform;
            Icon.SetParent(lit, false);
            Meter = new GameObject("BatteryMeter").transform;
            Meter.SetParent(lit, false);
            _iconImage = Icon.gameObject.AddComponent<UnityEngine.UI.Image>();
            _meterImage = Meter.gameObject.AddComponent<UnityEngine.UI.Image>();
            _iconImage.enabled = true;
            _meterImage.enabled = false;
            Meter.gameObject.SetActive(false);

            if (!withGauge)
                return;

            Gauge = new GameObject(VisorBatteryStock.GaugePath).transform;
            Gauge.SetParent(Corner, false);
            GaugeGroup = Gauge.gameObject.AddComponent<CanvasGroup>();
            GaugeGroup.alpha = GaugeAlpha;
        }

        internal Transform Root { get; }

        internal Transform Corner { get; }

        internal Transform Icon { get; }

        internal Transform Meter { get; }

        internal Transform Gauge { get; }

        internal CanvasGroup GaugeGroup { get; }

        internal bool StateAsWritten() =>
            _iconImage.enabled && Icon.gameObject.activeSelf
            && !_meterImage.enabled && !Meter.gameObject.activeSelf
            && (Gauge == null || Gauge.gameObject.activeSelf);
    }
}
