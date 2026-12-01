using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>A frame surface whose group alpha the turn-on scales: it writes its last source value again on request.</summary>
    internal interface IVisorTurnOnMember
    {
        void ReapplyAlpha();
    }

    /// <summary>
    /// The frame's turn-on at each HUD start: while it runs, <see cref="Apply"/> scales a surface's group alpha by its part's
    /// level and one <see cref="Canvas.willRenderCanvases"/> handler writes every joined surface again each frame, so a
    /// surface whose source changes rarely still rises and the last write (level 1) happens once. The handler ends the run
    /// on the clock, with or without a joined surface, and goes with it; idle, <see cref="Apply"/> is one bool read. A
    /// surface whose write throws is passed over for that write and the rest are still written, so a fault neither escapes
    /// into the canvas pass, where it would skip every later handler, nor keeps the run from ending; the first is logged.
    /// </summary>
    internal static class VisorTurnOn
    {
        private static readonly VisorTurnOnState State = new VisorTurnOnState();
        private static readonly List<IVisorTurnOnMember> Members = new List<IVisorTurnOnMember>(6);
        private static bool _subscribed;
        private static bool _faultLogged;

        /// <summary>True while a turn-on is running.</summary>
        internal static bool Running => State.Running;

        /// <summary>Starts a turn-on at <paramref name="now"/> (<c>Time.time</c>); it runs only while Immersive is the active theme package.</summary>
        internal static void Arm(float now)
        {
            State.Arm(now, HudThemePackages.Active is ImmersiveThemePackage);
            if (State.Running && !_subscribed)
            {
                _subscribed = true;
                Canvas.willRenderCanvases += OnWillRenderCanvases;
            }
        }

        /// <summary>Ends a running turn-on once the active theme package is no longer Immersive.</summary>
        internal static void ThemeChanged()
        {
            if (!State.Running || HudThemePackages.Active is ImmersiveThemePackage)
                return;

            State.Cancel();
            ReapplyAll();
            Unsubscribe();
        }

        /// <summary>Ends a running turn-on, drops the handler and forgets every joined surface.</summary>
        internal static void Reset()
        {
            State.Cancel();
            Unsubscribe();
            Members.Clear();
        }

        internal static void Join(IVisorTurnOnMember member) => Members.Add(member);

        internal static void Leave(IVisorTurnOnMember member) => Members.Remove(member);

        /// <summary><paramref name="source"/> scaled by <paramref name="part"/>'s level while the turn-on runs; <paramref name="source"/> otherwise.</summary>
        internal static float Apply(VisorTurnOnPart part, float source) =>
            State.Running ? State.Apply(part, source, Time.time) : source;

        private static void OnWillRenderCanvases()
        {
            ReapplyAll();
            State.Expire(Time.time);
            if (!State.Running)
                Unsubscribe();
        }

        // Each surface in its own try: one that throws must not leave the ones after it at a scaled alpha.
        private static void ReapplyAll()
        {
            for (int i = 0; i < Members.Count; i++)
            {
                try
                {
                    Members[i].ReapplyAlpha();
                }
                catch (Exception e)
                {
                    LogFault(e);
                }
            }
        }

        private static void LogFault(Exception error)
        {
            if (_faultLogged)
                return;

            _faultLogged = true;
            UiPlugin.Log?.LogWarning($"[Y4NGZUI] Immersive turn-on: a surface's alpha write failed ({error.GetType().Name}: {error.Message}); further failures are not logged.");
        }

        private static void Unsubscribe()
        {
            if (!_subscribed)
                return;

            _subscribed = false;
            Canvas.willRenderCanvases -= OnWillRenderCanvases;
        }
    }
}
