using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

// The typing tick of the Immersive contract card's print (VisorTypingTicks): one tick per character that appears, at most one per 45 ms,
// none while the count stays, shrinks or the card is not heard, and a different one of the 13 sounds each time. Every row runs the
// limiter on a fake sound out; the last runs the real card's print timeline through it. Every message starts with its row id (TT-n:).
internal static class VisorTypingTickRows
{
    internal static void Run(Action<bool, string> check)
    {
        OneTickPerNewCharacter(check);
        TicksAreSpacedByTheGap(check);
        NoImmediateRepeat(check);
        PauseAndEndStaySilent(check);
        NewPrintStartsOver(check);
        HiddenCardNeverTicksLate(check);
        HeardNeedsEveryTerm(check);
        DeadPlayBreaksNothing(check);
        PrintTimelineTicksOnlyInItsRuns(check);
    }

    private static void OneTickPerNewCharacter(Action<bool, string> check)
    {
        var sound = new FakeOut();
        var ticks = new VisorTypingTicks(true);
        bool all = true;
        for (int count = 1; count <= 10; count++)
            all &= ticks.Step(sound, count * 0.1f, count, true, (count * 0.37f) % 1f);
        int played = sound.Sounds.Count;
        bool same = !ticks.Step(sound, 1.5f, 10, true, 0.5f) && !ticks.Step(sound, 2f, 10, true, 0.5f);
        bool tick = sound.OnlyTickVoice && sound.AllContractTicks;
        check(all && played == 10 && same && sound.Sounds.Count == 10 && tick,
            $"TT-1: each new character ticks once, on the tick voice, with one of the 13 contract ticks: 10 characters 100 ms apart played {played} (every step true {all}); a count that stays plays nothing more ({sound.Sounds.Count}); tick voice only {sound.OnlyTickVoice}, contract ticks only {sound.AllContractTicks}.");
    }

    // 45 ms: two characters 20 ms apart tick once, 50 ms apart twice; the character inside the gap is not queued and the next one after it ticks.
    private static void TicksAreSpacedByTheGap(Action<bool, string> check)
    {
        var close = new FakeOut();
        var closeTicks = new VisorTypingTicks(true);
        closeTicks.Step(close, 0f, 1, true, 0.1f);
        closeTicks.Step(close, 0.02f, 2, true, 0.2f);
        closeTicks.Step(close, 0.1f, 2, true, 0.3f);

        var apart = new FakeOut();
        var apartTicks = new VisorTypingTicks(true);
        apartTicks.Step(apart, 0f, 1, true, 0.1f);
        apartTicks.Step(apart, 0.05f, 2, true, 0.2f);

        var run = new FakeOut();
        var runTicks = new VisorTypingTicks(true);
        runTicks.Step(run, 0f, 1, true, 0.1f);
        runTicks.Step(run, 0.02f, 2, true, 0.2f);
        runTicks.Step(run, 0.04f, 3, true, 0.3f);
        runTicks.Step(run, 0.06f, 4, true, 0.4f);

        check(close.Sounds.Count == 1 && apart.Sounds.Count == 2 && run.Sounds.Count == 2 && VisorTypingTicks.MinGapSeconds == 0.045f,
            $"TT-2: at most one tick per 45 ms: characters 20 ms apart tick once ({close.Sounds.Count}) and the one inside the gap is not played later; 50 ms apart tick twice ({apart.Sounds.Count}); characters at 0, 20, 40 and 60 ms tick at 0 and 60 ms ({run.Sounds.Count}).");
    }

    private static void NoImmediateRepeat(Action<bool, string> check)
    {
        // A drawn sequence, then one constant draw.
        var drawn = new FakeOut();
        var drawnTicks = new VisorTypingTicks(true);
        uint seed = 12345u;
        for (int count = 1; count <= 200; count++)
        {
            seed = seed * 1664525u + 1013904223u;
            drawnTicks.Step(drawn, count * 0.05f, count, true, (seed >> 8) / 16777216f);
        }

        var fixedDraw = new FakeOut();
        var fixedTicks = new VisorTypingTicks(true);
        for (int count = 1; count <= 200; count++)
            fixedTicks.Step(fixedDraw, count * 0.05f, count, true, 0.5f);

        bool repeats = HasRepeat(drawn.Sounds) || HasRepeat(fixedDraw.Sounds);
        var seen = new HashSet<HudSound>(drawn.Sounds);

        // Every previous index and every draw from 0 to 1 gives an index in range other than the previous one.
        bool indexes = true;
        for (int previous = -1; previous < HudSounds.ContractTickCount; previous++)
        {
            var reached = new HashSet<int>();
            for (int step = 0; step <= 64; step++)
            {
                int index = VisorTypingTicks.ContractIndex(previous, step / 64f);
                indexes &= index >= 0 && index < HudSounds.ContractTickCount && index != previous;
                reached.Add(index);
            }

            indexes &= reached.Count == (previous < 0 ? HudSounds.ContractTickCount : HudSounds.ContractTickCount - 1);
        }

        check(drawn.Sounds.Count == 200 && fixedDraw.Sounds.Count == 200 && !repeats && seen.Count == HudSounds.ContractTickCount && indexes,
            $"TT-3: over 200 ticks no tick follows itself, for drawn and for constant draws, all 13 sounds come up ({seen.Count}), and every draw from 0 to 1 after every previous index gives another index in range (played {drawn.Sounds.Count}/{fixedDraw.Sounds.Count}, repeats {repeats}, indexes {indexes}).");
    }

    // The pause between the title and the lines and the time after the print hold the count: nothing plays.
    private static void PauseAndEndStaySilent(Action<bool, string> check)
    {
        var sound = new FakeOut();
        var ticks = new VisorTypingTicks(true);
        for (int count = 1; count <= 5; count++)
            ticks.Step(sound, count * 0.05f, count, true, 0.2f);
        int title = sound.Sounds.Count;
        for (int frame = 0; frame < 60; frame++)
            ticks.Step(sound, 0.6f + frame / 60f, 5, true, 0.2f);
        int afterPause = sound.Sounds.Count;
        for (int count = 6; count <= 10; count++)
            ticks.Step(sound, 1.6f + count * 0.05f, count, true, 0.4f);
        int lines = sound.Sounds.Count - afterPause;
        int beforeEnd = sound.Sounds.Count;
        for (int frame = 0; frame < 60; frame++)
            ticks.Step(sound, 3f + frame / 60f, 10, true, 0.4f);
        check(title == 5 && afterPause == 5 && lines == 5 && sound.Sounds.Count == beforeEnd,
            $"TT-4: the pause between the title and the lines and the time after the print are silent: {title} title ticks, {afterPause - title} in a second of pause, {lines} line ticks, {sound.Sounds.Count - beforeEnd} in a second after the print.");
    }

    private static void NewPrintStartsOver(Action<bool, string> check)
    {
        var sound = new FakeOut();
        var ticks = new VisorTypingTicks(true);
        ticks.Step(sound, 0f, 1, true, 0.1f);
        ticks.Step(sound, 0.05f, 2, true, 0.2f);
        ticks.Step(sound, 0.06f, 0, true, 0.3f);
        bool afterShrink = ticks.Step(sound, 0.065f, 1, true, 0.4f);
        ticks.Reset();
        bool afterReset = ticks.Step(sound, 0.066f, 1, true, 0.5f);
        ticks.Follow(8);
        bool followed = ticks.Step(sound, 0.2f, 8, true, 0.6f);
        bool next = ticks.Step(sound, 0.3f, 9, true, 0.7f);
        check(afterShrink && afterReset && !followed && next && sound.Sounds.Count == 5,
            $"TT-5: a count that shrinks, or a Reset, starts a new print whose first character ticks at once, inside the old gap (after shrink {afterShrink}, after Reset {afterReset}); Follow moves the count without a tick ({followed}) and the next character ticks ({next}).");
    }

    // Characters printed while the card is not heard never tick later, and the next character after it is heard ticks.
    private static void HiddenCardNeverTicksLate(Action<bool, string> check)
    {
        var sound = new FakeOut();
        var ticks = new VisorTypingTicks(true);
        bool anyHidden = false;
        for (int count = 1; count <= 5; count++)
            anyHidden |= ticks.Step(sound, count * 0.1f, count, false, 0.3f);
        bool again = ticks.Step(sound, 0.6f, 5, true, 0.3f);
        bool next = ticks.Step(sound, 0.7f, 6, true, 0.3f);
        check(!anyHidden && !again && next && sound.Sounds.Count == 1,
            $"TT-6: five characters printed while the card is not heard play nothing ({anyHidden}), none ticks late when it is heard again with the same count ({again}), and the next new character ticks ({next}; {sound.Sounds.Count} played).");
    }

    // The card is heard only when it is drawn, the gameplay HUD shows and the dropout is not gone: each term alone silences it.
    private static void HeardNeedsEveryTerm(Action<bool, string> check)
    {
        bool heard = VisorTypingTicks.Heard(true, true, false);
        bool notDrawn = VisorTypingTicks.Heard(false, true, false);
        bool hudHidden = VisorTypingTicks.Heard(true, false, false);
        bool gone = VisorTypingTicks.Heard(true, true, true);
        bool none = VisorTypingTicks.Heard(false, false, true);

        var sound = new FakeOut();
        var ticks = new VisorTypingTicks(true);
        int count = 0;
        bool played = false;
        played |= ticks.Step(sound, 0.1f * ++count, count, notDrawn, 0.3f);
        played |= ticks.Step(sound, 0.1f * ++count, count, hudHidden, 0.3f);
        played |= ticks.Step(sound, 0.1f * ++count, count, gone, 0.3f);
        played |= ticks.Step(sound, 0.1f * ++count, count, none, 0.3f);
        bool late = ticks.Step(sound, 0.1f * count + 0.1f, count, heard, 0.3f);
        check(heard && !notDrawn && !hudHidden && !gone && !none && !played && !late && sound.Sounds.Count == 0,
            $"TT-7: heard only when the card is drawn, the HUD shows and the dropout is not gone; a card not drawn ({notDrawn}), a hidden HUD ({hudHidden}) and a gone dropout ({gone}) each play nothing as the count grows ({played}) and no tick comes late when heard again ({late}).");
    }

    private static void DeadPlayBreaksNothing(Action<bool, string> check)
    {
        var sound = new FakeOut { Accept = false };
        var ticks = new VisorTypingTicks(true);
        bool failed = ticks.Step(sound, 0f, 1, true, 0.1f);
        bool failedAgain = ticks.Step(sound, 0.01f, 2, true, 0.2f);
        int asked = sound.Calls;
        sound.Accept = true;
        bool recovered = ticks.Step(sound, 0.02f, 3, true, 0.3f);
        bool moonFailed = new VisorTypingTicks(false).Step(new FakeOut { Accept = false }, 0f, 1, true);
        check(!failed && !failedAgain && asked == 2 && recovered && sound.Sounds.Count == 1 && !moonFailed,
            $"TT-8: a Play that returns false (clip not loaded, driver not built) is a step that plays nothing and breaks nothing, for either card ({failed}, {failedAgain}, {moonFailed}); it does not start the gap, so the next character ticks as soon as the sound plays ({recovered}).");
    }

    // The real card's print (a 14 letter title, a 17 letter row) at 60 frames a second through the limiter, as the renderer steps it:
    // the title prints from 0.05 to 0.55 s, the pause holds to 1.05 s and the row prints to 1.65 s.
    private static void PrintTimelineTicksOnlyInItsRuns(Action<bool, string> check)
    {
        var card = new VisorContractCardModel();
        card.SetAdvance(0.8f);
        card.Set("DATA RETRIEVAL", new[] { new HudCheckRow("Locate the laptop", HudCheckState.Open) }, "Locate the laptop", null, 0, 0, "04:12",
            false, default, null, null, true);
        card.Intro();

        var sound = new FakeOut();
        var ticks = new VisorTypingTicks(true);
        int previous = 0;
        int title = 0;
        int lines = 0;
        int outside = 0;
        bool onGrowth = true;
        bool spaced = true;
        float last = float.NegativeInfinity;
        for (int frame = 0; frame <= 150; frame++)
        {
            float t = frame / 60f;
            VisorContractFrame f = card.At(t);
            int count = f.TitleChars + f.Printed;
            int before = sound.Sounds.Count;
            ticks.Step(sound, t, count, true, (frame * 0.173f) % 1f);
            if (sound.Sounds.Count > before)
            {
                onGrowth &= count > previous;
                spaced &= t - last >= VisorTypingTicks.MinGapSeconds - 1e-4f;
                last = t;
                if (t >= 0.05f && t <= 0.56f)
                    title++;
                else if (t >= 1.05f && t <= 1.67f)
                    lines++;
                else
                    outside++;
            }

            previous = count;
            if (f.Settled)
                card.Settle();
        }

        check(title >= 6 && lines >= 6 && outside == 0 && onGrowth && spaced && sound.Sounds.Count == title + lines,
            $"TT-9: the real card's print through the limiter ticks only inside its two runs: {title} ticks while the title prints (0.05 to 0.55 s), {lines} while the row prints (1.05 to 1.65 s), {outside} in the pause, before the print and after it; every tick on a frame where the count grew ({onGrowth}) and 45 ms from the one before ({spaced}).");
    }

    private static bool HasRepeat(List<HudSound> sounds)
    {
        for (int i = 1; i < sounds.Count; i++)
        {
            if (sounds[i] == sounds[i - 1])
                return true;
        }

        return false;
    }

    // The sound out as a row sees it: what PlayOneShot was asked for, accepted or not.
    private sealed class FakeOut : IHudSoundOut
    {
        internal readonly List<HudSound> Sounds = new List<HudSound>();
        internal bool Accept = true;
        internal int Calls;
        internal bool OnlyTickVoice = true;

        internal bool AllContractTicks
        {
            get
            {
                foreach (HudSound sound in Sounds)
                {
                    if (sound < HudSound.ContractTick01 || sound > HudSound.ContractTick13)
                        return false;
                }

                return true;
            }
        }

        public bool Play(HudVoice voice, HudSound sound, bool loop) => false;

        public bool PlayOneShot(HudVoice voice, HudSound sound)
        {
            Calls++;
            OnlyTickVoice &= voice == HudVoice.Tick;
            if (!Accept)
                return false;
            Sounds.Add(sound);
            return true;
        }

        public void SetGain(HudVoice voice, float gain)
        {
        }

        public void Stop(HudVoice voice)
        {
        }

        public bool TryHeard(HudVoice voice, out int samples, out int length)
        {
            samples = length = 0;
            return false;
        }
    }
}
