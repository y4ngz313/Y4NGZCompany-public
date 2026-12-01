using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Param = Y4NGZCompany.Experience.UITheme.HudPrefabContract.Param;
using PlanetPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.PlanetCardPath;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>Draws vanilla's landing intro card with the theme's PlanetCard prefab (#1523 G3d).</summary>
    public sealed class HudPlanetCardPrefabRenderer : HudPrefabRenderer
    {
        /// <summary>
        /// Instantiates the prefab under <paramref name="parent"/>. The attachment claims no stock: the consumer
        /// that holds vanilla's card (<c>CinematicGraphics</c>) keeps it out of sight while this draws and hands it
        /// back, and shows it as it is when this attach fails.
        /// </summary>
        public HudPlanetCardPrefabRenderer(IHudPrefabSource source, Func<Transform> parent)
            : base(HudPrefabContract.PlanetCard, source, parent)
        {
        }

        internal override HudPrefabAttachment CreateAttachment(HudPrefabBinding binding) =>
            new HudPlanetCardPrefabAttachment(binding);
    }

    internal sealed class HudPlanetCardPrefabAttachment : HudPrefabAttachment, IHudPlanetCardView
    {
        private readonly Animator _animator;
        private readonly TextMeshProUGUI _headerLabel;
        private readonly TextMeshProUGUI _name;
        private readonly TextMeshProUGUI _summary;
        private readonly TextMeshProUGUI _security;
        private readonly TextMeshProUGUI _riskLabel;
        private readonly TextMeshProUGUI _riskValue;
        private string _headerLabelText;
        private string _nameText;
        private string _summaryText;
        private string _securityText;
        private int _securityActive = -1;
        private string _riskLabelText;
        private string _riskValueText;
        private int _rootActive = -1;

        internal HudPlanetCardPrefabAttachment(HudPrefabBinding binding)
            : base(binding, Array.Empty<string>())
        {
            // The clips alone write the root group; requiring it must not overwrite its alpha.
            binding.Require<CanvasGroup>(string.Empty);
            binding.Require<VerticalLayoutGroup>(string.Empty);
            binding.Require<ContentSizeFitter>(string.Empty);
            _animator = binding.Instance.GetComponent<Animator>();
            _headerLabel = binding.RequireText(PlanetPath.HeaderLabel);
            _name = binding.RequireText(PlanetPath.Name);
            _summary = binding.RequireText(PlanetPath.Summary);
            _security = binding.RequireText(PlanetPath.Security);
            SetSecurity(string.Empty);
            _riskLabel = binding.RequireText(PlanetPath.RiskLabel);
            _riskValue = binding.RequireText(PlanetPath.RiskValue);
            // The authored default state is Shown at alpha 1 and the Hidden hold has no clip, so the root stays
            // inactive until the first Show: attaching between intros never draws an empty card.
            WriteActive(Instance, ref _rootActive, false);
        }

        public void SetHeader(string label, string name)
        {
            WriteText(_headerLabel, ref _headerLabelText, label);
            WriteText(_name, ref _nameText, name);
        }

        public void SetSummary(string text) => WriteText(_summary, ref _summaryText, text);

        public void SetSecurity(string text)
        {
            WriteText(_security, ref _securityText, text);
            WriteActive(_security != null ? _security.gameObject : null, ref _securityActive, !string.IsNullOrEmpty(text));
        }

        public void SetRisk(string label, string value)
        {
            WriteText(_riskLabel, ref _riskLabelText, label);
            WriteText(_riskValue, ref _riskValueText, value);
        }

        protected override void Drive(HudMotionCue cue)
        {
            switch (cue)
            {
                case HudMotionCue.Show:
                    WriteActive(Instance, ref _rootActive, true);
                    Trigger(Param.Show);
                    // A root activated just now starts in the Shown state: sample the clip's first frame at once,
                    // so the card never draws one frame at full alpha before it fades in.
                    if ((object)_animator != null && _animator.isActiveAndEnabled)
                        _animator.Update(0f);
                    break;
                case HudMotionCue.Hide:
                    Trigger(Param.Hide);
                    break;
            }
        }
    }
}
