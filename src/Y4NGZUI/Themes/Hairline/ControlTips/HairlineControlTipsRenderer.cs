using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 (H1, S10): Hairline's <see cref="HudSurface.ControlTips"/> renderer. ControlTips has two consumer
    /// views, so the root picks the attachment (<see cref="PromptPresentationPolicy.RootView"/>): the combat
    /// reticle's root (it carries <see cref="CombatReticleHud"/>) gets <see cref="HairlineReticleAttachment"/>;
    /// the prompt overlay's host gets the bundle's ControlTips prefab, one cached
    /// <see cref="HudControlTipsPrefabRenderer"/> whose instance goes under the overlay's prefab host
    /// (<see cref="Y4ngzPromptOverlay.PrefabHost"/>), outside the prompt host the prefab hides; any other root
    /// keeps its own view.
    /// </summary>
    internal sealed class HairlineControlTipsRenderer : HudSurfaceRenderer
    {
        private readonly HudControlTipsPrefabRenderer _prompt;
        private readonly Func<Transform> _promptHost;

        /// <exception cref="ArgumentNullException"><paramref name="assets"/> is null.</exception>
        internal HairlineControlTipsRenderer(IThemePrefabAssets assets)
        {
            if (assets == null)
                throw new ArgumentNullException(nameof(assets));
            _promptHost = () => Y4ngzPromptOverlay.PrefabHost(assets.PrefabParent(HudSurface.ControlTips));
            _prompt = new HudControlTipsPrefabRenderer(
                assets.PrefabSource(HudTheme.Hairline, HudPrefabContract.ControlTips),
                _promptHost);
        }

        /// <summary>
        /// #1882 (R2b): the Cursor node of the ControlTips prefab instance last attached under the prompt host, which the
        /// HUD scale holds at its authored size; resolved once per instance, as it attaches. Unity-null once that instance
        /// is destroyed.
        /// </summary>
        internal static RectTransform PromptCursor { get; private set; }

        public override HudSurfaceAttachment Attach(Transform root)
        {
            bool reticleRoot = root != null && root.GetComponent<CombatReticleHud>() != null;
            switch (PromptPresentationPolicy.RootView(reticleRoot, Y4ngzPromptOverlay.IsPromptHost(root)))
            {
                case ControlTipsRootView.Reticle:
                    return BindReticle(root);
                case ControlTipsRootView.Prompt:
                    HudSurfaceAttachment prompt = _prompt.Attach(root);
                    if (prompt != null)
                        PromptCursor = NewestCursor(_promptHost());
                    return prompt;
                default:
                    return null;
            }
        }

        // The prefab renderer instantiates each instance under the host, which appends it as the host's last child.
        private static RectTransform NewestCursor(Transform host)
        {
            int count = host != null ? host.childCount : 0;
            return count > 0 ? host.GetChild(count - 1).Find(HudPrefabContract.ControlTipsPath.Cursor) as RectTransform : null;
        }

        private static HudSurfaceAttachment BindReticle(Transform root)
        {
            var reticle = new HairlineReticleAttachment();
            try
            {
                reticle.Bind(root);
                return reticle;
            }
            catch
            {
                // A partial attach still restores what it changed before the slot reports the failure.
                reticle.Dispose();
                throw;
            }
        }
    }
}
