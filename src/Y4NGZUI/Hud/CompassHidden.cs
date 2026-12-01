using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>#1631 (SB1): the explicit Hidden choice still holds stock when styling coverage is inactive.</summary>
    internal static class CompassHidden
    {
        internal const string Holder = "Y4NGZUI.CompassHidden";
        private static HUDElement _element;

        internal static void Apply(HUDElement element)
        {
            if (!ReferenceEquals(_element, element))
            {
                ResetForSession();
                _element = element;
            }

            if (element == null || element.canvasGroup == null)
                return;

            if (UiCoverageSettings.HidesCompass && !UiCoverageArbiter.IsActive(UiCoverageElement.Compass))
                HudSuppressionRegistry.Suppress(element.canvasGroup, Holder, element);
            else
                HudSuppressionRegistry.Release(element.canvasGroup, Holder);
        }

        internal static void ResetForSession()
        {
            HudSuppressionRegistry.ReleaseAll(Holder);
            _element = null;
        }
    }
}
