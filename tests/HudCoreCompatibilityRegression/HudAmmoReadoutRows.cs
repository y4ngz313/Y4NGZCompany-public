using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

// The ammo readout a HUD ammo row publishes for a theme that draws it (HudAmmoReadout) and the theme's compact claim,
// over the real Core type. Owners are stub GameObjects with Unity's fake null; warnings are counted through Core's log
// seam. Every row starts from ResetForTests. Every message starts with its row id (AR1:) so a failure names its row.
internal static class HudAmmoReadoutRows
{
    internal static void Run(Action<bool, string> check)
    {
        try
        {
            ProtocolNamesTheKinds(check);
            VersionMovesOnlyOnAChange(check);
            MagazineAndMeterClearEachOther(check);
            ValuesClamp(check);
            UnknownMeterKindChangesNothing(check);
            ClearAndClearAmmo(check);
            RepeatedRequestIsANoOp(check);
            SecondLiveOwnerIsRefusedOncePerOwner(check);
            OnlyTheOwnerReleases(check);
            DestroyedOwnerReadsFalseAndIsDropped(check);
            ClaimSurvivesRegisterAndUnregister(check);
            EqualReadingAfterAClearShowsAgain(check);
        }
        finally
        {
            HudAmmoReadout.ResetForTests();
        }
    }

    private static void ProtocolNamesTheKinds(Action<bool, string> check)
    {
        check(HudAmmoReadout.ProtocolVersion == 1, $"AR1: the protocol is version 1 (got {HudAmmoReadout.ProtocolVersion}).");
        check(HudAmmoReadout.KindNone == 0 && HudAmmoReadout.KindMagazine == 1 && HudAmmoReadout.KindRev == 2 && HudAmmoReadout.KindTank == 3,
            "AR1: the kinds are None 0, Magazine 1, Rev 2 and Tank 3.");
        HudAmmoReadout.ResetForTests();
        check(!HudAmmoReadout.HasPublisher && HudAmmoReadout.Version == 0 && !HudAmmoReadout.AmmoShown && !HudAmmoReadout.ThrowableShown
            && !HudAmmoReadout.IsCompactRequested() && HudAmmoReadout.Prompt == null,
            "AR1: the reset state has no publisher, version 0, no rows, no prompt and no claim.");
    }

    private static void VersionMovesOnlyOnAChange(Action<bool, string> check)
    {
        HudAmmoReadout.ResetForTests();
        ExpectMove(check, "AR2", "Register", 1, HudAmmoReadout.Register);
        ExpectMove(check, "AR2", "a second Register", 0, HudAmmoReadout.Register);
        ExpectMove(check, "AR2", "a magazine", 1, () => HudAmmoReadout.PublishMagazine(7, 12, 17, 48));
        ExpectMove(check, "AR2", "the same magazine", 0, () => HudAmmoReadout.PublishMagazine(7, 12, 17, 48));
        ExpectMove(check, "AR2", "another round count", 1, () => HudAmmoReadout.PublishMagazine(7, 11, 17, 48));
        ExpectMove(check, "AR2", "another size", 1, () => HudAmmoReadout.PublishMagazine(7, 11, 30, 48));
        ExpectMove(check, "AR2", "another reserve", 1, () => HudAmmoReadout.PublishMagazine(7, 11, 30, 47));
        ExpectMove(check, "AR2", "another weapon", 1, () => HudAmmoReadout.PublishMagazine(8, 11, 30, 47));
        ExpectMove(check, "AR2", "a meter", 1, () => HudAmmoReadout.PublishMeter(9, HudAmmoReadout.KindRev, 62, 0.62f, null, false));
        ExpectMove(check, "AR2", "the same meter", 0, () => HudAmmoReadout.PublishMeter(9, HudAmmoReadout.KindRev, 62, 0.62f, null, false));
        ExpectMove(check, "AR2", "another percent", 1, () => HudAmmoReadout.PublishMeter(9, HudAmmoReadout.KindRev, 61, 0.62f, null, false));
        ExpectMove(check, "AR2", "another fill", 1, () => HudAmmoReadout.PublishMeter(9, HudAmmoReadout.KindRev, 61, 0.61f, null, false));
        ExpectMove(check, "AR2", "a prompt", 1, () => HudAmmoReadout.PublishMeter(9, HudAmmoReadout.KindRev, 61, 0.61f, "PULL [R]", false));
        ExpectMove(check, "AR2", "an equal prompt in another string", 0,
            () => HudAmmoReadout.PublishMeter(9, HudAmmoReadout.KindRev, 61, 0.61f, new string("PULL [R]".ToCharArray()), false));
        ExpectMove(check, "AR2", "the prompt turning a warning", 1, () => HudAmmoReadout.PublishMeter(9, HudAmmoReadout.KindRev, 61, 0.61f, "PULL [R]", true));
        ExpectMove(check, "AR2", "a tank", 1, () => HudAmmoReadout.PublishMeter(9, HudAmmoReadout.KindTank, 61, 0.61f, "PULL [R]", true));
        ExpectMove(check, "AR2", "the throwable row", 1, () => HudAmmoReadout.PublishThrowable(true));
        ExpectMove(check, "AR2", "the same throwable row", 0, () => HudAmmoReadout.PublishThrowable(true));
        ExpectMove(check, "AR2", "Unregister", 1, HudAmmoReadout.Unregister);
        ExpectMove(check, "AR2", "a second Unregister", 0, HudAmmoReadout.Unregister);

        HudAmmoReadout.ResetForTests();
        var owner = new GameObject("AR2.Owner");
        ExpectMove(check, "AR2", "a claim", 1, () => HudAmmoReadout.RequestCompact(owner));
        ExpectMove(check, "AR2", "a release", 1, () => HudAmmoReadout.ReleaseCompact(owner));
    }

    private static void MagazineAndMeterClearEachOther(Action<bool, string> check)
    {
        HudAmmoReadout.ResetForTests();
        HudAmmoReadout.PublishMeter(3, HudAmmoReadout.KindTank, 40, 0.4f, "EMPTY", true);
        HudAmmoReadout.PublishMagazine(4, 12, 17, 48);
        check(HudAmmoReadout.Kind == HudAmmoReadout.KindMagazine && HudAmmoReadout.AmmoShown && HudAmmoReadout.Weapon == 4
            && HudAmmoReadout.Magazine == 12 && HudAmmoReadout.Size == 17 && HudAmmoReadout.Reserve == 48,
            "AR3: a magazine stores its kind, weapon, rounds, size and reserve.");
        check(HudAmmoReadout.Percent == 0 && HudAmmoReadout.Fill == 0f && HudAmmoReadout.Prompt == null && !HudAmmoReadout.PromptDanger,
            "AR3: a magazine drops the meter's percent, fill and prompt.");

        HudAmmoReadout.PublishMeter(5, HudAmmoReadout.KindRev, 62, 0.62f, "PULL [R]  1/3", true);
        check(HudAmmoReadout.Kind == HudAmmoReadout.KindRev && HudAmmoReadout.Weapon == 5 && HudAmmoReadout.Percent == 62
            && HudAmmoReadout.Fill == 0.62f && HudAmmoReadout.Prompt == "PULL [R]  1/3" && HudAmmoReadout.PromptDanger,
            "AR3: a meter stores its kind, weapon, percent, fill, prompt and warning.");
        check(HudAmmoReadout.Magazine == 0 && HudAmmoReadout.Size == 0 && HudAmmoReadout.Reserve == 0,
            "AR3: a meter drops the magazine's rounds, size and reserve.");
    }

    private static void ValuesClamp(Action<bool, string> check)
    {
        HudAmmoReadout.ResetForTests();
        HudAmmoReadout.PublishMagazine(1, -5, -1, -9);
        check(HudAmmoReadout.Magazine == 0 && HudAmmoReadout.Size == 0 && HudAmmoReadout.Reserve == 0,
            $"AR4: negative rounds, size and reserve read 0 (got {HudAmmoReadout.Magazine}, {HudAmmoReadout.Size}, {HudAmmoReadout.Reserve}).");

        HudAmmoReadout.PublishMeter(1, HudAmmoReadout.KindRev, 150, 2f, "", false);
        check(HudAmmoReadout.Percent == 100 && HudAmmoReadout.Fill == 1f && HudAmmoReadout.Prompt == null,
            $"AR4: the percent clamps to 100, the fill to 1, an empty prompt is none (got {HudAmmoReadout.Percent}, {HudAmmoReadout.Fill}, '{HudAmmoReadout.Prompt}').");
        HudAmmoReadout.PublishMeter(1, HudAmmoReadout.KindRev, -3, -1f, null, false);
        check(HudAmmoReadout.Percent == 0 && HudAmmoReadout.Fill == 0f,
            $"AR4: the percent clamps to 0 and the fill to 0 (got {HudAmmoReadout.Percent}, {HudAmmoReadout.Fill}).");
        HudAmmoReadout.PublishMeter(1, HudAmmoReadout.KindRev, 50, float.NaN, null, false);
        check(HudAmmoReadout.Fill == 0f, $"AR4: a NaN fill reads 0 (got {HudAmmoReadout.Fill}).");
    }

    private static void UnknownMeterKindChangesNothing(Action<bool, string> check)
    {
        HudAmmoReadout.ResetForTests();
        HudAmmoReadout.PublishMagazine(2, 12, 17, 48);
        foreach (int kind in new[] { HudAmmoReadout.KindNone, HudAmmoReadout.KindMagazine, 7, -1 })
        {
            int version = HudAmmoReadout.Version;
            HudAmmoReadout.PublishMeter(3, kind, 62, 0.62f, "PULL", true);
            check(HudAmmoReadout.Version == version && HudAmmoReadout.Kind == HudAmmoReadout.KindMagazine && HudAmmoReadout.Magazine == 12
                && HudAmmoReadout.Weapon == 2 && HudAmmoReadout.Prompt == null,
                $"AR5: a meter of kind {kind} changes nothing (version {version} to {HudAmmoReadout.Version}, kind {HudAmmoReadout.Kind}).");
        }
    }

    private static void ClearAndClearAmmo(Action<bool, string> check)
    {
        HudAmmoReadout.ResetForTests();
        HudAmmoReadout.Register();
        HudAmmoReadout.PublishMeter(3, HudAmmoReadout.KindRev, 62, 0.62f, "PULL", true);
        HudAmmoReadout.PublishThrowable(true);
        HudAmmoReadout.ClearAmmo();
        check(HudAmmoReadout.Kind == HudAmmoReadout.KindNone && !HudAmmoReadout.AmmoShown && HudAmmoReadout.Weapon == 0
            && HudAmmoReadout.Percent == 0 && HudAmmoReadout.Fill == 0f && HudAmmoReadout.Prompt == null && !HudAmmoReadout.PromptDanger,
            "AR6: ClearAmmo leaves no ammo row: kind None, every number 0, no prompt.");
        check(HudAmmoReadout.ThrowableShown && HudAmmoReadout.HasPublisher, "AR6: ClearAmmo keeps the throwable row and the publisher.");
        ExpectMove(check, "AR6", "a second ClearAmmo", 0, HudAmmoReadout.ClearAmmo);

        HudAmmoReadout.PublishMagazine(4, 1, 2, 3);
        HudAmmoReadout.Clear();
        check(!HudAmmoReadout.AmmoShown && !HudAmmoReadout.ThrowableShown && HudAmmoReadout.Magazine == 0 && HudAmmoReadout.HasPublisher,
            "AR6: Clear hides both rows and keeps the publisher.");
        ExpectMove(check, "AR6", "a second Clear", 0, HudAmmoReadout.Clear);
    }

    private static void RepeatedRequestIsANoOp(Action<bool, string> check)
    {
        HudAmmoReadout.ResetForTests();
        var owner = new GameObject("AR7.Owner");
        HudAmmoReadout.RequestCompact(owner);
        int warnings = Debug.Warnings;
        ExpectMove(check, "AR7", "a repeated request", 0, () => HudAmmoReadout.RequestCompact(owner));
        check(HudAmmoReadout.IsCompactRequested() && Debug.Warnings == warnings, "AR7: a repeated request keeps the claim and warns nothing.");
        ExpectMove(check, "AR7", "a null request", 0, () => HudAmmoReadout.RequestCompact(null));
        ExpectMove(check, "AR7", "a null release", 0, () => HudAmmoReadout.ReleaseCompact(null));
        check(HudAmmoReadout.IsCompactRequested() && Debug.Warnings == warnings, "AR7: a null owner neither claims, releases nor warns.");
    }

    private static void SecondLiveOwnerIsRefusedOncePerOwner(Action<bool, string> check)
    {
        HudAmmoReadout.ResetForTests();
        var first = new GameObject("AR8.First");
        var second = new GameObject("AR8.Second");
        var third = new GameObject("AR8.Third");
        HudAmmoReadout.RequestCompact(first);
        int warnings = Debug.Warnings;
        ExpectMove(check, "AR8", "a second live owner's request", 0, () => HudAmmoReadout.RequestCompact(second));
        check(Debug.Warnings == warnings + 1, $"AR8: the refused request warns once (warnings {warnings} to {Debug.Warnings}).");
        HudAmmoReadout.RequestCompact(second);
        check(Debug.Warnings == warnings + 1, $"AR8: the same refused owner asking again warns nothing more (warnings {Debug.Warnings}).");
        HudAmmoReadout.RequestCompact(third);
        check(Debug.Warnings == warnings + 2, $"AR8: another refused owner warns once of its own (warnings {Debug.Warnings}).");

        // The first claim stays: it holds after the refusals, and its own release leaves no claim, so no refused owner took it.
        check(HudAmmoReadout.IsCompactRequested(), "AR8: the first owner keeps the claim through the refusals.");
        HudAmmoReadout.ReleaseCompact(first);
        check(!HudAmmoReadout.IsCompactRequested(), "AR8: the refused owners never held the claim; the first owner did until it released.");
    }

    private static void OnlyTheOwnerReleases(Action<bool, string> check)
    {
        HudAmmoReadout.ResetForTests();
        var owner = new GameObject("AR9.Owner");
        var other = new GameObject("AR9.Other");
        HudAmmoReadout.RequestCompact(owner);
        ExpectMove(check, "AR9", "a release by another object", 0, () => HudAmmoReadout.ReleaseCompact(other));
        check(HudAmmoReadout.IsCompactRequested(), "AR9: a release by another object leaves the claim.");
        ExpectMove(check, "AR9", "the owner's release", 1, () => HudAmmoReadout.ReleaseCompact(owner));
        check(!HudAmmoReadout.IsCompactRequested(), "AR9: the owner's release clears the claim.");
        ExpectMove(check, "AR9", "a second release", 0, () => HudAmmoReadout.ReleaseCompact(owner));
        HudAmmoReadout.RequestCompact(other);
        check(HudAmmoReadout.IsCompactRequested(), "AR9: once released, another owner may claim.");
    }

    private static void DestroyedOwnerReadsFalseAndIsDropped(Action<bool, string> check)
    {
        HudAmmoReadout.ResetForTests();
        var owner = new GameObject("AR10.Owner");
        HudAmmoReadout.RequestCompact(owner);
        UnityEngine.Object.DestroyImmediate(owner);
        int version = HudAmmoReadout.Version;
        check(!HudAmmoReadout.IsCompactRequested() && HudAmmoReadout.Version == version + 1,
            $"AR10: a destroyed owner's claim reads false and its drop moves the version once (version {version} to {HudAmmoReadout.Version}).");
        ExpectMove(check, "AR10", "asking again", 0, () => HudAmmoReadout.IsCompactRequested());

        var dead = new GameObject("AR10.Dead");
        var next = new GameObject("AR10.Next");
        HudAmmoReadout.RequestCompact(dead);
        UnityEngine.Object.DestroyImmediate(dead);
        int warnings = Debug.Warnings;
        ExpectMove(check, "AR10", "a request after the owner died", 1, () => HudAmmoReadout.RequestCompact(next));
        check(HudAmmoReadout.IsCompactRequested() && Debug.Warnings == warnings,
            "AR10: a live owner claims over a destroyed one without a warning.");
        HudAmmoReadout.ReleaseCompact(next);
        var destroyedFirst = new GameObject("AR10.DestroyedFirst");
        UnityEngine.Object.DestroyImmediate(destroyedFirst);
        HudAmmoReadout.RequestCompact(destroyedFirst);
        check(!HudAmmoReadout.IsCompactRequested(), "AR10: a destroyed object cannot claim.");
    }

    private static void ClaimSurvivesRegisterAndUnregister(Action<bool, string> check)
    {
        HudAmmoReadout.ResetForTests();
        var owner = new GameObject("AR11.Owner");
        HudAmmoReadout.RequestCompact(owner);
        HudAmmoReadout.Register();
        check(HudAmmoReadout.HasPublisher && HudAmmoReadout.IsCompactRequested(), "AR11: a claim made before Register survives it.");

        HudAmmoReadout.PublishMagazine(4, 12, 17, 48);
        HudAmmoReadout.PublishThrowable(true);
        ExpectMove(check, "AR11", "Unregister with values", 1, HudAmmoReadout.Unregister);
        check(!HudAmmoReadout.HasPublisher && !HudAmmoReadout.AmmoShown && !HudAmmoReadout.ThrowableShown && HudAmmoReadout.Magazine == 0
            && HudAmmoReadout.Size == 0 && HudAmmoReadout.Reserve == 0 && HudAmmoReadout.Weapon == 0,
            "AR11: Unregister clears every value.");
        check(HudAmmoReadout.IsCompactRequested(), "AR11: Unregister keeps the claim.");
    }

    // A clear is a change, so a reading equal to the one before it is a change again: it shows, and the version moves.
    private static void EqualReadingAfterAClearShowsAgain(Action<bool, string> check)
    {
        HudAmmoReadout.ResetForTests();
        HudAmmoReadout.Register();
        HudAmmoReadout.PublishMagazine(7, 12, 17, 48);
        HudAmmoReadout.Clear();
        check(!HudAmmoReadout.AmmoShown, "AR12: Clear hides the ammo row.");
        ExpectMove(check, "AR12", "the same magazine after Clear", 1, () => HudAmmoReadout.PublishMagazine(7, 12, 17, 48));
        check(ShowsTheMagazine(), "AR12: the same magazine after Clear shows again: kind Magazine, weapon 7, 12 of 17, 48 in reserve.");

        HudAmmoReadout.PublishMagazine(7, 12, 17, 48);
        HudAmmoReadout.ClearAmmo();
        check(!HudAmmoReadout.AmmoShown, "AR12: ClearAmmo hides the ammo row.");
        ExpectMove(check, "AR12", "the same magazine after ClearAmmo", 1, () => HudAmmoReadout.PublishMagazine(7, 12, 17, 48));
        check(ShowsTheMagazine(), "AR12: the same magazine after ClearAmmo shows again: kind Magazine, weapon 7, 12 of 17, 48 in reserve.");

        HudAmmoReadout.PublishThrowable(true);
        HudAmmoReadout.Clear();
        check(!HudAmmoReadout.ThrowableShown, "AR12: Clear hides the throwable row.");
        ExpectMove(check, "AR12", "the throwable row after Clear", 1, () => HudAmmoReadout.PublishThrowable(true));
        check(HudAmmoReadout.ThrowableShown, "AR12: the throwable row after Clear shows again.");

        HudAmmoReadout.PublishMeter(9, HudAmmoReadout.KindRev, 62, 0.62f, null, false);
        HudAmmoReadout.Clear();
        check(!HudAmmoReadout.AmmoShown, "AR12: Clear hides the meter.");
        ExpectMove(check, "AR12", "the same meter after Clear", 1,
            () => HudAmmoReadout.PublishMeter(9, HudAmmoReadout.KindRev, 62, 0.62f, null, false));
        check(HudAmmoReadout.AmmoShown && HudAmmoReadout.Kind == HudAmmoReadout.KindRev && HudAmmoReadout.Weapon == 9
            && HudAmmoReadout.Percent == 62 && HudAmmoReadout.Fill == 0.62f && HudAmmoReadout.Prompt == null && !HudAmmoReadout.PromptDanger,
            "AR12: the same meter after Clear shows again: kind Rev, weapon 9, 62%, fill 0.62, no prompt.");
    }

    private static bool ShowsTheMagazine() =>
        HudAmmoReadout.AmmoShown && HudAmmoReadout.Kind == HudAmmoReadout.KindMagazine && HudAmmoReadout.Weapon == 7
        && HudAmmoReadout.Magazine == 12 && HudAmmoReadout.Size == 17 && HudAmmoReadout.Reserve == 48;

    private static void ExpectMove(Action<bool, string> check, string row, string what, int expected, Action act)
    {
        int before = HudAmmoReadout.Version;
        act();
        int moved = unchecked(HudAmmoReadout.Version - before);
        check(moved == expected, $"{row}: {what} must move the version by {expected} (moved {moved}).");
    }
}
