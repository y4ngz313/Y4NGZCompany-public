using System;

namespace Y4NGZCompany.Core
{
    /// <summary>What one LateUpdate writes to the ship's four red alarm lamps.</summary>
    internal enum TakeoverAlarmLampAction
    {
        /// <summary>Nothing: no lamps cached, or not lit and the alarm silent.</summary>
        None,

        /// <summary>Enable the four lamps and write the pulse.</summary>
        Light,

        /// <summary>The lamps go dark: disable each and write back the intensity captured at the lookup.</summary>
        EndWithWriteBack,

        /// <summary>The ship animator's own <c>AlarmRinging</c> lights them this frame: stop writing, write nothing.</summary>
        EndWithoutWrite,

        /// <summary>A lamp or the ship is gone: clear the cache, write nothing.</summary>
        Drop,
    }

    /// <summary>
    /// The ship's four red alarm lamps while the takeover's alarm plays: the game's own pulse. No Unity
    /// type, so the rows run what the game runs; the Unity side (<c>TakeoverManager.AlarmLamps.cs</c>) finds
    /// the lights and writes them.
    /// </summary>
    internal static class TakeoverAlarmLampPolicy
    {
        internal const int LampCount = 4;

        /// <summary>The lamps by path under the ship animator's object (HangarShip), in lamp order.</summary>
        internal static readonly string[] LampPaths =
        {
            "ShipModels2b/Light/RedLight",
            "ShipModels2b/Light (1)/RedLight",
            "ShipModels2b/Light (2)/RedLight",
            "ShipModels2b/Light (3)/RedLight",
        };

        // The pulse is the game's ShipAlarm.anim (AssetRipper export): its m_HDAdditionalLightData.m_Intensity
        // curves, in lumen, for Light :1287, Light (1) :1113, Light (2) :939 and Light (3) :765. Each key has
        // zero slope, so the curve eases between peak and low.
        internal const float PeakLumens = 915.8348f;       // every curve's key at 0 s (:602, :776, :950, :1124)
        private const float LightLowLumens = 171.6023f;    // :1133
        private const float Light1LowLumens = 128.62402f;  // :959
        private const float Light2LowLumens = 123.251724f; // :785
        private const float Light3LowLumens = 246.81439f;  // :611

        /// <summary>
        /// Peak to low: the curves alternate 17 times between their keys at 0 s and 5.866667 s, inside the
        /// clip's 6.1 s loop (ShipAlarm.anim:1664).
        /// </summary>
        internal const float HalfPeriodSeconds = 0.35f;
        internal const float PeriodSeconds = 2f * HalfPeriodSeconds;

        /// <summary>
        /// Lumen to candela for a point light, 1/(4π): <c>Light.intensity</c> is what the takeover writes, and
        /// the scene's RedLight holds 72.879814 there (SampleSceneRelay.unity:91787) for its HD 915.8348 lm
        /// (:226811).
        /// </summary>
        internal const float LumensToCandela = (float)(1.0 / (4.0 * Math.PI));

        private static readonly float[] LowLumens =
        {
            LightLowLumens, Light1LowLumens, Light2LowLumens, Light3LowLumens,
        };

        /// <summary>
        /// One lamp's intensity in lumen <paramref name="seconds"/> after its pulse started: the peak at 0,
        /// the lamp's own low half a period later, the peak again a period later, eased between.
        /// </summary>
        internal static float Lumens(int lamp, float seconds)
        {
            float phase = seconds % PeriodSeconds;
            float toLow = (phase <= HalfPeriodSeconds ? phase : PeriodSeconds - phase) / HalfPeriodSeconds;
            float ease = toLow * toLow * (3f - 2f * toLow);
            return PeakLumens * (1f - ease) + LowLumens[lamp] * ease;
        }
    }

    /// <summary>
    /// The lamps' state between frames. The Unity side keeps the four lights and their captured
    /// intensities beside it and writes what <see cref="Frame"/> returns.
    /// </summary>
    internal sealed class TakeoverAlarmLampState
    {
        /// <summary>The last lookup found all four lamps and none has been dropped since.</summary>
        internal bool HasLamps { get; private set; }

        /// <summary>The last frame lit the lamps.</summary>
        internal bool Lit { get; private set; }

        internal float PulseStartSeconds { get; private set; }

        /// <summary>
        /// A takeover's lookup found <paramref name="lampsFound"/> lamps at <paramref name="nowSeconds"/>: the
        /// pulse restarts. Lit lamps found again stay lit (the same objects); a lookup that misses one lights
        /// none and, like a destroyed lamp, writes nothing.
        /// </summary>
        internal void Lookup(int lampsFound, float nowSeconds)
        {
            HasLamps = lampsFound == TakeoverAlarmLampPolicy.LampCount;
            Lit &= HasLamps;
            PulseStartSeconds = nowSeconds;
        }

        /// <summary>
        /// One LateUpdate, after the animator. The lamps are lit exactly while the takeover's alarm plays; a
        /// lit set whose alarm stopped, or whose manager is being destroyed (no LateUpdate follows), ends now:
        /// with a write-back, or with no write when the ship animator's <c>AlarmRinging</c> lights them.
        /// </summary>
        internal TakeoverAlarmLampAction Frame(bool alarmPlaying, bool lampDestroyed, bool gameAlarmRinging,
            bool managerDestroyed)
        {
            if (!HasLamps)
                return TakeoverAlarmLampAction.None;
            if (lampDestroyed)
            {
                HasLamps = false;
                Lit = false;
                return TakeoverAlarmLampAction.Drop;
            }
            if (alarmPlaying && !managerDestroyed)
            {
                Lit = true;
                return TakeoverAlarmLampAction.Light;
            }
            if (!Lit)
                return TakeoverAlarmLampAction.None;
            Lit = false;
            return gameAlarmRinging ? TakeoverAlarmLampAction.EndWithoutWrite : TakeoverAlarmLampAction.EndWithWriteBack;
        }
    }
}
