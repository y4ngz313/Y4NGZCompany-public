using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    internal sealed partial class HairlineThemePackage
    {
        /// <summary>
        /// Hairline renderers for the event surfaces (scan, notifications, the scrap drop-off and the rows that replace
        /// its stock display, desk sale, the landing intro card, the loading cover, the death screen).
        /// </summary>
        partial void RegisterEventRenderers(Dictionary<HudSurface, Func<HudSurfaceRenderer>> map)
        {
            map.Add(HudSurface.ScrapCollected, () => new HairlineDropOffRenderer());
            map.Add(HudSurface.DeskSale, () => new HudDeskSalePrefabRenderer(
                _assets.PrefabSource(HudTheme.Hairline, HudPrefabContract.DeskSale),
                () => _assets.PrefabParent(HudSurface.DeskSale)));
            map.Add(HudSurface.PlanetCard, () => new HudPlanetCardPrefabRenderer(
                _assets.PrefabSource(HudTheme.Hairline, HudPrefabContract.PlanetCard),
                () => _assets.PrefabParent(HudSurface.PlanetCard)));
            map.Add(HudSurface.Loading, () => new HudLoadingPrefabRenderer(
                _assets.PrefabSource(HudTheme.Hairline, HudPrefabContract.Loading),
                () => _assets.PrefabParent(HudSurface.Loading)));
            map.Add(HudSurface.Notifications, () => new HudNotificationPrefabRenderer(_assets.PrefabSource(HudTheme.Hairline, HudPrefabContract.Notifications), () => _assets.PrefabParent(HudSurface.Notifications)));
            map.Add(HudSurface.Scan, () => new HudScanPrefabRenderer(
                _assets.PrefabSource(HudTheme.Hairline, HudPrefabContract.Scan),
                () => _assets.PrefabParent(HudSurface.Scan),
                HairlineScanLook.ClassColors,
                HairlineStyle.Ink));
            map.Add(HudSurface.PickupRows, () => new HudPickupRowsPrefabRenderer(
                _assets.PrefabSource(HudTheme.Hairline, HudPrefabContract.PickupRows),
                () => _assets.PrefabParent(HudSurface.PickupRows),
                HairlineStyle.HeadAlpha,
                HairlineStyle.InkDim.a));
            map.Add(HudSurface.DeathScreen, () => new HudDeathScreenPrefabRenderer(
                _assets.PrefabSource(HudTheme.Hairline, HudPrefabContract.DeathScreen),
                () => _assets.PrefabParent(HudSurface.DeathScreen),
                HairlineStyle.InkDim.a));
        }
    }
}
