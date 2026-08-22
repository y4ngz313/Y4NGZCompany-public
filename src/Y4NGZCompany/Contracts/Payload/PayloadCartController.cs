using System.Collections.Generic;
using System.Text;
using GameNetcodeStuff;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts._Shared;
namespace Y4NGZCompany.Contracts.Payload
{
    /// <summary>
    /// Runtime component on the Payload cart prefab (see docs/PAYLOAD_CONTRACT_HANDOFF.md §4a/§8).
    /// The server owns spawn / haul / delivery state through NetworkVariables; each client drives
    /// its own third-person attach locally. MVP parents the cart to the pusher (no physics).
    ///
    /// SCAFFOLD STATUS: the state machine and server hooks are wired; the client->server attach
    /// request, the third-person camera + body-anim swap (port of the Diagnostics force-third-person
    /// toggle), the ~60% speed drop, and the magnet curve-lerp are stubbed with TODOs and land in
    /// W3 (delivery) / W4 (push runtime) once the cart prefab exists in lgucontracts.bundle (W1).
    /// </summary>
    public class PayloadCartController : NetworkBehaviour
    {
        internal const ulong NoPlayer = ulong.MaxValue;

        // Marker child transforms authored on PayloadCart.fbx.
        private const string HandleGrabChildName = "HandleGrab";
        private const string MagnetPointChildName = "MagnetPoint";

        private const float MarkerHeight = 0.6f;

        private readonly NetworkVariable<ulong> _attachedClientId = new NetworkVariable<ulong>(
            NoPlayer,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<bool> _outside = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<bool> _delivered = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        // Failure replicates like delivery (#440): FailPayloadServer only ever runs on the host, so
        // without this every client kept PayloadContract.IsFailed == false and rendered the objective
        // list unfailed with the "Secure the cart to the hull" label. Server-write / everyone-read so a
        // late joiner also picks the failure up from the initial value in OnNetworkSpawn.
        private readonly NetworkVariable<bool> _failed = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<int> _cargoValue = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private Transform _handleGrab;
        private Transform _magnetPoint;

        // Push presentation (W4). Parent cart to pusher + third-person camera + reduced speed.
        // The baked body push clip is intentionally not used at runtime; the third-person rig is
        // posed procedurally in LateUpdate so vanilla locomotion keeps driving legs/torso safely.
        private readonly PayloadThirdPersonView _thirdPersonView = new PayloadThirdPersonView();

        // Observer-side mirror of the push pose for a REMOTE pusher (#441). Third-person body pose only —
        // the camera swap, input clamps, steering and speed changes stay on the pushing client.
        private readonly RemotePushPresentation _remotePush = new RemotePushPresentation();
        private PayloadHandleInteractable _handleInteractable;
        private bool _localPushActive;
        private float _savedMovementSpeed;
        private bool _movementSpeedSaved;
        private Animator _pushBodyAnimator;
        private float _savedBodyAnimatorSpeed = 1f;
        private bool _bodyAnimatorSpeedSaved;
        private float _attachTime;
        private PushBodyRig _pushBodyRig;
        private Transform _leftGripAnchor;
        private Transform _rightGripAnchor;
        private Vector3 _lastPushPosition;
        private bool _lastPushPositionValid;
        private float _smoothedHorizontalSpeed;
        private bool _subscribed;
        private float _savedGrabDistance;
        private bool _grabDistanceSaved;
        private bool _releaseKeyDecisionLogged;
        private Vector3 _serverLastHaulPosition;
        private bool _serverLastHaulPositionValid;
        private bool _uphillSlopeLogged;
        private bool _downhillSlopeLogged;
        private bool _runawayActive;
        private Coroutine _runawayCoroutine;
        private readonly PayloadCartGroundSampler.SampleState _groundSampleState = new PayloadCartGroundSampler.SampleState();
        private bool _factoryStateKnown;
        private bool _lastPusherInsideFactory;
        private float _lastPushInstantSpeed;
        private float _pushLeanImpulse;
        private float _pushLeanImpulseVelocity;
        private bool _pushLeanImpulseLogged;
        private readonly Dictionary<ulong, float> _serverPilotSeconds = new Dictionary<ulong, float>();
        private bool _killZoneFailed;
        private bool _killFallYResolved;
        private float _killFallY;
        private static bool s_payloadControlsTipShown;

        private const float GripHalfWidth = 0.25f;
        private const float PushLeanDegrees = 8f;
        private const float PushAnimatorStillSpeed = 0.05f;
        private const float PushAnimatorVelocitySmooth = 12f;
        private const float UphillFullSlowdownAngle = 35f;
        private const float RunawaySlopeAngle = 28f;
        private const float RunawayStopSlopeAngle = 12f;
        private const float RunawayAcceleration = 4.5f;
        private const float RunawayMaxSpeed = 7f;
        private const float RunawayMaxSeconds = 8f;
        private const float RunawayObstacleProbeHeight = 0.45f;
        private const float PushLeanImpulseDeltaThreshold = 1.15f;
        private const float PushLeanStartImpulseDegrees = 4.5f;
        private const float PushLeanStopImpulseDegrees = -6f;
        private const float PushLeanImpulseSmoothTime = 0.22f;
        private const float KillZoneOverlapPadding = 0.25f;
        private const float KillFallBelowLowestKnownY = 18f;

        // Server-driven follow pose while attached. TUNE in-game (rigid, no physics MVP).
        // v1 parented the cart to the pusher at a local offset, which dropped it through the floor
        // (Y = -1.3 was below the feet-origin transform); the server now places it in front instead.
        private const float FollowDistance = 1.4f;  // metres ahead of the pusher
        private const float FollowHeight = 0.1f;     // metres above the pusher transform (feet) origin
        private const float FollowYawOffset = 180f;  // handle faces the pusher

        // Visual upscale applied per-client at spawn (cart read a touch small/short in-game).
        // Uniform to keep the wheels round; ~0.85 m wide at 1.15x stays door-safe (base 0.74). TUNE.
        private const float VisualScale = 1.15f;

        // Magnet delivery (W3). Reuses the ship's GiantCylinderMagnet as the delivery zone.
        // The ship magnet must be live via StartOfRound.magnetOn; proximity alone only arms the gate.
        private const float MagnetTriggerRadius = 4.0f;
        private const float MagnetSnapSeconds = 0.45f;
        private const float MagnetArcHeight = 0.75f;
        private const float MagnetContactClearance = 0.04f;
        private bool _deliveryStarted;
        private bool _caskUnsealed;
        private Transform _shipMagnet;
        private bool _shipMagnetSearched;
        private bool _magnetGateTipShown;
        private bool _magnetWaitingInRange;
        private bool _serverShipMagnetStateKnown;
        private bool _serverLastShipMagnetOn;

        public ulong AttachedClientId => _attachedClientId.Value;
        public bool IsAttached => _attachedClientId.Value != NoPlayer;
        public bool IsOutside => _outside.Value;
        public bool IsDelivered => _delivered.Value;
        public bool IsFailed => _failed.Value;
        public int CargoValue => _cargoValue.Value;
        internal static PayloadCartController LocalAttachedCart { get; private set; }
        private static PayloadBalanceConfig.RiskConfig RiskSettings =>
            ContractsBootstrap.PayloadBalance.ForRisk(MoonContractState.GetCurrentRiskTier());

        /// <summary>True on the client whose local player is currently pushing this cart.</summary>
        public bool IsAttachedToLocalPlayer
        {
            get
            {
                PlayerControllerB local = LocalPlayer();
                return local != null && IsAttached && _attachedClientId.Value == local.actualClientId;
            }
        }

        /// <summary>Where the CCTV objective marker anchors (top of the cart).</summary>
        public Vector3 MarkerPosition => transform.position + Vector3.up * MarkerHeight;

        /// <summary>The cart's magnet plate transform, used by the ship-magnet delivery snap (W3).</summary>
        public Transform MagnetPoint => _magnetPoint != null ? _magnetPoint : transform;

        /// <summary>
        /// Runs on every peer: the cart prefab is hashed and registered as a NetworkPrefab at plugin init
        /// (ContractAssetLoader.PreparePayloadCartPrefab), so clients now instantiate a real cart instead of
        /// dropping an unresolvable CreateObjectMessage (#434). Everything below must therefore be
        /// client-safe; the server-only haul/delivery work stays behind the IsServer gates in Update.
        /// </summary>
        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            PayloadPushPatches.EnsureApplied();
            ApplyVisualScale();
            if (GetComponent<PayloadCartAudio>() == null)
                gameObject.AddComponent<PayloadCartAudio>();
            PayloadCartAudio.EnsureAudioLoads(this);
            GetComponent<PayloadCartVisualJuice>()?.RefreshVisualRoot();
            ResolveMarkers();
            BuildHandleInteractable();
            PayloadCartHitbox.Ensure(this);
            _attachedClientId.OnValueChanged += OnAttachedClientChanged;
            _delivered.OnValueChanged += OnDeliveredChanged;
            _failed.OnValueChanged += OnFailedChanged;
            _subscribed = true;
            PayloadContract.RegisterCart(this);
            ApplyInitialReplicatedState();
        }

        /// <summary>
        /// Replay the current NetworkVariable values through the same handlers a change would use, so a
        /// client that spawns the cart late (mid-round join, or a scene/visibility re-spawn) still gets the
        /// failure/delivery objective state and the remote push presentation for whoever is already
        /// pushing. OnValueChanged only fires on subsequent writes, never for the state that arrived with
        /// the spawn payload. On the host this runs against the defaults and is a no-op.
        /// </summary>
        private void ApplyInitialReplicatedState()
        {
            if (_failed.Value)
                OnFailedChanged(false, true);
            if (_delivered.Value)
                OnDeliveredChanged(false, true);
            if (_attachedClientId.Value != NoPlayer)
                OnAttachedClientChanged(NoPlayer, _attachedClientId.Value);
        }

        public override void OnNetworkDespawn()
        {
            if (_subscribed)
            {
                _attachedClientId.OnValueChanged -= OnAttachedClientChanged;
                _delivered.OnValueChanged -= OnDeliveredChanged;
                _failed.OnValueChanged -= OnFailedChanged;
                _subscribed = false;
            }
            if (_localPushActive)
                EndLocalPush();
            _remotePush.Stop("cart despawned");
            PayloadContract.UnregisterCart(this);
            base.OnNetworkDespawn();
        }

        private void Update()
        {
            if (IsServer)
            {
                UpdateServerHaul();
                CheckKillZoneFailServer();
                UpdateServerDelivery();
            }

            _handleInteractable?.RefreshState();
        }

        private void UpdateServerHaul()
        {
            if (!IsAttached)
                return;

            // Drop the attachment if the pusher became invalid (dead / left / gone).
            PlayerControllerB pusher = FindPlayer(_attachedClientId.Value);
            StartOfRound round = StartOfRound.Instance;
            if (pusher == null || pusher.isPlayerDead || !pusher.isPlayerControlled || (round != null && round.shipIsLeaving))
            {
                DetachServer();
                return;
            }

            // Mark the cart outside once the pusher clears the facility (MVP for the EntranceTeleport hook).
            if (!_outside.Value && !pusher.isInsideFactory)
            {
                _outside.Value = true;
                ContractsBootstrap.Log?.LogInfo("[MoonContracts.Payload] Cart hauled outside; delivery armed.");
            }
            LogPusherFactoryTransition(pusher);
            float pilotDelta = Mathf.Clamp(Time.deltaTime, 0f, 0.25f);
            if (_serverPilotSeconds.TryGetValue(_attachedClientId.Value, out float existingPilotSeconds))
                _serverPilotSeconds[_attachedClientId.Value] = existingPilotSeconds + pilotDelta;
            else
                _serverPilotSeconds[_attachedClientId.Value] = pilotDelta;

            // Server-driven follow (MVP: rigid, no physics). Keeps the cart in front of the pusher and
            // upright; NetworkTransform replicates the pose to every client.
            float yaw = pusher.transform.eulerAngles.y;
            Quaternion flatYaw = Quaternion.Euler(0f, yaw, 0f);
            Vector3 target = pusher.transform.position + flatYaw * Vector3.forward * FollowDistance + Vector3.up * FollowHeight;
            Quaternion targetRotation = Quaternion.Euler(0f, yaw + FollowYawOffset, 0f);
            if (TryTriggerRunawayIfDescending(pusher, target, targetRotation))
                return;

            transform.SetPositionAndRotation(target, targetRotation);
            _serverLastHaulPosition = transform.position;
            _serverLastHaulPositionValid = true;
        }

        private void CheckKillZoneFailServer()
        {
            if (!IsServer || _delivered.Value || _killZoneFailed || PayloadContract.IsFailed)
                return;

            if (TryFindOverlappingOutOfBoundsTrigger(out string triggerName))
            {
                FailPayloadServer($"cart entered kill-zone trigger '{triggerName}'");
                return;
            }

            float killY = ResolveKillFallY();
            if (transform.position.y < killY)
                FailPayloadServer($"cart fell below kill fallback Y {killY:0.##} (cartY={transform.position.y:0.##})");
        }

        private bool TryFindOverlappingOutOfBoundsTrigger(out string triggerName)
        {
            triggerName = null;
            Bounds bounds = ResolveWorldBounds();
            bounds.Expand(KillZoneOverlapPadding);
            Collider[] hits = Physics.OverlapBox(bounds.center, bounds.extents, Quaternion.identity, Physics.AllLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider collider = hits[i];
                if (collider == null || collider.transform == transform || collider.transform.IsChildOf(transform))
                    continue;

                OutOfBoundsTrigger trigger = collider.GetComponent<OutOfBoundsTrigger>() ?? collider.GetComponentInParent<OutOfBoundsTrigger>();
                bool looksLikeOutOfBounds = trigger != null
                    || collider.name.IndexOf("OutOfBounds", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || collider.gameObject.name.IndexOf("OutOfBounds", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (!looksLikeOutOfBounds)
                    continue;

                triggerName = trigger != null ? trigger.name : collider.name;
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Payload.Fail] Cart overlapped out-of-bounds trigger '{triggerName}' at {transform.position}.");
                return true;
            }

            return false;
        }

        private float ResolveKillFallY()
        {
            if (_killFallYResolved)
                return _killFallY;

            float minY = transform.position.y;
            StartOfRound start = StartOfRound.Instance;
            if (start != null)
            {
                if (start.outsideShipSpawnPosition != null)
                    minY = Mathf.Min(minY, start.outsideShipSpawnPosition.position.y);
                if (start.playerSpawnPositions != null)
                {
                    for (int i = 0; i < start.playerSpawnPositions.Length; i++)
                    {
                        Transform spawn = start.playerSpawnPositions[i];
                        if (spawn != null)
                            minY = Mathf.Min(minY, spawn.position.y);
                    }
                }
            }

            EntranceTeleport[] entrances = FindObjectsOfType<EntranceTeleport>();
            for (int i = 0; i < entrances.Length; i++)
            {
                EntranceTeleport entrance = entrances[i];
                if (entrance == null)
                    continue;

                Transform point = entrance.entrancePoint != null ? entrance.entrancePoint : entrance.transform;
                if (point != null)
                    minY = Mathf.Min(minY, point.position.y);
            }

            if (NavMesh.SamplePosition(transform.position, out NavMeshHit navHit, 6f, NavMesh.AllAreas))
                minY = Mathf.Min(minY, navHit.position.y);

            _killFallY = minY - KillFallBelowLowestKnownY;
            _killFallYResolved = true;
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Payload.Fail] Kill fall fallback resolved: lowestKnownY={minY:0.##}, " +
                $"thresholdY={_killFallY:0.##}, margin={KillFallBelowLowestKnownY:0.#}m.");
            return _killFallY;
        }

        private Bounds ResolveWorldBounds()
        {
            Collider rootCollider = GetComponent<Collider>();
            if (rootCollider != null)
                return rootCollider.bounds;

            Renderer[] renderers = GetComponentsInChildren<Renderer>(includeInactive: true);
            bool initialized = false;
            Bounds bounds = new Bounds(transform.position + Vector3.up * 0.5f, new Vector3(1.2f, 1.2f, 1.4f));
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null)
                    continue;
                if (!initialized)
                {
                    bounds = renderer.bounds;
                    initialized = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            return bounds;
        }

        private void FailPayloadServer(string reason)
        {
            if (!IsServer || _killZoneFailed || _delivered.Value)
                return;

            _killZoneFailed = true;
            _deliveryStarted = true;
            if (IsAttached)
                DetachServer();

            // Notify locally FIRST so the host log keeps the precise reason; the NetworkVariable write
            // below re-enters OnFailedChanged on this peer, and PayloadContract.NotifyFailed is idempotent
            // so the generic replicated reason cannot overwrite it (#440).
            PayloadContract.NotifyFailed(this, reason);
            _failed.Value = true;
            ShowPayloadTipClientRpc("Payload lost", "Contract failed: the cart fell out of bounds.", true);
            ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Payload.Fail] Payload contract failed: {reason}.");
        }

        private void UpdateServerDelivery()
        {
            if (_delivered.Value || _deliveryStarted || !_outside.Value || PayloadContract.IsFailed)
                return;

            Transform magnet = ResolveShipMagnet();
            if (magnet == null)
                return;

            Vector3 cartMagnet = MagnetPoint != null ? MagnetPoint.position : transform.position;
            if (Vector3.Distance(cartMagnet, magnet.position) > MagnetTriggerRadius)
            {
                _magnetWaitingInRange = false;
                CacheShipMagnetStateServer();
                return;
            }

            bool magnetOn = IsShipMagnetOnServer();
            bool leverJustPulled = _magnetWaitingInRange && _serverShipMagnetStateKnown && !_serverLastShipMagnetOn && magnetOn;
            _serverShipMagnetStateKnown = true;
            _serverLastShipMagnetOn = magnetOn;

            if (!magnetOn)
            {
                _magnetWaitingInRange = true;
                if (!_magnetGateTipShown)
                {
                    _magnetGateTipShown = true;
                    ShowPayloadTipClientRpc("Payload in range", "Payload in range - pull the ship's magnet lever to secure it", false);
                    ContractsBootstrap.Log?.LogInfo("[MoonContracts.Payload.Magnet] Cart is in range, waiting for vanilla ship magnet lever.");
                }
                return;
            }

            _deliveryStarted = true;
            if (leverJustPulled)
                PlayPayloadLeverPullAtShipLeverClientRpc(ResolveShipMagnetLeverPosition());
            StartCoroutine(DeliverySnapServer(magnet));
        }

        private void CacheShipMagnetStateServer()
        {
            _serverShipMagnetStateKnown = true;
            _serverLastShipMagnetOn = IsShipMagnetOnServer();
        }

        private static bool IsShipMagnetOnServer()
        {
            return StartOfRound.Instance != null && StartOfRound.Instance.magnetOn;
        }

        private Vector3 ResolveShipMagnetLeverPosition()
        {
            StartOfRound round = StartOfRound.Instance;
            if (round != null && round.magnetLever != null)
                return round.magnetLever.transform.position;
            if (round != null && round.magnetPoint != null)
                return round.magnetPoint.position;
            return transform.position;
        }

        private void LateUpdate()
        {
            ApplyLocalPushLate();
            // Runs only on peers where a REMOTE player is attached; a no-op on the pusher's own machine
            // and whenever nobody is attached (#441).
            _remotePush.LateApply(this);
        }

        private void ApplyLocalPushLate()
        {
            if (!_localPushActive)
                return;

            PlayerControllerB local = LocalPlayer();
            if (local == null || !IsAttachedToLocalPlayer)
            {
                EndLocalPush();
                return;
            }

            // Exit on [E]: poll the key directly. In third-person you aren't aiming at the handle
            // trigger, so the raycast interact never fires. Guard the first moment after grabbing.
            if (Time.time - _attachTime > 0.4f
                && Keyboard.current != null
                && Keyboard.current.eKey.wasPressedThisFrame
                && ShouldDetachFromReleaseKey(local))
            {
                RequestDetachServerRpc();
                return;
            }

            PayloadPushPatches.ApplyPayloadSteering(local);
            _thirdPersonView.LateApply(local);
            ApplyPushPoseLate(local);
            // Re-assert the reduced speed in case the game recomputed it this frame.
            local.movementSpeed = _savedMovementSpeed * RiskSettings.PushSpeedMultiplier.Value * ComputeLocalInputSpeedScale(local) * ComputeLocalSlopeSpeedScale(local);
        }

        /// <summary>Server-only spawn configuration (mirrors DefuseBombController.ConfigureServer).</summary>
        internal void ConfigureServer(int cargoValue)
        {
            if (!IsServer)
                return;

            _attachedClientId.Value = NoPlayer;
            _outside.Value = false;
            _delivered.Value = false;
            _failed.Value = false;
            _cargoValue.Value = Mathf.Max(0, cargoValue);
            _killZoneFailed = false;
            _killFallYResolved = false;
            _deliveryStarted = false;
            _magnetGateTipShown = false;
            _magnetWaitingInRange = false;
            _serverShipMagnetStateKnown = false;
            _serverLastShipMagnetOn = false;
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Payload] Cart configured (cargoValue={_cargoValue.Value}).");
        }

        /// <summary>
        /// Server: record that the cart cleared the main entrance and is en route to the ship.
        /// TODO(W4): call this from the EntranceTeleport pass-through path.
        /// </summary>
        internal void MarkOutsideServer(bool outside)
        {
            if (IsServer)
                _outside.Value = outside;
        }

        /// <summary>
        /// Server: begin (and, for the scaffold, immediately complete) magnet delivery.
        /// TODO(W3): replicate VehicleController.StartMagneting — curve-lerp MagnetPoint from its
        /// current pose to the ship magnet grab pose over magnetTime, then unseal the cask + pay out.
        /// </summary>
        internal void BeginDeliveryServer()
        {
            if (!IsServer || _delivered.Value || PayloadContract.IsFailed)
                return;

            _delivered.Value = true;
            PublishSuccessfulPilotTimesServer();
            PayloadContract.NotifyDelivered(this);
        }

        private void PublishSuccessfulPilotTimesServer()
        {
            foreach (KeyValuePair<ulong, float> contribution in _serverPilotSeconds)
            {
                float seconds = Mathf.Max(0f, contribution.Value);
                if (seconds <= 0f)
                    continue;

                PlayerControllerB player = FindPlayer(contribution.Key);
                MoonContractRoundStats.RecordPayloadPilotSeconds(player, seconds);
                PublishPayloadPilotTimeClientRpc(contribution.Key, NetworkObjectId, seconds);
            }
        }

        [ClientRpc]
        private void PublishPayloadPilotTimeClientRpc(ulong playerClientId, ulong cartNetworkId, float seconds)
        {
            ContractProgressionEvents.PublishPayloadPilotSeconds(playerClientId, cartNetworkId, seconds);
        }

        // --- Push interaction + presentation (W4). ---

        /// <summary>Handle InteractTrigger callback (fires on the interacting client's local player).</summary>
        internal void OnHandleInteract(PlayerControllerB player)
        {
            PlayerControllerB local = LocalPlayer();
            if (player == null || local == null || player != local || IsDelivered)
                return;

            if (!IsAttached)
                RequestAttachServerRpc();
            else if (_attachedClientId.Value == local.actualClientId)
                RequestDetachServerRpc();
        }

        [ServerRpc(RequireOwnership = false)]
        private void RequestAttachServerRpc(ServerRpcParams rpcParams = default)
        {
            if (!IsServer || IsAttached || _delivered.Value)
                return;

            ulong sender = rpcParams.Receive.SenderClientId;
            PlayerControllerB player = FindPlayer(sender);
            if (player == null)
                return;

            Vector3 anchor = _handleGrab != null ? _handleGrab.position : transform.position;
            if (Vector3.Distance(player.transform.position, anchor) > HandleReachDistance)
                return;

            _attachedClientId.Value = sender;
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Payload] Cart grabbed by client {sender}.");
        }

        [ServerRpc(RequireOwnership = false)]
        private void RequestDetachServerRpc(ServerRpcParams rpcParams = default)
        {
            if (!IsServer || _attachedClientId.Value != rpcParams.Receive.SenderClientId)
                return;

            DetachServer();
        }

        internal void RequestPayloadClang(Vector3 position, int force)
        {
            float volume = Mathf.Clamp01(0.55f + Mathf.Max(1, force) * 0.08f);
            float pitch = Random.Range(0.86f, 1.08f);
            if (IsServer)
            {
                PlayPayloadClangClientRpc(position, volume, pitch);
                return;
            }

            RequestPayloadClangServerRpc(position, volume, pitch);
        }

        [ServerRpc(RequireOwnership = false)]
        private void RequestPayloadClangServerRpc(Vector3 position, float volume, float pitch, ServerRpcParams rpcParams = default)
        {
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Payload.Hit] Server broadcasting payload clang from client={rpcParams.Receive.SenderClientId}, " +
                $"position={position}, volume={volume:0.##}, pitch={pitch:0.##}.");
            PlayPayloadClangClientRpc(position, volume, pitch);
        }

        [ClientRpc]
        private void PlayPayloadClangClientRpc(Vector3 position, float volume, float pitch)
        {
            PayloadCartAudio.PlayShovelClangAt(position, volume, pitch);
        }

        [ClientRpc]
        private void PlayPayloadMagnetEngageClientRpc(Vector3 position)
        {
            PayloadCartAudio.PlayMagnetEngageAt(position, 1f, 1f);
        }

        [ClientRpc]
        private void PlayPayloadMagnetClangClientRpc(Vector3 position, float volume, float pitch)
        {
            PayloadCartAudio.PlayMagnetClangAt(position, volume, pitch);
        }

        [ClientRpc]
        private void PlayPayloadLeverPullAtShipLeverClientRpc(Vector3 position)
        {
            PayloadCartAudio.PlayLeverPullAt(position, 0.85f, 1f);
        }

        [ClientRpc]
        private void PlayPayloadRunawayClientRpc(Vector3 position)
        {
            PayloadCartAudio.PlayRunawayAt(position, 0.95f, 1f);
        }

        /// <summary>Server: release the cart back to the props container at its current world pose.</summary>
        private void DetachServer()
        {
            if (!IsServer)
                return;

            _attachedClientId.Value = NoPlayer;
            _serverLastHaulPositionValid = false;
            _factoryStateKnown = false;

            NetworkObject netObj = NetworkObject;
            Transform props = StartOfRound.Instance != null ? StartOfRound.Instance.propsContainer : null;
            if (netObj != null && props != null)
                netObj.TrySetParent(props, worldPositionStays: true);
        }

        // --- Magnet delivery (W3). ---

        /// <summary>
        /// Server: release the pusher, curve the cart onto the ship magnet, then mark delivered + pay out.
        /// Simplified StartMagneting: a fast eased arc of the whole cart to the magnet grab pose.
        /// </summary>
        private System.Collections.IEnumerator DeliverySnapServer(Transform magnet)
        {
            if (IsAttached)
                DetachServer();

            Vector3 startPos = transform.position;
            Quaternion startRot = transform.rotation;
            ComputeMagnetContactPose(magnet, out Vector3 targetPos, out Quaternion targetRot, out Vector3 contactPoint, out Vector3 contactNormal, out string contactSource);
            float distance = Vector3.Distance(startPos, targetPos);
            float arcHeight = Mathf.Clamp(MagnetArcHeight + distance * 0.08f, 0.35f, 1.05f);
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Payload.Magnet] Contact pose computed via {contactSource}: startPos={startPos}, targetPos={targetPos}, " +
                $"contactPoint={contactPoint}, contactNormal={contactNormal}, startRot={startRot.eulerAngles}, targetRot={targetRot.eulerAngles}, " +
                $"duration={MagnetSnapSeconds:0.###}s, arcHeight={arcHeight:0.##}.");
            PlayPayloadMagnetEngageClientRpc(startPos);

            float t = 0f;
            while (t < MagnetSnapSeconds)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / MagnetSnapSeconds);
                float eased = u * u * u;
                Vector3 arced = Vector3.Lerp(startPos, targetPos, eased) + Vector3.up * (Mathf.Sin(eased * Mathf.PI) * arcHeight);
                transform.position = arced;
                transform.rotation = Quaternion.Slerp(startRot, targetRot, eased);
                yield return null;
            }

            transform.position = targetPos;
            transform.rotation = targetRot;
            PlayPayloadMagnetClangClientRpc(contactPoint, 1f, 0.78f);

            BeginDeliveryServer();
            SpawnCargoRewardServer(targetPos + Vector3.up * 0.3f);
        }

        private void ComputeMagnetContactPose(
            Transform magnet,
            out Vector3 targetPos,
            out Quaternion targetRot,
            out Vector3 contactPoint,
            out Vector3 contactNormal,
            out string source)
        {
            Bounds bounds;
            if (TryResolveMagnetBounds(magnet, out bounds, out source))
            {
                Vector3 direction = MagnetPoint.position - bounds.center;
                if (direction.sqrMagnitude < 0.0001f)
                    direction = -magnet.forward;
                direction.Normalize();

                Ray ray = new Ray(bounds.center, direction);
                if (bounds.IntersectRay(ray, out float distance))
                    contactPoint = ray.GetPoint(distance);
                else
                    contactPoint = bounds.ClosestPoint(bounds.center + direction * Mathf.Max(bounds.size.magnitude, 1f));

                contactNormal = contactPoint - bounds.center;
                if (contactNormal.sqrMagnitude < 0.0001f)
                    contactNormal = direction;
                contactNormal.Normalize();
            }
            else
            {
                contactNormal = MagnetPoint.position - magnet.position;
                if (contactNormal.sqrMagnitude < 0.0001f)
                    contactNormal = -magnet.forward;
                contactNormal.Normalize();
                contactPoint = magnet.position + contactNormal * 0.5f;
                source = "fallback transform";
            }

            Quaternion childRelativeRotation = Quaternion.Inverse(transform.rotation) * MagnetPoint.rotation;
            Quaternion desiredMagnetRotation = LookRotationSafe(-contactNormal, Vector3.up);
            targetRot = desiredMagnetRotation * Quaternion.Inverse(childRelativeRotation);
            Vector3 localMagnetOffset = transform.InverseTransformPoint(MagnetPoint.position);
            targetPos = contactPoint + contactNormal * MagnetContactClearance - (targetRot * localMagnetOffset);
        }

        private static bool TryResolveMagnetBounds(Transform magnet, out Bounds bounds, out string source)
        {
            bounds = default;
            source = "none";
            if (magnet == null)
                return false;

            bool initialized = false;
            Collider[] colliders = magnet.GetComponentsInChildren<Collider>(includeInactive: true);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider collider = colliders[i];
                if (collider == null)
                    continue;

                if (!initialized)
                {
                    bounds = collider.bounds;
                    initialized = true;
                }
                else
                {
                    bounds.Encapsulate(collider.bounds);
                }
            }

            if (initialized)
            {
                source = "magnet collider bounds";
                return true;
            }

            Renderer[] renderers = magnet.GetComponentsInChildren<Renderer>(includeInactive: true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null)
                    continue;

                if (!initialized)
                {
                    bounds = renderer.bounds;
                    initialized = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            if (initialized)
            {
                source = "magnet renderer bounds";
                return true;
            }

            return false;
        }

        private static Quaternion LookRotationSafe(Vector3 forward, Vector3 up)
        {
            if (forward.sqrMagnitude < 0.0001f)
                forward = Vector3.forward;
            forward.Normalize();
            up = Vector3.ProjectOnPlane(up, forward);
            if (up.sqrMagnitude < 0.0001f)
                up = Vector3.ProjectOnPlane(Vector3.right, forward);
            if (up.sqrMagnitude < 0.0001f)
                up = Vector3.ProjectOnPlane(Vector3.forward, forward);
            return Quaternion.LookRotation(forward, up.normalized);
        }

        /// <summary>Server: reveal the sealed cargo as sellable scrap worth the cargo value.</summary>
        private void SpawnCargoRewardServer(Vector3 position)
        {
            Item rewardItem = ResolveRewardItem();
            if (rewardItem == null || rewardItem.spawnPrefab == null)
            {
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.Payload] No vanilla scrap item available for the cargo reward.");
                return;
            }

            GameObject spawned = Instantiate(rewardItem.spawnPrefab, position, Quaternion.identity, StartOfRound.Instance?.propsContainer);
            if (spawned == null)
                return;
            if (!spawned.activeSelf)
                spawned.SetActive(true);

            GrabbableObject grabbable = spawned.GetComponent<GrabbableObject>();
            if (grabbable != null)
            {
                grabbable.itemProperties = rewardItem;
                grabbable.isInFactory = false;
                grabbable.fallTime = 0f;
                grabbable.hasHitGround = true;
                grabbable.reachedFloorTarget = true;
                grabbable.isHeld = false;
                int value = Mathf.Max(1, _cargoValue.Value);
                grabbable.SetScrapValue(value);
                if (RoundManager.Instance != null)
                    RoundManager.Instance.totalScrapValueInLevel += value;
            }

            NetworkObject netObj = spawned.GetComponent<NetworkObject>();
            if (netObj != null && !netObj.IsSpawned)
            {
                netObj.Spawn();
                if (StartOfRound.Instance?.propsContainer != null)
                    netObj.TrySetParent(StartOfRound.Instance.propsContainer);
            }

            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Payload] Cargo delivered; spawned reward value={_cargoValue.Value}.");
        }

        private static Item ResolveRewardItem()
        {
            var items = StartOfRound.Instance?.allItemsList?.itemsList;
            if (items == null)
                return null;

            Item fallback = null;
            for (int i = 0; i < items.Count; i++)
            {
                Item item = items[i];
                if (item == null || !item.isScrap || item.spawnPrefab == null)
                    continue;
                if (item.itemName != null && item.itemName.IndexOf("Gold", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return item;
                fallback = fallback ?? item;
            }

            return fallback;
        }

        private Transform ResolveShipMagnet()
        {
            if (_shipMagnet != null)
                return _shipMagnet;
            if (_shipMagnetSearched)
                return null;

            _shipMagnetSearched = true;
            GameObject magnet = GameObject.Find("Environment/HangarShip/GiantCylinderMagnet");
            _shipMagnet = magnet != null ? magnet.transform : null;
            if (_shipMagnet == null)
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.Payload] GiantCylinderMagnet not found; magnet delivery disabled this round.");
            return _shipMagnet;
        }

        private void OnAttachedClientChanged(ulong previous, ulong current)
        {
            // The follow-driven cart forces its own pose, so its collider only ever blocks the pusher
            // (walking W into it). Disable it while anyone is attached; restore on release/delivery.
            SetCartColliderEnabled(current == NoPlayer);

            PlayerControllerB local = LocalPlayer();
            ulong localId = local != null ? local.actualClientId : NoPlayer;

            if (current == localId && current != NoPlayer)
                BeginLocalPush(local);
            else if (previous == localId && previous != NoPlayer)
                EndLocalPush();

            // Observers mirror the same third-person push pose onto the remote pusher's body (#441).
            // A direct A -> B handoff stops A and starts B; NoPlayer stops whatever was running.
            UpdateRemotePushPresentation(current, localId);

            _handleInteractable?.RefreshState();
        }

        /// <summary>
        /// Arm/disarm the observer-side push presentation for a non-local pusher. Input, steering and the
        /// cart pose all stay owner/server-side; this only drives the body pose against the replicated cart.
        /// </summary>
        private void UpdateRemotePushPresentation(ulong current, ulong localId)
        {
            bool wantsRemote = current != NoPlayer && !(current == localId && localId != NoPlayer);
            if (!wantsRemote)
            {
                _remotePush.Stop(current == NoPlayer ? "cart released" : "local player is the pusher");
                return;
            }

            if (_remotePush.ClientId == current)
                return;

            _remotePush.Begin(current);
        }

        private void OnFailedChanged(bool previous, bool current)
        {
            if (!current)
                return;

            if (_localPushActive)
                EndLocalPush();
            _remotePush.Stop("payload failed");
            // Fires on every peer: FailPayloadServer is host-only, so before #440 clients never learned the
            // contract had failed and their objective HUD kept rendering the un-failed delivery label.
            // Idempotent on the host, which already recorded the precise reason.
            PayloadContract.NotifyFailed(this, "payload lost");
            _handleInteractable?.RefreshState();
        }

        private void OnDeliveredChanged(bool previous, bool current)
        {
            if (current)
            {
                if (_localPushActive)
                    EndLocalPush();
                _remotePush.Stop("cart delivered");
                // Fires on every peer, so clients pick the delivery up for their objective HUD instead of
                // waiting on a server-only NotifyDelivered call they never see. Idempotent on the host.
                PayloadContract.NotifyDelivered(this);
                UnsealCask();
            }
            _handleInteractable?.RefreshState();
        }

        /// <summary>Cask unseal cue (W3): flip the status light from red to green on every client.</summary>
        private void UnsealCask()
        {
            if (_caskUnsealed)
                return;
            _caskUnsealed = true;

            Color green = new Color(0.05f, 4.0f, 0.1f);
            Color greenBase = new Color(0.1f, 0.7f, 0.15f);
            var block = new MaterialPropertyBlock();
            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer renderer = renderers[r];
                if (renderer == null)
                    continue;

                Material[] mats = renderer.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || mats[i].name.IndexOf("Cart_StatusLight", System.StringComparison.OrdinalIgnoreCase) < 0)
                        continue;

                    renderer.GetPropertyBlock(block, i);
                    block.SetColor("_EmissiveColor", green);
                    block.SetColor("_EmissionColor", green);
                    block.SetColor("_BaseColor", greenBase);
                    block.SetColor("_Color", greenBase);
                    renderer.SetPropertyBlock(block, i);
                }
            }
        }

        private void BeginLocalPush(PlayerControllerB player)
        {
            if (_localPushActive || player == null)
                return;

            _localPushActive = true;
            _attachTime = Time.time;
            LocalAttachedCart = this;
            PayloadPushPatches.EnsureApplied();
            PayloadPushPatches.ResetRuntimeState();
            if (!_movementSpeedSaved)
            {
                _savedMovementSpeed = player.movementSpeed;
                _movementSpeedSaved = true;
            }
            player.movementSpeed = _savedMovementSpeed * RiskSettings.PushSpeedMultiplier.Value * ComputeLocalInputSpeedScale(player);
            SaveAndExtendGrabDistance(player);
            _thirdPersonView.Enable(player);
            TryApplyPushAnimator(player);
            LogSlopeAttachDiagnostics(player);
            ShowPayloadControlsTipOnce();
            ContractsBootstrap.Log?.LogInfo("[MoonContracts.Payload] Local push started (third-person).");
        }

        private void LogSlopeAttachDiagnostics(PlayerControllerB player)
        {
            Transform visual = transform.Find("PayloadCart_Visual");
            bool handleUnderVisual = visual != null && _handleGrab != null && (_handleGrab == visual || _handleGrab.IsChildOf(visual));
            bool leftGripUnderVisual = visual != null && _leftGripAnchor != null && _leftGripAnchor.IsChildOf(visual);
            bool rightGripUnderVisual = visual != null && _rightGripAnchor != null && _rightGripAnchor.IsChildOf(visual);

            if (PayloadCartGroundSampler.TrySampleCartGround(transform, _groundSampleState, out PayloadCartGroundSampler.GroundSample sample))
            {
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.Payload.Slope] Attach ground diagnostics: player={player?.actualClientId}, " +
                    $"cartPitch={sample.SignedPitchDegrees:0.#}deg, cartRoll={sample.SignedRollDegrees:0.#}deg, " +
                    $"avgHeightOffset={sample.AverageHeightOffset:0.###}m, wheelbase={sample.WheelBase:0.###}m, " +
                    $"track={sample.TrackWidth:0.###}m, freshHits={sample.FreshHitCount}, " +
                    $"handleUnderVisual={handleUnderVisual}, leftGripUnderVisual={leftGripUnderVisual}, rightGripUnderVisual={rightGripUnderVisual}.");
                return;
            }

            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Payload.Slope] Attach ground diagnostics: player={player?.actualClientId}, no initial ground sample, " +
                $"handleUnderVisual={handleUnderVisual}, leftGripUnderVisual={leftGripUnderVisual}, rightGripUnderVisual={rightGripUnderVisual}.");
        }

        private void EndLocalPush()
        {
            bool wasActive = _localPushActive;
            _localPushActive = false;
            if (LocalAttachedCart == this)
                LocalAttachedCart = null;
            PayloadPushPatches.ResetRuntimeState();
            _thirdPersonView.Disable();
            RestorePushAnimator();

            PlayerControllerB local = LocalPlayer();
            if (local != null && _movementSpeedSaved)
                local.movementSpeed = _savedMovementSpeed;
            RestoreGrabDistance(local);
            _movementSpeedSaved = false;
            _releaseKeyDecisionLogged = false;

            if (wasActive)
                ContractsBootstrap.Log?.LogInfo("[MoonContracts.Payload] Local push ended.");
        }

        private void SaveAndExtendGrabDistance(PlayerControllerB player)
        {
            if (player == null || _grabDistanceSaved)
                return;

            _savedGrabDistance = player.grabDistance;
            _grabDistanceSaved = true;
            player.grabDistance = Mathf.Max(player.grabDistance, _savedGrabDistance + PayloadThirdPersonView.CameraDistanceMeters);
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Payload.Controls] Extended interact range while attached: savedGrabDistance={_savedGrabDistance:0.##}, " +
                $"activeGrabDistance={player.grabDistance:0.##}, cameraOffset={PayloadThirdPersonView.CameraDistanceMeters:0.##}.");
        }

        private void RestoreGrabDistance(PlayerControllerB player)
        {
            if (player == null || !_grabDistanceSaved)
                return;

            player.grabDistance = _savedGrabDistance;
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Payload.Controls] Restored interact range after release: grabDistance={player.grabDistance:0.##}.");
            _savedGrabDistance = 0f;
            _grabDistanceSaved = false;
        }

        private bool ShouldDetachFromReleaseKey(PlayerControllerB local)
        {
            InteractTrigger hover = local != null ? local.hoveringOverTrigger : null;
            bool hoveringInteractable = hover != null && hover.gameObject != null && hover.gameObject.activeInHierarchy && hover.interactable;
            string hoverName = hover != null ? hover.name : "none";
            string hoverTip = hover != null ? hover.hoverTip : string.Empty;
            string action = hoveringInteractable ? "let vanilla interact" : "release payload";
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Payload.Controls] E release poll: hover={hoverName}, interactable={hoveringInteractable}, " +
                $"tip='{hoverTip}', action={action}.");

            if (hoveringInteractable)
                return false;

            if (!_releaseKeyDecisionLogged)
            {
                _releaseKeyDecisionLogged = true;
                ContractsBootstrap.Log?.LogInfo("[MoonContracts.Payload.Controls] No hovered interactable; treating E as payload release.");
            }
            return true;
        }

        // --- Push body presentation (W4): vanilla animator + procedural arm IK.

        private void TryApplyPushAnimator(PlayerControllerB player)
        {
            if (player == null || player.playerBodyAnimator == null)
            {
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.Payload] Procedural push skipped: local player has no playerBodyAnimator.");
                return;
            }

            EnsureGripAnchors();
            _pushBodyAnimator = player.playerBodyAnimator;
            if (!_bodyAnimatorSpeedSaved)
            {
                _savedBodyAnimatorSpeed = _pushBodyAnimator.speed;
                _bodyAnimatorSpeedSaved = true;
            }

            _lastPushPosition = player.transform.position;
            _lastPushPositionValid = true;
            _smoothedHorizontalSpeed = 0f;
            _lastPushInstantSpeed = 0f;
            _pushLeanImpulse = 0f;
            _pushLeanImpulseVelocity = 0f;
            _pushBodyRig = PushBodyRig.Resolve(player, PushLeanDegrees);
            ContractsBootstrap.Log?.LogInfo(
                "[MoonContracts.Payload] Procedural push active: vanilla playerBodyAnimator controller left untouched; " +
                $"baked push clip/controller ignored, savedAnimatorSpeed={_savedBodyAnimatorSpeed:0.###}, " +
                $"grips=({_leftGripAnchor?.name},{_rightGripAnchor?.name}).");
        }

        private void RestorePushAnimator()
        {
            if (_pushBodyAnimator != null)
            {
                _pushBodyAnimator.speed = 1f;
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.Payload] Procedural push animator restored: speed set to 1 (was saved as {_savedBodyAnimatorSpeed:0.###}).");
            }

            _pushBodyAnimator = null;
            _bodyAnimatorSpeedSaved = false;
            _savedBodyAnimatorSpeed = 1f;
            _pushBodyRig = null;
            _lastPushPositionValid = false;
            _smoothedHorizontalSpeed = 0f;
            _lastPushInstantSpeed = 0f;
            _pushLeanImpulse = 0f;
            _pushLeanImpulseVelocity = 0f;
            _pushLeanImpulseLogged = false;
        }

        private void ApplyPushPoseLate(PlayerControllerB player)
        {
            if (player == null || _pushBodyAnimator == null)
                return;

            EnsureGripAnchors();
            UpdatePushAnimatorSpeed(player);

            if (_pushBodyRig == null || !_pushBodyRig.IsFor(player))
                _pushBodyRig = PushBodyRig.Resolve(player, PushLeanDegrees);

            UpdatePushLeanImpulse(Time.deltaTime);
            _pushBodyRig?.ApplyLate(player, _leftGripAnchor, _rightGripAnchor, _pushLeanImpulse);
        }

        private void UpdatePushAnimatorSpeed(PlayerControllerB player)
        {
            if (_pushBodyAnimator == null || player == null)
                return;

            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 position = player.transform.position;
            float instantHorizontalSpeed = 0f;
            if (_lastPushPositionValid)
            {
                Vector3 delta = position - _lastPushPosition;
                delta.y = 0f;
                instantHorizontalSpeed = delta.magnitude / dt;
            }

            _lastPushPosition = position;
            _lastPushPositionValid = true;

            float blend = 1f - Mathf.Exp(-PushAnimatorVelocitySmooth * dt);
            _smoothedHorizontalSpeed = Mathf.Lerp(_smoothedHorizontalSpeed, instantHorizontalSpeed, blend);
            ApplyPushLeanImpulseForSpeedDelta(instantHorizontalSpeed - _lastPushInstantSpeed);
            _lastPushInstantSpeed = instantHorizontalSpeed;
            float walkReference = Mathf.Max(0.1f, _savedMovementSpeed * RiskSettings.PushSpeedMultiplier.Value);
            float speed = _smoothedHorizontalSpeed < PushAnimatorStillSpeed
                ? 0f
                : Mathf.Clamp01(_smoothedHorizontalSpeed / walkReference);
            _pushBodyAnimator.speed = speed;
        }

        private float ComputeLocalSlopeSpeedScale(PlayerControllerB player)
        {
            if (player == null)
                return 1f;

            float input = player.moveInputVector.y;
            if (Mathf.Abs(input) < 0.05f)
                return 1f;

            Transform yawTransform = player.thisPlayerBody != null ? player.thisPlayerBody : player.transform;
            Vector3 direction = yawTransform != null ? yawTransform.forward * Mathf.Sign(input) : player.transform.forward * Mathf.Sign(input);
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f)
                return 1f;

            if (!PayloadCartGroundSampler.TrySampleCartGround(transform, _groundSampleState, out PayloadCartGroundSampler.GroundSample ground))
                return 1f;

            float verticalAlongDirection = ground.VerticalGradeAlong(direction.normalized);
            if (verticalAlongDirection <= 0.02f)
                return 1f;

            float slopeAngle = Mathf.Abs(ground.SignedSlopeAngleAlong(direction.normalized));
            float fullSlowdownGrade = Mathf.Sin(UphillFullSlowdownAngle * Mathf.Deg2Rad);
            float uphill01 = Mathf.Clamp01(verticalAlongDirection / Mathf.Max(0.01f, fullSlowdownGrade));
            float scale = Mathf.Lerp(1f, RiskSettings.UphillMinimumSpeedMultiplier.Value, uphill01);
            if (!_uphillSlopeLogged)
            {
                _uphillSlopeLogged = true;
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.Payload.Slope] Uphill push slowdown engaged: slope={slopeAngle:0.#}deg, " +
                    $"grade={verticalAlongDirection:0.###}, speedScale={scale:0.###}, " +
                    $"cartPitch={ground.SignedPitchDegrees:0.#}deg, cartRoll={ground.SignedRollDegrees:0.#}deg, " +
                    $"freshHits={ground.FreshHitCount}.");
            }
            return scale;
        }

        private static float ComputeLocalInputSpeedScale(PlayerControllerB player)
        {
            if (player == null)
                return 1f;

            return player.moveInputVector.y < -0.05f ? RiskSettings.ReverseInputMultiplier.Value : 1f;
        }

        private static void ShowPayloadControlsTipOnce()
        {
            if (s_payloadControlsTipShown)
                return;

            s_payloadControlsTipShown = true;
            HUDManager.Instance?.DisplayTip("Payload controls", "W/S push/pull, A/D steer, mouse camera", false);
        }

        private void ApplyPushLeanImpulseForSpeedDelta(float speedDelta)
        {
            if (Mathf.Abs(speedDelta) < PushLeanImpulseDeltaThreshold)
                return;

            _pushLeanImpulse = AccumulateLeanImpulse(_pushLeanImpulse, speedDelta);
            if (!_pushLeanImpulseLogged)
            {
                _pushLeanImpulseLogged = true;
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.Payload.Juice] Player lean impulse applied: " +
                    $"speedDelta={speedDelta:0.##}m/s, " +
                    $"impulse={(speedDelta > 0f ? PushLeanStartImpulseDegrees : PushLeanStopImpulseDegrees):0.#}deg.");
            }
        }

        private void UpdatePushLeanImpulse(float dt)
        {
            _pushLeanImpulse = DecayLeanImpulse(_pushLeanImpulse, ref _pushLeanImpulseVelocity, dt);
        }

        /// <summary>Shared start/stop lean kick, used by both the local and the remote presentation (#441).</summary>
        private static float AccumulateLeanImpulse(float current, float speedDelta)
        {
            if (Mathf.Abs(speedDelta) < PushLeanImpulseDeltaThreshold)
                return current;

            float impulse = speedDelta > 0f ? PushLeanStartImpulseDegrees : PushLeanStopImpulseDegrees;
            return Mathf.Clamp(current + impulse, -10f, 10f);
        }

        /// <summary>Shared lean-impulse relaxation, used by both the local and the remote presentation (#441).</summary>
        private static float DecayLeanImpulse(float current, ref float velocity, float dt)
        {
            current = Mathf.SmoothDamp(
                current,
                0f,
                ref velocity,
                PushLeanImpulseSmoothTime,
                Mathf.Infinity,
                Mathf.Max(0.0001f, dt));
            return Mathf.Abs(current) < 0.02f ? 0f : current;
        }

        private bool TryTriggerRunawayIfDescending(PlayerControllerB pusher, Vector3 target, Quaternion targetRotation)
        {
            if (ContractsBootstrap.PayloadBalance.RunawayEnabled.Value == false)
                return false;
            if (_runawayActive || _delivered.Value || pusher == null)
                return false;

            Vector3 movement = pusher.thisController != null ? pusher.thisController.velocity : Vector3.zero;
            if (movement.sqrMagnitude < 0.04f && _serverLastHaulPositionValid)
                movement = target - _serverLastHaulPosition;
            movement.y = 0f;
            if (movement.sqrMagnitude < 0.04f)
                return false;

            Vector3 movementDirection = movement.normalized;
            if (!PayloadCartGroundSampler.TrySampleCartGround(transform, target, targetRotation, _groundSampleState, out PayloadCartGroundSampler.GroundSample ground))
                return false;

            float verticalAlongDirection = ground.VerticalGradeAlong(movementDirection);
            float slopeAngle = Mathf.Abs(ground.SignedSlopeAngleAlong(movementDirection));
            if (verticalAlongDirection < -0.02f && !_downhillSlopeLogged)
            {
                _downhillSlopeLogged = true;
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.Payload.Slope] Downhill push detected: slope={slopeAngle:0.#}deg, " +
                    $"grade={verticalAlongDirection:0.###}, runawayThreshold={RunawaySlopeAngle:0.#}deg, " +
                    $"cartPitch={ground.SignedPitchDegrees:0.#}deg, cartRoll={ground.SignedRollDegrees:0.#}deg, " +
                    $"freshHits={ground.FreshHitCount}.");
            }

            if (slopeAngle < RunawaySlopeAngle || verticalAlongDirection > -0.12f)
                return false;

            TriggerRunawayServer(movementDirection, slopeAngle, verticalAlongDirection, ground.DownhillDirection);
            return true;
        }

        private void TriggerRunawayServer(Vector3 movementDirection, float slopeAngle, float downhillGrade, Vector3 downhillDirection)
        {
            if (!IsServer || _runawayActive)
                return;

            ContractsBootstrap.Log?.LogWarning(
                $"[MoonContracts.Payload.Slope] Runaway cart triggered: slope={slopeAngle:0.#}deg, grade={downhillGrade:0.###}, " +
                $"downhill={downhillDirection}, direction={movementDirection}.");
            ShowPayloadTipClientRpc("Payload runaway", "The cart broke loose on the slope!", true);
            PlayPayloadRunawayClientRpc(transform.position);
            if (IsAttached)
                DetachServer();

            _runawayActive = true;
            if (_runawayCoroutine != null)
                StopCoroutine(_runawayCoroutine);
            _runawayCoroutine = StartCoroutine(RunawayCartServer(movementDirection));
        }

        private System.Collections.IEnumerator RunawayCartServer(Vector3 initialDirection)
        {
            Vector3 direction = initialDirection;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f)
                direction = transform.forward;
            direction.Normalize();

            float speed = 1.8f;
            float startTime = Time.time;
            float nextNoiseAt = 0f;
            string stopReason = "timeout";

            while (!_delivered.Value && !IsAttached && Time.time - startTime < RunawayMaxSeconds)
            {
                float dt = Mathf.Max(Time.deltaTime, 0.0001f);
                if (!PayloadCartGroundSampler.TrySampleCartGround(transform, _groundSampleState, out PayloadCartGroundSampler.GroundSample ground)
                    || ground.FreshHitCount == 0)
                {
                    stopReason = "lost ground";
                    break;
                }

                float slopeAngle = ground.SlopeAngleDegrees;
                Vector3 downhill = ground.DownhillDirection;
                if (downhill.sqrMagnitude < 0.0001f || (slopeAngle < RunawayStopSlopeAngle && Time.time - startTime > 0.4f))
                {
                    stopReason = $"slope flattened ({slopeAngle:0.#}deg)";
                    break;
                }

                downhill.Normalize();
                float steer = 1f - Mathf.Exp(-8f * dt);
                direction = Vector3.Slerp(direction, downhill, steer);
                direction.y = 0f;
                if (direction.sqrMagnitude < 0.0001f)
                    direction = downhill;
                direction.Normalize();

                speed = Mathf.MoveTowards(speed, RunawayMaxSpeed, RunawayAcceleration * dt);
                float distance = speed * dt;
                if (TryFindRunawayObstacle(direction, distance + 0.35f, out RaycastHit obstacle))
                {
                    stopReason = $"hit obstacle '{(obstacle.collider != null ? obstacle.collider.name : "unknown")}'";
                    break;
                }

                Vector3 next = transform.position + direction * distance;
                Quaternion rotation = Quaternion.LookRotation(-direction, Vector3.up);
                if (PayloadCartGroundSampler.TrySampleCartGround(transform, next, rotation, _groundSampleState, out PayloadCartGroundSampler.GroundSample nextGround)
                    && nextGround.FreshHitCount > 0)
                {
                    next.y = nextGround.AverageY + FollowHeight;
                }

                transform.SetPositionAndRotation(next, rotation);

                if (RoundManager.Instance != null && Time.time >= nextNoiseAt)
                {
                    nextNoiseAt = Time.time + 0.35f;
                    RoundManager.Instance.PlayAudibleNoise(transform.position, 18f, 0.65f);
                }

                yield return null;
            }

            _runawayActive = false;
            _runawayCoroutine = null;
            _serverLastHaulPositionValid = false;
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Payload.Slope] Runaway cart stopped: {stopReason}, pos={transform.position}.");
        }

        private bool TryFindRunawayObstacle(Vector3 direction, float distance, out RaycastHit hit)
        {
            hit = default;
            Vector3 origin = transform.position + Vector3.up * RunawayObstacleProbeHeight;
            int mask = StartOfRound.Instance != null ? StartOfRound.Instance.collidersAndRoomMaskAndDefault : Physics.DefaultRaycastLayers;
            RaycastHit[] hits = Physics.RaycastAll(origin, direction, distance, mask, QueryTriggerInteraction.Ignore);
            float bestDistance = float.MaxValue;
            bool found = false;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider collider = hits[i].collider;
                if (collider == null || collider.transform == transform || collider.transform.IsChildOf(transform))
                    continue;
                if (hits[i].distance < bestDistance)
                {
                    hit = hits[i];
                    bestDistance = hits[i].distance;
                    found = true;
                }
            }

            return found;
        }

        private void LogPusherFactoryTransition(PlayerControllerB pusher)
        {
            if (pusher == null)
                return;

            if (!_factoryStateKnown)
            {
                _factoryStateKnown = true;
                _lastPusherInsideFactory = pusher.isInsideFactory;
                return;
            }

            if (_lastPusherInsideFactory == pusher.isInsideFactory)
                return;

            _lastPusherInsideFactory = pusher.isInsideFactory;
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Payload] Attached pusher factory state changed: isInsideFactory={pusher.isInsideFactory}, " +
                $"outsideLatched={_outside.Value}. Re-entry is allowed; delivery latch remains one-way by contract design.");
        }

        [ClientRpc]
        private void ShowPayloadTipClientRpc(string title, string body, bool warning)
        {
            HUDManager.Instance?.DisplayTip(title, body, warning);
        }

        private void EnsureGripAnchors()
        {
            Transform parent = _handleGrab != null ? _handleGrab : transform;
            _leftGripAnchor = EnsureGripAnchor(_leftGripAnchor, parent, "PayloadPush_LeftGripAnchor", -GripHalfWidth);
            _rightGripAnchor = EnsureGripAnchor(_rightGripAnchor, parent, "PayloadPush_RightGripAnchor", GripHalfWidth);
        }

        private static Transform EnsureGripAnchor(Transform current, Transform parent, string name, float localX)
        {
            if (parent == null)
                return current;

            if (current == null || current.parent != parent)
            {
                Transform existing = parent.Find(name);
                current = existing != null ? existing : new GameObject(name).transform;
                current.SetParent(parent, worldPositionStays: false);
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Payload] Created/resolved grip anchor '{name}' under '{parent.name}'.");
            }

            current.localPosition = new Vector3(localX, 0f, 0f);
            current.localRotation = Quaternion.identity;
            current.localScale = Vector3.one;
            return current;
        }

        internal static bool IsLocalPlayerPushingPayload(PlayerControllerB player)
        {
            PayloadCartController cart = LocalAttachedCart;
            if (cart == null || !cart._localPushActive || player == null)
                return false;

            PlayerControllerB local = LocalPlayer();
            return local != null && player == local && cart.IsAttachedToLocalPlayer;
        }

        /// <summary>
        /// Observer-side push presentation for a REMOTE pusher (#441). Same presentation code as the local
        /// push — the grip anchors under HandleGrab, <see cref="PushBodyRig"/>'s two-arm IK and spine lean —
        /// but driven purely off what this machine observes: the replicated cart transform (NetworkTransform,
        /// #434) and the remote player's replicated body pose. It never touches input, steering, movement
        /// speed, the camera or any NetworkVariable, so it cannot desync anything; the worst case is a body
        /// pose that lags the cart by the interpolation window. No prediction is applied.
        /// </summary>
        private sealed class RemotePushPresentation
        {
            private const float PendingResolveWarnSeconds = 3f;

            private ulong _clientId = NoPlayer;
            private PlayerControllerB _player;
            private PushBodyRig _rig;
            private Vector3 _lastPosition;
            private bool _lastPositionValid;
            private float _lastInstantSpeed;
            private float _leanImpulse;
            private float _leanImpulseVelocity;
            private float _beginTime;
            private bool _resolveWarned;
            private bool _poseStartLogged;

            /// <summary>Client id this presentation is armed for, or <see cref="NoPlayer"/> when idle.</summary>
            internal ulong ClientId => _clientId;

            internal void Begin(ulong clientId)
            {
                if (_clientId != NoPlayer && _clientId != clientId)
                    Stop("pusher handed the cart to another player");

                _clientId = clientId;
                _beginTime = Time.time;
                _resolveWarned = false;
                _poseStartLogged = false;
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.Payload] Remote push presentation armed for playerClientId={clientId}.");
            }

            internal void Stop(string reason)
            {
                if (_clientId == NoPlayer)
                {
                    Reset();
                    return;
                }

                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.Payload] Remote push presentation stopped for playerClientId={_clientId} ({reason}).");
                Reset();
            }

            private void Reset()
            {
                _clientId = NoPlayer;
                _player = null;
                _rig = null;
                _lastPositionValid = false;
                _lastInstantSpeed = 0f;
                _leanImpulse = 0f;
                _leanImpulseVelocity = 0f;
                _resolveWarned = false;
                _poseStartLogged = false;
                // Nothing to restore: the IK writes bone rotations every LateUpdate and never caches
                // originals, so the vanilla animator owns the body again from the next frame on.
            }

            internal void LateApply(PayloadCartController cart)
            {
                if (_clientId == NoPlayer || cart == null)
                    return;

                if (!TryResolvePlayer())
                    return;

                cart.EnsureGripAnchors();
                if (_rig == null || !_rig.IsFor(_player))
                {
                    _rig = PushBodyRig.Resolve(_player, PushLeanDegrees, verboseLog: false);
                    _lastPositionValid = false;
                }

                UpdateObservedLean();
                _rig.ApplyLate(_player, cart._leftGripAnchor, cart._rightGripAnchor, _leanImpulse);

                if (!_poseStartLogged)
                {
                    _poseStartLogged = true;
                    ContractsBootstrap.Log?.LogInfo(
                        $"[MoonContracts.Payload] Remote push presentation started for playerClientId={_clientId}: " +
                        $"usableArms={_rig.HasUsableArms}, cart={cart.NetworkObjectId}, " +
                        $"grips=({cart._leftGripAnchor?.name},{cart._rightGripAnchor?.name}).");
                }
            }

            /// <summary>
            /// Resolve (and keep validating) the target body. A missing PlayerControllerB is treated as
            /// "not ready yet" — a client that spawns the cart mid-push may not have the player list
            /// populated on the same frame — while a resolved but dead/uncontrolled/disconnected player
            /// tears the presentation down. The server drops the attachment for those cases too, but this
            /// peer must not pose a corpse in the frames before that write lands.
            /// </summary>
            private bool TryResolvePlayer()
            {
                if (_player == null || _player.actualClientId != _clientId)
                {
                    _player = FindPlayer(_clientId);
                    _rig = null;
                    if (_player == null)
                    {
                        if (!_resolveWarned && Time.time - _beginTime > PendingResolveWarnSeconds)
                        {
                            _resolveWarned = true;
                            ContractsBootstrap.Log?.LogWarning(
                                $"[MoonContracts.Payload] Remote push presentation still cannot resolve playerClientId={_clientId} " +
                                $"after {PendingResolveWarnSeconds:0.#}s; body pose stays vanilla for this observer.");
                        }
                        return false;
                    }
                }

                PlayerControllerB local = LocalPlayer();
                if ((local != null && _player == local) || _player.IsOwner)
                {
                    // The local pusher runs BeginLocalPush (first-person handling, camera, input) instead.
                    // IsOwner is the backstop for the frames where LocalPlayer() is not resolvable yet.
                    Stop("target resolved to the local player");
                    return false;
                }

                if (_player.isPlayerDead || !_player.isPlayerControlled || _player.disconnectedMidGame)
                {
                    Stop($"target invalid (dead={_player.isPlayerDead}, controlled={_player.isPlayerControlled}, " +
                        $"disconnected={_player.disconnectedMidGame})");
                    return false;
                }

                return true;
            }

            /// <summary>
            /// Same start/stop lean kick the pusher sees, derived from the remote body's observed horizontal
            /// speed. The animator speed override is deliberately NOT mirrored: vanilla already drives a
            /// remote player's walk cycle from replicated movement, and scaling it again would double-slow it.
            /// </summary>
            private void UpdateObservedLean()
            {
                float dt = Mathf.Max(Time.deltaTime, 0.0001f);
                Vector3 position = _player.transform.position;
                float instantSpeed = 0f;
                if (_lastPositionValid)
                {
                    Vector3 delta = position - _lastPosition;
                    delta.y = 0f;
                    instantSpeed = delta.magnitude / dt;
                }

                _lastPosition = position;
                _lastPositionValid = true;
                _leanImpulse = AccumulateLeanImpulse(_leanImpulse, instantSpeed - _lastInstantSpeed);
                _lastInstantSpeed = instantSpeed;
                _leanImpulse = DecayLeanImpulse(_leanImpulse, ref _leanImpulseVelocity, dt);
            }
        }

        private sealed class PushBodyRig
        {
            private readonly PlayerControllerB _player;
            private readonly ArmRig _leftArm;
            private readonly ArmRig _rightArm;
            private readonly Transform[] _spineBones;
            private readonly float _leanDegrees;
            private bool _solveLogged;

            private PushBodyRig(PlayerControllerB player, ArmRig leftArm, ArmRig rightArm, Transform[] spineBones, float leanDegrees)
            {
                _player = player;
                _leftArm = leftArm;
                _rightArm = rightArm;
                _spineBones = spineBones ?? new Transform[0];
                _leanDegrees = leanDegrees;
            }

            internal bool IsFor(PlayerControllerB player)
            {
                return player != null && player == _player;
            }

            /// <summary>At least one arm chain resolved, so the IK solve can actually reach a grip.</summary>
            internal bool HasUsableArms => _leftArm.IsUsable || _rightArm.IsUsable;

            /// <summary>
            /// Resolve the two-arm IK chains + spine lean bones for ANY player's third-person body.
            /// <paramref name="verboseLog"/> gates the one-shot hierarchy/bone dumps: the local attach keeps
            /// them, the observer-side remote presentation (#441) only logs the summary line so a lobby of
            /// observers does not each dump 512 transforms per grab.
            /// </summary>
            internal static PushBodyRig Resolve(PlayerControllerB player, float leanDegrees, bool verboseLog = true)
            {
                Transform bodyRoot = FindThirdPersonBodyRoot(player);
                if (bodyRoot == null)
                {
                    ContractsBootstrap.Log?.LogWarning("[MoonContracts.Payload.IK] Could not find third-person ScavengerModel body root; push IK disabled for this attach.");
                    return new PushBodyRig(player, ArmRig.Empty, ArmRig.Empty, new Transform[0], leanDegrees);
                }

                Transform rigRoot = FindMetarig(bodyRoot) ?? bodyRoot;
                if (verboseLog)
                    LogHierarchy(bodyRoot);

                Transform[] bones = rigRoot.GetComponentsInChildren<Transform>(includeInactive: true);
                ArmRig left = ArmRig.Resolve(bones, ArmSide.Left);
                ArmRig right = ArmRig.Resolve(bones, ArmSide.Right);
                Transform[] spine = ResolveSpineBones(bones);

                if (verboseLog)
                {
                    LogArm("left", left);
                    LogArm("right", right);
                    ContractsBootstrap.Log?.LogInfo(
                        "[MoonContracts.Payload.IK] Spine lean bones: " +
                        (spine.Length > 0 ? string.Join(", ", TransformNames(spine)) : "none matched"));
                }
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.Payload.IK] IK resolve summary: playerClientId={(player != null ? player.actualClientId.ToString() : "none")}, " +
                    $"root='{bodyRoot.name}', metarig='{rigRoot.name}', " +
                    $"leftUsable={left.IsUsable}, rightUsable={right.IsUsable}, leanDegrees={leanDegrees:0.##}, verbose={verboseLog}.");

                return new PushBodyRig(player, left, right, spine, leanDegrees);
            }

            internal void ApplyLate(PlayerControllerB player, Transform leftGrip, Transform rightGrip, float extraLeanDegrees)
            {
                if (player == null || player != _player)
                    return;

                ApplyLean(player, extraLeanDegrees);
                bool leftOk = SolveArm(_leftArm, leftGrip, player, -1f);
                bool rightOk = SolveArm(_rightArm, rightGrip, player, 1f);

                if (!_solveLogged)
                {
                    _solveLogged = true;
                    ContractsBootstrap.Log?.LogInfo(
                        $"[MoonContracts.Payload.IK] First LateUpdate solve: leftOk={leftOk}, rightOk={rightOk}, " +
                        $"leftGrip={(leftGrip != null ? leftGrip.position.ToString("F3") : "null")}, " +
                        $"rightGrip={(rightGrip != null ? rightGrip.position.ToString("F3") : "null")}.");
                }
            }

            private void ApplyLean(PlayerControllerB player, float extraLeanDegrees)
            {
                float totalLean = _leanDegrees + extraLeanDegrees;
                if (_spineBones.Length == 0 || Mathf.Abs(totalLean) < 0.01f)
                    return;

                Vector3 axis = player.transform.right;
                if (axis.sqrMagnitude < 0.0001f)
                    axis = Vector3.right;

                Quaternion lean = Quaternion.AngleAxis(totalLean / _spineBones.Length, axis.normalized);
                for (int i = 0; i < _spineBones.Length; i++)
                {
                    Transform spine = _spineBones[i];
                    if (spine != null)
                        spine.rotation = lean * spine.rotation;
                }
            }

            private static bool SolveArm(ArmRig arm, Transform grip, PlayerControllerB player, float sideSign)
            {
                if (arm == null || !arm.IsUsable || grip == null)
                    return false;

                Transform upper = arm.UpperArm;
                Transform forearm = arm.Forearm;
                Transform hand = arm.Hand;

                Vector3 shoulderPos = upper.position;
                Vector3 elbowPos = forearm.position;
                Vector3 handPos = hand.position;
                float upperLen = Vector3.Distance(shoulderPos, elbowPos);
                float foreLen = Vector3.Distance(elbowPos, handPos);
                if (upperLen < 0.01f || foreLen < 0.01f)
                    return false;

                Vector3 targetPos = grip.position;
                Vector3 toTarget = targetPos - shoulderPos;
                float targetDist = toTarget.magnitude;
                if (targetDist < 0.001f)
                    return false;

                Vector3 targetDir = toTarget / targetDist;
                float maxReach = Mathf.Max(0.01f, upperLen + foreLen - 0.001f);
                float minReach = Mathf.Max(0.001f, Mathf.Abs(upperLen - foreLen) + 0.001f);
                float solveDist = Mathf.Clamp(targetDist, minReach, maxReach);
                Vector3 solveTarget = shoulderPos + targetDir * solveDist;

                Vector3 pole = Vector3.ProjectOnPlane(elbowPos - shoulderPos, targetDir);
                if (pole.sqrMagnitude < 0.0001f)
                {
                    Vector3 playerSide = player != null ? player.transform.right * sideSign : Vector3.right * sideSign;
                    pole = Vector3.ProjectOnPlane(playerSide, targetDir);
                }
                if (pole.sqrMagnitude < 0.0001f)
                    pole = Vector3.Cross(targetDir, Vector3.up);
                if (pole.sqrMagnitude < 0.0001f)
                    pole = Vector3.Cross(targetDir, Vector3.forward);
                pole.Normalize();

                float along = (upperLen * upperLen - foreLen * foreLen + solveDist * solveDist) / (2f * solveDist);
                float heightSq = Mathf.Max(0f, upperLen * upperLen - along * along);
                Vector3 desiredElbow = shoulderPos + targetDir * along + pole * Mathf.Sqrt(heightSq);

                Vector3 currentUpperDir = elbowPos - shoulderPos;
                Vector3 desiredUpperDir = desiredElbow - shoulderPos;
                if (currentUpperDir.sqrMagnitude > 0.0001f && desiredUpperDir.sqrMagnitude > 0.0001f)
                    upper.rotation = Quaternion.FromToRotation(currentUpperDir, desiredUpperDir) * upper.rotation;

                Vector3 currentForeDir = hand.position - forearm.position;
                Vector3 desiredForeDir = solveTarget - forearm.position;
                if (currentForeDir.sqrMagnitude > 0.0001f && desiredForeDir.sqrMagnitude > 0.0001f)
                    forearm.rotation = Quaternion.FromToRotation(currentForeDir, desiredForeDir) * forearm.rotation;

                hand.rotation = grip.rotation;
                return Vector3.Distance(hand.position, targetPos) <= 0.12f;
            }

            private static Transform FindThirdPersonBodyRoot(PlayerControllerB player)
            {
                if (player == null)
                    return null;

                Transform root = FindDeep(player.transform, t =>
                    string.Equals(t.name, "ScavengerModel", System.StringComparison.OrdinalIgnoreCase)
                    && !IsFirstPersonArmsName(t.name));
                if (root != null)
                    return root;

                Transform animatorRoot = player.playerBodyAnimator != null ? player.playerBodyAnimator.transform : null;
                if (animatorRoot != null && !IsFirstPersonArmsName(animatorRoot.name))
                    return animatorRoot;

                return null;
            }

            private static Transform FindMetarig(Transform bodyRoot)
            {
                return FindDeep(bodyRoot, t =>
                    t != null
                    && t.name != null
                    && t.name.IndexOf("metarig", System.StringComparison.OrdinalIgnoreCase) >= 0
                    && !IsFirstPersonArmsName(t.name));
            }

            private static Transform FindDeep(Transform root, System.Func<Transform, bool> predicate)
            {
                if (root == null || predicate == null)
                    return null;
                if (predicate(root))
                    return root;

                for (int i = 0; i < root.childCount; i++)
                {
                    Transform found = FindDeep(root.GetChild(i), predicate);
                    if (found != null)
                        return found;
                }

                return null;
            }

            private static void LogHierarchy(Transform root)
            {
                var sb = new StringBuilder(4096);
                sb.AppendLine($"[MoonContracts.Payload.IK] Third-person body hierarchy under '{root.name}':");
                AppendHierarchy(root, sb, 0, 0, 512);
                ContractsBootstrap.Log?.LogInfo(sb.ToString());
            }

            private static int AppendHierarchy(Transform t, StringBuilder sb, int depth, int count, int limit)
            {
                if (t == null || count >= limit)
                    return count;

                sb.Append(' ', depth * 2);
                sb.AppendLine(t.name);
                count++;
                for (int i = 0; i < t.childCount && count < limit; i++)
                    count = AppendHierarchy(t.GetChild(i), sb, depth + 1, count, limit);
                if (depth == 0 && count >= limit)
                    sb.AppendLine("... hierarchy dump truncated at 512 transforms ...");
                return count;
            }

            private static Transform[] ResolveSpineBones(Transform[] bones)
            {
                var matches = new List<Transform>();
                for (int i = 0; i < bones.Length; i++)
                {
                    Transform t = bones[i];
                    if (t == null || string.IsNullOrEmpty(t.name))
                        continue;

                    string name = Normalize(t.name);
                    if (name.Contains("spine") || name.Contains("chest") || name.Contains("torso"))
                    {
                        if (!IsFirstPersonArmsName(t.name))
                            matches.Add(t);
                    }
                }

                if (matches.Count > 3)
                    matches.RemoveRange(3, matches.Count - 3);
                return matches.ToArray();
            }

            private static void LogArm(string label, ArmRig arm)
            {
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.Payload.IK] {label} arm matches: " +
                    $"shoulder={arm.ShoulderMatch}, upper={arm.UpperArmMatch}, forearm={arm.ForearmMatch}, hand={arm.HandMatch}.");
            }

            private static string[] TransformNames(Transform[] transforms)
            {
                string[] names = new string[transforms.Length];
                for (int i = 0; i < transforms.Length; i++)
                    names[i] = transforms[i] != null ? transforms[i].name : "null";
                return names;
            }

            private static bool IsFirstPersonArmsName(string name)
            {
                if (string.IsNullOrEmpty(name))
                    return false;

                string lower = name.ToLowerInvariant();
                return lower.Contains("armsonly")
                    || lower.Contains("player-model-arms")
                    || lower.Contains("playermodelarms")
                    || lower.Contains("armsmetarig")
                    || lower.Contains("arms_only");
            }

            private static string Normalize(string name)
            {
                return (name ?? string.Empty)
                    .Replace(" ", string.Empty)
                    .Replace("-", string.Empty)
                    .ToLowerInvariant();
            }

            private enum ArmSide
            {
                Left,
                Right
            }

            private enum BoneRole
            {
                Shoulder,
                UpperArm,
                Forearm,
                Hand
            }

            private sealed class ArmRig
            {
                internal static readonly ArmRig Empty = new ArmRig();

                internal Transform Shoulder;
                internal Transform UpperArm;
                internal Transform Forearm;
                internal Transform Hand;
                internal string ShoulderMatch = "none";
                internal string UpperArmMatch = "none";
                internal string ForearmMatch = "none";
                internal string HandMatch = "none";

                internal bool IsUsable => UpperArm != null && Forearm != null && Hand != null;

                internal static ArmRig Resolve(Transform[] bones, ArmSide side)
                {
                    var rig = new ArmRig();
                    BoneMatch shoulder = FindBestBone(bones, side, BoneRole.Shoulder, null);
                    BoneMatch upper = FindBestBone(bones, side, BoneRole.UpperArm, shoulder.Transform);
                    BoneMatch forearm = FindBestBone(bones, side, BoneRole.Forearm, upper.Transform);
                    BoneMatch hand = FindBestBone(bones, side, BoneRole.Hand, forearm.Transform);

                    rig.Shoulder = shoulder.Transform;
                    rig.UpperArm = upper.Transform;
                    rig.Forearm = forearm.Transform;
                    rig.Hand = hand.Transform;
                    rig.ShoulderMatch = shoulder.Description;
                    rig.UpperArmMatch = upper.Description;
                    rig.ForearmMatch = forearm.Description;
                    rig.HandMatch = hand.Description;
                    return rig;
                }
            }

            private struct BoneMatch
            {
                internal Transform Transform;
                internal string Description;
                internal int Score;
            }

            private static BoneMatch FindBestBone(Transform[] bones, ArmSide side, BoneRole role, Transform preferredAncestor)
            {
                BoneMatch best = new BoneMatch { Description = "none", Score = int.MinValue };
                for (int i = 0; i < bones.Length; i++)
                {
                    Transform t = bones[i];
                    if (t == null || string.IsNullOrEmpty(t.name) || IsFirstPersonArmsName(t.name))
                        continue;

                    if (!TryMatchSide(t.name, side, out string sidePattern))
                        continue;
                    if (!TryMatchRole(t.name, role, out string rolePattern, out int roleScore))
                        continue;

                    int score = roleScore;
                    if (preferredAncestor != null && IsDescendantOf(t, preferredAncestor))
                        score += 100;
                    if (t.name.IndexOf(".L", System.StringComparison.OrdinalIgnoreCase) >= 0
                        || t.name.IndexOf(".R", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        score += 8;
                    }

                    if (score > best.Score)
                    {
                        best.Transform = t;
                        best.Score = score;
                        best.Description = $"{t.name} ({rolePattern} + {sidePattern})";
                    }
                }

                return best;
            }

            private static bool TryMatchRole(string rawName, BoneRole role, out string pattern, out int score)
            {
                string name = Normalize(rawName);
                pattern = null;
                score = 0;

                switch (role)
                {
                    case BoneRole.Shoulder:
                        if (name.Contains("shoulder"))
                        {
                            pattern = "name contains shoulder";
                            score = 60;
                            return true;
                        }
                        if (name.Contains("clavicle"))
                        {
                            pattern = "name contains clavicle";
                            score = 55;
                            return true;
                        }
                        break;

                    case BoneRole.UpperArm:
                        if ((name.Contains("upper") && name.Contains("arm")) || name.Contains("uparm"))
                        {
                            pattern = "upper arm";
                            score = 70;
                            return true;
                        }
                        if (name.Contains("arm") && !name.Contains("fore") && !name.Contains("lower") && !name.Contains("hand"))
                        {
                            pattern = "arm without fore/lower/hand";
                            score = 45;
                            return true;
                        }
                        break;

                    case BoneRole.Forearm:
                        if (name.Contains("forearm"))
                        {
                            pattern = "name contains forearm";
                            score = 70;
                            return true;
                        }
                        if (name.Contains("lower") && name.Contains("arm"))
                        {
                            pattern = "lower arm";
                            score = 65;
                            return true;
                        }
                        break;

                    case BoneRole.Hand:
                        if (name.Contains("hand"))
                        {
                            pattern = "name contains hand";
                            score = 70;
                            return true;
                        }
                        if (name.Contains("wrist"))
                        {
                            pattern = "name contains wrist";
                            score = 55;
                            return true;
                        }
                        break;
                }

                return false;
            }

            private static bool TryMatchSide(string rawName, ArmSide side, out string pattern)
            {
                string name = Normalize(rawName);
                string leftRight = side == ArmSide.Left ? "left" : "right";
                string dot = side == ArmSide.Left ? ".l" : ".r";
                string underscore = side == ArmSide.Left ? "_l" : "_r";
                string suffix = side == ArmSide.Left ? "l" : "r";

                if (name.Contains(leftRight))
                {
                    pattern = $"contains {leftRight}";
                    return true;
                }
                string lower = rawName.ToLowerInvariant();
                if (lower.Contains(dot))
                {
                    pattern = $"contains {dot}";
                    return true;
                }
                if (lower.Contains(underscore))
                {
                    pattern = $"contains {underscore}";
                    return true;
                }
                if (name.EndsWith(suffix, System.StringComparison.Ordinal)
                    && (rawName.EndsWith("." + suffix, System.StringComparison.OrdinalIgnoreCase)
                        || rawName.EndsWith("_" + suffix, System.StringComparison.OrdinalIgnoreCase)
                        || rawName.EndsWith("-" + suffix, System.StringComparison.OrdinalIgnoreCase)))
                {
                    pattern = $"ends with side suffix {suffix}";
                    return true;
                }

                pattern = null;
                return false;
            }

            private static bool IsDescendantOf(Transform child, Transform ancestor)
            {
                Transform current = child;
                while (current != null)
                {
                    if (current == ancestor)
                        return true;
                    current = current.parent;
                }
                return false;
            }
        }

        private void BuildHandleInteractable()
        {
            Transform host = _handleGrab != null ? _handleGrab : transform;
            _handleInteractable = host.GetComponent<PayloadHandleInteractable>();
            if (_handleInteractable == null)
                _handleInteractable = host.gameObject.AddComponent<PayloadHandleInteractable>();
            _handleInteractable.Build(this);
        }

        /// <summary>
        /// Per-client visual upscale (uniform, applied at spawn). See <see cref="VisualScale"/>.
        /// The assignment is absolute and targets the visual CHILD, so it cannot compound when host and
        /// client both run it, and the root scale — the only one NetworkTransform replicates — stays 1.
        /// </summary>
        private void ApplyVisualScale()
        {
            if (VisualScale <= 0f || Mathf.Approximately(VisualScale, 1f))
                return;

            Transform visual = transform.Find("PayloadCart_Visual");
            if (visual == null && transform.childCount > 0)
                visual = transform.GetChild(0);
            if (visual != null)
                visual.localScale = Vector3.one * VisualScale;
        }

        private void SetCartColliderEnabled(bool enabled)
        {
            BoxCollider box = GetComponent<BoxCollider>();
            if (box != null)
                box.enabled = enabled;
        }

        private const float HandleReachDistance = 3.0f;

        private static PlayerControllerB LocalPlayer()
        {
            if (GameNetworkManager.Instance != null && GameNetworkManager.Instance.localPlayerController != null)
                return GameNetworkManager.Instance.localPlayerController;
            return StartOfRound.Instance != null ? StartOfRound.Instance.localPlayerController : null;
        }

        private static PlayerControllerB FindPlayer(ulong clientId)
        {
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null)
                return null;
            for (int i = 0; i < players.Length; i++)
            {
                PlayerControllerB player = players[i];
                if (player != null && player.actualClientId == clientId)
                    return player;
            }
            return null;
        }

        private void ResolveMarkers()
        {
            _handleGrab = FindDeep(transform, HandleGrabChildName);
            _magnetPoint = FindDeep(transform, MagnetPointChildName);
            if (_handleGrab == null)
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Payload] Cart '{name}' is missing a '{HandleGrabChildName}' child transform.");
            if (_magnetPoint == null)
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Payload] Cart '{name}' is missing a '{MagnetPointChildName}' child transform.");
        }

        private static Transform FindDeep(Transform root, string childName)
        {
            if (root == null || string.IsNullOrEmpty(childName))
                return null;

            Transform[] transforms = root.GetComponentsInChildren<Transform>(includeInactive: true);
            for (int i = 0; i < transforms.Length; i++)
            {
                Transform t = transforms[i];
                if (t != null && string.Equals(t.name, childName, System.StringComparison.Ordinal))
                    return t;
            }

            return null;
        }
    }
}
