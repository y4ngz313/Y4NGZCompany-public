using System;
using System.Collections.Generic;
using Y4NGZCompany.Facility.Cameras;
using static Checks;

// #1741 X4: the mainframe Intercom PA's Unity-free core (CctvCameraSpeakerDsp.cs and
// CctvCameraSpeakerOwnership.cs, linked from src, see the csproj): the PA band filter, the voice
// session and ring every camera speaker reads, which camera holders carry a speaker and when
// speakers play, and the server's single PA owner with the late-join replay.
internal static class CctvIntercomPaChecks
{
    private const int SampleRate = 48000;
    // 2^-126: below it a float is subnormal.
    private const float SmallestNormalFloat = 1.17549435e-38f;
    private static readonly int[] FilterRates = { 48000, 44100 };

    internal static void Run()
    {
        PaFilterBandPassAttenuatesOuterTones();
        PaFilterTailFlushesToZero();
        PaRingBufferResyncsAndUnderrunsToSilence();
        SpeakerReadKeepsUnityGainAndPan();
        SpeakerAttachSkipsExteriorHullAndDynamicFeeds();
        SpeakersIdleWhenNotTransmitting();
        PaOwnershipCrossedStartsSettleOnServerOrder();
        PaLateJoinReplaysOnlyCurrentOwner();
        PaRingResyncStaysInsideHistory();
        PaRingCapsSpeakerLag();
        PaSessionRestartDoesNotLeakOldSamples();
        PaCaptureChunksOversizedBlocks();
    }

    private static void PaFilterBandPassAttenuatesOuterTones()
    {
        var levels = new List<string>();
        foreach (int rate in FilterRates)
        {
            double low = ToneDb(rate, 100.0);
            double mid = ToneDb(rate, 1000.0);
            double high = ToneDb(rate, 8000.0);
            string level = $"{rate}Hz: 100Hz={low:F1}dB 1kHz={mid:F1}dB 8kHz={high:F1}dB";
            Check(low <= mid - 12.0, "PaFilterBandPassAttenuatesOuterTones: 100 Hz must sit at least 12 dB under 1 kHz: " + level);
            Check(high <= mid - 12.0, "PaFilterBandPassAttenuatesOuterTones: 8 kHz must sit at least 12 dB under 1 kHz: " + level);
            levels.Add(level);
        }
        Pass("PaFilterBandPassAttenuatesOuterTones", string.Join("; ", levels));
    }

    // One second of a 0.1 sine through a fresh filter; RMS after the first 100 ms (filter settle
    // and the echo onset).
    private static double ToneDb(int sampleRate, double hz)
    {
        var signal = new float[sampleRate];
        for (int i = 0; i < signal.Length; i++)
            signal[i] = (float)(0.1 * Math.Sin(2.0 * Math.PI * hz * i / sampleRate));
        FilterInBlocks(new CctvPaFilter(sampleRate), signal);

        int skip = sampleRate / 10;
        double sum = 0.0;
        for (int i = skip; i < signal.Length; i++)
            sum += signal[i] * (double)signal[i];
        double rms = Math.Sqrt(sum / (signal.Length - skip));
        return 20.0 * Math.Log10(rms);
    }

    // A 1 kHz tone for one second, then two seconds of exact zeros: the decaying filter state and
    // echo line flush to zero, so the last half second is exactly 0 and no sample is subnormal.
    private static void PaFilterTailFlushesToZero()
    {
        foreach (int rate in FilterRates)
        {
            var signal = new float[3 * rate];
            for (int i = 0; i < rate; i++)
                signal[i] = (float)(0.5 * Math.Sin(2.0 * Math.PI * 1000.0 * i / rate));
            FilterInBlocks(new CctvPaFilter(rate), signal);

            for (int i = 0; i < signal.Length; i++)
            {
                float magnitude = Math.Abs(signal[i]);
                Check(magnitude == 0f || magnitude >= SmallestNormalFloat,
                    $"PaFilterTailFlushesToZero: {rate} Hz sample {i} = {signal[i]:R} is subnormal");
            }
            for (int i = signal.Length - rate / 2; i < signal.Length; i++)
                Check(signal[i] == 0f, $"PaFilterTailFlushesToZero: {rate} Hz sample {i} = {signal[i]:R} in the last half second must be 0");
        }
        Pass("PaFilterTailFlushesToZero",
            "48000 and 44100 Hz: 1 s of 1 kHz then 2 s of zeros; the last 0.5 s is exactly 0 and every sample is 0 or a normal float");
    }

    // In 1024-sample blocks, the tap's block size.
    private static void FilterInBlocks(CctvPaFilter filter, float[] signal)
    {
        const int block = 1024;
        var chunk = new float[block];
        for (int at = 0; at < signal.Length; at += block)
        {
            int count = Math.Min(block, signal.Length - at);
            Array.Copy(signal, at, chunk, 0, count);
            filter.Process(chunk, count);
            Array.Copy(chunk, 0, signal, at, count);
        }
    }

    private static void PaRingBufferResyncsAndUnderrunsToSilence()
    {
        const int capacity = 1024;
        const int frames = 64;
        const int channels = 2;
        const float gain = 0.5f;
        var ring = new CctvPaRingBuffer(capacity);
        var output = new float[frames * channels];
        long writeCursor = 0;

        // An unsynced reader before any write: silence, parked two blocks behind the writer.
        long cursor = CctvPaRingBuffer.Unsynced;
        ring.Read(ref cursor, Flatline(output), channels, gain);
        CheckSilent(output, "an unsynced read before any voice");
        Check(cursor == -frames, $"unsynced read must resync to write - 2*frames and advance one block; cursor={cursor}");

        WriteRamp(ring, ref writeCursor, 4 * frames);
        cursor = CctvPaRingBuffer.Unsynced;
        ring.Read(ref cursor, Flatline(output), channels, gain);
        CheckBlock(output, channels, gain, 2 * frames, frames, "an unsynced read after four blocks");
        Check(cursor == 3 * frames, $"unsynced read must end one block behind the writer; cursor={cursor}");

        // Catching up: the last block, then silence without passing the writer.
        ring.Read(ref cursor, Flatline(output), channels, gain);
        CheckBlock(output, channels, gain, 3 * frames, frames, "the block before the writer");
        ring.Read(ref cursor, Flatline(output), channels, gain);
        CheckSilent(output, "an underrun");
        Check(cursor == ring.WriteIndex, $"an underrun must stop at the writer; cursor={cursor} write={ring.WriteIndex}");

        // Partial underrun: what is there, then silence.
        WriteRamp(ring, ref writeCursor, frames / 2);
        long partialStart = cursor;
        ring.Read(ref cursor, Flatline(output), channels, gain);
        CheckBlock(output, channels, gain, partialStart, frames / 2, "a partial underrun");
        for (int i = frames / 2 * channels; i < output.Length; i++)
            Check(output[i] == 0f, $"a partial underrun must pad with silence; sample {i}={output[i]}");
        Check(cursor == ring.WriteIndex, $"a partial underrun must stop at the writer; cursor={cursor} write={ring.WriteIndex}");

        // Overrun: the writer laps the reader; the reader resyncs instead of playing overwritten audio.
        WriteRamp(ring, ref writeCursor, capacity + 3 * frames);
        ring.Read(ref cursor, Flatline(output), channels, gain);
        CheckBlock(output, channels, gain, ring.WriteIndex - 2 * frames, frames, "a read after an overrun");
        Check(cursor == ring.WriteIndex - frames, $"an overrun must resync two blocks behind the writer; cursor={cursor}");

        // A cursor ahead of the writer resyncs the same way.
        cursor = ring.WriteIndex + 500;
        ring.Read(ref cursor, Flatline(output), channels, gain);
        CheckBlock(output, channels, gain, ring.WriteIndex - 2 * frames, frames, "a read ahead of the writer");

        // A cursor carried to a fresh ring (a new session) is ahead of its writer.
        var fresh = new CctvPaRingBuffer(capacity);
        fresh.Read(ref cursor, Flatline(output), channels, gain);
        CheckSilent(output, "a read from a fresh ring");
        Check(cursor == -frames, $"a read from a fresh ring must resync to its writer; cursor={cursor}");

        Pass("PaRingBufferResyncsAndUnderrunsToSilence",
            "unsynced, overrun and ahead-of-writer readers resync to write - 2*frames; underruns pad silence and stop at the writer");
    }

    // Unity runs the speaker source's volume, distance rolloff, pan and upmix before its filter, so
    // a speaker reads into a flatline already shaped per channel. The PA sample is multiplied in and
    // each channel keeps its gain; the underrun tail and a stopped PA are 0 on every channel.
    private static void SpeakerReadKeepsUnityGainAndPan()
    {
        const int frames = 64;
        const int channels = 2;
        const float left = 0.25f;
        const float right = 0.75f;
        var session = new CctvPaSession(SampleRate, new object(), frames);
        long writeCursor = 0;
        WriteRamp(session.Ring, ref writeCursor, 4 * frames);

        var block = new float[frames * channels];
        CctvPaSession seen = null;
        long cursor = CctvPaRingBuffer.Unsynced;
        CctvPaSession.Read(session, ref seen, ref cursor, Panned(block, left, right), channels, 1f);
        CheckPanned(block, left, right, 2 * frames, frames, "a resynced block");
        CctvPaSession.Read(session, ref seen, ref cursor, Panned(block, left, right), channels, 1f);
        CheckPanned(block, left, right, 3 * frames, frames, "the block before the writer");

        WriteRamp(session.Ring, ref writeCursor, frames / 2);
        CctvPaSession.Read(session, ref seen, ref cursor, Panned(block, left, right), channels, 1f);
        CheckPanned(block, left, right, 4 * frames, frames / 2, "a partial underrun");

        CctvPaSession.Read(null, ref seen, ref cursor, Panned(block, left, right), channels, 1f);
        CheckPanned(block, left, right, 0, 0, "a stopped PA");

        Pass("SpeakerReadKeepsUnityGainAndPan",
            $"a flatline panned L={left} R={right} reads L*s and R*s for PA sample s; the underrun tail and a stopped PA are 0 on both channels");
    }

    // A speaker's flatline after Unity's spatial stage: one gain per channel.
    private static float[] Panned(float[] stereo, float left, float right)
    {
        for (int f = 0; f < stereo.Length / 2; f++)
        {
            stereo[2 * f] = left;
            stereo[2 * f + 1] = right;
        }
        return stereo;
    }

    // The first frames carry the ramp sample from firstPosition times each channel's gain; the
    // rest of the block is 0.
    private static void CheckPanned(float[] stereo, float left, float right, long firstPosition, int frames, string label)
    {
        for (int f = 0; f < stereo.Length / 2; f++)
        {
            float sample = f < frames ? firstPosition + f : 0f;
            float expectedLeft = left * sample;
            float expectedRight = right * sample;
            Check(stereo[2 * f] == expectedLeft && stereo[2 * f + 1] == expectedRight,
                $"SpeakerReadKeepsUnityGainAndPan: {label}: frame {f} = ({stereo[2 * f]}, {stereo[2 * f + 1]}), expected ({expectedLeft}, {expectedRight})");
        }
    }

    private static void SpeakerAttachSkipsExteriorHullAndDynamicFeeds()
    {
        for (int mask = 0; mask < 8; mask++)
        {
            bool exterior = (mask & 1) != 0;
            bool hull = (mask & 2) != 0;
            bool dynamic = (mask & 4) != 0;
            bool eligible = CctvCameraSpeakerPolicy.IsEligible(exterior, hull, dynamic);
            Check(eligible == (mask == 0),
                $"SpeakerAttachSkipsExteriorHullAndDynamicFeeds: exterior={exterior} hull={hull} dynamic={dynamic} gave eligible={eligible}");
        }
        Pass("SpeakerAttachSkipsExteriorHullAndDynamicFeeds", "only an inside facility camera gets a speaker");
    }

    private static void SpeakersIdleWhenNotTransmitting()
    {
        for (int mask = 0; mask < 8; mask++)
        {
            bool live = (mask & 1) != 0;
            bool local = (mask & 2) != 0;
            bool installed = (mask & 4) != 0;
            bool play = CctvCameraSpeakerPolicy.ShouldPlay(live, local, installed);
            Check(play == (live && !local && installed),
                $"SpeakersIdleWhenNotTransmitting: live={live} operatorIsLocal={local} tapInstalled={installed} gave play={play}");
        }
        Pass("SpeakersIdleWhenNotTransmitting", "speakers play only for a live remote operator with the tap installed");
    }

    // Host H (player 0) and client C (player 1) key up before seeing each other. Whichever start the
    // server judges first owns the PA; the other start and its stop are dropped, and every peer
    // (observer O included) applies exactly the server's accepted order.
    private static void PaOwnershipCrossedStartsSettleOnServerOrder()
    {
        var net = new PaNet();
        net.HostSends(true);
        net.ClientSends(1, true);
        net.DeliverToServer();
        net.DeliverToClients();
        net.ClientSends(1, false);
        net.DeliverToServer();
        Check(net.Relayed == 1, $"PaOwnershipCrossedStartsSettleOnServerOrder: host first, C's rejected start and stop must not be relayed; relayed={net.Relayed}");
        net.HostSends(false);
        net.DeliverToClients();
        net.CheckSettled("host first", "start 0", "stop 0");

        net = new PaNet();
        net.ClientSends(1, true);
        net.DeliverToServer();
        net.HostSends(true);
        net.DeliverToClients();
        net.HostSends(false);
        Check(net.Relayed == 1, $"PaOwnershipCrossedStartsSettleOnServerOrder: client first, H's rejected start and stop must not be relayed; relayed={net.Relayed}");
        net.ClientSends(1, false);
        net.DeliverToServer();
        net.DeliverToClients();
        net.CheckSettled("client first", "start 1", "stop 1");

        Pass("PaOwnershipCrossedStartsSettleOnServerOrder",
            "first start the server judges owns the PA; the loser's start and stop are not relayed; H, C and O apply the server's order");
    }

    private static void PaLateJoinReplaysOnlyCurrentOwner()
    {
        var table = new CctvVoiceServerTable<PaFrame>();
        var walkie = new PaFrame { PlayerId = 3, Speaking = true, PublicAddress = false };
        table.TrackWalkie(3, true, walkie, 3);

        PaFrame aStart = PaFrame.Pa(0, true);
        Check(table.PublicAddress.Accept(0, true, aStart, 0), "PaLateJoinReplaysOnlyCurrentOwner: A's start must be accepted with no owner");
        Check(!table.PublicAddress.Accept(1, true, PaFrame.Pa(1, true), 1), "PaLateJoinReplaysOnlyCurrentOwner: B's start must be rejected while A owns the PA");
        Check(!table.PublicAddress.Accept(1, false, PaFrame.Pa(1, false), 1), "PaLateJoinReplaysOnlyCurrentOwner: B's stop must be rejected, B never owned the PA");
        Check(!table.PublicAddress.Accept(0, false, PaFrame.Pa(0, false), 9), "PaLateJoinReplaysOnlyCurrentOwner: A's stop from another connection must be rejected");
        var replay = new List<PaFrame>();
        table.CollectReplay(replay);
        CheckReplay(replay, "A live after B's rejected start and stop", walkie, aStart);

        Check(table.PublicAddress.Accept(0, false, PaFrame.Pa(0, false), 0), "PaLateJoinReplaysOnlyCurrentOwner: A's stop must be accepted");
        replay.Clear();
        table.CollectReplay(replay);
        CheckReplay(replay, "A started and stopped", walkie);

        // Leaves: the walkie sender's ends only its entry; the PA owner's ends the PA.
        Check(table.PublicAddress.Accept(2, true, PaFrame.Pa(2, true), 2), "PaLateJoinReplaysOnlyCurrentOwner: C's start must be accepted once the PA is free");
        var ended = new List<int>();
        Check(!table.ReleaseSender(3, ended, out _) && ended.Count == 1 && ended[0] == 3,
            "PaLateJoinReplaysOnlyCurrentOwner: the walkie sender's leave must end only its walkie entry");
        Check(table.ReleaseSender(2, ended, out int paPlayer) && paPlayer == 2 && ended.Count == 1,
            "PaLateJoinReplaysOnlyCurrentOwner: the PA owner's leave must end the PA");
        replay.Clear();
        table.CollectReplay(replay);
        Check(replay.Count == 0 && table.IsEmpty, $"PaLateJoinReplaysOnlyCurrentOwner: nothing live must replay nothing; replay={replay.Count}");

        Pass("PaLateJoinReplaysOnlyCurrentOwner",
            "a joiner gets every live walkie start plus only the current PA owner; a stopped or departed owner replays no PA");
    }

    // The verifier's counterexample: capacity 16384, a 16384-frame block, write 65536. Resyncing
    // 2*frames back would read slots the writer already reused (aliased repeats).
    private static void PaRingResyncStaysInsideHistory()
    {
        const int capacity = 16384;
        var ring = new CctvPaRingBuffer(capacity);
        long writeCursor = 0;
        while (writeCursor < 65536)
            WriteRamp(ring, ref writeCursor, 4096);
        long write = ring.WriteIndex;

        var whole = new float[capacity];
        long cursor = CctvPaRingBuffer.Unsynced;
        ring.Read(ref cursor, Flatline(whole), 1, 1f);
        CheckSilent(whole, "PaRingResyncStaysInsideHistory: an unsynced whole-capacity block");
        Check(cursor == write, $"PaRingResyncStaysInsideHistory: an oversized block must park at the writer; cursor={cursor}");
        cursor = 0;
        ring.Read(ref cursor, Flatline(whole), 1, 1f);
        CheckSilent(whole, "PaRingResyncStaysInsideHistory: an overrun whole-capacity block");

        foreach (int frames in new[] { 64, 4096, 5461, 6000, capacity / 2 })
        {
            const int channels = 2;
            var block = new float[frames * channels];
            long start = write - Math.Min(2L * frames, capacity - frames);
            cursor = CctvPaRingBuffer.Unsynced;
            ring.Read(ref cursor, Flatline(block), channels, 1f);
            CheckBlock(block, channels, 1f, start, frames, $"PaRingResyncStaysInsideHistory: a {frames}-frame resync");

            // The next block continues where the last ended; it never resyncs back into played audio.
            int next = (int)Math.Min(frames, write - (start + frames));
            ring.Read(ref cursor, Flatline(block), channels, 1f);
            CheckBlock(block, channels, 1f, start + frames, next, $"PaRingResyncStaysInsideHistory: the block after a {frames}-frame resync");
            for (int i = next * channels; i < block.Length; i++)
                Check(block[i] == 0f, $"PaRingResyncStaysInsideHistory: the block after a {frames}-frame resync must pad with silence; sample {i}={block[i]}");
            Check(cursor == start + frames + next, $"PaRingResyncStaysInsideHistory: a {frames}-frame reader must advance without repeats; cursor={cursor}");
        }

        Pass("PaRingResyncStaysInsideHistory",
            "blocks over half the capacity read silence; smaller blocks resync min(2*frames, capacity - frames) back and never repeat");
    }

    // A speaker Unity virtualised for a moment misses callbacks and comes back blocks behind the
    // others while its cursor is still inside retained history. Past four blocks it resyncs two
    // blocks back, in step with the rest; the 0..2-block jitter of the tap and speaker order, and
    // anything up to the four-block cap, plays on from its cursor.
    private static void PaRingCapsSpeakerLag()
    {
        const int frames = 1024;
        const int channels = 2;
        var ring = new CctvPaRingBuffer(CctvPaSession.RingCapacity);
        var output = new float[frames * channels];
        long writeCursor = 0;
        WriteRamp(ring, ref writeCursor, 12 * frames);
        long write = ring.WriteIndex;

        foreach (int behind in new[] { 0, 1, 2, 4 })
        {
            long start = write - (long)behind * frames;
            long cursor = start;
            int played = Math.Min(behind, 1) * frames;
            ring.Read(ref cursor, Flatline(output), channels, 1f);
            CheckBlock(output, channels, 1f, start, played, $"PaRingCapsSpeakerLag: a reader {behind} blocks behind");
            for (int i = played * channels; i < output.Length; i++)
                Check(output[i] == 0f, $"PaRingCapsSpeakerLag: a reader {behind} blocks behind must pad with silence; sample {i}={output[i]}");
            Check(cursor == start + played, $"PaRingCapsSpeakerLag: a reader {behind} blocks behind must play on from its cursor; cursor={cursor} start={start}");
        }

        const int lagged = 10;
        Check(lagged * frames <= CctvPaSession.RingCapacity - frames, "PaRingCapsSpeakerLag: the lagging reader must still be inside retained history");
        long late = write - lagged * frames;
        ring.Read(ref late, Flatline(output), channels, 1f);
        CheckBlock(output, channels, 1f, write - 2 * frames, frames, $"PaRingCapsSpeakerLag: a reader {lagged} blocks behind");
        Check(late == write - frames, $"PaRingCapsSpeakerLag: a reader {lagged} blocks behind must resync two blocks back; cursor={late} write={write}");
        ring.Read(ref late, Flatline(output), channels, 1f);
        CheckBlock(output, channels, 1f, write - frames, frames, "PaRingCapsSpeakerLag: the block after a lag resync");

        Pass("PaRingCapsSpeakerLag",
            $"a reader {lagged} blocks behind inside history resyncs to write - 2*frames; 0, 1, 2 and 4 blocks behind play on from the cursor");
    }

    // A restart publishes a fresh session; a tap callback still holding the old one keeps writing
    // there, and none of it reaches a reader of the new session.
    private static void PaSessionRestartDoesNotLeakOldSamples()
    {
        const int block = 1024;
        const int channels = 2;
        var target = new object();
        var first = new CctvPaSession(SampleRate, target, block);
        var tap = new float[block * channels];
        for (int i = 0; i < 8; i++)
        {
            FillTone(tap, channels, i * block);
            first.Capture(tap, channels, out _);
        }
        CheckSilent(tap, "PaSessionRestartDoesNotLeakOldSamples: the tapped direct voice");

        CctvPaSession seen = null;
        long cursor = CctvPaRingBuffer.Unsynced;
        var output = new float[block * channels];
        CctvPaSession.Read(first, ref seen, ref cursor, Flatline(output), channels, 1f);
        Check(Peak(output) > 0.01f, "PaSessionRestartDoesNotLeakOldSamples: a session 1 reader must hear session 1");

        var second = new CctvPaSession(SampleRate, target, block);
        FillTone(tap, channels, 8 * block);
        first.Capture(tap, channels, out _);
        var silence = new float[block * channels];
        for (int i = 0; i < 12; i++)
        {
            Array.Clear(silence, 0, silence.Length);
            second.Capture(silence, channels, out _);
            CctvPaSession.Read(second, ref seen, ref cursor, Flatline(output), channels, 1f);
            CheckSilent(output, $"PaSessionRestartDoesNotLeakOldSamples: session 2 block {i}");
        }
        Check(ReferenceEquals(seen, second) && cursor <= second.Ring.WriteIndex,
            $"PaSessionRestartDoesNotLeakOldSamples: the reader must follow session 2; cursor={cursor} write={second.Ring.WriteIndex}");

        // Session 1 was never reset under its callbacks: a reader still holding it hears it.
        CctvPaSession lagging = first;
        long lagCursor = CctvPaRingBuffer.Unsynced;
        CctvPaSession.Read(first, ref lagging, ref lagCursor, Flatline(output), channels, 1f);
        Check(Peak(output) > 0.01f, "PaSessionRestartDoesNotLeakOldSamples: session 1 must be intact for a callback still holding it");

        CctvPaSession.Read(null, ref seen, ref cursor, Flatline(output), channels, 1f);
        CheckSilent(output, "PaSessionRestartDoesNotLeakOldSamples: a read with no session");
        Check(seen == null, "PaSessionRestartDoesNotLeakOldSamples: a stopped PA must drop the reader's session");

        Pass("PaSessionRestartDoesNotLeakOldSamples",
            "a fresh session per start; old-session writes never reach a new-session reader and the old session is never reset");
    }

    // A tap block larger than the preallocated scratch is filtered in scratch-sized chunks, the same
    // as one pass of the filter, with nothing allocated and nothing dropped.
    private static void PaCaptureChunksOversizedBlocks()
    {
        int frames = CctvPaSession.MinScratchFrames * 2 + 123;
        var session = new CctvPaSession(SampleRate, new object(), 1024);
        var tap = new float[frames];
        FillTone(tap, 1, 0);
        var expected = (float[])tap.Clone();
        new CctvPaFilter(SampleRate).Process(expected, frames);

        int captured = session.Capture(tap, 1, out float peak);
        Check(captured == frames && session.Ring.WriteIndex == frames && peak > 0f,
            $"PaCaptureChunksOversizedBlocks: every frame must be captured; captured={captured} write={session.Ring.WriteIndex}");
        CheckSilent(tap, "PaCaptureChunksOversizedBlocks: the tapped direct voice");

        const int tail = 4096;
        var output = new float[tail];
        long cursor = CctvPaRingBuffer.Unsynced;
        session.Ring.Read(ref cursor, Flatline(output), 1, 1f);
        long start = frames - 2L * tail;
        for (int i = 0; i < tail; i++)
            Check(output[i] == expected[start + i], $"PaCaptureChunksOversizedBlocks: frame {start + i} = {output[i]}, one-pass filter gave {expected[start + i]}");

        Pass("PaCaptureChunksOversizedBlocks", $"a {frames}-frame block is filtered in {CctvPaSession.MinScratchFrames}-frame chunks, identical to one pass");
    }

    private static void FillTone(float[] interleaved, int channels, int firstFrame)
    {
        for (int f = 0; f < interleaved.Length / channels; f++)
        {
            float sample = (float)(0.5 * Math.Sin(2.0 * Math.PI * 1000.0 * (firstFrame + f) / SampleRate));
            for (int c = 0; c < channels; c++)
                interleaved[f * channels + c] = sample;
        }
    }

    private static float Peak(float[] samples)
    {
        float peak = 0f;
        for (int i = 0; i < samples.Length; i++)
            peak = Math.Max(peak, Math.Abs(samples[i]));
        return peak;
    }

    private static void CheckReplay(List<PaFrame> replay, string label, params PaFrame[] expected)
    {
        Check(replay.Count == expected.Length, $"PaLateJoinReplaysOnlyCurrentOwner: {label}: replay has {replay.Count} frames, expected {expected.Length}");
        for (int i = 0; i < expected.Length; i++)
            Check(ReferenceEquals(replay[i], expected[i]), $"PaLateJoinReplaysOnlyCurrentOwner: {label}: replay frame {i} is player {replay[i].PlayerId} pa={replay[i].PublicAddress}");
    }

    private sealed class PaFrame
    {
        internal int PlayerId;
        internal bool Speaking;
        internal bool PublicAddress = true;

        internal static PaFrame Pa(int playerId, bool speaking) => new PaFrame { PlayerId = playerId, Speaking = speaking };
    }

    // Host H (player 0, client 0) is the server: its own frame is judged inside its send and the
    // host's copy of a relay is applied before any client's (the channel's host loopback). C
    // (player 1) and observer O (player 2) send to the server and get relays in order. No peer
    // applies its own frame.
    private sealed class PaNet
    {
        private readonly CctvVoiceServerTable<PaFrame> _server = new CctvVoiceServerTable<PaFrame>();
        private readonly List<string> _accepted = new List<string>();
        private readonly Queue<PaFrame> _toServer = new Queue<PaFrame>();
        private readonly PaPeer[] _peers = { new PaPeer("H"), new PaPeer("C"), new PaPeer("O") };
        private readonly Queue<PaFrame>[] _toClient = { null, new Queue<PaFrame>(), new Queue<PaFrame>() };

        internal int Relayed { get; private set; }

        internal void HostSends(bool speaking) => Judge(PaFrame.Pa(0, speaking));

        internal void ClientSends(int playerId, bool speaking) => _toServer.Enqueue(PaFrame.Pa(playerId, speaking));

        internal void DeliverToServer()
        {
            while (_toServer.Count > 0)
                Judge(_toServer.Dequeue());
        }

        internal void DeliverToClients()
        {
            for (int client = 1; client < _toClient.Length; client++)
            {
                while (_toClient[client].Count > 0)
                    _peers[client].Apply(_toClient[client].Dequeue());
            }
        }

        internal void CheckSettled(string label, params string[] expected)
        {
            string server = string.Join(", ", _accepted);
            Check(server == string.Join(", ", expected),
                $"PaOwnershipCrossedStartsSettleOnServerOrder: {label}: server accepted [{server}], expected [{string.Join(", ", expected)}]");
            foreach (PaPeer peer in _peers)
            {
                string applied = string.Join(", ", peer.Applied);
                Check(applied == server,
                    $"PaOwnershipCrossedStartsSettleOnServerOrder: {label}: {peer.Name} applied [{applied}], server accepted [{server}]");
            }
        }

        private void Judge(PaFrame frame)
        {
            if (!_server.PublicAddress.Accept(frame.PlayerId, frame.Speaking, frame, (ulong)frame.PlayerId))
                return;
            _accepted.Add((frame.Speaking ? "start " : "stop ") + frame.PlayerId);
            Relayed++;
            _peers[0].Apply(frame);
            for (int client = 1; client < _toClient.Length; client++)
                _toClient[client].Enqueue(frame);
        }
    }

    private sealed class PaPeer
    {
        internal readonly string Name;
        internal readonly List<string> Applied = new List<string>();
        private int _operator = -1;

        internal PaPeer(string name) => Name = name;

        internal void Apply(PaFrame frame)
        {
            CctvPaTransition transition = CctvPaOwnership.Transition(_operator, frame.PlayerId, frame.Speaking);
            if (transition == CctvPaTransition.Stop || transition == CctvPaTransition.Replace)
            {
                Applied.Add("stop " + _operator);
                _operator = -1;
            }
            if (transition == CctvPaTransition.Start || transition == CctvPaTransition.Replace)
            {
                Applied.Add("start " + frame.PlayerId);
                _operator = frame.PlayerId;
            }
        }
    }

    // The block Unity hands a speaker's filter: its looping 1.0 flatline, at unit gain here.
    private static float[] Flatline(float[] block)
    {
        Array.Fill(block, 1f);
        return block;
    }

    // Writes the absolute sample index as the sample value, so every read can be checked by position.
    private static void WriteRamp(CctvPaRingBuffer ring, ref long next, int count)
    {
        var block = new float[count];
        for (int i = 0; i < count; i++)
            block[i] = next + i;
        ring.Write(block, count);
        next += count;
    }

    private static void CheckBlock(float[] output, int channels, float gain, long firstPosition, int frames, string label)
    {
        for (int f = 0; f < frames; f++)
        {
            float expected = (firstPosition + f) * gain;
            for (int c = 0; c < channels; c++)
            {
                float actual = output[f * channels + c];
                Check(actual == expected, $"{label}: frame {f} channel {c} = {actual}, expected {expected}");
            }
        }
    }

    private static void CheckSilent(float[] output, string label)
    {
        for (int i = 0; i < output.Length; i++)
            Check(output[i] == 0f, $"{label} must be silent; sample {i}={output[i]}");
    }

    private static void Pass(string row, string text) => Console.WriteLine($"PASS {row} {text}");
}
