using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

using Y4NGZCompany.Bootstrap;
namespace Y4NGZCompany.Contracts.Payload
{
    internal static class PayloadPushPatches
    {
        internal const float SteeringMoveDegreesPerSecond = 55f;
        internal const float SteeringPivotDegreesPerSecond = 30f;
        private const float SteeringInputDeadzone = 0.08f;
        private const float SteeringMovingInputThreshold = 0.05f;

        private static Harmony _harmony;
        private static bool _applied;
        private static PlayerControllerB _steerPlayer;
        private static bool _lookLogged;
        private static bool _steeringLogged;
        private static bool _moveClampLogged;

        internal static float LastPayloadSteerInput { get; private set; }

        /// <summary>
        /// Applies the payload control patches. Called once from <see cref="ContractsBootstrap"/> at
        /// plugin init so the PlayerControllerB.Update transpiler is never paid on the Payload
        /// activation frame (#299); the cart-side calls remain as idempotent safety nets.
        /// Both patch bodies early-out unless the local player is pushing a cart, so applying them
        /// unconditionally is behaviour-neutral.
        /// </summary>
        internal static void EnsureApplied()
        {
            if (_applied)
                return;

            _applied = true;
            long patchStart = System.Diagnostics.Stopwatch.GetTimestamp();
            _harmony = new Harmony(ContractsBootstrap.PLUGIN_GUID + ".payloadpush");
            TryPatch(typeof(PayloadMoveInputPatch), "PlayerControllerB.Update moveInputVector no-strafe transpiler");
            TryPatch(typeof(PayloadLookInputPatch), "PlayerControllerB.PlayerLookInput payload look suppression prefix");
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Timing] Payload push patches applied in {ToMilliseconds(System.Diagnostics.Stopwatch.GetTimestamp() - patchStart):0.00}ms.");
        }

        private static double ToMilliseconds(long ticks)
        {
            return ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        }

        internal static void ResetRuntimeState()
        {
            _steerPlayer = null;
            LastPayloadSteerInput = 0f;
            _lookLogged = false;
            _steeringLogged = false;
            _moveClampLogged = false;
        }

        private static void TryPatch(Type patchType, string label)
        {
            try
            {
                _harmony.PatchAll(patchType);
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Payload.Patches] Applied {label}.");
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Payload.Patches] Skipped {label}: {e.GetType().Name}: {e.Message}");
            }
        }

        private static IEnumerable<CodeInstruction> InjectMoveClamp(IEnumerable<CodeInstruction> instructions)
        {
            var codes = new List<CodeInstruction>(instructions);
            FieldInfo moveInputField = AccessTools.Field(typeof(PlayerControllerB), nameof(PlayerControllerB.moveInputVector));
            MethodInfo clampMethod = AccessTools.Method(typeof(PayloadPushPatches), nameof(ClampMoveInputForPayload));
            int injected = 0;

            for (int i = 0; i < codes.Count; i++)
            {
                yield return codes[i];
                if (codes[i].opcode == OpCodes.Stfld && Equals(codes[i].operand, moveInputField))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call, clampMethod);
                    injected++;
                }
            }

            if (injected > 0)
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Payload.Patches] Injected payload no-strafe clamp after {injected} moveInputVector write(s).");
            else
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.Payload.Patches] PlayerControllerB.Update no-strafe transpiler found no moveInputVector writes; strafe clamp inactive.");
        }

        private static void ClampMoveInputForPayload(PlayerControllerB player)
        {
            if (!PayloadCartController.IsLocalPlayerPushingPayload(player))
                return;

            Vector2 input = player.moveInputVector;
            LastPayloadSteerInput = Mathf.Abs(input.x) > 0.001f
                ? Mathf.Clamp(input.x, -1f, 1f)
                : 0f;
            _steerPlayer = player;
            if (Mathf.Abs(input.x) > 0.001f && !_moveClampLogged)
            {
                _moveClampLogged = true;
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Payload.Controls] No-strafe clamp engaged; rawMove={input}.");
            }

            input.x = 0f;
            player.moveInputVector = input;
        }

        private static bool HandlePayloadLook(PlayerControllerB player)
        {
            if (!PayloadCartController.IsLocalPlayerPushingPayload(player))
            {
                if (_steerPlayer == player)
                {
                    _steerPlayer = null;
                    LastPayloadSteerInput = 0f;
                }
                return true;
            }

            if (player == null)
                return true;

            if (ShouldLetVanillaHandleLook(player))
                return true;

            if ((player.quickMenuManager != null && player.quickMenuManager.isMenuOpen)
                || player.inSpecialMenu
                || (StartOfRound.Instance != null && StartOfRound.Instance.newGameIsLoading)
                || player.disableLookInput)
            {
                return false;
            }

            Vector2 look = player.playerActions.Movement.Look.ReadValue<Vector2>() * 0.008f;
            if (IngamePlayerSettings.Instance != null)
            {
                look *= IngamePlayerSettings.Instance.settings.lookSensitivity;
                if (IngamePlayerSettings.Instance.flipCamera)
                    look.x = -look.x;
                if (IngamePlayerSettings.Instance.settings.invertYAxis)
                    look.y *= -1f;
            }

            if (StartOfRound.Instance != null)
                StartOfRound.Instance.playerLookMagnitudeThisFrame = look.magnitude * Time.deltaTime;

            if (!_lookLogged)
            {
                _lookLogged = true;
                ContractsBootstrap.Log?.LogInfo("[MoonContracts.Payload.Controls] Payload look override engaged: mouse drives camera orbit; A/D owns body steering.");
            }

            return false;
        }

        private static bool ShouldLetVanillaHandleLook(PlayerControllerB player)
        {
            if (((!player.IsOwner || !player.isPlayerControlled || (player.IsServer && !player.isHostPlayerObject)) && !player.isTestingPlayer))
                return true;

            if (player.isFreeCamera || player.IsInspectingItem || player.isPlayerDead)
                return true;

            if (player.jetpackControls || player.disablingJetpackControls || player.inShockingMinigame)
                return true;

            if (player.inSpecialInteractAnimation && (player.isClimbingLadder || player.clampLooking || player.inVehicleAnimation))
                return true;

            return false;
        }

        internal static void ApplyPayloadSteering(PlayerControllerB player)
        {
            if (!PayloadCartController.IsLocalPlayerPushingPayload(player) || player == null)
                return;

            if (ShouldLetVanillaHandleLook(player))
                return;

            if ((player.quickMenuManager != null && player.quickMenuManager.isMenuOpen)
                || player.inSpecialMenu
                || (StartOfRound.Instance != null && StartOfRound.Instance.newGameIsLoading)
                || player.disableLookInput)
            {
                LastPayloadSteerInput = 0f;
                return;
            }

            float steer = _steerPlayer == player ? LastPayloadSteerInput : 0f;
            if (Mathf.Abs(steer) < SteeringInputDeadzone)
                return;

            float currentYaw = CurrentYaw(player);
            float forwardInput = Mathf.Abs(player.moveInputVector.y);
            float turnRate = forwardInput > SteeringMovingInputThreshold
                ? SteeringMoveDegreesPerSecond
                : SteeringPivotDegreesPerSecond;
            float nextYaw = Mathf.Repeat(currentYaw + steer * turnRate * Time.deltaTime, 360f);

            SetYaw(player, nextYaw);

            if (player.playerHudUIContainer != null)
            {
                float appliedYaw = Mathf.DeltaAngle(currentYaw, nextYaw);
                player.playerHudUIContainer.Rotate(
                    new Vector3(0f, -appliedYaw / 8f, 0f) * Mathf.Clamp(Time.deltaTime * 15f, 0.02f, 4f));
            }

            if (!_steeringLogged)
            {
                _steeringLogged = true;
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.Payload.Controls] A/D steering engaged: movingRate={SteeringMoveDegreesPerSecond:0.#}deg/s, " +
                    $"pivotRate={SteeringPivotDegreesPerSecond:0.#}deg/s, firstInput={steer:0.##}.");
            }

            SyncPayloadLook(player);
        }

        internal static void SyncPayloadLook(PlayerControllerB player)
        {
            if (player.isTestingPlayer || (player.IsServer && player.playersManager != null && player.playersManager.connectedPlayersAmount < 1))
                return;

            if (player.updatePlayerLookInterval <= 0.05f)
                return;

            player.updatePlayerLookInterval = 0f;
            Transform yawTransform = player.thisPlayerBody != null ? player.thisPlayerBody : player.transform;
            if (player.playersManager != null
                && !player.playersManager.newGameIsLoading
                && Mathf.Abs(player.oldCameraUp + player.previousYRot - (player.cameraUp + yawTransform.eulerAngles.y)) > 1.5f)
            {
                player.UpdatePlayerRotationServerRpc((short)player.cameraUp, (short)yawTransform.localEulerAngles.y);
                player.oldCameraUp = player.cameraUp;
                player.previousYRot = yawTransform.localEulerAngles.y;
            }
        }

        private static float CurrentYaw(PlayerControllerB player)
        {
            Transform yawTransform = player != null && player.thisPlayerBody != null ? player.thisPlayerBody : player?.transform;
            return yawTransform != null ? yawTransform.eulerAngles.y : 0f;
        }

        private static void SetYaw(PlayerControllerB player, float yaw)
        {
            Transform yawTransform = player.thisPlayerBody != null ? player.thisPlayerBody : player.transform;
            Vector3 euler = yawTransform.eulerAngles;
            yawTransform.eulerAngles = new Vector3(euler.x, yaw, euler.z);
        }

        [HarmonyPatch(typeof(PlayerControllerB), "Update")]
        private static class PayloadMoveInputPatch
        {
            [HarmonyTranspiler]
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                return InjectMoveClamp(instructions);
            }
        }

        [HarmonyPatch(typeof(PlayerControllerB), "PlayerLookInput")]
        private static class PayloadLookInputPatch
        {
            [HarmonyPrefix]
            private static bool Prefix(PlayerControllerB __instance)
            {
                return HandlePayloadLook(__instance);
            }
        }
    }
}
