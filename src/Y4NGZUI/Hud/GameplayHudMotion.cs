using System;
using UnityEngine;
using UnityEngine.SceneManagement;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// Compatibility facade for Company and Y4NGZUpgrades overlays. Native HUD
    /// anchors are stable, so updates are published only when the shared layout
    /// changes instead of once per canvas render.
    /// </summary>
    public static class GameplayHudMotion
    {
        private static bool _initialized;
        private static bool _publishFaultLogged;

        public static Vector2 CurrentOffset { get; private set; }

        /// <summary>
        /// Raised whenever the shared offset actually moves. C4: subscribers that only follow the
        /// offset must use this and nothing else, so a no-op sample costs them nothing.
        /// </summary>
        public static event Action<Vector2> MotionSampled;

        /// <summary>
        /// C4. Raised when the HUD layout itself changed — a resolution or safe-area change, a
        /// player-info reference appearing or leaving, a scene load. It carries no value: it means
        /// "re-derive your anchors". It used to be smuggled through a forced
        /// <see cref="MotionSampled"/> publish of <c>Vector2.zero</c>, which dirtied every
        /// subscriber for a value that had not moved.
        /// </summary>
        public static event Action LayoutChanged;

        internal static void Initialize()
        {
            if (_initialized)
                return;
            _initialized = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
            // Seeding only. Initialize runs before any subscriber exists, and CurrentOffset is
            // already zero, so there is nothing to force a publish for.
            CurrentOffset = Vector2.zero;
        }

        internal static void Shutdown()
        {
            if (!_initialized)
                return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            _initialized = false;
            CurrentOffset = Vector2.zero;
            MotionSampled = null;
            LayoutChanged = null;
            _publishFaultLogged = false;
            // #731: this owner's teardown, not the readers': the Core signal keeps their
            // subscriptions and only returns its offset to rest.
            Y4NGZCore.Modules.Hud.GameplayHudMotionSignal.Reset();
        }

        /// <summary>
        /// G1. Session teardown. The offset describes a HUD that no longer exists after a
        /// disconnect, so it returns to rest and every subscriber is told to re-derive its
        /// anchors against the next one. Subscriptions and the scene hook survive: they belong to
        /// the plugin, not the session.
        /// </summary>
        internal static void ResetForSession()
        {
            PublishOffset(Vector2.zero, force: false);
            RaiseLayoutChanged();
        }

        internal static void PublishLayoutChange(Vector2 offset)
        {
            PublishOffset(offset, force: false);
            RaiseLayoutChanged();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            PublishOffset(Vector2.zero, force: false);
            RaiseLayoutChanged();
        }

        private static void RaiseLayoutChanged()
        {
            // #731: Core readers first (Contracted's contract card), then this assembly's own.
            Y4NGZCore.Modules.Hud.GameplayHudMotionSignal.PublishLayoutChanged();

            Action handlers = LayoutChanged;
            if (handlers == null)
                return;

            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try
                {
                    ((Action)callback)();
                }
                catch (Exception e)
                {
                    LogPublishFaultOnce("layout-changed", e);
                }
            }
        }

        private static void PublishOffset(Vector2 offset, bool force)
        {
            if (!force && (CurrentOffset - offset).sqrMagnitude <= 0.0001f)
                return;

            CurrentOffset = offset;

            // #731: the change test above is the only one; the Core signal stores and raises
            // whatever it is handed, so it sees exactly the moves this assembly's listeners see.
            Y4NGZCore.Modules.Hud.GameplayHudMotionSignal.PublishOffset(offset);

            Action<Vector2> handlers = MotionSampled;
            if (handlers == null)
                return;

            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try
                {
                    ((Action<Vector2>)callback)(offset);
                }
                catch (Exception e)
                {
                    // G5: a throwing subscriber must not take the rest of the HUD down with it,
                    // but the silent swallow hid real faults on a player-visible path. Reported
                    // once per session; a per-publish log would spam every frame the HUD moves.
                    LogPublishFaultOnce("motion-sampled", e);
                }
            }
        }

        private static void LogPublishFaultOnce(string channel, Exception e)
        {
            if (_publishFaultLogged)
                return;

            _publishFaultLogged = true;
            Debug.LogWarning(
                $"[Y4NGZUI] A gameplay HUD {channel} listener threw and was skipped; further "
                + $"failures on this channel are not reported: {e}");
        }
    }
}
