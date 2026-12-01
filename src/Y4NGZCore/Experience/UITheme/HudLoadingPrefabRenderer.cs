using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using LoadingPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.LoadingPath;
using Param = Y4NGZCompany.Experience.UITheme.HudPrefabContract.Param;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>Draws the cover while a moon loads with the theme's Loading prefab (#1523 G3d; #1523 G3g: a letterbox).</summary>
    public sealed class HudLoadingPrefabRenderer : HudPrefabRenderer
    {
        /// <summary>
        /// Instantiates the prefab under <paramref name="parent"/>. #1523 G3g: the letterbox leaves the ship visible between
        /// its bands, so while bound the attachment hides vanilla's loading children (<see cref="StockChildren"/>) through
        /// their CanvasGroups, never the view root's own group: the stock text, its enabled state and the root Animator stay
        /// vanilla's, and every claim is handed back when the instance goes. A failed attach claims nothing, so vanilla's
        /// loading screen shows as it is.
        /// </summary>
        public HudLoadingPrefabRenderer(IHudPrefabSource source, Func<Transform> parent)
            : base(HudPrefabContract.Loading, source, parent)
        {
        }

        /// <summary>
        /// The stock children claimed, relative to the view root (vanilla's <c>Canvas/LoadingText</c>, the
        /// <c>HUDManager.LoadingScreen</c> Animator): the full-screen darkening, the text band and its two lines.
        /// </summary>
        internal static readonly string[] StockChildren = { "DarkenScreen", "TextBG", "LoadText", "LoadTextB" };

        internal override HudPrefabAttachment CreateAttachment(HudPrefabBinding binding) =>
            new HudLoadingPrefabAttachment(binding);
    }

    internal sealed class HudLoadingPrefabAttachment : HudPrefabAttachment, IHudLoadingView
    {
        private readonly Animator _animator;
        private readonly TextMeshProUGUI _hint;
        private readonly TextMeshProUGUI _status;
        private readonly TextMeshProUGUI _moon;
        private readonly TextMeshProUGUI _weather;
        private readonly TextMeshProUGUI _contract;
        private string _hintText;
        private string _statusText;
        private string _moonText;
        private string _weatherText;
        private string _contractText;
        private int _hintActive = -1;
        private int _weatherActive = -1;
        private int _contractActive = -1;
        private int _rootActive = -1;

        internal HudLoadingPrefabAttachment(HudPrefabBinding binding)
            : base(binding, HudLoadingPrefabRenderer.StockChildren)
        {
            // The clips alone write the root group; requiring it must not overwrite its alpha.
            binding.Require<CanvasGroup>(string.Empty);
            binding.Require<Image>(LoadingPath.TopBand);
            binding.Require<Image>(LoadingPath.BottomBand);
            _animator = binding.Instance.GetComponent<Animator>();
            _moon = binding.RequireText(LoadingPath.Moon);
            _weather = binding.RequireText(LoadingPath.Weather);
            _contract = binding.RequireText(LoadingPath.Contract);
            _hint = binding.RequireText(LoadingPath.Hint);
            _status = binding.RequireText(LoadingPath.Status);
            // The authored default state is Shown at alpha 1 over the opaque bands and the Hidden hold has no clip,
            // so the root stays inactive until the first Show: attaching never covers the screen.
            WriteActive(Instance, ref _rootActive, false);
        }

        public void SetStatus(string text) => WriteText(_status, ref _statusText, text);

        public void SetHint(string text)
        {
            WriteText(_hint, ref _hintText, text);
            WriteActive(_hint != null ? _hint.gameObject : null, ref _hintActive, !string.IsNullOrEmpty(text));
        }

        public void SetMoon(string text) => WriteText(_moon, ref _moonText, text);

        public void SetWeather(string text)
        {
            WriteText(_weather, ref _weatherText, text);
            WriteActive(_weather != null ? _weather.gameObject : null, ref _weatherActive, !string.IsNullOrEmpty(text));
        }

        public void SetContract(string text)
        {
            WriteText(_contract, ref _contractText, text);
            WriteActive(_contract != null ? _contract.gameObject : null, ref _contractActive, !string.IsNullOrEmpty(text));
        }

        protected override void Drive(HudMotionCue cue)
        {
            switch (cue)
            {
                case HudMotionCue.Show:
                    WriteActive(Instance, ref _rootActive, true);
                    Trigger(Param.Show);
                    // A root activated just now starts in the Shown state: sample the clip's first frame at once,
                    // so the cover never draws one frame at full alpha before it fades in.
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
