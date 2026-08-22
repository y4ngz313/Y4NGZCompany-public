using System;
using System.Reflection;
using UnityEngine;

using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Takeover
{
    internal static class ShipSystemsTakeoverBridge
    {
        private const string ApiTypeName = "Y4NGZCompany.ShipSystems.Layout.ShipSystemsApi, Y4NGZCompany";

        private static Type _apiType;
        private static bool _resolved;
        private static bool _takeoverActive;

        internal static void BeginExternalMonitorTakeover(Texture takeoverTexture)
        {
            if (_takeoverActive) return;
            _takeoverActive = true;
            InvokeTakeoverTexture(takeoverTexture);
        }

        internal static void UpdateExternalMonitorTakeoverTexture(Texture takeoverTexture)
        {
            if (!_takeoverActive || takeoverTexture == null) return;
            InvokeTakeoverTextureUpdate(takeoverTexture);
        }

        internal static void EndExternalMonitorTakeover()
        {
            if (!_takeoverActive) return;
            _takeoverActive = false;
            InvokeNoArgs("EndExternalMonitorTakeover");
        }

        private static void InvokeTakeoverTexture(Texture takeoverTexture)
        {
            try
            {
                Resolve();
                MethodInfo method = _apiType?.GetMethod(
                    "BeginExternalMonitorTakeover",
                    BindingFlags.Public | BindingFlags.Static,
                    binder: null,
                    types: new[] { typeof(Texture) },
                    modifiers: null);
                if (method != null)
                {
                    method.Invoke(null, new object[] { takeoverTexture });
                    return;
                }

                // Compatibility with an older split ShipSystems module: it can
                // still pause its surfaces even though it cannot accept the RT.
                InvokeNoArgs("BeginExternalMonitorTakeover");
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log?.LogWarning(
                    $"[TakeoverManager] ShipSystems texture handoff failed: {ex.Message}");
            }
        }

        private static void InvokeTakeoverTextureUpdate(Texture takeoverTexture)
        {
            try
            {
                Resolve();
                MethodInfo method = _apiType?.GetMethod(
                    "UpdateExternalMonitorTakeoverTexture",
                    BindingFlags.Public | BindingFlags.Static,
                    binder: null,
                    types: new[] { typeof(Texture) },
                    modifiers: null);
                if (method == null)
                {
                    TakeoverBootstrap.Log?.LogWarning(
                        "[TakeoverManager] ShipSystems module has no takeover texture-update API.");
                    return;
                }

                method.Invoke(null, new object[] { takeoverTexture });
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log?.LogWarning(
                    $"[TakeoverManager] ShipSystems texture update failed: {ex.Message}");
            }
        }

        private static void InvokeNoArgs(string methodName)
        {
            try
            {
                Resolve();
                MethodInfo method = _apiType?.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static);
                method?.Invoke(null, Array.Empty<object>());
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log?.LogWarning($"[TakeoverManager] ShipSystems bridge call '{methodName}' failed: {ex.Message}");
            }
        }

        private static void Resolve()
        {
            if (_resolved) return;
            _resolved = true;
            _apiType = Type.GetType(ApiTypeName, throwOnError: false);
        }
    }
}
