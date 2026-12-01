using System;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (S3): the one log line for a saved HUD theme that draws as Vanilla because its package is
    /// unavailable (Hairline and Immersive: VR is active or a bundle prefab fails the bind-point contract). Core resolves
    /// the effective theme and never rewrites the saved one; this only reports the fallback. Engine-free, so the
    /// fallback rows run it over the real <see cref="UiThemeState"/> and <see cref="HudThemePackages"/>.
    /// <para><b>Once per resolution change.</b> <see cref="Observe"/> may run on every registry change and
    /// setting edit: it logs only when the requested theme newly falls back, and forgets the report once
    /// its package is available (or Vanilla is requested), so a later fallback logs again. Immersive's package being
    /// available is not a fallback, though Core reports Immersive as Vanilla.</para>
    /// </summary>
    internal sealed partial class HudThemeFallbackNotice
    {
        private readonly Action<string> _log;

        // The requested theme whose fallback was last logged; Vanilla while nothing falls back.
        private HudTheme _reported = HudTheme.Vanilla;

        internal HudThemeFallbackNotice(Action<string> log)
        {
            _log = log;
        }

        /// <summary>
        /// Reads the requested theme and its package's availability and logs a new fallback once. Silent in VR, which
        /// is then the cause for every shipped theme: <see cref="LcvrSession"/> logs that one line itself, whatever
        /// theme is saved.
        /// </summary>
        internal void Observe()
        {
            HudTheme requested = UiThemeState.RequestedHudTheme;
            HudTheme fallback = requested != HudTheme.Vanilla && !HudThemePackages.IsAvailable(requested)
                ? requested
                : HudTheme.Vanilla;
            if (fallback == _reported)
                return;

            _reported = fallback;
            if (fallback != HudTheme.Vanilla && !LcvrSession.InVr)
                _log?.Invoke(Line(fallback));
        }

        /// <summary>The fallback reason for the requested theme, without rewriting that preference.</summary>
        internal static string Line(HudTheme theme) =>
            "HUD Theme " + theme + " unavailable (theme bundle prefabs incomplete); using Vanilla";
    }
}
