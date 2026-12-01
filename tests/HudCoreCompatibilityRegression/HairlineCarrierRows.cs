using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Hairline;

// #1523 (S3): Hairline's two hide-only surfaces through the real HairlineThemePackage wiring (its engine-free
// Gameplay partial over a complete catalog and contract-built prefabs): the compass and the utility slot hide
// their stock view only while the Clock and Vitals prefabs that carry them draw. Each slot stands in for its
// consumer's: ClockRenderer and CompassCoverage, NativePlayerHudController and HotbarRenderer. Every message
// starts with its row id (S3-Cn:) so a failure names its row.
internal static class HairlineCarrierRows
{
    internal static void Run(Action<bool, string> check)
    {
        CompassStaysStockWhileTheClockPrefabYields(check);
        UtilitySlotStaysStockWhileTheVitalsPrefabYields(check);
        CompassHandsTheStripBackOnceWhenItsClaimLetsGo(check);
        HUDManager.Instance = null;
    }

    private static void CompassStaysStockWhileTheClockPrefabYields(Action<bool, string> check)
    {
        var fixture = new CarrierFixture();
        HUDElement compass = fixture.Hud.Compass = Stock("Compass", 0.12f);
        HUDElement clock = fixture.Hud.Clock = Stock("Clock", 0.6f);
        CanvasGroup tape = compass.canvasGroup;
        var compassSlot = new HudSurfaceSlot(HudSurface.Compass);
        var clockSlot = new HudSurfaceSlot(HudSurface.Clock);

        // Status Text coverage Off, or LCBetterClock owning the clock: ClockRenderer never binds, CompassCoverage does.
        compassSlot.Bind(tape.transform);
        compassSlot.Refresh();
        check(compassSlot.IsThemed && HudHideOnlyRenderer.Yields(compassSlot.Attachment) && tape.alpha == 0.12f
            && compass.targetAlpha == 0.12f && !HudSuppressionRegistry.IsSuppressed(tape),
            "S3-C1: with no Clock prefab drawing, Hairline's compass claim must leave the stock compass visible and unclaimed.");

        // ClockRenderer engages: the Clock prefab attaches and hides the compass in that same call.
        clockSlot.Bind(clock.canvasGroup.transform);
        check(clockSlot.Attachment is IHudClockView && !HudHideOnlyRenderer.Yields(compassSlot.Attachment)
            && tape.alpha == 0f && compass.targetAlpha == 0f && HudSuppressionRegistry.IsSuppressed(tape),
            "S3-C1: the Clock prefab attaching must hide the stock compass in the same call, before the compass consumer's next Refresh.");

        // A scan ping raises the held compass target; then the clock disengages or yields.
        HudPrefabRendererRows.VanillaWritesTarget(compass, 0.8f);
        compassSlot.Refresh();
        bool held = tape.alpha == 0f && compass.targetAlpha == 0f;
        clockSlot.Unbind();
        check(held && HudHideOnlyRenderer.Yields(compassSlot.Attachment) && !HudSuppressionRegistry.IsSuppressed(tape)
            && tape.alpha == 0.12f && compass.targetAlpha == 0.8f,
            "S3-C1: the Clock prefab letting go must hand the stock compass back in the same call, with the latest vanilla target 0.8.");

        compassSlot.Refresh();
        check(!HudSuppressionRegistry.IsSuppressed(tape) && tape.alpha == 0.12f,
            "S3-C1: the compass consumer's next Refresh must leave the handed-back compass stock.");

        compassSlot.Unbind();
        check(HudSuppressionRegistry.SuppressedGroupCount == 0, "S3-C1: the row must leave no suppression behind.");
        HudThemePackages.Unregister(fixture.Package);
    }

    private static void UtilitySlotStaysStockWhileTheVitalsPrefabYields(Action<bool, string> check)
    {
        var fixture = new CarrierFixture();
        HUDElement vitals = fixture.Hud.PlayerInfo = Stock("PlayerInfo", 0.6f);
        // HotbarRenderer's runtime utility view: its own CanvasGroup, no vanilla HUDElement.
        var utility = new GameObject("UtilitySlot");
        CanvasGroup box = utility.AddComponent<CanvasGroup>();
        var utilitySlot = new HudSurfaceSlot(HudSurface.UtilitySlot);
        var vitalsSlot = new HudSurfaceSlot(HudSurface.Vitals);

        // EladsHUD or LethalHUD owns the vitals: NativePlayerHudController never binds, HotbarRenderer does.
        utilitySlot.Bind(utility.transform);
        utilitySlot.Refresh();
        check(utilitySlot.IsThemed && HudHideOnlyRenderer.Yields(utilitySlot.Attachment) && box.alpha == 1f
            && !HudSuppressionRegistry.IsSuppressed(box),
            "S3-C2: with no Vitals prefab drawing, Hairline's utility claim must leave the runtime TAB box visible and unclaimed.");

        vitalsSlot.Bind(vitals.canvasGroup.transform);
        check(vitalsSlot.Attachment is IHudVitalsView && !HudHideOnlyRenderer.Yields(utilitySlot.Attachment)
            && box.alpha == 0f && HudSuppressionRegistry.IsSuppressed(box),
            "S3-C2: the Vitals prefab attaching must hide the runtime utility view in the same call.");

        // The controller stands down for a third-party vitals HUD.
        vitalsSlot.Unbind();
        check(HudHideOnlyRenderer.Yields(utilitySlot.Attachment) && !HudSuppressionRegistry.IsSuppressed(box) && box.alpha == 1f,
            "S3-C2: the Vitals prefab yielding must hand the runtime utility view back in the same call.");

        // The prefab layer went down with a scene unload, so no dispose reached the claim.
        vitalsSlot.Bind(vitals.canvasGroup.transform);
        bool hidden = box.alpha == 0f;
        UnityEngine.Object.DestroyImmediate(fixture.Assets.Canvas.gameObject);
        utilitySlot.Refresh();
        check(hidden && HudHideOnlyRenderer.Yields(utilitySlot.Attachment) && !HudSuppressionRegistry.IsSuppressed(box)
            && box.alpha == 1f,
            "S3-C2: a Vitals instance destroyed with its canvas must let the utility consumer's next Refresh hand the view back.");

        vitalsSlot.Unbind();
        utilitySlot.Unbind();
        check(HudSuppressionRegistry.SuppressedGroupCount == 0, "S3-C2: the row must leave no suppression behind.");
        HudThemePackages.Unregister(fixture.Package);
    }

    // CompassCoverage needs Harmony, UnityEngine.UI and the recolour, so this pins the edge it hands the strip
    // back on (stock colours, then the current preset): HideOnlyReleaseEdge read after each compass Refresh.
    private static void CompassHandsTheStripBackOnceWhenItsClaimLetsGo(Action<bool, string> check)
    {
        var fixture = new CarrierFixture();
        HUDElement compass = fixture.Hud.Compass = Stock("Compass", 0.12f);
        HUDElement clock = fixture.Hud.Clock = Stock("Clock", 0.6f);
        Transform tape = compass.canvasGroup.transform;
        Transform dial = clock.canvasGroup.transform;
        var compassSlot = new HudSurfaceSlot(HudSurface.Compass);
        var clockSlot = new HudSurfaceSlot(HudSurface.Clock);
        var edge = new HideOnlyReleaseEdge();

        compassSlot.Bind(tape);
        bool unheld = !Evaluate(compassSlot, edge);
        clockSlot.Bind(dial);
        bool claimed = !Evaluate(compassSlot, edge);
        check(unheld && claimed,
            "S3-C3: binding with no Clock prefab drawing, then the Clock prefab claiming the compass, must not hand the strip back.");

        // Status Text coverage Off or LCBetterClock: the Clock prefab lets go while the compass stays covered.
        clockSlot.Unbind();
        bool released = Evaluate(compassSlot, edge);
        bool once = !Evaluate(compassSlot, edge);
        check(released && once,
            "S3-C3: the Clock prefab letting go must hand the strip back on the compass's next evaluation, exactly once.");

        // Compass coverage Off: Disengage unbinds and hands back itself, then resets the edge.
        clockSlot.Bind(dial);
        bool held = !Evaluate(compassSlot, edge);
        compassSlot.Unbind();
        edge.Reset();
        bool quiet = !Evaluate(compassSlot, edge);
        check(held && quiet, "S3-C3: after the consumer's own hand-back resets the edge, the next evaluation must not hand back again.");

        // The theme leaves Hairline for Vanilla while the claim hides the compass.
        compassSlot.Bind(tape);
        bool rebound = !Evaluate(compassSlot, edge) && HudHideOnlyRenderer.Hides(compassSlot.Attachment);
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        compassSlot.Sync();
        bool left = Evaluate(compassSlot, edge) && !compassSlot.IsThemed;
        check(rebound && left, "S3-C3: Hairline giving way to Vanilla while its claim hid the compass must hand the strip back once.");

        compassSlot.Unbind();
        clockSlot.Unbind();
        HudThemePackages.Unregister(fixture.Package);
        check(HudSuppressionRegistry.SuppressedGroupCount == 0, "S3-C3: the row must leave no suppression behind.");
    }

    // What CompassCoverage.Evaluate does after its policy writers: re-assert or hand back the claim, then read the edge.
    private static bool Evaluate(HudSurfaceSlot slot, HideOnlyReleaseEdge edge)
    {
        if (slot.Attachment is HudPrefabAttachment)
            slot.Refresh();
        return edge.Released(slot);
    }

    // A vanilla HUD element: its CanvasGroup at alpha and its target at the same value.
    private static HUDElement Stock(string name, float alpha)
    {
        CanvasGroup group = new GameObject(name).AddComponent<CanvasGroup>();
        group.alpha = alpha;
        return new HUDElement { canvasGroup = group, targetAlpha = alpha };
    }

    // The real package under Hairline over a complete catalog, with contract-built Vitals and Clock prefabs
    // and one prefab layer.
    private sealed class CarrierFixture
    {
        internal CarrierFixture()
        {
            HudThemeContractRows.Reset();
            UnityEngine.Object.EndFrame();
            UnityEngine.Object.Instantiated.Clear();
            Hud = new HUDManager();
            HUDManager.Instance = Hud;

            Assets = new CatalogThemePrefabAssets(HudThemeFallbackRows.LoadHairline(new List<string>(), null))
            {
                Canvas = new GameObject("PrefabLayer").transform
            };
            Assets.Source(HudPrefabContract.Vitals).Prefab = HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Vitals);
            Assets.Source(HudPrefabContract.Clock).Prefab = HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Clock);

            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            Package = new HairlineThemePackage(Assets);
            HudThemePackages.Register(Package);
        }

        internal HUDManager Hud { get; }
        internal CatalogThemePrefabAssets Assets { get; }
        internal HairlineThemePackage Package { get; }
    }
}
