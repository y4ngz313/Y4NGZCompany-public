using TMPro;

namespace Y4NGZCompany.Experience.Fonts
{
    internal static partial class VanillaHudText
    {
        private static bool _loggedFallback;

        /// <summary>
        /// The recipe's face (<see cref="VanillaHudFace.Choose"/>): the true distance-field 3270 that
        /// <see cref="VanillaFonts"/> finds, with that font's own plain material, else the stock weight counter's font and
        /// material, logged once until the distance-field font is found again. The one place the face is resolved;
        /// Minimal's control tips and the Vanilla contract card both read it. No font while neither exists.
        /// </summary>
        internal static VanillaHudFace StockFace(HUDManager hud)
        {
            bool found = VanillaFonts.TryGetHud3270Sdf(out TMP_FontAsset sdf);
            VanillaHudFace face = VanillaHudFace.Choose(found ? sdf : null, hud != null ? hud.weightCounter : null);
            if (found)
            {
                _loggedFallback = false;
            }
            else if (face.Font != null && !_loggedFallback)
            {
                _loggedFallback = true;
                Y4NGZCore.CoreDiagnostics.Log.LogWarning(
                    "[VanillaHudText] No distance-field 3270 font loaded; HUD text uses the weight counter's font '"
                    + face.Font.name + "' and material.");
            }
            return face;
        }
    }
}
