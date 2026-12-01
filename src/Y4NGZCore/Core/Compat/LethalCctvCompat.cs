using System;
using System.Collections.Generic;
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

        private const string LethalCctvGuid = "com.y4ngz.company.lethalcctv";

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
                catch (Exception ex)
                {
                    SlotFailed(_isPulsing, ex, "Containment Breach no longer sees the CCTV light pulse and its lights can fight the alarm for the session");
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
            catch (Exception ex)
            {
                SlotFailed(_beginContainmentWavePulse, ex, "the containment wave starts without the CCTV alarm strobe for the session");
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
                catch (Exception ex)
                {
                    SlotFailed(_cctvModeActive, ex, "the quota ceremony cannot tell that CCTV holds the monitor wall for the session");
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
                catch (Exception ex)
                {
                    SlotFailed(_activeMainframe, ex, "placement anchors that follow the CCTV mainframe fall back to their own position for the session");
                    _activeMainframe = null;
                    return null;
                }
            }
        }

        // One line per session, never per call: a failed slot is nulled, so each catch above runs once.
        private static void SlotFailed(MemberInfo member, Exception ex, string effect)
        {
            Exception cause = ex.InnerException ?? ex;
            ShapeChanged($"a working {member.DeclaringType?.Name}.{member.Name} ({cause.GetType().Name}: {cause.Message})", effect);
        }

        private static void ShapeChanged(string member, string effect)
        {
            Y4NGZCore.Interop.PluginPresence.WarnShapeChanged(
                Y4NGZCore.CorePlugin.Log,
                "Y4NGZCore.Compat",
                nameof(LethalCctvCompat),
                LethalCctvGuid,
                member,
                effect,
                Y4NGZCore.CorePlugin.PluginName,
                Y4NGZCore.CorePlugin.PluginVersion);
        }

        private static T Found<T>(T member, string name, List<string> missing) where T : MemberInfo
        {
            if (member == null)
                missing.Add(name);
            return member;
        }

        private static void Resolve()
        {
            if (_resolved)
                return;
            _resolved = true;

            const BindingFlags StaticMembers =
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

            var missing = new List<string>();
            try
            {
                Type pulse = Type.GetType(LightPulseTypeName, throwOnError: false);
                if (pulse == null)
                    missing.Add(LightPulseTypeName);
                else
                    _isPulsing = Found(pulse.GetProperty("IsPulsing", StaticMembers), "CctvSecurityLightPulse.IsPulsing", missing);

                Type support = Type.GetType(MainframeSupportTypeName, throwOnError: false);
                if (support == null)
                    missing.Add(MainframeSupportTypeName);
                else
                    _activeMainframe = Found(support.GetProperty("Active", StaticMembers), "MainframeSupport.Active", missing);

                Type director = Type.GetType(ProtocolDirectorTypeName, throwOnError: false);
                if (director == null)
                {
                    missing.Add(ProtocolDirectorTypeName);
                }
                else
                {
                    _beginContainmentWavePulse = Found(
                        director.GetMethod(
                            "BeginContainmentWavePulse",
                            StaticMembers,
                            binder: null,
                            types: new[] { typeof(float) },
                            modifiers: null),
                        "MainframeProtocolDirector.BeginContainmentWavePulse(float)",
                        missing);
                }

                Type display = Type.GetType(VanillaMonitorDisplayTypeName, throwOnError: false);
                if (display == null)
                    missing.Add(VanillaMonitorDisplayTypeName);
                else
                    _cctvModeActive = Found(display.GetProperty("IsCctvModeActive", StaticMembers), "CCTVVanillaMonitorDisplay.IsCctvModeActive", missing);
            }
            catch (Exception ex)
            {
                _isPulsing = null;
                _beginContainmentWavePulse = null;
                _activeMainframe = null;
                _cctvModeActive = null;
                Exception cause = ex.InnerException ?? ex;
                missing.Add($"the LethalCCTV types ({cause.GetType().Name}: {cause.Message})");
            }

            if (missing.Count != 0)
                ShapeChanged(string.Join(", ", missing), "Containment Breach and the quota ceremony stop coordinating lights, the monitor wall and placement with CCTV for the session");
        }
    }
}
