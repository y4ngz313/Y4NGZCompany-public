// The isolated Unity harness compiles the production motor/sampler unchanged. These stand-ins
// replace only game/netcode/presentation services; Unity supplies the real geometry and physics.
using UnityEngine;
namespace Unity.Netcode
{
    public class NetworkBehaviour : MonoBehaviour { public bool IsServer = true; public bool IsSpawned => true; }
    public class ServerRpcAttribute : System.Attribute { public bool RequireOwnership; }
    public struct ServerRpcParams { public ReceiveParams Receive; public struct ReceiveParams { public ulong SenderClientId; } }
}
namespace GameNetcodeStuff
{
    public class PlayerControllerB : MonoBehaviour
    {
        public CharacterController thisController;
        public bool isPlayerDead, inSpecialMenu, disableMoveInput, inSpecialInteractAnimation, isClimbingLadder, isJumping;
        public ulong actualClientId;
        public QuickMenu quickMenuManager;
        public class QuickMenu { public bool isMenuOpen; }
    }
}
// Motion.cs reads the vanilla Move action through Core's binding lookup; no row reads live input.
namespace UnityEngine.InputSystem
{
    public class InputAction { public TValue ReadValue<TValue>() where TValue : struct => default; }
}
namespace Y4NGZCore.Bindings
{
    public static class BindingLabel { public static UnityEngine.InputSystem.InputAction Vanilla(string actionName) => null; }
}
public class EnemyAI : MonoBehaviour { }
public class StartOfRound { public static StartOfRound Instance; public int collidersAndRoomMaskAndDefault = ~0; }
public class RoundManager
{
    public static RoundManager Instance;
    public void PlayAudibleNoise(Vector3 p, float range, float volume) { }
}
namespace Y4NGZCompany.Bootstrap
{
    public static class ContractsBootstrap
    {
        public static LogStub Log = new LogStub();
        public static Balance PayloadBalance = new Balance();
    }
    public class LogStub { public void LogInfo(object text) { Debug.Log(text); } }
    public class Setting<T> { public T Value; public Setting(T value) { Value = value; } }
    public class Balance { public Setting<bool> RunawayEnabled = new Setting<bool>(true); }
    public class Risk
    {
        public Setting<float> PushSpeedMultiplier = new Setting<float>(Y4NGZCompany.Contracts.Payload.PayloadCartMotionMath.DefaultPushSpeedMultiplier);
        public Setting<float> ReverseInputMultiplier = new Setting<float>(Y4NGZCompany.Contracts.Payload.PayloadCartMotionMath.DefaultReverseInputMultiplier);
        public Setting<float> UphillMinimumSpeedMultiplier = new Setting<float>(Y4NGZCompany.Contracts.Payload.PayloadCartMotionMath.DefaultUphillMinimumSpeedMultiplier);
    }
}
namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    // Mirrors BlacksiteObjectivePolicy.cs; Motion.cs passes NoProgress, Delivered and HolderLost.
    internal enum BlacksiteReleaseCause : byte { PlanRefused, NoProgress, Threat, Separated, Stunned, PlayerTook, PortalRefused, Delivered, HolderLost, ApproachRefused }
    // Mirrors BlacksiteDiagnostics.Enabled, the gate Motion.cs puts its unstick lines behind; on, so the harness log shows each nudge and refusal.
    internal static class BlacksiteDiagnostics { internal static bool Enabled = true; }
}
namespace Y4NGZCompany.Contracts.Payload
{
    public static class PayloadContract { public static bool IsFailed; }
    public static class PayloadCartAudio { public static void PlayJoltAt(Vector3 p, float v) { } }
    public partial class PayloadCartController : Unity.Netcode.NetworkBehaviour
    {
        private const float FollowDistance = 1.4f, FollowHeight = .1f, FollowYawOffset = 180f;
        private const float RunawaySlopeAngle = 28f, RunawayMaxSpeed = 7f;
        private readonly PayloadCartGroundSampler.SampleState _groundSampleState = new PayloadCartGroundSampler.SampleState();
        private static Y4NGZCompany.Bootstrap.Risk RiskSettings = new Y4NGZCompany.Bootstrap.Risk();
        public bool IsAttached, IsNpcAttached, IsDelivered, IsFailed;
        public ulong AttachedClientId;
        private bool _deliveryStarted;
        private int _npcElevatorFrame = -10;
        private void DetachServer(string reason) { IsAttached = false; ResetDriveInput(); }
        private void ReleaseNpcPusherServer(Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteReleaseCause cause) { IsNpcAttached = false; }
        private void UpdateServerHaul() { }
        private void UpdateNpcHaul() { }
        // Cart-only fixture. Real soldier coupling is exercised by the native RunPhysicalCoupling check.
        private void StepNpcOperatorServer() { }
        // #940 S11 U1 (orchestrator): Motion.cs:157 calls TickBlacksiteMagnet, which lives in the un-copied .Blacksite.cs partial; the suite did not compile at d492a1e.
        private bool TickBlacksiteMagnet() => false;
        // #1305 H1: FixedUpdate's magnet rule lives in the un-copied PayloadCartController.cs; the pull
        // it sets is driven directly through TestPull.
        private bool TickShipMagnetServer() => false;
        // #1305 H1: FixedUpdate runs a started dock before its terminal return, in the un-copied
        // partial; the dock's own motion (MagnetDock.cs) is copied and driven through TestDock and
        // TestDockStep.
        private readonly object _magnetAttachHost = null;
        private void DockOntoMagnetServer() { }
        public Transform MagnetPoint;
        // #940 S11 U1 (orchestrator): the shared lost-handle grace is declared in the same un-copied partial; Motion.cs:138 reads it.
        internal const float LostHandleGraceSeconds = 1.25f;
        // #874 (orchestrator): the motor's yaw sub-step for an NPC-pushed cart, named in the same
        // un-copied .Blacksite.cs partial and read by Motion.cs.
        private const float NpcPivotStepDegrees = 2f;
        // The Blacksite haul's own speed shares, declared in the same un-copied .Blacksite.cs partial.
        internal const float NpcUphillMinimumSpeedMultiplier = .55f;
        internal static float NpcPushSpeed => PayloadCartMotionMath.WalkReferenceSpeed * .45f;
        // 2026-09-16 (E1, orchestrator): StepCartMotion now turns an NPC-pushed cart about its
        // handle through ResolveNpcPivotRotation, which is declared in the same un-copied
        // .Blacksite.cs partial - the identical breakage TickBlacksiteMagnet above records.
        // Reproduced rather than stubbed to a no-op so this harness still sweeps the pose the
        // production motor actually takes: the same PayloadCartMotionMath.PivotAboutHandle
        // geometry and the same sub-stepped veto. Production vetoes each sub-step with
        // CartPoseClear (ground sample, ledge test and a sweep from the live pose, all of which
        // live in the un-copied partial); the stand-in here is MotionPoseClear, the motion box
        // that Motion.cs itself owns. NpcHandlePosition is the .Blacksite.cs derivation, written
        // out from the three Follow* constants above.
        private Vector3 NpcHandlePosition => transform.position
            - Quaternion.Euler(0, transform.eulerAngles.y - FollowYawOffset, 0) * Vector3.forward * FollowDistance
            - Vector3.up * FollowHeight;
        private Quaternion ResolveNpcPivotRotation(ref Vector3 position, Quaternion from, Quaternion to, float stepDegrees)
        {
            float sweep = Quaternion.Angle(from, to);
            if (sweep < .0001f) return from;
            Vector3 handle = NpcHandlePosition;
            float fromYaw = from.eulerAngles.y;
            Quaternion accepted = from;
            Vector3 acceptedPosition = position;
            // 2026-09-16 (WP2 step 1, orchestrator): production now runs the coarse ladder first and
            // retries at a quarter of the swing ONLY when the coarse pass took nothing AND that
            // quarter is strictly finer than the caller's own sub-step, so a turn that is merely
            // tight is partially accepted instead of vetoed outright while a coarser "retry" can
            // never accept a pose the fine ladder refused. Reproduced here for the same reason the
            // loop itself is: this harness has to sweep the pose the production motor actually takes.
            float coarse = Mathf.Max(.5f, stepDegrees);
            float refined = Mathf.Max(.05f, sweep * .25f);
            int passes = refined < coarse ? 2 : 1;
            for (int pass = 0; pass < passes; pass++)
            {
                float granularity = pass == 0 ? coarse : refined;
                int steps = Mathf.Max(1, Mathf.CeilToInt(sweep / granularity));
                bool refusedOutright = false;
                for (int i = 1; i <= steps; i++)
                {
                    Quaternion candidate = Quaternion.Slerp(from, to, i / (float)steps);
                    PayloadCartMotionMath.PivotAboutHandle(position.x, position.z, handle.x, handle.z,
                        Mathf.DeltaAngle(fromYaw, candidate.eulerAngles.y), out float pivotedX, out float pivotedZ);
                    Vector3 candidatePosition = new Vector3(pivotedX, position.y, pivotedZ);
                    if (!MotionPoseClear(candidatePosition, candidate)) { refusedOutright = i == 1; break; }
                    accepted = candidate; acceptedPosition = candidatePosition;
                }
                if (!refusedOutright) break;
            }
            position = acceptedPosition;
            return accepted;
        }
        private void PlayPayloadRunawayClientRpc(Vector3 p) { }
        // #874 (2026-09-20): the CART half of the coupled haul, driven against the real motor, the
        // real sweep and real colliders.
        //
        // Every term is production: the heading is the route yaw the planner supplies, the speed is
        // PayloadCartMotionMath.CoupledHaulSpeed projected through the alignment the cart will have
        // after this step's turn, and the integrator is StepCartMotion. What this composes is the
        // part of UpdateNpcHaul that reads BlacksiteSoldierAI and the navigator, neither of which
        // this harness links.
        //
        // Reports cart-handle displacement only. It does not prove that a soldier followed it.
        public float TestCoupledHaulTick(float routeYaw)
        {
            Physics.SyncTransforms();
            Vector3 before = NpcHandlePosition;
            _driveRequested = true;
            _driveTurnRate = 55f;
            _driveTargetYaw = routeYaw + FollowYawOffset;
            _driveTargetSpeed = PayloadCartMotionMath.CoupledHaulSpeed(transform.eulerAngles.y, _driveTargetYaw,
                NpcPushSpeed, _driveTurnRate, .02f);
            StepCartMotion(.02f);
            return Vector3.ProjectOnPlane(NpcHandlePosition - before, Vector3.up).magnitude;
        }
        public Vector3 TestHandle() => NpcHandlePosition;
        public void TestTick(float input = 0f, float steer = 0f)
        {
            Physics.SyncTransforms();
            _driveRequested = IsAttached || IsNpcAttached;
            _driveTargetSpeed = input;
            _driveTurnRate = 55f;
            _driveSteer = steer;
            _driveTargetYaw = transform.eulerAngles.y + steer * 55f * .02f;
            StepCartMotion(.02f);
        }
        // #1305 H1: one motor step with the ship magnet pulling an unheld cart along a unit direction,
        // with that many flat metres left to the dock radius.
        public void TestPull(Vector3 direction, float remaining)
        {
            Physics.SyncTransforms();
            _driveRequested = false;
            _magnetPull = direction;
            _magnetPullRemaining = remaining;
            StepCartMotion(.02f);
        }
        // #1305 H1: the swept dock onto a dock pose, started from where the cart stands, and one step of it.
        public void TestDock(Pose dock) => BeginMagnetDock(dock);
        public string TestDockStep()
        {
            Physics.SyncTransforms();
            return StepMagnetDock(.02f).ToString();
        }
        public void TestSubmit(float forward, float steer, ulong sender)
        {
            SubmitCartDriveServerRpc(forward, steer, new Unity.Netcode.ServerRpcParams {
                Receive = new Unity.Netcode.ServerRpcParams.ReceiveParams { SenderClientId = sender } });
        }
        // #1422: the pusher's hop request as the server receives it.
        public void TestHop(ulong sender)
        {
            RequestCartHopServerRpc(new Unity.Netcode.ServerRpcParams {
                Receive = new Unity.Netcode.ServerRpcParams.ReceiveParams { SenderClientId = sender } });
        }
        // #1702: one server motor step with the pusher where the replicated server sees him: on the
        // handle's XZ at the scripted height. This is FixedUpdate's per-step order for a player-held
        // cart (command reset, the pusher's drive and hop sample, then the motor), with a
        // fresh drive command so the input timeout never idles the drive.
        public void TestPushTick(GameNetcodeStuff.PlayerControllerB pusher, float pusherY, float forward = 0f)
        {
            Vector3 handle = DriverHandlePosition;
            pusher.transform.position = new Vector3(handle.x, pusherY, handle.z);
            Physics.SyncTransforms();
            ResetMotorStepCommand();
            if (IsAttached) { TestSubmit(forward, 0f, AttachedClientId); UpdatePlayerDriveServer(pusher); }
            StepCartMotion(.02f);
        }
        public string TestHopPhase() => _hopPhase.ToString();
        // #1702: the owner client's per-frame hop poll, and the cosmetic lift it derives.
        public void TestLocalHop(GameNetcodeStuff.PlayerControllerB player) => UpdateLocalCartHop(player);
        public bool TestOwnerLift(out float lift) => TryGetOwnerHopLift(out lift);
        public Vector2 TestInput() => new Vector2(_driveForward, _driveSteer);
        public void TestStaleDriver(GameNetcodeStuff.PlayerControllerB player)
        {
            _driveReceivedAt = Time.unscaledTime - 1f; _driveRequested = false;
            UpdatePlayerDriveServer(player);
        }
        public void TestDriver(GameNetcodeStuff.PlayerControllerB player) { _driveRequested = false; UpdatePlayerDriveServer(player); }
        public bool TestDriveRequested() => _driveRequested;
        public void TestVelocity(Vector3 velocity) { _motionVelocity = velocity; }
        public Vector3 TestGetVelocity() => _motionVelocity;
        public bool TestGrounded() => _motionGrounded;
        public bool TestCanGrab() => CanGrabMotionServer();
    }
}
