using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// What the minimap, ammo row and token strip attachments share: Hairline's inks
    /// (<see cref="HairlineUpgradesInk"/>) as colors, the stock overrides they record in their
    /// <see cref="HudStockRestoreLedger"/> beyond H4's (<see cref="HairlineContractChrome"/>), corner marks,
    /// drop shadows, and <see cref="HairlineTextInk"/>. Attach and refresh time only: these allocate.
    /// </summary>
    internal static class HairlineUpgradesHudChrome
    {
        private const string ColorKey = "color";
        private const string SpacingKey = "characterSpacing";
        private const string FontStyleKey = "fontStyle";
        private const string FontKey = "font";
        private const string FontSizeKey = "fontSize";
        private const string AutoSizeKey = "enableAutoSizing";

        /// <summary>The color of <paramref name="ink"/>; Hairline's tokens never follow the color preset.</summary>
        internal static Color InkColor(HairlineUpgradesInk ink)
        {
            switch (ink)
            {
                case HairlineUpgradesInk.InkDim: return HairlineStyle.InkDim;
                case HairlineUpgradesInk.Accent: return HairlineStyle.Accent;
                case HairlineUpgradesInk.Danger: return HairlineStyle.Danger;
                case HairlineUpgradesInk.Grid: return UiPalette.WithAlpha(HairlineStyle.Ink, HairlineUpgradesHudLook.GridAlpha);
                case HairlineUpgradesInk.Plate: return new Color(0f, 0f, 0f, HairlineUpgradesHudLook.PlateAlpha);
                case HairlineUpgradesInk.MenuDim: return UiPalette.WithAlpha(HairlineStyle.Ink, HairlinePlayerMenuLook.MenuDimAlpha);
                default: return HairlineStyle.Ink;
            }
        }

        /// <summary>The direct child <paramref name="name"/> of <paramref name="parent"/> with a <typeparamref name="T"/>, or null.</summary>
        internal static T Child<T>(Transform parent, string name) where T : Component
        {
            Transform child = parent != null ? parent.Find(name) : null;
            return child != null ? child.GetComponent<T>() : null;
        }

        /// <summary>A fixed color, whatever the consumer writes; the consumer's latest is restored.</summary>
        internal static void TrackColor(HudStockRestoreLedger ledger, Graphic graphic, Color color)
        {
            ledger.Apply(graphic, ColorKey,
                () => graphic.color,
                value => graphic.color = value,
                _ => color,
                () => graphic != null);
        }

        /// <summary>A color derived from the consumer's latest one.</summary>
        internal static void TrackColor(HudStockRestoreLedger ledger, Graphic graphic, Func<Color, Color> fromStock)
        {
            ledger.Apply(graphic, ColorKey,
                () => graphic.color,
                value => graphic.color = value,
                fromStock,
                () => graphic != null);
        }

        /// <summary>Hairline's letter spacing (TMP <c>characterSpacing</c>, em/100).</summary>
        internal static void TrackSpacing(HudStockRestoreLedger ledger, TMP_Text text, float spacing)
        {
            ledger.Apply(text, SpacingKey,
                () => text.characterSpacing,
                value => text.characterSpacing = value,
                _ => spacing,
                () => text != null);
        }

        /// <summary>The consumer's style with TMP's upper-case flag added; restore drops the flag again.</summary>
        internal static void TrackUpperCase(HudStockRestoreLedger ledger, TMP_Text text)
        {
            ledger.Apply(text, FontStyleKey,
                () => text.fontStyle,
                value => text.fontStyle = value,
                stock => stock | FontStyles.UpperCase,
                () => text != null);
        }

        /// <summary>
        /// The Hairline font with <paramref name="material"/> (the font's own when null), and TMP's mesh padding for
        /// it; the stock pair is restored together, its padding with it. Applying again with another material
        /// updates the entry.
        /// </summary>
        internal static void TrackFont(HudStockRestoreLedger ledger, TMP_Text text, TMP_FontAsset font, Material material)
        {
            if (font == null)
                return;
            var themed = new HairlineFontPair(font, material != null ? material : font.material);
            ledger.Apply(text, FontKey,
                () => HairlineFontPair.Read(text),
                pair =>
                {
                    pair.WriteTo(text);
                    text.UpdateMeshPadding();
                },
                _ => themed,
                () => text != null);
        }

        /// <summary>TMP auto-size off, so a fixed type size holds; restore turns the consumer's back on.</summary>
        internal static void TrackAutoSizeOff(HudStockRestoreLedger ledger, TMP_Text text)
        {
            ledger.Apply(text, AutoSizeKey,
                () => text.enableAutoSizing,
                value => text.enableAutoSizing = value,
                _ => false,
                () => text != null);
        }

        /// <summary>A fixed type size; the consumer's latest is restored.</summary>
        internal static void TrackFontSize(HudStockRestoreLedger ledger, TMP_Text text, float size)
        {
            ledger.Apply(text, FontSizeKey,
                () => text.fontSize,
                value => text.fontSize = value,
                _ => size,
                () => text != null);
        }

        /// <summary>
        /// The ammo display's drop shadow on <paramref name="graphic"/>: black at <see cref="HairlineAmmoLook.ShadowAlpha"/>,
        /// <see cref="HairlineAmmoLook.ShadowOffsetPx"/> right and down, times the graphic's alpha.
        /// </summary>
        internal static Shadow AddShadow(Graphic graphic)
        {
            Shadow shadow = graphic.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, HairlineAmmoLook.ShadowAlpha);
            shadow.effectDistance = new Vector2(HairlineAmmoLook.ShadowOffsetPx, -HairlineAmmoLook.ShadowOffsetPx);
            shadow.useGraphicAlpha = true;
            return shadow;
        }

        /// <summary>Takes a shadow <see cref="AddShadow"/> put on a consumer graphic off: disabled now, destroyed at the end of the frame.</summary>
        internal static void RemoveShadow(Shadow shadow)
        {
            if (shadow == null)
                return;
            shadow.enabled = false;
            UnityEngine.Object.Destroy(shadow);
        }

        /// <summary>
        /// One corner mark at <paramref name="corner"/> of <paramref name="parent"/> ((0, 1) top-left, (1, 0)
        /// bottom-right): two <paramref name="stroke"/>-thick strokes <paramref name="arm"/> long along its edges,
        /// each with <see cref="AddShadow"/>'s shadow.
        /// </summary>
        internal static RectTransform CreateCornerMark(RectTransform parent, string name, Vector2 corner, float arm, float stroke, Color color)
        {
            RectTransform mark = HairlineChrome.CreateRect(parent, name);
            mark.anchorMin = mark.anchorMax = corner;
            mark.pivot = corner;
            mark.anchoredPosition = Vector2.zero;
            mark.sizeDelta = new Vector2(arm, arm);

            Image along = HairlineChrome.CreateLine(mark, name + "H", color, corner, corner, Vector2.zero, new Vector2(arm, stroke));
            along.rectTransform.pivot = corner;
            float inward = corner.y > 0.5f ? -stroke : stroke;
            Image across = HairlineChrome.CreateLine(mark, name + "V", color, corner, corner,
                new Vector2(0f, inward), new Vector2(stroke, Mathf.Max(0f, arm - stroke)));
            across.rectTransform.pivot = corner;
            AddShadow(along);
            AddShadow(across);
            return mark;
        }
    }

    /// <summary>
    /// #1523 H5: draws a consumer TMP text in one Hairline ink by rewriting its vertex colors from
    /// <c>OnPreRenderText</c> (every mesh build, before the upload), keeping each vertex's alpha times the
    /// ink's. For texts whose consumer rewrites <c>color</c> between refreshes (BetterArmory's swap-hint
    /// flash): a ledger value would hold only until the next consumer write, this holds on every rebuild.
    /// The text's own <c>color</c> is never written. <see cref="Detach"/> takes the hook off and queues one
    /// rebuild, which draws the consumer's color again.
    /// </summary>
    internal sealed class HairlineTextInk
    {
        private readonly TMP_Text _text;
        private readonly Color32 _ink;
        private readonly Action<TMP_TextInfo> _recolor;

        private HairlineTextInk(TMP_Text text, Color ink)
        {
            _text = text;
            _ink = ink;
            _recolor = Recolor;
        }

        internal TMP_Text Text => _text;

        /// <summary>Hooks <paramref name="text"/> and queues a rebuild so the ink shows at once.</summary>
        internal static HairlineTextInk Attach(TMP_Text text, Color ink)
        {
            var hook = new HairlineTextInk(text, ink);
            text.OnPreRenderText += hook._recolor;
            text.havePropertiesChanged = true;
            return hook;
        }

        /// <summary>Unhooks and queues a rebuild; nothing for a destroyed text.</summary>
        internal void Detach()
        {
            if (_text == null)
                return;
            _text.OnPreRenderText -= _recolor;
            _text.havePropertiesChanged = true;
        }

        private void Recolor(TMP_TextInfo info)
        {
            TMP_MeshInfo[] meshes = info?.meshInfo;
            if (meshes == null)
                return;

            for (int m = 0; m < meshes.Length; m++)
            {
                Color32[] colors = meshes[m].colors32;
                if (colors == null)
                    continue;
                int count = Mathf.Min(meshes[m].vertexCount, colors.Length);
                for (int v = 0; v < count; v++)
                    colors[v] = new Color32(_ink.r, _ink.g, _ink.b, (byte)(colors[v].a * _ink.a / 255));
            }
        }
    }
}
