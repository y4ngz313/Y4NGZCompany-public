using System;
using System.Collections.Generic;
using System.IO;
using Y4NGZCompany.ShipSystems.Surveillance;
using static Checks;

// #1741 rows AU: the Unity-free rules behind the mainframe sounds (MainframeAudioPolicy), so the
// playtest defects (typing clips bypassed, overlapping and too frequent cues) are judged on the
// shipped rule code: when a keystroke may click, how many clicks overlap, when the screen sweep
// plays, how long the idle beep waits and which clip folder wins.
internal static class MainframeAudioChecks
{
    internal static void Run()
    {
        TypingFollowsPromptEdits();
        TypingVoiceCap();
        TransitionOnPageKindChange();
        IdleBeepInterval();
        ClipResolutionOrder();
        CalibratedScalarsAndVolumeScaling();
        TransitionSuppressedWhenActionCuePlayed();
    }

    private static void TypingFollowsPromptEdits()
    {
        Check(MainframeAudioPolicy.ShouldStrikeTyping(true, "", "A"), "AU1 an inserted letter must click.");
        Check(MainframeAudioPolicy.ShouldStrikeTyping(true, "AB", "AB7"), "AU1 an inserted digit must click.");
        Check(MainframeAudioPolicy.ShouldStrikeTyping(true, "AB", "AB "), "AU1 an inserted space must click.");
        Check(MainframeAudioPolicy.ShouldStrikeTyping(true, "AB", "A"), "AU1 Backspace deleting a character must click.");

        // Arrows, Enter, Escape, Tab, modifiers and a paste that inserts nothing leave the prompt as it was.
        Check(!MainframeAudioPolicy.ShouldStrikeTyping(true, "AB", "AB"), "AU1 an unchanged prompt must not click.");
        Check(!MainframeAudioPolicy.ShouldStrikeTyping(true, "", ""), "AU1 an empty prompt left empty must not click.");

        Check(!MainframeAudioPolicy.ShouldStrikeTyping(false, "", "A"), "AU1 a non-local session must never click.");
        Check(!MainframeAudioPolicy.ShouldStrikeTyping(false, "AB", "A"), "AU1 a non-local Backspace must never click.");
        Pass("AU1", "typing clicks only on a real prompt edit (insert or delete) in the local session");
    }

    private static void TypingVoiceCap()
    {
        var gate = new MainframeTypingVoiceGate();
        int voice;

        Check(gate.TryStrike(0.0, out voice) && voice == 0, $"AU2 the first strike must take voice 0, got {voice}.");
        Check(!gate.TryStrike(0.02, out voice), "AU2 a strike 20 ms after the last must be rejected.");
        Check(gate.TryStrike(0.05, out voice) && voice == 1, $"AU2 the strike at 0.05 s must take voice 1, got {voice}.");
        Check(gate.TryStrike(0.10, out voice) && voice == 0, $"AU2 the strike at 0.10 s must steal voice 0, got {voice}.");
        Check(gate.TryStrike(0.15, out voice) && voice == 1, $"AU2 the strike at 0.15 s must steal voice 1, got {voice}.");

        // After an accepted strike at t=0, 44 ms is inside the 45 ms gate and exactly 45 ms is outside it.
        var boundary = new MainframeTypingVoiceGate();
        Check(boundary.TryStrike(0.0, out voice), "AU2 the first boundary strike must be accepted.");
        Check(!boundary.TryStrike(0.044, out voice), "AU2 a strike at 44 ms must be rejected.");
        Check(boundary.TryStrike(0.045, out voice) && voice == 1,
            $"AU2 a strike exactly 45 ms after the last accepted one must be accepted, got voice {voice}.");

        // A hammered key never uses a third voice and never starts clicks closer than the gate.
        var burst = new MainframeTypingVoiceGate();
        double lastAccepted = double.NegativeInfinity;
        int accepted = 0;
        for (int step = 0; step <= 1000; step++)
        {
            double now = step * 0.005;
            if (!burst.TryStrike(now, out voice))
                continue;
            Check(voice >= 0 && voice < MainframeAudioPolicy.TypingVoiceCount, $"AU2 voice {voice} is outside the ring.");
            Check(now - lastAccepted >= MainframeAudioPolicy.TypingMinIntervalSeconds, $"AU2 accepted strikes at {lastAccepted} and {now} are closer than the gate.");
            lastAccepted = now;
            accepted++;
        }

        // 5 s of a key held at 200 Hz: at most one click per 45 ms.
        Check(accepted <= 5.0 / MainframeAudioPolicy.TypingMinIntervalSeconds + 1, $"AU2 {accepted} clicks in 5 s exceeds the gate rate.");
        Check(MainframeAudioPolicy.TypingVoiceCount == 2 && MainframeAudioPolicy.TypingVolume == 0.14f,
            "AU2 the ring is 2 voices at calibrated volume 0.14.");
        Pass("AU2", "45 ms gate, two-voice ring (0,1,0,1) and the exact-interval boundary hold");
    }

    private static void TransitionOnPageKindChange()
    {
        Check(MainframeAudioPolicy.ShouldPlayTransition(null, MainframeTerminalPage.Boot), "AU3 the first page of a session must play.");
        Check(MainframeAudioPolicy.ShouldPlayTransition(MainframeTerminalPage.Boot, MainframeTerminalPage.Locked), "AU3 Boot to Locked must play.");
        Check(MainframeAudioPolicy.ShouldPlayTransition(MainframeTerminalPage.Locked, MainframeTerminalPage.Game), "AU3 Locked to Game must play.");
        Check(!MainframeAudioPolicy.ShouldPlayTransition(MainframeTerminalPage.Game, MainframeTerminalPage.Game),
            "AU3 a version bump of the same Game page must not play.");
        Check(MainframeAudioPolicy.ShouldPlayTransition(MainframeTerminalPage.Game, MainframeTerminalPage.Menu), "AU3 Game to Menu must play.");
        Check(MainframeAudioPolicy.ShouldPlayTransition(MainframeTerminalPage.Menu, MainframeTerminalPage.Result), "AU3 Menu to Result must play.");
        Check(!MainframeAudioPolicy.ShouldPlayTransition(MainframeTerminalPage.Result, MainframeTerminalPage.Result),
            "AU3 a repeated Result page must not play.");
        Pass("AU3", "the screen sweep plays on a page-kind change and a session's first page, not on a repeat");
    }

    private static void IdleBeepInterval()
    {
        Check(MainframeAudioPolicy.NextIdleBeepDelay(0f) == 20f, "AU4 unit 0 must give 20 s.");
        Check(MainframeAudioPolicy.NextIdleBeepDelay(1f) == 40f, "AU4 unit 1 must give 40 s.");
        Check(MainframeAudioPolicy.NextIdleBeepDelay(0.5f) == 30f, "AU4 unit 0.5 must give 30 s.");
        Check(MainframeAudioPolicy.NextIdleBeepDelay(-3f) == 20f, "AU4 a negative unit must clamp to 20 s.");
        Check(MainframeAudioPolicy.NextIdleBeepDelay(7f) == 40f, "AU4 a unit above 1 must clamp to 40 s.");
        Pass("AU4", "idle beep waits 20-40 s and clamps out-of-range input");
    }

    private static void ClipResolutionOrder()
    {
        Check(MainframeAudioPolicy.PickTypingSource(3, true) == MainframeTypingSource.Bundled, "AU5 three bundled clips must win over vanilla.");
        Check(MainframeAudioPolicy.PickTypingSource(1, true) == MainframeTypingSource.Bundled, "AU5 one bundled clip must win over vanilla.");
        Check(MainframeAudioPolicy.PickTypingSource(0, true) == MainframeTypingSource.Vanilla, "AU5 no bundled clip must fall back to vanilla.");
        Check(MainframeAudioPolicy.PickTypingSource(0, false) == MainframeTypingSource.None, "AU5 no clip at all must be silent.");

        string cctv = Path.Combine("plugins", "y4ngz-LethalCCTV");
        string company = Path.Combine("plugins", "Y4NGZ313-Contracted");
        string pluginPath = "plugins";
        IReadOnlyList<string> roots = MainframeAudioPolicy.MainframeClipSearchRoots(cctv, company, pluginPath, "game");
        string cctvRoot = Path.Combine(cctv, "ContractAudio", "Mainframe");
        string contractedPluginRoot = Path.Combine(pluginPath, "Contracted", "ContractAudio", "Mainframe");
        string companyRoot = Path.Combine(company, "ContractAudio", "Mainframe");

        Check(roots.Count > 0 && roots[0] == cctvRoot, $"AU5 LethalCCTV's own folder must be probed first, got '{(roots.Count > 0 ? roots[0] : "<none>")}'.");
        int companyIndex = IndexOf(roots, companyRoot);
        int contractedIndex = IndexOf(roots, contractedPluginRoot);
        Check(companyIndex > 0 && contractedIndex > companyIndex,
            $"AU5 the company folder ({companyIndex}) and the Contracted plugin root ({contractedIndex}) must follow LethalCCTV's, in that order.");
        Check(IndexOf(roots, Path.Combine("game", "ContractAudio", "Mainframe")) == roots.Count - 1,
            "AU5 the app-base root must stay last.");

        IReadOnlyList<string> skipped = MainframeAudioPolicy.MainframeClipSearchRoots(null, "", pluginPath, null);
        Check(skipped.Count == 4 && skipped[0] == contractedPluginRoot,
            $"AU5 null or empty directories must be skipped, got {skipped.Count} roots starting '{(skipped.Count > 0 ? skipped[0] : "<none>")}'.");
        Pass("AU5", "bundled Type_0x win over vanilla Key1; LethalCCTV's folder is probed before the Contracted roots");
    }

    private static void CalibratedScalarsAndVolumeScaling()
    {
        const float tol = 0.0001f;
        Check(Math.Abs(MainframeAudioPolicy.ScreenTransitionVolume - 0.12f) < tol, "AU6 ScreenTransitionVolume must be calibrated to 0.12.");
        Check(Math.Abs(MainframeAudioPolicy.PowerOffVolume - 0.12f) < tol, "AU6 PowerOffVolume must be calibrated to 0.12.");
        Check(Math.Abs(MainframeAudioPolicy.NavigateVolume - 0.06f) < tol, "AU6 NavigateVolume must be calibrated to 0.06.");
        Check(Math.Abs(MainframeAudioPolicy.SelectVolume - 0.08f) < tol, "AU6 SelectVolume must be calibrated to 0.08.");
        Check(Math.Abs(MainframeAudioPolicy.HackStartVolume - 0.10f) < tol, "AU6 HackStartVolume must be calibrated to 0.10.");
        Check(Math.Abs(MainframeAudioPolicy.HackProgressVolume - 0.08f) < tol, "AU6 HackProgressVolume must be calibrated to 0.08.");
        Check(Math.Abs(MainframeAudioPolicy.HackSuccessVolume - 0.10f) < tol, "AU6 HackSuccessVolume must be calibrated to 0.10.");
        Check(Math.Abs(MainframeAudioPolicy.HackFailVolume - 0.09f) < tol, "AU6 HackFailVolume must be calibrated to 0.09.");
        Check(Math.Abs(MainframeAudioPolicy.IdleBeepVolume - 0.04f) < tol, "AU6 IdleBeepVolume must be calibrated to 0.04.");
        Check(Math.Abs(MainframeAudioPolicy.FanLoopVolume - 0.045f) < tol, "AU6 FanLoopVolume must be calibrated to 0.045.");
        Check(Math.Abs(MainframeAudioPolicy.TypingVolume - 0.14f) < tol, "AU6 TypingVolume must be calibrated to 0.14.");

        Check(MainframeAudioPolicy.ScaleVolume(MainframeAudioPolicy.HackSuccessVolume, 0f) == 0f,
            "AU6 volume multiplier 0 must silence playback.");
        Check(Math.Abs(MainframeAudioPolicy.ScaleVolume(MainframeAudioPolicy.ScreenTransitionVolume, 1f) - 0.12f) < tol,
            "AU6 volume multiplier 1 must preserve base scalar.");
        Check(Math.Abs(MainframeAudioPolicy.ScaleVolume(MainframeAudioPolicy.ScreenTransitionVolume, 2f) - 0.24f) < tol,
            "AU6 volume multiplier 2 must double base scalar.");
        Check(Math.Abs(MainframeAudioPolicy.ScaleVolume(MainframeAudioPolicy.ScreenTransitionVolume, 5f) - 0.24f) < tol,
            "AU6 volume multiplier above MaxVolumeSetting (2.0) must clamp to 2.0.");
        Check(MainframeAudioPolicy.ScaleVolume(0.8f, 2f) == 1f,
            "AU6 scaled volume must clamp at 1.0.");
        Check(MainframeAudioPolicy.ScaleVolume(0.12f, -1f) == 0f,
            "AU6 negative volume multiplier must clamp to 0.");
        Check(MainframeAudioPolicy.ScaleVolume(0.12f, float.NaN) == 0f,
            "AU6 NaN multiplier must fail silent.");
        Pass("AU6", "calibrated mainframe scalars and Mainframe Audio Volume [0, 2] scaling hold");
    }

    private static void TransitionSuppressedWhenActionCuePlayed()
    {
        Check(!MainframeAudioPolicy.ShouldPlayTransition(
                MainframeTerminalPage.Locked, MainframeTerminalPage.Game, actionCuePlayedThisFrame: true),
            "AU7 HackStart frame must suppress same-frame Screen_Transition on Locked -> Game.");
        Check(!MainframeAudioPolicy.ShouldPlayTransition(
                MainframeTerminalPage.Game, MainframeTerminalPage.Menu, actionCuePlayedThisFrame: true),
            "AU7 HackSuccess frame must suppress same-frame Screen_Transition on Game -> Menu.");
        Check(!MainframeAudioPolicy.ShouldPlayTransition(
                MainframeTerminalPage.Game, MainframeTerminalPage.Result, actionCuePlayedThisFrame: true),
            "AU7 HackFail/LockedOut frame must suppress same-frame Screen_Transition on Game -> Result.");
        Check(!MainframeAudioPolicy.ShouldPlayTransition(
                MainframeTerminalPage.Menu, MainframeTerminalPage.Help, actionCuePlayedThisFrame: true),
            "AU7 SubmitTyped Select frame must suppress same-frame Screen_Transition on Menu -> Help.");
        Check(MainframeAudioPolicy.ShouldPlayTransition(
                MainframeTerminalPage.Boot, MainframeTerminalPage.Locked, actionCuePlayedThisFrame: false),
            "AU7 page change with no same-frame action cue must still play Screen_Transition.");
        Pass("AU7", "same-frame action cues suppress duplicate Screen_Transition sweeps");
    }

    private static int IndexOf(IReadOnlyList<string> list, string value)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i], value, StringComparison.Ordinal))
                return i;
        }

        return -1;
    }

    private static void Pass(string row, string text) => Console.WriteLine($"PASS {row} {text}");
}
