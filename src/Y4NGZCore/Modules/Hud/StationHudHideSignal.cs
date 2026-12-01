using System;

namespace Y4NGZCore.Modules.Hud
{
    /// <summary>
    /// "Should the HUD hide while the local player uses a station?" — one bit, published by
    /// whoever owns the setting, read by every station that hides the HUD.
    ///
    /// <para><b>Why this exists (#1523 (S2)).</b> Y4NGZUI owns the one player-facing setting,
    /// <c>[Hide HUD] At Stations</c>. The stations it covers belong to other packages:
    /// the ship terminal and the turret console's hide (Y4NGZUI), the CCTV station and the facility
    /// mainframe (LethalCCTV), the turret's no-UI fallback (Ship Systems) and the upgrades purchase
    /// menu (Y4NGZUpgrades). Y4NGZUI is an optional companion of every one of them, so none may
    /// compile against it. This is the neutral read side, in the assembly they already reference
    /// (Y4NGZUpgrades reaches it by name only) — the same shape as
    /// <see cref="GameplayUiVisibilitySignal"/>.</para>
    ///
    /// <para><b>No publisher:</b> <see cref="HideAtStations"/> is <c>true</c>, the setting's
    /// default, and <see cref="IsPublished"/> is <c>false</c>, so an owner whose behaviour without
    /// Y4NGZUI differs from the default can tell the two apart. <b>No subscriber:</b> publishing is
    /// a cheap no-op.</para>
    ///
    /// <para>Client-local presentation. Nothing here replicates.</para>
    /// </summary>
    public static class StationHudHideSignal
    {
        private static bool _hide = true;
        private static bool _published;

        /// <summary>
        /// Raised on every effective change of <see cref="HideAtStations"/>, with the new value:
        /// a <see cref="Set"/> to a different value, or a <see cref="Reset"/> from <c>false</c> back
        /// to the default. Not raised for a repeated set of the same value.
        /// </summary>
        public static event Action<bool> Changed;

        /// <summary>
        /// The last value published for <c>[Hide HUD] At Stations</c>; <c>true</c> while
        /// nothing is published.
        /// </summary>
        public static bool HideAtStations => _hide;

        /// <summary>True after a publisher's <see cref="Set"/> until <see cref="Reset"/>.</summary>
        public static bool IsPublished => _published;

        /// <summary>
        /// Publishes the setting's value: after the publisher binds its config and on every change
        /// of the entry. Idempotent for an unchanged value. A throwing subscriber is contained so
        /// one listener cannot strand the flag for another.
        /// </summary>
        public static void Set(bool hide)
        {
            _published = true;
            if (_hide == hide)
                return;

            _hide = hide;
            Raise(hide);
        }

        /// <summary>
        /// Publisher teardown. Returns to unpublished and to the default <c>true</c>, raising
        /// <see cref="Changed"/> only where that is a change, so a station that outlives the
        /// publisher reads what it reads with no publisher at all. Subscribers are kept: they belong
        /// to the reading plugins, not to the publisher.
        /// </summary>
        public static void Reset()
        {
            _published = false;
            if (_hide)
                return;

            _hide = true;
            Raise(true);
        }

        /// <summary>
        /// Forgets the value, the publish and every subscriber. For off-engine regression
        /// harnesses; the shipped runtime never calls it.
        /// </summary>
        public static void ResetForTests()
        {
            _hide = true;
            _published = false;
            Changed = null;
        }

        private static void Raise(bool hide)
        {
            Action<bool> handlers = Changed;
            if (handlers == null)
                return;

            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try
                {
                    ((Action<bool>)callback)(hide);
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.WarnOnce(
                        "hud.stationHudHideSignal",
                        $"[StationHudHideSignal] A subscriber threw: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }
    }
}
