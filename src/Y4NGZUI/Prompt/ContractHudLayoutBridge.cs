using System;
using System.Reflection;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// Optional, name-only read of Contracted's reserved prompt-stack edge. Contract UI stays in
    /// Y4NGZCompany; this bridge keeps the centralized prompt renderer independent of it.
    /// </summary>
    internal static class ContractHudLayoutBridge
    {
        private const string ExternalTypeName =
            "Y4NGZCompany.Contracts._Shared.ContractHudLayoutBridge, Y4NGZCompany";

        // Resolution is retried a bounded number of times so a Contracted assembly that loads
        // after the first prompt frame is still picked up, without paying Type.GetType plus a
        // reflected invoke on every frame for the rest of the session when it never loads.
        private const int MaxResolveAttempts = 8;
        private const float ResolveRetryInterval = 2f;

        private static Func<float> _getStackedPromptTop;
        private static int _resolveAttempts;
        private static float _nextResolveAttemptAt;

        internal static float GetStackedPromptTop()
        {
            Func<float> probe = _getStackedPromptTop;
            if (probe == null)
            {
                probe = TryResolve();
                if (probe == null)
                    return 0f;
            }

            try
            {
                // A typed delegate call: no per-frame MethodInfo.Invoke and no boxed return.
                return Mathf.Max(0f, probe());
            }
            catch
            {
                _getStackedPromptTop = null;
                return 0f;
            }
        }

        private static Func<float> TryResolve()
        {
            if (_resolveAttempts >= MaxResolveAttempts || Time.unscaledTime < _nextResolveAttemptAt)
                return null;

            _resolveAttempts++;
            _nextResolveAttemptAt = Time.unscaledTime + ResolveRetryInterval;

            try
            {
                Type type = Type.GetType(ExternalTypeName, throwOnError: false);
                MethodInfo method = type?.GetMethod(
                    "GetStackedPromptTop",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (method == null
                    || method.ReturnType != typeof(float)
                    || method.GetParameters().Length != 0)
                    return null;

                _getStackedPromptTop = (Func<float>)Delegate.CreateDelegate(typeof(Func<float>), method);
            }
            catch
            {
                _getStackedPromptTop = null;
            }

            return _getStackedPromptTop;
        }

        internal static void Reset()
        {
            _getStackedPromptTop = null;
            _resolveAttempts = 0;
            _nextResolveAttemptAt = 0f;
        }
    }
}
