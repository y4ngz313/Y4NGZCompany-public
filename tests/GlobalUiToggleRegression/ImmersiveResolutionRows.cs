using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The Immersive frame on other screens, headless: every surface's box in frame px from its own model, carried to the screen
    /// through <see cref="VisorGlassPoseModel.CanvasPoint"/> (glass surfaces) or through the camera picture's view (the reticle) or
    /// the menu's own width and place rules on the frame's map at the helmet's rest pose (the player menu), at every
    /// <see cref="ResolutionTarget"/> and field-of-view point. A glass box lands as the frame fits the screen
    /// (<see cref="VisorFrameFit.Solve"/> from the target's span): moved by its group's pull, then drawn at the factor; a "before" box
    /// is the frame at its full size with no pull, and the player menu at its stock width. The rows pin the chain (RES-MAP, RES-FIT)
    /// and the fit (RES-PULL, RES-ROOM, RES-PERF67), then measure: RES-INK (a surface leaves the screen), RES-OVERLAP (two surfaces
    /// that show together meet where they do not on the reference), RES-MENU-WIDTH (the player menu's width within its bounds, meeting
    /// nothing the stock width does not), the named exception RES-PERF (the reticle against three surfaces from the performance
    /// plugin's setting 83 on, within pinned limits) and the eye-pivot rows, which repeat RES-INK, RES-OVERLAP and RES-PULL for every
    /// setting from 60 to 110 of a Y4NGZPerformance that scales the visor about the eye. The own-origin set (Y4NGZPerformance 0.2.18
    /// and older) covers the same settings. When the environment variable <c>Y4NGZ_RESOLUTION_TABLE</c> names a file, the numbers are
    /// written there (Markdown, and JSON beside it) before any row asserts.
    /// </summary>
    internal static class ImmersiveResolutionRows
    {
        private const double Px = 0.05; // screen px, float rounding of the chain
        private const string TableVariable = "Y4NGZ_RESOLUTION_TABLE";
        private const float Advance = 0.8596f; // the frame font's advance per px of cap, as measured
        private const string Ellipsis = "\u2026";
        private const int ClockChars = 8; // "12:00 AM"
        private const int PerkSlots = 6; // the most icons the perk row's own rows place
        private const double ReferenceFov = 66.0;
        private const double Tolerance = 1e-3; // frame px, float rounding of the fit

        private const string Menu = "player menu";
        private const string Card = "contract card";

        // The player menu's box is its bent outline (MenuBox), OutlineLength numbers where every other surface's box has 4: [0..3] the
        // outline's bounding box (left, top, right, bottom; screen px, y down), [4..7] the flat rect, [8..11] the bend map's CentreX and
        // CentreY (canvas px, y up), GainX and GainY, [12] the screen's height.
        private const int OutlineLength = 13;
        private const double BendStep = 0.25; // screen px between the columns an outline is scanned at

        // B8b typed card pin: the open bent menu covers HUD pieces at its corners (accepted, Accept.BentMenu, never failed). At Menu Scale 1 it
        // meets the contract card, whose light the lifted corner reaches, where the flat menu does not meet it; and it deepens the reticle's
        // overlap, which the flat menu already covers. Since the top line's layout (#1954) the bent menu clears the compass and clock's box at
        // every target, field of view and eye-pivot cell; the RES rows fail if it meets it again. The card is pinned to PinSlack: the target x
        // FOV cells it is met in (RES-OVERLAP; RES-MENU-WIDTH for the wide menu against the stock one; RES-OVERLAP (eye pivot) in target x
        // setting x state cells) and its deepest overlap, px, and the reticle's deepest growth over the flat rect's overlap.
        private static readonly string[] BentPartners = { Card };
        private static readonly Dictionary<string, (int Cells, double Deepest)> BentMet = new Dictionary<string, (int, double)>
        {
            [Card] = (169, 34.35),
        };

        private static readonly Dictionary<string, (int Cells, double Deepest)> WidthMet = new Dictionary<string, (int, double)>
        {
            [Card] = (144, 34.35),
        };

        private static readonly Dictionary<string, (int Cells, double Deepest)> EyeMet = new Dictionary<string, (int, double)>
        {
            [Card] = (1326, 34.35),
        };

        private const double ReticleGrowth = 32.85;
        private const double EyeReticleGrowth = 0.0;
        private const double PinSlack = 0.5;

        // RES-PERF: from this Y4NGZPerformance 0.2.18 and older setting on (the visor scaled about its own origin), at rest and sprinting,
        // the lifted frame meets the reticle over these three surfaces: the smallest setting whose fitted frame meets it on any target, as
        // measured. The setting 82 points hold the edge: there RES-OVERLAP takes every reticle meeting. Each limit is the widest and the
        // tallest overlap it covers, as measured, plus 0.5 px, rounded up to 0.1 px.
        private const float PerformanceFrom = 83f;
        private const string Reticle = "reticle";
        private static readonly Dictionary<string, (double Width, double Height)> PerformanceLimits = new Dictionary<string, (double, double)>
        {
            ["notice line"] = (494.4, 111.2), ["pickup line"] = (484.9, 77.0), ["hotbar"] = (494.4, 112.6),
        };

        // The named exception a meeting falls under.
        private enum Accept
        {
            None,
            Performance,
            BentMenu,
        }

        // Each group's surfaces: the vitals' group holds the perk row above their track.
        private static readonly Dictionary<string, VisorFrameGroup> Groups = new Dictionary<string, VisorFrameGroup>
        {
            ["chat"] = VisorFrameGroup.Chat, ["radar"] = VisorFrameGroup.Radar, ["vitals"] = VisorFrameGroup.Vitals,
            ["perk row"] = VisorFrameGroup.Vitals, ["moon card"] = VisorFrameGroup.MoonCard, ["contract card"] = VisorFrameGroup.ContractCard,
            ["control tips"] = VisorFrameGroup.ControlTips,
        };

        // The fixture's picture elements and the surfaces they are drawn by; an element with no entry could not be mapped.
        private static readonly Dictionary<string, string[]> ElementSurfaces = new Dictionary<string, string[]>
        {
            ["vitals"] = new[] { "vitals" }, ["weight_battery"] = new[] { "vitals" }, ["mic"] = new[] { "vitals" },
            ["oxygen"] = new[] { "oxygen" }, ["utility_slot"] = new[] { "utility" }, ["perk_status"] = new[] { "perk row" },
            ["escalation_belt"] = new[] { "contract card" }, ["contract_card"] = new[] { "contract card" },
            ["control_tips"] = new[] { "control tips" }, ["minimap"] = new[] { "radar" }, ["ammo_row"] = new[] { "hotbar", "throwable" },
            ["scan_total"] = new[] { "pickup line" }, ["scrap_collected"] = new[] { "pickup line" }, ["notifications"] = new[] { "notice line" },
            ["reticle"] = new[] { "reticle" }, ["cursor"] = new[] { "reticle" }, ["chat"] = new[] { "chat" },
            ["quota_banner"] = new[] { "quota banner" }, ["desk_sale"] = new[] { "receipt" }, ["xp_rank"] = new[] { "xp page" },
            ["token_strip"] = new[] { "xp page" }, ["fines"] = new[] { "fines page" }, ["report4"] = new[] { "report page" },
            ["report8"] = new[] { "report page" }, ["report12"] = new[] { "report page" }, ["fired"] = new[] { "fired screen" },
            ["planet_card"] = new[] { "moon card" }, ["loading"] = new[] { "loading text" }, ["player_menu"] = new[] { "player menu" },
            ["boot_banner"] = new[] { "boot line" },
        };

        private sealed class Surface
        {
            internal string Name;
            internal string Source;
            internal string Estimate;
            internal double SmallestCap = double.NaN; // frame px; NaN for a surface that draws no text
            internal bool ScreenFixed;
            internal VisorFrameGroup Group = VisorFrameGroup.None;
            internal float Left, Top, Right, Bottom; // glass surfaces: frame px
            internal Func<ResolutionTarget, float, GlassVector, HelmetPivot, Fit, double[]> ScreenBox; // screen-fixed surfaces: left, top, right, bottom in screen px
            internal readonly List<string> Pictures = new List<string>();
        }

        // The frame's fit at one target and field of view as its placement solves it: the frame px the screen shows of the frame at
        // its full size, the factor and each group's pull, frame px.
        private sealed class Fit
        {
            internal float Left, Right, Top, Bottom;
            internal float Factor;
            internal readonly float[] Pulls = new float[VisorFrameFit.Groups];
        }

        // A group's room as the reference screen measures it: how far it moves inward before it comes within the margin of a surface
        // that shows with it and is clear of it there, and that surface (-1 for none).
        private struct Room
        {
            internal double Reach;
            internal int Neighbour;
        }

        private struct Hit
        {
            internal int Target, Fov, Surface;
            internal double Off;
        }

        private struct Meeting
        {
            internal int Target, Fov, A, B;
            internal double Width, Height;
            internal bool OnReference;
            internal Accept Rule;
            internal double Growth; // the menu on the reference: how far its bent outline deepens the flat rect's overlap
        }

        // What the bent menu adds where it meets a surface: for each accepted partner (BentPartners) the cells it is met in (not on the
        // reference) with the deepest overlap, and for each surface the flat menu meets on the reference the most its bent outline
        // deepens that overlap.
        private sealed class MenuStats
        {
            private readonly SortedDictionary<string, (int Cells, double Deepest)> _met = new SortedDictionary<string, (int, double)>(StringComparer.Ordinal);
            private readonly SortedDictionary<string, double> _growth = new SortedDictionary<string, double>(StringComparer.Ordinal);

            internal void Met(string partner, double height)
            {
                _met.TryGetValue(partner, out (int Cells, double Deepest) met);
                _met[partner] = (met.Cells + 1, Math.Max(met.Deepest, height));
            }

            internal void Grew(string partner, double growth) =>
                _growth[partner] = _growth.TryGetValue(partner, out double most) ? Math.Max(most, growth) : growth;

            // Exactly the pinned partners, each in the pinned cells and as deep as pinned.
            internal bool MetHolds(Dictionary<string, (int Cells, double Deepest)> pins)
            {
                if (_met.Count != pins.Count)
                    return false;
                foreach (KeyValuePair<string, (int Cells, double Deepest)> pin in pins)
                {
                    if (!_met.TryGetValue(pin.Key, out (int Cells, double Deepest) met) || met.Cells != pin.Value.Cells
                        || !(Math.Abs(met.Deepest - pin.Value.Deepest) <= PinSlack))
                        return false;
                }

                return true;
            }

            internal string Mets()
            {
                var text = new StringBuilder();
                foreach (KeyValuePair<string, (int Cells, double Deepest)> met in _met)
                    text.Append($" {met.Key}: {met.Value.Cells} cells, up to {met.Value.Deepest:0.###} px;");
                return text.ToString();
            }

            // The reticle's growth is the pinned one; every other surface the flat menu meets gains nothing.
            internal bool GrowthHolds(double pinnedReticle)
            {
                if (!_growth.ContainsKey(Reticle))
                    return false;
                foreach (KeyValuePair<string, double> g in _growth)
                {
                    if (!(g.Key == Reticle ? Math.Abs(g.Value - pinnedReticle) <= PinSlack : g.Value <= PinSlack))
                        return false;
                }

                return true;
            }

            internal string Growths()
            {
                var text = new StringBuilder();
                foreach (KeyValuePair<string, double> g in _growth)
                    text.Append($" {g.Key} {g.Value:0.###} px;");
                return text.ToString();
            }
        }

        private static string PinText(Dictionary<string, (int Cells, double Deepest)> pins)
        {
            var text = new StringBuilder();
            foreach (KeyValuePair<string, (int Cells, double Deepest)> pin in pins)
                text.Append($" {pin.Key}: {pin.Value.Cells} cells, up to {pin.Value.Deepest:0.###} px;");
            return text.ToString();
        }

        internal static void Run(Action<bool, string> assert)
        {
            List<ResolutionTarget> targets = ResolutionTarget.All();
            var unreached = new List<string>();
            List<Surface> surfaces = BuildSurfaces(unreached);
            var unmapped = new SortedSet<string>(StringComparer.Ordinal);
            List<(string Picture, HashSet<string> Surfaces)> pictures = ReadPictures(unmapped);
            foreach (Surface s in surfaces)
            {
                foreach ((string picture, HashSet<string> shown) in pictures)
                {
                    if (shown.Contains(s.Name))
                        s.Pictures.Add(picture);
                }
            }

            Fit[,] fits = Fits(targets);
            double[,,][] before = Measure(targets, surfaces, unreached, null);
            double[,,][] boxes = Measure(targets, surfaces, unreached, fits);
            List<Hit> hits = Outside(targets, surfaces, boxes);
            List<(int A, int B)> pairs = CoVisible(surfaces, pictures);
            List<Meeting> meetings = Meetings(targets, surfaces, pairs, boxes, before);
            Room[] rooms = Rooms(surfaces, pairs, before);
            PerformanceSet own = MeasurePerformance(HelmetPivot.Origin, targets, surfaces, pairs, fits, before, unreached);
            PerformanceSet eye = MeasurePerformance(HelmetPivot.Eye, targets, surfaces, pairs, fits, before, unreached);

            string table = Environment.GetEnvironmentVariable(TableVariable);
            if (!string.IsNullOrEmpty(table))
                WriteDump(table, targets, surfaces, fits, boxes, before, hits, meetings, pairs, rooms, own, eye, unmapped, unreached);

            assert(unreached.Count == 0,
                $"RES-SURFACES: every surface's box must be built from its model and carried to every target ({unreached.Count} could not: {string.Join("; ", unreached)}).");
            MapRow(assert, targets);
            FitRow(assert, targets);
            PullRow(assert, targets, surfaces, fits);
            Performance67Row(assert, targets, fits);
            RoomRow(assert, surfaces, pairs, before, rooms);
            InkRow(assert, targets, surfaces, hits);
            OverlapRow(assert, targets, surfaces, meetings, unmapped);
            MenuWidthRow(assert, targets, surfaces, pairs, fits, boxes);
            PerformanceRow(assert, targets, surfaces, meetings, own);
            EyePivotRows(assert, eye, surfaces);
        }

        // ------------------------------------------------------------------------------------------------------- the rows

        // RES-MAP: the chain lands where the frame is known to land. The reference screen is the identity; stock 1080p and 720p are
        // 0.75 and 0.5 of it; the stock render's frame px cover boxHeight / 1440 screen px both ways; a full-size render at helmet
        // scale 1 covers 1.6538 * 1440 / 2560 times as many px across as down at every shape (the stock aspect over the screen's).
        private static void MapRow(Action<bool, string> assert, List<ResolutionTarget> targets)
        {
            double referenceMiss = Miss(Find(targets, "2560x1440 stock"), 1.0);
            double hdMiss = Miss(Find(targets, "1920x1080 stock"), 0.75);
            double hdReadyMiss = Miss(Find(targets, "1280x720 stock"), 0.5);

            double stockMiss = 0;
            double fullMiss = 0;
            double ratioWanted = (860.0 / 520.0) * 1440.0 / 2560.0;
            foreach (ResolutionTarget t in targets)
            {
                Gains(t, (float)ReferenceFov, false, out double gx, out double gy);
                if (t.FullSize && t.Name.EndsWith(" LCU", StringComparison.Ordinal))
                    fullMiss = Math.Max(fullMiss, Math.Abs(gx / gy - ratioWanted));
                else if (!t.FullSize && t.Render == "stock 860x520")
                {
                    double box = t.PictureHeight / VisorGlassPoseModel.RestPictureHeightShare / 1440.0;
                    stockMiss = Math.Max(stockMiss, Math.Max(Math.Abs(gx - box), Math.Abs(gy - box)));
                }
            }

            assert(referenceMiss <= Px && hdMiss <= Px && hdReadyMiss <= Px && stockMiss <= 1e-4 && fullMiss <= 1e-4,
                $"RES-MAP: the reference screen's frame corners and centre must land on themselves within {Px} px (miss {referenceMiss:0.####}), "
                + $"1920x1080 on 0.75 of them (miss {hdMiss:0.####}) and 1280x720 on 0.5 (miss {hdReadyMiss:0.####}); a stock render's frame px must cover "
                + $"boxHeight / 1440 screen px both ways (worst {stockMiss:0.######}); a full-size render must cover {ratioWanted:0.####} times as many px across as down at "
                + $"every shape (worst miss {fullMiss:0.######}).");
        }

        // RES-FIT: where the frame's rim ends land with the helmet's scale against the helmet's own rim ends worked out apart from the
        // chain, as the rim's glass points carried by the helmet scaled about its own origin and drawn by the pinhole.
        private static void FitRow(Action<bool, string> assert, List<ResolutionTarget> targets)
        {
            var parts = new StringBuilder();
            bool fits = true;
            foreach (RimSpan s in RimSpans(targets))
            {
                fits &= s.Miss < 0.01;
                parts.Append($" {s.Target} {s.Rim}: frame {s.Frame:0.0} px, helmet {s.Helmet:0.0} px, miss {s.Miss * 100:0.###} % (without the helmet's scale {s.Plain:0.0} px, {s.PlainMiss * 100:0.##} %);");
            }

            assert(fits,
                "RES-FIT: at 2560x1080 and 3440x1440 with LCUltrawide the frame's brow and chin end samples, carried with the helmet's scale, must span within 1 % "
                + "of the helmet's own rim ends:" + parts);
        }

        // One rim's span across on one RES-FIT screen, screen px: the frame's end samples with the helmet's scale and without it, and the
        // helmet's own rim ends.
        private struct RimSpan
        {
            internal string Target, Rim;
            internal double Frame, Plain, Helmet;

            internal double Miss => Math.Abs(Frame - Helmet) / Helmet;

            internal double PlainMiss => Math.Abs(Plain - Helmet) / Helmet;
        }

        // RES-FIT's spans: the brow and the chin at 2560x1080 and 3440x1440 with LCUltrawide, at the frame's own field of view.
        private static List<RimSpan> RimSpans(List<ResolutionTarget> targets)
        {
            const float fov = (float)ReferenceFov;
            var spans = new List<RimSpan>();
            foreach (string name in new[] { "2560x1080 LCU", "3440x1440 LCU" })
            {
                ResolutionTarget t = Find(targets, name);
                foreach ((string rim, int first, int last, Func<float, float> y) in new (string, int, int, Func<float, float>)[]
                {
                    ("brow", VisorFrameRim.BrowFirst, VisorFrameRim.BrowLast, VisorFrameRim.BrowY),
                    ("chin", VisorFrameRim.ChinFirst, VisorFrameRim.ChinLast, VisorFrameRim.ChinY),
                })
                {
                    float x0 = VisorFrameRim.SampleX(first), x1 = VisorFrameRim.SampleX(last);
                    t.Frame(fov, true, x0, y(x0), out double chainA, out _);
                    t.Frame(fov, true, x1, y(x1), out double chainB, out _);
                    t.Frame(fov, false, x0, y(x0), out double plainA, out _);
                    t.Frame(fov, false, x1, y(x1), out double plainB, out _);
                    spans.Add(new RimSpan
                    {
                        Target = name, Rim = rim, Frame = chainB - chainA, Plain = plainB - plainA,
                        Helmet = HelmetX(t, fov, x1, y(x1)) - HelmetX(t, fov, x0, y(x0)),
                    });
                }
            }

            return spans;
        }

        // RES-PULL: the fit as the frame solves it from the screen's span. (a) On the reference screen the three cut groups are pulled
        // to the margin, nothing else moves and the factor is 1. (b) A screen that cuts nothing at the frame's own field of view (a
        // full-size 2560 x 1440 render, Test 3, every 21:9 and 32:9 screen), and every target and field of view whose span holds every
        // group and the ink's top and bottom with the margin, keeps every pull 0 and the factor 1, bitwise. (c) 16:10 full-size renders
        // are pulled only. (d) 1920 x 1440 full-size is drawn smaller at every field of view, and everywhere every group's outer ink
        // keeps the margin with its pull within its room, and so do the ink's top and bottom. (e) The span's ends land on the screen's
        // edges. (f) VisorFrameFit.InkTop and InkBottom are the topmost and the bottommost glass ink.
        private static void PullRow(Action<bool, string> assert, List<ResolutionTarget> targets, List<Surface> surfaces, Fit[,] fits)
        {
            float Pull(Fit f, VisorFrameGroup g) => f.Pulls[(int)g];

            Fit reference = fits[0, 0];
            const float margin = VisorFrameFit.Margin, width = VisorFrameRim.FrameWidth;
            double chatMiss = Math.Abs(Pull(reference, VisorFrameGroup.Chat) - (margin - VisorFrameFit.Edge(VisorFrameGroup.Chat)));
            double contractMiss = Math.Abs(Pull(reference, VisorFrameGroup.ContractCard) - (width - margin - VisorFrameFit.Edge(VisorFrameGroup.ContractCard)));
            double tipsMiss = Math.Abs(Pull(reference, VisorFrameGroup.ControlTips) - (width - margin - VisorFrameFit.Edge(VisorFrameGroup.ControlTips)));
            bool a = reference.Factor == 1f && chatMiss <= Px && contractMiss <= Px && tipsMiss <= Px && Pull(reference, VisorFrameGroup.Radar) == 0f
                && Pull(reference, VisorFrameGroup.Vitals) == 0f && Pull(reference, VisorFrameGroup.MoonCard) == 0f;

            var moved = new List<string>();
            int uncut = 0;
            var unfit = new List<string>();
            double spanMiss = 0;
            for (int ti = 0; ti < targets.Count; ti++)
            {
                ResolutionTarget t = targets[ti];
                bool listed = t.Name == "2560x1440 LCU" || t.Name == "2560x1440 Test 3" || (double)t.Width / t.Height > 2.0;
                for (int fi = 0; fi < ResolutionTarget.Fovs.Length; fi++)
                {
                    Fit f = fits[ti, fi];
                    float fov = ResolutionTarget.Fovs[fi];
                    bool cut = Cuts(f);
                    for (int g = 0; g < VisorFrameFit.Groups; g++)
                    {
                        var group = (VisorFrameGroup)g;
                        float edge = VisorFrameFit.Edge(group);

                        float shown = VisorFrameFit.Unfit(VisorFrameFit.IsLeft(group) ? f.Left : f.Right, VisorGlassPoseModel.OriginX, f.Factor);
                        float inside = VisorFrameFit.IsLeft(group) ? edge + f.Pulls[g] - (shown + margin) : shown - margin - (edge + f.Pulls[g]);
                        if (inside < -Tolerance || Math.Abs(f.Pulls[g]) > VisorFrameFit.Room(group))
                            unfit.Add($"{t.Name} @ {fov:0.##} {group} {inside:0.###}");
                    }

                    float top = VisorFrameFit.Unfit(f.Top, VisorGlassPoseModel.OriginY, f.Factor);
                    float bottom = VisorFrameFit.Unfit(f.Bottom, VisorGlassPoseModel.OriginY, f.Factor);
                    if (VisorFrameFit.InkTop - margin < top - Tolerance || VisorFrameFit.InkBottom + margin > bottom + Tolerance)
                        unfit.Add($"{t.Name} @ {fov:0.##} top/bottom {VisorFrameFit.InkTop - margin - top:0.###}/{bottom - VisorFrameFit.InkBottom - margin:0.###}");

                    if (!cut)
                        uncut++;
                    if ((!cut || (listed && fi == 0)) && !Still(f))
                        moved.Add($"{t.Name} @ {fov:0.##} factor {f.Factor:R}");

                    t.Frame(fov, true, f.Left, VisorGlassPoseModel.OriginY, out double left, out _);
                    t.Frame(fov, true, f.Right, VisorGlassPoseModel.OriginY, out double right, out _);
                    t.Frame(fov, true, VisorGlassPoseModel.OriginX, f.Top, out _, out double high);
                    t.Frame(fov, true, VisorGlassPoseModel.OriginX, f.Bottom, out _, out double low);
                    spanMiss = Math.Max(spanMiss, Math.Max(Math.Max(Math.Abs(left), Math.Abs(right - t.Width)), Math.Max(Math.Abs(high), Math.Abs(low - t.Height))));
                }
            }

            bool c = true;
            foreach (string name in new[] { "1920x1200 LCU", "1280x800 LCU" })
                c &= fits[targets.IndexOf(Find(targets, name)), 0].Factor == 1f;
            const string squareName = "1920x1440 LCU";
            int square = targets.IndexOf(Find(targets, squareName));
            var squareFactors = new StringBuilder();
            bool d = true;
            for (int fi = 0; fi < ResolutionTarget.Fovs.Length; fi++)
            {
                d &= fits[square, fi].Factor < 1f;
                squareFactors.Append($" {ResolutionTarget.Fovs[fi]:0.##}: {fits[square, fi].Factor:0.####};");
            }

            double topmost = double.MaxValue, bottommost = double.MinValue;
            string topName = null, bottomName = null;
            foreach (Surface s in surfaces)
            {
                if (s.ScreenFixed)
                    continue;
                if (s.Top < topmost)
                {
                    topmost = s.Top;
                    topName = s.Name;
                }

                if (s.Bottom > bottommost)
                {
                    bottommost = s.Bottom;
                    bottomName = s.Name;
                }
            }

            bool ink = VisorFrameFit.InkTop <= topmost + Tolerance && topmost - VisorFrameFit.InkTop <= 0.1
                && VisorFrameFit.InkBottom >= bottommost - Tolerance && VisorFrameFit.InkBottom - bottommost <= 0.1;

            assert(a && moved.Count == 0 && c && d && unfit.Count == 0 && spanMiss <= Px && ink,
                $"RES-PULL: (a) on the reference screen chat, the contract card and the control tips must be pulled to the {margin} px margin within {Px} px "
                + $"(misses {chatMiss:0.###}, {contractMiss:0.###}, {tipsMiss:0.###}; pulls {string.Join(", ", reference.Pulls)}) with the others 0 and factor 1 ({a}); "
                + $"(b) every listed screen at FOV {ResolutionTarget.Fovs[0]:0} and every one of the {uncut} uncut cells must keep factor 1 and every pull 0 bitwise "
                + $"(moved: {string.Join("; ", moved)}); (c) 1920x1200 and 1280x800 LCU must keep factor 1 ({c}); (d) {squareName} must be drawn smaller at every FOV "
                + $"({squareFactors.ToString().Trim()}) and every group must keep the margin with its pull within its room everywhere, and so must the ink's top and "
                + $"bottom (unfit: {string.Join("; ", unfit)}); (e) the span's ends must land on the screen's edges within {Px} px (worst {spanMiss:0.####}); (f) InkTop "
                + $"{VisorFrameFit.InkTop} and InkBottom {VisorFrameFit.InkBottom} must be the topmost and bottommost glass ink within 0.1 px (topmost {topName} "
                + $"{topmost:0.###}, bottommost {bottomName} {bottommost:0.###}).");
        }

        // A fit that moves nothing: factor 1 and every pull 0, bitwise.
        private static bool Still(Fit f) => f.Factor == 1f && Array.TrueForAll(f.Pulls, p => p == 0f);

        // True when the frame is cut anywhere at fit `f`: the ink's top or bottom, or a group's outer ink edge, comes within the margin of
        // the span's edge or past it.
        private static bool Cuts(Fit f)
        {
            const float margin = VisorFrameFit.Margin;
            bool cut = f.Top > VisorFrameFit.InkTop - margin || f.Bottom < VisorFrameFit.InkBottom + margin;
            for (int g = 0; g < VisorFrameFit.Groups; g++)
            {
                var group = (VisorFrameGroup)g;
                float edge = VisorFrameFit.Edge(group);
                cut |= VisorFrameFit.IsLeft(group) ? f.Left + margin > edge : f.Right - margin < edge;
            }

            return cut;
        }

        // RES-PERF67: Lawson's setting, Y4NGZPerformance 0.2.18 and older at 67, at rest (67) and sprinting (69), moves nothing on the 2560 x 1440
        // full-size render and on Test 3.
        private static void Performance67Row(Action<bool, string> assert, List<ResolutionTarget> targets, Fit[,] fits)
        {
            var parts = new StringBuilder();
            bool holds = true;
            foreach (string name in new[] { "2560x1440 LCU", "2560x1440 Test 3" })
            {
                int ti = targets.IndexOf(Find(targets, name));
                foreach (float fov in new[] { 67f, 69f })
                {
                    Fit f = fits[ti, Array.IndexOf(ResolutionTarget.Fovs, fov)];
                    holds &= Still(f);
                    parts.Append($" {name} @ {fov:0}: factor {f.Factor:R}, pulls {string.Join(", ", f.Pulls)};");
                }
            }

            assert(holds, "RES-PERF67: Lawson's setting, the performance plugin at 67 at rest (live 67) and sprinting (live 69), must keep factor 1 and every pull 0 "
                + "bitwise on 2560x1440 LCU and Test 3:" + parts);
        }

        // RES-ROOM: each group pulled by its room on the reference screen stays clear (the margin) of every surface that shows with it
        // and is clear of it there, and 1 px more brings it within the margin of its named neighbour, the bent menu's outline taken
        // column by column; the contract card is not held against the menu (RoomExempt).
        private static void RoomRow(Action<bool, string> assert, List<Surface> surfaces, List<(int A, int B)> pairs, double[,,][] before, Room[] rooms)
        {
            var parts = new StringBuilder();
            bool holds = true;
            for (int g = 0; g < VisorFrameFit.Groups; g++)
            {
                var group = (VisorFrameGroup)g;
                double room = VisorFrameFit.Room(group);
                double inward = VisorFrameFit.IsLeft(group) ? 1.0 : -1.0;
                string named = RowName(VisorFrameFit.Neighbour(group));
                bool clear = true, meets = false;
                foreach ((int a, int b) in pairs)
                {
                    for (int k = 0; k < 2; k++)
                    {
                        int member = k == 0 ? a : b, other = k == 0 ? b : a;
                        double[] m = before[0, 0, member], n = before[0, 0, other];
                        if (surfaces[member].Group != group || surfaces[other].Group == group || m == null || n == null || RoomExempt(surfaces, member, other)
                            || Within(m, 0.0, n, VisorFrameFit.Margin))
                            continue;
                        clear &= !Within(m, inward * room, n, VisorFrameFit.Margin - Tolerance);
                        if (surfaces[other].Name == named)
                            meets |= Within(m, inward * (room + 1.0), n, VisorFrameFit.Margin);
                    }
                }

                holds &= clear && meets;
                Room measured = rooms[g];
                parts.Append($" {group}: room {room:0.0} (measured {measured.Reach:0.####} to {(measured.Neighbour < 0 ? "nothing" : surfaces[measured.Neighbour].Name)}), "
                    + $"clear {clear}, 1 px more meets {named} {meets};");
            }

            assert(holds, $"RES-ROOM: each group pulled by its room on the reference screen must stay {VisorFrameFit.Margin} px clear of every surface that shows with it and "
                + "is clear of it there (the bent menu's outline column by column; the contract card is not held against the menu: it may cover the card's corner), "
                + "and 1 px more must bring it within that of its named neighbour:" + parts);
        }

        // RES-INK: no surface's screen box leaves the screen at any target or field of view.
        private static void InkRow(Action<bool, string> assert, List<ResolutionTarget> targets, List<Surface> surfaces, List<Hit> hits)
        {
            var worst = new List<Hit>(hits);
            worst.Sort((a, b) => b.Off.CompareTo(a.Off));
            var seen = new SortedSet<string>(StringComparer.Ordinal);
            foreach (Hit h in worst)
                seen.Add(surfaces[h.Surface].Name);
            var list = new StringBuilder();
            for (int i = 0; i < worst.Count && i < 12; i++)
                list.Append($" {targets[worst[i].Target].Name} @ FOV {ResolutionTarget.Fovs[worst[i].Fov]:0.##}: {surfaces[worst[i].Surface].Name} {worst[i].Off:0.#} px;");
            int total = targets.Count * ResolutionTarget.Fovs.Length * surfaces.Count;
            assert(worst.Count == 0,
                "RES-INK: every surface's box must lie inside the screen at every target and field of view "
                + $"({worst.Count} of {total} target x FOV x surface boxes leave it; surfaces: {string.Join(", ", seen)}; worst:{list}). See the table dump for every cell.");

            // The menu's box is its bent outline (MenuBox): at the reference screen its box stands past the flat rect at the top and the bottom.
            ResolutionTarget reference = targets[0];
            float referenceFov = ResolutionTarget.Fovs[0];
            double[] menu = MenuBox(reference, reference.Live(referenceFov), reference.HelmetScale(referenceFov), HelmetPivot.Origin, null, false);
            assert(IsOutline(menu) && menu[1] < menu[5] - Px && menu[3] > menu[7] + Px,
                $"RES-INK: the player menu's box must be its bent outline, standing past the flat rect at the top and at the bottom (box y {menu[1]:0.##} to {menu[3]:0.##}, "
                + $"flat {(IsOutline(menu) ? menu[5] : double.NaN):0.##} to {(IsOutline(menu) ? menu[7] : double.NaN):0.##}), so the boxes above hold the bent glass on screen.");
        }

        // RES-OVERLAP: two surfaces that can show together (the fixture's pictures) do not meet at a target where they do not meet on
        // the reference screen at the frame's own field of view with the frame at its full size, but for the named exceptions.
        private static void OverlapRow(Action<bool, string> assert, List<ResolutionTarget> targets, List<Surface> surfaces, List<Meeting> meetings,
            SortedSet<string> unmapped)
        {
            var fresh = new List<Meeting>();
            foreach (Meeting m in meetings)
            {
                if (!m.OnReference && m.Rule == Accept.None)
                    fresh.Add(m);
            }

            fresh.Sort((a, b) => (b.Width * b.Height).CompareTo(a.Width * a.Height));
            var list = new StringBuilder();
            for (int i = 0; i < fresh.Count && i < 12; i++)
            {
                Meeting m = fresh[i];
                list.Append($" {targets[m.Target].Name} @ FOV {ResolutionTarget.Fovs[m.Fov]:0.##}: {surfaces[m.A].Name} / {surfaces[m.B].Name} {m.Width:0.#} x {m.Height:0.#} px;");
            }

            assert(fresh.Count == 0,
                $"RES-OVERLAP: surfaces that show together must not meet where they do not meet on the reference ({fresh.Count} new overlaps of {meetings.Count} found; worst:{list}). "
                + $"Fixture elements that could not be mapped to a surface: {string.Join(", ", unmapped)}.");

            var menu = new MenuStats();
            foreach (Meeting m in meetings)
            {
                if (m.Rule == Accept.BentMenu)
                    menu.Met(Partner(surfaces, m.A, m.B, Menu), m.Height);
                string other = Partner(surfaces, m.A, m.B, Menu);
                if (other != null && m.OnReference)
                    menu.Grew(other, m.Growth);
            }

            assert(menu.MetHolds(BentMet),
                $"RES-OVERLAP: the bent menu at Menu Scale 1 must meet, where the reference does not, only the {string.Join(" and the ", BentPartners)}, each in the target x FOV cells "
                + $"and up to the depth pinned (accepted, {PinSlack} px of slack):{PinText(BentMet)} it meets:{menu.Mets()}");
            assert(menu.GrowthHolds(ReticleGrowth),
                $"RES-OVERLAP: the bent menu must deepen its overlap with the {Reticle} by up to {ReticleGrowth:0.###} px over the flat rect's and add nothing (over {PinSlack} px) "
                + $"to any other surface it meets on the reference; growth:{menu.Growths()}");
        }

        // RES-PERF: from Y4NGZPerformance 0.2.18 and older's setting PerformanceFrom on (the visor scaled about its own origin), at rest and
        // sprinting, the reticle against the notice line, the pickup line and the hotbar stays within its pinned limits on every target, and
        // PerformanceFrom is the lowest first setting from 67 to 110 at which any target's fitted frame meets the reticle over them.
        private static void PerformanceRow(Action<bool, string> assert, List<ResolutionTarget> targets, List<Surface> surfaces, List<Meeting> meetings,
            PerformanceSet own)
        {
            bool holds = Limits(surfaces, meetings, Accept.Performance, Reticle, PerformanceLimits, out string parts);
            int lowest = int.MaxValue;
            var byValue = new SortedDictionary<int, (List<string> AtRest, List<string> Sprinting)>();
            for (int ti = 0; ti < targets.Count; ti++)
            {
                for (int state = 0; state < 2; state++)
                {
                    int first = own.FirstReticle[ti, state];
                    int key = first == 0 ? int.MaxValue : first;
                    lowest = Math.Min(lowest, key);
                    if (!byValue.TryGetValue(key, out var lists))
                        byValue[key] = lists = (new List<string>(), new List<string>());
                    (state == 0 ? lists.AtRest : lists.Sprinting).Add(targets[ti].Name);
                }
            }

            holds &= lowest == (int)PerformanceFrom;
            var firsts = new StringBuilder();
            foreach (KeyValuePair<int, (List<string> AtRest, List<string> Sprinting)> entry in byValue)
            {
                firsts.Append($" {(entry.Key == int.MaxValue ? "none" : entry.Key.ToString())}: ");
                if (entry.Value.AtRest.Count > 0)
                    firsts.Append("at rest " + string.Join(", ", entry.Value.AtRest) + (entry.Value.Sprinting.Count > 0 ? "; " : string.Empty));
                if (entry.Value.Sprinting.Count > 0)
                    firsts.Append("sprinting " + string.Join(", ", entry.Value.Sprinting));
                firsts.Append(';');
            }

            var setters = new List<string>();
            if (byValue.TryGetValue(lowest, out var lowestLists))
            {
                setters.AddRange(lowestLists.AtRest.ConvertAll(n => n + " at rest"));
                setters.AddRange(lowestLists.Sprinting.ConvertAll(n => n + " sprinting"));
            }

            string sets = setters.Count > 0 ? string.Join(", ", setters) : "no target";
            assert(holds, $"RES-PERF: from Y4NGZPerformance 0.2.18 and older's setting {PerformanceFrom:0} on, at rest and sprinting, only the notice line, the pickup line and "
                + "the hotbar may meet the reticle, within their pinned limits, on every target: those releases scale the visor about its own origin "
                + "(FieldOfViewOffset), which lifts the frame toward the reticle while the fit stays on. The lowest first setting from "
                + $"{ReticleScanFrom} to {SetLastSetting} at which any target's fitted frame meets the reticle over them must be {PerformanceFrom:0}; it is "
                + $"{(lowest == int.MaxValue ? "none" : lowest.ToString())}, set by {sets}. First meetings by setting:{firsts}{parts}");
        }

        // RES-INK, RES-OVERLAP and RES-PULL on the eye-pivot set (PerformanceSet): a Y4NGZPerformance that also moves the target point scales the
        // visor about the eye, so its frame must land where it does at the matching vanilla point. No box leaves the screen; no surfaces
        // meet that do not meet on the reference (so never RES-PERF's); and wherever the frame is cut nowhere it keeps factor 1 and every
        // pull 0, bitwise.
        private static void EyePivotRows(Action<bool, string> assert, PerformanceSet eye, List<Surface> surfaces)
        {
            int cells = eye.CellsPerTarget * eye.Outside.Length;
            assert(eye.OutsideCells.Count == 0,
                $"RES-INK (eye pivot): at every Performance setting from {SetFirstSetting} to {SetLastSetting}, at rest and sprinting, with the visor scaled about the eye, "
                + $"no surface's box may leave the screen on any target ({eye.OutsideCells.Count} of {cells} target x setting x state cells do; first: {Head(eye.OutsideCells)}).");
            assert(eye.FreshTotal == 0,
                $"RES-OVERLAP (eye pivot): with the visor scaled about the eye, surfaces that show together must not meet where they do not meet on the reference "
                + $"({eye.FreshTotal} new overlaps in {cells} cells, by pair:{OverlapSummary(eye, surfaces)}). The dump's table (k) lists every one.");
            assert(eye.Moved.Count == 0,
                $"RES-PULL (eye pivot): with the visor scaled about the eye, every cell whose frame is cut nowhere must keep factor 1 and every pull 0 bitwise "
                + $"({eye.Moved.Count} of {cells} cells move; first: {Head(eye.Moved)}).");
            assert(eye.Menu.MetHolds(EyeMet),
                $"RES-OVERLAP (eye pivot): with the visor scaled about the eye, the bent menu must meet, where the reference does not, only the {string.Join(" and the ", BentPartners)}, "
                + $"each in the target x setting x state cells and up to the depth pinned (accepted, {PinSlack} px of slack):{PinText(EyeMet)} it meets:{eye.Menu.Mets()}");
            assert(eye.Menu.GrowthHolds(EyeReticleGrowth),
                $"RES-OVERLAP (eye pivot): the bent menu must deepen its overlap with the {Reticle} by up to {EyeReticleGrowth:0.###} px over the flat rect's and add nothing "
                + $"(over {PinSlack} px) to any other surface it meets on the reference; growth:{eye.Menu.Growths()}");
        }

        private static string Head(List<string> cells) => string.Join("; ", cells.GetRange(0, Math.Min(12, cells.Count)));

        // The widest and the tallest meeting under `rule` of each surface `limits` names against `partner`, held to its limits.
        private static bool Limits(List<Surface> surfaces, List<Meeting> meetings, Accept rule, string partner,
            Dictionary<string, (double Width, double Height)> limits, out string parts)
        {
            var widest = new Dictionary<string, (double Width, double Height)>();
            foreach (string name in limits.Keys)
                widest[name] = (0.0, 0.0);
            foreach (Meeting m in meetings)
            {
                if (m.Rule != rule)
                    continue;
                string name = surfaces[m.A].Name == partner ? surfaces[m.B].Name : surfaces[m.A].Name;
                (double w, double h) = widest[name];
                widest[name] = (Math.Max(w, m.Width), Math.Max(h, m.Height));
            }

            var text = new StringBuilder();
            bool holds = true;
            foreach (KeyValuePair<string, (double Width, double Height)> limit in limits)
            {
                (double w, double h) = widest[limit.Key];
                holds &= w <= limit.Value.Width && h <= limit.Value.Height;
                text.Append($" {limit.Key}: {w:0.###} x {h:0.###} px (limit {limit.Value.Width:0.#} x {limit.Value.Height:0.#});");
            }

            parts = text.ToString();
            return holds;
        }

        // The row name of a surface the fit's table names.
        private static string RowName(HudSurface surface) => surface switch
        {
            HudSurface.Quota => "quota banner",
            HudSurface.PlayerMenu => Menu,
            HudSurface.Clock => "compass and clock",
            HudSurface.ControlTips => "control tips",
            _ => surface.ToString(),
        };

        private static ResolutionTarget Find(List<ResolutionTarget> targets, string name) =>
            targets.Find(t => t.Name == name) ?? throw new InvalidOperationException("no target " + name);

        private static readonly (float X, float Y)[] Corners = { (0f, 0f), (2560f, 0f), (0f, 1440f), (2560f, 1440f), (1280f, 720f) };

        // The worst miss of the frame's four corners and centre against `factor` times themselves, screen px.
        private static double Miss(ResolutionTarget t, double factor)
        {
            double miss = 0;
            foreach ((float x, float y) in Corners)
            {
                t.Frame((float)ReferenceFov, true, x, y, out double sx, out double sy);
                miss = Math.Max(miss, Math.Max(Math.Abs(sx - x * factor), Math.Abs(sy - y * factor)));
            }

            return miss;
        }

        // Screen px one frame px covers across (along the middle row) and down (along the middle column).
        private static void Gains(ResolutionTarget t, float fov, bool helmet, out double across, out double down)
        {
            t.Frame(fov, helmet, 0f, 720f, out double left, out _);
            t.Frame(fov, helmet, 2560f, 720f, out double right, out _);
            t.Frame(fov, helmet, 1280f, 0f, out _, out double top);
            t.Frame(fov, helmet, 1280f, 1440f, out _, out double bottom);
            across = (right - left) / 2560.0;
            down = (bottom - top) / 1440.0;
        }

        // The screen x of the helmet's point behind frame px (frameX, frameY), by the pinhole alone: the glass point at depth,
        // scaled about the visor's rest origin on the camera's axes, drawn at the picture's centre plus x / z of the picture's width
        // over the camera's aspect times 2 tan(fov / 2).
        private static double HelmetX(ResolutionTarget t, float fov, float frameX, float frameY)
        {
            VisorGlassPoseModel.FramePoint(frameX, frameY, out float localX, out _);
            VisorGlassPoseModel.PlaneScale(ResolutionTarget.GlassDepth, out float planeX, out _);
            GlassVector scale = t.HelmetScale(fov);
            double originX = VisorGlassPoseModel.VanillaRestPosition.X;
            double x = originX + scale.X * (localX * (double)planeX - originX);
            double span = 2.0 * Math.Tan(t.Live(fov) * Math.PI / 360.0);
            return t.Width / 2.0 + t.PictureCentreX + x / ResolutionTarget.GlassDepth * t.PictureWidth / (t.Aspect * span);
        }

        // ------------------------------------------------------------------------------------------------------ measuring

        // The fit at every target and field of view, solved from the target's span as the frame's placement solves it.
        private static Fit[,] Fits(List<ResolutionTarget> targets)
        {
            var fits = new Fit[targets.Count, ResolutionTarget.Fovs.Length];
            for (int ti = 0; ti < targets.Count; ti++)
            {
                for (int fi = 0; fi < ResolutionTarget.Fovs.Length; fi++)
                {
                    var f = new Fit();
                    targets[ti].Span(ResolutionTarget.Fovs[fi], out f.Left, out f.Right, out f.Top, out f.Bottom);
                    VisorFrameFit.Solve(f.Left, f.Right, f.Top, f.Bottom, out f.Factor, f.Pulls);
                    fits[ti, fi] = f;
                }
            }

            return fits;
        }

        // Every surface's screen box at every target and field of view, as the frame fits each one (`fits`), or at its full size with
        // no pull (null).
        private static double[,,][] Measure(List<ResolutionTarget> targets, List<Surface> surfaces, List<string> unreached, Fit[,] fits)
        {
            var boxes = new double[targets.Count, ResolutionTarget.Fovs.Length, surfaces.Count][];
            for (int ti = 0; ti < targets.Count; ti++)
            {
                for (int fi = 0; fi < ResolutionTarget.Fovs.Length; fi++)
                {
                    for (int si = 0; si < surfaces.Count; si++)
                    {
                        try
                        {
                            boxes[ti, fi, si] = BoxOn(surfaces[si], targets[ti], ResolutionTarget.Fovs[fi], fits?[ti, fi]);
                        }
                        catch (Exception e)
                        {
                            Unreached(unreached, surfaces[si], targets[ti], e);
                        }
                    }
                }
            }

            return boxes;
        }

        private static void Unreached(List<string> unreached, Surface s, ResolutionTarget t, Exception e)
        {
            string why = $"{s.Name} on {t.Name}: {e.GetType().Name} {e.Message}";
            if (!unreached.Contains(why))
                unreached.Add(why);
        }

        // A glass surface's screen box at point `fov`: see the overload below with the point's live field of view and the helmet's scale for
        // this target, the visor scaled about its own origin.
        private static double[] BoxOn(Surface s, ResolutionTarget t, float fov, Fit fit) =>
            BoxOn(s, t, t.Live(fov), t.HelmetScale(fov), HelmetPivot.Origin, fit);

        // A surface's screen box at the live field of view `live` with the helmet at `scale` and its visor scaled about `pivot`: a glass
        // surface's four corners moved by its group's pull and carried through the chain at the factor (`fit`; null for the frame at its
        // full size with no pull), a screen-fixed surface's own box.
        private static double[] BoxOn(Surface s, ResolutionTarget t, float live, GlassVector scale, HelmetPivot pivot, Fit fit)
        {
            if (s.ScreenFixed)
                return s.ScreenBox(t, live, scale, pivot, fit);

            float pull = fit != null && s.Group != VisorFrameGroup.None ? fit.Pulls[(int)s.Group] : 0f;
            float factor = fit != null ? fit.Factor : 1f;
            double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
            foreach ((float x, float y) in new[] { (s.Left, s.Top), (s.Right, s.Top), (s.Left, s.Bottom), (s.Right, s.Bottom) })
            {
                t.Frame(live, scale, x + pull, y, out double sx, out double sy, factor, pivot);
                left = Math.Min(left, sx);
                right = Math.Max(right, sx);
                top = Math.Min(top, sy);
                bottom = Math.Max(bottom, sy);
            }

            return new[] { left, top, right, bottom };
        }

        // How far a box leaves the screen: its worst side, px; 0 inside.
        private static double Off(double[] box, ResolutionTarget t) =>
            Math.Max(Math.Max(Math.Max(0, -box[0]), Math.Max(0, box[2] - t.Width)), Math.Max(Math.Max(0, -box[1]), Math.Max(0, box[3] - t.Height)));

        private static List<Hit> Outside(List<ResolutionTarget> targets, List<Surface> surfaces, double[,,][] boxes)
        {
            var hits = new List<Hit>();
            for (int ti = 0; ti < targets.Count; ti++)
            {
                for (int fi = 0; fi < ResolutionTarget.Fovs.Length; fi++)
                {
                    for (int si = 0; si < surfaces.Count; si++)
                    {
                        double[] box = boxes[ti, fi, si];
                        if (box == null)
                            continue;

                        double off = Off(box, targets[ti]);
                        if (off > Px)
                            hits.Add(new Hit { Target = ti, Fov = fi, Surface = si, Off = off });
                    }
                }
            }

            return hits;
        }

        // Two boxes' overlap: the player menu's outline (MenuBox) meets another box where the bent panel and the box share more than Px
        // across and down; width is then the span of the columns they overlap in and height the deepest overlap of one column.
        private static bool Meet(double[] a, double[] b, out double width, out double height) =>
            IsOutline(a) ? MeetBent(a, b, out width, out height) : IsOutline(b) ? MeetBent(b, a, out width, out height) : MeetBoxes(a, b, out width, out height);

        private static bool MeetBoxes(double[] a, double[] b, out double width, out double height)
        {
            width = Math.Min(a[2], b[2]) - Math.Max(a[0], b[0]);
            height = Math.Min(a[3], b[3]) - Math.Max(a[1], b[1]);
            return width > Px && height > Px;
        }

        private static bool IsOutline(double[] box) => box.Length == OutlineLength;

        // The flat rect of an outline; any other box as it is.
        private static double[] Flat(double[] box) => IsOutline(box) ? new[] { box[4], box[5], box[6], box[7] } : box;

        // The product's map the outline was made with.
        private static VisorMenuBendMap MapOf(double[] outline) =>
            VisorMenuBendMap.Classify(true, (float)outline[8], (float)outline[9], (float)outline[10], (float)outline[11], out VisorMenuBendMap map)
                == VisorMenuBendMapKind.Good ? map : throw new InvalidOperationException("the outline has no good map");

        // Where the glass draws the outline's flat top and bottom edge at screen x `x`, screen px y down.
        private static double TopAt(in VisorMenuBendMap map, double[] outline, double x) =>
            outline[12] - map.BendY((float)x, (float)(outline[12] - outline[5]));

        private static double BottomAt(in VisorMenuBendMap map, double[] outline, double x) =>
            outline[12] - map.BendY((float)x, (float)(outline[12] - outline[7]));

        private static bool MeetBent(double[] outline, double[] b, out double width, out double height)
        {
            width = height = 0.0;
            double left = Math.Max(outline[0], b[0]), right = Math.Min(outline[2], b[2]);
            if (!(right - left > Px) || !(Math.Min(outline[3], b[3]) - Math.Max(outline[1], b[1]) > Px))
                return false;

            VisorMenuBendMap map = MapOf(outline);
            double first = double.NaN, last = double.NaN;
            for (int i = 0; ; i++)
            {
                double x = Math.Min(left + i * BendStep, right);
                double depth = Math.Min(b[3], BottomAt(map, outline, x)) - Math.Max(b[1], TopAt(map, outline, x));
                if (depth > Px)
                {
                    if (double.IsNaN(first))
                        first = x;
                    last = x;
                    height = Math.Max(height, depth);
                }

                if (x >= right)
                    break;
            }

            width = double.IsNaN(first) ? 0.0 : last - first;
            return width > Px && height > Px;
        }

        // The first column of outline `o` from the side a group stands on (the left edge for a left group) whose vertical extent comes
        // within `margin` of box `m`; false when none does.
        private static bool NearestColumn(double[] m, double[] o, bool left, double margin, out double x)
        {
            VisorMenuBendMap map = MapOf(o);
            double span = o[2] - o[0];
            for (int i = 0; ; i++)
            {
                double d = Math.Min(i * BendStep, span);
                x = left ? o[0] + d : o[2] - d;
                if (Math.Max(TopAt(map, o, x) - m[3], m[1] - BottomAt(map, o, x)) < margin)
                    return true;
                if (d >= span)
                    return false;
            }
        }

        // The accepted partner (BentPartners) of a pair that includes the player menu; null for any other pair.
        private static string BentPartner(List<Surface> surfaces, int a, int b)
        {
            string other = Partner(surfaces, a, b, Menu);
            return other != null && Array.IndexOf(BentPartners, other) >= 0 ? other : null;
        }

        // The contract card's room is held against its other neighbours only: the open bent menu may cover its corner (Accept.BentMenu).
        private static bool RoomExempt(List<Surface> surfaces, int member, int other) =>
            surfaces[member].Group == VisorFrameGroup.ContractCard && surfaces[other].Name == Menu;

        // How much deeper the pair's overlap `height` is than the flat menu's.
        private static double Growth(double[] a, double[] b, double height)
        {
            MeetBoxes(Flat(a), Flat(b), out _, out double flat);
            return height - Math.Max(flat, 0.0);
        }

        // Every meeting of two surfaces that show together; one counts as on the reference when the two meet on the reference screen at
        // the frame's own field of view with the frame at its full size (`before`).
        private static List<Meeting> Meetings(List<ResolutionTarget> targets, List<Surface> surfaces, List<(int A, int B)> pairs, double[,,][] boxes,
            double[,,][] before)
        {
            HashSet<(int, int)> reference = ReferenceMeetings(pairs, before);

            var meetings = new List<Meeting>();
            for (int ti = 0; ti < targets.Count; ti++)
            {
                for (int fi = 0; fi < ResolutionTarget.Fovs.Length; fi++)
                {
                    float fov = ResolutionTarget.Fovs[fi];
                    foreach ((int a, int b) in pairs)
                    {
                        double[] boxA = boxes[ti, fi, a], boxB = boxes[ti, fi, b];
                        if (boxA == null || boxB == null || !Meet(boxA, boxB, out double w, out double h))
                            continue;
                        bool onReference = reference.Contains((a, b));
                        string reticleOther = Partner(surfaces, a, b, Reticle);
                        Accept rule = !onReference && ResolutionTarget.Setting(fov) >= PerformanceFrom && reticleOther != null && PerformanceLimits.ContainsKey(reticleOther)
                            ? Accept.Performance : Accept.None;
                        if (!onReference && BentPartner(surfaces, a, b) != null)
                            rule = Accept.BentMenu;
                        double growth = onReference && Partner(surfaces, a, b, Menu) != null ? Growth(boxA, boxB, h) : 0.0;
                        meetings.Add(new Meeting { Target = ti, Fov = fi, A = a, B = b, Width = w, Height = h, OnReference = onReference, Rule = rule, Growth = growth });
                    }
                }
            }

            return meetings;
        }

        // The pairs that meet on the reference screen at the frame's own field of view with the frame at its full size (`before`).
        private static HashSet<(int, int)> ReferenceMeetings(List<(int A, int B)> pairs, double[,,][] before)
        {
            var reference = new HashSet<(int, int)>();
            foreach ((int a, int b) in pairs)
            {
                double[] boxA = before[0, 0, a], boxB = before[0, 0, b];
                if (boxA != null && boxB != null && Meet(Flat(boxA), Flat(boxB), out _, out _))
                    reference.Add((a, b));
            }

            return reference;
        }

        private const int SetFirstSetting = 60;
        private const int SetLastSetting = 110;
        private const int ReticleScanFrom = 67;

        // An overlap of two surfaces that show together, not on the reference and not accepted, at one cell of a PerformanceSet.
        private struct NewOverlap
        {
            internal int Target, A, B, Setting;
            internal bool Sprint;
            internal double Width, Height;
        }

        // Y4NGZPerformance settings 60 to 110 with the visor scaled about the eye or about its own origin, at rest (vanilla 66, live the
        // setting) and sprinting (vanilla 68, live the setting + 2), on every target. Per target: the boxes outside the screen, the
        // unaccepted overlaps (not on the reference, not RES-PERF's from PerformanceFrom on about the own origin), the smallest factor and
        // the largest pull difference against the matching vanilla point, frame px, and the first setting from 67 whose fitted frame meets
        // the reticle over RES-PERF's three surfaces (0 for never; index 0 at rest, 1 sprinting). The lists name each failure.
        private sealed class PerformanceSet
        {
            internal readonly HelmetPivot Pivot;
            internal readonly int[] Outside;
            internal readonly int[] Fresh;
            internal readonly float[] WorstFactor;
            internal readonly double[] WorstPull;
            internal readonly int[,] FirstReticle;
            internal readonly List<string> OutsideCells = new List<string>();
            internal readonly List<string> Moved = new List<string>();
            internal readonly List<NewOverlap> Overlaps = new List<NewOverlap>();
            internal readonly MenuStats Menu = new MenuStats();

            internal PerformanceSet(HelmetPivot pivot, int targets)
            {
                Pivot = pivot;
                Outside = new int[targets];
                Fresh = new int[targets];
                WorstFactor = new float[targets];
                WorstPull = new double[targets];
                FirstReticle = new int[targets, 2];
                Array.Fill(WorstFactor, 1f);
            }

            internal int CellsPerTarget => (SetLastSetting - SetFirstSetting + 1) * 2;

            internal int FreshTotal
            {
                get
                {
                    int total = 0;
                    foreach (int count in Fresh)
                        total += count;
                    return total;
                }
            }
        }

        // The Performance set at every target with the visor scaled about `pivot`. An overlap is allowed when it is on the reference or,
        // about the own origin, when it is one of RES-PERF's pairs from PerformanceFrom on.
        private static PerformanceSet MeasurePerformance(HelmetPivot pivot, List<ResolutionTarget> targets, List<Surface> surfaces,
            List<(int A, int B)> pairs, Fit[,] fits, double[,,][] before, List<string> unreached)
        {
            var set = new PerformanceSet(pivot, targets.Count);
            HashSet<(int, int)> reference = ReferenceMeetings(pairs, before);

            for (int ti = 0; ti < targets.Count; ti++)
            {
                ResolutionTarget t = targets[ti];
                for (int setting = SetFirstSetting; setting <= SetLastSetting; setting++)
                {
                    foreach (float vanilla in new[] { 66f, 68f })
                    {
                        int state = vanilla == 66f ? 0 : 1;
                        float live = setting + vanilla - 66f;
                        int vanillaIndex = Array.IndexOf(ResolutionTarget.Fovs, vanilla);
                        GlassVector scale = t.HelmetScale(live, vanilla);
                        var fit = new Fit();
                        t.Span(live, scale, out fit.Left, out fit.Right, out fit.Top, out fit.Bottom, pivot);
                        VisorFrameFit.Solve(fit.Left, fit.Right, fit.Top, fit.Bottom, out fit.Factor, fit.Pulls);
                        string cell = $"{t.Name} @ setting {setting} {(state == 0 ? "at rest" : "sprinting")}";

                        var boxes = new double[surfaces.Count][];
                        for (int si = 0; si < surfaces.Count; si++)
                        {
                            try
                            {
                                boxes[si] = BoxOn(surfaces[si], t, live, scale, pivot, fit);
                            }
                            catch (Exception e)
                            {
                                Unreached(unreached, surfaces[si], t, e);
                                continue;
                            }

                            double off = Off(boxes[si], t);
                            if (off > Px)
                            {
                                set.Outside[ti]++;
                                set.OutsideCells.Add($"{cell}: {surfaces[si].Name} {off:0.#} px");
                            }
                        }

                        foreach ((int a, int b) in pairs)
                        {
                            if (boxes[a] == null || boxes[b] == null || !Meet(boxes[a], boxes[b], out double w, out double h))
                                continue;
                            string reticleOther = Partner(surfaces, a, b, Reticle);
                            bool performancePair = reticleOther != null && PerformanceLimits.ContainsKey(reticleOther);
                            if (performancePair && setting >= ReticleScanFrom && set.FirstReticle[ti, state] == 0)
                                set.FirstReticle[ti, state] = setting;
                            string menuOther = Partner(surfaces, a, b, Menu);
                            if (menuOther != null)
                            {
                                if (reference.Contains((a, b)))
                                    set.Menu.Grew(menuOther, Growth(boxes[a], boxes[b], h));
                                else if (BentPartner(surfaces, a, b) != null)
                                {
                                    set.Menu.Met(menuOther, h);
                                    continue;
                                }
                            }

                            if (reference.Contains((a, b)) || (pivot == HelmetPivot.Origin && performancePair && setting >= PerformanceFrom))
                                continue;
                            set.Fresh[ti]++;
                            set.Overlaps.Add(new NewOverlap { Target = ti, A = a, B = b, Setting = setting, Sprint = state == 1, Width = w, Height = h });
                        }

                        set.WorstFactor[ti] = Math.Min(set.WorstFactor[ti], fit.Factor);
                        Fit matching = fits[ti, vanillaIndex];
                        for (int g = 0; g < VisorFrameFit.Groups; g++)
                            set.WorstPull[ti] = Math.Max(set.WorstPull[ti], Math.Abs(fit.Pulls[g] - matching.Pulls[g]));
                        if (!Cuts(fit) && !Still(fit))
                            set.Moved.Add($"{cell} factor {fit.Factor:R}");
                    }
                }
            }

            return set;
        }

        // One target's overlap of one pair in one state, over the settings where it meets, with its widest and its tallest size.
        private sealed class OverlapLine
        {
            internal int Target, A, B;
            internal bool Sprint;
            internal readonly List<int> Settings = new List<int>();
            internal double Width, Height;
        }

        private static List<OverlapLine> OverlapLines(PerformanceSet set)
        {
            var lines = new List<OverlapLine>();
            var index = new Dictionary<(int, int, int, bool), OverlapLine>();
            foreach (NewOverlap o in set.Overlaps)
            {
                if (!index.TryGetValue((o.Target, o.A, o.B, o.Sprint), out OverlapLine line))
                {
                    line = new OverlapLine { Target = o.Target, A = o.A, B = o.B, Sprint = o.Sprint };
                    index[(o.Target, o.A, o.B, o.Sprint)] = line;
                    lines.Add(line);
                }

                line.Settings.Add(o.Setting);
                line.Width = Math.Max(line.Width, o.Width);
                line.Height = Math.Max(line.Height, o.Height);
            }

            return lines;
        }

        // Ascending settings as compact ranges: "60-63, 65".
        private static string Ranges(List<int> settings)
        {
            var text = new StringBuilder();
            for (int i = 0; i < settings.Count;)
            {
                int last = i;
                while (last + 1 < settings.Count && settings[last + 1] == settings[last] + 1)
                    last++;
                if (text.Length > 0)
                    text.Append(", ");
                text.Append(settings[i]);
                if (last > i)
                    text.Append('-').Append(settings[last]);
                i = last + 1;
            }

            return text.ToString();
        }

        // A set's new overlaps by pair: how many targets, over which settings, up to what size.
        private static string OverlapSummary(PerformanceSet set, List<Surface> surfaces)
        {
            var byPair = new SortedDictionary<(int, int), (HashSet<int> Targets, int First, int Last, double Width, double Height)>();
            foreach (NewOverlap o in set.Overlaps)
            {
                if (!byPair.TryGetValue((o.A, o.B), out var sum))
                    sum = (new HashSet<int>(), int.MaxValue, int.MinValue, 0.0, 0.0);
                sum.Targets.Add(o.Target);
                byPair[(o.A, o.B)] = (sum.Targets, Math.Min(sum.First, o.Setting), Math.Max(sum.Last, o.Setting), Math.Max(sum.Width, o.Width), Math.Max(sum.Height, o.Height));
            }

            var text = new StringBuilder();
            foreach (KeyValuePair<(int, int), (HashSet<int> Targets, int First, int Last, double Width, double Height)> pair in byPair)
            {
                text.Append($" {surfaces[pair.Key.Item1].Name} / {surfaces[pair.Key.Item2].Name}: {pair.Value.Targets.Count} targets, settings {pair.Value.First}-{pair.Value.Last}, "
                    + $"up to {pair.Value.Width:0.#} x {pair.Value.Height:0.#} px;");
            }

            return text.ToString();
        }

        private static string Setting(int first) => first == 0 ? "none" : first.ToString();

        // The other surface's name when one of surfaces `a` and `b` is `name`; null otherwise.
        private static string Partner(List<Surface> surfaces, int a, int b, string name) =>
            surfaces[a].Name == name ? surfaces[b].Name : surfaces[b].Name == name ? surfaces[a].Name : null;

        // True when box `a` moved `dx` across comes within `margin` of box `b` both across and down (a negative gap is an overlap).
        private static bool Within(double[] a, double dx, double[] b, double margin)
        {
            if (!IsOutline(b))
            {
                double across = Math.Max(b[0] - (a[2] + dx), a[0] + dx - b[2]);
                double down = Math.Max(b[1] - a[3], a[1] - b[3]);
                return across < margin && down < margin;
            }

            // The bent outline: some column within `margin` of `a` across is within `margin` of it down.
            if (IsOutline(a))
                throw new InvalidOperationException("two outlines");
            double low = Math.Max(b[0], a[0] + dx - margin), high = Math.Min(b[2], a[2] + dx + margin);
            if (!(low < high))
                return false;
            VisorMenuBendMap map = MapOf(b);
            for (int i = 0; ; i++)
            {
                double x = Math.Min(low + i * BendStep, high);
                if (Math.Max(TopAt(map, b, x) - a[3], a[1] - BottomAt(map, b, x)) < margin)
                    return true;
                if (x >= high)
                    return false;
            }
        }

        // Each group's room on the reference screen with the frame at its full size: over its surfaces and every surface of another
        // group or none that shows with one of them, is clear of it by the margin and stands on its inner side within the margin down,
        // the least gap across less the margin.
        private static Room[] Rooms(List<Surface> surfaces, List<(int A, int B)> pairs, double[,,][] before)
        {
            var rooms = new Room[VisorFrameFit.Groups];
            for (int g = 0; g < rooms.Length; g++)
                rooms[g] = new Room { Reach = double.PositiveInfinity, Neighbour = -1 };

            void Reach(int member, int other)
            {
                VisorFrameGroup group = surfaces[member].Group;
                double[] m = before[0, 0, member], n = before[0, 0, other];
                if (group == VisorFrameGroup.None || surfaces[other].Group == group || m == null || n == null || RoomExempt(surfaces, member, other)
                    || Within(m, 0.0, n, VisorFrameFit.Margin))
                    return;
                bool left = VisorFrameFit.IsLeft(group);
                double edge = left ? n[0] : n[2]; // the other's edge facing the group: for an outline, its first column within the margin down
                if (IsOutline(n) ? !NearestColumn(m, n, left, VisorFrameFit.Margin, out edge) : Math.Max(n[1] - m[3], m[1] - n[3]) >= VisorFrameFit.Margin)
                    return;
                if (left ? edge < m[2] : edge > m[0])
                    return;
                double reach = (left ? edge - m[2] : m[0] - edge) - VisorFrameFit.Margin;
                if (reach < rooms[(int)group].Reach)
                    rooms[(int)group] = new Room { Reach = reach, Neighbour = other };
            }

            foreach ((int a, int b) in pairs)
            {
                Reach(a, b);
                Reach(b, a);
            }

            return rooms;
        }

        // The pictures of the layout fixture: each one's surfaces. A picture with the frame and the vitals also shows the compass and
        // the clock, which the fixture does not list. Elements with no surface are collected in `unmapped`.
        private static List<(string Picture, HashSet<string> Surfaces)> ReadPictures(SortedSet<string> unmapped)
        {
            var pictures = new List<(string, HashSet<string>)>();
            string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "immersive-layout.json");
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
            foreach (JsonElement picture in document.RootElement.GetProperty("pictures").EnumerateArray())
            {
                var shown = new HashSet<string>(StringComparer.Ordinal);
                foreach (JsonElement element in picture.GetProperty("elements").EnumerateArray())
                {
                    string name = element.GetString();
                    if (ElementSurfaces.TryGetValue(name, out string[] mapped))
                        shown.UnionWith(mapped);
                    else
                        unmapped.Add(name);

                    if (name == "vitals")
                        shown.Add("compass and clock");
                }

                pictures.Add((picture.GetProperty("name").GetString(), shown));
            }

            return pictures;
        }

        private static List<(int A, int B)> CoVisible(List<Surface> surfaces, List<(string Picture, HashSet<string> Surfaces)> pictures)
        {
            var pairs = new HashSet<(int, int)>();
            foreach ((string _, HashSet<string> shown) in pictures)
            {
                for (int a = 0; a < surfaces.Count; a++)
                {
                    for (int b = a + 1; b < surfaces.Count; b++)
                    {
                        if (shown.Contains(surfaces[a].Name) && shown.Contains(surfaces[b].Name))
                            pairs.Add((a, b));
                    }
                }
            }

            var list = new List<(int, int)>(pairs);
            list.Sort();
            return list;
        }

        // ------------------------------------------------------------------------------------------------------- surfaces

        // Every surface's box in frame px from its model, the widest content it can show. A surface whose model throws is listed in
        // `unreached` and drawn nowhere.
        private static List<Surface> BuildSurfaces(List<string> unreached)
        {
            var list = new List<Surface>();

            void Glass(string name, string source, string estimate, double cap, float left, float top, float right, float bottom)
            {
                if (!(right > left && bottom > top))
                    throw new InvalidOperationException("an empty box");
                list.Add(new Surface
                {
                    Name = name, Source = source, Estimate = estimate, SmallestCap = cap, Left = left, Top = top, Right = right, Bottom = bottom,
                    Group = Groups.TryGetValue(name, out VisorFrameGroup group) ? group : VisorFrameGroup.None,
                });
            }

            void Fixed(string name, string source, string estimate, Func<ResolutionTarget, float, GlassVector, HelmetPivot, Fit, double[]> box) =>
                list.Add(new Surface { Name = name, Source = source, Estimate = estimate, ScreenFixed = true, ScreenBox = box });

            void Try(string name, Action build)
            {
                try
                {
                    build();
                }
                catch (Exception e)
                {
                    unreached.Add($"{name}: {e.GetType().Name} {e.Message}");
                }
            }

            Try("vitals", () =>
            {
                // The cross's halo top and bottom as vitals.fbx authors them (VisorVitalsRows.HundredClearsTheCross), drawn TopLineShift
                // lower; its left edge is the group's outer ink edge. The health number is "100", about 66 px wide at its cap as the
                // vitals rows measure it, its baseline following the brow.
                const float haloTop = 41.25f, haloBottom = 73.63f, number = 66f;
                float numberBottom = Math.Max(VisorHealthNumber.Baseline, VisorHealthNumber.BaselineAt(VisorHealthNumber.Right - number));
                Glass("vitals", "VisorVitalsTexts.Cover (the caption's triangle to the icon and the weight line), the cross with its halo and the health number",
                    "the cross's halo top and bottom from vitals.fbx; the number's width", Math.Min(Math.Min(VisorVitalsTexts.WeightCap, VisorVitalsTexts.CaptionCap), VisorHealthNumber.Cap),
                    VisorFrameFit.Edge(VisorFrameGroup.Vitals),
                    Math.Min(Math.Min(VisorVitalsTexts.CoverTop, haloTop + VisorFrameLayout.TopLineShift), VisorHealthNumber.Top(number)),
                    Math.Max(VisorVitalsTexts.CoverRight, VisorHealthNumber.Right),
                    Math.Max(Math.Max(VisorVitalsTexts.CoverBottom, haloBottom + VisorFrameLayout.TopLineShift), numberBottom));
            });

            Try("compass and clock", () =>
            {
                VisorFrameClock clock = VisorFrameLayout.PlaceClock(ClockChars * ImmersiveStyle.DefaultAdvancePerCap * VisorFrameLayout.ClockCap);
                VisorFrameCompassModel.DrawnBounds(true, true, in clock, 0f, out float l, out float t, out float r, out float b);
                Glass("compass and clock", "VisorFrameCompassModel.DrawnBounds with the strip and the clock, margin 0",
                    "clock text width " + ClockChars + " chars at DefaultAdvancePerCap", VisorFrameLayout.LetterCap, l, t, r, b);
            });

            Try("hotbar", () =>
            {
                VisorFrameHotbarModel row = VisorHotbarBarRows.Row(VisorFrameHotbarModel.MaxSlots, 0, true);
                row.SetHandsWidth(VisorFrameHotbarModel.HandsFullText.Length * ImmersiveStyle.DefaultAdvancePerCap * VisorFrameHotbarModel.HandsFullCap);
                var bars = new VisorFrameHotbarBars();
                for (int i = 0; i < VisorFrameHotbarModel.MaxSlots; i++)
                {
                    bars.Set(i, VisorHotbarGauge.OfAmmo(VisorHotbarGauge.MaxRounds, VisorHotbarGauge.MaxRounds));
                    bars.SetNumberWidth(i, VisorFrameHotbarBars.ThreeDigits);
                }

                row.Bounds(bars, 0f, out float l, out float t, out float r, out float b);
                Glass("hotbar", "VisorFrameHotbarModel.Bounds at 8 slots, HANDS FULL and a 999-round ammo bar on every slot, margin 0",
                    "HANDS FULL width " + VisorFrameHotbarModel.HandsFullText.Length + " chars at DefaultAdvancePerCap; a three-digit number", VisorFrameHotbarBars.NumberCap, l, t, r, b);
            });

            Try("utility", () =>
            {
                VisorFrameHotbarModel row = VisorHotbarBarRows.Row(VisorFrameHotbarModel.MaxSlots, 0, true);
                if (!row.UtilityAnchor(out float x, out float y, out float shear))
                    throw new InvalidOperationException("no utility anchor");
                SlotBox(x, y, shear, row.Scale, VisorHotbarBarRows.UtilityInkLeft, VisorHotbarBarRows.UtilityInkRight, out float l, out float t, out float r, out float b);
                Glass("utility", "VisorFrameHotbarModel.UtilityAnchor at 8 slots; the outline's ink box",
                    "outline ink extent from VisorHotbarBarRows.UtilityInkLeft/Top/Right (the bundle's part is not read)", double.NaN, l, t, r, b);
            });

            Try("throwable", () =>
            {
                VisorFrameHotbarModel row = VisorHotbarBarRows.Row(VisorFrameHotbarModel.MaxSlots, 0, true);
                if (!row.ThrowableAnchor(out float x, out float y, out float shear))
                    throw new InvalidOperationException("no throwable anchor");
                SlotBox(x, y, shear, 1f, 0f, VisorHotbarBarRows.UtilityInkRight - VisorHotbarBarRows.UtilityInkLeft, out float l, out float t, out float r, out float b);
                Glass("throwable", "VisorFrameHotbarModel.ThrowableAnchor at 8 slots; the utility outline's size mirrored from the anchor",
                    "the throwable outline is taken as the utility outline's size, standing right of the anchor", double.NaN, l, t, r, b);
            });

            Try("oxygen", () =>
            {
                VisorFrameHotbarModel row = VisorHotbarBarRows.Row(VisorFrameHotbarModel.MaxSlots, 0, true);
                var bars = new VisorFrameHotbarBars();
                bars.SetMarkDrawn(true);
                bars.Set(0, VisorHotbarGauge.OfCharge(0.24f));
                bars.SetNumberWidth(0, VisorFrameHotbarBars.ThreeDigits);
                if (!bars.PlaceBesideUtility(row, 0, VisorHotbarBarRows.UtilityInkLeft, VisorFrameHotbarBars.OxygenLabelWidth, out VisorHotbarBarPlace place))
                    throw new InvalidOperationException("no oxygen place");
                VisorFrameHotbarBars.RowBox(in place, VisorFrameHotbarBars.OxygenLabelWidth, out float l, out float t, out float r, out float b);
                Glass("oxygen", "VisorFrameHotbarBars.PlaceBesideUtility and RowBox at 8 slots with a low charge's mark and a three-digit number",
                    "label width is the label's letters at DefaultAdvancePerCap; utility ink left from VisorHotbarBarRows", VisorFrameHotbarBars.NumberCap, l, t, r, b);
            });

            Try("perk row", () =>
            {
                VisorPerkRowModel.Place(0, 0f, 0f, VisorFrameLayout.TopLineShift, out float x0, out float y0);
                VisorPerkRowModel.Place(PerkSlots - 1, 0f, 0f, VisorFrameLayout.TopLineShift, out float x1, out float y1);
                float half = VisorPerkRowModel.Box / 2f;
                Glass("perk row", "VisorPerkRowModel.Place of the first and last of " + PerkSlots + " slots, a Box square each",
                    "the slot count: " + PerkSlots + " is the most the perk row's own rows place", double.NaN, x0 - half, Math.Min(y0, y1) - half, x1 + half, Math.Max(y0, y1) + half);
            });

            Try("contract card", () => Glass("contract card", "VisorContractCardTable.CoverLeft/Top/Right/Bottom", null,
                Math.Min(Math.Min(VisorContractCardTable.RowCap, VisorContractCardTable.SideCap), VisorContractCardTable.PlainCap),
                VisorContractCardTable.CoverLeft, VisorContractCardTable.CoverTop, VisorContractCardTable.CoverRight, VisorContractCardTable.CoverBottom));

            Try("moon card", () =>
            {
                double cap = double.MaxValue;
                for (int i = 0; i < 12; i++)
                    cap = Math.Min(cap, VisorMoonCardModel.Cap((VisorMoonCardPiece)i));
                Glass("moon card", "VisorMoonCardModel.CoverLeft/Top/Right/Bottom", null, cap,
                    VisorMoonCardModel.CoverLeft, VisorMoonCardModel.CoverTop, VisorMoonCardModel.CoverRight, VisorMoonCardModel.CoverBottom);
            });

            Try("control tips", () =>
            {
                ControlTipRow[] rows = VisorPlayerMenuWidth.WidestTips();
                var column = new VisorTipColumn();
                column.Set(rows, 0, rows.Length, VisorTipRows.Mono, VisorTipRows.Ellipsis, true);
                if (!column.Bounds(out float l, out float t, out float r, out float b))
                    throw new InvalidOperationException("no rows up");
                Glass("control tips", "VisorTipColumn.Bounds (ink plus CoverMargin) of VisorTipsTable.MaxRows rows of a label that fills LabelMaxWidth and a long key",
                    "the label and the key text are one long sample each; the model cuts them to its limits", VisorTipsTable.Label.Cap, l, t, r, b);
            });

            Try("pickup line", () =>
            {
                VisorInkSlots.Pickup(out float l, out float t, out float r, out float b);
                Glass("pickup line", "VisorInkSlots.Pickup: the whole slot; the scan total and the pickup line share it", null,
                    Math.Min(VisorFrameNoticeModel.PickupNameCap, VisorFrameNoticeModel.PickupValueCap), l, t, r, b);
            });

            Try("notice line", () =>
            {
                VisorInkSlots.Notice(out float l, out float t, out float r, out float b);
                Glass("notice line", "VisorInkSlots.Notice: the whole slot", null, VisorFrameNoticeModel.WarningCap, l, t, r, b);
            });

            Try("chat", () =>
            {
                var chat = new VisorChatModel();
                chat.SetLift(VisorChatModel.LiftRows(VisorRadarTable.ChatLimit));
                float right = VisorChatModel.TextStart + VisorChatModel.RowLimit + VisorChatModel.UnderlineReach;
                float left = VisorFrameFit.Edge(VisorFrameGroup.Chat);
                Glass("chat", "VisorChatModel lifted clear of the radar: the spine foot, the highest row at RowLimit and the typing underline's reach",
                    "the spine's halo reach (VisorFrameFit's chat edge); the right end is the typed row's underline end",
                    Math.Min(VisorChatModel.NameCap, VisorChatModel.TextCap), left, chat.Y(VisorChatModel.Slots, right) - VisorChatModel.TextCap, right, chat.SpineFootY);
            });

            Try("radar", () => Glass("radar", "VisorRadarTable Left, Right, Top and Bottom grown by CoverMargin", null, double.NaN,
                VisorRadarTable.Left - VisorRadarTable.CoverMargin, VisorRadarTable.Top - VisorRadarTable.CoverMargin,
                VisorRadarTable.Right + VisorRadarTable.CoverMargin, VisorRadarTable.Bottom + VisorRadarTable.CoverMargin));

            Try("report page", () =>
            {
                HudRoundEndState state = RoundEndState();
                VisorRoundEndPageModel page = RoundEndPage();
                page.SetReport(state);
                page.SetRowCount(12);
                for (int r = 0; r < 12; r++)
                    page.SetRow(r, r, "ABCDEFGHIJKLMNOPQRST", HudRoundEndState.StateAlive, "Notes: \n* Survived the shift: " + (r + 27) + " XP\n");
                page.SetLocalSlot(0);
                page.Arm(HudRoundEndPanel.Report, true);
                page.Step(5f, true, false, false);
                RoundEnd("report page", "VisorRoundEndPageModel cover of a 12-crew report with five footer cells", page, "crew names of 20 letters; one note a row");
            });

            Try("xp page", () =>
            {
                HudRoundEndState state = RoundEndState();
                state.RankLevel = 100;
                state.RankLevelXp = 4500;
                state.RankLevelSpan = 9000;
                state.RankGain = 120;
                VisorRoundEndPageModel page = RoundEndPage();
                page.SetXp(state);
                page.SetTokens(9);
                page.Arm(HudRoundEndPanel.XpRank, true);
                page.Step(5f, false, false, true);
                RoundEnd("xp page", "VisorRoundEndPageModel cover of the XP gauge and the token line", page, "level 100 and a gain of 120");
            });

            Try("fines page", () =>
            {
                HudRoundEndState state = RoundEndState();
                state.FinesLine = "2 casualties: -20%\n(1 bodies recovered)";
                state.FinesTotal = "DUE: $86";
                VisorRoundEndPageModel page = RoundEndPage();
                page.SetFines(state);
                page.Arm(HudRoundEndPanel.Fines, true);
                page.Step(5f, false, true, false);
                RoundEnd("fines page", "VisorRoundEndPageModel cover of the fines block", page, "the fines sample of the round end rows");
            });

            void RoundEnd(string name, string source, VisorRoundEndPageModel page, string estimate) =>
                Glass(name, source, estimate, VisorRoundEndTable.LabelCap, page.CoverLeft, page.CoverTop, page.CoverRight, page.CoverBottom);

            Try("quota banner", () =>
            {
                VisorQuotaBox days = QuotaDays().Layout.Cover, met = QuotaMet().Layout.Cover, quota = QuotaNew().Layout.Cover;
                Glass("quota banner", "VisorQuotaLayout.Cover: the union of the days banner, the met stamp with an overtime bonus and the new quota page",
                    "the samples' words; the widest banner is the union of three", VisorQuotaBannerTable.LabelCap,
                    Math.Min(days.Left, Math.Min(met.Left, quota.Left)), Math.Min(days.Top, Math.Min(met.Top, quota.Top)),
                    Math.Max(days.Right, Math.Max(met.Right, quota.Right)), Math.Max(days.Bottom, Math.Max(met.Bottom, quota.Bottom)));
            });

            Try("receipt", () =>
            {
                string[] names = { "Brass bell", "Gold bar", "Large axle", "Cash register", "V-type engine", "Painting", "Fancy lamp", "Coffee mug", "Flask", "Big bolt", "Toy robot", "Magnifying glass" };
                int[] counts = { 2, 1, 1, 1, 2, 1, 1, 3, 2, 2, 1, 1 };
                int[] values = { 112, 210, 42, 286, 176, 168, 128, 66, 36, 60, 92, 58 };
                var items = new List<DeskSaleItem>();
                for (int i = 0; i < names.Length; i++)
                {
                    for (int k = 0; k < counts[i]; k++)
                        items.Add(new DeskSaleItem(i + 1, 101 + i, names[i], true, values[i] / counts[i]));
                }

                var visor = new VisorDeskReceiptModel();
                visor.SetFont(Advance, Ellipsis);
                visor.Set(new DeskSaleSnapshot(items, 1f), "$1434");
                float m = VisorDeskReceiptTable.CoverMargin;
                Glass("receipt", "VisorDeskReceiptModel.Box of the 12-type sale (eight rows and +4 MORE) grown by CoverMargin", "the desk sale's own 12 sales",
                    Math.Min(VisorDeskReceiptTable.LabelCap, VisorDeskReceiptTable.CountCap), visor.BoxLeft - m, visor.BoxTop - m, visor.BoxRight + m, visor.BoxBottom + m);
            });

            Try("fired screen", () =>
            {
                var model = new VisorFiredModel();
                model.SetAdvance(Advance);
                model.SetFired("YOU ARE FIRED.", "You did not meet the profit quota in time\n\nDays on the job: 12\nScrap value collected: 2140\nDeaths: 3\nSteps taken: 18422");
                model.Step(true, 0f);
                VisorQuotaBox c = model.Layout.Cover;
                Glass("fired screen", "VisorFiredModel.Layout.Cover with the reason and the four stats", "the stats are vanilla's four lines", VisorQuotaBannerTable.LabelCap, c.Left, c.Top, c.Right, c.Bottom);
            });

            Try("loading text", () =>
            {
                float left = VisorFrameLayout.CentreX - VisorStartupTable.StatusMaxWidth / 2f, right = VisorFrameLayout.CentreX + VisorStartupTable.StatusMaxWidth / 2f;
                BaselineSpan(left, right, VisorStartupTable.FirstBaseline, out float firstTop, out _);
                BaselineSpan(left, right, VisorLoadingTextModel.SecondBaseline, out _, out float secondBottom);
                Glass("loading text", "VisorLoadingTextModel.Fit of both lines at VisorStartupTable.StatusMaxWidth, cap above the baseline", "both lines as wide as the status line is cut to",
                    VisorStartupTable.SecondCap, left, firstTop - VisorStartupTable.FirstCap, right, secondBottom);
            });

            Try("boot line", () =>
            {
                var boot = new VisorBootLineModel("Y4NGZ UI", "1.0.0");
                boot.SetAdvance(Advance);
                float top = float.MaxValue, bottom = float.MinValue;
                for (int i = 0; i <= 64; i++)
                {
                    float y = boot.BaselineY(boot.Left + (boot.Right - boot.Left) * i / 64f);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }

                Glass("boot line", "VisorBootLineModel from Left to Right, cap above the fitted baseline", "the name and version words of the boot line's own rows",
                    VisorStartupTable.FirstCap, boot.Left, top - VisorStartupTable.FirstCap, boot.Right, bottom);
            });

            Fixed("reticle", "VisorCrosshairModel's cursor ring and hold and the widest weapon reticle at the target's picture view, carried through the camera picture's plane",
                "the plane is the glass at rest with a helmet of vanilla's size; the reticle's unit is 2.844 design px per reticle unit; the tip row beside it is not boxed",
                (t, live, scale, pivot, fit) => ReticleBox(t, live));

            Fixed("player menu", "VisorPlayerMenuPlace.Update at Menu Scale 1 and the VisorPlayerMenuWidth width, with the gains of the HUD plane at the helmet's rest pose at frame point (CentreX, CentreY), bent by VisorMenuBendMap from the same probes",
                "the plane is the frame's chain at the target's helmet scale and the fit's factor, no turn; with the frame at its full size and no pull the menu stands at the stock width; the box is the bent outline's (top and bottom edges through the glass's bend, extremes across the width) with the flat rect and the map beside it",
                (t, live, scale, pivot, fit) => MenuBox(t, live, scale, pivot, fit, fit != null));

            return list;
        }

        // The outline's ink box through the lean about the anchor: its corners' y moves by shear times the distance from x.
        private static void SlotBox(float x, float y, float shear, float scale, float inkLeft, float inkRight, out float left, out float top, out float right, out float bottom)
        {
            left = x + scale * inkLeft;
            right = x + scale * inkRight;
            float high = y + scale * VisorHotbarBarRows.UtilityInkTop;
            float leftShift = shear * (left - x), rightShift = shear * (right - x);
            top = Math.Min(high + leftShift, high + rightShift);
            bottom = Math.Max(y + leftShift, y + rightShift);
        }

        // The highest and the lowest the loading text's baseline `below` px under the compass line runs between left and right.
        private static void BaselineSpan(float left, float right, float below, out float top, out float bottom)
        {
            VisorLoadingTextModel.Fit(left, right, below, out float midX, out float midY, out float slope, out float bend);
            top = float.MaxValue;
            bottom = float.MinValue;
            for (int i = 0; i <= 64; i++)
            {
                float dx = left + (right - left) * i / 64f - midX;
                float y = midY + slope * dx + bend * dx * dx;
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
            }
        }

        private static HudRoundEndState RoundEndState()
        {
            var state = new HudRoundEndState { RowCount = 0 };
            state.FooterCells.Add(new HudRoundEndFooterCell("COLLECTED", "366 / 628", null, false));
            state.FooterCells.Add(new HudRoundEndFooterCell("CONTRACT", "Retrieval", null, false));
            state.FooterCells.Add(new HudRoundEndFooterCell("RESULT", "Success", null, false));
            state.FooterCells.Add(new HudRoundEndFooterCell("BONUS", "$40", null, false));
            state.FooterCells.Add(new HudRoundEndFooterCell(HudRoundEndState.GradeLabel, "B", null, true));
            state.Grade = "B";
            state.RankLabel = "Employee";
            state.RankValue = "124 EXP";
            state.RankFill = 0.3f;
            state.RankGain = 14;
            return state;
        }

        private static VisorRoundEndPageModel RoundEndPage()
        {
            var page = new VisorRoundEndPageModel();
            page.SetAdvance(Advance);
            return page;
        }

        private static VisorQuotaBannerModel QuotaModel()
        {
            var model = new VisorQuotaBannerModel();
            model.SetAdvance(Advance);
            return model;
        }

        private const float QuotaShown = 0.65f; // vanilla's ProfitQuotaMet group alpha

        private static VisorQuotaBannerModel QuotaDays()
        {
            VisorQuotaBannerModel model = QuotaModel();
            VisorQuotaBannerModel.SplitDays("12 Days Left", out string count, out string caption);
            model.SetDaysLeft(count, caption);
            model.SetUrgent(true);
            model.Step(QuotaShown, true, false, 0f);
            return model;
        }

        private static VisorQuotaBannerModel QuotaMet()
        {
            VisorQuotaBannerModel model = QuotaModel();
            model.SetOvertime("Overtime bonus: $1,045");
            model.SetMet(true);
            model.Step(QuotaShown, false, false, 0f);
            return model;
        }

        private static VisorQuotaBannerModel QuotaNew()
        {
            VisorQuotaBannerModel model = QuotaModel();
            model.SetNewQuota("New profit quota:", "$1500");
            model.Step(QuotaShown, false, true, 0f);
            return model;
        }

        // The screen-fixed reticle: the camera picture's view at the target, the cursor's ring and hold and the widest weapon reticle
        // at it, in frame px of the camera picture's plane, then carried to the screen over that plane's map.
        private static double[] ReticleBox(ResolutionTarget t, float live)
        {
            t.Under(live, out double originX, out double originY, out double perX, out double perY);
            float left = (float)((t.PictureLeft - originX) / perX), right = (float)((t.PictureRight - originX) / perX);
            float top = (float)((t.PictureTop - originY) / perY), bottom = (float)((t.PictureBottom - originY) / perY);
            Vector2[] frame = { new Vector2(left, bottom), new Vector2(left, top), new Vector2(right, top), new Vector2(right, bottom) };
            Vector2[] screen =
            {
                new Vector2((float)t.PictureLeft, (float)(t.Height - t.PictureBottom)), new Vector2((float)t.PictureLeft, (float)(t.Height - t.PictureTop)),
                new Vector2((float)t.PictureRight, (float)(t.Height - t.PictureTop)), new Vector2((float)t.PictureRight, (float)(t.Height - t.PictureBottom)),
            };
            VisorPictureView.Of(frame, screen, out VisorPictureView view);

            const float designUnit = 1440f / 506.25f; // design px per reticle unit on a 1440-high screen
            float unitX = designUnit / view.GainX, unitY = designUnit / view.GainY;
            var strokes = new VisorFrameStrokes();
            float l = float.MaxValue, tp = float.MaxValue, r = float.MinValue, b = float.MinValue;

            void Grow()
            {
                if (!VisorCrosshairModel.InkBox(strokes, out float il, out float it, out float ir, out float ib))
                    return;
                l = Math.Min(l, il);
                tp = Math.Min(tp, it);
                r = Math.Max(r, ir);
                b = Math.Max(b, ib);
            }

            VisorCrosshairModel.Cursor(strokes, in view, PromptCursorState.Active, 1f, 0f, 0f, out _, out _);
            Grow();
            var segments = new ReticleSegment[ReticleGeometry.PoolSize];
            foreach (ReticleShape weapon in new[] { ReticleShape.Pistol, ReticleShape.Rifle, ReticleShape.Marksman, ReticleShape.Shotgun, ReticleShape.Stream, ReticleShape.Projectile })
            {
                int weapons = ReticleGeometry.BuildWeapon(weapon, 40f, segments, 0, true);
                int cues = ReticleGeometry.BuildTarget(ReticleShape.Interactable, 1f, 40f, segments, weapons);
                var reticle = new ReticleFrame(segments, weapon, weapons, ReticleShape.Interactable, cues, 1f, 1f, 40f, 40f, 0f, 1f, 1f);
                VisorCrosshairModel.Reticle(strokes, in view, unitX, unitY, in reticle);
                Grow();
            }

            if (!(r > l))
                throw new InvalidOperationException("no ink");
            return new[] { originX + l * perX, originY + tp * perY, originX + r * perX, originY + b * perY };
        }

        // The screen-fixed player menu at Menu Scale 1, `wide` at the width rule's width for the fit's pulls, else at the stock width
        // (MenuPlace). With no fit (the frame at its full size, no pull) the rows take it at the stock width: the rooms and the
        // reference meetings are measured against that rect, and the rule gives it wherever a pulled group comes that near. The box is
        // the bent outline (OutlineLength): the flat rect's top and bottom edge through VisorMenuBendMap, the product's map from the
        // same probes. The rule bends y only and is linear between the rim's columns, so its extremes across the width stand at the
        // panel's ends and at the rim columns between them.
        private static double[] MenuBox(ResolutionTarget t, float live, GlassVector scale, HelmetPivot pivot, Fit fit, bool wide)
        {
            MenuPlace(t, live, scale, pivot, fit, wide, out VisorPlayerMenuPlace place, out float width, out _, out VisorMenuBendMap map);
            double height = t.Height;
            double centreX = t.Width / 2.0 + place.PositionX * place.ScaleFactor;
            double centreY = height / 2.0 - place.PositionY * place.ScaleFactor;
            double halfWidth = width / 2.0 * place.ScaleFactor, halfHeight = VisorPlayerMenuPlace.PanelHeight / 2.0 * place.ScaleFactor;
            double left = centreX - halfWidth, top = centreY - halfHeight, right = centreX + halfWidth, bottom = centreY + halfHeight;
            double highest = double.MaxValue, lowest = double.MinValue;

            void At(double x)
            {
                highest = Math.Min(highest, height - map.BendY((float)x, (float)(height - top)));
                lowest = Math.Max(lowest, height - map.BendY((float)x, (float)(height - bottom)));
            }

            At(left);
            At(right);
            map.Columns((float)left, (float)right, out int first, out int last);
            for (int i = first; i <= last; i++)
                At(map.ColumnX(i));
            return new[] { left, highest, right, lowest, left, top, right, bottom, map.CentreX, map.CentreY, map.GainX, map.GainY, height };
        }

        // The menu's own rules fed the map of the HUD plane at the helmet's rest pose (the frame's chain at `scale` about `pivot` and
        // the fit's factor, no turn) at its centre frame point, as the attachment probes it: the width from VisorPlayerMenuWidth with
        // the fit's pulls when `wide`, else the stock width, and the place from VisorPlayerMenuPlace at that width.
        private static void MenuPlace(ResolutionTarget t, float live, GlassVector scale, HelmetPivot pivot, Fit fit, bool wide,
            out VisorPlayerMenuPlace place, out float width, out VisorFrameGroup binding, out VisorMenuBendMap map)
        {
            float factor = fit != null ? fit.Factor : 1f;
            float x = VisorPlayerMenuPlace.CentreX, y = VisorPlayerMenuPlace.CentreY;
            t.Frame(live, scale, x, y, out double mapX, out double mapY, factor, pivot);
            t.Frame(live, scale, x - 100f, y, out double leftX, out _, factor, pivot);
            t.Frame(live, scale, x + 100f, y, out double rightX, out _, factor, pivot);
            t.Frame(live, scale, x, y - 100f, out _, out double upY, factor, pivot);
            t.Frame(live, scale, x, y + 100f, out _, out double downY, factor, pivot);
            float gainX = (float)((rightX - leftX) / 200.0), gainY = (float)((downY - upY) / 200.0);
            binding = VisorFrameGroup.None;
            width = wide ? VisorPlayerMenuWidth.Target(gainX, gainY, fit.Pulls, out binding) : VisorPlayerMenuWidth.StockWidth;
            place = new VisorPlayerMenuPlace();
            place.Update((float)mapX, (float)(t.Height - mapY), gainX, gainY, width, t.Width, t.Height, 1f);
            if (!place.HasPlace)
                throw new InvalidOperationException("no place");
            if (VisorMenuBendMap.Classify(true, (float)mapX, (float)(t.Height - mapY), gainX, gainY, out map) != VisorMenuBendMapKind.Good)
                throw new InvalidOperationException("no map");
        }

        // RES-MENU-WIDTH: the width rule fed each target's rest map and live pulls, as MenuPlace feeds it, gives a width within
        // StockWidth and WidestWidth, on the quantum's grid, at every target and field of view, and the open menu at that width meets
        // no surface that shows with it where the menu at the stock width does not. Prints each target's width at the frame's own field
        // of view, the drawn px width at both widths and the surface that limits it.
        private static void MenuWidthRow(Action<bool, string> assert, List<ResolutionTarget> targets, List<Surface> surfaces,
            List<(int A, int B)> pairs, Fit[,] fits, double[,,][] boxes)
        {
            int menu = surfaces.FindIndex(s => s.Name == Menu);
            var outside = new List<string>();
            var fresh = new List<string>();
            var met = new MenuStats();
            var table = new StringBuilder("RES-MENU-WIDTH: target | W at FOV 66, units | drawn px wide at the stock width | at W | limited by");
            for (int ti = 0; ti < targets.Count; ti++)
            {
                ResolutionTarget t = targets[ti];
                for (int fi = 0; fi < ResolutionTarget.Fovs.Length; fi++)
                {
                    float fov = ResolutionTarget.Fovs[fi];
                    MenuPlace(t, t.Live(fov), t.HelmetScale(fov), HelmetPivot.Origin, fits[ti, fi], true, out VisorPlayerMenuPlace place, out float width,
                        out VisorFrameGroup binding, out _);
                    if (!(width >= VisorPlayerMenuWidth.StockWidth && width <= VisorPlayerMenuWidth.WidestWidth)
                        || (width - VisorPlayerMenuWidth.StockWidth) % VisorPlayerMenuWidth.Quantum != 0f)
                        outside.Add($"{t.Name} @ {fov:0.##}: {width}");

                    double[] stock = MenuBox(t, t.Live(fov), t.HelmetScale(fov), HelmetPivot.Origin, fits[ti, fi], false);
                    foreach ((int a, int b) in pairs)
                    {
                        int other = a == menu ? b : b == menu ? a : -1;
                        if (other < 0 || boxes[ti, fi, other] == null)
                            continue;
                        if (!Meet(boxes[ti, fi, menu], boxes[ti, fi, other], out double w, out double h) || Meet(stock, boxes[ti, fi, other], out _, out _))
                            continue;
                        if (BentPartner(surfaces, menu, other) != null)
                            met.Met(surfaces[other].Name, h);
                        else
                            fresh.Add($"{t.Name} @ {fov:0.##} W {width}: {surfaces[other].Name} {w:0.#} x {h:0.#} px");
                    }

                    if (fi == 0)
                    {
                        string limit = width + VisorPlayerMenuWidth.Quantum > VisorPlayerMenuWidth.WidestWidth ? "the widest width"
                            : binding == VisorFrameGroup.None ? "nothing" : GroupName(binding) + (width == VisorPlayerMenuWidth.StockWidth ? " (at the stock width)" : string.Empty);
                        table.Append($"\n  {t.Name} | {width:0} | {VisorPlayerMenuWidth.StockWidth * place.ScaleFactor:0.#} | {width * place.ScaleFactor:0.#} | {limit}");
                    }
                }
            }

            Console.WriteLine(table);
            assert(outside.Count == 0 && fresh.Count == 0 && met.MetHolds(WidthMet),
                $"RES-MENU-WIDTH: the width rule must give a width within {VisorPlayerMenuWidth.StockWidth} and {VisorPlayerMenuWidth.WidestWidth} units, a whole "
                + $"number of {VisorPlayerMenuWidth.Quantum}-unit quanta past the stock width, at every target "
                + $"and field of view (outside: {string.Join("; ", outside)}), and the open bent menu at it must meet no surface that shows with it where the bent menu at the "
                + $"stock width does not but the {string.Join(" and the ", BentPartners)}, in the cells and up to the depth pinned (accepted, {PinSlack} px of slack):{PinText(WidthMet)} "
                + $"it meets:{met.Mets()} ({fresh.Count} new: {string.Join("; ", fresh.GetRange(0, Math.Min(12, fresh.Count)))}).");
        }

        // The row name of a side group: the first surface the group moves.
        private static string GroupName(VisorFrameGroup group)
        {
            foreach (KeyValuePair<string, VisorFrameGroup> entry in Groups)
            {
                if (entry.Value == group)
                    return entry.Key;
            }

            return group.ToString();
        }

        // ---------------------------------------------------------------------------------------------------------- dump

        private static string Cell(double off) => off <= Px ? "0" : off.ToString("0.#");

        // A fitted cell, with the frame at its full size and no pull beside it where that box leaves the screen.
        private static string Cell(double off, double before) => before <= Px ? Cell(off) : Cell(off) + " (before " + Cell(before) + ")";

        private static void WriteDump(string path, List<ResolutionTarget> targets, List<Surface> surfaces, Fit[,] fits, double[,,][] boxes, double[,,][] before,
            List<Hit> hits, List<Meeting> meetings, List<(int A, int B)> pairs, Room[] rooms, PerformanceSet own, PerformanceSet eye, SortedSet<string> unmapped, List<string> unreached)
        {
            string full = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            var md = new StringBuilder();
            md.AppendLine("# Immersive frame at other screens");
            md.AppendLine();
            md.AppendLine("Screen px, y down. A cell is how far the surface's screen box leaves its screen as the frame fits it (0 inside, tolerance " + Px
                + " px), with the frame at its full size and no pull in brackets where that leaves it. Boxes: see the JSON beside this file.");
            md.AppendLine();

            md.AppendLine("## (a) Off-screen px at FOV " + ResolutionTarget.Fovs[0].ToString("0"));
            md.AppendLine();
            Header(md, surfaces);
            for (int ti = 0; ti < targets.Count; ti++)
            {
                md.Append("| ").Append(targets[ti].Name);
                for (int si = 0; si < surfaces.Count; si++)
                {
                    md.Append(" | ").Append(boxes[ti, 0, si] == null || before[ti, 0, si] == null ? "n/a"
                        : Cell(Off(boxes[ti, 0, si], targets[ti]), Off(before[ti, 0, si], targets[ti])));
                }

                md.AppendLine(" |");
            }

            md.AppendLine();
            md.AppendLine("Reference screen boxes (" + targets[0].Name + ", FOV " + ResolutionTarget.Fovs[0].ToString("0") + ", fitted): left, top, right, bottom.");
            md.AppendLine();
            md.AppendLine("| surface | kind | group | left | top | right | bottom | smallest cap, frame px |");
            md.AppendLine("|---|---|---|---|---|---|---|---|");
            for (int si = 0; si < surfaces.Count; si++)
            {
                double[] b = boxes[0, 0, si];
                md.Append("| ").Append(surfaces[si].Name).Append(" | ").Append(surfaces[si].ScreenFixed ? "screen-fixed" : "glass")
                    .Append(" | ").Append(surfaces[si].Group == VisorFrameGroup.None ? "-" : surfaces[si].Group.ToString());
                for (int k = 0; k < 4; k++)
                    md.Append(" | ").Append(b == null ? "n/a" : b[k].ToString("0.#"));
                md.AppendLine(" | " + (double.IsNaN(surfaces[si].SmallestCap) ? "-" : surfaces[si].SmallestCap.ToString("0.##")) + " |");
            }

            md.AppendLine();
            md.AppendLine("## (b) Worst off-screen px over all FOVs (" + string.Join(", ", Array.ConvertAll(ResolutionTarget.Fovs, f => f.ToString("0.##"))) + ")");
            md.AppendLine();
            Header(md, surfaces);
            for (int ti = 0; ti < targets.Count; ti++)
            {
                md.Append("| ").Append(targets[ti].Name);
                for (int si = 0; si < surfaces.Count; si++)
                {
                    double worst = 0, worstBefore = 0;
                    bool any = false;
                    for (int fi = 0; fi < ResolutionTarget.Fovs.Length; fi++)
                    {
                        if (boxes[ti, fi, si] == null || before[ti, fi, si] == null)
                            continue;
                        any = true;
                        worst = Math.Max(worst, Off(boxes[ti, fi, si], targets[ti]));
                        worstBefore = Math.Max(worstBefore, Off(before[ti, fi, si], targets[ti]));
                    }

                    md.Append(" | ").Append(any ? Cell(worst, worstBefore) : "n/a");
                }

                md.AppendLine(" |");
            }

            md.AppendLine();
            md.AppendLine("## (c) Overlaps between surfaces that show together (" + meetings.Count + ")");
            md.AppendLine();
            md.AppendLine("| target | FOV | surfaces | overlap w x h, px | |");
            md.AppendLine("|---|---|---|---|---|");
            foreach (Meeting m in meetings)
            {
                string label = m.OnReference ? "reference" : m.Rule == Accept.Performance ? "RES-PERF" : m.Rule == Accept.BentMenu ? "bent menu" : "new";
                md.AppendLine($"| {targets[m.Target].Name} | {ResolutionTarget.Fovs[m.Fov]:0.##} | {surfaces[m.A].Name} / {surfaces[m.B].Name} | {m.Width:0.#} x {m.Height:0.#} "
                    + $"| {label} |");
            }

            md.AppendLine();
            md.AppendLine("## (d) Targets at FOV " + ResolutionTarget.Fovs[0].ToString("0"));
            md.AppendLine();
            md.AppendLine("| target | render | camera aspect | picture left, top, right, bottom | UI FOV | helmet scale x, y | gx | gy | frame span x, y (px) |");
            md.AppendLine("|---|---|---|---|---|---|---|---|---|");
            foreach (ResolutionTarget t in targets)
            {
                float fov = ResolutionTarget.Fovs[0];
                Gains(t, fov, true, out double gx, out double gy);
                t.Frame(fov, true, 0f, 0f, out double x0, out double y0);
                t.Frame(fov, true, 2560f, 1440f, out double x1, out double y1);
                GlassVector scale = t.HelmetScale(fov);
                md.AppendLine($"| {t.Name} | {t.Render} | {t.Aspect:0.####} | {t.PictureLeft:0.#}, {t.PictureTop:0.#}, {t.PictureRight:0.#}, {t.PictureBottom:0.#} | {t.UiFov:0.##} | {scale.X:0.####}, {scale.Y:0.####} | {gx:0.####} | {gy:0.####} | {x0:0.#}..{x1:0.#}, {y0:0.#}..{y1:0.#} |");
            }

            md.AppendLine();
            md.AppendLine("## (e) The fit at FOV " + ResolutionTarget.Fovs[0].ToString("0"));
            md.AppendLine();
            md.AppendLine("Pulls in screen px (positive right). The compass baseline's gap below the helmet's brow and the hotbar's gap above its chin at frame x 1280, screen px, "
                + "the helmet at its full size. The smallest cap: the smallest text cap of the glass surfaces, screen px.");
            md.AppendLine();
            md.Append("| target | shown frame x, y | factor");
            for (int g = 0; g < VisorFrameFit.Groups; g++)
                md.Append(" | ").Append((VisorFrameGroup)g);
            md.AppendLine(" | compass below brow | hotbar above chin | smallest cap |");
            md.Append("|---|---|---");
            for (int g = 0; g < VisorFrameFit.Groups; g++)
                md.Append("|---");
            md.AppendLine("|---|---|---|");
            VisorFrameHotbarModel row = VisorHotbarBarRows.Row(VisorFrameHotbarModel.MaxSlots, 0, true);
            float hotbarBottom = VisorFrameRim.ChinY(1280f) - VisorFrameLayout.HotbarGap * row.Scale;
            double smallestCap = double.MaxValue;
            foreach (Surface s in surfaces)
            {
                if (!s.ScreenFixed && !double.IsNaN(s.SmallestCap))
                    smallestCap = Math.Min(smallestCap, s.SmallestCap);
            }

            for (int ti = 0; ti < targets.Count; ti++)
            {
                ResolutionTarget t = targets[ti];
                Fit f = fits[ti, 0];
                float fov = ResolutionTarget.Fovs[0];
                Gains(t, fov, true, out double gx, out double gy);
                md.Append($"| {t.Name} | {f.Left:0.#}..{f.Right:0.#}, {f.Top:0.#}..{f.Bottom:0.#} | {f.Factor:0.####}");
                for (int g = 0; g < VisorFrameFit.Groups; g++)
                    md.Append(" | ").Append((f.Pulls[g] * gx * f.Factor).ToString("0.#"));
                t.Frame(fov, true, 1280f, VisorFrameLayout.CompassBaseY(1280f), out _, out double compass, f.Factor);
                t.Frame(fov, true, 1280f, VisorFrameRim.BrowY(1280f), out _, out double brow);
                t.Frame(fov, true, 1280f, hotbarBottom, out _, out double hotbar, f.Factor);
                t.Frame(fov, true, 1280f, VisorFrameRim.ChinY(1280f), out _, out double chin);
                md.AppendLine($" | {compass - brow:0.#} | {chin - hotbar:0.#} | {smallestCap * gy * f.Factor:0.#} |");
            }

            md.AppendLine();
            md.AppendLine("## (f) Rooms on the reference screen (frame px)");
            md.AppendLine();
            md.AppendLine("| group | side | outer ink edge | room | measured | measured against | named neighbour |");
            md.AppendLine("|---|---|---|---|---|---|---|");
            for (int g = 0; g < VisorFrameFit.Groups; g++)
            {
                var group = (VisorFrameGroup)g;
                md.AppendLine($"| {group} | {(VisorFrameFit.IsLeft(group) ? "left" : "right")} | {VisorFrameFit.Edge(group):0.##} | {VisorFrameFit.Room(group):0.0} | {rooms[g].Reach:0.###} "
                    + $"| {(rooms[g].Neighbour < 0 ? "-" : surfaces[rooms[g].Neighbour].Name)} | {RowName(VisorFrameFit.Neighbour(group))} |");
            }

            ResolutionTarget native = Find(targets, "2560x1440 LCU");
            md.AppendLine();
            md.AppendLine("## (g) Performance FOV");
            md.AppendLine();
            md.AppendLine("The performance plugin's setting on " + native.Name + ": at rest the live FOV is the setting over vanilla's 66, sprinting the setting + 2 over "
                + "vanilla's 68. Lift: how far up the frame point at the picture's centre lands against the helmet at scale 1, screen px.");
            md.AppendLine("The eye columns are the same with a Performance that also moves the target point, so the visor scales about the eye; the other columns scale it about its own origin.");
            md.AppendLine();
            md.AppendLine("| setting | rest lift | rest factor | sprint lift | sprint factor | eye rest lift | eye rest factor | eye sprint lift | eye sprint factor |");
            md.AppendLine("|---|---|---|---|---|---|---|---|---|");
            foreach (float setting in new[] { 67f, 68f, 70f, 75f, 80f, 90f, 100f, 110f })
            {
                md.Append($"| {setting:0}");
                var eyeColumns = new StringBuilder();
                foreach (float vanilla in new[] { 66f, 68f })
                {
                    float live = setting + vanilla - 66f;
                    GlassVector scale = native.HelmetScale(live, vanilla);
                    native.Frame(live, native.HelmetScale(live, live), VisorGlassPoseModel.OriginX, VisorGlassPoseModel.OriginY, out _, out double still);
                    foreach (HelmetPivot pivot in new[] { HelmetPivot.Origin, HelmetPivot.Eye })
                    {
                        native.Frame(live, scale, VisorGlassPoseModel.OriginX, VisorGlassPoseModel.OriginY, out _, out double lifted, 1f, pivot);
                        var fit = new Fit();
                        native.Span(live, scale, out fit.Left, out fit.Right, out fit.Top, out fit.Bottom, pivot);
                        VisorFrameFit.Solve(fit.Left, fit.Right, fit.Top, fit.Bottom, out fit.Factor, fit.Pulls);
                        (pivot == HelmetPivot.Origin ? md : eyeColumns).Append($" | {still - lifted:0.#} | {fit.Factor:0.####}");
                    }
                }

                md.AppendLine(eyeColumns.ToString() + " |");
            }

            md.AppendLine();
            md.AppendLine("## (h) Frame against helmet (RES-FIT)");
            md.AppendLine();
            md.AppendLine("At FOV " + ReferenceFov.ToString("0") + ", screen px across: the span of the rim's end samples on the frame with the helmet's scale and without it, "
                + "the helmet's own rim ends, and each frame span's miss against the helmet's.");
            md.AppendLine();
            md.AppendLine("| target | rim | frame with the helmet's scale | frame without it | helmet | miss with, % | miss without, % |");
            md.AppendLine("|---|---|---|---|---|---|---|");
            foreach (RimSpan s in RimSpans(targets))
                md.AppendLine($"| {s.Target} | {s.Rim} | {s.Frame:0.0} | {s.Plain:0.0} | {s.Helmet:0.0} | {s.Miss * 100:0.###} | {s.PlainMiss * 100:0.##} |");

            md.AppendLine();
            md.AppendLine("## (i) First performance setting that meets the reticle (Y4NGZPerformance 0.2.18 and older)");
            md.AppendLine();
            md.AppendLine("The first setting from 67 to 110, the visor scaled about its own origin, at which the fitted frame's notice line, pickup line or hotbar "
                + "meets the reticle, at rest and sprinting; none when it never does.");
            md.AppendLine();
            md.AppendLine("| target | at rest | sprinting |");
            md.AppendLine("|---|---|---|");
            for (int ti = 0; ti < targets.Count; ti++)
                md.AppendLine($"| {targets[ti].Name} | {Setting(own.FirstReticle[ti, 0])} | {Setting(own.FirstReticle[ti, 1])} |");

            md.AppendLine();
            md.AppendLine("## (j) The eye-pivot set");
            md.AppendLine();
            md.AppendLine("Performance settings " + SetFirstSetting + " to " + SetLastSetting + " at rest (vanilla 66, live the setting) and sprinting (vanilla 68, live the setting + 2) "
                + "with the visor scaled about the eye. Per target over all " + eye.CellsPerTarget + " cells: boxes outside the screen, new overlaps (not on the reference), "
                + "the smallest factor and the largest pull difference against the matching vanilla point, frame px.");
            md.AppendLine();
            md.AppendLine("| target | boxes outside | new overlaps | worst factor | worst pull difference |");
            md.AppendLine("|---|---|---|---|---|");
            for (int ti = 0; ti < targets.Count; ti++)
                md.AppendLine($"| {targets[ti].Name} | {eye.Outside[ti]} | {eye.Fresh[ti]} | {eye.WorstFactor[ti]:0.####} | {eye.WorstPull[ti]:0.###} |");

            md.AppendLine();
            md.AppendLine("## (k) Overlaps in the Performance set, both pivots");
            md.AppendLine();
            md.AppendLine("Overlaps of two surfaces that show together and do not meet on the reference, over settings " + SetFirstSetting + " to " + SetLastSetting
                + " with the visor scaled about the eye and about its own origin (Y4NGZPerformance 0.2.18 and older), at rest and "
                + "sprinting, but, about its own origin, RES-PERF's pairs from setting " + PerformanceFrom.ToString("0") + " on. One line per target, pair, pivot and state: "
                + "the settings where it meets and the widest and the tallest size.");
            md.AppendLine();
            md.AppendLine("| target | surfaces | pivot | state | settings | widest x tallest, px |");
            md.AppendLine("|---|---|---|---|---|---|");
            foreach (PerformanceSet set in new[] { own, eye })
            {
                foreach (OverlapLine line in OverlapLines(set))
                {
                    md.AppendLine($"| {targets[line.Target].Name} | {surfaces[line.A].Name} / {surfaces[line.B].Name} | {(set.Pivot == HelmetPivot.Eye ? "eye" : "own origin")} "
                        + $"| {(line.Sprint ? "sprinting" : "at rest")} | {Ranges(line.Settings)} | {line.Width:0.#} x {line.Height:0.#} |");
                }
            }

            md.AppendLine();
            md.AppendLine("Fixture elements not mapped to a surface: " + (unmapped.Count == 0 ? "none" : string.Join(", ", unmapped)));
            md.AppendLine();
            md.AppendLine("Surfaces that could not be built or measured: " + (unreached.Count == 0 ? "none" : string.Join("; ", unreached)));
            File.WriteAllText(full, md.ToString());

            using (FileStream stream = File.Create(Path.ChangeExtension(full, ".json")))
            using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
            {
                json.WriteStartObject();
                json.WriteStartArray("surfaces");
                for (int si = 0; si < surfaces.Count; si++)
                {
                    Surface s = surfaces[si];
                    json.WriteStartObject();
                    json.WriteString("name", s.Name);
                    json.WriteString("kind", s.ScreenFixed ? "screen-fixed" : "glass");
                    json.WriteString("source", s.Source);
                    if (s.Estimate == null)
                        json.WriteNull("estimate");
                    else
                        json.WriteString("estimate", s.Estimate);
                    json.WritePropertyName("smallestCapFramePx");
                    Num(json, s.SmallestCap);
                    json.WriteStartArray("pictures");
                    foreach (string picture in s.Pictures)
                        json.WriteStringValue(picture);
                    json.WriteEndArray();
                    json.WritePropertyName("frameBox");
                    if (s.ScreenFixed)
                        json.WriteNullValue();
                    else
                        BoxValue(json, new double[] { s.Left, s.Top, s.Right, s.Bottom });
                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteStartArray("targets");
                for (int ti = 0; ti < targets.Count; ti++)
                {
                    ResolutionTarget t = targets[ti];
                    json.WriteStartObject();
                    json.WriteString("name", t.Name);
                    json.WriteNumber("width", t.Width);
                    json.WriteNumber("height", t.Height);
                    json.WriteString("render", t.Render);
                    json.WritePropertyName("cameraAspect");
                    Num(json, t.Aspect);
                    json.WritePropertyName("picture");
                    BoxValue(json, new[] { t.PictureLeft, t.PictureTop, t.PictureRight, t.PictureBottom });
                    json.WritePropertyName("uiFov");
                    Num(json, t.UiFov);
                    json.WriteStartArray("fovs");
                    for (int fi = 0; fi < ResolutionTarget.Fovs.Length; fi++)
                    {
                        float fov = ResolutionTarget.Fovs[fi];
                        json.WriteStartObject();
                        json.WriteNumber("fov", fov);
                        json.WriteNumber("liveFov", t.Live(fov));
                        Gains(t, fov, true, out double gx, out double gy);
                        json.WritePropertyName("gx");
                        Num(json, gx);
                        json.WritePropertyName("gy");
                        Num(json, gy);
                        GlassVector scale = t.HelmetScale(fov);
                        json.WritePropertyName("helmetScale");
                        BoxValue(json, new double[] { scale.X, scale.Y, scale.Z });
                        Fit fit = fits[ti, fi];
                        json.WritePropertyName("shownFrame");
                        BoxValue(json, new double[] { fit.Left, fit.Top, fit.Right, fit.Bottom });
                        json.WritePropertyName("factor");
                        Num(json, fit.Factor);
                        json.WritePropertyName("pullsFramePx");
                        BoxValue(json, Array.ConvertAll(fit.Pulls, p => (double)p));
                        FramePoint(json, "frame0", t, fov, 0f, 0f);
                        FramePoint(json, "frameCentre", t, fov, 1280f, 720f);
                        FramePoint(json, "frameEnd", t, fov, 2560f, 1440f);
                        FramePoint(json, "brow1280", t, fov, 1280f, VisorFrameRim.BrowY(1280f));
                        FramePoint(json, "chin1280", t, fov, 1280f, VisorFrameRim.ChinY(1280f));
                        json.WriteStartObject("screenFixed");
                        for (int si = 0; si < surfaces.Count; si++)
                        {
                            if (!surfaces[si].ScreenFixed)
                                continue;
                            json.WritePropertyName(surfaces[si].Name);
                            BoxValue(json, boxes[ti, fi, si]);
                        }

                        json.WritePropertyName(Menu + " stock");
                        BoxValue(json, MenuBox(t, t.Live(fov), t.HelmetScale(fov), HelmetPivot.Origin, fit, false));
                        json.WriteEndObject();
                        json.WriteEndObject();
                    }

                    json.WriteEndArray();
                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteStartArray("unmappedElements");
                foreach (string element in unmapped)
                    json.WriteStringValue(element);
                json.WriteEndArray();
                json.WriteStartArray("unreached");
                foreach (string why in unreached)
                    json.WriteStringValue(why);
                json.WriteEndArray();
                json.WriteEndObject();
            }

            Console.WriteLine("RES: wrote the resolution table to " + full + " and " + Path.ChangeExtension(full, ".json") + " (" + hits.Count + " boxes outside, " + meetings.Count + " overlaps).");
        }

        private static void Header(StringBuilder md, List<Surface> surfaces)
        {
            md.Append("| target");
            foreach (Surface s in surfaces)
                md.Append(" | ").Append(s.Name);
            md.AppendLine(" |");
            md.Append("|---");
            foreach (Surface _ in surfaces)
                md.Append("|---");
            md.AppendLine("|");
        }

        private static void Num(Utf8JsonWriter json, double value)
        {
            if (double.IsFinite(value))
                json.WriteNumberValue(Math.Round(value, 3));
            else
                json.WriteNullValue();
        }

        private static void BoxValue(Utf8JsonWriter json, double[] box)
        {
            if (box == null)
            {
                json.WriteNullValue();
                return;
            }

            json.WriteStartArray();
            foreach (double v in box)
                Num(json, v);
            json.WriteEndArray();
        }

        private static void FramePoint(Utf8JsonWriter json, string name, ResolutionTarget t, float fov, float x, float y)
        {
            t.Frame(fov, true, x, y, out double sx, out double sy);
            json.WritePropertyName(name);
            BoxValue(json, new[] { sx, sy });
        }
    }
}
