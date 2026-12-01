using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    internal sealed partial class HairlineThemePackage
    {
        // #1523 G3b: the round-end pages are panels of the bundle's RoundEnd prefab, drawn by Core's
        // HudRoundEndPrefabRenderer. The report, XP and fines pages share one card beside EndgameStats, each panel
        // showing while its vanilla page does; Quota renders two views, told apart by the root: the fired screen its
        // own card under GameOverScreen, the days-left/new-quota banners the QuotaBanners prefab (#1523 G3d).
        partial void RegisterRoundEndRenderers(Dictionary<HudSurface, Func<HudSurfaceRenderer>> map)
        {
            var states = new RoundEndStateSprites();
            map.Add(HudSurface.RoundReport, () => new HudRoundEndPrefabRenderer(
                _assets.PrefabSource(HudTheme.Hairline, HudPrefabContract.RoundEnd), HudRoundEndPanel.Report,
                EndgameCardRoot, ReportPage, HairlineRoundEndStock.Endgame, mountBesideCardRoot: true, states.Of));
            // #1523 G3i: the XP panel's rank text takes its tier's color.
            map.Add(HudSurface.XpRank, () => new HudRoundEndPrefabRenderer(
                _assets.PrefabSource(HudTheme.Hairline, HudPrefabContract.RoundEnd), HudRoundEndPanel.XpRank,
                EndgameCardRoot, null, HairlineRoundEndStock.Endgame, mountBesideCardRoot: true)
            {
                RankTierColor = HairlineRankTierColors.Of
            });
            map.Add(HudSurface.Fines, () => new HudRoundEndPrefabRenderer(
                _assets.PrefabSource(HudTheme.Hairline, HudPrefabContract.RoundEnd), HudRoundEndPanel.Fines,
                EndgameCardRoot, null, HairlineRoundEndStock.Endgame, mountBesideCardRoot: true));
            map.Add(HudSurface.Quota, () => new HairlineQuotaRenderer(
                _assets.PrefabSource(HudTheme.Hairline, HudPrefabContract.RoundEnd),
                _assets.PrefabSource(HudTheme.Hairline, HudPrefabContract.QuotaBanners),
                () => _assets.PrefabParent(HudSurface.Quota)));
        }

        // The shared card's root, EndgameStats, for a page at or under it; null (vanilla) for any other root.
        private static Transform EndgameCardRoot(Transform root)
        {
            HUDManager hud = HUDManager.Instance;
            Transform card = hud != null && hud.endgameStatsAnimator != null ? hud.endgameStatsAnimator.transform : null;
            return card != null && root != null && root.IsChildOf(card) ? card : null;
        }

        // The report's own page, EndgameStats/Text, whose group vanilla's report clip fades in and out.
        private static Transform ReportPage(Transform root)
        {
            Transform card = EndgameCardRoot(root);
            return card != null ? card.Find(HairlineRoundEndStock.ReportPage) : null;
        }

        /// <summary>
        /// The report rows' state icons from the theme bundle (alive <c>card-done</c>, dead <c>card-failed</c>, missing
        /// <c>card-warning</c>), each looked up once; null keeps vanilla's icon for a sprite the bundle lacks.
        /// </summary>
        private sealed class RoundEndStateSprites
        {
            private static readonly string[] States =
            {
                HudRoundEndState.StateAlive, HudRoundEndState.StateDead, HudRoundEndState.StateMissing,
            };

            private static readonly string[] SpriteNames = { "card-done", "card-failed", "card-warning" };

            private readonly Sprite[] _sprites = new Sprite[SpriteNames.Length];
            private readonly bool[] _looked = new bool[SpriteNames.Length];

            internal Sprite Of(string state)
            {
                int index = Array.IndexOf(States, state);
                if (index < 0)
                    return null;
                // Looked up again only when a found sprite went down with an unloaded bundle.
                Sprite sprite = _sprites[index];
                if (!_looked[index] || ((object)sprite != null && sprite == null))
                {
                    sprite = HairlineStyle.Sprite(SpriteNames[index]);
                    _sprites[index] = sprite;
                    _looked[index] = true;
                }
                return sprite;
            }
        }
    }
}
