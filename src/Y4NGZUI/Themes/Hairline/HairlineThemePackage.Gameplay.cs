using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    internal sealed partial class HairlineThemePackage
    {
        // #1523 (S3): Vitals, Hotbar and Clock are the bundle's Unity-authored prefabs, each under its own
        // sub-layer of the gameplay host's 16:9 prefab layer. The Vitals prefab carries the TAB utility box
        // and the Clock prefab the compass tape, so those two surfaces only hide their stock view, and only while
        // their carrier draws: a Vitals prefab yielded to a third-party HUD, or a clock disengaged or yielded, hands
        // the utility slot or the compass back as stock.
        partial void RegisterGameplayRenderers(Dictionary<HudSurface, Func<HudSurfaceRenderer>> map)
        {
            map.Add(HudSurface.Vitals, () => new HudVitalsPrefabRenderer(
                _assets.PrefabSource(HudTheme.Hairline, HudPrefabContract.Vitals),
                () => _assets.PrefabParent(HudSurface.Vitals)));
            map.Add(HudSurface.Hotbar, () => new HudHotbarPrefabRenderer(
                _assets.PrefabSource(HudTheme.Hairline, HudPrefabContract.Hotbar),
                () => _assets.PrefabParent(HudSurface.Hotbar)));
            map.Add(HudSurface.UtilitySlot, () => new HudHideOnlyRenderer(() => Draws(HudSurface.Vitals)));
            map.Add(HudSurface.Clock, () => new HudClockPrefabRenderer(
                _assets.PrefabSource(HudTheme.Hairline, HudPrefabContract.Clock),
                () => _assets.PrefabParent(HudSurface.Clock)));
            map.Add(HudSurface.Compass, () => new HudHideOnlyRenderer(() => Draws(HudSurface.Clock)));
        }

        // True while this package's prefab renderer for carrier holds a live instance. The cache hands every slot the
        // same renderer, so this is the instance the carrier's consumer attached.
        private bool Draws(HudSurface carrier) => _renderers.Get(carrier) is HudPrefabRenderer prefab && prefab.HasLiveAttachment;
    }
}
