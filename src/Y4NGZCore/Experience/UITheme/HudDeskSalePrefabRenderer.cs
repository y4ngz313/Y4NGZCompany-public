using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DeskPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.DeskSalePath;
using Param = Y4NGZCompany.Experience.UITheme.HudPrefabContract.Param;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>Draws the Company desk's sale receipt with the theme's DeskSale prefab (#1523 G3d).</summary>
    public sealed class HudDeskSalePrefabRenderer : HudPrefabRenderer
    {
        /// <summary>
        /// Instantiates the prefab under <paramref name="parent"/>. The attachment claims no stock: the consumer
        /// that owns vanilla's RewardsScreen hides and hands it back, and draws it itself when this attach fails.
        /// </summary>
        public HudDeskSalePrefabRenderer(IHudPrefabSource source, Func<Transform> parent)
            : base(HudPrefabContract.DeskSale, source, parent)
        {
        }

        internal override HudPrefabAttachment CreateAttachment(HudPrefabBinding binding) =>
            new HudDeskSalePrefabAttachment(binding);
    }

    internal sealed class HudDeskSalePrefabAttachment : HudPrefabAttachment, IHudDeskSaleView
    {
        private const int RowCount = DeskPath.RowCount;
        private readonly Animator _animator;
        private readonly TextMeshProUGUI _heading;
        private readonly TextMeshProUGUI _scrollHint;
        private readonly TextMeshProUGUI _totalLabel;
        private readonly TextMeshProUGUI _totalValue;
        private readonly RectTransform _window;
        private readonly RectTransform _list;
        private readonly GameObject[] _rowNodes = new GameObject[RowCount];
        private readonly TextMeshProUGUI[] _names = new TextMeshProUGUI[RowCount];
        private readonly TextMeshProUGUI[] _values = new TextMeshProUGUI[RowCount];
        private readonly string[] _nameTexts = new string[RowCount];
        private readonly string[] _valueTexts = new string[RowCount];
        private readonly int[] _rowActive = UnsetStates(RowCount);
        private string _headingText;
        private string _hintText;
        private string _totalLabelText;
        private string _totalValueText;
        private int _hintActive = -1;
        private float _scroll;

        internal HudDeskSalePrefabAttachment(HudPrefabBinding binding)
            : base(binding, Array.Empty<string>())
        {
            // The clips alone write the root group; requiring it must not overwrite its alpha.
            binding.Require<CanvasGroup>(string.Empty);
            _animator = binding.Instance.GetComponent<Animator>();
            _heading = binding.RequireText(DeskPath.Heading);
            _scrollHint = binding.RequireText(DeskPath.ScrollHint);
            _window = binding.Require<RectTransform>(DeskPath.Rows);
            binding.Require<RectMask2D>(DeskPath.Rows);
            _list = binding.Require<RectTransform>(DeskPath.List);
            binding.Require<VerticalLayoutGroup>(DeskPath.List);
            binding.Require<ContentSizeFitter>(DeskPath.List);
            for (int i = 0; i < RowCount; i++)
            {
                string row = DeskPath.Row(i);
                RectTransform node = binding.Require<RectTransform>(row);
                _rowNodes[i] = node != null ? node.gameObject : null;
                _names[i] = binding.RequireText(row + "/" + DeskPath.Name);
                _values[i] = binding.RequireText(row + "/" + DeskPath.Value);
                // Receipt item names are literal data, not TMP markup (the code-drawn receipt does the same).
                if (_names[i] != null)
                    _names[i].richText = false;
                if (_values[i] != null)
                    _values[i].richText = false;
            }
            _totalLabel = binding.RequireText(DeskPath.TotalLabel);
            _totalValue = binding.RequireText(DeskPath.TotalValue);
        }

        public void SetHeading(string text) => WriteText(_heading, ref _headingText, text);

        public void SetRows(ReadOnlySpan<HudDeskSaleRow> rows)
        {
            int count = Math.Min(rows.Length, RowCount);
            bool changed = false;
            for (int i = 0; i < RowCount; i++)
            {
                bool active = i < count;
                if (active)
                {
                    changed |= WriteText(_names[i], ref _nameTexts[i], rows[i].Name);
                    changed |= WriteText(_values[i], ref _valueTexts[i], rows[i].Value);
                }
                changed |= WriteActive(_rowNodes[i], ref _rowActive[i], active);
            }

            if (!changed || !Alive || (object)_list == null)
                return;

            // The list's height follows its active rows; the scroll range needs it now.
            LayoutRebuilder.ForceRebuildLayoutImmediate(_list);
            ApplyScroll();
        }

        public void SetScroll(float fraction)
        {
            if (float.IsNaN(fraction))
                return;
            _scroll = Unit(fraction);
            ApplyScroll();
        }

        public void SetScrollHint(string text)
        {
            WriteText(_scrollHint, ref _hintText, text);
            WriteActive(_scrollHint != null ? _scrollHint.gameObject : null, ref _hintActive, !string.IsNullOrEmpty(text));
        }

        public void SetTotal(string label, string value)
        {
            WriteText(_totalLabel, ref _totalLabelText, label);
            WriteText(_totalValue, ref _totalValueText, value);
        }

        protected override void Drive(HudMotionCue cue)
        {
            switch (cue)
            {
                case HudMotionCue.Show:
                    Trigger(Param.Show);
                    // The authored default state is shown: sample the clip's first frame now, so the receipt
                    // never draws one frame at full alpha before it fades in.
                    if ((object)_animator != null && _animator.isActiveAndEnabled)
                        _animator.Update(0f);
                    break;
                case HudMotionCue.Hide:
                    Trigger(Param.Hide);
                    break;
            }
        }

        // The list hangs from the window's top; scrolling moves it up by the part of it past the window.
        private void ApplyScroll()
        {
            if (!Alive || (object)_list == null || (object)_window == null)
                return;

            float overflow = Mathf.Max(0f, _list.rect.height - _window.rect.height);
            Vector2 position = _list.anchoredPosition;
            float y = overflow * _scroll;
            if (position.y == y)
                return;
            position.y = y;
            _list.anchoredPosition = position;
        }
    }
}
