using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GameNetcodeStuff;
using UnityEngine;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts._Shared;
namespace Y4NGZCompany.Escalations._Shared
{
    internal static class ShipPowerEscalationObjectiveState
    {
        private const string ApiTypeName = "Y4NGZCompany.ShipSystems.Layout.ShipSystemsApi, Y4NGZCompany";

        private static Type _apiType;
        private static MethodInfo _isRestoreObjectiveActiveMethod;
        private static MethodInfo _isBatteryBrokenMethod;
        private static MethodInfo _getRestoreRecoveryObjectiveTextMethod;
        private static MethodInfo _isAnyPlayerHoldingRestoreItemMethod;
        private static bool _lookupAttempted;

        private static bool _active;
        private static bool _restoreInProgress;
        private static bool _apparatusRecovered;
        private static bool _restored;

        internal static bool IsActive => _active;
        internal static string ActiveTitle => "POWER FAILURE";

        internal static void ResetRunState()
        {
            _active = false;
            _restoreInProgress = false;
            _apparatusRecovered = false;
            _restored = false;
        }

        internal static void UpdateRuntime()
        {
            if (!TryResolveApi())
                return;

            bool restoreObjectiveActive = InvokeBool(_isRestoreObjectiveActiveMethod);
            bool batteryBroken = InvokeBool(_isBatteryBrokenMethod);
            bool emergencyActive = restoreObjectiveActive || batteryBroken;

            if (emergencyActive)
            {
                if (!_active)
                {
                    _active = true;
                    _apparatusRecovered = false;
                    _restored = false;
                    ContractsBootstrap.Log?.LogInfo("[MoonContracts.ShipPower] Ship power emergency escalation activated.");
                }

                _restoreInProgress = true;
                _apparatusRecovered = _apparatusRecovered || IsAnyPlayerHoldingRestoreItem();
                _restored = false;
                return;
            }

            if (_active && _restoreInProgress)
            {
                _restoreInProgress = false;
                _restored = true;
                ContractsBootstrap.Log?.LogInfo("[MoonContracts.ShipPower] Ship power emergency escalation resolved.");
            }
        }

        internal static List<MoonContractObjective> GetActiveObjectives()
        {
            if (!_active)
                return new List<MoonContractObjective>();

            var objectives = new List<MoonContractObjective>
            {
                // Explicit key: the recovery text comes from the Upgrades API and can vary
                // without a state change, so the identity is pinned here (#520).
                new MoonContractObjective(
                    GetRestoreRecoveryObjectiveText(),
                    _apparatusRecovered || _restored ? 1 : 0,
                    1,
                    key: "shippower.recover")
            };

            if (_apparatusRecovered || _restored)
            {
                objectives.Add(new MoonContractObjective(
                    "Install the battery at the exterior socket",
                    _restored ? 1 : 0,
                    1,
                    key: "shippower.install"));
            }

            return objectives;
        }

        private static bool TryResolveApi()
        {
            if (_apiType != null && _isRestoreObjectiveActiveMethod != null && _isBatteryBrokenMethod != null)
                return true;
            if (_lookupAttempted)
                return false;

            _lookupAttempted = true;
            try
            {
                _apiType = Type.GetType(ApiTypeName, throwOnError: false);
                if (_apiType == null)
                    return false;

                _isRestoreObjectiveActiveMethod = _apiType.GetMethod("IsRestoreObjectiveActive", BindingFlags.Public | BindingFlags.Static);
                _isBatteryBrokenMethod = _apiType.GetMethod("IsBatteryBroken", BindingFlags.Public | BindingFlags.Static);
                _getRestoreRecoveryObjectiveTextMethod = _apiType.GetMethod("GetRestoreRecoveryObjectiveText", BindingFlags.Public | BindingFlags.Static);
                _isAnyPlayerHoldingRestoreItemMethod = _apiType.GetMethod("IsAnyPlayerHoldingRestoreItem", BindingFlags.Public | BindingFlags.Static);
                return _isRestoreObjectiveActiveMethod != null && _isBatteryBrokenMethod != null;
            }
            catch
            {
                return false;
            }
        }

        private static bool InvokeBool(MethodInfo method)
        {
            if (method == null)
                return false;

            try
            {
                return method.Invoke(null, null) is bool value && value;
            }
            catch
            {
                return false;
            }
        }

        private static string GetRestoreRecoveryObjectiveText()
        {
            if (_getRestoreRecoveryObjectiveTextMethod != null)
            {
                try
                {
                    if (_getRestoreRecoveryObjectiveTextMethod.Invoke(null, null) is string text &&
                        !string.IsNullOrWhiteSpace(text))
                        return text;
                }
                catch
                {
                }
            }

            return "Recover the apparatus";
        }

        private static bool IsAnyPlayerHoldingRestoreItem()
        {
            if (_isAnyPlayerHoldingRestoreItemMethod != null)
            {
                try
                {
                    if (_isAnyPlayerHoldingRestoreItemMethod.Invoke(null, null) is bool value)
                        return value;
                }
                catch
                {
                }
            }

            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null)
                return false;

            return players.Any(player =>
                player != null &&
                player.isPlayerControlled &&
                !player.isPlayerDead &&
                player.currentlyHeldObjectServer is LungProp);
        }
    }
}
