using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    internal sealed class HudColorDropdownMarker : MonoBehaviour
    {
        internal TMP_Dropdown Dropdown;
        internal TMP_Text Header;
        internal TMP_Text Label;
        internal Image Background;
        internal Image[] BorderLines;

        private bool _subscribed;

        private void OnEnable()
        {
            if (!_subscribed)
            {
                UiTheme.ThemeChanged += OnThemeChanged;
                _subscribed = true;
            }

            ApplyTheme();
        }

        private void OnDisable()
        {
            if (!_subscribed)
                return;

            UiTheme.ThemeChanged -= OnThemeChanged;
            _subscribed = false;
        }

        internal void ApplyTheme()
        {
            if (Header != null)
                Header.color = UiTheme.Accent;
            if (Label != null)
                Label.color = UiTheme.White;
            if (Dropdown != null && Dropdown.captionText != null)
                Dropdown.captionText.color = UiTheme.White;

            if (Background != null)
            {
                Color panel = UiTheme.Panel;
                panel.a = 0.1f;
                Background.color = panel;
            }

            if (BorderLines == null)
                return;

            Color border = UiTheme.White;
            border.a = 0.88f;
            for (int i = 0; i < BorderLines.Length; i++)
            {
                if (BorderLines[i] != null)
                    BorderLines[i].color = border;
            }
        }

        private void OnThemeChanged(HudColorPreset preset)
        {
            ApplyTheme();
        }
    }

    internal static class NativeHudColorSettings
    {
        private const string PanelName = "Y4NGZ_HudSettingsPanel";
        private const string DropdownName = "Y4NGZ_HudColorDropdown";

        // These are screen-pixel design measurements. They are converted back to
        // the selected menu parent's local space at runtime; using raw local units
        // is what made the previous panel balloon under the settings-root scale.
        private const float PanelHeightPixels = 456f;
        private const float PanelHorizontalPaddingPixels = 10f;
        private const float PanelTopGapPixels = 24f;
        private const float PanelMinimumWidthPixels = 380f;
        private const float PanelMaximumWidthPixels = 460f;
        private const float PanelSideInsetPixels = 18f;
        private const float HeaderTopPixels = 12f;
        private const float HeaderHeightPixels = 44f;
        private const float LabelTopPixels = 76f;
        private const float LabelHeightPixels = 28f;
        private const float DropdownTopPixels = 112f;
        private const float DropdownHeightPixels = 62f;

        private static readonly List<HudColorDropdownMarker> Bindings = new List<HudColorDropdownMarker>();
        private static readonly List<string> Options = new List<string>
        {
            "Default",
            "Orange",
            "Green",
            "Blue"
        };

        internal static void Inject(QuickMenuManager menu)
        {
            if (menu != null && menu.settingsPanel != null)
                TryInject(menu.settingsPanel.transform, menu.settingsPanel.transform as RectTransform);
        }

        internal static void Inject(MenuManager menu)
        {
            if (menu != null)
                TryInject(menu.transform, null);
        }

        internal static void RefreshDropdowns()
        {
            int value = (int)UiTheme.CurrentPreset;
            for (int i = Bindings.Count - 1; i >= 0; i--)
            {
                HudColorDropdownMarker binding = Bindings[i];
                if (binding == null || binding.Dropdown == null)
                {
                    Bindings.RemoveAt(i);
                    continue;
                }

                binding.Dropdown.SetValueWithoutNotify(value);
                binding.Dropdown.RefreshShownValue();
                binding.ApplyTheme();
            }
            NativePlayerHudSettingsControls.RefreshAll();
        }

        private static void TryInject(Transform scope, RectTransform preferredPanelParent)
        {
            // #615 task 4.1: the master switch, checked in the one method both Inject overloads
            // funnel through. With the switch off the vanilla settings menu is left exactly as the
            // game authored it: no COLOR dropdown, no player-HUD rows, no reflowed panel geometry.
            // This is also the surface that forced the switch to be startup-latched rather than
            // live - these controls are built into the game's own menu hierarchy at
            // QuickMenuManager.Start / MenuManager.Start and there is no removal path for them.
            if (!UiTheme.GlobalUiOverhaulEnabled)
                return;

            if (scope == null || scope.GetComponentInChildren<HudColorDropdownMarker>(true) != null)
                return;

            SettingsOption templateOption = FindDropdownTemplate(scope);
            if (templateOption == null)
            {
                UiPlugin.Log?.LogWarning("Native HUD color panel could not find a dropdown template in the settings menu.");
                return;
            }

            TMP_Dropdown templateDropdown = templateOption.GetComponentInChildren<TMP_Dropdown>(true);
            RectTransform panelParent = preferredPanelParent
                ?? FindPanelParent(scope, templateOption.transform);
            if (templateDropdown == null || panelParent == null)
                return;

            TMP_Text rowLabelTemplate = FindRowLabelText(templateOption.transform, templateDropdown);
            TMP_Text headerTemplate = FindText(scope, "DISPLAY") ?? rowLabelTemplate;

            GameObject panel = BuildPanel(
                scope,
                panelParent,
                headerTemplate,
                rowLabelTemplate,
                out TMP_Text header,
                out TMP_Text label,
                out Image background,
                out Image[] borders,
                out Vector2 localPerPixel);
            if (panel == null)
                return;

            TMP_Dropdown dropdown = CloneDropdown(panel.transform, templateDropdown, localPerPixel);
            if (dropdown == null)
            {
                UnityEngine.Object.Destroy(panel);
                return;
            }

            dropdown.onValueChanged = new TMP_Dropdown.DropdownEvent();
            dropdown.ClearOptions();
            dropdown.AddOptions(Options);
            dropdown.SetValueWithoutNotify((int)UiTheme.CurrentPreset);
            dropdown.RefreshShownValue();
            dropdown.onValueChanged.AddListener(OnDropdownChanged);

            Navigation navigation = dropdown.navigation;
            navigation.mode = Navigation.Mode.Automatic;
            dropdown.navigation = navigation;

            var marker = panel.AddComponent<HudColorDropdownMarker>();
            marker.Dropdown = dropdown;
            marker.Header = header;
            marker.Label = label;
            marker.Background = background;
            marker.BorderLines = borders;
            marker.ApplyTheme();
            Bindings.Add(marker);
            NativePlayerHudSettingsControls.Attach(panel.transform, rowLabelTemplate, localPerPixel);
        }

        private static GameObject BuildPanel(
            Transform scope,
            RectTransform parent,
            TMP_Text headerTemplate,
            TMP_Text labelTemplate,
            out TMP_Text header,
            out TMP_Text label,
            out Image background,
            out Image[] borders,
            out Vector2 localPerPixel)
        {
            header = null;
            label = null;
            background = null;
            borders = null;
            localPerPixel = Vector2.one;

            Canvas.ForceUpdateCanvases();
            if (!TryCalculatePanelGeometry(
                    scope,
                    parent,
                    out Vector2 panelCenter,
                    out Vector2 panelSize,
                    out localPerPixel))
            {
                localPerPixel = GetLocalUnitsPerScreenPixel(parent);
                panelSize = new Vector2(
                    420f * localPerPixel.x,
                    PanelHeightPixels * localPerPixel.y);
                panelCenter = new Vector2(
                    parent.rect.center.x,
                    parent.rect.yMin + 280f * localPerPixel.y);
            }

            var panel = new GameObject(PanelName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            RectTransform panelRect = panel.GetComponent<RectTransform>();
            panelRect.SetParent(parent, false);
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.pivot = new Vector2(0.5f, 0.5f);
            panelRect.sizeDelta = panelSize;
            panelRect.anchoredPosition = panelCenter - parent.rect.center;

            background = panel.GetComponent<Image>();
            background.raycastTarget = false;

            borders = new[]
            {
                CreateBorderLine(panelRect, "Top", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -localPerPixel.y), new Vector2(0f, 2f * localPerPixel.y)),
                CreateBorderLine(panelRect, "Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, localPerPixel.y), new Vector2(0f, 2f * localPerPixel.y)),
                CreateBorderLine(panelRect, "Left", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(localPerPixel.x, 0f), new Vector2(2f * localPerPixel.x, 0f)),
                CreateBorderLine(panelRect, "Right", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-localPerPixel.x, 0f), new Vector2(2f * localPerPixel.x, 0f))
            };

            header = CreateStyledText(panelRect, "Header", headerTemplate, "HUD", TextAlignmentOptions.Left);
            PositionTopStrip(
                header.rectTransform,
                -HeaderTopPixels * localPerPixel.y,
                -PanelSideInsetPixels * 2f * localPerPixel.x,
                HeaderHeightPixels * localPerPixel.y);
            if (headerTemplate == labelTemplate)
                header.fontSize *= 1.45f;

            label = CreateStyledText(panelRect, "HudColorLabel", labelTemplate, "HUD color:", TextAlignmentOptions.Left);
            PositionTopStrip(
                label.rectTransform,
                -LabelTopPixels * localPerPixel.y,
                -PanelSideInsetPixels * 2f * localPerPixel.x,
                LabelHeightPixels * localPerPixel.y);

            return panel;
        }

        private static TMP_Dropdown CloneDropdown(
            Transform parent,
            TMP_Dropdown template,
            Vector2 localPerPixel)
        {
            GameObject cloneObject = UnityEngine.Object.Instantiate(template.gameObject, parent);
            cloneObject.name = DropdownName;

            Vector3 sourceScale = template.transform.lossyScale;
            Vector3 parentScale = parent.lossyScale;
            cloneObject.transform.localScale = new Vector3(
                SafeScaleRatio(sourceScale.x, parentScale.x),
                SafeScaleRatio(sourceScale.y, parentScale.y),
                1f);

            TMP_Dropdown dropdown = cloneObject.GetComponent<TMP_Dropdown>();
            if (dropdown == null)
                dropdown = cloneObject.GetComponentInChildren<TMP_Dropdown>(true);
            if (dropdown == null)
                return null;

            TMP_Text copiedRowLabel = FindRowLabelText(cloneObject.transform, dropdown);
            if (copiedRowLabel != null)
            {
                copiedRowLabel.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(copiedRowLabel.gameObject);
            }

            SettingsOption[] clonedOptions = cloneObject.GetComponentsInChildren<SettingsOption>(true);
            for (int i = 0; i < clonedOptions.Length; i++)
            {
                clonedOptions[i].enabled = false;
                UnityEngine.Object.Destroy(clonedOptions[i]);
            }

            RectTransform rect = dropdown.transform as RectTransform;
            if (rect != null)
            {
                float scaleX = Mathf.Max(0.001f, Mathf.Abs(rect.localScale.x));
                float scaleY = Mathf.Max(0.001f, Mathf.Abs(rect.localScale.y));
                float horizontalInset = PanelSideInsetPixels * localPerPixel.x;
                float availableWidth = Mathf.Max(
                    1f,
                    ((RectTransform)parent).rect.width - horizontalInset * 2f);

                rect.anchorMin = new Vector2(0.5f, 1f);
                rect.anchorMax = new Vector2(0.5f, 1f);
                rect.pivot = new Vector2(0.5f, 1f);
                rect.anchoredPosition = new Vector2(0f, -DropdownTopPixels * localPerPixel.y);
                rect.sizeDelta = new Vector2(
                    availableWidth / scaleX,
                    DropdownHeightPixels * localPerPixel.y / scaleY);
            }

            return dropdown;
        }

        private static RectTransform FindPanelParent(Transform scope, Transform option)
        {
            RectTransform best = null;
            float bestScreenArea = 0f;
            Transform current = option != null ? option.parent : null;
            while (current != null)
            {
                if (current is RectTransform rect)
                {
                    string name = current.name ?? string.Empty;
                    if (name.IndexOf("settings", StringComparison.OrdinalIgnoreCase) >= 0
                        || name.IndexOf("options", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        Vector3 scale = rect.lossyScale;
                        float area = Mathf.Abs(rect.rect.width * scale.x * rect.rect.height * scale.y);
                        if (area > bestScreenArea)
                        {
                            best = rect;
                            bestScreenArea = area;
                        }
                    }
                }

                if (current == scope)
                    break;
                current = current.parent;
            }

            if (best != null)
                return best;
            if (scope is RectTransform scopeRect)
                return scopeRect;
            return option != null ? option.parent as RectTransform : null;
        }

        private static bool TryCalculatePanelGeometry(
            Transform scope,
            RectTransform parent,
            out Vector2 center,
            out Vector2 size,
            out Vector2 localPerPixel)
        {
            center = default;
            size = default;
            localPerPixel = Vector2.one;

            float minX = float.PositiveInfinity;
            float maxX = float.NegativeInfinity;
            float minY = float.PositiveInfinity;
            bool found = false;

            TMP_Text graphicsHeader = FindText(scope, "GRAPHICS");
            if (graphicsHeader != null)
                IncludeScreenBounds(graphicsHeader.transform, ref minX, ref maxX, ref minY, ref found);

            SettingsOption[] options = scope.GetComponentsInChildren<SettingsOption>(true);
            for (int i = 0; i < options.Length; i++)
            {
                SettingsOption option = options[i];
                if (option != null && IsGraphicsOption(option.optionType))
                    IncludeScreenBounds(option.transform, ref minX, ref maxX, ref minY, ref found);
            }

            if (!found)
                return false;

            float widthPixels = Mathf.Clamp(
                maxX - minX + PanelHorizontalPaddingPixels * 2f,
                PanelMinimumWidthPixels,
                PanelMaximumWidthPixels);
            float centerScreenX = Mathf.Clamp(
                (minX + maxX) * 0.5f,
                12f + widthPixels * 0.5f,
                Screen.width - 12f - widthPixels * 0.5f);
            float topScreenY = minY - PanelTopGapPixels;
            float bottomScreenY = Mathf.Max(72f, topScreenY - PanelHeightPixels);
            topScreenY = bottomScreenY + PanelHeightPixels;

            Camera camera = GetCanvasCamera(parent);
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    parent,
                    new Vector2(centerScreenX - widthPixels * 0.5f, bottomScreenY),
                    camera,
                    out Vector2 bottomLeft)
                || !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    parent,
                    new Vector2(centerScreenX + widthPixels * 0.5f, topScreenY),
                    camera,
                    out Vector2 topRight))
            {
                return false;
            }

            size = new Vector2(
                Mathf.Abs(topRight.x - bottomLeft.x),
                Mathf.Abs(topRight.y - bottomLeft.y));
            if (size.x <= 1f || size.y <= 1f)
                return false;

            center = (bottomLeft + topRight) * 0.5f;
            localPerPixel = new Vector2(
                size.x / widthPixels,
                size.y / PanelHeightPixels);
            return true;
        }

        private static void IncludeScreenBounds(
            Transform target,
            ref float minX,
            ref float maxX,
            ref float minY,
            ref bool found)
        {
            if (target == null)
                return;

            RectTransform rect = target as RectTransform ?? target.GetComponent<RectTransform>();
            if (rect == null || rect.rect.width <= 0.5f || rect.rect.height <= 0.5f)
                return;

            Vector3[] corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            Camera camera = GetCanvasCamera(rect);
            for (int i = 0; i < corners.Length; i++)
            {
                Vector2 screen = RectTransformUtility.WorldToScreenPoint(camera, corners[i]);
                minX = Mathf.Min(minX, screen.x);
                maxX = Mathf.Max(maxX, screen.x);
                minY = Mathf.Min(minY, screen.y);
            }
            found = true;
        }

        private static Vector2 GetLocalUnitsPerScreenPixel(RectTransform rect)
        {
            Camera camera = GetCanvasCamera(rect);
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    rect,
                    Vector2.zero,
                    camera,
                    out Vector2 origin)
                && RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    rect,
                    new Vector2(100f, 100f),
                    camera,
                    out Vector2 offset))
            {
                return new Vector2(
                    Mathf.Max(0.001f, Mathf.Abs(offset.x - origin.x) / 100f),
                    Mathf.Max(0.001f, Mathf.Abs(offset.y - origin.y) / 100f));
            }

            return Vector2.one;
        }

        private static Camera GetCanvasCamera(RectTransform rect)
        {
            Canvas canvas = rect != null ? rect.GetComponentInParent<Canvas>() : null;
            return canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.worldCamera
                : null;
        }

        private static float SafeScaleRatio(float numerator, float denominator)
        {
            float divisor = Mathf.Max(0.001f, Mathf.Abs(denominator));
            return Mathf.Clamp(Mathf.Abs(numerator) / divisor, 0.1f, 4f);
        }

        private static bool IsGraphicsOption(SettingsOptionType optionType)
        {
            return optionType == SettingsOptionType.TerrainGrass
                || optionType == SettingsOptionType.MotionBlur
                || optionType == SettingsOptionType.PixelRes
                || optionType == SettingsOptionType.AdvancedLighting;
        }

        private static Image CreateBorderLine(
            RectTransform parent,
            string name,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 position,
            Vector2 size)
        {
            var lineObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            RectTransform rect = lineObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            Image image = lineObject.GetComponent<Image>();
            image.raycastTarget = false;
            return image;
        }

        private static TMP_Text CreateStyledText(
            RectTransform parent,
            string name,
            TMP_Text template,
            string value,
            TextAlignmentOptions alignment)
        {
            var textObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            RectTransform rect = textObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);

            TextMeshProUGUI text = textObject.GetComponent<TextMeshProUGUI>();
            if (template != null)
            {
                text.font = template.font;
                text.fontSharedMaterial = template.fontSharedMaterial;
                text.fontSize = template.fontSize * SafeScaleRatio(
                    template.transform.lossyScale.y,
                    parent.lossyScale.y);
                text.fontStyle = template.fontStyle;
                text.characterSpacing = template.characterSpacing;
                text.wordSpacing = template.wordSpacing;
                text.lineSpacing = template.lineSpacing;
                text.color = template.color;
            }
            else
            {
                text.fontSize = 28f;
                text.color = Color.white;
            }

            text.text = value;
            text.alignment = alignment;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private static void PositionTopStrip(RectTransform rect, float y, float horizontalInset, float height)
        {
            if (rect == null)
                return;

            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, y);
            rect.sizeDelta = new Vector2(horizontalInset, height);
        }

        private static SettingsOption FindDropdownTemplate(Transform scope)
        {
            SettingsOption fallback = null;
            SettingsOption[] options = scope.GetComponentsInChildren<SettingsOption>(true);
            for (int i = 0; i < options.Length; i++)
            {
                SettingsOption option = options[i];
                if (option == null || option.GetComponentInChildren<TMP_Dropdown>(true) == null)
                    continue;

                if (option.optionType == SettingsOptionType.FramerateCap)
                    return option;
                if (fallback == null)
                    fallback = option;
            }

            return fallback;
        }

        private static TMP_Text FindText(Transform scope, string expected)
        {
            TMP_Text[] texts = scope.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                string value = texts[i] != null ? texts[i].text : null;
                if (!string.IsNullOrWhiteSpace(value)
                    && string.Equals(value.Trim(), expected, StringComparison.OrdinalIgnoreCase))
                {
                    return texts[i];
                }
            }

            return null;
        }

        private static TMP_Text FindRowLabelText(Transform row, TMP_Dropdown dropdown)
        {
            TMP_Text[] texts = row.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                TMP_Text text = texts[i];
                if (IsDropdownValueText(text, dropdown))
                    continue;

                if (!string.IsNullOrWhiteSpace(text.text)
                    && text.text.IndexOf("frame rate cap", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return text;
                }
            }

            for (int i = 0; i < texts.Length; i++)
            {
                TMP_Text text = texts[i];
                if (!IsDropdownValueText(text, dropdown) && text.gameObject.activeSelf)
                    return text;
            }

            return null;
        }

        private static bool IsDropdownValueText(TMP_Text text, TMP_Dropdown dropdown)
        {
            if (text == null || dropdown == null)
                return true;
            if (text == dropdown.captionText || text == dropdown.itemText)
                return true;
            return dropdown.template != null && text.transform.IsChildOf(dropdown.template);
        }

        private static void OnDropdownChanged(int value)
        {
            HudColorPreset preset = (HudColorPreset)Mathf.Clamp(value, 0, 3);
            UiTheme.PreviewPreset(preset);

            try
            {
                IngamePlayerSettings.Instance?.SetOption(SettingsOptionType.CancelOrConfirm, value);
            }
            catch (Exception e)
            {
                UiPlugin.Log?.LogDebug($"Could not mark native settings dirty after HUD color preview: {e.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(QuickMenuManager), "Start")]
    internal static class NativeHudColorQuickMenuPatch
    {
        [HarmonyPostfix]
        private static void Postfix(QuickMenuManager __instance)
        {
            NativeHudColorSettings.Inject(__instance);
        }
    }

    [HarmonyPatch(typeof(MenuManager), "Awake")]
    internal static class NativeHudColorMainMenuPatch
    {
        [HarmonyPostfix]
        private static void Postfix(MenuManager __instance)
        {
            NativeHudColorSettings.Inject(__instance);
        }
    }

    [HarmonyPatch(typeof(IngamePlayerSettings), nameof(IngamePlayerSettings.SaveChangedSettings))]
    internal static class NativeHudColorSavePatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            UiTheme.CommitPreview();
            PlayerHudSettings.CommitPreview();
            NativeHudColorSettings.RefreshDropdowns();
        }
    }

    [HarmonyPatch(typeof(IngamePlayerSettings), nameof(IngamePlayerSettings.DiscardChangedSettings))]
    internal static class NativeHudColorDiscardPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            UiTheme.RevertPreview();
            PlayerHudSettings.RevertPreview();
            NativeHudColorSettings.RefreshDropdowns();
        }
    }

    [HarmonyPatch(typeof(IngamePlayerSettings), nameof(IngamePlayerSettings.ResetSettingsToDefault))]
    internal static class NativeHudColorResetPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            UiTheme.CommitPreset(HudColorPreset.Default);
            PlayerHudSettings.ResetToDefaults();
            NativeHudColorSettings.RefreshDropdowns();
        }
    }
}
