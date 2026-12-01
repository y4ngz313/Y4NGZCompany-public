using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    // #1523 H4: Contracted's contract card and escalation belt. #1523 S10: the card is the bundle's ContractCard
    // prefab, which the belt docks under.
    internal sealed partial class HairlineThemePackage
    {
        partial void RegisterContractRenderers(Dictionary<HudSurface, Func<HudSurfaceRenderer>> map)
        {
            map.Add(HudSurface.ContractCard, () => new HairlineContractCardRenderer(
                _assets.PrefabSource(HudTheme.Hairline, HudPrefabContract.ContractCard)));
            map.Add(HudSurface.EscalationBelt, () => new HairlineEscalationBeltRenderer());
        }
    }
}
