using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    // #1523 H5: Y4NGZUpgrades player menu, Command Net minimap, XP token strip and the
    // BetterArmory ammo row; #701 adds the perk status row beside the vitals. Upgrades binds these
    // slots by reflection (no Core compile reference).
    internal sealed partial class HairlineThemePackage
    {
        partial void RegisterUpgradesRenderers(Dictionary<HudSurface, Func<HudSurfaceRenderer>> map)
        {
            map.Add(HudSurface.TokenStrip, () => new HairlineTokenStripRenderer());
            map.Add(HudSurface.Minimap, () => new HairlineMinimapRenderer());
            map.Add(HudSurface.AmmoRow, () => new HairlineAmmoRowRenderer());
            map.Add(HudSurface.PlayerMenu, () => new HairlinePlayerMenuRenderer());
            map.Add(HudSurface.PerkStatus, () => new HairlinePerkStatusRenderer());
        }
    }
}
