using System;
using Y4NGZCompany.ShipSystems.Fuel;

namespace Y4NGZCompany.Tests.FuelChuteRegression
{
    // #1904 S2 rule 1a: what a vanilla or DawnLib SpawnUnlockable does with the chute's entry.
    internal static class SpawnGateChecks
    {
        internal static readonly (string Id, string Name, Action Body)[] Rows =
        {
            ("1904-S2-R1", "another unlockable's spawn is left to vanilla, whatever the fuel system and prefab", () =>
            {
                Check.Equal(FuelChuteSpawnGate.Leave, FuelChutePlacementRules.ResolveSpawnGate(false, false, false), "other entry, fuel off");
                Check.Equal(FuelChuteSpawnGate.Leave, FuelChutePlacementRules.ResolveSpawnGate(false, true, false), "other entry, fuel on");
            }),
            ("1904-S2-R2", "host decision: with the host's fuel system off the chute is not spawned, so no peer gets one", () =>
            {
                Check.Equal(FuelChuteSpawnGate.Skip, FuelChutePlacementRules.ResolveSpawnGate(true, false, false), "fuel off");
            }),
            ("1904-S2-R3", "the fuel-off skip holds when the chute prefab is already awake", () =>
            {
                Check.Equal(FuelChuteSpawnGate.Skip, FuelChutePlacementRules.ResolveSpawnGate(true, false, true), "fuel off, prefab awake");
            }),
            ("1904-S2-R4", "a sleeping chute prefab is woken for the spawn, so the clone spawns active", () =>
            {
                Check.Equal(FuelChuteSpawnGate.Wake, FuelChutePlacementRules.ResolveSpawnGate(true, true, false), "fuel on, prefab asleep");
            }),
            ("1904-S2-R5", "an awake chute prefab (the host's staged spawn woke it) is left as it is", () =>
            {
                Check.Equal(FuelChuteSpawnGate.Leave, FuelChutePlacementRules.ResolveSpawnGate(true, true, true), "fuel on, prefab awake");
            }),
        };
    }
}
