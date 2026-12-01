using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace ScanRendererRegression
{
    /// <summary>
    /// #1523 (H2) rows H2-S1 to H2-S4: the edges and gates behind the Scan theme's motion cues. They run
    /// the real linked controller, view model and ping gate; the fake overlay takes each slot's and the
    /// total's appear edge as the real overlay does (the Scan prefab reader takes the same edges, #1523 S10),
    /// and counts every call the controller makes. Each failure message starts with its row id.
    /// </summary>
    internal static class HairlineScanRows
    {
        // v81 PingScan_performed: an idle timer sits at or below -1 and an accepted ping sets it to 0.3.
        private const float IdlePing = -1.2f;
        private const float AcceptedPing = 0.3f;

        private static readonly string[] KnownScanOwners = { "PopleZoo.BetterItemScan", "Saradora.ScanTweaks" };

        internal static void Run()
        {
            Program.Row("H2-S1", NodeAppearEdge);
            Program.Row("H2-S2", ScanWaveGate);
            Program.Row("H2-S3", TotalShowEdge);
            Program.Row("H2-S4", VanillaStaysSilent);
        }

        private static void Check(bool condition, string message) => Program.That(condition, message);

        private static void NodeAppearEdge()
        {
            Scenario s = Scenario.Start(HudTheme.Hairline);
            HudFixture f = s.Fixture;
            s.Assign(3, Scenario.NewNode(2), "Wrench", "Value: $20");
            Check(s.Frame() == ScanSurfaceRole.Rendered, "H2-S1: the surface must render for the appear rows.");
            int[] edges = s.Overlay.AppearEdges;
            bool othersQuiet = edges.Length == 13;
            for (int i = 0; i < edges.Length; i++)
                othersQuiet &= i == 3 || edges[i] == 0;
            Check(edges.Length == 13 && edges[3] == 1 && othersQuiet,
                "H2-S1: a new assignment must raise exactly one appear edge, on its own slot only.");

            // Vanilla moves the label and rewrites its text every frame; neither is an appear.
            f.Elements[3].position = new Vector3(120f, 80f, 0f);
            s.Frame();
            f.Headers[3].text = "Wrench (bent)";
            f.Subtexts[3].text = "Value: $25";
            s.Frame();
            s.Frame();
            Check(s.Overlay.AppearEdges[3] == 1, "H2-S1: a position or text change must not replay the appear.");

            // Behind the camera vanilla parks the element, still active, and replays nothing on return.
            f.Elements[3].position = new Vector3(-400f, 0f, 0f);
            s.Frame();
            f.Elements[3].position = new Vector3(40f, 60f, 0f);
            s.Frame();
            Check(s.Overlay.AppearEdges[3] == 1, "H2-S1: a label parked off screen and back must not replay the appear.");

            // The pooled element is freed, then handed to another node.
            s.Free(3);
            s.Frame();
            Check(s.Overlay.AppearEdges[3] == 1, "H2-S1: a freed slot must not raise an appear edge.");
            s.Assign(3, Scenario.NewNode(1), "Hoarding bug", "");
            s.Frame();
            s.Frame();
            Check(s.Overlay.AppearEdges[3] == 2, "H2-S1: a pooled element reused after a free must raise one new edge.");

            // The same node coming back after vanilla freed it is a new appearance too.
            ScanNodeProperties bell = Scenario.NewNode(2);
            s.Assign(5, bell, "Brass bell", "Value: $40");
            s.Frame();
            s.Free(5);
            s.Frame();
            s.Assign(5, bell, "Brass bell", "Value: $40");
            s.Frame();
            Check(s.Overlay.AppearEdges[5] == 2, "H2-S1: a node shown again after a free must raise one edge per showing.");

            // A pool raised past vanilla's 13 keeps one edge per slot.
            Scenario big = Scenario.Start(HudTheme.Hairline, 20);
            big.Assign(19, Scenario.NewNode(2), "Last", "Value: $1");
            big.Frame();
            big.Frame();
            int[] bigEdges = big.Overlay.AppearEdges;
            Check(bigEdges.Length == 20 && bigEdges[19] == 1 && bigEdges[12] == 0,
                "H2-S1: a 20-slot pool must raise one edge for its twentieth slot.");
        }

        private static void ScanWaveGate()
        {
            // #1523 (S10): Hairline draws no wave of its own; vanilla's ScanSphere plays on its own ping,
            // retinted (G2-S3), and the controller never touches it. The gate still feeds the overlay's
            // accepted-ping path (the K1 sweep and K2 pin arming, the theme slot's wave cue).
            // Before the first UpdateScanNodes nothing renders, so a ping plays nothing.
            Scenario s = Scenario.Start(HudTheme.Hairline);
            HudFixture f = s.Fixture;
            s.Controller.OnScanPinged(f.Hud, IdlePing, AcceptedPing);
            Check(s.Overlay.WaveCalls == 0, "H2-S2: a ping before the surface renders must not play the theme's wave cue.");

            Check(s.Frame() == ScanSurfaceRole.Rendered, "H2-S2: the surface must render for the wave rows.");
            s.Controller.OnScanPinged(f.Hud, IdlePing, AcceptedPing);
            Check(s.Overlay.WaveCalls == 1, "H2-S2: an accepted ping must play the theme's wave cue exactly once.");

            // Refused (a ping still running), skipped (LethalCCTV's prefix) or unread pings play nothing.
            s.Controller.OnScanPinged(f.Hud, 0.1f, 0.1f);
            s.Controller.OnScanPinged(f.Hud, IdlePing, IdlePing);
            s.Controller.OnScanPinged(f.Hud, null, AcceptedPing);
            Check(s.Overlay.WaveCalls == 1, "H2-S2: a ping vanilla refused or never ran must not play the wave.");

            // Another HUD's ping is not this surface's.
            var other = new HudFixture(13);
            s.Controller.OnScanPinged(other.Hud, IdlePing, AcceptedPing);
            Check(s.Overlay.WaveCalls == 1, "H2-S2: a ping on a HUD the surface does not render must not play the wave.");

            s.Controller.OnScanPinged(f.Hud, -1.05f, AcceptedPing);
            Check(s.Overlay.WaveCalls == 2, "H2-S2: each accepted ping must play the wave once.");

            // The stock scan keeps vanilla's own effect.
            Scenario stock = Scenario.Start(HudTheme.Vanilla);
            Check(stock.Frame() == ScanSurfaceRole.Stock, "H2-S2: Vanilla must leave the stock scan on screen.");
            stock.Controller.OnScanPinged(stock.Fixture.Hud, IdlePing, AcceptedPing);
            Check(stock.Overlay.WaveCalls == 0, "H2-S2: an accepted ping under Vanilla must not play the wave.");

            // A known third-party scan owner keeps its own.
            foreach (string owner in KnownScanOwners)
            {
                Scenario yielded = Scenario.Start(HudTheme.Hairline, 13, owner);
                Check(yielded.Frame() == ScanSurfaceRole.Yielded, "H2-S2: " + owner + " must own the scan.");
                yielded.Controller.OnScanPinged(yielded.Fixture.Hud, IdlePing, AcceptedPing);
                Check(yielded.Overlay.WaveCalls == 0,
                    "H2-S2: an accepted ping while " + owner + " owns the scan must not play the wave.");
            }
        }

        private static void TotalShowEdge()
        {
            Scenario s = Scenario.Start(HudTheme.Hairline);
            HudFixture f = s.Fixture;
            f.Info.SetBool("display", false);
            Check(s.Frame() == ScanSurfaceRole.Rendered, "H2-S3: the surface must render for the total rows.");
            Check(s.Overlay.TotalShowEdges == 0, "H2-S3: a hidden total must not raise a show edge.");

            f.Total.text = "$20";
            f.Info.SetBool("display", true);
            s.Frame();
            Check(s.Overlay.TotalShowEdges == 1, "H2-S3: the total turning shown must raise exactly one show edge.");

            // Vanilla counts the total up text by text; the readout also follows its anchor.
            f.Total.text = "$35";
            s.Frame();
            f.Total.text = "$79";
            f.Total.transform.position = new Vector3(300f, 200f, 0f);
            s.Frame();
            s.Frame();
            Check(s.Overlay.TotalShowEdges == 1, "H2-S3: a count-up text change or a move must not replay the show.");

            f.Info.SetBool("display", false);
            s.Frame();
            Check(s.Overlay.TotalShowEdges == 1, "H2-S3: the total hiding must not raise a show edge.");
            f.Info.SetBool("display", true);
            s.Frame();
            s.Frame();
            Check(s.Overlay.TotalShowEdges == 2, "H2-S3: each hidden-to-shown edge must raise one show edge.");
        }

        private static void VanillaStaysSilent()
        {
            // Vanilla from the start: nodes, the total and an accepted ping reach no overlay member.
            Scenario s = Scenario.Start(HudTheme.Vanilla);
            HudFixture f = s.Fixture;
            s.Assign(0, Scenario.NewNode(2), "Wrench", "Value: $20");
            s.Assign(1, Scenario.NewNode(0), "Main entrance", "");
            f.Total.text = "$20";
            f.Info.SetBool("display", true);
            bool stock = s.Frame() == ScanSurfaceRole.Stock;
            s.Controller.OnScanPinged(f.Hud, IdlePing, AcceptedPing);
            stock &= s.Frame() == ScanSurfaceRole.Stock;
            Check(stock && s.Overlay.AllCalls == 0,
                "H2-S4: under Vanilla no ping, node or total may reach the overlay.");

            // A hot switch to Vanilla hands back once, then the overlay hears nothing more.
            Scenario hot = Scenario.Start(HudTheme.Hairline);
            HudFixture g = hot.Fixture;
            hot.Assign(0, Scenario.NewNode(2), "Wrench", "Value: $20");
            Check(hot.Frame() == ScanSurfaceRole.Rendered, "H2-S4: the surface must render before the switch.");
            hot.HandBackToVanilla();
            Check(hot.Frame() == ScanSurfaceRole.Stock, "H2-S4: switching to Vanilla must hand the scan back.");
            int calls = hot.Overlay.AllCalls;
            hot.Assign(2, Scenario.NewNode(1), "Hoarding bug", "");
            g.Total.text = "$20";
            g.Info.SetBool("display", true);
            hot.Controller.OnScanPinged(g.Hud, IdlePing, AcceptedPing);
            hot.Frame();
            hot.Frame();
            Check(hot.Overlay.AllCalls == calls && hot.Overlay.WaveCalls == 0,
                "H2-S4: after a switch to Vanilla no ping, node or total may reach the overlay.");
        }
    }
}
