using System;
using System.Text;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Y4NGZUI
{
    /// <summary>
    /// The Crack slot of the visor post-process: one crack pattern from one impact point, fixed on the helmet, that runs
    /// further with each damage level. The level follows the local player's health (<see cref="VisorCrackModel"/>): own
    /// hits raise it (fed from <see cref="LocalHitFeedback"/>), and each rise runs the front on toward the new level and
    /// plays a crack sound on <c>HUDManager.UIAudio</c>; a heal lowers it (<see cref="Observe"/>, every tick) and the
    /// cracks draw back toward the impact, to clear glass at full health. The composite <c>Hidden/Y4NGZ/Visor/CrackComposite</c>
    /// reads the crack web and the plates in helmet space through the visor's glass field and draws dark hairlines with
    /// light runs toward the scene key light (<see cref="VisorGlassState"/>, so the runs slide as the head turns), bends the view
    /// beside the cracks and behind freed plates, and lights the cracks with the scene light round them: black stays black.
    /// <para>
    /// The level lives in one static model, so the hit seam, <see cref="VisorDriver"/> (which hides vanilla's cracks
    /// while ours draw, <see cref="VisorCrackHideRule"/>) and the host's single instance of this stage read the same
    /// state. It repairs on death (<see cref="Observe"/>), on revive, ship leave and disconnect (<see cref="Reset"/>);
    /// every new day follows a revive, so it repairs then too. Toggling [Visor FX] Visor Cracks keeps the level.
    /// Client-local: every input is the local player's own state.
    /// </para>
    /// </summary>
    internal sealed class VisorCrackStage : IVisorStage
    {
        private const string PassName = "VisorCrackComposite";

        // The stage's state is static: the host's Stages array holds the only instance, and the hit seam and the vanilla
        // hide rule read the level and the material without a reference to it.
        private static readonly VisorCrackModel Model = new VisorCrackModel();

        private static readonly int SourceId = Shader.PropertyToID("_VisorSource");
        private static readonly int SourceScaleId = Shader.PropertyToID("_VisorSourceScale");
        private static readonly int SourceTexelId = Shader.PropertyToID("_VisorSourceTexel");
        private static readonly int RimMaskId = Shader.PropertyToID("_VisorRimMask");
        private static readonly int FrontId = Shader.PropertyToID("_CrackFront");
        private static readonly int HelmetId = Shader.PropertyToID("_CrackHelmet");

        // The two crack maps, bound once on the material: index i of the ids goes with index i of the addresses.
        private static readonly int[] TextureIds =
        {
            Shader.PropertyToID("_CrackWeb"),
            Shader.PropertyToID("_CrackPlates"),
        };

        private static readonly string[] TextureAddresses =
        {
            VisorAssetAddresses.CrackWeb,
            VisorAssetAddresses.CrackPlates,
        };

        // Resolve's scratch: the maps between the lookup and the material bind, cleared afterwards.
        private static readonly Texture2D[] Textures = new Texture2D[TextureIds.Length];

        private static bool _resolved;
        private static Material _material;
        private static int _pass;
        private static MaterialPropertyBlock _block;
        private static bool _active;

        public string Name => "Crack";

        /// <summary>
        /// The crack level the glass shows, 0 (clear glass) to <see cref="VisorCrackModel.MaxLevel"/>: the level, or while
        /// the cracks draw back after a heal, the level they have not yet drawn back past (<see cref="VisorCrackModel.ShownLevel"/>).
        /// </summary>
        internal static int Level => Model.ShownLevel(Time.time);

        /// <summary>
        /// The stage can draw: the host can run stages (<see cref="VisorPostFxHost.StagesAvailable"/>) and the crack
        /// shader and its two maps loaded. The material resolves on the first read with stages available, once, with one
        /// Info line either way. <see cref="VisorDriver"/> asks only while [Visor FX] Visor Cracks is on, so the maps load on
        /// the first tick with stages available and [Visor FX] Visor Cracks on.
        /// </summary>
        internal static bool CanDraw => VisorPostFxHost.StagesAvailable && MaterialReady();

        /// <summary>[Visor FX] Show Visor and [Visor FX] Visor Cracks on, the local player alive and controlled, cracks shown (<see cref="Level"/> above 0) and the stage able to draw.</summary>
        public bool IsActive
        {
            get
            {
                PlayerControllerB local = VisorPostFxHost.LocalPlayer;
                int level = Level;
                bool active = VisorCrackHideRule.CracksShown(!VisorSettings.HidesVisor, !VisorSettings.HidesCracks)
                    && local != null
                    && !local.isPlayerDead
                    && local.isPlayerControlled
                    && level > 0
                    && CanDraw;
                if (active != _active)
                {
                    _active = active;
                    VisorPostFxHost.Info(active ? $"crack stage active=True level={level}" : "crack stage active=False");
                }

                return active;
            }
        }

        /// <summary>
        /// One own hit the local player survived, from <see cref="LocalHitFeedback.OnLocalHit"/>. The level follows the
        /// health left whatever the rows say; a hit that makes the cracks grow plays the crack sound when our cracks show.
        /// </summary>
        internal static void OnLocalHit(PlayerControllerB player, CauseOfDeath cause)
        {
            if (player == null)
                return;

            int health = player.health;
            VisorCrackHit hit = Model.OnHit(health, cause, Time.time);
            if (!hit.Counted)
            {
                VisorPostFxHost.Info($"crack hit health={health} cause={cause} ignored");
                return;
            }

            if (!hit.Rose)
            {
                VisorPostFxHost.Info($"crack hit health={health} cause={cause} level {hit.Level} (no rise)");
                return;
            }

            VisorPostFxHost.Info($"crack level {hit.Previous}->{hit.Level} health={health} reason=hit cause={cause} sfx={hit.Sound}");
            if (hit.Sound != VisorCrackSound.None)
                PlaySound(hit.Sound);
        }

        /// <summary>
        /// From <see cref="VisorDriver"/>'s tick, which runs every frame whatever [Visor FX] Show Visor, [Visor FX] Visor
        /// Cracks, ImmersiveVisor or the post-process state say. Death repairs the glass (a lethal hit never reaches
        /// <see cref="OnLocalHit"/>). Alive, the health is fed to the model, so a heal lowers the level and the cracks draw
        /// back. When a heal leaves no crack level, vanilla's own cracks, which stay up for seconds after a hit on
        /// <c>HUDManager</c>'s own fade, are set for the health now (none from 60 up, vanilla's rule) so they do not return
        /// once ours have drawn back; only while the visor post-process owns the cracks (no ImmersiveVisor, not in VR).
        /// </summary>
        internal static void Observe(PlayerControllerB local)
        {
            if (local == null)
                return;

            int health = local.health;
            if (local.isPlayerDead)
            {
                if (Model.Level == 0 && Level == 0)
                    return;

                int had = Model.Repair();
                if (had > 0)
                    VisorPostFxHost.Info($"crack level {had}->0 health={health} reason=death");
                return;
            }

            int before = Model.OnHealth(health, Time.time);
            if (before == Model.Level)
                return;

            VisorPostFxHost.Info($"crack level {before}->{Model.Level} health={health} reason=heal");
            if (Model.Level > 0 || !VisorPostFxHost.StagesAllowed)
                return;

            HUDManager hud = HUDManager.Instance;
            if (hud != null)
                hud.SetCracksOnVisor(health);
        }

        public void Prepare(CommandBuffer cmd, in VisorFrameInfo frame)
        {
        }

        public void Render(CustomPassContext ctx, RTHandle source, RTHandle destination, in VisorFrameInfo frame)
        {
            Material material = _material;
            if (material == null || destination == null)
                return;

            if (_block == null)
                _block = new MaterialPropertyBlock();

            float width = Mathf.Max(frame.Width, 1);
            float height = Mathf.Max(frame.Height, 1);
            // The look is a function of the time alone, so a late frame never skips the front.
            VisorCrackLook look = Model.Sample(Time.time);

            _block.SetTexture(SourceId, (Texture)source);
            _block.SetVector(SourceScaleId, VisorPostFxPass.UvScale(source));
            _block.SetVector(SourceTexelId, new Vector4(1f / width, 1f / height, width, height));
            _block.SetTexture(RimMaskId, frame.RimMask);
            _block.SetVector(FrontId, new Vector4(look.Front, look.Flash, look.Shard, look.Tip));
            _block.SetVector(HelmetId, new Vector4(
                VisorHelmetSpaceModel.ClampOffset(frame.HelmetOffsetU),
                VisorHelmetSpaceModel.ClampOffset(frame.HelmetOffsetV),
                VisorHelmetSpaceModel.ClampScale(frame.HelmetScale),
                frame.Aspect));
            HDUtils.DrawFullScreen(ctx.cmd, material, destination, _block, _pass);
        }

        /// <summary>Revive, ship leave and disconnect: the glass is whole again.</summary>
        public void Reset()
        {
            int had = Model.Repair();
            _active = false;
            if (had == 0)
                return;

            PlayerControllerB local = VisorPostFxHost.LocalPlayer;
            VisorPostFxHost.Info($"crack level {had}->0 health={(local != null ? local.health : -1)} reason=reset");
        }

        /// <summary>Teardown 450: destroys the material (the maps belong to the bundle); a reinstall resolves again.</summary>
        public void Dispose()
        {
            Model.Repair();
            if (_material != null)
                CoreUtils.Destroy(_material);
            _material = null;
            _pass = 0;
            _block = null;
            _resolved = false;
            _active = false;
        }

        /// <summary>
        /// Plays the rise's clip unless our cracks are off: the row is off (silent like the cracks), or the stage cannot
        /// draw (ImmersiveVisor plays its own crack sound; vanilla has none). One Info line either way.
        /// </summary>
        private static void PlaySound(VisorCrackSound sound)
        {
            string reason = null;
            AudioClip clip = null;
            AudioSource audio = null;
            if (VisorSettings.HidesVisor)
            {
                reason = "visor-off";
            }
            else if (VisorSettings.HidesCracks)
            {
                reason = "row-off";
            }
            else if (!CanDraw)
            {
                reason = "stage-unavailable";
            }
            else
            {
                clip = VisorAssets.GetAudioClip(sound == VisorCrackSound.Hard
                    ? VisorAssetAddresses.CrackHardAudio
                    : VisorAssetAddresses.CrackLightAudio);
                if (clip == null)
                {
                    reason = "clip-missing";
                }
                else
                {
                    HUDManager hud = HUDManager.Instance;
                    audio = hud != null ? hud.UIAudio : null;
                    if (audio == null)
                        reason = "no-audio-source";
                }
            }

            if (reason != null)
            {
                VisorPostFxHost.Info($"crack sfx {sound} played=False reason={reason}");
                return;
            }

            audio.PlayOneShot(clip, VisorCrackModel.SfxVolume);
            VisorPostFxHost.Info($"crack sfx {sound} played=True");
        }

        private static bool MaterialReady()
        {
            if (!_resolved)
                Resolve();
            return _material != null;
        }

        /// <summary>Loads the crack shader and its two maps once and builds the material; names whatever is missing.</summary>
        private static void Resolve()
        {
            _resolved = true;
            Shader shader = VisorAssets.GetShader(VisorAssetAddresses.CrackCompositeShader);
            StringBuilder missing = null;
            if (shader == null)
                missing = new StringBuilder(VisorAssetAddresses.CrackCompositeShader);

            for (int i = 0; i < TextureAddresses.Length; i++)
            {
                Textures[i] = VisorAssets.GetTexture(TextureAddresses[i]);
                if (Textures[i] != null)
                    continue;

                if (missing == null)
                    missing = new StringBuilder(TextureAddresses[i]);
                else
                    missing.Append(", ").Append(TextureAddresses[i]);
            }

            if (missing == null)
            {
                _material = CoreUtils.CreateEngineMaterial(shader);
                int pass = _material.FindPass(PassName);
                _pass = pass >= 0 ? pass : 0;
                for (int i = 0; i < TextureIds.Length; i++)
                    _material.SetTexture(TextureIds[i], Textures[i]);
                VisorPostFxHost.Info($"crack material ready shader={shader.name} textures={TextureIds.Length}");
            }
            else
            {
                VisorPostFxHost.Info($"crack stage unavailable (missing {missing})");
            }

            // The material holds the maps now; the scratch keeps no bundle reference past the resolve.
            Array.Clear(Textures, 0, Textures.Length);
        }
    }
}
