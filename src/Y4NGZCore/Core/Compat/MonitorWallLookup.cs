using System;
using UnityEngine;

namespace Y4NGZCompany.Core.Compat
{
    /// <summary>The vanilla screen objects directly under the ship's MonitorWall.</summary>
    internal enum MonitorWallScreen
    {
        /// <summary><c>Cube.001</c>, the lower monitor mesh; the map screen and the secondary screen are slots on it.</summary>
        Cube001,

        /// <summary><c>SingleScreen</c>.</summary>
        SingleScreen,
    }

    /// <summary>
    /// Scene lookups for the ship's monitor wall. Each finder runs one search and returns the
    /// wall root or a screen on its own; the caller picks the order and keeps any cache. The
    /// slot and hierarchy decisions are <see cref="MonitorWallSlotScoring"/> and
    /// <see cref="MonitorWallHierarchy"/>.
    /// </summary>
    internal static class MonitorWallLookup
    {
        internal const string WallScenePath = "Environment/HangarShip/ShipModels2b/MonitorWall";
        internal const string WallShipPath = "ShipModels2b/MonitorWall";

        /// <summary>The wall root at its scene path, or null.</summary>
        internal static GameObject FindWallRoot() => GameObject.Find(WallScenePath);

        /// <summary>The screen object at its scene path, or null.</summary>
        internal static GameObject FindScreenObject(MonitorWallScreen screen) =>
            GameObject.Find(screen == MonitorWallScreen.Cube001
                ? WallScenePath + "/Cube.001"
                : WallScenePath + "/SingleScreen");

        /// <summary>The screen's MeshRenderer at its scene path; null without the object or its renderer.</summary>
        internal static MeshRenderer FindScreenRenderer(MonitorWallScreen screen)
        {
            GameObject screenObject = FindScreenObject(screen);
            return screenObject != null ? screenObject.GetComponent<MeshRenderer>() : null;
        }

        /// <summary>
        /// The screen's MeshRenderer under <c>StartOfRound.elevatorTransform</c>; null without
        /// the ship, the screen or its renderer.
        /// </summary>
        internal static MeshRenderer FindScreenRendererUnderShip(MonitorWallScreen screen)
        {
            Transform monitor = StartOfRound.Instance != null && StartOfRound.Instance.elevatorTransform != null
                ? StartOfRound.Instance.elevatorTransform.Find(screen == MonitorWallScreen.Cube001
                    ? WallShipPath + "/Cube.001"
                    : WallShipPath + "/SingleScreen")
                : null;
            return monitor != null ? monitor.GetComponent<MeshRenderer>() : null;
        }

        /// <summary>
        /// The map-screen slot of <paramref name="renderer"/>
        /// (<see cref="MonitorWallSlotScoring.MapScreenSlot"/>); -1 when its materials cannot be read.
        /// </summary>
        internal static int ResolveMapScreenSlot(MeshRenderer renderer)
        {
            Material[] materials;
            // A missing or destroyed renderer has no slot to offer.
            try { materials = renderer.sharedMaterials; } catch { return -1; }

            ManualCameraRenderer mapScreen = StartOfRound.Instance?.mapScreen;
            int mapScreenSlot = mapScreen != null && mapScreen.mesh == renderer ? mapScreen.materialIndex : -1;
            return MonitorWallSlotScoring.MapScreenSlot(mapScreenSlot, materials.Length);
        }

        /// <summary>
        /// The secondary-screen slot of <paramref name="renderer"/>
        /// (<see cref="MonitorWallSlotScoring.PickSecondaryScreenSlot{TSlots}"/>); -1 when its
        /// materials cannot be read.
        /// </summary>
        internal static int ResolveSecondaryScreenSlot(
            MeshRenderer renderer,
            ReadOnlySpan<int> excludedSlots,
            Func<string, bool> skipMaterialName,
            int scoreFloor)
        {
            Material[] materials;
            // A missing or destroyed renderer has no slot to offer.
            try { materials = renderer.sharedMaterials; } catch { return -1; }

            return MonitorWallSlotScoring.PickSecondaryScreenSlot(
                new MaterialSlots(materials), excludedSlots, skipMaterialName, scoreFloor);
        }

        /// <summary>
        /// True when the wall root is an ancestor of <paramref name="transform"/>, or the
        /// transform itself when <paramref name="includeSelf"/> is set
        /// (<see cref="MonitorWallHierarchy.IsUnderWall{TNode}"/>).
        /// </summary>
        internal static bool IsUnderMonitorWall(Transform transform, bool includeSelf, StringComparison comparison) =>
            MonitorWallHierarchy.IsUnderWall(new TransformNode(transform), includeSelf, comparison);

        private readonly struct MaterialSlots : IMonitorWallSlots
        {
            private readonly Material[] _materials;

            internal MaterialSlots(Material[] materials)
            {
                _materials = materials;
            }

            public int Count => _materials.Length;

            public bool HasMaterial(int slot) => _materials[slot] != null;

            public string MaterialName(int slot) => _materials[slot].name ?? string.Empty;

            public string ShaderName(int slot)
            {
                Shader shader = _materials[slot].shader;
                return shader != null ? shader.name : string.Empty;
            }

            public bool HasUnlitColorMap(int slot) => _materials[slot].HasProperty("_UnlitColorMap");

            public bool MainTextureIsRenderTexture(int slot) => _materials[slot].mainTexture is RenderTexture;
        }

        private readonly struct TransformNode : IMonitorWallNode<TransformNode>
        {
            private readonly Transform _transform;

            internal TransformNode(Transform transform)
            {
                _transform = transform;
            }

            public bool Exists => _transform != null;

            public string Name => _transform.name;

            public TransformNode Parent => new TransformNode(_transform.parent);
        }
    }
}
