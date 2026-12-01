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
                        "Find scrap and get it to the ship.",
                        "Recover valuable scrap")
                },
                {
                    MoonContractType.Whistleblower,
                    new MoonContractDefinition(
                        "Whistleblower",
                        "Whistle",
                        "WHISTLEBLOWER",
                        "An employee has breached disclosure policy. Locate the witness inside the facility and close the leak before departure.",
                        "Find the witness inside the facility and neutralize him. Fails if the Blacksite team leaves with him, or if he is alive when you leave.",
                        "Find and neutralize the witness",
                        "  \\  |  /\n -- [X] --\n  /  |  \\")
                },
                {
                    MoonContractType.BlackoutAudit,
                    new MoonContractDefinition(
                        "Blackout Audit",
                        "Blackout",
                        "BLACKOUT AUDIT",
                        "This facility's power grid is out of compliance. Locate every breaker box and restore output to specification.",
                        "The power is out. Find every breaker box and flip all of its levers until the lights come back on.",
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
                        "Take the drill from the drop ship and set it down in front of the sealed container. When it finishes, grab the hard drive.",
                        "Recover the sealed hard drive",
                        "  [####]\n  | VA |\n ==    ==")
                },
                {
                    MoonContractType.ContainmentBreach,
                    new MoonContractDefinition(
                        "Containment Breach",
                        "Containment",
                        "CONTAINMENT BREACH",
                        "This site is scheduled for a hostile-response stress test. Remain inside the facility for the duration of the assessment.",
                        "Survive waves of enemies until the timer runs out.",
                        "Survive hostile response waves",
                        "   /\\/\\\n  (o  o)\n  /|##|\\\n   /  \\")
                },
                {
                    MoonContractType.Survey,
                    new MoonContractDefinition(
                        "Survey",
                        "Survey",
                        "SURVEY",
                        "Interior zones require assessment. Deploy survey beacons at the designated positions. Retrieval is not required.",
                        "Collect the delivered survey beacons and drop one at each unmarked survey site. Beacons will beep as you get closer to the survey site.",
                        "Deploy survey beacons",
                        "  .------.\n  |SCAN>>|\n  |  03  |\n  '------'")
                },
                {
                    MoonContractType.Payload,
                    new MoonContractDefinition(
                        "Payload Haul",
                        "Payload",
                        "PAYLOAD HAUL",
                        "A containment cart awaits transfer. Route it through the main entrance and secure it to the ship's hull.",
                        "Push the cart out the main entrance to the ship. Turn on the ship magnet and roll the cart into its pull. Fails if the cart is lost.",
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
                        "Find the incinerator, load scrap worth the value on its screen, close the door and start the burn. If it breaks down, repair it and restart.",
                        "Incinerate assigned scrap",
                        "   /^^\\\n  |FIRE|\n  |____|\n  /|  |\\")
                },
                {
                    MoonContractType.PestControl,
                    new MoonContractDefinition(
                        "Pest Control",
                        "Pest",
                        "PEST CONTROL",
                        "One or more live specimens have been flagged for acquisition. Rig the Company trap, lure each one onto the platform, and contain it.",
                        "Find the cage trap inside the facility. Lure a live monster onto its platform and pull the lever to drop the cage. Riskier moons need more captures.",
                        "Trap and contain a specimen",
                        "   ______\n  /|    |\\\n /_|____|_\\\n   | () |")
                },
                // #803: the Lategame Upgrades-backed directives. The mechanics are LGU's; the
                // briefing, the rotation slot and the payout framing are Contracted's.
                {
                    MoonContractType.LguDataRetrieval,
                    new MoonContractDefinition(
                        "Data Retrieval",
                        "Data",
                        "DATA RETRIEVAL",
                        "A survey terminal was abandoned deep in the facility. Recover its records before the site is written off.",
                        "Find the laptop and note its IP. Run 'bruteforce <ip>' on the ship terminal, then log in on the laptop and download survey.db.",
                        "Recover the survey database",
                        "  .------.\n  |>_    |\n  '------'\n  [======]")
                },
                {
                    MoonContractType.LguExtermination,
                    new MoonContractDefinition(
                        "Extermination",
                        "Exterminate",
                        "EXTERMINATION",
                        "An infestation has taken the facility. Clear the swarm and destroy the nest it is defending.",
                        "Find the hoarding bug nest and destroy it. That finishes the job even if some bugs are still alive.",
                        "Destroy the hoarding bug nest",
                        "   .-''-.\n  ( o  o )\n   '-..-'\n  /_||||_\\")
                },
                {
                    MoonContractType.LguExtraction,
                    new MoonContractDefinition(
                        "Extraction",
                        "Extract",
                        "EXTRACTION",
                        "A contracted scavenger is down inside and still insured. Stabilize him and bring him back aboard.",
                        "Find the downed scavenger, heal him with the medkit left on the moon, then carry him into the ship.",
                        "Rescue the downed scavenger",
                        "   .--.\n  ( ++ )\n  /|__|\\\n  _|  |_")
                },
                {
                    MoonContractType.LguExorcism,
                    new MoonContractDefinition(
                        "Exorcism",
                        "Exorcism",
                        "EXORCISM",
                        "Unlicensed ritual activity is interfering with operations. Complete the rite and remove the occupant.",
                        // #804: the item count comes from the demon's list, so the text names none, and the
                        // order is not enforced - LGU's altar only checks that the item is on the demon's list.
                        "Find the pentagram and run 'demon <name>' on the terminal for its item list. Place those items on it. A wrong item fails the ritual and calls ghost girls.",
                        "Complete the banishing ritual",
                        "   /\\_/\\\n  <  *  >\n   \\/ \\/\n  ---------")
                },
                {
                    MoonContractType.LguDefusal,
                    new MoonContractDefinition(
                        "Defusal",
                        "Defusal",
                        "DEFUSAL",
                        "An armed device is sitting on Company property. Read the wiring off the terminal and shut it down.",
                        "Find the device and read its serial. Run 'lookup <serial>' on the terminal and cut the wires in the order it gives. A wrong cut or timeout sets it off.",
                        "Disarm the armed device",
                        "  .--------.\n  | * ARM  |\n  | //// |\n  '--------'")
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
