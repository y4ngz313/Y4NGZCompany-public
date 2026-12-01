using System;
using System.Collections.Generic;
using System.Reflection;
using DunGen.Graph;
using HarmonyLib;
using UnityEngine.SceneManagement;
using Y4NGZCore.Diagnostics;
using Y4NGZCore.Interop;

namespace Y4NGZCore.Compat
{
    /// <summary>
    /// Soft Harmony guard on optional Y4NGZType05's dormant-body weight lookup.
    /// Zeroes the effective weight when Type-05 is not active (rarity &gt; 0) in the moon's live
    /// <see cref="SelectableLevel.Enemies"/> list so dormant bodies do not spawn on moons where
    /// another mod disabled or removed Type-05. Silent no-op when Type-05 is not installed.
    /// </summary>
    internal static class Type05SpawnListGuard
    {
        internal const string PluginGuid = "y4ngz.lethalcompany.type05";

        private const string BodiesTypeName = "Y4NGZType05.World.Type05Bodies";
        private const string PluginTypeName = "Y4NGZType05.Plugin";
        private const string EnemyTypeMemberName = "Type05EnemyType";
        private const string WeightMethodName = "Weight";

        private static bool _hooked;
        private static bool _attempted;
        private static Harmony _harmony;
        private static PropertyInfo _enemyTypeProperty;
        private static FieldInfo _enemyTypeField;

        /// <summary>
        /// Schedules a one-shot check on the first scene load after Core's Awake, once BepInEx's
        /// chainloader has finished loading plugins that depend on Core. Idempotent.
        /// </summary>
        internal static void InstallHook()
        {
            if (_hooked)
                return;

            _hooked = true;
            SceneManager.sceneLoaded += OnFirstSceneLoaded;
        }

        private static void OnFirstSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            SceneManager.sceneLoaded -= OnFirstSceneLoaded;
            TryInstall();
        }

        private static void TryInstall()
        {
            if (_attempted)
                return;

            _attempted = true;
            if (!PluginPresence.IsLoaded(PluginGuid, CorePlugin.Log))
                return;

            Type bodiesType = TypeLookup.Find(BodiesTypeName);
            if (bodiesType == null)
            {
                WarnShapeChanged("the type " + BodiesTypeName);
                return;
            }

            MethodInfo weightMethod = bodiesType.GetMethod(
                WeightMethodName,
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                binder: null,
                types: new[] { typeof(SelectableLevel), typeof(DungeonFlow) },
                modifiers: null);
            if (weightMethod == null || weightMethod.ReturnType != typeof(int))
            {
                WarnShapeChanged(BodiesTypeName + ".Weight(SelectableLevel, DungeonFlow) returning int");
                return;
            }

            ResolveOptionalEnemyTypeMember();

            try
            {
                _harmony = new Harmony(CorePlugin.PluginGuid + ".type05guard");
                _harmony.Patch(
                    weightMethod,
                    postfix: new HarmonyMethod(AccessTools.Method(typeof(Type05SpawnListGuard), nameof(WeightPostfix))));
                CorePlugin.Log?.LogInfo("[Y4NGZCore][Type05Guard] Type-05 dormant body spawn-list guard active.");
            }
            catch (Exception ex)
            {
                if (LogGate.Once("Y4NGZCore.Type05Guard.patchFailed", LogScope.Session))
                {
                    CorePlugin.Log?.LogWarning(
                        $"[Y4NGZCore.Compat] Type05SpawnListGuard: failed to patch {BodiesTypeName}.{WeightMethodName} " +
                        $"({ex.GetType().Name}: {ex.Message}); Type-05 dormant body spawn-list gating is off for this session.");
                }
            }
        }

        private static void ResolveOptionalEnemyTypeMember()
        {
            Type pluginType = TypeLookup.Find(PluginTypeName);
            if (pluginType == null)
                return;

            const BindingFlags Flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            _enemyTypeProperty = pluginType.GetProperty(EnemyTypeMemberName, Flags);
            if (_enemyTypeProperty == null)
                _enemyTypeField = pluginType.GetField(EnemyTypeMemberName, Flags);
        }

        private static object ReadType05EnemyType()
        {
            try
            {
                object value = _enemyTypeProperty != null
                    ? _enemyTypeProperty.GetValue(null)
                    : _enemyTypeField != null
                        ? _enemyTypeField.GetValue(null)
                        : null;
                if (value is UnityEngine.Object unityObject && unityObject == null)
                    return null;
                return value;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static void WeightPostfix(SelectableLevel __0, ref int __result)
        {
            if (__result <= 0)
                return;

            int originalWeight = __result;
            bool isActive = HasActiveType05(__0, ReadType05EnemyType());
            int effectiveWeight = Type05SpawnListPolicy.ResolveEffectiveWeight(originalWeight, isActive);
            if (effectiveWeight == originalWeight)
                return;

            __result = effectiveWeight;
            string planetName = GetPlanetName(__0);
            if (LogGate.Once("Y4NGZCore.Type05Guard.suppressed." + planetName))
            {
                CorePlugin.Log?.LogInfo(
                    $"[Y4NGZCore][Type05Guard] suppressed dormant body placement on '{planetName}': " +
                    $"Type-05 not active in level.Enemies (dawnWeight={originalWeight}).");
            }
        }

        private static bool HasActiveType05(SelectableLevel level, object type05EnemyType)
        {
            if (level == null || level.Enemies == null)
                return false;

            List<SpawnableEnemyWithRarity> enemies = level.Enemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                SpawnableEnemyWithRarity entry = enemies[i];
                if (entry == null || entry.enemyType == null)
                    continue;

                if (Type05SpawnListPolicy.IsActiveEntry(entry.enemyType.enemyName, entry.rarity, entry.enemyType, type05EnemyType))
                    return true;
            }

            return false;
        }

        private static string GetPlanetName(SelectableLevel level)
        {
            if (level == null)
                return "<null>";
            if (!string.IsNullOrWhiteSpace(level.PlanetName))
                return level.PlanetName;
            return !string.IsNullOrWhiteSpace(level.name) ? level.name : "<unknown>";
        }

        private static void WarnShapeChanged(string member)
        {
            PluginPresence.WarnShapeChanged(
                CorePlugin.Log,
                "Y4NGZCore.Compat",
                nameof(Type05SpawnListGuard),
                PluginGuid,
                member,
                "Type-05 dormant body spawn-list gating is off for this session",
                CorePlugin.PluginName,
                CorePlugin.PluginVersion);
        }
    }
}
