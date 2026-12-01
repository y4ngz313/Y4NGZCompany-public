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
    /// One reachability answer: whether a complete path reached the target, and the entrance
    /// estimate that stays its distance whichever origin reached it.
    /// </summary>
    internal readonly struct ReachabilityVerdict
    {
        internal readonly bool Reachable;
        internal readonly float Distance;

        internal ReachabilityVerdict(bool reachable, float distance)
        {
            Reachable = reachable;
            Distance = distance;
        }
    }

    /// <summary>
    /// What one mineshaft lift-origin decision was made from: the instance ids of the lift
    /// controller and of its top and bottom points, 0 for one that is absent or destroyed.
    /// </summary>
    internal readonly struct LiftOriginInputs
    {
        internal readonly int ControllerId;
        internal readonly int TopPointId;
        internal readonly int BottomPointId;

        internal LiftOriginInputs(int controllerId, int topPointId, int bottomPointId)
        {
            ControllerId = controllerId;
            TopPointId = topPointId;
            BottomPointId = bottomPointId;
        }

        /// <summary>Whether the lift has both its top and its bottom point.</summary>
        internal bool HasBothPoints => TopPointId != 0 && BottomPointId != 0;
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

        /// <summary>What the provisional -> validated anchor transition does with the fail-open state.</summary>
        internal enum ValidatedRecomputeOutcome
        {
            /// <summary>Adopt the verdicts pathed from the validated anchors and end any fail-open.</summary>
            AcceptValidated,

            /// <summary>
            /// Keep the validated verdicts and the provisional state: a latched fail-open stays on,
            /// or, in a round that was not failed open, the provisional reachable verdicts are laid
            /// back on top of them.
            /// </summary>
            KeepProvisional,
        }

        /// <summary>
        /// Whether the verdicts re-pathed from a freshly validated anchor set may replace
        /// what the provisional set left behind. Validation proves an anchor sits on the NavMesh
        /// inside the dungeon's elevation band, not that a route leaves it, so the validated set
        /// has to earn its authority the same way the gate does: by reaching a tile. It is accepted
        /// when there is nothing provisional to keep (no latch and no reachable verdict), when it
        /// reached any tile, or when it was asked about fewer than
        /// <paramref name="minTilesForFailOpen"/> tiles, a sample too small to count against it
        /// (<see cref="ShouldFailOpen"/>). Otherwise it reached nothing on a sample that would
        /// itself fail open, and restoring the veto on its word would exclude every tile in the
        /// dungeon, which is what the Calist round did.
        /// </summary>
        internal static ValidatedRecomputeOutcome DecideValidatedRecompute(
            bool provisionalSuppressed,
            int provisionalReachable,
            int validatedEvaluated,
            int validatedReachable,
            int minTilesForFailOpen)
        {
            if (!provisionalSuppressed && provisionalReachable <= 0)
                return ValidatedRecomputeOutcome.AcceptValidated;

            return ShouldFailOpen(validatedEvaluated, validatedReachable, minTilesForFailOpen)
                ? ValidatedRecomputeOutcome.KeepProvisional
                : ValidatedRecomputeOutcome.AcceptValidated;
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
        /// Whether a tile is the mineshaft lift landing's own tile, which the landing never counts
        /// as another tile it reaches: the landing lies inside the tile's bounds grown by
        /// <see cref="EntranceTileInsetMeters"/> on every XZ face and
        /// <see cref="EntranceTileVerticalToleranceMeters"/> past the bottom and top faces. Looser
        /// than <see cref="HoldsEntranceAnchor"/> on purpose: a landing near a tile's edge, or on
        /// the seam two tiles share, is held by every tile it stands in.
        /// </summary>
        internal static bool HoldsLiftLanding(
            float landingX,
            float landingY,
            float landingZ,
            float tileMinX,
            float tileMinY,
            float tileMinZ,
            float tileMaxX,
            float tileMaxY,
            float tileMaxZ)
        {
            return landingX >= tileMinX - EntranceTileInsetMeters
                && landingX <= tileMaxX + EntranceTileInsetMeters
                && landingZ >= tileMinZ - EntranceTileInsetMeters
                && landingZ <= tileMaxZ + EntranceTileInsetMeters
                && landingY >= tileMinY - EntranceTileVerticalToleranceMeters
                && landingY <= tileMaxY + EntranceTileVerticalToleranceMeters;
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
        /// Adds one cached tile verdict to the tally. This is the evidence the recovery ladder, the
        /// fail-open latch, provisional promotion and the Blacksite tally decide on: entrance
        /// verdicts only. The lift answer is never an input, so a tile only the lift reaches counts
        /// as evaluated and unreached, as before the lift was an origin. A tile an entrance anchor
        /// stands in adds nothing: a definition is not evidence about the gate.
        /// </summary>
        internal static void AddToReachabilityTally(
            bool anchorTile,
            bool entranceReachable,
            ref int tilesEvaluated,
            ref int tilesReachable)
        {
            if (anchorTile)
                return;

            tilesEvaluated++;
            if (entranceReachable)
                tilesReachable++;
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

        /// <summary>
        /// What the three conditions on a mineshaft lift's bottom landing decided. Only
        /// <see cref="Accepted"/> makes the landing a reachability origin.
        /// </summary>
        internal enum LiftOriginOutcome
        {
            /// <summary>No lift, or a lift without a top or bottom point.</summary>
            NoLift,

            /// <summary>The floor-resolved bottom point fails entrance-anchor validation.</summary>
            BottomRejected,

            /// <summary>No validated entrance anchor has a complete path to the floor-resolved top point.</summary>
            TopUnreached,

            /// <summary>No complete path leaves the landing for a tile other than the one holding it.</summary>
            Island,

            /// <summary>The landing is a reachability origin.</summary>
            Accepted,
        }

        /// <summary>Which origins one reachability answer may path from.</summary>
        internal enum ReachabilityOrigins
        {
            /// <summary>The facility entrance anchors, or the caller's own list, only.</summary>
            EntrancesOnly,

            /// <summary>The facility entrance anchors, then a usable mineshaft lift landing.</summary>
            EntrancesAndLift,
        }

        /// <summary>
        /// How many tiles other than its own the lift landing tries to reach, nearest first, before
        /// it is an <see cref="LiftOriginOutcome.Island"/>.
        /// </summary>
        internal const int LiftOtherTileProbeLimit = 4;

        /// <summary>
        /// Whether a mineshaft lift's bottom landing is one more origin of the reachability answers.
        /// The ride between the top and bottom points is taken as given, as vanilla enemies take it;
        /// the walks on either side of it are proved: the landing validates like an entrance anchor,
        /// a validated entrance anchor reaches the top point, and the landing reaches a tile other
        /// than its own. The first condition that fails names the outcome. The landing gives
        /// reachability only, never a distance. <paramref name="hasLift"/> is
        /// <see cref="LiftOriginInputs.HasBothPoints"/>.
        /// </summary>
        internal static LiftOriginOutcome DecideLiftOrigin(
            bool hasLift,
            bool bottomValidated,
            bool topReachedFromEntrance,
            bool reachesOtherTile)
        {
            if (!hasLift)
                return LiftOriginOutcome.NoLift;
            if (!bottomValidated)
                return LiftOriginOutcome.BottomRejected;
            if (!topReachedFromEntrance)
                return LiftOriginOutcome.TopUnreached;

            return reachesOtherTile ? LiftOriginOutcome.Accepted : LiftOriginOutcome.Island;
        }

        /// <summary>
        /// Whether the lift origin must be decided again: the lift controller or its top or bottom
        /// point appeared, went, was destroyed or was replaced since <paramref name="decided"/>.
        /// </summary>
        internal static bool ShouldRedecideLiftOrigin(LiftOriginInputs decided, LiftOriginInputs current)
        {
            return decided.ControllerId != current.ControllerId
                || decided.TopPointId != current.TopPointId
                || decided.BottomPointId != current.BottomPointId;
        }

        /// <summary>
        /// Whether an answer should path from the lift landing: its scope admits the lift, the
        /// landing is usable, and no entrance already reached the target.
        /// </summary>
        internal static bool ShouldTryLiftOrigin(ReachabilityOrigins origins, bool liftOriginUsable, bool entranceComplete)
        {
            return origins == ReachabilityOrigins.EntrancesAndLift && liftOriginUsable && !entranceComplete;
        }

        /// <summary>
        /// The origins a placement request's reachability answers may path from. A request whose
        /// fixture is later walked from an entrance asks for <see cref="ReachabilityOrigins.EntrancesOnly"/>.
        /// </summary>
        internal static ReachabilityOrigins OriginsFor(bool entranceReachabilityOnly)
        {
            return entranceReachabilityOnly ? ReachabilityOrigins.EntrancesOnly : ReachabilityOrigins.EntrancesAndLift;
        }

        /// <summary>
        /// One reachability answer from the entrance result and the lift result. The lift counts
        /// only for <see cref="ReachabilityOrigins.EntrancesAndLift"/>. The distance is the entrance
        /// estimate whichever origin reached the target, so a target only the lift reaches keeps
        /// the distance it has without the lift.
        /// </summary>
        internal static ReachabilityVerdict DecideReachability(
            ReachabilityOrigins origins,
            bool entranceComplete,
            float entranceDistance,
            bool liftComplete)
        {
            bool liftCounts = origins == ReachabilityOrigins.EntrancesAndLift && liftComplete;
            return new ReachabilityVerdict(entranceComplete || liftCounts, entranceDistance);
        }

        /// <summary>What a placement pose must prove about its route before it is placed.</summary>
        internal enum RouteProof
        {
            /// <summary>Nothing beyond the request's own interaction-point check.</summary>
            None,

            /// <summary>A complete path from an entrance anchor or a usable lift landing.</summary>
            EntranceRoute,

            /// <summary>A link-free walk from a validated origin to the fixture's front.</summary>
            PlayerRoute,
        }

        /// <summary>
        /// The route a pose must prove. A request that requires a player route proves one at every
        /// elevation: standing near an entrance's height does not make a pose walkable. Any other
        /// request proves an entrance route only outside the entrance elevation band.
        /// </summary>
        internal static RouteProof DecideRouteProof(bool requirePlayerRoute, bool withinEntranceBand)
        {
            if (requirePlayerRoute)
                return RouteProof.PlayerRoute;

            return withinEntranceBand ? RouteProof.None : RouteProof.EntranceRoute;
        }

        /// <summary>
        /// The origins a player route may start from. Only validated entrance anchors count, and
        /// none while the reachability veto is suppressed: the fail-open answers that a suppressed
        /// or unvalidated set gives other fixtures prove no walk. The lift landing joins them only
        /// when its decision was <see cref="LiftOriginOutcome.Accepted"/> and a link-free walk from a
        /// validated anchor reaches the lift's top point (<paramref name="liftTopWalked"/>): the ride
        /// is taken as given, the walks on either side of it are proved like the player's own. False
        /// when no origin may.
        /// </summary>
        internal static bool TryDecidePlayerRouteOrigins(
            bool anchorsValidated,
            bool vetoSuppressed,
            bool liftAccepted,
            bool liftTopWalked,
            out ReachabilityOrigins origins)
        {
            origins = liftAccepted && liftTopWalked
                ? ReachabilityOrigins.EntrancesAndLift
                : ReachabilityOrigins.EntrancesOnly;
            return anchorsValidated && !vetoSuppressed;
        }
    }
}
