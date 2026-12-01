using System;
using Y4NGZCompany.Contracts._Shared;

// #1684: the card's typing coroutines share one looping typewriter source. These rows drive the production hold
// the way ContractHUDManager does: TypewriterText acquires and releases its owner, each owner's stop site releases
// it, and the hide, new-card, disable and destroy paths clear it. A release that returns true stops the loop.
internal static class TypewriterLoopChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var overlap = new ContractHudTypewriterHold();
        overlap.Acquire(ContractHudTypewriterOwner.Objective);
        overlap.Acquire(ContractHudTypewriterOwner.Side);
        check(!overlap.Release(ContractHudTypewriterOwner.Objective) && overlap.IsHeld,
            "TypewriterLoop overlap: an advance finishing while a section reveal still types keeps the loop playing");
        check(overlap.Release(ContractHudTypewriterOwner.Side) && !overlap.IsHeld,
            "TypewriterLoop overlap: the last typer to finish stops the loop");

        var cleared = new ContractHudTypewriterHold();
        cleared.Acquire(ContractHudTypewriterOwner.Arrival);
        cleared.Acquire(ContractHudTypewriterOwner.Side);
        cleared.Clear();
        check(!cleared.IsHeld, "TypewriterLoop clear: a hide that stops every typer leaves nobody holding the loop");
        cleared.Acquire(ContractHudTypewriterOwner.Objective);
        check(!cleared.Release(ContractHudTypewriterOwner.Side) && cleared.IsHeld,
            "TypewriterLoop clear: a typer cleared mid-line that finishes later cannot stop another owner's loop");

        var unheld = new ContractHudTypewriterHold();
        check(!unheld.Release(ContractHudTypewriterOwner.Side) && !unheld.IsHeld,
            "TypewriterLoop release: a stop site with no typer running releases nothing");
        unheld.Release(ContractHudTypewriterOwner.Side);
        unheld.Acquire(ContractHudTypewriterOwner.Side);
        check(unheld.IsHeld && unheld.Release(ContractHudTypewriterOwner.Side) && !unheld.IsHeld,
            "TypewriterLoop release: extra releases never go below zero, so one typer's end still stops its loop");

        var restarted = new ContractHudTypewriterHold();
        restarted.Acquire(ContractHudTypewriterOwner.Objective);
        restarted.Acquire(ContractHudTypewriterOwner.Objective);
        check(restarted.Release(ContractHudTypewriterOwner.Objective) && !restarted.IsHeld,
            "TypewriterLoop owner: a typer killed without its tail and typed again by its owner needs one release, not two");
    }
}
