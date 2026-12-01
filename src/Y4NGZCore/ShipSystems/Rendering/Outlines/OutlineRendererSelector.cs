using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;

namespace Y4NGZCompany.ShipSystems.Rendering.Outlines
{
    /// <summary>
    /// Which renderers under one target root an outline may draw: the target's own body (a player,
    /// an enemy, an item, or anything under a generic root), on the LOD the camera would show, on a
    /// layer the local gameplay camera renders, minus helper geometry (scan nodes, map dots, radar,
    /// minimap, shadow proxies), particles, lines, trails and shadows-only renderers. Fails closed on
    /// a renderer it cannot inspect. Reusable list buffers; one instance per caller, bound to one
    /// root at a time.
    /// </summary>
    internal sealed class OutlineRendererSelector
    {
        /// <summary>
        /// Map/radar geometry. Only consulted when no local player exists to read
        /// a real culling mask from — see <see cref="IsGameplayVisibleLayer"/>.
        /// </summary>
        private const int MapRadarLayer = 14;
        private const int MapOnlyLayer = 22;

        private static readonly string[] HelperPathNeedles =
            { "scannode", "scan node", "mapdot", "map dot", "radar", "minimap", "shadow" };
        private static readonly string[] HelperMeshNeedles = { "scannode", "mapdot", "radar", "minimap" };
        private static readonly string[] HelperMaterialNeedles =
            { "scannode", "scan node", "mapdot", "map dot", "radar", "minimap", "shadow" };

        private static int _cullingMaskFrame = -1;
        private static int _cullingMask;
        private static readonly List<Component> ComponentBuffer = new List<Component>();
        private static readonly List<Material> MaterialBuffer = new List<Material>();

        private readonly HashSet<Renderer> _lodManagedRenderers = new HashSet<Renderer>();
        private readonly HashSet<Renderer> _activeLodRenderers = new HashSet<Renderer>();
        private readonly List<LODGroup> _lodGroupBuffer = new List<LODGroup>();
        private readonly List<Renderer> _rendererBuffer = new List<Renderer>();
        private GameObject _root;
        private Transform _rootTransform;
        private PlayerControllerB _targetPlayer;
        private EnemyAI _targetEnemy;
        private GrabbableObject _targetItem;

        /// <summary>Binds <paramref name="root"/> and reads which kind of target it is.</summary>
        internal void Bind(GameObject root)
        {
            _root = root;
            _rootTransform = root != null ? root.transform : null;
            BindTargetComponents();
        }

        /// <summary>
        /// Re-reads the bound root's target kind, refreshes its active LODs for
        /// <paramref name="camera"/>, and replaces <paramref name="into"/>'s contents with every
        /// candidate renderer under the root in hierarchy order, inactive objects excluded.
        /// <paramref name="includeDisabled"/> also admits disabled renderers.
        /// </summary>
        internal void Collect(Camera camera, bool includeDisabled, List<Renderer> into)
        {
            if (into == null)
                return;

            into.Clear();
            BindTargetComponents();
            RefreshLods(camera);
            if (_root == null)
                return;

            _root.GetComponentsInChildren(false, _rendererBuffer);
            for (int i = 0; i < _rendererBuffer.Count; i++)
            {
                Renderer renderer = _rendererBuffer[i];
                if (IsCandidate(renderer, includeDisabled))
                    into.Add(renderer);
            }

            _rendererBuffer.Clear();
        }

        private void BindTargetComponents()
        {
            if (_root == null)
            {
                _targetPlayer = null;
                _targetEnemy = null;
                _targetItem = null;
                return;
            }

            _targetPlayer = _root.GetComponent<PlayerControllerB>();
            _targetEnemy = _root.GetComponent<EnemyAI>();
            _targetItem = _root.GetComponent<GrabbableObject>();
        }

        /// <summary>Rebuilds the LOD-managed and active-LOD renderer sets for <paramref name="camera"/>.</summary>
        internal void RefreshLods(Camera camera)
        {
            _lodManagedRenderers.Clear();
            _activeLodRenderers.Clear();
            if (_root == null)
                return;

            _root.GetComponentsInChildren(false, _lodGroupBuffer);
            for (int i = 0; i < _lodGroupBuffer.Count; i++)
            {
                LODGroup group = _lodGroupBuffer[i];
                if (group == null || !group.enabled)
                    continue;

                LOD[] lods = group.GetLODs();
                int primaryLod = -1;
                for (int lodIndex = 0; lodIndex < lods.Length; lodIndex++)
                {
                    Renderer[] lodRenderers = lods[lodIndex].renderers;
                    if (lodRenderers == null)
                        continue;

                    bool hasRenderer = false;
                    for (int rendererIndex = 0; rendererIndex < lodRenderers.Length; rendererIndex++)
                    {
                        Renderer lodRenderer = lodRenderers[rendererIndex];
                        if (lodRenderer == null)
                            continue;

                        _lodManagedRenderers.Add(lodRenderer);
                        hasRenderer = true;
                    }

                    if (primaryLod < 0 && hasRenderer)
                        primaryLod = lodIndex;
                }

                int activeLod = ResolveActiveLodIndex(group, lods, camera, primaryLod);
                if (activeLod < 0 || activeLod >= lods.Length)
                    continue;

                Renderer[] activeRenderers = lods[activeLod].renderers;
                if (activeRenderers == null)
                    continue;

                for (int rendererIndex = 0; rendererIndex < activeRenderers.Length; rendererIndex++)
                {
                    Renderer activeRenderer = activeRenderers[rendererIndex];
                    if (activeRenderer != null)
                        _activeLodRenderers.Add(activeRenderer);
                }
            }

            _lodGroupBuffer.Clear();
        }

        private static int ResolveActiveLodIndex(LODGroup group, LOD[] lods, Camera camera, int fallbackLod)
        {
            if (group == null || lods == null || lods.Length == 0)
                return -1;

            if (camera == null)
                return fallbackLod;

            float relativeHeight = CalculateRelativeScreenHeight(group, camera);
            int best = lods.Length - 1;
            for (int i = 0; i < lods.Length; i++)
            {
                if (relativeHeight >= lods[i].screenRelativeTransitionHeight)
                {
                    best = i;
                    break;
                }
            }

            return best;
        }

        private static float CalculateRelativeScreenHeight(LODGroup group, Camera camera)
        {
            if (group == null || camera == null)
                return 1f;

            Transform groupTransform = group.transform;
            Vector3 referencePoint = groupTransform.TransformPoint(group.localReferencePoint);
            float distance = Vector3.Distance(camera.transform.position, referencePoint);
            if (distance <= 0.01f)
                return 1f;

            float worldSize = Mathf.Max(0.01f, group.size * MaxAbsScale(groupTransform.lossyScale));
            if (camera.orthographic)
                return worldSize / Mathf.Max(0.01f, camera.orthographicSize * 2f);

            float relativeHeight = worldSize / (2f * distance * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad));
            return relativeHeight * Mathf.Max(0.01f, QualitySettings.lodBias);
        }

        private static float MaxAbsScale(Vector3 scale)
        {
            return Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
        }

        /// <summary>
        /// True when the gameplay camera would draw something on this layer.
        /// Resolved from the live culling mask rather than a layer table so a
        /// different game build cannot silently move a layer out from under us;
        /// the hardcoded pair is only the answer while no local player exists.
        /// </summary>
        private static bool IsGameplayVisibleLayer(int layer)
        {
            if (layer < 0 || layer > 31)
                return false;

            int mask = ResolveGameplayCullingMask();
            if (mask != 0)
                return (mask & (1 << layer)) != 0;

            return layer != MapRadarLayer && layer != MapOnlyLayer;
        }

        /// <summary>
        /// The local player's gameplay camera, not the outlining camera: a CCTV or
        /// turret camera renders a different mask, and the question here is what a
        /// person standing in the world would be able to see. Cached per frame.
        /// </summary>
        private static int ResolveGameplayCullingMask()
        {
            if (_cullingMaskFrame == Time.frameCount)
                return _cullingMask;

            _cullingMaskFrame = Time.frameCount;
            _cullingMask = 0;

            PlayerControllerB local = StartOfRound.Instance != null
                ? StartOfRound.Instance.localPlayerController
                : null;
            if (local == null && GameNetworkManager.Instance != null)
                local = GameNetworkManager.Instance.localPlayerController;

            Camera gameplay = local != null ? local.gameplayCamera : null;
            if (gameplay != null)
                _cullingMask = gameplay.cullingMask;

            return _cullingMask;
        }

        /// <summary>
        /// The renderer filter: present, enabled (unless <paramref name="includeDisabled"/>), not a
        /// particle/line/trail or shadows-only renderer, on a gameplay-visible layer, and part of the
        /// bound target.
        /// </summary>
        internal bool IsCandidate(Renderer renderer, bool includeDisabled)
        {
            if (renderer == null || (!renderer.enabled && !includeDisabled))
                return false;

            if (renderer is ParticleSystemRenderer || renderer is LineRenderer || renderer is TrailRenderer)
                return false;

            // A shadows-only renderer draws nothing the player can see, but the
            // outline pass still traces its silhouette. That is where the stray
            // duplicate outline offset from the model comes from.
            if (renderer.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly)
                return false;

            // Map/scan-only geometry lives on layers the gameplay camera never
            // renders. Outlining it puts a shape on the monitor with no model
            // under it, so the camera's own culling mask is the filter.
            if (!IsGameplayVisibleLayer(renderer.gameObject.layer))
                return false;

            return BelongsToTarget(renderer);
        }

        /// <summary>
        /// True when <paramref name="renderer"/> is the bound target's own visible body on its active LOD.
        /// </summary>
        internal bool BelongsToTarget(Renderer renderer)
        {
            if (renderer == null)
                return false;

            if (_targetPlayer != null)
            {
                PlayerControllerB owner = renderer.GetComponentInParent<PlayerControllerB>();
                if (owner != _targetPlayer)
                    return false;

                if (renderer.GetComponentInParent<EnemyAI>() != null)
                    return false;

                // Same defect the enemy branch was already fixed for: a player
                // carries scan nodes and shadow proxies too, and outlining them
                // draws a second shape beside the body on the monitor.
                if (!IsActiveLodRenderer(renderer) || IsHelperRenderer(renderer))
                    return false;

                GrabbableObject heldItem = renderer.GetComponentInParent<GrabbableObject>();
                return heldItem == null;
            }

            if (_targetEnemy != null)
            {
                EnemyAI owner = renderer.GetComponentInParent<EnemyAI>();
                if (owner != _targetEnemy)
                    return false;

                if (renderer.GetComponentInParent<PlayerControllerB>() != null)
                    return false;

                if (!IsActiveLodRenderer(renderer) || IsHelperRenderer(renderer))
                    return false;

                GrabbableObject carriedItem = renderer.GetComponentInParent<GrabbableObject>();
                return carriedItem == null;
            }

            if (_targetItem != null)
            {
                GrabbableObject owner = renderer.GetComponentInParent<GrabbableObject>();
                return owner == _targetItem && IsActiveLodRenderer(renderer);
            }

            return _rootTransform != null && renderer.transform.IsChildOf(_rootTransform) && IsActiveLodRenderer(renderer);
        }

        private bool IsActiveLodRenderer(Renderer renderer)
        {
            // Fail closed on a renderer we cannot inspect. The old answer here was
            // true, which let an unresolvable renderer through the player branch
            // on the strength of nothing at all.
            if (renderer == null)
                return false;

            if (_lodManagedRenderers.Count <= 0)
                return true;

            return !_lodManagedRenderers.Contains(renderer) || _activeLodRenderers.Contains(renderer);
        }

        /// <summary>
        /// Scan nodes, map dots and shadow proxies, on players as much as on
        /// enemies: they ride the same rig and read as a second silhouette.
        /// </summary>
        private static bool IsHelperRenderer(Renderer renderer)
        {
            if (renderer == null)
                return true;

            string path = BuildTransformPath(renderer.transform).ToLowerInvariant();
            if (ContainsAny(path, HelperPathNeedles))
                return true;

            if (HasParentComponentNamed(renderer.transform, "ScanNodeProperties"))
                return true;

            string meshName = GetMeshName(renderer).ToLowerInvariant();
            if (ContainsAny(meshName, HelperMeshNeedles))
                return true;

            string materialNames = GetMaterialNames(renderer).ToLowerInvariant();
            return ContainsAny(materialNames, HelperMaterialNeedles);
        }

        private static string BuildTransformPath(Transform current)
        {
            if (current == null)
                return string.Empty;

            string path = current.name;
            Transform parent = current.parent;
            int guard = 0;
            while (parent != null && guard++ < 48)
            {
                path = parent.name + "/" + path;
                parent = parent.parent;
            }

            return path;
        }

        private static bool HasParentComponentNamed(Transform transform, string componentTypeName)
        {
            Transform current = transform;
            int guard = 0;
            while (current != null && guard++ < 48)
            {
                current.GetComponents(ComponentBuffer);
                for (int i = 0; i < ComponentBuffer.Count; i++)
                {
                    Component component = ComponentBuffer[i];
                    if (component != null && component.GetType().Name == componentTypeName)
                    {
                        ComponentBuffer.Clear();
                        return true;
                    }
                }

                current = current.parent;
            }

            ComponentBuffer.Clear();
            return false;
        }

        private static string GetMeshName(Renderer renderer)
        {
            if (renderer == null)
                return string.Empty;

            SkinnedMeshRenderer skinned = renderer as SkinnedMeshRenderer;
            if (skinned != null && skinned.sharedMesh != null)
                return skinned.sharedMesh.name;

            MeshFilter meshFilter = renderer.GetComponent<MeshFilter>();
            return meshFilter != null && meshFilter.sharedMesh != null ? meshFilter.sharedMesh.name : string.Empty;
        }

        private static string GetMaterialNames(Renderer renderer)
        {
            if (renderer == null)
                return string.Empty;

            renderer.GetSharedMaterials(MaterialBuffer);
            if (MaterialBuffer.Count == 0)
                return string.Empty;

            string names = string.Empty;
            for (int i = 0; i < MaterialBuffer.Count; i++)
            {
                Material material = MaterialBuffer[i];
                if (material == null)
                    continue;

                if (names.Length > 0)
                    names += " ";
                names += material.name;
            }

            MaterialBuffer.Clear();
            return names;
        }

        private static bool ContainsAny(string value, string[] needles)
        {
            if (string.IsNullOrEmpty(value))
                return false;

            for (int i = 0; i < needles.Length; i++)
            {
                string needle = needles[i];
                if (!string.IsNullOrEmpty(needle) && value.Contains(needle))
                    return true;
            }

            return false;
        }
    }
}
