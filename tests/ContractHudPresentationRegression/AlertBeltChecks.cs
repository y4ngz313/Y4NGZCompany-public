using System;
using System.Text;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;

// Exercise the production formatter, feed and clock together without Unity or a copied animation.
internal static class AlertBeltChecks
{
    private const string Orange = "#FF6600";
    private static bool Near(double a, double b) => Math.Abs(a - b) < .0001;
    private static ContractHudAlertSegment Segment(string key, string text, bool lethal = false)
        => new ContractHudAlertSegment { Key = key, Text = text, Lethal = lethal };
    private static string Format(string title, MoonContractObjective objective)
    {
        var text = new StringBuilder();
        ContractHudAlertText.Append(text, title, objective);
        return text.ToString();
    }
    private static MoonContractObjective Status(BlacksiteActivityStatus status, BlacksiteContractMode mode)
    {
        var line = BlacksiteActivityText.Format(status, mode);
        return new MoonContractObjective(line.Text, 0, 1, key: BlacksiteActivityText.StatusKey(status), lethal: line.Lethal);
    }

    internal static void Run(Action<bool, string> check)
    {
        var inbound = Status(BlacksiteActivityStatus.Inbound, BlacksiteContractMode.PayloadCart);
        var deploying = Status(BlacksiteActivityStatus.Deploying, BlacksiteContractMode.PayloadCart);
        check(Format("BLACKSITE RETRIEVAL", inbound) == "BLACKSITE SHIP INBOUND",
            "arrival tells the player a ship is coming without repeating the contract label");
        check(Format("BLACKSITE RETRIEVAL", deploying) == "BLACKSITE TEAM DEPLOYING",
            "the next status states what the arriving team is doing");
        check(Format("BLACKSITE RETRIEVAL", Status(BlacksiteActivityStatus.Taken, BlacksiteContractMode.PayloadCart))
            == "BLACKSITE · PAYLOAD TAKEN", "later activity still names the affected objective");
        check(Format("BLACKSITE RETRIEVAL", Status(BlacksiteActivityStatus.Loaded, BlacksiteContractMode.WitnessEscort))
            == "BLACKSITE · WITNESS ABOARD", "shortening the source preserves the witness aboard warning");
        var hunted = new MoonContractObjective("IT IS HUNTING YOU", 0, 1, key: "stranger.hunted", lethal: true);
        check(Format("STRANGER", hunted) == "STRANGER · IT IS HUNTING YOU", "targeted Stranger copy survives");
        var broadcast = new MoonContractObjective("FIGURES GATHERING OUTSIDE", 0, 1,
            key: "cult.broadcast.ceremony");
        check(Format("CONGREGATION", broadcast) == broadcast.Text, "Congregation keeps its standalone broadcast");
        var counter = new MoonContractObjective("Recover the cases", 1, 3, key: "cases");
        var counterTick = new MoonContractObjective("Recover the cases", 2, 3, key: "cases");
        var failed = new MoonContractObjective("Recover the cases", 2, 3, failed: true, key: "cases");
        var complete = new MoonContractObjective("Recover the cases", 3, 3, key: "cases");
        check(Format("RECOVERY", failed) == "RECOVERY · FAILED · Recover the cases 2/3",
            "failure markers and action counts stay meaningful");
        string identity = ContractHudAlertText.Identity("RECOVERY", counter, false);
        check(identity == ContractHudAlertText.Identity("RECOVERY", counterTick, false),
            "a running count is a copy update, not a new event");
        check(identity != ContractHudAlertText.Identity("RECOVERY", failed, false)
            && identity != ContractHudAlertText.Identity("RECOVERY", complete, false),
            "failure and completion are semantic transitions even when the provider key stays the same");
        check(identity != ContractHudAlertText.Identity("RECOVERY", counter, true),
            "a warning becoming lethal gets a new reading opportunity");
        check(ContractHudAlertText.Identity("BLACKSITE RETRIEVAL", inbound, false)
            != ContractHudAlertText.Identity("BLACKSITE RETRIEVAL", deploying, false),
            "Blacksite status keys reset the reading pause despite the stable source title");

        var feed = new ContractHudAlertContent();
        var arrival = Segment("inbound", Format("BLACKSITE RETRIEVAL", inbound));
        var weather = Segment(null, "WEATHER · STORMY");
        check(feed.Set(new[] { arrival }, Orange) && feed.MessageChanged && feed.HasContent,
            "the first live source opens the feed");
        check(!feed.Set(new[] { arrival }, Orange) && !feed.MessageChanged,
            "identical quarter-second polls do not rebuild or rearm the banner");
        check(feed.Set(new[] { arrival, weather }, Orange) && feed.MessageChanged
            && feed.Pass.StartsWith("<color=#FF6600>WEATHER · STORMY", StringComparison.Ordinal)
            && feed.Pass.Contains("BLACKSITE SHIP INBOUND"),
            "a new posted alert leads the pass while preserving the existing escalation");
        string weatherFirst = feed.Pass;
        check(!feed.Set(new[] { arrival, weather }, Orange) && feed.Pass == weatherFirst,
            "normal provider order cannot undo the chosen lead on the next poll");
        check(!feed.Set(new[] { weather, arrival }, Orange) && !feed.MessageChanged,
            "reordering the same live sources is not another event");
        var danger = Segment("danger", "IT IS HUNTING YOU", true);
        var wreck = Segment("wreck", "CRASHED SHIP · SEARCH THE WRECKAGE");
        feed.Set(new[] { arrival, weather, wreck, danger }, Orange);
        check(feed.Pass.StartsWith("<color=#FF6600>IT IS HUNTING YOU", StringComparison.Ordinal)
            && feed.Pass.Contains(wreck.Text) && feed.Pass.Contains(weather.Text) && feed.Pass.Contains(arrival.Text),
            "a newly lethal warning leads simultaneous arrivals without losing any source");
        check(feed.Set(new[] { arrival, wreck, danger }, Orange) && feed.MessageChanged
            && !feed.Pass.Contains(weather.Text), "expired transient alerts leave the pass");
        check(feed.Recolor("#00FF00") && !feed.Pass.Contains(Orange) && !feed.Pass.Contains("##"),
            "theme refresh uses the already-prefixed palette hex");
        check(!feed.Set(new[] { arrival, wreck, danger }, "#00FF00") && !feed.MessageChanged,
            "a theme refresh cannot become a fresh semantic arrival");
        check(!feed.Set(new[] { arrival, wreck, danger, Segment("empty", "   ") }, "#00FF00"),
            "blank providers neither reserve space nor reset reading");
        feed.Set(new[] { Segment("markup", "incoming <size=100>ship</size>") }, Orange);
        check(!feed.Pass.Contains("<SIZE") && !feed.Pass.Contains("</SIZE") && feed.Pass.Contains("SHIP"),
            "provider copy cannot inject TMP formatting into the strip");
        check(feed.Set(null, Orange) && !feed.HasContent && feed.Pass.Length == 0,
            "clearing all sources makes the strip empty");
        feed.Clear();
        check(!feed.MessageChanged && !feed.HasContent, "round reset discards source and lead history");
        feed.Set(new[] { arrival }, Orange);
        check(feed.MessageChanged, "the same event can reveal again after a round reset");

        var motion = new ContractHudAlertMotion();
        check(motion.Alpha == 0f && !motion.Tick(1f), "an inactive strip cannot animate");
        motion.Show();
        check(motion.Alpha == 0f && motion.TextAlpha == 1f && motion.ScrollDistance == 0,
            "activation starts the whole strip transparent with complete text at the left edge");
        motion.Tick(.175f);
        check(Near(motion.Alpha, .5) && motion.TextAlpha == 1f && motion.ScrollDistance == 0,
            "the intro has a real halfway frame instead of popping opaque");
        motion.Tick(.175f);
        check(motion.Alpha == 1f && motion.ScrollDistance == 0, "reveal completes at 0.35 seconds without scrolling");
        motion.Tick(.1f);
        check(Near(motion.PulseGain, 1.16) && motion.TextAlpha == 1f,
            "one restrained brightness peak leaves text alpha stable");
        motion.Tick(.21f);
        check(motion.PulseGain == 1f, "the frame/icon pulse has settled by 0.65 seconds");
        motion.Tick(2.19f);
        check(Near(motion.ScrollDistance, 0), "the fully revealed message gets its full 2.5-second reading pause");
        motion.Tick(1f);
        check(Near(motion.ScrollDistance, 35) && motion.PulseGain == 1f,
            "the native scroll speed resumes without continuous flashing");

        motion.ChangeMessage();
        check(motion.WaitingToSwap && motion.TextAlpha == 1f && motion.Alpha == 1f,
            "a changed event fades only the old text, leaving the frame in place");
        check(!motion.Tick(.06f) && Near(motion.TextAlpha, .5) && Near(motion.ScrollDistance, 35),
            "old text remains at its current position while fading away");
        motion.ChangeMessage();
        check(motion.Tick(.06f) && motion.TextAlpha == 0f && motion.ScrollDistance == 0,
            "pending updates coalesce and swap once without perpetually restarting fade-out");
        check(!motion.Tick(.10f) && Near(motion.TextAlpha, .5), "replacement text fades up at the left edge");
        motion.Tick(.10f);
        check(motion.TextAlpha == 1f && motion.ScrollDistance == 0, "replacement fade finishes before its reading pause");
        motion.Tick(2.5f);
        check(motion.ScrollDistance == 0, "a fresh status gets its own full pause");
        motion.Tick(1f);
        check(Near(motion.ScrollDistance, 35) && motion.PulseGain == 1f,
            "status updates resume scrolling without another frame pulse");

        motion.ChangeMessage(); motion.Tick(.12f); motion.Tick(.05f);
        float partialAlpha = motion.TextAlpha;
        motion.ChangeMessage();
        check(Near(motion.TextAlpha, partialAlpha), "an event arriving mid-fade starts at the current opacity, without a flash");
        motion.Tick(.06f);
        check(Near(motion.TextAlpha, partialAlpha / 2f), "rapid status replacement still fades continuously");
        motion.Clear();
        check(motion.Alpha == 0f && motion.ScrollDistance == 0 && !motion.WaitingToSwap,
            "hide/results/round reset can discard an unfinished transition");
        motion.Show(); motion.Tick(.175f);
        check(Near(motion.Alpha, .5) && motion.ScrollDistance == 0, "a late join or next round begins a fresh reveal");
        double position = motion.ScrollDistance;
        float alpha = motion.Alpha;
        motion.Tick(float.NaN); motion.Tick(float.PositiveInfinity); motion.Tick(-1f);
        check(motion.Alpha == alpha && motion.ScrollDistance == position, "invalid frame deltas cannot poison the clock");

        var stepped = new ContractHudAlertMotion();
        var stalled = new ContractHudAlertMotion();
        stepped.Show(); stalled.Show();
        for (int i = 0; i < 80; i++) stepped.Tick(.05f);
        stalled.Tick(4f);
        check(Near(stepped.ScrollDistance, stalled.ScrollDistance) && stepped.Alpha == stalled.Alpha,
            "a slow frame consumes reveal and reading time consistently");
        stepped.ChangeMessage(); stalled.ChangeMessage();
        int swaps = 0;
        for (int i = 0; i < 80; i++) if (stepped.Tick(.05f)) swaps++;
        check(stalled.Tick(4f) && swaps == 1 && Near(stepped.ScrollDistance, stalled.ScrollDistance)
            && stepped.TextAlpha == stalled.TextAlpha, "a slow status frame swaps exactly once and retains leftover scroll time");

        // Real quarter-second polling while a Congregation broadcast keeps changing.
        feed.Clear(); motion.Clear();
        feed.Set(new[] { Segment("cult.broadcast.ascension", "INITIAL BROADCAST") }, Orange);
        motion.Show();
        bool volatileRearmed = false;
        for (int i = 0; i < 24; i++)
        {
            feed.Set(new[] { Segment("cult.broadcast.ascension", "SCRAMBLED " + i) }, Orange);
            if (feed.MessageChanged) { volatileRearmed = true; motion.ChangeMessage(); }
            if (i == 12) feed.Recolor("#00FF00");
            motion.Tick(.25f);
        }
        check(!volatileRearmed && Near(motion.ScrollDistance, 110.25) && motion.Alpha == 1f,
            "six seconds of scrambled copy and a theme update cannot trap the banner in its intro or reading pause");
        feed.Set(new[] { Segment("cult.broadcast.ceremony", "FIGURES GATHERING OUTSIDE") }, Orange);
        if (feed.MessageChanged) motion.ChangeMessage();
        check(motion.Tick(.12f) && motion.ScrollDistance == 0,
            "a genuine ceremony phase change still resets to the first readable character");
    }
}
