using System;

namespace Y4NGZUI
{
    /// <summary>Classifies a stock Graphic without ever hiding its transform or children.</summary>
    internal static class ScrapCollectedChromeTarget
    {
        internal static bool ClaimCanvasGroup(bool insideHologram, bool containsHologram) =>
            !insideHologram && !containsHologram;

        internal static bool HideGraphicOnly(bool insideHologram, bool containsHologram) =>
            !insideHologram && containsHologram;
    }

    internal readonly struct ScrapCollectedSlotTransition
    {
        internal readonly bool Show;
        internal readonly bool Claim;
        internal readonly bool Release;
        internal readonly bool TintOnHandback;

        internal ScrapCollectedSlotTransition(bool show, bool claim, bool release, bool tintOnHandback)
        {
            Show = show;
            Claim = claim;
            Release = release;
            TintOnHandback = tintOnHandback;
        }
    }

    /// <summary>
    /// The three stock slots, not a second popup queue or lifetime clock. An explicit vanilla
    /// display replaces a slot's identity; a disappearing hologram retires it. Ownership only
    /// changes who paints it, never which item vanilla is displaying.
    /// </summary>
    internal sealed class ScrapCollectedSlotModel<T> where T : class
    {
        private readonly T[] _displayed = new T[3];
        private readonly bool[] _claimed = new bool[3];
        private readonly bool[] _retired = new bool[3];

        internal void Displayed(int slot, T hologram)
        {
            if (slot < 0 || slot >= _displayed.Length)
                return;
            _displayed[slot] = hologram;
            _retired[slot] = hologram == null;
        }

        /// <summary>
        /// Observe the live child, including a popup already in flight when the renderer attached.
        /// After destruction, an older child exposed by slot reuse cannot resurrect the old card:
        /// only the next vanilla display can replace that slot's identity.
        /// </summary>
        internal bool Visible(int slot, T liveChild, bool owned)
        {
            if (slot < 0 || slot >= _displayed.Length)
                return false;
            if (_displayed[slot] == null && !_retired[slot] && liveChild != null)
                _displayed[slot] = liveChild;
            if (_displayed[slot] != null && !ReferenceEquals(_displayed[slot], liveChild))
            {
                _displayed[slot] = null;
                _retired[slot] = true;
            }
            return owned && _displayed[slot] != null;
        }

        /// <summary>
        /// Determines which slot needs a claim or handback. A third-party handoff never
        /// applies our stock preset; expiry while still owned merely releases the claim.
        /// </summary>
        internal ScrapCollectedSlotTransition Update(int slot, T liveChild, bool owned,
            bool stockOwner, bool sourceVisible)
        {
            bool show = Visible(slot, liveChild, owned) && sourceVisible;
            if (slot < 0 || slot >= _claimed.Length)
                return default;
            bool claim = show && !_claimed[slot];
            bool release = !show && _claimed[slot];
            _claimed[slot] = show;
            return new ScrapCollectedSlotTransition(show, claim, release,
                release && !owned && stockOwner);
        }

        internal void Clear()
        {
            Array.Clear(_displayed, 0, _displayed.Length);
            Array.Clear(_claimed, 0, _claimed.Length);
            // A round reset must not resurrect the last round's still-destroying prefab.
            for (int i = 0; i < _retired.Length; i++)
                _retired[i] = true;
        }
    }
}
