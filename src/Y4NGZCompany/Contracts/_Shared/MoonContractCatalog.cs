using System.Collections.Generic;

namespace Y4NGZCompany.Contracts._Shared
{
    internal static class MoonContractCatalog
    {
        private static readonly Dictionary<MoonContractType, MoonContractDefinition> Definitions =
            new Dictionary<MoonContractType, MoonContractDefinition>
            {
                {
                    MoonContractType.None,
                    new MoonContractDefinition(
                        "Salvage",
                        "Salvage",
                        "SALVAGE",
                        "Residual assets remain on-site. Recover all salvage and log it aboard the ship.",
                        "Recover all scrap on site and carry it aboard the ship. Payment is assessed on delivered value.",
                        "Recover valuable scrap")
                },
                {
                    MoonContractType.Whistleblower,
                    new MoonContractDefinition(
                        "Whistleblower",
                        "Whistle",
                        "WHISTLEBLOWER",
                        "An employee has breached disclosure policy. Locate the witness and close the leak before he exits the facility.",
                        "The witness runs for a facility exit. Find and neutralize him before he escapes, or the contract voids.",
                        "Find and neutralize witness",
                        "  \\  |  /\n -- [X] --\n  /  |  \\")
                },
                {
                    MoonContractType.BlackoutAudit,
                    new MoonContractDefinition(
                        "Blackout Audit",
                        "Blackout",
                        "BLACKOUT AUDIT",
                        "This facility's power grid is out of compliance. Locate the breaker boxes and restore output to specification.",
                        "The facility spawns unpowered. Locate each breaker box and pull its lever to restore facility power.",
                        "Restore facility power",
                        "  [POWER]\n     |\n   --o\n     |")
                },
                {
                    MoonContractType.ShadowRaid,
                    new MoonContractDefinition(
                        "Shadow Raid",
                        "Raid",
                        "SHADOW RAID",
                        "A competitor's sealed cache obstructs Company interests. Deploy the raid drill and recover the hard drive inside.",
                        "Carry the raid drill to the sealed container, attach it, survive the loud drill, then take the hard drive.",
                        "Recover the sealed hard drive",
                        "  [####]\n  | VA |\n ==    ==")
                },
                {
                    MoonContractType.ContainmentBreach,
                    new MoonContractDefinition(
                        "Containment Breach",
                        "Breach",
                        "CONTAINMENT BREACH",
                        "This site is scheduled for a hostile-response stress test. Remain inside the facility for the duration of the assessment.",
                        "Stay inside the facility and survive every scripted enemy wave. Leaving before the last wave voids it.",
                        "Survive hostile response waves",
                        "   /\\/\\\n  (o  o)\n  /|##|\\\n   /  \\")
                },
                {
                    MoonContractType.Survey,
                    new MoonContractDefinition(
                        "Survey",
                        "Survey",
                        "SURVEY",
                        "Interior zones require assessment. Deploy survey drones at the designated positions. Retrieval is not required.",
                        "Carry survey drones to the marked interior positions and deploy each one. No retrieval is required.",
                        "Deploy survey drones",
                        "  .------.\n  |SCAN>>|\n  |  03  |\n  '------'")
                },
                {
                    MoonContractType.Defuse,
                    new MoonContractDefinition(
                        "Defuse",
                        "Defuse",
                        "DEFUSE",
                        "An armed device threatens Company property. Locate the case; Field Support holds the wire sequence and disarm code.",
                        "An armed case is counting down. Find it, read the wire sequence and code off the terminal, then disarm.",
                        "Disarm the armed briefcase",
                        "  .--------.\n  | ARMED  |\n  | 1 2 3 |\n  '--------'")
                },
                {
                    MoonContractType.Payload,
                    new MoonContractDefinition(
                        "Payload Haul",
                        "Payload",
                        "PAYLOAD HAUL",
                        "A containment cart awaits transfer. Route it through the main entrance and secure it to the ship's hull.",
                        "Push the containment cart out the main entrance and secure it at the ship. Pushing it slows you down.",
                        "Deliver sealed containment cargo",
                        "  .------.\n  |[####]|\n  | (o)  |\n  '-oo--oo'")
                },
                {
                    MoonContractType.WasteDisposal,
                    new MoonContractDefinition(
                        "Waste Disposal",
                        "Disposal",
                        "WASTE DISPOSAL",
                        "Assigned assets are scheduled for thermal decommissioning. Feed the incinerator and certify the burn.",
                        "Find the incinerator, feed it scrap up to the target value, and run the burn. Repair any malfunctions.",
                        "Incinerate assigned scrap",
                        "   /^^\\\n  |FIRE|\n  |____|\n  /|  |\\")
                },
                {
                    MoonContractType.PestControl,
                    new MoonContractDefinition(
                        "Pest Control",
                        "Pest",
                        "PEST CONTROL",
                        "A live specimen has been flagged for acquisition. Rig the Company trap, lure it onto the platform, and contain it.",
                        "Place the cage trap, lure a specimen onto the platform, drop the cage, and leave the moon with it.",
                        "Trap and contain a specimen",
                        "   ______\n  /|    |\\\n /_|____|_\\\n   | () |")
                }
            };

        internal static MoonContractDefinition Get(MoonContractType type)
        {
            if (Definitions.TryGetValue(type, out var definition))
                return definition;
            return Definitions[MoonContractType.None];
        }
    }
}
