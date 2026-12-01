using System;
using System.Text;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;

// Exercise the production formatter, feed and clock together without Unity or a copied animation.
internal static class AlertBeltChecks
{
    private const string Orange = "#FF6600";
    private const string Red = "#FF2020";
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
    // One provider line as ContractHUDManager.AppendBeltSegments builds it, edge inputs included.
    private static ContractHudAlertSegment Line(string source, string key, bool audible = true, int progress = 0,
        bool failed = false, bool lethal = false)
        => new ContractHudAlertSegment
        {
            Key = source + "|" + key, Text = source + " · " + key, Lethal = lethal,
            Source = source, Audible = audible, Failed = failed, Progress = progress
        };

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
        check(feed.Set(new[] { arrival }, Orange, Red) && feed.MessageChanged && feed.HasContent,
            "the first live source opens the feed");
        check(!feed.Set(new[] { arrival }, Orange, Red) && !feed.MessageChanged,
            "identical quarter-second polls do not rebuild or rearm the banner");
        check(feed.Set(new[] { arrival, weather }, Orange, Red) && feed.MessageChanged
            && feed.Pass.StartsWith("<color=#FF6600>WEATHER · STORMY", StringComparison.Ordinal)
            && feed.Pass.Contains("BLACKSITE SHIP INBOUND"),
            "a new posted alert leads the pass while preserving the existing escalation");
        string weatherFirst = feed.Pass;
        check(!feed.Set(new[] { arrival, weather }, Orange, Red) && feed.Pass == weatherFirst,
            "normal provider order cannot undo the chosen lead on the next poll");
        check(!feed.Set(new[] { weather, arrival }, Orange, Red) && !feed.MessageChanged,
            "reordering the same live sources is not another event");
        var danger = Segment("danger", "IT IS HUNTING YOU", true);
        var wreck = Segment("wreck", "CRASHED SHIP · SEARCH THE WRECKAGE");
        feed.Set(new[] { arrival, weather, wreck, danger }, Orange, Red);
        check(feed.Pass.StartsWith("<color=#FF6600>IT IS HUNTING YOU", StringComparison.Ordinal)
            && feed.Pass.Contains(wreck.Text) && feed.Pass.Contains(weather.Text) && feed.Pass.Contains(arrival.Text),
            "a newly lethal warning leads simultaneous arrivals without losing any source");
        check(feed.Set(new[] { arrival, wreck, danger }, Orange, Red) && feed.MessageChanged
            && !feed.Pass.Contains(weather.Text), "expired transient alerts leave the pass");
        check(feed.Recolor("#00FF00", Red) && !feed.Pass.Contains(Orange) && !feed.Pass.Contains("##"),
            "theme refresh uses the already-prefixed palette hex");
        check(!feed.Set(new[] { arrival, wreck, danger }, "#00FF00", Red) && !feed.MessageChanged,
            "a theme refresh cannot become a fresh semantic arrival");
        check(!feed.Set(new[] { arrival, wreck, danger, Segment("empty", "   ") }, "#00FF00", Red),
            "blank providers neither reserve space nor reset reading");
        feed.Set(new[] { Segment("markup", "incoming <size=100>ship</size>") }, Orange, Red);
        check(!feed.Pass.Contains("<SIZE") && !feed.Pass.Contains("</SIZE") && feed.Pass.Contains("SHIP"),
            "provider copy cannot inject TMP formatting into the strip");
        check(feed.Set(null, Orange, Red) && !feed.HasContent && feed.Pass.Length == 0,
            "clearing all sources makes the strip empty");
        feed.Clear();
        check(!feed.MessageChanged && !feed.HasContent, "round reset discards source and lead history");
        feed.Set(new[] { arrival }, Orange, Red);
        check(feed.MessageChanged, "the same event can reveal again after a round reset");

        // A segment carrying FAILED · draws in the danger colour, every other in the emphasis colour,
        // with the separators, upper-casing and lead unchanged; a theme recolour keeps the split.
        var tinted = new ContractHudAlertContent();
        var failing = new ContractHudAlertSegment
        {
            Key = ContractHudAlertText.Identity("RECOVERY", failed, false), Text = Format("RECOVERY", failed),
            Source = "RECOVERY", Audible = true, Failed = true
        };
        tinted.Set(new[] { arrival, failing }, Orange, Red);
        check(tinted.Pass == "<color=" + Orange + ">BLACKSITE SHIP INBOUND</color>   //   <color=" + Red
                + ">RECOVERY · FAILED · RECOVER THE CASES 2/3</color>",
            "#1684 the failed segment is wrapped in the danger hex and the other segment in the emphasis hex: " + tinted.Pass);
        check(tinted.Recolor("#00FF00", "#AA0000")
                && tinted.Pass == "<color=#00FF00>BLACKSITE SHIP INBOUND</color>   //   <color=#AA0000>RECOVERY · FAILED · RECOVER THE CASES 2/3</color>",
            "#1684 a theme recolour repaints both colours and keeps the failed segment on the danger hex: " + tinted.Pass);
        tinted.Set(new[] { arrival, Segment("cases", Format("RECOVERY", counter)) }, Orange, Red);
        check(!tinted.Pass.Contains(Red) && tinted.Pass.Contains("<color=" + Orange + ">RECOVERY · RECOVER THE CASES 1/3</color>"),
            "#1684 a segment that is not failed never takes the danger hex: " + tinted.Pass);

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
            "hide/round reset can discard an unfinished transition");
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
        feed.Set(new[] { Segment("cult.broadcast.ascension", "INITIAL BROADCAST") }, Orange, Red);
        motion.Show();
        bool volatileRearmed = false;
        for (int i = 0; i < 24; i++)
        {
            feed.Set(new[] { Segment("cult.broadcast.ascension", "SCRAMBLED " + i) }, Orange, Red);
            if (feed.MessageChanged) { volatileRearmed = true; motion.ChangeMessage(); }
            if (i == 12) feed.Recolor("#00FF00", Red);
            motion.Tick(.25f);
        }
        check(!volatileRearmed && Near(motion.ScrollDistance, 110.25) && motion.Alpha == 1f,
            "six seconds of scrambled copy and a theme update cannot trap the banner in its intro or reading pause");
        feed.Set(new[] { Segment("cult.broadcast.ceremony", "FIGURES GATHERING OUTSIDE") }, Orange, Red);
        if (feed.MessageChanged) motion.ChangeMessage();
        check(motion.Tick(.12f) && motion.ScrollDistance == 0,
            "a genuine ceremony phase change still resets to the first readable character");

        // The entrance. A new line slides in from the card's side while the strip fades in; the
        // reveal, reading pause, cross-fade and scroll keep their timing.
        const float travel = ContractHudAlertMotion.EntranceTravelUnits;
        var entrance = new ContractHudAlertMotion();
        check(entrance.EntranceOffset == 0f && entrance.EntranceAlpha == 0f,
            "an inactive strip sits at home and invisible");
        entrance.Show();
        check(entrance.EntranceOffset == travel && entrance.EntranceAlpha == 0f,
            "activation starts the strip half its height toward the card, transparent");
        entrance.Tick(.15f);
        check(Near(entrance.EntranceOffset, travel / 2f) && Near(entrance.EntranceAlpha, .5),
            "the entrance eases through its halfway frame at 0.15 seconds");
        entrance.Tick(.15f);
        check(entrance.EntranceOffset == 0f && entrance.EntranceAlpha == 1f && entrance.ScrollDistance == 0,
            "the strip lands home and opaque at 0.3 seconds, inside its reading pause");

        entrance.Tick(4f);
        entrance.ChangeMessage(enter: false);
        bool home = true;
        for (int i = 0; i < 12; i++)
        {
            entrance.Tick(.05f);
            home &= entrance.EntranceOffset == 0f && entrance.EntranceAlpha == 1f;
        }
        check(home, "a status change or a removed line cross-fades the text without moving the strip");

        entrance.Tick(4f);
        double scrolled = entrance.ScrollDistance;
        entrance.ChangeMessage(enter: true);
        check(!entrance.Tick(.06f) && entrance.EntranceOffset == 0f && entrance.EntranceAlpha == 1f
            && Near(entrance.ScrollDistance, scrolled), "an added line's old text fades out in place, the strip at home");
        check(entrance.Tick(.06f) && entrance.EntranceOffset == travel && entrance.EntranceAlpha == 0f,
            "the added line enters from the card side at the 0.12-second swap");
        entrance.Tick(.15f);
        check(Near(entrance.EntranceOffset, travel / 2f) && Near(entrance.EntranceAlpha, .5),
            "the swap entrance eases on the same curve");
        entrance.Tick(.15f);
        check(entrance.EntranceOffset == 0f && entrance.EntranceAlpha == 1f,
            "the swap entrance lands home 0.3 seconds after the swap");
        entrance.Tick(2.45f);
        check(entrance.ScrollDistance == 0, "an entered line still holds at 2.75 seconds, past a plain swap's 2.7");
        entrance.Tick(.04f);
        check(entrance.ScrollDistance == 0, "the pause lasts the slide plus the full 2.5-second read");
        entrance.Tick(.11f);
        check(Near(entrance.ScrollDistance, 3.5), "the native scroll resumes 2.8 seconds after the swap");

        var latched = new ContractHudAlertMotion();
        latched.Show(); latched.Tick(4f);
        latched.ChangeMessage(enter: true); latched.Tick(.06f);
        latched.ChangeMessage(enter: false);
        check(latched.Tick(.06f) && latched.EntranceOffset == travel,
            "a status update while an added line waits to swap cannot cancel its entrance");
        latched.Tick(4f);
        latched.ChangeMessage(enter: false); latched.Tick(.06f);
        latched.ChangeMessage(enter: true);
        check(latched.Tick(.06f) && latched.EntranceOffset == travel,
            "a line added while a status swap is pending enters at that same swap");

        var sliding = new ContractHudAlertMotion();
        sliding.Show(); sliding.Tick(.1f);
        float midSlide = sliding.EntranceOffset;
        sliding.ChangeMessage(enter: true);
        check(sliding.Tick(.12f) && sliding.EntranceOffset < midSlide && sliding.EntranceAlpha > .5f,
            "a line added while the strip still slides in keeps that slide instead of popping back out");
        sliding.Clear();
        check(sliding.EntranceOffset == 0f && sliding.EntranceAlpha == 0f && !sliding.Tick(1f),
            "hide/round reset drop an unfinished entrance with the strip at home");
        sliding.Show();
        sliding.Tick(float.NaN); sliding.Tick(float.NegativeInfinity); sliding.Tick(-1f);
        check(sliding.EntranceOffset == travel && sliding.EntranceAlpha == 0f,
            "invalid frame deltas cannot advance the entrance");

        check(ContractHudAlertMotion.TowardCard(40f, 0f) == -1f && ContractHudAlertMotion.TowardCard(-40f, 0f) == 1f
            && ContractHudAlertMotion.TowardCard(0f, 0f) == 1f,
            "a strip above the card's centre rises from below; one docked under it drops from above");

        // The Minimal belt's bottom rule is RuleFill of the entrance clock: empty while hidden, drawn left to
        // right during each entrance (alongside the slide), full once the strip has landed.
        var rule = new ContractHudAlertMotion();
        float RuleNow() => ContractHudStyleMotion.RuleFill(rule.EntranceElapsed);
        check(RuleNow() == 0f, "#1684 a hidden strip draws no belt rule");
        rule.Show();
        float ruleAtShow = RuleNow();
        rule.Tick(ContractHudStyleMotion.RuleDrawSeconds * .5f);
        float ruleHalf = RuleNow();
        float slideHalf = rule.EntranceOffset;
        rule.Tick(ContractHudStyleMotion.RuleDrawSeconds * .5f);
        check(ruleAtShow == 0f && ruleHalf > 0f && ruleHalf < 1f && slideHalf > 0f && RuleNow() == 1f,
            $"#1684 the belt rule draws from empty to full over the arrival entrance while the strip still slides (half {ruleHalf:0.###})");
        rule.Tick(4f);
        rule.ChangeMessage(enter: false);
        bool ruleHeld = true;
        for (int i = 0; i < 8; i++)
        {
            rule.Tick(.05f);
            ruleHeld &= RuleNow() == 1f;
        }
        check(ruleHeld, "#1684 a status change cross-fades the text with the belt rule left full");
        rule.Tick(4f);
        rule.ChangeMessage(enter: true);
        bool fullUntilSwap = !rule.Tick(.06f) && RuleNow() == 1f;
        check(fullUntilSwap && rule.Tick(.06f) && RuleNow() == 0f,
            "#1684 an added line keeps the old rule until its swap, then redraws it from empty with the entrance");
        rule.Clear();
        check(RuleNow() == 0f, "#1684 hiding the strip empties the rule, so the next arrival draws it again");

        // Escalation edges, one poll at a time.
        const ContractHudBeltEdges arrived = ContractHudBeltEdges.LineAdded | ContractHudBeltEdges.Arrived;
        var edges = new ContractHudBeltEdgeTracker();
        check(edges.Observe(new[] { Line("BLACKSITE RETRIEVAL", "blacksite.deploying") }) == arrived,
            "the first sighting of an escalation is a new line and an arrival");
        check(edges.Observe(new[] { Line("BLACKSITE RETRIEVAL", "blacksite.deploying") }) == ContractHudBeltEdges.None,
            "an identical poll raises nothing");
        check(edges.Observe(new[] { Line("BLACKSITE RETRIEVAL", "blacksite.taken", progress: 1) }) == ContractHudBeltEdges.Advanced,
            "a finished action step is an advance and nothing else");
        check(edges.Observe(new[] { Line("BLACKSITE RETRIEVAL", "blacksite.taken", progress: 2, failed: true) })
            == ContractHudBeltEdges.Failed, "turning failed is a failure, not an advance, even with a step finishing");
        check(edges.Observe(new[] { Line("BLACKSITE RETRIEVAL", "blacksite.taken", progress: 0) }) == ContractHudBeltEdges.None,
            "a falling step count is silent");
        check(edges.Observe(new[] { Line("BLACKSITE RETRIEVAL", "blacksite.taken", progress: 1) }) == ContractHudBeltEdges.Advanced,
            "a step finishing again after the count fell advances again");
        check(edges.Observe(new[] { Line("BLACKSITE RETRIEVAL", "blacksite.taken", progress: 1),
            Line("STRANGER", "stranger.hunted", lethal: true) }) == arrived,
            "a second escalation joining the belt arrives on its own");
        check(edges.Observe(new[] { Line("BLACKSITE RETRIEVAL", "blacksite.taken", progress: 1) }) == ContractHudBeltEdges.None,
            "a source leaving the belt is silent");
        check(edges.Observe(new[] { Line("BLACKSITE RETRIEVAL", "blacksite.taken", progress: 1),
            Line("STRANGER", "stranger.hunted", lethal: true) }) == arrived,
            "a source that left and came back arrives again");
        check(edges.Observe(new[] { Line("BLACKSITE RETRIEVAL", "blacksite.taken", progress: 1),
            Line("STRANGER", "stranger.hunted", lethal: true), Line("CRASHED SHIP", "wreck.search", audible: false) })
            == ContractHudBeltEdges.LineAdded, "the crashed ship's line enters silently");
        check(edges.Observe(new[] { Line("BLACKSITE RETRIEVAL", "blacksite.taken", progress: 1),
            Line("STRANGER", "stranger.hunted", lethal: true), Line("CRASHED SHIP", "wreck.search", audible: false, progress: 1),
            Segment(null, "WEATHER · STORMY") }) == ContractHudBeltEdges.None,
            "a crashed-ship step and a posted alert raise no edge");

        // A client hydrates Blacksite as blacksite.none and flips to the real status; the copy, key and lethal
        // reading all change with no finished step.
        var hydrating = new ContractHudBeltEdgeTracker();
        hydrating.Observe(new[] { Line("BLACKSITE RETRIEVAL", "blacksite.none") });
        check(hydrating.Observe(new[] { Line("BLACKSITE RETRIEVAL", "blacksite.inbound", lethal: true) })
            == ContractHudBeltEdges.None, "a status key, copy or lethal change with the same steps is silent");
        hydrating.Reset();
        check(hydrating.Observe(new[] { Line("BLACKSITE RETRIEVAL", "blacksite.inbound", lethal: true) }) == arrived,
            "after a card reveal resets the tracker, the same escalation arrives again");
    }
}
