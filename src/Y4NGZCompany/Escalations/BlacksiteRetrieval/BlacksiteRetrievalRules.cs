using Y4NGZCompany.Contracts._Shared;
namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal static class BlacksiteRetrievalRules
    {
        internal static bool IsContractEligible(MoonContractType contract)
        {
            return contract == MoonContractType.Payload
                   || contract == MoonContractType.ShadowRaid
                   || contract == MoonContractType.Defuse;
        }

        internal static bool UsesEmbeddedHardDrive(MoonContractType contract)
        {
            return contract == MoonContractType.ShadowRaid;
        }

        internal static bool CreatesEventHardDrive(MoonContractType contract)
        {
            return contract == MoonContractType.Payload
                   || contract == MoonContractType.Defuse;
        }

        internal static bool CanSchedule(MoonContractType contract, bool moonEligible, bool enabled)
        {
            return enabled && moonEligible && IsContractEligible(contract);
        }

        internal static bool ShouldCleanupUntouchedEventDrive(
            bool eventCreated,
            bool isHeld,
            bool isPocketed,
            bool hasBeenHeld,
            bool heldByPlayerOnServer,
            bool isInShipRoom,
            bool isInElevator,
            bool soldierHeld)
        {
            return eventCreated
                   && !isHeld
                   && !isPocketed
                   && !hasBeenHeld
                   && !heldByPlayerOnServer
                   && !isInShipRoom
                   && !isInElevator
                   && !soldierHeld;
        }
    }
}
