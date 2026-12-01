using System;
using UnityEngine;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// Hairline on the combat reticle: Ink segments and centre mark, an Accent hit marker and the hairline
    /// stroke in place of the skin chrome. Geometry, pulses and the vanilla cursor hand-off stay the
    /// reticle's own. No motion: every cue returns 0.
    /// </summary>
    internal sealed class HairlineReticleAttachment : HudAttachmentBase
    {
        private CombatReticleHud _hud;
        private RectTransform _root;

        internal void Bind(Transform root)
        {
            CombatReticleHud hud = root != null ? root.GetComponent<CombatReticleHud>() : null;
            if (hud == null)
                throw new ArgumentException("The root carries no combat reticle.", nameof(root));

            _hud = hud;
            _root = root as RectTransform;
            OnRestore(ReleaseChrome);
            ApplyChrome();
        }

        /// <summary>A resolution change moves the reticle units a hairline converts through.</summary>
        public override void Refresh()
        {
            if (!IsDisposed)
                ApplyChrome();
        }

        protected override void OnDisposed()
        {
            _hud = null;
            _root = null;
        }

        private void ApplyChrome()
        {
            if (_hud == null)
                return;
            // The provider geometry is authored in reticle (root) units; the hairline is 1080p pixels.
            float stroke = HairlineStyle.StrokePx * HairlineChrome.LocalPer1080Px(_root);
            ((IReticleThemeHost)_hud).ApplyThemeChrome(
                ReticleChrome.Themed(HairlineStyle.Ink, HairlineStyle.Accent, stroke));
        }

        private void ReleaseChrome()
        {
            // A reticle destroyed with its canvas has nothing left to restore.
            if (_hud != null)
                ((IReticleThemeHost)_hud).ReleaseThemeChrome();
        }
    }
}
