using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (H3): which vanilla round-end graphics belong to the active theme, so the color-preset
    /// polish leaves them to it. While RoundReport, XpRank or Fines has a renderer the whole report
    /// page (<c>EndgameStats</c>) is the theme's; while Quota has one, so are the banners
    /// (<c>ProfitQuotaMet</c>, except its <c>MetQuota</c> "QUOTA REACHED!" child, which stays vanilla)
    /// and the fired screen (<c>GameOverScreen</c>). Under Vanilla no surface has a renderer and
    /// nothing is protected, so the polish behaves exactly as before.
    /// </summary>
    internal static class RoundEndThemeCoverage
    {
        // The deepest themed graphic sits four levels under its page root
        // (ProfitQuotaMet/DaysLeft/MaskImage (1)/Image/MetQuotaText); the bound leaves headroom.
        private const int MaxDepth = 10;
        private const string MetQuotaName = "MetQuota";

        // Resolved once per HUD: the polish asks for every graphic of a HUD pass.
        private static HUDManager _hud;
        private static Transform _report;
        private static Transform _quota;
        private static Transform _metQuota;
        private static Transform _fired;

        /// <summary>
        /// True when <paramref name="target"/> is under a round-end page the active theme draws. Two
        /// array reads when no round-end surface has a renderer; otherwise a parent walk of at most
        /// <see cref="MaxDepth"/> steps that allocates nothing.
        /// </summary>
        internal static bool Protects(Transform target)
        {
            bool report = HudThemePackages.RendererFor(HudSurface.RoundReport) != null
                || HudThemePackages.RendererFor(HudSurface.XpRank) != null
                || HudThemePackages.RendererFor(HudSurface.Fines) != null;
            bool quota = HudThemePackages.RendererFor(HudSurface.Quota) != null;
            if ((!report && !quota) || (object)target == null)
                return false;

            HUDManager hud = HUDManager.Instance;
            if (hud == null)
                return false;
            if (!ReferenceEquals(hud, _hud))
                Resolve(hud);

            Transform reportRoot = report ? _report : null;
            Transform quotaRoot = quota ? _quota : null;
            Transform firedRoot = quota ? _fired : null;
            Transform child = null;
            Transform cursor = target;
            for (int depth = 0; (object)cursor != null && depth <= MaxDepth; depth++)
            {
                if ((object)reportRoot != null && ReferenceEquals(cursor, reportRoot))
                    return true;
                if ((object)firedRoot != null && ReferenceEquals(cursor, firedRoot))
                    return true;
                if ((object)quotaRoot != null && ReferenceEquals(cursor, quotaRoot))
                    return (object)child == null || !ReferenceEquals(child, _metQuota);
                child = cursor;
                cursor = cursor.parent;
            }
            return false;
        }

        private static void Resolve(HUDManager hud)
        {
            _hud = hud;
            _report = RoundEndRoots.Report(hud);
            _quota = RoundEndRoots.ProfitQuota(hud);
            _metQuota = _quota != null ? _quota.Find(MetQuotaName) : null;
            _fired = RoundEndRoots.GameOver(hud);
        }
    }
}
