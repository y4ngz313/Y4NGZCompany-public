using TMPro;
using Y4NGZCompany.Experience.Fonts;

namespace Y4NGZCompany.Contracts._Shared
{
    /// <summary>
    /// #1523 W8-A: the face a contract card text draws. The Vanilla card styles (Framed, Minimal, Bracket) take Core's
    /// vanilla HUD text face (<c>VanillaHudText.StockFace</c>: the distance-field 3270 with its own plain material, shared,
    /// the weight counter's plain look), and so does the alert belt label while no theme holds the belt. A theme's card
    /// (Themed presentation) and a belt a theme holds keep the distance-field face with the clock's underlay that
    /// ContractHUDManager.AssignVanillaFont clones, so Hairline looks exactly as before (D6).
    /// TMP-light: ContractHudPresentationRegression links it.
    /// </summary>
    internal static class ContractHudTextFace
    {
        /// <summary>
        /// Writes <paramref name="stock"/> onto <paramref name="text"/> when the card is stack-styled and the stock face
        /// has a font. False leaves the text to the theme face: a theme's card, or no weight counter yet.
        /// </summary>
        internal static bool TryApplyStock(TMP_Text text, bool stackStyled, in VanillaHudFace stock)
        {
            if (!stackStyled || stock.Font == null)
                return false;

            stock.WriteTo(text);
            return true;
        }

        /// <summary>
        /// The alert belt label: under a Vanilla card style (<paramref name="cardStackStyled"/>) the stock belt takes
        /// <paramref name="stock"/> like the card's text; a belt a theme holds (<paramref name="beltThemed"/>: Hairline)
        /// keeps the clone whatever the card draws, as does the belt of a theme's card (D6). False leaves the
        /// label to that clone, or to its own face while the stock face has no font.
        /// </summary>
        internal static bool TryApplyBeltStock(TMP_Text label, bool cardStackStyled, bool beltThemed, in VanillaHudFace stock)
            => TryApplyStock(label, cardStackStyled && !beltThemed, in stock);
    }
}
