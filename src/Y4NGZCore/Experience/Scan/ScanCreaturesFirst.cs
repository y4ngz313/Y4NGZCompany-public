using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using Y4NGZCore;

namespace Y4NGZCompany.Experience.Scan
{
    /// <summary>
    /// When the scan cast returns more nodes than the HUD has scan elements, creature nodes that pass the game's own
    /// range and line-of-sight test are considered first, so vanilla's cap on the cast no longer drops their tags
    /// behind a crowd of items. Nothing else changes: both groups keep the cast's order, and a cast with no more hits
    /// than scan elements is untouched. Better Item Scan replaces <c>HUDManager.AssignNewNodes</c> with its own
    /// prefix; this then does not run. Main-thread only; local presentation, nothing is networked.
    /// </summary>
    internal static class ScanCreaturesFirst
    {
        private const string LogPrefix = "[ScanCreaturesFirst]";

        /// <summary>The game's creature (red) scan node type.</summary>
        private const int CreatureNodeType = 1;

        private static readonly CreatureHost Host = new CreatureHost();

        private static Harmony _harmony;
        private static bool _spliced;
        private static bool _faultReported;
        private static AccessTools.FieldRef<HUDManager, RaycastHit[]> _scanNodesHit;
        private static Func<HUDManager, ScanNodeProperties, PlayerControllerB, bool> _meets;

        /// <summary>
        /// Resolves the vanilla scan members and patches the scan cast. Idempotent; called from
        /// <see cref="CorePlugin"/> Awake. A missing member or a failed patch logs one warning and leaves it off.
        /// </summary>
        internal static void Install()
        {
            if (_harmony != null)
                return;

            _harmony = new Harmony(CorePlugin.PluginGuid + ".scancreatures");
            try
            {
                const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                MethodInfo assignNewNodes = typeof(HUDManager).GetMethod(
                    "AssignNewNodes", Members, null, new[] { typeof(PlayerControllerB) }, null);
                MethodInfo meets = typeof(HUDManager).GetMethod(
                    "MeetsScanNodeRequirements", Members, null, new[] { typeof(ScanNodeProperties), typeof(PlayerControllerB) }, null);
                FieldInfo scanNodesHit = typeof(HUDManager).GetField("scanNodesHit", Members);
                MethodInfo sphereCast = SphereCast();

                string missing = null;
                if (assignNewNodes == null)
                    missing = AddMissing(missing, "HUDManager.AssignNewNodes(PlayerControllerB)");
                if (meets == null || meets.ReturnType != typeof(bool))
                    missing = AddMissing(missing, "HUDManager.MeetsScanNodeRequirements(ScanNodeProperties, PlayerControllerB)");
                if (scanNodesHit == null || scanNodesHit.FieldType != typeof(RaycastHit[]))
                    missing = AddMissing(missing, "HUDManager.scanNodesHit");
                if (sphereCast == null || sphereCast.ReturnType != typeof(int))
                    missing = AddMissing(missing, "Physics.SphereCastNonAlloc(Ray, float, RaycastHit[], float, int)");
                if (missing != null)
                {
                    CorePlugin.Log?.LogWarning($"{LogPrefix} Vanilla scan members not found ({missing}); creature-first scans are off.");
                    return;
                }

                _scanNodesHit = AccessTools.FieldRefAccess<HUDManager, RaycastHit[]>(scanNodesHit);
                _meets = AccessTools.MethodDelegate<Func<HUDManager, ScanNodeProperties, PlayerControllerB, bool>>(meets);

                _harmony.Patch(assignNewNodes, transpiler: new HarmonyMethod(
                    AccessTools.Method(typeof(ScanCreaturesFirst), nameof(Transpiler))));
                if (_spliced)
                    CorePlugin.Log?.LogInfo($"{LogPrefix} Creature-first scans active.");
            }
            catch (Exception e)
            {
                CorePlugin.Log?.LogWarning($"{LogPrefix} Creature-first scans could not be installed ({e.GetType().Name}: {e.Message}); creature-first scans are off.");
            }
        }

        private static MethodInfo SphereCast() => typeof(Physics).GetMethod(
            "SphereCastNonAlloc", BindingFlags.Public | BindingFlags.Static, null,
            new[] { typeof(Ray), typeof(float), typeof(RaycastHit[]), typeof(float), typeof(int) }, null);

        private static string AddMissing(string list, string member) => list == null ? member : list + ", " + member;

        // Right after the scan cast, with its hit count on the stack, hands the count to PrioritizeCreatures
        // (ldarg.0 = the HUD, ldarg.1 = the player); it returns the count, so vanilla's store and cap run unchanged.
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            MethodInfo sphereCast = SphereCast();
            int at = -1;
            int calls = 0;
            for (int i = 0; i < code.Count; i++)
            {
                if (code[i].Calls(sphereCast))
                {
                    at = i;
                    calls++;
                }
            }

            if (calls != 1)
            {
                CorePlugin.Log?.LogWarning($"{LogPrefix} HUDManager.AssignNewNodes has {calls} Physics.SphereCastNonAlloc calls instead of 1; creature-first scans are off.");
                return code;
            }

            code.InsertRange(at + 1, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(ScanCreaturesFirst), nameof(PrioritizeCreatures)))
            });
            _spliced = true;
            return code;
        }

        private static int PrioritizeCreatures(int count, HUDManager hud, PlayerControllerB player)
        {
            if (player == null || count <= hud.scanElements.Length)
                return count;

            try
            {
                Host.Hud = hud;
                Host.Player = player;
                ScanHitOrder.MovePriorityFirst(_scanNodesHit(hud), count, hud.scanElements.Length, Host);
            }
            catch (Exception e)
            {
                if (!_faultReported)
                {
                    _faultReported = true;
                    CorePlugin.Log?.LogWarning($"{LogPrefix} Ordering creature scan nodes first failed; vanilla's order continues. {e}");
                }
            }
            finally
            {
                Host.Hud = null;
                Host.Player = null;
            }

            return count;
        }

        /// <summary>The live HUD and player for one <see cref="ScanHitOrder.MovePriorityFirst{T}"/> call.</summary>
        private sealed class CreatureHost : IScanHitPriority<RaycastHit>
        {
            internal HUDManager Hud;
            internal PlayerControllerB Player;

            public bool IsPriority(RaycastHit hit)
            {
                Transform t = hit.transform;
                if (t == null)
                    return false;

                var node = t.GetComponent<ScanNodeProperties>();
                return node != null && node.nodeType == CreatureNodeType && _meets(Hud, node, Player);
            }
        }
    }
}
