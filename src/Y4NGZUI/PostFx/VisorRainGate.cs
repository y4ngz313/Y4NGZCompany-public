using GameNetcodeStuff;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// The engine side of the visor rain gate, one instance (<see cref="Shared"/>) that <see cref="VisorRainStage"/>
    /// evaluates with its row (<see cref="Evaluate"/>). Once per frame it reads the local player
    /// (<see cref="VisorPostFxHost.LocalPlayer"/>) and <c>TimeOfDay</c> and maps them through
    /// <see cref="VisorRainModel.Gate"/>: alive, controlled, outdoors, rain weather (the rainy or stormy effect flag, or
    /// level weather Rainy, Stormy or Flooded), and not covered.
    /// <para>
    /// The host switches the whole pass off while the first-person visor is hidden (<see cref="VisorPostFxGate"/>) and
    /// reads <see cref="VisorRainStage.IsActive"/>, the only caller of <see cref="Evaluate"/>, only while the pass is on,
    /// so the gate never sees a hidden visor. Covered means inside the ship room or under level geometry: an upward
    /// linecast from the <see cref="Eye"/> on the Room layer (<see cref="RoomMask"/>), re-run every
    /// <see cref="VisorRainModel.CoverProbeInterval"/> seconds and only while every other condition lets the rain land
    /// with the row on. A frame that reads without consulting the probe leaves it stale, so the next frame that needs it
    /// probes at once. Client-local: every input is the local player's own state. No allocation.
    /// </para>
    /// </summary>
    internal sealed class VisorRainGate
    {
        private const string RoomLayerName = "Room";
        private const int VanillaRoomMask = 1 << 8; // vanilla's Room layer, used when the name does not resolve

        private static int _roomMask;

        // The read of frame _readFrame: the gate's inputs, and the cover once a caller needed it.
        private int _readFrame = -1;
        private bool _alive;
        private bool _controlled;
        private bool _insideLighting;
        private bool _rainy;
        private bool _stormyFx;
        private int _levelWeather = -1;
        private bool _rainWeather;
        private bool _coverDecided;
        private bool _covered;

        private int _consultedFrame = -1;
        private bool _probeStale = true;
        private int _lastLoggedReason = -1;
        private float _nextProbeTime;
        private bool _underCover;

        private VisorRainGate()
        {
        }

        /// <summary>The one gate, the rain stage's.</summary>
        internal static VisorRainGate Shared { get; } = new VisorRainGate();

        /// <summary>The Room layer mask the cover probe casts against, resolved by name once; vanilla's layer 8 when the name does not resolve.</summary>
        internal static int RoomMask
        {
            get
            {
                if (_roomMask == 0)
                {
                    _roomMask = LayerMask.GetMask(RoomLayerName);
                    if (_roomMask == 0)
                        _roomMask = VanillaRoomMask;
                }

                return _roomMask;
            }
        }

        /// <summary>The reason of the last <see cref="Evaluate"/>.</summary>
        internal VisorRainGateReason Reason { get; private set; } = VisorRainGateReason.RowOff;

        /// <summary>The stormy effect flag was on, or the level weather was Stormy, at the last read.</summary>
        internal bool Stormy { get; private set; }

        /// <summary>The local player's <c>moveInputVector.sqrMagnitude</c> at the last read; 0 without one.</summary>
        internal float MoveInputSqr { get; private set; }

        /// <summary>The eye of <paramref name="local"/> (not null): its gameplay camera's position, else the player's own.</summary>
        internal static Vector3 Eye(PlayerControllerB local)
        {
            Camera camera = local.gameplayCamera;
            return camera != null ? camera.transform.position : local.transform.position;
        }

        /// <summary>This frame's gate with the Rain row <paramref name="rowOn"/>: returns (and keeps in <see cref="Reason"/>) its reason.</summary>
        internal VisorRainGateReason Evaluate(bool rowOn)
        {
            Read(rowOn);
            Reason = VisorRainModel.Gate(rowOn, _alive, _controlled, _insideLighting, _rainWeather, _covered);
            if ((int)Reason != _lastLoggedReason)
            {
                _lastLoggedReason = (int)Reason;
                VisorPostFxHost.Info($"rain gate {Reason} (rainyFx={_rainy} stormyFx={_stormyFx} stormy={Stormy} weather={_levelWeather} inside={_insideLighting} covered={_covered})");
            }
            return Reason;
        }

        /// <summary>Forgets the frame's read and the cover probe, so the next call reads and probes afresh.</summary>
        internal void Reset()
        {
            _readFrame = -1;
            _lastLoggedReason = -1;
            _probeStale = true;
            _underCover = false;
        }

        /// <summary>This frame's inputs, read once per frame, and the cover once a caller <paramref name="needsCover"/>.</summary>
        private void Read(bool needsCover)
        {
            int frame = Time.frameCount;
            if (frame != _readFrame)
            {
                if (_consultedFrame != _readFrame)
                    _probeStale = true;
                _readFrame = frame;
                _coverDecided = false;
                _covered = false;
                ReadInputs();
            }

            if (!needsCover || _coverDecided)
                return;

            // Cover matters only when nothing earlier in the gate's order fails; the ship room is covered without a probe.
            _coverDecided = true;
            if (VisorRainModel.Gate(true, _alive, _controlled, _insideLighting, _rainWeather, false) != VisorRainGateReason.Raining)
                return;

            PlayerControllerB local = VisorPostFxHost.LocalPlayer;
            if (local != null)
                _covered = local.isInHangarShipRoom || ProbeCover(local);
        }

        private void ReadInputs()
        {
            PlayerControllerB local = VisorPostFxHost.LocalPlayer;
            TimeOfDay timeOfDay = TimeOfDay.Instance;
            _alive = local == null || !local.isPlayerDead;
            _controlled = local != null && local.isPlayerControlled;
            _insideLighting = timeOfDay != null && timeOfDay.insideLighting;
            _rainy = false;
            _stormyFx = false;
            _levelWeather = -1;
            _rainWeather = false;
            bool stormy = false;
            if (timeOfDay != null)
            {
                _rainy = EffectEnabled(timeOfDay.effects, VisorRainModel.RainyEffectIndex);
                _levelWeather = (int)timeOfDay.currentLevelWeather;
                _stormyFx = EffectEnabled(timeOfDay.effects, VisorRainModel.StormyEffectIndex);
                stormy = VisorRainModel.IsStormWeather(_stormyFx, _levelWeather);
                _rainWeather = VisorRainModel.IsRainWeather(_rainy, stormy, _levelWeather);
            }

            Stormy = stormy;
            MoveInputSqr = local != null ? local.moveInputVector.sqrMagnitude : 0f;
        }

        private static bool EffectEnabled(WeatherEffect[] effects, int index)
        {
            if (effects == null || index < 0 || index >= effects.Length)
                return false;

            WeatherEffect effect = effects[index];
            return effect != null && effect.effectEnabled;
        }

        /// <summary>Anything on the Room layer straight above the eye, within <see cref="VisorRainModel.CoverProbeDistance"/> metres.</summary>
        private bool ProbeCover(PlayerControllerB local)
        {
            _consultedFrame = _readFrame;
            float now = Time.time;
            if (!_probeStale && now < _nextProbeTime)
                return _underCover;

            _probeStale = false;
            _nextProbeTime = now + VisorRainModel.CoverProbeInterval;
            Vector3 eye = Eye(local);
            _underCover = Physics.Linecast(
                eye,
                eye + Vector3.up * VisorRainModel.CoverProbeDistance,
                RoomMask,
                QueryTriggerInteraction.Ignore);
            return _underCover;
        }
    }
}
