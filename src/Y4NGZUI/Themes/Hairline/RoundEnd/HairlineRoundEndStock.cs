using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 G3b: the vanilla stock the Hairline RoundEnd card hides under its two card roots, as paths relative to the
    /// card root (<see cref="HudRoundEndStock"/>). A page group vanilla's Animator writes is never claimed (<c>Text</c>,
    /// <c>LevelUp</c>, <c>Penalty</c>, <c>AllDead</c>, <c>BGBoxes</c>, <c>Lines</c>), so the stock is the children under
    /// those groups, or the node's own Graphic. <c>ChallengeResults</c> (the challenge page) stays stock.
    ///
    /// <para><b>The report page</b> is every child of <c>Text</c>, declared through
    /// <see cref="HudRoundEndStock.ChildGroupsOf"/>: Core claims each child node itself when the card binds and again on
    /// every refresh (the stats fill), so a player-count mod's extra slots are covered, same-named ones too (MoreCompany's
    /// <c>PlayerSlot1(Clone)</c> clones), except <c>AllDead</c> (vanilla's all-dead picture, which Core's wipe stamp rule
    /// cuts or hides) and <c>Y4NGZ_</c> objects, which Core never takes for stock.</para>
    ///
    /// <para><b>LevelUpBox</b> keeps a drawn Graphic inside it: Y4NGZUpgrades and Contracted read the XP box as visible
    /// only while one is, so its own Image is hidden and Core plants its invisible probe there
    /// (<see cref="HudRoundEndStock.KeepDrawn"/>, which hides the node's Graphic as <see cref="HudRoundEndStock.Graphics"/>
    /// does).</para>
    /// </summary>
    internal static class HairlineRoundEndStock
    {
        /// <summary>The report page under <c>EndgameStats</c>: the CanvasGroup vanilla's report clip writes.</summary>
        internal const string ReportPage = "Text";

        private const string LevelUpName = "LevelUp";
        private const string PenaltyName = "Penalty";

        private const string LevelUpMeter = "LevelUpMeter";
        private const string LevelUpTotal = "Total";
        private const string LevelUpRank = "Header (1)";
        private const string LevelUpBox = "LevelUpBox";

        private static readonly string[] LevelUpPanels = { "Image", "Image (2)" };
        private static readonly string[] PenaltyParts = { "Image", "Header", "DividingLine", "PointTotalsContainer", "Image (1)" };

        private static readonly HudRoundEndStock FiredStock = new HudRoundEndStock(
            new[] { "MaskImage", "Stats" }, null, null);

        /// <summary>
        /// The stock under <c>EndgameStats</c> (<paramref name="cardRoot"/>) the report, XP and fines card hides; null
        /// without a live HUD or root.
        /// </summary>
        internal static HudRoundEndStock Endgame(Transform cardRoot)
        {
            HUDManager hud = HUDManager.Instance;
            if (hud == null || cardRoot == null)
                return null;

            var groups = new List<string>();

            string levelUp = PathUnder(RoundEndRoots.LevelUp(hud), cardRoot) ?? LevelUpName;
            for (int i = 0; i < LevelUpPanels.Length; i++)
                AddOnce(groups, levelUp + "/" + LevelUpPanels[i]);
            AddOnce(groups, PathUnder(hud.playerLevelMeter, cardRoot) ?? levelUp + "/" + LevelUpMeter);
            AddOnce(groups, PathUnder(hud.playerLevelXPCounter, cardRoot) ?? levelUp + "/" + LevelUpTotal);
            AddOnce(groups, PathUnder(hud.playerLevelText, cardRoot) ?? levelUp + "/" + LevelUpRank);

            string penalty = PathUnder(RoundEndRoots.Penalty(hud), cardRoot) ?? PenaltyName;
            for (int i = 0; i < PenaltyParts.Length; i++)
                AddOnce(groups, penalty + "/" + PenaltyParts[i]);

            return new HudRoundEndStock(
                groups,
                new[] { "BGBoxes", "Lines" },
                new[] { levelUp + "/" + LevelUpBox },
                new[] { ReportPage });
        }

        /// <summary>The stock under <c>GameOverScreen</c> the fired card hides: the headline mask and the stats; the darkening stays.</summary>
        internal static HudRoundEndStock GameOver(Transform cardRoot) => FiredStock;

        private static void AddOnce(List<string> paths, string path)
        {
            if (!paths.Contains(path))
                paths.Add(path);
        }

        private static string PathUnder(Component node, Transform root) =>
            node != null ? PathUnder(node.transform, root) : null;

        // node's path relative to root ("LevelUp/Total"); null when node is null, root itself or not under it.
        internal static string PathUnder(Transform node, Transform root)
        {
            if (node == null || root == null || node == root)
                return null;
            var names = new List<string>();
            for (Transform cursor = node; cursor != null; cursor = cursor.parent)
            {
                if (cursor == root)
                {
                    names.Reverse();
                    return string.Join("/", names);
                }
                names.Add(cursor.name);
            }
            return null;
        }
    }
}
