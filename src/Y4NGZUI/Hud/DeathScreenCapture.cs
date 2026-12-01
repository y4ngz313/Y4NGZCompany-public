using System;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// The items the local player held when it died: staged by the <c>KillPlayer</c> prefix, made active when the postfix
    /// confirms the death, then settled once into the log and dropped. Holds the item references only until then; every
    /// slot past the count is null. Engine-free: a reference is any object, compared by identity.
    /// </summary>
    internal sealed class DeathScreenCapture
    {
        // Vanilla's four item slots and the item-only slot.
        private const int InitialSlots = 5;

        private object[] _stagedReferences = new object[InitialSlots];
        private HudDeathItem[] _stagedItems = new HudDeathItem[InitialSlots];
        private object[] _activeReferences = new object[InitialSlots];
        private HudDeathItem[] _activeItems = new HudDeathItem[InitialSlots];

        /// <summary>Items staged by the last armed prefix, not yet confirmed.</summary>
        internal int StagedCount { get; private set; }

        /// <summary>Items of the confirmed death, not yet settled.</summary>
        internal int ActiveCount { get; private set; }

        /// <summary>The staged death's cause.</summary>
        internal int StagedCause { get; private set; }

        /// <summary>The confirmed death's cause.</summary>
        internal int ActiveCause { get; private set; }

        /// <summary>Changes on every confirmed death and every clear: a settle belongs to the generation it started in.</summary>
        internal int Generation { get; private set; }

        /// <summary>Item references held across staging and the active death.</summary>
        internal int HeldReferences
        {
            get
            {
                int held = 0;
                for (int i = 0; i < _stagedReferences.Length; i++)
                {
                    if (_stagedReferences[i] != null)
                        held++;
                }
                for (int i = 0; i < _activeReferences.Length; i++)
                {
                    if (_activeReferences[i] != null)
                        held++;
                }
                return held;
            }
        }

        /// <summary>Starts staging a death by <paramref name="cause"/> with room for <paramref name="slots"/> items; drops the earlier staging.</summary>
        internal void BeginStage(int cause, int slots)
        {
            if (_stagedReferences.Length < slots)
            {
                _stagedReferences = new object[slots];
                _stagedItems = new HudDeathItem[slots];
                Array.Resize(ref _activeReferences, slots);
                Array.Resize(ref _activeItems, slots);
            }
            ClearStaged();
            StagedCause = cause;
        }

        /// <summary>Stages one held item; ignored when the staging is full.</summary>
        internal void Stage(object reference, in HudDeathItem item)
        {
            int index = StagedCount;
            if (index >= _stagedReferences.Length)
                return;
            _stagedReferences[index] = reference;
            _stagedItems[index] = item;
            StagedCount = index + 1;
        }

        /// <summary>The prefix's death went through: the staging becomes the active death, replacing an unsettled one.</summary>
        internal void Confirm()
        {
            object[] references = _activeReferences;
            HudDeathItem[] items = _activeItems;
            _activeReferences = _stagedReferences;
            _activeItems = _stagedItems;
            _stagedReferences = references;
            _stagedItems = items;
            ActiveCount = StagedCount;
            ActiveCause = StagedCause;
            ClearStaged();
            Generation++;
        }

        /// <summary>The prefix's death was refused: the staging is dropped at once.</summary>
        internal void Unconfirmed() => ClearStaged();

        /// <summary>
        /// Settles the active death into <paramref name="log"/>: an item <paramref name="stillHeld"/> no longer finds in the
        /// player's slots is lost. Drops the active references.
        /// </summary>
        internal void Settle(Func<object, bool> stillHeld, HudDeathLog log)
        {
            int lost = 0;
            for (int i = 0; i < ActiveCount; i++)
            {
                if (stillHeld != null && stillHeld(_activeReferences[i]))
                    continue;
                _activeItems[lost++] = _activeItems[i];
            }
            try
            {
                log?.SettleItems(_activeItems, lost);
            }
            finally
            {
                ClearActive();
            }
        }

        /// <summary>Drops the staging and the active death.</summary>
        internal void Clear()
        {
            ClearStaged();
            ClearActive();
            Generation++;
        }

        private void ClearStaged()
        {
            // Every slot: a swap may hand back an array whose tail still holds an older death's references.
            Array.Clear(_stagedReferences, 0, _stagedReferences.Length);
            Array.Clear(_stagedItems, 0, _stagedItems.Length);
            StagedCount = 0;
        }

        private void ClearActive()
        {
            Array.Clear(_activeReferences, 0, _activeReferences.Length);
            Array.Clear(_activeItems, 0, _activeItems.Length);
            ActiveCount = 0;
        }
    }
}
