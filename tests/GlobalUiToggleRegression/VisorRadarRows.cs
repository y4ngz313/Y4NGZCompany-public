using System;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The visor radar's engine-free rules (<see cref="VisorRadarTable"/>, <see cref="VisorRadarModel"/>): the ring's place
    /// on the frame chat's foot and the chat's limit beside it, the mark each of Upgrades' marker names draws, where a
    /// marker lands and which way the self chevron points, the appear and disappear, when the radar and its picture show, and how the
    /// stock picture becomes ink. The expected numbers are picture U1's own.
    /// </summary>
    internal static class VisorRadarRows
    {
        private const float Tolerance = 1e-3f;

        internal static void Run(Action<bool, string> assert)
        {
            RingSitsOnTheChatFoot(assert);
            ChatClearsTheRing(assert);
            MarkerNamesPickTheirMarks(assert);
            OtherNamesDrawADot(assert);
            MarkersLandInTheRing(assert);
            SelfChevronFollowsTheHeading(assert);
            TimelineStartsHidden(assert);
            AppearRunsQuietRingSweepContent(assert);
            AppearEndsSteady(assert);
            DisappearRunsToDone(assert);
            ReversalsRunBackFromWhereTheyAre(assert);
            DurationsAndBadTimes(assert);
            WantedMirrorsTheStockRadar(assert);
            PictureFollowsTheStockPicture(assert);
            ConverterTurnsThePictureIntoInk(assert);
            CurvePassesItsKnots(assert);
            DiscMaskCutsTheCorners(assert);
            ChatClearsTheRingOnAppear(assert);
            ChatClearsTheRingThroughReversals(assert);
        }

        // VR-G1: the ring is 130 stock units across on the Expand canvas, 19 px of 1080 in, its foot on the chat's.
        private static void RingSitsOnTheChatFoot(Action<bool, string> assert)
        {
            assert(Near(VisorRadarTable.Diameter, 369.778f, 0.01f) && Near(VisorRadarTable.Radius, 184.889f, 0.01f),
                $"VR-G1 the ring is 369.78 frame px across (got {VisorRadarTable.Diameter})");
            assert(Near(VisorRadarTable.Left, 25.333f, 0.01f) && Near(VisorRadarTable.Right, 395.111f, 0.01f),
                $"VR-G1 the ring spans x 25.33 .. 395.11 (got {VisorRadarTable.Left} .. {VisorRadarTable.Right})");
            assert(Near(VisorRadarTable.Bottom, VisorChatModel.SpineBottomY, Tolerance),
                $"VR-G1 the ring's foot is the frame chat's lowest ink at home (got {VisorRadarTable.Bottom}, chat {VisorChatModel.SpineBottomY})");
            assert(Near(VisorRadarTable.Top, 977.869f, 0.01f),
                $"VR-G1 the ring's top is y 977.87 (got {VisorRadarTable.Top})");
            assert(Near(VisorRadarTable.CentreX, 210.222f, 0.01f) && Near(VisorRadarTable.CentreY, 1162.758f, 0.01f),
                $"VR-G1 the ring's centre is (210.22, 1162.76) (got ({VisorRadarTable.CentreX}, {VisorRadarTable.CentreY}))");
        }

        // VR-G2: while the radar holds the corner the chat's ink stays 24 px of the design (over 0.9846) above the ring.
        private static void ChatClearsTheRing(Action<bool, string> assert)
        {
            assert(Near(VisorRadarTable.ChatLimit, 953.494f, 0.01f),
                $"VR-G2 the chat's limit beside the radar is y 953.49 (got {VisorRadarTable.ChatLimit})");
            assert(Near(VisorRadarTable.Top - VisorRadarTable.ChatLimit, 24f / 0.9846f, Tolerance),
                $"VR-G2 the limit is 24 / 0.9846 px above the ring (got {VisorRadarTable.Top - VisorRadarTable.ChatLimit})");
            assert(VisorChatModel.LiftRows(VisorRadarTable.ChatLimit) > 0f,
                $"VR-G2 the limit lifts the chat (rows {VisorChatModel.LiftRows(VisorRadarTable.ChatLimit)})");
        }

        // VR-M1: each of Upgrades' eight marker names draws its own mark; only the enemy's is in the warning colour.
        private static void MarkerNamesPickTheirMarks(Action<bool, string> assert)
        {
            Expect(assert, "VR-M1", "Y4NGZ_MinimapMarker_Self", VisorRadarMark.Self);
            Expect(assert, "VR-M1", "Y4NGZ_MinimapMarker_Teammate", VisorRadarMark.Teammate);
            Expect(assert, "VR-M1", "Y4NGZ_MinimapMarker_Ship", VisorRadarMark.Ship);
            Expect(assert, "VR-M1", "Y4NGZ_MinimapMarker_EntranceMain", VisorRadarMark.EntranceMain);
            Expect(assert, "VR-M1", "Y4NGZ_MinimapMarker_EntranceFire", VisorRadarMark.EntranceFire);
            Expect(assert, "VR-M1", "Y4NGZ_MinimapMarker_Camera", VisorRadarMark.Camera);
            Expect(assert, "VR-M1", "Y4NGZ_MinimapMarker_Objective", VisorRadarMark.Objective);
            Expect(assert, "VR-M1", "Y4NGZ_MinimapMarker_Enemy", VisorRadarMark.Enemy);

            foreach (VisorRadarMark mark in Enum.GetValues(typeof(VisorRadarMark)))
            {
                VisorRadarMarkStyle style = VisorRadarTable.Style(mark);
                assert(style.Warning == (mark == VisorRadarMark.Enemy),
                    $"VR-M1 only the enemy's mark is in the warning colour ({mark}: {style.Warning})");
                assert(style.Size > 0f && style.Level > 0f && style.Level <= 1f,
                    $"VR-M1 {mark} draws at a size and a level in 0..1 (size {style.Size}, level {style.Level})");
            }

            VisorRadarMarkStyle fire = VisorRadarTable.Style(VisorRadarMark.EntranceFire);
            VisorRadarMarkStyle main = VisorRadarTable.Style(VisorRadarMark.EntranceMain);
            assert(fire.Size < main.Size && fire.Level < main.Level,
                $"VR-M1 a fire exit's diamond is smaller and fainter than the main entrance's ({fire.Size}/{fire.Level} vs {main.Size}/{main.Level})");
        }

        // VR-M2: an unknown, empty or missing name, or another case, draws the plain dot.
        private static void OtherNamesDrawADot(Action<bool, string> assert)
        {
            Expect(assert, "VR-M2", "Y4NGZ_MinimapMarker_Unknown", VisorRadarMark.Dot);
            Expect(assert, "VR-M2", "y4ngz_minimapmarker_self", VisorRadarMark.Dot);
            Expect(assert, "VR-M2", string.Empty, VisorRadarMark.Dot);
            Expect(assert, "VR-M2", null, VisorRadarMark.Dot);

            VisorRadarMarkStyle dot = VisorRadarTable.Style(VisorRadarMark.Dot);
            assert(Near(dot.Size, 3f, Tolerance) && Near(dot.Level, 0.85f, Tolerance) && dot.Stroke == 0f,
                $"VR-M2 the plain dot is filled, radius 3 at 0.85 (got {dot.Size}, {dot.Stroke}, {dot.Level})");
        }

        // VR-P1: a marker's share of its layer (centre origin, y up) lands at the same share of the ring's box (y down);
        // one past the ring less 7 px, or on a layer with no size, is not drawn.
        private static void MarkersLandInTheRing(Action<bool, string> assert)
        {
            bool centre = VisorRadarModel.Place(0f, 0f, 120f, 120f, out float x, out float y);
            assert(centre && Near(x, VisorRadarTable.CentreX, Tolerance) && Near(y, VisorRadarTable.CentreY, Tolerance),
                $"VR-P1 the layer's centre lands on the ring's centre (got {centre} ({x}, {y}))");

            bool up = VisorRadarModel.Place(0f, 50f, 120f, 120f, out x, out y);
            float expectedY = VisorRadarTable.Top + (1f - (50f / 120f + 0.5f)) * VisorRadarTable.Diameter;
            assert(up && Near(x, VisorRadarTable.CentreX, Tolerance) && Near(y, expectedY, Tolerance) && y < VisorRadarTable.CentreY,
                $"VR-P1 a marker above the layer's centre lands above the ring's, at its share of the box (got {up} ({x}, {y}), expected y {expectedY})");

            bool left = VisorRadarModel.Place(-30f, 0f, 120f, 120f, out x, out _);
            assert(left && Near(x, VisorRadarTable.CentreX - 0.25f * VisorRadarTable.Diameter, Tolerance),
                $"VR-P1 a marker a quarter of the layer left lands a quarter of the ring left (got {left}, x {x})");

            assert(!VisorRadarModel.Place(0f, 60f, 120f, 120f, out _, out _),
                "VR-P1 a marker on the layer's top edge (on the ring) is not drawn");
            assert(!VisorRadarModel.Place(60f, 60f, 120f, 120f, out _, out _),
                "VR-P1 a marker in the layer's corner (outside the ring) is not drawn");

            float reach = VisorRadarTable.Radius - VisorRadarTable.MarkInset;
            float inside = (reach - 0.5f) / VisorRadarTable.Diameter * 120f;
            float outside = (reach + 0.5f) / VisorRadarTable.Diameter * 120f;
            assert(VisorRadarModel.Place(inside, 0f, 120f, 120f, out _, out _) && !VisorRadarModel.Place(outside, 0f, 120f, 120f, out _, out _),
                "VR-P1 the farthest drawn marker is the ring's radius less 7 px from its centre");

            assert(!VisorRadarModel.Place(0f, 0f, 0f, 120f, out _, out _) && !VisorRadarModel.Place(0f, 0f, 120f, float.NaN, out _, out _)
                && !VisorRadarModel.Place(float.NaN, 0f, 120f, 120f, out _, out _),
                "VR-P1 a layer with no size, or a point that is not a number, draws no mark");
        }

        // VR-P2: the self chevron's tip points along the turn Upgrades sets (minus the yaw): 0 up, -90 (or 270) right.
        private static void SelfChevronFollowsTheHeading(Action<bool, string> assert)
        {
            HeadingIs(assert, 0f, 0f, -1f, "up");
            HeadingIs(assert, -90f, 1f, 0f, "right");
            HeadingIs(assert, 270f, 1f, 0f, "right");
            HeadingIs(assert, 90f, -1f, 0f, "left");
            HeadingIs(assert, 180f, 0f, 1f, "down");

            var points = new float[8];
            VisorRadarModel.Chevron(100f, 100f, -90f, points);
            assert(Near(points[0], 109f, Tolerance) && Near(points[1], 100f, Tolerance),
                $"VR-P2 the chevron's tip is 9 px ahead (got ({points[0]}, {points[1]}))");
            assert(Near(points[4], 97.5f, Tolerance) && Near(points[5], 100f, Tolerance),
                $"VR-P2 the chevron's notch is 2.5 px behind (got ({points[4]}, {points[5]}))");
            assert(Near(points[2], 94f, Tolerance) && Near(points[3], 106f, Tolerance)
                && Near(points[6], 94f, Tolerance) && Near(points[7], 94f, Tolerance),
                $"VR-P2 the chevron's wings are 6 px back and 6 px aside (got ({points[2]}, {points[3]}) and ({points[6]}, {points[7]}))");
        }

        // VR-T1: hidden at rest; wanted, its first step only takes the chat's corner (the chat reads it a frame later) and
        // the appear runs from the next step by that step's whole time.
        private static void TimelineStartsHidden(Action<bool, string> assert)
        {
            var timeline = new VisorRadarTimeline();
            assert(timeline.Progress == 0f && !timeline.Draws && !timeline.HoldsCorner && timeline.Done,
                "VR-T1 a new radar is hidden, holds no corner and is done");
            assert(timeline.RingArc == 0f && timeline.SweepLevel == 0f && timeline.Content == 0f,
                "VR-T1 a hidden radar draws no ring, sweep or content");

            timeline.Step(0.1f, true);
            assert(timeline.HoldsCorner && timeline.Progress == 0f && !timeline.Draws && !timeline.Done,
                $"VR-T1 the step the radar is first wanted takes the chat's corner and moves nothing (p {timeline.Progress})");
            timeline.Step(0.1f, true);
            assert(Near(timeline.Progress, 0.1f / VisorRadarTable.AppearSeconds, 1e-6f) && timeline.HoldsCorner,
                $"VR-T1 from the next step the appear runs by the whole step (p {timeline.Progress})");
        }

        // VR-T2: the appear: its first 0.33 quiet (the chat clears the corner), then the ring draws on, the sweep runs out,
        // the picture and the marks come up.
        private static void AppearRunsQuietRingSweepContent(Action<bool, string> assert)
        {
            VisorRadarTimeline quiet = At(0.32f);
            assert(!quiet.Draws && quiet.RingArc == 0f && quiet.HoldsCorner,
                $"VR-T2 within the first 0.33 of the appear nothing draws (draws {quiet.Draws}, arc {quiet.RingArc})");
            VisorRadarTimeline begun = At(0.34f);
            assert(begun.Draws && begun.RingArc > 0f && begun.RingArc < 0.1f,
                $"VR-T2 just past 0.33 the ring begins (arc {begun.RingArc})");

            VisorRadarTimeline ring = At(0.40f);
            float rest = 1f - 0.07f / 0.37f;
            assert(ring.Draws && Near(ring.RingArc, 1f - rest * rest * rest, Tolerance) && ring.SweepLevel < Tolerance && ring.Content == 0f,
                $"VR-T2 at 0.40 the ring is out-cubic 0.07 / 0.37 of the way on, before the sweep and content (arc {ring.RingArc}, sweep {ring.SweepLevel}, content {ring.Content})");

            VisorRadarTimeline middle = At(0.70f);
            assert(Near(middle.RingArc, 1f, Tolerance), $"VR-T2 at 0.70 the ring is whole (arc {middle.RingArc})");
            assert(Near(middle.SweepLevel, 0.6f, Tolerance) && Near(middle.SweepRadius, 0.5f * (VisorRadarTable.Radius - 1.5f), 0.01f),
                $"VR-T2 at 0.70 the sweep is halfway out at its peak level 0.6 (level {middle.SweepLevel}, radius {middle.SweepRadius})");
            assert(Near(middle.Content, 1f / 3f, Tolerance), $"VR-T2 at 0.70 the content is a third up (got {middle.Content})");
        }

        // VR-T3: at the end of the appear the ring is whole, the sweep gone and the content full, and it stays so.
        private static void AppearEndsSteady(Action<bool, string> assert)
        {
            VisorRadarTimeline timeline = Shown();
            timeline.Step(5f, true);
            assert(timeline.Progress == 1f && timeline.RingArc == 1f && timeline.SweepLevel == 0f && timeline.Content == 1f,
                $"VR-T3 a shown radar is steady: whole ring, no sweep, full content (p {timeline.Progress}, sweep {timeline.SweepLevel}, content {timeline.Content})");
        }

        // VR-T4: the disappear runs the same timeline back; the corner stays held until the radar is hidden, so a re-want
        // finds the chat still lifted, and it is let go only at done with every ink at 0.
        private static void DisappearRunsToDone(Action<bool, string> assert)
        {
            VisorRadarTimeline timeline = Shown();
            timeline.Step(VisorRadarTable.DisappearSeconds * 0.3f, false);
            assert(timeline.Content < 1f && Near(timeline.RingArc, 1f, Tolerance),
                $"VR-T4 the content goes before the ring (content {timeline.Content}, arc {timeline.RingArc})");

            timeline.Step(VisorRadarTable.DisappearSeconds * 0.2f, false);
            assert(Near(timeline.Progress, 0.5f, Tolerance) && timeline.Draws && timeline.HoldsCorner && !timeline.Done,
                $"VR-T4 halfway out the radar still draws and holds the corner (p {timeline.Progress})");

            timeline.Step(VisorRadarTable.DisappearSeconds * 0.3f, false);
            assert(!timeline.Draws && timeline.HoldsCorner && !timeline.Done,
                $"VR-T4 at or under 0.33 nothing draws and the corner stays held while the timeline runs on (p {timeline.Progress})");

            timeline.Step(1f, false);
            assert(timeline.Progress == 0f && timeline.Done && !timeline.HoldsCorner, "VR-T4 the disappear ends done at 0 and lets the corner go");

            VisorRadarTimeline stepped = Shown();
            bool letGoAtDone = true;
            for (int frame = 0; frame < 400 && stepped.HoldsCorner; frame++)
            {
                stepped.Step(0.001f, false);
                if (!stepped.HoldsCorner)
                {
                    letGoAtDone = stepped.Done && stepped.Progress == 0f && stepped.RingArc == 0f && stepped.SweepLevel == 0f
                        && stepped.Content == 0f;
                }
            }

            assert(letGoAtDone && !stepped.HoldsCorner,
                $"VR-T4 the corner is let go only at done (p 0), with every ink (ring, sweep, content) at 0 (p {stepped.Progress})");
        }

        // VR-T5: turned around mid-way, either way, the radar runs back from where it is: no step jumps.
        private static void ReversalsRunBackFromWhereTheyAre(Action<bool, string> assert)
        {
            const float Dt = 0.001f;
            var timeline = new VisorRadarTimeline();
            float worst = 0f;
            int jump = -1;
            for (int frame = 0; frame < 2000; frame++)
            {
                bool wanted = frame < 250 || (frame >= 330 && frame < 600);
                float before = timeline.Progress;
                float arc = timeline.RingArc;
                float content = timeline.Content;
                timeline.Step(Dt, wanted);
                worst = Math.Max(worst, Math.Abs(timeline.Progress - before));
                if (jump < 0 && (Math.Abs(timeline.RingArc - arc) > 0.03f || Math.Abs(timeline.Content - content) > 0.03f))
                    jump = frame;
            }

            assert(jump < 0, $"VR-T5 the ring and the content move smoothly through each reversal (first jump at frame {jump})");
            assert(worst <= Dt / VisorRadarTable.DisappearSeconds + 1e-5f,
                $"VR-T5 no step moves the progress more than one frame's worth (worst {worst})");
            assert(timeline.Done, "VR-T5 after the last reversal the radar ends done");
        }

        // VR-T6: the appear takes one step to take the corner, then 0.45 s; the disappear 0.30 s; a negative or NaN time
        // moves nothing.
        private static void DurationsAndBadTimes(Action<bool, string> assert)
        {
            var timeline = new VisorRadarTimeline();
            timeline.Step(0.449f, true);
            bool hold = timeline.Progress == 0f && timeline.HoldsCorner;
            timeline.Step(0.449f, true);
            bool early = timeline.Progress < 1f;
            timeline.Step(0.002f, true);
            assert(hold && early && timeline.Progress == 1f,
                $"VR-T6 the appear takes one step to take the corner, then 0.45 s (hold {hold}, early {early}, p {timeline.Progress})");

            timeline.Step(0.299f, false);
            early = !timeline.Done;
            timeline.Step(0.002f, false);
            assert(early && timeline.Done, $"VR-T6 the disappear takes 0.30 s (early {early}, p {timeline.Progress})");

            timeline.Step(0f, true);
            timeline.Step(float.NaN, true);
            timeline.Step(-1f, true);
            assert(timeline.Progress == 0f && timeline.Wanted && timeline.HoldsCorner,
                $"VR-T6 a NaN or negative time moves nothing (p {timeline.Progress})");

            timeline.Step(0.2f, true);
            timeline.Reset();
            assert(timeline.Progress == 0f && timeline.Done && !timeline.HoldsCorner, "VR-T6 a reset hides at once and lets the corner go");
        }

        // VR-W1: the radar is wanted exactly while Upgrades' radar would show: bound, alive and active.
        private static void WantedMirrorsTheStockRadar(Action<bool, string> assert)
        {
            for (int bits = 0; bits < 8; bits++)
            {
                bool bound = (bits & 1) != 0;
                bool alive = (bits & 2) != 0;
                bool active = (bits & 4) != 0;
                assert(VisorRadarModel.Wanted(bound, alive, active) == (bits == 7),
                    $"VR-W1 bound {bound}, alive {alive}, active {active} gives wanted {bits == 7}");
            }
        }

        // VR-W2: while bound the picture shows only while Upgrades shows its own (a failed render disables it); once the
        // root went, the disappear runs on the last picture.
        private static void PictureFollowsTheStockPicture(Action<bool, string> assert)
        {
            assert(VisorRadarModel.PictureLevel(0.7f, true, true) == 0.7f,
                "VR-W2 bound with Upgrades' picture showing, the picture is at the content's level");
            assert(VisorRadarModel.PictureLevel(0.7f, true, false) == 0f,
                "VR-W2 bound with Upgrades' picture off (a failed render), no frozen picture stays on the glass");
            assert(VisorRadarModel.PictureLevel(0.7f, false, false) == 0.7f && VisorRadarModel.PictureLevel(0.4f, false, true) == 0.4f,
                "VR-W2 once unbound, the picture follows the content through the disappear on the last picture");
        }

        // VR-C1: the converter writes white at the ink's alpha through the curve and the disc mask, and the dark edge
        // under the line work only; the brightest channel counts and the picture's own alpha is ignored.
        private static void ConverterTurnsThePictureIntoInk(Action<bool, string> assert)
        {
            const int Side = 16;
            const int Centre = (Side / 2) * Side + Side / 2;

            Convert(Side, 255, 255, 255, 0, out byte[] white, out byte[] whiteEdge);
            assert(white[Centre * 4] == 255 && white[Centre * 4 + 1] == 255 && white[Centre * 4 + 2] == 255,
                "VR-C1 the ink is written white");
            assert(white[Centre * 4 + 3] == 222 && whiteEdge[Centre] == 255,
                $"VR-C1 a white pixel inside the disc is ink 0.87 over a full edge (got {white[Centre * 4 + 3]}, edge {whiteEdge[Centre]})");
            assert(white[3] == 0 && whiteEdge[0] == 0, $"VR-C1 the corner is outside the disc (got {white[3]}, edge {whiteEdge[0]})");

            Convert(Side, 82, 82, 82, 255, out byte[] floor, out byte[] floorEdge);
            assert(Math.Abs(floor[Centre * 4 + 3] - 56) <= 1 && floorEdge[Centre] == 0,
                $"VR-C1 a floor is faint ink 0.22 with no edge (got {floor[Centre * 4 + 3]}, edge {floorEdge[Centre]})");

            Convert(Side, 0, 191, 0, 255, out byte[] line, out byte[] lineEdge);
            assert(Math.Abs(line[Centre * 4 + 3] - 191) <= 1 && lineEdge[Centre] == 255,
                $"VR-C1 a contour (its brightest channel 0.75) is ink 0.75 over a full edge (got {line[Centre * 4 + 3]}, edge {lineEdge[Centre]})");

            Convert(Side, 0, 0, 0, 255, out byte[] black, out byte[] blackEdge);
            assert(black[Centre * 4 + 3] == 0 && blackEdge[Centre] == 0, "VR-C1 black is no ink and no edge");

            Convert(Side, 191, 191, 191, 0, out byte[] clear, out byte[] clearEdge);
            Convert(Side, 191, 191, 191, 255, out byte[] opaque, out byte[] opaqueEdge);
            assert(Same(clear, opaque) && Same(clearEdge, opaqueEdge), "VR-C1 the picture's own alpha changes nothing");

            var converter = new VisorRadarConverter(Side);
            bool shortThrows = Throws<ArgumentException>(() => converter.Convert(new byte[Side * Side * 4 - 1], new byte[Side * Side]));
            bool zeroThrows = Throws<ArgumentOutOfRangeException>(() => new VisorRadarConverter(0));
            assert(shortThrows && zeroThrows, "VR-C1 a buffer short of the picture, or a picture of no size, is refused");
        }

        // VR-C2: the brightness curve passes its knots (floors 0.22, contours 0.75, outlines 0.85) and is linear between;
        // the edge grows from 0.30 to full at 0.70.
        private static void CurvePassesItsKnots(Action<bool, string> assert)
        {
            float[] from = { 0f, 0.06f, 0.32f, 0.75f, 0.95f, 1f };
            float[] to = { 0f, 0f, 0.22f, 0.75f, 0.85f, 0.87f };
            for (int k = 0; k < from.Length; k++)
            {
                assert(Near(VisorRadarModel.Curve(from[k]), to[k], 1e-5f),
                    $"VR-C2 brightness {from[k]} is ink {to[k]} (got {VisorRadarModel.Curve(from[k])})");
            }

            assert(Near(VisorRadarModel.Curve(0.535f), 0.485f, Tolerance),
                $"VR-C2 the curve is linear between knots (0.535 gives {VisorRadarModel.Curve(0.535f)})");
            assert(VisorRadarModel.Curve(float.NaN) == 0f && Near(VisorRadarModel.Curve(2f), 0.87f, 1e-5f) && VisorRadarModel.Curve(-1f) == 0f,
                "VR-C2 NaN and below 0 are no ink; above 1 is the curve's top");

            assert(VisorRadarModel.Edge(0.22f) == 0f && VisorRadarModel.Edge(0.30f) == 0f && Near(VisorRadarModel.Edge(0.50f), 0.5f, Tolerance)
                && Near(VisorRadarModel.Edge(0.70f), 1f, 1e-5f) && VisorRadarModel.Edge(0.85f) == 1f,
                "VR-C2 the edge is none under floors, half at 0.50 and full from 0.70");
        }

        // VR-C3: the disc is full to 1.5 px inside the ring, feathers out over 1 px, and is the same either way up.
        private static void DiscMaskCutsTheCorners(Action<bool, string> assert)
        {
            const int Side = 256;
            assert(VisorRadarModel.Mask(128, 128, Side) == 1f && VisorRadarModel.Mask(0, 0, Side) == 0f,
                "VR-C3 the centre is full and the corner empty");

            float inner = VisorRadarModel.Mask(253, 128, Side);
            float feather = VisorRadarModel.Mask(254, 128, Side);
            float outer = VisorRadarModel.Mask(255, 128, Side);
            assert(inner == 1f && feather > 0f && feather < 1f && outer == 0f,
                $"VR-C3 the disc ends 1.5 px inside the ring over a 1 px feather (columns 253..255: {inner}, {feather}, {outer})");

            bool symmetric = true;
            for (int column = 0; column < Side; column += 5)
            {
                for (int row = 0; row < Side; row += 7)
                {
                    float mask = VisorRadarModel.Mask(column, row, Side);
                    symmetric &= Near(mask, VisorRadarModel.Mask(Side - 1 - column, row, Side), 1e-4f)
                        && Near(mask, VisorRadarModel.Mask(column, Side - 1 - row, Side), 1e-4f);
                }
            }

            assert(symmetric, "VR-C3 the disc is the same mirrored either way, so the readback's row order cannot move it");
        }

        private static void Expect(Action<bool, string> assert, string row, string name, VisorRadarMark expected)
        {
            VisorRadarMark mark = VisorRadarModel.MarkOf(name);
            assert(mark == expected, $"{row} {(name == null ? "null" : "\"" + name + "\"")} draws {expected} (got {mark})");
        }

        private static readonly float[] FrameTimes = { 1f / 60f, 1f / 30f, 1f / 20f };

        // VR-R1: the plain appear at 60, 30 and 20 fps, the chat's lift and the radar stepped frame by frame as the game
        // steps them: whenever the ring draws, the chat's lowest ink sits above the ring's stroke and its dark edge.
        private static void ChatClearsTheRingOnAppear(Action<bool, string> assert)
        {
            var clearance = new Clearance();
            foreach (float dt in FrameTimes)
                clearance.Run(dt, Frames(1f, dt), 0, 0, "appear");

            assert(clearance.Px >= 0f, $"VR-R1 the chat's lowest ink clears the ring's top edge (half stroke and dark edge) on the appear: {clearance}");
        }

        // VR-R2: the reversals at 60, 30 and 20 fps: wanted for 0.17, 0.20 or 0.60 s, not wanted for 1 frame up to 0.30 s in
        // whole frames, then wanted for 0.6 s; whenever the ring draws, the chat's lowest ink sits above it. 60 fps, wanted
        // 0.17 s, unwanted 3 frames overlaps when the corner is let go at the quiet's end: the chat starts home and the
        // re-want climbs back past the quiet before the chat's re-lift clears the ring.
        private static void ChatClearsTheRingThroughReversals(Action<bool, string> assert)
        {
            var clearance = new Clearance();
            foreach (float dt in FrameTimes)
            {
                foreach (float first in new[] { 0.17f, 0.20f, 0.60f })
                {
                    for (int unwanted = 1; unwanted <= Frames(0.30f, dt); unwanted++)
                        clearance.Run(dt, Frames(first, dt), unwanted, Frames(0.6f, dt), $"wanted {first:F2} s, unwanted {unwanted} frames");
                }
            }

            assert(clearance.Px >= 0f, $"VR-R2 the chat's lowest ink clears the ring's top edge (half stroke and dark edge) through every reversal: {clearance}");
        }

        private static int Frames(float seconds, float dt) => (int)Math.Round(seconds / dt);

        /// <summary>The worst clearance, frame px, between the chat's lowest ink and the drawn ring's top edge over the timings run.</summary>
        private sealed class Clearance
        {
            // The chat's lowest ink (the spine's foot) rises this many frame px per row of lift.
            private static readonly float RowPx = (VisorChatModel.SpineBottomY - VisorRadarTable.ChatLimit) / VisorChatModel.LiftRows(VisorRadarTable.ChatLimit);

            internal float Px { get; private set; } = float.PositiveInfinity;

            private string _worst = "no ring drawn";
            private int _timings;

            /// <summary>
            /// Runs one timing frame by frame as the game does: the chat steps its lift first, from the hold the radar left
            /// on the frame before, then the radar steps on whether it is wanted and holds or lets go the corner.
            /// </summary>
            internal void Run(float dt, int wantedFrames, int unwantedFrames, int againFrames, string timing)
            {
                _timings++;
                var radar = new VisorRadarTimeline();
                var lift = new ChatLiftTween();
                VisorChatCorner.Release();
                for (int frame = 0; frame < wantedFrames + unwantedFrames + againFrames; frame++)
                {
                    lift.Retarget(VisorChatModel.LiftTarget(VisorChatCorner.Limit, false));
                    float rows = lift.Step(dt);
                    radar.Step(dt, frame < wantedFrames || frame >= wantedFrames + unwantedFrames);
                    if (radar.HoldsCorner)
                        VisorChatCorner.Hold(VisorRadarTable.ChatLimit);
                    else
                        VisorChatCorner.Release();

                    float arc = radar.RingArc;
                    if (!(arc > 0f))
                        continue;

                    float px = RingTopEdge(arc) - (VisorChatModel.SpineBottomY - rows * RowPx);
                    if (px < Px)
                    {
                        Px = px;
                        _worst = $"{timing} at {1f / dt:F0} fps, frame {frame}";
                    }
                }

                VisorChatCorner.Release();
            }

            public override string ToString() => $"{_timings} timings, worst clearance {Px:F1} px ({_worst})";

            // The highest frame y of the ring's drawn arc, from 12 o'clock clockwise, less its half stroke and dark edge.
            private static float RingTopEdge(float arc)
            {
                const int Samples = 96;
                float top = float.PositiveInfinity;
                for (int k = 0; k <= Samples; k++)
                {
                    float share = Math.Min(arc, k / (float)Samples);
                    top = Math.Min(top, VisorRadarTable.CentreY - VisorRadarTable.Radius * MathF.Cos(2f * MathF.PI * share));
                    if (share >= arc)
                        break;
                }

                return top - VisorRadarTable.RingWidth / 2f - ImmersiveStyle.EdgePx;
            }
        }

        private static void HeadingIs(Action<bool, string> assert, float degrees, float x, float y, string way)
        {
            VisorRadarModel.Heading(degrees, out float fx, out float fy);
            assert(Near(fx, x, 1e-5f) && Near(fy, y, 1e-5f), $"VR-P2 a turn of {degrees} points {way} (got ({fx}, {fy}))");
        }

        // The radar wanted until it has run to progress, after the step that takes the corner.
        private static VisorRadarTimeline At(float progress)
        {
            var timeline = new VisorRadarTimeline();
            timeline.Step(0f, true);
            timeline.Step(progress * VisorRadarTable.AppearSeconds, true);
            return timeline;
        }

        private static VisorRadarTimeline Shown() => At(1f);

        private static void Convert(int side, byte r, byte g, byte b, byte a, out byte[] rgba, out byte[] edge)
        {
            rgba = new byte[side * side * 4];
            edge = new byte[side * side];
            for (int p = 0; p < rgba.Length; p += 4)
            {
                rgba[p] = r;
                rgba[p + 1] = g;
                rgba[p + 2] = b;
                rgba[p + 3] = a;
            }

            new VisorRadarConverter(side).Convert(rgba, edge);
        }

        private static bool Same(byte[] a, byte[] b) => a.AsSpan().SequenceEqual(b);

        private static bool Throws<T>(Action action) where T : Exception
        {
            try
            {
                action();
                return false;
            }
            catch (T)
            {
                return true;
            }
        }

        private static bool Near(float actual, float expected, float tolerance) => Math.Abs(actual - expected) <= tolerance;
    }
}
