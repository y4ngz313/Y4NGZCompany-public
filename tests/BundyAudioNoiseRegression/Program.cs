using System;
using Y4NGZCompany.Escalations.Bundy;
using static TestRun;

class Program
{
    static void Row(bool ok, string label)
    {
        if (ok)
            Pass(label);
        else
            Fail(label);
    }

    static void Range(BundyAudioCue cue, bool isVocal, float expected) =>
        Row(BundyAudioNoiseRules.NoiseRange(cue, isVocal) == expected,
            $"NoiseRange({cue},{(isVocal ? "true" : "false")})=={expected}");

    static int Main()
    {
        Range(BundyAudioCue.DoorKick, false, 0f);
        Range(BundyAudioCue.DoorBreakaway, false, 0f);
        Range(BundyAudioCue.DoorLand, false, 0f);
        Row(BundyAudioNoiseRules.NoiseRange(BundyAudioCue.DoorKick, true) == 0f &&
            BundyAudioNoiseRules.NoiseRange(BundyAudioCue.DoorBreakaway, true) == 0f &&
            BundyAudioNoiseRules.NoiseRange(BundyAudioCue.DoorLand, true) == 0f,
            "door cues raise no noise even when flagged vocal");

        BundyAudioCue[] loud =
        {
            BundyAudioCue.Throw,
            BundyAudioCue.ChainsawBasicAttack,
            BundyAudioCue.ChainsawFinisherDamage,
            BundyAudioCue.ChainsawRev,
            BundyAudioCue.ChainsawPullStart,
            BundyAudioCue.ChainsawWallImpact,
            BundyAudioCue.PlayerHit,
        };
        foreach (BundyAudioCue cue in loud)
            Range(cue, false, 18f);

        Range(BundyAudioCue.AttackVocal, true, 18f);
        Range(BundyAudioCue.Grunt, true, 18f);

        BundyAudioCue[] quiet =
        {
            BundyAudioCue.Punch,
            BundyAudioCue.Blood,
            BundyAudioCue.SawWhoosh,
            BundyAudioCue.FinisherGoreImpact,
            BundyAudioCue.ChainsawIdle,
        };
        foreach (BundyAudioCue cue in quiet)
            Range(cue, false, 8f);

        bool sweepOk = true;
        string sweepBad = "";
        foreach (BundyAudioCue cue in Enum.GetValues(typeof(BundyAudioCue)))
        {
            if (cue == BundyAudioCue.DoorKick || cue == BundyAudioCue.DoorBreakaway || cue == BundyAudioCue.DoorLand)
                continue;

            float range = BundyAudioNoiseRules.NoiseRange(cue, false);
            if (range != 8f && range != 18f)
            {
                sweepOk = false;
                sweepBad += " " + cue + "=" + range;
            }
        }

        Row(sweepOk, "every non-door cue raises 8 or 18 metres, never 0" + sweepBad);
        Row((int)BundyAudioCue.DoorKick == 31 && (int)BundyAudioCue.DoorBreakaway == 32 && (int)BundyAudioCue.DoorLand == 33 &&
            (BundyAudioCue)31 == BundyAudioCue.DoorKick && (BundyAudioCue)32 == BundyAudioCue.DoorBreakaway && (BundyAudioCue)33 == BundyAudioCue.DoorLand,
            "wire ids 31,32,33 are DoorKick, DoorBreakaway, DoorLand");

        return Exit("Bundy audio noise");
    }
}
