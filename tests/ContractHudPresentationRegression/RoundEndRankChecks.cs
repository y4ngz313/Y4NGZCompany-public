using System;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Experience.UITheme;

// #1523 G3i: the round-end XP entry's rank detail through Contracted's real report fill
// (ContractRoundEndThemeBinding.OnFillEndGameStats, which clears the owner's layer and then reads the report): an entry
// a provider published before the fill reaches the binding's source, and the round boundary drops it on the next poll.
// Every message starts with its row id (G3i-Cn:) so a failure names its row.
internal static class RoundEndRankChecks
{
    internal static void Run(Action<bool, string> check)
    {
        try
        {
            PublishBeforeTheFillReachesTheSourceUntilTheRoundBoundary(check);
        }
        finally
        {
            Reset();
        }
    }

    // Ownership first: its reset drops the subscribers the package and theme resets would notify.
    private static void Reset()
    {
        HudSurfaceOwnership.ResetForTests();
        HudThemePackages.ResetForTests();
        UiThemeState.ResetForTests();
        HudRoundEndRank.ResetEntry();
        HUDManager.Instance = null;
        StartOfRound.Instance = null;
    }

    private static void PublishBeforeTheFillReachesTheSourceUntilTheRoundBoundary(Action<bool, string> check)
    {
        Reset();
        Transform root = new GameObject("EndgameStats").transform;
        TextMeshProUGUI rank = new GameObject("Rank").AddComponent<TextMeshProUGUI>();
        rank.text = "Employee";
        var hud = new HUDManager { endgameStatsAnimator = root.gameObject.AddComponent<Animator>(), playerLevelText = rank };
        HUDManager.Instance = hud;
        var binding = new ContractRoundEndThemeBinding(null);

        HudRoundEndRank.Publish(139, 2, "Leader", 61, true);
        binding.OnFillEndGameStats(root, null, true);
        var source = (IHudRoundEndSource)binding.Report.Source;
        HudRoundEndState state = source.Current;
        check(state.RankLabel == "Employee" && state.RankGain == 139 && state.RankTier == 2 && state.RankNext == "Leader"
                && state.RankRemaining == 61 && state.RankPromoted,
            "G3i-C1: an entry published before the report fill must reach the binding's source through the fill's ClearReportOverride and ReadReport.");

        int changes = 0;
        source.Changed += () => changes++;
        HudRoundEndRank.ResetEntry();
        source.Poll();
        check(changes == 1 && state.RankGain == 0 && state.RankTier == -1 && state.RankNext == null
                && state.RankRemaining == -1 && !state.RankPromoted,
            "G3i-C1: after ResetEntry (the ship leaving) the source's next Poll must drop the entry to 0, -1, null, -1, false and raise Changed.");
        binding.Unbind();
    }
}
