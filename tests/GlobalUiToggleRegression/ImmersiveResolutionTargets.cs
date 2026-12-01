using System;
using System.Collections.Generic;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// Where the helmet's visor scales about. <see cref="Origin"/>: Y4NGZPerformance 0.2.18 and older, the target point at
    /// vanilla's place and the visor scaled about its own origin. <see cref="Eye"/>: a Performance that also moves the target
    /// point with the scale, so the visor scales about the eye.
    /// </summary>
    internal enum HelmetPivot
    {
        Origin,
        Eye,
    }

    /// <summary>
    /// One screen the Immersive frame is measured on: the screen's size, the render class (vanilla's gameplay render texture or a
    /// full-size render), the camera picture's rectangle on the screen, the game camera's aspect and the helmet's scale. Work is in
    /// screen px: the frame-to-canvas composition (<see cref="VisorGlassPoseModel.CanvasPoint"/>) is linear in its canvas unit and
    /// the UI eye's distance cancels out of it, so a canvas unit is a screen px and the canvas centre is the screen's centre.
    /// <para>
    /// Only 2560 x 1440 with the stock picture is measured. Every other picture rectangle is inferred from the stock one: the 16:9
    /// box the stock canvas fits in the screen (a stock render), or the whole screen (a full-size render), times the stock
    /// picture's shares (<see cref="VisorGlassPoseModel.RestPictureWidthShare"/> and its three siblings). The full-size render's
    /// UI camera field of view and the helmet's x scale are LCUltrawide's rules as read from its source.
    /// </para>
    /// </summary>
    internal sealed class ResolutionTarget
    {
        /// <summary>The frame's plane depth, metres: the helmet rim's effective distance from the eye.</summary>
        internal const float GlassDepth = 0.156f;

        /// <summary>The aspect above which LCUltrawide widens the helmet to keep it over the screen.</summary>
        private const double WideAspect = 2.3;

        // The visor's rest rotation in the camera's space as read in game: turned 270 degrees about x. Its rest place is
        // VisorGlassPoseModel.VanillaRestPosition.
        private static readonly GlassQuaternion VisorRestRotation = new GlassQuaternion(0.70710678f, 0f, 0f, -0.70710678f);
        private static readonly GlassQuaternion Level = new GlassQuaternion(0f, 0f, 0f, 1f);
        private static readonly GlassVector Still = new GlassVector(0f, 0f, 0f);
        internal static readonly GlassVector Vanilla = new GlassVector(1f, 1f, 1f);

        /// <summary>
        /// Vanilla's field of view half a second after the terminal closes: it eases back from 60 to 66 at 6 per second
        /// (PlayerControllerB.Update), 66 - 6 e^-3.
        /// </summary>
        internal static readonly float TerminalBack = (float)(66.0 - 6.0 * Math.Exp(-3.0));

        /// <summary>
        /// The field-of-view points every target is measured at, the frame's own first: vanilla's rest (66), terminal (60), half a
        /// second after the terminal closes (<see cref="TerminalBack"/>), item inspect (46) and sprint (68), and Y4NGZPerformance 0.2.18
        /// and older's (the visor scaled about its own origin) 67 at rest (67) and sprinting (69), its 82 at rest (82) and sprinting (84),
        /// the last setting below the reticle's exception, its 83 at rest (83) and sprinting (85), the first under it, and its 110 at rest
        /// (110) and sprinting (112). A point names vanilla's field of view (<see cref="VanillaFov"/>) and, on a performance point, the
        /// plugin's setting (<see cref="Setting"/>); the live field of view at a point is the target's (<see cref="Live"/>).
        /// </summary>
        internal static readonly float[] Fovs = { 66f, 60f, TerminalBack, 46f, 67f, 68f, 69f, 82f, 84f, 83f, 85f, 110f, 112f };

        internal readonly string Name;
        internal readonly int Width;
        internal readonly int Height;
        internal readonly string Render;
        internal readonly bool FullSize;
        internal readonly float Aspect;
        internal readonly float PictureWidth;
        internal readonly float PictureHeight;
        internal readonly float PictureCentreX; // from the screen's centre, y up
        internal readonly float PictureCentreY;
        internal readonly float UiFov;

        private readonly bool _lcu;
        private readonly float _offset;

        private ResolutionTarget(string name, int width, int height, string render, bool fullSize, int renderWidth, int renderHeight,
            bool lcu, float offset)
        {
            Name = name;
            Width = width;
            Height = height;
            Render = render;
            FullSize = fullSize;
            _lcu = lcu;
            _offset = offset;
            Aspect = fullSize ? (float)width / height : (float)renderWidth / renderHeight;

            // The box the stock canvas takes in the screen: the 16:9 rectangle fitted in it; the screen itself for a full-size render.
            double boxWidth = width;
            double boxHeight = height;
            if (!fullSize)
            {
                boxWidth = (double)width / height >= 16.0 / 9.0 ? height * 16.0 / 9.0 : width;
                boxHeight = boxWidth * 9.0 / 16.0;
            }

            PictureWidth = (float)(boxWidth * VisorGlassPoseModel.RestPictureWidthShare);
            PictureHeight = (float)(boxHeight * VisorGlassPoseModel.RestPictureHeightShare);
            PictureCentreX = (float)(boxWidth * VisorGlassPoseModel.RestPictureCentreX);
            PictureCentreY = (float)(boxHeight * VisorGlassPoseModel.RestPictureCentreY);
            UiFov = fullSize ? (float)Math.Min(106.0 / ((double)width / height), 60.0) : 60f;
        }

        /// <summary>A stock render: vanilla's render texture <paramref name="renderWidth"/> x <paramref name="renderHeight"/>, no LCUltrawide.</summary>
        internal static ResolutionTarget Stock(int width, int height, int renderWidth = 860, int renderHeight = 520)
        {
            string rt = renderWidth == 860 && renderHeight == 520 ? string.Empty : $" {renderWidth}x{renderHeight}";
            return new ResolutionTarget($"{width}x{height} stock{rt}", width, height, $"stock {renderWidth}x{renderHeight}", false,
                renderWidth, renderHeight, false, 0f);
        }

        /// <summary>A full-size render with LCUltrawide: its UI field of view and its helmet x scale.</summary>
        internal static ResolutionTarget Lcu(int width, int height) =>
            new ResolutionTarget($"{width}x{height} LCU", width, height, "full-size + LCUltrawide", true, width, height, true, 0f);

        /// <summary>
        /// The Test 3 profile: a full-size render with LCUltrawide and the performance plugin at 67, whose offset of 1 rides on
        /// vanilla's field of view at every vanilla point (<see cref="Live"/>) with the plugin's visor scale (<see cref="HelmetScale(float)"/>).
        /// </summary>
        internal static ResolutionTarget Test3(int width, int height) =>
            new ResolutionTarget($"{width}x{height} Test 3", width, height, "full-size + LCUltrawide + performance 67", true, width, height, true, 1f);

        /// <summary>Every screen the rows measure.</summary>
        internal static List<ResolutionTarget> All()
        {
            var all = new List<ResolutionTarget>
            {
                Stock(2560, 1440), Stock(1920, 1080), Stock(1280, 720), Stock(3840, 2160), Stock(1920, 1200), Stock(1280, 800),
                Stock(1920, 1440), Stock(2560, 1080), Stock(3440, 1440), Stock(2560, 1440, 620, 364), Stock(2560, 1440, 400, 260),
                Stock(2560, 1440, 186, 104),
            };
            foreach ((int w, int h) in new[] { (2560, 1440), (1920, 1080), (1280, 720), (3840, 2160), (1920, 1200), (1280, 800), (1920, 1440), (2560, 1080), (3440, 1440), (5120, 1440) })
                all.Add(Lcu(w, h));
            all.Add(Test3(2560, 1440));
            return all;
        }

        internal double PictureLeft => Width / 2.0 + PictureCentreX - PictureWidth / 2.0;

        internal double PictureRight => Width / 2.0 + PictureCentreX + PictureWidth / 2.0;

        /// <summary>The picture's top on the screen, y down.</summary>
        internal double PictureTop => Height / 2.0 - PictureCentreY - PictureHeight / 2.0;

        internal double PictureBottom => Height / 2.0 - PictureCentreY + PictureHeight / 2.0;

        /// <summary>Vanilla's field of view at point <paramref name="fov"/>: 66 under the performance plugin's rest points, 68 under its sprint points, the point itself elsewhere.</summary>
        internal static float VanillaFov(float fov) =>
            fov == 67f || fov == 82f || fov == 83f || fov == 110f ? 66f : fov == 69f || fov == 84f || fov == 85f || fov == 112f ? 68f : fov;

        /// <summary>The performance plugin's setting at point <paramref name="fov"/>; 0 at a vanilla point.</summary>
        internal static float Setting(float fov) => VanillaFov(fov) == fov ? 0f : fov - VanillaFov(fov) + 66f;

        /// <summary>The live field of view at point <paramref name="fov"/>: the point at a performance point, vanilla's plus the target's own offset elsewhere.</summary>
        internal float Live(float fov) => Setting(fov) != 0f ? fov : fov + _offset;

        /// <summary>The helmet's scale on the camera's right, up and forward axes at point <paramref name="fov"/>.</summary>
        internal GlassVector HelmetScale(float fov) => HelmetScale(Live(fov), VanillaFov(fov));

        /// <summary>
        /// The helmet's scale on the camera's right, up and forward axes at the live field of view <paramref name="live"/> over
        /// vanilla's <paramref name="vanilla"/>. The performance plugin (FieldOfViewOffset in the Diagnostics repo) stores vanilla's
        /// field of view every frame after vanilla's own ease (66 at rest, 68 sprinting, 60 at the terminal), writes it plus its offset
        /// and scales the visor by tan(written / 2) / tan(vanilla / 2) across and up, about its own origin up to Y4NGZPerformance 0.2.18
        /// (<see cref="HelmetPivot.Origin"/>); LCUltrawide widens it across past aspect 2.3.
        /// </summary>
        internal GlassVector HelmetScale(float live, float vanilla)
        {
            double x = _lcu ? Math.Max((double)Width / Height / WideAspect, 1.0) : 1.0;
            double k = Math.Tan(live * Math.PI / 360.0) / Math.Tan(vanilla * Math.PI / 360.0);
            return new GlassVector((float)(x * k), (float)k, 1f);
        }

        /// <summary>
        /// Frame px (<paramref name="frameX"/>, <paramref name="frameY"/>) on the screen (px, y down) at point <paramref name="fov"/>,
        /// the helmet at its scale for this target (<paramref name="helmetScale"/>) or at vanilla's size, and the frame drawn at the fit
        /// factor <paramref name="fit"/> (<see cref="VisorFrameFit"/>).
        /// </summary>
        internal void Frame(float fov, bool helmetScale, float frameX, float frameY, out double screenX, out double screenY, float fit = 1f) =>
            Frame(Live(fov), helmetScale ? HelmetScale(fov) : Vanilla, frameX, frameY, out screenX, out screenY, fit);

        /// <summary>
        /// Frame px on the screen (px, y down) at the live field of view <paramref name="live"/> with the helmet at <paramref name="scale"/>
        /// and its visor scaled about <paramref name="pivot"/>.
        /// </summary>
        internal void Frame(float live, GlassVector scale, float frameX, float frameY, out double screenX, out double screenY, float fit = 1f,
            HelmetPivot pivot = HelmetPivot.Origin)
        {
            Pose(scale, pivot, out GlassQuaternion turn, out GlassVector shift);
            Canvas(live, turn, shift, scale, fit, frameX, frameY, out screenX, out screenY);
        }

        /// <summary>
        /// The frame px the whole screen shows at point <paramref name="fov"/> of the frame at its full size, the helmet at its scale
        /// for this target (<see cref="VisorGlassPoseModel.VisibleSpan"/>): the span the frame's placement solves its fit from.
        /// </summary>
        internal void Span(float fov, out float left, out float right, out float top, out float bottom) =>
            Span(Live(fov), HelmetScale(fov), out left, out right, out top, out bottom);

        /// <summary>
        /// The frame px the whole screen shows at the live field of view <paramref name="live"/> with the helmet at <paramref name="scale"/>
        /// and its visor scaled about <paramref name="pivot"/>.
        /// </summary>
        internal void Span(float live, GlassVector scale, out float left, out float right, out float top, out float bottom,
            HelmetPivot pivot = HelmetPivot.Origin)
        {
            Pose(scale, pivot, out _, out GlassVector shift);
            VisorGlassPoseModel.VisibleSpan(PictureWidth, PictureHeight, PictureCentreX, PictureCentreY, Aspect, live, (float)EyeDistance, GlassDepth,
                shift, scale, -Width / 2.0, Width / 2.0, -Height / 2.0, Height / 2.0, out left, out right, out top, out bottom);
        }

        // Pose at the helmet's scale and the visor's rest pose: a scale other than 1 goes through VisorGlassPoseModel.Motion with the
        // rest pose as its live pose, as the frame's pose does in game. The live rest sits at vanilla's place for the own-origin pivot
        // and moves with the performance plugin's ratio (scale.Y; LCUltrawide widens across only) for the eye pivot.
        private static void Pose(GlassVector scale, HelmetPivot pivot, out GlassQuaternion turn, out GlassVector shift)
        {
            turn = Level;
            shift = Still;
            if (scale.X == 1f && scale.Y == 1f && scale.Z == 1f)
                return;
            GlassVector rest = VisorGlassPoseModel.VanillaRestPosition;
            if (pivot == HelmetPivot.Eye)
                rest = new GlassVector(scale.Y * rest.X, scale.Y * rest.Y, rest.Z);
            VisorGlassPoseModel.Motion(rest, VisorRestRotation, rest, VisorRestRotation, scale, out turn, out shift);
        }

        /// <summary>
        /// Where the camera picture's own plane stands at the live field of view <paramref name="live"/>: the screen px of frame px (0, 0) and the screen
        /// px one frame px covers across and down. The plane carries no helmet motion or scale, so it is the glass at rest with a helmet
        /// of vanilla's size.
        /// </summary>
        internal void Under(float live, out double originX, out double originY, out double perFrameX, out double perFrameY)
        {
            Canvas(live, Level, Still, Vanilla, 1f, 0f, 0f, out originX, out originY);
            Canvas(live, Level, Still, Vanilla, 1f, VisorFrameRim.FrameWidth, VisorFrameRim.FrameHeight, out double farX, out double farY);
            perFrameX = (farX - originX) / VisorFrameRim.FrameWidth;
            perFrameY = (farY - originY) / VisorFrameRim.FrameHeight;
        }

        /// <summary>The UI eye's distance from the canvas plane in screen px; the composition does not read it, the API takes it.</summary>
        private double EyeDistance => Height / 2.0 / Math.Tan(UiFov * Math.PI / 360.0);

        private void Canvas(float live, GlassQuaternion turn, GlassVector shift, GlassVector scale, float fit, float frameX, float frameY,
            out double screenX, out double screenY)
        {
            VisorGlassPoseModel.CanvasPoint(PictureWidth, PictureHeight, PictureCentreX, PictureCentreY, Aspect, live, (float)EyeDistance,
                GlassDepth, turn, shift, scale, fit, frameX, frameY, out double canvasX, out double canvasY);
            screenX = Width / 2.0 + canvasX;
            screenY = Height / 2.0 - canvasY;
        }
    }
}
