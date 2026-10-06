// #964 S14 U2: copied VERBATIM from tests/BlacksiteBehaviourRegression/ObjectivePhaseStub.cs, for
// the same reason and under the same guard. BlacksiteObjectivePhase itself lives in
// BlacksiteObjectiveManifest.cs, which pulls in Unity.Netcode and UnityEngine and cannot be
// compiled here, so the witness record-lifecycle walk below needs a local copy of the vocabulary.
// BlacksiteDutyChecks.Run pins these values against the REAL enum in the native fixture (every
// declared phase is checked against BlacksiteSquadFocusPolicy.Attainable and .Rank), so a renamed,
// reordered or added phase fails there rather than drifting silently here.
namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal enum BlacksiteObjectivePhase : byte { Available, Reserved, Carried, Loaded, Extracted, Unavailable, Staged }
}
