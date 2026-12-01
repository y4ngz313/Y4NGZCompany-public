using System;
using System.Collections.Generic;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1631 (SB1, group E): the lifecycle rules behind <c>[Visor FX] Show Visor</c>, <c>Visor Cracks</c> and
    /// <c>Clock Format</c>. Drives the production <see cref="VisorRenderSet{T}"/>, <see cref="EnabledHideSet{T}"/>
    /// and <see cref="ClockTextRewrite"/> over fake parts and vanilla clock strings; the Unity renderer lookup,
    /// the revive hook and the TMP text writes are engine-bound and need the game.
    /// </summary>
    internal static class VisorAndClockFormatRows
    {
        internal static void Run(Action<bool, string> assert)
        {
            VisorSettingWinsAndASettledSetWritesNothing(assert);
            VisorOffLeavesTheCracksUntouched(assert);
            RetargetingAfterRespawnRestoresTheOldPartsAndSkipsDestroyedOnes(assert);
            AnOutsideFlagWriteIsCorrectedToTheSetting(assert);
            TwelveToTwentyFourToTwelveRestoresVanillasExactText(assert);
            TwentyFourHourKeepsUpWithVanillaWritesAndLeavesForeignTextAlone(assert);
            OtherOwnersCannotLeaveTheVisorInAStaleState(assert);
        }

        private sealed class Part
        {
            private bool _enabled = true;

            internal bool Enabled
            {
                get
                {
                    EnabledReads++;
                    return _enabled;
                }
                set
                {
                    EnabledWrites++;
                    _enabled = value;
                }
            }

            internal int EnabledReads;
            internal int EnabledWrites;
            private bool _forceRenderingOff;

            internal bool ForceRenderingOff
            {
                get
                {
                    ForceReads++;
                    return _forceRenderingOff;
                }
                set => _forceRenderingOff = value;
            }

            internal int ForceReads;
            internal bool Alive = true;
            internal int Writes;
        }

        private static EnabledHideSet<Part> NewSet() => new EnabledHideSet<Part>(
            part => part.Alive,
            part => part.Enabled,
            (part, enabled) =>
            {
                part.Enabled = enabled;
                part.Writes++;
            });

        private static VisorRenderSet<Part> NewVisorSet() => new VisorRenderSet<Part>(
            part => part.Alive,
            part => part.ForceRenderingOff,
            (part, hidden) =>
            {
                part.ForceRenderingOff = hidden;
                part.Writes++;
            });

        private static void VisorSettingWinsAndASettledSetWritesNothing(Action<bool, string> assert)
        {
            var on = new Part();
            var alreadyHidden = new Part { ForceRenderingOff = true };
            var set = NewVisorSet();
            set.SetTargets(new List<Part> { on, alreadyHidden });

            set.Apply(false);
            assert(on.ForceReads == 0 && alreadyHidden.ForceReads == 0
                && on.Writes == 0 && alreadyHidden.Writes == 0 && !set.Engaged,
                "SB1-E1: Show Visor on before the first hide must read and write no renderer flags.");

            set.Apply(true);
            int writes = on.Writes + alreadyHidden.Writes;
            set.Apply(true);
            set.Apply(true);
            assert(on.ForceRenderingOff && alreadyHidden.ForceRenderingOff && on.Writes + alreadyHidden.Writes == writes && writes == 1,
                "SB1-E1: hiding must force off only the parts that were not suppressed, and a settled set must write nothing more.");

            set.Apply(false);
            assert(!on.ForceRenderingOff && !alreadyHidden.ForceRenderingOff && set.Engaged,
                "SB1-E1: after a hide, Show Visor on must clear force-off on every part and stay engaged.");

            set.Apply(true);
            set.Reset();
            bool cleared = !on.ForceRenderingOff && !alreadyHidden.ForceRenderingOff && !set.Engaged;
            int readsAfterReset = on.ForceReads + alreadyHidden.ForceReads;
            int writesAfterReset = on.Writes + alreadyHidden.Writes;
            set.Apply(false);
            assert(cleared && on.ForceReads + alreadyHidden.ForceReads == readsAfterReset
                && on.Writes + alreadyHidden.Writes == writesAfterReset,
                "SB1-E1: session reset must clear live visor flags and disengage, restoring the zero-access default.");
        }

        // #1882 (R2): Show Visor is the master of the cracks. The driver's decision is VisorCrackHideRule over
        // CracksShown(Show Visor, Visor Cracks) with no crack level; this applies it to the production sets.
        private static void VisorOffLeavesTheCracksUntouched(Action<bool, string> assert)
        {
            var visorPart = new Part();
            var cracksPart = new Part();
            var visor = NewVisorSet();
            var cracks = NewSet();
            visor.SetTargets(new List<Part> { visorPart });
            cracks.SetTargets(new List<Part> { cracksPart });

            // Visor off, cracks row on: vanilla's cracks go with the visor.
            visor.Apply(true);
            cracks.Apply(VisorCrackHideRule.HidesVanilla(VisorCrackHideRule.CracksShown(false, true), 0, false));
            assert(visorPart.ForceRenderingOff && !cracksPart.Enabled && cracks.Active,
                "R2-E2: Show Visor off with Visor Cracks on must hide the vanilla cracks part too.");

            // Visor back on with the cracks row on and no level for our stage: vanilla's part is restored exactly.
            visor.Apply(false);
            cracks.Apply(VisorCrackHideRule.HidesVanilla(VisorCrackHideRule.CracksShown(true, true), 0, false));
            assert(!visorPart.ForceRenderingOff && visorPart.Enabled && cracksPart.Enabled,
                "R2-E2: Show Visor back on with Visor Cracks on must restore the vanilla cracks part exactly.");

            // Cracks off, visor on: the cracks part hides and the visor part is never written; back on restores it.
            cracks.Apply(VisorCrackHideRule.HidesVanilla(VisorCrackHideRule.CracksShown(true, false), 0, false));
            bool cracksHidden = !cracksPart.Enabled && !visorPart.ForceRenderingOff && visorPart.Enabled;
            cracks.Apply(VisorCrackHideRule.HidesVanilla(VisorCrackHideRule.CracksShown(true, true), 0, false));
            assert(cracksHidden && cracksPart.Enabled && !visorPart.ForceRenderingOff && visorPart.Enabled,
                "SB1-E2: Visor Cracks off must hide only the cracks part, and back on must restore it exactly.");

            // Both off: hidden; the cracks row on with the visor still off keeps them hidden.
            visor.Apply(true);
            cracks.Apply(VisorCrackHideRule.HidesVanilla(VisorCrackHideRule.CracksShown(false, false), 0, false));
            cracks.Apply(VisorCrackHideRule.HidesVanilla(VisorCrackHideRule.CracksShown(false, true), 2, true));
            assert(!cracksPart.Enabled, "R2-E2: with Show Visor off, turning Visor Cracks on must leave the cracks hidden.");
            cracks.Apply(false);
            assert(cracksPart.Enabled, "R2-E2: releasing the cracks hide must restore the part.");
        }

        private static void RetargetingAfterRespawnRestoresTheOldPartsAndSkipsDestroyedOnes(Action<bool, string> assert)
        {
            var oldAlive = new Part();
            var oldDestroyed = new Part();
            var set = NewVisorSet();
            set.SetTargets(new List<Part> { oldAlive, oldDestroyed });
            set.Apply(true);

            // The local player controller changes: one old part still lives, one went with its scene.
            oldDestroyed.Alive = false;
            int deadWrites = oldDestroyed.Writes;
            var fresh = new Part();
            set.SetTargets(new List<Part> { fresh });
            assert(!oldAlive.ForceRenderingOff && oldDestroyed.Writes == deadWrites && oldDestroyed.ForceRenderingOff,
                "SB1-E3: a part that left the target list must be restored when it still exists and never written when destroyed.");

            set.Apply(true);
            assert(fresh.ForceRenderingOff && set.Engaged,
                "SB1-E3: the new visor's parts must be hidden on the next apply.");

            fresh.Alive = false;
            int freshWrites = fresh.Writes;
            set.Reset();
            assert(fresh.Writes == freshWrites && !set.Engaged,
                "SB1-E3: session teardown must disengage without writing to destroyed parts.");

            set.SetTargets(null);
            set.Apply(true);
            set.Apply(false);
            var arrivedWhileOn = new Part { ForceRenderingOff = true };
            set.SetTargets(new List<Part> { arrivedWhileOn });
            set.Apply(false);
            assert(!arrivedWhileOn.ForceRenderingOff && set.Engaged,
                "SB1-E3: engagement must survive absent targets and retargeting while Show Visor is on.");
        }

        private static void AnOutsideFlagWriteIsCorrectedToTheSetting(Action<bool, string> assert)
        {
            var part = new Part { ForceRenderingOff = true };
            var set = NewVisorSet();
            set.SetTargets(new List<Part> { part });
            set.Apply(true);

            // A foreign write must be corrected to the setting, not captured as a new baseline.
            part.ForceRenderingOff = false;
            set.Apply(true);
            bool retaken = part.ForceRenderingOff;
            set.Apply(false);
            assert(retaken && !part.ForceRenderingOff,
                "SB1-E4: drift must be hidden again while off, then cleared when Show Visor returns on.");
        }

        private static void OtherOwnersCannotLeaveTheVisorInAStaleState(Action<bool, string> assert)
        {
            foreach (bool ownerCapturesForceOff in new[] { false, true })
            foreach (bool ownerStartsFirst in new[] { false, true })
            foreach (bool ownerReleasesFirst in new[] { false, true })
            {
                var part = new Part();
                var visor = NewVisorSet();
                visor.SetTargets(new List<Part> { part });
                string ordering = $"owner captures force-off={ownerCapturesForceOff}, starts first={ownerStartsFirst}, releases first={ownerReleasesFirst}";

                if (!ownerStartsFirst)
                    visor.Apply(true);

                // Payload/Mainframe capture enabled only; MonitorFocus captures both renderer flags.
                bool ownerSnapshot = part.Enabled;
                bool ownerForceSnapshot = ownerCapturesForceOff && part.ForceRenderingOff;
                part.Enabled = false;
                visor.Apply(true);
                assert(ownerSnapshot && part.ForceRenderingOff,
                    $"SB1-E7: both hides must coexist without poisoning the enabled owner's capture ({ordering}).");

                if (ownerReleasesFirst)
                {
                    part.Enabled = ownerSnapshot;
                    if (ownerCapturesForceOff)
                        part.ForceRenderingOff = ownerForceSnapshot;
                    visor.Apply(true);
                    assert(part.ForceRenderingOff,
                        $"SB1-E7: releasing the other owner must leave Show Visor off effective within one tick ({ordering}).");
                    visor.Apply(false);
                }
                else
                {
                    visor.Apply(false);
                    assert(!part.ForceRenderingOff && part.EnabledWrites == 1,
                        $"SB1-E7: Show Visor on must release only force-off while the enabled owner still holds ({ordering}).");
                    part.Enabled = ownerSnapshot;
                    if (ownerCapturesForceOff)
                        part.ForceRenderingOff = ownerForceSnapshot;
                    visor.Apply(false);
                }

                assert(part.EnabledReads == 1 && part.EnabledWrites == 2,
                    $"SB1-E7: visor hide and reconciliation must never read or write enabled ({ordering}).");
                assert(part.Enabled && !part.ForceRenderingOff && visor.Engaged,
                    $"SB1-E7: after both releases the visor must draw within one tick and stay engaged against stale restores ({ordering}).");
            }
        }

        private static void TwelveToTwentyFourToTwelveRestoresVanillasExactText(Action<bool, string> assert)
        {
            var rewrite = new ClockTextRewrite();
            assert(rewrite.Next("7:42\nAM", ClockFormat.TwelveHour) == null && !rewrite.Pending,
                "SB1-E5: 12 h (the default) must decide no write and hold nothing.");

            string shown = rewrite.Next("7:42\nAM", ClockFormat.TwentyFourHour);
            assert(shown == "07:42" && rewrite.Pending
                && rewrite.Next(shown, ClockFormat.TwentyFourHour) == null,
                "SB1-E5: 24 h must show 07:42 and write nothing while the text is its own.");

            string restored = rewrite.Next(shown, ClockFormat.TwelveHour);
            assert(restored == "7:42\nAM" && !rewrite.Pending
                && rewrite.Next(restored, ClockFormat.TwelveHour) == null,
                "SB1-E5: 24 h back to 12 h must restore vanilla's exact text once, then decide no write.");

            // Vanilla moves to the next minute while 24 h is on: the restore is the new vanilla text, never the stale one.
            rewrite.Next("7:42\nAM", ClockFormat.TwentyFourHour);
            string next = rewrite.Next("7:43\nAM", ClockFormat.TwentyFourHour);
            string back = rewrite.Next(next, ClockFormat.TwelveHour);
            assert(next == "07:43" && back == "7:43\nAM",
                $"SB1-E5: a new vanilla minute under 24 h must be rewritten and restored as itself (got '{next}', '{back}').");
        }

        private static void TwentyFourHourKeepsUpWithVanillaWritesAndLeavesForeignTextAlone(Action<bool, string> assert)
        {
            var rewrite = new ClockTextRewrite();
            // Vanilla's midnight text is assigned on every call; each is rewritten and each restores exactly.
            bool midnight = rewrite.Next("12:00 \n AM", ClockFormat.TwentyFourHour) == "00:00"
                && rewrite.Next("12:00 \n AM", ClockFormat.TwentyFourHour) == "00:00"
                && rewrite.Next("00:00", ClockFormat.TwelveHour) == "12:00 \n AM";
            assert(midnight,
                "SB1-E6: vanilla's >= 24 h text '12:00 \\n AM' must read 00:00 under 24 h and come back exactly under 12 h.");

            string noon = ClockTextFormat.To24Hour("12:30\nPM");
            string afternoon = ClockTextFormat.To24Hour("1:05 PM");
            string lateNight = ClockTextFormat.To24Hour("11:59\nPM");
            string morning = ClockTextFormat.To24Hour("6:00 \n AM");
            assert(noon == "12:30" && afternoon == "13:05" && lateNight == "23:59" && morning == "06:00",
                $"SB1-E6: the 12-hour clock must convert to HH:mm ({noon}, {afternoon}, {lateNight}, {morning}).");

            // Text this rewrite did not produce and cannot read is left alone, and nothing is restored over it.
            var foreign = new ClockTextRewrite();
            foreign.Next("7:42\nAM", ClockFormat.TwentyFourHour);
            bool left = foreign.Next("Mod clock 7", ClockFormat.TwentyFourHour) == null
                && ClockTextFormat.To24Hour("07:42") == null && ClockTextFormat.To24Hour("") == null
                && ClockTextFormat.To24Hour(null) == null && ClockTextFormat.To24Hour("13:00 PM") == null;
            assert(left && !foreign.Pending && foreign.Next("Mod clock 7", ClockFormat.TwelveHour) == null,
                "SB1-E6: text that is not a 12-hour time must be left as it is, and a 12 h switch must not write over it.");
        }
    }
}
