using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCore.Lifecycle;

namespace Y4NGZUI
{
    /// <summary>
    /// #1631 (SB1): the live side of <c>[Visor FX] Show Visor</c> and <c>Visor Cracks</c>. The visor uses
    /// <c>Renderer.forceRenderingOff</c> without touching <c>enabled</c>. Other owners can snapshot and later
    /// restore both flags, so a force-off snapshot could itself be stale. After the first Show Visor off in a
    /// session, every tick reconciles force-off to the setting, including after Show Visor returns on; vanilla
    /// never forces the visor off. Reset/teardown clears the flag and disengages. Cracks keep their original
    /// renderer/Graphic <c>enabled</c> snapshots and vanilla's SetActive logic.
    /// #1789 (W5-C): vanilla's cracks are hidden when the cracks are off, or while the visor post-process crack stage
    /// draws ours (its level above 0 and the stage able to draw, <see cref="VisorCrackHideRule"/>); whenever our stage
    /// cannot run they show as before. #1882 (R2): the cracks are off when Show Visor or Visor Cracks is off
    /// (<see cref="VisorCrackHideRule.CracksShown"/>), so Show Visor off hides vanilla's cracks too. The tick also gives
    /// <see cref="VisorCrackStage.Observe"/> the local player for the death repair and the heal.
    /// Both sets retarget on a visor/cracks change, theme change or revive and write only on drift. With nothing
    /// hidden and nothing engaged the tick returns after the config reads and the crack stage's readouts, without
    /// renderer access.
    /// </summary>
    internal static class VisorDriver
    {
        private static readonly VisorRenderSet<Renderer> VisorSet = new VisorRenderSet<Renderer>(
            part => part != null,
            part => part.forceRenderingOff,
            (part, hidden) => part.forceRenderingOff = hidden);
        private static readonly EnabledHideSet<Component> CracksSet = NewSet();
        private static readonly List<Renderer> VisorTargets = new List<Renderer>();
        private static readonly List<Component> CrackTargets = new List<Component>();
        private static readonly List<Renderer> ScratchRenderers = new List<Renderer>();
        private static readonly List<Graphic> ScratchGraphics = new List<Graphic>();

        private static bool _installed;
        private static bool _dirty = true;
        private static Transform _visor;
        private static GameObject _cracks;
        // The last vanilla-cracks hide decision, so its probe line is written once per change.
        private static bool _vanillaCracksHidden;

        /// <summary>Called once from <c>UiPlugin.Awake</c>. Teardown clears visor suppression and releases cracks snapshots.</summary>
        internal static void Install(Harmony harmony)
        {
            if (_installed)
                return;

            _installed = true;
            _dirty = true;
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Ui,
                ModuleTeardownOrder.GameplayHudSurfaces,
                "VisorDriver",
                Uninstall);
            HudThemePackages.Changed += MarkDirty;
            if (harmony != null)
            {
                try
                {
                    harmony.PatchAll(typeof(VisorReviveRefreshPatch));
                }
                catch (Exception e)
                {
                    UiPlugin.Log?.LogWarning($"[Y4NGZUI] {nameof(VisorReviveRefreshPatch)} was not applied "
                        + $"({e.GetType().Name}: {e.Message}); the visor rows re-apply on the next local player change only.");
                }
            }
            ModuleTickRegistry.RegisterTick(
                ModuleHarmonyIds.Ui,
                ModuleTickOrder.GameplayUiVisibility,
                "VisorDriver",
                Drive);
        }

        /// <summary>Forces the next tick to find the visor and cracks parts again (theme change, revive).</summary>
        internal static void MarkDirty() => _dirty = true;

        /// <summary>A left lobby: clear visor suppression, restore cracks and forget destroyed parts without writing them.</summary>
        internal static void ResetForSession()
        {
            Forget();
            _dirty = true;
        }

        private static void Uninstall()
        {
            if (!_installed)
                return;

            _installed = false;
            HudThemePackages.Changed -= MarkDirty;
            Forget();
        }

        private static void Forget()
        {
            VisorSet.Reset();
            CracksSet.Release();
            VisorSet.SetTargets(null);
            CracksSet.SetTargets(null);
            VisorTargets.Clear();
            CrackTargets.Clear();
            _visor = null;
            _cracks = null;
            _vanillaCracksHidden = false;
        }

        private static void Drive()
        {
            if (!_installed)
                return;

            GameNetworkManager network = GameNetworkManager.Instance;
            PlayerControllerB local = network != null ? network.localPlayerController : null;
            // Death repairs and a heal lowers the crack level here, the one tick that runs every frame whatever the rows,
            // ImmersiveVisor and the post-process say; before the hide rule, so vanilla's cracks return on the same tick.
            VisorCrackStage.Observe(local);

            bool hideVisor = VisorSettings.HidesVisor;
            bool cracksRowOn = VisorCrackHideRule.CracksShown(!hideVisor, !VisorSettings.HidesCracks);
            int crackLevel = VisorCrackStage.Level;
            // Cracks off (Show Visor or Visor Cracks off): skip CanDraw so the two 1024 x 512 crack maps (web, plates) and
            // the material resolve only once the cracks can show.
            bool crackStage = cracksRowOn && VisorCrackStage.CanDraw;
            bool hideCracks = VisorCrackHideRule.HidesVanilla(cracksRowOn, crackLevel, crackStage);
            if (hideCracks != _vanillaCracksHidden)
            {
                _vanillaCracksHidden = hideCracks;
                VisorPostFxHost.Info($"crack vanilla-hide {hideCracks} (row={cracksRowOn} level={crackLevel} stage={crackStage})");
            }

            if (!hideVisor && !hideCracks && !VisorSet.Engaged && !CracksSet.Active)
                return;

            Transform visor = local != null ? local.localVisor : null;
            HUDManager hud = HUDManager.Instance;
            GameObject cracks = hud != null ? hud.visorCracksObject : null;

            if (_dirty || visor != _visor || cracks != _cracks)
            {
                _dirty = false;
                _visor = visor;
                _cracks = cracks;
                Retarget(visor, cracks);
            }

            VisorSet.Apply(hideVisor);
            CracksSet.Apply(hideCracks);
        }

        // The cracks object may live under the visor: its parts belong to the cracks row only.
        private static void Retarget(Transform visor, GameObject cracks)
        {
            VisorTargets.Clear();
            if (visor != null)
            {
                Transform cracksRoot = cracks != null ? cracks.transform : null;
                visor.GetComponentsInChildren(true, ScratchRenderers);
                for (int i = 0; i < ScratchRenderers.Count; i++)
                {
                    Renderer part = ScratchRenderers[i];
                    if (cracksRoot != null && part.transform.IsChildOf(cracksRoot))
                        continue;
                    VisorTargets.Add(part);
                }
            }

            CrackTargets.Clear();
            if (cracks != null)
            {
                cracks.GetComponentsInChildren(true, ScratchRenderers);
                for (int i = 0; i < ScratchRenderers.Count; i++)
                    CrackTargets.Add(ScratchRenderers[i]);
                cracks.GetComponentsInChildren(true, ScratchGraphics);
                for (int i = 0; i < ScratchGraphics.Count; i++)
                    CrackTargets.Add(ScratchGraphics[i]);
            }

            ScratchRenderers.Clear();
            ScratchGraphics.Clear();
            VisorSet.SetTargets(VisorTargets);
            CracksSet.SetTargets(CrackTargets);
        }

        private static EnabledHideSet<Component> NewSet() => new EnabledHideSet<Component>(
            part => part != null,
            part => part is Renderer renderer ? renderer.enabled : part is Behaviour behaviour && behaviour.enabled,
            (part, enabled) =>
            {
                if (part is Renderer renderer)
                    renderer.enabled = enabled;
                else if (part is Behaviour behaviour)
                    behaviour.enabled = enabled;
            });
    }

    /// <summary>
    /// #1631 (SB1): a revive re-applies the visor rows. The visor and cracks parts are prefab-authored and vanilla
    /// does not rebuild them, so this only guarantees the rows hold after the respawn rather than relying on the
    /// per-tick drift check alone.
    /// </summary>
    [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.ReviveDeadPlayers))]
    internal static class VisorReviveRefreshPatch
    {
        [HarmonyPostfix]
        private static void Postfix() => VisorDriver.MarkDirty();
    }
}
