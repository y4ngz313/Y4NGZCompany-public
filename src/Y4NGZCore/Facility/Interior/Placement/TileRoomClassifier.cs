using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Facility.Cameras.Placement;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    /// <summary>What a DunGen tile is, as far as objective placement cares.</summary>
    internal enum TileRoomKind
    {
        Room,
        Hallway,
        Junction,
        Stair,
        Catwalk,
        Connector,
        Entrance
    }

    /// <summary>Which signal decided a <see cref="TileRoomVerdict"/>.</summary>
    internal enum TileRoomVerdictSource
    {
        Name,
        TileSet,
        Archetype,
        Shape
    }

    internal readonly struct TileRoomVerdict
    {
        internal readonly TileRoomKind Kind;
        internal readonly TileRoomVerdictSource Source;

        /// <summary>The identity token that matched, or the shape rule that fired.</summary>
        internal readonly string Token;

        internal TileRoomVerdict(TileRoomKind kind, TileRoomVerdictSource source, string token)
        {
            Kind = kind;
            Source = source;
            Token = token ?? string.Empty;
        }

        internal bool IsRoom => Kind == TileRoomKind.Room;

        /// <summary>Hallways, junctions, stairs, catwalks, and connectors: tiles the crew walks through, not into.</summary>
        internal bool IsTransit => Kind != TileRoomKind.Room && Kind != TileRoomKind.Entrance;

        public override string ToString()
        {
            return $"{Kind}/{Source}:{Token}";
        }
    }

    /// <summary>
    /// Room-versus-transit classification for objective placement (#686). Identity first, shape last.
    ///
    /// The AABB rule in <see cref="TileShapeClassifier"/> reads every square-ish tile as a room, and
    /// vanilla's corridor junctions (<c>HallwayCloverIntersection</c>, <c>HallwayCloverInverse</c>,
    /// <c>THallwayIntersectionB</c>) are 9.5 x 9.5 m squares with one to four used doorways — by
    /// bounds they are indistinguishable from a small room, which is why every contract objective
    /// kept landing in them (Test 3, 2026-09-03). A DunGen tile carries its prefab name, its
    /// <c>TileSet</c>, and its <c>DungeonArchetype</c>; for vanilla interiors those names say
    /// exactly what the tile is, and modded interiors overwhelmingly follow the same vocabulary.
    /// So the name is the primary signal, the tile set and archetype names are consulted next, and
    /// the bounds rule is only the fallback for a tile whose identity says nothing.
    ///
    /// Walkable-area classification (NavMesh triangulation per tile) was considered and rejected
    /// for now: it costs a whole-NavMesh triangulation per round and its thresholds would have to
    /// be tuned blind, while the identity rule is exact for the interiors that matter first. The
    /// shape fallback is the seam where a walkable-area signal can be added later.
    ///
    /// Pure and allocation-free on the classify path, so the regression in
    /// <c>tests/InteriorTileRoomClassifierChecks</c> can run it headless over the tile list of a
    /// real generated dungeon.
    /// </summary>
    internal static class TileRoomClassifier
    {
        private readonly struct TokenRule
        {
            internal readonly string Token;
            internal readonly TileRoomKind Kind;

            internal TokenRule(string token, TileRoomKind kind)
            {
                Token = token;
                Kind = kind;
            }
        }

        // Ordered: the first rule whose token appears in the (lower-cased) name wins, so the transit
        // vocabulary is checked before the room vocabulary. "hallway" therefore beats "hall", and a
        // "StartRoom" is the entrance rather than a room. Tokens are deliberately whole fragments of
        // real prefab names (vanilla Level1Flow / Level2Flow / Level3Flow and the modded interiors
        // seen in the logs) rather than clever stems, so a reader can trace every verdict.
        private static readonly TokenRule[] IdentityRules =
        {
            // Entrance tiles. Placement engines exclude them on their own, but a tile identified as
            // the entrance must never read as a room either.
            new TokenRule("startroom", TileRoomKind.Entrance),
            new TokenRule("starttile", TileRoomKind.Entrance),
            new TokenRule("entrance", TileRoomKind.Entrance),
            new TokenRule("entryroom", TileRoomKind.Entrance),
            new TokenRule("exittile", TileRoomKind.Entrance),

            // Corridor junctions: cross, T, and clover shapes with square AABBs.
            new TokenRule("intersect", TileRoomKind.Junction),
            new TokenRule("junction", TileRoomKind.Junction),
            new TokenRule("clover", TileRoomKind.Junction),
            new TokenRule("crossroad", TileRoomKind.Junction),
            new TokenRule("crossing", TileRoomKind.Junction),

            // Vertical transit.
            new TokenRule("stair", TileRoomKind.Stair),
            new TokenRule("ramp", TileRoomKind.Stair),
            new TokenRule("elevator", TileRoomKind.Stair),
            new TokenRule("ladder", TileRoomKind.Stair),

            // Elevated walkways.
            new TokenRule("catwalk", TileRoomKind.Catwalk),
            new TokenRule("gantry", TileRoomKind.Catwalk),
            new TokenRule("bridge", TileRoomKind.Catwalk),

            // Short link pieces between tiles.
            new TokenRule("connector", TileRoomKind.Connector),
            new TokenRule("transition", TileRoomKind.Connector),
            new TokenRule("diagonal", TileRoomKind.Connector),
            new TokenRule("corner", TileRoomKind.Connector),

            // Straight and bent corridors.
            new TokenRule("hallway", TileRoomKind.Hallway),
            new TokenRule("corridor", TileRoomKind.Hallway),
            new TokenRule("passage", TileRoomKind.Hallway),
            new TokenRule("tunnel", TileRoomKind.Hallway),
            new TokenRule("walkway", TileRoomKind.Hallway),

            // Rooms. "hall" sits here on purpose: by now "hallway" has already been tested, so a
            // GrandHall or MainHall reads as the room it is.
            new TokenRule("room", TileRoomKind.Room),
            new TokenRule("storage", TileRoomKind.Room),
            new TokenRule("server", TileRoomKind.Room),
            new TokenRule("office", TileRoomKind.Room),
            new TokenRule("library", TileRoomKind.Room),
            new TokenRule("kitchen", TileRoomKind.Room),
            new TokenRule("bath", TileRoomKind.Room),
            new TokenRule("bedroom", TileRoomKind.Room),
            new TokenRule("cellar", TileRoomKind.Room),
            new TokenRule("vault", TileRoomKind.Room),
            new TokenRule("closet", TileRoomKind.Room),
            new TokenRule("study", TileRoomKind.Room),
            new TokenRule("dining", TileRoomKind.Room),
            new TokenRule("lounge", TileRoomKind.Room),
            new TokenRule("chamber", TileRoomKind.Room),
            new TokenRule("quarters", TileRoomKind.Room),
            new TokenRule("barracks", TileRoomKind.Room),
            new TokenRule("cafeteria", TileRoomKind.Room),
            new TokenRule("infirmary", TileRoomKind.Room),
            new TokenRule("garage", TileRoomKind.Room),
            new TokenRule("workshop", TileRoomKind.Room),
            new TokenRule("armory", TileRoomKind.Room),
            new TokenRule("armoury", TileRoomKind.Room),
            new TokenRule("pantry", TileRoomKind.Room),
            new TokenRule("lobby", TileRoomKind.Room),
            new TokenRule("atrium", TileRoomKind.Room),
            new TokenRule("warehouse", TileRoomKind.Room),
            new TokenRule("reactor", TileRoomKind.Room),
            new TokenRule("generator", TileRoomKind.Room),
            new TokenRule("boiler", TileRoomKind.Room),
            new TokenRule("theater", TileRoomKind.Room),
            new TokenRule("theatre", TileRoomKind.Room),
            new TokenRule("chapel", TileRoomKind.Room),
            new TokenRule("gallery", TileRoomKind.Room),
            new TokenRule("laboratory", TileRoomKind.Room),
            new TokenRule("lab", TileRoomKind.Room),
            new TokenRule("hall", TileRoomKind.Room),
        };

        /// <summary>
        /// Classifies one tile from its identity strings and, failing those, its bounds.
        /// <paramref name="strictShape"/> selects the strict or relaxed thresholds of the bounds
        /// fallback only; identity verdicts do not depend on it.
        /// </summary>
        internal static TileRoomVerdict Classify(
            string tileName,
            string tileSetName,
            string archetypeName,
            Bounds bounds,
            float area,
            int usedDoorwayCount,
            bool strictShape)
        {
            if (TryClassifyByIdentity(tileName, TileRoomVerdictSource.Name, out TileRoomVerdict verdict))
                return verdict;
            if (TryClassifyByIdentity(tileSetName, TileRoomVerdictSource.TileSet, out verdict))
                return verdict;
            if (TryClassifyByIdentity(archetypeName, TileRoomVerdictSource.Archetype, out verdict))
                return verdict;

            return ClassifyByShape(bounds, area, usedDoorwayCount, strictShape);
        }

        /// <summary>Identity-only classification; false when none of the strings carries a known token.</summary>
        internal static bool TryClassifyByIdentity(string identity, TileRoomVerdictSource source, out TileRoomVerdict verdict)
        {
            verdict = default;
            if (string.IsNullOrEmpty(identity))
                return false;

            string lowered = identity.ToLowerInvariant();
            for (int i = 0; i < IdentityRules.Length; i++)
            {
                TokenRule rule = IdentityRules[i];
                if (lowered.IndexOf(rule.Token, StringComparison.Ordinal) >= 0)
                {
                    verdict = new TileRoomVerdict(rule.Kind, source, rule.Token);
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The bounds fallback: the shared AABB aspect rule plus the doorway-count junction
        /// signature from <see cref="TileShapeClassifier"/>. Only reached for tiles whose names say
        /// nothing, so the diagnostics carry the rule that fired.
        /// </summary>
        internal static TileRoomVerdict ClassifyByShape(Bounds bounds, float area, int usedDoorwayCount, bool strict)
        {
            if (TileShapeClassifier.LooksHallwayLike(bounds, area, strict))
                return new TileRoomVerdict(TileRoomKind.Hallway, TileRoomVerdictSource.Shape, strict ? "aabb-strict" : "aabb-relaxed");
            if (TileShapeClassifier.LooksHallwayLike(bounds, area, strict, usedDoorwayCount))
                return new TileRoomVerdict(TileRoomKind.Junction, TileRoomVerdictSource.Shape, "doorway-junction");
            return new TileRoomVerdict(TileRoomKind.Room, TileRoomVerdictSource.Shape, "aabb-room");
        }

        /// <summary>
        /// True when at least one entry is a room. Placement scans use this to decide whether
        /// transit tiles may enter the candidate list at all: they are a last resort for interiors
        /// (the mineshaft, for one) that have no rooms, never a competitor when rooms exist.
        /// </summary>
        internal static bool AnyRoom(IReadOnlyList<TileRoomVerdict> verdicts)
        {
            if (verdicts == null)
                return false;
            for (int i = 0; i < verdicts.Count; i++)
            {
                if (verdicts[i].IsRoom)
                    return true;
            }

            return false;
        }
    }
}
