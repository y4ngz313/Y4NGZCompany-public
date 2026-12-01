using System;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Random = UnityEngine.Random;

namespace Y4NGZUI
{
    /// <summary>
    /// #1789 (W5-B), #1882 (R6-B): the Blood slot of the visor post-process, the live side of <c>[Visor FX] Visor Blood</c>
    /// (and, with <c>Visor Blood Splash</c> on too, of BloodVFX gore). Own melee-type and gunshot hits
    /// (<see cref="LocalHitFeedback"/>, <see cref="Splat"/>) and gore near the local player
    /// (<see cref="VisorBloodSplashBridge"/>, <see cref="SplashAt"/>) queue requests in one static
    /// <see cref="VisorBloodSimModel"/>, which lands them as blood maps arriving on the glass and runs sliding down it.
    /// Each active frame <see cref="Prepare"/> steps the simulation and paints its stamps into a persistent canvas in
    /// helmet space (two R16G16B16A16_SFloat RTHandles at the frame's size, swapped each frame: R thickness, G age in
    /// seconds, B live bead, A creature share) with <c>Hidden/Y4NGZ/Visor/BloodPaint</c>, which also wears the blood away
    /// and lets rain (<see cref="VisorFrameInfo.RainHeight"/>) wash it and carry it down; <see cref="Render"/> composites
    /// the canvas over the frame where the helmet sits with <c>Hidden/Y4NGZ/Visor/BloodComposite</c> (absorbed by
    /// thickness, its own body colour, bent view and highlight while wet, kept off the helmet rim). The values and both
    /// draws are <see cref="VisorBloodUniforms"/> and <see cref="VisorBloodDraws"/>, which the bundle builder's GPU
    /// checks share; every rule is in the engine-free models.
    /// <para>
    /// Active while the row is on, the local player is alive and controlled, both shaders and the six maps loaded, and
    /// the simulation has content (<see cref="VisorBloodSimModel.HasContent"/>; no GPU readback); inactive, it draws
    /// nothing and the frame is untouched. Row off, death, <see cref="Reset"/> (revive, round end, left lobby) and a
    /// pause in the host's reads of over <see cref="VisorBloodSimModel.MaxTickGapSeconds"/> (Show Visor off, visor
    /// hidden, no camera, ImmersiveVisor, a faulted pass) wipe everything, so blood never freezes and comes back later and
    /// switching the row back on never shows old blood. Client-local presentation: the inputs are the local player's own
    /// hits and the bursts BloodVFX renders on this machine, so there is nothing to sync, late join included.
    /// </para>
    /// </summary>
    internal sealed class VisorBloodStage : IVisorStage
    {
        private const string LogPrefix = "[Y4NGZUI] Visor blood ";

        // The producers are static (LocalHitFeedback and the gore bridge have no stage reference); the host owns one stage.
        private static readonly VisorBloodSimModel Sim = new VisorBloodSimModel(Environment.TickCount);

        private readonly VisorBloodUniforms _uniforms = new VisorBloodUniforms();
        private readonly Texture[] _maps = new Texture[VisorBloodMaps.Count];
        private float _mapTexels;
        private Material _paint;
        private Material _composite;
        private bool _assetsResolved;
        private bool _assetsReady;
        private MaterialPropertyBlock _paintBlock;
        private MaterialPropertyBlock _compositeBlock;
        private RTHandle _canvasPrev;
        private RTHandle _canvasNext;
        private bool _canvasDirty;
        private bool _active;
        private float _lastTick = -1f; // Time.unscaledTime of the last IsActive read; -1 before the first

        public string Name => "Blood";

        /// <summary>
        /// Wipes after a gap of over <see cref="VisorBloodSimModel.MaxTickGapSeconds"/> since the last read (the host
        /// stopped running the stages), keeps the gore subscription on both rows, wipes on row off or death, resolves the
        /// shaders and maps once and reports whether the simulation has anything to show. Logs one line per
        /// active/inactive transition.
        /// </summary>
        public bool IsActive
        {
            get
            {
                // Show Visor off, no camera, ImmersiveVisor or a faulted pass stop these reads and every Prepare: the
                // blood would freeze and come back later, so it goes instead.
                float now = Time.unscaledTime;
                float previous = _lastTick;
                _lastTick = now;
                if (VisorBloodSimModel.IsStaleGap(previous, now))
                {
                    Wipe("paused");
                    Report(false, "paused");
                }

                bool rowOn = VisorBloodSettings.Enabled;
                // #1789 (W4-F): the gore subscription follows both rows, row off included.
                VisorBloodSplashBridge.Sync(rowOn && VisorBloodSplashSettings.Enabled);

                if (!rowOn)
                {
                    Wipe("row-off");
                    return Report(false, "row-off");
                }

                PlayerControllerB local = VisorPostFxHost.LocalPlayer;
                if (local == null || local.isPlayerDead || !local.isPlayerControlled)
                {
                    Wipe("death");
                    return Report(false, "dead");
                }

                // Never active without them, so there is no transition to report.
                if (!ResolveAssets())
                    return false;

                bool active = Sim.HasContent;
                // Everything stamped has worn away: the simulation asked for a clear before the canvas is used again.
                if (!active && _active)
                    _canvasDirty = false;
                return Report(active, "dry");
            }
        }

        /// <summary>
        /// A local hit from <see cref="LocalHitFeedback"/> (independent of Show danger effects): a qualifying hit queues an
        /// own hit of <see cref="VisorBloodModel.SplatStrength"/> near the middle of the view, in human red. Pure state; it
        /// runs inside the DamagePlayer postfix and the next active frame lands it.
        /// </summary>
        internal static void Splat(int damageNumber, CauseOfDeath causeOfDeath)
        {
            if (!VisorBloodModel.IsQualifyingHit(VisorBloodSettings.Enabled, damageNumber, causeOfDeath))
                return;

            VisorBloodRequest request = VisorBloodRequest.OwnHit(
                VisorBloodModel.HitCentreU(Random.value),
                VisorBloodModel.HitCentreV(Random.value),
                VisorBloodModel.SplatStrength(damageNumber),
                Time.unscaledTime);
            Sim.Enqueue(in request);
        }

        /// <summary>
        /// A BloodVFX gore burst from <see cref="VisorBloodSplashBridge"/> at <paramref name="viewport"/> (0..1 from the
        /// bottom left), <paramref name="distanceMetres"/> from the camera: its nearness runs from 1 at
        /// <see cref="VisorBloodSplashModel.OwnTorsoMetres"/> to 0 at <see cref="VisorBloodSplashModel.GibRangeMetres"/>
        /// (<see cref="VisorBloodModel.Near"/>) and, with <paramref name="isGib"/>, picks the gib's sprays. With
        /// <paramref name="hasDirection"/>, (<paramref name="camDirX"/>, <paramref name="camDirY"/>) is the unit spray
        /// direction in camera space; one that moves across the view (<see cref="VisorBloodModel.TryScreenAngle"/>) travels
        /// along it, any other a rolled way. <paramref name="tint"/> is BloodVFX's tint as the burst gives it (alpha 0 or
        /// less, or NaN, is the authored red); <see cref="VisorBloodColourModel"/> sanitises it. The burst lands a little
        /// off its point (<see cref="VisorBloodSplashModel.SplashJitter"/>), so bursts at one spot do not stack exactly.
        /// Pure state, like <see cref="Splat"/>.
        /// </summary>
        internal static void SplashAt(Vector2 viewport, float distanceMetres, bool isGib, bool hasDirection, float camDirX, float camDirY, Color tint)
        {
            if (!VisorBloodSettings.Enabled || !VisorBloodSplashSettings.Enabled)
                return;

            float jitter = VisorBloodSplashModel.SplashJitter;
            float angle = 0f;
            bool hasAngle = hasDirection && VisorBloodModel.TryScreenAngle(camDirX, camDirY, out angle);
            VisorBloodRequest request = VisorBloodRequest.Splash(
                Mathf.Clamp01(viewport.x + Random.Range(-jitter, jitter)),
                Mathf.Clamp01(viewport.y + Random.Range(-jitter, jitter)),
                VisorBloodModel.Near(distanceMetres, VisorBloodSplashModel.OwnTorsoMetres, VisorBloodSplashModel.GibRangeMetres),
                isGib,
                hasAngle,
                angle,
                tint.r,
                tint.g,
                tint.b,
                tint.a,
                Time.unscaledTime);
            Sim.Enqueue(in request);
        }

        /// <summary>
        /// Clears the canvas when it is new or the simulation asks, steps the simulation, packs the uniforms with the rain
        /// stage's glass wetness and paints this frame's stamps into the next canvas (one draw), then swaps.
        /// </summary>
        public void Prepare(CommandBuffer cmd, in VisorFrameInfo frame)
        {
            if (!_assetsReady || cmd == null)
                return;

            int width = Math.Max(1, frame.Width);
            int height = Math.Max(1, frame.Height);
            bool fresh = EnsureCanvas(ref _canvasPrev, width, height, VisorBloodDraws.CanvasNames[0]);
            fresh |= EnsureCanvas(ref _canvasNext, width, height, VisorBloodDraws.CanvasNames[1]);
            if (fresh || Sim.ClearPending)
            {
                VisorBloodDraws.ClearCanvas(cmd, _canvasPrev.rt);
                VisorBloodDraws.ClearCanvas(cmd, _canvasNext.rt);
                Sim.AcknowledgeClear();
                _canvasDirty = false;
            }

            Sim.Step(frame.DeltaTime, Time.unscaledTime, (float)width / height, frame.HelmetOffsetU, frame.HelmetOffsetV, frame.HelmetScale,
                frame.RigOffsetX, frame.RigOffsetY, frame.RigRoll);
            // The glass's wetness is the rain stage's (VisorFrameInfo.RainWetness: wetness x (1 - drying), 0 while it
            // publishes nothing); blood sags on wet glass.
            _uniforms.Pack(Sim, frame.RainWetness, width, height, _mapTexels, frame.HelmetOffsetU, frame.HelmetOffsetV, frame.HelmetScale);

            if (_paintBlock == null)
                _paintBlock = new MaterialPropertyBlock();
            VisorBloodDraws.DrawPaint(cmd, _paint, _paintBlock, _canvasPrev.rt, _canvasNext.rt, frame.RainHeight, _uniforms);
            RTHandle written = _canvasNext;
            _canvasNext = _canvasPrev;
            _canvasPrev = written;
            _canvasDirty = true;
        }

        /// <summary>One draw: the canvas over <paramref name="source"/> into all of <paramref name="destination"/>.</summary>
        public void Render(CustomPassContext ctx, RTHandle source, RTHandle destination, in VisorFrameInfo frame)
        {
            if (_composite == null || destination == null)
                return;

            if (_compositeBlock == null)
                _compositeBlock = new MaterialPropertyBlock();
            Texture canvas = _canvasPrev != null ? (Texture)_canvasPrev : Texture2D.blackTexture;
            VisorBloodDraws.BindComposite(_compositeBlock, source, VisorPostFxPass.UvScale(source), canvas, frame.RimMask, _uniforms);
            HDUtils.DrawFullScreen(ctx.cmd, _composite, destination, _compositeBlock, VisorBloodDraws.CompositePass);
        }

        /// <summary>Revive, round end or a left lobby: wipe the blood, and the next gore splash lands at once.</summary>
        public void Reset()
        {
            Wipe("reset");
            VisorBloodSplashBridge.ResetRate();
        }

        /// <summary>Teardown 450, before <c>VisorAssets.Unload</c>: drops the gore subscription, both canvases, both materials and the cached assets.</summary>
        public void Dispose()
        {
            // No burst reaches a torn-down stage.
            VisorBloodSplashBridge.Shutdown();
            Sim.Wipe();
            Release(ref _canvasPrev);
            Release(ref _canvasNext);
            DestroyMaterial(ref _paint);
            DestroyMaterial(ref _composite);
            Array.Clear(_maps, 0, _maps.Length);
            _mapTexels = 0f;
            _assetsResolved = false;
            _assetsReady = false;
            _paintBlock = null;
            _compositeBlock = null;
            _canvasDirty = false;
            _active = false;
            _lastTick = -1f;
        }

        // Row off, death, reset or a paused host: drop the simulation's state and ask for a canvas clear, logged only when
        // there was something. The glass's wetness is the rain stage's (VisorFrameInfo.RainWetness), so nothing here dries it.
        private void Wipe(string reason)
        {
            if (!Sim.HasContent && !_canvasDirty)
                return;

            Sim.Wipe();
            _canvasDirty = false;
            UiPlugin.Log?.LogInfo(LogPrefix + "wipe reason=" + reason);
        }

        private bool Report(bool active, string reason)
        {
            if (active == _active)
                return active;

            _active = active;
            UiPlugin.Log?.LogInfo(active ? LogPrefix + "stage active" : LogPrefix + "stage inactive (" + reason + ")");
            return active;
        }

        // Once per install: both shaders and the six maps (VisorAssetAddresses.BloodMaps order), or the stage stays off with
        // one line naming what is missing. The materials take the models' constants and the maps once, here.
        private bool ResolveAssets()
        {
            if (_assetsResolved)
                return _assetsReady;

            _assetsResolved = true;
            string missing = null;
            Shader paint = VisorAssets.GetShader(VisorAssetAddresses.BloodPaintShader);
            missing = AddMissing(missing, paint, VisorAssetAddresses.BloodPaintShader);
            Shader composite = VisorAssets.GetShader(VisorAssetAddresses.BloodCompositeShader);
            missing = AddMissing(missing, composite, VisorAssetAddresses.BloodCompositeShader);
            for (int i = 0; i < _maps.Length; i++)
            {
                string address = VisorBloodMaps.Address(i);
                _maps[i] = VisorAssets.GetTexture(address);
                missing = AddMissing(missing, _maps[i], address);
            }

            if (missing != null)
            {
                Array.Clear(_maps, 0, _maps.Length);
                UiPlugin.Log?.LogInfo(LogPrefix + "stage stays off: " + missing + " unavailable");
                return false;
            }

            _paint = CoreUtils.CreateEngineMaterial(paint);
            _composite = CoreUtils.CreateEngineMaterial(composite);
            VisorBloodUniforms.SetPaintConstants(_paint, _maps);
            VisorBloodUniforms.SetCompositeConstants(_composite);
            _mapTexels = VisorBloodUniforms.MapTexels(_maps);
            _assetsReady = true;
            return true;
        }

        private static string AddMissing(string missing, UnityEngine.Object asset, string address)
        {
            if (asset != null)
                return missing;

            return missing == null ? address : missing + ", " + address;
        }

        // A fixed-size canvas at the frame's size (UV scale 1, like _VisorFrame); true when it was (re)allocated.
        private static bool EnsureCanvas(ref RTHandle handle, int width, int height, string name)
        {
            RenderTexture rt = handle != null ? handle.rt : null;
            if (rt != null && rt.width == width && rt.height == height)
                return false;

            Release(ref handle);
            handle = RTHandles.Alloc(
                width,
                height,
                colorFormat: VisorBloodDraws.CanvasFormat,
                filterMode: FilterMode.Bilinear,
                wrapMode: TextureWrapMode.Clamp,
                dimension: TextureDimension.Tex2D,
                name: name);
            return true;
        }

        private static void Release(ref RTHandle handle)
        {
            if (handle == null)
                return;

            RTHandles.Release(handle);
            handle = null;
        }

        private static void DestroyMaterial(ref Material material)
        {
            if (material != null)
                CoreUtils.Destroy(material);
            material = null;
        }
    }
}
