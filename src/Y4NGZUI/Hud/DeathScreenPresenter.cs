using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// The death screen's presenter: on the local player's confirmed death it binds the <see cref="HudSurface.DeathScreen"/>
    /// slot on vanilla's death screen node, steps the view on its own clock, settles the lost items once and lets go when
    /// vanilla's death text is off after the fade (vanilla's spectate view), at the release cap, or at once when the
    /// player lives again, the theme or ownership changes, or the layer, the instance or the HUD host goes. Client-local:
    /// it holds no networked state and sends nothing. Engine-light: <see cref="DeathScreenHud"/> reads the game.
    /// </summary>
    internal sealed class DeathScreenPresenter
    {
        private readonly HudSurfaceSlot _slot = new HudSurfaceSlot(HudSurface.DeathScreen);
        private readonly DeathScreenCapture _capture;
        private readonly Action<string> _warn;
        private readonly Action _themeChanged;
        private IHudDeathScreenView _view;
        private HudDeathLog _log;
        private Transform _layer;
        private UnityEngine.Object _host;
        private float _start;
        private int _generation;

        internal DeathScreenPresenter(DeathScreenCapture capture, Action<string> warn)
        {
            _capture = capture ?? throw new ArgumentNullException(nameof(capture));
            _warn = warn;
            _themeChanged = ThemeChanged;
        }

        /// <summary>True from a started death until its stop.</summary>
        internal bool Playing => _view != null;

        /// <summary>The slot's bound root (vanilla's death screen node) while it is bound.</summary>
        internal Transform BoundRoot => _slot.Root;

        /// <summary>Follows theme changes: any change while playing stops the screen.</summary>
        internal void Install() => HudThemePackages.Changed += _themeChanged;

        internal void Uninstall() => HudThemePackages.Changed -= _themeChanged;

        /// <summary>
        /// The local player's death is confirmed and the capture holds its items: binds the slot on
        /// <paramref name="stockRoot"/> and starts at <paramref name="now"/>, only on this attachment's own claim of
        /// vanilla's death text and with the layer and <paramref name="host"/> alive. Otherwise unbinds at once and warns,
        /// so vanilla's death screen shows. A screen already playing is unbound first; its items were replaced with the
        /// confirmation.
        /// </summary>
        internal void Died(HudDeathLog log, float now, Transform stockRoot, Transform layer, UnityEngine.Object host)
        {
            if (Playing)
                Halt();
            if (!HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.DeathScreen))
            {
                Stop();
                return;
            }

            _slot.Bind(stockRoot);
            var view = _slot.Attachment as IHudDeathScreenView;
            string refused = view == null ? "the theme drew no death screen"
                : !view.StockClaimed ? "vanilla's death text was not claimed"
                : layer == null ? "the death layer is gone"
                : host == null ? "the HUD host is gone"
                : log == null ? "no suit log" : null;
            if (refused != null)
            {
                Stop();
                _warn?.Invoke("Death screen not started: " + refused + "; vanilla's death screen shows.");
                return;
            }

            _view = view;
            _log = log;
            _layer = layer;
            _host = host;
            _start = now;
            _generation = _capture.Generation;
            view.Play(log, _generation);
        }

        /// <summary>
        /// One frame at <paramref name="now"/>, after the layer is placed: stops on any lost condition, settles the items
        /// once they are due (an item <paramref name="stillHeld"/> finds in the player's slots is kept), then advances the
        /// view, and stops from the fade's end once vanilla's death text is off. A throw stops the screen and warns. One
        /// field read while idle.
        /// </summary>
        internal void Tick(float now, bool localDead, UnityEngine.Object host, Func<object, bool> stillHeld)
        {
            IHudDeathScreenView view = _view;
            if (view == null)
                return;

            try
            {
                float t = now - _start;
                if (!localDead
                    || !HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.DeathScreen)
                    || _layer == null
                    || _slot.Root == null
                    || !view.InstanceAlive
                    || host == null
                    || !ReferenceEquals(host, _host)
                    || t >= HudDeathSequence.ReleaseCap)
                {
                    Stop();
                    return;
                }

                if (_generation == _capture.Generation && view.SettlementDue(t))
                    _capture.Settle(stillHeld, _log);
                if (!view.Advance(t) && !view.StockTextShowing)
                    Stop();
            }
            catch (Exception e)
            {
                Stop();
                _warn?.Invoke("Death screen stopped after an error; vanilla's death screen shows: " + e.Message);
            }
        }

        /// <summary>Unbinds the slot, so the claim on vanilla's death text is released, drops every captured item and goes idle.</summary>
        internal void Stop()
        {
            try
            {
                Halt();
            }
            finally
            {
                _capture.Clear();
            }
        }

        private void ThemeChanged()
        {
            if (Playing)
                Stop();
        }

        // Idle first, so a throwing release still leaves the presenter idle.
        private void Halt()
        {
            _view = null;
            _log = null;
            _layer = null;
            _host = null;
            _slot.Unbind();
        }
    }
}
