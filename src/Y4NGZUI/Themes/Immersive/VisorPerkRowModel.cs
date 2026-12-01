namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The visor perk row (placement P1): Y4NGZUpgrades' perk status icons as ink above the left part of the health track,
    /// in frame px (y down). Each icon Upgrades shows takes a slot in Upgrades' own on-screen order (<see cref="Slot"/>);
    /// slot i's box is <see cref="Box"/> square, upright, its left edge at <see cref="FirstLeft"/> + i x <see cref="Pitch"/>
    /// and its centre <see cref="Above"/> above the health track's centre line at that centre's x
    /// (<see cref="VisorVitalsTexts.TrackY(float, float)"/>). Upgrades' icon offset moves the whole row as one translation
    /// (<see cref="Place"/>). The row draws while Upgrades' root is alive and the frame's vitals hold a live attachment
    /// (<see cref="Draws"/>), and the stock row is hidden exactly while those vitals do (<see cref="HidesStock"/>); each
    /// hand-back owes it Upgrades' own alpha (<see cref="OwesStockAlpha"/>). Engine-free, so the regression suites run the
    /// real rules.
    /// </summary>
    internal static class VisorPerkRowModel
    {
        /// <summary>The health track's start tick: the left end of the shipped health track, frame px.</summary>
        internal const float TrackStart = 165f;

        /// <summary>An icon's box: its sprite fitted by its aspect into this square.</summary>
        internal const float Box = 28.5f;

        /// <summary>From one slot's box to the next: 1.2 boxes.</summary>
        internal const float Pitch = 1.2f * Box;

        /// <summary>The first box's left edge: 6.25 px right of the track's start tick, where P1 draws the first box.</summary>
        internal const float FirstLeft = TrackStart + 6.25f;

        /// <summary>A box's centre above the track's centre line at the box's x.</summary>
        internal const float Above = 16.25f;

        /// <summary>Frame px per 1080p px, the unit of Upgrades' icon offset.</summary>
        internal const float FramePer1080 = 1440f / 1080f;

        /// <summary>The row draws: Upgrades' root is alive and the frame's vitals hold a live attachment.</summary>
        internal static bool Draws(bool rootAlive, bool vitalsLive) => rootAlive && vitalsLive;

        /// <summary>The stock row is hidden exactly while the frame's vitals hold a live attachment; otherwise Upgrades shows its own.</summary>
        internal static bool HidesStock(bool vitalsLive) => vitalsLive;

        /// <summary>
        /// Whether the stock row is owed Upgrades' own alpha after this step: the hand-back restores the alpha the claim found
        /// when it first hid the row, and Upgrades writes the row's alpha only when the vitals' alpha changes. A hide that
        /// ends (<paramref name="hid"/> and not <paramref name="hides"/>) owes it, an owed one stays owed until it is written,
        /// and a hide again cancels it, since the claim then holds the row hidden.
        /// </summary>
        internal static bool OwesStockAlpha(bool owed, bool hid, bool hides) => !hides && (owed || hid);

        /// <summary>
        /// The slot of icon <paramref name="icon"/> among the first <paramref name="count"/> icons, by sibling index, of
        /// <paramref name="shown"/> and <paramref name="x"/> (each icon's x in Upgrades' row): -1 while it is not shown, else how
        /// many shown icons sit before it in Upgrades' row (a smaller x, or the same x at a lower index).
        /// </summary>
        internal static int Slot(int icon, bool[] shown, float[] x, int count)
        {
            if (!shown[icon])
                return -1;

            int slot = 0;
            for (int i = 0; i < count; i++)
            {
                if (i != icon && shown[i] && (x[i] < x[icon] || (x[i] == x[icon] && i < icon)))
                    slot++;
            }

            return slot;
        }

        /// <summary>
        /// The centre of slot <paramref name="slot"/>'s box, frame px, with Upgrades' icon offset (<paramref name="offsetX"/>
        /// right, <paramref name="offsetY"/> up, 1080p px) and the vitals moved by <paramref name="topLineShift"/> from where
        /// vitals.fbx authors them (<see cref="VisorFrameLayout.TopLineShift"/> as they draw). The offset moves the box without
        /// following the track's lean.
        /// </summary>
        internal static void Place(int slot, float offsetX, float offsetY, float topLineShift, out float centreX, out float centreY)
        {
            float x = FirstLeft + Box / 2f + slot * Pitch;
            centreX = x + offsetX * FramePer1080;
            centreY = VisorVitalsTexts.TrackY(x, topLineShift) - Above - offsetY * FramePer1080;
        }
    }
}
