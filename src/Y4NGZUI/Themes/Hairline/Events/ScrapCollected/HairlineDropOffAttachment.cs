using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Immersive;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// Hairline on the scrap drop-off: the drop-off rows replace the stock display. It hides the consumer's mirrored
    /// cards under Core's hide-only claim on the consumer root, and the stock item hologram (every renderer under a card's
    /// item container, through <c>forceRenderingOff</c>): at bind under every card, so a card already up shows nothing and
    /// posts no row, and at each <see cref="HudMotionCue.Show"/>, once per new popup, under the cue card, whose item it
    /// then posts as a row (<see cref="PickupRowsHud.Post"/>). The stock display still runs whole (queue, timer, sound,
    /// animator, hologram lifetime) and the consumer keeps the stock box chrome claimed while a theme renders the surface.
    /// Dispose gives back exactly the renderers it turned off and the claim; the rows go with their own slot.
    /// </summary>
    internal sealed class HairlineDropOffAttachment : HudSurfaceAttachment
    {
        private static readonly HudHideOnlyRenderer ConsumerClaim = new HudHideOnlyRenderer(() => true);

        private readonly IScrapCollectedThemeHost _host;
        private readonly HudSurfaceAttachment _claim;
        private readonly VisorForcedOff<Renderer> _holograms = new VisorForcedOff<Renderer>(
            part => part != null, part => part.forceRenderingOff, (part, off) => part.forceRenderingOff = off);
        private readonly List<Renderer> _scratch = new List<Renderer>(16);
        private bool _disposed;

        internal HairlineDropOffAttachment(IScrapCollectedThemeHost host, Transform root)
        {
            _host = host ?? throw new ArgumentNullException(nameof(host));
            try
            {
                _claim = ConsumerClaim.Attach(root);
                for (int i = 0; i < host.CardCount; i++)
                    HideHologram(i);
            }
            catch
            {
                // A partial attach gives back what it took before the slot reports the failure.
                Dispose();
                throw;
            }
        }

        /// <summary>One cue per new popup: the cue card's hologram goes and its item posts as a row.</summary>
        public override float Play(HudMotionCue cue)
        {
            int card = _host.CueCard;
            if (_disposed || cue != HudMotionCue.Show || (uint)card >= (uint)_host.CardCount)
                return 0f;

            HideHologram(card);
            ScrapCollectedCardItem? dropped = _host.GetCardItem(card);
            if (dropped.HasValue)
            {
                ScrapCollectedCardItem item = dropped.Value;
                PickupRowsHud.Post(HudPickupRowItem.From(item.ItemName, true, item.ScrapValue, item.TwoHanded, item.IsBody,
                    item.BodyPlayerName));
            }
            return 0f;
        }

        public override void Refresh()
        {
            if (!_disposed)
                _claim?.Refresh();
        }

        public override void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            _holograms.Restore();
            _claim?.Dispose();
        }

        private void HideHologram(int card)
        {
            Transform container = _host.GetCardItemAnchor(card);
            if (container == null)
                return;
            container.GetComponentsInChildren(true, _scratch);
            _holograms.Hide(_scratch);
        }
    }
}
