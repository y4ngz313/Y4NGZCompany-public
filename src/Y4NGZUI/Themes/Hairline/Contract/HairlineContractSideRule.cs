using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// A short dim rule above the card's <c>OPTIONAL ·</c> label, so it reads apart from the main
    /// objectives. It hangs under the prefab's <c>Rows/Side</c>, which Core activates only while the card has a
    /// side row, so it shows with that row and fades with <c>Rows</c>. It is the prefab instance's own and goes
    /// down with the instance, so nothing hands it back.
    /// </summary>
    internal static class HairlineContractSideRule
    {
        internal const string Name = "HairlineSideRule";

        // On the docked card, in 1080p px: the rule's length, and how far under the row's top its centre sits.
        private const float LengthPx = 60f;
        private const float CentreDropPx = 3.75f;

        // The card strokes' UI Shadow: black, 1 px down-right.
        private const float ShadowAlpha = 0.8f;

        /// <summary>
        /// Draws the rule under <paramref name="instanceRoot"/>'s <c>Rows/Side</c>, or returns the one already
        /// there; null when the instance has no <c>Rows/Side/Label</c>. It starts at the label's left edge (the text
        /// column), is <see cref="LengthPx"/> long and one Hairline stroke thick on the docked card
        /// (<see cref="HairlineContractLook.CardDockedScale"/>: the card attaches at any scale), centred
        /// <see cref="CentreDropPx"/> under the row's top, in Hairline's dim ink, with the card's UI Shadow.
        /// </summary>
        internal static Image Attach(Transform instanceRoot)
        {
            Transform side = instanceRoot != null ? instanceRoot.Find(HudPrefabContract.ContractCardPath.Side) : null;
            if (side == null || !(side.Find(HudPrefabContract.ContractCardPath.Label) is RectTransform label))
                return null;

            Transform drawn = side.Find(Name);
            if (drawn != null)
                return drawn.GetComponent<Image>();

            float perPx = 1f / HairlineContractLook.CardDockedScale;
            float length = LengthPx * perPx;
            Image rule = HairlineChrome.CreateLine(side, Name, HairlineStyle.InkDim, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(label.anchoredPosition.x + length * 0.5f, -CentreDropPx * perPx),
                new Vector2(length, HairlineStyle.StrokePx * perPx));
            Shadow shadow = rule.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, ShadowAlpha);
            shadow.effectDistance = new Vector2(perPx, -perPx);
            return rule;
        }
    }
}
