using System;
using System.IO;
using System.Linq;
using Y4NGZCompany.Facility.Interior.Placement.Authored;

namespace PestControlRegression
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("readiness reports outstanding prerequisites", ReadinessReportsOutstandingPrerequisites);
            Run("ready barrier proceeds immediately", ReadyBarrierProceedsImmediately);
            Run("wait policy logs then throttles", WaitPolicyLogsThenThrottles);
            Run("wait policy degrades at timeout", WaitPolicyDegradesAtTimeout);
            Run("production lifecycle source guards", ProductionLifecycleSourceGuards);
            Run("normal preview rejects unsafe placement", NormalPreviewRejectsUnsafePlacement);
            Run("unsafe preview remains local only", UnsafePreviewRemainsLocalOnly);
            Run("network spawn requires production reservation", NetworkSpawnRequiresProductionReservation);
            Run("late CCTV placement fails closed", LateCctvPlacementFailsClosed);
            Run("four walls share one moving assembly", FourWallsShareOneMovingAssembly);
            Run("trap milestone requires a capture", TrapMilestoneRequiresACapture);
            Run("locate milestone requires discovery", LocateMilestoneRequiresDiscovery);
            Run("first-person diagnostics default off", FirstPersonDiagnosticsDefaultOff);
            Run("cage winch travels continuously", CageWinchTravelsContinuously);

            if (_failed == 0)
            {
                Console.WriteLine($"Pest Control regression checks passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"Pest Control regression checks failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        private static void ReadinessReportsOutstandingPrerequisites()
        {
            var none = new HostFacilityPlacementReadiness(false, false, false);
            Assert(!none.IsReady, "An empty readiness state was reported ready.");
            Assert(none.OutstandingPrerequisites.Contains("host-peer"), "Missing host-peer prerequisite.");
            Assert(none.OutstandingPrerequisites.Contains("CCTV"), "Missing CCTV prerequisite.");
            Assert(none.OutstandingPrerequisites.Contains("Mainframe/Stash"), "Missing fixture prerequisite.");

            var cameraOnly = new HostFacilityPlacementReadiness(true, true, false);
            Assert(cameraOnly.OutstandingPrerequisites == "Mainframe/Stash", "Fixture-only wait was not exact.");
        }

        private static void ReadyBarrierProceedsImmediately()
        {
            var ready = new HostFacilityPlacementReadiness(true, true, true);
            Assert(ready.IsReady, "Complete readiness state was not ready.");
            Assert(
                AuthoredPlacementReadinessPolicy.Evaluate(ready, 0f, 0f) == AuthoredPlacementReadinessDisposition.Ready,
                "Ready state did not proceed immediately.");
        }

        private static void WaitPolicyLogsThenThrottles()
        {
            var waiting = new HostFacilityPlacementReadiness(true, false, true);
            Assert(
                AuthoredPlacementReadinessPolicy.Evaluate(waiting, 0f, 0f) == AuthoredPlacementReadinessDisposition.LogAndWait,
                "Initial wait did not request a progress log.");
            Assert(
                AuthoredPlacementReadinessPolicy.Evaluate(waiting, 1f, 5f) == AuthoredPlacementReadinessDisposition.Wait,
                "Progress logging was not throttled.");
        }

        private static void WaitPolicyDegradesAtTimeout()
        {
            var waiting = new HostFacilityPlacementReadiness(true, false, false);
            Assert(
                AuthoredPlacementReadinessPolicy.Evaluate(
                    waiting,
                    AuthoredPlacementReadinessPolicy.TimeoutSeconds,
                    AuthoredPlacementReadinessPolicy.TimeoutSeconds + 1f)
                == AuthoredPlacementReadinessDisposition.ProceedDegraded,
                "Readiness wait did not enter bounded degraded recovery.");
        }

        private static void ProductionLifecycleSourceGuards()
        {
            string contract = ReadSource("src", "Y4NGZCompany", "Contracts", "PestControl", "PestControlContract.cs");
            string production = ReadSource("src", "Y4NGZCompany", "Contracts", "PestControl", "PestControlTrapPlacer.Production.cs");
            string registry = ReadSource("src", "Y4NGZCompany", "Contracts", "PestControl", "PestControlTrapRegistry.cs");
            Assert(contract.Contains("StartCoroutine(SpawnProductionTrap())"), "Automatic lifecycle no longer starts production placement.");
            string spawnRoutine = Slice(contract, "private static IEnumerator SpawnProductionTrap()", "private static void DisableUnsupportedRound");
            Assert(!spawnRoutine.Contains("TryResolveImmediate"), "Automatic lifecycle depends on the immediate diagnostic probe.");
            Assert(!spawnRoutine.Contains("PestControlDebugApi"), "Automatic lifecycle depends on the debug API.");
            Assert(contract.Contains("PEST_TRAP_FAILURE"), "Explicit trap failure log is missing.");
            Assert(contract.Contains("fallback=Salvage"), "Salvage fallback is not explicit.");
            Assert(contract.Contains("Contract trap ready"), "Successful contract-ready log is missing.");
            Assert(production.Contains("PEST_READINESS_WAIT"), "Readiness progress logging is missing.");
            Assert(production.Contains("PEST_READINESS_TIMEOUT"), "Bounded readiness recovery is missing.");
            Assert(production.Contains("PEST_PLACEMENT_REJECTED"), "Production rejection logging is missing.");
            Assert(production.Contains("Production placement selected"), "Production selection logging is missing.");
            Assert(registry.Contains("PEST_TRAP_SPAWN"), "Successful network spawn log is missing.");
        }

        private static void NormalPreviewRejectsUnsafePlacement()
        {
            string source = ReadSource("src", "Y4NGZCompany", "Contracts", "PestControl", "PestControlDebugApi.cs");
            string method = Slice(source, "public static string BuildTrapPreview()", "public static string BuildUnsafeTrapPreview()");
            Assert(method.Contains("PestControlPlacementDebugVisual.Clear();"), "Normal preview leaves colored placement cells visible.");
            Assert(method.Contains("!placement.IsProductionValid"), "Normal preview does not reject production-invalid results.");
            Assert(method.Contains("TryReservePlacement(placement)"), "Normal preview bypasses the compound reservation.");
        }

        private static void UnsafePreviewRemainsLocalOnly()
        {
            string source = ReadSource("src", "Y4NGZCompany", "Contracts", "PestControl", "PestControlDebugApi.cs");
            string method = Slice(source, "public static string BuildUnsafeTrapPreview()", "public static string DropTrapPreview()");
            Assert(method.Contains("BuildLocalPreview(placement)"), "Unsafe override no longer builds a local-only preview.");
            Assert(!method.Contains("PestControlTrapRegistry.TrySpawn"), "Unsafe override can network-spawn.");
            Assert(!method.Contains("TryReservePlacement"), "Unsafe override claims production space.");
        }

        private static void NetworkSpawnRequiresProductionReservation()
        {
            string source = ReadSource("src", "Y4NGZCompany", "Contracts", "PestControl", "PestControlTrapRegistry.cs");
            Assert(source.Contains("!placement.IsSpawnReady"), "Network spawn does not require production validity plus reservation.");
        }

        private static void LateCctvPlacementFailsClosed()
        {
            string instantiation = ReadSource("src", "LethalCCTV", "Facility", "Cameras", "DungeonCameraSpawner.Instantiation.cs");
            string pipeline = ReadSource("src", "LethalCCTV", "Facility", "Cameras", "DungeonCameraSpawner.Pipeline.cs");
            int rejection = instantiation.IndexOf("Camera rejected before construction", StringComparison.Ordinal);
            int construction = instantiation.IndexOf("new GameObject", StringComparison.Ordinal);
            Assert(rejection >= 0 && construction > rejection, "CCTV construction occurs before its reservation can reject overlap.");
            Assert(pipeline.Contains("authoredHolder == null"), "Authored CCTV does not handle reservation rejection.");
            Assert(pipeline.Contains("reviewedHolder != null"), "Reviewed CCTV does not handle reservation rejection.");
            Assert(pipeline.Contains("fallbackHolder == null"), "Fallback CCTV does not handle reservation rejection.");
            Assert(pipeline.Contains("holder == null"), "Surface CCTV does not handle reservation rejection.");
            Assert(pipeline.Contains("reason=fixture-reservation-conflict"), "CCTV reservation rejection is not diagnosable.");
        }

        private static void FourWallsShareOneMovingAssembly()
        {
            string source = ReadSource(
                "src", "Y4NGZCompany", "Contracts", "PestControl", "PestControlTrapAssembler.Authored.cs");
            Assert(source.Contains("new GameObject(\"FenceAssembly\")"), "Shared FenceAssembly is missing.");
            Assert(Count(source, "BuildAuthoredFenceSide(parts, fence.transform") == 4, "Authored trap does not build exactly four fence sides.");
            Assert(source.Contains("parts[\"PestTrap_PlatformTile\"], authoredRoot.transform"), "Platform is not stationary outside FenceAssembly.");
            Assert(source.Contains("preview.Initialize(fence.transform"), "Trap motion is not driven by the shared FenceAssembly.");
        }

        private static string ReadSource(params string[] parts)
        {
            string root = FindRepositoryRoot();
            return File.ReadAllText(Path.Combine(new[] { root }.Concat(parts).ToArray()));
        }

        private static string FindRepositoryRoot()
        {
            DirectoryInfo current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current != null)
            {
                if (Directory.Exists(Path.Combine(current.FullName, "src"))
                    && Directory.Exists(Path.Combine(current.FullName, "tests")))
                    return current.FullName;
                current = current.Parent;
            }
            throw new DirectoryNotFoundException("Could not locate the repository root.");
        }

        private static void FirstPersonDiagnosticsDefaultOff()
        {
            string bootstrap = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(), "src", "Y4NGZCompany", "Bootstrap", "ContractsBootstrap.cs"));
            string binding = Slice(
                bootstrap,
                "PestLeverFirstPersonDiagnostics = Config.Bind(",
                "ShadowRaidDebugEnabled = Config.Bind(");

            Assert(binding.Contains("\"PestLeverFirstPersonDiagnostics\""),
                "The Pest lever troubleshooting toggle is no longer registered.");
            Assert(binding.Contains("false,"),
                "The resolved Pest lever diagnostics are enabled by default again.");
            Assert(binding.Contains("Leave false during normal play"),
                "The Pest lever diagnostic toggle no longer explains its production-safe setting.");
        }

        /// <summary>
        /// The middle objective must be gated on a real capture. It used to read
        /// <c>SpecimenLured</c>, which the server latches the moment any living enemy's centre
        /// point crosses the platform — cage up or down — so one creature wandering through
        /// marked the contract for the rest of the round. The flag itself stays: it still drives
        /// the CCTV trap marker.
        /// </summary>
        private static void TrapMilestoneRequiresACapture()
        {
            string contract = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(), "src", "Y4NGZCompany", "Contracts", "PestControl", "PestControlContract.cs"));
            string objectives = Slice(contract, "internal static List<MoonContractObjective> GetObjectives()", "private static IEnumerator");

            // #725: SpecimenLured is allowed back for exactly one line, the lure step, which
            // is what presence on the platform means. The capture step must stay gated on an
            // actual capture, which is the assertion that matters.
            Assert(objectives.Contains("bool lured = _trapped || (rigged && trap.SpecimenLured)"),
                "The lure step no longer reads the replicated SpecimenLured latch.");
            Assert(objectives.Contains("CapturedTotal > 0"),
                "The trap milestone is no longer gated on a capture.");
            Assert(objectives.Contains("\"Drop the cage on the specimen\", _trapped ? 1 : 0"),
                "The capture step is no longer gated on _trapped.");
            // The departure line is the shared closing objective appended by
            // MoonContractState.GetObjectives ("Return to Orbit"); the contract must not
            // carry its own ship-leaving row on top of it.
            Assert(!objectives.Contains("shipIsLeaving"),
                "Pest Control carries its own departure row again; the shared Return to Orbit line covers it.");
            string state = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(), "src", "Y4NGZCompany", "Contracts", "_Shared", "MoonContractState.cs"));
            Assert(state.Contains("ReturnObjectiveText = \"Return to Orbit\"")
                   && state.Contains("objectives.Add(new MoonContractObjective(ReturnObjectiveText"),
                "MoonContractState no longer appends the shared Return to Orbit objective.");

            // The trap despawns at round end, so an unlatched card blanks exactly when the escape
            // step should tick. Same reason PayloadContract latches _delivered.
            Assert(objectives.Contains("_trapped |="),
                "The capture milestone no longer latches and will collapse when the trap despawns.");

            Assert(!objectives.Contains("\"RIG THE TRAP\"") && !objectives.Contains("\"CONTAINED\""),
                "The all-caps objective labels are back; every other contract uses sentence case.");
            Assert(objectives.Contains("\"Lure a specimen onto the platform\"")
                   && objectives.Contains("\"Drop the cage on the specimen\""),
                "The lure and capture steps are no longer two plain-verb lines (#725).");
            Assert(!objectives.Contains("\"Leave the moon\"") && !objectives.Contains("with the specimen"),
                "The per-contract departure wording is back; the shared closing line replaced it (#725).");
            Assert(Count(objectives, "new MoonContractObjective(") == 3,
                "Pest Control no longer publishes exactly three objectives.");

            string controller = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(), "src", "Y4NGZCompany", "Contracts", "PestControl", "PestControlTrapController.cs"));
            Assert(controller.Contains("internal bool SpecimenLured"),
                "SpecimenLured was removed, but the CCTV trap marker still consumes it.");
            Assert(controller.Contains("\"Drop cage : [LMB]\"")
                   && controller.Contains("\"Raise cage : [LMB]\""),
                "The lever prompts no longer name the cage action clearly.");
            Assert(!controller.Contains("\"Release trap : [LMB]\"")
                   && !controller.Contains("\"Winch trap : [LMB]\""),
                "The ambiguous legacy lever prompts are back.");
        }

        /// <summary>
        /// The first objective must be gated on discovery, not existence. It used to read
        /// <c>rigged || _trapped</c>, and the host assembles the rig during the placement barrier
        /// with its footprint replicating the same frame — so "Locate the containment cage"
        /// arrived on the card already ticked and the visible first objective was the capture
        /// (#672, regression of #382's "no milestone on presence alone").
        /// </summary>
        private static void LocateMilestoneRequiresDiscovery()
        {
            string contract = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(), "src", "Y4NGZCompany", "Contracts", "PestControl", "PestControlContract.cs"));
            string objectives = Slice(contract, "internal static List<MoonContractObjective> GetObjectives()", "private static bool LocalPlayerHasReachedTrap");

            Assert(!objectives.Contains("rigged || _trapped ? 1 : 0"),
                "The locate objective is gated on the rig existing again; it ticks pre-checked at contract start.");
            Assert(objectives.Contains("_located ? 1 : 0"),
                "The locate objective no longer reads the per-client discovery latch.");
            Assert(objectives.Contains("_located |= _trapped ||"),
                "The discovery latch no longer implies located-on-capture; a capture-first crew would stall the card.");
            Assert(contract.Contains("_located = false;"),
                "The discovery latch is not reset with the run state.");
            Assert(contract.Contains("localPlayerController"),
                "Discovery is no longer measured against the local player.");
            Assert(contract.Contains("FootprintMeters * 0.5f + LocateMarginMeters"),
                "Discovery is no longer footprint-edge-relative; a wide authored site would only count at its centre.");
        }

        /// <summary>
        /// The winch used to quantize its travel to eighteen notches and blend only 35% of the
        /// smooth value back in, meant to read as a pawl. It snapped ~3.6% of the travel at every
        /// notch and read as a stutter instead.
        /// </summary>
        private static void CageWinchTravelsContinuously()
        {
            string preview = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(), "src", "Y4NGZCompany", "Contracts", "PestControl", "PestControlTrapPreview.cs"));
            string raise = Slice(preview, "private IEnumerator RaiseRoutine()", "private void SetFenceHeight");

            Assert(!raise.Contains("Mathf.Floor"), "The winch raise quantizes its travel again.");
            Assert(!preview.Contains("RaiseRatchetSteps"), "The winch ratchet constant is back.");
            Assert(raise.Contains("Mathf.SmoothStep"), "The winch raise is no longer eased continuously.");

            // Read from source rather than the constant: this project compiles two files, not the
            // whole assembly, so the type itself is not available here.
            float raiseSeconds = ReadFloatConstant(preview, "RaiseSeconds");
            Assert(raiseSeconds <= 2.5f, $"The winch raise is back to a stall at {raiseSeconds:0.##}s.");

            // The rope release is linked to the handle bottoming out, in both directions. That is
            // deliberate and predates the stutter complaint; it is not lag to be tuned away.
            Assert(Count(preview, "WaitForSeconds(LeverContactSeconds)") == 2,
                "The drop/raise rope-release linkage at handle bottom-out was lost.");
        }

        private static float ReadFloatConstant(string source, string name)
        {
            string marker = "const float " + name + " = ";
            int start = source.IndexOf(marker, StringComparison.Ordinal);
            Assert(start >= 0, $"Could not find a float constant named '{name}'.");

            start += marker.Length;
            int end = source.IndexOfAny(new[] { 'f', ';' }, start);
            Assert(end > start, $"Could not read the value of '{name}'.");

            return float.Parse(
                source.Substring(start, end - start).Trim(),
                System.Globalization.CultureInfo.InvariantCulture);
        }

        private static string Slice(string source, string startMarker, string endMarker)
        {
            int start = source.IndexOf(startMarker, StringComparison.Ordinal);
            int end = source.IndexOf(endMarker, start + startMarker.Length, StringComparison.Ordinal);
            Assert(start >= 0 && end > start, $"Could not isolate method between '{startMarker}' and '{endMarker}'.");
            return source.Substring(start, end - start);
        }

        private static int Count(string source, string value)
        {
            int count = 0;
            for (int index = 0; (index = source.IndexOf(value, index, StringComparison.Ordinal)) >= 0; index += value.Length)
                count++;
            return count;
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("PASS: " + name);
            }
            catch (Exception exception)
            {
                _failed++;
                Console.Error.WriteLine($"FAIL: {name}: {exception.Message}");
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
