"""Author the two visor crack sounds for y4ngz-ui-visor.bundle (#1789 W5-C).

Vanilla has no visor-crack sound (HUDManager.SetCracksOnVisor is visual only), so the sounds are synthesised here
from noise and sine partials with the Python standard library only: no third-party audio, no samples. Output is
deterministic (fixed seeds): two runs write byte-identical files.

    py -3.12 runtime-assets/source/ui-visor/author-visor-audio.py [output folder]

The default output folder is runtime-assets/source/ui-visor/visor/audio/ beside this script. Both clips are mono,
16-bit PCM, 44100 Hz, dry (no reverb), sample peak normalised to -1 dBFS, with a 5 ms fade-out and no DC offset.

crack-light (about 0.35 s): a short broadband click (high-passed above 2 kHz), a handful of sparse micro-crackle
bursts with falling amplitude, a few inharmonic glass "tink" partials, a soft low thump for body.
crack-hard (about 0.6 s): a stronger click and thump, a dense crackle whose rate decays like a spreading fracture,
more tinks and a short high-passed noise fizzle tail.
"""

import math
import random
import struct
import sys
import wave
from pathlib import Path

SAMPLE_RATE = 44100
PEAK_DBFS = -1.0
FADE_OUT_SECONDS = 0.005


def db(level):
    return 10.0 ** (level / 20.0)


def to_dbfs(value):
    return 20.0 * math.log10(value) if value > 0.0 else float("-inf")


def highpass(samples, cutoff_hz, q=0.70710678):
    """Second-order Butterworth high-pass (RBJ biquad), direct form I."""
    w0 = 2.0 * math.pi * cutoff_hz / SAMPLE_RATE
    alpha = math.sin(w0) / (2.0 * q)
    cosw = math.cos(w0)
    a0 = 1.0 + alpha
    b0 = (1.0 + cosw) / 2.0 / a0
    b1 = -(1.0 + cosw) / a0
    b2 = b0
    a1 = -2.0 * cosw / a0
    a2 = (1.0 - alpha) / a0
    out = []
    x1 = x2 = y1 = y2 = 0.0
    for x in samples:
        y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2
        out.append(y)
        x2, x1 = x1, x
        y2, y1 = y1, y
    return out


def add(buffer, start_seconds, samples, gain=1.0):
    start = int(round(start_seconds * SAMPLE_RATE))
    for i, value in enumerate(samples):
        index = start + i
        if 0 <= index < len(buffer):
            buffer[index] += gain * value


def noise_burst(rng, duration_seconds, cutoff_hz, decay_fraction=0.35, attack_seconds=0.00008):
    """High-passed white noise with a very fast attack and an exponential decay over the burst."""
    count = max(4, int(round(duration_seconds * SAMPLE_RATE)))
    raw = [rng.uniform(-1.0, 1.0) for _ in range(count)]
    filtered = highpass(raw, cutoff_hz)
    tau = max(duration_seconds * decay_fraction, 1.0 / SAMPLE_RATE)
    attack = max(1, int(round(attack_seconds * SAMPLE_RATE)))
    out = []
    for i, value in enumerate(filtered):
        t = i / SAMPLE_RATE
        envelope = math.exp(-t / tau) * min(1.0, (i + 1) / attack)
        out.append(value * envelope)
    return out


def ringing_partial(freq_hz, tau_seconds, length_seconds, phase, attack_seconds=0.0002):
    """A sine with an exponential decay, 0.2 ms attack."""
    count = int(round(length_seconds * SAMPLE_RATE))
    attack = max(1, int(round(attack_seconds * SAMPLE_RATE)))
    out = []
    for i in range(count):
        t = i / SAMPLE_RATE
        out.append(math.sin(2.0 * math.pi * freq_hz * t + phase) * math.exp(-t / tau_seconds) * min(1.0, (i + 1) / attack))
    return out


def pick_inharmonic(rng, count, low_hz=3000.0, high_hz=9000.0):
    """Log-uniform partials in [low, high], no two near a harmonic ratio or closer than 12 %."""
    chosen = []
    while len(chosen) < count:
        freq = math.exp(rng.uniform(math.log(low_hz), math.log(high_hz)))
        ok = True
        for other in chosen:
            ratio = max(freq, other) / min(freq, other)
            if ratio < 1.12 or abs(ratio - round(ratio)) < 0.08 or abs(ratio * 2.0 - round(ratio * 2.0)) < 0.05:
                ok = False
                break
        if ok:
            chosen.append(freq)
    return sorted(chosen)


def spread_times(rng, count, span_seconds, tau_seconds):
    """Burst times in [0, span] whose density decays like exp(-t / tau): inverse CDF of a truncated exponential."""
    scale = 1.0 - math.exp(-span_seconds / tau_seconds)
    return sorted(-tau_seconds * math.log(1.0 - rng.random() * scale) for _ in range(count))


def finish(buffer):
    """Remove the DC offset, fade the last 5 ms out, normalise the sample peak to -1 dBFS."""
    mean = sum(buffer) / len(buffer)
    out = [x - mean for x in buffer]
    fade = int(round(FADE_OUT_SECONDS * SAMPLE_RATE))
    for i in range(fade):
        out[len(out) - 1 - i] *= i / fade
    peak = max(abs(x) for x in out)
    gain = db(PEAK_DBFS) / peak
    return [x * gain for x in out]


def crack_light():
    rng = random.Random(1789001)
    length = 0.35
    buffer = [0.0] * int(round(length * SAMPLE_RATE))

    # Click: 1.5 ms of broadband noise above 2 kHz. Everything else is levelled against it (amplitude 1).
    add(buffer, 0.0, noise_burst(rng, 0.0015, 2000.0, decay_fraction=0.4), 1.0)

    # Micro-crackle: 9 sparse 0.3-1 ms bursts over 100 ms, amplitude falling with time.
    for t in spread_times(rng, 9, 0.100, 0.060):
        t += 0.003
        amplitude = 0.55 * math.exp(-t / 0.045) * rng.uniform(0.6, 1.0)
        add(buffer, t, noise_burst(rng, rng.uniform(0.0003, 0.001), rng.uniform(2500.0, 5500.0)), amplitude)

    # Tinks: four inharmonic partials between 3 and 9 kHz, 20-60 ms exponential decay (higher partials die sooner).
    freqs = pick_inharmonic(rng, 4)
    for rank, freq in enumerate(freqs):
        tau = 0.060 - 0.040 * rank / (len(freqs) - 1)
        add(buffer, rng.uniform(0.0, 0.004), ringing_partial(freq, tau, 0.25, rng.uniform(0.0, 2.0 * math.pi)),
            0.17 * rng.uniform(0.8, 1.0))

    # Body: a soft thump at 150 Hz, -18 dB against the click, about 30 ms.
    add(buffer, 0.0, ringing_partial(150.0, 0.030, 0.18, 0.0, attack_seconds=0.001), db(-18.0))
    return finish(buffer)


def crack_hard():
    rng = random.Random(1789002)
    length = 0.60
    buffer = [0.0] * int(round(length * SAMPLE_RATE))

    # Click: a stronger, slightly longer 2 ms broadband burst above 2 kHz.
    add(buffer, 0.0, noise_burst(rng, 0.002, 2000.0, decay_fraction=0.45), 1.4)

    # Crackle: 32 bursts over 250 ms, density decaying like a spreading fracture, amplitude falling.
    for t in spread_times(rng, 32, 0.250, 0.090):
        t += 0.002
        amplitude = 0.75 * math.exp(-t / 0.10) * rng.uniform(0.5, 1.0)
        add(buffer, t, noise_burst(rng, rng.uniform(0.0003, 0.001), rng.uniform(2200.0, 6000.0)), amplitude)

    # Tinks: six inharmonic partials between 3 and 9 kHz, shards ringing at staggered starts, 20-60 ms decays.
    freqs = pick_inharmonic(rng, 6)
    for rank, freq in enumerate(freqs):
        tau = 0.060 - 0.040 * rank / (len(freqs) - 1)
        start = rng.uniform(0.0, 0.004) + 0.012 * rank * rng.uniform(0.6, 1.0)
        add(buffer, start, ringing_partial(freq, tau, 0.30, rng.uniform(0.0, 2.0 * math.pi)),
            0.20 * rng.uniform(0.8, 1.0) * math.exp(-start / 0.12))

    # Body: a heavier thump at 110 Hz, -10 dB against the unit level, about 45 ms.
    add(buffer, 0.0, ringing_partial(110.0, 0.045, 0.25, 0.0, attack_seconds=0.001), db(-10.0))

    # Fizzle: a short high-passed (3 kHz) noise tail, fading over about 0.45 s.
    fizzle_count = int(round(0.48 * SAMPLE_RATE))
    fizzle = highpass([rng.uniform(-1.0, 1.0) for _ in range(fizzle_count)], 3000.0)
    fizzle = [x * math.exp(-i / SAMPLE_RATE / 0.11) * min(1.0, i / (0.004 * SAMPLE_RATE)) for i, x in enumerate(fizzle)]
    add(buffer, 0.05, fizzle, db(-20.0))
    return finish(buffer)


def write_wav(path, samples):
    ints = [max(-32768, min(32767, int(round(x * 32767.0)))) for x in samples]
    with wave.open(str(path), "wb") as handle:
        handle.setnchannels(1)
        handle.setsampwidth(2)
        handle.setframerate(SAMPLE_RATE)
        handle.writeframes(struct.pack("<%dh" % len(ints), *ints))
    return ints


def report(name, ints):
    values = [v / 32768.0 for v in ints]
    peak = max(abs(v) for v in values)
    rms = math.sqrt(sum(v * v for v in values) / len(values))
    dc = sum(values) / len(values)
    print("%s: %.3f s, peak %.2f dBFS, rms %.2f dBFS, dc %.6f, %d samples" %
          (name, len(ints) / SAMPLE_RATE, to_dbfs(peak), to_dbfs(rms), dc, len(ints)))


def main():
    out = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).resolve().parent / "visor" / "audio"
    out.mkdir(parents=True, exist_ok=True)
    for name, make in (("crack-light", crack_light), ("crack-hard", crack_hard)):
        path = out / (name + ".wav")
        report(path.name, write_wav(path, make()))
    print("VISOR_AUDIO_AUTHOR_PASS 2 clips")


if __name__ == "__main__":
    main()
