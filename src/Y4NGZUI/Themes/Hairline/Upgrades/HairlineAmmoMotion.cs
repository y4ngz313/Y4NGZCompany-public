using System;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// The timed part of Hairline's ammo part: the low fade (count and lit dashes between Ink and Accent over
    /// <see cref="HairlineAmmoLook.LowFadeSeconds"/>) and the shot flash (the count Accent and each spent dash
    /// fading out over <see cref="HairlineAmmoLook.FlashSeconds"/>). <see cref="Feed"/> takes each new reading
    /// with the time; the samplers read amounts at any later time without changing state.
    ///
    /// <para>The first reading, a reading after <see cref="Reset"/>, a weapon change and a change of kind snap
    /// to their state: no fade, no flash. Only crossings on the same weapon fade. Engine-free: the time is the
    /// caller's (unscaled seconds) and <c>GlobalUiToggleRegression</c> runs it.</para>
    /// </summary>
    internal sealed class HairlineAmmoMotion
    {
        private readonly float[] _spentAt = new float[HairlineAmmoLook.MaxDashes];
        private bool _hasPrevious;
        private HairlineAmmoKind _kind;
        private int _weapon;
        private int _magazine;
        private int _size;
        private float _lowFrom;
        private float _lowTo;
        private float _lowStart;
        private bool _lowFading;
        private float _flashStart;
        private bool _flashing;
        private float _lastSpent;
        private bool _spending;

        internal HairlineAmmoMotion() => Reset();

        /// <summary>Forgets every reading: the next one snaps.</summary>
        internal void Reset()
        {
            _hasPrevious = false;
            _kind = HairlineAmmoKind.None;
            _weapon = 0;
            _magazine = 0;
            _size = 0;
            _lowFrom = 0f;
            _lowTo = 0f;
            _lowFading = false;
            _flashing = false;
            ClearSpent();
        }

        /// <summary>A new reading at <paramref name="now"/>; no ammo row resets.</summary>
        internal void Feed(HairlineAmmoKind kind, int weapon, int magazine, int size, float now)
        {
            if (kind == HairlineAmmoKind.None)
            {
                Reset();
                return;
            }

            float low = HairlineAmmoLook.IsLow(kind, magazine, size) ? 1f : 0f;
            if (!_hasPrevious || kind != _kind || weapon != _weapon)
            {
                _lowFrom = low;
                _lowTo = low;
                _lowFading = false;
                _flashing = false;
                ClearSpent();
            }
            else
            {
                if (low != _lowTo)
                {
                    _lowFrom = LowAmount(now);
                    _lowTo = low;
                    _lowStart = now;
                    _lowFading = true;
                }

                if (HairlineAmmoLook.IsShot(true, _kind, _weapon, _magazine, kind, weapon, magazine))
                {
                    _flashStart = now;
                    _flashing = true;
                    int before = HairlineAmmoLook.LitDashes(_kind, _magazine, _size);
                    int after = HairlineAmmoLook.LitDashes(kind, magazine, size);
                    for (int i = after; i < before; i++)
                        _spentAt[i] = now;
                    if (after < before)
                    {
                        _lastSpent = now;
                        _spending = true;
                    }
                }
                else if (magazine > _magazine || size != _size)
                {
                    ClearSpent();
                }
            }

            _hasPrevious = true;
            _kind = kind;
            _weapon = weapon;
            _magazine = magazine;
            _size = size;
        }

        /// <summary>The low state's share at <paramref name="now"/>: 0 Ink, 1 Accent.</summary>
        internal float LowAmount(float now)
        {
            if (!_lowFading)
                return _lowTo;
            float t = (now - _lowStart) / HairlineAmmoLook.LowFadeSeconds;
            if (t >= 1f)
                return _lowTo;
            return _lowFrom + (_lowTo - _lowFrom) * Math.Max(0f, t);
        }

        /// <summary>The shot flash's share at <paramref name="now"/>: 1 at the shot, 0 once it has passed.</summary>
        internal float FlashAmount(float now)
        {
            if (!_flashing)
                return 0f;
            return Fading(now - _flashStart);
        }

        /// <summary>The count's Accent share: the low state or the flash, whichever is more.</summary>
        internal float NumberAccent(float now) => Math.Max(LowAmount(now), FlashAmount(now));

        /// <summary>The lit dashes' Accent share: the low state alone.</summary>
        internal float LitAccent(float now) => LowAmount(now);

        /// <summary>Spent dash <paramref name="index"/>'s alpha at <paramref name="now"/>: 1 at the shot, 0 once faded or never spent.</summary>
        internal float SpentAlpha(int index, float now)
        {
            if (index < 0 || index >= _spentAt.Length)
                return 0f;
            return Fading(now - _spentAt[index]);
        }

        /// <summary>True while any fade or flash is under way at <paramref name="now"/>.</summary>
        internal bool IsAnimating(float now) =>
            (_lowFading && now - _lowStart < HairlineAmmoLook.LowFadeSeconds)
            || (_flashing && now - _flashStart < HairlineAmmoLook.FlashSeconds)
            || (_spending && now - _lastSpent < HairlineAmmoLook.FlashSeconds);

        // 1 at elapsed 0 down to 0 at FlashSeconds; 0 outside (a never-spent dash's elapsed is infinite).
        private static float Fading(float elapsed)
        {
            float t = elapsed / HairlineAmmoLook.FlashSeconds;
            return t >= 0f && t < 1f ? 1f - t : 0f;
        }

        private void ClearSpent()
        {
            for (int i = 0; i < _spentAt.Length; i++)
                _spentAt[i] = float.NegativeInfinity;
            _spending = false;
        }
    }
}
