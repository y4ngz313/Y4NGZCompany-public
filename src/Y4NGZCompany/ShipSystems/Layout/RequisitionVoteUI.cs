using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Y4NGZCompany.ShipSystems.Layout
{
    internal sealed class RequisitionVoteUI
    {
        private const float ResultHoldSeconds = 3.0f;

        private GameObject _root;
        private CanvasGroup _group;
        private TextMeshProUGUI _headerText;
        private TextMeshProUGUI _statusText;
        private TextMeshProUGUI _timerText;
        private UpgradeCard[] _cards = Array.Empty<UpgradeCard>();
        private Action<int> _onVote;
        private ShipUpgradeId[] _options = Array.Empty<ShipUpgradeId>();
        private float _endsAt;
        private float _hideAt;
        private bool _showingResult;
        private int _localVote = -1;

        internal void Show(ShipUpgradeId[] options, float seconds, Action<int> onVote)
        {
            EnsureBuilt();
            _options = options ?? Array.Empty<ShipUpgradeId>();
            _onVote = onVote;
            _endsAt = Time.unscaledTime + Mathf.Max(1f, seconds);
            _hideAt = 0f;
            _showingResult = false;
            _localVote = -1;

            _root.SetActive(true);
            _group.alpha = 1f;
            _group.blocksRaycasts = true;
            _group.interactable = true;

            _headerText.text = "COMPANY REQUISITION";
            _statusText.text = "QUOTA ACCEPTED. SELECT ONE SHIP AUTHORIZATION.";

            for (int i = 0; i < _cards.Length; i++)
            {
                bool active = i < _options.Length;
                _cards[i].Root.SetActive(active);
                if (!active) continue;

                ShipUpgradeDefinition definition = ShipUpgradeCatalog.Get(_options[i]);
                _cards[i].Bind(i, definition, OnCardClicked);
                _cards[i].SetSelected(false);
                _cards[i].SetVotes(0);
            }

            Tick();
        }

        internal void Tick()
        {
            if (_root == null || !_root.activeSelf) return;

            if (_showingResult)
            {
                if (Time.unscaledTime >= _hideAt)
                    HideImmediate();
                return;
            }

            float remaining = Mathf.Max(0f, _endsAt - Time.unscaledTime);
            _timerText.text = $"AUTO SELECT IN {Mathf.CeilToInt(remaining):00}";

            if (_localVote < 0)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) OnCardClicked(0);
                if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) OnCardClicked(1);
                if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3)) OnCardClicked(2);
                if (Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.Keypad4)) OnCardClicked(3);
            }
        }

        internal void SetVoteCounts(int[] counts)
        {
            if (_cards == null || counts == null) return;
            for (int i = 0; i < _cards.Length && i < counts.Length; i++)
                _cards[i].SetVotes(counts[i]);
        }

        internal void SetLocalVote(int optionIndex)
        {
            _localVote = optionIndex;
            for (int i = 0; i < _cards.Length; i++)
                _cards[i].SetSelected(i == optionIndex);
            _statusText.text = "BALLOT TRANSMITTED. WAITING FOR CREW.";
        }

        internal void ShowResult(ShipUpgradeId winner)
        {
            EnsureBuilt();
            _root.SetActive(true);
            _group.alpha = 1f;
            _group.blocksRaycasts = false;
            _group.interactable = false;

            _showingResult = true;
            _hideAt = Time.unscaledTime + ResultHoldSeconds;
            ShipUpgradeDefinition definition = ShipUpgradeCatalog.Get(winner);

            _headerText.text = "REQUISITION APPROVED";
            _statusText.text = $"{definition.Title}: {definition.ShortDescription}";
            _timerText.text = "SHIP RELEASED";

            for (int i = 0; i < _cards.Length; i++)
            {
                bool selected = i < _options.Length && _options[i] == winner;
                _cards[i].Root.SetActive(selected);
                if (selected)
                {
                    _cards[i].Bind(i, definition, null);
                    _cards[i].SetSelected(true);
                }
            }
        }

        internal void HideImmediate()
        {
            if (_root == null) return;
            _root.SetActive(false);
            _group.blocksRaycasts = false;
            _group.interactable = false;
            _showingResult = false;
            _localVote = -1;
        }

        private void OnCardClicked(int index)
        {
            if (_showingResult || _localVote >= 0) return;
            if (index < 0 || index >= _options.Length) return;
            _onVote?.Invoke(index);
        }

        private void EnsureBuilt()
        {
            if (_root != null) return;

            _root = new GameObject("LGUShipSystems_RequisitionUI");
            UnityEngine.Object.DontDestroyOnLoad(_root);

            Canvas canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 220;

            CanvasScaler scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            _root.AddComponent<GraphicRaycaster>();
            _group = _root.AddComponent<CanvasGroup>();

            Image scrim = CreateImage(_root.transform, "Scrim", new Color(0f, 0f, 0f, 0.76f));
            Stretch(scrim.rectTransform);

            RectTransform panel = CreateRect(_root.transform, "RequisitionPanel");
            panel.anchorMin = new Vector2(0.5f, 0.5f);
            panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.sizeDelta = new Vector2(1410f, 690f);
            panel.anchoredPosition = new Vector2(0f, 4f);

            Image panelBack = panel.gameObject.AddComponent<Image>();
            panelBack.color = ShipUiTheme.MonitorBackground;
            CreateBorder(panel, ShipUiTheme.UiAccentDim, 3f);

            _headerText = CreateText(panel, "Header", "COMPANY REQUISITION", 42f, FontStyles.Bold, TextAlignmentOptions.Left, ShipUiTheme.UiAccent);
            RectTransform headerRt = _headerText.rectTransform;
            headerRt.anchorMin = new Vector2(0f, 1f);
            headerRt.anchorMax = new Vector2(1f, 1f);
            headerRt.pivot = new Vector2(0.5f, 1f);
            headerRt.offsetMin = new Vector2(42f, -98f);
            headerRt.offsetMax = new Vector2(-380f, -28f);

            _timerText = CreateText(panel, "Timer", "", 26f, FontStyles.Bold, TextAlignmentOptions.Right, ShipUiTheme.UiAccentDim);
            RectTransform timerRt = _timerText.rectTransform;
            timerRt.anchorMin = new Vector2(1f, 1f);
            timerRt.anchorMax = new Vector2(1f, 1f);
            timerRt.pivot = new Vector2(1f, 1f);
            timerRt.sizeDelta = new Vector2(340f, 50f);
            timerRt.anchoredPosition = new Vector2(-42f, -35f);

            _statusText = CreateText(panel, "Status", "", 23f, FontStyles.Normal, TextAlignmentOptions.Left, ShipUiTheme.UiAccentDim);
            RectTransform statusRt = _statusText.rectTransform;
            statusRt.anchorMin = new Vector2(0f, 1f);
            statusRt.anchorMax = new Vector2(1f, 1f);
            statusRt.pivot = new Vector2(0.5f, 1f);
            statusRt.offsetMin = new Vector2(44f, -135f);
            statusRt.offsetMax = new Vector2(-44f, -98f);

            RectTransform cardRow = CreateRect(panel, "Cards");
            cardRow.anchorMin = new Vector2(0f, 0f);
            cardRow.anchorMax = new Vector2(1f, 1f);
            cardRow.offsetMin = new Vector2(38f, 38f);
            cardRow.offsetMax = new Vector2(-38f, -165f);

            _cards = new UpgradeCard[4];
            for (int i = 0; i < _cards.Length; i++)
            {
                RectTransform card = CreateRect(cardRow, $"UpgradeCard_{i + 1}");
                card.anchorMin = new Vector2(0f, 0f);
                card.anchorMax = new Vector2(0f, 1f);
                card.pivot = new Vector2(0f, 0.5f);
                card.sizeDelta = new Vector2(316f, 0f);
                card.anchoredPosition = new Vector2(i * 336f, 0f);
                _cards[i] = new UpgradeCard(card);
            }

            _root.SetActive(false);
        }

        private static RectTransform CreateRect(Transform parent, string name)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.AddComponent<RectTransform>();
        }

        private static Image CreateImage(Transform parent, string name, Color color)
        {
            RectTransform rt = CreateRect(parent, name);
            Image image = rt.gameObject.AddComponent<Image>();
            image.color = color;
            return image;
        }

        private static TextMeshProUGUI CreateText(Transform parent, string name, string text, float size, FontStyles style, TextAlignmentOptions alignment, Color color)
        {
            RectTransform rt = CreateRect(parent, name);
            TextMeshProUGUI tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.alignment = alignment;
            tmp.color = color;
            tmp.enableWordWrapping = true;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.richText = true;
            AssignVanillaFont(tmp);
            return tmp;
        }

        private static void AssignVanillaFont(TextMeshProUGUI tmp)
        {
            if (HUDManager.Instance != null && HUDManager.Instance.clockNumber != null && HUDManager.Instance.clockNumber.font != null)
            {
                tmp.font = HUDManager.Instance.clockNumber.font;
                return;
            }

            TMP_FontAsset[] fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            for (int i = 0; i < fonts.Length; i++)
            {
                TMP_FontAsset font = fonts[i];
                if (font == null) continue;
                if (font.name.IndexOf("3270", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    font.name.IndexOf("terminal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    font.name.IndexOf("edunline", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    tmp.font = font;
                    return;
                }
            }
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static void CreateBorder(RectTransform parent, Color color, float thickness)
        {
            CreateBorderEdge(parent, "BorderTop", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -thickness), Vector2.zero, color);
            CreateBorderEdge(parent, "BorderBottom", Vector2.zero, new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, thickness), color);
            CreateBorderEdge(parent, "BorderLeft", Vector2.zero, new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(thickness, 0f), color);
            CreateBorderEdge(parent, "BorderRight", new Vector2(1f, 0f), Vector2.one, new Vector2(1f, 0.5f), new Vector2(-thickness, 0f), Vector2.zero, color);
        }

        private static void CreateBorderEdge(RectTransform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 offsetMin, Vector2 offsetMax, Color color)
        {
            Image image = CreateImage(parent, name, color);
            RectTransform rt = image.rectTransform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }

        private sealed class UpgradeCard
        {
            internal GameObject Root => Rect.gameObject;

            private readonly RectTransform Rect;
            private readonly Image _background;
            private readonly Image _accent;
            private readonly TextMeshProUGUI _number;
            private readonly TextMeshProUGUI _title;
            private readonly TextMeshProUGUI _icon;
            private readonly TextMeshProUGUI _description;
            private readonly TextMeshProUGUI _flavor;
            private readonly TextMeshProUGUI _votes;
            private readonly Button _button;

            private int _index;
            private Action<int> _onClick;

            internal UpgradeCard(RectTransform rect)
            {
                Rect = rect;
                _background = rect.gameObject.AddComponent<Image>();
                _background.color = ShipUiTheme.MonitorBackground;
                CreateBorder(rect, ShipUiTheme.UiAccentDim, 2f);

                _button = rect.gameObject.AddComponent<Button>();
                _button.transition = Selectable.Transition.ColorTint;
                _button.targetGraphic = _background;
                ColorBlock colors = _button.colors;
                colors.normalColor = _background.color;
                colors.highlightedColor = ShipUiTheme.MonitorBackplate;
                colors.pressedColor = ShipUiTheme.UiAccentFaint;
                colors.selectedColor = colors.highlightedColor;
                _button.colors = colors;
                _button.onClick.AddListener(() => _onClick?.Invoke(_index));

                _accent = CreateImage(rect, "Accent", ShipUiTheme.UiAccentFaint);
                RectTransform accentRt = _accent.rectTransform;
                accentRt.anchorMin = new Vector2(0f, 1f);
                accentRt.anchorMax = new Vector2(1f, 1f);
                accentRt.pivot = new Vector2(0.5f, 1f);
                accentRt.offsetMin = new Vector2(0f, -6f);
                accentRt.offsetMax = Vector2.zero;

                _number = CreateText(rect, "Number", "", 22f, FontStyles.Bold, TextAlignmentOptions.Left, ShipUiTheme.UiAccentDim);
                _number.rectTransform.anchorMin = new Vector2(0f, 1f);
                _number.rectTransform.anchorMax = new Vector2(0f, 1f);
                _number.rectTransform.pivot = new Vector2(0f, 1f);
                _number.rectTransform.sizeDelta = new Vector2(56f, 32f);
                _number.rectTransform.anchoredPosition = new Vector2(18f, -23f);

                _title = CreateText(rect, "Title", "", 30f, FontStyles.Bold, TextAlignmentOptions.Left, ShipUiTheme.UiAccent);
                _title.rectTransform.anchorMin = new Vector2(0f, 1f);
                _title.rectTransform.anchorMax = new Vector2(1f, 1f);
                _title.rectTransform.pivot = new Vector2(0.5f, 1f);
                _title.rectTransform.offsetMin = new Vector2(62f, -68f);
                _title.rectTransform.offsetMax = new Vector2(-18f, -18f);
                _title.enableWordWrapping = false;

                Image iconBack = CreateImage(rect, "IconBack", new Color(0f, 0f, 0f, 0.28f));
                RectTransform iconBackRt = iconBack.rectTransform;
                iconBackRt.anchorMin = new Vector2(0.5f, 1f);
                iconBackRt.anchorMax = new Vector2(0.5f, 1f);
                iconBackRt.pivot = new Vector2(0.5f, 1f);
                iconBackRt.sizeDelta = new Vector2(238f, 134f);
                iconBackRt.anchoredPosition = new Vector2(0f, -92f);
                CreateBorder(iconBackRt, ShipUiTheme.UiAccentFaint, 2f);

                _icon = CreateText(iconBackRt, "Icon", "", 54f, FontStyles.Bold, TextAlignmentOptions.Center, ShipUiTheme.UiAccentDim);
                Stretch(_icon.rectTransform);
                _icon.fontSize = 48f;

                _description = CreateText(rect, "Description", "", 21f, FontStyles.Normal, TextAlignmentOptions.TopLeft, ShipUiTheme.UiAccentDim);
                _description.rectTransform.anchorMin = new Vector2(0f, 0f);
                _description.rectTransform.anchorMax = new Vector2(1f, 1f);
                _description.rectTransform.offsetMin = new Vector2(22f, 132f);
                _description.rectTransform.offsetMax = new Vector2(-22f, -250f);

                _flavor = CreateText(rect, "Flavor", "", 17f, FontStyles.Normal, TextAlignmentOptions.TopLeft, ShipUiTheme.UiAccentDim);
                _flavor.rectTransform.anchorMin = new Vector2(0f, 0f);
                _flavor.rectTransform.anchorMax = new Vector2(1f, 0f);
                _flavor.rectTransform.pivot = new Vector2(0.5f, 0f);
                _flavor.rectTransform.offsetMin = new Vector2(22f, 58f);
                _flavor.rectTransform.offsetMax = new Vector2(-22f, 127f);

                _votes = CreateText(rect, "Votes", "0 VOTES", 20f, FontStyles.Bold, TextAlignmentOptions.Right, ShipUiTheme.UiAccentDim);
                _votes.rectTransform.anchorMin = new Vector2(0f, 0f);
                _votes.rectTransform.anchorMax = new Vector2(1f, 0f);
                _votes.rectTransform.pivot = new Vector2(0.5f, 0f);
                _votes.rectTransform.offsetMin = new Vector2(22f, 18f);
                _votes.rectTransform.offsetMax = new Vector2(-22f, 50f);
            }

            internal void Bind(int index, ShipUpgradeDefinition definition, Action<int> onClick)
            {
                _index = index;
                _onClick = onClick;
                _button.interactable = onClick != null;

                _number.text = $"[{index + 1}]";
                _title.text = definition.Title;
                _icon.text = BuildIcon(definition);
                _description.text = definition.ShortDescription;
                _flavor.text = definition.Flavor;
                Color accent = ShipUiTheme.BlueMode ? ShipUiTheme.UiAccent : definition.Accent;
                _accent.color = new Color(accent.r, accent.g, accent.b, 0.55f);
                _icon.color = accent;
            }

            internal void SetSelected(bool selected)
            {
                _background.color = selected
                    ? ShipUiTheme.MonitorBackplate
                    : ShipUiTheme.MonitorBackground;
            }

            internal void SetVotes(int votes)
            {
                _votes.text = votes == 1 ? "1 VOTE" : $"{votes} VOTES";
            }

            private static string BuildIcon(ShipUpgradeDefinition definition)
            {
                string code = definition.IconCode;
                return $"-- {code} --\n|      |\n| {code} |\n|______|";
            }
        }
    }
}
