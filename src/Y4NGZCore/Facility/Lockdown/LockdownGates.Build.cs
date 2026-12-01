using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

using Y4NGZCompany.Contracts.ContainmentBreach;
using Y4NGZCompany.Facility.Shared;
using Y4NGZCore.Diagnostics;
namespace Y4NGZCompany.Facility.Lockdown
{
    internal sealed partial class LockdownGates
    {
        private const string ContainmentLockdownDoors = "ContainmentLockdownDoors";
        private const float GateVisualMaxScale = 512f;

        private static GameObject CreateGatePanel(GateAnchor anchor)
        {
            // The sliding door pair is the gate; no gate spawns without it. The owner reports a
            // missing prefab, here and in EnsureLockdownGatesPreparedLocal; this guards a prefab
            // destroyed after load.
            GameObject prefab = _assets?.Prefab?.Invoke();
            if (prefab == null)
                return null;

            return CreatePrefabGatePanel(prefab, anchor);
        }

        private static GameObject CreatePrefabGatePanel(GameObject prefab, GateAnchor anchor)
        {
            try
            {
                var root = new GameObject("LGU_ContainmentLockdownGate");
                root.transform.position = anchor.ClosedPosition;
                root.transform.rotation = anchor.Rotation;

                GameObject visual = Instantiate(prefab, root.transform);
                visual.name = ContainmentLockdownDoors;
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = Quaternion.identity;
                visual.transform.localScale = Vector3.one;
                // One hierarchy walk for the whole gate: nothing below this line adds or removes a
                // renderer, so the same array serves the material pass, the renderable-root resolve,
                // all nine orientation probes, the world-bounds measure and the log line.
                Renderer[] gateRenderers = visual.GetComponentsInChildren<Renderer>(true);
                ApplySlidingDoorMaterial(visual, gateRenderers);

                if (!ConfigurePrefabGateVisual(visual, gateRenderers, anchor.Width, anchor.Height, out GateVisualFit fit))
                {
                    Destroy(root);
                    Log?.LogWarning($"[{Tag}] Containment lockdown prefab '{prefab.name}' has no usable renderers; no gate spawned.");
                    return null;
                }

                RemoveGatePhysics(visual);
                var halves = ResolveGateSlidingHalves(visual.transform);
                AddGatePhysics(visual, halves, anchor.Width, anchor.Height, fit.LocalBounds.center, fit.VisualScale);
                NavMeshObstacle obstacle = AddGateNavMeshObstacle(root, anchor);
                SetLayerRecursively(root, ResolveGatePhysicsLayer());

                var animator = root.AddComponent<ContainmentLockdownPanel>();
                if (halves.Count >= 2)
                {
                    animator.PrepareSlidingHalves(halves, obstacle);
                }
                else
                {
                    // Fewer than two slidable halves: the whole gate travels down from above the door.
                    Vector3 openPosition = anchor.ClosedPosition + Vector3.up * (anchor.Height + 0.75f);
                    animator.Prepare(openPosition, anchor.ClosedPosition, obstacle);
                    Log?.LogWarning(
                        $"[{Tag}] Containment lockdown sliding prefab '{prefab.name}' exposed {halves.Count} slidable half/halves " +
                        "instead of 2; falling back to a vertical drop for this gate.");
                }

                Log?.LogInfo(
                    $"[{Tag}] Containment lockdown using bundled physical gate prefab '{prefab.name}' at {FormatVector(anchor.ClosedPosition)}, " +
                    $"size=({anchor.Width:F2},{anchor.Height:F2}), doorClass={anchor.DoorClass}, openingMeasured={anchor.OpeningMeasured}, " +
                    $"slidingHalves={halves.Count}, renderers={gateRenderers.Length}, " +
                    $"colliders={visual.GetComponentsInChildren<Collider>(true).Length}, navMeshObstacle={(obstacle != null ? "yes" : "no")}, " +
                    $"orientation={fit.OrientationLabel}, " +
                    $"prefabLocalBounds=center{FormatVector(fit.LocalBounds.center)} size{FormatVector(fit.LocalBounds.size)}, " +
                    $"visualScale={FormatVector(fit.VisualScale)}, visualLocalPosition={FormatVector(fit.VisualLocalPosition)}, " +
                    $"rendererWorldBounds=center{FormatVector(fit.WorldBounds.center)} size{FormatVector(fit.WorldBounds.size)}.");
                return root;
            }
            catch (Exception e)
            {
                if (LogGate.Once("Contracted.Containment.gatePrefabFailed"))
                {
                    Log?.LogWarning(
                        $"[{Tag}] Failed creating bundled containment gate prefab '{prefab?.name}': {e.Message}; " +
                        $"that entrance gets no physical gate and the lockdown retries; check the containment gate prefab in {_assets?.BundleName}.");
                }
                return null;
            }
        }

        /// <summary>
        /// Finds the two authored door halves under the visual root and works out which way each
        /// one retracts. Direction and travel come from the measured bounds rather than child
        /// names, so an axis flip during FBX import cannot send both halves the same way.
        /// </summary>
        private static List<ContainmentLockdownPanel.SlidingHalf> ResolveGateSlidingHalves(Transform visual)
        {
            var halves = new List<ContainmentLockdownPanel.SlidingHalf>();
            if (visual == null)
                return halves;

            for (int i = 0; i < visual.childCount; i++)
            {
                Transform child = visual.GetChild(i);
                if (child == null)
                    continue;

                // A child with no measurable width is not a door half. Fewer than two halves makes
                // CreatePrefabGatePanel warn and fall back to a vertical drop.
                if (!TrySubtreeBoundsInSpace(visual, child, out Bounds inVisual))
                    continue;

                if (inVisual.size.x <= 0.001f)
                    continue;

                float direction = inVisual.center.x >= 0f ? 1f : -1f;
                float travel = inVisual.size.x;
                // The half's closed outer edge is the jamb plane. Everything the leaf pushes
                // past it while retracted is clipped away each frame, so the leaf grows out of the
                // frame edge instead of popping into view on the wall.
                float jambX = direction > 0f ? inVisual.max.x : inVisual.min.x;
                SlidingLeafJambClipper clipper = SlidingLeafJambClipper.TryCreate(child, visual, direction, jambX, out string clipFailure);
                if (clipper == null)
                {
                    Log?.LogWarning(
                        $"[{Tag}] Containment lockdown half '{child.name}' cannot be jamb-clipped ({clipFailure}); it will slide unclipped.");
                }

                halves.Add(new ContainmentLockdownPanel.SlidingHalf(
                    child,
                    child.localPosition,
                    child.localPosition + Vector3.right * (direction * travel),
                    clipper));
            }

            return halves;
        }

        private static bool TrySubtreeBoundsInSpace(Transform space, Transform subtree, out Bounds bounds)
        {
            bounds = default;
            if (space == null || subtree == null)
                return false;

            bool initialized = false;
            foreach (Renderer renderer in subtree.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null || renderer.transform == null)
                    continue;

                if (!TryGetRendererMeshBounds(renderer, out Bounds meshBounds))
                    continue;

                Matrix4x4 toSpace = space.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                EncapsulateTransformedBounds(meshBounds, toSpace, ref bounds, ref initialized);
            }

            return initialized;
        }

        /// <summary>
        /// Blocks enemy pathing while the gate is shut. Without this the lockdown contains
        /// nothing — enemies walk straight through the gate. The obstacle lives on
        /// the gate root, which never moves, so carving stays cheap and stationary; the animator
        /// arms it once the halves have finished closing.
        /// </summary>
        private static NavMeshObstacle AddGateNavMeshObstacle(GameObject root, GateAnchor anchor)
        {
            try
            {
                var obstacle = root.AddComponent<NavMeshObstacle>();
                obstacle.shape = NavMeshObstacleShape.Box;
                obstacle.center = Vector3.zero;
                obstacle.size = new Vector3(anchor.Width, anchor.Height, GateBlockerThickness);
                obstacle.carving = true;
                obstacle.carveOnlyStationary = true;
                obstacle.enabled = false;
                return obstacle;
            }
            catch (Exception e)
            {
                if (LogGate.Once("Contracted.Containment.gateObstacleFailed"))
                {
                    Log?.LogWarning(
                        $"[{Tag}] Containment lockdown could not add a NavMeshObstacle: {e.Message}; " +
                        "enemies can path through that gate this round; check the gate prefab and the NavMesh components.");
                }
                return null;
            }
        }

        /// <summary>
        /// Runtime material pass for the sliding doors: solid, opaque copies of the authored materials.
        /// </summary>
        private static void ApplySlidingDoorMaterial(GameObject visual, Renderer[] gateRenderers)
        {
            if (visual == null)
                return;

            Material fallbackMaterial = _assets?.FallbackDoorMaterial?.Invoke();
            bool materialMissing = false;

            foreach (Renderer renderer in gateRenderers ?? visual.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null)
                    continue;

                Material[] sources = renderer.sharedMaterials;
                if ((sources == null || sources.Length == 0) && fallbackMaterial != null)
                    sources = new[] { fallbackMaterial };
                if (sources == null || sources.Length == 0)
                {
                    materialMissing = true;
                    continue;
                }

                Material[] runtimeMaterials = new Material[sources.Length];
                for (int i = 0; i < sources.Length; i++)
                {
                    Material source = sources[i] != null ? sources[i] : fallbackMaterial;
                    if (source == null)
                    {
                        materialMissing = true;
                        continue;
                    }

                    Material runtimeMaterial = new Material(source)
                    {
                        name = source.name + "_RuntimeSolid"
                    };
                    ForceGateSolidOpaqueState(runtimeMaterial);
                    runtimeMaterials[i] = runtimeMaterial;
                }

                renderer.sharedMaterials = runtimeMaterials;
            }

            if (materialMissing && LogGate.Once("Y4NGZCore.Lockdown.gateMaterialMissing"))
            {
                Log?.LogWarning(
                    $"[{Tag}] Containment lockdown gate has a renderer slot with no material and no fallback; that part can draw wrong or invisible; " +
                    $"check the gate prefab materials in {_assets?.BundleName}.");
            }
        }

        private static void ForceGateSolidOpaqueState(Material material)
        {
            if (material == null)
                return;

            material.renderQueue = (int)RenderQueue.Geometry;
            material.SetOverrideTag("RenderType", "Opaque");
            SetMaterialFloatIfPresent(material, "_SurfaceType", 0f);
            SetMaterialFloatIfPresent(material, "_RenderQueueType", 1f);
            SetMaterialFloatIfPresent(material, "_BlendMode", 0f);
            SetMaterialFloatIfPresent(material, "_SrcBlend", (float)BlendMode.One);
            SetMaterialFloatIfPresent(material, "_DstBlend", (float)BlendMode.Zero);
            SetMaterialFloatIfPresent(material, "_ZWrite", 1f);
            SetMaterialFloatIfPresent(material, "_TransparentZWrite", 0f);
            SetMaterialFloatIfPresent(material, "_AlphaCutoffEnable", 0f);
            SetMaterialFloatIfPresent(material, "_AlphaClip", 0f);
            SetMaterialFloatIfPresent(material, "_Cull", (float)CullMode.Off);
            SetMaterialFloatIfPresent(material, "_DoubleSidedEnable", 1f);
            SetMaterialFloatIfPresent(material, "_CullMode", (float)CullMode.Off);
            SetMaterialFloatIfPresent(material, "_CullModeForward", (float)CullMode.Off);
            SetMaterialFloatIfPresent(material, "_TransparentCullMode", (float)CullMode.Off);
            material.DisableKeyword("_ALPHATEST_ON");
            material.DisableKeyword("_ALPHACLIPPING_ON");
            material.DisableKeyword("_AlphaClip");
            material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_BLENDMODE_ALPHA");
            material.DisableKeyword("_BLENDMODE_PRE_MULTIPLY");
            material.DisableKeyword("_BLENDMODE_ADD");
            material.DisableKeyword("_ENABLE_FOG_ON_TRANSPARENT");
            material.EnableKeyword("_DOUBLESIDED_ON");
            material.SetShaderPassEnabled("TransparentDepthPrepass", false);
            material.SetShaderPassEnabled("TransparentDepthPostpass", false);
            material.SetShaderPassEnabled("TransparentBackface", false);
        }

        private static bool ConfigurePrefabGateVisual(
            GameObject visual,
            Renderer[] gateRenderers,
            float width,
            float height,
            out GateVisualFit fit)
        {
            fit = default;
            if (visual == null)
                return false;

            gateRenderers ??= visual.GetComponentsInChildren<Renderer>(true);
            SetActiveRecursively(visual, true);
            PrepareGateRenderers(gateRenderers);

            Transform renderRoot = ResolveGateRenderableRoot(visual, gateRenderers);
            if (!ChooseGateVisualOrientation(visual.transform, renderRoot, gateRenderers, width, height, out GateVisualOrientation orientation))
                return false;

            if (renderRoot != null && renderRoot != visual.transform)
                renderRoot.localRotation = orientation.Rotation;

            Bounds localBounds = orientation.Bounds;
            Vector3 size = localBounds.size;
            float xScale = size.x > 0.001f ? Mathf.Clamp(width / size.x, 0.05f, GateVisualMaxScale) : 1f;
            float yScale = size.y > 0.001f ? Mathf.Clamp(height / size.y, 0.05f, GateVisualMaxScale) : 1f;
            // Thickness is a fixed real-world value, not a by-product of how wide the opening is.
            // Scaling depth with width would make a wide gate read as a thick slab.
            float zScale = size.z > 0.001f
                ? Mathf.Clamp(GateDoorPanelThickness / size.z, 0.01f, GateVisualMaxScale)
                : Mathf.Min(xScale, yScale);
            visual.transform.localScale = new Vector3(xScale, yScale, zScale);
            visual.transform.localPosition = -Vector3.Scale(localBounds.center, visual.transform.localScale);

            // Only the logged world bounds; a gate whose renderers have no bounds was already rejected above.
            if (!TryCalculateWorldRendererBounds(gateRenderers, out Bounds worldBounds))
                worldBounds = new Bounds(visual.transform.position, Vector3.zero);

            fit = new GateVisualFit(
                orientation.Bounds,
                worldBounds,
                orientation.Label,
                visual.transform.localScale,
                visual.transform.localPosition);
            return true;
        }

        private static void SetMaterialFloatIfPresent(Material material, string property, float value)
        {
            if (material != null && material.HasProperty(property))
                material.SetFloat(property, value);
        }

        private static Transform ResolveGateRenderableRoot(GameObject visual, Renderer[] renderers)
        {
            if (visual == null)
                return null;

            if (visual.GetComponent<Renderer>() != null)
                return visual.transform;

            if (renderers == null || renderers.Length == 0)
                return visual.transform;

            Transform commonImmediateChild = null;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null)
                    continue;

                Transform current = renderer.transform;
                while (current != null && current.parent != visual.transform)
                    current = current.parent;

                if (current == null)
                    return visual.transform;

                if (commonImmediateChild == null)
                {
                    commonImmediateChild = current;
                    continue;
                }

                if (commonImmediateChild != current)
                    return visual.transform;
            }

            return commonImmediateChild != null ? commonImmediateChild : visual.transform;
        }

        private static bool ChooseGateVisualOrientation(
            Transform visualRoot,
            Transform renderRoot,
            Renderer[] gateRenderers,
            float targetWidth,
            float targetHeight,
            out GateVisualOrientation best)
        {
            best = default;
            if (visualRoot == null)
                return false;

            // The mesh-local bounds of a renderer do not change when the render root is
            // rotated, so the MeshFilter lookup that resolves them runs once here instead of once
            // per renderer per orientation. Only the renderer-to-root matrix is recomputed below.
            GateRendererSample[] samples = BuildGateRendererSamples(gateRenderers);

            var candidates = new[]
            {
                new GateVisualOrientation("identity", Quaternion.identity),
                new GateVisualOrientation("x+90", Quaternion.Euler(90f, 0f, 0f)),
                new GateVisualOrientation("x-90", Quaternion.Euler(-90f, 0f, 0f)),
                new GateVisualOrientation("y+90", Quaternion.Euler(0f, 90f, 0f)),
                new GateVisualOrientation("y-90", Quaternion.Euler(0f, -90f, 0f)),
                new GateVisualOrientation("z+90", Quaternion.Euler(0f, 0f, 90f)),
                new GateVisualOrientation("z-90", Quaternion.Euler(0f, 0f, -90f)),
                new GateVisualOrientation("x+180", Quaternion.Euler(180f, 0f, 0f)),
                new GateVisualOrientation("y+180", Quaternion.Euler(0f, 180f, 0f)),
            };

            bool canRotateRenderRoot = renderRoot != null && renderRoot != visualRoot;
            bool found = false;
            float bestScore = float.MinValue;
            for (int i = 0; i < candidates.Length; i++)
            {
                GateVisualOrientation candidate = candidates[i];
                if (!canRotateRenderRoot && candidate.Label != "identity")
                    continue;

                if (canRotateRenderRoot)
                    renderRoot.localRotation = candidate.Rotation;

                if (!TryCalculateLocalRendererBounds(visualRoot, samples, out Bounds bounds))
                    continue;

                Vector3 size = bounds.size;
                if (size.x <= 0.001f || size.y <= 0.001f)
                    continue;

                float score = ScoreGateVisualOrientation(size, targetWidth, targetHeight);
                if (!found || score > bestScore)
                {
                    best = new GateVisualOrientation(candidate.Label, candidate.Rotation, bounds);
                    bestScore = score;
                    found = true;
                }
            }

            if (found && canRotateRenderRoot)
                renderRoot.localRotation = best.Rotation;

            return found;
        }

        private static float ScoreGateVisualOrientation(Vector3 size, float targetWidth, float targetHeight)
        {
            float width = Mathf.Max(size.x, 0.001f);
            float height = Mathf.Max(size.y, 0.001f);
            float depth = Mathf.Max(size.z, 0.001f);
            float targetAspect = Mathf.Max(0.001f, targetWidth / Mathf.Max(0.001f, targetHeight));
            float aspect = width / height;
            float aspectPenalty = Mathf.Abs(Mathf.Log(Mathf.Max(0.001f, aspect / targetAspect)));
            float thinness = Mathf.Clamp(Mathf.Max(width, height) / depth, 0f, 80f);
            float uprightBonus = Mathf.Clamp(height / Mathf.Max(depth, 0.001f), 0f, 80f);
            float lyingFlatPenalty = size.z > size.y ? (size.z - size.y) * 4f : 0f;
            return (width * height) + thinness * 0.2f + uprightBonus * 0.15f - aspectPenalty * 2f - lyingFlatPenalty;
        }

        private static void PrepareGateRenderers(Renderer[] gateRenderers)
        {
            if (gateRenderers == null)
                return;

            foreach (Renderer renderer in gateRenderers)
            {
                if (renderer == null)
                    continue;

                renderer.enabled = true;
                renderer.forceRenderingOff = false;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
                renderer.lightProbeUsage = LightProbeUsage.BlendProbes;
            }
        }

        private static void RemoveGatePhysics(GameObject root)
        {
            Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] != null)
                {
                    colliders[i].enabled = false;
                    Destroy(colliders[i]);
                }
            }

            Rigidbody[] bodies = root.GetComponentsInChildren<Rigidbody>(true);
            for (int i = 0; i < bodies.Length; i++)
            {
                if (bodies[i] != null)
                {
                    bodies[i].detectCollisions = false;
                    bodies[i].isKinematic = true;
                    Destroy(bodies[i]);
                }
            }
        }

        private static void AddGatePhysics(
            GameObject root,
            List<ContainmentLockdownPanel.SlidingHalf> halves,
            float width,
            float height,
            Vector3 localCenter,
            Vector3 visualScale)
        {
            var body = root.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.constraints = RigidbodyConstraints.FreezeAll;

            if (halves != null && halves.Count >= 2)
            {
                // One blocker per half so the collision travels with the panel that owns it and
                // there is no invisible wall left standing in a retracted doorway.
                foreach (ContainmentLockdownPanel.SlidingHalf half in halves)
                    AddGateHalfCollider(half.Transform, visualScale);

                return;
            }

            var collider = root.AddComponent<BoxCollider>();
            Vector3 scale = root.transform.lossyScale;
            collider.size = new Vector3(
                width / Mathf.Max(0.001f, Mathf.Abs(scale.x)),
                height / Mathf.Max(0.001f, Mathf.Abs(scale.y)),
                GateBlockerThickness / Mathf.Max(0.001f, Mathf.Abs(scale.z)));
            collider.center = localCenter;
        }

        /// <summary>
        /// Blocker for one sliding half. The authored halves are identity children of the scaled
        /// visual root, so their local axes are the gate's own (x across the opening, y up,
        /// z through the doorway) and <paramref name="visualScale"/> is the exact local-to-world
        /// factor — no lossyScale approximation, which a yawed non-uniform scale would corrupt.
        /// </summary>
        private static void AddGateHalfCollider(Transform half, Vector3 visualScale)
        {
            if (half == null || !TrySubtreeBoundsInSpace(half, half, out Bounds localBounds))
            {
                if (LogGate.Once("Y4NGZCore.Lockdown.gateHalfColliderMissing"))
                {
                    Log?.LogWarning(
                        $"[{Tag}] Containment lockdown gate half '{(half != null ? half.name : "<missing>")}' has no mesh bounds; it gets no collider " +
                        $"and players can walk through it; check the gate prefab meshes in {_assets?.BundleName}.");
                }
                return;
            }

            float zScale = Mathf.Abs(visualScale.z);
            float localThickness = zScale > 0.001f
                ? Mathf.Max(localBounds.size.z, GateBlockerThickness / zScale)
                : localBounds.size.z;

            var collider = half.gameObject.AddComponent<BoxCollider>();
            collider.center = localBounds.center;
            collider.size = new Vector3(localBounds.size.x, localBounds.size.y, localThickness);
        }

        private static int ResolveGatePhysicsLayer()
        {
            int defaultLayer = LayerMask.NameToLayer("Default");
            if (defaultLayer >= 0)
                return defaultLayer;

            int roomLayer = LayerMask.NameToLayer("Room");
            return roomLayer >= 0 ? roomLayer : 0;
        }

        private static void SetLayerRecursively(GameObject root, int layer)
        {
            if (root == null || layer < 0)
                return;

            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (transforms[i] != null)
                    transforms[i].gameObject.layer = layer;
            }
        }

        private static void SetActiveRecursively(GameObject root, bool active)
        {
            if (root == null)
                return;

            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (transforms[i] != null)
                    transforms[i].gameObject.SetActive(active);
            }
        }

        /// <summary>One renderer's contribution to the orientation probe, with the mesh-local
        /// bounds resolved once instead of on every one of the nine orientation passes.</summary>
        private readonly struct GateRendererSample
        {
            internal GateRendererSample(Renderer renderer, Bounds meshBounds, bool hasMeshBounds)
            {
                Renderer = renderer;
                MeshBounds = meshBounds;
                HasMeshBounds = hasMeshBounds;
            }

            internal Renderer Renderer { get; }

            internal Bounds MeshBounds { get; }

            internal bool HasMeshBounds { get; }
        }

        private static GateRendererSample[] BuildGateRendererSamples(Renderer[] gateRenderers)
        {
            if (gateRenderers == null || gateRenderers.Length == 0)
                return Array.Empty<GateRendererSample>();

            var samples = new List<GateRendererSample>(gateRenderers.Length);
            for (int i = 0; i < gateRenderers.Length; i++)
            {
                Renderer renderer = gateRenderers[i];
                if (renderer == null)
                    continue;

                bool hasMeshBounds = TryGetRendererMeshBounds(renderer, out Bounds meshBounds);
                samples.Add(new GateRendererSample(renderer, meshBounds, hasMeshBounds));
            }

            return samples.ToArray();
        }

        private static bool TryCalculateLocalRendererBounds(
            Transform root,
            GateRendererSample[] samples,
            out Bounds localBounds)
        {
            localBounds = default;
            if (root == null || samples == null)
                return false;

            Matrix4x4 worldToRoot = root.worldToLocalMatrix;
            bool initialized = false;
            for (int i = 0; i < samples.Length; i++)
            {
                GateRendererSample sample = samples[i];
                Renderer renderer = sample.Renderer;
                if (renderer == null)
                    continue;

                if (sample.HasMeshBounds)
                {
                    Matrix4x4 rendererToRoot = worldToRoot * renderer.transform.localToWorldMatrix;
                    EncapsulateTransformedBounds(sample.MeshBounds, rendererToRoot, ref localBounds, ref initialized);
                    continue;
                }

                // No mesh-local bounds, so the world AABB has to be re-read: it changes as the render
                // root rotates between orientation probes.
                EncapsulateTransformedBounds(renderer.bounds, worldToRoot, ref localBounds, ref initialized);
            }

            return initialized;
        }

        private static bool TryGetRendererMeshBounds(Renderer renderer, out Bounds bounds)
        {
            bounds = default;
            if (renderer == null)
                return false;

            if (renderer is SkinnedMeshRenderer skinned)
            {
                bounds = skinned.localBounds;
                return bounds.size.sqrMagnitude > 0.000001f;
            }

            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            if (filter != null && filter.sharedMesh != null)
            {
                bounds = filter.sharedMesh.bounds;
                return bounds.size.sqrMagnitude > 0.000001f;
            }

            return false;
        }

        private static void EncapsulateTransformedBounds(
            Bounds sourceBounds,
            Matrix4x4 transform,
            ref Bounds targetBounds,
            ref bool initialized)
        {
            Vector3 min = sourceBounds.min;
            Vector3 max = sourceBounds.max;
            Vector3[] corners =
            {
                new Vector3(min.x, min.y, min.z),
                new Vector3(min.x, min.y, max.z),
                new Vector3(min.x, max.y, min.z),
                new Vector3(min.x, max.y, max.z),
                new Vector3(max.x, min.y, min.z),
                new Vector3(max.x, min.y, max.z),
                new Vector3(max.x, max.y, min.z),
                new Vector3(max.x, max.y, max.z),
            };

            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 point = transform.MultiplyPoint3x4(corners[i]);
                if (!initialized)
                {
                    targetBounds = new Bounds(point, Vector3.zero);
                    initialized = true;
                }
                else
                {
                    targetBounds.Encapsulate(point);
                }
            }
        }

        private static bool TryCalculateWorldRendererBounds(Renderer[] renderers, out Bounds worldBounds)
        {
            worldBounds = default;
            if (renderers == null)
                return false;

            bool initialized = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null)
                    continue;

                if (!initialized)
                {
                    worldBounds = renderer.bounds;
                    initialized = true;
                }
                else
                {
                    worldBounds.Encapsulate(renderer.bounds);
                }
            }

            return initialized;
        }

        private static string FormatVector(Vector3 value)
        {
            return $"({value.x:F2},{value.y:F2},{value.z:F2})";
        }
    }
}
