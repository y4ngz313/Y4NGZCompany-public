// #964 S14 U2: the objective KIND vocabulary, copied verbatim from BlacksiteObjectiveManifest.cs
// with Witness appended, and for exactly the same reason as ObjectivePhaseStub beside it: the real
// enum is byte-backed wire format declared next to a NetworkSerializable struct, so it drags in
// Unity.Netcode and UnityEngine and cannot be compiled headlessly.
//
// This stub is NOT the authority on the vocabulary. BlacksiteDutyChecks.Run in the native fixture
// reads the real enum by name AND by wire value and asserts this exact list in this exact order,
// so a renamed, reordered, removed or renumbered member fails there. That pin is what fails on the
// unchanged tree, which is this unit's failing reproduction; the walk below only needs a name to
// talk about while it drives the Unity-free record rules.
namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal enum BlacksiteObjectiveKind : byte { ShadowDrive, Survey, Apparatus, Payload, Loot, Salvage, Witness }
}
