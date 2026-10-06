# Changelog

## 1.0.0 - Unreleased

- Monitor-row cameras use Core's shared UI profile with unchanged rendering settings; requires Core 1.0.10 (#1219).
- Show fuel prices and quantities in units, matching the vanilla terminal and ship readout (#885).
- The custom terminal leaves out any moon that Monitor Takeover has locked behind a quota, the same way it already hides a locked constellation (#862).
- Initial release, split out of the Y4NGZShipSystems package (#666).
- Added the standalone Y4NGZTerminalUpgrades plugin and configuration file (#666).
- Owns the custom moons/constellations/fuel/upgrades terminal and its session (#666).
- Owns the reorganized store, its purchase networking, and the ship-upgrades page (#666).
- Owns ship upgrades, layout refits, and requisition votes with their save keys (#666).
- Owns the LANDING / TAKING OFF monitor row ribbon (#666).
- Works without Ship Systems: fuel pricing is absent and routes are never fuel-denied (#666).
- The moons list no longer invents a constellation name on profiles without a constellations mod (#683).
