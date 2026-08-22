using System;
using System.IO;
using System.Text;
using Y4NGZInteractions.InteractionAnimationApi;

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
            string root = FindRepositoryRoot();
            TestCanonicalApiCompiles();
            TestCctvManifests(root);
            TestBundyGeneratedManifestShape();
            TestPestLeverManifests(root);
            TestConsumerSourceContracts(root);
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

        private static void TestConsumerSourceContracts(string root)
        {
            string cctv = File.ReadAllText(Path.Combine(
                root,
                "src",
                "LethalCCTV",
                "ShipSystems",
                "Surveillance",
                "CCTVOperatorInteractionsBridge.cs"));
            string bundy = File.ReadAllText(Path.Combine(
                root,
                "src",
                "Y4NGZCompany",
                "Escalations",
                "Bundy",
                "BundyVictimInteractionsBridge.cs"));

            string pest = File.ReadAllText(Path.Combine(
                root,
                "src",
                "Y4NGZCompany",
                "Contracts",
                "PestControl",
                "PestControlLeverInteractionsBridge.cs"));

            AssertCanonicalConsumer(cctv, "CCTV");
            AssertCanonicalConsumer(bundy, "Bundy");
            AssertCanonicalConsumer(pest, "PestLever");
            AssertContains(pest,
                "SetProperty(pack, \"AssetRootPath\", Path.GetDirectoryName(resolvedBundlePath) ?? string.Empty)",
                "PestLever");
            AssertContains(pest, "Path.GetFileName(resolvedBundlePath)", "PestLever");
            AssertContains(pest, "\"\\\"schemaVersion\\\":2,\"", "PestLever");

            // The lever holds inSpecialInteractAnimation for its whole duration. The live-body
            // presenter auto-stops a session the instant that flag is set unless the manifest opts
            // out, so flipping this back to true does not fail loudly — the throw just silently
            // animates nothing. The authored manifest ships it true; the bridge must override it.
            AssertContains(pest, "\"\\\"stopOnVanillaSpecialAnimation\\\":false\"", "PestLever");

            // Both authored layers key their AnyState transitions on Y4NGZ_PestLever_Enter, and a
            // Unity trigger is reset by the first layer that consumes it — so the full-body layer
            // takes it and the first-person arms layer never fires. The presenter only ever fires
            // the manifest trigger; the arms layer has to be crossfaded directly, on the way in
            // AND on the way out, or first person silently plays nothing while the layer sits at
            // weight 1 on a motionless state and pushes the bind pose through the arms.
            string leverAnimation = File.ReadAllText(Path.Combine(
                root,
                "src",
                "Y4NGZCompany",
                "Contracts",
                "PestControl",
                "PestControlLeverPlayerAnimation.cs"));

            AssertContains(leverAnimation, "CrossFadeInFixedTime", "PestLeverAnimation");
            AssertContains(leverAnimation, "PestControlLeverInteractionsBridge.PushState", "PestLeverAnimation");
            AssertContains(leverAnimation, "PestControlLeverInteractionsBridge.PullState", "PestLeverAnimation");
            AssertContains(leverAnimation, "PestControlLeverInteractionsBridge.NeutralState", "PestLeverAnimation");

            // Vanilla hides the first-person arms while empty-handed, and the lever is thrown
            // empty-handed, so without the forced renderer the authored clip plays on an invisible
            // mesh. It must be reasserted (vanilla rewrites it in Update) and given back on exit.
            AssertContains(leverAnimation, "thisPlayerModelArms", "PestLeverAnimation");
            AssertContains(leverAnimation, "RestoreArmsPresentation", "PestLeverAnimation");

            AssertContains(cctv, "SetProperty(pack, \"AssetRootPath\", assetRootPath)", "CCTV");
            AssertContains(bundy,
                "SetProperty(pack, \"AssetRootPath\", Path.GetDirectoryName(resolvedBundlePath) ?? string.Empty)",
                "Bundy");
            AssertContains(bundy, "Path.GetFileName(resolvedBundlePath)", "Bundy");
            AssertContains(bundy, "\"\\\"schemaVersion\\\":2,\"", "Bundy");
            AssertContains(bundy, "controllerAssetName", "Bundy");
            AssertContains(bundy, "\"TryGetActiveInteraction\"", "Bundy");
            AssertContains(bundy, "\"TryStopInteraction\"", "Bundy");
            AssertNotContains(bundy, "TryStopPlayerInteractions", "Bundy");
            AssertNotContains(bundy, "IsPlayerInteractionActive", "Bundy");
        }

        private static void AssertCanonicalConsumer(string source, string consumer)
        {
            AssertNotContains(source, "\"DisplayName\"", consumer);
            AssertNotContains(source, "\"Author\"", consumer);
            AssertNotContains(source, "\"ExpectedDurationSeconds\"", consumer);
            AssertNotContains(source, "\"OwnerModId\"", consumer);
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

        private static string FindRepositoryRoot()
        {
            DirectoryInfo current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current != null)
            {
                if (File.Exists(Path.Combine(
                    current.FullName,
                    "runtime-assets",
                    "y4ngz-cctv-operator.manifest.json")))
                    return current.FullName;
                current = current.Parent;
            }

            throw new InvalidOperationException("Could not locate the repository root.");
        }

        private static void AssertContains(string source, string expected, string consumer)
        {
            Assert(source.IndexOf(expected, StringComparison.Ordinal) >= 0,
                consumer + " is missing canonical contract text: " + expected);
        }

        private static void AssertNotContains(string source, string forbidden, string consumer)
        {
            Assert(source.IndexOf(forbidden, StringComparison.OrdinalIgnoreCase) < 0,
                consumer + " still references removed Interactions API text: " + forbidden);
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
