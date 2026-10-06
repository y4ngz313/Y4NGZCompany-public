using System;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Escalations._Shared;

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
        check(ContractHudAudioPolicy.Clip(ContractHudAudioKind.ObjectiveComplete) == ContractHudAudioClip.ScrapFinish,
            "semantic completion selects vanilla HUD finishAddingToTotalSFX");
        check(ContractHudAudioPolicy.Clip(ContractHudAudioKind.EscalationWarning) == ContractHudAudioClip.WarningFirst,
            "a warning band selects vanilla HUD warningSFX[0]");
        check(ContractHudAudioPolicy.Clip(ContractHudAudioKind.EscalationLethal) == ContractHudAudioClip.WarningFirst,
            "a lethal band selects vanilla HUD warningSFX[0]");
        check(ContractHudAudioPolicy.Clip(ContractHudAudioKind.EscalationCalm) == ContractHudAudioClip.TipFirst,
            "a calm band selects vanilla HUD tipsSFX[0]");
        check(ContractHudAudioPolicy.Clip(ContractHudAudioKind.OptionalReveal) == ContractHudAudioClip.ScrapTally,
            "the OPTIONAL reveal selects vanilla HUD addToScrapTotalSFX");
        check(ContractHudAudioPolicy.Clip(ContractHudAudioKind.PityBlink) == ContractHudAudioClip.TipFirst,
            "the pity-window start selects vanilla HUD tipsSFX[0]");
        check(ContractHudAudioPolicy.Clip((ContractHudAudioKind)(-1)) == ContractHudAudioClip.None,
            "an invalid cue cannot resolve a vanilla HUD clip");

        check(Near(ContractHudAudioPolicy.Gain(ContractHudAudioKind.Arrival), .30f)
            && Near(ContractHudAudioPolicy.Gain(ContractHudAudioKind.ObjectiveAdvance), .25f)
            && Near(ContractHudAudioPolicy.Gain(ContractHudAudioKind.ObjectiveComplete), .40f)
            && Near(ContractHudAudioPolicy.Gain(ContractHudAudioKind.OptionalReveal), .20f)
            && Near(ContractHudAudioPolicy.Gain(ContractHudAudioKind.PityBlink), .18f),
            "HUD events use their distinct vanilla-scan, tally, completion, optional and pity mix levels");
        check(ContractHudAudioPolicy.ForEscalation(EscalationAnnouncementCopyTable.For(
                EscalationAnnouncementKind.CeremonyComplete).Tone) == ContractHudAudioKind.EscalationLethal
            && ContractHudAudioPolicy.ForEscalation(EscalationAnnouncementCopyTable.For(
                EscalationAnnouncementKind.CeremonyRuined).Tone) == ContractHudAudioKind.EscalationCalm
            && ContractHudAudioPolicy.ForEscalation(EscalationAnnouncementCopyTable.For(
                EscalationAnnouncementKind.BlacksiteAborted).Tone) == ContractHudAudioKind.EscalationWarning
            && Near(ContractHudAudioPolicy.Gain(ContractHudAudioKind.EscalationLethal), .55f)
            && Near(ContractHudAudioPolicy.Gain(ContractHudAudioKind.EscalationWarning), .55f)
            && Near(ContractHudAudioPolicy.Gain(ContractHudAudioKind.EscalationCalm), .30f),
            "escalation copy tones choose warning, lethal and calm cues at their actual mix levels");
        check(Near(ContractHudAudioPolicy.EffectiveVolume(ContractHudAudioKind.ObjectiveComplete, .5f), .20f)
            && Near(ContractHudAudioPolicy.EffectiveVolume(ContractHudAudioKind.ObjectiveComplete, 2f), .40f)
            && ContractHudAudioPolicy.EffectiveVolume(ContractHudAudioKind.ObjectiveComplete, 0f) == 0f
            && ContractHudAudioPolicy.EffectiveVolume(ContractHudAudioKind.PityBlink, -1f) == 0f,
            "the bounded master multiplies each cue gain and zero mutes it");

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
        check(!cooldown.TryBegin(ContractHudAudioKind.EscalationWarning, .70d, audible: false)
            && !cooldown.TryBegin(ContractHudAudioKind.EscalationWarning, .75d, audible: false)
            && cooldown.TryBegin(ContractHudAudioKind.EscalationWarning, .80d, audible: true),
            "hidden, disabled, zero-volume or missing-source/clip cues do not defer or extend a window");
        check(!cooldown.TryBegin(ContractHudAudioKind.EscalationWarning, 1.29d, audible: true)
            && cooldown.TryBegin(ContractHudAudioKind.EscalationWarning, 1.30d, audible: true),
            "suppressed repeats cannot extend the per-kind window beyond the last audible cue");
        check(!cooldown.TryBegin((ContractHudAudioKind)(-1), 2d, audible: true)
            && cooldown.TryBegin(ContractHudAudioKind.PityBlink, 2d, audible: true),
            "invalid cues do not consume the global audio window");
    }
}
