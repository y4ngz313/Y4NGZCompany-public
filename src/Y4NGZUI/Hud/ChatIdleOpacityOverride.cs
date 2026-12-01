using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// ChatCoverage's settle-band override and its conditional hand-back, independent of chat styling. #1882 (R2b): the
    /// band is judged on vanilla's value without HUD opacity, and the chosen opacity and the hand-back carry it
    /// (<see cref="HudOpacity"/>).
    /// </summary>
    internal struct ChatIdleOpacityOverride
    {
        // Keep the coverage layer's existing loose band around vanilla's 0.13 settle; pings and
        // other owners' values are not ours to rewrite.
        private const float VanillaIdleAlphaFloor = 0.05f;
        private const float VanillaIdleAlphaCeiling = 0.2f;
        private bool _overridden;
        private float _original, _writtenRaw;
        // #1882 (R2b): HudOpacity.Rescales when the override last stored _writtenRaw × f exactly.
        private int _rescales;

        // #1523 C1: Minimal owns the target too (ChatMinimalAlpha), so the override stands down as for Fade and Hide.
        // #1882 (R2): only while the master is on; with it off no mode takes the target and the override keeps working.
        private static bool IdleOwnsChat =>
            HudIdleFadeSettings.IdleDrives(HudIdleFadeSettings.Chat?.Value ?? HudIdleMode.Follow);

        internal void Enforce(HUDElement element)
        {
            if (IdleOwnsChat)
            {
                // The idle driver now owns the target, including its hand-back. Do not later
                // restore our old snapshot over its resting value (which can also be zero).
                _overridden = false;
                return;
            }
            if (element == null)
                return;
            // #1882 (R2b): a change of HUD opacity rescaled the value the override stored, possibly a few ulps off its
            // chosen value × f; it stores that value exactly again here, so Release compares exactly from now on.
            if (_overridden && _rescales != HudOpacity.Rescales)
                Restore(element);

            // #1560 (U2): a hold, or the fade-in of its release, owns the live target (a floor hold's alpha can even lie in
            // the band), so there the override works on what the release hands back, as vanilla's writes and the idle
            // fade do: a ping's 0.13 endpoint landing under the hold rests at the chosen opacity and never comes back at
            // 0.13. A hold whose snapshot does not carry the chat (a group-only hold) owns only the group and is left alone.
            CanvasGroup group = element.canvasGroup;
            bool fadingIn = HudSuppressionRegistry.IsFadingIn(group, element);
            bool handedBack = fadingIn || HudSuppressionRegistry.IsSuppressed(group);
            float target = element.targetAlpha;
            if (handedBack && !HudSuppressionRegistry.TryGetHandBackAlpha(group, out target))
                return;
            float intent = HudOpacity.Remove(element, target);
            if (intent <= VanillaIdleAlphaFloor || intent >= VanillaIdleAlphaCeiling)
                return;

            float chosen = Mathf.Clamp01(UiCoverageSettings.ChatIdleOpacity?.Value ?? 0f);
            float desired = HudOpacity.Apply(element, chosen);
            if (target == desired)
                return;
            if (!handedBack)
                element.targetAlpha = desired;
            else if (!HudSuppressionRegistry.UpdateHeldTarget(element, desired) && !fadingIn)
                return;
            if (!_overridden)
            {
                _original = intent;
                _overridden = true;
            }
            _writtenRaw = chosen;
            _rescales = HudOpacity.Rescales;
        }

        // The override's value back to chosen × f exactly, live and in what a hold or a fade-in hands back, wherever a
        // rescale left it within a few ulps of that. Any other writer's value is left as it is.
        private void Restore(HUDElement element)
        {
            _rescales = HudOpacity.Rescales;
            float exact = HudOpacity.Apply(element, _writtenRaw);
            if (element.targetAlpha != exact && HudOpacity.Carries(element, element.targetAlpha, _writtenRaw, true))
                element.targetAlpha = exact;
            if (HudSuppressionRegistry.TryGetHandBackAlpha(element.canvasGroup, out float handBack) && handBack != exact
                && HudOpacity.Carries(element, handBack, _writtenRaw, true))
                HudSuppressionRegistry.UpdateHeldTarget(element, exact);
        }

        // Never dim a fresh ping, or overwrite an idle driver's value on a theme change. #1882 (R2b): the chat still
        // shows the override's value when its target is that value with HUD opacity: exactly, or within the few ulps a
        // change of it left before the override's next tick stored it exactly again.
        internal void Release(HUDElement element)
        {
            if (!_overridden)
                return;
            _overridden = false;
            bool rescaled = _rescales != HudOpacity.Rescales;
            if (!IdleOwnsChat && element != null && HudOpacity.Carries(element, element.targetAlpha, _writtenRaw, rescaled))
                element.targetAlpha = HudOpacity.Apply(element, _original);
        }
    }
}
