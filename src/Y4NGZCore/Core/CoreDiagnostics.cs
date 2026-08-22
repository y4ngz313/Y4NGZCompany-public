using System;
using BepInEx.Logging;

namespace Y4NGZCore
{
    /// <summary>
    /// The seam the shared placement/facility layer logs and gates through.
    /// Y4NGZCore ships without knowing which plugin loaded it, so consuming
    /// plugins may point <see cref="Log"/> at their own source and register a
    /// verbosity provider. Everything keeps working when nobody registers:
    /// logging falls back to Y4NGZCore's own source and the detailed
    /// placement-reject channel stays off.
    /// </summary>
    public static class CoreDiagnostics
    {
        private static ManualLogSource _log;

        /// <summary>
        /// Log sink for shared facility code. Defaults to Y4NGZCore's plugin
        /// logger, or a dedicated source when the plugin has not awoken yet.
        /// </summary>
        public static ManualLogSource Log
        {
            get
            {
                if (_log != null)
                    return _log;

                _log = CorePlugin.Log ?? BepInEx.Logging.Logger.CreateLogSource(CorePlugin.PluginName);
                return _log;
            }
            set => _log = value;
        }

        /// <summary>
        /// Registered by a consuming plugin that exposes a config toggle for
        /// per-candidate placement reject logging.
        /// </summary>
        public static Func<bool> DetailedPlacementRejectLoggingProvider { get; set; }

        /// <summary>
        /// True when the detailed placement-reject channel is enabled.
        /// </summary>
        public static bool DetailedPlacementRejectLogging
        {
            get
            {
                Func<bool> provider = DetailedPlacementRejectLoggingProvider;
                if (provider == null)
                    return false;

                try
                {
                    return provider();
                }
                catch
                {
                    return false;
                }
            }
        }
    }
}
