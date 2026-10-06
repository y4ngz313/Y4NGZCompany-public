using System;
using BepInEx.Logging;

namespace Y4NGZCore.Diagnostics
{
    /// <summary>
    /// The one log seam every Y4NGZ feature writes through, split into per-future-assembly
    /// channels.
    ///
    /// <para><b>Why this exists (#612 task 1.4).</b> Before this type, roughly 1,588 of the
    /// ~1,750 references to a bootstrap type in this repository were a bare
    /// <c>&lt;Feature&gt;Bootstrap.Log</c>. Each of those bootstraps is scheduled to land in a
    /// different DLL, and each of them is <c>internal</c>, so a file that logs through one and
    /// then moves assembly stops compiling. Routing every log through a Core-resident type
    /// makes the log call site indifferent to which assembly the file ends up in, which is the
    /// whole point: the split moves files, and a file that only logs should not have to care.
    /// </para>
    ///
    /// <para><b>Parity.</b> Today every bootstrap is handed the single
    /// <c>Plugin.Logger</c> instance (verified: <c>ContractsBootstrap.cs:131</c>,
    /// <c>ShipSystemsBootstrap.cs:85</c>, <c>TakeoverBootstrap.cs:100</c>,
    /// <c>BundyBootstrap.cs:36</c>, <c>StoreBootstrap.cs:31</c>,
    /// <c>TerminalBootstrap.cs:30</c> all assign the same source). Every channel below
    /// therefore resolves to the same <see cref="ManualLogSource"/> in the monolith and the
    /// BepInEx log output is byte-identical. After the split each plugin binds its own
    /// channels to its own logger and the prefixes diverge — which is the intended change,
    /// and it happens with no edit at any call site.</para>
    ///
    /// <para><b>Never null.</b> A channel that nobody bound yet falls back to
    /// <see cref="CoreDiagnostics.Log"/> rather than returning null. Log calls happen from
    /// static initialisers, from Harmony patches that can fire before a bootstrap runs, and
    /// from the off-engine regression harness; a null here would turn a diagnostic into a
    /// NullReferenceException in exactly the situations diagnostics exist for.</para>
    /// </summary>
    public static class ModuleLog
    {
        private static ManualLogSource _contracts;
        private static ManualLogSource _bundy;
        private static ManualLogSource _shipSystems;
        private static ManualLogSource _store;
        private static ManualLogSource _terminal;
        private static ManualLogSource _takeover;

        /// <summary>Contracted's contract, facility and quota-payout systems.</summary>
        public static ManualLogSource Contracts
        {
            get => _contracts ?? CoreDiagnostics.Log;
            set => _contracts = value;
        }

        /// <summary>Contracted's Bundy escalation.</summary>
        public static ManualLogSource Bundy
        {
            get => _bundy ?? CoreDiagnostics.Log;
            set => _bundy = value;
        }

        /// <summary>Ship Systems: fuel, power, layout, monitor row.</summary>
        public static ManualLogSource ShipSystems
        {
            get => _shipSystems ?? CoreDiagnostics.Log;
            set => _shipSystems = value;
        }

        /// <summary>Ship Systems' custom store and purchase networking.</summary>
        public static ManualLogSource Store
        {
            get => _store ?? CoreDiagnostics.Log;
            set => _store = value;
        }

        /// <summary>Ship Systems' custom terminal presentation.</summary>
        public static ManualLogSource Terminal
        {
            get => _terminal ?? CoreDiagnostics.Log;
            set => _terminal = value;
        }

        /// <summary>Monitor Takeover: takeover, Mask Man, quota announcement, ending.</summary>
        public static ManualLogSource Takeover
        {
            get => _takeover ?? CoreDiagnostics.Log;
            set => _takeover = value;
        }

        /// <summary>
        /// Point every channel at one source. This is what the monolith does — one BepInEx
        /// logger, six aliases — and it is the call that keeps log output identical while the
        /// build is still a single DLL.
        /// </summary>
        public static void BindAll(ManualLogSource source)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));

            _contracts = source;
            _bundy = source;
            _shipSystems = source;
            _store = source;
            _terminal = source;
            _takeover = source;
        }

        /// <summary>Test hook: drop every binding so the fallback path is observable.</summary>
        public static void ResetForTests()
        {
            _contracts = null;
            _bundy = null;
            _shipSystems = null;
            _store = null;
            _terminal = null;
            _takeover = null;
        }
    }
}
