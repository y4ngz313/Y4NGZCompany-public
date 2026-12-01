using System;
using System.Collections.Generic;
using System.IO;
using Mono.Cecil;
using Mono.Cecil.Cil;
using static Checks;

namespace PayloadPushArmChecks
{
    /// <summary>
    /// Headless IL checks on a built Y4NGZCompany.dll for the Payload push presentation. The DLL
    /// path is the first argument; nothing is resolved or loaded beyond reading its metadata.
    /// </summary>
    internal static class Program
    {
        private const string PayloadNamespace = "Y4NGZCompany.Contracts.Payload";
        private const string PlayerType = "GameNetcodeStuff.PlayerControllerB";
        private const string ArmsType = "PayloadPushViewArms";
        private const string RigType = "PayloadPushBodyRig";
        private const string CartType = "PayloadCartController";

        private static int _passed;
        private static int _failed;
        private static string _dllPath;

        private static int Main(string[] args)
        {
            if (args.Length < 1 || !File.Exists(args[0]))
            {
                Console.Error.WriteLine("Usage: PayloadPushArmChecks <path to built Y4NGZCompany.dll>");
                return 2;
            }

            _dllPath = args[0];
            Run("PushArmsOneIkOwner", PushArmsOneIkOwner);
            Run("PushVisorGluedAfterHandleCorrection", PushVisorGluedAfterHandleCorrection);

            if (_failed == 0)
            {
                Console.WriteLine($"Payload push arm checks passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"Payload push arm checks failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        // #1305 E5, Lawson D14: the first-person arms get the body's IK, rotation-only, hands on the
        // grips. PayloadPushViewArms is the one owner of the first-person arm skeleton: it captures once
        // the grab has settled, solves after the body has posed and restores what it captured on every
        // push end. No arm bone ever gets a position or scale write (pass 7's per-bone writes stretched
        // the open sleeves, #1293); the rig's only position writes are its reach-closure root (pelvis /
        // localArmsTransform) and the release of that write.
        private static void PushArmsOneIkOwner()
        {
            using ModuleDefinition module = ModuleDefinition.ReadModule(_dllPath);
            TypeDefinition arms = module.GetType(PayloadNamespace + "." + ArmsType);
            Assert(arms != null && module.GetType(PayloadNamespace + "." + RigType) != null,
                $"Guard: {PayloadNamespace}.{ArmsType} or {RigType} is not in {_dllPath}; the position-write scan would pass vacuously.");

            var forbiddenTransformCalls = new HashSet<string>(StringComparer.Ordinal)
            {
                "set_position", "set_localPosition", "set_localScale", "SetPositionAndRotation", "SetLocalPositionAndRotation", "Translate"
            };
            var armOwners = new SortedSet<string>(StringComparer.Ordinal);
            var positionWrites = new SortedSet<string>(StringComparer.Ordinal);
            var unreleased = new SortedSet<string>(StringComparer.Ordinal);
            int endPaths = 0;
            MethodDefinition begin = null, applyLate = null;
            foreach (TypeDefinition type in module.GetTypes())
            {
                TypeDefinition top = type;
                while (top.DeclaringType != null)
                    top = top.DeclaringType;
                if (!top.Namespace.StartsWith(PayloadNamespace, StringComparison.Ordinal))
                    continue;

                string nested = type == top ? string.Empty : $" ({NestedPath(type, top)})";
                foreach (MethodDefinition method in type.Methods)
                {
                    if (!method.HasBody)
                        continue;
                    if (type.Name == CartType)
                    {
                        if (method.Name == "BeginLocalPush") begin = method;
                        if (method.Name == "ApplyLocalPushLate") applyLate = method;
                    }
                    bool reachRootWriter = top.Name == RigType && type == top && (method.Name == "FitBodyToHandles" || method.Name == "ReleaseReachShift");
                    bool endsPush = false;
                    foreach (Instruction instruction in method.Body.Instructions)
                    {
                        if (top.Name == CartType && instruction.OpCode == OpCodes.Ldc_I4_0 && instruction.Next?.OpCode == OpCodes.Stfld
                            && ((FieldReference)instruction.Next.Operand).Name == "_localPushActive")
                            endsPush = true;
                        if ((top.Name == ArmsType || (top.Name == RigType && !reachRootWriter)) && instruction.Operand is MethodReference call
                            && call.DeclaringType.FullName == "UnityEngine.Transform" && forbiddenTransformCalls.Contains(call.Name))
                            positionWrites.Add($"{top.Name}::{method.Name}{nested} -> Transform::{call.Name}");
                        if (!(instruction.Operand is FieldReference field) || field.DeclaringType.FullName != PlayerType)
                            continue;
                        bool skeletonOwner = top.Name == ArmsType || top.Name == RigType;
                        if ((field.Name == "thisPlayerModelArms" && !skeletonOwner && top.Name != "PayloadThirdPersonView")
                            || ((field.Name == "localArmsTransform" || field.Name == "playerModelArmsMetarig") && !skeletonOwner))
                            armOwners.Add($"{top.Name}::{method.Name}{nested} -> {field.Name}");
                    }
                    if (!endsPush)
                        continue;
                    endPaths++;
                    if (CallIndex(method, ArmsType, "Release") < 0)
                        unreleased.Add($"{top.Name}::{method.Name}{nested}");
                }
            }

            Assert(applyLate != null && CallIndex(applyLate, CartType, "ApplyPushPoseLate") >= 0
                && CallIndex(applyLate, ArmsType, "LateApply") > CallIndex(applyLate, CartType, "ApplyPushPoseLate"),
                "Arms posed every frame after the body: PayloadCartController::ApplyLocalPushLate must call PayloadPushViewArms::LateApply after PayloadCartController::ApplyPushPoseLate.");
            int take = CallIndex(applyLate, ArmsType, "Take");
            Assert(begin != null && CallIndex(begin, ArmsType, "Take") < 0 && take >= 0 && take < CallIndex(applyLate, ArmsType, "LateApply"),
                "Arms captured after the grab settles: PayloadCartController::ApplyLocalPushLate must call PayloadPushViewArms::Take before PayloadPushViewArms::LateApply, and BeginLocalPush must not call Take.");
            Assert(endPaths > 0, "Guard: no PayloadCartController method stores false to _localPushActive; the release check would pass vacuously.");
            Assert(unreleased.Count == 0, "Every push end restores the arms: these methods end the push without PayloadPushViewArms::Release: " + string.Join("; ", unreleased));
            Assert(RestoresSavedRotation(FindMethod(arms, "Release")),
                "Every push end restores the arms: PayloadPushViewArms::Release never writes a captured Quaternion field back to Transform.localRotation.");
            Assert(positionWrites.Count == 0,
                "No arm bone position/scale write: PayloadPushViewArms writes none, and PayloadPushBodyRig only in its reach closure (FitBodyToHandles) and its release (ReleaseReachShift): " + string.Join("; ", positionWrites));
            Assert(armOwners.Count == 0,
                "One owner of the arm skeleton: only PayloadPushViewArms and PayloadPushBodyRig (and PayloadThirdPersonView for the thisPlayerModelArms renderer) may touch the first-person arms in Payload: " + string.Join("; ", armOwners));
        }

        // #1305 H6: vanilla PlayerControllerB.LateUpdate (order 0, no DefaultExecutionOrder) glues
        // localVisor.position to localVisorTargetPoint.position (decompile
        // GameNetcodeStuff/PlayerControllerB.cs:7574-7620). The camera is a child of the player, so a handle
        // correction (CharacterController.Move on the pusher) after that glue renders the camera at the
        // corrected pose and leaves the visor behind unless the cart glues it again after its move.
        // Simulates one frame from the cart callbacks' ordered effects (Move, Glue). IL order approximates
        // execution order: branches and early returns are not modelled. The mm figure is a model number:
        // step = min(offset 0.5 m, 6 m/s * dt) at dt = 1/25 s.
        private static void PushVisorGluedAfterHandleCorrection()
        {
            using ModuleDefinition module = ModuleDefinition.ReadModule(_dllPath);
            TypeDefinition cart = module.GetType(PayloadNamespace + "." + CartType);
            Assert(cart != null, $"Guard: {PayloadNamespace}.{CartType} is not in {_dllPath}.");

            var corrections = new List<MethodDefinition>();
            foreach (MethodDefinition method in cart.Methods)
            {
                if (method.HasBody && HasMoveEffect(method))
                    corrections.Add(method);
            }
            Assert(corrections.Count == 1,
                $"Guard: expected exactly one {CartType} method calling CharacterController::Move on {PlayerType}::thisController, found {corrections.Count}: "
                + string.Join(", ", corrections.ConvertAll(m => m.Name)));

            int order = 0;
            foreach (CustomAttribute attribute in cart.CustomAttributes)
            {
                if (attribute.AttributeType.FullName == "UnityEngine.DefaultExecutionOrder")
                    order = (int)attribute.ConstructorArguments[0].Value;
            }
            // Vanilla PlayerControllerB is order 0. On a tie the cart runs after it (worst case for the visor).
            bool cartAfterVanilla = order >= 0;

            string[] phases = { "Update", "LateUpdate" };
            var effects = new Dictionary<string, List<string>>();
            var moveCallbacks = new List<string>();
            foreach (string phase in phases)
            {
                var list = new List<string>();
                MethodDefinition callback = FindMethod(cart, phase);
                if (callback != null)
                    CollectEffects(cart, callback, new HashSet<MethodDefinition>(), list);
                effects[phase] = list;
                if (list.Contains("Move"))
                    moveCallbacks.Add(phase);
            }
            Assert(moveCallbacks.Count == 1,
                $"The handle correction {CartType}::{corrections[0].Name} must run from exactly one Unity callback per frame; reached from: "
                + (moveCallbacks.Count == 0 ? "none" : string.Join(", ", moveCallbacks)));

            const float dt = 1f / 25f;
            float step = Math.Min(0.5f, 6f * dt);
            float playerX = 0f, visorX = 0f;
            foreach (string phase in phases)
            {
                for (int slot = 0; slot < 2; slot++)
                {
                    if ((slot == 1) == cartAfterVanilla)
                    {
                        foreach (string effect in effects[phase])
                        {
                            if (effect == "Move") playerX += step;
                            else visorX = playerX;
                        }
                    }
                    else if (phase == "LateUpdate")
                    {
                        visorX = playerX;
                    }
                }
            }
            double deltaMm = Math.Abs(playerX - visorX) * 1000.0;
            string sequence = string.Join("; ", Array.ConvertAll(phases,
                p => $"{p}({order}): " + (effects[p].Count == 0 ? "none" : string.Join(", ", effects[p]))));
            string schedule = $"cart effects {sequence}; vanilla order 0 glues in LateUpdate, cart runs {(cartAfterVanilla ? "after" : "before")} it";
            Assert(deltaMm < 1.0, $"visor {deltaMm:F1} mm behind the camera target: {schedule}");
            Console.WriteLine($"  visor-camera delta {deltaMm:F1} mm: {schedule}");
        }

        // Ordered Move/Glue effects of a method, recursing at the call site into methods declared on the
        // cart type (partials are one type); each method is entered once.
        private static void CollectEffects(TypeDefinition type, MethodDefinition method, HashSet<MethodDefinition> visited, List<string> effects)
        {
            if (!method.HasBody || !visited.Add(method))
                return;
            var instructions = method.Body.Instructions;
            for (int i = 0; i < instructions.Count; i++)
            {
                if (IsMove(instructions, i))
                    effects.Add("Move");
                else if (IsVisorGlue(instructions, i))
                    effects.Add("Glue");
                else if (instructions[i].Operand is MethodReference call && call.DeclaringType.FullName == type.FullName)
                {
                    foreach (MethodDefinition candidate in type.Methods)
                    {
                        if (candidate.Name == call.Name && SameParameters(candidate, call))
                            CollectEffects(type, candidate, visited, effects);
                    }
                }
            }
        }

        private static bool HasMoveEffect(MethodDefinition method)
        {
            for (int i = 0; i < method.Body.Instructions.Count; i++)
            {
                if (IsMove(method.Body.Instructions, i))
                    return true;
            }
            return false;
        }

        // CharacterController::Move on a receiver loaded straight from PlayerControllerB::thisController.
        private static bool IsMove(Mono.Collections.Generic.Collection<Instruction> instructions, int i)
        {
            return instructions[i].Operand is MethodReference call && call.Name == "Move"
                && call.DeclaringType.FullName == "UnityEngine.CharacterController"
                && IsPlayerField(Producer(instructions, i, call.Parameters.Count), "thisController");
        }

        // A Transform position write (SetPositionAndRotation or set_position) whose receiver resolves to
        // PlayerControllerB::localVisor and whose position resolves to localVisorTargetPoint.get_position,
        // directly or through a local.
        private static bool IsVisorGlue(Mono.Collections.Generic.Collection<Instruction> instructions, int i)
        {
            int positionDepth;
            if (IsTransformCall(instructions[i], "SetPositionAndRotation")) positionDepth = 1;
            else if (IsTransformCall(instructions[i], "set_position")) positionDepth = 0;
            else return false;
            if (!IsPlayerField(Source(instructions, i, positionDepth + 1), "localVisor"))
                return false;
            Instruction position = Source(instructions, i, positionDepth);
            if (position == null || !IsTransformCall(position, "get_position"))
                return false;
            return IsPlayerField(Source(instructions, instructions.IndexOf(position), 0), "localVisorTargetPoint");
        }

        private static bool IsPlayerField(Instruction instruction, string name)
        {
            return instruction != null && instruction.OpCode == OpCodes.Ldfld && instruction.Operand is FieldReference field
                && field.Name == name && field.DeclaringType.FullName == PlayerType;
        }

        // Producer of a stack slot; a local load resolves to the value of the nearest earlier store to it.
        private static Instruction Source(Mono.Collections.Generic.Collection<Instruction> instructions, int i, int depth)
        {
            Instruction producer = Producer(instructions, i, depth);
            int slot = producer == null ? -1 : LocalSlot(producer, load: true);
            if (slot < 0)
                return producer;
            for (int k = instructions.IndexOf(producer) - 1; k >= 0; k--)
            {
                if (LocalSlot(instructions[k], load: false) == slot)
                    return Producer(instructions, k, 0);
            }
            return null;
        }

        private static int LocalSlot(Instruction instruction, bool load)
        {
            OpCode op = instruction.OpCode;
            if (load ? op == OpCodes.Ldloc_0 : op == OpCodes.Stloc_0) return 0;
            if (load ? op == OpCodes.Ldloc_1 : op == OpCodes.Stloc_1) return 1;
            if (load ? op == OpCodes.Ldloc_2 : op == OpCodes.Stloc_2) return 2;
            if (load ? op == OpCodes.Ldloc_3 : op == OpCodes.Stloc_3) return 3;
            if (load ? (op == OpCodes.Ldloc_S || op == OpCodes.Ldloc) : (op == OpCodes.Stloc_S || op == OpCodes.Stloc))
                return ((VariableDefinition)instruction.Operand).Index;
            return -1;
        }

        // The instruction that pushed the stack slot `depth` below the top just before instruction i, found
        // by walking the evaluation stack back through straight-line code; null if it cannot be resolved.
        private static Instruction Producer(Mono.Collections.Generic.Collection<Instruction> instructions, int i, int depth)
        {
            int remaining = depth + 1;
            for (int j = i - 1; j >= 0; j--)
            {
                int pushes = Pushes(instructions[j]);
                if (pushes > 0 && remaining <= pushes)
                    return instructions[j];
                remaining += Pops(instructions[j]) - pushes;
            }
            return null;
        }

        private static bool SameParameters(MethodDefinition candidate, MethodReference call)
        {
            if (candidate.Parameters.Count != call.Parameters.Count)
                return false;
            for (int i = 0; i < call.Parameters.Count; i++)
            {
                if (candidate.Parameters[i].ParameterType.FullName != call.Parameters[i].ParameterType.FullName)
                    return false;
            }
            return true;
        }

        private static int Pushes(Instruction instruction)
        {
            switch (instruction.OpCode.StackBehaviourPush)
            {
                case StackBehaviour.Push0: return 0;
                case StackBehaviour.Push1_push1: return 2;
                case StackBehaviour.Varpush:
                    return instruction.Operand is MethodReference call && call.ReturnType.FullName != "System.Void" ? 1 : 0;
                default: return 1;
            }
        }

        private static int Pops(Instruction instruction)
        {
            switch (instruction.OpCode.StackBehaviourPop)
            {
                case StackBehaviour.Pop0: return 0;
                case StackBehaviour.Pop1: case StackBehaviour.Popi: case StackBehaviour.Popref: return 1;
                case StackBehaviour.Popi_popi_popi: case StackBehaviour.Popref_popi_popi: case StackBehaviour.Popref_popi_popi8:
                case StackBehaviour.Popref_popi_popr4: case StackBehaviour.Popref_popi_popr8: case StackBehaviour.Popref_popi_popref:
                    return 3;
                case StackBehaviour.Varpop:
                    if (!(instruction.Operand is MethodReference call))
                        return 0;
                    return call.Parameters.Count + (call.HasThis && instruction.OpCode != OpCodes.Newobj ? 1 : 0);
                default: return 2;
            }
        }

        private static MethodDefinition FindMethod(TypeDefinition type, string name)
        {
            foreach (MethodDefinition method in type.Methods)
            {
                if (method.Name == name && method.HasBody)
                    return method;
            }
            return null;
        }

        // True when a Transform::set_localRotation call is immediately preceded by an ldfld of a
        // UnityEngine.Quaternion field (bone.localRotation = pair.SavedLocalRotation).
        private static bool RestoresSavedRotation(MethodDefinition method)
        {
            if (method == null)
                return false;
            var instructions = method.Body.Instructions;
            for (int i = 1; i < instructions.Count; i++)
            {
                Instruction previous = instructions[i - 1];
                if (IsTransformCall(instructions[i], "set_localRotation") && previous.OpCode == OpCodes.Ldfld
                    && ((FieldReference)previous.Operand).FieldType.FullName == "UnityEngine.Quaternion")
                    return true;
            }
            return false;
        }

        private static bool IsTransformCall(Instruction instruction, string name)
        {
            return instruction.OpCode == OpCodes.Callvirt && instruction.Operand is MethodReference call
                && call.Name == name && call.DeclaringType.FullName == "UnityEngine.Transform";
        }

        private static int CallIndex(MethodDefinition method, string typeName, string methodName)
        {
            var instructions = method.Body.Instructions;
            for (int i = 0; i < instructions.Count; i++)
            {
                if (instructions[i].Operand is MethodReference call && call.Name == methodName && call.DeclaringType.Name == typeName)
                    return i;
            }
            return -1;
        }

        private static string NestedPath(TypeDefinition type, TypeDefinition top)
        {
            var names = new List<string>();
            for (TypeDefinition current = type; current != top; current = current.DeclaringType)
                names.Add(current.Name);
            names.Reverse();
            return string.Join("+", names);
        }

        private static void Run(string name, Action check)
        {
            try
            {
                check();
                _passed++;
                Console.WriteLine($"PASS {name}");
            }
            catch (Exception error)
            {
                _failed++;
                Console.Error.WriteLine($"FAIL {name}: {error.Message}");
            }
        }
    }
}
