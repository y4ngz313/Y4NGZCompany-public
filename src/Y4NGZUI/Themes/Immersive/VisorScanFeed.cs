using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The mirrored scan into <see cref="VisorScanModel"/>, engine-light so the controller rows run it: each slot's node,
    /// class and line count, and the model's view from the picture's corners.
    /// </summary>
    internal static class VisorScanFeed
    {
        /// <summary>
        /// Feeds every slot of <paramref name="model"/> into <paramref name="scan"/> (one slot each): a slot the game shows
        /// with a live node gives the node's instance id, any other 0. Returns how many slots it fed a node;
        /// <paramref name="scrap"/> is the count the game's total text names: how many slots held a live scrap node, on
        /// screen or off, when that text last changed (<paramref name="count"/> latches it, see <see cref="VisorScanCount"/>).
        /// </summary>
        internal static int Feed(ScanViewModel model, VisorScanModel scan, ref VisorScanCount count, out int scrap)
        {
            int fed = 0;
            int scraps = 0;
            for (int i = 0; i < scan.Count; i++)
            {
                ScanSlot slot = model.Slot(i);
                ScanNodeProperties node = slot.Node;
                bool live = node != null;
                bool shown = live && slot.Visible;
                scan.Feed(i, shown ? node.GetInstanceID() : 0, slot.Class, VisorScanTable.TwoLines(slot.Class, slot.Subtext));
                if (shown)
                    fed++;
                if (live && node.nodeType == (int)ScanLabelClass.Scrap)
                    scraps++;
            }

            ScanTotal total = model.Total;
            scrap = count.Latch(total?.Text, total != null && total.Visible, scraps);
            return fed;
        }

        /// <summary>
        /// Gives <paramref name="scan"/> the picture's view (<see cref="VisorPictureView.Of"/>) from its corners in frame px
        /// and in screen px: its centre in frame px, the px of a 1440-high screen one frame px covers across and down, and
        /// the screen's width over its height. False, and nothing given, for a picture with no area.
        /// </summary>
        internal static bool View(VisorScanModel scan, Vector2[] frame, Vector2[] screen,
            out float centreX, out float centreY, out float gainX, out float gainY)
        {
            bool viewed = VisorPictureView.Of(frame, screen, out VisorPictureView view);
            centreX = view.CentreX;
            centreY = view.CentreY;
            gainX = view.GainX;
            gainY = view.GainY;
            if (!viewed)
                return false;

            scan.View(centreX, centreY, gainX, gainY, view.Aspect);
            return true;
        }
    }
}
