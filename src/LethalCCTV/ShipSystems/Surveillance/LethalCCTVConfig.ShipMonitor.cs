using System;
using BepInEx.Configuration;
using CSync.Extensions;
using CSync.Lib;
using UnityEngine;
using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Surveillance
{
    public partial class LethalCCTVConfig
    {
        // The six "83 - CCTV - Ship Monitor" transform entries were promoted to
        // constants on LethalCCTVConfig for 1.0 (#575), and with them went the
        // hot-reload event: there is no longer a runtime value to reload. See
        // MonitorPosition / MonitorRotation in LethalCCTVConfig.Core.cs.

        // === #393 — Standalone store price ===
        // Only consumed when the Contracted plugin (Y4NGZCompany / LGUShipSystems) is
        // absent. With Contracted installed its own requisition shop sells the CCTV
        // terminal and this entry is never read, so the section stays inert there.
        private void BindShipTerminalStore(ConfigFile cfg)
        {
            CctvTerminalPrice = cfg.BindSyncedEntry(
                new ConfigDefinition("80 - CCTV - Ship Terminal", "CCTV Terminal Price"),
                200,
                new ConfigDescription(
                    "Credit cost of the CCTV Terminal upgrade in the vanilla ship store. Host-authoritative. " +
                    "Only used on a standalone LethalCCTV install; when the Y4NGZ Contracted plugin is present the " +
                    "terminal is sold through its requisition shop instead and this value is ignored. The store node " +
                    "is built once at plugin load, so a changed price applies from the next game launch."));
        }

        private void BindShipMonitorHijack(ConfigFile cfg)
        {
            // === Phase 2 — Ship-Side Hijack ===
            CycleSeconds = cfg.BindSyncedEntry(
                new ConfigDefinition("83 - CCTV - Ship Monitor", "Cycle Seconds"),
                8.0f,
                new ConfigDescription("Seconds before the ship monitor advances to the next CCTV camera. Synced across clients so all players see the same camera at the same time."));
        }
    }
}
