using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace ScanRendererRegression
{
    /// <summary>
    /// The scan under the Immersive frame. VS-O1, VS-Y1, VS-Y2 and VS-V1 run the real controller under an Immersive package
    /// that renders Scan while the row lets it, with the fake overlay handing its model to a model view as ScanOverlay hands
    /// it to the frame's attachment; the view feeds the real <see cref="VisorScanFeed"/> into the real
    /// <see cref="VisorScanModel"/> as the attachment's Present does, then places the labels and lays each drawn node's light
    /// (<see cref="VisorScanLights"/>) as its canvas callback does. VS-P1 and VS-P2 give the model its view through
    /// <see cref="VisorScanFeed.View"/> from a 16:9 and a 21:9 picture's corners in frame and screen px, as the attachment
    /// reads them, time the ring's reveal and pin each node's light box. Each failure message starts with its row id.
    /// </summary>
    internal static class VisorScanViewRows
    {
        internal static void Run()
        {
            Program.Row("VS-O1", OwnedScanConcealsEveryElementAndHandsBack);
            Program.Row("VS-Y1", ScanModsNeverReachTheFrame);
            Program.Row("VS-Y2", DisabledElementsFadeOut);
            Program.Row("VS-P1", () => RingReveal("VS-P1", 1920f, 1080f, 2560f / 0.9f, 1600f, 1280f, 720f, 0.9f));
            Program.Row("VS-P2", () => RingReveal("VS-P2", 2560f, 1080f, 1440f * 2560f / 1080f, 1440f, 1440f * 1280f / 1080f, 720f, 1f));
            Program.Row("VS-V1", PlacedAtTheDrawnPose);
        }

        private static void Check(bool condition, string message) => Program.That(condition, message);

        // The frame owns the scan: every pooled element and the total's branch are concealed while the model view draws the
        // shown nodes, and the refresh that stops the frame hands every root back in that call.
        private static void OwnedScanConcealsEveryElementAndHandsBack()
        {
            var package = new ImmersivePackage();
            HudThemePackages.Register(package);
            try
            {
                Scenario s = Scenario.Start(HudTheme.Immersive);
                HudFixture f = s.Fixture;
                var view = new FeedView(f.Elements.Length);
                s.Overlay.ModelView = view;
                s.Assign(0, Scenario.NewNode(2), "Gold bar", "Value: $48");
                s.Assign(1, Scenario.NewNode(1), "Thumper", "");
                Check(ReferenceEquals(HudThemePackages.Active, package) && s.Frame() == ScanSurfaceRole.Rendered,
                    "VS-O1: under Immersive with the frame's package rendering Scan, the surface must render.");

                bool concealed = ScanStockConcealer.Conceals(f.Hud) && !HudFixture.Rendered(f.Total.transform);
                foreach (Transform root in f.Roots)
                    concealed &= HudFixture.ComponentCount<ScanStockConcealer>(root) == 1;
                Check(concealed && !HudFixture.Rendered(f.Elements[0]) && !HudFixture.Rendered(f.Elements[1]),
                    "VS-O1: while the frame draws the scan, every pooled element and the total's branch must carry one concealer and the shown elements must not render.");
                Check(view.Fed == 2 && view.Scrap == 1 && view.Scan.Alpha(0) == 0f && view.Scan.Active,
                    $"VS-O1: the model view must take the two shown nodes, one of them scrap, starting from alpha 0 (fed {view.Fed}, scrap {view.Scrap}).");

                int hides = s.Overlay.HideCalls;
                int presents = s.Overlay.PresentCalls;
                package.Draws = false;
                HudThemePackages.RefreshRenderers();
                Check(!ScanStockConcealer.Conceals(f.Hud) && s.Overlay.HideCalls == hides + 1
                    && HudSurfaceOwnership.OwnerOf(HudSurface.Scan).Kind == HudSurfaceOwnerKind.Stock,
                    "VS-O1: the refresh that stops the frame must end the concealment and hide the overlay once, in that call.");

                UnityEngine.Object.FlushDestroyed();
                bool revealed = HudFixture.Rendered(f.Elements[0]) && HudFixture.Rendered(f.Elements[1]) && HudFixture.Rendered(f.Total.transform);
                foreach (Transform root in f.Roots)
                    revealed &= HudFixture.ComponentCount<ScanStockConcealer>(root) == 0 && HudFixture.ComponentCount<Canvas>(root) == 0;
                Check(revealed && s.Frame() == ScanSurfaceRole.Stock && s.Overlay.PresentCalls == presents,
                    "VS-O1: after the hand-back the stock elements and total render with no concealer or Canvas left, and the model view gets no further frame.");
            }
            finally
            {
                HudThemePackages.Unregister(package);
            }
        }

        // A loaded scan mod owns the scan under the frame: the surface yields and nothing reaches the overlay, so the frame's
        // scan attachment is never bound and no stock element is concealed.
        private static void ScanModsNeverReachTheFrame()
        {
            foreach (string scanMod in new[] { ScanKnownOwnerRegistration.BetterItemScanGuid, ScanKnownOwnerRegistration.ScanTweaksGuid })
            {
                var package = new ImmersivePackage();
                HudThemePackages.Register(package);
                try
                {
                    Scenario s = Scenario.Start(HudTheme.Immersive, 13, scanMod);
                    var view = new FeedView(13);
                    s.Overlay.ModelView = view;
                    s.Assign(0, Scenario.NewNode(2), "Gold bar", "Value: $48");
                    Check(s.Frame() == ScanSurfaceRole.Yielded && s.Overlay.AllCalls == 0 && view.Presented == 0
                        && !ScanStockConcealer.Conceals(s.Fixture.Hud) && HudFixture.Rendered(s.Fixture.Elements[0]),
                        $"VS-Y1: under Immersive with the frame's package rendering Scan, a loaded {scanMod} must leave the surface Yielded with no overlay call, no model-view frame and no concealment.");
                }
                finally
                {
                    HudThemePackages.Unregister(package);
                }
            }
        }

        // On frames where the game ran no UpdateScanNodes and disabled its elements, the feed gives every slot node 0, so
        // the model fades the shown nodes out over NodeFadeOut and nothing stays; each node's light is laid exactly while the
        // node draws, so the attachment lets each go on the frame its node ends.
        private static void DisabledElementsFadeOut()
        {
            const float frame = 1f / 60f;
            var package = new ImmersivePackage();
            HudThemePackages.Register(package);
            try
            {
                Scenario s = Scenario.Start(HudTheme.Immersive);
                var view = new FeedView(s.Fixture.Elements.Length);
                s.Overlay.ModelView = view;
                s.Assign(0, Scenario.NewNode(2), "Gold bar", "Value: $48");
                s.Assign(1, Scenario.NewNode(1), "Thumper", "");
                s.Assign(2, Scenario.NewNode(0), "Main entrance", "");
                view.Now = 0f;
                s.Frame();
                view.Now = 0.2f;
                s.Frame();
                Check(view.Fed == 3 && view.Scan.Alpha(0) == 1f && view.Scan.Alpha(1) == 1f && view.Scan.Alpha(2) == 1f,
                    $"VS-Y2: precondition: three shown nodes are fed and at full alpha (fed {view.Fed}).");

                bool litWhileDrawn = view.LitWhileDrawn();
                Check(litWhileDrawn, "VS-Y2: precondition: each of the three shown nodes has its light.");

                for (int i = 0; i < 3; i++)
                    s.Fixture.Elements[i].gameObject.SetActive(false);
                bool fedNothing = true;
                bool falling = true;
                bool lightsWhileDrawn = true;
                float last = 1f;
                float gone = -1f;
                for (int step = 1; step <= 60 && gone < 0f; step++)
                {
                    view.Now = 0.2f + step * frame;
                    s.Controller.LateTick();
                    UnityEngine.Object.FlushDestroyed();
                    fedNothing &= view.Fed == 0;
                    float alpha = Math.Max(view.Scan.Alpha(0), Math.Max(view.Scan.Alpha(1), view.Scan.Alpha(2)));
                    falling &= alpha <= last;
                    last = alpha;
                    lightsWhileDrawn &= view.LitWhileDrawn();
                    if (!view.Scan.Active)
                        gone = step * frame;
                }

                Check(fedNothing && falling, "VS-Y2: once vanilla disables its elements, every frame must feed no node and the shown nodes' alpha must only fall.");
                Check(gone > 0f && gone <= VisorScanTable.NodeFadeOut + 2f * frame && last == 0f,
                    $"VS-Y2: the nodes must be gone, alpha 0 and the model inactive, within NodeFadeOut ({VisorScanTable.NodeFadeOut} s) and a frame of the disable (gone after {gone:F3} s).");
                Check(lightsWhileDrawn, "VS-Y2: each node's light must be laid on every frame its node draws and on none after it ends.");

                view.Now += 0.5f;
                s.Controller.LateTick();
                Check(!view.Scan.Active && view.Scan.Alpha(0) == 0f && view.Scan.Alpha(1) == 0f && view.Scan.Alpha(2) == 0f,
                    "VS-Y2: nothing comes back on a later frame while the elements stay disabled.");
            }
            finally
            {
                HudThemePackages.Unregister(package);
            }
        }

        // A screenW x screenH px screen whose picture spans frameW x frameH frame px about (centreX, centreY): View gives the
        // model that centre, `gain` screen px of a 1440-high screen per frame px on both axes and the screen's aspect, and the
        // ring, 339 px out at the ping and at the screen's half diagonal after SweepSeconds, shows each node on the step after
        // its radius reaches the node: at 0.9 of the half diagonal (viewport 0.95, 0.95), of the half width (0.95, 0.5) and
        // of the half height (0.5, 0.95). The corners are what the attachment reads in px, so the canvas's 900 x 450 reference
        // does not enter.
        private static void RingReveal(string row, float screenW, float screenH, float frameW, float frameH, float centreX, float centreY, float gain)
        {
            float left = centreX - frameW / 2f;
            float right = centreX + frameW / 2f;
            float top = centreY - frameH / 2f;
            float bottom = centreY + frameH / 2f;
            Vector2[] frame = { new Vector2(left, bottom), new Vector2(left, top), new Vector2(right, top), new Vector2(right, bottom) };
            Vector2[] screen = { new Vector2(0f, 0f), new Vector2(0f, screenH), new Vector2(screenW, screenH), new Vector2(screenW, 0f) };
            float aspect = screenW / screenH;

            var scan = new VisorScanModel(3);
            bool viewed = VisorScanFeed.View(scan, frame, screen, out float x0, out float y0, out float gainX, out float gainY);
            Check(viewed && Near(x0, centreX, 0.01f) && Near(y0, centreY, 0.01f) && Near(gainX, gain, 1e-4f) && Near(gainY, gain, 1e-4f),
                $"{row}: View must give the picture's centre ({centreX:F2}, {centreY:F2}) and gain {gain} on both axes (got ({x0:F2}, {y0:F2}), {gainX:F4} x {gainY:F4}).");

            float[] u = { 0.95f, 0.95f, 0.5f };
            float[] v = { 0.95f, 0.5f, 0.95f };
            float half = VisorScanTable.ScreenHalfHeight;
            float diagonal = VisorScanTable.HalfDiagonal(aspect);
            float[] distance = { 0.9f * diagonal, 0.9f * half * aspect, 0.9f * half };
            for (int i = 0; i < 3; i++)
            {
                scan.Feed(i, i + 1, ScanLabelClass.Scrap, true);
                scan.Point(i, u[i], v[i], 5f, left + u[i] * frameW, top + (1f - v[i]) * frameH);
            }

            const float dt = 0.001f;
            float[] first = { -1f, -1f, -1f };
            scan.Ping(0f);
            for (int step = 0; step <= 700 && (first[0] < 0f || first[1] < 0f || first[2] < 0f); step++)
            {
                float now = step * dt;
                scan.Advance(now);
                for (int i = 0; i < 3; i++)
                {
                    if (first[i] < 0f && scan.Alpha(i) > 0f)
                        first[i] = now;
                }
            }

            for (int i = 0; i < 3; i++)
            {
                float reach = VisorScanTable.SweepSeconds * (distance[i] - VisorScanTable.SweepFromRadius) / (diagonal - VisorScanTable.SweepFromRadius);
                Check(first[i] >= 0f && Math.Abs(first[i] - (reach + dt)) <= dt + 1e-4f,
                    $"{row}: the node at viewport ({u[i]}, {v[i]}), {distance[i]:F1} screen px out, must show on the step after the ring reaches it at {reach:F3} s (first alpha at {first[i]:F3} s).");
            }

            // Once shown, each node's light lies over its ink box carried onto the glass plane (swayed 6 px right and 4 up),
            // grown by LightPad and LightSlack and snapped outward to LightSnap.
            const float at = 0.8f;
            scan.Advance(at);
            scan.Place(at);
            VisorPlaneMap toPlane = VisorPlaneMap.Fit(2560f, 1440f, 6f, -4f, 2566f, -4f, 2566f, 1436f, 6f, 1436f).Inverse();
            var lights = new VisorScanLights(3);
            for (int i = 0; i < 3; i++)
            {
                if (scan.InkBox(i, out float l, out float t, out float r, out float b))
                {
                    toPlane.MapBox(l, t, r, b, out l, out t, out r, out b);
                    lights.Want(i, l, t, r, b);
                }
            }

            const float grow = VisorScanTable.LightPad + VisorScanTable.LightSlack;
            const float snap = VisorScanTable.LightSnap;
            bool boxes = lights.Decide() == 3;
            for (int i = 0; i < 3; i++)
            {
                scan.InkBox(i, out float l, out float t, out float r, out float b);
                toPlane.MapBox(l, t, r, b, out l, out t, out r, out b);
                lights.Box(i, out float boxLeft, out float boxTop, out float boxRight, out float boxBottom);
                boxes &= Snapped(boxLeft, l - grow, -snap) && Snapped(boxTop, t - grow, -snap) && Snapped(boxRight, r + grow, snap) && Snapped(boxBottom, b + grow, snap);
            }

            Check(boxes,
                $"{row}: while the scan shows, each node's light must lie over its ink box on the glass plane grown by {grow} px each side and snapped outward to {snap} px.");

            Vector2[] flat = { new Vector2(left, bottom), new Vector2(left, top), new Vector2(left, top), new Vector2(left, bottom) };
            Check(!VisorScanFeed.View(scan, flat, screen, out _, out _, out _, out _),
                $"{row}: a picture with no width must give the model no view.");
        }

        // The attachment places the labels in its canvas callback, at the frame's final camera pose: a label Present's pose
        // would leave clear of the visor's ink but the final pose brings under it is clear of it on every frame it draws.
        private static void PlacedAtTheDrawnPose()
        {
            const float frame = 1f / 60f;
            var package = new ImmersivePackage();
            HudThemePackages.Register(package);
            try
            {
                Scenario s = Scenario.Start(HudTheme.Immersive);
                var view = new PoseView(s.Fixture.Elements.Length);
                s.Overlay.ModelView = view;
                s.Assign(0, Scenario.NewNode(0), "Main entrance", "");
                bool fed = true;
                bool clear = true;
                for (int step = 0; step < 6; step++)
                {
                    view.Now = step * frame;
                    s.Frame();
                    VisorScanModel scan = view.Scan;
                    fed &= view.Fed == 1 && Near(scan.X(0), PoseView.DrawnX, 1e-3f) && scan.Placed(0);
                    VisorScanTable.TextBox(scan.Side(0), 100f, false, scan.Step(0), out float left, out float top, out float right, out float bottom);
                    left += scan.X(0);
                    top += scan.Y(0);
                    right += scan.X(0);
                    bottom += scan.Y(0);
                    const float c = VisorScanTable.InkClear;
                    clear &= right + c <= PoseView.InkLeft || left - c >= PoseView.InkRight || bottom + c <= PoseView.InkTop || top - c >= PoseView.InkBottom;
                }

                Check(fed && clear,
                    $"VS-V1: placed at the frame's final pose, a label must keep InkClear from ink that pose brings it under on every frame, from the first (fed {fed}, clear {clear}, side {view.Scan.Side(0)}, step {view.Scan.Step(0)}).");
            }
            finally
            {
                HudThemePackages.Unregister(package);
            }
        }

        private static bool Near(float a, float b, float tolerance) => Math.Abs(a - b) <= tolerance;

        // A multiple of `step`'s size at `edge` or less than one step past it, in `step`'s direction.
        private static bool Snapped(float value, float edge, float step)
        {
            double cells = value / Math.Abs(step);
            double reach = (value - edge) / step;
            return Math.Abs(cells - Math.Round(cells)) < 1e-4 && reach >= 0.0 && reach < 1.0;
        }

        // Immersive's package as the frame's: available, rendering Scan while Draws is set.
        private sealed class ImmersivePackage : HudThemePackage
        {
            private readonly HudSurfaceRenderer _scan = new FrameScan();

            internal ImmersivePackage()
                : base(HudTheme.Immersive, "Immersive")
            {
            }

            internal bool Draws = true;

            public override bool IsAvailable => true;

            public override HudSurfaceRenderer GetRenderer(HudSurface surface) => Draws && surface == HudSurface.Scan ? _scan : null;
        }

        // The frame's scan renderer as Core sees it; the controller never reaches its attachment off engine.
        private sealed class FrameScan : HudSurfaceRenderer
        {
            public override HudSurfaceAttachment Attach(Transform root) => null;
        }

        // The frame attachment's feed with its Unity half left out: every fed slot stands in view at the screen centre, the
        // model moves on to the row's clock, and the canvas callback's half places the labels and lays the lights.
        private sealed class FeedView : IScanModelView
        {
            internal readonly VisorScanModel Scan;
            internal readonly VisorScanLights Lights;
            internal float Now;
            internal int Fed;
            internal int Scrap;
            internal int Presented;
            private VisorScanCount _count;

            internal FeedView(int slots)
            {
                Scan = new VisorScanModel(slots);
                Lights = new VisorScanLights(slots);
            }

            public void Present(ScanViewModel model)
            {
                Presented++;
                Fed = VisorScanFeed.Feed(model, Scan, ref _count, out Scrap);
                for (int i = 0; i < Scan.Count; i++)
                    Scan.Point(i, 0.5f, 0.5f, 5f, 0f, 0f);
                Scan.Advance(Now);
                if (!Scan.Active)
                {
                    Lights.Forget();
                    return;
                }

                Scan.Place(Now);
                for (int i = 0; i < Scan.Count; i++)
                {
                    if (!(Scan.InkBox(i, out float left, out float top, out float right, out float bottom) && Lights.Want(i, left, top, right, bottom)))
                        Lights.Drop(i);
                }

                Lights.Decide();
            }

            // Every slot has a light exactly while its node draws.
            internal bool LitWhileDrawn()
            {
                bool lit = true;
                for (int i = 0; i < Scan.Count; i++)
                    lit &= Lights.Lit(i) == Scan.Alpha(i) > 0f;
                return lit;
            }
        }

        // The attachment's two halves a camera turn apart: Present sees every fed slot at (1000, 500), the canvas callback
        // at the final pose sees it at (DrawnX, 500) with the visor's ink beside it and places the labels there.
        private sealed class PoseView : IScanModelView
        {
            internal const float DrawnX = 1060f;
            internal const float InkLeft = 1150f, InkTop = 470f, InkRight = 1250f, InkBottom = 530f;
            internal readonly VisorScanModel Scan;
            internal float Now;
            internal int Fed;
            private VisorScanCount _count;

            internal PoseView(int slots)
            {
                Scan = new VisorScanModel(slots);
            }

            public void Present(ScanViewModel model)
            {
                Fed = VisorScanFeed.Feed(model, Scan, ref _count, out _);
                for (int i = 0; i < Scan.Count; i++)
                {
                    Scan.Widths(i, 100f, 0f);
                    Scan.Point(i, 0.5f, 0.5f, 5f, 1000f, 500f);
                }

                Scan.Advance(Now);

                for (int i = 0; i < Scan.Count; i++)
                    Scan.Point(i, 0.5f, 0.5f, 5f, DrawnX, 500f);
                Scan.ClearInk();
                Scan.AddInk(InkLeft, InkTop, InkRight, InkBottom);
                Scan.Place(Now);
            }
        }
    }
}
