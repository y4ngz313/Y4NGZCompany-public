using UnityEngine.UI;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// Who draws the end-of-round report's two wipe stamps, NO SURVIVORS and ALL SCRAP LOST. Vanilla prints both on one
    /// picture, the all-dead Image <c>HUDManager.FillEndGameStats</c> enables on a full wipe. Client-local presentation:
    /// nothing here replicates.
    ///
    /// <para><b>Rule.</b> The theme is the active package's, Vanilla without one (Y4NGZUI absent included). NO SURVIVORS
    /// shows under Vanilla only, on vanilla's picture. ALL SCRAP LOST shows unless a loaded package reports the scrap loss
    /// itself (<see cref="ScrapLostOwned"/>) or the theme is Immersive. A theme card drawing the report carries it as its
    /// Scrap line. With no card on the report, vanilla's picture carries it instead: the report surface is stock's (as
    /// under Vanilla), or this fill's rows hand the report back to stock
    /// (<see cref="HudRoundEndVanillaSource.HandsToStock"/>, the rule every report owner reads). Never both.</para>
    ///
    /// <para><b>Vanilla picture.</b> On a wipe fill the picture stays as authored while it carries both stamps, is cut to
    /// its top (NO SURVIVORS) or its bottom (ALL SCRAP LOST) while it carries one, and to nothing while it carries none.
    /// Only the Image's <c>type</c>, <c>fillMethod</c>, <c>fillOrigin</c> and <c>fillAmount</c> are written. Their stock
    /// values are recorded from the untouched Image before the first cut and written back on a non-wipe fill, at the
    /// round boundary (<see cref="EndRound"/>) and as soon as a theme, package or report-ownership change makes the
    /// picture carry both stamps; any other such change during a wipe report cuts the picture to the new rule. The held
    /// Image is written only while it is the current HUD's: one destroyed, replaced (a new HUD) or whose HUD is gone is
    /// let go without a write. Main-thread API like <see cref="HudThemePackages"/>.</para>
    /// </summary>
    public static class HudRoundEndStamps
    {
        // NO SURVIVORS fills the top 0.61 of the sprite's height and ALL SCRAP LOST starts at 0.75.
        private const float NoSurvivorsFill = 0.68f;
        // Keeps the bottom 0.32, below NO SURVIVORS' end at 0.61 from the top.
        private const float ScrapLostFill = 0.32f;
        private const int FromTop = (int)Image.OriginVertical.Top;
        private const int FromBottom = (int)Image.OriginVertical.Bottom;

        // The picture of the wipe report on screen; null outside one.
        private static Image _overlay;
        // The filled stock rows of _overlay's report, counted at its fill.
        private static int _rows;
        // Whether _overlay is cut and the stock below is its own.
        private static bool _cut;
        private static Image.Type _stockType;
        private static Image.FillMethod _stockMethod;
        private static int _stockOrigin;
        private static float _stockAmount;

        /// <summary>
        /// True while a loaded package reports the round's scrap loss itself; then neither vanilla's ALL SCRAP LOST stamp
        /// nor a theme's Scrap line shows. Set once as that package loads; kept for the process.
        /// </summary>
        public static bool ScrapLostOwned { get; set; }

        /// <summary>The theme of the package drawing now; Vanilla without one.</summary>
        internal static HudTheme Theme => HudThemePackages.Active?.Theme ?? HudTheme.Vanilla;

        /// <summary>Whether NO SURVIVORS shows under <paramref name="theme"/>: under Vanilla only.</summary>
        internal static bool NoSurvivors(HudTheme theme) => theme == HudTheme.Vanilla;

        /// <summary>
        /// Whether ALL SCRAP LOST shows under <paramref name="theme"/>: unless <see cref="ScrapLostOwned"/> or the theme
        /// is Immersive.
        /// </summary>
        internal static bool ScrapLost(HudTheme theme) => !ScrapLostOwned && theme != HudTheme.Immersive;

        /// <summary>Listens for theme, package and report-ownership changes; another call keeps one subscription each.</summary>
        internal static void Subscribe()
        {
            HudThemePackages.Changed -= Reapply;
            HudThemePackages.Changed += Reapply;
            HudSurfaceOwnership.OwnershipChanged -= Reapply;
            HudSurfaceOwnership.OwnershipChanged += Reapply;
        }

        /// <summary>
        /// <c>HUDManager.FillEndGameStats</c> returned, whether or not vanilla's body ran. On a wipe (the picture
        /// enabled) the picture takes the rule over this fill's rows; otherwise a cut picture gets its stock back. A held
        /// Image other than <paramref name="hud"/>'s, or a fill with no picture, lets the held one go without a write.
        /// </summary>
        internal static void OnReportFilled(HUDManager hud)
        {
            Image overlay = Overlay(hud);
            if (overlay == null || !ReferenceEquals(overlay, _overlay))
                Forget();
            if (overlay == null)
                return;

            if (!overlay.enabled)
            {
                Restore(overlay);
                Forget();
                return;
            }
            _overlay = overlay;
            _rows = HudRoundEndVanillaSource.FilledRows(hud);
            Apply(overlay);
        }

        /// <summary>The round boundary: a cut picture still the current HUD's gets its stock back; nothing stays held.</summary>
        internal static void EndRound()
        {
            Image overlay = Held();
            if ((object)overlay != null)
                Restore(overlay);
            Forget();
        }

        // A theme, package or report-ownership change (switch, Register, Unregister, coverage) during a wipe report.
        private static void Reapply()
        {
            Image overlay = Held();
            if ((object)overlay != null)
                Apply(overlay);
        }

        // The held picture while it is alive and still the current HUD's; otherwise lets it go without a write.
        private static Image Held()
        {
            Image overlay = _overlay;
            if ((object)overlay == null)
                return null;
            if (overlay == null || !ReferenceEquals(overlay, Overlay(HUDManager.Instance)))
            {
                Forget();
                return null;
            }
            return overlay;
        }

        // The HUD's all-dead picture; null without the HUD, its stats or the picture.
        private static Image Overlay(HUDManager hud)
        {
            if (hud == null)
                return null;
            EndOfGameStatUIElements stats = hud.statsUIElements;
            return stats != null ? stats.allPlayersDeadOverlay : null;
        }

        // NO SURVIVORS under Vanilla; ALL SCRAP LOST while the rule shows it and no card draws the report.
        private static void Apply(Image overlay)
        {
            HudTheme theme = Theme;
            bool survivors = NoSurvivors(theme);
            bool scrap = ScrapLost(theme)
                && (HudSurfaceOwnership.OwnerOf(HudSurface.RoundReport).Kind == HudSurfaceOwnerKind.Stock
                    || HudRoundEndVanillaSource.HandsToStock(_rows));
            if (survivors && scrap)
                Restore(overlay);
            else if (survivors)
                Cut(overlay, FromTop, NoSurvivorsFill);
            else if (scrap)
                Cut(overlay, FromBottom, ScrapLostFill);
            else
                Cut(overlay, FromTop, 0f);
        }

        // Records the stock from the untouched picture, then shows amount of the sprite's height from origin.
        private static void Cut(Image overlay, int origin, float amount)
        {
            if (!_cut)
            {
                _stockType = overlay.type;
                _stockMethod = overlay.fillMethod;
                _stockOrigin = overlay.fillOrigin;
                _stockAmount = overlay.fillAmount;
                _cut = true;
            }
            Write(overlay, Image.Type.Filled, Image.FillMethod.Vertical, origin, amount);
        }

        private static void Restore(Image overlay)
        {
            if (!_cut)
                return;
            _cut = false;
            Write(overlay, _stockType, _stockMethod, _stockOrigin, _stockAmount);
        }

        private static void Forget()
        {
            _overlay = null;
            _rows = 0;
            _cut = false;
        }

        private static void Write(Image overlay, Image.Type type, Image.FillMethod method, int origin, float amount)
        {
            overlay.type = type;
            // The method before the origin: Unity's fillMethod setter puts fillOrigin back to 0 when the method changes.
            overlay.fillMethod = method;
            overlay.fillOrigin = origin;
            overlay.fillAmount = amount;
        }
    }
}
