using System;
using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// Hands the game's events to the Immersive boot line (<see cref="ImmersiveBootLinePresenter"/>): the bind at each HUD
    /// start, the stock object's activation and turning off, the loading text's Show cue, the theme switch and one
    /// <see cref="Step"/> a frame. The game calls <see cref="Step"/> from a per-frame tick it registers once; a step reaches
    /// the presenter only while the line is drawn, so it is one bool read otherwise, and nothing of it hangs on the canvas
    /// pass. A fault ends the line and hands the stock back (one in the stock object's <c>OnEnable</c> at the next step, as
    /// <see cref="ImmersiveBootLinePresenter.EndAtNextTick"/> says), and the first one is logged as a warning. Engine-light:
    /// the presenter and the warning sink are injected, so the suites drive it without the plugin.
    /// </summary>
    internal sealed class ImmersiveBootDriver
    {
        private readonly ImmersiveBootLinePresenter _presenter;
        private readonly Action<string> _warn;
        private bool _faultLogged;

        /// <param name="warn">Where the fault warning goes; null logs nothing.</param>
        internal ImmersiveBootDriver(ImmersiveBootLinePresenter presenter, Action<string> warn)
        {
            _presenter = presenter ?? throw new ArgumentNullException(nameof(presenter));
            _warn = warn;
        }

        /// <summary>
        /// Binds <paramref name="systemsOnline"/> (null unbinds). The object already bound returns false and changes nothing:
        /// a drawn line keeps drawing and stepping. Any other ends a drawn line and returns true.
        /// </summary>
        internal bool Bind(Transform systemsOnline)
        {
            try
            {
                return _presenter.Bind(systemsOnline);
            }
            catch (Exception e)
            {
                Fail(e);
                return true;
            }
        }

        /// <summary>
        /// The bound object turned on at <paramref name="now"/>, in its <c>OnEnable</c>: the line draws if it may; a fault hides
        /// it and ends it at the next step.
        /// </summary>
        internal void Activated(float now)
        {
            try
            {
                _presenter.Activated(now);
            }
            catch (Exception e)
            {
                Warn(e);
                EndAtNextTick("fault");
            }
        }

        /// <summary>The bound object turned off or is being destroyed, in its <c>OnDisable</c>: a drawn line hides and ends at the next step.</summary>
        internal void Deactivated()
        {
            try
            {
                _presenter.Deactivated();
            }
            catch (Exception e)
            {
                Warn(e);
            }
        }

        /// <summary>The loading text shows: a drawn line ends at once.</summary>
        internal void LoadingShown() => End("loading shown");

        /// <summary>The theme package changed.</summary>
        internal void ThemeChanged()
        {
            try
            {
                _presenter.ThemeChanged();
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }

        /// <summary>One frame at <paramref name="now"/>: steps a drawn line; nothing otherwise.</summary>
        internal void Step(float now)
        {
            if (!_presenter.Drawn)
                return;

            try
            {
                _presenter.Tick(now);
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }

        /// <summary>Logs <paramref name="error"/> if it is the first fault and ends a drawn line.</summary>
        internal void Fail(Exception error)
        {
            Warn(error);
            try
            {
                _presenter.End("fault");
            }
            catch (Exception e)
            {
                Warn(e);
            }
        }

        private void End(string reason)
        {
            try
            {
                _presenter.End(reason);
            }
            catch (Exception e)
            {
                Warn(e);
            }
        }

        private void EndAtNextTick(string reason)
        {
            try
            {
                _presenter.EndAtNextTick(reason);
            }
            catch (Exception e)
            {
                Warn(e);
            }
        }

        private void Warn(Exception error)
        {
            if (_faultLogged)
                return;

            _faultLogged = true;
            _warn?.Invoke($"[Y4NGZUI] Immersive boot line failed ({error.GetType().Name}: {error.Message}); further failures are not logged.");
        }
    }
}
