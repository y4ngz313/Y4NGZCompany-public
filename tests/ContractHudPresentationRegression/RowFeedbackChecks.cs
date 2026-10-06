using System;
using Y4NGZCompany.Contracts._Shared;

// #1196. The row-feedback policy and the word-pulse primitive, driven through the production
// sources. The TMP vertex renderer is Unity-side and is not exercised here.
internal static class RowFeedbackChecks
{
    private static bool Near(float a, float b) => Math.Abs(a - b) < .0001f;
    private static MoonContractObjective Row(string text, int done, int total, bool failed = false,
        string key = null, MoonContractObjectiveKind kind = MoonContractObjectiveKind.Action)
        => new MoonContractObjective(text, done, total, failed, kind, key);
    private static string Word(string row)
        => ContractHudWordPulse.TryGetKeyWord(row, out int start, out int length) ? row.Substring(start, length) : null;
    private static ContractHudRowState Find(ContractHudRowFeedbackTracker tracker, string key)
    {
        for (int i = 0; i < tracker.Count; i++)
            if (tracker[i].Key == key) return tracker[i];
        throw new Exception("row '" + key + "' is not tracked");
    }

    internal static void Run(Action<bool, string> check)
    {
        ContractHudWordPulse.Clear();

        // Decide: the cue follows the counter and the terminal flags, never the wording.
        var boxes = Row("Locate the breaker boxes", 1, 3, key: "blackout.locate");
        check(ContractHudRowFeedback.Decide(boxes, Row("Locate the breaker boxes", 2, 3, key: "blackout.locate"))
            == ContractHudRowCue.Progress, "a counter step is progress");
        check(ContractHudRowFeedback.Decide(boxes, Row("Locate the breaker boxes", 0, 3, key: "blackout.locate"))
            == ContractHudRowCue.Progress, "a counter that falls is still a change the row reports");
        check(ContractHudRowFeedback.Decide(boxes, Row("Locate the breaker boxes", 1, 4, key: "blackout.locate"))
            == ContractHudRowCue.Progress, "a changed requirement is a change");
        check(ContractHudRowFeedback.Decide(boxes, Row("Locate the breaker boxes", 3, 3, key: "blackout.locate"))
            == ContractHudRowCue.Complete, "reaching the total completes");
        check(ContractHudRowFeedback.Decide(boxes, Row("Locate the breaker boxes", 1, 3, true, "blackout.locate"))
            == ContractHudRowCue.Fail, "turning failed fails, even with the counter unchanged");
        check(ContractHudRowFeedback.Decide(Row("x", 1, 3, true, "k"), Row("x", 2, 3, true, "k")) == ContractHudRowCue.None,
            "a failed row stays quiet while its counter moves");
        check(ContractHudRowFeedback.Decide(Row("x", 1, 3, true, "k"), Row("x", 1, 3, key: "k")) == ContractHudRowCue.None,
            "leaving the failed state is not an event the card celebrates");
        var timer = Row("DEADLINE 2:31", 0, 1, key: "defuse.timer", kind: MoonContractObjectiveKind.Status);
        check(ContractHudRowFeedback.Decide(timer, Row("DEADLINE 2:30", 0, 1, key: "defuse.timer", kind: MoonContractObjectiveKind.Status))
            == ContractHudRowCue.None, "a countdown tick under its stable key never cues");
        check(ContractHudRowFeedback.Decide(boxes, Row("Locate the breaker boxes \u00B7 DEADLINE 2:30", 1, 3, key: "blackout.locate"))
            == ContractHudRowCue.None, "status context on the same key and count never cues");
        check(ContractHudRowFeedback.CounterDirection(boxes, Row("", 2, 3)) == 1
            && ContractHudRowFeedback.CounterDirection(boxes, Row("", 0, 3)) == -1
            && ContractHudRowFeedback.CounterDirection(boxes, Row("", 1, 2)) == -1
            && ContractHudRowFeedback.CounterDirection(boxes, boxes) == 0,
            "the roll direction follows the completed count first, then the total");
        check(ContractHudRowFeedback.ShowsCounter(boxes) && !ContractHudRowFeedback.ShowsCounter(Row("x", 0, 1))
            && !ContractHudRowFeedback.ShowsCounter(Row("x", 0, 3, kind: MoonContractObjectiveKind.Status)),
            "only counted action rows carry an n/m counter to roll");

        // Tracker: stable-key identity, seed, first sight, pruning, cue windows.
        var tracker = new ContractHudRowFeedbackTracker();
        tracker.Observe(new[] { boxes, timer }, 10f, seedOnly: true);
        check(tracker.Count == 2 && !tracker.IsAnimating(10f) && !tracker.CompletedThisObserve,
            "the reveal seeds the rows without a cue or a completion sound");
        tracker.Observe(new[] { Row("Locate the breaker boxes", 1, 3, key: "blackout.locate"),
            Row("DEADLINE 2:30", 0, 1, key: "defuse.timer", kind: MoonContractObjectiveKind.Status) }, 11f, false);
        check(!tracker.IsAnimating(11f) && Find(tracker, "defuse.timer").Cue == ContractHudRowCue.None,
            "a countdown poll starts nothing");
        tracker.Observe(new[] { Row("Locate the breaker boxes", 2, 3, key: "blackout.locate"), timer }, 12f, false);
        var stepped = Find(tracker, "blackout.locate");
        check(stepped.Cue == ContractHudRowCue.Progress && stepped.SweepAt == 12f && stepped.RollAt == 12f
            && stepped.RollDirection == 1 && stepped.RollComplete && !stepped.RollTotal && stepped.WordAt == 12f,
            "progress starts the sweep, rolls the numerator up and pulses the word");
        check(tracker.IsAnimating(12f + ContractHudRowFeedback.LongestCueSeconds - .01f)
            && !tracker.IsAnimating(12f + ContractHudRowFeedback.LongestCueSeconds),
            "the card is idle again once the longest cue has run");
        tracker.Observe(new[] { Row("Locate the breaker boxes", 1, 3, key: "blackout.locate"), timer }, 20f, false);
        check(Find(tracker, "blackout.locate").RollDirection == -1 && Find(tracker, "blackout.locate").RollAt == 20f,
            "a falling count rolls the other way");
        tracker.Observe(new[] { Row("Locate the breaker boxes", 3, 3, key: "blackout.locate"), timer }, 30f, false);
        var done = Find(tracker, "blackout.locate");
        check(done.Cue == ContractHudRowCue.Complete && done.GlowAt == 30f && done.SweepAt == 20f,
            "completion glows the card edge instead of sweeping");
        check(tracker.CompletedThisObserve, "the completed row signals one semantic sound at its transition, not from the glow");
        tracker.Observe(new[] { Row("Locate the breaker boxes", 3, 3, key: "blackout.locate"), timer,
            Row("Reset the breaker boxes", 0, 3, key: "blackout.breakers") }, 31f, false);
        check(tracker.Count == 3 && Find(tracker, "blackout.breakers").Cue == ContractHudRowCue.None,
            "a row seen for the first time arrives without a cue");
        check(!tracker.CompletedThisObserve, "the next poll clears the completion signal even while its glow still runs");
        tracker.Observe(new[] { Row("Reset the breaker boxes", 0, 3, key: "blackout.breakers") }, 32f, false);
        check(tracker.Count == 1, "rows that leave the snapshot are forgotten");
        tracker.Observe(new[] { Row("Reset the breaker boxes", 0, 3, true, "blackout.breakers") }, 40f, false);
        check(Find(tracker, "blackout.breakers").Cue == ContractHudRowCue.Fail && Find(tracker, "blackout.breakers").GlowAt == 40f
            && Find(tracker, "blackout.breakers").RollAt < 40f, "failure glows without rolling an unchanged counter");
        int revision = tracker.Revision;
        tracker.Observe(new[] { Row("Reset the breaker boxes", 0, 3, true, "blackout.breakers") }, 41f, false);
        check(tracker.Revision == revision, "an unchanged poll does not invalidate a renderer's row map");
        tracker.Clear();
        check(tracker.Count == 0 && !tracker.IsAnimating(40.5f), "clearing drops rows and running cues");
        tracker.Observe(new[] { Row("Reset the breaker boxes", 1, 3, key: "blackout.breakers") }, 50f, false);
        check(!tracker.IsAnimating(50f), "after a clear the first poll is a fresh sighting, not a replayed change");
        var writtenOff = Row("PAYLOAD \u00B7 WRITTEN OFF", 0, 1, true, "payload.status", MoonContractObjectiveKind.Status);
        tracker.Observe(new[] { writtenOff }, 60f, false);
        check(Find(tracker, "payload.status").Cue == ContractHudRowCue.Fail && Find(tracker, "payload.status").GlowAt == 60f,
            "a row that arrives failed is the failure itself and cues it");
        var lateJoin = new ContractHudRowFeedbackTracker();
        lateJoin.Observe(new[] { writtenOff }, 60f, seedOnly: true);
        check(!lateJoin.IsAnimating(60f), "a late joiner's reveal never replays a failure that already happened");
        lateJoin.Observe(new[] { Row("Locate the breaker boxes", 3, 3, key: "blackout.locate") }, 61f, seedOnly: true);
        check(!lateJoin.CompletedThisObserve, "a late join does not replay already completed row audio");

        // Timings (acceptance 2) and every envelope ending still.
        check(ContractHudRowFeedback.SweepSeconds <= .5f && ContractHudRowFeedback.RollSeconds <= .35f,
            "sweep at most 0.5s, counter roll at most 0.35s");
        check(ContractHudRowFeedback.LongestCueSeconds >= ContractHudRowFeedback.SweepSeconds
            && ContractHudRowFeedback.LongestCueSeconds >= ContractHudRowFeedback.GlowSeconds
            && ContractHudRowFeedback.LongestCueSeconds >= ContractHudRowFeedback.RollSeconds
            && ContractHudRowFeedback.LongestCueSeconds >= ContractHudRowFeedback.WordEventSeconds,
            "the tracker stays awake for the longest cue");
        bool sweepStill = true;
        for (float p = 0f; p <= 1f; p += .05f)
            sweepStill &= ContractHudRowFeedback.SweepWeight(0f, p) == 0f
                && ContractHudRowFeedback.SweepWeight(ContractHudRowFeedback.SweepSeconds, p) == 0f;
        check(sweepStill, "the sweep band starts before the row and ends past it");
        check(ContractHudRowFeedback.SweepWeight(ContractHudRowFeedback.SweepSeconds * .25f, .2f)
              > ContractHudRowFeedback.SweepWeight(ContractHudRowFeedback.SweepSeconds * .25f, .8f)
            && ContractHudRowFeedback.SweepWeight(ContractHudRowFeedback.SweepSeconds * .75f, .8f)
              > ContractHudRowFeedback.SweepWeight(ContractHudRowFeedback.SweepSeconds * .75f, .2f),
            "the band travels left to right");
        check(ContractHudRowFeedback.GlowLevel(0f) == 0f && ContractHudRowFeedback.GlowLevel(ContractHudRowFeedback.GlowSeconds) == 0f
            && Near(ContractHudRowFeedback.GlowLevel(ContractHudRowFeedback.GlowSeconds * .5f), 1f)
            && ContractHudRowFeedback.GlowLevel(float.PositiveInfinity) == 0f,
            "the edge glow rises and falls back to rest; a never-started glow is dark");
        check(ContractHudRowFeedback.RollProgress(0f) == 0f && ContractHudRowFeedback.RollProgress(ContractHudRowFeedback.RollSeconds) == 1f
            && ContractHudRowFeedback.RollProgress(float.PositiveInfinity) == 1f
            && ContractHudRowFeedback.RollProgress(.1f) < ContractHudRowFeedback.RollProgress(.2f),
            "the roll moves from its start to rest and a counter that never rolled is at rest");
        check(ContractHudRowFeedback.WordModulation(100f, 100f, requested: false) == 0f
            && ContractHudRowFeedback.WordModulation(100f + ContractHudRowFeedback.WordEventSeconds, 100f, false) == 0f
            && ContractHudRowFeedback.WordModulation(100.25f, float.NegativeInfinity, requested: false) == 0f,
            "an event pulse starts and ends at the resting colour, and no event means no pulse");
        check(Near(ContractHudRowFeedback.WordModulation(100.5f, float.NegativeInfinity, requested: true), 1f)
            && Near(ContractHudRowFeedback.WordModulation(101f, float.NegativeInfinity, requested: true), -1f),
            "a held request swings the word between fully bright and fully dim on the shared clock");
        check(ContractHudRowFeedback.Restart(float.NegativeInfinity, 5f, 1f) == 5f
            && ContractHudRowFeedback.Restart(4.8f, 5f, 1f) == 4.8f
            && Near(ContractHudRowFeedback.Restart(4.2f, 5f, 1f), 4.8f),
            "a repeat event keeps a rising cue and mirrors a falling one, so its level never jumps");
        check(ContractHudObjectivePresentation.Escape("<a>")[0] == ContractHudRowFeedback.EscapedChar('<')
            && ContractHudObjectivePresentation.Escape("<a>")[2] == ContractHudRowFeedback.EscapedChar('>')
            && ContractHudRowFeedback.EscapedChar('a') == 'a',
            "the renderer's row match escapes exactly like the card body");

        // Contract P: one phase clock.
        float period = ContractHudWordPulse.PeriodSeconds;
        check(period >= .8f && period <= 1.2f, "the pulse period stays within 0.8-1.2s");
        check(Near(ContractHudWordPulse.Level(0f), 0f) && Near(ContractHudWordPulse.Level(period * .5f), 1f)
            && Near(ContractHudWordPulse.Level(period * 3.25f), ContractHudWordPulse.Level(period * .25f)),
            "Level is darkest at zero, brightest half a period later, and periodic");
        bool inRange = true, litMatches = true;
        for (float t = 0f; t < 3f; t += .037f)
        {
            float level = ContractHudWordPulse.Level(t);
            inRange &= level >= 0f && level <= 1f;
            litMatches &= ContractHudWordPulse.IsLit(t) == (level >= .5f);
        }
        check(inRange && litMatches, "IsLit is exactly Level >= 0.5, so the outline blinks with the word");
        check(!ContractHudWordPulse.IsLit(period * .1f) && ContractHudWordPulse.IsLit(period * .5f),
            "dark near the start of a period, lit in its middle");

        // Contract P: request lifetime. The registry follows one monotonic clock, like
        // Time.unscaledTime, so this block starts past every time the tracker checks above used.
        const float s = 1000f;
        ContractHudWordPulse.Clear();
        check(!ContractHudWordPulse.IsActive("lgu.data.locate", s) && !ContractHudWordPulse.IsActive(null, s),
            "no request, no pulse");
        ContractHudWordPulse.Begin("lgu.data.locate", s + 10f);
        check(ContractHudWordPulse.IsActive("lgu.data.locate", s + 9.9f) && !ContractHudWordPulse.IsActive("lgu.data.login", s + 9.9f),
            "a request pulses its own key only");
        var pity = new ContractHudRowFeedbackTracker();
        pity.Observe(new[] { Row("Locate the laptop", 0, 1, key: "lgu.data.locate") }, s + 5f, seedOnly: true);
        check(pity.IsAnimating(s + 9.9f), "a request keeps the card drawing a row without any event");
        check(!ContractHudWordPulse.IsActive("lgu.data.locate", s + 10f), "the request ends at its deadline");
        ContractHudWordPulse.Begin("lgu.data.locate", s + 20f);
        ContractHudWordPulse.Begin("lgu.data.locate", s + 30f);
        check(ContractHudWordPulse.IsActive("lgu.data.locate", s + 25f), "a repeated Begin moves the deadline");
        ContractHudWordPulse.End("lgu.data.locate");
        check(!ContractHudWordPulse.IsActive("lgu.data.locate", s + 25f) && !pity.IsAnimating(s + 25f), "End stops it at once");
        ContractHudWordPulse.Begin("a", s + 100f);
        ContractHudWordPulse.Begin("b", s + 100f);
        ContractHudWordPulse.Clear();
        check(!ContractHudWordPulse.IsActive("a", s + 26f) && !ContractHudWordPulse.IsActive("b", s + 26f),
            "Clear drops every request at round reset");
        ContractHudWordPulse.End("never-begun");

        // Contract P: expired requests never accumulate, whether or not anyone asks about their key.
        // The clock is at s + 26 here, so every one of these deadlines has already passed.
        for (int k = 0; k < 16; k++)
            ContractHudWordPulse.Begin("stale." + k, s + 10f + k * .1f);
        check(ContractHudWordPulse.RequestCount == 0,
            "a Begin whose deadline has already passed is not kept");
        for (int k = 0; k < 16; k++)
            ContractHudWordPulse.Begin("brief." + k, s + 30f + k * .1f);
        check(ContractHudWordPulse.RequestCount == 16, "live requests are all held");
        new ContractHudRowFeedbackTracker().IsAnimating(s + 40f);
        check(ContractHudWordPulse.RequestCount == 0,
            "a tracker tick drops expired requests for keys that no row ever queried");
        ContractHudWordPulse.Begin("live", s + 60f);
        ContractHudWordPulse.Prune(s + 50f);
        ContractHudWordPulse.Begin("late", s + 45f);
        check(ContractHudWordPulse.RequestCount == 1 && ContractHudWordPulse.IsActive("live", s + 50f),
            "Begin measures expiry against the latest known time and keeps live requests");
        ContractHudWordPulse.Clear();

        // Contract P: the key word, on the card's visible row text.
        check(Word("[ ]Locate the breaker boxes \u00B7 DEADLINE 2:31 1/3") == "boxes",
            "the key word skips the marker, the counter and the status context");
        check(Word("[X]Plant the beacons 3/3") == "beacons", "a completed row keeps its key word");
        check(Word("Return the cart to the Company Ship") == "cart", "the object, not the destination");
        check(Word("Ask Field Support on the ship which explosive is armed") == "Support",
            "the named support contact is the head of the object phrase");
        check(Word("Log in to the laptop") == "laptop" && Word("Wait for the drill to finish") == "drill",
            "particles and prepositions after the verb are skipped");
        check(Word("Inspect survey.db") == "survey.db", "a dotted name stays one word");
        check(Word("Return to Orbit") == "Orbit" && Word("[!]Evacuate") == "Evacuate",
            "a lone object or a lone verb");
        check(Word("DEADLINE 2:31") == "DEADLINE" && Word("PAYLOAD \u00B7 WRITTEN OFF") == "PAYLOAD",
            "status rows name their subject, numbers are never the word");
        check(Word("") == null && Word(null) == null && Word("[ ]") == null && Word("3/5") == null,
            "no text, no word");
        string row = "[ ]Recover the cases 2/3";
        check(ContractHudWordPulse.TryGetKeyWord(row, out int wordStart, out int wordLength)
            && wordStart == row.IndexOf("cases", StringComparison.Ordinal) && wordLength == 5,
            "the span indexes the visible text the renderer walks");
    }
}
