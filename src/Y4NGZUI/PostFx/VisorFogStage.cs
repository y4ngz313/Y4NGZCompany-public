using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Y4NGZCompany.Core.Pilot;
using Y4NGZCore.Lifecycle;

namespace Y4NGZUI
{
    /// <summary>
    /// #1789 (W5-F), #1882 (R6-F): the Fog stage of the visor post-process, the live side of <c>[Visor FX] Visor Fog</c>.
    /// Steam from a burst valve nearby (<see cref="VisorFogSteamValvePatch"/>) and fog outdoors on Foggy moons fog the
    /// glass. The fog is condensation on the helmet glass: weather fog creeps in from the live helmet rim and steam from
    /// the valve's side, each with a ragged edge, and it clears from the warm centre outward with islands holding on
    /// last; a steam bloom swells once from the valve's side when dense steam first reaches the glass, and each exhale
    /// while standing still indoors fogs a patch above the mouth. Its authored shapes follow the helmet on screen
    /// (<see cref="VisorHelmetSpaceModel"/>) and only its thickness changes slowly in place. It is made from the scene:
    /// the view blurs through a pyramid behind it, lights glow through it, a wet band on every front bends the view and
    /// catches light, droplet grain scatters the view inside it, long exposure grows frost crystals in from the rim (wet
    /// and soft while the frost falls), and the rim shades fogged glass near it. In dense fog it asks the rain stage for
    /// beads (<see cref="VisorFogBeadLink"/>), which wipe the fog under them and their trails. Vanilla's own helmet
    /// condensation sprite is hidden from the frame it first draws (the host hides it in its tick, before that frame
    /// renders) and on later frames by
    /// <see cref="VisorCondensationPatch"/>; after a broken plan (it was due to draw and nothing drew) its next first draw
    /// before a stage reset (round reset, session reset, teardown) can show with the sprite for that one frame. Fog
    /// Strength scales all of it. Every rule lives in the engine-free <see cref="VisorFogModel"/>,
    /// <see cref="VisorFogFrontModel"/>, <see cref="VisorHelmetSpaceModel"/> and <see cref="VisorFogBeadModel"/>.
    /// <para>
    /// The simulation is a module tick (<see cref="Install"/>, <c>GameplayUiVisibility</c>, registered before the host
    /// so it runs first each frame). It is live only while the row is on, Show Visor is on, the host allows stages (no
    /// ImmersiveVisor, not in VR with LethalCompanyVR), and the local player is alive and controlled with a
    /// <c>TimeOfDay</c>. Decision: the fog does not survive a row toggle or Show Visor off; turning the row off mid-fog
    /// clears the glass at once (haze, peak, frost and its melt, exposure, breath and the steam bloom all drop to zero,
    /// only the fog clock keeps running). Round end, revive and disconnect clear it through the host's <see cref="Reset"/>.
    /// </para>
    /// <para>
    /// The helmet breath puff (<see cref="HelmetBreath"/>) is the exertion breath's patch on the lower glass: it blooms
    /// from the audible start of each exhale clip and recedes through the inhale clip, at the episode's level, through the composite's breath patch, and replaces
    /// the idle-indoors breath while both run. It needs no Visor Fog row and no Fog Strength: helmet immersion on
    /// (<see cref="HelmetSettings.Immersion"/>, which holds Show Visor), the host
    /// allowing stages, a live controlled local player and a running episode. Steam, weather fog, frost and the idle
    /// breath stay behind the row.
    /// </para>
    /// <para>
    /// The stage is active while the simulation holds any fog (<see cref="VisorFogModel.AnyFog"/>) or a helmet breath
    /// puff draws, and both shaders and
    /// all nine textures loaded. Each active frame it draws 10 fullscreen passes into 8 RTs: the pyramid (half, quarter,
    /// two eighths for the ambient light, a quarter and an eighth for the glow), the soft rim (the live rim mask spread
    /// twice and blurred, in two small single-channel RTs sized in rows per frame height) and the composite. Without a
    /// rim source (<see cref="VisorPostFxHost.RimSource"/> None) the three soft rim draws are skipped: 7 draws. The RTs
    /// are allocated on the first active frame and kept until <see cref="Dispose"/>; inactive, it draws and allocates
    /// nothing. Client-local presentation: every input is the local player's own state, so host and client are
    /// identical and there is nothing to sync, late join included. State is static: the host holds the one instance.
    /// </para>
    /// </summary>
    internal sealed class VisorFogStage : IVisorStage
    {
        private const string TickLabel = "VisorFogStage";
        private const string PilotSectionName = "visorFog";
        private const string ProbePrefix = "[VisorPostFx] ";
        private const float BloomIdleSeconds = -1f; // steam bloom clock of a bloom that is not playing (VisorFogFrontModel.BloomPlaying is false below 0 s)

        private static readonly RTHandle[] Targets = new RTHandle[VisorFogDraws.TargetCount];
        private static readonly RenderTexture[] TargetTextures = new RenderTexture[VisorFogDraws.TargetCount];

        private static bool _installed;

        // Simulation
        private static bool _fogLive;
        private static bool _simActive;
        private static float _haze;
        private static float _peak;
        private static bool _steamSource;
        private static bool _mirror;
        private static bool _bloomArmed = true;
        private static float _bloomSeconds = BloomIdleSeconds;
        private static bool _bloomMirror;
        private static float _frost;
        private static VisorFrostMelt _frostMelt; // stepped after the frost; its melt rides in the composite's Bloom.z
        private static float _exposureSeconds;
        private static float _breathEnvelope;
        private static float _breathPhase01;
        private static double _fogTime;

        // The helmet breath puff (HelmetBreath): live while an episode runs and the glass may draw, whatever Visor Fog says
        private static bool _puffActive;
        private static float _puffFront; // the puff's front 0..1 at the last tick
        private static bool _puffVisible; // the puff's density was above 0 at the last tick

        // Derived each tick from the simulation, for Prepare, the bead link and the probe
        private static float _clearProgress;
        private static float _arriveFront;
        private static float _clearFront;
        private static float _beadRate;

        // Last inputs, for the probe and the pilot section
        private static float _steamDistance = float.PositiveInfinity;
        private static float _steamIntensity;
        private static float _rightDot;
        private const float FogOffStrength = 1e-6f; // the Fog Strength under which the fog counts as off and the puff's weight is not divided by it
        private static float _strength = VisorFogModel.StrengthDefault;
        private static bool _foggy;
        private static bool _foggyHaze;
        private static bool _raining;
        private static bool _indoors;
        private static bool _inShip;
        private static bool _sprinting;
        private static bool _winded;

        // GPU resources
        private static bool _resourcesResolved;
        private static bool _resourcesReady;
        private static bool _missingLogged;
        private static Shader _downsampleShader;
        private static Shader _compositeShader;
        private static Texture2D _noiseHi;
        private static Texture2D _noiseMid;
        private static Texture2D _noiseLo;
        private static Texture2D _frostCrystals;
        private static Texture2D _orderRim;
        private static Texture2D _orderSide;
        private static Texture2D _orderClear;
        private static Texture2D _orderBreath;
        private static Texture2D _condensation;
        private static Material _downsample;
        private static Material _composite;
        private static MaterialPropertyBlock[] _blocks;
        private static int _targetWidth;
        private static int _targetHeight;
        private static GraphicsFormat _targetFormat;

        // Per-frame uniforms (Prepare) and the probe
        private static VisorFogUniforms _uniforms = new VisorFogUniforms { HelmetScale = 1f };
        private static bool _hasRim;
        private static bool _reportedActive;
        private static VisorFogFlipLog _flipLog;
        private static int _renderFrame = int.MinValue;
        private static int _drawsLastFrame;

        public string Name => "Fog";

        /// <summary>
        /// Fog or a helmet breath puff on the glass and every shader and texture loaded; logs one debug line when it flips in
        /// a new foggy/indoors/ship context.
        /// </summary>
        public bool IsActive
        {
            get
            {
                bool active = (_simActive || _puffActive) && ResourcesReady();
                if (active != _reportedActive)
                {
                    _reportedActive = active;
                    if (_flipLog.ShouldLog(active, _foggy, _indoors, _inShip, out int skipped))
                    {
                        LogFlip(active, skipped);
                    }
                }

                return active;
            }
        }

        /// <summary>
        /// Called once from <c>UiPlugin.Awake</c>, before <see cref="VisorPostFxHost.Install"/>: the teardown, the steam
        /// valve and condensation patches, the simulation tick and the <c>visorFog</c> pilot section.
        /// </summary>
        internal static void Install(Harmony harmony)
        {
            if (_installed)
                return;

            _installed = true;
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Ui,
                ModuleTeardownOrder.GameplayHudSurfaces,
                TickLabel,
                Uninstall);
            if (harmony != null)
            {
                try
                {
                    harmony.PatchAll(typeof(VisorFogSteamValvePatch));
                }
                catch (Exception e)
                {
                    UiPlugin.Log?.LogWarning($"[Y4NGZUI] {nameof(VisorFogSteamValvePatch)} was not applied "
                        + $"({e.GetType().Name}: {e.Message}); the visor fog shows no steam fog, only the foggy-moon fog.");
                }

                try
                {
                    harmony.PatchAll(typeof(VisorCondensationPatch));
                }
                catch (Exception e)
                {
                    UiPlugin.Log?.LogWarning($"[Y4NGZUI] {nameof(VisorCondensationPatch)} was not applied "
                        + $"({e.GetType().Name}: {e.Message}); vanilla's condensation sprite may show together with the visor fog or rain.");
                }
            }
            ModuleTickRegistry.RegisterTick(
                ModuleHarmonyIds.Ui,
                ModuleTickOrder.GameplayUiVisibility,
                TickLabel,
                Tick);
            TryRegisterPilotSection();
        }

        public void Prepare(CommandBuffer cmd, in VisorFrameInfo frame)
        {
            _hasRim = VisorPostFxHost.RimSource != VisorRimSource.None;
            // A Fog Strength under FogOffStrength is fog off too: only the puff may draw, at full strength.
            bool fog = _fogLive && VisorFogModel.Strength(_strength) > FogOffStrength;
            if (fog)
            {
                _uniforms.Pack(_haze, _frost, _strength, _arriveFront, _clearFront, _steamSource, _mirror, _bloomSeconds,
                    _bloomMirror, _breathPhase01, _breathEnvelope, _fogTime, frame.Aspect, frame.HelmetOffsetU,
                    frame.HelmetOffsetV, frame.HelmetScale, _hasRim);
            }
            else
            {
                _uniforms.Pack(0f, 0f, 1f, 0f, 0f, false, false, BloomIdleSeconds, false, 0f, 0f, _fogTime, frame.Aspect,
                    frame.HelmetOffsetU, frame.HelmetOffsetV, frame.HelmetScale, _hasRim);
            }

            _uniforms.SetFrostMelt(fog ? _frostMelt.Melt : 0f);
            if (_puffActive)
            {
                // The puff replaces the idle-indoors breath patch; the shader scales the patch by the fog strength, so the weight divides it out.
                HelmetBreathModel.PuffRect(frame.Aspect, out float u0, out float v0, out float width, out float height);
                _uniforms.SetBreath(
                    _puffFront,
                    HelmetBreathModel.PuffWeight(HelmetBreath.Level) / (fog ? _strength : 1f),
                    u0, v0, width, height);
            }
        }

        public void Render(CustomPassContext ctx, RTHandle source, RTHandle destination, in VisorFrameInfo frame)
        {
            RenderTexture sourceTexture = source != null ? source.rt : null;
            if (sourceTexture == null || destination == null)
                return;

            CommandBuffer cmd = ctx.cmd;
            if (_downsample == null || _composite == null)
            {
                // IsActive saw both materials this tick; should one be gone by now, still fill the destination.
                CopyThrough(cmd, source, destination);
                return;
            }

            int width = sourceTexture.width;
            int height = sourceTexture.height;
            EnsureTargets(width, height, sourceTexture.graphicsFormat);
            if (_blocks == null)
                CreateBlocks();

            // The pyramid, then with a rim source the soft rim, in the draw order the offline preview runs too.
            Texture rimMask = frame.RimMask;
            VisorFogDraws.DrawLevels(cmd, _downsample, _composite, _blocks, sourceTexture, TargetTextures, rimMask, frame.Aspect, _hasRim);
            MaterialPropertyBlock block = _blocks[VisorFogDraws.CompositeSlot];
            VisorFogDraws.BindComposite(block, sourceTexture, TargetTextures, rimMask, frame.RainHeight, _hasRim, in _uniforms);
            HDUtils.DrawFullScreen(cmd, _composite, destination, block, VisorFogDraws.CompositePass);
            int frameCount = Time.frameCount;
            _renderFrame = frameCount;
            _drawsLastFrame = _hasRim ? VisorFogDraws.DrawsPerFrame : VisorFogDraws.DrawsPerFrame - VisorFogDraws.SoftRimDraws;
            VisorCondensationSuppression.MarkFogDrawn(frameCount);
        }

        /// <summary>Round end, revive, disconnect: the glass clears. The fog clock and the RTs stay.</summary>
        public void Reset()
        {
            ClearSimulation();
            _puffActive = false;
            _puffFront = 0f;
            _puffVisible = false;
        }

        /// <summary>Teardown 450, before <c>VisorAssets.Unload</c>: both materials, the eight RTs and the cached assets go.</summary>
        public void Dispose()
        {
            DestroyMaterials();
            ReleaseTargets();
            _downsampleShader = null;
            _compositeShader = null;
            _noiseHi = null;
            _noiseMid = null;
            _noiseLo = null;
            _frostCrystals = null;
            _orderRim = null;
            _orderSide = null;
            _orderClear = null;
            _orderBreath = null;
            _condensation = null;
            _blocks = null;
            _resourcesResolved = false;
            _resourcesReady = false;
            _missingLogged = false;
            _reportedActive = false;
            _renderFrame = int.MinValue;
            _drawsLastFrame = 0;
        }

        private static void Uninstall()
        {
            if (!_installed)
                return;

            _installed = false;
            _flipLog = default;
            ClearSimulation();
            _puffActive = false;
            _puffFront = 0f;
            _puffVisible = false;
            _fogLive = false;
            _fogTime = 0d;
            VisorCondensationSuppression.Reset();
        }

        private static void Tick()
        {
            if (!_installed)
                return;

            // The host resolves its LocalPlayer after this tick, so resolve the local player here.
            GameNetworkManager network = GameNetworkManager.Instance;
            PlayerControllerB local = network != null ? network.localPlayerController : null;
            TimeOfDay timeOfDay = TimeOfDay.Instance;
            bool controlled = local != null && !local.isPlayerDead && local.isPlayerControlled;
            UpdatePuff(controlled);
            _fogLive = VisorFogSettings.Enabled
                && !VisorSettings.HidesVisor
                && VisorPostFxHost.StagesAllowed
                && controlled
                && timeOfDay != null;
            if (!_fogLive)
            {
                ClearSimulation();
                return;
            }

            float deltaTime = Time.deltaTime;
            WeatherEffect[] effects = timeOfDay.effects;
            bool insideLighting = timeOfDay.insideLighting;
            int levelWeather = (int)timeOfDay.currentLevelWeather;
            _steamDistance = VisorFogSteamValvePatch.NearestSteamDistance();
            _steamIntensity = VisorFogModel.SteamIntensity(_steamDistance);
            _rightDot = ValveRightDot(local);
            _foggy = VisorFogModel.IsFoggyWeather(EffectEnabled(effects, VisorFogModel.FoggyEffectIndex), levelWeather);
            _foggyHaze = VisorFogModel.FoggyHaze(true, _foggy, insideLighting);
            _raining = VisorFogModel.RainingOutdoors(
                EffectEnabled(effects, VisorRainModel.RainyEffectIndex),
                EffectEnabled(effects, VisorRainModel.StormyEffectIndex),
                levelWeather,
                insideLighting);
            _strength = VisorFogSettings.Strength;
            _inShip = local.isInHangarShipRoom;
            _sprinting = local.isSprinting;
            _indoors = local.isInsideFactory;
            _winded = VisorFogModel.IsWinded(_sprinting, local.sprintMeter);
            bool still = local.moveInputVector.sqrMagnitude < VisorFogModel.StillThresholdSqr;

            // Where the next fog arrives from latches only while the glass is clear (peak 0), before the haze steps.
            bool valveOnRight = VisorFogFrontModel.ValveOnRight(_rightDot);
            _steamSource = VisorFogFrontModel.LatchSteamSource(_steamSource, _peak, _steamIntensity, _foggyHaze);
            _mirror = VisorFogFrontModel.LatchMirror(_mirror, _peak, valveOnRight);
            float target = VisorFogModel.TargetIntensity(true, true, true, _steamIntensity, _foggyHaze);
            _haze = VisorFogModel.StepIntensity(_haze, target, deltaTime, _inShip, _sprinting);
            _peak = VisorFogFrontModel.StepPeak(_peak, _haze);
            if (VisorFogFrontModel.StepBloom(ref _bloomArmed, ref _bloomSeconds, _steamIntensity, deltaTime))
                _bloomMirror = valveOnRight;
            bool exposed = VisorFogModel.FrostExposed(_foggyHaze, _steamIntensity);
            _exposureSeconds = VisorFogModel.StepExposure(_exposureSeconds, exposed, deltaTime);
            _frost = VisorFogModel.StepFrost(_frost, _exposureSeconds, exposed, _raining, deltaTime);
            _frostMelt.Step(_frost, deltaTime);
            _breathEnvelope = VisorFogModel.StepBreathEnvelope(_breathEnvelope, still, _indoors, deltaTime);
            _breathPhase01 = VisorFogModel.StepBreathPhase(_breathPhase01, _breathEnvelope, deltaTime, _winded);
            _fogTime = VisorFogModel.StepFogTime(_fogTime, deltaTime);

            _clearProgress = VisorFogFrontModel.ClearProgress(_peak, _haze);
            _arriveFront = VisorFogFrontModel.ArriveFront(_peak);
            _clearFront = VisorFogFrontModel.ClearFront(_clearProgress);
            _simActive = VisorFogModel.AnyFog(
                _haze, _frost, _breathEnvelope, VisorFogFrontModel.BloomPlaying(_bloomSeconds), _strength);

            // The rain stage forms the beads the fog asks for, where the fronts allow them. The link is live while the
            // stage runs and could draw (every early return above went through ClearSimulation, which clears it), not
            // only while it holds fog: once the haze is gone the beads dry through the rain simulation instead of
            // vanishing. Only a resolved stage is re-validated here, so a destroyed asset never leaves a stale true and
            // nothing loads before the first fog frame (IsActive resolves it; beads may form one frame later).
            bool couldDraw = _resourcesResolved && ResourcesReady();
            _beadRate = couldDraw && _simActive ? VisorFogBeadModel.Rate(_haze, _strength) : 0f;
            VisorFogBeadLink.Publish(couldDraw, _beadRate, _arriveFront, _clearFront, _steamSource, _mirror);
        }

        /// <summary>
        /// The helmet breath's puff: drawn while helmet immersion is on, an episode runs, the host allows stages and the
        /// local player is alive and controlled, whatever Visor Fog says; with helmet immersion off it is cleared and
        /// nothing else is read. Its front is read from the breath's audio-clock timeline
        /// (<see cref="HelmetBreath.PuffFront"/>), the clock the clips are scheduled on. Under the Pilot, the first tick in
        /// which the puff's density leaves zero for an exhale writes one line with the episode time, and why it is not
        /// drawn when it cannot be.
        /// </summary>
        private static void UpdatePuff(bool controlled)
        {
            if (!HelmetSettings.Immersion)
            {
                _puffActive = false;
                _puffFront = 0f;
                _puffVisible = false;
                return;
            }

            bool allowed = VisorPostFxHost.StagesAllowed;
            bool episode = controlled && HelmetBreath.Active;
            _puffActive = episode && allowed;
            double now = HelmetBreath.Now();
            _puffFront = episode ? HelmetBreath.PuffFront(now) : 0f;
            bool visible = _puffFront * HelmetBreath.Level > 0f;
            if (visible && !_puffVisible && VisorPostFxHost.PilotLines)
            {
                VisorPostFxHost.Info(string.Format(CultureInfo.InvariantCulture,
                    allowed ? "helmet breath puff start t={0:F3}" : "helmet breath puff start t={0:F3} not drawn (not allowed)",
                    HelmetBreath.EpisodeSeconds(now)));
            }

            _puffVisible = visible;
        }

        /// <summary>
        /// Zero every piece of fog on the glass (the peak, the latched source and side, the frost and its melt, and the
        /// steam bloom re-armed), the steam reading and the bead link; the fog clock keeps running.
        /// </summary>
        private static void ClearSimulation()
        {
            _simActive = false;
            _haze = 0f;
            _peak = 0f;
            _steamSource = false;
            _mirror = false;
            _bloomArmed = true;
            _bloomSeconds = BloomIdleSeconds;
            _bloomMirror = false;
            _frost = 0f;
            _frostMelt.Clear();
            _exposureSeconds = 0f;
            _breathEnvelope = 0f;
            _breathPhase01 = 0f;
            _clearProgress = 0f;
            _arriveFront = 0f;
            _clearFront = 0f;
            _beadRate = 0f;
            _steamDistance = float.PositiveInfinity;
            _steamIntensity = 0f;
            _rightDot = 0f;
            _foggy = false;
            _foggyHaze = false;
            _raining = false;
            _indoors = false;
            _inShip = false;
            _sprinting = false;
            _winded = false;
            VisorFogSteamValvePatch.ClearSteam();
            VisorFogBeadLink.Clear();
        }

        private static bool EffectEnabled(WeatherEffect[] effects, int index)
        {
            if (effects == null || index < 0 || index >= effects.Length)
                return false;

            WeatherEffect effect = effects[index];
            return effect != null && effect.effectEnabled;
        }

        /// <summary>
        /// dot(camera right, valve - camera) for the nearest steaming valve, from the local player's gameplay camera:
        /// above 0 when the valve is on the right. 0 with no valve or no camera.
        /// </summary>
        private static float ValveRightDot(PlayerControllerB local)
        {
            if (!VisorFogSteamValvePatch.TryGetNearestSteamPosition(out Vector3 valve))
                return 0f;

            Camera camera = local.gameplayCamera;
            if (camera == null)
                return 0f;

            Transform view = camera.transform;
            return Vector3.Dot(view.right, valve - view.position);
        }

        /// <summary>
        /// Looks the two shaders and the nine textures up once and builds both materials; afterwards only checks the
        /// cached references, looking everything up again if one was destroyed. Missing assets are one Info line, once.
        /// </summary>
        private static bool ResourcesReady()
        {
            if (_resourcesResolved)
            {
                if (!_resourcesReady)
                    return false;
                if (_downsampleShader != null && _compositeShader != null && _noiseHi != null && _noiseMid != null
                    && _noiseLo != null && _frostCrystals != null && _orderRim != null && _orderSide != null
                    && _orderClear != null && _orderBreath != null && _condensation != null && _downsample != null
                    && _composite != null)
                    return true;

                DestroyMaterials();
            }

            _resourcesResolved = true;
            _resourcesReady = false;
            _downsampleShader = VisorAssets.GetShader(VisorAssetAddresses.DownsampleShader);
            _compositeShader = VisorAssets.GetShader(VisorAssetAddresses.FogCompositeShader);
            _noiseHi = VisorAssets.GetTexture(VisorAssetAddresses.FogNoiseHi);
            _noiseMid = VisorAssets.GetTexture(VisorAssetAddresses.FogNoiseMid);
            _noiseLo = VisorAssets.GetTexture(VisorAssetAddresses.FogNoiseLo);
            _frostCrystals = VisorAssets.GetTexture(VisorAssetAddresses.FogFrostCrystals);
            _orderRim = VisorAssets.GetTexture(VisorAssetAddresses.FogOrderRim);
            _orderSide = VisorAssets.GetTexture(VisorAssetAddresses.FogOrderSide);
            _orderClear = VisorAssets.GetTexture(VisorAssetAddresses.FogOrderClear);
            _orderBreath = VisorAssets.GetTexture(VisorAssetAddresses.FogOrderBreath);
            _condensation = VisorAssets.GetTexture(VisorAssetAddresses.FogCondensationNormal);

            string missing = null;
            missing = AddMissing(missing, _downsampleShader, VisorAssetAddresses.DownsampleShader);
            missing = AddMissing(missing, _compositeShader, VisorAssetAddresses.FogCompositeShader);
            missing = AddMissing(missing, _noiseHi, VisorAssetAddresses.FogNoiseHi);
            missing = AddMissing(missing, _noiseMid, VisorAssetAddresses.FogNoiseMid);
            missing = AddMissing(missing, _noiseLo, VisorAssetAddresses.FogNoiseLo);
            missing = AddMissing(missing, _frostCrystals, VisorAssetAddresses.FogFrostCrystals);
            missing = AddMissing(missing, _orderRim, VisorAssetAddresses.FogOrderRim);
            missing = AddMissing(missing, _orderSide, VisorAssetAddresses.FogOrderSide);
            missing = AddMissing(missing, _orderClear, VisorAssetAddresses.FogOrderClear);
            missing = AddMissing(missing, _orderBreath, VisorAssetAddresses.FogOrderBreath);
            missing = AddMissing(missing, _condensation, VisorAssetAddresses.FogCondensationNormal);
            if (missing != null)
            {
                if (!_missingLogged)
                {
                    _missingLogged = true;
                    VisorPostFxHost.Info("fog stage off: " + missing + " unavailable");
                }

                return false;
            }

            _downsample = CoreUtils.CreateEngineMaterial(_downsampleShader);
            _composite = CoreUtils.CreateEngineMaterial(_compositeShader);
            VisorFogUniforms.SetMaterialConstants(_composite, _noiseHi, _noiseMid, _noiseLo, _frostCrystals, _orderRim, _orderSide,
                _orderClear, _orderBreath, _condensation);
            _resourcesReady = true;
            return true;
        }

        private static string AddMissing(string missing, UnityEngine.Object asset, string address)
        {
            if (asset != null)
                return missing;

            return missing == null ? address : missing + ", " + address;
        }

        private static void DestroyMaterials()
        {
            CoreUtils.Destroy(_downsample);
            CoreUtils.Destroy(_composite);
            _downsample = null;
            _composite = null;
        }

        private static void CreateBlocks()
        {
            _blocks = new MaterialPropertyBlock[VisorFogDraws.DrawsPerFrame];
            for (int i = 0; i < _blocks.Length; i++)
                _blocks[i] = new MaterialPropertyBlock();
        }

        /// <summary>
        /// The eight RTs for a <paramref name="width"/> x <paramref name="height"/> source; reallocated only when the size
        /// or format changes. The two soft rim RTs are single-channel and sized in rows per frame height.
        /// </summary>
        private static void EnsureTargets(int width, int height, GraphicsFormat format)
        {
            if (Targets[0] != null && width == _targetWidth && height == _targetHeight && format == _targetFormat)
                return;

            ReleaseTargets();
            GraphicsFormat softRimFormat = VisorFogDraws.SoftRimFormat();
            for (int i = 0; i < Targets.Length; i++)
            {
                VisorFogDraws.TargetSize(i, width, height, out int targetWidth, out int targetHeight);
                Targets[i] = Allocate(targetWidth, targetHeight, VisorFogDraws.SingleChannel(i) ? softRimFormat : format,
                    VisorFogDraws.TargetNames[i]);
                TargetTextures[i] = Targets[i].rt;
            }

            _targetWidth = width;
            _targetHeight = height;
            _targetFormat = format;
            VisorPostFxHost.Info($"fog stage rts allocated source={width}x{height} half={TargetSizeText(VisorFogDraws.Half)} "
                + $"quarter={TargetSizeText(VisorFogDraws.Quarter)} eighth={TargetSizeText(VisorFogDraws.EighthA)} x2 "
                + $"glowQuarter={TargetSizeText(VisorFogDraws.GlowQuarter)} glow={TargetSizeText(VisorFogDraws.Glow)} format={format} "
                + $"softRim={TargetSizeText(VisorFogDraws.SoftRim)} softRimCoarse={TargetSizeText(VisorFogDraws.SoftRimCoarse)} softRimFormat={softRimFormat}");
        }

        /// <summary>RT <paramref name="slot"/>'s size as "WxH", for the allocation line.</summary>
        private static string TargetSizeText(int slot) => TargetTextures[slot].width + "x" + TargetTextures[slot].height;

        private static RTHandle Allocate(int width, int height, GraphicsFormat format, string name) =>
            RTHandles.Alloc(
                width,
                height,
                colorFormat: format,
                filterMode: FilterMode.Bilinear,
                wrapMode: TextureWrapMode.Clamp,
                dimension: TextureDimension.Tex2D,
                name: name);

        private static void ReleaseTargets()
        {
            if (Targets[0] == null)
                return;

            for (int i = 0; i < Targets.Length; i++)
            {
                if (Targets[i] != null)
                    RTHandles.Release(Targets[i]);
                Targets[i] = null;
                TargetTextures[i] = null;
            }

            _targetWidth = 0;
            _targetHeight = 0;
            VisorPostFxHost.Info("fog stage rts released");
        }

        /// <summary>The source unchanged into the destination: through the shared blit (mode 0) when it loaded, else HDRP's own blit, so the destination is always filled.</summary>
        private static void CopyThrough(CommandBuffer cmd, RTHandle source, RTHandle destination)
        {
            Material blit = VisorPostFxHost.BlitMaterial;
            if (blit == null)
            {
                HDUtils.BlitCameraTexture(cmd, source, destination);
                return;
            }

            if (_blocks == null)
                CreateBlocks();
            MaterialPropertyBlock block = _blocks[VisorFogDraws.CompositeSlot];
            block.SetTexture(VisorFogUniforms.Ids.Source, source.rt);
            block.SetVector(ShaderIds.BlitSourceScale, Vector4.one);
            block.SetVector(ShaderIds.BlitTint, Vector4.one);
            block.SetFloat(ShaderIds.BlitMode, 0f);
            HDUtils.DrawFullScreen(cmd, blit, destination, block, VisorPostFxHost.BlitPass);
        }

        private static void LogFlip(bool active, int skipped)
        {
            UiPlugin.Log?.LogDebug(string.Format(
                CultureInfo.InvariantCulture,
                ProbePrefix + "fog stage active={0} haze={1:F2} peak={2:F2} clearProgress={3:F2} arriveFront={4:F2} "
                    + "clearFront={5:F2} steamSource={6} mirror={7} bloomSeconds={8:F2} bloomArmed={9} beadRate={10:F2} "
                    + "strength={11:F2} thicknessPhase={12:F2} frost={13:F2} breath={14:F2} steamDist={15:F1} foggy={16} "
                    + "indoors={17} ship={18} helmetOffset={19:F3},{20:F3} helmetScale={21:F2} rimShare={22:F2} puff={23:F2} "
                    + "skippedFlips={24}",
                active,
                _haze,
                _peak,
                _clearProgress,
                _arriveFront,
                _clearFront,
                _steamSource,
                _mirror,
                _bloomSeconds,
                _bloomArmed,
                _beadRate,
                _strength,
                VisorFogModel.ThicknessPhase(_fogTime),
                _frost,
                _breathEnvelope,
                _steamDistance,
                _foggy,
                _indoors,
                _inShip,
                _uniforms.HelmetOffsetU,
                _uniforms.HelmetOffsetV,
                _uniforms.HelmetScale,
                _uniforms.RimShare,
                _puffActive ? HelmetBreath.Level : 0f,
                skipped));
        }

        /// <summary>
        /// Registers the <c>visorFog</c> pilot section, or logs at debug level and does nothing when the installed
        /// Y4NGZCore predates <c>PilotState</c>.
        /// </summary>
        private static void TryRegisterPilotSection()
        {
            try
            {
                RegisterPilotSectionCore();
            }
            catch (Exception e) when (e is TypeLoadException || e is MissingMethodException
                || e is MissingMemberException || e is System.IO.FileNotFoundException)
            {
                UiPlugin.Log?.LogDebug("PilotState unavailable (older Y4NGZCore): " + e.GetType().Name);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RegisterPilotSectionCore()
        {
            PilotState.Register(PilotSectionName, Snapshot);
        }

        /// <summary>
        /// The <c>visorFog</c> pilot section: <c>{active, live, puff, puffLevel, puffPhase01, haze, peak, clearProgress, arriveFront, clearFront,
        /// steamSource, mirror, bloomSeconds, bloomArmed, beadRate, strength, thicknessPhase, helmetOffsetU,
        /// helmetOffsetV, helmetScale, rimShare, frost, exposureSeconds, breathEnvelope, breathPhase01, winded,
        /// steamDistance (null with no valve), steamIntensity, foggy, foggyHaze, raining, indoors, inShip, sprinting,
        /// fogTime, rtsAllocated, rtSizes: ["WxH"], drawsPerFrame (10, or 7 without a rim source; 0 when not drawn),
        /// visorShown, hostActive, passEnabled}</c>; the helmet values and rimShare are the last frame's, the last three
        /// are the host's (<see cref="VisorPostFxHost.VisorShown"/>, <see cref="VisorPostFxHost.ActiveCount"/>,
        /// <see cref="VisorPostFxHost.PassEnabled"/>). Allocates only when the bus asks; changes nothing.
        /// </summary>
        private static object Snapshot()
        {
            int allocated = 0;
            for (int i = 0; i < Targets.Length; i++)
            {
                if (Targets[i] != null)
                    allocated++;
            }

            var sizes = new string[allocated];
            for (int i = 0, n = 0; i < Targets.Length; i++)
            {
                RTHandle target = Targets[i];
                RenderTexture texture = target != null ? target.rt : null;
                if (target != null)
                    sizes[n++] = texture != null ? texture.width + "x" + texture.height : "released";
            }

            return new
            {
                active = (_simActive || _puffActive) && _resourcesReady,
                live = _fogLive,
                puff = _puffActive,
                puffLevel = _puffActive ? HelmetBreath.Level : 0f,
                puffFront = _puffFront,
                puffPhase01 = _puffActive ? HelmetBreath.Phase01 : 0f,
                haze = _haze,
                peak = _peak,
                clearProgress = _clearProgress,
                arriveFront = _arriveFront,
                clearFront = _clearFront,
                steamSource = _steamSource,
                mirror = _mirror,
                bloomSeconds = _bloomSeconds,
                bloomArmed = _bloomArmed,
                beadRate = _beadRate,
                strength = _strength,
                thicknessPhase = VisorFogModel.ThicknessPhase(_fogTime),
                helmetOffsetU = _uniforms.HelmetOffsetU,
                helmetOffsetV = _uniforms.HelmetOffsetV,
                helmetScale = _uniforms.HelmetScale,
                rimShare = _uniforms.RimShare,
                frost = _frost,
                exposureSeconds = _exposureSeconds,
                breathEnvelope = _breathEnvelope,
                breathPhase01 = _breathPhase01,
                winded = _winded,
                steamDistance = _steamDistance,
                steamIntensity = _steamIntensity,
                foggy = _foggy,
                foggyHaze = _foggyHaze,
                raining = _raining,
                indoors = _indoors,
                inShip = _inShip,
                sprinting = _sprinting,
                fogTime = _fogTime,
                rtsAllocated = allocated,
                rtSizes = sizes,
                drawsPerFrame = _renderFrame >= Time.frameCount - 1 ? _drawsLastFrame : 0,
                visorShown = VisorPostFxHost.VisorShown,
                hostActive = VisorPostFxHost.ActiveCount,
                passEnabled = VisorPostFxHost.PassEnabled,
            };
        }

        /// <summary>The copy-through blit's property IDs, resolved on first use so the stage's constructor touches no Unity API; the fog shaders' IDs are <see cref="VisorFogUniforms.Ids"/>.</summary>
        private static class ShaderIds
        {
            // visor-blit.shader, for the copy-through
            internal static readonly int BlitSourceScale = Shader.PropertyToID("_VisorSourceScale");
            internal static readonly int BlitTint = Shader.PropertyToID("_VisorTint");
            internal static readonly int BlitMode = Shader.PropertyToID("_VisorMode");
        }
    }
}
