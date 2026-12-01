using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace ScanRendererRegression
{
    /// <summary>
    /// Who touches what when the Immersive frame, or a scan mod, owns the scan. Every row runs the real controller under an
    /// Immersive package that renders Scan, with an overlay that hands the mirrored model to the real
    /// <see cref="VisorScanFeed"/> and <see cref="VisorScanModel"/> as the frame's scan attachment does and starts the
    /// model's ring on the wave as its <c>Play(ScanWave)</c> does. VS-O2: survey marks other features put under
    /// <c>ObjectScanner</c> stay stock (never concealed) and never reach the visor's scan (never a slot, never fed).
    /// VS-O3: a ping LethalCCTV's prefix skipped feeds the visor's scan no node and starts no ring, and no marker stays from
    /// before. VS-O4 and VS-O5: with a scan mod owning Scan from the start or from mid-scan, the visor's scan draws
    /// nothing, starts no ring and conceals nothing, and the switch hands every stock object back without a preset tint.
    /// Each failure message starts with its row id.
    /// </summary>
    internal static class VisorScanOwnerRows
    {
        // v81 PingScan_performed: an idle timer sits at or below -1 and an accepted ping sets it to 0.3.
        private const float IdlePing = -1.2f;
        private const float AcceptedPing = 0.3f;
        private const float Frame = 1f / 60f;

        internal static void Run()
        {
            Program.Row("VS-O2", SurveyMarksStayStock);
            Program.Row("VS-O3", SkippedPingFeedsNothing);
            Program.Row("VS-O4", ScanModOwnerFromTheStart);
            Program.Row("VS-O5", ScanModTakesOverMidScan);
        }

        private static void Check(bool condition, string message) => Program.That(condition, message);

        // Survey marks are children of ObjectScanner that Contracted instantiates from scanElements[0]; others put a mark of
        // their own there. The row observes, with the frame drawing two nodes: ObjectScanner itself and a plain mark carry no
        // concealer and no Canvas and render; a copy of a concealed element strips the copied Canvas and concealer and renders
        // once the frame's destroys flush, while the original stays concealed; and the visor's scan is fed exactly the two
        // assigned pool slots (no mark is a slot, so no marker is ever drawn on one).
        private static void SurveyMarksStayStock()
        {
            using (var r = new VisorRun())
            {
                HudFixture f = r.Fixture;
                var plainMark = new RectTransform { parent = f.Scanner };
                HudFixture.AddGroup(plainMark, 0.68f);

                r.Assign(0, Scenario.NewNode(2), "Gold bar", "Value: $48");
                r.Assign(1, Scenario.NewNode(1), "Thumper", "");
                bool owned = r.Step(0f) == ScanSurfaceRole.Rendered;
                r.Step(0.2f);
                Check(owned && ScanStockConcealer.Conceals(f.Hud) && !HudFixture.Rendered(f.Elements[0]) && !HudFixture.Rendered(f.Elements[1])
                    && r.Overlay.Fed == 2 && r.Overlay.Scrap == 1,
                    $"VS-O2: precondition: the frame must own the scan, conceal the pooled elements and draw the two assigned nodes (fed {r.Overlay.Fed}).");

                var copies = new RectTransform[2];
                for (int c = 0; c < copies.Length; c++)
                {
                    // Instantiate copies the disabled Canvas and the concealer component, not the concealer's private state.
                    RectTransform copy = copies[c] = new RectTransform { parent = f.Scanner };
                    copy.gameObject.AddComponent<Canvas>().enabled = false;
                    copy.gameObject.AddComponent<ScanStockConcealer>();
                    r.Step(0.3f + c * 0.1f);
                }

                bool copiesStock = true;
                foreach (RectTransform copy in copies)
                    copiesStock &= HudFixture.Rendered(copy) && HudFixture.ComponentCount<ScanStockConcealer>(copy) == 0 && HudFixture.ComponentCount<Canvas>(copy) == 0;
                Check(copiesStock, "VS-O2: a survey copy of a concealed element must strip its copied Canvas and concealer and render once the frame's destroys flush.");

                Check(HudFixture.Rendered(plainMark) && HudFixture.ComponentCount<ScanStockConcealer>(plainMark) == 0 && HudFixture.ComponentCount<Canvas>(plainMark) == 0,
                    "VS-O2: a plain mark under ObjectScanner must render with no concealer and no Canvas while the frame owns the scan.");
                Check(HudFixture.ComponentCount<ScanStockConcealer>(f.Scanner) == 0 && HudFixture.ComponentCount<Canvas>(f.Scanner) == 0,
                    "VS-O2: ObjectScanner itself must never be concealed: the concealment is per pooled element, or every survey mark would vanish with it.");
                Check(ScanStockConcealer.Conceals(f.Hud) && !HudFixture.Rendered(f.Elements[0]) && !HudFixture.Rendered(f.Elements[1])
                    && HudFixture.ComponentCount<ScanStockConcealer>(f.Elements[0]) == 1,
                    "VS-O2: stripping the survey copies must leave the pooled originals concealed.");
                Check(r.Overlay.Fed == 2 && r.Overlay.Scan.Count == f.Elements.Length && r.Overlay.Model.SlotCount == f.Elements.Length,
                    $"VS-O2: the visor's scan must hold exactly the pooled elements as slots and be fed only the two assigned nodes, never a mark (fed {r.Overlay.Fed}).");
            }
        }

        // A ping vanilla accepts raises the timer and starts the ring; with LethalCCTV's camera view focused its prefix skips
        // the original, the timer stays, and vanilla assigns no node. The skipped ping must start no ring in the visor's
        // scan, feed it no node, and leave no marker from before: the earlier nodes fade out within NodeFadeOut and the
        // model is inactive from then on. The same frames after an accepted ping keep the ring (and the model) up, so
        // the row cannot pass on a model that never draws a ring.
        private static void SkippedPingFeedsNothing()
        {
            using (var r = new VisorRun())
            {
                HudFixture f = r.Fixture;
                r.Assign(0, Scenario.NewNode(2), "Gold bar", "Value: $48");
                r.Assign(1, Scenario.NewNode(1), "Thumper", "");
                r.Step(0f);
                r.Step(0.2f);
                Check(r.Overlay.Fed == 2 && r.Overlay.Scan.Alpha(0) == 1f && r.Overlay.Scan.Alpha(1) == 1f && !r.Overlay.Scan.RingShown(0.2f),
                    $"VS-O3: precondition: two shown nodes at full alpha, no ring (fed {r.Overlay.Fed}).");

                // The game's ping window is over: it freed the elements. Then a ping with LethalCCTV's view focused.
                const float t = 0.2f;
                r.Stage.Free(0);
                r.Stage.Free(1);
                r.Controller.OnScanPinged(f.Hud, IdlePing, IdlePing);
                r.Controller.OnScanPinged(f.Hud, null, IdlePing);
                Check(r.Overlay.Waves == 0, $"VS-O3: a ping the original never ran must play no wave (waves {r.Overlay.Waves}).");

                bool fedNothing = true;
                bool ringNever = true;
                bool falling = true;
                bool stayedGone = true;
                float last = 1f;
                float gone = -1f;
                for (int step = 1; step <= 75; step++)
                {
                    float now = t + step * Frame;
                    r.Step(now);
                    fedNothing &= r.Overlay.Fed == 0;
                    ringNever &= !r.Overlay.Scan.RingShown(now);
                    float alpha = Math.Max(r.Overlay.Scan.Alpha(0), r.Overlay.Scan.Alpha(1));
                    falling &= alpha <= last;
                    last = alpha;
                    if (gone < 0f && !r.Overlay.Scan.Active)
                        gone = step * Frame;
                    else if (gone >= 0f)
                        stayedGone &= !r.Overlay.Scan.Active && alpha == 0f;
                }

                Check(fedNothing && ringNever, "VS-O3: after a skipped ping every frame must feed the visor's scan no node and show no ring.");
                Check(falling && gone > 0f && gone <= VisorScanTable.NodeFadeOut + 2f * Frame && last == 0f,
                    $"VS-O3: the markers from before must fall to alpha 0 within NodeFadeOut ({VisorScanTable.NodeFadeOut} s) and a frame, and the model must go inactive (gone after {gone:F3} s).");
                Check(stayedGone, "VS-O3: once the markers are gone nothing may come back, with the model staying inactive well past the ring's length.");
            }

            using (var r = new VisorRun())
            {
                HudFixture f = r.Fixture;
                r.Assign(0, Scenario.NewNode(2), "Gold bar", "Value: $48");
                r.Step(0f);
                r.Step(0.2f);
                const float t = 0.2f;
                r.Stage.Free(0);
                r.Controller.OnScanPinged(f.Hud, IdlePing, AcceptedPing);
                bool ringUp = true;
                for (int step = 1; step <= 24; step++)
                {
                    r.Step(t + step * Frame);
                    ringUp &= r.Overlay.Scan.RingShown(t + step * Frame) && r.Overlay.Scan.Active;
                }

                Check(r.Overlay.Waves == 1 && ringUp && r.Overlay.Fed == 0 && r.Overlay.Scan.Alpha(0) == 0f,
                    $"VS-O3: control: an accepted ping with the same nodes gone must start the ring and keep the model active for it (waves {r.Overlay.Waves}).");
            }
        }

        // A loaded scan mod (each registered GUID) owns Scan from the first frame: the surface yields, so the visor's scan is
        // never shown, presented or pinged, no root is concealed (every pooled element, the total's branch and ObjectScanner
        // render with no concealer and no Canvas), and no preset tint is requested.
        private static void ScanModOwnerFromTheStart()
        {
            foreach (string scanMod in new[] { ScanKnownOwnerRegistration.BetterItemScanGuid, ScanKnownOwnerRegistration.ScanTweaksGuid })
            {
                using (var r = new VisorRun(scanMod))
                {
                    HudFixture f = r.Fixture;
                    r.Assign(0, Scenario.NewNode(2), "Gold bar", "Value: $48");
                    r.Assign(1, Scenario.NewNode(1), "Thumper", "");
                    ScanSurfaceRole role = r.Step(0f);
                    r.Controller.OnScanPinged(f.Hud, IdlePing, AcceptedPing);
                    r.Step(0.2f);
                    r.Step(0.4f);

                    Check(role == ScanSurfaceRole.Yielded && r.Overlay.Shows == 0 && r.Overlay.Presented == 0 && r.Overlay.Hides == 0 && r.Overlay.Waves == 0,
                        $"VS-O4: with {scanMod} owning Scan the visor's scan must get no show, no frame, no hide and no wave (shows {r.Overlay.Shows}, frames {r.Overlay.Presented}, waves {r.Overlay.Waves}).");
                    Check(r.Overlay.Fed == 0 && !r.Overlay.Scan.Active && !r.Overlay.Scan.RingShown(0.4f) && r.Overlay.Scan.Alpha(0) == 0f && r.Overlay.Scan.Alpha(1) == 0f,
                        $"VS-O4: with {scanMod} owning Scan the visor's scan must be fed no node, show no marker and run no ring.");
                    Check(Unconcealed(f) && HudFixture.Rendered(f.Elements[0]) && HudFixture.Rendered(f.Elements[1]) && HudFixture.Rendered(f.Total.transform)
                        && !ScanStockConcealer.Conceals(f.Hud) && r.TintRequests == 0,
                        $"VS-O4: with {scanMod} owning Scan no pooled element, the total's branch or ObjectScanner may carry a concealer or a Canvas, the assigned elements and the total must render and no preset tint may be requested.");
                }
            }
        }

        // A scan mod loading while the frame draws the scan: in the call that re-resolves ownership the visor's scan is hidden
        // once and every concealment ends with no preset tint (the mod writes those texts), after the flush every root renders
        // with no concealer or Canvas, and later frames and pings reach the visor's scan not at all.
        private static void ScanModTakesOverMidScan()
        {
            using (var r = new VisorRun())
            {
                HudFixture f = r.Fixture;
                r.Assign(0, Scenario.NewNode(2), "Gold bar", "Value: $48");
                r.Assign(1, Scenario.NewNode(1), "Thumper", "");
                r.Step(0f);
                r.Step(0.2f);
                Check(ScanStockConcealer.Conceals(f.Hud) && r.Overlay.Presented == 2 && r.Overlay.Scan.Alpha(0) == 1f && r.Overlay.Hides == 0,
                    "VS-O5: precondition: the frame owns the scan, conceals the stock elements and draws both nodes.");

                int presented = r.Overlay.Presented;
                r.Stage.Loaded.Add(ScanKnownOwnerRegistration.BetterItemScanGuid);
                HudSurfaceOwnership.Resolve();
                Check(!ScanStockConcealer.Conceals(f.Hud) && r.Overlay.Hides == 1 && r.TintRequests == 0,
                    $"VS-O5: the call that hands Scan to a scan mod must end the concealment and hide the visor's scan once, requesting no preset tint (hides {r.Overlay.Hides}, tints {r.TintRequests}).");

                UnityEngine.Object.FlushDestroyed();
                Check(Unconcealed(f) && HudFixture.Rendered(f.Elements[0]) && HudFixture.Rendered(f.Elements[1]) && HudFixture.Rendered(f.Total.transform),
                    "VS-O5: after the flush every root must render with no concealer and no Canvas left.");

                ScanSurfaceRole first = r.Step(0.3f);
                r.Controller.OnScanPinged(f.Hud, IdlePing, AcceptedPing);
                ScanSurfaceRole second = r.Step(0.4f);
                Check(first == ScanSurfaceRole.Yielded && second == ScanSurfaceRole.Yielded && r.Overlay.Presented == presented
                    && r.Overlay.Waves == 0 && r.Overlay.Hides == 1 && r.TintRequests == 0,
                    $"VS-O5: later frames and an accepted ping under the scan mod must reach the visor's scan not at all (frames {r.Overlay.Presented - presented}, waves {r.Overlay.Waves}).");
            }
        }

        // No pooled element, no total branch and no ObjectScanner carries a concealer or a Canvas.
        private static bool Unconcealed(HudFixture f)
        {
            bool clean = HudFixture.ComponentCount<ScanStockConcealer>(f.Scanner) == 0 && HudFixture.ComponentCount<Canvas>(f.Scanner) == 0;
            foreach (Transform root in f.Roots)
                clean &= HudFixture.ComponentCount<ScanStockConcealer>(root) == 0 && HudFixture.ComponentCount<Canvas>(root) == 0;
            return clean;
        }

        // The real controller under Immersive's package rendering Scan, over a fresh scenario's fixture and Core state (the
        // scenario's own controller stays idle) and the scan overlay below. Disposing unregisters the package.
        private sealed class VisorRun : IDisposable
        {
            private readonly ImmersivePackage _package = new ImmersivePackage();
            internal readonly Scenario Stage;
            internal readonly VisorOverlay Overlay;
            internal readonly ScanSurfaceController Controller;
            internal int TintRequests;

            internal VisorRun(params string[] loadedOwners)
            {
                HudThemePackages.Register(_package);
                Stage = Scenario.Start(HudTheme.Immersive, 13, loadedOwners);
                Overlay = new VisorOverlay(Stage.Fixture.Elements.Length);
                Controller = new ScanSurfaceController(Overlay, () => TintRequests++);
                Controller.Subscribe();
            }

            internal HudFixture Fixture => Stage.Fixture;

            internal void Assign(int index, ScanNodeProperties node, string header, string subtext)
            {
                Stage.Assign(index, node, header, subtext);
                Controller.OnNodeAssigned(Fixture.Hud, node);
            }

            /// <summary>One game frame at <paramref name="now"/>: the UpdateScanNodes postfix, the overlay's LateUpdate, the deferred destroys.</summary>
            internal ScanSurfaceRole Step(float now)
            {
                Overlay.Now = now;
                ScanSurfaceRole role = Controller.OnUpdateScanNodes(Fixture.Hud);
                Controller.LateTick();
                UnityEngine.Object.FlushDestroyed();
                return role;
            }

            public void Dispose() => HudThemePackages.Unregister(_package);
        }

        // The frame's scan attachment with its Unity half left out: Present feeds the mirrored model into the visor's model
        // with every fed slot in view at the screen centre and moves it on to the row's clock; the wave starts the ring.
        private sealed class VisorOverlay : IScanOverlay
        {
            internal readonly VisorScanModel Scan;
            internal float Now;
            internal int Fed;
            internal int Scrap;
            internal int Shows;
            internal int Presented;
            internal int Hides;
            internal int Waves;
            internal ScanViewModel Model;
            private VisorScanCount _count;

            internal VisorOverlay(int slots)
            {
                Scan = new VisorScanModel(slots);
            }

            public int DrawnSlotCount => int.MaxValue;

            public bool Show(HUDManager hud)
            {
                Shows++;
                return true;
            }

            public void Present(ScanViewModel model)
            {
                Presented++;
                Model = model;
                Fed = VisorScanFeed.Feed(model, Scan, ref _count, out Scrap);
                for (int i = 0; i < Scan.Count; i++)
                    Scan.Point(i, 0.5f, 0.5f, 5f, 0f, 0f);
                Scan.Advance(Now);
            }

            public void Hide() => Hides++;

            public void PlayWave()
            {
                Waves++;
                Scan.Ping(Now);
            }

            public void Destroy()
            {
            }
        }

        // Immersive's package as the frame's: available, rendering Scan.
        private sealed class ImmersivePackage : HudThemePackage
        {
            private readonly HudSurfaceRenderer _scan = new FrameScan();

            internal ImmersivePackage()
                : base(HudTheme.Immersive, "Immersive")
            {
            }

            public override bool IsAvailable => true;

            public override HudSurfaceRenderer GetRenderer(HudSurface surface) => surface == HudSurface.Scan ? _scan : null;
        }

        // The frame's scan renderer as Core sees it; the controller never reaches its attachment off engine.
        private sealed class FrameScan : HudSurfaceRenderer
        {
            public override HudSurfaceAttachment Attach(Transform root) => null;
        }
    }
}
