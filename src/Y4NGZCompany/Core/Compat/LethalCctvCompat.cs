using System;
using System.Reflection;
using UnityEngine;

namespace Y4NGZCompany.Core.Compat
{
    /// <summary>
    /// Soft bridge from the contracts plugin to LethalCCTV.
    ///
    /// LethalCCTV split out of this assembly in #393 and is an optional install, so nothing
    /// here may be a compile-time reference. The moved code kept its original namespaces, so
    /// the only thing that changed in the type names below is the assembly they are
    /// qualified with.
    ///
    /// The light members exist because Containment Breach and the CCTV alarm presentation
    /// share the facility lights; the monitor member exists because the quota ceremony and
    /// CCTV's vanilla-monitor display share the ship's monitor wall. With LethalCCTV absent
    /// there is nothing to coordinate with, and every call degrades to "nothing is held, so
    /// proceed normally" - which is the correct behaviour, not a fallback.
    /// </summary>
    internal static class LethalCctvCompat
    {
        private const string LightPulseTypeName =
            "Y4NGZCompany.Facility.Security.CctvSecurityLightPulse, LethalCCTV";

        private const string ProtocolDirectorTypeName =
            "Y4NGZCompany.Facility.Security.MainframeProtocolDirector, LethalCCTV";

        private const string MainframeSupportTypeName =
            "Y4NGZCompany.Facility.Mainframe.MainframeSupport, LethalCCTV";

        private const string VanillaMonitorDisplayTypeName =
            "Y4NGZCompany.ShipSystems.Surveillance.CCTVVanillaMonitorDisplay, LethalCCTV";

        private static bool _resolved;
        private static PropertyInfo _isPulsing;
        private static MethodInfo _beginContainmentWavePulse;
        private static PropertyInfo _activeMainframe;
        private static PropertyInfo _cctvModeActive;

        /// <summary>
        /// True while a CCTV alarm or protocol blackout is holding the interior lights off.
        /// Containment Breach's 1 Hz power-restore loop stands down while this is true so the
        /// two do not fight over the same lights.
        /// </summary>
        internal static bool SecurityLightPulseActive
        {
            get
            {
                Resolve();
                if (_isPulsing == null)
                    return false;

                try
                {
                    return _isPulsing.GetValue(null) is bool pulsing && pulsing;
                }
                catch
                {
                    _isPulsing = null;
                    return false;
                }
            }
        }

        /// <summary>
        /// Plays the CCTV alarm presentation (facility blackout plus strobing alarm fixtures
        /// and camera lenses) for a fixed span at the start of a containment wave. Purely
        /// presentational, so an absent LethalCCTV simply means no strobe.
        /// </summary>
        internal static void BeginContainmentWavePulse(float seconds)
        {
            Resolve();
            if (_beginContainmentWavePulse == null)
                return;

            try
            {
                _beginContainmentWavePulse.Invoke(null, new object[] { seconds });
            }
            catch
            {
                _beginContainmentWavePulse = null;
            }
        }

        /// <summary>
        /// True while LethalCCTV's vanilla-monitor display owns the ship's
        /// large monitors (the shared feed is CCTV, so it has cloned the
        /// Cube.001 screen slots and suppressed their vanilla drivers). The
        /// ceremony's camera-monitor binding reads this to tell a suppressed
        /// producer apart from a missing one. Absent LethalCCTV means nobody
        /// holds the feed, so false is the correct answer, not a fallback.
        /// </summary>
        internal static bool VanillaMonitorDisplayActive
        {
            get
            {
                Resolve();
                if (_cctvModeActive == null)
                    return false;

                try
                {
                    return _cctvModeActive.GetValue(null) is bool active && active;
                }
                catch
                {
                    _cctvModeActive = null;
                    return false;
                }
            }
        }

        /// <summary>
        /// Transform of the interior mainframe currently spawned on this moon, or null when
        /// LethalCCTV is absent or has not spawned one. Used as a placement anchor only.
        /// </summary>
        internal static Transform ActiveMainframeTransform
        {
            get
            {
                Resolve();
                if (_activeMainframe == null)
                    return null;

                try
                {
                    // MainframeSupport is a MonoBehaviour, so a destroyed instance has to be
                    // filtered through Unity's fake-null check before its transform is read.
                    var support = _activeMainframe.GetValue(null) as Component;
                    return support != null ? support.transform : null;
                }
                catch
                {
                    _activeMainframe = null;
                    return null;
                }
            }
        }

        private static void Resolve()
        {
            if (_resolved)
                return;
            _resolved = true;

            const BindingFlags StaticMembers =
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

            try
            {
                Type pulse = Type.GetType(LightPulseTypeName, throwOnError: false);
                if (pulse != null)
                    _isPulsing = pulse.GetProperty("IsPulsing", StaticMembers);

                Type support = Type.GetType(MainframeSupportTypeName, throwOnError: false);
                if (support != null)
                    _activeMainframe = support.GetProperty("Active", StaticMembers);

                Type director = Type.GetType(ProtocolDirectorTypeName, throwOnError: false);
                if (director != null)
                {
                    _beginContainmentWavePulse = director.GetMethod(
                        "BeginContainmentWavePulse",
                        StaticMembers,
                        binder: null,
                        types: new[] { typeof(float) },
                        modifiers: null);
                }

                Type display = Type.GetType(VanillaMonitorDisplayTypeName, throwOnError: false);
                if (display != null)
                    _cctvModeActive = display.GetProperty("IsCctvModeActive", StaticMembers);
            }
            catch
            {
                _isPulsing = null;
                _beginContainmentWavePulse = null;
                _activeMainframe = null;
                _cctvModeActive = null;
            }
        }
    }
}
