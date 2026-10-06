using System.Collections.Generic;

namespace Y4NGZCompany.Facility.Interior
{
    /// <summary>
    /// Verdict for one candidate facility-entrance anchor point. A rejected anchor is not a
    /// usable path origin: pathing from it produces a euclidean fallback distance that looks
    /// plausible while every reachability answer derived from it is false.
    /// </summary>
    internal readonly struct EntranceAnchorVerdict
    {
        internal readonly bool Accepted;
        internal readonly bool OffElevationBand;
        internal readonly bool OffNavMesh;

        internal EntranceAnchorVerdict(bool accepted, bool offElevationBand, bool offNavMesh)
        {
            Accepted = accepted;
            OffElevationBand = offElevationBand;
            OffNavMesh = offNavMesh;
        }
    }

    /// <summary>
    /// Pure decision logic behind entrance-anchor validation and the reachability fail-open.
    /// Deliberately free of UnityEngine types so the thresholds can be exercised headlessly;
    /// the caller performs the raycasts, the NavMesh samples and the tile-bounds walk and
    /// feeds the results in as plain numbers.
    /// </summary>
    internal static class InteriorEntranceAnchorPolicy
    {
        /// <summary>
        /// How far outside the dungeon's own tile-bounds elevation band an entrance anchor may
        /// still sit and be believed. Interior-side entrance teleports resolve inside the band
        /// by construction, so the tolerance only has to absorb a floor probe that landed on a
        /// ledge or a doorway threshold slightly above the tallest tile. It must stay far below
        /// the surface-to-interior drop of a custom moon (which is hundreds of metres) or the
        /// stale surface-level anchor this exists to catch would be accepted.
        /// </summary>
        internal const float ElevationBandToleranceMeters = 25f;

        /// <summary>
        /// Radius the caller samples the NavMesh at around a candidate anchor. Matches the
        /// radius <c>TryEstimatePathDistance</c> uses for its own origin snap, so an anchor
        /// that passes here is exactly an anchor that pathing can start from.
        /// </summary>
        internal const float NavMeshSampleRadiusMeters = 12f;

        /// <summary>
        /// Fewest tiles that must have been put through the reachability gate before a
        /// zero-reachable outcome counts as evidence against the gate rather than against the
        /// dungeon. A one- or two-tile sample is small enough to be a genuine result.
        /// The tally this is measured against is cumulative for the round, not per-role: the
        /// verdict cache is never cleared between scans, so a role whose area/hallway filters
        /// only left it three tiles is still weighed against every tile any earlier role asked
        /// about. The guard that matters on a genuinely small dungeon is the ladder rather than
        /// this number: a validated anchor set that re-resolves to itself is
        /// <see cref="EntranceRefreshOutcome.Unchanged"/>, which never suppresses on the failure
        /// that observed it, so a handful of genuinely sealed tiles cannot latch the gate off
        /// during the scan that found them.
        /// </summary>
        internal const int MinTilesForFailOpen = 3;

        /// <summary>
        /// How far a NavMesh snap may move an accepted anchor before the snapped point is
        /// discarded and the raw floor-resolved point kept. Entrance-room attribution
        /// discriminates at sub-metre XZ containment, so a 12 m snap can re-attribute the
        /// entrance to a neighbouring tile in a perfectly healthy round; the sample is a
        /// yes/no reachability probe, and only a trivial correction is worth adopting.
        /// </summary>
        internal const float MaxAdoptedNavMeshSnapMeters = 1f;

        /// <summary>
        /// How far inside a tile's XZ footprint an entrance anchor has to stand for the tile to
        /// hold it. The same inset <c>PlacementValidator.IsEntranceTile</c> uses: DunGen tiles
        /// abut, and an anchor on the seam two tiles share must not be claimed by the neighbour.
        /// </summary>
        internal const float EntranceTileInsetMeters = 0.5f;

        /// <summary>
        /// How far outside a tile's vertical span an entrance anchor may sit and still be held by
        /// it. Anchors are floor-resolved, so the anchor can rest on the tile's bottom face.
        /// </summary>
        internal const float EntranceTileVerticalToleranceMeters = 0.5f;

        /// <summary>
        /// Whether a NavMesh sample's hit should replace the raw floor-resolved anchor it was
        /// probed from. Anything larger than a trivial correction is discarded: the probe exists
        /// to answer whether pathing can start here, not to move the entrance.
        /// </summary>
        internal static bool ShouldAdoptNavMeshSnap(float snapDistanceMeters)
        {
            return snapDistanceMeters <= MaxAdoptedNavMeshSnapMeters;
        }

        /// <summary>
        /// What a placement scan that found nothing should do next about the reachability gate.
        /// </summary>
        internal enum EntranceRecoveryStep
        {
            /// <summary>Leave the gate alone — the scan failed for reasons of its own.</summary>
            None,

            /// <summary>Re-resolve the entrance anchors and re-scan with the gate still on.</summary>
            RefreshAnchors,

            /// <summary>Anchor refresh already had its turn; run without the veto.</summary>
            SuppressVeto,
        }

        /// <summary>
        /// The ordering contract behind the fail-open. Refreshing the anchors always precedes
        /// suppressing the veto, because a stale anchor set is the cheap, recoverable cause and
        /// suppression is the round-wide latch: suppressing first would make a subsequent good
        /// anchor set unable to restore the gate it invalidated.
        /// </summary>
        internal static EntranceRecoveryStep DecideRecoveryStep(
            bool alreadySuppressed,
            bool anchorRefreshAttempted,
            int tilesEvaluated,
            int tilesReachable,
            int minTilesEvaluated)
        {
            if (alreadySuppressed)
                return EntranceRecoveryStep.None;
            if (!ShouldFailOpen(tilesEvaluated, tilesReachable, minTilesEvaluated))
                return EntranceRecoveryStep.None;

            return anchorRefreshAttempted
                ? EntranceRecoveryStep.SuppressVeto
                : EntranceRecoveryStep.RefreshAnchors;
        }

        /// <summary>What a forced anchor re-resolution actually produced.</summary>
        internal enum EntranceRefreshOutcome
        {
            /// <summary>A validated set the round has not scanned on yet.</summary>
            Rescan,

            /// <summary>No anchor could be validated at all — the anchors are the fault.</summary>
            Unvalidated,

            /// <summary>A validated set identical to the one already in use.</summary>
            Unchanged,
        }

        internal static EntranceRefreshOutcome ClassifyRefresh(bool validated, bool differsFromPrevious)
        {
            if (!validated)
                return EntranceRefreshOutcome.Unvalidated;

            return differsFromPrevious
                ? EntranceRefreshOutcome.Rescan
                : EntranceRefreshOutcome.Unchanged;
        }

        /// <summary>
        /// What a completed refresh entitles the caller to do, and the second half of the
        /// ordering contract. The three outcomes are deliberately not collapsed into
        /// "usable / not usable":
        /// <list type="bullet">
        /// <item><description><see cref="EntranceRefreshOutcome.Rescan"/> — new evidence, so
        /// re-scan with the gate still on.</description></item>
        /// <item><description><see cref="EntranceRefreshOutcome.Unvalidated"/> — the refresh ran
        /// and could not produce a single believable anchor. That is itself the failed refresh
        /// suppression requires, so the veto goes off now.</description></item>
        /// <item><description><see cref="EntranceRefreshOutcome.Unchanged"/> — the anchors
        /// validated, re-resolved to themselves, and are the best evidence available. Nothing
        /// about this failure argues against the gate, so the scan that provoked it must run
        /// vetoed like any other. The rung is still consumed, so a <em>later</em> qualifying
        /// failure can suppress: two independent failures on stable validated anchors are a
        /// different claim from one.</description></item>
        /// </list>
        /// </summary>
        internal static EntranceRecoveryStep DecideStepAfterRefresh(EntranceRefreshOutcome outcome)
        {
            switch (outcome)
            {
                case EntranceRefreshOutcome.Rescan:
                    return EntranceRecoveryStep.RefreshAnchors;
                case EntranceRefreshOutcome.Unvalidated:
                    return EntranceRecoveryStep.SuppressVeto;
                default:
                    return EntranceRecoveryStep.None;
            }
        }

        /// <summary>
        /// Whether a suppressed round has earned its gate back. Verdicts keep being computed
        /// while suppressed, so a single genuinely reachable tile is proof the anchors now
        /// answer real questions and the round-wide latch must not outlive them.
        /// </summary>
        internal static bool ShouldRestoreVeto(int tilesEvaluated, int tilesReachable)
        {
            return tilesEvaluated > 0 && tilesReachable > 0;
        }

        internal static EntranceAnchorVerdict Evaluate(
            float anchorY,
            bool hasNavMeshNearby,
            float bandMinY,
            float bandMaxY,
            float toleranceMeters)
        {
            bool offBand = !IsWithinElevationBand(anchorY, bandMinY, bandMaxY, toleranceMeters);
            bool offNavMesh = !hasNavMeshNearby;
            return new EntranceAnchorVerdict(!offBand && !offNavMesh, offBand, offNavMesh);
        }

        /// <summary>
        /// A band with <paramref name="bandMinY"/> above <paramref name="bandMaxY"/> is an
        /// unresolved band (no tiles were measured) and accepts every elevation, because
        /// vetoing anchors on evidence we do not have would be worse than not validating.
        /// </summary>
        internal static bool IsWithinElevationBand(float y, float bandMinY, float bandMaxY, float toleranceMeters)
        {
            if (bandMinY > bandMaxY)
                return true;

            float tolerance = toleranceMeters > 0f ? toleranceMeters : 0f;
            return y >= bandMinY - tolerance && y <= bandMaxY + tolerance;
        }

        /// <summary>
        /// Whether an entrance anchor stands inside a tile's bounds. The crew arrives in that
        /// tile, so it is reachable from the entrance by definition: it needs no path probe, and
        /// its verdict is not evidence for or against the reachability gate.
        /// </summary>
        internal static bool HoldsEntranceAnchor(
            float anchorX,
            float anchorY,
            float anchorZ,
            float tileMinX,
            float tileMinY,
            float tileMinZ,
            float tileMaxX,
            float tileMaxY,
            float tileMaxZ)
        {
            return anchorX >= tileMinX + EntranceTileInsetMeters
                && anchorX <= tileMaxX - EntranceTileInsetMeters
                && anchorZ >= tileMinZ + EntranceTileInsetMeters
                && anchorZ <= tileMaxZ - EntranceTileInsetMeters
                && anchorY >= tileMinY - EntranceTileVerticalToleranceMeters
                && anchorY <= tileMaxY + EntranceTileVerticalToleranceMeters;
        }

        /// <summary>
        /// Whether the placement scan should run without the entrance-reachability veto.
        /// Only a dungeon in which the gate rejected <em>every</em> tile it looked at qualifies:
        /// the gate is a sealed-room filter, and a dungeon with no reachable room at all is not
        /// a dungeon the crew was dropped into, so the anchors it pathed from must be wrong.
        /// One reachable tile is enough to prove the gate is answering real questions, which is
        /// what keeps a legitimate handful of sealed-tile rejects behaving exactly as before.
        /// </summary>
        internal static bool ShouldFailOpen(int tilesEvaluated, int tilesReachable, int minTilesEvaluated)
        {
            return tilesEvaluated >= minTilesEvaluated && tilesReachable <= 0;
        }

        /// <summary>
        /// Elevation band of the dungeon's tiles. Returns false when nothing was measured, and
        /// the out band is then the unresolved band <see cref="IsWithinElevationBand"/> accepts.
        /// </summary>
        internal static bool TryBuildElevationBand(
            IReadOnlyList<float> tileBoundsMinY,
            IReadOnlyList<float> tileBoundsMaxY,
            out float bandMinY,
            out float bandMaxY)
        {
            bandMinY = 1f;
            bandMaxY = 0f;
            if (tileBoundsMinY == null || tileBoundsMaxY == null)
                return false;

            int count = tileBoundsMinY.Count < tileBoundsMaxY.Count ? tileBoundsMinY.Count : tileBoundsMaxY.Count;
            if (count <= 0)
                return false;

            float min = float.MaxValue;
            float max = float.MinValue;
            for (int i = 0; i < count; i++)
            {
                if (tileBoundsMinY[i] < min)
                    min = tileBoundsMinY[i];
                if (tileBoundsMaxY[i] > max)
                    max = tileBoundsMaxY[i];
            }

            if (min > max)
                return false;

            bandMinY = min;
            bandMaxY = max;
            return true;
        }
    }
}
