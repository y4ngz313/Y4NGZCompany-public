namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// Independently themed surfaces of the local player's HUD. Values are explicit and never
    /// renumbered; a new surface is appended. <see cref="HudSurfaceOwnership"/> resolves every value,
    /// but only the stock-HUD surfaces read it.
    /// </summary>
    public enum HudSurface
    {
        /// <summary>Scan result presentation.</summary>
        Scan = 0,

        /// <summary>The standard inventory slots.</summary>
        Hotbar = 1,

        /// <summary>The dedicated utility slot.</summary>
        UtilitySlot = 2,

        /// <summary>Contextual control hints.</summary>
        ControlTips = 3,

        /// <summary>HUD notifications and status messages.</summary>
        Notifications = 4,

        /// <summary>Player health, stamina and related status.</summary>
        Vitals = 5,

        /// <summary>The time-of-day readout.</summary>
        Clock = 6,

        /// <summary>The compass strip.</summary>
        Compass = 7,

        /// <summary>Chat history and input.</summary>
        Chat = 8,

        /// <summary>The company desk sale readout.</summary>
        DeskSale = 9,

        /// <summary>
        /// Retired: the ship-loot counter was removed in #1882. Nothing reads or renders this surface; the value
        /// stays reserved so no other surface is renumbered.
        /// </summary>
        ShipLoot = 10,

        /// <summary>The scrap-collected readout.</summary>
        ScrapCollected = 11,

        /// <summary>The end-of-round performance report.</summary>
        RoundReport = 12,

        /// <summary>The experience and rank readout.</summary>
        XpRank = 13,

        /// <summary>The fines readout.</summary>
        Fines = 14,

        /// <summary>The quota-met, new-quota and days-left banners.</summary>
        Quota = 15,

        /// <summary>Contracted's contract card.</summary>
        ContractCard = 16,

        /// <summary>Contracted's escalation alert belt.</summary>
        EscalationBelt = 17,

        /// <summary>Y4NGZUpgrades' token strip.</summary>
        TokenStrip = 18,

        /// <summary>Y4NGZUpgrades' minimap.</summary>
        Minimap = 19,

        /// <summary>Y4NGZUpgrades' ammo row.</summary>
        AmmoRow = 20,

        /// <summary>Y4NGZUpgrades' player menu.</summary>
        PlayerMenu = 21,

        /// <summary>LethalCCTV's spotting edge arcs.</summary>
        CctvAlert = 22,

        /// <summary>LethalCCTV's world markers.</summary>
        CctvMarker = 23,

        /// <summary>The landing intro card (vanilla's planet info: name, description, risk level).</summary>
        PlanetCard = 24,

        /// <summary>The full-screen cover while a moon loads (vanilla's loading text).</summary>
        Loading = 25,

        /// <summary>Y4NGZUpgrades' active-perk sprite row beside the player's vitals.</summary>
        PerkStatus = 26,

        /// <summary>Hairline's drop-off rows: a row per item dropped off at the ship, in place of the stock display.</summary>
        PickupRows = 27,

        /// <summary>The local player's death screen (vanilla's <c>[LIFE SUPPORT: OFFLINE]</c> text) until the spectate view arrives.</summary>
        DeathScreen = 28
    }

    /// <summary>Shared bounds for HUD surface tables.</summary>
    public static class HudSurfaces
    {
        /// <summary>The number of <see cref="HudSurface"/> values; keep in sync with the enum.</summary>
        public const int Count = 29;
    }
}
