using System;
using TMPro;
using UnityEngine;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// Shared monitor-screen helpers that survived the #659 removal of the
    /// power/styler displays: texture application across the HDRP property
    /// spread, and the vanilla terminal font the wipe headline renders with.
    /// </summary>
    internal static class MonitorScreenUtil
    {
        internal static void ApplyTextureToMaterial(Material material, Texture texture)
        {
            if (material == null || texture == null)
                return;

            try { material.mainTexture = texture; } catch { }
            SetTextureIfExists(material, "_UnlitColorMap", texture);
            SetTextureIfExists(material, "_BaseColorMap", texture);
            SetTextureIfExists(material, "_BaseMap", texture);
            SetTextureIfExists(material, "_MainTex", texture);
            SetTextureIfExists(material, "_EmissiveColorMap", texture);
            SetTextureIfExists(material, "_EmissionMap", texture);
            SetColorIfExists(material, "_BaseColor", Color.white);
            SetColorIfExists(material, "_Color", Color.white);
            SetColorIfExists(material, "_EmissiveColor", Color.white * 1.05f);
            SetColorIfExists(material, "_EmissiveColorLDR", Color.white);
            material.EnableKeyword("_EMISSION");
            material.EnableKeyword("_EMISSIVE_COLOR_MAP");
        }

        private static void SetTextureIfExists(Material material, string property, Texture texture)
        {
            try
            {
                if (material != null && material.HasProperty(property))
                    material.SetTexture(property, texture);
            }
            catch { }
        }

        private static void SetColorIfExists(Material material, string property, Color color)
        {
            try
            {
                if (material != null && material.HasProperty(property))
                    material.SetColor(property, color);
            }
            catch { }
        }

        internal static void AssignVanillaFont(TextMeshProUGUI tmp)
        {
            TMP_FontAsset font = ResolveVanillaFont();
            if (font == null)
                return;

            tmp.font = font;

            // The material only travels with the font when it came from the
            // level description, which is where it was measured against.
            TextMeshProUGUI levelText = StartOfRound.Instance != null
                ? StartOfRound.Instance.screenLevelDescription
                : null;
            if (levelText != null && levelText.font == font && levelText.fontSharedMaterial != null)
                tmp.fontSharedMaterial = levelText.fontSharedMaterial;
        }

        /// <summary>
        /// The font these screens actually render with, for callers that need to
        /// know what it can draw rather than only to draw with it.
        /// </summary>
        internal static TMP_FontAsset ResolveVanillaFont()
        {
            TextMeshProUGUI levelText = StartOfRound.Instance != null
                ? StartOfRound.Instance.screenLevelDescription
                : null;
            if (levelText != null && levelText.font != null)
                return levelText.font;

            if (HUDManager.Instance != null &&
                HUDManager.Instance.clockNumber != null &&
                HUDManager.Instance.clockNumber.font != null)
            {
                return HUDManager.Instance.clockNumber.font;
            }

            TMP_FontAsset[] fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            for (int i = 0; i < fonts.Length; i++)
            {
                TMP_FontAsset font = fonts[i];
                if (font == null) continue;
                if (font.name.IndexOf("3270", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    font.name.IndexOf("terminal", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return font;
                }
            }
            return null;
        }
    }
}
