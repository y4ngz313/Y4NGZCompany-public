using System;
using System.IO;
using System.Text;
using Y4NGZCore.Interop;
using Y4NGZInteractions.InteractionAnimationApi;
using static Checks;

namespace Y4NGZCompany.Tests.InteractionsConsumerRegression
{
    internal static class Program
    {
        private const string WorldInteractionId = "y4ngz.cctv.operator";
        private const string ViewmodelInteractionId = "y4ngz.cctv.operator.viewmodel";

        private const string PestAuthoredInteractionId = "y4ngz.pestcontrol.lever";
        private const string PestPushInteractionId = "y4ngz.pestcontrol.lever.push";
        private const string PestPullInteractionId = "y4ngz.pestcontrol.lever.pull";

        private static int Main()
        {
            string root = RepoRoot.Find();
            TestCanonicalApiCompiles();
            TestCctvManifests(root);
            TestCctvManifestsThroughCoreBridge(root);
            TestBundyGeneratedManifestShape();
            TestPestLeverManifests(root);
            Console.WriteLine("Interactions consumer regression tests passed.");
            return 0;
        }

        private static void TestCanonicalApiCompiles()
        {
            var request = new InteractionAnimationRequest
            {
                PackId = "contract.probe",
                InteractionId = "probe",
                ConflictPolicy = InteractionAnimationConflictPolicy.RejectIfBusy
            };
            Assert(request.PackId == "contract.probe", "Canonical request construction failed.");

            InteractionAnimationHandle handle = InteractionAnimationHandle.Empty;
            Assert(!LCInteractionAnimationAPI.TryStopInteraction(
                handle,
                InteractionAnimationStopReason.Requested),
                "An empty contract-probe handle unexpectedly stopped an interaction.");
        }

        private static void TestCctvManifests(string root)
        {
            string assetRoot = Path.Combine(root, "runtime-assets");
            string worldJson = File.ReadAllText(Path.Combine(
                assetRoot,
                "y4ngz-cctv-operator.manifest.json"));
            string viewmodelJson = File.ReadAllText(Path.Combine(
                assetRoot,
                "y4ngz-cctv-operator-viewmodel.manifest.json"));

            AssertValid(
                LCInteractionAnimationAPI.ValidateInteractionManifest(
                    worldJson,
                    WorldInteractionId,
                    InteractionAnimationPresentationKind.BodyWorld),
                "CCTV body manifest");
            AssertValid(
                LCInteractionAnimationAPI.ValidateInteractionManifest(
                    viewmodelJson,
                    ViewmodelInteractionId,
                    InteractionAnimationPresentationKind.DedicatedLocalViewmodel),
                "CCTV viewmodel manifest");

            var pack = new InteractionAnimationPackDefinition
            {
                PackId = "y4ngz.cctv.operator_pack",
                Version = "1.0.0",
                AssetRootPath = assetRoot,
                Interactions = new[]
                {
                    new InteractionAnimationDefinition
                    {
                        InteractionId = WorldInteractionId,
                        PresentationKind = InteractionAnimationPresentationKind.BodyWorld,
                        ManifestJson = worldJson
                    },
                    new InteractionAnimationDefinition
                    {
                        InteractionId = ViewmodelInteractionId,
                        PresentationKind = InteractionAnimationPresentationKind.DedicatedLocalViewmodel,
                        ManifestJson = viewmodelJson
                    }
                }
            };
            AssertValid(LCInteractionAnimationAPI.ValidateInteractionPack(pack), "CCTV pack");
        }

        /// <summary>
        /// The CCTV pack gate reads both shipped manifests through Core's InteractionsBridge, which
        /// runs Interactions' own parser by reflection, and compares these exact values.
        /// </summary>
        private static void TestCctvManifestsThroughCoreBridge(string root)
        {
            // The bridge finds Interactions among the loaded assemblies, as in game; naming the
            // manifest type here makes sure its assembly is loaded.
            _ = typeof(Y4NGZInteractions.InteractionAnimationApi.Authoring.InteractionAnimationManifest);

            string assetRoot = Path.Combine(root, "runtime-assets");
            string worldJson = File.ReadAllText(Path.Combine(
                assetRoot,
                "y4ngz-cctv-operator.manifest.json"));
            string viewmodelJson = File.ReadAllText(Path.Combine(
                assetRoot,
                "y4ngz-cctv-operator-viewmodel.manifest.json"));

            Assert(
                InteractionsBridge.TryReadManifest(worldJson, out InteractionsBridge.ManifestFields world, out string worldReason),
                "Core bridge rejected the CCTV body manifest: " + worldReason);
            Assert(world.InteractionId == WorldInteractionId, "CCTV body manifest interactionId: " + world.InteractionId);
            Assert(world.BundleInternalName == "y4ngzcctvplayeranimations", "CCTV body manifest bundleInternalName: " + world.BundleInternalName);
            Assert(world.Body != null && world.Body.Enabled, "CCTV body manifest body.enabled is not true.");
            Assert(world.Body.BundleFileName == "y4ngz-cctv-playeranimations.lethalbundle", "CCTV body manifest body.bundleFileName: " + world.Body.BundleFileName);
            Assert(world.Body.ControllerAssetName == "Y4NGZ_CCTV_PlayerMetarig", "CCTV body manifest body.controllerAssetName: " + world.Body.ControllerAssetName);

            Assert(
                InteractionsBridge.TryReadManifest(viewmodelJson, out InteractionsBridge.ManifestFields viewmodel, out string viewmodelReason),
                "Core bridge rejected the CCTV viewmodel manifest: " + viewmodelReason);
            Assert(viewmodel.InteractionId == ViewmodelInteractionId, "CCTV viewmodel manifest interactionId: " + viewmodel.InteractionId);
            Assert(viewmodel.BundleInternalName == "y4ngzcctvviewmodel", "CCTV viewmodel manifest bundleInternalName: " + viewmodel.BundleInternalName);
            Assert(viewmodel.LocalViewmodel != null, "CCTV viewmodel manifest has no localViewmodel section.");
            Assert(viewmodel.LocalViewmodel.BundleFileName == "y4ngz-cctv-viewmodel.animationbundle", "CCTV viewmodel manifest localViewmodel.bundleFileName: " + viewmodel.LocalViewmodel.BundleFileName);
            Assert(viewmodel.LocalViewmodel.PrefabAssetName == "Y4NGZ_CCTV_LocalViewmodel", "CCTV viewmodel manifest localViewmodel.prefabAssetName: " + viewmodel.LocalViewmodel.PrefabAssetName);
            Assert(viewmodel.LocalViewmodel.ControllerAssetName == "Y4NGZ_CCTV_LocalViewmodel", "CCTV viewmodel manifest localViewmodel.controllerAssetName: " + viewmodel.LocalViewmodel.ControllerAssetName);
        }

        private static void TestBundyGeneratedManifestShape()
        {
            const string manifest =
                "{\"schemaVersion\":2," +
                "\"interactionId\":\"victim_neckslash\"," +
                "\"durationSeconds\":4," +
                "\"bundleInternalName\":\"y4ngz-bundy-victim-finishers\"," +
                "\"body\":{" +
                    "\"enabled\":true," +
                    "\"bundleFileName\":\"y4ngz-bundy-victim-finishers.animationbundle\"," +
                    "\"controllerAssetName\":\"Y4NGZ_BundyVictim_PlayerMetarig\"," +
                    "\"activeBool\":\"BundyVictimFinisherActive\"," +
                    "\"enterTrigger\":\"BundyVictim_NeckSlash\"," +
                    "\"exitTrigger\":\"BundyVictim_Exit\"," +
                    "\"fullBodyLayer\":\"BundyVictimFullBody\"," +
                    "\"firstPersonArmsLayer\":\"\"," +
                    "\"startLayerWeight\":1," +
                    "\"layerWeightRampSeconds\":0," +
                    "\"fullBodyLayerWeight\":1," +
                    "\"rebuildRigBuilders\":true," +
                    "\"preserveGameplayCamera\":true," +
                    "\"stopOnVanillaSpecialAnimation\":false," +
                    "\"clipPack\":{" +
                        "\"enabled\":true," +
                        "\"bundleFileName\":\"y4ngz-bundy-victim-finishers.animationbundle\"," +
                        "\"bundleInternalName\":\"y4ngz-bundy-victim-finishers\"," +
                        "\"overrides\":[{" +
                            "\"slot\":\"BundyVictim_NeckSlash_Slot\"," +
                            "\"clip\":\"BundyVictim_NeckSlash\"" +
                        "}]" +
                    "}" +
                "}" +
                "}";

            AssertValid(
                LCInteractionAnimationAPI.ValidateInteractionManifest(
                    manifest,
                    "victim_neckslash",
                    InteractionAnimationPresentationKind.BodyWorld),
                "Bundy generated body manifest");
        }

        /// <summary>
        /// The pest lever registers TWO interactions from ONE authored manifest. The controller
        /// picks its clip from an Any-State transition gated on a bool, and the presenter fires the
        /// enter trigger and evaluates the animator inside the start call — so the direction has to
        /// be decided by the registration, not by a parameter set afterwards. Push declares the bool
        /// as its activeBool; pull declares none and rides the parameter default.
        /// </summary>
        private static void TestPestLeverManifests(string root)
        {
            string assetRoot = Path.Combine(root, "runtime-assets");
            string authoredJson = File.ReadAllText(Path.Combine(
                assetRoot,
                "y4ngz-pestlever.manifest.json"));

            AssertValid(
                LCInteractionAnimationAPI.ValidateInteractionManifest(
                    authoredJson,
                    PestAuthoredInteractionId,
                    InteractionAnimationPresentationKind.BodyWorld),
                "Pest lever authored manifest");

            string pushJson = BuildPestLeverManifest(PestPushInteractionId, pushingDown: true);
            string pullJson = BuildPestLeverManifest(PestPullInteractionId, pushingDown: false);

            AssertValid(
                LCInteractionAnimationAPI.ValidateInteractionManifest(
                    pushJson,
                    PestPushInteractionId,
                    InteractionAnimationPresentationKind.BodyWorld),
                "Pest lever generated push manifest");
            AssertValid(
                LCInteractionAnimationAPI.ValidateInteractionManifest(
                    pullJson,
                    PestPullInteractionId,
                    InteractionAnimationPresentationKind.BodyWorld),
                "Pest lever generated pull manifest");

            var pack = new InteractionAnimationPackDefinition
            {
                PackId = "y4ngz.pestcontrol",
                Version = "1.0.5",
                AssetRootPath = assetRoot,
                Interactions = new[]
                {
                    new InteractionAnimationDefinition
                    {
                        InteractionId = PestPushInteractionId,
                        PresentationKind = InteractionAnimationPresentationKind.BodyWorld,
                        ManifestJson = pushJson
                    },
                    new InteractionAnimationDefinition
                    {
                        InteractionId = PestPullInteractionId,
                        PresentationKind = InteractionAnimationPresentationKind.BodyWorld,
                        ManifestJson = pullJson
                    }
                }
            };
            AssertValid(LCInteractionAnimationAPI.ValidateInteractionPack(pack), "Pest lever pack");
        }

        /// <summary>Mirrors PestControlLeverInteractionsBridge.BuildManifestJson.</summary>
        private static string BuildPestLeverManifest(string interactionId, bool pushingDown)
        {
            return "{" +
                "\"schemaVersion\":2," +
                "\"interactionId\":\"" + interactionId + "\"," +
                "\"durationSeconds\":0.5," +
                "\"bundleInternalName\":\"y4ngzpestleveranimations\"," +
                "\"body\":{" +
                    "\"enabled\":true," +
                    "\"bundleFileName\":\"y4ngz-pestlever.animationbundle\"," +
                    "\"controllerAssetName\":\"Y4NGZ_PestLever_PlayerMetarig\"," +
                    "\"activeBool\":\"" + (pushingDown ? "Y4NGZ_PestLever_Pushing" : string.Empty) + "\"," +
                    "\"enterTrigger\":\"Y4NGZ_PestLever_Enter\"," +
                    "\"exitTrigger\":\"Y4NGZ_PestLever_Exit\"," +
                    "\"fullBodyLayer\":\"PestLeverFullBody\"," +
                    "\"firstPersonArmsLayer\":\"PestLeverFirstPersonArms\"," +
                    "\"startLayerWeight\":1," +
                    "\"exitSeconds\":0.1," +
                    "\"rebuildRigBuilders\":true," +
                    "\"preserveGameplayCamera\":true," +
                    "\"stopOnVanillaSpecialAnimation\":false" +
                "}" +
            "}";
        }

        private static void AssertValid(
            InteractionAnimationValidationReport report,
            string context)
        {
            if (report != null && report.IsValid)
                return;

            var details = new StringBuilder();
            if (report != null)
            {
                for (int i = 0; i < report.Issues.Count; i++)
                {
                    InteractionAnimationValidationIssue issue = report.Issues[i];
                    if (i > 0)
                        details.Append("; ");
                    details.Append(issue.Code);
                    details.Append(" at ");
                    details.Append(issue.JsonPath);
                    details.Append(": ");
                    details.Append(issue.Message);
                }
            }

            throw new InvalidOperationException(
                context + " failed Interactions 1.0 validation: " + details);
        }
    }
}
