using System;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;

namespace Y4NGZUI
{
    /// <summary>
    /// LCVR finishes its VR initialization in Awake, before Y4NGZUI's soft-dependent Awake.
    /// Its mode is a startup decision: every HUD and visor reader shares this cached result.
    /// This is also the one place that logs a VR session (<see cref="VrLine"/>, once, when the cached answer first
    /// resolves to VR): the HUD theme fallback notice and the visor host stay silent when VR is their cause.
    /// </summary>
    internal static class LcvrSession
    {
        internal const string PluginGuid = "io.daxcess.lcvr";
        internal const string VrLine =
            "LethalCompanyVR is in VR: the Hairline and Immersive HUD themes and visor effects are off; the saved HUD Theme is kept.";
        private const string SessionTypeName = "LCVR.Managers.VRSession";
        private static Func<string, bool> _isLoaded;
        private static Func<string, Type> _findType;
        private static Action<string> _warning;
        private static Action<string> _info;
        private static bool _resolved;
        private static bool _inVr;

        internal static bool InVr
        {
            get
            {
                if (!_resolved)
                {
                    _resolved = true;
                    _inVr = Resolve();
                    if (_inVr)
                    {
                        if (_info != null)
                            _info(VrLine);
                        else
                            UiPlugin.Log?.LogInfo(VrLine);
                    }
                }
                return _inVr;
            }
        }

        private static bool Resolve()
        {
            string failure;
            try
            {
                // An absent plugin never reaches reflection (including AccessTools' assembly search).
                if (!(_isLoaded != null ? _isLoaded(PluginGuid) : RuntimePluginLoaded()))
                    return false;

                Type session = _findType != null ? _findType(SessionTypeName) : RuntimeSessionType();
                PropertyInfo property = session?.GetProperty("InVR", BindingFlags.Public | BindingFlags.Static);
                if (property != null && property.PropertyType == typeof(bool) && property.GetGetMethod() != null)
                    return (bool)property.GetValue(null);

                failure = "public static bool VRSession.InVR is unavailable";
            }
            catch (Exception exception)
            {
                failure = exception.GetType().Name;
            }

            string line = "LethalCompanyVR VR session probe failed (" + failure + "); treating this session as non-VR.";
            if (_warning != null)
                _warning(line);
            else
                UiPlugin.Log?.LogWarning(line);
            return false;
        }

        // Keep runtime-only dependencies out of the injected probe path used by headless rows.
        private static bool RuntimePluginLoaded() => Chainloader.PluginInfos.ContainsKey(PluginGuid);
        private static Type RuntimeSessionType() => AccessTools.TypeByName(SessionTypeName);

        /// <summary>Starts a new simulated process decision without BepInEx or a loaded LCVR assembly.</summary>
        internal static void ResetForTests(Func<string, bool> isLoaded, Func<string, Type> findType = null,
            Action<string> warning = null, Action<string> info = null)
        {
            _isLoaded = isLoaded;
            _findType = findType;
            _warning = warning;
            _info = info;
            _resolved = false;
            _inVr = false;
        }
    }
}
