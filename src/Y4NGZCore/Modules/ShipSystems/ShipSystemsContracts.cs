using System;

namespace Y4NGZCore.Modules.ShipSystems
{
    /// <summary>
    /// The ship's power-emergency state, published by whichever assembly owns ship power under
    /// <see cref="ModuleCapabilities.ShipPowerStatus"/>.
    ///
    /// <para><b>What this replaces.</b> The escalation that narrates a power failure used to
    /// reach the ship-systems API through
    /// <c>Type.GetType("…ShipSystemsApi, Y4NGZCompany")</c> and four cached
    /// <see cref="System.Reflection.MethodInfo"/> handles. That string names the monolith, so
    /// after the split it resolves to nothing and the escalation silently reports no power
    /// emergency for the rest of the session — a failure with no log line and no symptom until
    /// a player notices the objective never appears.</para>
    ///
    /// <para><b>Absent: no emergency.</b> Every flag reads false, the ship reads powered and the
    /// recovery text is empty. Correct rather than merely safe: with no ship-power system
    /// installed the ship's power cannot fail, so "no emergency" is the true answer.</para>
    /// </summary>
    public interface IShipPowerStatusProvider
    {
        /// <summary>True while the crew is being asked to restore ship power.</summary>
        bool IsRestoreObjectiveActive { get; }

        /// <summary>True while the ship battery is broken.</summary>
        bool IsBatteryBroken { get; }

        /// <summary>
        /// True while the ship has power: the owner's power is on and its battery is intact.
        /// </summary>
        bool IsShipPowerOnline { get; }

        /// <summary>
        /// True when an active restore emergency can be acted on in orbit: the free repair is
        /// available, or an apparatus is aboard the ship.
        /// </summary>
        bool IsRestoreRecoveryActionableInOrbit { get; }

        /// <summary>
        /// Display text for the "recover the part" step, worded by the owner because the item
        /// it names is the owner's. Never null; empty means the owner has no wording and the
        /// consumer should use its own.
        /// </summary>
        string RestoreRecoveryObjectiveText { get; }

        /// <summary>True when some player is carrying the part needed to restore power.</summary>
        bool IsAnyPlayerHoldingRestoreItem { get; }
    }

    /// <summary>
    /// Direction of an escalation AI toward a ship-power sabotage target, published by whichever
    /// assembly owns the ship battery under <see cref="ModuleCapabilities.BatterySabotage"/>.
    ///
    /// <para><b>Why the parameters are <see cref="object"/> and loose floats.</b> Everything
    /// under <c>Y4NGZCore.Modules</c> is plain BCL so the off-engine regression harnesses can
    /// compile and execute the real sources; <c>EnemyAI</c>, <c>PlayerControllerB</c> and
    /// <c>Vector3</c> are all engine types. Both sides of this contract already live in the
    /// engine and cast at their own boundary, which is one line each — strictly less ceremony
    /// than the six <see cref="System.Reflection.MethodInfo"/> lookups this replaces, and
    /// unlike them it fails at compile time rather than at 2 a.m. in a player's log.</para>
    ///
    /// <para>An implementation must treat an argument of an unexpected runtime type as "not my
    /// enemy" and answer the same way it answers for an unknown one: no target, no destination,
    /// release the interrupt.</para>
    ///
    /// <para><b>Absent:</b> no sabotage target exists. Forcing one fails, none is ever active,
    /// there is no destination and no interrupt target, and
    /// <see cref="ShouldReleaseInterrupt"/> reads <b>true</b> — an AI holding an interrupt for a
    /// system that is not installed must let go, not wait forever.</para>
    /// </summary>
    public interface IBatterySabotageCoordinator
    {
        /// <summary>Assigns <paramref name="enemy"/> to the current sabotage target, if any.</summary>
        bool TryForceTarget(object enemy);

        /// <summary>True while <paramref name="enemy"/> holds a sabotage target.</summary>
        bool IsTargetActive(object enemy);

        /// <summary>
        /// World position <paramref name="enemy"/> should move to, in the game's world space.
        /// Outputs are zero when this returns false.
        /// </summary>
        bool TryGetDestination(object enemy, out float x, out float y, out float z);

        /// <summary>
        /// The player <paramref name="enemy"/> should interrupt its sabotage for, or null when
        /// there is none. Returned as <see cref="object"/> for the reason on the interface.
        /// </summary>
        object TryGetInterruptTarget(object enemy);

        /// <summary>
        /// True when <paramref name="enemy"/> should stop interrupting for
        /// <paramref name="player"/>. <b>True is the safe answer</b>, and the one the facade
        /// substitutes whenever this cannot be asked.
        /// </summary>
        bool ShouldReleaseInterrupt(object enemy, object player);

        /// <summary>Clears any interrupt <paramref name="enemy"/> is holding. Idempotent.</summary>
        void ClearInterrupt(object enemy);
    }

    /// <summary>
    /// The receiving end of a full-wall monitor takeover, published by whichever assembly owns
    /// the ship's own monitor content under
    /// <see cref="ModuleCapabilities.ExternalMonitorTakeover"/>.
    ///
    /// <para>The takeover tells the ship-systems monitors to stand down and hands them the
    /// texture it is painting; when it ends they resume their own content. This is the
    /// <em>handoff</em>, not the arbitration — who is allowed to take the wall is decided by
    /// <c>Y4NGZCore.Modules.Monitor.MonitorArbiter</c>, and a caller that has not won the wall
    /// there must not call this.</para>
    ///
    /// <para><b>Absent:</b> every call is a silent no-op. A profile without the ship-systems
    /// monitors has nothing to stand down, and the takeover paints the vanilla screens
    /// directly.</para>
    /// </summary>
    public interface IExternalMonitorTakeoverSink
    {
        /// <summary>
        /// Suspends this assembly's own monitor content and shows
        /// <paramref name="takeoverTexture"/> instead. The texture is a
        /// <c>UnityEngine.Texture</c>, typed as <see cref="object"/> to keep this layer
        /// engine-free; an implementation that does not recognize it must still suspend its own
        /// content rather than refusing, because the caller is painting the wall either way.
        /// May be null, meaning "suspend, I will paint the renderers myself".
        /// </summary>
        void BeginTakeover(object takeoverTexture);

        /// <summary>
        /// Swaps the texture mid-takeover, for a caller animating its content. A no-op when no
        /// takeover is running.
        /// </summary>
        void UpdateTakeoverTexture(object takeoverTexture);

        /// <summary>Resumes this assembly's own monitor content. Idempotent.</summary>
        void EndTakeover();
    }

    /// <summary>
    /// What the ship's own monitor content is doing, and the two flags a ceremony sets on it,
    /// published under <see cref="ModuleCapabilities.ShipPresentation"/>.
    ///
    /// <para><b>Distinct from <see cref="IExternalMonitorTakeoverSink"/>.</b> That contract is
    /// the wall handoff — "stand down, here is my texture". This one is the smaller set of
    /// questions a <em>partial</em> presentation asks before it starts: is a bigger presentation
    /// already running, and please hold your own content back while mine is up. They are
    /// separate because a caller wants exactly one of them and forcing the announcement to
    /// implement a texture handoff it never makes would be worse than two small
    /// interfaces.</para>
    ///
    /// <para><b>Absent:</b> nothing is running, nothing to suppress. Both reads are false and
    /// both setters are no-ops — which is right: with no ship-systems monitor content installed
    /// there is no competing presentation and nothing to hold back.</para>
    /// </summary>
    public interface IShipPresentationCoordinator
    {
        /// <summary>True while a primary-monitor takeover is on screen.</summary>
        bool IsPrimaryMonitorTakeoverActive { get; }

        /// <summary>True while a full-wall external takeover is on screen.</summary>
        bool IsExternalMonitorTakeoverActive { get; }

        /// <summary>True when the ship fuel system is switched on.</summary>
        bool IsFuelSystemEnabled { get; }

        /// <summary>
        /// Holds this assembly's own monitor content back while a quota presentation is up.
        /// <paramref name="quota"/> is informational and ignored when
        /// <paramref name="active"/> is false. Must be idempotent — a ceremony's teardown paths
        /// all clear it, and several of them can run for one ceremony.
        /// </summary>
        void SetQuotaPresentationActive(bool active, int quota);

        /// <summary>
        /// Marks the primary monitor as taken over, or gives it back. Idempotent, for the same
        /// reason.
        /// </summary>
        void SetPrimaryMonitorTakeoverActive(bool active);

        /// <summary>
        /// One line describing the ship monitor row's current state, for the monitor debug
        /// dump. Never null; empty when there is nothing to describe.
        /// </summary>
        string DescribeMonitorRow();

        /// <summary>
        /// One line describing the shared small-monitor face map, for the same debug dump.
        /// Never null; empty when there is nothing to describe.
        /// </summary>
        string DescribeMonitorFaceMap();
    }

    /// <summary>
    /// Consumer-side facade for the ship-systems contracts. Every member has a defined answer
    /// with nothing registered, and no provider exception can propagate into gameplay or
    /// AI code.
    /// </summary>
    public static class ShipSystemsServices
    {
        // ── Ship power ────────────────────────────────────────────────────────

        /// <summary>True when a power-status provider is registered. Diagnostics only.</summary>
        public static bool HasPowerStatus =>
            ModuleCapabilityRegistry.IsAvailable(ModuleCapabilities.ShipPowerStatus);

        /// <summary>
        /// <see cref="IShipPowerStatusProvider.IsRestoreObjectiveActive"/>, or false when
        /// absent or throwing.
        /// </summary>
        public static bool IsRestoreObjectiveActive =>
            ReadPower("isRestoreObjectiveActive", p => p.IsRestoreObjectiveActive);

        /// <summary>
        /// <see cref="IShipPowerStatusProvider.IsBatteryBroken"/>, or false when absent or
        /// throwing.
        /// </summary>
        public static bool IsBatteryBroken => ReadPower("isBatteryBroken", p => p.IsBatteryBroken);

        /// <summary>
        /// <see cref="IShipPowerStatusProvider.IsShipPowerOnline"/>, or <b>true</b> when absent or
        /// throwing: a ship with no power system, or one whose owner cannot answer, keeps its power.
        /// </summary>
        public static bool IsShipPowerOnline
        {
            get
            {
                if (!ModuleCapabilityRegistry.TryGet(
                        ModuleCapabilities.ShipPowerStatus, out IShipPowerStatusProvider provider))
                {
                    return true;
                }

                try
                {
                    return provider.IsShipPowerOnline;
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.WarnOnce(
                        "shipsystems.isShipPowerOnline",
                        $"[ShipSystems] Power status 'isShipPowerOnline' failed: {ex.GetType().Name}: {ex.Message}");
                    return true;
                }
            }
        }

        /// <summary>
        /// <see cref="IShipPowerStatusProvider.IsRestoreRecoveryActionableInOrbit"/>, or false
        /// when absent or throwing.
        /// </summary>
        public static bool IsRestoreRecoveryActionableInOrbit =>
            ReadPower("isRestoreRecoveryActionableInOrbit", p => p.IsRestoreRecoveryActionableInOrbit);

        /// <summary>
        /// <see cref="IShipPowerStatusProvider.IsAnyPlayerHoldingRestoreItem"/>, or false when
        /// absent or throwing.
        /// </summary>
        public static bool IsAnyPlayerHoldingRestoreItem =>
            ReadPower("isAnyPlayerHoldingRestoreItem", p => p.IsAnyPlayerHoldingRestoreItem);

        /// <summary>
        /// <see cref="IShipPowerStatusProvider.RestoreRecoveryObjectiveText"/>, or an empty
        /// string when absent, blank, or throwing. Never null.
        /// </summary>
        public static string RestoreRecoveryObjectiveText
        {
            get
            {
                if (!ModuleCapabilityRegistry.TryGet(
                        ModuleCapabilities.ShipPowerStatus, out IShipPowerStatusProvider provider))
                {
                    return string.Empty;
                }

                try
                {
                    return provider.RestoreRecoveryObjectiveText ?? string.Empty;
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.WarnOnce(
                        "shipsystems.restoreRecoveryObjectiveText",
                        "[ShipSystems] Power status text failed: " +
                        $"{ex.GetType().Name}: {ex.Message}");
                    return string.Empty;
                }
            }
        }

        private static bool ReadPower(string key, Func<IShipPowerStatusProvider, bool> read)
        {
            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.ShipPowerStatus, out IShipPowerStatusProvider provider))
            {
                return false;
            }

            try
            {
                return read(provider);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "shipsystems." + key,
                    $"[ShipSystems] Power status '{key}' failed: {ex.GetType().Name}: {ex.Message}");
                return false;
            }
        }

        // ── Battery sabotage ──────────────────────────────────────────────────

        /// <summary>
        /// <see cref="IBatterySabotageCoordinator.TryForceTarget"/>, or false when absent or
        /// throwing.
        /// </summary>
        public static bool TryForceBatterySabotageTarget(object enemy) =>
            ReadSabotage("tryForceTarget", enemy, (c, e) => c.TryForceTarget(e), false);

        /// <summary>
        /// <see cref="IBatterySabotageCoordinator.IsTargetActive"/>, or false when absent or
        /// throwing.
        /// </summary>
        public static bool IsBatterySabotageTargetActive(object enemy) =>
            ReadSabotage("isTargetActive", enemy, (c, e) => c.IsTargetActive(e), false);

        /// <summary>
        /// <see cref="IBatterySabotageCoordinator.TryGetDestination"/>, or false with a zero
        /// position when absent or throwing.
        /// </summary>
        public static bool TryGetBatterySabotageDestination(
            object enemy, out float x, out float y, out float z)
        {
            x = 0f;
            y = 0f;
            z = 0f;
            if (enemy == null ||
                !ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.BatterySabotage, out IBatterySabotageCoordinator coordinator))
            {
                return false;
            }

            try
            {
                return coordinator.TryGetDestination(enemy, out x, out y, out z);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "shipsystems.sabotage.tryGetDestination",
                    $"[ShipSystems] Sabotage destination failed: {ex.GetType().Name}: {ex.Message}");
                x = 0f;
                y = 0f;
                z = 0f;
                return false;
            }
        }

        /// <summary>
        /// <see cref="IBatterySabotageCoordinator.TryGetInterruptTarget"/>, or null when absent
        /// or throwing.
        /// </summary>
        public static object TryGetBatterySabotageInterruptTarget(object enemy)
        {
            if (enemy == null ||
                !ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.BatterySabotage, out IBatterySabotageCoordinator coordinator))
            {
                return null;
            }

            try
            {
                return coordinator.TryGetInterruptTarget(enemy);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "shipsystems.sabotage.tryGetInterruptTarget",
                    $"[ShipSystems] Sabotage interrupt target failed: " +
                    $"{ex.GetType().Name}: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// <see cref="IBatterySabotageCoordinator.ShouldReleaseInterrupt"/>, or <b>true</b>
        /// when absent or throwing — an AI must not hold an interrupt nobody can end.
        /// </summary>
        public static bool ShouldReleaseBatterySabotageInterrupt(object enemy, object player)
        {
            if (enemy == null || player == null ||
                !ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.BatterySabotage, out IBatterySabotageCoordinator coordinator))
            {
                return true;
            }

            try
            {
                return coordinator.ShouldReleaseInterrupt(enemy, player);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "shipsystems.sabotage.shouldReleaseInterrupt",
                    $"[ShipSystems] Sabotage interrupt release failed: " +
                    $"{ex.GetType().Name}: {ex.Message}. Releasing.");
                return true;
            }
        }

        /// <summary>
        /// <see cref="IBatterySabotageCoordinator.ClearInterrupt"/>. A no-op when absent or
        /// throwing.
        /// </summary>
        public static void ClearBatterySabotageInterrupt(object enemy)
        {
            if (enemy == null ||
                !ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.BatterySabotage, out IBatterySabotageCoordinator coordinator))
            {
                return;
            }

            try
            {
                coordinator.ClearInterrupt(enemy);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "shipsystems.sabotage.clearInterrupt",
                    $"[ShipSystems] Sabotage interrupt clear failed: " +
                    $"{ex.GetType().Name}: {ex.Message}");
            }
        }

        private static bool ReadSabotage(
            string key,
            object enemy,
            Func<IBatterySabotageCoordinator, object, bool> read,
            bool absentAnswer)
        {
            if (enemy == null ||
                !ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.BatterySabotage, out IBatterySabotageCoordinator coordinator))
            {
                return absentAnswer;
            }

            try
            {
                return read(coordinator, enemy);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "shipsystems.sabotage." + key,
                    $"[ShipSystems] Sabotage '{key}' failed: {ex.GetType().Name}: {ex.Message}");
                return absentAnswer;
            }
        }

        // ── External monitor takeover ─────────────────────────────────────────

        /// <summary>
        /// <see cref="IExternalMonitorTakeoverSink.BeginTakeover"/>. A no-op when absent or
        /// throwing; returns whether a sink actually took the handoff, for diagnostics only.
        /// </summary>
        public static bool BeginExternalMonitorTakeover(object takeoverTexture) =>
            InvokeSink("begin", sink => sink.BeginTakeover(takeoverTexture));

        /// <summary>
        /// <see cref="IExternalMonitorTakeoverSink.UpdateTakeoverTexture"/>. A no-op when
        /// absent or throwing.
        /// </summary>
        public static bool UpdateExternalMonitorTakeoverTexture(object takeoverTexture) =>
            InvokeSink("update", sink => sink.UpdateTakeoverTexture(takeoverTexture));

        /// <summary>
        /// <see cref="IExternalMonitorTakeoverSink.EndTakeover"/>. A no-op when absent or
        /// throwing.
        /// </summary>
        public static bool EndExternalMonitorTakeover() =>
            InvokeSink("end", sink => sink.EndTakeover());

        // ── Ship presentation ─────────────────────────────────────────────────

        /// <summary>
        /// <see cref="IShipPresentationCoordinator.IsPrimaryMonitorTakeoverActive"/>, or false
        /// when absent or throwing.
        /// </summary>
        public static bool IsPrimaryMonitorTakeoverActive =>
            ReadPresentation("isPrimaryMonitorTakeoverActive", c => c.IsPrimaryMonitorTakeoverActive);

        /// <summary>
        /// <see cref="IShipPresentationCoordinator.IsExternalMonitorTakeoverActive"/>, or false
        /// when absent or throwing.
        /// </summary>
        public static bool IsExternalMonitorTakeoverActive =>
            ReadPresentation("isExternalMonitorTakeoverActive", c => c.IsExternalMonitorTakeoverActive);

        /// <summary>
        /// <see cref="IShipPresentationCoordinator.IsFuelSystemEnabled"/>, or false when absent
        /// or throwing — no ship-systems module means no fuel system.
        /// </summary>
        public static bool IsFuelSystemEnabled =>
            ReadPresentation("isFuelSystemEnabled", c => c.IsFuelSystemEnabled);

        /// <summary>
        /// <see cref="IShipPresentationCoordinator.SetQuotaPresentationActive"/>. A no-op when
        /// absent or throwing.
        /// </summary>
        public static void SetQuotaPresentationActive(bool active, int quota) =>
            InvokePresentation("setQuotaPresentationActive", c => c.SetQuotaPresentationActive(active, quota));

        /// <summary>
        /// <see cref="IShipPresentationCoordinator.SetPrimaryMonitorTakeoverActive"/>. A no-op
        /// when absent or throwing.
        /// </summary>
        public static void SetPrimaryMonitorTakeoverActive(bool active) =>
            InvokePresentation("setPrimaryMonitorTakeoverActive", c => c.SetPrimaryMonitorTakeoverActive(active));

        /// <summary>
        /// <see cref="IShipPresentationCoordinator.DescribeMonitorRow"/>, or
        /// <c>"unavailable"</c> when absent or throwing. Diagnostics only.
        /// </summary>
        public static string DescribeMonitorRow() =>
            Describe("describeMonitorRow", c => c.DescribeMonitorRow());

        /// <summary>
        /// <see cref="IShipPresentationCoordinator.DescribeMonitorFaceMap"/>, or
        /// <c>"unavailable"</c> when absent or throwing. Diagnostics only.
        /// </summary>
        public static string DescribeMonitorFaceMap() =>
            Describe("describeMonitorFaceMap", c => c.DescribeMonitorFaceMap());

        private static string Describe(string key, Func<IShipPresentationCoordinator, string> read)
        {
            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.ShipPresentation, out IShipPresentationCoordinator coordinator))
            {
                return "unavailable";
            }

            try
            {
                string described = read(coordinator);
                return string.IsNullOrEmpty(described) ? "unavailable" : described;
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "shipsystems.presentation." + key,
                    $"[ShipSystems] Presentation '{key}' failed: {ex.GetType().Name}: {ex.Message}");
                return "unavailable";
            }
        }

        private static bool ReadPresentation(string key, Func<IShipPresentationCoordinator, bool> read)
        {
            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.ShipPresentation, out IShipPresentationCoordinator coordinator))
            {
                return false;
            }

            try
            {
                return read(coordinator);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "shipsystems.presentation." + key,
                    $"[ShipSystems] Presentation '{key}' failed: {ex.GetType().Name}: {ex.Message}");
                return false;
            }
        }

        private static void InvokePresentation(string key, Action<IShipPresentationCoordinator> call)
        {
            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.ShipPresentation, out IShipPresentationCoordinator coordinator))
            {
                return;
            }

            try
            {
                call(coordinator);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "shipsystems.presentation." + key,
                    $"[ShipSystems] Presentation '{key}' failed: {ex.GetType().Name}: {ex.Message}");
            }
        }

        private static bool InvokeSink(string key, Action<IExternalMonitorTakeoverSink> call)
        {
            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.ExternalMonitorTakeover,
                    out IExternalMonitorTakeoverSink sink))
            {
                return false;
            }

            try
            {
                call(sink);
                return true;
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "shipsystems.monitorTakeover." + key,
                    $"[ShipSystems] Monitor takeover '{key}' failed: " +
                    $"{ex.GetType().Name}: {ex.Message}");
                return false;
            }
        }
    }
}
