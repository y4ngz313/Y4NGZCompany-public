using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// Compatibility facade for Company and Y4NGZUpgrades overlays. Native HUD
    /// anchors are stable, so updates are published only when the shared layout
    /// changes instead of once per canvas render.
    /// </summary>
    public static class GameplayHudMotion
    {
        private static bool _initialized;

        public static Vector2 CurrentOffset { get; private set; }
        public static event Action<Vector2> MotionSampled;

        internal static void Initialize()
        {
            if (_initialized)
                return;
            _initialized = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
            PublishOffset(Vector2.zero, force: true);
        }

        internal static void Shutdown()
        {
            if (!_initialized)
                return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            _initialized = false;
            CurrentOffset = Vector2.zero;
            MotionSampled = null;
        }

        internal static void PublishLayoutChange(Vector2 offset)
        {
            PublishOffset(offset, force: true);
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            PublishOffset(Vector2.zero, force: true);
        }

        private static void PublishOffset(Vector2 offset, bool force)
        {
            if (!force && (CurrentOffset - offset).sqrMagnitude <= 0.0001f)
                return;

            CurrentOffset = offset;
            Action<Vector2> handlers = MotionSampled;
            if (handlers == null)
                return;

            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try { ((Action<Vector2>)callback)(offset); }
                catch { }
            }
        }
    }
}
