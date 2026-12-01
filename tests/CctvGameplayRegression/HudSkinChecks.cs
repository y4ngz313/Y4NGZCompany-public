using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCompany.Facility.Cameras;
using static Checks;

internal static class HudSkinChecks
{
    private const string StockReason = "CS1: Vanilla preserves the stock detection ramp, arc alpha, and green/red markers.";
    private const string IndependentReason = "V1-V1: the CCTV colours must not depend on the HUD theme or the colour preset, and reading them must not allocate.";
    private const string SlotReason = "V1-V2: a CctvAlert/CctvMarker slot must attach when a package supplies its renderer and dispose when the package goes.";

    internal static void Run()
    {
        StockColors();
        ColoursIgnoreTheHudTheme();
        SlotsFollowTheThemePackage();
    }

    private static void StockColors()
    {
        CctvHudSkinColors colors = CctvHudSkinPalette.Stock;
        foreach (float progress in new[] { 0f, 0.5f, 1f })
        {
            foreach (float alpha in new[] { 0f, 0.37f, 1f })
            {
                Color expected = CctvDetectionPalette.ForProgress(progress);
                expected.a = alpha;
                Check(colors.Arc(progress, alpha) == expected, StockReason);
            }
        }
        Check(colors.Marker(0) == new Color(0.10f, 1f, 0.35f, 1f)
            && colors.Marker(1) == new Color(1f, 0.12f, 0.12f, 1f), StockReason);
        Console.WriteLine("PASS CS1");
    }

    private static void ColoursIgnoreTheHudTheme()
    {
        ResetCore();
        UiThemeState.Publish(HudColorPreset.Default);
        CctvHudSkinColors before = CctvHudSkinState.Colors;

        var hairline = new StubPackage(HudTheme.Hairline);
        Check(HudThemePackages.Register(hairline), IndependentReason);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        Check(UiThemeState.CurrentHudTheme == HudTheme.Hairline, IndependentReason);

        CctvHudSkinColors under = CctvHudSkinState.Colors;
        Check(under.Marker(0) == before.Marker(0) && under.Marker(1) == before.Marker(1)
            && under.Marker(0) == new Color(0.10f, 1f, 0.35f, 1f)
            && under.Marker(1) == new Color(1f, 0.12f, 0.12f, 1f)
            && under.Marker(2) == under.Marker(0) && under.Marker(-1) == under.Marker(0)
            && under.Marker(int.MaxValue) == under.Marker(0), IndependentReason);
        foreach (float progress in new[] { 0f, 0.5f, 1f })
        {
            Color expected = CctvDetectionPalette.ForProgress(progress);
            expected.a = 0.6f;
            Check(under.Arc(progress, 0.6f) == expected, IndependentReason);
        }

        UiThemeState.Publish(HudColorPreset.Green);
        CctvHudSkinColors afterPreset = CctvHudSkinState.Colors;
        Check(afterPreset.Marker(0) == before.Marker(0) && afterPreset.Marker(1) == before.Marker(1)
            && afterPreset.Arc(0.5f, 0.6f) == under.Arc(0.5f, 0.6f), IndependentReason);

        long start = GC.GetAllocatedBytesForCurrentThread();
        int sink = 0;
        for (int i = 0; i < 100000; i++)
        {
            sink += CctvHudSkinState.Colors.Marker(i & 1) == under.Marker(0) ? 1 : 0;
        }
        Check(GC.GetAllocatedBytesForCurrentThread() - start == 0 && sink != int.MinValue, IndependentReason);

        ResetCore();
        Console.WriteLine("PASS V1-V1");
    }

    private static void SlotsFollowTheThemePackage()
    {
        ResetCore();
        var alert = new StubRenderer();
        var marker = new StubRenderer();
        var package = new StubPackage(HudTheme.Hairline)
            .WithRenderer(HudSurface.CctvAlert, alert)
            .WithRenderer(HudSurface.CctvMarker, marker);

        var alertRoot = new Transform();
        var markerRoot = new Transform();
        var alertSlot = new HudSurfaceSlot(HudSurface.CctvAlert);
        var markerSlot = new HudSurfaceSlot(HudSurface.CctvMarker);
        alertSlot.Bind(alertRoot);
        markerSlot.Bind(markerRoot);
        Check(!alertSlot.IsThemed && !markerSlot.IsThemed, SlotReason);

        Check(HudThemePackages.Register(package) && !alertSlot.IsThemed, SlotReason);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        Check(alertSlot.SyncIfChanged() && markerSlot.SyncIfChanged()
            && alertSlot.IsThemed && markerSlot.IsThemed
            && alert.Attachments.Count == 1 && ReferenceEquals(alert.Attachments[0].Root, alertRoot)
            && marker.Attachments.Count == 1 && ReferenceEquals(marker.Attachments[0].Root, markerRoot), SlotReason);

        Check(HudThemePackages.Unregister(package), SlotReason);
        Check(alertSlot.SyncIfChanged() && markerSlot.SyncIfChanged()
            && !alertSlot.IsThemed && !markerSlot.IsThemed
            && alert.Attachments[0].Disposals == 1 && marker.Attachments[0].Disposals == 1, SlotReason);

        ResetCore();
        Console.WriteLine("PASS V1-V2");
    }

    private static void ResetCore()
    {
        UiThemeState.ResetForTests();
        HudThemePackages.ResetForTests();
    }

    // A theme package with renderers only where a row sets them.
    private sealed class StubPackage : HudThemePackage
    {
        private readonly HudSurfaceRenderer[] _renderers = new HudSurfaceRenderer[HudSurfaces.Count];

        internal StubPackage(HudTheme theme) : base(theme, "Stub") { }

        public override bool IsAvailable => true;

        internal StubPackage WithRenderer(HudSurface surface, HudSurfaceRenderer renderer)
        {
            _renderers[(int)surface] = renderer;
            return this;
        }

        public override HudSurfaceRenderer GetRenderer(HudSurface surface) => _renderers[(int)surface];
    }

    private sealed class StubRenderer : HudSurfaceRenderer
    {
        internal readonly List<StubAttachment> Attachments = new List<StubAttachment>();

        public override HudSurfaceAttachment Attach(Transform root)
        {
            var attachment = new StubAttachment(root);
            Attachments.Add(attachment);
            return attachment;
        }
    }

    private sealed class StubAttachment : HudSurfaceAttachment
    {
        internal StubAttachment(Transform root) { Root = root; }

        internal Transform Root { get; }

        internal int Disposals { get; private set; }

        public override void Dispose() => Disposals++;
    }
}
