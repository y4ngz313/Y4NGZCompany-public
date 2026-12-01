using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI.Themes.Hairline
{
    // What links only into the plugin: the constructor over the shipped theme bundle, the Chat prefab renderer and
    // the ControlTips dispatcher (the reticle's code chrome, the prompt's prefab), whose renderers need Unity and TMP.
    internal sealed partial class HairlineThemePackage
    {
        /// <summary>The package over the shipped theme bundle and the gameplay host's prefab layer.</summary>
        internal HairlineThemePackage()
            : this(ThemeBundlePrefabAssets.Instance)
        {
        }

        partial void RegisterChromeRenderers(Dictionary<HudSurface, Func<HudSurfaceRenderer>> map)
        {
            map.Add(HudSurface.Chat, () => new HudChatPrefabRenderer(
                _assets.PrefabSource(HudTheme.Hairline, HudPrefabContract.Chat),
                () => _assets.PrefabParent(HudSurface.Chat)));
            map.Add(HudSurface.ControlTips, () => new HairlineControlTipsRenderer(_assets));
        }
    }
}
