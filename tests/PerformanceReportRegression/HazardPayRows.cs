using Y4NGZCompany.Contracts._Shared;
using static Checks;

namespace PerformanceReportRegression
{
    internal static class HazardPayRows
    {
        internal static void Run()
        {
            PaysOnlyWhenAllThreeHold();
            MatchesTheWeatherNameLikeTheBanList();
            ClampsAndRejectsNonPositivePercents();
            SkipsMalformedEntries();
            AcceptsBothSeparatorsAndAnyCase();
        }

        private static void PaysOnlyWhenAllThreeHold()
        {
            for (int bits = 0; bits < 8; bits++)
            {
                bool hasContract = (bits & 1) != 0;
                bool completed = (bits & 2) != 0;
                bool mathOn = (bits & 4) != 0;
                bool expected = hasContract && completed && mathOn;
                Check(HazardPayRule.Pays(hasContract, completed, mathOn) == expected,
                    $"[1955-S8-H-01] Pays({hasContract}, {completed}, {mathOn}) is {expected}: a failed contract, a round without a contract and a QuotaOverhaul-owned quota never pay");
            }
        }

        private static void MatchesTheWeatherNameLikeTheBanList()
        {
            Check(HazardPayRule.TryGetPercent("Eclipse=10", "Eclipsed", out int percent, out string name) && percent == 10 && name == "Eclipse",
                "[1955-S8-H-02] Eclipse=10 pays 10 on the Eclipsed weather and reports the configured name");
            Check(HazardPayRule.TryGetPercent("Eclipse=10", "Eclipse", out percent, out name) && percent == 10,
                "[1955-S8-H-03] Eclipse=10 pays 10 on a weather named Eclipse");
            Check(HazardPayRule.TryGetPercent("Stormy=20", "stormy", out percent, out name) && percent == 20 && name == "Stormy",
                "[1955-S8-H-04] Stormy=20 pays 20 on stormy regardless of case");
            Check(HazardPayRule.TryGetPercent("Flooded=15", "Rainy", out percent, out name) == false && percent == 0 && name == string.Empty,
                "[1955-S8-H-05] A weather no entry names pays nothing and leaves the outputs empty");
            Check(HazardPayRule.TryGetPercent("Eclipse=10", null, out percent, out _) == false && percent == 0,
                "[1955-S8-H-06] A missing weather never pays");
            Check(HazardPayRule.TryGetPercent("Eclipse=10", string.Empty, out percent, out _) == false && percent == 0,
                "[1955-S8-H-07] An empty weather never pays");
            Check(HazardPayRule.TryGetPercent(null, "Eclipsed", out percent, out _) == false && percent == 0,
                "[1955-S8-H-08] A null config never pays");
            Check(HazardPayRule.TryGetPercent(string.Empty, "Eclipsed", out percent, out _) == false && percent == 0,
                "[1955-S8-H-09] An empty config never pays");
        }

        private static void ClampsAndRejectsNonPositivePercents()
        {
            Check(HazardPayRule.TryGetPercent("Eclipse=150", "Eclipsed", out int percent, out _) && percent == 100,
                "[1955-S8-H-10] 150 clamps to 100");
            Check(HazardPayRule.TryGetPercent("Eclipse=0", "Eclipsed", out percent, out _) == false && percent == 0,
                "[1955-S8-H-11] Eclipse=0 pays nothing");
            Check(HazardPayRule.TryGetPercent("Eclipse=-5", "Eclipsed", out percent, out _) == false && percent == 0,
                "[1955-S8-H-12] A negative percent clamps to 0 and pays nothing");
        }

        private static void SkipsMalformedEntries()
        {
            Check(HazardPayRule.TryGetPercent("Eclipse=x;Stormy=5", "Stormy", out int percent, out string name) && percent == 5 && name == "Stormy",
                "[1955-S8-H-13] A malformed entry is skipped and a later valid entry still pays");
            Check(HazardPayRule.TryGetPercent("Eclipse=x", "Eclipsed", out percent, out _) == false && percent == 0,
                "[1955-S8-H-14] A non-numeric value pays nothing");
            Check(HazardPayRule.TryGetPercent("Eclipse;=10;Eclipse=", "Eclipsed", out percent, out _) == false && percent == 0,
                "[1955-S8-H-15] Entries without a name, a value or an equals sign pay nothing");
            Check(HazardPayRule.TryGetPercent("Eclipse=x;Eclipse=7", "Eclipsed", out percent, out _) && percent == 7,
                "[1955-S8-H-16] A bad entry for the same weather is skipped for a later good one");
        }

        private static void AcceptsBothSeparatorsAndAnyCase()
        {
            Check(HazardPayRule.TryGetPercent("Stormy=5,Eclipse=12", "Eclipsed", out int percent, out _) && percent == 12,
                "[1955-S8-H-17] Commas separate entries");
            Check(HazardPayRule.TryGetPercent("Stormy=5;Eclipse=12", "Eclipsed", out percent, out _) && percent == 12,
                "[1955-S8-H-18] Semicolons separate entries");
            Check(HazardPayRule.TryGetPercent(" eCLIPSE = 9 ", "ECLIPSED", out percent, out string name) && percent == 9 && name == "eCLIPSE",
                "[1955-S8-H-19] Names ignore case and surrounding spaces, and the configured name is trimmed");
            Check(HazardPayRule.TryGetPercent("Stormy=5;Stormy=9", "Stormy", out percent, out _) && percent == 5,
                "[1955-S8-H-20] The first matching entry wins");
        }
    }
}
