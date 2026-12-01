using System;
using System.Globalization;
using System.Text;
using BepInEx.Configuration;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using Y4NGZCore.Lifecycle;
using TerminalUseSignal = Y4NGZCore.Modules.Hud.TerminalUseSignal;

namespace Y4NGZUI
{
    /// <summary>
    /// The helmet's inertia: one small turn of the local helmet about the gameplay camera's position (yaw, pitch and
    /// roll offsets), so the helmet model and everything on the glass move together against the world. The brow
    /// and the chin are bands round the head that a yaw about the eye only slides along themselves, so what shows of the
    /// helmet is its pitch (both travel up or down together) and its roll (one flank up, the other down).
    /// The motion is <see cref="HelmetMotionModel"/>'s maths: the trail of a turn (<see cref="HelmetLookModel"/>), a
    /// breath, the step bob, a landing's dip by the fall speed (<c>PlayerHitGroundEffects</c>) and a hit's jolt
    /// (<see cref="Kick"/>). The rig samples the camera and the body for it each frame and puts its turn on the visor, all
    /// of it times Helmet Sway: 0 holds the visor exactly on its target pose (no vanilla rotation lag), 2 doubles it.
    /// The rig's frame (<see cref="Frame"/>) runs once a frame after every LateUpdate, at
    /// <see cref="Canvas.willRenderCanvases"/> (the Immersive frame calls it first too), so whatever a camera mod writes to
    /// the camera and the visor in its own LateUpdate comes before it. It steps the motion, puts
    /// <c>localVisor</c> on its target pose (vanilla's rotation lag cancelled, so the frame rate does not change the
    /// motion) turned about the camera by the offsets, then measures the helmet on screen once for the frame
    /// (<see cref="RollRadians"/>, the visor's turn about the camera's forward axis; <see cref="OffsetHeights"/>, the
    /// brow's and chin's travel with that turn taken off), moves <c>_Y4HelmetRig</c> to it and publishes the rest and live
    /// poses it read and the helmet's size (<see cref="RestPose"/>, <see cref="LivePose"/>, <see cref="HelmetScale"/>) for
    /// the Immersive frame. The local player's LateUpdate prefix puts vanilla's own pose back first, so vanilla's rotation
    /// lerp runs on as if untouched; every player object shares the one <c>localVisor</c>, but only the local player's
    /// LateUpdate writes it, so the prefix acts for the local player only. The visor post-process (a BeforePostProcess
    /// custom pass, which draws the helmet silhouette) and the camera render after willRenderCanvases, so all of them see
    /// the helmet of the frame it moved. A visor another writer moved off its target point is left alone, unless it is still
    /// where vanilla put it on its point this frame: a camera another mod turns after vanilla's snap moves only the point
    /// (<see cref="HelmetVisorGlue"/>).
    /// While the pause menu (the settings pages are in it) or the terminal is open the motion calms: it eases to rest,
    /// then holds there unstepped until they close. A round start, a round end and a revive calm a moving helmet the same
    /// way once (<see cref="ResetRound"/>), and it moves again from rest the next frame; a calm with time stopped snaps to
    /// rest. Off, with vanilla's pose untouched, while helmet immersion is off
    /// (<see cref="HelmetSettings.Immersion"/>: the rig stands down once and does nothing more), at Glass Depth 0 and when
    /// dead or spectating. Client-local presentation: no network state.
    /// </summary>
    internal static class HelmetRig
    {
        private const string Label = "HelmetRig";

        // A full-strength hit's peak pitch; a sideways knock turns and banks the helmet, against the springs' reaches,
        // KickSideShare of what a knock up or down pitches it.
        private const float KickDegrees = 0.9f;
        private const float KickSideShare = 0.5f;
        private const int Flanks = 4; // brow left, brow right, chin left, chin right
        // Proof lines: the throw (flick, landing, hit; the largest of its offset, its roll's travel at the flanks and its
        // worst screen corner's move) opens past ThrowOpenHeights and settles under ThrowSettledHeights; the bob's envelope
        // (step) past StepOpenHeights and under StepSettledHeights; settled once held SettleHoldSeconds.
        private const float ThrowOpenHeights = 0.001f;
        private const float ThrowSettledHeights = 0.0005f;
        private const float StepOpenHeights = 0.0005f;
        private const float StepSettledHeights = 0.0001f;
        private const float SettleHoldSeconds = 0.1f;
        private const float CauseSeconds = 0.3f; // an impulse names an excursion that starts within this long
        private const float ProofHeight = 1440f; // the proof lines' corner px are of a screen this tall
        private const float ScaleLogStep = 0.001f; // the helmet scale line prints when a ratio moves further
        private const int DebugFrames = 90; // frames one Visor Debug Rig logs

        private const string Flick = "flick";
        private const string Landing = "landing";
        private const string Hit = "hit";
        private const string Step = "step";
        private const string SwayOff = "helmet sway 0";
        private const string DepthOff = "glass depth 0";
        // The visor's world scale in vanilla (PlayerHUDHelmetModel): x across, y the depth axis, z up.
        private static readonly Vector3 VanillaVisorScale = new Vector3(0.3628f, 0.491818f, 0.491809f);

        private static readonly int RigId = Shader.PropertyToID("_Y4HelmetRig");
        // The helmet points the measure follows (Pieces), and this frame's: their rest places and moves on screen (frame
        // heights from the frame centre) and each flank's vertical travel.
        private static readonly Vector3[] PieceDirections = Pieces();
        private static readonly Vector2[] PieceAt = new Vector2[PieceDirections.Length];
        private static readonly Vector2[] PieceMoved = new Vector2[PieceDirections.Length];
        private static readonly float[] FlankRise = new float[Flanks];
        private static readonly string[] FlankNames = { "browL", "browR", "chinL", "chinR" };
        // A sideways knock's yaw and counter-clockwise roll pushes per degree a knock up or down pushes the pitch.
        private static readonly float KickYawPerPitch =
            KickSideShare * HelmetMotionModel.YawReachDegrees / HelmetMotionModel.PitchReachDegrees;
        private static readonly float KickRollPerPitch =
            KickSideShare * HelmetMotionModel.RollReachDegrees / HelmetMotionModel.PitchReachDegrees;
        private static readonly Excursion Throw = new Excursion(ThrowOpenHeights, ThrowSettledHeights);
        private static readonly Excursion Stride = new Excursion(StepOpenHeights, StepSettledHeights);

        private static readonly Canvas.WillRenderCanvases FrameHandler = Frame;

        private static bool _installed;
        private static bool _faulted; // the rig's frame threw: it stays down, vanilla's pose on the visor, until the next lobby
        private static bool _on;
        private static bool _still; // on at Helmet Sway 0: the visor held on its target pose
        private static bool _resting = true;
        private static bool _roundCalm; // a round start or end asked the moving helmet for one calm; every settle clears it
        private static bool _stoodDown; // helmet immersion off or the rig faulted: the rig is off, at rest and published at rest
        private static int _lateFrame = -1; // the frame the local player's LateUpdate last began
        private static VisorSnap _snap; // where vanilla left the visor after the local player's LateUpdate
        private static int _frame = -1; // the frame the rig's frame last ran

        private static HelmetMotionState _motion; // the motion between frames, the trail's camera samples among it

        // This frame's turn, degrees, Helmet Sway applied, and where it alone puts a point fixed to the helmet: frame
        // heights from its rest place and radians of roll.
        private static float _yawDegrees;
        private static float _pitchDegrees;
        private static float _rollDegrees;
        private static Vector2 _rigOffset;
        private static float _rigRoll;
        private static Vector4 _published;

        private static Transform _visor;
        private static bool _held;
        private static Vector3 _vanillaPosition;
        private static Quaternion _vanillaRotation;
        private static Vector3 _writtenPosition;
        private static Quaternion _writtenRotation;

        // The gameplay camera the last frame measured with, and the helmet scale the last scale line printed.
        private static Camera _camera;
        private static Vector3 _loggedScale;
        private static bool _restNoted;

        private static string _cause = Flick;
        private static float _causeTime = float.NegativeInfinity;

        private static ConfigEntry<bool> _debugEntry;
        private static bool _debugHooked;
        private static int _debugLeft;
        private static int _debugFrame;
        private static int _debugLoggedFrame = -1;
        private static ConfigEntry<string> _poseEntry;
        private static string _poseText;
        private static bool _posed;
        private static Vector3 _pose;

        /// <summary>
        /// Where the helmet shows this frame against its rest pose, frame heights (+x right, +y up), as the glass marks
        /// follow it once turned <see cref="RollRadians"/> about the frame centre: y the brow's and chin's
        /// vertical travel with that turn's own slide of their sloped edges taken off (the rig's pitch), x the rig's own
        /// small yaw. Zero at rest, at Helmet Sway 0 and while the rig is off.
        /// </summary>
        internal static Vector2 OffsetHeights { get; private set; }

        /// <summary>
        /// The visor's turn against its rest pose about the gameplay camera's forward axis this frame, radians,
        /// counter-clockwise positive: an exact turn of the brow and chin on screen about the frame centre (the rig's roll).
        /// </summary>
        internal static float RollRadians { get; private set; }

        /// <summary>
        /// The helmet's rest pose this frame (<c>localVisorTargetPoint</c>), world space, as the rig's frame read it after
        /// every LateUpdate; with <see cref="LivePose"/> and <see cref="HelmetScale"/> the raw inputs of the helmet's motion
        /// (<c>VisorGlassPoseModel.Motion</c>, taken into the gameplay camera's space by the Immersive frame only while
        /// it draws). Equal to <see cref="LivePose"/> (both <see cref="Pose.identity"/>) at rest and while nothing is
        /// measured, which is no motion.
        /// </summary>
        internal static Pose RestPose { get; private set; } = Pose.identity;

        /// <summary>The visor's live pose this frame, world space, as the rig (or another writer) left it; see <see cref="RestPose"/>.</summary>
        internal static Pose LivePose { get; private set; } = Pose.identity;

        /// <summary>
        /// The helmet's size against vanilla's this frame along the gameplay camera's axes (x right, y up, z forward): the
        /// visor's world scale over vanilla's, each visor axis put on the camera axis it lies along at rest, so a mod that
        /// scales the helmet (for its field of view or a wide screen) scales the glass with it. (1, 1, 1) while nothing is
        /// measured.
        /// </summary>
        internal static Vector3 HelmetScale { get; private set; } = Vector3.one;

        /// <summary>
        /// The gameplay camera's world pose the rest and live poses were read against, so poses read a frame earlier keep
        /// their place in camera space; identity with them while nothing is measured.
        /// </summary>
        internal static Pose CameraPose { get; private set; } = Pose.identity;

        /// <summary>
        /// Whether this frame's poses and scale were read; false at rest and while nothing is measured, with both poses
        /// identity and the scale one.
        /// </summary>
        internal static bool Measured { get; private set; }

        /// <summary>
        /// Called once from <c>UiPlugin.Awake</c>: the teardown, the rig's frame on <see cref="Canvas.willRenderCanvases"/>,
        /// the visor patch and the landing patch.
        /// </summary>
        internal static void Install(Harmony harmony)
        {
            if (_installed)
                return;

            _installed = true;
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Ui,
                ModuleTeardownOrder.GameplayHudSurfaces,
                Label,
                Uninstall);
            Canvas.willRenderCanvases += FrameHandler;
            if (harmony == null)
                return;

            Patch(harmony, typeof(VisorPatch), "the helmet does not sway");
            Patch(harmony, typeof(LandingPatch), "landings do not dip the helmet");
        }

        /// <summary>
        /// The pilot-only <c>[Visor FX]</c> rig keys, bound only under <see cref="PilotConfigReload.IsPilotRun"/> like
        /// <c>Visor Debug Breath</c>. The one-shot <c>Visor Debug Rig</c>, set true, logs the next
        /// <see cref="DebugFrames"/> frames, each just before the gameplay camera renders: the helmet as the brow and chin
        /// show it, their centre points' moves, each flank's vertical travel against what the glass marks' ride gives
        /// there, the rig and the visor's turn against the camera; it reads back false once
        /// taken. <c>Visor Debug Rig Pose</c>, while it holds "yaw,pitch,roll" in degrees, holds the rig at exactly that
        /// turn (<see cref="Hold"/>); empty, the rig runs as normal.
        /// </summary>
        internal static void BindConfig(ConfigFile config)
        {
            if (_debugEntry != null || config == null || !PilotConfigReload.IsPilotRun())
                return;

            _debugEntry = config.Bind(VisorPostFxSettings.ConfigSection, "Visor Debug Rig", false,
                "Developer trigger, not a player setting. Set to true to log the helmet's place as the brow and chin show it, "
                + "the rig's turn and the visor's turn for the next 90 frames; it reads back false once taken.");
            _poseEntry = config.Bind(VisorPostFxSettings.ConfigSection, "Visor Debug Rig Pose", string.Empty,
                "Developer hold, not a player setting. \"yaw,pitch,roll\" in degrees holds the helmet turned exactly that far "
                + "about the eye (no springs, no pushes, Helmet Sway and Glass Depth not applied); empty runs the helmet as normal.");
        }

        /// <summary>
        /// Knocks the helmet toward <paramref name="screenDirection"/> (on screen, x right, y up; its length is ignored),
        /// peaking at <see cref="KickDegrees"/> of pitch times <paramref name="strength"/> (0..1) times Helmet Sway: up and
        /// down as a pitch, sideways as a bank of its top toward the knock with a share of yaw (<see cref="KickSideShare"/>),
        /// so the brow and chin show it either way. Nothing while the rig is off, still or at rest.
        /// </summary>
        internal static void Kick(Vector2 screenDirection, float strength)
        {
            float length = screenDirection.magnitude;
            float amount = Mathf.Clamp01(strength);
            if (!_on || _resting || !(length > 0f) || !(amount > 0f))
                return;

            float push = KickDegrees * amount / (HelmetMotionModel.PeakPerVelocity * length);
            float across = screenDirection.x * push;
            HelmetMotionModel.Kick(ref _motion, across * KickYawPerPitch, screenDirection.y * push, -across * KickRollPerPitch);
            Cause(Hit);
        }

        /// <summary>
        /// Where the helmet <paramref name="local"/> wears shows on <paramref name="camera"/>'s viewport this frame, as
        /// the glass marks place it: <see cref="OffsetHeights"/> as an offset from the frame centre in UV (x ÷ the camera's
        /// aspect), with the field-of-view scale (<see cref="VisorHelmetSpaceModel.Scale"/>). The composites add the same
        /// offset with <see cref="RollRadians"/> through <c>_Y4HelmetRig</c>. While helmet immersion is off the rig's frame
        /// measures nothing, so this measures vanilla's own lag here and publishes it; the visor pass asks only on a frame it
        /// draws. False with identity (0, 0, 1) without a visor, rest point or camera.
        /// </summary>
        internal static bool TryHelmetSpace(PlayerControllerB local, Camera camera, out float offsetU, out float offsetV, out float scale)
        {
            bool live = local != null && local.localVisor != null && local.localVisorTargetPoint != null && camera != null;
            if (live && _stoodDown)
            {
                Measure(local, camera);
                Publish();
            }
            float aspect = live && camera.aspect > 0f ? camera.aspect : 1f;
            offsetU = live ? OffsetHeights.x / aspect : 0f;
            offsetV = live ? OffsetHeights.y : 0f;
            scale = live ? VisorHelmetSpaceModel.Scale(camera.fieldOfView) : 1f;
            return live;
        }

        /// <summary>
        /// Round start, round end and a revive: a moving helmet calms to rest as for the pause menu, settles and moves again
        /// from rest the next frame; off or at rest, the helmet and the uniform at rest at once.
        /// </summary>
        internal static void ResetRound()
        {
            if (_on && !_resting)
                _roundCalm = true;
            else
                Rest();
        }

        /// <summary>A left lobby: the helmet at rest, vanilla's visor pose back, the rig off and a fault forgotten.</summary>
        internal static void ResetForSession()
        {
            Rest();
            PutBack();
            _visor = null;
            _camera = null;
            _faulted = false;
            _loggedScale = Vector3.zero;
            _restNoted = false;
            DebugStop();
            TurnOff("disconnect");
        }

        private static void Uninstall()
        {
            if (!_installed)
                return;

            Canvas.willRenderCanvases -= FrameHandler;
            ResetForSession();
            _installed = false;
        }

        private static void Patch(Harmony harmony, Type patch, string without)
        {
            try
            {
                harmony.PatchAll(patch);
            }
            catch (Exception e)
            {
                UiPlugin.Log?.LogWarning($"[Y4NGZUI] {nameof(HelmetRig)} patch {patch.Name} was not applied "
                    + $"({e.GetType().Name}: {e.Message}); {without}.");
            }
        }

        private static bool IsLocal(PlayerControllerB player)
        {
            GameNetworkManager network = GameNetworkManager.Instance;
            return network != null && ReferenceEquals(network.localPlayerController, player);
        }

        /// <summary>
        /// The rig's frame: once a frame (<see cref="Time.frameCount"/>) and only once the local player's LateUpdate began
        /// this frame, so it follows that LateUpdate and its postfixes; a canvas pass forced later inside that LateUpdate
        /// runs it early. <see cref="Canvas.willRenderCanvases"/> runs it, and the Immersive frame calls it before it places
        /// the glass, whichever comes first. A fault is logged once and stands the rig down, vanilla's pose back on the
        /// visor, until the next lobby (the immersion-off measuring of <see cref="TryHelmetSpace"/> takes over); nothing
        /// escapes, so the canvas handlers after it still run.
        /// </summary>
        internal static void Frame()
        {
            int frame = Time.frameCount;
            if (!_installed || _faulted || _frame == frame || _lateFrame != frame)
                return;

            _frame = frame;
            long start = VisorFrameCost.Begin();
            try
            {
                GameNetworkManager network = GameNetworkManager.Instance;
                PlayerControllerB local = network != null ? network.localPlayerController : null;
                if (local == null)
                    return;
                if (HelmetSettings.Immersion)
                {
                    _stoodDown = false;
                    Advance(local);
                }
                else if (!_stoodDown)
                {
                    // Off once: the springs and the uniform at rest; the prefix gives the visor vanilla's pose next frame.
                    _stoodDown = true;
                    DebugStop();
                    TurnOff("helmet immersion off");
                    Rest();
                }
            }
            catch (Exception e)
            {
                _faulted = true;
                _stoodDown = true;
                UiPlugin.Log?.LogError($"[Y4NGZUI] {Label} stood down until the next lobby; the helmet keeps vanilla's pose: {e}");
                try
                {
                    PutBack();
                    DebugStop();
                    TurnOff("fault");
                    Rest();
                }
                catch (Exception again)
                {
                    UiPlugin.Log?.LogError($"[Y4NGZUI] {Label} stand-down failed: {again}");
                }
            }
            finally
            {
                VisorFrameCost.End(VisorFrameCost.Rig, start);
            }
        }

        private static void Advance(PlayerControllerB local)
        {
            float sway = HelmetSettings.HelmetSway;
            float depth = HelmetSettings.GlassDepth;
            Camera camera = local.gameplayCamera;
            string off = OffReason(local, depth);
            if (off != null)
            {
                TurnOff(off);
            }
            else
            {
                bool posed = DebugPose(out Vector3 pose);
                bool still = !(sway > 0f) && !posed;
                if (!_on || still != _still)
                {
                    _on = true;
                    _still = still;
                    VisorPostFxHost.Info(still
                        ? "helmet rig still (" + SwayOff + "): the visor held on its target pose"
                        : string.Format(CultureInfo.InvariantCulture, "helmet rig on (sway={0:0.00}, depth={1:0.00})", sway, depth));
                }
                // A calm with time stopped has no frame to ease over: it snaps to rest.
                bool calm = _roundCalm || Calm(local);
                if (posed)
                    Hold(local, camera, pose);
                else if (still || (calm && (_resting || !(Time.deltaTime > 0f))))
                {
                    Settle();
                    Transform eye = camera.transform;
                    WriteVisor(local, eye.position, eye.rotation);
                }
                else
                    Swing(local, camera, sway, calm);
            }

            _camera = camera;
            Measure(off == null || off == DepthOff ? local : null, camera);
            Publish();
            DebugArm();
        }

        // What the brow and chin show this frame, the glass marks' offset and roll; at rest without a player to read (the
        // rig off) or a point to measure.
        private static void Measure(PlayerControllerB local, Camera camera)
        {
            if (!MeasurePieces(local, camera, out float roll))
            {
                OffsetHeights = Vector2.zero;
                RollRadians = 0f;
                RestPose = LivePose = CameraPose = Pose.identity;
                HelmetScale = Vector3.one;
                Measured = false;
                return;
            }
            OffsetHeights = new Vector2(_rigOffset.x, Travel(_rigOffset.x, roll));
            RollRadians = roll;
        }

        // Visor Debug Rig Pose: "yaw,pitch,roll" in degrees, read again only when the text changes (one line each, once it
        // was ever set); false while empty or unreadable.
        private static bool DebugPose(out Vector3 pose)
        {
            string text = _poseEntry != null ? _poseEntry.Value : null;
            if (!string.Equals(text, _poseText, StringComparison.Ordinal))
            {
                bool was = _posed;
                _poseText = text;
                _posed = TryReadPose(text, out _pose);
                bool empty = string.IsNullOrWhiteSpace(text);
                if (_posed || was || !empty)
                    VisorPostFxHost.Info(_posed
                        ? string.Format(CultureInfo.InvariantCulture, "helmet rig pose yaw={0:0.000} pitch={1:0.000} roll={2:0.000}",
                            _pose.x, _pose.y, _pose.z)
                        : empty ? "helmet rig pose off" : "helmet rig pose unreadable (\"" + text + "\")");
            }
            pose = _pose;
            return _posed;
        }

        private static bool TryReadPose(string text, out Vector3 pose)
        {
            pose = Vector3.zero;
            string[] parts = string.IsNullOrWhiteSpace(text) ? null : text.Split(',');
            if (parts == null || parts.Length != 3)
                return false;
            for (int i = 0; i < parts.Length; i++)
            {
                if (!float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float degrees)
                    || float.IsNaN(degrees) || float.IsInfinity(degrees))
                    return false;
                pose[i] = degrees;
            }
            return true;
        }

        // Visor Debug Rig Pose: exactly that turn (degrees) onto the visor, the motion at rest.
        private static void Hold(PlayerControllerB local, Camera camera, Vector3 pose)
        {
            Settle();
            _resting = false;
            Turn(pose.x, pose.y, pose.z, HelmetMotionModel.Focal(camera.fieldOfView));
            Transform eye = camera.transform;
            WriteVisor(local, eye.position, eye.rotation);
        }

        // One frame of the motion from the camera and the body, onto the visor; calming while calm, and settled once the
        // calm has all but stilled it.
        private static void Swing(PlayerControllerB local, Camera camera, float sway, bool calm)
        {
            _resting = false;
            Transform eye = camera.transform;
            Quaternion look = eye.rotation;
            Vector3 euler = look.eulerAngles;
            CharacterController body = local.thisController;
            bool grounded = body != null && body.isGrounded;
            Vector3 velocity = grounded ? body.velocity : Vector3.zero;
            var input = new HelmetMotionInput
            {
                YawDegrees = euler.y,
                PitchDegrees = -Mathf.DeltaAngle(0f, euler.x),
                Dt = Time.deltaTime,
                FovDegrees = camera.fieldOfView,
                Aspect = camera.aspect,
                Sway = sway,
                GroundSpeed = Mathf.Sqrt(velocity.x * velocity.x + velocity.z * velocity.z),
                Grounded = grounded,
                Calm = calm,
            };
            HelmetMotionModel.Step(ref _motion, input, out HelmetMotionPose pose);
            if (HelmetMotionModel.Calmed(_motion))
            {
                Settle();
                WriteVisor(local, eye.position, look);
                return;
            }
            float focal = HelmetMotionModel.Focal(input.FovDegrees);
            Turn(pose.YawDegrees, pose.PitchDegrees, pose.RollDegrees, focal);
            WriteVisor(local, eye.position, look);
            if (VisorPostFxHost.PilotLines)
                Watch(pose, focal, camera);
        }

        // Why the rig is off, Helmet Sway aside; null while it may run. Glass depth 0 is tested last, so DepthOff alone
        // means the rest of the rig could run.
        private static string OffReason(PlayerControllerB local, float depth)
        {
            if (local.isPlayerDead)
                return "dead";
            if (!local.isPlayerControlled)
                return "not controlled";
            if (local.gameplayCamera == null || local.localVisor == null)
                return "no camera";
            return depth > 0f ? null : DepthOff;
        }

        // The pause menu (the settings pages included) or the terminal calms the helmet to rest.
        private static bool Calm(PlayerControllerB local) =>
            AtTerminal(local) || (local.quickMenuManager != null && local.quickMenuManager.isMenuOpen);

        /// <summary>The local player is using the ship terminal: vanilla's flag, or the Core signal set by ShipSystems patches.</summary>
        internal static bool AtTerminal(PlayerControllerB local) => local.inTerminalMenu || TerminalUseSignal.IsTerminalInUse;

        private static void TurnOff(string reason)
        {
            Settle();
            if (!_on)
                return;

            _on = false;
            VisorPostFxHost.Info("helmet rig off (" + reason + ")");
        }

        // Outside the rig's frame: the helmet at rest, and the uniform with it at once.
        private static void Rest()
        {
            Settle();
            OffsetHeights = Vector2.zero;
            RollRadians = 0f;
            RestPose = LivePose = Pose.identity;
            CameraPose = Pose.identity;
            Measured = false;
            HelmetScale = Vector3.one;
            Publish();
        }

        // Offsets, the motion and its camera history to zero, and a round's calm answered.
        private static void Settle()
        {
            _motion = default;
            _roundCalm = false;
            if (_resting)
                return;

            _resting = true;
            _yawDegrees = _pitchDegrees = _rollDegrees = 0f;
            _rigOffset = Vector2.zero;
            _rigRoll = 0f;
            Throw.Drop();
            Stride.Drop();
        }

        // This frame's turn (degrees) and where it alone puts a point fixed to the helmet, focal frame heights away.
        private static void Turn(float yaw, float pitch, float roll, float focal)
        {
            _yawDegrees = yaw;
            _pitchDegrees = pitch;
            _rollDegrees = roll;
            _rigOffset = new Vector2(Mathf.Tan(yaw * Mathf.Deg2Rad) * focal, Mathf.Tan(pitch * Mathf.Deg2Rad) * focal);
            _rigRoll = roll * Mathf.Deg2Rad;
        }

        // The visor on its target pose (vanilla's rotation lag cancelled) turned about the camera by the offsets, exactly on
        // it with no turn. It writes when the visor is on its target point or still where vanilla put it on its point this
        // frame (the postfix's note): a camera another mod turned after vanilla's snap (a lean or a sway) moved only the
        // point, and the visor goes onto the point as the camera now stands. A visor another writer moved elsewhere is left alone.
        private static void WriteVisor(PlayerControllerB local, Vector3 eye, Quaternion look)
        {
            Transform visor = local.localVisor;
            Transform target = local.localVisorTargetPoint;
            _visor = visor;
            if (target == null)
                return;

            Vector3 position = visor.position;
            Vector3 targetPosition = target.position;
            if (!HelmetVisorGlue.Writes(_snap, Time.frameCount, position, targetPosition))
                return;

            _vanillaPosition = position;
            _vanillaRotation = visor.rotation;
            HelmetVisorGlue.Place(eye, look, _yawDegrees, _pitchDegrees, _rollDegrees, targetPosition, target.rotation,
                out Vector3 placed, out Quaternion placedRotation);
            visor.SetPositionAndRotation(placed, placedRotation);
            _writtenPosition = visor.position;
            _writtenRotation = visor.rotation;
            _held = true;
        }

        // Vanilla's last pose back on the visor, part by part, where nothing else wrote it since.
        private static void PutBack()
        {
            if (!_held)
                return;

            _held = false;
            Transform visor = _visor;
            if (visor == null)
                return;
            if (visor.rotation == _writtenRotation)
                visor.rotation = _vanillaRotation;
            if (HelmetVisorGlue.Glued(visor.position, _writtenPosition))
                visor.position = _vanillaPosition;
        }

        // Camera-space directions (z 1) of the helmet points the measure follows, from VisorGlassEdgeModel's rows at the
        // rest field of view: for each flank (brow left, brow right, chin left, chin right) the inner edge a step left of
        // it, at it and a step right; then the brow's and the chin's inner edge at the centre.
        private static Vector3[] Pieces()
        {
            float[] flanks =
            {
                -HelmetMotionModel.BrowFlankHeights, HelmetMotionModel.BrowFlankHeights,
                -HelmetMotionModel.ChinFlankHeights, HelmetMotionModel.ChinFlankHeights,
            };
            var directions = new Vector3[Flanks * 3 + 2];
            for (int f = 0; f < Flanks; f++)
            {
                for (int s = 0; s < 3; s++)
                    directions[f * 3 + s] = EdgeDirection(flanks[f] + (s - 1) * HelmetMotionModel.EdgeStepHeights, f < 2);
            }
            directions[Flanks * 3] = EdgeDirection(0f, true);
            directions[Flanks * 3 + 1] = EdgeDirection(0f, false);
            return directions;
        }

        // The brow's lower (or the chin's top) edge x frame heights right of the centre, as a camera-space direction (z 1).
        private static Vector3 EdgeDirection(float x, bool brow)
        {
            float tangent = 2f * Mathf.Tan(VisorHelmetSpaceModel.RestFieldOfView * 0.5f * Mathf.Deg2Rad);
            return new Vector3(x * tangent, HelmetMotionModel.EdgeHeights(x, brow) * tangent, 1f);
        }

        // Each helmet point (GlassDepth ahead along its direction) taken into the rest pose (localVisorTargetPoint) and
        // carried out by the visor's live pose, through camera: PieceAt its rest place and PieceMoved its move, frame
        // heights from the frame centre (x right, y up); roll, the visor's turn against its rest about the camera's
        // forward axis (radians, counter-clockwise on screen), which turns the image exactly about the frame centre. Both
        // poses are published as read (RestPose, LivePose), and the helmet's size against vanilla's on the camera's axes
        // (HelmetScale). False without a visor, rest point or camera, or with a point behind the camera.
        private static bool MeasurePieces(PlayerControllerB local, Camera camera, out float roll)
        {
            roll = 0f;
            Transform visor = local != null ? local.localVisor : null;
            Transform rest = local != null ? local.localVisorTargetPoint : null;
            if (visor == null || rest == null || camera == null)
                return false;

            Transform view = camera.transform;
            Vector3 eye = view.position;
            Quaternion look = view.rotation;
            Quaternion restRotation = rest.rotation;
            Quaternion toRest = Quaternion.Inverse(restRotation);
            Vector3 restPosition = rest.position;
            Vector3 livePosition = visor.position;
            Quaternion liveRotation = visor.rotation;
            float aspect = camera.aspect > 0f ? camera.aspect : 1f;
            for (int i = 0; i < PieceDirections.Length; i++)
            {
                Vector3 point = eye + look * (PieceDirections[i] * VisorHelmetSpaceModel.GlassDepth);
                Vector3 at = camera.WorldToViewportPoint(point);
                Vector3 moved = camera.WorldToViewportPoint(livePosition + liveRotation * (toRest * (point - restPosition)));
                if (!(at.z > 0f) || !(moved.z > 0f))
                    return false;
                PieceAt[i] = new Vector2((at.x - 0.5f) * aspect, at.y - 0.5f);
                PieceMoved[i] = new Vector2((moved.x - at.x) * aspect, moved.y - at.y);
            }
            Quaternion turn = Quaternion.Inverse(look) * liveRotation * toRest * look;
            roll = Mathf.DeltaAngle(0f, turn.eulerAngles.z) * Mathf.Deg2Rad;
            RestPose = new Pose(restPosition, restRotation);
            LivePose = new Pose(livePosition, liveRotation);
            CameraPose = new Pose(eye, look);
            Vector3 lossy = visor.lossyScale;
            Quaternion restInCamera = Quaternion.Inverse(look) * restRotation;
            HelmetScale = new Vector3(AxisRatio(restInCamera, Vector3.right, lossy), AxisRatio(restInCamera, Vector3.up, lossy),
                AxisRatio(restInCamera, Vector3.forward, lossy));
            Measured = true;
            if (VisorPostFxHost.PilotLines)
                LogScale(lossy);
            return true;
        }

        // The visor's world scale over vanilla's along the visor axis that lies along cameraAxis at rest; 1 for a scale a
        // mod has zeroed or made non-finite.
        private static float AxisRatio(Quaternion restInCamera, Vector3 cameraAxis, Vector3 lossy)
        {
            Vector3 along = Quaternion.Inverse(restInCamera) * cameraAxis;
            float x = Mathf.Abs(along.x);
            float y = Mathf.Abs(along.y);
            float z = Mathf.Abs(along.z);
            float ratio = x >= y && x >= z ? lossy.x / VanillaVisorScale.x
                : y >= z ? lossy.y / VanillaVisorScale.y : lossy.z / VanillaVisorScale.z;
            return ratio > 0f && !float.IsInfinity(ratio) ? ratio : 1f;
        }

        // The proof turn's scale line, under the Pilot only: the visor's world scale and HelmetScale, once a session and
        // whenever a ratio moves past ScaleLogStep since the last line.
        private static void LogScale(Vector3 lossy)
        {
            Vector3 scale = HelmetScale;
            if (!(Mathf.Abs(scale.x - _loggedScale.x) > ScaleLogStep || Mathf.Abs(scale.y - _loggedScale.y) > ScaleLogStep
                || Mathf.Abs(scale.z - _loggedScale.z) > ScaleLogStep))
                return;

            _loggedScale = scale;
            VisorPostFxHost.Info(string.Format(CultureInfo.InvariantCulture,
                "helmet scale lossy=({0:0.0000},{1:0.0000},{2:0.0000}) ratio=({3:0.000},{4:0.000},{5:0.000}) (camera right, up, forward; 1 is vanilla's)",
                lossy.x, lossy.y, lossy.z, scale.x, scale.y, scale.z));
        }

        // The helmet rest the frame finds at neither vanilla's authored rest nor that place scaled (a target moved some other
        // way), once a lobby: the live rest in the camera's axes, the helmet scale and the authored rest, so a log shows what
        // the frame follows. Always written, once; the frame's per-frame path only tests a flag.
        internal static void NoteRestElsewhere(Vector3 restInCamera, Vector3 scale)
        {
            if (_restNoted)
                return;

            _restNoted = true;
            Themes.Immersive.GlassVector authored = Themes.Immersive.VisorGlassPoseModel.VanillaRestPosition;
            VisorPostFxHost.Info(string.Format(CultureInfo.InvariantCulture,
                "helmet rest=({0:0.00000},{1:0.00000},{2:0.00000}) m scale=({3:0.0000},{4:0.0000},{5:0.0000}) at neither the authored rest ({6:0.00000},{7:0.00000},{8:0.00000}) m nor that place scaled; the frame follows the rest as moved (once a lobby)",
                restInCamera.x, restInCamera.y, restInCamera.z, scale.x, scale.y, scale.z, authored.X, authored.Y, authored.Z));
        }

        // How far an edge moved up where it crossed the screen at rest (HelmetMotionModel.EdgeRise), frame heights.
        private static float EdgeRise(Vector2 middle, Vector2 left, Vector2 centre, Vector2 right) =>
            HelmetMotionModel.EdgeRise(middle.x, middle.y, left.x, left.y, centre.x, centre.y, right.x, right.y);

        // A flank's live edge rise this frame.
        private static float FlankTravel(int flank)
        {
            int first = flank * 3;
            return EdgeRise(PieceAt[first + 1], PieceAt[first] + PieceMoved[first],
                PieceAt[first + 1] + PieceMoved[first + 1], PieceAt[first + 2] + PieceMoved[first + 2]);
        }

        // A flank's edge rise were its rest edge turned rollRadians (counter-clockwise) about the frame centre and then
        // moved by offset (frame heights): what a ride of the glass marks by them gives the edge there.
        private static float CarriedTravel(int flank, Vector2 offset, float rollRadians)
        {
            int first = flank * 3;
            float cos = Mathf.Cos(rollRadians);
            float sin = Mathf.Sin(rollRadians);
            return EdgeRise(PieceAt[first + 1], Carry(PieceAt[first], offset, cos, sin),
                Carry(PieceAt[first + 1], offset, cos, sin), Carry(PieceAt[first + 2], offset, cos, sin));
        }

        private static Vector2 Carry(Vector2 point, Vector2 offset, float cos, float sin) =>
            new Vector2(cos * point.x - sin * point.y + offset.x, sin * point.x + cos * point.y + offset.y);

        // The brow's and chin's vertical travel this frame (frame heights): each flank's rise (FlankRise) less what the
        // sideways move x and the turn rollRadians alone give it there, averaged.
        private static float Travel(float x, float rollRadians)
        {
            float sum = 0f;
            for (int f = 0; f < Flanks; f++)
            {
                FlankRise[f] = FlankTravel(f);
                sum += FlankRise[f] - CarriedTravel(f, new Vector2(x, 0f), rollRadians);
            }
            return sum / Flanks;
        }

        private static void Publish()
        {
            float roll = RollRadians;
            Vector2 offset = OffsetHeights;
            var value = new Vector4(offset.x, offset.y, Mathf.Sin(roll), Mathf.Cos(roll) - 1f);
            if (!value.Equals(_published))
            {
                _published = value;
                Shader.SetGlobalVector(RigId, value);
            }
        }

        private static void Cause(string cause)
        {
            _cause = cause;
            _causeTime = Time.unscaledTime;
        }

        // The proof lines, under the Pilot only: the throw's excursions (a turn's trail, a landing, a hit; the helmet's
        // turn less the stride's and the breath's share, with the worst screen corner's move) and the stride bob's envelope
        // (step), one line each once settled.
        private static void Watch(in HelmetMotionPose pose, float focal, Camera camera)
        {
            float now = Time.unscaledTime;
            var bob = new Vector2(Mathf.Tan(pose.BobYawDegrees * Mathf.Deg2Rad), Mathf.Tan(pose.BobPitchDegrees * Mathf.Deg2Rad)) * focal;
            float corner = (float)HelmetLookModel.CornerHeights((_yawDegrees - pose.BobYawDegrees) * Mathf.Deg2Rad,
                (_pitchDegrees - pose.BobPitchDegrees) * Mathf.Deg2Rad, camera.fieldOfView, camera.aspect);
            string cause = now - _causeTime <= CauseSeconds ? _cause : Flick;
            Throw.Track(now, _rigOffset - bob, _rigRoll - pose.BobRollDegrees * Mathf.Deg2Rad, corner, cause);
            Stride.Track(now, new Vector2(pose.StrideAcrossHeights, pose.StrideHeights), pose.StrideRollDegrees * Mathf.Deg2Rad, 0f, Step);
        }

        // Visor Debug Rig set: the next DebugFrames renders of the gameplay camera each log one line.
        private static void DebugArm()
        {
            if (_debugEntry == null || !_debugEntry.Value)
                return;

            _debugEntry.Value = false;
            _debugLeft = DebugFrames;
            _debugFrame = 0;
            if (!_debugHooked)
            {
                RenderPipelineManager.beginCameraRendering += DebugCamera;
                _debugHooked = true;
            }
        }

        private static void DebugStop()
        {
            _debugLeft = 0;
            if (!_debugHooked)
                return;

            RenderPipelineManager.beginCameraRendering -= DebugCamera;
            _debugHooked = false;
        }

        // Just before the gameplay camera renders, so the visor is as every writer left it: the helmet as the brow and
        // chin show it (frame heights; roll degrees, the visor's turn about the camera's forward axis, split into the rig's
        // and what is left of vanilla's lag), their centre points' moves, each flank's edge travel at its rest x against
        // what the glass marks' ride (OffsetHeights, RollRadians) gives that edge there (piece/marks, frame heights, a
        // sloped edge's slide in both), the rig's own offset and roll, and the visor's turn against the camera (Euler
        // degrees).
        private static void DebugCamera(ScriptableRenderContext context, Camera camera)
        {
            if (_debugLeft <= 0)
            {
                DebugStop();
                return;
            }
            if (camera == null || !ReferenceEquals(camera, _camera) || _debugLoggedFrame == Time.frameCount)
                return;

            _debugLoggedFrame = Time.frameCount;
            _debugLeft--;
            _debugFrame++;
            GameNetworkManager network = GameNetworkManager.Instance;
            PlayerControllerB local = network != null ? network.localPlayerController : null;
            Transform visor = local != null ? local.localVisor : null;
            var line = new StringBuilder(512);
            line.Append("helmet rig frame ").Append(_debugFrame.ToString(CultureInfo.InvariantCulture));
            if (MeasurePieces(local, camera, out float roll))
            {
                float travel = Travel(_rigOffset.x, roll);
                Vector2 brow = PieceMoved[Flanks * 3];
                Vector2 chin = PieceMoved[Flanks * 3 + 1];
                line.AppendFormat(CultureInfo.InvariantCulture,
                    " helmet=({0:0.0000},{1:0.0000}) roll={2:0.000} (rig {3:0.000} + lag {4:0.000}) brow=({5:0.0000},{6:0.0000}) chin=({7:0.0000},{8:0.0000})",
                    OffsetHeights.x, travel, roll * Mathf.Rad2Deg, _rigRoll * Mathf.Rad2Deg, (roll - _rigRoll) * Mathf.Rad2Deg,
                    brow.x, brow.y, chin.x, chin.y);
                for (int f = 0; f < Flanks; f++)
                    line.AppendFormat(CultureInfo.InvariantCulture, " {0}={1:0.0000}/{2:0.0000}", FlankNames[f], FlankRise[f],
                        CarriedTravel(f, OffsetHeights, RollRadians));
            }
            else
            {
                line.Append(" helmet=none");
            }
            string turn = "none";
            if (visor != null)
            {
                Vector3 euler = (Quaternion.Inverse(camera.transform.rotation) * visor.rotation).eulerAngles;
                turn = string.Format(CultureInfo.InvariantCulture, "({0:0.000},{1:0.000},{2:0.000})",
                    Mathf.DeltaAngle(0f, euler.x), Mathf.DeltaAngle(0f, euler.y), Mathf.DeltaAngle(0f, euler.z));
            }
            line.AppendFormat(CultureInfo.InvariantCulture,
                " rig=({0:0.0000},{1:0.0000}) roll={2:0.000} visor={3}",
                _rigOffset.x, _rigOffset.y, _rigRoll * Mathf.Rad2Deg, turn);
            VisorPostFxHost.Info(line.ToString());
            if (_debugLeft <= 0)
                DebugStop();
        }

        private sealed class Excursion
        {
            private readonly float _open;
            private readonly float _settled;
            private bool _tracking;
            private string _cause;
            private float _start;
            private float _calmSince;
            private Vector2 _peak;
            private float _peakRoll;
            private float _peakCorner;

            internal Excursion(float open, float settled)
            {
                _open = open;
                _settled = settled;
            }

            internal void Drop() => _tracking = false;

            // offset frame heights, roll radians, corner the worst screen corner's move in screen heights.
            internal void Track(float now, Vector2 offset, float roll, float corner, string cause)
            {
                float size = Mathf.Max(Mathf.Max(offset.magnitude, Mathf.Abs(roll) * HelmetMotionModel.ChinReach), corner);
                if (!_tracking)
                {
                    if (!(size > _open))
                        return;
                    _tracking = true;
                    _cause = cause;
                    _start = now;
                    _calmSince = -1f;
                    _peak = offset;
                    _peakRoll = roll;
                    _peakCorner = corner;
                    return;
                }

                if (offset.magnitude > _peak.magnitude)
                    _peak = offset;
                if (Mathf.Abs(roll) > Mathf.Abs(_peakRoll))
                    _peakRoll = roll;
                _peakCorner = Mathf.Max(_peakCorner, corner);
                if (size > _settled)
                {
                    _calmSince = -1f;
                    return;
                }
                if (_calmSince < 0f)
                {
                    _calmSince = now;
                    return;
                }
                if (now - _calmSince < SettleHoldSeconds)
                    return;

                _tracking = false;
                VisorPostFxHost.Info(string.Format(CultureInfo.InvariantCulture,
                    "helmet rig {0} peak offset=({1:0.0000},{2:0.0000}) roll={3:0.00}deg corner={4:0.00}px@{5:0} settled in {6:0.00} s",
                    _cause, _peak.x, _peak.y, _peakRoll * Mathf.Rad2Deg, _peakCorner * ProofHeight, ProofHeight, _calmSince - _start));
            }
        }

        /// <summary>
        /// The local player's <c>LateUpdate</c>: the prefix marks the frame's LateUpdate begun (the rig's frame waits for
        /// it) and gives the visor back vanilla's last pose, so vanilla's lerp runs from its own value. The postfix runs at
        /// Harmony's first priority, ahead of the postfixes of lower priority (a camera mod's, Camera Overhaul's at 0, and
        /// the others on this method at 400 or below), and notes where vanilla left the visor against its target point,
        /// before a camera mod's own postfix turns the camera (<see cref="HelmetVisorGlue.Writes"/>). Every player object
        /// points <c>localVisor</c> at the same helmet, so both act for the local player only.
        /// </summary>
        [HarmonyPatch(typeof(PlayerControllerB), "LateUpdate")]
        private static class VisorPatch
        {
            [HarmonyPrefix]
            private static void Prefix(PlayerControllerB __instance)
            {
                if (!IsLocal(__instance))
                    return;

                _lateFrame = Time.frameCount;
                if (_held)
                    PutBack();
            }

            [HarmonyPostfix]
            [HarmonyPriority(Priority.First)]
            private static void Postfix(PlayerControllerB __instance)
            {
                if (!_installed || _stoodDown || !IsLocal(__instance))
                    return;

                Transform visor = __instance.localVisor;
                Transform point = __instance.localVisorTargetPoint;
                if (visor == null || point == null)
                    return;

                HelmetVisorGlue.Note(ref _snap, Time.frameCount, visor.position, point.position);
            }
        }

        /// <summary>The local player touching ground: a dip by the fall speed, before vanilla's landing resets it.</summary>
        [HarmonyPatch(typeof(PlayerControllerB), "PlayerHitGroundEffects")]
        private static class LandingPatch
        {
            [HarmonyPrefix]
            private static void Prefix(PlayerControllerB __instance)
            {
                if (!_on || _resting || !IsLocal(__instance))
                    return;

                if (HelmetMotionModel.Land(ref _motion, -__instance.fallValueUncapped))
                    Cause(Landing);
            }
        }
    }
}
