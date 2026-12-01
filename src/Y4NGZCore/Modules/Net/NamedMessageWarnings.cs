using System;
using Y4NGZCore.Diagnostics;

namespace Y4NGZCore.Modules.Net
{
    /// <summary>
    /// When <see cref="NamedMessageRegistration"/> warns. Its registration is retried every tick,
    /// so each warning is gated; kept engine-free so the off-engine harness executes it.
    /// </summary>
    internal static class NamedMessageWarnings
    {
        /// <summary>A handler with a blank name or no delegate was skipped. Once per session per label and index.</summary>
        internal static void InvalidHandler(string label, int index)
        {
            if (LogGate.Once($"NamedMessages.invalid.{label}#{index}", LogScope.Session))
                ModuleDiagnostics.Warn(
                    $"[NamedMessages] Registration '{label}': handler #{index} has a blank name or no delegate; skipped; check the handler list.");
        }

        /// <summary>Registering threw and is retried next tick. Once per round per label.</summary>
        internal static void RegistrationFailed(string label, Exception ex)
        {
            if (LogGate.Once("NamedMessages.register." + label))
                ModuleDiagnostics.Warn(
                    $"[NamedMessages] Registering '{label}' failed: {ex.GetType().Name}: {ex.Message}; "
                    + "retrying each tick; further failures this round are not logged.");
        }
    }
}
