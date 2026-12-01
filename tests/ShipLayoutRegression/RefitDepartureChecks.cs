using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Y4NGZCompany.ShipSystems.Layout;
using static Checks;

namespace Y4NGZCompany.Tests.ShipLayoutRegression
{
    // #1560 R1 (D43): one start-lever pull refits the ship and departs; a failed refit returns
    // the lever. R1-a reads the built plugin's Harmony attributes; the other rows drive
    // RefitDepartureRules and RefitDepartureHold the way the start-lever seam does for one pull.
    internal static class RefitDepartureChecks
    {
        // HarmonyLib.Priority.First.
        private const int PriorityFirst = 800;
        private const string HarmonyPatchTypeName = "HarmonyPatch";
        private const string HarmonyPriorityTypeName = "HarmonyPriority";
        private const string HarmonyAttributeStem = "Harmony";
        private static readonly string[] PatchKinds = { "Prefix", "Postfix", "Transpiler", "Finalizer", "ILManipulator" };

        private static readonly ShipLayoutType[] Refits =
            { ShipLayoutType.Wider, ShipLayoutType.TwoStory, ShipLayoutType.WiderAndTwoStory };

        internal static void Run(string shipSystemsDll)
        {
            int failed = 0;
            failed += RunRow("[R1-a] VetoNeverEntersStartOfRoundStartGame",
                () => VetoNeverEntersStartOfRoundStartGame(shipSystemsDll));
            failed += RunRow("[R1-b] SuccessResumesDepartureExactlyOnce", SuccessResumesDepartureExactlyOnce);
            failed += RunRow("[R1-c] FailureResetsTheLever", FailureResetsTheLever);
            failed += RunRow("[R1-d] TwoStoryFollowsTheSameSinglePull", TwoStoryFollowsTheSameSinglePull);
            failed += RunRow("[R1-e] RoundResetClearsTheHold", RoundResetClearsTheHold);
            if (failed > 0)
                throw new InvalidOperationException($"Refit departure regression checks failed ({failed} of 5 rows).");

            Console.WriteLine("Refit departure regression checks passed (5 rows).");
        }

        private static int RunRow(string row, Action check)
        {
            try
            {
                check();
                Console.WriteLine("PASS " + row);
                return 0;
            }
            catch (InvalidOperationException ex)
            {
                Console.WriteLine("FAIL " + row + ": " + ex.Message);
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL " + row + ": " + ex.GetType().Name + ": " + ex.Message);
            }

            return 1;
        }

        // Harmony still runs every void prefix and every postfix after a prefix returns false, so a
        // veto inside StartOfRound.StartGame arms other mods' departure hooks (Y4NGZUI's landing
        // cover) for a ship that never leaves. The host veto belongs on StartMatchLever.StartGame
        // and the client-pull veto on StartOfRound.StartGameServerRpc, both ahead of other mods.
        private static void VetoNeverEntersStartOfRoundStartGame(string dllPath)
        {
            Assert(File.Exists(dllPath), "build Y4NGZShipSystems (Debug) first; missing " + dllPath + ".");
            List<PatchSite> patches = ReadHarmonyPatches(dllPath);
            var problems = new List<string>();

            foreach (PatchSite patch in patches.Where(p => p.Targets("StartOfRound", "StartGame")))
            {
                problems.Add(patch.Method + " is a " + patch.Kind + " on StartOfRound.StartGame; ShipSystems must never"
                    + " patch it, a vetoed pull there still runs every other mod's StartGame hooks");
            }

            List<PatchSite> leverPrefixes = patches
                .Where(p => p.Targets("StartMatchLever", "StartGame") && p.Kind == "Prefix").ToList();
            if (leverPrefixes.Count == 0)
            {
                problems.Add("no prefix targets StartMatchLever.StartGame; the host pull needs a bool prefix with"
                    + " HarmonyPriority(800) there");
            }
            else if (!leverPrefixes.Any(p => p.ReturnsBool && p.Priority == PriorityFirst))
            {
                problems.Add("StartMatchLever.StartGame prefix " + Describe(leverPrefixes)
                    + " must return bool and carry HarmonyPriority(800)");
            }

            List<PatchSite> rpcPrefixes = patches
                .Where(p => p.Targets("StartOfRound", "StartGameServerRpc") && p.Kind == "Prefix").ToList();
            if (rpcPrefixes.Count == 0)
            {
                problems.Add("no prefix targets StartOfRound.StartGameServerRpc; the client pull needs the host veto"
                    + " there with HarmonyPriority(800)");
            }

            foreach (PatchSite patch in rpcPrefixes.Where(p => p.Priority != PriorityFirst))
            {
                problems.Add("StartOfRound.StartGameServerRpc prefix " + Describe(new[] { patch })
                    + " needs HarmonyPriority(800)");
            }

            Assert(problems.Count == 0, string.Join("; ", problems) + ".");
        }

        // The host vetoes the pull, the refit succeeds, and the held departure resumes once
        // through the vanilla start without a second pull or a second refit.
        private static void SuccessResumesDepartureExactlyOnce()
        {
            var hold = new RefitDepartureHold();
            hold.Begin(ShipLayoutType.Wider);
            Assert(hold.IsHolding && hold.Layout == ShipLayoutType.Wider,
                "Begin must hold the departure for the Wider refit.");
            Assert(hold.Resolve(transitionRunning: true, stillInOrbit: true) == RefitHoldAction.None && hold.IsHolding,
                "while the refit transition runs nothing may resume and the hold must stay.");

            hold.ReportOutcome(ShipLayoutType.Wider, succeeded: true);
            RefitHoldAction resolved = hold.Resolve(transitionRunning: false, stillInOrbit: true);
            Assert(resolved == RefitHoldAction.ResumeDeparture,
                "a succeeded refit must resume the departure once its transition ends (got " + resolved + ").");
            Assert(!hold.IsHolding, "resolving the hold must clear it.");
            Assert(hold.Resolve(transitionRunning: false, stillInOrbit: true) == RefitHoldAction.None,
                "the departure must resume exactly once; a second resolution must do nothing.");

            bool due = RefitLayoutRules.IsRefitDue(
                applied: ShipLayoutType.Wider, target: ShipLayoutType.Wider, failedTarget: ShipLayoutType.Vanilla);
            LeverStartDecision resumed = RefitDepartureRules.Decide(
                isServer: true, inOrbit: true, vanillaWouldStart: true, refitActive: false, refitDue: due);
            Assert(resumed == LeverStartDecision.Proceed,
                "the resumed vanilla start must pass once the refit is applied (got " + resumed + ").");
            Assert(RefitDepartureRules.AfterResume(departureBegan: true, newHoldStarted: false) == RefitHoldAction.None,
                "a resumed start that began loading the level must not reset the lever.");
        }

        // A failed or unreported refit returns the lever, and the next pull departs untouched.
        private static void FailureResetsTheLever()
        {
            var hold = new RefitDepartureHold();
            hold.Begin(ShipLayoutType.Wider);
            hold.ReportOutcome(ShipLayoutType.Wider, succeeded: false);
            Assert(hold.Resolve(transitionRunning: false, stillInOrbit: true) == RefitHoldAction.ResetLever && !hold.IsHolding,
                "a failed refit must return the lever and clear the hold.");

            hold.Begin(ShipLayoutType.Wider);
            RefitHoldAction lost = hold.Resolve(transitionRunning: false, stillInOrbit: true);
            Assert(lost == RefitHoldAction.ResetLeverAfterLostRefit,
                "a refit that never reported an outcome (exception, abandoned transition) must return the lever and be marked failed (got " + lost + ").");

            hold.Begin(ShipLayoutType.Wider);
            hold.ReportOutcome(ShipLayoutType.TwoStory, succeeded: true);
            RefitHoldAction foreign = hold.Resolve(transitionRunning: false, stillInOrbit: true);
            Assert(foreign == RefitHoldAction.ResetLeverAfterLostRefit,
                "a success reported for another layout must be ignored; the Wider hold must return the lever as a lost refit"
                + " (got " + foreign + ").");

            Assert(RefitDepartureRules.AfterResume(departureBegan: false, newHoldStarted: false) == RefitHoldAction.ResetLever,
                "a resumed start that vanilla refused must return the lever.");
            Assert(RefitDepartureRules.AfterResume(departureBegan: false, newHoldStarted: true) == RefitHoldAction.None,
                "a resumed start that began a new refit hold must leave the lever to that hold.");

            hold.Begin(ShipLayoutType.Wider);
            hold.ReportOutcome(ShipLayoutType.Wider, succeeded: true);
            Assert(hold.Resolve(transitionRunning: false, stillInOrbit: false) == RefitHoldAction.None && !hold.IsHolding,
                "a hold resolved after the ship left orbit must do nothing and clear itself.");

            bool retried = RefitLayoutRules.IsRefitDue(
                applied: ShipLayoutType.Vanilla, target: ShipLayoutType.Wider, failedTarget: ShipLayoutType.Wider);
            Assert(RefitDepartureRules.Decide(
                       isServer: true, inOrbit: true, vanillaWouldStart: true, refitActive: false, refitDue: retried)
                   == LeverStartDecision.Proceed,
                "after a failed refit the next pull must depart without retrying it.");
        }

        // Every structural refit uses the same single pull: veto in orbit, resume on success.
        private static void TwoStoryFollowsTheSameSinglePull()
        {
            foreach (ShipLayoutType target in Refits)
            {
                bool due = RefitLayoutRules.IsRefitDue(
                    applied: ShipLayoutType.Vanilla, target: target, failedTarget: ShipLayoutType.Vanilla);
                Assert(due, target + " over a vanilla ship must be due.");
                LeverStartDecision pulled = RefitDepartureRules.Decide(
                    isServer: true, inOrbit: true, vanillaWouldStart: true, refitActive: false, refitDue: due);
                Assert(pulled == LeverStartDecision.BeginRefit,
                    "a host pull with the " + target + " refit due must begin the refit (got " + pulled + ").");
                Assert(RefitDepartureRules.Decide(
                           isServer: true, inOrbit: false, vanillaWouldStart: true, refitActive: false, refitDue: due)
                       == LeverStartDecision.Proceed,
                    "a landed ship must never hold the lever for the " + target + " refit.");

                var hold = new RefitDepartureHold();
                hold.Begin(target);
                Assert(hold.Resolve(transitionRunning: true, stillInOrbit: true) == RefitHoldAction.None,
                    "the " + target + " hold must wait for its transition.");
                hold.ReportOutcome(target, succeeded: true);
                RefitHoldAction resolved = hold.Resolve(transitionRunning: false, stillInOrbit: true);
                Assert(resolved == RefitHoldAction.ResumeDeparture,
                    "a succeeded " + target + " refit must resume the departure (got " + resolved + ").");
                Assert(hold.Resolve(transitionRunning: false, stillInOrbit: true) == RefitHoldAction.None,
                    "the " + target + " departure must resume exactly once.");
            }
        }

        // Disconnect and StartOfRound.Awake clear the hold; the gates around it follow vanilla
        // and the host's authority.
        private static void RoundResetClearsTheHold()
        {
            var hold = new RefitDepartureHold();
            hold.Begin(ShipLayoutType.Wider);
            hold.Clear();
            Assert(!hold.IsHolding, "Clear must drop the hold.");
            Assert(hold.Resolve(transitionRunning: false, stillInOrbit: true) == RefitHoldAction.None,
                "a cleared hold must neither resume the departure nor reset the lever.");

            hold.Begin(ShipLayoutType.Wider);
            hold.ReportOutcome(ShipLayoutType.Wider, succeeded: true);
            hold.Clear();
            hold.Begin(ShipLayoutType.Wider);
            Assert(hold.Resolve(transitionRunning: false, stillInOrbit: true) == RefitHoldAction.ResetLeverAfterLostRefit,
                "a new hold must not inherit the success of a cleared one.");

            Assert(RefitDepartureRules.Decide(
                       isServer: true, inOrbit: true, vanillaWouldStart: true, refitActive: true, refitDue: false)
                   == LeverStartDecision.HoldActive,
                "a pull while a refit transition runs must be held even when no refit is due.");
            Assert(RefitDepartureRules.Decide(
                       isServer: false, inOrbit: true, vanillaWouldStart: true, refitActive: true, refitDue: true)
                   == LeverStartDecision.Proceed,
                "a client must never decide; its pull always proceeds to the host.");
            Assert(RefitDepartureRules.Decide(
                       isServer: true, inOrbit: true, vanillaWouldStart: false, refitActive: false, refitDue: true)
                   == LeverStartDecision.Proceed,
                "a pull vanilla would refuse must be left to vanilla, not start a refit.");

            const int gates = 7;
            Assert(HostLeverWouldStart(failing: -1),
                "the host lever must start when every vanilla gate passes.");
            for (int gate = 0; gate < gates; gate++)
            {
                Assert(!HostLeverWouldStart(failing: gate),
                    "the host lever must not start when vanilla gate " + gate + " fails.");
            }

            Assert(RefitDepartureRules.ServerRpcWouldStart(allPlayersLoaded: true, travellingToNewLevel: false),
                "StartGameServerRpc must start when every player loaded and the ship is not travelling.");
            Assert(!RefitDepartureRules.ServerRpcWouldStart(allPlayersLoaded: false, travellingToNewLevel: false),
                "StartGameServerRpc must not start before every player loaded.");
            Assert(!RefitDepartureRules.ServerRpcWouldStart(allPlayersLoaded: true, travellingToNewLevel: true),
                "StartGameServerRpc must not start while the ship travels to a new level.");
        }

        // Gate order: travellingToNewLevel, inShipPhase, beganLoadingNewLevel, extraScenesLoaded,
        // dungeonGenerating, enoughPlayers, allPlayersLoaded; -1 passes them all.
        private static bool HostLeverWouldStart(int failing)
        {
            return RefitDepartureRules.HostLeverWouldStart(
                travellingToNewLevel: failing == 0,
                inShipPhase: failing != 1,
                beganLoadingNewLevel: failing == 2,
                extraScenesLoaded: failing == 3,
                dungeonGenerating: failing == 4,
                enoughPlayers: failing != 5,
                allPlayersLoaded: failing != 6);
        }

        private static List<PatchSite> ReadHarmonyPatches(string dllPath)
        {
            using var stream = File.OpenRead(dllPath);
            using var pe = new PEReader(stream);
            MetadataReader reader = pe.GetMetadataReader();
            Assert(reader.GetString(reader.GetAssemblyDefinition().Name) == "Y4NGZShipSystems",
                "the patch census must inspect the Ship Systems assembly, not " + dllPath + ".");

            var provider = new Program.AttributeTypeProvider();
            var sites = new List<PatchSite>();
            foreach (TypeDefinitionHandle typeHandle in reader.TypeDefinitions)
            {
                TypeDefinition type = reader.GetTypeDefinition(typeHandle);
                var classTarget = new PatchTarget();
                int? classPriority = null;
                foreach (CustomAttributeHandle handle in type.GetCustomAttributes())
                {
                    CustomAttribute attribute = reader.GetCustomAttribute(handle);
                    string name = Program.AttributeTypeName(reader, attribute);
                    if (name == HarmonyPatchTypeName)
                        classTarget = DecodePatch(attribute, provider).Over(classTarget);
                    else if (name == HarmonyPriorityTypeName)
                        classPriority = DecodePriority(attribute, provider);
                }

                foreach (MethodDefinitionHandle methodHandle in type.GetMethods())
                {
                    MethodDefinition method = reader.GetMethodDefinition(methodHandle);
                    string methodName = reader.GetString(method.Name);
                    string kind = PatchKinds.FirstOrDefault(k => k == methodName);
                    int? priority = classPriority;
                    var methodTargets = new List<PatchTarget>();
                    foreach (CustomAttributeHandle handle in method.GetCustomAttributes())
                    {
                        CustomAttribute attribute = reader.GetCustomAttribute(handle);
                        string name = Program.AttributeTypeName(reader, attribute);
                        if (name == HarmonyPatchTypeName)
                            methodTargets.Add(DecodePatch(attribute, provider));
                        else if (name == HarmonyPriorityTypeName)
                            priority = DecodePriority(attribute, provider);
                        else if (name.StartsWith(HarmonyAttributeStem, StringComparison.Ordinal)
                                 && PatchKinds.Contains(name.Substring(HarmonyAttributeStem.Length)))
                            kind = name.Substring(HarmonyAttributeStem.Length);
                    }

                    if (kind == null && methodTargets.Count == 0)
                        continue;

                    // Several method attributes that each name a declaring type patch one method
                    // each; otherwise the attributes merge over the class defaults into one target.
                    IEnumerable<PatchTarget> targets = methodTargets.Count == 0
                        ? new[] { classTarget }
                        : methodTargets.All(t => t.Type != null)
                            ? methodTargets.Select(t => t.Over(classTarget))
                            : new[] { methodTargets.Aggregate(classTarget, (merged, t) => t.Over(merged)) };
                    string display = TypeDisplayName(reader, type) + "." + methodName;
                    bool returnsBool = ReturnsBool(reader, method);
                    foreach (PatchTarget target in targets.Where(t => t.Type != null && t.Method != null))
                        sites.Add(new PatchSite(display, kind ?? "patch", returnsBool, priority, target));
                }
            }

            return sites;
        }

        // HarmonyPatch constructors combine a declaring Type, a method name (or a type name and a
        // method name as strings), a MethodType and argument-type arrays; only the first three
        // name the target.
        private static PatchTarget DecodePatch(CustomAttribute attribute, Program.AttributeTypeProvider provider)
        {
            CustomAttributeValue<string> value = attribute.DecodeValue(provider);
            var target = new PatchTarget();
            var strings = new List<string>();
            foreach (CustomAttributeTypedArgument<string> argument in value.FixedArguments)
            {
                if (argument.Type == "System.Type" && argument.Value is string typeName)
                    target.Type = SerializedTypeName(typeName);
                else if (argument.Type == "String" && argument.Value is string text)
                    strings.Add(text);
                else if (argument.Type == "HarmonyLib.MethodType" && argument.Value is int methodType)
                    target.MethodType = methodType;
            }

            if (strings.Count == 2)
            {
                target.Type ??= SerializedTypeName(strings[0]);
                target.Method = strings[1];
            }
            else if (strings.Count == 1)
            {
                target.Method = strings[0];
            }

            return target;
        }

        private static int? DecodePriority(CustomAttribute attribute, Program.AttributeTypeProvider provider)
        {
            CustomAttributeValue<string> value = attribute.DecodeValue(provider);
            return value.FixedArguments.Length == 1 && value.FixedArguments[0].Value is int priority
                ? priority
                : (int?)null;
        }

        // "StartOfRound, Assembly-CSharp, Version=..." names StartOfRound.
        private static string SerializedTypeName(string serialized)
        {
            int comma = serialized.IndexOf(',');
            return (comma < 0 ? serialized : serialized.Substring(0, comma)).Trim();
        }

        private static bool ReturnsBool(MetadataReader reader, MethodDefinition method)
        {
            BlobReader signature = reader.GetBlobReader(method.Signature);
            SignatureHeader header = signature.ReadSignatureHeader();
            if (header.IsGeneric)
                signature.ReadCompressedInteger();
            signature.ReadCompressedInteger();
            return signature.ReadSignatureTypeCode() == SignatureTypeCode.Boolean;
        }

        private static string TypeDisplayName(MetadataReader reader, TypeDefinition type)
        {
            string name = reader.GetString(type.Name);
            TypeDefinitionHandle outer = type.GetDeclaringType();
            return outer.IsNil ? name : TypeDisplayName(reader, reader.GetTypeDefinition(outer)) + "+" + name;
        }

        private static string Describe(IEnumerable<PatchSite> patches)
        {
            return string.Join(", ", patches.Select(p => p.Method + " (returns " + (p.ReturnsBool ? "bool" : "non-bool")
                + ", " + (p.Priority.HasValue ? "HarmonyPriority(" + p.Priority.Value + ")" : "no HarmonyPriority") + ")"));
        }

        private struct PatchTarget
        {
            public string Type;
            public string Method;
            public int? MethodType;

            public PatchTarget Over(PatchTarget defaults)
            {
                return new PatchTarget
                {
                    Type = Type ?? defaults.Type,
                    Method = Method ?? defaults.Method,
                    MethodType = MethodType ?? defaults.MethodType,
                };
            }
        }

        private sealed class PatchSite
        {
            private readonly PatchTarget _target;

            public PatchSite(string method, string kind, bool returnsBool, int? priority, PatchTarget target)
            {
                Method = method;
                Kind = kind;
                ReturnsBool = returnsBool;
                Priority = priority;
                _target = target;
            }

            public string Method { get; }
            public string Kind { get; }
            public bool ReturnsBool { get; }
            public int? Priority { get; }

            // Exact names only: StartGameServerRpc is not StartGame, and a getter or constructor
            // patch never targets the named method itself.
            public bool Targets(string type, string method)
            {
                return _target.Type == type && _target.Method == method && (_target.MethodType ?? 0) == 0;
            }
        }
    }
}
