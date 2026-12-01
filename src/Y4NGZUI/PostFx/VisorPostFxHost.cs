using System;
using System.Text;
using BepInEx.Bootstrap;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Y4NGZCompany.ShipSystems.Rendering;
using Y4NGZCore.Lifecycle;

namespace Y4NGZUI
{
    /// <summary>
    /// #1789 (W5-A): the visor post-process host. Owns one <see cref="CustomPassVolume"/> (a <c>HideAndDontSave</c>
    /// object) at <c>BeforePostProcess</c> holding one <see cref="VisorPostFxPass"/>, targeted at the local player's
    /// <c>gameplayCamera</c> only, the CustomPass frame-setting lease on that camera, the stage list (fixed order Glass,
    /// Rain, Crack, Blood, Fog, Debug) and the shared blit material. It is the only code that touches the camera's HDRP
    /// objects. Client-local presentation: every input is the local player's own state, so host and client are
    /// identical and there is nothing to sync, late join included.
    /// <para>
    /// The tick resolves the camera, keeps the volume and the lease on it (a volume without a camera is disabled: a
    /// null target camera would run for every camera), switches the pass off with Show Visor off or the first-person
    /// visor hidden (<see cref="VisorPostFxGate"/>), and computes the active stage set once into cached arrays. With
    /// ImmersiveVisor loaded it installs nothing and stays inert
    /// (<see cref="VisorPostFxCoexistence"/>), decided on the first tick with a local player because BepInEx's
    /// plugin table is not complete at our Awake (<c>ModCompatArbitration</c>).
    /// </para>
    /// </summary>
    internal static class VisorPostFxHost
    {
        private const string LogPrefix = "[VisorPostFx] ";
        private const string LeaseName = "Y4NGZUI Visor FX";
        private const string VolumeObjectName = "Y4NGZUI_VisorPostFxVolume";
        private const string PassName = "Y4NGZUI Visor FX";
        private const string BlitPassName = "VisorBlit";

        // VisorStageChain order: index i is the slot named VisorStageChain.StageNames[i].
        private static readonly IVisorStage[] Stages =
        {
            new VisorGlassStage(),
            new VisorRainStage(),
            new VisorCrackStage(),
            new VisorBloodStage(),
            new VisorFogStage(),
            new VisorDebugStage(),
        };

        private static readonly bool[] Active = new bool[VisorStageChain.StageCount];
        private static readonly int[] Order = new int[VisorStageChain.StageCount];

        // The stage reset callbacks, cached so a reset allocates no delegate.
        private static readonly Action<int> StageReset = ResetStageAt;
        private static readonly Action<int, Exception> StageResetFailed = WarnStageResetFailed;
        private static readonly Action SessionRelease = ReleaseSession;

        private static bool _installed;
        private static bool _coexistenceDecided;
        private static bool _stagesAllowed;
        private static bool _faulted;
        private static int _activeCount;
        private static PlayerControllerB _local;
        private static Camera _camera;
        private static CameraRenderLease _lease;
        private static GameObject _volumeObject;
        private static CustomPassVolume _volume;
        private static VisorPostFxPass _pass;
        private static Texture _rainHeight;
        private static bool _blitResolved;
        private static Material _blitMaterial;
        private static int _blitPass;
        // The helmet (the visor's first child, the ScavengerHelmet) and its renderer, resolved once per helmet object.
        private static Transform _visor;
        private static Transform _helmet;
        private static MeshRenderer _helmetRenderer;
        private static bool _visorShown;

        /// <summary>
        /// The rain height map stages read (<see cref="VisorFrameInfo.RainHeight"/>); <c>Texture2D.blackTexture</c>
        /// until the rain stage publishes its RT here. Set it back to null when the RT goes.
        /// </summary>
        internal static Texture RainHeight
        {
            get => _rainHeight != null ? _rainHeight : Texture2D.blackTexture;
            set => _rainHeight = value;
        }

        /// <summary>
        /// R6-R (#1882): the glass wetness stages read (<see cref="VisorFrameInfo.RainWetness"/>): wetness x (1 - drying) of
        /// the rain simulation, 0..1. The rain stage sets it where it publishes <see cref="RainHeight"/> and refreshes it
        /// every frame it draws; 0 by default and set back to 0 wherever the height is unpublished (and with the height at
        /// teardown), so it is 0 whenever nothing is published.
        /// </summary>
        internal static float RainWetness { get; set; }

        /// <summary>Active stages this tick; 0 with Show Visor off, the visor hidden, no camera, ImmersiveVisor loaded or after a stage fault.</summary>
        internal static int ActiveCount => _activeCount;

        /// <summary>
        /// #1789 (W5-C): stages can run at all: installed, ImmersiveVisor ruled out (decided on the first tick with a local
        /// player), the volume and the pass exist, no fault and Show Visor on. Says nothing about a camera this frame, the
        /// visor shown this frame (the cart and the mainframe seat hide the helmet's renderers themselves) or a stage's own
        /// content; the crack stage reads it so vanilla's cracks stay up whenever ours cannot draw.
        /// </summary>
        internal static bool StagesAvailable =>
            _installed
            && _coexistenceDecided
            && _stagesAllowed
            && _volume != null
            && _pass != null
            && !_faulted
            && !VisorSettings.HidesVisor;

        /// <summary>
        /// The visor stack can never run this session: the first tick with a local player decided coexistence and then
        /// ruled stages out (ImmersiveVisor, VR, or a volume that could not be added) or a stage faulted (until the next
        /// lobby). False before that tick, while the camera, volume or pass is not up yet, and with the visor hidden:
        /// those pass. Read by the settings page, so the Theme row can say Immersive's frame stays off.
        /// </summary>
        internal static bool StagesCannotRun => _coexistenceDecided && (!_stagesAllowed || _faulted);

        /// <summary>The local player the last tick resolved.</summary>
        internal static PlayerControllerB LocalPlayer => _local;

        /// <summary>
        /// #1789 (W5-F B1): the local player's first-person visor was shown at the last tick with a local player and a
        /// camera (false after one without): the helmet's <c>MeshRenderer</c> enabled and the helmet within 1 m of the
        /// gameplay camera (<see cref="VisorRainModel.VisorShown"/>). No visor, helmet or renderer counts as hidden. The
        /// tick sets it before it reads any stage's <c>IsActive</c>, so a stage reading it there sees this frame's value.
        /// </summary>
        internal static bool VisorShown => _visorShown;

        /// <summary>The custom pass exists and is enabled (false with Show Visor off or the visor hidden).</summary>
        internal static bool PassEnabled => _pass != null && _pass.enabled;

        /// <summary>False until the first tick with a local player decides coexistence, with ImmersiveVisor loaded, and when the volume cannot be added.</summary>
        internal static bool StagesAllowed => _stagesAllowed;

        /// <summary>Which rim source the pass used last (None before any active frame).</summary>
        internal static VisorRimSource RimSource => _pass != null ? _pass.RimSource : VisorRimSource.None;

        /// <summary>
        /// The shared <c>Hidden/Y4NGZ/Visor/Blit</c> material, or null when the bundle lacks the shader or the GPU does
        /// not support it (<c>VisorAssets.GetShader</c> then wrote its one Info line). Resolved once, when the volume is
        /// created or on first use.
        /// </summary>
        internal static Material BlitMaterial
        {
            get
            {
                if (!_blitResolved)
                    ResolveBlit();
                return _blitMaterial;
            }
        }

        /// <summary>The blit material's pass index (0, <c>VisorBlit</c>).</summary>
        internal static int BlitPass => _blitPass;

        /// <summary>Called once from <c>UiPlugin.Awake</c>. Teardown 450 releases everything before <c>VisorAssets.Unload</c>.</summary>
        internal static void Install(Harmony harmony)
        {
            if (_installed)
                return;

            _installed = true;
            WarnOnSlotMismatch();
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Ui,
                ModuleTeardownOrder.GameplayHudSurfaces,
                "VisorPostFxHost",
                Uninstall);
            if (harmony != null)
            {
                try
                {
                    harmony.PatchAll(typeof(VisorPostFxResetPatches));
                }
                catch (Exception e)
                {
                    UiPlugin.Log?.LogWarning($"[Y4NGZUI] {nameof(VisorPostFxResetPatches)} was not applied "
                        + $"({e.GetType().Name}: {e.Message}); the visor post-process stages reset on disconnect only.");
                }
            }
            ModuleTickRegistry.RegisterTick(
                ModuleHarmonyIds.Ui,
                ModuleTickOrder.GameplayUiVisibility,
                "VisorPostFxHost",
                Tick);
        }

        /// <summary>
        /// The round reset (revive, ship leave): the key light's easing
        /// (<see cref="VisorGlassState.Reset"/>), the condensation plan, then every stage drops what belongs to the moment
        /// (<see cref="VisorStageResets.Round"/>).
        /// </summary>
        internal static void ResetStages()
        {
            VisorGlassState.Reset();
            HelmetAudio.ResetForRound();
            VisorStageResets.Round(Stages.Length, StageReset, StageResetFailed);
        }

        /// <summary>
        /// The session reset (a left lobby): the round reset, then give the camera back (lease and volume), forget the
        /// helmet and clear the glass state (<see cref="VisorStageResets.Session"/>).
        /// </summary>
        internal static void ResetForSession() =>
            VisorStageResets.Session(Stages.Length, StageReset, StageResetFailed, SessionRelease);

        private static void ResetStageAt(int index) => Stages[index].Reset();

        private static void WarnStageResetFailed(int index, Exception e) =>
            UiPlugin.Log?.LogWarning($"[Y4NGZUI] Visor FX {Stages[index].Name} stage reset failed: {e}");

        private static void ReleaseSession()
        {
            Untarget();
            _local = null;
            ForgetHelmet();
            VisorGlassState.Reset();
            _faulted = false;
            if (_pass != null)
                _pass.ForgetSession();
        }

        /// <summary>True for the camera the volume targets now, the local player's gameplay camera.</summary>
        internal static bool IsTargetCamera(Camera camera) => camera != null && camera == _camera;

        /// <summary>The stage run at <paramref name="step"/> of this tick's active set (0 ≤ step &lt; <see cref="ActiveCount"/>).</summary>
        internal static IVisorStage ActiveStage(int step) => Stages[Order[step]];

        /// <summary>
        /// This frame's shared stage inputs for <paramref name="camera"/> at its actual pixel size. The helmet offset and
        /// scale come from <paramref name="rim"/>, which drew <paramref name="rimMask"/>: identity (0, 0, 1) unless it drew
        /// a live helmet's silhouette. The live pose includes the helmet rig's sway (<see cref="HelmetRig.OffsetHeights"/>),
        /// so the sway is taken out of the offset: every composite adds it back, with the rig's roll, through
        /// <c>_Y4HelmetRig</c> (<c>VisorRigHelmetUv</c> in <c>visor-glass-field.hlsl</c>). The frame carries the sway and
        /// the roll (<see cref="VisorFrameInfo.RigOffsetX"/>, <see cref="VisorFrameInfo.RigRoll"/>) for a stage that places
        /// something at a screen point.
        /// </summary>
        internal static VisorFrameInfo BuildFrameInfo(Camera camera, int width, int height, Texture rimMask, VisorRimMaskPass rim)
        {
            Transform view = camera.transform;
            VisorGravityModel.Project(
                Vector3.Dot(Vector3.down, view.right),
                Vector3.Dot(Vector3.down, view.up),
                out float gravityX,
                out float gravityY);
            float lookUpDot = Vector3.Dot(view.forward, Vector3.up);
            PlayerControllerB local = _local;
            bool sprinting = local != null && local.isSprinting;
            float helmetOffsetU = 0f;
            float helmetOffsetV = 0f;
            float helmetScale = 1f;
            bool helmet = rim != null && rim.TryHelmetSpace(local, camera, out helmetOffsetU, out helmetOffsetV, out helmetScale);
            Vector2 sway = HelmetRig.OffsetHeights;
            if (helmet)
            {
                helmetOffsetU -= sway.x / (height > 0 ? (float)width / height : 1f);
                helmetOffsetV -= sway.y;
            }

            return new VisorFrameInfo(
                width, height, Time.deltaTime, gravityX, gravityY, lookUpDot, sprinting, rimMask, RainHeight,
                helmetOffsetU, helmetOffsetV, helmetScale, RainWetness, sway.x, sway.y, HelmetRig.RollRadians);
        }

        /// <summary>A stage threw inside the pass: one warning, and the pass stays inert until the next lobby.</summary>
        internal static void Fault(Exception e)
        {
            _activeCount = 0;
            if (_faulted)
                return;

            _faulted = true;
            UiPlugin.Log?.LogWarning($"[Y4NGZUI] The visor post-process threw ({e.GetType().Name}: {e.Message}); "
                + $"its stages stay off until the next lobby.\n{e}");
        }

        /// <summary>
        /// A Pilot run (<c>Y4NGZ_PILOT=1</c>), read once: the per-event measurement lines (a sway's peak, a glare scale, a
        /// hit, a knock, an exhale and its puff) print only then. Check it before formatting such a line.
        /// </summary>
        internal static readonly bool PilotLines = PilotConfigReload.IsPilotRun();

        /// <summary>One <c>[VisorPostFx]</c> Info line.</summary>
        internal static void Info(string message) => UiPlugin.Log?.LogInfo(LogPrefix + message);

        private static void Tick()
        {
            if (!_installed)
                return;

            GameNetworkManager network = GameNetworkManager.Instance;
            PlayerControllerB local = network != null ? network.localPlayerController : null;
            _local = local;
            if (local == null)
            {
                Untarget();
                return;
            }

            if (!_coexistenceDecided)
                DecideCoexistence();
            if (!_stagesAllowed)
                return;

            Camera camera = local.gameplayCamera;
            if (camera == null)
            {
                Untarget();
                return;
            }

            if (!EnsureVolume(camera))
                return;
            if (camera != _camera)
                Retarget(camera);
            if (!_volume.enabled)
                _volume.enabled = true;

            // Off with Show Visor off, and with the visor hidden from an alive, controlled player (the cart's third-person
            // camera, the mainframe seat). Off, no stage is read or reset: each carries on from its own state.
            _visorShown = ProbeVisorShown(local, camera);
            bool passOn = VisorPostFxGate.PassOn(VisorSettings.HidesVisor, !local.isPlayerDead, local.isPlayerControlled, _visorShown);
            if (_pass.enabled != passOn)
                _pass.enabled = passOn;

            if (VisorPostFxGate.RunsStages(passOn, _faulted))
            {
                for (int i = 0; i < Stages.Length; i++)
                    Active[i] = Stages[i].IsActive;
            }

            _activeCount = VisorPostFxGate.ActiveCount(passOn, _faulted, Active, Order);

            // R6-F (#1882): the fog or rain stage is due to draw on a camera that renders this frame. The stamp comes only
            // with the draw, so vanilla's condensation sprite goes here, after its HUD update and before the frame renders.
            if (_activeCount > 0
                && (Active[VisorStageChain.Fog] || Active[VisorStageChain.Rain])
                && _camera != null
                && _camera.isActiveAndEnabled
                && VisorCondensationSuppression.PlanDraw(Time.frameCount))
            {
                VisorCondensationPatch.HideBeforeRender();
            }
        }

        /// <summary>
        /// The first-person visor is on the eye and drawn: the helmet renderer enabled and the helmet within 1 m of
        /// <paramref name="camera"/>. No visor, helmet or renderer counts as hidden (the v1 overlays drew nothing then).
        /// </summary>
        private static bool ProbeVisorShown(PlayerControllerB local, Camera camera)
        {
            Transform visor = local.localVisor;
            Transform helmet = visor != null && visor.childCount > 0 ? visor.GetChild(0) : null;
            if (visor != _visor || helmet != _helmet)
            {
                _visor = visor;
                _helmet = helmet;
                _helmetRenderer = helmet != null ? helmet.GetComponent<MeshRenderer>() : null;
            }

            if (_helmetRenderer == null)
                return false;

            float gapSqr = (helmet.position - camera.transform.position).sqrMagnitude;
            return VisorRainModel.VisorShown(_helmetRenderer.enabled, gapSqr);
        }

        private static void ForgetHelmet()
        {
            _visor = null;
            _helmet = null;
            _helmetRenderer = null;
            _visorShown = false;
        }

        private static void DecideCoexistence()
        {
            _coexistenceDecided = true;
            Func<string, bool> loaded = guid => Chainloader.PluginInfos.ContainsKey(guid);
            _stagesAllowed = VisorPostFxCoexistence.StagesAllowed(loaded);
            // VR alone logs nothing here: LcvrSession logs the VR session once for the HUD and the visor together.
            string line = _stagesAllowed ? null : VisorPostFxCoexistence.LogLine(loaded);
            if (line != null)
                UiPlugin.Log?.LogInfo(line);
        }

        /// <summary>Creates the volume and the pass once; true while both exist.</summary>
        private static bool EnsureVolume(Camera camera)
        {
            if (_volume != null && _pass != null)
                return true;

            // A new volume has no target yet: forget the old one so the caller's Retarget points it and moves the lease.
            ReleaseLease();
            _camera = null;
            if (_volumeObject == null)
            {
                _volumeObject = new GameObject(VolumeObjectName)
                {
                    hideFlags = HideFlags.HideAndDontSave,
                };
                UnityEngine.Object.DontDestroyOnLoad(_volumeObject);
            }

            _volume = _volumeObject.GetComponent<CustomPassVolume>();
            if (_volume == null)
                _volume = _volumeObject.AddComponent<CustomPassVolume>();
            if (_volume == null)
            {
                UiPlugin.Log?.LogWarning("[Y4NGZUI] The visor post-process could not add its CustomPassVolume; its stages stay off.");
                _stagesAllowed = false;
                return false;
            }

            // Disabled until Retarget points it at the camera: a volume with no target camera runs for every camera.
            _volume.enabled = false;
            _volume.isGlobal = true;
            _volume.injectionPoint = CustomPassInjectionPoint.BeforePostProcess;
            _volume.customPasses.Clear();
            // The volume was destroyed from outside while the pass lived on: free its frames, mask and material first.
            if (_pass != null)
            {
                try
                {
                    _pass.ReleaseResources();
                }
                catch (Exception e)
                {
                    UiPlugin.Log?.LogWarning($"[Y4NGZUI] Visor FX could not release the replaced pass's resources: {e}");
                }

                _pass = null;
            }
            _pass = new VisorPostFxPass
            {
                name = PassName,
                enabled = true,
                targetColorBuffer = CustomPass.TargetBuffer.Camera,
                targetDepthBuffer = CustomPass.TargetBuffer.None,
                clearFlags = ClearFlag.None,
            };
            _volume.customPasses.Add(_pass);
            Info($"installed volume camera={camera.name}");
            ProbeVolumes();
            // Once, so the blit shader's state is on record even while the debug view stays Final.
            if (!_blitResolved)
                ResolveBlit();
            return true;
        }

        /// <summary>Points the volume at <paramref name="camera"/> and moves the CustomPass lease to it.</summary>
        private static void Retarget(Camera camera)
        {
            ReleaseLease();
            _camera = camera;
            _volume.targetCamera = camera;
            ProbeFrameSettings("before", camera);
            bool acquired = CameraRenderProfile.TryAcquireFrameSetting(
                camera, FrameSettingsField.CustomPass, true, LeaseName, out _lease);
            ProbeFrameSettings("after", camera);
            Info($"lease acquired={acquired}");
        }

        /// <summary>No camera to run on: give the lease back and disable the volume.</summary>
        private static void Untarget()
        {
            ReleaseLease();
            _camera = null;
            _activeCount = 0;
            _visorShown = false;
            if (_volume != null && _volume.enabled)
                _volume.enabled = false;
        }

        private static void ReleaseLease()
        {
            CameraRenderLease lease = _lease;
            _lease = null;
            if (lease == null)
                return;

            lease.Dispose();
            Info("lease released");
        }

        private static void ResolveBlit()
        {
            _blitResolved = true;
            Shader shader = VisorAssets.GetShader(VisorAssetAddresses.BlitShader);
            if (shader == null)
                return;

            _blitMaterial = CoreUtils.CreateEngineMaterial(shader);
            int pass = _blitMaterial.FindPass(BlitPassName);
            _blitPass = pass >= 0 ? pass : 0;
            Info($"blit shader name={shader.name} supported={shader.isSupported} pass={pass}");
        }

        /// <summary>Teardown 450, before <c>VisorAssets.Unload</c>. Idempotent.</summary>
        private static void Uninstall()
        {
            if (!_installed)
                return;

            _installed = false;
            Untarget();
            for (int i = 0; i < Stages.Length; i++)
            {
                IVisorStage stage = Stages[i];
                try
                {
                    stage.Dispose();
                }
                catch (Exception e)
                {
                    UiPlugin.Log?.LogWarning($"[Y4NGZUI] Visor FX {stage.Name} stage dispose failed: {e}");
                }
            }

            if (_pass != null)
            {
                _pass.ReleaseResources();
                _pass = null;
            }

            if (_blitMaterial != null)
                CoreUtils.Destroy(_blitMaterial);
            _blitMaterial = null;
            _blitResolved = false;
            _blitPass = 0;

            if (_volumeObject != null)
                UnityEngine.Object.Destroy(_volumeObject);
            _volumeObject = null;
            _volume = null;

            _rainHeight = null;
            RainWetness = 0f;
            _local = null;
            ForgetHelmet();
            VisorGlassState.Reset();
            _activeCount = 0;
            _faulted = false;
            _coexistenceDecided = false;
            _stagesAllowed = false;
        }

        private static void WarnOnSlotMismatch()
        {
            for (int i = 0; i < Stages.Length; i++)
            {
                string expected = i < VisorStageChain.StageNames.Length ? VisorStageChain.StageNames[i] : null;
                if (!string.Equals(Stages[i].Name, expected, StringComparison.Ordinal))
                    UiPlugin.Log?.LogWarning($"[Y4NGZUI] Visor FX stage slot {i} holds '{Stages[i].Name}'; the chain expects '{expected}'.");
            }
        }

        /// <summary>
        /// Every <see cref="CustomPassVolume"/> loaded in a scene (hidden ones included), once, so other mods' volumes
        /// (LethalSponge's among them) are on record next to ours.
        /// </summary>
        private static void ProbeVolumes()
        {
            CustomPassVolume[] volumes = Resources.FindObjectsOfTypeAll<CustomPassVolume>();
            var line = new StringBuilder(256);
            for (int i = 0; i < volumes.Length; i++)
            {
                CustomPassVolume volume = volumes[i];
                if (volume == null || !volume.gameObject.scene.IsValid())
                    continue;

                Camera target = volume.targetCamera;
                line.Clear();
                line.Append("volume name=").Append(volume.gameObject.name)
                    .Append(" injection=").Append(volume.injectionPoint)
                    .Append(" priority=").Append(volume.priority)
                    .Append(" enabled=").Append(volume.enabled)
                    .Append(" active=").Append(volume.gameObject.activeInHierarchy)
                    .Append(" global=").Append(volume.isGlobal)
                    .Append(" target=").Append(target != null ? target.name : "none")
                    .Append(" passes=[");
                if (volume.customPasses != null)
                {
                    for (int p = 0; p < volume.customPasses.Count; p++)
                    {
                        CustomPass pass = volume.customPasses[p];
                        if (p > 0)
                            line.Append(", ");
                        if (pass == null)
                            line.Append("null");
                        else
                            line.Append(pass.name).Append(':').Append(pass.enabled);
                    }
                }

                line.Append(']');
                Info(line.ToString());
            }
        }

        /// <summary>The camera's own CustomPass and CustomPostProcess frame settings, around the lease acquire.</summary>
        private static void ProbeFrameSettings(string phase, Camera camera)
        {
            HDAdditionalCameraData data = camera.GetComponent<HDAdditionalCameraData>();
            if (data == null)
            {
                Info($"frame-settings {phase} camera={camera.name} no HDAdditionalCameraData");
                return;
            }

            FrameSettings settings = data.renderingPathCustomFrameSettings;
            BitArray128 mask = data.renderingPathCustomFrameSettingsOverrideMask.mask;
            Info($"frame-settings {phase} camera={camera.name} custom={data.customRenderingSettings} "
                + $"CustomPass={settings.IsEnabled(FrameSettingsField.CustomPass)}/{mask[(uint)FrameSettingsField.CustomPass]} "
                + $"CustomPostProcess={settings.IsEnabled(FrameSettingsField.CustomPostProcess)}/{mask[(uint)FrameSettingsField.CustomPostProcess]}");
        }
    }

    /// <summary>
    /// #1789 (W5-A): the visor post-process stage resets. A revive starts the stages fresh, and so does round end:
    /// <c>StartOfRound.ShipLeave</c> runs on every client from <c>EndGameClientRpc</c> and every auto-leave. The other
    /// ShipLeave and EndOfGame hooks in this assembly are <c>HudHideHolds.cs:376</c> and <c>:385</c>. A left lobby resets
    /// through <c>GameplayUiSessionPatches.ResetSessionState</c>.
    /// </summary>
    [HarmonyPatch]
    internal static class VisorPostFxResetPatches
    {
        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.ReviveDeadPlayers))]
        [HarmonyPostfix]
        private static void PostReviveDeadPlayers() => VisorPostFxHost.ResetStages();

        [HarmonyPatch(typeof(StartOfRound), "ShipLeave")]
        [HarmonyPostfix]
        private static void PostShipLeave() => VisorPostFxHost.ResetStages();
    }
}
