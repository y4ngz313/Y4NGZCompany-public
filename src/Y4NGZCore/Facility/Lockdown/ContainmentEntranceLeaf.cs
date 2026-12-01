using System;
using System.Collections.Generic;

namespace Y4NGZCompany.Contracts.ContainmentBreach
{
    /// <summary>One vanilla entrance endpoint as the containment leaf close sees it.</summary>
    internal interface IContainmentEntranceLeaf
    {
        int EntranceId { get; }
        string Label { get; }
        bool IsOpen { get; }
        void CloseLocal();
    }

    /// <summary>
    /// #1367: closes the vanilla main-entrance door leaf once per lockdown, on the frame its
    /// gate closes, so the gate never slides in front of an open leaf.
    /// </summary>
    internal sealed class ContainmentEntranceLeafLatch
    {
        internal const int MainEntranceId = 0;

        private bool _fired;

        internal static bool AllowOpen(int entranceId, bool lockdownActive)
        {
            return entranceId != MainEntranceId || !lockdownActive;
        }

        internal void Reset()
        {
            _fired = false;
        }

        internal string OnGatesClosed(bool mainEntranceGateClosed, Func<IEnumerable<IContainmentEntranceLeaf>> findEntrances)
        {
            if (_fired || !mainEntranceGateClosed)
                return null;

            // Fired before the work so a failure is reported once, not retried every frame.
            _fired = true;
            try
            {
                IContainmentEntranceLeaf target = null;
                bool wasOpen = false;
                foreach (IContainmentEntranceLeaf leaf in findEntrances())
                {
                    if (leaf == null || leaf.EntranceId != MainEntranceId)
                        continue;
                    if (leaf.IsOpen)
                    {
                        target = leaf;
                        wasOpen = true;
                        break;
                    }
                    if (target == null)
                        target = leaf;
                }

                if (target == null)
                    return "closed no door leaf: no main-entrance door was found.";

                string label = target.Label;
                target.CloseLocal();
                return $"closed the main-entrance door leaf at {label} with the lockdown gate (leaf was open: {wasOpen}).";
            }
            catch (Exception e)
            {
                return $"skipped the main-entrance door leaf close: {e.Message}";
            }
        }
    }
}
