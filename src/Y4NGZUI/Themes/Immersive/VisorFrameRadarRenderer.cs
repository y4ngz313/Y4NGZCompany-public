using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// Draws <see cref="HudSurface.Minimap"/> on the Immersive frame: Upgrades' Command Net radar as ink at the glass's
    /// lower left (<see cref="VisorRadarScope"/>). Only Upgrades' radar root is taken, and only while the glass plane exists;
    /// any other root stays stock.
    /// </summary>
    [ImmersiveSurface(HudSurface.Minimap)]
    internal sealed class VisorFrameRadarRenderer : VisorFrameRenderer
    {
        private int _live;

        internal override bool HasLiveAttachment => _live > 0;

        public override HudSurfaceAttachment Attach(Transform root) =>
            root != null && ImmersiveFrame.Plane != null && root.name == HairlineUpgradesHudLook.MinimapRoot ? new Attachment(this, root) : null;

        /// <summary>
        /// Hides Upgrades' radar root (its group at alpha 0, held there each frame through <see cref="HoldStock"/>) and
        /// binds it to <see cref="VisorRadarScope.Live"/>, which draws it on the glass. Dispose hands the root back in that
        /// call and lets the scope play the disappear from the marks it last read.
        /// </summary>
        internal sealed class Attachment : HudSurfaceAttachment
        {
            private readonly VisorFrameRadarRenderer _owner;
            private readonly HudPrefabAttachment _stock;
            private bool _disposed;

            internal Attachment(VisorFrameRadarRenderer owner, Transform root)
            {
                _owner = owner;
                owner._live++;
                _stock = VisorFrameAttachment.StockClaim.Attach(root) as HudPrefabAttachment;
                VisorRadarScope.Live.Bind(this, root);
            }

            /// <summary>Hides the root again when something raised it since; allocation-free.</summary>
            internal void HoldStock() => _stock?.HoldStock();

            /// <summary>Shows Upgrades' own radar again for good: the scope stood down after a fault.</summary>
            internal void HandBack() => _stock?.Dispose();

            public override void Refresh() => _stock?.Refresh();

            public override void Dispose()
            {
                if (_disposed)
                    return;

                _disposed = true;
                _owner._live--;
                VisorRadarScope.Live.Unbind(this);
                _stock?.Dispose();
            }
        }
    }
}
