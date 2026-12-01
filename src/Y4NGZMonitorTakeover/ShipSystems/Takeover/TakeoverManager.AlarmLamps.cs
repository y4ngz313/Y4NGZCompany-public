using System;
using UnityEngine;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Core;
using Y4NGZCore.Diagnostics;

namespace Y4NGZCompany.ShipSystems.Takeover
{
    internal partial class TakeoverManager : MonoBehaviour
    {
        // ─────────────────────────────────────────────────────────────────────
        // Red alarm lamps
        // ─────────────────────────────────────────────────────────────────────

        // The ship's four RedLight lights are lit by hand while the takeover's alarm plays. The ship
        // animator's AlarmRinging is only read, never written: its ShipAlarm state would also drop the
        // out-of-bounds trigger and the rails collider, refuse purchases and build mode, and hold landing
        // and routing. In ShipIdle the animator switches the lamps off every frame, so LateUpdate, which runs
        // after it, lights them again each frame.
        private static readonly int AlarmRingingHash = Animator.StringToHash("AlarmRinging");

        private readonly Light[] _alarmLamps = new Light[TakeoverAlarmLampPolicy.LampCount];

        // Each lamp's Light.intensity before the takeover lit it, written back when the lamps end.
        private readonly float[] _alarmLampIntensity = new float[TakeoverAlarmLampPolicy.LampCount];
        private readonly TakeoverAlarmLampState _alarmLampState = new TakeoverAlarmLampState();
        private Animator _alarmLampAnimator;

        // The ship animator has a bool AlarmRinging. Checked at the lookup, so a replaced controller is
        // never asked for a parameter it lacks.
        private bool _alarmLampAnimatorRings;

        // Once per takeover, at the alarm step: before DimLights captures the ship lights (it leaves these
        // out) and before PlayAlarm starts the source that lights them.
        private void FindAlarmLamps()
        {
            StartOfRound sor = StartOfRound.Instance;
            Animator animator = sor != null ? sor.shipAnimator : null;
            Transform ship = animator != null ? animator.transform : null;
            bool lit = _alarmLampState.Lit;
            int found = 0;
            string missing = null;
            for (int i = 0; i < _alarmLamps.Length; i++)
            {
                string path = TakeoverAlarmLampPolicy.LampPaths[i];
                Transform lampTransform = ship != null ? ship.Find(path) : null;
                Light lamp = lampTransform != null ? lampTransform.GetComponent<Light>() : null;
                if (lamp == null)
                {
                    missing = missing == null ? path : missing + ", " + path;
                }
                else
                {
                    // A lamp this cache already lights keeps the intensity captured before it was lit.
                    if (!lit || lamp != _alarmLamps[i])
                        _alarmLampIntensity[i] = lamp.intensity;
                    found++;
                }
                _alarmLamps[i] = lamp;
            }

            _alarmLampAnimator = animator;
            _alarmLampAnimatorRings = false;
            if (animator != null)
            {
                foreach (AnimatorControllerParameter parameter in animator.parameters)
                {
                    if (parameter.nameHash == AlarmRingingHash && parameter.type == AnimatorControllerParameterType.Bool)
                    {
                        _alarmLampAnimatorRings = true;
                        break;
                    }
                }
            }
            _alarmLampState.Lookup(found, Time.time);

            string shipName = ship != null ? ship.name : "StartOfRound.shipAnimator (missing)";
            TakeoverBootstrap.Log.LogDebug(
                $"[TakeoverManager] Alarm lamps: {found} of {_alarmLamps.Length} found under {shipName}; "
                + $"AlarmRinging {(_alarmLampAnimatorRings ? "is read" : "is absent and never read")}.");
            if (found < _alarmLamps.Length && LogGate.Once("MonitorTakeover.AlarmLamps.missing", LogScope.Session))
            {
                TakeoverBootstrap.Log.LogWarning(ship != null
                    ? $"[TakeoverManager] Alarm lamps: {missing} not found under {ship.name}; the red lamps stay dark."
                    : "[TakeoverManager] Alarm lamps: StartOfRound.shipAnimator not found; the red lamps stay dark.");
            }
        }

        // DimLights leaves the lamps out of _savedLights, so the green flash and the light restore never
        // touch them.
        private bool IsAlarmLamp(Light light)
        {
            for (int i = 0; i < _alarmLamps.Length; i++)
            {
                if (_alarmLamps[i] == light)
                    return true;
            }
            return false;
        }

        // One LateUpdate's write, derived from the alarm source alone, so every exit that stops or destroys
        // it ends the lamps in that frame. managerDestroyed: OnDestroy, after which no LateUpdate runs.
        private void UpdateAlarmLamps(bool managerDestroyed)
        {
            if (!_alarmLampState.HasLamps)
                return;

            bool lampDestroyed = _alarmLampAnimator == null;
            for (int i = 0; i < _alarmLamps.Length && !lampDestroyed; i++)
                lampDestroyed = _alarmLamps[i] == null;
            bool alarmPlaying = _alarmSource != null && _alarmSource.isPlaying;
            // The flag matters only to a lit set's end, and only an active animator lights the lamps from it.
            bool gameAlarmRinging = _alarmLampState.Lit && !lampDestroyed && _alarmLampAnimatorRings
                && _alarmLampAnimator.isActiveAndEnabled && _alarmLampAnimator.GetBool(AlarmRingingHash);

            switch (_alarmLampState.Frame(alarmPlaying, lampDestroyed, gameAlarmRinging, managerDestroyed))
            {
                case TakeoverAlarmLampAction.Light:
                    float seconds = Time.time - _alarmLampState.PulseStartSeconds;
                    for (int i = 0; i < _alarmLamps.Length; i++)
                    {
                        _alarmLamps[i].enabled = true;
                        _alarmLamps[i].intensity =
                            TakeoverAlarmLampPolicy.Lumens(i, seconds) * TakeoverAlarmLampPolicy.LumensToCandela;
                    }
                    break;
                case TakeoverAlarmLampAction.EndWithWriteBack:
                    // Dark in this frame whatever the animator does; its ShipIdle keeps them dark after.
                    for (int i = 0; i < _alarmLamps.Length; i++)
                    {
                        _alarmLamps[i].enabled = false;
                        _alarmLamps[i].intensity = _alarmLampIntensity[i];
                    }
                    break;
                case TakeoverAlarmLampAction.Drop:
                    Array.Clear(_alarmLamps, 0, _alarmLamps.Length);
                    _alarmLampAnimator = null;
                    break;
            }
        }
    }
}
