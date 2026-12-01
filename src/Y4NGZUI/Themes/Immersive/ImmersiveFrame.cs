using System;
using GameNetcodeStuff;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCore.Lifecycle;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The engine of HUD Theme Immersive: the chat, clock, compass, hotbar, control tips, vitals and utility slot drawn on a
    /// glass layer that rides the helmet, every other surface left to Vanilla. While the saved HUD Theme is Immersive one
    /// <see cref="Canvas.willRenderCanvases"/> handler reads <see cref="ImmersiveFrameGate.Draws"/> each frame; under any
    /// other value there is no handler, no layer and no per-frame work (<see cref="Sync"/>). On a gate flip
    /// <see cref="Draws"/> changes and Core re-reads the active package's renderers
    /// (<c>HudThemePackages.RefreshRenderers</c>), so <see cref="ImmersiveThemePackage"/> hands its surfaces to the
    /// frame's renderers and back to Vanilla, and the swapped graphics rebuild in that same frame.
    /// <para>The layer is a stretched child of the gameplay HUD host's root, just above its prefab layer, so the root's
    /// gate fade hides it and every overlay layer, the loading cover and the pause menu draw over it. Inside it nested
    /// transforms carry content fixed on the glass through the game camera onto the canvas
    /// (<see cref="VisorGlassPoseModel"/>): <c>Eye</c> at the UI eye over the camera picture's centre, <see cref="Under"/>
    /// the glass at rest drawn first, <c>Pose</c> the helmet's motion from rest (a nested canvas with
    /// <see cref="Group"/>), and <see cref="Plane"/>, laid out in frame px and drawn as the frame fits the screen
    /// (<see cref="Fit"/>).
    /// A missing UI camera or picture, a zero-size picture or a non-finite number hides the glass for that frame.</para>
    /// <para>The control-tip lines are the glass tips attachment's, which holds the ControlTips prefab's lines whenever
    /// the frame draws; the cursor beside those lines stays. Client-local presentation: no network state.</para>
    /// </summary>
    internal static class ImmersiveFrame
    {
        private const string Label = "ImmersiveFrame";
        private const string LayerName = "ImmersiveFrame";
        // The helmet rim's effective distance from the eye, metres: the depth at which the frame takes a helmet's shift from its
        // authored place (a helmet scaled about its own origin; none for one scaled about the eye). Fitted on the Pilot from the
        // brow and chin shift at helmet scale 1.039 (brow 0.142 m, chin 0.172 m). It also sets how far the frame follows a visor
        // turned about its own origin (vanilla's lag, with Helmet Immersion off, at Glass Depth 0 or after a rig fault); turns
        // about the eye and the rest pose do not depend on it.
        private const float GlassDepth = 0.156f;
        private const int NotReported = -1;

        private static readonly Canvas.WillRenderCanvases Handler = OnWillRenderCanvases;
        private static readonly Vector3[] Corners = new Vector3[4];
        private static readonly float[] Solved = new float[VisorFrameFit.Groups];

        private static bool _installed;
        private static bool _subscribed;
        // A renderer swap in this handler call, and the handler re-entered from its own canvas rebuild.
        private static bool _swapped;
        private static bool _rebuilding;
        private static GameplayHudHost _host;
        private static RectTransform _layer;
        private static RectTransform _eye;
        private static RectTransform _under;
        private static Canvas _underCanvas;
        private static RectTransform _pose;
        private static RectTransform _plane;
        private static Vector3 _planeScale; // Plane's scale at the frame's full size
        private static Vector3 _restShift; // Pose's place at the helmet's rest pose, from the last placement
        private static Canvas _canvas;
        private static CanvasGroup _group;
        private static VisorInk _ink;
        // The inputs the last "not drawing" line named; NotReported once the frame turned on or stood down, so the next
        // spell off reports again.
        private static int _offInputs = NotReported;

        /// <summary>
        /// True while the frame draws the surfaces it registers: the gate held at the last frame and Core swapped the
        /// renderers. The frame registry reads it for <see cref="ImmersiveThemePackage.GetRenderer"/>.
        /// </summary>
        internal static bool Draws { get; private set; }

        /// <summary>
        /// The glass plane the frame's surfaces lay out on, at <see cref="VisorGlassPoseModel.FramePoint"/> of their frame
        /// px; null without a layer. Lives from <see cref="LayerBuilt"/> to <see cref="LayerDestroying"/>.
        /// </summary>
        internal static RectTransform Plane => _plane;

        /// <summary>
        /// A plane at the glass's rest place under <see cref="Plane"/>, drawn before it on its own canvas and shown with it;
        /// it takes no helmet motion and no fit. Its px are frame px through <see cref="VisorGlassPoseModel.FramePoint"/>, like
        /// <see cref="Plane"/>'s at the frame's full size; null without a layer.
        /// </summary>
        internal static RectTransform Under => _under;

        /// <summary>The glass layer's group (on the nested canvas above <see cref="Plane"/>); null without a layer.</summary>
        internal static CanvasGroup Group => _group;

        /// <summary>
        /// The surfaces' ink boxes (<see cref="VisorInk"/>), one registry per built layer, handed to each surface that
        /// implements <see cref="IVisorInkUser"/> as it builds its objects, with or without the HUD light; null without a layer.
        /// Each surface clears its box as its objects go, before the registry is dropped with the layer.
        /// </summary>
        internal static VisorInk Ink => _ink;

        /// <summary>
        /// The world point of frame px (<paramref name="frameX"/>, <paramref name="frameY"/>; y down) on <see cref="Plane"/> with the
        /// helmet at its rest pose, as the last placement measured it: <c>Eye</c>, then the helmet's rest shift and scale with no
        /// turn, then the plane's place and its scale at the fit (<see cref="Fit"/>). It follows the eye, the helmet's size and the
        /// fit, never the helmet's sway. False without a layer.
        /// </summary>
        internal static bool RestPoint(float frameX, float frameY, out Vector3 world)
        {
            if (_layer == null)
            {
                world = default;
                return false;
            }

            VisorGlassPoseModel.FramePoint(frameX, frameY, out float x, out float y);
            Vector3 onPlane = _plane.localPosition + Vector3.Scale(_plane.localScale, new Vector3(x, y, 0f));
            world = _eye.TransformPoint(_restShift + Vector3.Scale(_pose.localScale, onPlane));
            return true;
        }

        /// <summary>
        /// The frame's fit now (<see cref="VisorFrameFit"/>): its factor, already in <see cref="Plane"/>'s scale, and each side
        /// group's pull, already on the roots that ride it (<see cref="Pin"/>). It outlives the layer: a new layer and a rebuilt
        /// root take it up at once, and the next placement solves it again.
        /// </summary>
        internal static VisorFramePulls Fit { get; } = new VisorFramePulls();

        /// <summary>
        /// <paramref name="root"/> on the glass moves sideways with <paramref name="group"/>'s pull, at once and on every change,
        /// and <paramref name="owner"/>'s ink box (<see cref="VisorInk"/>) and light region (<see cref="VisorHudLight"/>) ride it.
        /// A root that <paramref name="stays"/> sits under a root the group moves and keeps its place: it is moved back by the
        /// pull and its owner's boxes do not move. Call <see cref="Unpin"/> before the root goes.
        /// </summary>
        internal static void Pin(object owner, RectTransform root, VisorFrameGroup group, bool stays = false)
        {
            Fit.Join(owner, root, group, stays);
            Slide(root, Fit.RootX(owner));
        }

        /// <summary><paramref name="owner"/>'s root and boxes ride no pull now.</summary>
        internal static void Unpin(object owner) => Fit.Leave(owner);

        /// <summary>Raised once the layer and its <see cref="Plane"/> exist, before the gate flip that uses them.</summary>
        internal static event Action LayerBuilt;

        /// <summary>
        /// Raised before the layer is let go (theme change, host rebuilt, teardown), while <see cref="Plane"/> still
        /// answers; a host rebuilt under the layer may have destroyed it already.
        /// </summary>
        internal static event Action LayerDestroying;

        /// <summary>Called once from <c>UiPlugin.Awake</c>, before the theme keys bind: the teardown.</summary>
        internal static void Install()
        {
            if (_installed)
                return;

            _installed = true;
            ModuleTickRegistry.RegisterTeardown(ModuleHarmonyIds.Ui, ModuleTeardownOrder.ThemeObservers, Label, Teardown);
        }

        /// <summary>
        /// Follows the saved HUD Theme: subscribes the per-frame handler once while it is Immersive, otherwise
        /// unsubscribes it, gives the frame's surfaces back to Vanilla and destroys the layer. Called when the theme keys
        /// bind and on every change of HUD Theme; idempotent.
        /// </summary>
        internal static void Sync()
        {
            if (ImmersiveFrameSettings.SettingIsImmersive)
            {
                if (!_subscribed)
                {
                    Canvas.willRenderCanvases += Handler;
                    _subscribed = true;
                }
                return;
            }

            StandDown();
        }

        private static void Teardown()
        {
            StandDown();
            _host = null;
            _installed = false;
        }

        private static void StandDown()
        {
            _offInputs = NotReported;
            if (_subscribed)
            {
                Canvas.willRenderCanvases -= Handler;
                _subscribed = false;
            }

            TurnOff();
            DropLayer();
        }

        // Before every canvas draws, after every LateUpdate: the rig has measured the helmet for this frame. An exception
        // out of a willRenderCanvases handler skips the handlers after it, so a fault here is logged once and stands the
        // frame down (Vanilla draws its surfaces, no handler) until the next Sync.
        private static void OnWillRenderCanvases()
        {
            if (_rebuilding)
                return;

            try
            {
                Tick();
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }

        private static void Tick()
        {
            _swapped = false;
            GameplayHudHost host = GameplayHudHost.Instance;
            if (!ReferenceEquals(host, _host) || ((object)_layer != null && _layer == null))
            {
                TurnOff();
                DropLayer();
                _host = host;
            }

            PlayerControllerB player = VisorPostFxHost.LocalPlayer;
            IngamePlayerSettings settings = IngamePlayerSettings.Instance;
            bool themeActive = HudThemePackages.Active is ImmersiveThemePackage;
            bool helmet = HelmetSettings.Immersion;
            bool stages = VisorPostFxHost.StagesAvailable;
            bool pass = VisorPostFxHost.PassEnabled;
            bool hasPlayer = player != null;
            bool alive = hasPlayer && !player.isPlayerDead;
            bool controlled = hasPlayer && player.isPlayerControlled;
            bool flipCamera = settings != null && settings.flipCamera;
            bool draws = host != null
                && ImmersiveFrameGate.Draws(themeActive, helmet, stages, pass, hasPlayer, alive, controlled, !flipCamera);
            if (draws != Draws)
            {
                if (draws)
                    TurnOn(host);
                else
                    TurnOff();
            }

            if (Draws)
                Place(host, player);
            else
                ReportOff(host, themeActive, helmet, stages, pass, hasPlayer, alive, controlled, flipCamera);

            if (_swapped)
                RebuildSwapped();
        }

        // While the frame is off: one Info line naming the gate's inputs and TurnOn's prerequisites, then another only when
        // one of them changes, so a frame with nothing changed costs a few comparisons. layerFailed: the gate and the host
        // held but TurnOn found no HUD canvas to build the layer on.
        private static void ReportOff(GameplayHudHost host, bool themeActive, bool helmet, bool stages, bool pass,
            bool hasPlayer, bool alive, bool controlled, bool flipCamera)
        {
            bool hasHost = host != null;
            bool canvas = hasHost && host.SourceCanvas != null;
            int inputs = (themeActive ? 1 : 0) | (helmet ? 2 : 0) | (stages ? 4 : 0) | (pass ? 8 : 0) | (hasPlayer ? 16 : 0)
                | (alive ? 32 : 0) | (controlled ? 64 : 0) | (flipCamera ? 128 : 0) | (hasHost ? 256 : 0) | (canvas ? 512 : 0);
            if (inputs == _offInputs)
                return;

            _offInputs = inputs;
            bool layerFailed = hasHost
                && ImmersiveFrameGate.Draws(themeActive, helmet, stages, pass, hasPlayer, alive, controlled, !flipCamera);
            VisorPostFxHost.Info($"immersive frame not drawing (HUD Theme Immersive): active={(themeActive ? "Immersive" : "Vanilla")} "
                + $"helmet={helmet} stages={stages} pass={pass} player={hasPlayer} alive={alive} controlled={controlled} "
                + $"flipCamera={flipCamera} host={hasHost} canvas={canvas} layerFailed={layerFailed}");
        }

        private static void Fail(Exception fault)
        {
            UiPlugin.Log?.LogError($"[Y4NGZUI] {Label} stood down until HUD Theme changes; Vanilla draws its surfaces: {fault}");
            try
            {
                StandDown();
            }
            catch (Exception e)
            {
                UiPlugin.Log?.LogError($"[Y4NGZUI] {Label} stand-down failed: {e}");
            }
        }

        // Canvas.ForceUpdateCanvases raises preWillRenderCanvases and willRenderCanvases again (managed), and this handler
        // returns at once while it runs. The swap's graphics rebuild in that forced pass, or, when the UI and TMP rebuild
        // handlers come after this one, in this frame's own pass; either way before this frame draws.
        private static void RebuildSwapped()
        {
            _swapped = false;
            _rebuilding = true;
            try
            {
                Canvas.ForceUpdateCanvases();
            }
            finally
            {
                _rebuilding = false;
            }
        }

        private static void TurnOn(GameplayHudHost host)
        {
            if ((object)_layer == null && !BuildLayer(host))
                return;
            _layer.gameObject.SetActive(true);
            Draws = true;
            _offInputs = NotReported;
            HudThemePackages.RefreshRenderers();
            _swapped = true;
            VisorPostFxHost.Info("immersive frame on");
        }

        // Vanilla back for the frame's surfaces and the layer hidden; nothing while off.
        private static void TurnOff()
        {
            if (!Draws)
                return;

            Draws = false;
            HudThemePackages.RefreshRenderers();
            _swapped = true;
            if (_layer != null)
                _layer.gameObject.SetActive(false);
            VisorPostFxHost.Info("immersive frame off");
        }

        // The rig's frame first (the glass reads its poses), then the glass's placement, timed apart from it.
        private static void Place(GameplayHudHost host, PlayerControllerB player)
        {
            HelmetRig.Frame();
            long start = VisorFrameCost.Begin();
            PlaceGlass(host, player);
            VisorFrameCost.End(VisorFrameCost.Place, start);
        }

        // Eye over the picture's centre at the UI eye's depth, scaled for the live camera; Pose the helmet's motion and size;
        // then the frame's fit for the screen.
        private static void PlaceGlass(GameplayHudHost host, PlayerControllerB player)
        {
            Canvas canvas = host.SourceCanvas;
            Camera ui = canvas != null ? canvas.worldCamera : null;
            HUDManager hud = HUDManager.Instance;
            RectTransform picture = hud != null && hud.playerScreenTexture != null ? hud.playerScreenTexture.rectTransform : null;
            Camera game = player.gameplayCamera;
            if (ui == null || picture == null || game == null)
            {
                ShowGlass(false);
                return;
            }

            picture.GetWorldCorners(Corners);
            Vector3 low = _layer.InverseTransformPoint(Corners[0]);
            Vector3 high = _layer.InverseTransformPoint(Corners[2]);
            Vector3 eye = _layer.InverseTransformPoint(ui.transform.position);
            float width = high.x - low.x;
            float height = high.y - low.y;
            float aspect = game.aspect;
            float fov = game.fieldOfView;
            VisorGlassPoseModel.EyeScale(width, height, aspect, fov, -eye.z, GlassDepth, out float scaleX, out float scaleY, out float scaleZ);
            Motion(out Quaternion turn, out Vector3 shift, out Vector3 helmetScale, out Vector3 restShift);
            float centreX = (low.x + high.x) * 0.5f;
            float centreY = (low.y + high.y) * 0.5f;
            if (!(width > 0f) || !(height > 0f) || !(-eye.z > 0f) || !(aspect > 0f) || !(fov > 0f) || !(fov < 180f)
                || !Finite(scaleX) || !Finite(scaleY) || !Finite(scaleZ) || !Finite(centreX) || !Finite(centreY)
                || !Finite(eye.z) || !Finite(turn.x) || !Finite(turn.y) || !Finite(turn.z) || !Finite(turn.w)
                || !Finite(shift.x) || !Finite(shift.y) || !Finite(shift.z)
                || !Finite(restShift.x) || !Finite(restShift.y) || !Finite(restShift.z)
                || !(helmetScale.x > 0f) || !(helmetScale.y > 0f) || !(helmetScale.z > 0f)
                || !Finite(helmetScale.x) || !Finite(helmetScale.y) || !Finite(helmetScale.z))
            {
                ShowGlass(false);
                return;
            }

            _eye.localPosition = new Vector3(centreX, centreY, eye.z);
            _eye.localScale = new Vector3(scaleX, scaleY, scaleZ);
            _pose.localRotation = turn;
            _pose.localPosition = shift;
            _pose.localScale = helmetScale;
            _restShift = restShift;
            FitGlass(width, height, centreX - eye.x, centreY - eye.y, aspect, fov, -eye.z, restShift, helmetScale, eye);
            ShowGlass(true);
        }

        // The fit (VisorFrameFit) for the screen the layer covers, at the helmet's rest pose (its scale and the shift that
        // gives, no turn): Plane's factor, every pinned root and the light's regions, written only when Fit takes the fit
        // (a move past the rig's rounding noise, or a factor or pull onto or off its rest value: factor 1, pull 0). The
        // picture's centre and the layer's edges are taken from the UI camera, as the composition measures them.
        private static void FitGlass(float width, float height, float centreX, float centreY, float aspect, float fov, float eyeDistance,
            Vector3 restShift, Vector3 helmetScale, Vector3 eye)
        {
            Rect screen = _layer.rect;
            VisorGlassPoseModel.VisibleSpan(width, height, centreX, centreY, aspect, fov, eyeDistance, GlassDepth, VisorGlassMotion.Glass(restShift),
                VisorGlassMotion.Glass(helmetScale), screen.xMin - eye.x, screen.xMax - eye.x, screen.yMin - eye.y, screen.yMax - eye.y,
                out float left, out float right, out float top, out float bottom);
            VisorFrameFit.Solve(left, right, top, bottom, out float factor, Solved);
            if (!(factor > 0f) || !Fit.Take(factor, Solved))
                return;

            _plane.localScale = _planeScale * factor;
            for (int i = 0; i < Fit.Count; i++)
                Slide(Fit.Root(i) as RectTransform, Fit.RootX(i));
            VisorHudLight.Repull();
        }

        // A pinned root at frame x `x` on its parent; nothing when it is gone or already there.
        private static void Slide(RectTransform root, float x)
        {
            if (root == null)
                return;
            Vector2 at = root.anchoredPosition;
            if (at.x != x)
                root.anchoredPosition = new Vector2(x, at.y);
        }

        // The helmet's motion from rest in the gameplay camera's space, from the rig's poses, and its size against vanilla's
        // (HelmetRig.HelmetScale, Pose's own scale); none while the rig measures nothing. The poses are expressed against the
        // camera pose they were read with (HelmetRig.CameraPose), so poses read a frame earlier (the stood-down rig measures at
        // render time) keep their place. restShift is the shift at the rest pose against the authored rest place: zero for a
        // helmet of vanilla's size at vanilla's place and for a helmet scaled about the eye (a target moved some other way
        // carries the frame).
        private static void Motion(out Quaternion turn, out Vector3 shift, out Vector3 scale, out Vector3 restShift)
        {
            scale = HelmetRig.HelmetScale;
            if (!HelmetRig.Measured)
            {
                turn = Quaternion.identity;
                restShift = Vector3.zero;
                shift = Vector3.zero;
                return;
            }

            Pose camera = HelmetRig.CameraPose;
            Pose rest = HelmetRig.RestPose;
            Pose live = HelmetRig.LivePose;
            if (!VisorGlassMotion.Compute(camera.position, camera.rotation, rest.position, rest.rotation, live.position, live.rotation,
                    scale, out turn, out shift, out restShift, out Vector3 restInCamera))
                HelmetRig.NoteRestElsewhere(restInCamera, scale);
        }

        // False without the HUD canvas. The layer takes the canvas's own layer: the nested canvas on Pose renders on its
        // own object's layer, and the UI camera culls any layer it does not draw (the host's own object sits on Default).
        private static bool BuildLayer(GameplayHudHost host)
        {
            Canvas canvas = host.SourceCanvas;
            if (canvas == null)
                return false;

            int layer = canvas.gameObject.layer;
            _layer = NewRect(LayerName, host.transform, layer);
            _layer.anchorMin = Vector2.zero;
            _layer.anchorMax = Vector2.one;
            _layer.offsetMin = Vector2.zero;
            _layer.offsetMax = Vector2.zero;
            RectTransform prefabs = host.PrefabLayer;
            if (prefabs != null)
                _layer.SetSiblingIndex(prefabs.GetSiblingIndex() + 1);

            _eye = NewRect("Eye", _layer, layer);
            VisorGlassPoseModel.PlaneScale(GlassDepth, out float planeX, out float planeY);
            var planeScale = new Vector3(planeX, planeY, 1f);
            var planePosition = new Vector3(0f, 0f, GlassDepth);
            _under = NewRect("Under", _eye, layer);
            _underCanvas = _under.gameObject.AddComponent<Canvas>();
            _under.localPosition = planePosition;
            _under.localScale = planeScale;
            _pose = NewRect("Pose", _eye, layer);
            _canvas = _pose.gameObject.AddComponent<Canvas>();
            _group = _pose.gameObject.AddComponent<CanvasGroup>();
            _group.interactable = false;
            _group.blocksRaycasts = false;
            _plane = NewRect("Plane", _pose, layer);
            _plane.localPosition = planePosition;
            _planeScale = planeScale;
            _plane.localScale = planeScale * Fit.Factor;
            _ink = new VisorInk(Fit);
            Raise(LayerBuilt, nameof(LayerBuilt));
            return true;
        }

        // Forgets the layer, destroying it when it still exists; nothing without one.
        private static void DropLayer()
        {
            if ((object)_layer == null)
                return;

            Raise(LayerDestroying, nameof(LayerDestroying));
            if (_layer != null)
                UnityEngine.Object.Destroy(_layer.gameObject);
            _layer = null;
            _eye = null;
            _under = null;
            _underCanvas = null;
            _pose = null;
            _plane = null;
            _canvas = null;
            _group = null;
            _ink = null;
        }

        private static RectTransform NewRect(string name, Transform parent, int layer)
        {
            var node = new GameObject(name, typeof(RectTransform)) { layer = layer };
            var rect = (RectTransform)node.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = Vector2.zero;
            return rect;
        }

        private static void ShowGlass(bool shown)
        {
            if (_canvas.enabled != shown)
                _canvas.enabled = shown;
            if (_underCanvas.enabled != shown)
                _underCanvas.enabled = shown;
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private static void Raise(Action handlers, string name)
        {
            if (handlers == null)
                return;

            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try
                {
                    ((Action)callback)();
                }
                catch (Exception e)
                {
                    UiPlugin.Log?.LogWarning($"[Y4NGZUI] {Label} {name} reader failed: {e.Message}");
                }
            }
        }
    }
}
