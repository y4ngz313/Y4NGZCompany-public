using System;
using System.IO;
using Y4NGZCompany.Contracts.WasteDisposal;

namespace WasteDisposalRegression
{
    internal static class Program
    {
        private static int Main()
        {
            string root = FindRepositoryRoot();
            string contractDir = Path.Combine(root, "src", "Y4NGZCompany", "Contracts", "WasteDisposal");
            string controller = Read(contractDir, "WasteDisposalIncineratorController.cs");
            string contract = Read(contractDir, "WasteDisposalContract.cs");
            string adapter = Read(contractDir, "WasteDisposalIncineratorVisualAdapter.cs");
            string bindings = Read(contractDir, "WasteDisposalIncineratorBindings.cs");
            string rig = Read(contractDir, "WasteDisposalIncineratorRig.cs");
            string screen = Read(contractDir, "WasteDisposalIncineratorScreenDisplay.cs");
            string audio = Read(contractDir, "WasteDisposalIncineratorAudio.cs");
            string effects = Read(contractDir, "WasteDisposalIncineratorEffects.cs");
            string registry = Read(contractDir, "WasteDisposalIncineratorRegistry.cs");
            string state = File.ReadAllText(Path.Combine(root, "src", "Y4NGZCompany", "Contracts", "_Shared", "MoonContractState.cs"));
            string config = File.ReadAllText(Path.Combine(root, "src", "Y4NGZCompany", "Contracts", "_Shared", "ContractConfigRules.cs"));
            string balance = File.ReadAllText(Path.Combine(root, "src", "Y4NGZCompany", "Contracts", "_Shared", "ContractRiskBalanceSchemas.cs"));
            string roundEnd = File.ReadAllText(Path.Combine(root, "src", "Y4NGZCompany", "Contracts", "_Shared", "MoonContractRoundEndState.cs"));

            Assert(bindings.Contains("public Transform FeedDoor", StringComparison.Ordinal)
                   && bindings.Contains("public Transform StartButton", StringComparison.Ordinal)
                   && bindings.Contains("public Transform StopButton", StringComparison.Ordinal)
                   && bindings.Contains("public Renderer ScreenRenderer", StringComparison.Ordinal)
                   && bindings.Contains("public Transform SmokeFxSocket", StringComparison.Ordinal),
                "Authored visuals must bind semantic roles instead of exposing mesh hierarchy to gameplay.");
            Assert(bindings.Contains("new Vector3(0f, 68f, 0f)", StringComparison.Ordinal)
                   && rig.Contains("new Vector3(0f, 68f, 0f)", StringComparison.Ordinal),
                "The handed-off +X hinge must open the feed door at positive 68 degrees.");
            Assert(bindings.Contains("WasteDisposalCollisionBoxBinding[] CollisionBoxes", StringComparison.Ordinal)
                   && bindings.Contains("FeedDoorTravelSeconds = 0.65f", StringComparison.Ordinal),
                "Collision shape and door travel must remain semantic visual bindings.");
            Assert(adapter.Contains("bindings?.FeedDoor ?? FindAny", StringComparison.Ordinal),
                "The adapter must prefer explicit semantic bindings before compatibility aliases.");
            Assert(adapter.Contains("BuildProceduralVisual", StringComparison.Ordinal),
                "A missing authored prefab must have a procedural visual fallback.");
            Assert(adapter.Contains("BuildStableCollision", StringComparison.Ordinal),
                "Collision must be generated from the semantic footprint, not renderer bounds.");
            Assert(adapter.Contains("FurnaceCoreUpper", StringComparison.Ordinal)
                   && adapter.Contains("BatteryModule", StringComparison.Ordinal)
                   && adapter.Contains("ControlPod", StringComparison.Ordinal)
                   && adapter.Contains("visibly open right-front recess", StringComparison.Ordinal),
                "Fallback collision must follow the machine's solid subassemblies and leave visible recesses open.");
            Assert(adapter.Contains("BuildDoorInteraction(networkRoot, feedDoor, captureCenter, captureSize)", StringComparison.Ordinal)
                   && adapter.Contains("rootLocalCenter.x = captureCenter.x", StringComparison.Ordinal)
                   && adapter.Contains("rootLocalCenter.y = captureCenter.y", StringComparison.Ordinal)
                   && adapter.Contains("DoorInteractionFrontOffsetMeters = 0.28f", StringComparison.Ordinal)
                   && adapter.Contains("captureSize.x * 1.05f", StringComparison.Ordinal)
                   && adapter.Contains("DoorInteractionMinimumDepthMeters / absoluteScale.z", StringComparison.Ordinal),
                "The door interaction must be a broad chamber-centered slab in front of collision while still following the rotating door.");
            Assert(rig.Contains("TickFeedDoor()", StringComparison.Ordinal)
                   && rig.Contains("Mathf.MoveTowards", StringComparison.Ordinal)
                   && rig.Contains("Mathf.SmoothStep", StringComparison.Ordinal)
                   && rig.Contains("Quaternion.SlerpUnclamped", StringComparison.Ordinal),
                "The feed door must ease between open and closed states over multiple frames.");
            Assert(rig.Contains("TickVibration(burning)", StringComparison.Ordinal)
                   && rig.Contains("_visualRoot.localPosition", StringComparison.Ordinal)
                   && rig.Contains("VibrationPositionAmplitude = 0.018f", StringComparison.Ordinal)
                   && rig.Contains("VibrationRotationAmplitude = 0.55f", StringComparison.Ordinal)
                   && rig.Contains("float phase = Time.time * 35f", StringComparison.Ordinal)
                   && rig.Contains("ResetVibration()", StringComparison.Ordinal)
                   && !controller.Contains("transform.localPosition", StringComparison.Ordinal),
                "A visible mechanical oscillation must affect only the visual hierarchy while the network root and collision remain stable.");
            Assert(!controller.Contains("INC_FeedDoor", StringComparison.Ordinal)
                   && !controller.Contains("WasteDisposalIncineratorKit", StringComparison.Ordinal),
                "The network controller must not know authored FBX node or asset names.");
            Assert(!contract.Contains("ContractAssetLoader", StringComparison.Ordinal),
                "Contract orchestration must not depend on the art-loader implementation.");
            Assert(registry.Contains("art-free network prefab", StringComparison.OrdinalIgnoreCase)
                   && registry.Contains("AssignStableNetworkHash", StringComparison.Ordinal),
                "The network identity must remain stable across visual prefab replacements.");

            int collect = controller.IndexOf("ServerCollectEligibleItems(_eligible)", StringComparison.Ordinal);
            int commit = controller.IndexOf("_committed.Clear()", collect, StringComparison.Ordinal);
            Assert(collect >= 0 && commit > collect,
                "The server must refresh staged scrap before committing items to a burn.");
            Assert(controller.Contains("stagedValue < RequiredValue", StringComparison.Ordinal),
                "The burn must reject a chamber below the required scrap value.");
            Assert(controller.Contains("State != IncineratorState.Complete", StringComparison.Ordinal)
                   && controller.Contains("RestoreCommittedItems", StringComparison.Ordinal),
                "Interrupted burns must restore committed scrap.");
            Assert(controller.Contains("WasteDisposalItemProtection", StringComparison.Ordinal)
                   && controller.Contains("BreachHardDriveItem", StringComparison.Ordinal)
                   && controller.Contains("BreachDrillItem", StringComparison.Ordinal)
                   && controller.Contains("SurveyDroneItem", StringComparison.Ordinal),
                "Known objective items and extensible protected items must be rejected.");
            Assert(controller.Contains("[ServerRpc(RequireOwnership = false)]", StringComparison.Ordinal)
                   && controller.Contains("if (!IsServer", StringComparison.Ordinal),
                "Incinerator authority must remain on the server.");
            Assert(controller.Contains("NetworkVariable<bool> _doorOpen", StringComparison.Ordinal)
                   && controller.Contains("State != IncineratorState.Loading", StringComparison.Ordinal)
                   && controller.Contains("State != IncineratorState.Burning", StringComparison.Ordinal),
                "The feed door must be networked, loading-only, and locked while running or paused.");
            Assert(controller.Contains("Paused = 2", StringComparison.Ordinal)
                   && controller.Contains("ServerPauseBurn", StringComparison.Ordinal)
                   && controller.Contains("ServerResumeBurn", StringComparison.Ordinal)
                   && controller.Contains("_pausedRemaining.Value = RemainingSeconds", StringComparison.Ordinal),
                "Red must pause remaining time and green must resume without returning to loading.");
            Assert(controller.Contains("Malfunctioned = 3", StringComparison.Ordinal)
                   && controller.Contains("ServerMalfunction(\"periodic fault\")", StringComparison.Ordinal)
                   && controller.Contains("enemy is MaskedPlayerEnemy || enemy is BundyAIBase", StringComparison.Ordinal)
                   && controller.Contains("RequestRepairServerRpc", StringComparison.Ordinal)
                   // #406: repair now carries the repairer's client id for progression attribution.
                   && controller.Contains("ServerRepair(senderClientId)", StringComparison.Ordinal),
                "A running incinerator must support periodic and Masked/Bundy malfunctions plus server-authoritative repair.");
            Assert(rig.Contains("RepairTrigger.holdInteraction = true", StringComparison.Ordinal)
                   && rig.Contains("RepairTrigger.timeToHold", StringComparison.Ordinal)
                   // #716 E7: [LMB] is vanilla's interact-key token, rewritten per binding.
                   && rig.Contains("Repair incinerator : Hold [LMB]", StringComparison.Ordinal)
                   && balance.Contains("RepairHoldSeconds", StringComparison.Ordinal)
                   && balance.Contains("MalfunctionIntervalMinSeconds", StringComparison.Ordinal),
                "A malfunction must expose a configurable hold-E repair interaction.");
            Assert(controller.Contains("DiscardHeldObject(placeObject: true, NetworkObject", StringComparison.Ordinal)
                   && controller.Contains("held.NetworkObjectId != itemNetworkObjectId", StringComparison.Ordinal)
                   && adapter.Contains("PlaceScrapInteraction", StringComparison.Ordinal),
                "Held scrap placement must follow the vanilla place-on-surface discard path and preserve item identity.");
            Assert(balance.Contains("RequiredMoonScrapPercent", StringComparison.Ordinal)
                   && balance.Contains("\"FixtureDepthMeters\", 1.75f", StringComparison.Ordinal)
                   && balance.Contains("10f", StringComparison.Ordinal)
                   && balance.Contains("15f", StringComparison.Ordinal)
                   && balance.Contains("20f", StringComparison.Ordinal)
                   && balance.Contains("30f", StringComparison.Ordinal)
                   && contract.Contains("totalScrapValueInLevel", StringComparison.Ordinal),
                "Risk targets must be 10/15/20/30 percent of generated moon scrap value.");
            Assert(Math.Abs(WasteDisposalIncineratorRules.CalculateBurnDurationSeconds(1) - 0.6f) < 0.0001f
                   && Math.Abs(WasteDisposalIncineratorRules.CalculateBurnDurationSeconds(100) - 60f) < 0.0001f
                   && Math.Abs(WasteDisposalIncineratorRules.CalculateBurnDurationSeconds(-5)) < 0.0001f,
                "Burn duration must be exactly committed scrap value multiplied by 0.6 seconds.");
            Assert(!balance.Contains("BaseBurnDurationSeconds", StringComparison.Ordinal)
                   && !balance.Contains("BurnSecondsPerScrapValue", StringComparison.Ordinal)
                   && !balance.Contains("MaxBurnDurationSeconds", StringComparison.Ordinal)
                   && controller.Contains("WasteDisposalIncineratorRules.CalculateBurnDurationSeconds(value)", StringComparison.Ordinal),
                "The retired configurable burn curve must not override the exact value-by-0.6 rule.");
            Assert(WasteDisposalIncineratorRules.CalculateQuotaCredit(500, 173) == 173
                   && WasteDisposalIncineratorRules.CalculateQuotaCredit(100, 173) == 99
                   && WasteDisposalIncineratorRules.CalculateQuotaCredit(200, 306) == 199
                   && WasteDisposalIncineratorRules.CalculateQuotaCredit(1, 50) == 0
                   && WasteDisposalIncineratorRules.CalculateQuotaCredit(500, -1) == 0,
                "Successful burn quota credit must equal burned scrap value while leaving the revised quota at $1 or more (#517).");
            Assert(contract.Contains("GetSuccessfulBurnValue", StringComparison.Ordinal)
                   && roundEnd.Contains("type == MoonContractType.WasteDisposal", StringComparison.Ordinal)
                   && roundEnd.Contains("CalculateQuotaCredit(currentQuota, _pending.SuccessfulBurnValue)", StringComparison.Ordinal),
                "Waste Disposal settlement must snapshot successful burned value and bypass the generic percent reward.");
            Assert(screen.Contains("RenderWidth = 512", StringComparison.Ordinal)
                   && screen.Contains("RenderHeight = 347", StringComparison.Ordinal),
                "The display render target must match the authored 1.474:1 screen.");
            Assert(audio.Contains("PlayScheduled", StringComparison.Ordinal)
                   && audio.Contains("BurnLoopStartAfterSeconds = 0.60d", StringComparison.Ordinal),
                "Burn loop playback must be DSP-scheduled immediately after burn_start's peak.");
            Assert(effects.Contains("FindLandmineParticle", StringComparison.Ordinal)
                   && effects.Contains("FindVanillaThrusterParticle", StringComparison.Ordinal)
                   && effects.Contains("particle.gameObject.SetActive(false)", StringComparison.Ordinal)
                   && !effects.Contains("SpawnExplosion", StringComparison.Ordinal),
                "Fire feedback must clone vanilla visuals without invoking damaging explosions.");
            Assert(effects.Contains("FacilitySmokeEffectBuilder.CreateParticleMaterial", StringComparison.Ordinal)
                   && effects.Contains("ParticleSystemRenderer[] renderers", StringComparison.Ordinal)
                   && effects.Contains("trailMaterial = safeMaterial", StringComparison.Ordinal)
                   && effects.Contains("ShadowCastingMode.Off", StringComparison.Ordinal)
                   && !effects.Contains("renderer.sharedMaterial = sourceRenderer.sharedMaterial", StringComparison.Ordinal),
                "Every incinerator particle renderer must use an HDRP-safe transparent material.");

            Assert(contract.Contains("RequestLargeBackWallPlacement", StringComparison.Ordinal),
                "Waste Disposal must use the budgeted shared large-fixture placement API.");
            // #565: an unplaceable interior used to re-run the whole-dungeon scan for the rest
            // of the round, one warning per pass.
            Assert(contract.Contains("MaxPlacementAttempts = 3", StringComparison.Ordinal)
                   && contract.Contains("|| _placementAbandoned ||", StringComparison.Ordinal),
                "Incinerator placement failures must reach a terminal abandoned state, not retry forever.");
            Assert(contract.Contains("NotePlacementFailure($\"placement failed: {source}\")", StringComparison.Ordinal)
                   && contract.Contains("NotePlacementFailure(\"networked incinerator spawn failed\")", StringComparison.Ordinal)
                   && contract.Contains("_placementFailureCount >= MaxPlacementAttempts", StringComparison.Ordinal)
                   && contract.Contains("Incinerator placement abandoned for this round after", StringComparison.Ordinal),
                "Both incinerator failure paths must share the bounded-retry counter and its single terminal summary.");
            Assert(contract.Contains("_placementFailureCount = 0;", StringComparison.Ordinal)
                   && contract.Contains("_placementAbandoned = false;", StringComparison.Ordinal)
                   && contract.Contains("_placementRequestRefusalCount = 0;", StringComparison.Ordinal),
                "The bounded-retry state must reset with the rest of the run state.");
            // #565: the refusal branch used to push the retry timer out with no counter and no
            // log, so an unsatisfiable precondition retried silently for the whole round.
            Assert(contract.Contains("NotePlacementRequestRefused();", StringComparison.Ordinal)
                   && contract.Contains("MaxPlacementRequestRefusals = 24", StringComparison.Ordinal)
                   && contract.Contains("_placementRequestRefusalCount >= MaxPlacementRequestRefusals", StringComparison.Ordinal),
                "A placement request the API refuses to start must be bounded and logged, not silent and infinite.");
            Assert(state.Contains("WasteDisposalContract.UpdateRuntime();", StringComparison.Ordinal)
                   && state.Contains("WasteDisposalContract.GetObjectives();", StringComparison.Ordinal)
                   && state.Contains("WasteDisposalContract.ResetRunState();", StringComparison.Ordinal),
                "Waste Disposal must participate in runtime, objective, and reset routing.");
            Assert(config.Contains("WasteDisposal=1", StringComparison.Ordinal)
                   && config.Contains("case \"incinerator\"", StringComparison.Ordinal),
                "Waste Disposal must be selectable and accept its terminal/config alias.");

            Console.WriteLine("Waste Disposal regression tests passed.");
            return 0;
        }

        private static string Read(string directory, string file)
        {
            string path = Path.Combine(directory, file);
            Assert(File.Exists(path), "Missing Waste Disposal source file: " + file);
            return File.ReadAllText(path);
        }

        private static string FindRepositoryRoot()
        {
            DirectoryInfo current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current != null)
            {
                // In a git worktree .git is a file, not a directory. Requiring a
                // directory walks straight past the worktree into the main
                // checkout and asserts against whatever that tree happens to
                // have checked out.
                string gitPath = Path.Combine(current.FullName, ".git");
                if ((Directory.Exists(gitPath) || File.Exists(gitPath))
                    && Directory.Exists(Path.Combine(current.FullName, "src", "Y4NGZCompany")))
                    return current.FullName;
                current = current.Parent;
            }
            throw new InvalidOperationException("Repository root not found.");
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
