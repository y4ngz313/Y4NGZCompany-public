// HudSuppressionFader.cs — #1631: the clock behind HudSuppressionRegistry's timed fades. The
// registry owns every fade and writes every alpha; this type only steps them once per frame.

using UnityEngine;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// Steps <see cref="HudSuppressionRegistry"/>'s timed fades on unscaled time, so a fade keeps
    /// its length under the pause menu or a changed timescale. Its host is one hidden
    /// <c>DontDestroyOnLoad</c> object of its own (Core's plugin object carries no per-frame work),
    /// created on the first fade, kept across scenes and enabled only while a fade runs. Off-engine
    /// rows step the fades through <see cref="Advance"/> with an explicit delta instead of a frame.
    /// </summary>
    internal sealed class HudSuppressionFader : MonoBehaviour
    {
        private const string HostName = "Y4NGZCore_HudSuppressionFader";

        private static HudSuppressionFader _host;

        /// <summary>A fade started: make sure a host exists and runs <c>Update</c>.</summary>
        internal static void Wake()
        {
            if (_host == null)
            {
                var hostObject = new GameObject(HostName) { hideFlags = HideFlags.HideAndDontSave };
                DontDestroyOnLoad(hostObject);
                _host = hostObject.AddComponent<HudSuppressionFader>();
            }

            _host.enabled = true;
        }

        /// <summary>
        /// Steps every fade by <paramref name="deltaSeconds"/> and stands the host down once none is
        /// left. Allocation-free.
        /// </summary>
        internal static void Advance(float deltaSeconds)
        {
            if (!HudSuppressionRegistry.AdvanceFades(deltaSeconds) && _host != null)
                _host.enabled = false;
        }

        private void Update() => Advance(Time.unscaledDeltaTime);
    }
}
