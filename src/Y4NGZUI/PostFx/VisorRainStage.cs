using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Y4NGZUI
{
    /// <summary>
    /// #1789 (W5-R), R6-R (#1882): the Rain stage of the visor post-process, the live side of <c>[Visor FX] Visor Rain</c>.
    /// Outdoors in rain, a storm or a flood, with the local player alive, in control and not under cover
    /// (<see cref="VisorRainGate"/>), drops land on the glass, merge, hold and run down it leaving wet trails, and the glass
    /// wets (<see cref="VisorRainSimModel"/>): the bead tile's many small fixed beads come in as it wets and leave as it
    /// dries under cover or indoors. R6-F (#1882): while no rain lands and the fog stage asks for condensation
    /// (<see cref="VisorFogBeadLink"/>, with this row on or off), small beads form, run and dry through the same
    /// simulation; with the row off the glass never wets, so no fine beads. <see cref="VisorCondensationPatch"/> hides
    /// vanilla's condensation from the first draw frame, except for the next first draw after a planned draw does not
    /// happen, unless a stage reset comes first.
    /// <para>
    /// Each active frame <see cref="Prepare"/> steps the simulation once, uploads its drops and trail stamps and draws the
    /// four half-size R16 maps in helmet space through <see cref="VisorRainDraws"/> (drop domes, the persistent trail map
    /// decayed by <see cref="VisorRainSimModel.TrailKeep"/> and stamped, a separable blur of max(height, trail), the
    /// levels). Brow beads hang under the helmet's brow and runs end on its chin, the edges read from
    /// <see cref="VisorGlassEdgeModel"/> at the frame's aspect. The levelled height is published as
    /// <see cref="VisorPostFxHost.RainHeight"/> and the glass wetness as
    /// <see cref="VisorPostFxHost.RainWetness"/> while the stage draws. <see cref="Render"/> composites the frame through
    /// the height and the bead tile (<c>RainComposite</c>, bound by <see cref="VisorRainUniforms"/>): drops and fine beads
    /// bend the view, lit by the scene key light (a dark edge away from it, a rim light and a glint toward it), kept off
    /// the helmet rim. The water lies on the curved glass: the composite reads it through the visor's glass field, so it
    /// foreshortens toward the frame, and runs follow gravity. Row off without fog beads, death or loss of control clear
    /// the glass at once (nothing survives a death). Client-local presentation: every input is the local player's own
    /// state, so host and client are identical and there is nothing to sync, late join included. No per-frame allocation.
    /// </para>
    /// </summary>
    internal sealed class VisorRainStage : IVisorStage
    {
        private const int SimSeed = 1789; // seed of the simulation's random stream

        private static readonly int DropStride = Marshal.SizeOf(typeof(VisorRainGpuDrop));
        private static readonly int TrailStride = Marshal.SizeOf(typeof(VisorRainGpuTrail));
        // Set once on the simulation: fog beads form where the fog stage's published fronts put fog.
        private static readonly Func<float, float, float> FogBeadWeight = VisorFogBeadLink.SpawnWeight;

        private readonly VisorRainSimModel _sim = new VisorRainSimModel(SimSeed) { CondensationWeight = FogBeadWeight };
        private readonly VisorRainGate _gate = VisorRainGate.Shared;
        private readonly VisorRainGpuDrop[] _drops = new VisorRainGpuDrop[VisorRainSimModel.GpuCapacity];
        private readonly VisorRainGpuTrail[] _trails = new VisorRainGpuTrail[VisorRainSimModel.TrailCapacity];
        // The four maps' RenderTextures by VisorRainDraws slot, refreshed whenever they are (re)allocated.
        private readonly RenderTexture[] _targetTextures = new RenderTexture[VisorRainDraws.TargetCount];
        private VisorRainHeightPublication _publication;
        private Texture _publishedHeight;

        private bool _resourcesResolved;
        private Material _heightMaterial;
        private Material _blurMaterial;
        private Material _levelsMaterial;
        private Material _compositeMaterial;
        private Texture2D _tile;
        private VisorRainDraws.Passes _passes;
        private MaterialPropertyBlock _heightBlock;
        private MaterialPropertyBlock _blurBlock;
        private MaterialPropertyBlock _levelsBlock;
        private MaterialPropertyBlock _compositeBlock;
        private VisorRainLookModel.Uniforms _composite; // this frame's composite input, the value the CPU twin takes too

        private ComputeBuffer _dropBuffer;
        private ComputeBuffer _trailBuffer;
        private GraphicsFormat _format = GraphicsFormat.None;
        private RTHandle _height;
        private RTHandle _trail;
        private RTHandle _temp;
        private RTHandle _levelled;
        // The levelled map replaced by a resize: this frame's stages may still read it, so it goes on the next tick.
        private RTHandle _retiredLevelled;
        private int _retiredFrame;

        private bool _active;
        private bool _landing;
        private bool _condensing;
        private float _condensationRate;
        private bool _dryGlass;
        private float _activeSince;
        private bool _simDirty;
        private bool _trailDirty = true;
        private int _steppedFrame = -1;
        private bool _probed;
        private float _edgeAspect = VisorGlassEdgeModel.StockAspect; // the frame aspect the edge delegates read; Prepare sets it before each step

        public VisorRainStage()
        {
            // Set once, so no step allocates a delegate or a closure: the helmet's edges at this frame's aspect.
            _sim.BrowEdge = BrowEdgeAt;
            _sim.ChinEdge = ChinEdgeAt;
        }

        public string Name => "Rain";

        /// <summary>
        /// The four rain shaders and the bead tile loaded and either rain landing on the glass (row on), fog beads forming
        /// (<see cref="VisorFogBeadLink"/>, row on or off; rain wins) or water left on the glass: a drop, a trail above
        /// its visible floor or the bead layer drying (<see cref="VisorRainSimModel.IsActive"/>). Row off without fog
        /// beads, death or loss of control clear everything at once. Logs only on transitions.
        /// </summary>
        public bool IsActive
        {
            get
            {
                ReleaseRetired();
                bool rowOn = VisorRainSettings.Enabled;
                bool fogLive = VisorFogBeadLink.Live;
                float fogRate = fogLive ? VisorFogBeadLink.Rate : 0f;
                bool fogBeads = fogLive && (fogRate > 0f || _sim.HasCondensation);
                VisorRainGateReason reason = VisorRainModel.WithFogBeads(_gate.Evaluate(rowOn), fogBeads);
                bool lands = VisorRainModel.Lands(reason);

                if (VisorRainModel.ClearsAtOnce(reason) || !ResolveResources())
                {
                    Deactivate(reason);
                    ClearSimulation();
                    return false;
                }

                // Rain wins: while drops land the fog's bead request is ignored.
                float condensationRate = lands ? 0f : fogRate;
                bool condensing = condensationRate > 0f;
                // The simulation stays active while a drop lives, the trail is above its visible floor or the bead layer is on.
                if (!lands && !condensing && !_sim.IsActive)
                {
                    Deactivate(reason);
                    return false;
                }

                _condensationRate = condensationRate;
                // Running for the fog's beads with the row off: the simulation holds the glass dry (no fine beads).
                _dryGlass = !rowOn;
                // The lines name the gate's own reason: with fog beads a RowOff gate reads as NoRainWeather above.
                if (!_active)
                {
                    _active = true;
                    _landing = lands;
                    _condensing = condensing;
                    _activeSince = Time.time;
                    _trailDirty = true;
                    VisorPostFxHost.Info(condensing
                        ? $"rain stage active for fog beads ({_gate.Reason}, {condensationRate:F1} beads/s)"
                        : $"rain stage active ({_gate.Reason}, stormy={_gate.Stormy})");
                }
                else if (lands != _landing || condensing != _condensing)
                {
                    if (lands)
                        VisorPostFxHost.Info("rain landings resume");
                    else if (condensing)
                        VisorPostFxHost.Info(_landing
                            ? $"rain landings stop ({_gate.Reason}); fog beads form at {condensationRate:F1}/s on {_sim.LiveCount} drops"
                            : $"fog beads start ({_gate.Reason}, {condensationRate:F1}/s); {_sim.LiveCount} drops");
                    else
                        VisorPostFxHost.Info(_landing
                            ? $"rain landings stop ({_gate.Reason}); drying {_sim.LiveCount} drops"
                            : $"fog beads stop ({_gate.Reason}); drying {_sim.LiveCount} drops");
                    _landing = lands;
                    _condensing = condensing;
                }

                return true;
            }
        }

        /// <summary>Steps the simulation once per frame and redraws the height, trail and levelled maps.</summary>
        public void Prepare(CommandBuffer cmd, in VisorFrameInfo frame)
        {
            if (_heightMaterial == null)
                return;

            // A second render of the camera in one frame reuses this frame's maps (the trail decay must not run twice).
            int frameCount = Time.frameCount;
            if (frameCount == _steppedFrame)
                return;

            _steppedFrame = frameCount;
            var input = new VisorRainSimInput
            {
                DeltaTime = frame.DeltaTime,
                Landing = _landing,
                Stormy = _gate.Stormy,
                LookUpDot = frame.LookUpDot,
                GravityX = frame.GravityX,
                GravityY = frame.GravityY,
                Aspect = frame.Aspect,
                Sprinting = frame.Sprinting,
                MoveInputSqr = _gate.MoveInputSqr,
                CondensationRate = _condensationRate,
                DryGlass = _dryGlass,
            };
            _edgeAspect = frame.Aspect;
            _sim.Step(in input);
            _simDirty = true;
            int dropCount = _sim.WriteDrops(_drops);
            int trailCount = _sim.WriteTrailStamps(_trails);
            // The sim decays its TrailLevel with the same clamped step, so the CPU level and the GPU map agree after a hitch.
            float trailKeep = VisorRainSimModel.TrailKeep(Math.Min(frame.DeltaTime, VisorRainModel.MaxStepSeconds));

            EnsureBuffers();
            if (dropCount > 0)
                cmd.SetBufferData(_dropBuffer, _drops, 0, 0, dropCount);
            if (trailCount > 0)
                cmd.SetBufferData(_trailBuffer, _trails, 0, 0, trailCount);

            VisorRainDraws.TargetSize(frame.Width, frame.Height, out int width, out int height);
            if (EnsureTargets(width, height, frameCount))
                _trailDirty = true;

            // Drops into the cleared height map, the trail map cleared after a reset or reallocation (else decayed) and
            // stamped, the blur of max(height, trail) and the levels into the map the composite reads and the other
            // stages get as RainHeight.
            VisorRainUniforms.SetHeight(_heightBlock, _dropBuffer, _trailBuffer, frame.Aspect, trailKeep);
            int draws = VisorRainDraws.DrawMaps(cmd, _heightMaterial, _blurMaterial, _levelsMaterial, in _passes,
                _heightBlock, _blurBlock, _levelsBlock, _targetTextures, dropCount, trailCount, _trailDirty);
            _trailDirty = false;

            if (_publication.Step(true, _sim.GlassWetness) == VisorRainPublishChange.Publish)
                PublishHeight();
            else
                VisorPostFxHost.RainWetness = _publication.Wetness; // still published: the wetness follows the glass every frame

            // Once, on the first frame with drops, so the line shows the steady-state draw count.
            if (!_probed && dropCount > 0)
            {
                _probed = true;
                VisorPostFxHost.Info($"rain prepare maps={width}x{height} format={_format} (height, trail, temp, levelled) "
                    + $"drops={dropCount}/{VisorRainSimModel.GpuCapacity} stride={DropStride} "
                    + $"trails={trailCount}/{VisorRainSimModel.TrailCapacity} stride={TrailStride} draws={draws}");
            }
        }

        /// <summary>Bends <paramref name="source"/> through the levelled height and the bead tile into <paramref name="destination"/>.</summary>
        public void Render(CustomPassContext ctx, RTHandle source, RTHandle destination, in VisorFrameInfo frame)
        {
            if (_compositeMaterial == null || destination == null)
                return;

            RenderTexture levelled = _levelled != null ? _levelled.rt : null;
            int rainWidth;
            int rainHeight;
            if (levelled != null)
            {
                rainWidth = levelled.width;
                rainHeight = levelled.height;
            }
            else
            {
                VisorRainDraws.TargetSize(frame.Width, frame.Height, out rainWidth, out rainHeight);
            }

            VisorRainUniforms.Pack(ref _composite, frame.Width, frame.Height, frame.Aspect, rainWidth, rainHeight,
                frame.HelmetOffsetU, frame.HelmetOffsetV, frame.HelmetScale, _sim.Wetness, _sim.Dryness);
            VisorRainDraws.BindComposite(_compositeBlock, (Texture)source, levelled != null ? (Texture)levelled : Texture2D.blackTexture,
                frame.RimMask, _tile, in _composite);
            HDUtils.DrawFullScreen(ctx.cmd, _compositeMaterial, destination, _compositeBlock, _passes.Composite);
            VisorCondensationSuppression.MarkRainDrawn(Time.frameCount);
        }

        /// <summary>Round end, revive, disconnect: no drops, no wetness, a clean trail map and no published height or wetness.</summary>
        public void Reset()
        {
            _sim.Reset();
            _simDirty = false;
            _trailDirty = true;
            _steppedFrame = -1;
            _gate.Reset();
            Unpublish();
        }

        /// <summary>Teardown: unpublishes the height and the wetness, then releases the maps, both buffers and the four materials.</summary>
        public void Dispose()
        {
            Unpublish();
            ReleaseTargets();
            ReleaseHandle(ref _retiredLevelled);
            if (_dropBuffer != null)
                _dropBuffer.Release();
            _dropBuffer = null;
            if (_trailBuffer != null)
                _trailBuffer.Release();
            _trailBuffer = null;

            CoreUtils.Destroy(_heightMaterial);
            CoreUtils.Destroy(_blurMaterial);
            CoreUtils.Destroy(_levelsMaterial);
            CoreUtils.Destroy(_compositeMaterial);
            _heightMaterial = null;
            _blurMaterial = null;
            _levelsMaterial = null;
            _compositeMaterial = null;
            _tile = null; // the bundle's, not ours to destroy
            _passes = default;
            _heightBlock = null;
            _blurBlock = null;
            _levelsBlock = null;
            _compositeBlock = null;
            _resourcesResolved = false;

            _sim.Reset();
            _simDirty = false;
            _gate.Reset();
            _active = false;
            _landing = false;
            _condensing = false;
            _condensationRate = 0f;
            _dryGlass = false;
            _trailDirty = true;
            _steppedFrame = -1;
            _format = GraphicsFormat.None;
            _probed = false;
        }

        /// <summary>Not active this tick: one Info line if it was, and the height and the wetness are no longer published.</summary>
        private void Deactivate(VisorRainGateReason reason)
        {
            if (_active)
            {
                _active = false;
                VisorPostFxHost.Info($"rain stage inactive ({reason}) after {Time.time - _activeSince:F1} s; drops {_sim.LiveCount}");
            }

            _landing = false;
            _condensing = false;
            _condensationRate = 0f;
            Unpublish();
        }

        /// <summary>Clears the glass at once: no drops and a clean trail map next time; the sim is reset once, not every tick.</summary>
        private void ClearSimulation()
        {
            if (_simDirty)
            {
                _sim.Reset();
                _simDirty = false;
            }

            _trailDirty = true;
            _steppedFrame = -1;
        }

        // The simulation's edges (helmet u in, helmet v out, negative for no piece) as the player sees them, at the aspect of
        // the frame being stepped.
        private float BrowEdgeAt(float u) => VisorGlassEdgeModel.BrowEdgeV(u, _edgeAspect);

        private float ChinEdgeAt(float u) => VisorGlassEdgeModel.ChinEdgeV(u, _edgeAspect);

        /// <summary>
        /// Resolves the four shaders and the bead tile and builds the materials once; false (stage off) when any is
        /// missing. Each address is looked up once until <see cref="Dispose"/>, so a missing one writes its own single
        /// VisorAssets line and nothing is retried per frame.
        /// </summary>
        private bool ResolveResources()
        {
            if (_resourcesResolved)
                return _compositeMaterial != null;

            _resourcesResolved = true;
            // Every address is looked up, so each missing one writes its own VisorAssets line.
            Shader heightShader = VisorAssets.GetShader(VisorAssetAddresses.RainHeightShader);
            Shader blurShader = VisorAssets.GetShader(VisorAssetAddresses.BlurShader);
            Shader levelsShader = VisorAssets.GetShader(VisorAssetAddresses.LevelsShader);
            Shader compositeShader = VisorAssets.GetShader(VisorAssetAddresses.RainCompositeShader);
            Texture2D tile = VisorAssets.GetTexture(VisorAssetAddresses.RainBeads);
            if (heightShader == null || blurShader == null || levelsShader == null || compositeShader == null || tile == null)
                return false;

            _heightMaterial = CoreUtils.CreateEngineMaterial(heightShader);
            _blurMaterial = CoreUtils.CreateEngineMaterial(blurShader);
            _levelsMaterial = CoreUtils.CreateEngineMaterial(levelsShader);
            _compositeMaterial = CoreUtils.CreateEngineMaterial(compositeShader);
            VisorRainUniforms.SetBlurConstants(_blurMaterial);
            VisorRainUniforms.SetLevelsConstants(_levelsMaterial);
            VisorRainUniforms.SetCompositeConstants(_compositeMaterial);
            _passes = VisorRainDraws.Passes.Find(_heightMaterial, _blurMaterial, _levelsMaterial, _compositeMaterial);
            _tile = tile;

            _heightBlock = new MaterialPropertyBlock();
            _blurBlock = new MaterialPropertyBlock();
            _levelsBlock = new MaterialPropertyBlock();
            _compositeBlock = new MaterialPropertyBlock();

            VisorPostFxHost.Info($"rain shaders loaded passes drops={_passes.Drops} trail={_passes.Trail} decay={_passes.Decay} "
                + $"blur={_passes.Blur} levels={_passes.Levels} composite={_passes.Composite} tile={tile.width}x{tile.height} mips={tile.mipmapCount}");
            return true;
        }

        private void EnsureBuffers()
        {
            if (_dropBuffer == null)
                _dropBuffer = new ComputeBuffer(VisorRainSimModel.GpuCapacity, DropStride, ComputeBufferType.Structured);
            if (_trailBuffer == null)
                _trailBuffer = new ComputeBuffer(VisorRainSimModel.TrailCapacity, TrailStride, ComputeBufferType.Structured);
        }

        /// <summary>The four half-size maps, reallocated only when the size changes; true when they were (re)allocated.</summary>
        private bool EnsureTargets(int width, int height, int frameCount)
        {
            RenderTexture rt = _height != null ? _height.rt : null;
            if (rt != null && rt.width == width && rt.height == height
                && _trail != null && _temp != null && _levelled != null)
                return false;

            if (_format == GraphicsFormat.None)
                _format = ChooseFormat();

            // The published levelled map may still be read by this frame's later stages: retire it to the next tick.
            // This frame's VisorFrameInfo.RainHeight was built before Prepare and still points at it, so for one frame
            // after a resize the later stages (blood's eraser) read last frame's levelled map; accepted.
            ReleaseHandle(ref _retiredLevelled);
            _retiredLevelled = _levelled;
            _retiredFrame = frameCount;
            _levelled = null;
            ReleaseTargets();

            _height = Allocate(width, height, VisorRainDraws.TargetNames[VisorRainDraws.Height]);
            _trail = Allocate(width, height, VisorRainDraws.TargetNames[VisorRainDraws.Trail]);
            _temp = Allocate(width, height, VisorRainDraws.TargetNames[VisorRainDraws.Temp]);
            _levelled = Allocate(width, height, VisorRainDraws.TargetNames[VisorRainDraws.Levelled]);
            _targetTextures[VisorRainDraws.Height] = _height.rt;
            _targetTextures[VisorRainDraws.Trail] = _trail.rt;
            _targetTextures[VisorRainDraws.Temp] = _temp.rt;
            _targetTextures[VisorRainDraws.Levelled] = _levelled.rt;
            if (_publication.Published)
                PublishHeight();
            return true;
        }

        /// <summary>R16_UNorm where it renders and blends (max and multiply blends need both), else R16_SFloat.</summary>
        private static GraphicsFormat ChooseFormat()
        {
            const GraphicsFormat preferred = GraphicsFormat.R16_UNorm;
            return SystemInfo.IsFormatSupported(preferred, FormatUsage.Render) && SystemInfo.IsFormatSupported(preferred, FormatUsage.Blend)
                ? preferred
                : GraphicsFormat.R16_SFloat;
        }

        private RTHandle Allocate(int width, int height, string name) =>
            RTHandles.Alloc(
                width,
                height,
                colorFormat: _format,
                filterMode: FilterMode.Bilinear,
                wrapMode: TextureWrapMode.Clamp,
                dimension: TextureDimension.Tex2D,
                name: name);

        private void ReleaseTargets()
        {
            ReleaseHandle(ref _height);
            ReleaseHandle(ref _trail);
            ReleaseHandle(ref _temp);
            ReleaseHandle(ref _levelled);
            Array.Clear(_targetTextures, 0, _targetTextures.Length);
        }

        /// <summary>A resize's old levelled map, released once the frame that replaced it has rendered.</summary>
        private void ReleaseRetired()
        {
            if (_retiredLevelled != null && Time.frameCount != _retiredFrame)
                ReleaseHandle(ref _retiredLevelled);
        }

        private static void ReleaseHandle(ref RTHandle handle)
        {
            if (handle == null)
                return;

            RTHandles.Release(handle);
            handle = null;
        }

        /// <summary>Publishes the levelled map as the host's height and the publication's wetness beside it.</summary>
        private void PublishHeight()
        {
            Texture texture = _levelled;
            VisorPostFxHost.RainHeight = texture;
            VisorPostFxHost.RainWetness = _publication.Wetness;
            _publishedHeight = texture;
        }

        /// <summary>
        /// Unpublishes the height and the wetness; the host's height slot is cleared only while it still holds this stage's
        /// map, the wetness (written by this stage alone) always.
        /// </summary>
        private void Unpublish()
        {
            if (_publication.Clear() != VisorRainPublishChange.Unpublish)
                return;

            Texture published = _publishedHeight;
            _publishedHeight = null;
            VisorPostFxHost.RainWetness = _publication.Wetness; // 0: Clear zeroes it
            if (!ReferenceEquals(published, null) && ReferenceEquals(VisorPostFxHost.RainHeight, published))
                VisorPostFxHost.RainHeight = null;
        }
    }
}
