using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCore.Lifecycle;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI
{
    // #1882 (R2b): the HUD scale in the game: the setting, one tick in the gameplay visibility slot that finds this frame's
    // stock HUD box, prefab layer, Scan group and ControlTips cursor, and the teardown that hands each its authored scale back.
    internal static partial class HudScale
    {
        private static bool _installed;
        // The Scan group of the host it was read from, read again only for a new host (or while the read found none).
        private static GameplayHudHost _scanHost;
        private static Transform _scanGroup;

        /// <summary>Called once from <c>UiPlugin.Awake</c>, after <see cref="HudScaleSettings.BindConfig"/>.</summary>
        internal static void Install()
        {
            if (_installed)
                return;

            _installed = true;
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Ui,
                ModuleTeardownOrder.GameplayHudSurfaces,
                "HudScale",
                Uninstall);
            if (HudScaleSettings.Scale != null)
            {
                HudScaleSettings.Scale.SettingChanged += OnSettingChanged;
                SetScale(HudScaleSettings.Scale.Value);
            }
            ModuleTickRegistry.RegisterTick(
                ModuleHarmonyIds.Ui,
                ModuleTickOrder.GameplayUiVisibility,
                "HudScale",
                Drive);
        }

        private static void Uninstall()
        {
            if (!_installed)
                return;

            _installed = false;
            if (HudScaleSettings.Scale != null)
                HudScaleSettings.Scale.SettingChanged -= OnSettingChanged;
            SetScale(HudScaleSettings.MaxScale);
            RestoreAll();
            _scanHost = null;
            _scanGroup = null;
        }

        private static void OnSettingChanged(object sender, EventArgs args) => SetScale(HudScaleSettings.Scale.Value);

        // At 1 with nothing held (the default), returns before any read or write. The Scan group is the parent the Scan
        // prefab renderer instantiates under; the cursor is resolved by its renderer as each instance attaches.
        private static void Drive()
        {
            if (Idle)
                return;

            HUDManager hud = HUDManager.Instance;
            GameObject container = hud != null ? hud.HUDContainer : null;
            GameplayHudHost host = GameplayHudHost.Instance;
            if (!ReferenceEquals(host, _scanHost) || (host != null && ReferenceEquals(_scanGroup, null)))
            {
                _scanHost = host;
                _scanGroup = host != null ? GameplayHudHost.PrefabParent(HudSurface.Scan) : null;
            }
            RectTransform cursor = HairlineControlTipsRenderer.PromptCursor;
            Frame(container != null ? container.transform : null, host != null ? host.PrefabLayer : null,
                _scanGroup != null ? _scanGroup : null, cursor != null ? cursor : null);
        }
    }
}
