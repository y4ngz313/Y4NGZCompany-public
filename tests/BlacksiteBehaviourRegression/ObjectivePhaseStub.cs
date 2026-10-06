// #874 S6.4b: the smallest production surface BlacksiteSquadFocusPolicy uses, so the focus rule
// can be pinned headlessly. Same pattern as tests/BlacksiteTierTwoThreeRegression/UnityEngineStubs.cs.
// BlacksiteObjectivePhase itself lives in BlacksiteObjectiveManifest.cs, which pulls in
// Unity.Netcode and UnityEngine and cannot be compiled here. The values below are copied verbatim
// from that file; BlacksiteDutyChecks.Run pins them against the REAL enum in the native fixture
// (every declared phase is checked against BlacksiteSquadFocusPolicy.Attainable and .Rank), so a
// renamed, reordered or added phase fails there rather than drifting silently.
namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal enum BlacksiteObjectivePhase : byte { Available, Reserved, Carried, Loaded, Extracted, Unavailable, Staged }
}
