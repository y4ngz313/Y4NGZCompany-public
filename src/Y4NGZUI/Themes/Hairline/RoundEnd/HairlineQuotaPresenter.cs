using System;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 G3d: mirrors the still-running vanilla quota animation into its authored view. The stock animator,
    /// texts and wipe rects remain untouched; LateUpdate observes their completed writes, including the counting
    /// amount and the met/overtime lanes. No timing or quota calculation is duplicated here.
    /// </summary>
    internal sealed class HairlineQuotaPresenter : HudSurfaceAttachment, IHudQuotaBannersView
    {
        private readonly Transform _root;
        private readonly TMP_Text _days;
        private readonly TMP_Text _quota;
        private readonly TMP_Text _label;
        private readonly TMP_Text _bonus;
        private readonly RectTransform _daysMask;
        private readonly RectTransform _quotaMask;
        private readonly RectTransform _met;
        private readonly CanvasGroup[] _ancestors;
        private readonly HudSurfaceAttachment _prefab;
        private readonly IHudQuotaBannersView _view;
        private QuotaTicker _ticker;
        private string _daysText;
        private int _shown;
        private int _pending;
        private bool _hidden;
        private bool _disposed;

        private HairlineQuotaPresenter(Transform root, HUDManager hud, TMP_Text label, RectTransform daysMask,
            RectTransform quotaMask, RectTransform met, HudSurfaceAttachment prefab, IHudQuotaBannersView view)
        {
            _root = root;
            _days = hud.profitQuotaDaysLeftText;
            _quota = hud.newProfitQuotaText;
            _label = label;
            _bonus = hud.reachedProfitQuotaBonusText;
            _daysMask = daysMask;
            _quotaMask = quotaMask;
            _met = met;
            _ancestors = root.GetComponentsInParent<CanvasGroup>(true);
            _prefab = prefab;
            _view = view;
            // A theme switched while the banner is already up gets vanilla's current urgency. An actual
            // DisplayDaysLeft call supplies its argument through SetUrgent before its Show cue.
            _view.SetUrgent(hud.reachedProfitQuotaAnimator.GetCurrentAnimatorStateInfo(0).IsName("NewQuotaDaysLeft"));
        }

        internal static HairlineQuotaPresenter Attach(Transform root, HUDManager hud,
            HudQuotaBannersPrefabRenderer renderer, Transform parent)
        {
            if (root == null || hud == null || parent == null || hud.reachedProfitQuotaAnimator == null
                || hud.reachedProfitQuotaAnimator.transform != root || hud.profitQuotaDaysLeftText == null
                || hud.newProfitQuotaText == null || hud.reachedProfitQuotaBonusText == null)
                return null;

            Transform daysPanel = root.Find("DaysLeft");
            Transform quotaPanel = root.Find("NewQuota");
            Transform metPanel = root.Find("MetQuota");
            Transform daysBacking = hud.profitQuotaDaysLeftText.transform.parent;
            var daysMask = daysBacking != null ? daysBacking.parent as RectTransform : null;
            var quotaMask = hud.newProfitQuotaText.transform.parent as RectTransform;
            var met = metPanel != null ? metPanel.Find("Image") as RectTransform : null;
            Transform labelNode = quotaMask != null ? quotaMask.Find("MetQuotaText") : null;
            TMP_Text label = labelNode != null ? labelNode.GetComponent<TMP_Text>() : null;
            // Verify the source before the prefab is allowed to claim any stock. A replaced hierarchy stays vanilla.
            if (daysPanel == null || quotaPanel == null || met == null || label == null
                || daysMask == null || !daysMask.IsChildOf(daysPanel)
                || quotaMask == null || !quotaMask.IsChildOf(quotaPanel)
                || !hud.reachedProfitQuotaBonusText.transform.IsChildOf(metPanel))
                return null;

            HudSurfaceAttachment prefab = renderer.Attach(root);
            if (!(prefab is IHudQuotaBannersView view))
            {
                prefab?.Dispose();
                return null;
            }

            HairlineQuotaPresenter presenter = null;
            try
            {
                presenter = new HairlineQuotaPresenter(root, hud, label, daysMask, quotaMask, met, prefab, view);
                // The independent parent remains active when vanilla deactivates a banner; the last Hide must run too.
                presenter._ticker = parent.gameObject.AddComponent<QuotaTicker>();
                presenter._ticker.Presenter = presenter;
                return presenter;
            }
            catch
            {
                if (presenter != null)
                    presenter.Dispose();
                else
                    prefab.Dispose();
                throw;
            }
        }

        public override void Refresh()
        {
            if (_disposed)
                return;
            if (_root == null || _days == null || _quota == null || _label == null || _bonus == null
                || _daysMask == null || _quotaMask == null || _met == null)
            {
                Dispose();
                return;
            }

            _prefab.Refresh();
            string days = _days.text ?? string.Empty;
            if (!string.Equals(_daysText, days, StringComparison.Ordinal))
            {
                _daysText = days;
                // Vanilla writes "1 Day Left" / "3 Days Left" into one text. Split only on a changed
                // string, preserving its actual count and caption rather than supplying prefab placeholders.
                int end = 0;
                while (end < days.Length && !char.IsWhiteSpace(days[end]))
                    end++;
                int caption = end;
                while (caption < days.Length && char.IsWhiteSpace(days[caption]))
                    caption++;
                _view.SetDaysLeft(days.Substring(0, end), days.Substring(caption));
            }
            bool quotaVisible = Visible(_quotaMask);
            _view.SetNewQuota(quotaVisible ? _label.text : string.Empty, quotaVisible ? _quota.text : string.Empty);
            _view.SetMet(Visible(_met));
            _view.SetOvertime(_bonus.isActiveAndEnabled ? _bonus.text : string.Empty);
            GameplayHudHost.SetPrefabLayerAlpha(HudSurface.Quota, StockAlpha());
        }

        private void Tick()
        {
            Refresh();
            if (_disposed)
                return;
            int page = _hidden ? 0 : Visible(_daysMask) ? 1
                : Visible(_quotaMask) || Visible(_met) || (_bonus.isActiveAndEnabled && !string.IsNullOrEmpty(_bonus.text)) ? 2 : 0;
            if (page != _shown || (page != 0 && page == _pending))
            {
                _view.Play(page == 1 ? HudMotionCue.Show : page == 2 ? HudMotionCue.Advance : HudMotionCue.Hide);
                _shown = page;
                if (page == _pending)
                    _pending = 0;
            }
        }

        public override float Play(HudMotionCue cue)
        {
            if (_disposed)
                return 0f;
            switch (cue)
            {
                case HudMotionCue.Show:
                    _hidden = false;
                    _pending = 1;
                    break;
                case HudMotionCue.Advance:
                    _hidden = false;
                    _pending = 2;
                    break;
                case HudMotionCue.Hide:
                    _hidden = true;
                    _pending = 0;
                    break;
            }
            return 0f;
        }

        public void SetDaysLeft(string value, string label) => _view.SetDaysLeft(value, label);
        public void SetUrgent(bool urgent) => _view.SetUrgent(urgent);
        public void SetNewQuota(string label, string value) => _view.SetNewQuota(label, value);
        public void SetOvertime(string text) => _view.SetOvertime(text);
        public void SetMet(bool shown) => _view.SetMet(shown);

        public override void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            if (_ticker != null)
            {
                _ticker.Presenter = null;
                UnityEngine.Object.Destroy(_ticker);
                _ticker = null;
            }
            _prefab.Dispose();
            GameplayHudHost.SetPrefabLayerAlpha(HudSurface.Quota, 1f);
        }

        private float StockAlpha()
        {
            if (!_root.gameObject.activeInHierarchy)
                return 0f;
            float alpha = 1f;
            for (int i = 0; i < _ancestors.Length; i++)
            {
                CanvasGroup group = _ancestors[i];
                if (group == null || !group.enabled)
                    continue;
                alpha *= group.alpha;
                if (group.ignoreParentGroups)
                    break;
            }
            return alpha;
        }

        private static bool Visible(RectTransform rect) => rect.gameObject.activeInHierarchy && rect.rect.height > 0f;

        private sealed class QuotaTicker : MonoBehaviour
        {
            internal HairlineQuotaPresenter Presenter;
            private void LateUpdate() => Presenter?.Tick();
            private void OnDestroy() => Presenter?.Dispose();
        }
    }
}
