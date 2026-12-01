using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 (H3, G3b, G3d): Hairline's <see cref="HudSurface.Quota"/> renderer. The fired screen keeps its
    /// RoundEnd card under the stock root; ProfitQuotaMet's days-left and new-quota banners use the independently
    /// parented QuotaBanners prefab, populated from the live vanilla texts by <see cref="HairlineQuotaPresenter"/>.
    /// </summary>
    internal sealed class HairlineQuotaRenderer : HudSurfaceRenderer
    {
        private readonly HudRoundEndPrefabRenderer _fired;
        private readonly HudQuotaBannersPrefabRenderer _banners;
        private readonly Func<Transform> _parent;

        internal HairlineQuotaRenderer(IHudPrefabSource roundEnd, IHudPrefabSource quotaBanners, Func<Transform> parent)
        {
            _fired = new HudRoundEndPrefabRenderer(roundEnd, HudRoundEndPanel.Fired, root => root, null,
                HairlineRoundEndStock.GameOver, mountBesideCardRoot: false);
            _parent = parent;
            _banners = new HudQuotaBannersPrefabRenderer(quotaBanners, parent);
        }

        public override HudSurfaceAttachment Attach(Transform root)
        {
            HUDManager hud = HUDManager.Instance;
            bool fired = root != null && hud != null && hud.playersFiredAnimator != null
                && hud.playersFiredAnimator.transform == root;
            if (fired)
                return _fired.Attach(root);

            return HairlineQuotaPresenter.Attach(root, hud, _banners, _parent?.Invoke());
        }
    }
}
