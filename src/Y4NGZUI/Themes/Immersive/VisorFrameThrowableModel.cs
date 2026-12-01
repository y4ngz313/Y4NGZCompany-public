namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>Where the throwable slot draws, frame px (<see cref="VisorFrameThrowableModel.Place"/>).</summary>
    internal struct VisorThrowablePlace
    {
        internal float OriginX, OriginY, Shear; // the outline parts' origin and shear, at full size
        internal float InkLeft, InkRight; // the plain outline's ink across
        internal float IconX, IconY, IconBox; // the icon's centre and box
        internal float TextX; // the count's and the key's left edge
        internal float CountBaseline; // the count's baseline at TextX; it leans with Shear
        internal float KeyBaseline; // the key's text baseline at TextX; its foot stands on the outline's bottom ink line
    }

    /// <summary>
    /// The throwable slot past the frame hotbar's right tail (<see cref="VisorFrameHotbarModel.ThrowableAnchor"/>), as the
    /// ammo provider reports it (<see cref="Set"/>): the utility slot's outline at the mirrored place and lean, at full
    /// size at any fit, plain while the throwable rests and the selected outline while it is held; the item's icon centred
    /// in the outline; its count to the right, level with the outline's top, and the bound throw key's picture under it,
    /// its foot on the outline's bottom. A count of 0 draws in the warning colour over a dim icon. The count's and key's
    /// levels follow the slot's held weight, 0 at rest to 1 held (<see cref="CountLevelAt"/>, <see cref="KeyLevelAt"/>).
    /// <see cref="Version"/> moves only when what it reports changes. Engine-free; no allocation.
    /// </summary>
    internal sealed class VisorFrameThrowableModel
    {
        internal const float IconBox = 0.68f; // the icon's box, share of the outline's ink height (the utility slot's)
        internal const float IconLevel = 0.8f;
        internal const float EmptyIconLevel = 0.3f; // the icon over a count of 0
        internal const float CountCap = 16f * VisorFrameHotbarBars.DesignDown;
        internal const float CountSpacing = 0.5f / 0.922f;
        internal const float CountLevel = 0.92f; // at rest; held, full
        internal const float KeyLevel = 0.85f; // at rest; held, full
        internal const float TextGap = 8f / 0.922f; // the outline's ink right edge to the count's and the key's left edge
        internal const float CountDrop = 17f * VisorFrameHotbarBars.DesignDown; // the count's baseline under the outline's top ink
        internal const float KeyRise = VisorFrameHotbarBars.KeyBelow; // the key's text baseline over the outline's bottom ink
        internal const int MaxCount = VisorHealthNumber.MaxNumber;

        /// <summary>The provider reports a throwable: the slot draws while the row has cells.</summary>
        internal bool Shown { get; private set; }

        /// <summary>The throwables carried, 0..<see cref="MaxCount"/>.</summary>
        internal int Count { get; private set; }

        /// <summary>The local player holds the throwable.</summary>
        internal bool Held { get; private set; }

        /// <summary>Moves each time <see cref="Set"/> changes what the slot reports.</summary>
        internal int Version { get; private set; }

        /// <summary>The provider's report, the count clamped to 0..<see cref="MaxCount"/>; true when it changed.</summary>
        internal bool Set(bool shown, int count, bool held)
        {
            count = count < 0 ? 0 : count > MaxCount ? MaxCount : count;
            if (shown == Shown && count == Count && held == Held)
                return false;

            Shown = shown;
            Count = count;
            Held = held;
            Version++;
            return true;
        }

        /// <summary>The icon's level: dim over a count of 0.</summary>
        internal float IconLevelNow => Count == 0 ? EmptyIconLevel : IconLevel;

        /// <summary>A count of 0 draws in the warning colour.</summary>
        internal bool CountWarns => Count == 0;

        /// <summary>The count's level at held weight <paramref name="held"/>: <see cref="CountLevel"/> at rest to full held, and full at 0.</summary>
        internal float CountLevelAt(float held) => Count == 0 ? 1f : VisorSlotFade.Level(CountLevel, 1f, held);

        /// <summary>The key's level at held weight <paramref name="held"/>: <see cref="KeyLevel"/> at rest to full held.</summary>
        internal static float KeyLevelAt(float held) => VisorSlotFade.Level(KeyLevel, 1f, held);

        /// <summary>
        /// Where the slot draws beside <paramref name="row"/>, the plain outline's ink spanning <paramref name="inkLeft"/> to
        /// <paramref name="inkRight"/> and <paramref name="inkTop"/> to <paramref name="inkBottom"/> in the part's own px with
        /// y down: the parts placed so the ink lands mirrored about the anchor (its left edge where the utility slot's right
        /// edge is), at the anchor's mirrored lean; the icon at the ink's centre; the count's and the key's left edge
        /// <see cref="TextGap"/> right of the ink, the count's baseline <see cref="CountDrop"/> under the ink's top line there
        /// and the key's <see cref="KeyRise"/> over its bottom line. False with no cells.
        /// </summary>
        internal static bool Place(VisorFrameHotbarModel row, float inkLeft, float inkTop, float inkRight, float inkBottom,
            out VisorThrowablePlace place)
        {
            place = default;
            if (!row.ThrowableAnchor(out float x, out float y, out float shear))
                return false;

            float across = inkLeft + inkRight;
            place.Shear = shear;
            place.OriginX = x - across;
            place.OriginY = y - shear * across;
            place.InkLeft = place.OriginX + inkLeft;
            place.InkRight = place.OriginX + inkRight;
            float centreX = (inkLeft + inkRight) / 2f;
            place.IconX = place.OriginX + centreX;
            place.IconY = place.OriginY + (inkTop + inkBottom) / 2f + shear * centreX;
            place.IconBox = IconBox * (inkBottom - inkTop);
            place.TextX = place.InkRight + TextGap;
            float along = shear * (place.TextX - place.OriginX);
            place.CountBaseline = place.OriginY + inkTop + along + CountDrop;
            place.KeyBaseline = place.OriginY + inkBottom + along - KeyRise;
            return true;
        }
    }
}
