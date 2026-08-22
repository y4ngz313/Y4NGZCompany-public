using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using UnityEngine;
using Y4NGZCore;

namespace Y4NGZCompany.Core.Compat
{
    // Soft-dependency bridge for LoafOrc/FacilityMeltdown.
    //
    // Two behaviours, both inert when Meltdown is absent:
    // - Pulling the apparatus starts a meltdown, and a meltdown disables
    //   detection-driven CCTV security for the rest of the round.
    // - While the meltdown runs, the interior alarm fixtures stop being security
    //   indicators and become warning lights, blinking in phase with the facility's
    //   red emergency lights.
    //
    // These two requests pull in opposite directions if they share one flag: the first
    // turns the alarms off, the second wants them on. They are therefore two separate
    // states, not one — the security gate below, and InteriorAlarmFixture's own
    // meltdown-warning branch, which reads EmergencyLightsOn and nothing else.
    //
    // Every FacilityMeltdown-typed member is reached by reflection and stays inside this
    // class, matching OpenBodyCamsCompat. The JIT never touches a missing assembly and
    // the csproj needs no FacilityMeltdown reference.
    //
    // Verified against the shipped 2.7.5 DLL rather than the GitHub source, whose last
    // push predates the DawnLib integration:
    // - MeltdownAPI.RegisterMeltdownListener(Action) and MeltdownAPI.MeltdownStarted are
    //   both public static, as documented.
    // - MeltdownAPI.OnMeltdownStart() is invoked from MeltdownHandler's
    //   StartMeltdownClientRpc inside the client-exec branch, so the callback fires on
    //   every client. Nothing here needs netcode of its own.
    // - The blink is MeltdownEffects.EmergencyLights(2f, 5f, ...) driving the Animator
    //   bool "on" across RoundManager.allPoweredLightsAnimators. Those 2s/5s figures are
    //   hardcoded upstream, not configurable, but RepeatUntilEndOfMeltdown opens each
    //   cycle with WaitForSeconds(Random.Range(0f, 1f)) per client — so a timer of our
    //   own would start out of phase and drift. Sampling the bool is the only way to
    //   stay locked to the lights, and it is netcode-free besides: the meltdown lights
    //   are local presentation on every client and InteriorAlarmFixture is already
    //   local-only.
    public static class FacilityMeltdownCompat
    {
        public const string PLUGIN_GUID = "me.loaforc.facilitymeltdown";

        private static readonly bool _isLoaded = Chainloader.PluginInfos.ContainsKey(PLUGIN_GUID);

        // The GUID Meltdown attributes the sequence to in its own log line
        // ("<mod> has begun a meltdown!"), passed to MeltdownAPI.StartMeltdown. Spelled
        // out rather than referenced: this bridge moved into Y4NGZCore in #393 and can no
        // longer see Plugin.Guid, but the string a player reads must not change.
        private const string OwnPluginGuid = "com.y4ngz.company";

        private static bool _resolved;
        private static bool _listenerRegistered;
        private static Type _apiType;
        private static PropertyInfo _meltdownStartedProperty;
        private static MethodInfo _startMeltdownMethod;

        // InteriorAlarmFixture.Update runs once per fixture per frame and the animator
        // sample is shared by all of them, so cache it for the frame instead of
        // reflecting and walking the list once per fixture.
        private static int _sampledFrame = -1;
        private static bool _sampledLightsOn;

        public static bool IsLoaded => _isLoaded;

        /// <summary>
        /// Raised once per meltdown, on every client, when Meltdown's own start sequence
        /// fires. This bridge is shared (Defuse on one side, CCTV security on the other),
        /// so the reaction is a registration seam rather than a hard call into either.
        /// Handlers are invoked inside a try/catch: Meltdown calls us from a combined
        /// delegate mid-sequence, and one bad handler must not abort the rest.
        /// </summary>
        public static event Action MeltdownStarted;

        public static void Initialize()
        {
            if (!_isLoaded) return;

            ResolveTypes();
            RegisterMeltdownListener();
        }

        // True from the moment a meltdown starts until the round ends.
        public static bool IsMeltdownRunning
        {
            get
            {
                if (!_isLoaded) return false;

                ResolveTypes();
                if (_meltdownStartedProperty == null) return false;

                try
                {
                    return _meltdownStartedProperty.GetValue(null) is bool started && started;
                }
                catch (Exception ex)
                {
                    CoreDiagnostics.Log?.LogWarning(
                        $"[LethalCCTV] FacilityMeltdown state read failed, integration going inert: {ex.Message}");
                    _meltdownStartedProperty = null;
                    return false;
                }
            }
        }

        // #220: start the meltdown sequence. Verified against the shipped 2.7.5 DLL as
        // `public static void MeltdownAPI.StartMeltdown(string modGUID)`; the parameterless
        // overload is accepted too in case a future build adds one, because this is resolved
        // by name rather than bound at compile time.
        //
        // Server-authoritative by contract, not by check: Meltdown's own handler fans the
        // sequence out to clients via StartMeltdownClientRpc, so callers must invoke this on
        // the host only. Returns false when Meltdown is absent or already running, which is
        // the caller's cue that only the local blast will happen.
        public static bool TryStartMeltdown()
        {
            if (!_isLoaded) return false;

            ResolveTypes();
            if (_startMeltdownMethod == null) return false;

            if (IsMeltdownRunning)
            {
                CoreDiagnostics.Log?.LogInfo(
                    "[LethalCCTV] FacilityMeltdown already running; not starting a second sequence.");
                return true;
            }

            try
            {
                object[] args = _startMeltdownMethod.GetParameters().Length == 1
                    ? new object[] { OwnPluginGuid }
                    : new object[0];
                _startMeltdownMethod.Invoke(null, args);
                CoreDiagnostics.Log?.LogInfo("[LethalCCTV] FacilityMeltdown sequence started.");
                return true;
            }
            catch (Exception ex)
            {
                CoreDiagnostics.Log?.LogWarning(
                    $"[LethalCCTV] FacilityMeltdown StartMeltdown failed: {ex.Message}");
                return false;
            }
        }

        // The meltdown emergency-light blink phase: true while the facility's red lights
        // are lit. Always false when no meltdown is running, so the alarm fixtures fall
        // straight back to pure security behaviour outside the sequence.
        //
        // When the user disables Meltdown's own emergency-light option the blink
        // coroutine never starts, so this reports whatever vanilla last set — steady on
        // under normal power. The fixtures then hold steady for the meltdown instead of
        // blinking, which is the intended degradation.
        public static bool EmergencyLightsOn
        {
            get
            {
                int frame = Time.frameCount;
                if (frame == _sampledFrame) return _sampledLightsOn;

                _sampledFrame = frame;
                _sampledLightsOn = SampleEmergencyLights();
                return _sampledLightsOn;
            }
        }

        private static bool SampleEmergencyLights()
        {
            if (!IsMeltdownRunning) return false;

            RoundManager round = RoundManager.Instance;
            if (round == null) return false;

            // RoundManager nulls this list during cleanup and individual animators can be
            // destroyed mid-round. A per-frame fixture update must never throw here, so
            // fall back to "off" rather than propagating anything.
            List<Animator> animators = round.allPoweredLightsAnimators;
            if (animators == null) return false;

            for (int i = 0; i < animators.Count; i++)
            {
                Animator animator = animators[i];
                if (animator == null) continue;

                try
                {
                    // Meltdown sets the bool on every entry, so the first live animator
                    // is representative of the whole facility.
                    return animator.GetBool("on");
                }
                catch
                {
                    return false;
                }
            }

            return false;
        }

        private static void ResolveTypes()
        {
            if (_resolved) return;
            _resolved = true;

            _apiType = Type.GetType("FacilityMeltdown.API.MeltdownAPI, FacilityMeltdown", throwOnError: false);
            if (_apiType == null)
            {
                CoreDiagnostics.Log?.LogWarning(
                    "[LethalCCTV] FacilityMeltdown is installed but MeltdownAPI did not resolve; integration inert.");
                return;
            }

            _meltdownStartedProperty = _apiType.GetProperty(
                "MeltdownStarted", BindingFlags.Public | BindingFlags.Static);
            if (_meltdownStartedProperty == null)
                CoreDiagnostics.Log?.LogWarning(
                    "[LethalCCTV] FacilityMeltdown MeltdownStarted not found; alarm-fixture sync inert.");

            _startMeltdownMethod = _apiType.GetMethod(
                "StartMeltdown", BindingFlags.Public | BindingFlags.Static);
            if (_startMeltdownMethod == null)
                CoreDiagnostics.Log?.LogWarning(
                    "[LethalCCTV] FacilityMeltdown StartMeltdown not found; Defuse detonation will use the local blast only.");
        }

        private static void RegisterMeltdownListener()
        {
            // MeltdownAPI exposes no unregister, so this must happen exactly once for the
            // process lifetime — not per round, or the callback list grows every landing.
            if (_listenerRegistered || _apiType == null) return;

            MethodInfo register = _apiType.GetMethod(
                "RegisterMeltdownListener", BindingFlags.Public | BindingFlags.Static);
            if (register == null)
            {
                CoreDiagnostics.Log?.LogWarning(
                    "[LethalCCTV] FacilityMeltdown RegisterMeltdownListener not found; apparatus-pull shutdown inert.");
                return;
            }

            try
            {
                register.Invoke(null, new object[] { (Action)OnMeltdownStarted });
                _listenerRegistered = true;
                CoreDiagnostics.Log?.LogInfo("[LethalCCTV] FacilityMeltdown listener registered.");
            }
            catch (Exception ex)
            {
                CoreDiagnostics.Log?.LogWarning(
                    $"[LethalCCTV] FacilityMeltdown listener registration failed: {ex.Message}");
            }
        }

        private static void OnMeltdownStarted()
        {
            // Meltdown invokes this from a combined delegate near the end of
            // StartMeltdownClientRpc, and it sets its own meltdownStarted flag on the
            // line after. Throwing here would abort the rest of its start sequence and
            // every listener behind us, so nothing escapes.
            Action handlers = MeltdownStarted;
            if (handlers == null) return;

            foreach (Delegate handler in handlers.GetInvocationList())
            {
                try
                {
                    ((Action)handler)();
                }
                catch (Exception ex)
                {
                    CoreDiagnostics.Log?.LogError(
                        $"[LethalCCTV] FacilityMeltdown security shutdown failed: {ex}");
                }
            }
        }
    }
}
