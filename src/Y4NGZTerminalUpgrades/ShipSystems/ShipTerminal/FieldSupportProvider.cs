using System;
using System.Linq;
using System.Reflection;

using Y4NGZCompany.Bootstrap;
using Y4NGZCore.Modules.Objectives;

namespace Y4NGZCompany.ShipSystems.ShipTerminal
{
    internal static class FieldSupportProvider
    {
        private static bool _resolved;
        private static MethodInfo _statusMethod;
        private static MethodInfo _manualMethod;
        private static MethodInfo _diagnosticInfoMethod;
        private static MethodInfo _diagnosticSubmitMethod;

        // #611 task 1.3 (review H2): the Y4NGZ contract feed is a Y4NGZCore capability now.
        // The reflection below survives only for the foreign LGUContractHUD mod, which really
        // is a separate DLL nothing here can reference; the "assembly named Y4NGZCompany" probe
        // that used to lead it is gone, because that name is the monolith's and post-split it
        // matched nothing while looking exactly like "no contract mod is installed".
        internal static string GetStatusText()
        {
            string text = FieldSupport.StatusText;
            if (text.Length > 0)
                return text;

            Resolve();
            return InvokeString(_statusMethod, "Field Support is online. No contract support feed is available.");
        }

        internal static string GetDefuseManualText()
        {
            string text = FieldSupport.ManualText;
            if (text.Length > 0)
                return text;

            Resolve();
            return InvokeString(_manualMethod, "Defuse manual unavailable.");
        }

        internal static string GetDefuseDiagnosticInfoText()
        {
            string text = FieldSupport.DiagnosticInfoText;
            if (text.Length > 0)
                return text;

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
            string answered = FieldSupport.SubmitDiagnostic(new WireDiagnosticRequest(
                familyName,
                displayName,
                redCount,
                blueCount,
                yellowCount,
                greenCount,
                whiteCount,
                blackCount,
                totalWires,
                wireOrderCsv));
            if (!string.IsNullOrWhiteSpace(answered))
                return answered;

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
                Type type = SafeGetType(asm, "LGUContractHUD.MoonContractApi");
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

        /// <summary>
        /// The foreign <c>LGUContractHUD</c> mod's copy of the API, and nothing else.
        ///
        /// <para>The Y4NGZ contract feed no longer comes through here at all — it is a
        /// Y4NGZCore capability, resolved before this is ever reached. The two probes that used
        /// to precede this one are gone: the local-assembly probe cannot succeed once the
        /// terminal and the contracts are different DLLs, and the
        /// <c>GetName().Name == "Y4NGZCompany"</c> scan names the monolith, so after the split
        /// it silently matched nothing and the terminal lost every moon's assignment text with
        /// no exception to notice.</para>
        ///
        /// <para>Matched on the <em>type</em> rather than only the assembly name, so a renamed
        /// or repackaged LGUContractHUD still resolves.</para>
        /// </summary>
        private static Assembly ResolveContractAssembly()
        {
            return AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => SafeGetType(a, "LGUContractHUD.MoonContractApi") != null);
        }

        private static Type SafeGetType(Assembly assembly, string fullName)
        {
            try
            {
                return assembly?.GetType(fullName);
            }
            catch
            {
                // A dynamic or partially-loaded assembly can throw from GetType; it simply is
                // not the one we are looking for.
                return null;
            }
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
