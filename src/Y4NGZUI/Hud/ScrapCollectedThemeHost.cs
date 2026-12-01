using TMPro;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// The three scrap cards as a theme attachment sees them. Resolved from the bound root by
    /// <see cref="ScrapCollectedHud.FindThemeHost"/>. Cards are stable for the host's life; a card rect is
    /// centre-pivot, sized and placed by the consumer every frame the card shows, and hidden with its
    /// whole subtree between popups. Draw only child chrome and text: never the card rect's transform
    /// or alpha, which mirror vanilla's animator.
    /// </summary>
    internal interface IScrapCollectedThemeHost
    {
        /// <summary>Always <see cref="ScrapCollectedCards.Count"/>.</summary>
        int CardCount { get; }

        /// <summary>Card <paramref name="index"/>'s frame; its children are the theme's to fill.</summary>
        RectTransform GetCardRect(int index);

        /// <summary>Card <paramref name="index"/>'s item-name text; the consumer writes its text and placement.</summary>
        TextMeshProUGUI GetCardHeader(int index);

        /// <summary>Card <paramref name="index"/>'s value text; the consumer writes its text and placement.</summary>
        TextMeshProUGUI GetCardValue(int index);

        /// <summary>The item vanilla showed on card <paramref name="index"/>, or null when none was captured (vanilla's early return, or no popup yet).</summary>
        ScrapCollectedCardItem? GetCardItem(int index);

        /// <summary>
        /// Card <paramref name="index"/>'s stock item hologram container (vanilla's own transform, never to be parented to or
        /// moved); the renderers under it are the spinning item.
        /// </summary>
        Transform GetCardItemAnchor(int index);

        /// <summary>The card the Show cue being played targets; valid only inside that <c>Play</c> call.</summary>
        int CueCard { get; }
    }
}
