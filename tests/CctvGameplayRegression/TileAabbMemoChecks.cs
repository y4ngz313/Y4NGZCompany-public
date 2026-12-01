using System;
using Y4NGZCompany.Facility.Cameras;
using static Checks;

/// <summary>
/// #1433: the tile AABB memo behind DungeonCameraSpawner.ComputeWorldAabbLocal. Transforms
/// added anywhere under the dungeon root used to clear every tile's bounds, so each
/// left-compositor pass rewalked ~16 tiles while Blacksite soldiers spawned. TileAabbMemo is
/// compiled directly into this suite.
/// </summary>
internal static class TileAabbMemoChecks
{
    private const int RootId = 4100;
    private const int OtherRootId = 4200;
    private const int TileA = 17;
    private const int TileB = 23;
    private const int RootTransforms = 5000;
    private const int TileAChildren = 12;
    private const int TileBChildren = 4;

    internal static void Run()
    {
        var memo = new TileAabbMemo<string>();
        var stampA = new TileAabbStamp(RootId, RootTransforms, TileAChildren);
        Check(!memo.TryGet(TileA, stampA, out _), "AABB_UNRELATED_CHURN: an empty memo must miss");
        memo.Store(TileA, stampA, "A0");

        // AABB_UNRELATED_CHURN: soldiers, gibs and bullets added under the Systems root.
        long missesBefore = memo.Misses;
        int hits = 0;
        bool valuesKept = true;
        for (int added = 1; added <= 50; added++)
        {
            if (memo.TryGet(TileA, new TileAabbStamp(RootId, RootTransforms + added, TileAChildren), out string value))
            {
                hits++;
                valuesKept &= value == "A0";
            }
        }
        Check(hits == 50 && valuesKept && memo.Misses == missesBefore,
            "AABB_UNRELATED_CHURN: transforms added outside a tile must not recompute its bounds " +
            $"(hits={hits} recomputes={memo.Misses - missesBefore})");
        Check(memo.ChurnHits == 50,
            $"AABB_UNRELATED_CHURN: every hit the whole-root key would have recomputed must be counted (churnHits={memo.ChurnHits})");

        // AABB_OWN_CHILD: our camera prop or alarm bar parented straight under the tile.
        int rootNow = RootTransforms + 50;
        var grownA = new TileAabbStamp(RootId, rootNow + 1, TileAChildren + 1);
        Check(!memo.TryGet(TileA, grownA, out _),
            "AABB_OWN_CHILD: a child parented into the tile must recompute that tile's bounds");
        memo.Store(TileA, grownA, "A1");
        Check(memo.TryGet(TileA, grownA, out string afterGrow) && afterGrow == "A1",
            "AABB_OWN_CHILD: the recomputed bounds must be reused until the tile changes again");

        // AABB_EXPLICIT_INVALIDATE: a mesh added or moved below the tile's direct children.
        var stampB = new TileAabbStamp(RootId, rootNow + 1, TileBChildren);
        memo.Store(TileB, stampB, "B0");
        memo.Invalidate(TileA);
        Check(!memo.TryGet(TileA, grownA, out _),
            "AABB_EXPLICIT_INVALIDATE: an invalidated tile must recompute its bounds");
        memo.Store(TileA, grownA, "A2");
        Check(memo.TryGet(TileB, stampB, out string untouchedB) && untouchedB == "B0",
            "AABB_EXPLICIT_INVALIDATE: invalidating one tile must keep every other tile's bounds");

        // AABB_NEW_DUNGEON: a new dungeon root.
        Check(!memo.TryGet(TileA, new TileAabbStamp(OtherRootId, rootNow + 1, TileAChildren + 1), out _),
            "AABB_NEW_DUNGEON: a new dungeon root must recompute every tile (tile A)");
        Check(!memo.TryGet(TileB, new TileAabbStamp(OtherRootId, rootNow + 1, TileBChildren), out _),
            "AABB_NEW_DUNGEON: a new dungeon root must recompute every tile (tile B)");

        Console.WriteLine("Tile AABB memo checks passed.");
    }
}
