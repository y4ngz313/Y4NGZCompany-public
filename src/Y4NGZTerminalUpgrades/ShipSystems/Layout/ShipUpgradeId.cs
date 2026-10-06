namespace Y4NGZCompany.ShipSystems.Layout
{
    internal enum ShipUpgradeId
    {
        None = 0,
        Floodlight = 1,
        ShipAlarm = 5,
        BatteryReinforcement = 7,
        BackupCapacitor = 8,
        WiderShip = 10,
        TwoStoryShip = 11,
        // Retired by #627. Keep this numeric tombstone so save and wire IDs are never reused.
        RetiredBodycams = 12,
        Turret = 13,
        CCTVTerminal = 14,
    }
}
