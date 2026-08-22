using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using GameNetcodeStuff;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts.ShadowRaid;
using Y4NGZCompany.Contracts._Shared;
namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal sealed class BlacksiteSquadDirector
    {
        private const float DecisionInterval = 0.2f;
        private const float InteractionReservationSeconds = 2f;
        private const float DestinationClaimSeconds = 1.5f;
        private const float SharedDestinationThreshold = 1.1f;
        private const float StimulusShareRadius = 20f;
        private const float DrivePickupDelay = 1.1f;
        private const float EscortRegroupSeconds = 1.5f;
        private const float EscortMaximumRegroupSeconds = 8f;
        private const float BoardingDistance = 7.5f;
        private const float SweepUncertaintyRadiusMultiplier = 2.5f;
        private const float SweepMinimumRadius = 14f;
        private const float SweepMinimumSeparation = 8f;
        private const float SweepPointArrivalDistance = 2.5f;
        private const float SweepPointMaximumAgeSeconds = 25f;
        private const float SweepAnchorReassignmentDistance = 10f;
        private const float SweepNodeSampleRadius = 2.5f;
        private const float SweepNodeResampleIntervalSeconds = 10f;
        private const float ContactHoldSeconds = 8f;
        private const float SweepReassignmentStaggerSeconds = 0.35f;
        private const float ContactMinimumSeconds = 3f;
        private const float EngagedSweepSuppressSeconds = 12f;
        private const float ContactAnchorMoveThreshold = 1.5f;
        private const float ContactBarkCooldownSeconds = 10f;

        private static readonly BlacksiteSoldierTacticalRole[] CarrierRolePreference =
        {
            BlacksiteSoldierTacticalRole.Support,
            BlacksiteSoldierTacticalRole.Pointman,
            BlacksiteSoldierTacticalRole.Rifleman,
            BlacksiteSoldierTacticalRole.Leader,
            BlacksiteSoldierTacticalRole.RearGuard
        };

        private static readonly BlacksiteSoldierTacticalRole[] InteractionRolePreference =
        {
            BlacksiteSoldierTacticalRole.Pointman,
            BlacksiteSoldierTacticalRole.Support,
            BlacksiteSoldierTacticalRole.Leader,
            BlacksiteSoldierTacticalRole.Rifleman,
            BlacksiteSoldierTacticalRole.RearGuard
        };

        private sealed class MemberRecord
        {
            internal BlacksiteSoldierAI Soldier;
            internal BlacksiteSoldierTacticalRole Role;
        }

        private sealed class InteractionReservation
        {
            internal object Target;
            internal BlacksiteInteractionKind Kind;
            internal ulong OwnerToken;
            internal float ExpiresAt;
        }

        private sealed class DestinationClaim
        {
            internal Vector3 Destination;
            internal float ExpiresAt;
        }

        private sealed class SweepAssignment
        {
            internal bool HasPoint;
            internal Vector3 Point;
            internal Vector3 Anchor;
            internal float AssignedAt;
        }

        private readonly BlacksiteRetrievalMissionController _mission;
        private readonly List<MemberRecord> _members = new List<MemberRecord>();
        private readonly Dictionary<int, InteractionReservation> _interactionReservations =
            new Dictionary<int, InteractionReservation>();
        private readonly Dictionary<ulong, DestinationClaim> _destinationClaims =
            new Dictionary<ulong, DestinationClaim>();
        private readonly Dictionary<ulong, SweepAssignment> _sweepAssignments =
            new Dictionary<ulong, SweepAssignment>();
        private readonly HashSet<ulong> _boardedMembers = new HashSet<ulong>();
        private readonly List<ulong> _expiredDestinationScratch = new List<ulong>();
        private readonly List<MemberRecord> _survivorScratch = new List<MemberRecord>();
        private readonly List<int> _interactionKeyScratch = new List<int>();
        // #314 D3: player contacts and monster contacts are tracked apart so a distant monster can
        // never displace an attacking player. Kind-less stimuli (noise, damage direction, blasts)
        // ride the player track because that is what they nearly always turn out to be.
        private readonly BlacksiteThreatMemory _playerMemory = new BlacksiteThreatMemory();
        private readonly BlacksiteThreatMemory _monsterMemory = new BlacksiteThreatMemory();
        private readonly BlacksiteThreatMemory _driveMemory = new BlacksiteThreatMemory();
        private readonly BlacksiteSquadVoiceDirector _voiceDirector;

        private Vector3 _shipPosition;
        private Vector3 _outsideMainEntrance;
        private Vector3 _insideMainEntrance;
        private Vector3 _insideFireExit;
        private Vector3 _outsideFireExit;
        private int _expectedMemberCount = 6;
        private int _orderSequence;
        private BlacksiteSquadOrder _currentOrder;
        private BlacksiteSquadOrder _objectiveOrder;
        private float _nextDecisionAt;
        private float _nextDrivePingAt;
        private Vector3 _drivePing;
        private float _drivePingUncertainty = 12f;
        private int _drivePingSequence;
        private float _inspectionReadyAt;
        private float _carrierAcquiredAt;
        private ulong _reservedCarrierId;
        private bool _extractionOrdered;
        private bool _carrierAboard;
        private bool _deploymentObserved;
        private bool _voiceDriveStateInitialized;
        private BlacksiteHardDriveState _lastVoiceDriveState;
        private float _nextPlayerContactBarkAt = float.NegativeInfinity;
        private float _nextMonsterContactBarkAt = float.NegativeInfinity;
        private int _voiceTransitionSequence;
        private BlacksiteSquadOrderKind _lastLoggedOrder = (BlacksiteSquadOrderKind)byte.MaxValue;
        private BlacksiteFormationKind _lastDiagnosticFormation = (BlacksiteFormationKind)byte.MaxValue;
        private GameObject[] _insideAiNodes = Array.Empty<GameObject>();
        private Vector3[] _sweepNodePoints = Array.Empty<Vector3>();
        private float _sweepNodeResampleAttemptedAt = float.NegativeInfinity;
        private float _nextSweepReassignmentAt = float.NegativeInfinity;
        private int _sweepAssignmentSequence;
        private float _lastExactContactAt = float.NegativeInfinity;
        private float _contactOrderedAt = float.NegativeInfinity;

        internal BlacksiteSquadDirector(BlacksiteRetrievalMissionController mission)
        {
            _mission = mission;
            _voiceDirector = new BlacksiteSquadVoiceDirector(this);
            _currentOrder = new BlacksiteSquadOrder(
                0,
                BlacksiteSquadOrderKind.Deploy,
                BlacksiteFormationKind.LooseWedge,
                Vector3.zero,
                Vector3.forward);
            _objectiveOrder = _currentOrder;
        }

        internal bool ExtractionOrdered => _extractionOrdered;
        internal bool CarrierAboard => _carrierAboard;
        internal bool HasThreatSearchPoint => _playerMemory.HasSearchPoint || _monsterMemory.HasSearchPoint;
        internal BlacksiteSquadOrderKind CurrentOrderKind => _currentOrder.Kind;
        internal Vector3 ShipPosition => _shipPosition;
        internal Vector3 OutsideMainEntrance => _outsideMainEntrance;
        internal Vector3 InsideMainEntrance => _insideMainEntrance;
        internal Vector3 InsideFireExit => _insideFireExit;
        internal Vector3 OutsideFireExit => _outsideFireExit;
        internal bool IsServerVoiceAuthority => _mission != null && _mission.IsServer && _mission.IsInitialized;

        internal void ConfigureRouteServer(
            Vector3 shipPosition,
            Vector3 outsideMainEntrance,
            Vector3 insideMainEntrance,
            Vector3 insideFireExit,
            Vector3 outsideFireExit,
            int expectedMemberCount)
        {
            _shipPosition = shipPosition;
            _outsideMainEntrance = outsideMainEntrance;
            _insideMainEntrance = insideMainEntrance;
            _insideFireExit = insideFireExit;
            _outsideFireExit = outsideFireExit;
            _expectedMemberCount = Mathf.Max(1, expectedMemberCount);
            _drivePing = _mission != null ? _mission.TargetPosition : insideMainEntrance;
            CacheInsideAiNodes();
            _nextDecisionAt = 0f;
        }

        internal BlacksiteSoldierTacticalRole GetRoleForMember(int memberIndex)
        {
            return BlacksiteFormationPlanner.ResolveRole(memberIndex, _expectedMemberCount);
        }

        internal void RegisterMember(BlacksiteSoldierAI soldier)
        {
            if (soldier == null)
                return;
            for (int i = 0; i < _members.Count; i++)
            {
                if (_members[i].Soldier == soldier)
                    return;
            }

            _members.Add(new MemberRecord
            {
                Soldier = soldier,
                Role = soldier.TacticalRole
            });
            _deploymentObserved = true;
            _members.Sort((left, right) => left.Soldier.MemberIndex.CompareTo(right.Soldier.MemberIndex));
            _nextDecisionAt = 0f;
            if (BlacksiteDiagnostics.Enabled)
            {
                BlacksiteDiagnostics.Log(
                    "Squad",
                    $"member registered id={GetToken(soldier)}, index={soldier.MemberIndex}, role={soldier.TacticalRole}, slot={soldier.FormationSlot}, count={_members.Count}/{_expectedMemberCount}.");
            }
        }

        internal void UnregisterMember(BlacksiteSoldierAI soldier)
        {
            if (soldier == null)
                return;
            ulong token = GetToken(soldier);
            _members.RemoveAll(member => member.Soldier == null || member.Soldier == soldier);
            _destinationClaims.Remove(token);
            _sweepAssignments.Remove(token);
            _boardedMembers.Remove(token);
            ReleaseInteractionsOwnedBy(token);
        }

        internal void Reset()
        {
            _members.Clear();
            _interactionReservations.Clear();
            _destinationClaims.Clear();
            _sweepAssignments.Clear();
            _boardedMembers.Clear();
            _playerMemory.Reset();
            _monsterMemory.Reset();
            _driveMemory.Reset();
            _reservedCarrierId = 0UL;
            _extractionOrdered = false;
            _carrierAboard = false;
            _deploymentObserved = false;
            _inspectionReadyAt = 0f;
            _carrierAcquiredAt = 0f;
            _voiceDriveStateInitialized = false;
            _lastVoiceDriveState = default;
            _nextPlayerContactBarkAt = float.NegativeInfinity;
            _nextMonsterContactBarkAt = float.NegativeInfinity;
            _voiceTransitionSequence = 0;
            _voiceDirector.Reset();
            _lastLoggedOrder = (BlacksiteSquadOrderKind)byte.MaxValue;
            _lastDiagnosticFormation = (BlacksiteFormationKind)byte.MaxValue;
            _expiredDestinationScratch.Clear();
            _interactionKeyScratch.Clear();
            _insideAiNodes = Array.Empty<GameObject>();
            _sweepNodePoints = Array.Empty<Vector3>();
            _sweepNodeResampleAttemptedAt = float.NegativeInfinity;
            _nextSweepReassignmentAt = float.NegativeInfinity;
            _survivorScratch.Clear();
            _sweepAssignmentSequence = 0;
            _lastExactContactAt = float.NegativeInfinity;
            _contactOrderedAt = float.NegativeInfinity;
        }

        internal void UpdateServer()
        {
            if (_mission == null || !_mission.IsServer || !_mission.IsInitialized)
                return;

            PruneMembers();
            bool playerWasExact = _playerMemory.HasExactContact;
            BlacksiteThreatKind previousPlayerKind = _playerMemory.Kind;
            bool monsterWasExact = _monsterMemory.HasExactContact;
            BlacksiteThreatKind previousMonsterKind = _monsterMemory.Kind;
            bool driveWasExact = _driveMemory.HasExactContact;
            BlacksiteThreatKind previousDriveKind = _driveMemory.Kind;
            _playerMemory.Tick(Time.time);
            _monsterMemory.Tick(Time.time);
            _driveMemory.Tick(Time.time);
            LogMemoryDegradation("Contact", _playerMemory, previousPlayerKind, playerWasExact);
            LogMemoryDegradation("Contact", _monsterMemory, previousMonsterKind, monsterWasExact);
            LogMemoryDegradation("Drive", _driveMemory, previousDriveKind, driveWasExact);
            CleanupClaims();
            UpdateVoiceDriveState();
            _voiceDirector.UpdateServer();

            if (_mission.Outcome == BlacksiteRetrievalOutcome.Pending
                && _deploymentObserved
                && _mission.MissionState >= BlacksiteRetrievalMissionState.Infiltrating
                && LivingMemberCount() == 0)
            {
                DropAnyOrphanedCarrier("total squad loss");
                _mission.ResolveServer(BlacksiteRetrievalOutcome.Denied);
                ContractsBootstrap.Log?.LogInfo(
                    "[MoonContracts.Blacksite] Squad director resolved Denied after total squad loss; drive remains in play.");
                return;
            }

            BlacksiteHardDriveObjectiveService.TryGetDrive(_mission, out BreachHardDriveItem drive);
            if (_mission.Outcome == BlacksiteRetrievalOutcome.Pending)
            {
                RefreshDriveTracking(drive);
                RefreshDriveRecovery(drive);
                RefreshExtractionState(drive);
            }

            if (Time.time < _nextDecisionAt)
                return;
            _nextDecisionAt = Time.time + DecisionInterval;
            RefreshSquadOrder(drive);
        }

        internal bool TryGetMemberOrder(
            BlacksiteSoldierAI soldier,
            out BlacksiteMemberOrder memberOrder)
        {
            memberOrder = default;
            if (soldier == null || _mission == null)
                return false;

            BlacksiteSquadOrder boundOrder = ResolveAwarenessBoundOrder(soldier);
            bool recoveringDrive = boundOrder.Kind == BlacksiteSquadOrderKind.RecoverDrive;
            bool isOperator = recoveringDrive
                ? GetToken(soldier) == _reservedCarrierId
                : IsPreferredInteractionOperator(
                    soldier,
                    boundOrder.Kind == BlacksiteSquadOrderKind.ApproachObjective
                        || boundOrder.Kind == BlacksiteSquadOrderKind.OverrideObjective
                        || boundOrder.Kind == BlacksiteSquadOrderKind.InspectObjective);
            BlacksiteSquadOrder order = ResolveOrderForMember(soldier, boundOrder, isOperator);
            memberOrder = BlacksiteFormationPlanner.BuildMemberOrder(
                order,
                soldier.TacticalRole,
                soldier.MemberIndex,
                Mathf.Max(_expectedMemberCount, _members.Count),
                soldier.AnimationSeed,
                isOperator);
            return true;
        }

        internal bool CanMemberBoard(BlacksiteSoldierAI soldier)
        {
            if (soldier == null || !_extractionOrdered)
                return false;
            return IsCurrentCarrier(soldier) || _carrierAboard;
        }

        internal bool MemberRequiresInteriorTraversal(BlacksiteSoldierAI soldier)
        {
            return soldier != null && soldier.isOutside && OrderTargetsInterior(_currentOrder);
        }

        internal bool NotifyMemberBoarded(BlacksiteSoldierAI soldier)
        {
            if (soldier == null || !_extractionOrdered || !CanMemberBoard(soldier))
                return false;

            ulong token = GetToken(soldier);
            _boardedMembers.Add(token);
            if (!IsCurrentCarrier(soldier) || _carrierAboard)
                return true;

            if (!BlacksiteHardDriveObjectiveService.TryGetDrive(_mission, out BreachHardDriveItem drive)
                || drive.SoldierCarrierNetworkId != token)
            {
                _boardedMembers.Remove(token);
                CancelExtraction("carrier reached aircraft without the drive");
                return false;
            }

            Transform anchor = GetOrCreateExtractionAnchor();
            if (!drive.MarkExtractedServer(anchor))
            {
                _boardedMembers.Remove(token);
                CancelExtraction("drive could not be secured aboard");
                return false;
            }

            _carrierAboard = true;
            _mission.ResolveServer(BlacksiteRetrievalOutcome.Recovered);
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Blacksite] Carrier {soldier.MemberIndex} and drive confirmed aboard; mission recovered.");
            return true;
        }

        internal bool AllLivingMembersBoarded()
        {
            for (int i = 0; i < _members.Count; i++)
            {
                BlacksiteSoldierAI soldier = _members[i].Soldier;
                if (soldier == null || soldier.isEnemyDead)
                    continue;
                if (!_boardedMembers.Contains(GetToken(soldier)) && !soldier.HasBoardedHelicopter)
                    return false;
            }
            return _carrierAboard;
        }

        internal void ReportVisualContact(
            BlacksiteSoldierAI reporter,
            PlayerControllerB player)
        {
            if (!CanReport(reporter) || player == null || !reporter.CanSeePlayerForSquad(player))
                return;
            bool freshContact = !_playerMemory.HasSearchPoint;
            int priority = IsPlayerCarryingMissionDrive(player) ? 110 : 60;
            _playerMemory.ReportVisual(
                player,
                BlacksiteThreatKind.Player,
                player.transform.position,
                priority);
            PropagateExactAwareness(
                reporter,
                BlacksiteThreatKind.Player,
                player.transform.position);
            if (_playerMemory.HasExactContact && Time.time >= _nextPlayerContactBarkAt)
            {
                _nextPlayerContactBarkAt = Time.time + ContactBarkCooldownSeconds;
                if (BlacksiteDiagnostics.Enabled)
                {
                    BlacksiteDiagnostics.Log(
                        "Contact",
                        $"exact player visual from member={reporter.MemberIndex}, targetClient={player.actualClientId}, point={player.transform.position}, confidence={_playerMemory.Confidence:0.00}.");
                }
                RequestVoice(
                    BlacksiteVoiceEvent.PlayerContact,
                    reporter,
                    critical: true,
                    transition: true,
                    transitionToken: NextVoiceTransitionToken(),
                    volume: 0.82f);
                PropagateAlert(reporter, BlacksiteSoldierAwareness.VoiceAlertRadius);
            }
            RequestDecisionOnFreshContact(freshContact);
        }

        internal void ReportVisualContact(
            BlacksiteSoldierAI reporter,
            EnemyAI enemy)
        {
            if (!CanReport(reporter) || enemy == null || !reporter.CanSeeEnemyForSquad(enemy))
                return;
            bool freshContact = !_monsterMemory.HasSearchPoint;
            int priority = Vector3.Distance(reporter.transform.position, enemy.transform.position)
                <= BlacksiteSoldierAwareness.MonsterPriorityRange ? 95 : 70;
            _monsterMemory.ReportVisual(
                enemy,
                BlacksiteThreatKind.Monster,
                enemy.transform.position,
                priority);
            PropagateExactAwareness(
                reporter,
                BlacksiteThreatKind.Monster,
                enemy.transform.position);
            if (_monsterMemory.HasExactContact && Time.time >= _nextMonsterContactBarkAt)
            {
                _nextMonsterContactBarkAt = Time.time + ContactBarkCooldownSeconds;
                if (BlacksiteDiagnostics.Enabled)
                {
                    BlacksiteDiagnostics.Log(
                        "Contact",
                        $"exact monster visual from member={reporter.MemberIndex}, target={enemy.GetType().Name}/{enemy.GetInstanceID()}, point={enemy.transform.position}, confidence={_monsterMemory.Confidence:0.00}.");
                }
                RequestVoice(
                    BlacksiteVoiceEvent.MonsterContact,
                    reporter,
                    critical: true,
                    transition: true,
                    transitionToken: NextVoiceTransitionToken(),
                    volume: 0.82f);
                PropagateAlert(reporter, BlacksiteSoldierAwareness.VoiceAlertRadius);
            }
            RequestDecisionOnFreshContact(freshContact);
        }

        // A soldier opening up is the loudest thing in the facility: everyone close enough to hear
        // it turns toward the shooter, but only the members who can actually read the engagement
        // learn what is being shot at.
        internal void ReportGunfireServer(BlacksiteSoldierAI shooter)
        {
            if (!CanReport(shooter))
                return;
            PropagateAlert(shooter, BlacksiteSoldierAwareness.GunfireAlertRadius);
        }

        private void PropagateExactAwareness(
            BlacksiteSoldierAI reporter,
            BlacksiteThreatKind kind,
            Vector3 position)
        {
            reporter.Awareness?.ReportExact(kind, position);
            for (int i = 0; i < _members.Count; i++)
            {
                BlacksiteSoldierAI teammate = _members[i].Soldier;
                if (teammate == null
                    || teammate == reporter
                    || teammate.isEnemyDead
                    || Vector3.Distance(teammate.transform.position, reporter.transform.position)
                        > BlacksiteSoldierAwareness.ShareRadius)
                {
                    continue;
                }
                teammate.Awareness?.ReportExact(kind, position);
            }
        }

        private void PropagateAlert(BlacksiteSoldierAI source, float radius)
        {
            if (source == null)
                return;
            Vector3 sourcePosition = source.transform.position;
            for (int i = 0; i < _members.Count; i++)
            {
                BlacksiteSoldierAI teammate = _members[i].Soldier;
                if (teammate == null
                    || teammate == source
                    || teammate.isEnemyDead
                    || teammate.Awareness == null
                    // Only a soldier with his own exact contact is past being alerted. Skipping
                    // everyone who is merely IsAware would starve a live alert track of refreshes
                    // and let it expire mid-firefight while the shooting is still going on.
                    || teammate.Awareness.HasExactContact
                    || Vector3.Distance(teammate.transform.position, sourcePosition) > radius)
                {
                    continue;
                }
                teammate.Awareness.ReportAlert(sourcePosition);
            }
        }

        // #314 decision hygiene: the first report of a fresh contact still gets an immediate
        // refresh, but a contact that is merely being re-reported every tick no longer defeats
        // DecisionInterval for the whole firefight.
        private void RequestDecisionOnFreshContact(bool freshContact)
        {
            if (freshContact)
                _nextDecisionAt = 0f;
        }

        internal void RequestVoice(
            BlacksiteVoiceEvent voiceEvent,
            BlacksiteSoldierAI preferredSpeaker = null,
            bool critical = false,
            bool transition = false,
            int transitionToken = 0,
            float volume = 0.76f,
            bool ambient = false,
            bool immediate = false)
        {
            _voiceDirector.Request(
                voiceEvent,
                preferredSpeaker,
                critical,
                transition,
                transitionToken,
                volume,
                ambient,
                immediate);
        }

        internal void ReportInitialEntry(BlacksiteSoldierAI reporter)
        {
            RequestVoice(
                BlacksiteVoiceEvent.InitialEntry,
                reporter,
                transition: true,
                transitionToken: 1,
                volume: 0.78f);
        }

        internal void ReportCasualty(BlacksiteSoldierAI casualty)
        {
            int memberToken = casualty != null ? casualty.MemberIndex + 1 : NextVoiceTransitionToken();
            RequestVoice(
                BlacksiteVoiceEvent.CasualtyEscalation,
                preferredSpeaker: null,
                critical: true,
                transition: true,
                transitionToken: memberToken,
                volume: 0.84f);
            ReassignRolesOverSurvivors();
        }

        internal void ReportKillClear(BlacksiteSoldierAI reporter)
        {
            RequestVoice(
                BlacksiteVoiceEvent.KillClear,
                reporter,
                transition: true,
                transitionToken: NextVoiceTransitionToken(),
                volume: 0.72f);
        }

        internal bool HasLivingMemberWithRole(BlacksiteSoldierTacticalRole role)
        {
            for (int i = 0; i < _members.Count; i++)
            {
                MemberRecord member = _members[i];
                if (member.Role == role && member.Soldier != null && !member.Soldier.isEnemyDead)
                    return true;
            }
            return false;
        }

        // #314 suggestion 6: the same role order applied to whoever is left -- first Leader, second
        // Pointman, last RearGuard, second-to-last Support -- so a dead Leader is replaced rather
        // than simply missing. Member index order is preserved because _members stays sorted.
        private void ReassignRolesOverSurvivors()
        {
            _survivorScratch.Clear();
            for (int i = 0; i < _members.Count; i++)
            {
                MemberRecord member = _members[i];
                if (member.Soldier != null && !member.Soldier.isEnemyDead && !member.Soldier.ReplicatedDead)
                    _survivorScratch.Add(member);
            }

            if (_survivorScratch.Count == 0)
                return;

            for (int i = 0; i < _survivorScratch.Count; i++)
            {
                MemberRecord member = _survivorScratch[i];
                BlacksiteSoldierTacticalRole role = BlacksiteFormationPlanner.ResolveRole(
                    i,
                    _survivorScratch.Count);
                if (member.Role == role)
                    continue;
                // The record only follows a role the soldier actually took; a refused reassignment
                // would otherwise leave the director planning around a role that never applied.
                if (member.Soldier.ApplyReassignedTacticalRoleServer(role))
                    member.Role = role;
            }
        }

        internal void CollectEligibleVoiceSpeakers(List<BlacksiteSoldierAI> destination)
        {
            if (destination == null)
                return;
            for (int i = 0; i < _members.Count; i++)
            {
                BlacksiteSoldierAI soldier = _members[i].Soldier;
                if (soldier != null && soldier.IsEligibleForSquadVoice)
                    destination.Add(soldier);
            }
        }

        internal void ReportDriveVisual(
            BlacksiteSoldierAI reporter,
            BreachHardDriveItem drive)
        {
            if (!CanReport(reporter) || drive == null || !reporter.CanSeeDriveForSquad(drive))
                return;
            bool freshContact = !_driveMemory.HasSearchPoint;
            _driveMemory.ReportVisual(
                drive,
                BlacksiteThreatKind.Drive,
                drive.transform.position,
                120);
            _drivePing = drive.transform.position;
            _drivePingUncertainty = 0f;
            RequestDecisionOnFreshContact(freshContact);
        }

        internal void ReportStimulus(
            BlacksiteSoldierAI source,
            BlacksiteSoldierReactionKind reaction,
            Vector3 position)
        {
            if (!CanReport(source))
                return;

            BlacksiteThreatKind kind;
            float confidence;
            float uncertainty;
            int priority;
            switch (reaction)
            {
                case BlacksiteSoldierReactionKind.Explosion:
                    kind = BlacksiteThreatKind.Explosion;
                    confidence = 0.82f;
                    uncertainty = 2.5f;
                    priority = 90;
                    break;
                case BlacksiteSoldierReactionKind.DirectDamage:
                case BlacksiteSoldierReactionKind.Stun:
                case BlacksiteSoldierReactionKind.EnemyCollision:
                    kind = BlacksiteThreatKind.DamageDirection;
                    confidence = 0.74f;
                    uncertainty = 3.5f;
                    priority = 85;
                    break;
                default:
                    kind = BlacksiteThreatKind.Sound;
                    confidence = reaction == BlacksiteSoldierReactionKind.LoudNoise ? 0.62f : 0.42f;
                    uncertainty = reaction == BlacksiteSoldierReactionKind.LoudNoise ? 4f : 7f;
                    priority = reaction == BlacksiteSoldierReactionKind.LoudNoise ? 55 : 35;
                    break;
            }

            bool freshContact = !_playerMemory.HasSearchPoint;
            _playerMemory.ReportStimulus(kind, position, confidence, uncertainty, priority);
            if (BlacksiteDiagnostics.Enabled)
            {
                BlacksiteDiagnostics.LogRateLimited(
                    $"contact.stimulus.{kind}.{source.MemberIndex}",
                    1.5f,
                    "Contact",
                    $"stimulus sourceMember={source.MemberIndex}, reaction={reaction}, kind={kind}, point={position}, confidence={confidence:0.00}, uncertainty={uncertainty:0.0}m.");
            }
            for (int i = 0; i < _members.Count; i++)
            {
                BlacksiteSoldierAI teammate = _members[i].Soldier;
                if (teammate == null
                    || teammate == source
                    || teammate.isEnemyDead
                    || Vector3.Distance(teammate.transform.position, source.transform.position) > StimulusShareRadius)
                {
                    continue;
                }

                Vector3 approximate = BlacksiteFormationPlanner.BuildUncertainSearchPoint(
                    position,
                    uncertainty,
                    teammate.MemberIndex,
                    teammate.AnimationSeed);
                teammate.ReceiveSquadStimulusFromDirector(reaction, approximate);
                teammate.Awareness?.ReportAlert(approximate);
            }
            RequestDecisionOnFreshContact(freshContact);
        }

        // Radio knowledge is not eyesight: the squad's exact contact is only handed to a member
        // whose own awareness already carries that kind at Exact confidence.
        internal bool TryGetExactCombatContact(
            BlacksiteSoldierAI requester,
            out PlayerControllerB player,
            out EnemyAI enemy)
        {
            player = null;
            enemy = null;
            BlacksiteSoldierAwareness awareness = requester != null ? requester.Awareness : null;
            if (awareness == null || !awareness.HasExactContact)
                return false;

            bool preferMonster = awareness.PrefersMonsterTrack(requester.transform.position);
            if (preferMonster
                && awareness.HasExactMonster
                && _monsterMemory.TryGetExactTarget(out enemy))
            {
                return true;
            }
            if (awareness.HasExactPlayer && _playerMemory.TryGetExactTarget(out player))
                return true;
            return awareness.HasExactMonster && _monsterMemory.TryGetExactTarget(out enemy);
        }

        internal bool TryAcquireInteraction(
            BlacksiteSoldierAI soldier,
            BlacksiteInteractionTask task,
            ulong ownerToken,
            out Vector3 queuePosition)
        {
            queuePosition = task != null ? task.ApproachPosition : soldier.transform.position;
            if (soldier == null || task == null || task.Target == null)
                return false;

            CleanupClaims();
            bool objective = task.Kind == BlacksiteInteractionKind.ContainerOverride
                || task.Kind == BlacksiteInteractionKind.CacheOverride;
            BlacksiteSoldierAI preferred = FindPreferredOperator(objective);
            if (preferred != null
                && preferred != soldier
                && !preferred.IsCombatEngaged
                && Vector3.Distance(preferred.transform.position, task.ApproachPosition) <= 15f)
            {
                queuePosition = BuildInteractionQueuePosition(soldier, task, 1);
                if (BlacksiteDiagnostics.Enabled)
                {
                    BlacksiteDiagnostics.LogRateLimited(
                        $"interaction.preferred.{task.Kind}.{soldier.MemberIndex}",
                        2f,
                        "Interaction",
                        $"reservation deferred kind={task.Kind}, requester={soldier.MemberIndex}, preferred={preferred.MemberIndex}, target={task.Label}.");
                }
                return false;
            }

            int key = GetInteractionKey(task.Kind, task.Target);
            if (_interactionReservations.TryGetValue(key, out InteractionReservation reservation)
                && ReferenceEquals(reservation.Target, task.Target)
                && reservation.ExpiresAt > Time.time
                && reservation.OwnerToken != ownerToken)
            {
                queuePosition = BuildInteractionQueuePosition(soldier, task, 2);
                if (BlacksiteDiagnostics.Enabled)
                {
                    BlacksiteDiagnostics.LogRateLimited(
                        $"interaction.occupied.{task.Kind}.{soldier.MemberIndex}",
                        2f,
                        "Interaction",
                        $"reservation occupied kind={task.Kind}, requester={soldier.MemberIndex}, owner={reservation.OwnerToken}, target={task.Label}.");
                }
                return false;
            }

            bool acquiredNewReservation = !_interactionReservations.TryGetValue(key, out reservation)
                || !ReferenceEquals(reservation.Target, task.Target)
                || reservation.OwnerToken != ownerToken;
            _interactionReservations[key] = new InteractionReservation
            {
                Target = task.Target,
                Kind = task.Kind,
                OwnerToken = ownerToken,
                ExpiresAt = Time.time + InteractionReservationSeconds
            };
            if (acquiredNewReservation && BlacksiteDiagnostics.Enabled)
            {
                BlacksiteDiagnostics.Log(
                    "Interaction",
                    $"reservation acquired kind={task.Kind}, owner={ownerToken}, member={soldier.MemberIndex}, target={task.Label}, expiresIn={InteractionReservationSeconds:0.0}s.");
            }
            return true;
        }

        internal void RenewInteraction(BlacksiteInteractionTask task, ulong ownerToken)
        {
            if (task == null || task.Target == null)
                return;
            int key = GetInteractionKey(task.Kind, task.Target);
            if (_interactionReservations.TryGetValue(key, out InteractionReservation reservation)
                && ReferenceEquals(reservation.Target, task.Target)
                && reservation.OwnerToken == ownerToken)
            {
                reservation.ExpiresAt = Time.time + InteractionReservationSeconds;
            }
        }

        internal void ReleaseInteraction(BlacksiteInteractionTask task, ulong ownerToken)
        {
            if (task == null || task.Target == null)
                return;
            int key = GetInteractionKey(task.Kind, task.Target);
            if (_interactionReservations.TryGetValue(key, out InteractionReservation reservation)
                && ReferenceEquals(reservation.Target, task.Target)
                && reservation.OwnerToken == ownerToken)
            {
                _interactionReservations.Remove(key);
                if (BlacksiteDiagnostics.Enabled)
                {
                    BlacksiteDiagnostics.Log(
                        "Interaction",
                        $"reservation released kind={task.Kind}, owner={ownerToken}, target={task.Label}.");
                }
            }
        }

        internal Vector3 ClaimDestination(
            BlacksiteSoldierAI soldier,
            ulong ownerToken,
            Vector3 destination)
        {
            CleanupClaims();
            int overlaps = 0;
            foreach (KeyValuePair<ulong, DestinationClaim> entry in _destinationClaims)
            {
                if (entry.Key == ownerToken
                    || entry.Value.ExpiresAt <= Time.time
                    || HorizontalDistance(entry.Value.Destination, destination) > SharedDestinationThreshold)
                {
                    continue;
                }
                overlaps++;
            }

            Vector3 adjusted = destination;
            if (overlaps > 0 && soldier != null)
            {
                float sign = ((soldier.MemberIndex + overlaps) & 1) == 0 ? 1f : -1f;
                Vector3 candidate = destination
                    + soldier.transform.right * sign * (0.75f + overlaps * 0.32f)
                    - soldier.transform.forward * (0.3f + overlaps * 0.25f);
                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
                    adjusted = hit.position;
            }

            _destinationClaims[ownerToken] = new DestinationClaim
            {
                Destination = adjusted,
                ExpiresAt = Time.time + DestinationClaimSeconds
            };
            return adjusted;
        }

        internal bool IsPreferredInteractionOperator(BlacksiteSoldierAI soldier, bool objective)
        {
            return soldier != null && FindPreferredOperator(objective) == soldier;
        }

        private void RefreshDriveTracking(BreachHardDriveItem drive)
        {
            if (drive == null
                || _mission.DriveState == BlacksiteHardDriveState.SoldierHeld
                || _mission.DriveState == BlacksiteHardDriveState.Extracted
                || Time.time < _nextDrivePingAt)
            {
                return;
            }

            int seed = unchecked((int)_mission.MissionNetworkId + _drivePingSequence * 7919);
            float interval = Mathf.Lerp(8f, 12f, StableUnit(seed, 17));
            _nextDrivePingAt = Time.time + interval;
            _drivePingSequence++;

            bool exactVisual = _driveMemory.HasExactContact;
            float uncertainty = exactVisual
                ? 1.25f
                : Mathf.Lerp(8f, 15f, StableUnit(seed, 29));
            Vector3 center = drive.transform.position;
            Vector3 candidate = exactVisual
                ? center
                : BlacksiteFormationPlanner.BuildUncertainSearchPoint(
                    center,
                    uncertainty,
                    _drivePingSequence,
                    seed);
            _drivePing = NavMesh.SamplePosition(candidate, out NavMeshHit hit, 5f, NavMesh.AllAreas)
                ? hit.position
                : candidate;
            _drivePingUncertainty = uncertainty;
            if (!exactVisual)
            {
                _driveMemory.ReportStimulus(
                    BlacksiteThreatKind.Drive,
                    _drivePing,
                    0.48f,
                    uncertainty,
                    50);
            }

            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Blacksite] Approximate drive ping {_drivePingSequence}: " +
                $"point={_drivePing}, uncertainty={uncertainty:0.0}m, visual={exactVisual}; no target identity broadcast.");
        }

        private void UpdateVoiceDriveState()
        {
            if (_mission == null)
                return;

            BlacksiteHardDriveState current = _mission.DriveState;
            if (!_voiceDriveStateInitialized)
            {
                _voiceDriveStateInitialized = true;
                _lastVoiceDriveState = current;
                return;
            }
            if (current == _lastVoiceDriveState)
                return;

            _lastVoiceDriveState = current;
            int transitionToken = NextVoiceTransitionToken();
            if (current == BlacksiteHardDriveState.SoldierHeld)
            {
                RequestVoice(
                    BlacksiteVoiceEvent.DriveAcquired,
                    preferredSpeaker: FindMemberByNetworkId(_mission.CarrierNetworkId),
                    critical: true,
                    transition: true,
                    transitionToken: transitionToken,
                    volume: 0.84f);
            }
            else if (current == BlacksiteHardDriveState.Loose
                || current == BlacksiteHardDriveState.PlayerHeld
                || current == BlacksiteHardDriveState.InShip
                || current == BlacksiteHardDriveState.Missing)
            {
                RequestVoice(
                    BlacksiteVoiceEvent.DriveMissing,
                    preferredSpeaker: null,
                    critical: true,
                    transition: true,
                    transitionToken: transitionToken,
                    volume: 0.84f);
            }
        }

        private int NextVoiceTransitionToken()
        {
            unchecked
            {
                _voiceTransitionSequence++;
                if (_voiceTransitionSequence == 0)
                    _voiceTransitionSequence = 1;
                return _voiceTransitionSequence;
            }
        }

        private void RefreshDriveRecovery(BreachHardDriveItem drive)
        {
            if (drive == null || _mission.IsTerminal)
                return;

            if (_mission.DriveState == BlacksiteHardDriveState.SoldierHeld)
            {
                _reservedCarrierId = _mission.CarrierNetworkId;
                return;
            }

            if (_mission.DriveState == BlacksiteHardDriveState.PlayerHeld
                || _mission.DriveState == BlacksiteHardDriveState.InShip
                || _mission.DriveState == BlacksiteHardDriveState.Extracted)
            {
                _reservedCarrierId = 0UL;
                return;
            }

            if (_mission.DriveState == BlacksiteHardDriveState.AtExpectedTarget)
            {
                BlacksiteSoldierAI inspector = FindPreferredOperator(objective: true);
                if (_mission.MissionState != BlacksiteRetrievalMissionState.Inspecting)
                {
                    if (_mission.Contract != MoonContractType.ShadowRaid
                        && inspector != null
                        && HorizontalDistance(inspector.transform.position, drive.transform.position) <= 2.6f
                        && inspector.CanSeeDriveForSquad(drive))
                    {
                        _mission.MarkInspectingServer();
                        _inspectionReadyAt = Time.time + DrivePickupDelay;
                    }
                    return;
                }

                if (_inspectionReadyAt <= 0f)
                    _inspectionReadyAt = Time.time + DrivePickupDelay;
                if (Time.time < _inspectionReadyAt)
                    return;
            }
            else if (!_driveMemory.HasExactContact)
            {
                return;
            }

            BlacksiteSoldierAI carrier = ResolveReservedCarrier();
            if (carrier == null || !carrier.CanSeeDriveForSquad(drive))
                return;
            if (!carrier.TryPickupDriveServer(drive))
                return;

            _reservedCarrierId = GetToken(carrier);
            _carrierAcquiredAt = Time.time;
            _mission.SetDriveStateServer(BlacksiteHardDriveState.SoldierHeld, _reservedCarrierId);
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Blacksite] Drive reserved and physically recovered by {carrier.TacticalRole} member {carrier.MemberIndex}.");
        }

        private void RefreshExtractionState(BreachHardDriveItem drive)
        {
            if (_mission.DriveState != BlacksiteHardDriveState.SoldierHeld || drive == null)
            {
                if (_extractionOrdered)
                    CancelExtraction("carrier or drive lost");
                return;
            }

            BlacksiteSoldierAI carrier = FindMemberByNetworkId(_mission.CarrierNetworkId);
            if (carrier == null || carrier.isEnemyDead || drive.SoldierCarrierNetworkId != _mission.CarrierNetworkId)
            {
                if (carrier != null)
                    carrier.DropCarriedDriveServer("invalid extraction carrier");
                CancelExtraction("carrier invalid");
                _mission.SetDriveStateServer(BlacksiteHardDriveState.Loose, 0UL);
                return;
            }

            if (_carrierAcquiredAt <= 0f)
                _carrierAcquiredAt = Time.time;
            if (_extractionOrdered)
                return;

            float elapsed = Time.time - _carrierAcquiredAt;
            bool regrouped = elapsed >= EscortRegroupSeconds && LivingMembersWithin(carrier.transform.position, 14f);
            if (!regrouped && elapsed < EscortMaximumRegroupSeconds)
                return;

            _extractionOrdered = true;
            _carrierAboard = false;
            _boardedMembers.Clear();
            _mission.MarkExtractingServer();
            for (int i = 0; i < _members.Count; i++)
                _members[i].Soldier?.BeginExtractionToHelicopter(_shipPosition);
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Blacksite] Carrier-centered escort regroup complete; extraction ordered after {elapsed:0.0}s.");
        }

        private void RefreshSquadOrder(BreachHardDriveItem drive)
        {
            float now = Time.time;
            int sequence = ++_orderSequence;
            _objectiveOrder = BuildObjectiveOrder(drive, sequence);

            BlacksiteThreatMemory primary = SelectPrimaryThreatMemory();
            bool hasExactContact = primary != null && primary.HasExactContact;
            if (hasExactContact)
                _lastExactContactAt = now;
            Vector3 threatAnchor = Vector3.zero;
            float threatConfidence = 0f;
            float threatUncertainty = 0f;
            bool hasThreatSearchPoint = primary != null
                && primary.TryGetSearchPoint(
                    out threatAnchor,
                    out threatConfidence,
                    out threatUncertainty);
            bool maintainContact = _currentOrder.Kind == BlacksiteSquadOrderKind.Contact
                && hasThreatSearchPoint
                && (now - _lastExactContactAt < ContactHoldSeconds
                    || now - _contactOrderedAt < ContactMinimumSeconds);

            if ((hasExactContact || maintainContact) && hasThreatSearchPoint)
            {
                Vector3 contactAnchor = _currentOrder.Kind == BlacksiteSquadOrderKind.Contact
                    && Vector3.Distance(threatAnchor, _currentOrder.Anchor)
                        <= ContactAnchorMoveThreshold
                        ? _currentOrder.Anchor
                        : threatAnchor;
                if (_currentOrder.Kind != BlacksiteSquadOrderKind.Contact)
                    _contactOrderedAt = now;
                _currentOrder = new BlacksiteSquadOrder(
                    sequence,
                    BlacksiteSquadOrderKind.Contact,
                    BlacksiteFormationKind.SpreadSecurity,
                    contactAnchor,
                    contactAnchor - GetSquadCenter(),
                    threatConfidence,
                    threatUncertainty,
                    exactContact: true);
            }
            else if (hasThreatSearchPoint)
            {
                _contactOrderedAt = float.NegativeInfinity;
                _currentOrder = new BlacksiteSquadOrder(
                    sequence,
                    BlacksiteSquadOrderKind.SearchLastKnown,
                    now - _lastExactContactAt < EngagedSweepSuppressSeconds
                        ? BlacksiteFormationKind.SpreadSecurity
                        : BlacksiteFormationKind.SearchSectors,
                    threatAnchor,
                    threatAnchor - GetSquadCenter(),
                    threatConfidence,
                    threatUncertainty);
            }
            else
            {
                _contactOrderedAt = float.NegativeInfinity;
                _currentOrder = _objectiveOrder;
            }

            // Unaware members can still be sweeping under the objective order while the squad
            // order is a contact, so assignments only clear when neither order sweeps.
            if (!ShouldUseSweepAssignments(_currentOrder)
                && !ShouldUseSweepAssignments(_objectiveOrder))
            {
                _sweepAssignments.Clear();
            }
            LogOrderRefresh(_currentOrder);
        }

        // The objective order is always built, even mid-firefight: it is what an unaware member
        // stays bound to while the members who can see the contact fight it.
        private BlacksiteSquadOrder BuildObjectiveOrder(BreachHardDriveItem drive, int sequence)
        {
            BlacksiteSquadOrderKind kind;
            BlacksiteFormationKind formation;
            Vector3 anchor;
            Vector3 forward;
            float confidence = 0f;
            float uncertainty = 0f;
            bool exact = false;

            if (_extractionOrdered || _mission.Outcome == BlacksiteRetrievalOutcome.Recovered)
            {
                kind = _carrierAboard ? BlacksiteSquadOrderKind.Board : BlacksiteSquadOrderKind.Extract;
                formation = BlacksiteFormationKind.BoardingColumn;
                anchor = _shipPosition;
                forward = _mission.transform.forward;
            }
            else if (_mission.DriveState == BlacksiteHardDriveState.SoldierHeld)
            {
                kind = BlacksiteSquadOrderKind.EscortCarrier;
                formation = BlacksiteFormationKind.EscortDiamond;
                BlacksiteSoldierAI carrier = FindMemberByNetworkId(_mission.CarrierNetworkId);
                anchor = carrier != null ? carrier.transform.position : _mission.TargetPosition;
                forward = _shipPosition - anchor;
            }
            else if (_mission.MissionState == BlacksiteRetrievalMissionState.TrackingMissingDrive
                || _mission.MissionState == BlacksiteRetrievalMissionState.RecoveringDrive
                || _mission.DriveState == BlacksiteHardDriveState.Loose
                || _mission.DriveState == BlacksiteHardDriveState.PlayerHeld
                || _mission.DriveState == BlacksiteHardDriveState.InShip)
            {
                bool visual = _driveMemory.HasExactContact;
                kind = visual ? BlacksiteSquadOrderKind.RecoverDrive : BlacksiteSquadOrderKind.TrackDrive;
                formation = visual
                    ? BlacksiteFormationKind.InteractionStack
                    : BlacksiteFormationKind.SearchSectors;
                anchor = visual && drive != null ? drive.transform.position : _drivePing;
                forward = anchor - GetSquadCenter();
                confidence = _driveMemory.Confidence;
                uncertainty = visual ? 0f : _drivePingUncertainty;
                exact = visual;
            }
            else if (_mission.MissionState == BlacksiteRetrievalMissionState.Overriding)
            {
                kind = BlacksiteSquadOrderKind.OverrideObjective;
                formation = BlacksiteFormationKind.InteractionStack;
                anchor = _mission.TargetPosition;
                forward = _mission.TargetRotation * Vector3.forward;
            }
            else if (_mission.MissionState == BlacksiteRetrievalMissionState.Inspecting)
            {
                bool readyToCarry = _inspectionReadyAt > 0f && Time.time >= _inspectionReadyAt;
                kind = readyToCarry
                    ? BlacksiteSquadOrderKind.RecoverDrive
                    : BlacksiteSquadOrderKind.InspectObjective;
                formation = BlacksiteFormationKind.InteractionStack;
                anchor = drive != null ? drive.transform.position : _mission.TargetPosition;
                forward = _mission.TargetRotation * Vector3.forward;
            }
            else if (_mission.MissionState == BlacksiteRetrievalMissionState.ApproachingExpectedDrive)
            {
                kind = BlacksiteSquadOrderKind.ApproachObjective;
                formation = BlacksiteFormationKind.InteractionStack;
                anchor = _mission.TargetPosition;
                forward = _mission.TargetRotation * Vector3.forward;
            }
            else
            {
                kind = BlacksiteSquadOrderKind.Infiltrate;
                formation = BlacksiteFormationPlanner.SelectMovementFormation(true, _outsideMainEntrance);
                anchor = _outsideMainEntrance;
                forward = _insideMainEntrance - _outsideMainEntrance;
            }

            return new BlacksiteSquadOrder(
                sequence,
                kind,
                formation,
                anchor,
                forward,
                confidence,
                uncertainty,
                exact);
        }

        private void LogOrderRefresh(BlacksiteSquadOrder order)
        {
            bool orderChanged = _lastLoggedOrder != order.Kind;
            bool formationChanged = _lastDiagnosticFormation != order.Formation;
            if (orderChanged)
            {
                _lastLoggedOrder = order.Kind;
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.Blacksite] Squad order -> {order.Kind}; formation={order.Formation}, " +
                    $"confidence={order.Confidence:0.00}, uncertainty={order.UncertaintyRadius:0.0}m, exact={order.ExactContact}.");
            }
            if ((orderChanged || formationChanged) && BlacksiteDiagnostics.Enabled)
            {
                BlacksiteDiagnostics.Log(
                    "Squad",
                    $"order={order.Kind}, formation={order.Formation}, sequence={order.Sequence}, anchor={order.Anchor}, confidence={order.Confidence:0.00}, uncertainty={order.UncertaintyRadius:0.0}m, exact={order.ExactContact}.");
            }
            _lastDiagnosticFormation = order.Formation;
        }

        // Player track first; a monster only takes the squad's attention when it is close enough
        // to be the immediate problem.
        private BlacksiteThreatMemory SelectPrimaryThreatMemory()
        {
            bool player = _playerMemory.HasSearchPoint;
            bool monster = _monsterMemory.HasSearchPoint;
            if (!monster)
                return player ? _playerMemory : null;
            if (!player)
                return _monsterMemory;
            return IsAnyLivingMemberWithin(
                _monsterMemory.LastKnownPosition,
                BlacksiteSoldierAwareness.MonsterPriorityRange)
                    ? _monsterMemory
                    : _playerMemory;
        }

        private static bool IsCombatOrderKind(BlacksiteSquadOrderKind kind)
        {
            return kind == BlacksiteSquadOrderKind.Contact
                || kind == BlacksiteSquadOrderKind.SearchLastKnown;
        }

        // #314: the director still represents the radio net -- it aggregates every report and emits
        // one squad order -- but a combat order only binds members who personally know about the
        // contact. An Alerted-only member searches the source he actually heard, and an unaware
        // member keeps working the objective until he senses the contact himself. Drive and
        // extraction orders are never gated: mission-critical movement must always bind.
        private BlacksiteSquadOrder ResolveAwarenessBoundOrder(BlacksiteSoldierAI soldier)
        {
            if (!IsCombatOrderKind(_currentOrder.Kind))
                return _currentOrder;

            BlacksiteSoldierAwareness awareness = soldier.Awareness;
            if (awareness == null || !awareness.IsAware)
                return _objectiveOrder;
            if (!awareness.IsAlertedWithoutContact
                || !awareness.TryGetAlertAnchor(out Vector3 alertAnchor))
            {
                return _currentOrder;
            }

            return new BlacksiteSquadOrder(
                _currentOrder.Sequence,
                BlacksiteSquadOrderKind.SearchLastKnown,
                _currentOrder.Formation,
                alertAnchor,
                alertAnchor - GetSquadCenter(),
                Mathf.Min(_currentOrder.Confidence, 0.5f),
                Mathf.Max(_currentOrder.UncertaintyRadius, 6f));
        }

        private BlacksiteSquadOrder ResolveOrderForMember(
            BlacksiteSoldierAI soldier,
            BlacksiteSquadOrder order,
            bool isOperator)
        {
            Vector3 anchor = order.Anchor;
            Vector3 forward = order.Forward;
            BlacksiteFormationKind formation = order.Formation;
            bool hasAssignedSweepPoint = false;
            Vector3 assignedSweepPoint = default;

            if (soldier.isOutside && ShouldUseSweepAssignments(order))
                _sweepAssignments.Remove(GetToken(soldier));

            if (OrderTargetsInterior(order)
                && soldier.isOutside
                && order.Kind != BlacksiteSquadOrderKind.Extract
                && order.Kind != BlacksiteSquadOrderKind.Board)
            {
                anchor = _outsideMainEntrance;
                forward = _insideMainEntrance - _outsideMainEntrance;
                formation = BlacksiteFormationKind.StaggeredColumn;
            }
            else if (TryResolveSweepAssignment(
                soldier,
                order,
                isOperator,
                out assignedSweepPoint))
            {
                hasAssignedSweepPoint = true;
            }

            if ((order.Kind == BlacksiteSquadOrderKind.OverrideObjective
                    || order.Kind == BlacksiteSquadOrderKind.InspectObjective)
                && !isOperator)
            {
                formation = BlacksiteFormationKind.InteractionStack;
            }

            return new BlacksiteSquadOrder(
                order.Sequence,
                order.Kind,
                formation,
                anchor,
                forward,
                order.Confidence,
                order.UncertaintyRadius,
                order.ExactContact,
                hasAssignedSweepPoint,
                assignedSweepPoint);
        }

        private bool TryResolveSweepAssignment(
            BlacksiteSoldierAI soldier,
            BlacksiteSquadOrder order,
            bool isOperator,
            out Vector3 assignedPoint)
        {
            assignedPoint = default;
            if (_mission == null
                || !_mission.IsServer
                || soldier == null
                || soldier.isEnemyDead
                || soldier.isOutside
                || isOperator
                || IsCurrentCarrier(soldier)
                || !ShouldUseSweepAssignments(order))
            {
                if (soldier != null)
                    _sweepAssignments.Remove(GetToken(soldier));
                return false;
            }

            ulong token = GetToken(soldier);
            if (_sweepAssignments.TryGetValue(token, out SweepAssignment assignment))
            {
                bool expired = Time.time - assignment.AssignedAt >= SweepPointMaximumAgeSeconds;
                bool anchorMoved = HorizontalDistance(order.Anchor, assignment.Anchor)
                    > SweepAnchorReassignmentDistance;
                if (!assignment.HasPoint && !expired && !anchorMoved)
                    return false;

                bool reached = assignment.HasPoint
                    && HorizontalDistance(soldier.transform.position, assignment.Point)
                        <= SweepPointArrivalDistance;
                if (assignment.HasPoint && !reached && !expired && !anchorMoved)
                {
                    assignedPoint = assignment.Point;
                    return true;
                }

                // #314 D14: one anchor move must not rescan the whole squad in a single tick. A
                // member whose only reason to move is a drifted anchor keeps his current point
                // until the stagger window opens.
                if (assignment.HasPoint
                    && !reached
                    && !expired
                    && Time.time < _nextSweepReassignmentAt)
                {
                    assignedPoint = assignment.Point;
                    return true;
                }
            }

            return TryAssignSweepPoint(soldier, order, token, assignment, out assignedPoint);
        }

        private bool TryAssignSweepPoint(
            BlacksiteSoldierAI soldier,
            BlacksiteSquadOrder order,
            ulong token,
            SweepAssignment previousAssignment,
            out Vector3 assignedPoint)
        {
            assignedPoint = default;
            CacheInsideAiNodes();
            if (_sweepNodePoints == null || _sweepNodePoints.Length == 0)
            {
                RememberSweepAssignmentFailure(token, order.Anchor);
                return false;
            }

            float searchRadius = Mathf.Max(
                SweepMinimumRadius,
                order.UncertaintyRadius * SweepUncertaintyRadiusMultiplier);
            bool found = false;
            bool bestRepeatsPrevious = true;
            bool bestMeetsSeparation = false;
            float bestMinimumSeparation = float.NegativeInfinity;
            float bestTieBreak = float.NegativeInfinity;
            Vector3 bestPoint = default;
            int startIndex = (int)((uint)(soldier.AnimationSeed + _sweepAssignmentSequence * 397)
                % (uint)_sweepNodePoints.Length);

            for (int offset = 0; offset < _sweepNodePoints.Length; offset++)
            {
                int nodeIndex = (startIndex + offset) % _sweepNodePoints.Length;
                Vector3 candidate = _sweepNodePoints[nodeIndex];
                if (Vector3.Distance(candidate, order.Anchor) > searchRadius
                    || HorizontalDistance(candidate, soldier.transform.position)
                        <= SweepPointArrivalDistance)
                {
                    continue;
                }

                float minimumSeparation = float.PositiveInfinity;
                foreach (KeyValuePair<ulong, SweepAssignment> entry in _sweepAssignments)
                {
                    if (entry.Key == token || !entry.Value.HasPoint)
                        continue;
                    minimumSeparation = Mathf.Min(
                        minimumSeparation,
                        HorizontalDistance(candidate, entry.Value.Point));
                }

                bool repeatsPrevious = previousAssignment != null
                    && previousAssignment.HasPoint
                    && HorizontalDistance(candidate, previousAssignment.Point)
                        <= SweepPointArrivalDistance;
                bool meetsSeparation = minimumSeparation >= SweepMinimumSeparation;
                float separationScore = float.IsPositiveInfinity(minimumSeparation)
                    ? SweepMinimumSeparation
                    : minimumSeparation;
                float tieBreak = StableUnit(
                    soldier.AnimationSeed ^ _sweepAssignmentSequence,
                    nodeIndex + 211);
                bool better = !found
                    || (!bestMeetsSeparation && meetsSeparation)
                    || (bestMeetsSeparation == meetsSeparation
                        && bestRepeatsPrevious
                        && !repeatsPrevious)
                    || (bestMeetsSeparation == meetsSeparation
                        && bestRepeatsPrevious == repeatsPrevious
                        && separationScore > bestMinimumSeparation + 0.01f)
                    || (bestMeetsSeparation == meetsSeparation
                        && bestRepeatsPrevious == repeatsPrevious
                        && Mathf.Abs(separationScore - bestMinimumSeparation) <= 0.01f
                        && tieBreak > bestTieBreak);
                if (!better)
                    continue;

                found = true;
                bestRepeatsPrevious = repeatsPrevious;
                bestMeetsSeparation = meetsSeparation;
                bestMinimumSeparation = separationScore;
                bestTieBreak = tieBreak;
                bestPoint = candidate;
            }

            if (!found)
            {
                RememberSweepAssignmentFailure(token, order.Anchor);
                BlacksiteDiagnostics.LogRateLimited(
                    $"sweep.assignment.unavailable.{soldier.MemberIndex}",
                    5f,
                    "Squad",
                    $"no NavMesh-valid inside AI node within {searchRadius:0.0}m for member={soldier.MemberIndex}, order={order.Kind}, anchor={order.Anchor}.");
                return false;
            }

            _sweepAssignmentSequence++;
            _nextSweepReassignmentAt = Time.time + SweepReassignmentStaggerSeconds;
            _sweepAssignments[token] = new SweepAssignment
            {
                HasPoint = true,
                Point = bestPoint,
                Anchor = order.Anchor,
                AssignedAt = Time.time
            };
            assignedPoint = bestPoint;
            if (BlacksiteDiagnostics.Enabled)
            {
                BlacksiteDiagnostics.Log(
                    "Squad",
                    $"sweep assignment member={soldier.MemberIndex}, order={order.Kind}, point={bestPoint}, radius={searchRadius:0.0}m, separated={bestMeetsSeparation}.");
            }
            return true;
        }

        private void RememberSweepAssignmentFailure(ulong token, Vector3 anchor)
        {
            _sweepAssignments[token] = new SweepAssignment
            {
                HasPoint = false,
                Point = default,
                Anchor = anchor,
                AssignedAt = Time.time
            };
        }

        // #314 D8: the sweep search used to run NavMesh.SamplePosition over every inside AI node,
        // per member, every time the decaying anchor drifted. The sample pass runs once per
        // interior instead and is invalidated only when RoundManager hands out a different node
        // set (new round or interior rebuild).
        private void CacheInsideAiNodes()
        {
            GameObject[] nodes = RoundManager.Instance?.insideAINodes;
            if (nodes != null && nodes.Length > 0 && !ReferenceEquals(nodes, _insideAiNodes))
            {
                _insideAiNodes = nodes;
                _sweepNodePoints = Array.Empty<Vector3>();
                _sweepNodeResampleAttemptedAt = float.NegativeInfinity;
            }

            if (_insideAiNodes == null || _insideAiNodes.Length == 0)
                return;

            // A pass that ran before the navmesh finished carving can bank a badly partial cache
            // and never look again, leaving sweeps working a fraction of the interior. Fewer than
            // half the nodes sampled is treated as provisional and retried, but no more often than
            // SweepNodeResampleIntervalSeconds so this never becomes a per-tick rescan.
            if (_sweepNodePoints != null && _sweepNodePoints.Length > 0)
            {
                if (_sweepNodePoints.Length >= _insideAiNodes.Length / 2
                    || Time.time - _sweepNodeResampleAttemptedAt < SweepNodeResampleIntervalSeconds)
                {
                    return;
                }
            }

            _sweepNodeResampleAttemptedAt = Time.time;

            var sampled = new List<Vector3>(_insideAiNodes.Length);
            for (int i = 0; i < _insideAiNodes.Length; i++)
            {
                GameObject node = _insideAiNodes[i];
                if (node == null
                    || !NavMesh.SamplePosition(
                        node.transform.position,
                        out NavMeshHit hit,
                        SweepNodeSampleRadius,
                        NavMesh.AllAreas))
                {
                    continue;
                }
                sampled.Add(hit.position);
            }

            // A retry that came back worse than what is already banked is discarded: the cache only
            // ever improves, so a transient navmesh gap cannot shrink the sweep set.
            if (_sweepNodePoints != null && sampled.Count <= _sweepNodePoints.Length)
                return;

            _sweepNodePoints = sampled.ToArray();
            if (BlacksiteDiagnostics.Enabled)
            {
                BlacksiteDiagnostics.Log(
                    "Squad",
                    $"sweep node cache built: {_sweepNodePoints.Length} navmesh-valid points from {_insideAiNodes.Length} inside AI nodes.");
            }
        }

        private static bool IsSweepOrder(BlacksiteSquadOrderKind kind)
        {
            return kind == BlacksiteSquadOrderKind.TrackDrive
                || kind == BlacksiteSquadOrderKind.SearchLastKnown;
        }

        private static bool ShouldUseSweepAssignments(BlacksiteSquadOrder order)
        {
            return IsSweepOrder(order.Kind)
                && (order.Kind != BlacksiteSquadOrderKind.SearchLastKnown
                    || order.Formation == BlacksiteFormationKind.SearchSectors);
        }

        private bool OrderTargetsInterior(BlacksiteSquadOrder order)
        {
            switch (order.Kind)
            {
                case BlacksiteSquadOrderKind.Deploy:
                case BlacksiteSquadOrderKind.Infiltrate:
                case BlacksiteSquadOrderKind.ApproachObjective:
                case BlacksiteSquadOrderKind.OverrideObjective:
                case BlacksiteSquadOrderKind.InspectObjective:
                    return _mission.TargetPosition.y < -80f;
                case BlacksiteSquadOrderKind.Extract:
                case BlacksiteSquadOrderKind.Board:
                    return false;
                default:
                    return order.Anchor.y < -80f;
            }
        }

        private BlacksiteSoldierAI ResolveReservedCarrier()
        {
            BlacksiteSoldierAI reserved = FindMemberByNetworkId(_reservedCarrierId);
            if (CanCarry(reserved))
                return reserved;

            for (int p = 0; p < CarrierRolePreference.Length; p++)
            {
                for (int i = 0; i < _members.Count; i++)
                {
                    MemberRecord member = _members[i];
                    if (member.Role != CarrierRolePreference[p] || !CanCarry(member.Soldier))
                        continue;
                    _reservedCarrierId = GetToken(member.Soldier);
                    return member.Soldier;
                }
            }
            _reservedCarrierId = 0UL;
            return null;
        }

        private BlacksiteSoldierAI FindPreferredOperator(bool objective)
        {
            for (int p = 0; p < InteractionRolePreference.Length; p++)
            {
                for (int i = 0; i < _members.Count; i++)
                {
                    MemberRecord member = _members[i];
                    if (member.Role == InteractionRolePreference[p]
                        && member.Soldier != null
                        && !member.Soldier.isEnemyDead
                        && !member.Soldier.ReplicatedStunned)
                    {
                        return member.Soldier;
                    }
                }
            }
            return null;
        }

        private Vector3 BuildInteractionQueuePosition(
            BlacksiteSoldierAI soldier,
            BlacksiteInteractionTask task,
            int queueIndex)
        {
            Vector3 forward = task.AlignPosition - task.ApproachPosition;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.01f)
                forward = soldier.transform.forward;
            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            float sign = ((soldier.MemberIndex + queueIndex) & 1) == 0 ? 1f : -1f;
            Vector3 candidate = task.ApproachPosition
                - forward * (1.5f + queueIndex * 0.85f)
                + right * sign * (1.15f + queueIndex * 0.35f);
            return NavMesh.SamplePosition(candidate, out NavMeshHit hit, 3f, NavMesh.AllAreas)
                ? hit.position
                : candidate;
        }

        private void CancelExtraction(string reason)
        {
            if (!_extractionOrdered)
                return;
            _extractionOrdered = false;
            _carrierAboard = false;
            _boardedMembers.Clear();
            for (int i = 0; i < _members.Count; i++)
                _members[i].Soldier?.CancelExtractionToRecoverDrive();
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Blacksite] Extraction cancelled: {reason}; squad returning to drive recovery.");
        }

        private void DropAnyOrphanedCarrier(string reason)
        {
            for (int i = 0; i < _members.Count; i++)
                _members[i].Soldier?.DropCarriedDriveServer(reason);
        }

        private Transform GetOrCreateExtractionAnchor()
        {
            Transform existing = _mission.transform.Find("BlacksiteExtractedDriveAnchor");
            if (existing != null)
                return existing;
            var anchor = new GameObject("BlacksiteExtractedDriveAnchor").transform;
            anchor.SetParent(_mission.transform, worldPositionStays: false);
            anchor.localPosition = new Vector3(0.65f, 0.8f, -0.4f);
            anchor.localRotation = Quaternion.Euler(0f, 90f, 0f);
            return anchor;
        }

        private bool IsPlayerCarryingMissionDrive(PlayerControllerB player)
        {
            GrabbableObject held = player != null
                ? player.currentlyHeldObjectServer ?? player.currentlyHeldObject
                : null;
            return held?.NetworkObject != null
                && held.NetworkObject.IsSpawned
                && held.NetworkObject.NetworkObjectId == _mission.DriveNetworkId;
        }

        private bool IsCurrentCarrier(BlacksiteSoldierAI soldier)
        {
            return soldier != null
                && _mission.CarrierNetworkId != 0UL
                && GetToken(soldier) == _mission.CarrierNetworkId;
        }

        private bool CanReport(BlacksiteSoldierAI soldier)
        {
            return soldier != null
                && !soldier.isEnemyDead
                && soldier.SquadId == _mission.MissionNetworkId;
        }

        private static bool CanCarry(BlacksiteSoldierAI soldier)
        {
            return soldier != null && !soldier.isEnemyDead && !soldier.ReplicatedStunned;
        }

        private bool LivingMembersWithin(Vector3 point, float distance)
        {
            for (int i = 0; i < _members.Count; i++)
            {
                BlacksiteSoldierAI soldier = _members[i].Soldier;
                if (soldier == null || soldier.isEnemyDead)
                    continue;
                if (Vector3.Distance(soldier.transform.position, point) > distance)
                    return false;
            }
            return true;
        }

        private bool IsAnyLivingMemberWithin(Vector3 point, float distance)
        {
            for (int i = 0; i < _members.Count; i++)
            {
                BlacksiteSoldierAI soldier = _members[i].Soldier;
                if (soldier == null || soldier.isEnemyDead)
                    continue;
                if (Vector3.Distance(soldier.transform.position, point) <= distance)
                    return true;
            }
            return false;
        }

        private int LivingMemberCount()
        {
            int count = 0;
            for (int i = 0; i < _members.Count; i++)
            {
                if (_members[i].Soldier != null && !_members[i].Soldier.isEnemyDead)
                    count++;
            }
            return count;
        }

        private Vector3 GetSquadCenter()
        {
            Vector3 center = Vector3.zero;
            int count = 0;
            for (int i = 0; i < _members.Count; i++)
            {
                BlacksiteSoldierAI soldier = _members[i].Soldier;
                if (soldier == null || soldier.isEnemyDead)
                    continue;
                center += soldier.transform.position;
                count++;
            }
            return count > 0 ? center / count : _shipPosition;
        }

        private BlacksiteSoldierAI FindMemberByNetworkId(ulong networkId)
        {
            if (networkId == 0UL)
                return null;
            for (int i = 0; i < _members.Count; i++)
            {
                BlacksiteSoldierAI soldier = _members[i].Soldier;
                if (soldier != null && GetToken(soldier) == networkId)
                    return soldier;
            }
            return null;
        }

        private void PruneMembers()
        {
            for (int i = _members.Count - 1; i >= 0; i--)
            {
                BlacksiteSoldierAI soldier = _members[i].Soldier;
                if (soldier == null)
                {
                    _members.RemoveAt(i);
                    continue;
                }
                if (soldier.isEnemyDead)
                    _sweepAssignments.Remove(GetToken(soldier));
            }
        }

        private void CleanupClaims()
        {
            _expiredDestinationScratch.Clear();
            foreach (KeyValuePair<ulong, DestinationClaim> entry in _destinationClaims)
            {
                if (entry.Value.ExpiresAt <= Time.time)
                    _expiredDestinationScratch.Add(entry.Key);
            }
            for (int i = 0; i < _expiredDestinationScratch.Count; i++)
                _destinationClaims.Remove(_expiredDestinationScratch[i]);

            _interactionKeyScratch.Clear();
            foreach (KeyValuePair<int, InteractionReservation> entry in _interactionReservations)
            {
                if (entry.Value.ExpiresAt <= Time.time || entry.Value.Target == null)
                    _interactionKeyScratch.Add(entry.Key);
            }
            for (int i = 0; i < _interactionKeyScratch.Count; i++)
                _interactionReservations.Remove(_interactionKeyScratch[i]);
        }

        private void ReleaseInteractionsOwnedBy(ulong token)
        {
            _interactionKeyScratch.Clear();
            foreach (KeyValuePair<int, InteractionReservation> entry in _interactionReservations)
            {
                if (entry.Value.OwnerToken == token)
                    _interactionKeyScratch.Add(entry.Key);
            }
            for (int i = 0; i < _interactionKeyScratch.Count; i++)
                _interactionReservations.Remove(_interactionKeyScratch[i]);
        }

        private static void LogMemoryDegradation(
            string area,
            BlacksiteThreatMemory memory,
            BlacksiteThreatKind previousKind,
            bool wasExact)
        {
            if (!BlacksiteDiagnostics.Enabled || memory == null)
                return;

            if (wasExact && !memory.HasExactContact && memory.Kind != BlacksiteThreatKind.None)
            {
                BlacksiteDiagnostics.Log(
                    area,
                    $"exact {previousKind} contact degraded to last-known point={memory.LastKnownPosition}, confidence={memory.Confidence:0.00}, uncertainty={memory.UncertaintyRadius:0.0}m.");
            }
            else if (previousKind != BlacksiteThreatKind.None
                && memory.Kind == BlacksiteThreatKind.None)
            {
                BlacksiteDiagnostics.Log(
                    area,
                    $"{previousKind} memory cleared after confidence/search expiry.");
            }
        }

        private static int GetInteractionKey(BlacksiteInteractionKind kind, object target)
        {
            unchecked
            {
                return ((int)kind * 397) ^ RuntimeHelpers.GetHashCode(target);
            }
        }

        private static ulong GetToken(BlacksiteSoldierAI soldier)
        {
            NetworkObject networkObject = soldier != null ? soldier.NetworkObject : null;
            return networkObject != null && networkObject.IsSpawned
                ? networkObject.NetworkObjectId
                : (ulong)(uint)(soldier != null ? soldier.GetInstanceID() : 0);
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static float StableUnit(int seed, int salt)
        {
            unchecked
            {
                uint value = (uint)seed ^ ((uint)salt * 0x85EBCA6Bu);
                value ^= value >> 16;
                value *= 0x7FEB352Du;
                value ^= value >> 15;
                value *= 0x846CA68Bu;
                value ^= value >> 16;
                return (value & 0x00FFFFFFu) / 16777215f;
            }
        }
    }
}
