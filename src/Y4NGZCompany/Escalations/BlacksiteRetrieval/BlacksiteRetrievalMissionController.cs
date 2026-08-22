using Unity.Netcode;
using UnityEngine;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts.ShadowRaid;
using Y4NGZCompany.Contracts._Shared;
namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal sealed class BlacksiteRetrievalMissionController : NetworkBehaviour
    {
        private const float RefreshInterval = 0.25f;
        // #314 D12/D13: a juggled drive used to flip the derived mission state at the 4 Hz refresh
        // rate, and one dropped carrier tick un-latched a running extraction.
        private const float DriveStateFlipBackHoldSeconds = 1.5f;
        private const float ExtractionDriveLossGraceSeconds = 2f;
        private readonly NetworkVariable<int> _contract = new NetworkVariable<int>((int)MoonContractType.None);
        private readonly NetworkVariable<int> _missionState = new NetworkVariable<int>((int)BlacksiteRetrievalMissionState.Scheduled);
        private readonly NetworkVariable<int> _driveState = new NetworkVariable<int>((int)BlacksiteHardDriveState.Missing);
        private readonly NetworkVariable<int> _outcome = new NetworkVariable<int>((int)BlacksiteRetrievalOutcome.Pending);
        private readonly NetworkVariable<ulong> _expectedTargetId = new NetworkVariable<ulong>(0UL);
        private readonly NetworkVariable<ulong> _secondaryTargetId = new NetworkVariable<ulong>(0UL);
        private readonly NetworkVariable<ulong> _driveId = new NetworkVariable<ulong>(0UL);
        private readonly NetworkVariable<ulong> _carrierId = new NetworkVariable<ulong>(0UL);
        private readonly NetworkVariable<Vector3> _targetPosition = new NetworkVariable<Vector3>(Vector3.zero);
        private readonly NetworkVariable<float> _targetYaw = new NetworkVariable<float>(0f);
        // The helicopter controller shares this GameObject but is a plain MonoBehaviour, so its
        // server-only flight state reaches remote peers through this replicated rotor target.
        private readonly NetworkVariable<float> _rotorSpeedTarget = new NetworkVariable<float>(1f);
        private float _nextRefreshAt;
        private BlacksiteSquadDirector _squadDirector;
        private BlacksiteRetrievalMissionState _stateBeforeCurrent = BlacksiteRetrievalMissionState.Scheduled;
        private float _missionStateEnteredAt;
        private float _extractionDriveLostSince;

        internal MoonContractType Contract => (MoonContractType)_contract.Value;
        internal BlacksiteRetrievalMissionState MissionState => (BlacksiteRetrievalMissionState)_missionState.Value;
        internal BlacksiteHardDriveState DriveState => (BlacksiteHardDriveState)_driveState.Value;
        internal BlacksiteRetrievalOutcome Outcome => (BlacksiteRetrievalOutcome)_outcome.Value;
        internal ulong MissionNetworkId => NetworkObject != null && NetworkObject.IsSpawned ? NetworkObject.NetworkObjectId : 0UL;
        internal ulong ExpectedTargetNetworkId => _expectedTargetId.Value;
        internal ulong SecondaryTargetNetworkId => _secondaryTargetId.Value;
        internal ulong DriveNetworkId => _driveId.Value;
        internal ulong CarrierNetworkId => _carrierId.Value;
        internal Vector3 TargetPosition => _targetPosition.Value;
        internal Quaternion TargetRotation => Quaternion.Euler(0f, _targetYaw.Value, 0f);
        internal float RotorSpeedTarget => _rotorSpeedTarget.Value;
        internal bool HasTarget => _expectedTargetId.Value != 0UL || _secondaryTargetId.Value != 0UL;
        internal bool IsInitialized => BlacksiteRetrievalRules.IsContractEligible(Contract);
        internal bool IsTerminal => Outcome != BlacksiteRetrievalOutcome.Pending;
        internal BlacksiteSquadDirector SquadDirector => IsServer
            ? _squadDirector ?? (_squadDirector = new BlacksiteSquadDirector(this))
            : null;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            BlacksiteHardDriveObjectiveService.RegisterMission(this);
        }

        public override void OnNetworkDespawn()
        {
            if (BlacksiteDiagnostics.Enabled)
            {
                BlacksiteDiagnostics.Log(
                    "Mission",
                    $"despawn mission={MissionNetworkId}, state={MissionState}, drive={DriveState}, outcome={Outcome}.");
            }
            _squadDirector?.Reset();
            _squadDirector = null;
            BlacksiteHardDriveObjectiveService.UnregisterMission(this);
            base.OnNetworkDespawn();
        }

        private void Update()
        {
            if (!IsServer || !IsSpawned || Time.time < _nextRefreshAt)
                return;
            _nextRefreshAt = Time.time + RefreshInterval;
            BlacksiteHardDriveObjectiveService.UpdateMissionServer(this);
            SquadDirector?.UpdateServer();
        }

        internal bool InitializeServer(MoonContractType contract)
        {
            if (!IsServer || !BlacksiteRetrievalRules.IsContractEligible(contract))
                return false;

            BlacksiteDiagnostics.Reset();
            _contract.Value = (int)contract;
            _missionState.Value = (int)BlacksiteRetrievalMissionState.Inbound;
            _driveState.Value = (int)BlacksiteHardDriveState.Missing;
            _outcome.Value = (int)BlacksiteRetrievalOutcome.Pending;
            _expectedTargetId.Value = 0UL;
            _secondaryTargetId.Value = 0UL;
            _driveId.Value = 0UL;
            _carrierId.Value = 0UL;
            _targetPosition.Value = Vector3.zero;
            _targetYaw.Value = 0f;
            _rotorSpeedTarget.Value = 1f;
            _squadDirector = new BlacksiteSquadDirector(this);
            _nextRefreshAt = Time.time;
            BlacksiteHardDriveObjectiveService.InitializeMissionServer(this);
            if (BlacksiteDiagnostics.Enabled)
            {
                BlacksiteDiagnostics.Log(
                    "Mission",
                    $"initialized mission={MissionNetworkId}, contract={contract}, state={MissionState}, drive={DriveState}.");
            }
            return true;
        }

        internal void SetRotorSpeedTargetServer(float rotorSpeed01)
        {
            if (!IsServer || !IsSpawned)
                return;

            // Mid-ramp values are quantized to keep the traffic down; the endpoints always land
            // exactly so a stopped rotor never idles at a fractional speed.
            float clamped = Mathf.Clamp01(rotorSpeed01);
            bool endpoint = clamped <= 0f || clamped >= 1f;
            float delta = Mathf.Abs(_rotorSpeedTarget.Value - clamped);
            if (delta <= 0f || (!endpoint && delta < 0.01f))
                return;
            _rotorSpeedTarget.Value = clamped;
        }

        internal void ConfigureSquadServer(
            Vector3 shipPosition,
            Vector3 outsideMainEntrance,
            Vector3 insideMainEntrance,
            Vector3 insideFireExit,
            Vector3 outsideFireExit,
            int expectedMemberCount)
        {
            if (!IsServer)
                return;
            SquadDirector.ConfigureRouteServer(
                shipPosition,
                outsideMainEntrance,
                insideMainEntrance,
                insideFireExit,
                outsideFireExit,
                expectedMemberCount);
            if (BlacksiteDiagnostics.Enabled)
            {
                BlacksiteDiagnostics.Log(
                    "Route",
                    $"configured squad route members={expectedMemberCount}, ship={shipPosition}, outsideMain={outsideMainEntrance}, insideMain={insideMainEntrance}, insideFire={insideFireExit}, outsideFire={outsideFireExit}.");
            }
        }

        internal void SetTargetServer(BlacksiteRetrievalTargetPose target)
        {
            if (!IsServer)
                return;

            _expectedTargetId.Value = GetNetworkId(target.ExpectedTarget);
            _secondaryTargetId.Value = GetNetworkId(target.SecondaryTarget);
            _targetPosition.Value = target.Position;
            _targetYaw.Value = target.Rotation.eulerAngles.y;
            if (target.Drive != null)
                _driveId.Value = GetNetworkId(target.Drive);
            if (BlacksiteDiagnostics.Enabled)
            {
                BlacksiteDiagnostics.Log(
                    "Mission",
                    $"target expected={_expectedTargetId.Value}, secondary={_secondaryTargetId.Value}, drive={_driveId.Value}, position={_targetPosition.Value}, yaw={_targetYaw.Value:0.0}.");
            }
        }

        internal void SetDriveServer(BreachHardDriveItem drive)
        {
            if (!IsServer)
                return;
            _driveId.Value = drive != null && drive.NetworkObject != null
                ? drive.NetworkObject.NetworkObjectId
                : 0UL;
            if (BlacksiteDiagnostics.Enabled)
                BlacksiteDiagnostics.Log("Drive", $"network object set to {_driveId.Value}.");
        }

        internal void SetDriveStateServer(BlacksiteHardDriveState state, ulong carrierNetworkId)
        {
            if (!IsServer || IsTerminal)
                return;

            BlacksiteHardDriveState previousDriveState = DriveState;
            BlacksiteRetrievalMissionState previousMissionState = MissionState;
            ulong previousCarrier = _carrierId.Value;
            _driveState.Value = (int)state;
            _carrierId.Value = carrierNetworkId;
            if (MissionState == BlacksiteRetrievalMissionState.Scheduled
                || MissionState == BlacksiteRetrievalMissionState.Inbound
                || MissionState == BlacksiteRetrievalMissionState.Deploying)
            {
                return;
            }

            switch (state)
            {
                case BlacksiteHardDriveState.AtExpectedTarget:
                    if (MissionState != BlacksiteRetrievalMissionState.Overriding
                        && MissionState != BlacksiteRetrievalMissionState.Inspecting)
                    {
                        SetMissionStateServer(BlacksiteRetrievalMissionState.ApproachingExpectedDrive);
                    }
                    break;
                case BlacksiteHardDriveState.Loose:
                case BlacksiteHardDriveState.Missing:
                case BlacksiteHardDriveState.PlayerHeld:
                case BlacksiteHardDriveState.InShip:
                    // Extraction is sticky: it only un-latches once the drive has genuinely been
                    // out of the carrier's hands for a beat, not on a single dropped tick.
                    if (previousMissionState == BlacksiteRetrievalMissionState.Extracting)
                    {
                        if (_extractionDriveLostSince <= 0f)
                            _extractionDriveLostSince = Time.time;
                        if (Time.time - _extractionDriveLostSince < ExtractionDriveLossGraceSeconds)
                            break;
                    }

                    SetMissionStateServer(
                        state == BlacksiteHardDriveState.PlayerHeld
                        || state == BlacksiteHardDriveState.InShip
                        || previousMissionState == BlacksiteRetrievalMissionState.Extracting
                        || previousMissionState == BlacksiteRetrievalMissionState.EscortingCarrier
                            ? BlacksiteRetrievalMissionState.RecoveringDrive
                            : BlacksiteRetrievalMissionState.TrackingMissingDrive);
                    break;
                case BlacksiteHardDriveState.SoldierHeld:
                    _extractionDriveLostSince = 0f;
                    if (MissionState != BlacksiteRetrievalMissionState.Extracting)
                        SetMissionStateServer(BlacksiteRetrievalMissionState.EscortingCarrier);
                    break;
                case BlacksiteHardDriveState.Extracted:
                    _extractionDriveLostSince = 0f;
                    ResolveServer(BlacksiteRetrievalOutcome.Recovered);
                    break;
            }

            if (previousDriveState != state || previousCarrier != carrierNetworkId)
            {
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.Blacksite] Drive state {previousDriveState} -> {state}; " +
                    $"carrier={carrierNetworkId}, mission={MissionState}.");
                if (BlacksiteDiagnostics.Enabled)
                {
                    BlacksiteDiagnostics.Log(
                        "Drive",
                        $"state {previousDriveState} -> {state}; object={DriveNetworkId}, carrier={previousCarrier} -> {carrierNetworkId}, mission={previousMissionState} -> {MissionState}.");
                }
            }
        }

        internal void MarkDeployingServer()
        {
            SetMissionStateServer(BlacksiteRetrievalMissionState.Deploying);
        }

        internal void MarkInfiltratingServer()
        {
            SetMissionStateServer(BlacksiteRetrievalMissionState.Infiltrating);
        }

        internal void MarkApproachingExpectedDriveServer()
        {
            if (DriveState == BlacksiteHardDriveState.AtExpectedTarget)
                SetMissionStateServer(BlacksiteRetrievalMissionState.ApproachingExpectedDrive);
        }

        internal void MarkOverridingServer()
        {
            if (DriveState == BlacksiteHardDriveState.AtExpectedTarget)
                SetMissionStateServer(BlacksiteRetrievalMissionState.Overriding);
        }

        internal void MarkInspectingServer()
        {
            if (DriveState == BlacksiteHardDriveState.AtExpectedTarget)
                SetMissionStateServer(BlacksiteRetrievalMissionState.Inspecting);
        }

        internal void MarkExtractingServer()
        {
            if (DriveState == BlacksiteHardDriveState.SoldierHeld)
                SetMissionStateServer(BlacksiteRetrievalMissionState.Extracting);
        }

        internal void ResolveServer(BlacksiteRetrievalOutcome outcome)
        {
            if (!IsServer || outcome == BlacksiteRetrievalOutcome.Pending || IsTerminal)
                return;

            BlacksiteRetrievalMissionState previousState = MissionState;
            BlacksiteRetrievalOutcome previousOutcome = Outcome;
            _outcome.Value = (int)outcome;
            switch (outcome)
            {
                case BlacksiteRetrievalOutcome.Recovered:
                    _missionState.Value = (int)BlacksiteRetrievalMissionState.Recovered;
                    _driveState.Value = (int)BlacksiteHardDriveState.Extracted;
                    break;
                case BlacksiteRetrievalOutcome.Denied:
                    _missionState.Value = (int)BlacksiteRetrievalMissionState.Denied;
                    break;
                default:
                    _missionState.Value = (int)BlacksiteRetrievalMissionState.Aborted;
                    break;
            }
            if (BlacksiteDiagnostics.Enabled)
            {
                BlacksiteDiagnostics.Log(
                    "Mission",
                    $"outcome {previousOutcome} -> {Outcome}; state={previousState} -> {MissionState}, drive={DriveState}, carrier={CarrierNetworkId}.");
            }
        }

        internal MoonContractObjective BuildObjective()
        {
            string label = "Secure the blacksite hard drive";
            int progress = 0;
            MoonContractObjectiveKind kind = MoonContractObjectiveKind.Action;
            if (Outcome == BlacksiteRetrievalOutcome.Recovered)
            {
                label = "RECOVERY TEAM \u00B7 EXTRACTED DRIVE";
                progress = 1;
                kind = MoonContractObjectiveKind.Status;
            }
            else if (Outcome == BlacksiteRetrievalOutcome.Denied)
            {
                label = "RECOVERY TEAM \u00B7 DENIED";
                progress = 1;
                kind = MoonContractObjectiveKind.Status;
            }
            else if (Outcome == BlacksiteRetrievalOutcome.Aborted)
            {
                label = "RECOVERY TEAM \u00B7 ABORTED";
                progress = 1;
                kind = MoonContractObjectiveKind.Status;
            }
            else if (MissionState == BlacksiteRetrievalMissionState.Inbound)
            {
                label = "RECOVERY TEAM \u00B7 INBOUND";
                kind = MoonContractObjectiveKind.Status;
            }
            else if (MissionState == BlacksiteRetrievalMissionState.Deploying)
            {
                label = "RECOVERY TEAM \u00B7 DEPLOYING";
                kind = MoonContractObjectiveKind.Status;
            }
            else if (MissionState == BlacksiteRetrievalMissionState.Infiltrating)
            {
                label = "RECOVERY TEAM \u00B7 CONTESTING";
                kind = MoonContractObjectiveKind.Status;
            }
            else if (MissionState == BlacksiteRetrievalMissionState.Overriding)
            {
                label = "RECOVERY TEAM \u00B7 OVERRIDING";
                kind = MoonContractObjectiveKind.Status;
            }
            else if (MissionState == BlacksiteRetrievalMissionState.Inspecting)
            {
                label = "RECOVERY TEAM \u00B7 INSPECTING";
                kind = MoonContractObjectiveKind.Status;
            }
            else if (MissionState == BlacksiteRetrievalMissionState.Extracting)
                label = "Stop the recovery team extracting the hard drive";
            else if (MissionState == BlacksiteRetrievalMissionState.EscortingCarrier
                || DriveState == BlacksiteHardDriveState.SoldierHeld)
            {
                label = "Recover the hard drive from the hostile carrier";
            }
            else if (DriveState == BlacksiteHardDriveState.PlayerHeld)
                label = "Keep the hard drive away from the recovery team";
            else if (DriveState == BlacksiteHardDriveState.InShip)
            {
                // The ship-leave capture decides payout off objective IsComplete
                // (MoonContractRoundEndState.IsContractComplete), so InShip must report complete or
                // the contract can never resolve as a win no matter how the fight ends.
                label = "Hold the hard drive aboard against the recovery team";
                progress = 1;
            }
            else if (DriveState == BlacksiteHardDriveState.Loose)
                label = "Recover the displaced hard drive";
            else if (DriveState == BlacksiteHardDriveState.Missing)
                label = "Locate the blacksite hard drive";
            else if (MissionState == BlacksiteRetrievalMissionState.ApproachingExpectedDrive)
            {
                label = "RECOVERY TEAM \u00B7 APPROACHING DRIVE";
                kind = MoonContractObjectiveKind.Status;
            }
            else if (MissionState == BlacksiteRetrievalMissionState.TrackingMissingDrive)
            {
                label = "RECOVERY TEAM \u00B7 SEARCHING";
                kind = MoonContractObjectiveKind.Status;
            }
            else if (MissionState == BlacksiteRetrievalMissionState.RecoveringDrive)
                label = "Keep the hard drive away from the recovery team";

            // Default (text) key on purpose: every label above marks a distinct mission
            // state with no per-tick payload, so each transition should read as a semantic
            // change on the HUD (#520).
            return new MoonContractObjective(label, progress, 1, kind: kind);
        }

        private void SetMissionStateServer(BlacksiteRetrievalMissionState state)
        {
            if (!IsServer || IsTerminal || MissionState == state)
                return;

            BlacksiteRetrievalMissionState previous = MissionState;
            // #314 D12 hysteresis: a drive being juggled between hands would otherwise walk the
            // derived state back and forth every refresh. A drive-derived state has to hold for a
            // beat before it may flip straight back to the one it just left. Deployment and
            // terminal transitions are never delayed.
            if (state == _stateBeforeCurrent
                && IsDriveDerivedState(state)
                && IsDriveDerivedState(previous)
                && Time.time - _missionStateEnteredAt < DriveStateFlipBackHoldSeconds)
            {
                return;
            }

            _stateBeforeCurrent = previous;
            _missionStateEnteredAt = Time.time;
            _missionState.Value = (int)state;
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Blacksite] Mission state {previous} -> {state}.");
            if (BlacksiteDiagnostics.Enabled)
            {
                BlacksiteDiagnostics.Log(
                    "Mission",
                    $"state {previous} -> {state}; drive={DriveState}, carrier={CarrierNetworkId}, target={TargetPosition}.");
            }
        }

        private static bool IsDriveDerivedState(BlacksiteRetrievalMissionState state)
        {
            return state == BlacksiteRetrievalMissionState.ApproachingExpectedDrive
                || state == BlacksiteRetrievalMissionState.TrackingMissingDrive
                || state == BlacksiteRetrievalMissionState.RecoveringDrive
                || state == BlacksiteRetrievalMissionState.EscortingCarrier;
        }

        private static ulong GetNetworkId(NetworkObject networkObject)
        {
            return networkObject != null && networkObject.IsSpawned
                ? networkObject.NetworkObjectId
                : 0UL;
        }
    }
}
