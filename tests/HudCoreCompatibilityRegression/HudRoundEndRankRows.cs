using System;
using System.Reflection;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

// #1523 G3i: the round-end XP entry's rank detail. Vanilla's capture (HudRoundEndVanillaRankCapture) runs over a stub
// HUDManager carrying vanilla's five ranks as level3 serializes them; the shared store (HudRoundEndRank) settles a
// provider's entry over vanilla's; the vanilla source copies the store on ReadReport and every Poll. Every row starts
// from an empty store. Every message starts with its row id (G3i-RKn:) so a failure names its row.
internal static class HudRoundEndRankRows
{
    private static readonly Entry None = new Entry(0, -1, null, -1, false);

    internal static void Run(Action<bool, string> check)
    {
        try
        {
            PromotionKeepsTheOldTierUntilTheTextFlips(check);
            GainWithinTheRankIsNoPromotion(check);
            LastRankHasNoNextRank(check);
            DemotionKeepsTheOldTierUntilTheTextFlips(check);
            MissingRankTableKeepsOnlyTheGain(check);
            ZeroGainReadsTheCurrentRank(check);
            PublishedEntryOutranksVanillasUntilCleared(check);
            SourceCopiesTheEntryOnReadAndPoll(check);
            PublishBeforeTheFillSurvivesItUntilTheRoundBoundary(check);
            PublishedLevelReachesTheStateUntilCleared(check);
        }
        finally
        {
            HudRoundEndRank.ResetEntry();
            HUDManager.Instance = null;
        }
    }

    private static void PromotionKeepsTheOldTierUntilTheTextFlips(Action<bool, string> check)
    {
        HudRoundEndRank.ResetEntry();
        HudRoundEndVanillaRankCapture.Capture(Hud(xp: 20, level: 0), 10);
        check(Read("Intern") == new Entry(10, 0, "Employee", 45, true),
            "G3i-RK1: 20 XP at Intern plus 10 must record +10, a promotion, Employee next with 45 XP left, and tier 0 while the rank text still reads Intern.");
        check(Read("Part-timer") == new Entry(10, 1, "Employee", 45, true),
            "G3i-RK1: once vanilla's rank text flips to Part-timer the tier must read 1.");
    }

    private static void GainWithinTheRankIsNoPromotion(Action<bool, string> check)
    {
        HudRoundEndRank.ResetEntry();
        HudRoundEndVanillaRankCapture.Capture(Hud(xp: 30, level: 1), 10);
        check(Read("Part-timer") == new Entry(10, 1, "Employee", 35, false),
            "G3i-RK2: 30 XP at Part-timer plus 10 must stay tier 1, not promoted, with Employee next and 35 XP left.");
    }

    private static void LastRankHasNoNextRank(Action<bool, string> check)
    {
        HudRoundEndRank.ResetEntry();
        HudRoundEndVanillaRankCapture.Capture(Hud(xp: 600, level: 4), 25);
        check(Read("Boss") == new Entry(25, 4, null, -1, false),
            "G3i-RK3: a gain at the last rank (Boss) must record no next rank, -1 XP left, tier 4 and no promotion.");
    }

    private static void DemotionKeepsTheOldTierUntilTheTextFlips(Action<bool, string> check)
    {
        HudRoundEndRank.ResetEntry();
        HudRoundEndVanillaRankCapture.Capture(Hud(xp: 26, level: 1), -8);
        check(Read("Part-timer") == new Entry(-8, 1, "Part-timer", 7, false),
            "G3i-RK4: 26 XP at Part-timer less 8 must keep the signed -8, no promotion, Part-timer next with 7 XP left, and tier 1 while the text still reads Part-timer.");
        check(Read("Intern") == new Entry(-8, 0, "Part-timer", 7, false),
            "G3i-RK4: once vanilla's rank text drops to Intern the tier must read 0.");
    }

    private static void MissingRankTableKeepsOnlyTheGain(Action<bool, string> check)
    {
        HudRoundEndRank.ResetEntry();
        HUDManager hud = Hud(xp: 20, level: 0);
        hud.playerLevels = null;
        HudRoundEndVanillaRankCapture.Capture(hud, 7);
        check(Read("Intern") == new Entry(7, -1, null, -1, false),
            "G3i-RK5: with no rank table the entry must keep the gain alone: tier -1, no next rank, -1 XP left, no promotion.");

        hud.playerLevels = new PlayerLevel[0];
        HudRoundEndVanillaRankCapture.Capture(hud, -3);
        check(Read("Intern") == new Entry(-3, -1, null, -1, false),
            "G3i-RK5: an empty rank table must read like a missing one, keeping the signed gain.");

        HudRoundEndRank.ResetEntry();
        HudRoundEndVanillaRankCapture.Capture(null, 5);
        check(Read("Intern") == None, "G3i-RK5: a null HUD must record nothing.");

        hud.playerLevels = new[] { Rank("Intern", 0, 25), Rank("Part-timer", 25, 75), null };
        HudRoundEndVanillaRankCapture.Capture(hud, 10);
        check(Read("Part-timer") == new Entry(10, 1, null, -1, true),
            "G3i-RK5: a null rank entry where the next rank would be must read as no next rank.");
    }

    private static void ZeroGainReadsTheCurrentRank(Action<bool, string> check)
    {
        HudRoundEndRank.ResetEntry();
        HudRoundEndVanillaRankCapture.Capture(Hud(xp: 30, level: 1), 0);
        check(Read("Part-timer") == new Entry(0, 1, "Employee", 45, false),
            "G3i-RK6: vanilla's no-XP entry at 30 XP Part-timer must read gain 0, no promotion, Employee next with 45 XP left.");

        // Leader's band (175-500) overlaps Employee's (75-225): vanilla's no-XP path keeps the rank it stands on.
        HudRoundEndRank.ResetEntry();
        HudRoundEndVanillaRankCapture.Capture(Hud(xp: 180, level: 3), 0);
        check(Read("Leader") == new Entry(0, 3, "Boss", 320, false),
            "G3i-RK6: vanilla's no-XP entry at 180 XP Leader must stay tier 3, not promoted, with Boss next and 320 XP left, though 180 also lies in Employee's band.");
    }

    private static void PublishedEntryOutranksVanillasUntilCleared(Action<bool, string> check)
    {
        HudRoundEndRank.ResetEntry();
        HudRoundEndRank.SetVanilla(10, 0, "Intern", 1, "Employee", 45, true);
        HudRoundEndRank.Publish(139, 3, "Boss", 210, true);
        check(Read("Intern") == new Entry(139, 3, "Boss", 210, true) && Read("Part-timer") == new Entry(139, 3, "Boss", 210, true),
            "G3i-RK7: a published entry must replace vanilla's, its tier the published one whatever the rank text reads.");

        HudRoundEndRank.Clear();
        check(Read("Intern") == new Entry(10, 0, "Employee", 45, true),
            "G3i-RK7: Clear must drop only the provider's entry, so vanilla's shows again.");

        HudRoundEndRank.Publish(5, -3, "   ", -9, false);
        check(Read("Intern") == new Entry(5, -1, null, -1, false),
            "G3i-RK7: Publish must read a blank next rank as none and a negative tier or XP left as -1.");

        HudRoundEndRank.ResetEntry();
        check(Read("Intern") == None, "G3i-RK7: ResetEntry must empty both slots: 0, -1, null, -1, false.");
    }

    private static void SourceCopiesTheEntryOnReadAndPoll(Action<bool, string> check)
    {
        HudRoundEndRank.ResetEntry();
        HUDManager hud = Hud(xp: 20, level: 0, label: "Intern");
        HUDManager.Instance = hud;
        var source = new HudRoundEndVanillaSource();
        HudRoundEndState state = source.Current;
        check(Of(state) == None, "G3i-RK8: a new source must start with the defaults: 0, -1, null, -1, false.");

        HudRoundEndVanillaRankCapture.Capture(hud, 10);
        source.ReadReport(hud);
        check(Of(state) == new Entry(10, 0, "Employee", 45, true),
            "G3i-RK8: ReadReport must copy the entry's gain, tier, next rank, XP left and promotion into Current.");

        // The next round: the XP page arms before vanilla's level-up records the entry.
        HudRoundEndRank.ResetEntry();
        source.ReadReport(hud);
        int changes = 0;
        source.Changed += () => changes++;
        HudRoundEndVanillaRankCapture.Capture(hud, 10);
        source.Poll();
        bool reached = changes == 1 && Of(state) == new Entry(10, 0, "Employee", 45, true);
        source.Poll();
        check(reached && changes == 1,
            "G3i-RK8: a capture after ReadReport must reach Current on the next Poll with one Changed, and a Poll with nothing new must raise none.");

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
            source.Poll();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        check(allocated == 0 && changes == 1, "G3i-RK8: an unchanged Poll must allocate nothing; allocated " + allocated + " bytes.");

        hud.playerLevelText.text = "Part-timer";
        source.Poll();
        check(changes == 2 && Of(state) == new Entry(10, 1, "Employee", 45, true),
            "G3i-RK8: when vanilla's rank text flips, the next Poll must move the tier with it and raise Changed once.");

        source.ClearReportOverride();
        check(Of(state) == new Entry(10, 1, "Employee", 45, true), "G3i-RK8: ClearReportOverride must leave the rank detail.");
        source.Clear();
        check(Of(state) == None, "G3i-RK8: Clear must reset the rank detail to 0, -1, null, -1, false.");
        HUDManager.Instance = null;
    }

    // Contracted's Fill (ContractRoundEndThemeBinding.OnFillEndGameStats) calls ClearReportOverride, then ReadReport.
    private static void PublishBeforeTheFillSurvivesItUntilTheRoundBoundary(Action<bool, string> check)
    {
        HudRoundEndRank.ResetEntry();
        HUDManager hud = Hud(xp: 20, level: 0, label: "Intern");
        HUDManager.Instance = hud;
        var source = new HudRoundEndVanillaSource();
        HudRoundEndState state = source.Current;
        HudRoundEndRank.Publish(139, 2, "Leader", 61, true);
        source.ClearReportOverride();
        source.ReadReport(hud);
        check(Of(state) == new Entry(139, 2, "Leader", 61, true),
            "G3i-RK9: an entry published before the report fill must survive ClearReportOverride then ReadReport.");

        int changes = 0;
        source.Changed += () => changes++;
        HudRoundEndRank.ResetEntry();
        source.Poll();
        check(changes == 1 && Of(state) == None,
            "G3i-RK9: after ResetEntry (the ship leaving) the next Poll must drop the published entry to the defaults and raise Changed.");
        HUDManager.Instance = null;
    }

    // The provider's level (PublishLevel, Y4NGZUpgrades' bar): normalised as it is stated, copied into Current by ReadReport
    // and Poll with one Changed per change, dropped by Clear and ResetEntry; the entry points a shipped provider binds by
    // name stay as they were.
    private static void PublishedLevelReachesTheStateUntilCleared(Action<bool, string> check)
    {
        HudRoundEndRank.ResetEntry();
        bool empty = Level() == (-1, -1, 0);
        HudRoundEndRank.PublishLevel(3, 66, 150);
        bool kept = Level() == (3, 66, 150);
        HudRoundEndRank.PublishLevel(3, 350, 150);
        bool full = Level() == (3, 150, 150);
        HudRoundEndRank.PublishLevel(0, -5, -1);
        bool unknown = Level() == (-1, -1, 0);
        HudRoundEndRank.PublishLevel(6, 900, 0);
        bool last = Level() == (6, 900, 0);
        check(empty && kept && full && unknown && last,
            "G3i-RK10: PublishLevel must keep a level, read XP above a known span as the span, a level under 1 and negative XP as -1, and a span under 1 as 0.");

        HudRoundEndRank.ResetEntry();
        HUDManager hud = Hud(xp: 20, level: 0, label: "Intern");
        HUDManager.Instance = hud;
        var source = new HudRoundEndVanillaSource();
        HudRoundEndState state = source.Current;
        bool none = LevelOf(state) == (-1, -1, 0);
        HudRoundEndRank.PublishLevel(2, 66, 150);
        source.ReadReport(hud);
        bool read = LevelOf(state) == (2, 66, 150);
        int changes = 0;
        source.Changed += () => changes++;
        HudRoundEndRank.PublishLevel(2, 67, 150);
        source.Poll();
        source.Poll();
        bool polled = changes == 1 && LevelOf(state) == (2, 67, 150);
        HudRoundEndRank.Clear();
        source.Poll();
        bool cleared = changes == 2 && LevelOf(state) == (-1, -1, 0);
        HudRoundEndRank.PublishLevel(4, 10, 200);
        HudRoundEndRank.ResetEntry();
        bool reset = Level() == (-1, -1, 0);
        check(none && read && polled && cleared && reset,
            "G3i-RK10: ReadReport and Poll must copy the level into Current with one Changed per change, and Clear and ResetEntry must drop it.");
        HUDManager.Instance = null;

        Type rank = typeof(HudRoundEndRank);
        MethodInfo publish = rank.GetMethod("Publish", new[] { typeof(int), typeof(int), typeof(string), typeof(int), typeof(bool) });
        MethodInfo clear = rank.GetMethod("Clear", Type.EmptyTypes);
        MethodInfo level = rank.GetMethod("PublishLevel", new[] { typeof(int), typeof(int), typeof(int) });
        check(HudRoundEndRank.ProtocolVersion == 1 && publish != null && publish.IsStatic && clear != null && clear.IsStatic
            && level != null && Delegate.CreateDelegate(typeof(Action<int, int, int>), level, false) != null,
            "G3i-RK10: ProtocolVersion must stay 1, Publish(int, int, string, int, bool) and Clear() must bind by name, and PublishLevel must bind as an Action<int, int, int>.");
    }

    private static HUDManager Hud(int xp, int level, string label = null)
    {
        var hud = new HUDManager
        {
            playerLevels = new[]
            {
                Rank("Intern", 0, 25), Rank("Part-timer", 25, 75), Rank("Employee", 75, 225),
                Rank("Leader", 175, 500), Rank("Boss", 500, 1500)
            },
            localPlayerXP = xp,
            localPlayerLevel = level,
            playerLevelText = new GameObject("Rank").AddComponent<TextMeshProUGUI>()
        };
        hud.playerLevelText.text = label;
        return hud;
    }

    private static PlayerLevel Rank(string name, int min, int max) => new PlayerLevel { levelName = name, XPMin = min, XPMax = max };

    private static Entry Read(string label)
    {
        HudRoundEndRank.Read(label, out int gain, out int tier, out string next, out int remaining, out bool promoted);
        return new Entry(gain, tier, next, remaining, promoted);
    }

    private static (int, int, int) Level()
    {
        HudRoundEndRank.ReadLevel(out int level, out int levelXp, out int levelSpan);
        return (level, levelXp, levelSpan);
    }

    private static (int, int, int) LevelOf(HudRoundEndState state) => (state.RankLevel, state.RankLevelXp, state.RankLevelSpan);

    private static Entry Of(HudRoundEndState state) =>
        new Entry(state.RankGain, state.RankTier, state.RankNext, state.RankRemaining, state.RankPromoted);

    private readonly record struct Entry(int Gain, int Tier, string Next, int Remaining, bool Promoted);
}
