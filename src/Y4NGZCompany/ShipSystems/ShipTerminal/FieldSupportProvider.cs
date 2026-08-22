using System;
using System.Linq;
using System.Reflection;

using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.ShipTerminal
{
    internal static class FieldSupportProvider
    {
        private static bool _resolved;
        private static MethodInfo _statusMethod;
        private static MethodInfo _manualMethod;
        private static MethodInfo _diagnosticInfoMethod;
        private static MethodInfo _diagnosticSubmitMethod;

        internal static string GetStatusText()
        {
            Resolve();
            return InvokeString(_statusMethod, "Field Support is online. No contract support feed is available.");
        }

        internal static string GetDefuseManualText()
        {
            Resolve();
            return InvokeString(_manualMethod, "Defuse manual unavailable.");
        }

        internal static string GetDefuseDiagnosticInfoText()
        {
            Resolve();
            return InvokeString(_diagnosticInfoMethod, "Defuse diagnostic info unavailable.");
        }

        internal static string SubmitDefuseDiagnostic(
            string familyName,
            string displayName,
            int redCount,
            int blueCount,
            int yellowCount,
            int greenCount,
            int whiteCount,
            int blackCount,
            int totalWires,
            string wireOrderCsv)
        {
            Resolve();
            if (_diagnosticSubmitMethod == null)
                return "DIAGNOSTIC REJECTED\nDefuse diagnostic service unavailable.";

            try
            {
                string value = _diagnosticSubmitMethod.Invoke(null, new object[]
                {
                    familyName,
                    displayName,
                    redCount,
                    blueCount,
                    yellowCount,
                    greenCount,
                    whiteCount,
                    blackCount,
                    totalWires,
                    wireOrderCsv
                }) as string;

                return string.IsNullOrWhiteSpace(value)
                    ? "DIAGNOSTIC REJECTED\nDefuse diagnostic service returned no response."
                    : value;
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning($"[Field Support] Diagnostic submit failed: {e.Message}");
                return "DIAGNOSTIC REJECTED\nDefuse diagnostic service failed.";
            }
        }

        private static void Resolve()
        {
            if (_resolved)
                return;
            _resolved = true;

            try
            {
                var asm = ResolveContractAssembly();
                Type type = asm?.GetType("Y4NGZCompany.Contracts._Shared.MoonContractApi")
                            ?? asm?.GetType("LGUContractHUD.MoonContractApi");
                BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
                _statusMethod = type?.GetMethod("GetFieldSupportStatusText", flags, null, Type.EmptyTypes, null);
                _manualMethod = type?.GetMethod("GetDefuseManualText", flags, null, Type.EmptyTypes, null)
                                ?? type?.GetMethod("GetDeadDropManualText", flags, null, Type.EmptyTypes, null);
                _diagnosticInfoMethod = type?.GetMethod("GetDefuseDiagnosticInfoText", flags, null, Type.EmptyTypes, null);
                _diagnosticSubmitMethod = type?.GetMethod(
                    "SubmitDefuseDiagnostic",
                    flags,
                    null,
                    new[]
                    {
                        typeof(string),
                        typeof(string),
                        typeof(int),
                        typeof(int),
                        typeof(int),
                        typeof(int),
                        typeof(int),
                        typeof(int),
                        typeof(int),
                        typeof(string),
                    },
                    null);

                if (_statusMethod != null)
                    TerminalBootstrap.Log?.LogInfo($"[Field Support] Contract HUD API cached from {asm.GetName().Name}.");
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning($"[Field Support] Could not cache Contract HUD API: {e.Message}");
            }
        }

        private static Assembly ResolveContractAssembly()
        {
            Assembly local = typeof(FieldSupportProvider).Assembly;
            if (local.GetType("Y4NGZCompany.Contracts._Shared.MoonContractApi") != null)
                return local;

            Assembly y4ngz = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "Y4NGZCompany");
            if (y4ngz?.GetType("Y4NGZCompany.Contracts._Shared.MoonContractApi") != null)
                return y4ngz;

            return AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "LGUContractHUD"
                    && a.GetType("LGUContractHUD.MoonContractApi") != null);
        }

        private static string InvokeString(MethodInfo method, string fallback)
        {
            Resolve();
            if (method == null)
                return fallback;

            try
            {
                string value = method.Invoke(null, null) as string;
                return string.IsNullOrWhiteSpace(value) ? fallback : value;
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning($"[Field Support] Query failed: {e.Message}");
                return fallback;
            }
        }
    }
}
