using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (H2): the engine-free rules the scrap-collected cards and the desk-sale receipt follow to
    /// hand their view to a theme: when a theme slot binds, which card a popup cue targets, and that
    /// each cue plays once per vanilla trigger. Rendering stays in the consumers and the theme.
    /// </summary>
    internal static class EventReceiptThemeRules
    {
        /// <summary>
        /// A receipt-style surface binds its theme slot only while Y4NGZUI owns it and the active theme package
        /// renders it (<paramref name="themed"/>). Vanilla renders nothing, so no slot binds and no cue fires; Immersive
        /// renders only some surfaces, and Core reads Vanilla for it, so the followed theme cannot say. A stock or
        /// third-party owner keeps its own view.
        /// </summary>
        internal static bool BindsSlot(HudSurfaceOwnerKind owner, bool themed) =>
            owner == HudSurfaceOwnerKind.Y4ngzUi && themed;
    }

    /// <summary>The three stock scrap cards and the vanilla index mapping that picks one per popup.</summary>
    internal static class ScrapCollectedCards
    {
        internal const int Count = 3;

        /// <summary>
        /// The card vanilla wrote for a popup: <c>DisplayNewScrapFound</c> increments
        /// <c>nextBoxIndex</c> after selecting the slot, so the written card is the one before it.
        /// </summary>
        internal static int CardFor(int incrementedNextBoxIndex) => (incrementedNextBoxIndex + 2) % Count;
    }

    /// <summary>
    /// What <c>DisplayNewScrapFound</c> showed on a card: the item's name, scrap value and two-handed flag, and a body's
    /// player name.
    /// </summary>
    internal readonly struct ScrapCollectedCardItem
    {
        internal ScrapCollectedCardItem(string itemName, int scrapValue, bool twoHanded, bool isBody, string bodyPlayerName)
        {
            ItemName = itemName;
            ScrapValue = scrapValue;
            TwoHanded = twoHanded;
            IsBody = isBody;
            BodyPlayerName = bodyPlayerName;
        }

        internal string ItemName { get; }

        internal int ScrapValue { get; }

        internal bool TwoHanded { get; }

        /// <summary>True for a body, chosen by type (<c>RagdollGrabbableObject</c>), never by value.</summary>
        internal bool IsBody { get; }

        internal string BodyPlayerName { get; }
    }

    /// <summary>
    /// The item behind each of the three scrap cards. <c>DisplayNewScrapFound</c> removes the item it shows before
    /// the card text is read, so a prefix <see cref="Capture"/>s it with <c>nextBoxIndex</c> and the postfix
    /// <see cref="Commit"/>s it when vanilla wrote a card (the index moved); a call that returned early drops it. A
    /// card vanilla wrote with nothing captured has no item.
    /// </summary>
    internal sealed class ScrapCollectedCardItems
    {
        private const int NoIndex = -1;

        private readonly ScrapCollectedCardItem[] _items = new ScrapCollectedCardItem[ScrapCollectedCards.Count];
        private readonly bool[] _has = new bool[ScrapCollectedCards.Count];
        private ScrapCollectedCardItem _pending;
        private int _pendingIndex;
        private bool _hasPending;
        private int _lastIndex = NoIndex;

        /// <summary>The item the call about to run shows, with vanilla's <c>nextBoxIndex</c> before it.</summary>
        internal void Capture(int nextBoxIndex, in ScrapCollectedCardItem item)
        {
            _pending = item;
            _pendingIndex = nextBoxIndex;
            _hasPending = true;
        }

        /// <summary>
        /// Stores the captured item on the card vanilla wrote (<see cref="ScrapCollectedCards.CardFor"/> of the
        /// index after the call) when the index moved, and drops it otherwise. When the index moved with nothing
        /// captured, vanilla still wrote that card, so it loses its stored item and never shows the previous one; a
        /// call that left the index where the last call did (vanilla's early return) changes nothing.
        /// </summary>
        internal void Commit(int nextBoxIndexAfter)
        {
            bool had = _hasPending;
            _hasPending = false;
            int before = had ? _pendingIndex : _lastIndex;
            _lastIndex = nextBoxIndexAfter;
            if (before == nextBoxIndexAfter || (!had && before == NoIndex))
                return;
            int card = ScrapCollectedCards.CardFor(nextBoxIndexAfter);
            _has[card] = had;
            if (had)
                _items[card] = _pending;
        }

        internal bool TryGet(int card, out ScrapCollectedCardItem item)
        {
            if ((uint)card < (uint)_items.Length && _has[card])
            {
                item = _items[card];
                return true;
            }

            item = default;
            return false;
        }

        internal void Reset()
        {
            _hasPending = false;
            _lastIndex = NoIndex;
            for (int i = 0; i < _has.Length; i++)
                _has[i] = false;
        }
    }

    /// <summary>
    /// One Show cue per new scrap popup per card. The consumer calls <see cref="Displayed"/> at the
    /// <c>DisplayNewScrapFound</c> edge and <see cref="Take"/> once per card each refresh; a card that
    /// vanilla has not drawn yet keeps its cue until it appears, and a cue is never queued for a popup
    /// shown while no theme was attached.
    /// </summary>
    internal sealed class ScrapCollectedCueGate
    {
        private readonly bool[] _pending = new bool[ScrapCollectedCards.Count];

        internal void Displayed(int card)
        {
            if ((uint)card < (uint)_pending.Length)
                _pending[card] = true;
        }

        /// <summary>True exactly once for a card with a pending popup that is now drawn and themed.</summary>
        internal bool Take(int card, bool themed, bool shown)
        {
            if ((uint)card >= (uint)_pending.Length)
                return false;
            if (!themed)
            {
                _pending[card] = false;
                return false;
            }
            if (!shown || !_pending[card])
                return false;
            _pending[card] = false;
            return true;
        }

        internal void Clear()
        {
            for (int i = 0; i < _pending.Length; i++)
                _pending[i] = false;
        }
    }

    /// <summary>One Show cue per desk-sale receipt, when that receipt is first drawn under a theme, and one Hide cue after it.</summary>
    internal sealed class DeskSaleCueGate
    {
        private DeskSaleReceipt _seen;
        private bool _pending;
        private bool _shown;
        private bool _hidden;

        /// <summary>
        /// Call once per refresh with the active receipt (null when none), whether a theme is attached
        /// and whether the receipt is on screen. True once per receipt, on the first frame it is
        /// drawn themed; a receipt that began while no theme was attached never cues.
        /// </summary>
        internal bool Take(DeskSaleReceipt receipt, bool themed, bool visible)
        {
            if (receipt == null)
            {
                Clear();
                return false;
            }
            if (!ReferenceEquals(receipt, _seen))
            {
                Clear();
                _seen = receipt;
                _pending = true;
            }
            if (!themed)
            {
                _pending = false;
                return false;
            }
            if (!visible || !_pending)
                return false;
            _pending = false;
            _shown = true;
            return true;
        }

        /// <summary>
        /// True once per receipt, the first call with <paramref name="due"/> after that receipt's Show cue was
        /// taken; a receipt that was never cued never hides.
        /// </summary>
        internal bool TakeHide(DeskSaleReceipt receipt, bool due)
        {
            if (receipt == null || !ReferenceEquals(receipt, _seen) || !_shown || _hidden || !due)
                return false;
            _hidden = true;
            return true;
        }

        internal void Clear()
        {
            _seen = null;
            _pending = false;
            _shown = false;
            _hidden = false;
        }
    }
}
