using System;
using UnityEngine;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// A surface another theme prefab draws (#1523): its attachment hides the stock view through
    /// <see cref="HudSuppressionRegistry"/> exactly as <see cref="HudPrefabRenderer"/> does (its root
    /// CanvasGroup and matching <c>HUDElement</c> under <see cref="HudSuppressionHolders.PrefabTheme"/>,
    /// re-hidden on <c>Refresh</c>, handed back in the same call on <c>Dispose</c>) and draws nothing.
    /// Hairline maps the utility slot and the compass here because its Vitals and Clock prefabs carry them.
    ///
    /// <para><b>Carrier.</b> The stock view is hidden only while the carrier reads true, that is while the
    /// prefab that draws this surface has a live attachment (<see cref="HudPrefabRenderer.HasLiveAttachment"/>).
    /// A carrier that yields to a third-party HUD or is disengaged hands the stock view back, with the latest
    /// vanilla target, in its own dispose; attaching again hides it in that attach. Every <c>Refresh</c>
    /// re-checks the carrier as well, for an instance destroyed without a dispose.</para>
    /// </summary>
    public sealed class HudHideOnlyRenderer : HudSurfaceRenderer
    {
        private readonly Func<bool> _carrier;

        /// <summary>Hides the stock view while <paramref name="carrier"/> reads true; it must be cheap and must not throw.</summary>
        /// <exception cref="ArgumentNullException"><paramref name="carrier"/> is null.</exception>
        public HudHideOnlyRenderer(Func<bool> carrier)
        {
            _carrier = carrier ?? throw new ArgumentNullException(nameof(carrier));
        }

        /// <summary>Binds the stock view rooted at <paramref name="root"/>, hidden while the carrier draws; null for a null root.</summary>
        public override HudSurfaceAttachment Attach(Transform root)
        {
            if (root == null)
                return null;

            var attachment = new HudHideOnlyAttachment(_carrier);
            attachment.Adopt(root, null, null);
            return attachment;
        }

        /// <summary>
        /// True for a hide-only attachment whose carrier is not drawing: the consumer's view is stock, so the
        /// consumer treats the surface as unthemed (its own look, the stock recolour) until the carrier draws.
        /// </summary>
        internal static bool Yields(HudSurfaceAttachment attachment) =>
            attachment is HudHideOnlyAttachment hide && !hide.Carried;

        /// <summary>True for a hide-only attachment whose carrier draws: the stock view is hidden for it.</summary>
        internal static bool Hides(HudSurfaceAttachment attachment) =>
            attachment is HudHideOnlyAttachment hide && hide.Carried;
    }

    /// <summary>The stock claim alone: no instance, no lease, no cue (#1523).</summary>
    internal sealed class HudHideOnlyAttachment : HudPrefabAttachment
    {
        internal HudHideOnlyAttachment(Func<bool> carrier)
            : base(carrier)
        {
        }

        protected override void Drive(HudMotionCue cue)
        {
        }
    }
}
