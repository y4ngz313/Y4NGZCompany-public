namespace Y4NGZCompany.Contracts._Shared
{
    /// <summary>
    /// The pure half of the progression publisher: event-id composition and the
    /// attribution fallback decision. Nothing here touches Unity or Netcode, so the
    /// dedupe keys and the "attributed actor vs. crew-wide fan-out" rule can be
    /// exercised by <c>tests/ContractProgressionEventRegression</c> off-engine.
    ///
    /// Every id is unique per (round, occurrence, credited player). Attributed events
    /// publish exactly one id; the crew-wide fallback publishes one id per participant.
    /// The <c>ulong.MaxValue</c> sentinel means "no identifiable actor" everywhere in
    /// this system - <see cref="ContractProgressionEvents.ResolveClientId"/> returns it
    /// for a null player, and <see cref="ContractProgressionEvents.Publish"/> drops it.
    /// </summary>
    internal static class ContractProgressionEventIds
    {
        /// <summary>Sentinel client id meaning "the actor could not be identified".</summary>
        internal const ulong UnknownPlayerClientId = ulong.MaxValue;

        /// <summary>
        /// True when <paramref name="actorClientId"/> is not the sentinel. False always selects the
        /// crew-wide fan-out fallback; true only means an id was recorded, not that its owner is
        /// still here. Sole crediting additionally requires the roster check in
        /// <c>ContractProgressionEvents.IsCreditableActor</c> (#406) - this half of the
        /// system is deliberately engine-free and cannot see the roster.
        /// </summary>
        internal static bool IsAttributable(ulong actorClientId)
        {
            return actorClientId != UnknownPlayerClientId;
        }

        // ---- existing kinds (ids unchanged; only the credited player can now differ) ----

        internal static string BlackoutAuditRestored(string roundId, ulong playerClientId)
        {
            return $"blackout.restored.{roundId}.{playerClientId}";
        }

        internal static string PestControlCompleted(string roundId, ulong playerClientId)
        {
            return $"pestcontrol.completed.{roundId}.{playerClientId}";
        }

        internal static string WasteDisposalCompleted(string roundId, ulong playerClientId)
        {
            return $"wastedisposal.completed.{roundId}.{playerClientId}";
        }

        /// <summary>
        /// The attributed shape: once per survey target per credited player, used only when the
        /// placer is known. The credited player is part of the key for the same reason it is on
        /// every other fallback-capable kind - without it the crew-wide fan-out emitted one id for
        /// the whole crew and a per-player statistic could never be credited.
        ///
        /// This shape means "this player placed it". The crew-wide payout for the same target is
        /// <see cref="SurveyDronePlacedCrewWide"/>, so the two are distinguishable by id alone.
        /// </summary>
        internal static string SurveyDronePlaced(string roundId, int targetIndex, ulong playerClientId)
        {
            return $"survey.drone.{roundId}.{Clamp(targetIndex, 0)}.{playerClientId}";
        }

        /// <summary>
        /// The crew-wide fan-out shape of <see cref="SurveyDronePlaced"/>: the same uniqueness key
        /// with a <c>.crew.</c> segment before the player. A trailing <c>.{playerClientId}</c>
        /// alone cannot separate "I placed it" from "the crew was paid out", because the fan-out
        /// gives every participant an individually suffixed id too. The segment makes publisher
        /// intent readable from the id with no wire change, so a consumer counting personal
        /// placements can reject this shape. Only the crew-wide fallback path composes ids here.
        /// </summary>
        internal static string SurveyDronePlacedCrewWide(string roundId, int targetIndex, ulong playerClientId)
        {
            return $"survey.drone.{roundId}.{Clamp(targetIndex, 0)}.crew.{playerClientId}";
        }

        internal static string ContractResolved(string roundId, string contractName, bool succeeded, ulong playerClientId)
        {
            string stage = succeeded ? "completed" : "failed";
            return $"contract.{stage}.{roundId}.{contractName}.{playerClientId}";
        }

        // ---- kinds added by #406 ----

        /// <summary>One credit per survived wave per surviving participant.</summary>
        internal static string ContainmentBreachWaveSurvived(string roundId, int waveNumber, ulong playerClientId)
        {
            return $"containment.wave.{roundId}.{Clamp(waveNumber, 1)}.{playerClientId}";
        }

        /// <summary>Once per drive per round - the recovery is a one-shot objective.</summary>
        internal static string ShadowRaidHardDriveRecovered(string roundId, ulong driveNetworkId, ulong playerClientId)
        {
            return $"shadowraid.harddrive.{roundId}.{driveNetworkId}.{playerClientId}";
        }

        /// <summary>Repeatable: the malfunction can recur, so the repair index keys the credit.</summary>
        internal static string WasteDisposalRepaired(string roundId, int repairIndex, ulong playerClientId)
        {
            return $"wastedisposal.repaired.{roundId}.{Clamp(repairIndex, 1)}.{playerClientId}";
        }

        /// <summary>Repeatable: captures after the first, keyed by capture index so a consumer can cap.</summary>
        internal static string PestControlCapture(string roundId, int captureIndex, ulong playerClientId)
        {
            return $"pestcontrol.capture.{roundId}.{Clamp(captureIndex, 2)}.{playerClientId}";
        }

        private static int Clamp(int value, int minimum)
        {
            return value < minimum ? minimum : value;
        }
    }
}
