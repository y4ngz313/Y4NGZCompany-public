using System;

namespace Y4NGZCore.Modules.Security
{
    /// <summary>
    /// Consumer facade for <see cref="IMoonSecurityDirectory"/>; never invents an answer. A
    /// throwing publisher cannot reach the caller's render path.
    /// </summary>
    public static class MoonSecurityDirectory
    {
        /// <summary>
        /// <see cref="IMoonSecurityDirectory.TryGet"/>, or false with a default
        /// <paramref name="info"/> when no publisher is registered, the registered service is
        /// not an <see cref="IMoonSecurityDirectory"/>, the publisher does not know the level,
        /// or the publisher throws.
        /// </summary>
        public static bool TryGet(int levelId, out MoonSecurity info)
        {
            info = default;
            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.MoonSecurityDirectory, out IMoonSecurityDirectory directory))
            {
                return false;
            }

            try
            {
                if (directory.TryGet(levelId, out info))
                    return true;
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "moonSecurity.tryGet",
                    $"[MoonSecurity] Lookup failed: {ex.GetType().Name}: {ex.Message}");
            }

            info = default;
            return false;
        }
    }
}
