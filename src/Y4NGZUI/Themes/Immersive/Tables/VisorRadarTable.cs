namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>A mark the visor radar draws for one of Upgrades' radar markers, chosen by the marker's name.</summary>
    internal enum VisorRadarMark
    {
        Dot, // any other name, an empty one included
        Self,
        Teammate,
        Ship,
        EntranceMain,
        EntranceFire,
        Camera,
        Objective,
        Enemy,
    }

    /// <summary>
    /// How a mark draws, frame px: its size (a dot's, diamond's or ring's radius, a square's side, the enemy mark's height,
    /// the self chevron's reach ahead), its stroke (0: filled), its ink (the Warning colour, else the Frame colour) and its
    /// level at full content.
    /// </summary>
    internal readonly struct VisorRadarMarkStyle
    {
        internal VisorRadarMarkStyle(float size, float stroke, bool warning, float level)
        {
            Size = size;
            Stroke = stroke;
            Warning = warning;
            Level = level;
        }

        internal float Size { get; }

        internal float Stroke { get; }

        internal bool Warning { get; }

        internal float Level { get; }
    }

    /// <summary>
    /// The Command Net radar on the Immersive visor (picture U1), frame px of the 2560 x 1440 frame (x right, y down): the
    /// ring's box at the glass's lower left, the picture as ink inside it, the marks, the appear and disappear, and the
    /// chat's limit while the radar holds the chat's corner. Engine-free.
    /// </summary>
    internal static class VisorRadarTable
    {
        // ----------------------------------------------------------------------------------------------- the ring

        // 130 of the stock HUD's units on the Expand canvas (2560 / 900, the smaller of 2560 / 900 and 1440 / 450), the left
        // edge 19 px of 1080 in, the foot on the frame chat's lowest ink at home (VisorChatModel.SpineBottomY).
        internal const float Diameter = 130f * (2560f / 900f);
        internal const float Radius = Diameter / 2f;
        internal const float Left = 19f * (1440f / 1080f);
        internal const float Right = Left + Diameter;
        internal const float Bottom = 1347.64685f;
        internal const float Top = Bottom - Diameter;
        internal const float CentreX = Left + Radius;
        internal const float CentreY = Bottom - Radius;

        internal const float RingWidth = 1.6f;
        internal const float RingLevel = 0.6f;

        /// <summary>How far past the ring's box the light's cover reaches.</summary>
        internal const float CoverMargin = 8f;

        // ----------------------------------------------------------------------------------------------- the chat

        /// <summary>The lifted chat's lowest ink keeps this far above the ring: the design's 24 px over the glass's 0.9846.</summary>
        internal const float ChatClearance = 24f / 0.9846f;

        /// <summary>The lowest frame y the chat's ink may reach while the radar holds the chat's corner.</summary>
        internal const float ChatLimit = Top - ChatClearance;

        // ----------------------------------------------------------------------------------------------- the picture

        /// <summary>The picture is read back at most this often, unscaled seconds: Upgrades renders it at 5 Hz.</summary>
        internal const float PictureInterval = 0.20f;

        /// <summary>The picture's disc ends this far inside the ring, over a feather of <see cref="PictureFeather"/>.</summary>
        internal const float PictureInset = 1.5f;

        internal const float PictureFeather = 1f;

        /// <summary>
        /// A pixel's brightness (the largest of its red, green and blue, 0..1) to its ink level, piecewise linear through
        /// these knots: the stock feed's floors to 0.22, contours to 0.75 and outlines to 0.85.
        /// </summary>
        internal static readonly float[] CurveIn = { 0f, 0.06f, 0.32f, 0.75f, 0.95f, 1f };

        internal static readonly float[] CurveOut = { 0f, 0f, 0.22f, 0.75f, 0.85f, 0.87f };

        // The dark edge grows from the line work only: none at or under EdgeFrom, full from EdgeFrom + EdgeSpan.
        internal const float EdgeFrom = 0.30f;
        internal const float EdgeSpan = 0.40f;

        // ----------------------------------------------------------------------------------------------- the marks

        /// <summary>A mark whose centre is farther than <see cref="Radius"/> less this from the ring's centre is not drawn.</summary>
        internal const float MarkInset = 7f;

        // Upgrades' marker names, one per kind.
        internal const string SelfName = "Y4NGZ_MinimapMarker_Self";
        internal const string TeammateName = "Y4NGZ_MinimapMarker_Teammate";
        internal const string ShipName = "Y4NGZ_MinimapMarker_Ship";
        internal const string EntranceMainName = "Y4NGZ_MinimapMarker_EntranceMain";
        internal const string EntranceFireName = "Y4NGZ_MinimapMarker_EntranceFire";
        internal const string CameraName = "Y4NGZ_MinimapMarker_Camera";
        internal const string ObjectiveName = "Y4NGZ_MinimapMarker_Objective";
        internal const string EnemyName = "Y4NGZ_MinimapMarker_Enemy";

        // The self chevron: its tip ahead, its wings back and aside, the notch between them back, drawn filled under an
        // outline of SelfOutline with the hot halo.
        internal const float SelfTip = 9f;
        internal const float SelfWingBack = 6f;
        internal const float SelfWingAside = 6f;
        internal const float SelfNotch = 2.5f;
        internal const float SelfOutline = 1f;

        // The enemy's warning triangle about the marker's point (y down): apex above, base below, the stem and its dot.
        internal const float EnemyApex = 7.2f;
        internal const float EnemyBase = 4.8f;
        internal const float EnemyHalfWidth = 6.93f;
        internal const float EnemyStemTop = 2.64f;
        internal const float EnemyStemBottom = 0.96f;
        internal const float EnemyStemWidth = 1.4f;
        internal const float EnemyDotRadius = 0.85f;
        internal const float EnemyDotDrop = 2.88f;

        /// <summary>How <paramref name="mark"/> draws.</summary>
        internal static VisorRadarMarkStyle Style(VisorRadarMark mark)
        {
            switch (mark)
            {
                case VisorRadarMark.Self:
                    return new VisorRadarMarkStyle(SelfTip, 0f, false, 1f);
                case VisorRadarMark.Teammate:
                    return new VisorRadarMarkStyle(3.6f, 0f, false, 1f);
                case VisorRadarMark.EntranceMain:
                    return new VisorRadarMarkStyle(6f, 2f, false, 1f);
                case VisorRadarMark.EntranceFire:
                    return new VisorRadarMarkStyle(4.5f, 1.6f, false, 0.75f);
                case VisorRadarMark.Ship:
                    return new VisorRadarMarkStyle(11f, 2f, false, 1f);
                case VisorRadarMark.Enemy:
                    return new VisorRadarMarkStyle(EnemyApex + EnemyBase, 1.6f, true, 1f);
                case VisorRadarMark.Objective:
                    return new VisorRadarMarkStyle(5.5f, 1.6f, false, 1f);
                case VisorRadarMark.Camera:
                    return new VisorRadarMarkStyle(6f, 1.5f, false, 0.6f);
                default:
                    return new VisorRadarMarkStyle(3f, 0f, false, 0.85f);
            }
        }

        // ----------------------------------------------------------------------------------------------- the timeline

        // One progress p 0..1, up at 1 / AppearSeconds while the radar is wanted, down at 1 / DisappearSeconds otherwise.
        internal const float AppearSeconds = 0.45f;
        internal const float DisappearSeconds = 0.30f;

        /// <summary>
        /// At or under this progress nothing draws: on appear the chat's lift clears the corner first (0.149 s of the
        /// 0.45 s, past the lift's rise above the ring), and on the disappear every ink is 0 before the chat starts home.
        /// </summary>
        internal const float Quiet = 0.33f;

        // The ring draws on (out-cubic, from 12 o'clock clockwise) over p Quiet .. Quiet + RingSpan, whole at 0.70.
        internal const float RingSpan = 0.37f;

        // The sweep: a ring growing inside the radar over p SweepFrom .. SweepFrom + SweepSpan, its level SweepLevel at the
        // peak of a half sine.
        internal const float SweepFrom = 0.40f;
        internal const float SweepSpan = 0.60f;
        internal const float SweepWidth = 1.6f;
        internal const float SweepLevel = 0.6f;

        // The picture's and the marks' level factor, linear over p ContentFrom .. ContentFrom + ContentSpan.
        internal const float ContentFrom = 0.55f;
        internal const float ContentSpan = 0.45f;
    }
}
