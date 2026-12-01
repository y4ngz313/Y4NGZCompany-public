using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Param = Y4NGZCompany.Experience.UITheme.HudPrefabContract.Param;
using QuotaPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.QuotaBannersPath;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>Draws the days-left and new-quota banners with the theme's QuotaBanners prefab (#1523 G3d).</summary>
    public sealed class HudQuotaBannersPrefabRenderer : HudPrefabRenderer
    {
        /// <summary>
        /// Instantiates the prefab under <paramref name="parent"/>. The stock root is vanilla's ProfitQuotaMet:
        /// only its DaysLeft, MetQuota and NewQuota children are claimed, leaving the root's visibility readable.
        /// </summary>
        public HudQuotaBannersPrefabRenderer(IHudPrefabSource source, Func<Transform> parent)
            : base(HudPrefabContract.QuotaBanners, source, parent)
        {
        }

        internal override HudPrefabAttachment CreateAttachment(HudPrefabBinding binding) =>
            new HudQuotaBannersPrefabAttachment(binding);
    }

    internal sealed class HudQuotaBannersPrefabAttachment : HudPrefabAttachment, IHudQuotaBannersView
    {
        private static readonly string[] StockPanels = { "DaysLeft", "MetQuota", "NewQuota" };
        private readonly Animator _animator;
        private readonly TextMeshProUGUI _daysValue;
        private readonly TextMeshProUGUI _daysLabel;
        private readonly TextMeshProUGUI _quotaLabel;
        private readonly TextMeshProUGUI _quotaValue;
        private readonly TextMeshProUGUI _overtime;
        private readonly GameObject _met;
        private string _daysValueText;
        private string _daysLabelText;
        private string _quotaLabelText;
        private string _quotaValueText;
        private string _overtimeText;
        private int _overtimeActive = -1;
        private int _metActive = -1;
        private int _urgent = -1;
        private int _rootActive = -1;

        internal HudQuotaBannersPrefabAttachment(HudPrefabBinding binding)
            : base(binding, StockPanels)
        {
            // The clips alone write these three groups; requiring them must not overwrite their alpha.
            binding.Require<CanvasGroup>(string.Empty);
            _animator = binding.Instance.GetComponent<Animator>();
            binding.Require<RectTransform>(QuotaPath.DaysLeft);
            binding.Require<CanvasGroup>(QuotaPath.DaysLeft);
            binding.Require<VerticalLayoutGroup>(QuotaPath.DaysLeft);
            binding.Require<RectTransform>(QuotaPath.NewQuota);
            binding.Require<CanvasGroup>(QuotaPath.NewQuota);
            binding.Require<VerticalLayoutGroup>(QuotaPath.NewQuota);
            _daysValue = binding.RequireText(QuotaPath.DaysValue);
            _daysLabel = binding.RequireText(QuotaPath.DaysLabel);
            _quotaLabel = binding.RequireText(QuotaPath.QuotaLabel);
            _quotaValue = binding.RequireText(QuotaPath.QuotaValue);
            _overtime = binding.RequireText(QuotaPath.Overtime);
            TextMeshProUGUI met = binding.RequireText(QuotaPath.Met);
            _met = met != null ? met.gameObject : null;
            // Hidden is a motionless hold, not a hiding clip. Stay inactive until the first live cue so
            // an idle attach or theme rebind cannot draw the prefab's authored full-alpha days panel.
            WriteActive(Instance, ref _rootActive, false);
        }

        public void SetDaysLeft(string value, string label)
        {
            WriteText(_daysValue, ref _daysValueText, value);
            WriteText(_daysLabel, ref _daysLabelText, label);
        }

        public void SetUrgent(bool urgent)
        {
            int state = urgent ? 1 : 0;
            if (!Alive || _urgent == state)
                return;
            // Events set urgency before Show; retain it while the initially inactive Animator cannot accept it.
            _urgent = state;
            SetBool(Param.Urgent, urgent);
        }

        public void SetNewQuota(string label, string value)
        {
            WriteText(_quotaLabel, ref _quotaLabelText, label);
            WriteText(_quotaValue, ref _quotaValueText, value);
        }

        public void SetOvertime(string text)
        {
            WriteText(_overtime, ref _overtimeText, text);
            WriteActive(_overtime != null ? _overtime.gameObject : null, ref _overtimeActive, !string.IsNullOrEmpty(text));
        }

        public void SetMet(bool shown) => WriteActive(_met, ref _metActive, shown);

        protected override void Drive(HudMotionCue cue)
        {
            bool revealing = cue == HudMotionCue.Show || cue == HudMotionCue.Advance;
            if (revealing && _rootActive == 0)
            {
                WriteActive(Instance, ref _rootActive, true);
                if (_urgent >= 0)
                    SetBool(Param.Urgent, _urgent != 0);
            }
            switch (cue)
            {
                case HudMotionCue.Show:
                    Trigger(Param.Show);
                    break;
                case HudMotionCue.Advance:
                    Trigger(Param.Advance);
                    break;
                case HudMotionCue.Hide:
                    Trigger(Param.Hide);
                    break;
            }
            // Sample the first reveal frame before rendering; the clips retain sole ownership of alpha.
            if (revealing && (object)_animator != null && _animator.isActiveAndEnabled)
                _animator.Update(0f);
        }
    }
}
