using System;
using Y4NGZCompany.ShipSystems.Surveillance;
using Repair = Y4NGZCompany.ShipSystems.Surveillance.CctvStickyNoteRestorePolicy.ParentRepair;
using static Checks;

/// <summary>
/// #1418: a save-restored CCTV controls note comes out of NetworkObject.Spawn
/// detached from the ship and was left behind when the ship flew. The Transform
/// reads live in CCTVStickyNoteItem.RepairRestoredNoteParent; the decision is
/// CctvStickyNoteRestorePolicy, compiled directly into this suite.
/// </summary>
internal static class StickyNoteRestoreChecks
{
    internal static void Run()
    {
        // The 1.3.1 playtest case: restored on the monitor, detached by Spawn.
        Check(Decide(nearAnchor: true) == Repair.PlaceAtAnchor,
            "A detached restored note still on the monitor must go back on the note anchor under the ship");
        Check(Decide(nearAnchor: false) == Repair.SettleInPlace,
            "A detached restored note away from the anchor must be parented to the ship where it stands");

        // Only repair what is wrong: a note already under the ship keeps its placement.
        Check(Decide(parentedToShip: true, nearAnchor: true) == Repair.None,
            "A ship-parented note on the anchor must be left alone");
        Check(Decide(parentedToShip: true, nearAnchor: false) == Repair.None,
            "A ship-parented note the crew moved must keep the player's placement");

        // Host authority and ownership of the pose.
        Check(Decide(isServer: false) == Repair.None,
            "Only the server may re-parent the note; a client write would be reverted by Netcode");
        Check(Decide(canReposition: false) == Repair.None,
            "A held, pocketed or otherwise parented note must not be pulled back to the ship");

        Console.WriteLine("CCTV sticky note restore checks passed.");
    }

    private static Repair Decide(bool isServer = true, bool canReposition = true, bool parentedToShip = false, bool nearAnchor = false)
        => CctvStickyNoteRestorePolicy.DecideParentRepair(isServer, canReposition, parentedToShip, nearAnchor);
}
