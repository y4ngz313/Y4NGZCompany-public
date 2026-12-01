using System;
using Y4NGZCompany.Contracts._Shared;

// #1614: which scan node a section's subject already carries may be pinned in place of Contracted's
// own, and the header our own node carries.
internal static class ScanPinChecks
{
    private const int LocationNodeType = 0;
    private const int DangerNodeType = 1;

    internal static void Run(Action<bool, string> check)
    {
        check(SideObjectiveScanPinPolicy.CanReuse(true, true, SideObjectiveScanPinPolicy.NoCreature, LocationNodeType)
                && SideObjectiveScanPinPolicy.CanReuse(true, true, SideObjectiveScanPinPolicy.NoCreature, DangerNodeType),
            "a live plain label on the subject is pinned as it is");
        check(!SideObjectiveScanPinPolicy.CanReuse(true, true, SideObjectiveScanPinPolicy.NoCreature, SideObjectiveScanPinPolicy.ScrapNodeType),
            "a scrap node is never pinned: it would add to the scan total");
        check(!SideObjectiveScanPinPolicy.CanReuse(true, true, 0, LocationNodeType)
                && !SideObjectiveScanPinPolicy.CanReuse(true, true, 7, DangerNodeType),
            "a creature node is never pinned: it would reach vanilla's creature-scan RPC");
        check(!SideObjectiveScanPinPolicy.CanReuse(false, true, SideObjectiveScanPinPolicy.NoCreature, LocationNodeType)
                && !SideObjectiveScanPinPolicy.CanReuse(true, false, SideObjectiveScanPinPolicy.NoCreature, LocationNodeType),
            "an inactive node, or one whose own GameObject has no scan-layer collider, is not a scan node to reuse");

        check(SideObjectiveScanPinPolicy.Header(ContractHudSideKind.Optional, "Crowd") == "Crowd"
                && SideObjectiveScanPinPolicy.Header(ContractHudSideKind.Optional, "CRASHED SHIP") == "CRASHED SHIP",
            "our node's header is the section's source title as written");
        check(SideObjectiveScanPinPolicy.Header(ContractHudSideKind.Optional, string.Empty) == ContractHudSideSection.OptionalHeaderPrefix
                && SideObjectiveScanPinPolicy.Header(ContractHudSideKind.Optional, null) == ContractHudSideSection.OptionalHeaderPrefix,
            "a source with no title (an interior missing from the copy table) still pins a headed node");
        check(SideObjectiveScanPinPolicy.Header(ContractHudSideKind.Optional, "<b>Vault</b>").IndexOf('<') < 0,
            "a title cannot inject scan-label markup");
    }
}
