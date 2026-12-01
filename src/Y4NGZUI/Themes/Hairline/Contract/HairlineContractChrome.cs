using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 H4: what the Hairline belt attachment and card lift share: bundle lookups (through
    /// <see cref="HairlineStyle"/>), Hairline's inks, chrome teardown and the stock overrides they record in
    /// their <see cref="HudStockRestoreLedger"/>. The ledger helpers run on attach and refresh only.
    /// </summary>
    internal static class HairlineContractChrome
    {
        private const string FontKey = "font";
        private const string ColorKey = "color";
        private const string EnabledKey = "enabled";
        private const string OverrideColorTagsKey = "overrideColorTags";

        /// <summary>
        /// The card and belt's inks (#1523 G2, amendment 16): every text tone, rule, divider and mark is full
        /// white (<see cref="HairlineContractLook.WhiteInks"/>), so stock warning, danger and dim tints draw white
        /// too and only the stock alpha is kept. Fixed, never following the color preset.
        /// </summary>
        internal static readonly HairlineContractInks Inks = HairlineContractLook.WhiteInks(Color.white);

        /// <summary>The bundle's Hairline font, or null: the texts then keep Contracted's font.</summary>
        internal static TMP_FontAsset ThemeFont() => HairlineStyle.Font(null);

        /// <summary>The bundle's Hairline sprite <paramref name="name"/>, or null when the bundle has none.</summary>
        internal static Sprite ThemeSprite(string name) => HairlineStyle.Sprite(name);

        internal static T Find<T>(Transform root, string path) where T : Component
        {
            Transform child = root.Find(path);
            return child != null ? child.GetComponent<T>() : null;
        }

        /// <summary>Hides chrome at once and destroys it at the end of the frame, off the consumer's view.</summary>
        internal static void DestroyDetached(Component component)
        {
            if (component == null)
                return;
            GameObject go = component.gameObject;
            go.SetActive(false);
            component.transform.SetParent(null, false);
            UnityEngine.Object.Destroy(go);
        }

        // ---------------------------------------------------------------- stock overrides

        /// <summary>Turns a stock behaviour off; restore turns it back on.</summary>
        internal static void TrackDisabled(HudStockRestoreLedger ledger, Behaviour behaviour)
        {
            ledger.Apply(behaviour, EnabledKey,
                () => behaviour.enabled,
                value => behaviour.enabled = value,
                _ => false,
                () => behaviour != null);
        }

        /// <summary>The Hairline font and its own material (or <paramref name="material"/>, a copy of it); the stock pair is restored together.</summary>
        internal static void TrackFont(HudStockRestoreLedger ledger, TMP_Text text, TMP_FontAsset font, Material material = null)
        {
            if (font == null)
                return;
            var themed = new HairlineFontPair(font, material != null ? material : font.material);
            ledger.Apply(text, FontKey,
                () => HairlineFontPair.Read(text),
                pair => pair.WriteTo(text),
                _ => themed,
                () => text != null);
        }

        /// <summary>
        /// The stock tint mapped into <see cref="Inks"/> (<see cref="HairlineContractLook.MapTint"/>): classed
        /// against the live palette Contracted draws from, drawn in Hairline's tokens.
        /// </summary>
        internal static void TrackTint(HudStockRestoreLedger ledger, Graphic graphic)
        {
            ledger.Apply(graphic, ColorKey,
                () => graphic.color,
                value => graphic.color = value,
                stock => HairlineContractLook.MapTint(stock, UiThemeState.Palette, Inks),
                () => graphic != null,
                HairlineContractLook.AdoptTint);
        }

        /// <summary>The label's color tags yield to its vertex color, so the accent segment reads as Hairline text.</summary>
        internal static void TrackOverrideColorTags(HudStockRestoreLedger ledger, TMP_Text text)
        {
            ledger.Apply(text, OverrideColorTagsKey,
                () => text.overrideColorTags,
                value => text.overrideColorTags = value,
                _ => true,
                () => text != null);
        }

        /// <summary>One ledger failure warning per attachment and site.</summary>
        internal static void WarnLedgerFailures(HudStockRestoreLedger ledger, ref int reported, string site)
        {
            if (ledger.Failures == reported)
                return;
            bool first = reported == 0;
            reported = ledger.Failures;
            if (first)
                UiPlugin.Log?.LogWarning($"[Y4NGZUI] Hairline {site} could not apply or restore a stock property; further failures are not logged.");
        }
    }

    /// <summary>#1523 H4: a TMP text's font and shared material, tracked and restored as one stock value.</summary>
    internal readonly struct HairlineFontPair : IEquatable<HairlineFontPair>
    {
        internal readonly TMP_FontAsset Font;
        internal readonly Material Material;

        internal HairlineFontPair(TMP_FontAsset font, Material material)
        {
            Font = font;
            Material = material;
        }

        internal static HairlineFontPair Read(TMP_Text text) => new HairlineFontPair(text.font, text.fontSharedMaterial);

        /// <summary>Font first: TMP may swap in the font's own material, which the pair's material then replaces.</summary>
        internal void WriteTo(TMP_Text text)
        {
            if ((object)Font != null)
                text.font = Font;
            if ((object)Material != null)
                text.fontSharedMaterial = Material;
        }

        public bool Equals(HairlineFontPair other) =>
            ReferenceEquals(Font, other.Font) && ReferenceEquals(Material, other.Material);

        public override bool Equals(object obj) => obj is HairlineFontPair other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return ((object)Font != null ? Font.GetHashCode() * 397 : 0) ^ ((object)Material != null ? Material.GetHashCode() : 0);
            }
        }
    }
}
