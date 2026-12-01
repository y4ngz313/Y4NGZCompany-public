using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace ScanRendererRegression
{
    /// <summary>F2 rows that need the new concealer API; base-compatible regressions live in ScanRows.</summary>
    internal static class ConcealerRows
    {
        internal static void Run()
        {
            Program.Row("F2c", StockRecolourSkippedWhileOwned);
            Program.Row("F2e", CopiesStripConcealment);
            Program.Row("F2f", SameFrameReown);
        }

        private static void Check(bool condition, string message) => Program.That(condition, message);

        private static void StockRecolourSkippedWhileOwned()
        {
            Scenario s = Scenario.Start(HudTheme.Hairline);
            HudFixture f = s.Fixture;
            s.Assign(0, Scenario.NewNode(0), "CCTV Camera", "facility surveillance");
            Check(s.Frame() == ScanSurfaceRole.Rendered, "F2c: the custom scan must own the stock objects before testing preset tint.");
            Check(!ScanStockConcealer.MayPresetTint(f.Hud),
                "F2c: the preset must not recolour stock scan objects while the custom scan conceals them.");

            bool mayTintAtRequest = false;
            bool canvasStillPendingAtRequest = false;
            s.OnTintRequested = () =>
            {
                mayTintAtRequest = ScanStockConcealer.MayPresetTint(f.Hud);
                canvasStillPendingAtRequest = f.Elements[0].GetComponent<Canvas>() != null;
            };
            s.HandBackToVanilla();
            Check(s.TintRequests == 1 && mayTintAtRequest && canvasStillPendingAtRequest,
                "F2c: stock tint must be allowed inside the hand-back request, before the Canvas destroy flush.");
            UnityEngine.Object.FlushDestroyed();
            Check(ScanStockConcealer.MayPresetTint(f.Hud),
                "F2c: the stock scan must remain eligible for preset tint after deferred destruction.");

            s.Loaded.Add("PopleZoo.BetterItemScan");
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            HudSurfaceOwnership.Resolve();
            Check(s.Frame() == ScanSurfaceRole.Yielded && !ScanStockConcealer.MayPresetTint(f.Hud),
                "F2c: a known third-party scan owner must still veto stock preset tint without any concealment.");
        }

        private static void CopiesStripConcealment()
        {
            Scenario s = Scenario.Start(HudTheme.Hairline, 2);
            HudFixture f = s.Fixture;
            s.Assign(0, Scenario.NewNode(0), "CCTV Camera", "facility surveillance");
            Check(s.Frame() == ScanSurfaceRole.Rendered, "F2e: the original stock scan must be owned before making survey copies.");
            ScanStockConcealer original = f.Elements[0].GetComponent<ScanStockConcealer>();

            // Instantiate copies the disabled Canvas, but not the concealer's private ownership fields.
            var activeCopy = new RectTransform { parent = f.Scanner };
            Canvas activeCanvas = activeCopy.gameObject.AddComponent<Canvas>();
            activeCanvas.enabled = false;
            ScanStockConcealer activeConcealer = activeCopy.gameObject.AddComponent<ScanStockConcealer>();
            Check(activeCanvas != null && activeConcealer != null
                && ReferenceEquals(activeCopy.GetComponent<Canvas>(), activeCanvas)
                && ReferenceEquals(activeCopy.GetComponent<ScanStockConcealer>(), activeConcealer)
                && !HudFixture.Rendered(activeCopy),
                "F2e: an active copy's Awake must defer removal until the frame ends, keeping it concealed only for that frame.");
            UnityEngine.Object.FlushDestroyed();
            Check(activeCanvas == null && activeConcealer == null
                && activeCopy.GetComponent<Canvas>() == null && activeCopy.GetComponent<ScanStockConcealer>() == null
                && HudFixture.Rendered(activeCopy),
                "F2e: an active survey copy must strip its copied Canvas and concealer and render after the flush.");
            Check(ReferenceEquals(f.Elements[0].GetComponent<ScanStockConcealer>(), original)
                && !HudFixture.Rendered(f.Elements[0]),
                "F2e: stripping an active survey copy must not reveal or replace the original's concealment.");

            var inactiveCopy = new RectTransform { parent = f.Scanner };
            inactiveCopy.gameObject.SetActive(false);
            Canvas inactiveCanvas = inactiveCopy.gameObject.AddComponent<Canvas>();
            inactiveCanvas.enabled = false;
            ScanStockConcealer inactiveConcealer = inactiveCopy.gameObject.AddComponent<ScanStockConcealer>();
            UnityEngine.Object.FlushDestroyed();
            Check(inactiveCanvas != null && inactiveConcealer != null && !HudFixture.Rendered(inactiveCopy),
                "F2e: an inactive copy must defer Awake until activation, rather than stripping while inactive.");
            inactiveCopy.gameObject.SetActive(true);
            Check(inactiveCanvas != null && inactiveConcealer != null && !HudFixture.Rendered(inactiveCopy),
                "F2e: activation must keep the copy concealed only until its deferred destroys complete.");
            UnityEngine.Object.FlushDestroyed();
            Check(inactiveCanvas == null && inactiveConcealer == null
                && inactiveCopy.GetComponent<Canvas>() == null && inactiveCopy.GetComponent<ScanStockConcealer>() == null
                && HudFixture.Rendered(inactiveCopy),
                "F2e: an inactive-then-activated survey copy must strip concealment and render after the flush.");
            inactiveCopy.gameObject.SetActive(false);
            inactiveCopy.gameObject.SetActive(true);
            Check(HudFixture.Rendered(inactiveCopy)
                && ReferenceEquals(f.Elements[0].GetComponent<ScanStockConcealer>(), original)
                && !HudFixture.Rendered(f.Elements[0]),
                "F2e: a stripped copy must remain visible across reactivation without affecting its original.");

            ScanStockConcealer inactiveOriginal = f.Elements[1].GetComponent<ScanStockConcealer>();
            Check(!f.Elements[1].gameObject.activeSelf && inactiveOriginal != null,
                "F2e: ownership must also attach concealment to an inactive pooled original.");
            f.Elements[1].gameObject.SetActive(true);
            UnityEngine.Object.FlushDestroyed();
            Check(ReferenceEquals(f.Elements[1].GetComponent<ScanStockConcealer>(), inactiveOriginal)
                && inactiveOriginal != null && f.Elements[1].GetComponent<Canvas>() != null
                && !f.Elements[1].GetComponent<Canvas>().enabled && !HudFixture.Rendered(f.Elements[1]),
                "F2e: an original attached while inactive must keep its concealment when its deferred Awake runs.");
        }

        private static void SameFrameReown()
        {
            Scenario s = Scenario.Start(HudTheme.Hairline, 4);
            HudFixture f = s.Fixture;
            for (int i = 0; i < f.Elements.Length; i++)
                s.Assign(i, Scenario.NewNode(i % 3), "Node " + i, "");
            Check(s.Frame() == ScanSurfaceRole.Rendered, "F2f: the custom scan must own every root before same-frame hand-back.");

            s.HandBackToVanilla();
            Check(!ScanStockConcealer.Conceals(f.Hud)
                && f.Elements[0].GetComponent<ScanStockConcealer>() != null
                && f.Elements[0].GetComponent<Canvas>() != null,
                "F2f: hand-back must end ownership while component destruction is still pending in the same frame.");
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            Check(s.Controller.OnUpdateScanNodes(f.Hud) == ScanSurfaceRole.Rendered,
                "F2f: the UpdateScanNodes postfix must re-own the scan before any destroy flush.");
            s.Controller.LateTick();
            UnityEngine.Object.FlushDestroyed();

            bool concealed = true;
            foreach (Transform root in f.Roots)
            {
                Canvas canvas = root.GetComponent<Canvas>();
                concealed &= HudFixture.ComponentCount<ScanStockConcealer>(root) == 1
                    && HudFixture.ComponentCount<Canvas>(root) == 1
                    && canvas != null && !canvas.enabled && !HudFixture.Rendered(root);
            }
            Check(concealed && ScanStockConcealer.Conceals(f.Hud),
                "F2f: after same-frame re-own and the flush, every root must retain exactly one concealer and one disabled Canvas.");
            Check(s.Slot(0).Visible, "F2f: same-frame re-own must present the overlay while keeping the stock elements hidden.");
        }
    }
}
