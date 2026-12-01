using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;
using Y4NGZUI.Themes.Immersive;
using Y4NGZUI.Themes.Shared;

// The Immersive frame's top-right group through the real ImmersiveThemePackage and ImmersiveSurfaceRegistry: while the
// frame draws and the bundle holds the contract card's parts, the control tips and the contract card resolve to the
// frame's renderers and the escalation belt stays Vanilla's, even with a frame renderer registered for it; once it stops
// all three are Vanilla's, and Hairline's package never hands out a frame renderer. Stand-in renderers attach nothing.
// The tips' hold on Hairline's Lines node runs through the real VisorTipLinesHold and suppression registry, and the
// contract card's stock claim through the real VisorStockLeaves over Hairline's card paths and the stock belt's leaves.
// Every message starts with its row id (IR-n:).
internal static class ImmersiveRightGroupRows
{
    private static readonly HudSurface[] RightGroup = { HudSurface.ContractCard, HudSurface.EscalationBelt, HudSurface.ControlTips };

    internal static void Run(Action<bool, string> check)
    {
        RightGroupFollowsTheFrame(check);
        TipLinesHoldComesBackAfterForceRestore(check);
        ContractStockComesBackOnDispose(check);
        HUDManager.Instance = null;
    }

    private static void RightGroupFollowsTheFrame(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        UnityEngine.Object.EndFrame();
        UnityEngine.Object.Instantiated.Clear();
        var hud = new HUDManager();
        HUDManager.Instance = hud;
        var assets = new CatalogThemePrefabAssets(HudThemeFallbackRows.LoadHairline(new List<string>(), null))
        {
            Canvas = new GameObject("PrefabLayer").transform
        };
        UiThemeState.PublishHudTheme(HudTheme.Immersive);

        bool draws = false;
        var card = new StandInCard(0);
        var belt = new StandInBelt();
        var tips = new StandInTips();
        var registry = new ImmersiveSurfaceRegistry(() => draws, new VisorFrameRenderer[] { card, belt, tips });
        var package = new ImmersiveThemePackage(new PartsPresent(assets), registry);
        HudThemePackages.Register(package);
        try
        {
            draws = true;
            HudThemePackages.RefreshRenderers();
            bool frame = ReferenceEquals(HudThemePackages.RendererFor(HudSurface.ControlTips), tips)
                && HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips).Kind == HudSurfaceOwnerKind.Y4ngzUi
                && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.ContractCard), card)
                && HudSurfaceOwnership.OwnerOf(HudSurface.ContractCard).Kind == HudSurfaceOwnerKind.Y4ngzUi
                && ReferenceEquals(registry.For(HudSurface.EscalationBelt), belt)
                && HudThemePackages.RendererFor(HudSurface.EscalationBelt) == null
                && HudSurfaceOwnership.OwnerOf(HudSurface.EscalationBelt).Kind == HudSurfaceOwnerKind.Stock;
            check(frame,
                "IR-1: while the frame draws with the contract card's parts present, the control tips and the contract card must resolve to the frame's renderers, owned by Y4NGZUI, and the escalation belt stay Vanilla's (no renderer, Stock) though the registry holds a renderer for it.");

            draws = false;
            HudThemePackages.RefreshRenderers();
            bool back = true;
            foreach (HudSurface surface in RightGroup)
                back &= HudThemePackages.RendererFor(surface) == null && HudSurfaceOwnership.OwnerOf(surface).Kind == HudSurfaceOwnerKind.Stock;
            check(back, "IR-1: once the frame stops drawing, the right group must be Vanilla's: no renderer, Stock.");
        }
        finally
        {
            HudThemePackages.Unregister(package);
        }

        var hairline = new HairlineThemePackage(assets);
        bool none = true;
        foreach (HudSurface surface in RightGroup)
            none &= !(hairline.GetRenderer(surface) is VisorFrameRenderer);
        check(none, "IR-2: Hairline's package must never hand out a frame renderer for the right group.");
    }

    // The landing failsafe (ForceRestoreAll) drops every hold but the prefab theme's, the tips' Lines hold included; the
    // next frame's keep takes it again, and a keep while it stands writes nothing.
    private static void TipLinesHoldComesBackAfterForceRestore(Action<bool, string> check)
    {
        CanvasGroup lines = new GameObject("Lines").AddComponent<CanvasGroup>();
        bool took = VisorTipLinesHold.Keep(lines) && lines.alpha == 0f;
        HudSuppressionRegistry.ForceRestoreAll("IR-3");
        bool dropped = !HudSuppressionRegistry.IsHeldBy(lines, VisorTipLinesHold.Holder) && lines.alpha == 1f;
        bool back = VisorTipLinesHold.Keep(lines) && HudSuppressionRegistry.IsHeldBy(lines, VisorTipLinesHold.Holder)
            && lines.alpha == 0f;
        int writes = lines.AlphaWrites;
        bool quiet = !VisorTipLinesHold.Keep(lines) && lines.AlphaWrites == writes && HudSuppressionRegistry.HolderCount(lines) == 1
            && !VisorTipLinesHold.Keep(null);
        HudSuppressionRegistry.Release(lines, VisorTipLinesHold.Holder);
        check(took && dropped && back && quiet && lines.alpha == 1f,
            "IR-3: after the landing's ForceRestoreAll drops the tips' hold on Hairline's Lines node, the next frame's keep must take it again (alpha 0), and a keep while it stands must write nothing.");
    }

    // The frame contract card's stock claim, as its attachment takes it: the card children the frame redraws and the stock
    // belt's leaves (the frame prints the belt's text) are hidden through their groups (one added where there is none) while
    // the card root, its mode fade, the belt root's and ticker viewport's groups and Contracted's own row group stay as they
    // are; Dispose, which the style row, the master toggle, a missing part and a theme switch reach through the attachment,
    // hands each child back as found, and a Refresh after it writes nothing.
    private static void ContractStockComesBackOnDispose(Action<bool, string> check)
    {
        Transform card = new GameObject(HairlineContractLook.CardRoot).transform;
        CanvasGroup mode = card.gameObject.AddComponent<CanvasGroup>();
        mode.alpha = 0.6f;
        CanvasGroup title = Child(card, HairlineContractLook.TitleText).gameObject.AddComponent<CanvasGroup>();
        title.alpha = 0.9f;
        Child(card, HairlineContractLook.ObjectiveText);
        Child(card, HairlineContractLook.ContractIcon);
        Child(card, HairlineContractLook.BorderFrame);
        Transform beltRoot = Child(card, HairlineContractLook.AlertBelt);
        CanvasGroup belt = beltRoot.gameObject.AddComponent<CanvasGroup>();
        foreach (string leaf in new[]
                 {
                     HairlineContractLook.BeltBacking, HairlineContractLook.BeltLeft, HairlineContractLook.BeltTop,
                     HairlineContractLook.BeltRight, HairlineContractLook.BeltBottom, HairlineContractLook.WarningMarker,
                 })
            Child(beltRoot, leaf);
        Transform viewport = Child(beltRoot, HairlineContractLook.TickerViewport);
        CanvasGroup ticker = viewport.gameObject.AddComponent<CanvasGroup>();
        Child(viewport, HairlineContractLook.BeltLabel);
        Transform battery = Child(card, HairlineContractLook.BatteryFailureRow);
        CanvasGroup row = battery.gameObject.AddComponent<CanvasGroup>();
        Child(battery, HairlineContractLook.BatteryFailureObjective);
        Child(battery, HairlineContractLook.ObjectiveDivider);
        Transform side = Child(card, HairlineContractLook.SideObjectiveSection);
        Child(side, HairlineContractLook.SideObjectiveText);
        Child(side, HairlineContractLook.SideObjectiveDivider);
        Transform crashed = Child(card, HairlineContractLook.CrashedShipSection);
        Child(crashed, HairlineContractLook.CrashedShipText);
        Child(crashed, HairlineContractLook.CrashedShipDivider);

        string[] paths = HairlineContractLook.StockVisualAndBeltPaths;
        int held = HudSuppressionRegistry.SuppressedGroupCount;
        var claim = new VisorStockLeaves(card, paths);
        bool hidden = paths.Length == HairlineContractLook.StockVisualPaths.Length + 7
            && HudSuppressionRegistry.SuppressedGroupCount == held + paths.Length;
        foreach (string path in paths)
        {
            CanvasGroup group = card.Find(path).GetComponent<CanvasGroup>();
            hidden &= (object)group != null && group.alpha == 0f && HudSuppressionRegistry.IsSuppressed(group);
        }
        check(hidden && Untouched(mode, 0.6f) && Untouched(belt, 1f) && Untouched(ticker, 1f) && Untouched(row, 1f),
            "IR-4: the contract card's stock claim must hide every child the frame redraws (title, objective, icon, border, the battery, optional and crashed-ship texts and dividers) and the stock belt's backing, four rules, warning marker and label, and leave the card root's mode fade, the belt root's and its ticker viewport's groups and the battery row's own group alone.");

        claim.Dispose();
        claim.Refresh();
        bool back = HudSuppressionRegistry.SuppressedGroupCount == held && ReferenceEquals(card.Find(HairlineContractLook.TitleText).GetComponent<CanvasGroup>(), title)
            && title.alpha == 0.9f;
        foreach (string path in paths)
        {
            if (path != HairlineContractLook.TitleText)
                back &= (object)card.Find(path).GetComponent<CanvasGroup>() == null;
        }
        check(back && Untouched(mode, 0.6f) && Untouched(belt, 1f) && Untouched(ticker, 1f) && Untouched(row, 1f),
            "IR-4: disposing the contract card's stock claim must hand every child and belt leaf back as found (the title's own group at 0.9, every added group removed, nothing held), leave the belt root's and ticker viewport's groups alone, and a Refresh after it must write nothing.");
    }

    private static Transform Child(Transform parent, string name)
    {
        Transform child = new GameObject(name).transform;
        child.SetParent(parent, false);
        return child;
    }

    private static bool Untouched(CanvasGroup group, float alpha) => group.alpha == alpha && !HudSuppressionRegistry.IsSuppressed(group);

    // A frame renderer that attaches nothing and never reports a live attachment.
    private abstract class StandInRightRenderer : VisorFrameRenderer
    {
        internal override bool HasLiveAttachment => false;

        public override HudSurfaceAttachment Attach(Transform root) => null;
    }

    // The scan skips it, having no parameterless constructor; ImmersiveFrameSwitchRows holds the scanned contract card stand-in.
    [ImmersiveSurface(HudSurface.ContractCard)]
    private sealed class StandInCard : StandInRightRenderer
    {
        internal StandInCard(int unused)
        {
        }
    }

    [ImmersiveSurface(HudSurface.EscalationBelt)]
    private sealed class StandInBelt : StandInRightRenderer
    {
    }

    [ImmersiveSurface(HudSurface.ControlTips)]
    private sealed class StandInTips : StandInRightRenderer
    {
    }

    // The catalog's assets with every mesh part present.
    private sealed class PartsPresent : IThemePrefabAssets
    {
        private readonly IThemePrefabAssets _inner;

        internal PartsPresent(IThemePrefabAssets inner)
        {
            _inner = inner;
        }

        public bool IsThemePrefabComplete(HudTheme theme, IReadOnlyList<string> keys) => _inner.IsThemePrefabComplete(theme, keys);

        public bool HasMeshes(HudTheme theme, IReadOnlyList<string> names) => true;

        public IHudPrefabSource PrefabSource(HudTheme theme, string key) => _inner.PrefabSource(theme, key);

        public Transform PrefabParent(HudSurface surface) => _inner.PrefabParent(surface);
    }
}
