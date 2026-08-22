using System;
using System.Reflection;
using GameNetcodeStuff;
using UnityEngine;

namespace Y4NGZCompany.Escalations.Bundy
{
    internal static class BundyShipSystemsBridge
    {
        private const string ApiTypeName = "Y4NGZCompany.ShipSystems.Layout.ShipSystemsApi, Y4NGZCompany";

        private static Type _apiType;
        private static MethodInfo _tryForceMethod;
        private static MethodInfo _isActiveMethod;
        private static MethodInfo _tryGetDestinationMethod;
        private static MethodInfo _tryGetInterruptTargetMethod;
        private static MethodInfo _shouldReleaseInterruptMethod;
        private static MethodInfo _clearInterruptMethod;
        private static float _nextResolveAttemptAt;

        internal static bool TryForceBatterySabotageTarget(EnemyAI enemy)
        {
            if (!Resolve() || _tryForceMethod == null || enemy == null)
                return false;

            try
            {
                return (bool)_tryForceMethod.Invoke(null, new object[] { enemy });
            }
            catch
            {
                return false;
            }
        }

        internal static bool IsBatterySabotageTargetActive(EnemyAI enemy)
        {
            if (!Resolve() || _isActiveMethod == null || enemy == null)
                return false;

            try
            {
                return (bool)_isActiveMethod.Invoke(null, new object[] { enemy });
            }
            catch
            {
                return false;
            }
        }

        internal static bool TryGetBatterySabotageDestination(EnemyAI enemy, out Vector3 destination)
        {
            destination = Vector3.zero;
            if (!Resolve() || _tryGetDestinationMethod == null || enemy == null)
                return false;

            try
            {
                object[] args = { enemy, destination };
                bool result = (bool)_tryGetDestinationMethod.Invoke(null, args);
                if (result && args[1] is Vector3 value)
                    destination = value;
                return result;
            }
            catch
            {
                return false;
            }
        }

        internal static bool TryGetBatterySabotageInterruptTarget(EnemyAI enemy, out PlayerControllerB player)
        {
            player = null;
            if (!Resolve() || _tryGetInterruptTargetMethod == null || enemy == null)
                return false;

            try
            {
                object[] args = { enemy, player };
                bool result = (bool)_tryGetInterruptTargetMethod.Invoke(null, args);
                if (result)
                    player = args[1] as PlayerControllerB;
                return result && player != null;
            }
            catch
            {
                return false;
            }
        }

        internal static bool ShouldReleaseBatterySabotageInterrupt(EnemyAI enemy, PlayerControllerB player)
        {
            if (!Resolve() || _shouldReleaseInterruptMethod == null || enemy == null || player == null)
                return true;

            try
            {
                return (bool)_shouldReleaseInterruptMethod.Invoke(null, new object[] { enemy, player });
            }
            catch
            {
                return true;
            }
        }

        internal static void ClearBatterySabotageInterrupt(EnemyAI enemy)
        {
            if (!Resolve() || _clearInterruptMethod == null || enemy == null)
                return;

            try
            {
                _clearInterruptMethod.Invoke(null, new object[] { enemy });
            }
            catch
            {
                // ShipSystems is optional from Bundy's perspective.
            }
        }

        private static bool Resolve()
        {
            if (_apiType != null)
                return true;

            if (Time.realtimeSinceStartup < _nextResolveAttemptAt)
                return false;

            _nextResolveAttemptAt = Time.realtimeSinceStartup + 2f;
            _apiType = Type.GetType(ApiTypeName, throwOnError: false);
            if (_apiType == null)
                return false;

            BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
            _tryForceMethod = _apiType.GetMethod("TryForceBatterySabotageTarget", flags);
            _isActiveMethod = _apiType.GetMethod("IsBatterySabotageTargetActive", flags);
            _tryGetDestinationMethod = _apiType.GetMethod("TryGetBatterySabotageDestination", flags);
            _tryGetInterruptTargetMethod = _apiType.GetMethod("TryGetBatterySabotageInterruptTarget", flags);
            _shouldReleaseInterruptMethod = _apiType.GetMethod("ShouldReleaseBatterySabotageInterrupt", flags);
            _clearInterruptMethod = _apiType.GetMethod("ClearBatterySabotageInterrupt", flags);
            return true;
        }
    }
}
