using System;

namespace Y4NGZCore.Modules.Environment
{
    /// <summary>
    /// Stable IDs for the world-noise meanings that cross an assembly boundary.
    ///
    /// A noise kind names <em>what happened</em>, not how loud it was: audible radius,
    /// confidence and label all belong to whichever assembly owns the listener, because they are
    /// balance, and balance must not be duplicated across DLLs.
    ///
    /// <para>These IDs replace an ordinal-matched enum. The bridge that exists today passes the
    /// meaning as a bare <c>int</c> and keeps mirror constants for two of the values in the
    /// publishing assembly — an arrangement in which reordering the enum silently reassigns
    /// every noise in the other DLL. Stable strings remove that failure mode entirely, which is
    /// the reason this contract is string-keyed rather than an <c>enum</c>.</para>
    ///
    /// <para>The set is open: a publisher may emit a kind the listener does not know, and an
    /// unrecognized kind must be treated as a low-confidence generic noise rather than
    /// dropped.</para>
    /// </summary>
    public static class EnvironmentalNoiseKinds
    {
        /// <summary>The ship teleporter beam firing. Map-wide.</summary>
        public const string ShipTeleporter = "ship_teleporter";

        /// <summary>An apparatus/breaker lever thrown, with the power-cycle thump behind it.</summary>
        public const string BreakerFlip = "breaker_flip";

        /// <summary>A big facility door cycling.</summary>
        public const string BigDoorOpen = "big_door_open";

        /// <summary>The ship horn. Map-wide, and meant to be.</summary>
        public const string ShipHorn = "ship_horn";

        /// <summary>Sustained turret fire inside the facility.</summary>
        public const string TurretFire = "turret_fire";

        /// <summary>Someone typing on the ship terminal.</summary>
        public const string TerminalUse = "terminal_use";

        /// <summary>A scanner ping.</summary>
        public const string ScanPing = "scan_ping";

        /// <summary>A walkie transmission. Radio, not sound — it carries regardless of distance.</summary>
        public const string WalkieTransmit = "walkie_transmit";

        /// <summary>Someone operating the CCTV station.</summary>
        public const string CctvStationUse = "cctv_station_use";

        /// <summary>The ship-mounted turret firing.</summary>
        public const string ShipTurretFire = "ship_turret_fire";

        /// <summary>A battery restored to a fixture.</summary>
        public const string BatteryRestore = "battery_restore";

        /// <summary>A battery repaired in place.</summary>
        public const string BatteryRepair = "battery_repair";
    }

    /// <summary>
    /// A world position, in the game's world space.
    ///
    /// Deliberately not <c>UnityEngine.Vector3</c>: the whole <c>Y4NGZCore.Modules</c> layer is
    /// plain BCL so the off-engine regression harnesses can compile and execute the real
    /// sources. Publishers and listeners convert at their own boundary, which is one line on
    /// each side.
    /// </summary>
    public readonly struct NoisePosition
    {
        public readonly float X;
        public readonly float Y;
        public readonly float Z;

        public NoisePosition(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }
    }

    /// <summary>One "something audible happened here" report.</summary>
    public readonly struct EnvironmentalNoiseEvent
    {
        private readonly string _noiseKind;

        /// <summary>An <see cref="EnvironmentalNoiseKinds"/> ID. Normalized on construction.</summary>
        public string NoiseKind => _noiseKind ?? string.Empty;

        /// <summary>Where it happened.</summary>
        public readonly NoisePosition Position;

        /// <summary>
        /// The <b>NGO client ID</b> of the player who caused it —
        /// <c>PlayerControllerB.actualClientId</c>, the same value as
        /// <c>NetworkManager.LocalClientId</c> and the sender ID on a named message. Or
        /// <see cref="UnknownPlayerClientId"/> when nobody in particular did: a timer, a
        /// scripted event, or a cause the publisher could not attribute.
        ///
        /// <para><b>Not <c>playerClientId</c>.</b> Lethal Company has two per-player IDs and
        /// they are different numbers. <c>playerClientId</c> is the player's <em>slot index</em>
        /// into <c>StartOfRound.allPlayerScripts</c> (0..3); <c>actualClientId</c> is the
        /// transport-level ID NGO assigned, which for the host is 0 but for clients is an
        /// arbitrary growing number that does not match any slot. They coincide only in the
        /// trivial single-player case, so a mix-up passes every solo test and then attributes
        /// noises to the wrong crew member — or to nobody — the moment a second player
        /// joins.</para>
        ///
        /// <para>Publishers converting from a slot index must go through
        /// <c>allPlayerScripts[slot].actualClientId</c>. Listeners resolving back to a player
        /// must search on <c>actualClientId</c>, not index by it.</para>
        /// </summary>
        public readonly ulong CausedByClientId;

        /// <summary>
        /// Overrides the listener's own per-kind confidence for this one report, in
        /// <c>0..1</c>. Negative means "use the listener's value", which is the normal case and
        /// the default — a publisher that hard-codes a confidence is duplicating balance that
        /// belongs to the listener.
        /// </summary>
        public readonly float ConfidenceOverride;

        /// <summary>
        /// The "nobody in particular" sentinel for <see cref="CausedByClientId"/>, matching the
        /// unknown-player convention already used by the contract progression event IDs.
        /// </summary>
        public const ulong UnknownPlayerClientId = ulong.MaxValue;

        public EnvironmentalNoiseEvent(
            string noiseKind,
            NoisePosition position,
            ulong causedByClientId = UnknownPlayerClientId,
            float confidenceOverride = -1f)
        {
            _noiseKind = ModuleCapabilityRegistry.Normalize(noiseKind);
            Position = position;
            CausedByClientId = causedByClientId;
            ConfidenceOverride = confidenceOverride;
        }

        /// <summary>True when a player was attributed to this noise.</summary>
        public bool IsAttributed => CausedByClientId != UnknownPlayerClientId;

        /// <summary>False for a blank kind, which no listener could interpret.</summary>
        public bool IsValid => NoiseKind.Length > 0;
    }

    /// <summary>
    /// Published by whichever assembly owns a listener for world noise, under
    /// <see cref="ModuleCapabilities.EnvironmentalNoise"/>.
    ///
    /// <para><b>Absent:</b> emitting a noise is a silent no-op.
    /// <see cref="EnvironmentalNoise.Report"/> returns false and nothing observes the event.
    /// This is the common case — a profile without the escalation-owning feature has nothing
    /// that listens — so publishers must call unconditionally and must never gate gameplay,
    /// audio, or netcode on the return value. It reports only whether anyone was listening.</para>
    /// </summary>
    public interface IEnvironmentalNoiseService
    {
        /// <summary>
        /// Receives one noise. Implementations own rate-limiting, audibility and confidence, and
        /// must return quickly: this is called from Harmony patches on hot vanilla methods.
        /// Returns true when the report was taken into account, false when it was rate-limited,
        /// out of range, or otherwise ignored.
        /// </summary>
        bool Report(EnvironmentalNoiseEvent noise);
    }

    /// <summary>
    /// The publisher-side facade. Safe to call from anywhere, at any time, with no provider
    /// registered and with no presence check.
    /// </summary>
    public static class EnvironmentalNoise
    {
        /// <summary>
        /// Reports <paramref name="noise"/> to the registered listener.
        ///
        /// Returns false when no listener is registered, when the event is invalid, when the
        /// listener ignored it, and when the listener threw. A publisher must treat all of those
        /// identically — the return value exists for diagnostics, not for control flow.
        /// </summary>
        public static bool Report(EnvironmentalNoiseEvent noise)
        {
            if (!noise.IsValid)
                return false;

            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.EnvironmentalNoise, out IEnvironmentalNoiseService service))
            {
                return false;
            }

            try
            {
                return service.Report(noise);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "noise.report",
                    $"[Noise] Listener threw on '{noise.NoiseKind}': " +
                    $"{ex.GetType().Name}: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Convenience overload for the common call shape at a Harmony patch site.
        /// </summary>
        public static bool Report(
            string noiseKind,
            float x,
            float y,
            float z,
            ulong causedByClientId = EnvironmentalNoiseEvent.UnknownPlayerClientId)
        {
            return Report(new EnvironmentalNoiseEvent(
                noiseKind, new NoisePosition(x, y, z), causedByClientId));
        }

        /// <summary>True when something is listening. Diagnostics only.</summary>
        public static bool HasListener =>
            ModuleCapabilityRegistry.IsAvailable(ModuleCapabilities.EnvironmentalNoise);
    }
}
