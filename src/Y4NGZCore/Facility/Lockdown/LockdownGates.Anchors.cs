using System.Collections.Generic;
using System.Linq;
using UnityEngine;

using Y4NGZCore.Diagnostics;
namespace Y4NGZCompany.Facility.Lockdown
{
    internal sealed partial class LockdownGates
    {
        private const float GateDoorClearance = 0.06f;
        private const float GateDoorRendererSearchRadius = 5.5f;
        private const float GateDoorAssemblySearchRadius = 3.75f;
        private const int GateDoorAssemblyMaxRenderers = 48;

        // The gate must sit INSIDE the frame opening without covering the frame, so the
        // opening is measured from the vanilla door LEAF geometry and then pulled in by a hair.
        private const float GateOpeningInset = 0.03f;
        // Fixed real-world panel thickness. Vanilla door leaves measure 0.135-0.153 and the
        // vanilla frame is 0.215 deep, so 0.12 reads as a thin plate and stays inside the frame.
        private const float GateDoorPanelThickness = 0.12f;
        private const float GateBlockerThickness = 0.28f;
        // The plate is a surface-mounted shutter: its back face sits this far in front of the
        // furthest door-side protrusion inside the opening. The vanilla facility leaf carries
        // separate handle meshes reaching 0.12-0.17 m from the leaf centre (mineshaft is the
        // deepest), so a plate centred closer to the leaf would have the handles poking through it.
        private const float GateHandleClearance = 0.02f;
        // Front extent assumed when nothing in the door assembly could be measured: covers the
        // deepest vanilla handle (mineshaft, 0.165 m) with a little to spare.
        private const float GateFallbackFrontExtent = 0.17f;

        // Fallbacks for when leaf geometry cannot be measured. Measured against the three
        // vanilla interiors:
        //   fire exit     1.512 W x 3.236-3.414 H (width identical across all 8 host prefabs)
        //   main entrance 2.750-3.355 W x 3.068-3.525 H
        private const float GateMainOpeningFallbackWidth = 2.98f;
        private const float GateMainOpeningFallbackHeight = 3.07f;
        private const float GateFireOpeningFallbackWidth = 1.51f;
        private const float GateFireOpeningFallbackHeight = 3.28f;

        // Clamps that keep a mismeasured door from producing an absurd gate. Wide enough to
        // cover every measured vanilla opening with headroom, tight enough to catch nonsense.
        private const float GateOpeningMinWidth = 1.1f;
        private const float GateOpeningMaxWidth = 4.6f;
        private const float GateOpeningMinHeight = 1.9f;
        private const float GateOpeningMaxHeight = 5f;

        internal static List<EntranceTeleport> FindInteriorEntrances()
        {
            return FindAllEntrances()
                .Where(entrance => entrance != null && !entrance.isEntranceToBuilding)
                .OrderBy(entrance => entrance.entranceId)
                .ToList();
        }

        // Left unsliced deliberately. EntranceTeleport is a handful of scene objects, and
        // every caller is a transition (gate preparation, lockdown hide/restore, speaker setup)
        // gated behind GatePrepareRetryInterval or a one-shot state change - never a per-frame path.
        private static List<EntranceTeleport> FindAllEntrances()
        {
            return FindObjectsByType<EntranceTeleport>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(entrance => entrance != null)
                .OrderBy(entrance => entrance.entranceId)
                .ThenBy(entrance => entrance.isEntranceToBuilding ? 1 : 0)
                .ToList();
        }

        private static bool TryCreateEntranceGateAnchor(
            EntranceTeleport entrance,
            IReadOnlyDictionary<int, EntranceDoorRendererMatch> rendererMatches,
            out GateAnchor anchor)
        {
            anchor = default;
            if (entrance == null)
                return false;

            // Entrance ID 0 is the main entrance contract even when a custom interior does not
            // carry the vanilla InsideEntranceDoor tag.
            GateDoorClass doorClass = entrance.entranceId == 0
                ? GateDoorClass.MainEntrance
                : GateDoorClass.FireExit;
            string endpointSide = entrance.isEntranceToBuilding ? "exterior" : "interior";

            if (doorClass == GateDoorClass.MainEntrance
                && !entrance.isEntranceToBuilding
                && TryGetTaggedMainDoorAnchor(entrance, endpointSide, out anchor))
            {
                return true;
            }

            if (TryGetVisibleEntranceDoorAnchor(entrance, doorClass, endpointSide, rendererMatches, out anchor))
            {
                return true;
            }

            Transform endpoint = entrance.entrancePoint != null ? entrance.entrancePoint : entrance.transform;
            if (endpoint == null)
            {
                if (LogGate.Once("Y4NGZCore.Lockdown.anchorEndpointMissing"))
                {
                    Log?.LogWarning(
                        $"[{Tag}] Containment lockdown entrance {entrance.entranceId} has no endpoint transform; that entrance gets no visible gate " +
                        "this round; check the interior's EntranceTeleport.");
                }
                return false;
            }

            Quaternion rotation = Quaternion.Euler(0f, endpoint.eulerAngles.y, 0f);
            Vector3 forward = rotation * Vector3.forward;
            GetFallbackOpeningSize(doorClass, out float width, out float height);
            Vector3 closedPosition = endpoint.position + forward * GateDoorClearance + Vector3.up * (height * 0.5f);
            string provenance = doorClass == GateDoorClass.MainEntrance
                ? "fixed-main-fallback"
                : "fixed-fire-exit-fallback";
            anchor = new GateAnchor(
                closedPosition,
                rotation,
                width,
                height,
                doorClass,
                openingMeasured: false,
                entrance.entranceId,
                endpointSide,
                provenance);
            return true;
        }

        private static bool TryGetTaggedMainDoorAnchor(
            EntranceTeleport entrance,
            string endpointSide,
            out GateAnchor anchor)
        {
            anchor = default;
            // No tagged door (a custom interior) or one too far from this endpoint: the caller
            // falls through to the renderer census and then the fixed anchor.
            GameObject door = GameObject.FindGameObjectWithTag("InsideEntranceDoor");
            if (door == null)
                return false;

            Bounds bounds = CalculateBounds(door);
            Vector3 entrancePosition = GetEntrancePosition(entrance);
            if (HorizontalDistance(bounds.center, entrancePosition) > GateDoorRendererSearchRadius)
                return false;

            Vector3 forward = ResolveDoorForward(bounds, door.transform, entrance);
            GateOpening opening = ResolveGateOpening(
                door.transform,
                forward,
                bounds,
                GateDoorClass.MainEntrance,
                entrancePosition);
            anchor = new GateAnchor(
                opening.Center + forward * ResolveGateStandoff(opening.FrontExtent),
                Quaternion.LookRotation(forward, Vector3.up),
                opening.Width,
                opening.Height,
                GateDoorClass.MainEntrance,
                opening.Measured,
                entrance.entranceId,
                endpointSide,
                opening.Provenance);
            return true;
        }

        private static bool TryGetVisibleEntranceDoorAnchor(
            EntranceTeleport entrance,
            GateDoorClass doorClass,
            string endpointSide,
            IReadOnlyDictionary<int, EntranceDoorRendererMatch> rendererMatches,
            out GateAnchor anchor)
        {
            anchor = default;
            if (entrance == null)
                return false;

            // The census built by PrepareLockdownGatesOverFrames is the only source of door
            // renderers. Without it there is nothing to resolve; a fallback would re-scan every
            // Renderer in the scene on this one frame.
            if (rendererMatches == null ||
                !rendererMatches.TryGetValue(entrance.GetInstanceID(), out EntranceDoorRendererMatch match) ||
                match.Renderer == null)
            {
                return false;
            }

            Renderer renderer = match.Renderer;
            Bounds bounds = match.Bounds;

            Vector3 forward = ResolveDoorForward(bounds, renderer != null ? renderer.transform : null, entrance);
            Quaternion rotation = Quaternion.LookRotation(forward, Vector3.up);

            Vector3 entrancePosition = GetEntrancePosition(entrance);
            Transform doorRoot = ResolveDoorAssemblyRoot(
                renderer != null ? renderer.transform : null,
                entrancePosition);
            GateOpening opening = ResolveGateOpening(
                doorRoot,
                forward,
                bounds,
                doorClass,
                entrancePosition);
            Vector3 closedPosition = opening.Center + forward * ResolveGateStandoff(opening.FrontExtent);

            anchor = new GateAnchor(
                closedPosition,
                rotation,
                opening.Width,
                opening.Height,
                doorClass,
                opening.Measured,
                entrance.entranceId,
                endpointSide,
                opening.Provenance);
            return true;
        }

        /// <summary>
        /// Distance from the opening centre to the gate root along the door's forward axis. The
        /// plate's back face lands <see cref="GateHandleClearance"/> in front of the furthest
        /// door-side surface inside the opening (leaf, handle, push bar), so nothing on the vanilla
        /// door can intersect the shutter. The frame is deliberately not part of the extent: it is
        /// wider than the opening and never inside the plate's footprint.
        /// </summary>
        private static float ResolveGateStandoff(float frontExtent)
        {
            float extent = frontExtent > 0.001f ? frontExtent : GateFallbackFrontExtent;
            return extent + GateHandleClearance + GateDoorPanelThickness * 0.5f;
        }

        /// <summary>
        /// Furthest reach along <paramref name="forward"/> (from the opening centre) of any door
        /// assembly renderer that sits inside the opening footprint. Handles are separate child
        /// meshes on the vanilla facility door, so the leaf bounds alone under-report the depth.
        /// </summary>
        private static float MeasureDoorFrontExtent(
            Renderer[] renderers,
            Bounds opening,
            Vector3 forward,
            Vector3 right)
        {
            float extent = AxisSpan(opening, forward) * 0.5f;
            if (renderers == null)
                return extent;

            float halfWidth = AxisSpan(opening, right) * 0.5f;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || renderer.transform == null)
                    continue;
                if (!TryGetRendererMeshBounds(renderer, out Bounds meshBounds))
                    continue;

                Bounds world = default;
                bool initialized = false;
                EncapsulateTransformedBounds(meshBounds, renderer.transform.localToWorldMatrix, ref world, ref initialized);
                if (!initialized || !FitsInsideOpening(world, opening, right, halfWidth))
                    continue;

                extent = Mathf.Max(extent, MaxExtentAlongAxis(world, opening.center, forward));
            }

            return extent;
        }

        /// <summary>
        /// True for renderers whose bounds sit within the opening's lateral and vertical span
        /// (plus a small margin). Frames, header lights and walls are wider or taller than the
        /// opening and fall out; leaves and handles stay in.
        /// </summary>
        private static bool FitsInsideOpening(Bounds candidate, Bounds opening, Vector3 right, float halfWidth)
        {
            const float margin = 0.06f;
            const float sizeMargin = 0.12f;
            float lateral = Mathf.Abs(Vector3.Dot(candidate.center - opening.center, right));
            if (lateral > halfWidth + margin)
                return false;
            if (candidate.max.y < opening.min.y - margin || candidate.min.y > opening.max.y + margin)
                return false;
            if (AxisSpan(candidate, right) > AxisSpan(opening, right) + sizeMargin)
                return false;
            return candidate.size.y <= opening.size.y + sizeMargin;
        }

        private static float MaxExtentAlongAxis(Bounds bounds, Vector3 origin, Vector3 axis)
        {
            Vector3 min = bounds.min;
            Vector3 max = bounds.max;
            float best = float.NegativeInfinity;
            for (int corner = 0; corner < 8; corner++)
            {
                var point = new Vector3(
                    (corner & 1) == 0 ? min.x : max.x,
                    (corner & 2) == 0 ? min.y : max.y,
                    (corner & 4) == 0 ? min.z : max.z);
                best = Mathf.Max(best, Vector3.Dot(point - origin, axis));
            }

            return best;
        }

        private static void AccumulateEntranceDoorRendererMatches(
            Renderer renderer,
            List<EntranceTeleport> entrances,
            Dictionary<int, EntranceDoorRendererMatch> matches)
        {
            if (renderer == null ||
                !renderer.enabled ||
                renderer.transform == null ||
                renderer.gameObject == null ||
                !renderer.gameObject.activeInHierarchy ||
                entrances == null ||
                matches == null)
            {
                return;
            }

            Bounds bounds = renderer.bounds;

            string descriptor = null;
            for (int i = 0; i < entrances.Count; i++)
            {
                EntranceTeleport entrance = entrances[i];
                if (entrance == null)
                    continue;

                Vector3 entrancePosition = GetEntrancePosition(entrance);
                if (!TryScoreEntranceDoorBounds(bounds, descriptor, entrancePosition, out float score))
                    continue;

                if (descriptor == null)
                {
                    descriptor = GetRendererDescriptor(renderer);
                    if (descriptor.Contains("lgu_containmentlockdowngate") ||
                        descriptor.Contains("containmentlockdownbars"))
                    {
                        return;
                    }

                    if (!TryScoreEntranceDoorBounds(bounds, descriptor, entrancePosition, out score))
                        continue;
                }

                int key = entrance.GetInstanceID();
                if (matches.TryGetValue(key, out EntranceDoorRendererMatch existing) &&
                    existing.Score >= score)
                {
                    continue;
                }

                matches[key] = new EntranceDoorRendererMatch(renderer, bounds, score);
            }
        }

        private static bool TryScoreEntranceDoorBounds(
            Bounds bounds,
            string descriptor,
            Vector3 entrancePosition,
            out float score)
        {
            score = 0f;
            float height = bounds.size.y;
            float horizontalSpan = Mathf.Max(bounds.size.x, bounds.size.z);
            float horizontalThinness = Mathf.Min(bounds.size.x, bounds.size.z);
            float horizontalDistance = HorizontalDistance(bounds.center, entrancePosition);
            float expectedCenterHeight = entrancePosition.y + 1.55f;
            if (horizontalDistance > GateDoorRendererSearchRadius ||
                Mathf.Abs(bounds.center.y - expectedCenterHeight) > 3.25f ||
                height < 1.55f ||
                height > 5.4f ||
                horizontalSpan < 0.65f ||
                horizontalSpan > 4.8f ||
                horizontalThinness > 2.2f)
            {
                return false;
            }

            if (descriptor == null)
                return true;

            {
                if (descriptor.Contains("door"))
                    score += 8f;
                if (descriptor.Contains("fire"))
                    score += 5f;
                if (descriptor.Contains("exit"))
                    score += 5f;
                if (descriptor.Contains("entrance"))
                    score += 3f;
                if (descriptor.Contains("frame"))
                    score += 1.5f;
            }

            score -= horizontalDistance * 1.35f;
            score -= Mathf.Abs(height - 2.8f) * 0.45f;
            score -= Mathf.Max(0f, horizontalSpan - 2.6f) * 1.4f;
            score -= horizontalThinness * 0.25f;
            return score > -6f;
        }

        private static string GetRendererDescriptor(Renderer renderer)
        {
            if (renderer == null)
                return string.Empty;

            return (
                renderer.name + " " +
                (renderer.gameObject != null ? renderer.gameObject.name : string.Empty) + " " +
                GetHierarchyNames(renderer.transform, 4)).ToLowerInvariant();
        }

        private static string GetHierarchyNames(Transform transform, int maxParents)
        {
            if (transform == null)
                return string.Empty;

            string names = string.Empty;
            Transform current = transform;
            int count = 0;
            while (current != null && count <= maxParents)
            {
                names += current.name + " ";
                current = current.parent;
                count++;
            }

            return names;
        }

        /// <summary>
        /// The door's facing axis. Prefers the transform's own forward, but corrects it to the
        /// geometry's thin horizontal axis when the door is clearly planar — mineshaft reuses the
        /// facility entrance doors at a different yaw, so neither signal alone is reliable.
        /// </summary>
        private static Vector3 ResolveDoorForward(Bounds bounds, Transform rendererTransform, EntranceTeleport entrance)
        {
            Vector3 forward = FlattenForward(rendererTransform);
            float horizontalX = Mathf.Abs(bounds.size.x);
            float horizontalZ = Mathf.Abs(bounds.size.z);
            float largestHorizontal = Mathf.Max(horizontalX, horizontalZ);
            float smallestHorizontal = Mathf.Min(horizontalX, horizontalZ);
            if (largestHorizontal > 0.001f && smallestHorizontal / largestHorizontal < 0.55f)
                forward = horizontalX <= horizontalZ ? Vector3.right : Vector3.forward;

            Vector3 entrancePosition = GetEntrancePosition(entrance);
            Vector3 doorToEntrance = entrancePosition - bounds.center;
            doorToEntrance.y = 0f;
            if (doorToEntrance.sqrMagnitude > 0.001f && Vector3.Dot(forward, doorToEntrance) < 0f)
                forward = -forward;

            if (forward.sqrMagnitude < 0.001f)
                forward = FlattenForward(entrance != null ? entrance.transform : null);

            return forward.normalized;
        }

        private static float GetDoorBoundsWidth(Bounds bounds, Vector3 forward)
        {
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            if (right.sqrMagnitude < 0.001f)
                right = Vector3.right;

            return Mathf.Abs(right.x) * bounds.size.x + Mathf.Abs(right.z) * bounds.size.z;
        }

        // A vanilla door leaf fills the frame opening; the frame, hinges, backing sprite and
        // surrounding wall do not. Names/materials that positively identify a leaf across the
        // three vanilla interiors: DoorMesh (facility + mineshaft), FancyDoor (manor),
        // ClosetRedDoor (every fire exit host).
        private static readonly string[] GateDoorLeafHints =
        {
            "doormesh", "fancydoor", "closetreddoor", "doorleaf"
        };

        private static readonly string[] GateDoorLeafRejects =
        {
            "frame", "hinge", "light", "radar", "sprite", "map", "railing", "wall", "plane", "button"
        };

        /// <summary>
        /// Measures the frame OPENING from the vanilla door-leaf geometry under
        /// <paramref name="doorRoot"/>. The leaves fill the opening, so their combined span is the
        /// gate size. The whole-object AABB is NOT, because it includes the frame.
        /// </summary>
        private static bool TryMeasureDoorOpening(
            Transform doorRoot,
            Vector3 forward,
            Vector3 entrancePosition,
            out GateOpening opening)
        {
            opening = default;
            if (doorRoot == null)
                return false;

            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            if (right.sqrMagnitude < 0.001f)
                right = Vector3.right;

            Renderer[] renderers = doorRoot.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0 || renderers.Length > GateDoorAssemblyMaxRenderers)
                return false;

            Bounds combined = default;
            bool initialized = false;
            int leafCount = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (!TryGetDoorLeafWorldBounds(renderer, doorRoot, out Bounds leaf))
                    continue;
                if (HorizontalDistance(leaf.center, entrancePosition) > GateDoorAssemblySearchRadius)
                    continue;

                if (!initialized)
                {
                    combined = leaf;
                    initialized = true;
                }
                else
                {
                    combined.Encapsulate(leaf);
                }

                leafCount++;
            }

            if (!initialized || leafCount == 0)
                return false;

            float width = AxisSpan(combined, right) - GateOpeningInset * 2f;
            float height = combined.size.y - GateOpeningInset * 2f;
            if (width < GateOpeningMinWidth || width > GateOpeningMaxWidth)
                return false;
            if (height < GateOpeningMinHeight || height > GateOpeningMaxHeight)
                return false;

            float frontExtent = MeasureDoorFrontExtent(renderers, combined, forward, right);
            opening = new GateOpening(width, height, combined.center, "door-assembly", frontExtent);
            return true;
        }

        private static bool TryResolveValidatedRendererOpening(
            Bounds bounds,
            Vector3 forward,
            out GateOpening opening)
        {
            opening = default;
            float width = GetDoorBoundsWidth(bounds, forward) - GateOpeningInset * 2f;
            float height = bounds.size.y - GateOpeningInset * 2f;
            float depth = AxisSpan(bounds, forward);
            if (width < GateOpeningMinWidth || width > GateOpeningMaxWidth)
                return false;
            if (height < GateOpeningMinHeight || height > GateOpeningMaxHeight)
                return false;
            if (depth <= 0f || depth > 1.4f)
                return false;

            // A scored renderer may be the leaf alone (handles are separate meshes) or the whole
            // assembly; never trust it to be shallower than the deepest vanilla handle.
            float frontExtent = Mathf.Max(depth * 0.5f, GateFallbackFrontExtent);
            opening = new GateOpening(width, height, bounds.center, "validated-renderer-bounds", frontExtent);
            return true;
        }

        private static bool TryGetDoorLeafWorldBounds(Renderer renderer, Transform doorRoot, out Bounds bounds)
        {
            bounds = default;
            if (renderer == null || renderer.transform == null)
                return false;

            if (!TryGetRendererMeshBounds(renderer, out Bounds meshBounds))
                return false;

            string descriptor = GetDoorLeafDescriptor(renderer, doorRoot);
            bool hinted = ContainsAnyToken(descriptor, GateDoorLeafHints);
            if (!hinted && ContainsAnyToken(descriptor, GateDoorLeafRejects))
                return false;

            bool initialized = false;
            EncapsulateTransformedBounds(meshBounds, renderer.transform.localToWorldMatrix, ref bounds, ref initialized);
            if (!initialized)
                return false;

            Vector3 size = bounds.size;
            if (size.y < 1.5f || size.y > 5.2f)
                return false;

            float horizontalMax = Mathf.Max(size.x, size.z);
            float horizontalMin = Mathf.Min(size.x, size.z);
            if (horizontalMax < 0.5f || horizontalMax > 3.2f)
                return false;
            if (horizontalMin > 0.6f)
                return false;

            return true;
        }

        private static string GetDoorLeafDescriptor(Renderer renderer, Transform doorRoot)
        {
            string names = renderer.name + " ";
            Transform current = renderer.transform;
            int guard = 0;
            while (current != null && guard++ < 5)
            {
                names += current.name + " ";
                if (current == doorRoot)
                    break;

                current = current.parent;
            }

            Material[] materials = renderer.sharedMaterials;
            if (materials != null)
            {
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] != null)
                        names += materials[i].name + " ";
                }
            }

            return names.ToLowerInvariant();
        }

        private static bool ContainsAnyToken(string descriptor, string[] tokens)
        {
            for (int i = 0; i < tokens.Length; i++)
            {
                if (descriptor.Contains(tokens[i]))
                    return true;
            }

            return false;
        }

        private static float AxisSpan(Bounds bounds, Vector3 axis)
        {
            return Mathf.Abs(axis.x) * bounds.size.x
                + Mathf.Abs(axis.y) * bounds.size.y
                + Mathf.Abs(axis.z) * bounds.size.z;
        }

        /// <summary>
        /// The opening for a door, measured from its leaves when possible and otherwise taken from
        /// the per-class constants. There is no per-interior size table:
        /// leaf measurement is one rule that adapts on its own, and the constants are the floor.
        /// </summary>
        private static GateOpening ResolveGateOpening(
            Transform doorRoot,
            Vector3 forward,
            Bounds fallbackBounds,
            GateDoorClass doorClass,
            Vector3 entrancePosition)
        {
            if (TryMeasureDoorOpening(doorRoot, forward, entrancePosition, out GateOpening measured))
                return measured;

            if (TryResolveValidatedRendererOpening(fallbackBounds, forward, out GateOpening rendererOpening))
                return rendererOpening;

            GetFallbackOpeningSize(doorClass, out float width, out float height);
            Vector3 center = fallbackBounds.size.sqrMagnitude > 0.0001f
                ? new Vector3(fallbackBounds.center.x, fallbackBounds.min.y + height * 0.5f, fallbackBounds.center.z)
                : entrancePosition + Vector3.up * (height * 0.5f);
            string provenance = doorClass == GateDoorClass.MainEntrance
                ? "fixed-main-fallback"
                : "fixed-fire-exit-fallback";
            return new GateOpening(width, height, center, provenance, GateFallbackFrontExtent);
        }

        private static void GetFallbackOpeningSize(GateDoorClass doorClass, out float width, out float height)
        {
            if (doorClass == GateDoorClass.MainEntrance)
            {
                width = GateMainOpeningFallbackWidth;
                height = GateMainOpeningFallbackHeight;
                return;
            }

            width = GateFireOpeningFallbackWidth;
            height = GateFireOpeningFallbackHeight;
        }

        /// <summary>
        /// Walks a bounded number of ancestors from a scored renderer while the subtree remains a
        /// small, nearby assembly. This includes sibling leaves on custom double doors without
        /// accidentally measuring an entire room or dungeon tile.
        /// </summary>
        private static Transform ResolveDoorAssemblyRoot(
            Transform rendererTransform,
            Vector3 entrancePosition)
        {
            if (rendererTransform == null)
                return null;

            Transform best = rendererTransform;
            Transform current = rendererTransform;
            int guard = 0;
            while (current.parent != null && guard++ < 5)
            {
                Transform candidate = current.parent;
                Renderer[] renderers = candidate.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0 || renderers.Length > GateDoorAssemblyMaxRenderers)
                    break;

                bool hasNearbyRenderer = false;
                for (int i = 0; i < renderers.Length; i++)
                {
                    Renderer renderer = renderers[i];
                    if (renderer != null
                        && HorizontalDistance(renderer.bounds.center, entrancePosition) <= GateDoorAssemblySearchRadius)
                    {
                        hasNearbyRenderer = true;
                        break;
                    }
                }
                if (!hasNearbyRenderer)
                    break;

                best = candidate;
                current = candidate;
            }

            return best;
        }

        private static Vector3 GetEntrancePosition(EntranceTeleport entrance)
        {
            if (entrance == null)
                return Vector3.zero;

            return entrance.entrancePoint != null ? entrance.entrancePoint.position : entrance.transform.position;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static Vector3 FlattenForward(Transform transform)
        {
            Vector3 forward = transform != null ? transform.forward : Vector3.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.forward;
            return forward.normalized;
        }

        private static Bounds CalculateBounds(GameObject obj)
        {
            var renderers = obj.GetComponentsInChildren<Renderer>(true);
            if (renderers != null && renderers.Length > 0)
            {
                Bounds bounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++)
                {
                    if (renderers[i] != null)
                        bounds.Encapsulate(renderers[i].bounds);
                }

                return bounds;
            }

            var colliders = obj.GetComponentsInChildren<Collider>(true);
            if (colliders != null && colliders.Length > 0)
            {
                Bounds bounds = colliders[0].bounds;
                for (int i = 1; i < colliders.Length; i++)
                {
                    if (colliders[i] != null)
                        bounds.Encapsulate(colliders[i].bounds);
                }

                return bounds;
            }

            return new Bounds(obj.transform.position + Vector3.up * 1.6f, new Vector3(3.4f, 3.4f, 0.5f));
        }
    }
}
