using UnityEngine;

namespace Y4NGZUI
{
    internal static partial class WeightUnitReadout
    {
        /// <summary>Formats the game's carry-weight value, never another mod's displayed text.</summary>
        internal static bool TryFormat(WeightUnit unit, float carryWeight, out int pounds, out string text)
        {
            var cache = new Cache();
            return cache.TryFormat(unit, carryWeight, out pounds, out text);
        }

        // The runtime keeps one cache; the pure entry point above keeps no state between calls.
        internal struct Cache
        {
            private bool _hasValue;
            private WeightUnit _unit;
            private int _pounds;
            private string _text;

            internal bool TryFormat(WeightUnit unit, float carryWeight, out int pounds, out string text)
            {
                pounds = 0;
                text = null;
                if (unit != WeightUnit.Pounds && unit != WeightUnit.Kilograms)
                    return false;

                // HUDManager.UpdateWeightCounter rounds the clamped value before any unit conversion.
                pounds = Mathf.RoundToInt(Mathf.Clamp(carryWeight - 1f, 0f, 100f) * 105f);
                if (!_hasValue || _unit != unit || _pounds != pounds)
                {
                    _text = unit == WeightUnit.Pounds
                        ? $"{pounds} lb"
                        : $"{Mathf.RoundToInt(pounds * 0.45359237f)} kg";
                    _unit = unit;
                    _pounds = pounds;
                    _hasValue = true;
                }

                text = _text;
                return true;
            }
        }

        // Identity-only readiness: the caller supplies live objects, or null while the HUD/player is unavailable.
        internal struct ReadyRefresh
        {
            private object _hud;
            private object _player;

            internal bool ShouldRefresh(WeightUnit unit, object hud, object player)
            {
                if (unit == WeightUnit.Auto || hud == null || player == null)
                {
                    _hud = null;
                    _player = null;
                    return false;
                }

                if (ReferenceEquals(_hud, hud) && ReferenceEquals(_player, player))
                    return false;

                _hud = hud;
                _player = player;
                return true;
            }
        }
    }
}
