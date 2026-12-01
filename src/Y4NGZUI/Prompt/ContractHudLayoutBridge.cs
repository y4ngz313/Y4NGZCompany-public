using System;
using System.Reflection;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// Optional, name-only read of Contracted's reserved prompt-stack edges: the stacked top below every visible item and
    /// the contract card's own reservation. Contract UI stays in Y4NGZCompany; this bridge keeps the centralized prompt
    /// renderer independent of it.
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
        private static Func<float> _getReservedPromptTop;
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

        /// <summary>The first free top-right Y below the contract card alone; 0 while the card reserves none or Contracted is absent.</summary>
        internal static float GetReservedPromptTop()
        {
            Func<float> probe = _getReservedPromptTop;
            if (probe == null)
            {
                TryResolve();
                probe = _getReservedPromptTop;
                if (probe == null)
                    return 0f;
            }

            try
            {
                return Mathf.Max(0f, probe());
            }
            catch
            {
                _getReservedPromptTop = null;
                return 0f;
            }
        }

        private static Func<float> TryResolve()
        {
            if (_resolveAttempts >= MaxResolveAttempts || Time.unscaledTime < _nextResolveAttemptAt)
                return null;

            _resolveAttempts++;
            _nextResolveAttemptAt = Time.unscaledTime + ResolveRetryInterval;

            Type type;
            try
            {
                type = Type.GetType(ExternalTypeName, throwOnError: false);
            }
            catch
            {
                type = null;
            }

            _getStackedPromptTop = Resolve(type, "GetStackedPromptTop");
            _getReservedPromptTop = Resolve(type, "GetReservedPromptTop");
            return _getStackedPromptTop;
        }

        // A static, parameterless float method of the type as a typed delegate; null when it has none or binding fails.
        private static Func<float> Resolve(Type type, string name)
        {
            try
            {
                MethodInfo method = type?.GetMethod(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (method == null
                    || method.ReturnType != typeof(float)
                    || method.GetParameters().Length != 0)
                    return null;

                return (Func<float>)Delegate.CreateDelegate(typeof(Func<float>), method);
            }
            catch
            {
                return null;
            }
        }

        internal static void Reset()
        {
            _getStackedPromptTop = null;
            _getReservedPromptTop = null;
            _resolveAttempts = 0;
            _nextResolveAttemptAt = 0f;
        }
    }
}
