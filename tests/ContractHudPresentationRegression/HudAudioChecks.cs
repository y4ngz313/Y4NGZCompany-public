using System;
using System.Collections.Generic;
using System.IO;
using Y4NGZCompany.Contracts._Shared;

// #1343. Production audio policy linked into this headless fixture; Unity owns source/clip guards.
internal static class HudAudioChecks
{
    private static bool Near(float actual, float expected) => Math.Abs(actual - expected) < .00001f;

    internal static void Run(Action<bool, string> check)
    {
        check(ContractHudAudioPolicy.Clip(ContractHudAudioKind.Arrival) == ContractHudAudioClip.Scan,
            "the arrival scanline selects vanilla HUD scanSFX");
        check(ContractHudAudioPolicy.Clip(ContractHudAudioKind.ObjectiveAdvance) == ContractHudAudioClip.ScrapTally,
            "the checkbox fill selects vanilla HUD addToScrapTotalSFX");
        check(ContractHudAudioPolicy.Clip(ContractHudAudioKind.ObjectiveComplete) == ContractHudAudioClip.Click2
                && ContractHudAudioPolicy.Clip(ContractHudAudioKind.ObjectiveComplete, alternate: true) == ContractHudAudioClip.Click3
                && ContractHudAudioPolicy.Alternates(ContractHudAudioKind.ObjectiveComplete),
            "#1684 S10 a step completing while another is open selects ui_click_mx_2 and ui_click_mx_3 in turn");
        check(ContractHudAudioPolicy.Clip(ContractHudAudioKind.OptionalReveal) == ContractHudAudioClip.NewObjective,
            "#1684 S10 a side objective appearing on the card (the OPTIONAL reveal) selects new_objective_ufx_1");
        check(ContractHudAudioPolicy.Clip(ContractHudAudioKind.PityBlink) == ContractHudAudioClip.TipFirst,
            "the pity-window start selects vanilla HUD tipsSFX[0]");
        check(ContractHudAudioPolicy.Clip(ContractHudAudioKind.EscalationArrived) == ContractHudAudioClip.WarningFirst,
            "an escalation arriving on the belt selects vanilla HUD warningSFX[0]");
        check(ContractHudAudioPolicy.Clip(ContractHudAudioKind.EscalationAdvanced) == ContractHudAudioClip.ScrapTally,
            "an escalation step finishing selects the card's objective tally, addToScrapTotalSFX");
        check(ContractHudAudioPolicy.Clip(ContractHudAudioKind.EscalationFailed) == ContractHudAudioClip.None
            && ContractHudAudioPolicy.EffectiveVolume(ContractHudAudioKind.EscalationFailed, 1f) == 0f,
            "an escalation failure stays silent at full volume; the card's ObjectiveFailed cue is the one fail sting");
        check(ContractHudAudioPolicy.Clip((ContractHudAudioKind)(-1)) == ContractHudAudioClip.None,
            "an invalid cue cannot resolve a vanilla HUD clip");
        // #1684: the card's main row turning failed.
        check(ContractHudAudioPolicy.Clip(ContractHudAudioKind.ObjectiveFailed) == ContractHudAudioClip.Submit5
                && ContractHudAudioPolicy.EffectiveVolume(ContractHudAudioKind.ObjectiveFailed, 1f) > 0f,
            "#1684 S10 a main row turning failed selects ui_submit_mx_5 and is audible at full volume");
        check(ContractHudAudioPolicy.Clip(ContractHudAudioKind.ObjectiveFinalComplete) == ContractHudAudioClip.Submit4,
            "#1684 S10 the last step before Return to orbit completing selects ui_submit_mx_4");
        check((int)ContractHudAudioKind.ObjectiveFailed == 10 && (int)ContractHudAudioKind.EscalationFailed == 9
                && (int)ContractHudAudioKind.ObjectiveFinalComplete == 11
                && ContractHudAudioPolicy.KindCount == 12
                && Enum.GetValues(typeof(ContractHudAudioKind)).Length == ContractHudAudioPolicy.KindCount,
            "#1684 ObjectiveFailed and ObjectiveFinalComplete are appended (earlier kinds keep their cooldown slots) and the cooldown table holds all 12 kinds");
        // #1614: the in-card sections' own cues.
        check(ContractHudAudioPolicy.Clip(ContractHudAudioKind.FaultReveal) == ContractHudAudioClip.WarningFirst
                && ContractHudAudioPolicy.Clip(ContractHudAudioKind.FaultReveal) != ContractHudAudioPolicy.Clip(ContractHudAudioKind.OptionalReveal),
            "#1614 a FAULT reveal selects vanilla HUD warningSFX[0], distinct from the OPTIONAL reveal's new-objective cue");
        check(ContractHudAudioPolicy.Clip(ContractHudAudioKind.SideComplete) == ContractHudAudioClip.CollectedScrapSmall
                && ContractHudAudioPolicy.Clip(ContractHudAudioKind.SideComplete) != ContractHudAudioPolicy.Clip(ContractHudAudioKind.ObjectiveComplete),
            "#1614 a side completion selects vanilla HUD displayCollectedScrapSFXSmall, distinct from the contract's completion");
        check(ContractHudAudioPolicy.SideReveal(ContractHudSideKind.Optional) == ContractHudAudioKind.OptionalReveal
                && ContractHudAudioPolicy.SideReveal(ContractHudSideKind.Fault) == ContractHudAudioKind.FaultReveal,
            "#1614 an OPTIONAL section reveals with the new-objective cue and a FAULT section with the warning cue");
        bool everyKindPlays = true;
        foreach (ContractHudAudioKind kind in Enum.GetValues(typeof(ContractHudAudioKind)))
        {
            if (kind == ContractHudAudioKind.EscalationFailed)
                continue; // #1614 P5: silent by design; asserted above.
            everyKindPlays &= ContractHudAudioPolicy.Clip(kind) != ContractHudAudioClip.None
                && ContractHudAudioPolicy.Gain(kind) > 0f && ContractHudAudioPolicy.Gain(kind) <= 1f
                && ContractHudAudioPolicy.FallbackGain(kind) > 0f && ContractHudAudioPolicy.FallbackGain(kind) <= 1f
                && ContractHudAudioPolicy.FileName(ContractHudAudioPolicy.Fallback(ContractHudAudioPolicy.Clip(kind))) == null
                && ContractHudAudioPolicy.Fallback(ContractHudAudioPolicy.Clip(kind)) != ContractHudAudioClip.None
                && (int)kind < ContractHudAudioPolicy.KindCount
                && new ContractHudAudioCooldown().TryBegin(kind, 0d, audible: true);
        }
        check(everyKindPlays,
            "#1614 every cue kind has a clip with a vanilla fallback, an audible gain either way and its own cooldown window, so none is silently dropped");

        check(Near(ContractHudAudioPolicy.Gain(ContractHudAudioKind.Arrival), .30f)
            && Near(ContractHudAudioPolicy.Gain(ContractHudAudioKind.ObjectiveAdvance), .25f)
            && Near(ContractHudAudioPolicy.Gain(ContractHudAudioKind.ObjectiveComplete), 1f)
            && Near(ContractHudAudioPolicy.Gain(ContractHudAudioKind.OptionalReveal), 1f)
            && Near(ContractHudAudioPolicy.Gain(ContractHudAudioKind.PityBlink), .18f)
            && Near(ContractHudAudioPolicy.Gain(ContractHudAudioKind.EscalationArrived), .30f)
            && Near(ContractHudAudioPolicy.Gain(ContractHudAudioKind.EscalationAdvanced), .25f)
            && ContractHudAudioPolicy.Gain(ContractHudAudioKind.EscalationFailed) == 0f
            && Near(ContractHudAudioPolicy.Gain(ContractHudAudioKind.ObjectiveFailed), 1f)
            && Near(ContractHudAudioPolicy.Gain(ContractHudAudioKind.ObjectiveFinalComplete), 1f),
            "HUD events use their distinct vanilla-scan, tally, step, optional, pity, escalation and failure mix levels; #1684 S10 loose clips play at 1");
        check(Near(ContractHudAudioPolicy.FallbackGain(ContractHudAudioKind.OptionalReveal), .20f)
            && Near(ContractHudAudioPolicy.FallbackGain(ContractHudAudioKind.ObjectiveComplete), .40f)
            && Near(ContractHudAudioPolicy.FallbackGain(ContractHudAudioKind.ObjectiveFinalComplete), .40f)
            && Near(ContractHudAudioPolicy.FallbackGain(ContractHudAudioKind.ObjectiveFailed), .20f)
            && Near(ContractHudAudioPolicy.FallbackGain(ContractHudAudioKind.Arrival), ContractHudAudioPolicy.Gain(ContractHudAudioKind.Arrival))
            && ContractHudAudioPolicy.Fallback(ContractHudAudioClip.NewObjective) == ContractHudAudioClip.ScrapTally
            && ContractHudAudioPolicy.Fallback(ContractHudAudioClip.Click2) == ContractHudAudioClip.ScrapFinish
            && ContractHudAudioPolicy.Fallback(ContractHudAudioClip.Click3) == ContractHudAudioClip.ScrapFinish
            && ContractHudAudioPolicy.Fallback(ContractHudAudioClip.Submit4) == ContractHudAudioClip.ScrapFinish
            && ContractHudAudioPolicy.Fallback(ContractHudAudioClip.Submit5) == ContractHudAudioClip.DecreaseXp
            && ContractHudAudioPolicy.Fallback(ContractHudAudioClip.Scan) == ContractHudAudioClip.Scan,
            "#1684 S10 an unloaded or missing loose clip falls back to the vanilla clip and gain its kind used before");
        check(Near(ContractHudAudioPolicy.EffectiveVolume(ContractHudAudioKind.ObjectiveComplete, .5f), .50f)
            && Near(ContractHudAudioPolicy.EffectiveVolume(ContractHudAudioKind.ObjectiveComplete, 2f), 1f)
            && Near(ContractHudAudioPolicy.EffectiveVolume(ContractHudAudioKind.ObjectiveComplete, .5f, fallback: true), .20f)
            && ContractHudAudioPolicy.EffectiveVolume(ContractHudAudioKind.ObjectiveComplete, 0f) == 0f
            && ContractHudAudioPolicy.EffectiveVolume(ContractHudAudioKind.PityBlink, -1f) == 0f,
            "the bounded master multiplies each cue gain, or its fallback gain, and zero mutes it");

        // #1684 S10: the five loose clips, by the file each loads from ContractAudio/UI beside the DLL.
        int looseClips = 0;
        foreach (ContractHudAudioClip clip in Enum.GetValues(typeof(ContractHudAudioClip)))
            looseClips += ContractHudAudioPolicy.FileName(clip) != null ? 1 : 0;
        check(ContractHudAudioPolicy.FileName(ContractHudAudioClip.NewObjective) == "new_objective_ufx_1.ogg"
                && ContractHudAudioPolicy.FileName(ContractHudAudioClip.Click2) == "ui_click_mx_2.ogg"
                && ContractHudAudioPolicy.FileName(ContractHudAudioClip.Click3) == "ui_click_mx_3.ogg"
                && ContractHudAudioPolicy.FileName(ContractHudAudioClip.Submit4) == "ui_submit_mx_4.ogg"
                && ContractHudAudioPolicy.FileName(ContractHudAudioClip.Submit5) == "ui_submit_mx_5.ogg"
                && ContractHudAudioPolicy.FileName(ContractHudAudioClip.ScrapFinish) == null
                && looseClips == 5
                && Enum.GetValues(typeof(ContractHudAudioClip)).Length == ContractHudAudioPolicy.ClipCount,
            "#1684 S10 each loose clip slot names its file, vanilla slots name none, and the library's table covers every slot");
        bool everyLooseResolves = true;
        string assemblyDir = Path.Combine("profile", "BepInEx", "plugins", "y4ngz-Y4NGZCompany");
        string pluginPath = Path.Combine("profile", "BepInEx", "plugins");
        foreach (ContractHudAudioClip clip in Enum.GetValues(typeof(ContractHudAudioClip)))
        {
            string file = ContractHudAudioPolicy.FileName(clip);
            if (file == null)
                continue;
            string[] candidates = ContractHudAudioPolicy.CandidatePaths(assemblyDir, pluginPath, "game", file);
            bool underUi = candidates.Length == 5;
            foreach (string candidate in candidates)
                underUi &= candidate.Replace('\\', '/').EndsWith("/ContractAudio/UI/" + file, StringComparison.Ordinal);
            everyLooseResolves &= underUi && candidates[0] == Path.Combine(assemblyDir, "ContractAudio", "UI", file)
                && candidates[4] == Path.Combine("game", "ContractAudio", "UI", file);
        }
        check(everyLooseResolves,
            "#1684 S10 every loose clip resolves to ContractAudio/UI/<file>, beside the DLL first and the game folder last, like the typewriter loop");

        // #1684 S10: one step sound per card poll.
        check(ContractHudAudioPolicy.TryStepCue(ContractHudStepCue.Failed, out ContractHudAudioKind failedStep)
                && failedStep == ContractHudAudioKind.ObjectiveFailed
                && ContractHudAudioPolicy.TryStepCue(ContractHudStepCue.Final, out ContractHudAudioKind finalStep)
                && finalStep == ContractHudAudioKind.ObjectiveFinalComplete
                && ContractHudAudioPolicy.TryStepCue(ContractHudStepCue.Intermediate, out ContractHudAudioKind middleStep)
                && middleStep == ContractHudAudioKind.ObjectiveComplete
                && !ContractHudAudioPolicy.TryStepCue(ContractHudStepCue.None, out _),
            "#1684 S10 a failed, final or intermediate step plays its own cue and no step plays none");

        // #1684 S10: "Return to orbit" completing plays nothing, so its checkbox fill animates without the tick.
        var departed = new MoonContractObjective("Return to orbit", 1, 1, key: MoonContractObjective.ReturnObjectiveKey);
        var secured = new MoonContractObjective("Secure the payload", 1, 1, key: "payload.secure");
        check(!ContractHudAudioPolicy.PlaysAdvanceTick(departed) && ContractHudAudioPolicy.PlaysAdvanceTick(secured),
            "#1684 S10 Return to orbit's checkbox fill never plays the advance tick; an ordinary completed step's fill does");

        // #1684 S10 (g): the step click takes turns only when a click plays; a click the cooldown drops keeps its turn.
        var turn = new ContractHudClipAlternation();
        var clickWindow = new ContractHudAudioCooldown();
        var played = new List<ContractHudAudioClip>();
        foreach (double at in new[] { 0d, 1d, 1.2d, 2d })
        {
            ContractHudAudioClip next = turn.Next(ContractHudAudioKind.ObjectiveComplete);
            if (!clickWindow.TryBegin(ContractHudAudioKind.ObjectiveComplete, at, audible: true))
                continue;
            turn.Played(ContractHudAudioKind.ObjectiveComplete);
            played.Add(next);
        }
        turn.Played(ContractHudAudioKind.ObjectiveFinalComplete);
        turn.Played(ContractHudAudioKind.ObjectiveFailed);
        check(played.Count == 3 && played[0] == ContractHudAudioClip.Click2 && played[1] == ContractHudAudioClip.Click3
                && played[2] == ContractHudAudioClip.Click2
                && turn.Next(ContractHudAudioKind.ObjectiveComplete) == ContractHudAudioClip.Click3
                && turn.Next(ContractHudAudioKind.ObjectiveFinalComplete) == ContractHudAudioClip.Submit4,
            "#1684 S10 played step clicks alternate ui_click_mx_2, ui_click_mx_3, ui_click_mx_2; a dropped click and other kinds keep the turn");

        bool visibleAfterHiddenPoll = ContractHudAudioPolicy.TransitionAudible(visibleOnPoll: true, hiddenSinceLastPoll: true);
        bool startedWhileHidden = ContractHudAudioPolicy.TransitionAudible(visibleOnPoll: false, hiddenSinceLastPoll: false);
        check(!visibleAfterHiddenPoll && !startedWhileHidden
            && ContractHudAudioPolicy.TransitionAudible(visibleOnPoll: true, hiddenSinceLastPoll: false),
            "the first visible poll after hidden history is silent; only a continuously visible transition may sound");
        var resumed = new ContractHudAudioCooldown();
        check(!resumed.TryBegin(ContractHudAudioKind.ObjectiveAdvance, 1d, visibleAfterHiddenPoll)
            && !resumed.TryBegin(ContractHudAudioKind.ObjectiveAdvance, 1.2d, visibleAfterHiddenPoll)
            && resumed.TryBegin(ContractHudAudioKind.ObjectiveAdvance, 1.2d, audible: true),
            "a hidden-start advance stays silent after reopening and does not reserve audio for later");

        var cooldown = new ContractHudAudioCooldown();
        check(cooldown.TryBegin(ContractHudAudioKind.Arrival, 0d, audible: true),
            "the first arrival cue plays immediately at time zero");
        check(!cooldown.TryBegin(ContractHudAudioKind.Arrival, .49d, audible: true),
            "per-kind cooldown rejects a repeat just before half a second");
        check(!cooldown.TryBegin(ContractHudAudioKind.ObjectiveAdvance, .149d, audible: true),
            "global cooldown rejects a different kind just before 0.15 seconds");
        check(cooldown.TryBegin(ContractHudAudioKind.ObjectiveAdvance, .15d, audible: true),
            "a different kind starts exactly at the global boundary, independent of arrival's window");
        check(cooldown.TryBegin(ContractHudAudioKind.Arrival, .5d, audible: true),
            "arrival restarts exactly at its own half-second boundary after another kind played");
        check(cooldown.TryBegin(ContractHudAudioKind.ObjectiveAdvance, .65d, audible: true),
            "objective advance restarts exactly at both the per-kind and global boundaries");
        check(!cooldown.TryBegin(ContractHudAudioKind.ObjectiveComplete, .70d, audible: false)
            && !cooldown.TryBegin(ContractHudAudioKind.ObjectiveComplete, .75d, audible: false)
            && cooldown.TryBegin(ContractHudAudioKind.ObjectiveComplete, .80d, audible: true),
            "hidden, disabled, zero-volume or missing-source/clip cues do not defer or extend a window");
        check(!cooldown.TryBegin(ContractHudAudioKind.ObjectiveComplete, 1.29d, audible: true)
            && cooldown.TryBegin(ContractHudAudioKind.ObjectiveComplete, 1.30d, audible: true),
            "suppressed repeats cannot extend the per-kind window beyond the last audible cue");
        check(!cooldown.TryBegin((ContractHudAudioKind)(-1), 2d, audible: true)
            && cooldown.TryBegin(ContractHudAudioKind.PityBlink, 2d, audible: true),
            "invalid cues do not consume the global audio window");

        // #1614 P5: the belt's escalation kinds were appended; the per-kind table must reach every kind.
        var everyKind = new ContractHudAudioCooldown();
        double kindTime = 0d;
        foreach (ContractHudAudioKind kind in Enum.GetValues(typeof(ContractHudAudioKind)))
        {
            check((int)kind >= 0 && (int)kind < ContractHudAudioPolicy.KindCount
                && everyKind.TryBegin(kind, kindTime, audible: true),
                "every audio kind indexes the cooldown table and a fresh cooldown accepts it once: " + kind);
            kindTime += 1d;
        }

        var escalation = new ContractHudAudioCooldown();
        check(escalation.TryBegin(ContractHudAudioKind.EscalationFailed, 0d, audible: true)
            && escalation.TryBegin(ContractHudAudioKind.EscalationArrived, .15d, audible: true)
            && !escalation.TryBegin(ContractHudAudioKind.EscalationArrived, .64d, audible: true)
            && escalation.TryBegin(ContractHudAudioKind.EscalationArrived, .65d, audible: true),
            "the appended escalation kinds are rate-limited like the card's own cues");

        const ContractHudBeltEdges all = ContractHudBeltEdges.LineAdded | ContractHudBeltEdges.Arrived
            | ContractHudBeltEdges.Advanced | ContractHudBeltEdges.Failed;
        check(ContractHudAudioPolicy.TryBeltCue(all, out ContractHudAudioKind first) && first == ContractHudAudioKind.EscalationArrived
            && ContractHudAudioPolicy.TryBeltCue(ContractHudBeltEdges.Advanced | ContractHudBeltEdges.Failed, out ContractHudAudioKind second)
            && second == ContractHudAudioKind.EscalationFailed
            && ContractHudAudioPolicy.TryBeltCue(ContractHudBeltEdges.Advanced, out ContractHudAudioKind third)
            && third == ContractHudAudioKind.EscalationAdvanced,
            "one belt cue per poll: an arrival over a failure over an advance");
        check(!ContractHudAudioPolicy.TryBeltCue(ContractHudBeltEdges.None, out _)
            && !ContractHudAudioPolicy.TryBeltCue(ContractHudBeltEdges.LineAdded, out _),
            "no edge, or a new line alone (the crashed ship's), plays no belt cue");
    }
}
