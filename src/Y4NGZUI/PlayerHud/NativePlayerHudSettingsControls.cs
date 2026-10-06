using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    internal sealed class PlayerHudSettingsControlsMarker : MonoBehaviour
    {
        internal Toggle EnabledToggle;
        internal Slider ScaleSlider;
        internal TMP_Text ScaleValue;
        internal Slider OpacitySlider;
        internal TMP_Text OpacityValue;
        internal Toggle WarningsToggle;
        internal TMP_Text[] Labels;
        internal Image[] Backgrounds;
        internal Image[] Fills;
        internal Image[] Handles;

        private bool _subscribed;
        private bool _refreshing;

        private void OnEnable()
        {
            if (!_subscribed)
            {
                UiTheme.ThemeChanged += OnThemeChanged;
                PlayerHudSettings.SettingsChanged += OnSettingsChanged;
                _subscribed = true;
            }
            RefreshValues();
            ApplyTheme();
        }

        private void OnDisable()
        {
            if (!_subscribed)
                return;
            UiTheme.ThemeChanged -= OnThemeChanged;
            PlayerHudSettings.SettingsChanged -= OnSettingsChanged;
            _subscribed = false;
        }

        internal void BindListeners()
        {
            EnabledToggle.onValueChanged.AddListener(OnControlChanged);
            ScaleSlider.onValueChanged.AddListener(OnControlChanged);
            OpacitySlider.onValueChanged.AddListener(OnControlChanged);
            WarningsToggle.onValueChanged.AddListener(OnControlChanged);
        }

        internal void RefreshValues()
        {
            if (EnabledToggle == null || ScaleSlider == null || OpacitySlider == null || WarningsToggle == null)
                return;
            _refreshing = true;
            EnabledToggle.SetIsOnWithoutNotify(PlayerHudSettings.EffectiveEnabled);
            ScaleSlider.SetValueWithoutNotify(PlayerHudSettings.EffectiveScale);
            OpacitySlider.SetValueWithoutNotify(PlayerHudSettings.EffectiveOpacity);
            WarningsToggle.SetIsOnWithoutNotify(PlayerHudSettings.EffectiveWarnings);
            UpdateValueLabels();
            _refreshing = false;
        }

        internal void ApplyTheme()
        {
            if (Labels != null)
            {
                for (int i = 0; i < Labels.Length; i++)
                    if (Labels[i] != null)
                        Labels[i].color = UiTheme.White;
            }
            ApplyImages(Backgrounds, UiPalette.WithAlpha(UiTheme.Panel, 0.9f));
            ApplyImages(Fills, UiTheme.Accent);
            ApplyImages(Handles, UiTheme.White);
        }

        private void OnControlChanged(bool value) => Preview();
        private void OnControlChanged(float value) => Preview();

        private void Preview()
        {
            if (_refreshing)
                return;
            UpdateValueLabels();
            PlayerHudSettings.Preview(
                EnabledToggle.isOn,
                ScaleSlider.value,
                OpacitySlider.value,
                WarningsToggle.isOn);
            try { IngamePlayerSettings.Instance?.SetOption(SettingsOptionType.CancelOrConfirm, 0); }
            catch (Exception e) { UiPlugin.Log?.LogDebug($"Could not mark player HUD settings dirty: {e.Message}"); }
        }

        private void UpdateValueLabels()
        {
            if (ScaleValue != null)
                ScaleValue.text = $"{ScaleSlider.value:0.00}x";
            if (OpacityValue != null)
                OpacityValue.text = $"{Mathf.RoundToInt(OpacitySlider.value * 100f)}%";
        }

        private void OnThemeChanged(HudColorPreset preset) => ApplyTheme();
        private void OnSettingsChanged() => RefreshValues();

        private static void ApplyImages(Image[] images, Color color)
        {
            if (images == null)
                return;
            for (int i = 0; i < images.Length; i++)
                if (images[i] != null)
                    images[i].color = color;
        }
    }

    internal static class NativePlayerHudSettingsControls
    {
        private static readonly List<PlayerHudSettingsControlsMarker> Bindings = new List<PlayerHudSettingsControlsMarker>();

        internal static void Attach(Transform panel, TMP_Text textTemplate, Vector2 localPerPixel)
        {
            // #615 task 4.1: the master switch. The only caller is
            // NativeHudColorSettings.TryInject, which is already gated, so this is defence in
            // depth for a future second caller rather than a reachable second path today.
            if (!UiTheme.GlobalUiOverhaulEnabled)
                return;

            if (panel == null || panel.GetComponent<PlayerHudSettingsControlsMarker>() != null)
                return;

            var labels = new List<TMP_Text>();
            var backgrounds = new List<Image>();
            var fills = new List<Image>();
            var handles = new List<Image>();

            Toggle enabled = CreateToggle(panel, textTemplate, localPerPixel, "HUD enabled", 190f,
                labels, backgrounds, fills);
            Slider scale = CreateSlider(panel, textTemplate, localPerPixel, "Scale", 244f, 0.65f, 1.4f,
                out TMP_Text scaleValue, labels, backgrounds, fills, handles);
            Slider opacity = CreateSlider(panel, textTemplate, localPerPixel, "Opacity", 326f, 0.35f, 1f,
                out TMP_Text opacityValue, labels, backgrounds, fills, handles);
            Toggle warnings = CreateToggle(panel, textTemplate, localPerPixel, "Low-state warnings", 414f,
                labels, backgrounds, fills);

            var marker = panel.gameObject.AddComponent<PlayerHudSettingsControlsMarker>();
            marker.EnabledToggle = enabled;
            marker.ScaleSlider = scale;
            marker.ScaleValue = scaleValue;
            marker.OpacitySlider = opacity;
            marker.OpacityValue = opacityValue;
            marker.WarningsToggle = warnings;
            marker.Labels = labels.ToArray();
            marker.Backgrounds = backgrounds.ToArray();
            marker.Fills = fills.ToArray();
            marker.Handles = handles.ToArray();
            marker.BindListeners();
            marker.RefreshValues();
            marker.ApplyTheme();
            Bindings.Add(marker);
        }

        internal static void RefreshAll()
        {
            for (int i = Bindings.Count - 1; i >= 0; i--)
            {
                PlayerHudSettingsControlsMarker marker = Bindings[i];
                if (marker == null)
                {
                    Bindings.RemoveAt(i);
                    continue;
                }
                marker.RefreshValues();
                marker.ApplyTheme();
            }
        }

        private static Toggle CreateToggle(
            Transform parent,
            TMP_Text template,
            Vector2 units,
            string labelText,
            float topPixels,
            List<TMP_Text> labels,
            List<Image> backgrounds,
            List<Image> fills)
        {
            RectTransform row = CreateTopRow(parent, labelText.Replace(" ", string.Empty), units, topPixels, 38f);
            TMP_Text label = CreateText(row, template, labelText, TextAlignmentOptions.MidlineLeft);
            SetRect(label.rectTransform, Vector2.zero, new Vector2(0.78f, 1f), new Vector2(18f * units.x, 0f), Vector2.zero);
            labels.Add(label);

            Toggle toggle = row.gameObject.AddComponent<Toggle>();
            GameObject backObject = new GameObject("ToggleBackground", typeof(RectTransform), typeof(Image));
            backObject.transform.SetParent(row, false);
            RectTransform backRect = backObject.GetComponent<RectTransform>();
            backRect.anchorMin = new Vector2(1f, 0.5f);
            backRect.anchorMax = new Vector2(1f, 0.5f);
            backRect.pivot = new Vector2(1f, 0.5f);
            backRect.anchoredPosition = new Vector2(-18f * units.x, 0f);
            backRect.sizeDelta = new Vector2(48f * units.x, 24f * units.y);
            Image back = backObject.GetComponent<Image>();
            backgrounds.Add(back);

            GameObject checkObject = new GameObject("Checkmark", typeof(RectTransform), typeof(Image));
            checkObject.transform.SetParent(backRect, false);
            RectTransform checkRect = checkObject.GetComponent<RectTransform>();
            SetRect(checkRect, Vector2.zero, Vector2.one, new Vector2(4f * units.x, 4f * units.y), new Vector2(-4f * units.x, -4f * units.y));
            Image check = checkObject.GetComponent<Image>();
            fills.Add(check);

            toggle.targetGraphic = back;
            toggle.graphic = check;
            Navigation navigation = toggle.navigation;
            navigation.mode = Navigation.Mode.Automatic;
            toggle.navigation = navigation;
            return toggle;
        }

        private static Slider CreateSlider(
            Transform parent,
            TMP_Text template,
            Vector2 units,
            string labelText,
            float topPixels,
            float min,
            float max,
            out TMP_Text valueText,
            List<TMP_Text> labels,
            List<Image> backgrounds,
            List<Image> fills,
            List<Image> handles)
        {
            RectTransform row = CreateTopRow(parent, labelText.Replace(" ", string.Empty), units, topPixels, 70f);
            TMP_Text label = CreateText(row, template, labelText, TextAlignmentOptions.MidlineLeft);
            SetRect(label.rectTransform, new Vector2(0f, 0.48f), new Vector2(0.75f, 1f), new Vector2(18f * units.x, 0f), Vector2.zero);
            labels.Add(label);
            valueText = CreateText(row, template, string.Empty, TextAlignmentOptions.MidlineRight);
            SetRect(valueText.rectTransform, new Vector2(0.72f, 0.48f), Vector2.one, Vector2.zero, new Vector2(-18f * units.x, 0f));
            labels.Add(valueText);

            GameObject sliderObject = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
            sliderObject.transform.SetParent(row, false);
            RectTransform sliderRect = sliderObject.GetComponent<RectTransform>();
            SetRect(sliderRect, new Vector2(0f, 0f), new Vector2(1f, 0.44f), new Vector2(18f * units.x, 6f * units.y), new Vector2(-18f * units.x, -4f * units.y));

            GameObject backObject = new GameObject("Background", typeof(RectTransform), typeof(Image));
            backObject.transform.SetParent(sliderRect, false);
            RectTransform backRect = backObject.GetComponent<RectTransform>();
            SetRect(backRect, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, Vector2.zero);
            backRect.sizeDelta = new Vector2(0f, 8f * units.y);
            Image back = backObject.GetComponent<Image>();
            backgrounds.Add(back);

            GameObject fillAreaObject = new GameObject("FillArea", typeof(RectTransform));
            fillAreaObject.transform.SetParent(sliderRect, false);
            RectTransform fillArea = fillAreaObject.GetComponent<RectTransform>();
            SetRect(fillArea, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            GameObject fillObject = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillObject.transform.SetParent(fillArea, false);
            RectTransform fillRect = fillObject.GetComponent<RectTransform>();
            SetRect(fillRect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Image fill = fillObject.GetComponent<Image>();
            fills.Add(fill);

            GameObject handleAreaObject = new GameObject("HandleArea", typeof(RectTransform));
            handleAreaObject.transform.SetParent(sliderRect, false);
            RectTransform handleArea = handleAreaObject.GetComponent<RectTransform>();
            SetRect(handleArea, Vector2.zero, Vector2.one, new Vector2(7f * units.x, 0f), new Vector2(-7f * units.x, 0f));
            GameObject handleObject = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handleObject.transform.SetParent(handleArea, false);
            RectTransform handleRect = handleObject.GetComponent<RectTransform>();
            handleRect.sizeDelta = new Vector2(14f * units.x, 24f * units.y);
            Image handle = handleObject.GetComponent<Image>();
            handles.Add(handle);

            Slider slider = sliderObject.GetComponent<Slider>();
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = false;
            slider.fillRect = fillRect;
            slider.handleRect = handleRect;
            slider.targetGraphic = handle;
            slider.direction = Slider.Direction.LeftToRight;
            Navigation navigation = slider.navigation;
            navigation.mode = Navigation.Mode.Automatic;
            slider.navigation = navigation;
            return slider;
        }

        private static RectTransform CreateTopRow(Transform parent, string name, Vector2 units, float top, float height)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -top * units.y);
            rect.sizeDelta = new Vector2(0f, height * units.y);
            return rect;
        }

        private static TMP_Text CreateText(RectTransform parent, TMP_Text template, string value, TextAlignmentOptions alignment)
        {
            var go = new GameObject("Label", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<TextMeshProUGUI>();
            if (template != null)
            {
                text.font = template.font;
                text.fontSize = template.fontSize;
                text.fontStyle = template.fontStyle;
                text.characterSpacing = template.characterSpacing;
            }
            else
                text.fontSize = 24f;
            text.text = value;
            text.alignment = alignment;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private static void SetRect(RectTransform rect, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }
    }
}
