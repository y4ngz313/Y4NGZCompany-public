using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Shared
{
    /// <summary>
    /// #1523 (H1): plays one attachment's motion. Each track is an <see cref="Action{T}"/> cached at
    /// attach time and fed an eased value from 0 (start pose) to 1 (rest pose) on unscaled time, so
    /// motion runs through the pause menu like vanilla's HUD animators.
    ///
    /// <para><b>Ownership.</b> Host the driver on an object the attachment created and
    /// <c>Own</c> the driver itself: <see cref="HudAttachmentBase"/> disables owned behaviours
    /// before it restores the consumer's view, so no track writes over a restored view later in that
    /// frame. <see cref="Ensure"/> returns the driver already on a host, so two attachments must
    /// never share one host.</para>
    ///
    /// <para><b>Cost.</b> Fixed arrays that grow only in <see cref="Register"/>; <c>Update</c>
    /// walks the tracks without allocating and the component disables itself while no track runs,
    /// so an idle driver costs nothing per frame. A callback that throws stops its track and logs
    /// one warning.</para>
    /// </summary>
    [DisallowMultipleComponent]
    internal sealed class HudTweenDriver : MonoBehaviour
    {
        private const int InitialCapacity = 4;

        private Action<float>[] _apply = new Action<float>[InitialCapacity];
        // Seconds since the track's curve started; negative while its delay runs.
        private float[] _time = new float[InitialCapacity];
        private float[] _duration = new float[InitialCapacity];
        private HudEase[] _ease = new HudEase[InitialCapacity];
        private bool[] _active = new bool[InitialCapacity];
        private int _count;
        private int _activeCount;

        /// <summary>The driver on <paramref name="host"/>, added (idle and disabled) when missing.</summary>
        /// <exception cref="ArgumentNullException"><paramref name="host"/> is null or destroyed.</exception>
        internal static HudTweenDriver Ensure(GameObject host)
        {
            if (host == null)
                throw new ArgumentNullException(nameof(host));

            HudTweenDriver driver = host.GetComponent<HudTweenDriver>();
            if (driver != null)
                return driver;

            driver = host.AddComponent<HudTweenDriver>();
            driver.enabled = false;
            return driver;
        }

        /// <summary>Adds a track and returns its index. Attach time only: the arrays may grow here.</summary>
        /// <exception cref="ArgumentNullException"><paramref name="apply"/> is null.</exception>
        internal int Register(Action<float> apply)
        {
            if (apply == null)
                throw new ArgumentNullException(nameof(apply));

            if (_count == _apply.Length)
            {
                int capacity = _count * 2;
                Array.Resize(ref _apply, capacity);
                Array.Resize(ref _time, capacity);
                Array.Resize(ref _duration, capacity);
                Array.Resize(ref _ease, capacity);
                Array.Resize(ref _active, capacity);
            }

            _apply[_count] = apply;
            return _count++;
        }

        /// <summary>
        /// (Re)starts <paramref name="track"/>: applies the start value (0) at once and holds it
        /// through <paramref name="delay"/>, then eases to 1 over <paramref name="duration"/> seconds
        /// of unscaled time. Negative or NaN times count as 0. Returns <c>delay + duration</c>, or 0
        /// on a destroyed driver.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="track"/> was not registered.</exception>
        internal float Play(int track, float duration, HudEase ease, float delay = 0f)
        {
            CheckTrack(track);
            if (this == null)
                return 0f;
            if (!(duration > 0f))
                duration = 0f;
            if (!(delay > 0f))
                delay = 0f;

            _duration[track] = duration;
            _ease[track] = ease;
            _time[track] = -delay;
            if (!_active[track])
            {
                _active[track] = true;
                _activeCount++;
            }
            enabled = true;
            ApplyTrack(track, 0f);
            return delay + duration;
        }

        /// <summary>
        /// Stops <paramref name="track"/> if it runs; <paramref name="snapToEnd"/> then applies 1 (the
        /// rest pose). An idle track is left as it is. Safe on a destroyed driver (stops, never applies).
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="track"/> was not registered.</exception>
        internal void Stop(int track, bool snapToEnd)
        {
            CheckTrack(track);
            if (!_active[track])
                return;

            Deactivate(track);
            bool alive = this != null;
            if (snapToEnd && alive)
                ApplyTrack(track, 1f);
            if (_activeCount == 0 && alive)
                enabled = false;
        }

        /// <summary><see cref="Stop"/> for every running track.</summary>
        internal void StopAll(bool snapToEnd)
        {
            bool alive = this != null;
            for (int i = 0; i < _count; i++)
            {
                if (!_active[i])
                    continue;
                Deactivate(i);
                if (snapToEnd && alive)
                    ApplyTrack(i, 1f);
            }
            if (_activeCount == 0 && alive)
                enabled = false;
        }

        private void Update()
        {
            float deltaTime = Time.unscaledDeltaTime;
            for (int i = 0; i < _count; i++)
            {
                if (!_active[i])
                    continue;

                float time = _time[i] + deltaTime;
                _time[i] = time;
                if (time < 0f)
                    continue;

                float duration = _duration[i];
                if (time >= duration)
                {
                    Deactivate(i);
                    ApplyTrack(i, 1f);
                    continue;
                }

                ApplyTrack(i, HudEasing.Evaluate(_ease[i], time / duration));
            }

            // A callback may have started another track this frame; only the count is reliable.
            if (_activeCount == 0)
                enabled = false;
        }

        private void Deactivate(int track)
        {
            _active[track] = false;
            _activeCount--;
        }

        private void ApplyTrack(int track, float value)
        {
            try
            {
                _apply[track](value);
            }
            catch (Exception ex)
            {
                if (_active[track])
                    Deactivate(track);
                UiPlugin.Log?.LogWarning(
                    $"[Y4NGZUI] HUD theme motion track {track} on '{name}' failed and stopped: {ex.Message}");
            }
        }

        private void CheckTrack(int track)
        {
            if ((uint)track >= (uint)_count)
                throw new ArgumentOutOfRangeException(nameof(track), track, "Not a registered motion track.");
        }
    }
}
