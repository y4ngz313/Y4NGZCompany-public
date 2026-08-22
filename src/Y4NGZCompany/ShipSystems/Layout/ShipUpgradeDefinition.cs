using System.Collections.Generic;
using UnityEngine;

namespace Y4NGZCompany.ShipSystems.Layout
{
    internal sealed class ShipUpgradeDefinition
    {
        internal ShipUpgradeId Id { get; }
        internal string Title { get; }
        internal string ShortDescription { get; }
        internal string Flavor { get; }
        internal string IconCode { get; }
        internal Color Accent { get; }

        internal ShipUpgradeDefinition(
            ShipUpgradeId id,
            string title,
            string shortDescription,
            string flavor,
            string iconCode,
            Color accent)
        {
            Id = id;
            Title = title;
            ShortDescription = shortDescription;
            Flavor = flavor;
            IconCode = iconCode;
            Accent = accent;
        }
    }

    internal static class ShipUpgradeCatalog
    {
        private static readonly ShipUpgradeDefinition[] AllDefinitions =
        {
            new ShipUpgradeDefinition(
                ShipUpgradeId.Floodlight,
                "FLOODLIGHT",
                "Installs a rotating roof lamp that sweeps the landing zone.",
                "Passive exterior visibility system. Always active while the ship has power.",
                "FL",
                new Color(1.0f, 0.83f, 0.42f, 1f)),

            new ShipUpgradeDefinition(
                ShipUpgradeId.ShipAlarm,
                "SHIP ALARM",
                "Adds proximity warnings for threats approaching the hull.",
                "The ship operator gets door-pressure decisions when hostile movement builds outside.",
                "AL",
                new Color(1.0f, 0.58f, 0.25f, 1f)),

            new ShipUpgradeDefinition(
                ShipUpgradeId.BatteryReinforcement,
                "BATTERY PLATING",
                "Makes the exterior battery harder to sabotage.",
                "Bundy and masked intruders need longer uninterrupted contact to break ship power.",
                "BP",
                new Color(0.70f, 0.78f, 1.0f, 1f)),

            new ShipUpgradeDefinition(
                ShipUpgradeId.BackupCapacitor,
                "BACKUP CAPACITOR",
                "Raises ship power capacity and softens blackout recovery.",
                "More reserve power for ship systems and future electrical expansions.",
                "BC",
                new Color(0.92f, 0.70f, 1.0f, 1f)),

            new ShipUpgradeDefinition(
                ShipUpgradeId.Bodycams,
                "BODYCAMS",
                "Routes OpenBodyCams feeds into the CCTV focus console.",
                "Operator-only receiver link. Bodycam video is withheld from the ship monitor and appears inside CCTV focus view.",
                "BCM",
                new Color(0.45f, 1.0f, 0.72f, 1f)),

            new ShipUpgradeDefinition(
                ShipUpgradeId.CCTVTerminal,
                "CCTV TERMINAL",
                "Installs the ship-side CCTV terminal and authorizes facility camera feeds.",
                "A movable wall-mounted operations console. Until installed, CCTV cameras stay offline and do not render.",
                "CCTV",
                new Color(1.0f, 0.36f, 0.26f, 1f)),

            new ShipUpgradeDefinition(
                ShipUpgradeId.Turret,
                "TURRET",
                "Installs a roof cannon controlled from the CCTV focus console.",
                "Full-screen CCTV turret page. Rotation is free; each authorized shot consumes ship battery reserve.",
                "TR",
                new Color(1.0f, 0.34f, 0.26f, 1f)),

            new ShipUpgradeDefinition(
                ShipUpgradeId.WiderShip,
                "WIDER SHIP",
                "Expands the hull beam for additional floor space.",
                "Structural extension authorised. Interior volume increased on both port and starboard.",
                "WS",
                new Color(0.45f, 0.78f, 1.0f, 1f)),

            new ShipUpgradeDefinition(
                ShipUpgradeId.TwoStoryShip,
                "2-STORY SHIP",
                "Adds an upper deck to the crew quarters.",
                "Vertical expansion kit. Requires orbit-dock installation due to structural harness.",
                "2S",
                new Color(0.85f, 0.55f, 0.95f, 1f)),
        };

        private static readonly Dictionary<ShipUpgradeId, ShipUpgradeDefinition> ById =
            new Dictionary<ShipUpgradeId, ShipUpgradeDefinition>();

        static ShipUpgradeCatalog()
        {
            for (int i = 0; i < AllDefinitions.Length; i++)
            {
                ById[AllDefinitions[i].Id] = AllDefinitions[i];
            }
        }

        internal static IReadOnlyList<ShipUpgradeDefinition> All => AllDefinitions;

        internal static ShipUpgradeDefinition Get(ShipUpgradeId id)
        {
            if (ById.TryGetValue(id, out ShipUpgradeDefinition definition))
                return definition;

            return ById[ShipUpgradeId.Floodlight];
        }

        internal static bool IsRepeatable(ShipUpgradeId id)
        {
            return id == ShipUpgradeId.BatteryReinforcement ||
                   id == ShipUpgradeId.BackupCapacitor;
        }
    }
}
