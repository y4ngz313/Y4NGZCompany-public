namespace Y4NGZCore.Modules.Layout
{
    /// <summary>
    /// The agreed <see cref="ShipLayoutNotifications.Subscribe"/> orders for the ship-layout
    /// fan-out.
    ///
    /// <para><b>Why these are constants in Core rather than literals at each subscriber.</b>
    /// The subscribers end up in different assemblies, and none of them may name the others.
    /// Left as bare integers, "the owners release before the arbiter re-paints" would be a fact
    /// recorded in three separate comments and enforced nowhere — and the failure mode is
    /// silent: an owner on its way out gets painted onto the rebuilt wall. One file, one order,
    /// greppable from every side of the split.</para>
    ///
    /// <para>The fan-out runs monitor-owner release, then the surface arbiter, then
    /// <c>StartOfRound</c> bounds. Gaps of 50 are deliberate so a new consumer can be slotted
    /// between two existing ones without renumbering anything already shipped.</para>
    /// </summary>
    public static class ShipLayoutOrders
    {
        /// <summary>
        /// Monitor content owners release or re-establish. After the wall exists, before
        /// anything reads its finished state.
        /// </summary>
        public const int MonitorOwners = 0;

        /// <summary>
        /// The surface arbiter re-snapshots the rebuilt hardware and re-paints whichever owner
        /// survived the refit. After <see cref="MonitorOwners"/>, so every owner that intends to
        /// leave has already left and is not painted onto the new wall on its way out.
        /// </summary>
        public const int MonitorArbitration = 50;

        /// <summary>
        /// <c>StartOfRound</c>'s cached collider references are re-resolved. Last: nothing in
        /// the monitor path reads them.
        /// </summary>
        public const int ShipBounds = 100;
    }
}
