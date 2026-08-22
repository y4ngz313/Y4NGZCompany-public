using System;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Power;

namespace Y4NGZCompany.ShipSystems.Fuel
{
    internal static class FuelSourceSpawner
    {
        private const string PrefabName = "LGUShipSystems_FuelSource";
        private const float SpawnRetryIntervalSeconds = 2f;
        private const float PreferredDistanceFromShip = 34f;
        private const float PlacementRayStartHeight = 22f;
        private const float PlacementRayDistance = 80f;
        private const float FlatGroundHeightDelta = 0.08f;
        private const float MinimumGroundNormalY = 0.70f;
        private const float PreferredGroundNormalY = 0.94f;
        private const float TerrainPlatformTopLocalY = 0f;
        private const float TerrainPlatformMinHeight = 0.35f;
        private const float TerrainPlatformBuriedSkirt = 0.35f;
        private const float TerrainPlatformMaxHeight = 2.75f;
        // Internal: FuelSourceController's post-spawn ground reconciliation probes the
        // same base footprint corners.
        internal const float TerrainPlatformWidth = 7.4f;
        internal const float TerrainPlatformDepth = 4.9f;
        private const string SolidColliderLayerName = "Room";
        private const string SolidColliderLayerFallbackName = "Colliders";
        private const int SolidColliderLayerFallback = 8;
        // Can root ground point placing the filler cap under the nozzle mouth at
        // rig-local (0.4218, 0.5252, -3.3634); cap local offset (0.1124, 0.0669) in the
        // corrected (upright -90X + re-centered) item space with yaw 0.
        private static readonly Vector3 PumpSnapLocalPosition = new Vector3(0.3194f, 0f, -3.4303f);
        private static readonly Vector3[] GroundSampleOffsets = BuildGroundSampleOffsets();

        private static Vector3[] BuildGroundSampleOffsets()
        {
            float halfWidth = TerrainPlatformWidth * 0.5f - 0.15f;
            float halfDepth = TerrainPlatformDepth * 0.5f - 0.15f;
            float innerWidth = halfWidth * 0.5f;
            float innerDepth = halfDepth * 0.5f;
            return new[]
            {
                Vector3.zero,
                new Vector3(halfWidth, 0f, halfDepth),
                new Vector3(halfWidth, 0f, -halfDepth),
                new Vector3(-halfWidth, 0f, halfDepth),
                new Vector3(-halfWidth, 0f, -halfDepth),
                new Vector3(halfWidth, 0f, 0f),
                new Vector3(-halfWidth, 0f, 0f),
                new Vector3(0f, 0f, halfDepth),
                new Vector3(0f, 0f, -halfDepth),
                new Vector3(innerWidth, 0f, innerDepth),
                new Vector3(innerWidth, 0f, -innerDepth),
                new Vector3(-innerWidth, 0f, innerDepth),
                new Vector3(-innerWidth, 0f, -innerDepth),
            };
        }

        private static GameObject _prefab;
        private static int _spawnedLevelId = int.MinValue;
        private static int _lastNoSourceLogLevelId = int.MinValue;
        private static float _nextRetryAt;
        private static NetworkObject _spawnedSource;

        internal static void EnsureRegistered()
        {
            if (_prefab == null)
                _prefab = BuildPrefab();
            FuelRuntimeUtility.RegisterNetworkPrefab(_prefab);
        }

        internal static void Tick()
        {
            if (Time.time < _nextRetryAt)
                return;

            _nextRetryAt = Time.time + SpawnRetryIntervalSeconds;
            TrySpawnCurrentLevelSource(logSkipped: false);
        }

        internal static bool TrySpawnCurrentLevelSource(bool logSkipped = true)
        {
            EnsureRegistered();
            if (_prefab == null)
                return false;
            if (!ShipSystemsController.IsFuelSystemEnabled())
                return false;

            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || !manager.IsServer)
                return false;

            StartOfRound start = StartOfRound.Instance;
            SelectableLevel level = start?.currentLevel;
            if (start == null || level == null || !start.shipHasLanded || start.inShipPhase)
                return false;
            if (HasSpawnedForLevel(level))
                return true;
            if (ShipSystemsController.Instance == null)
                return false;
            if (!ShipSystemsController.Instance.CurrentLevelHasFuelSource())
            {
                if (logSkipped && _lastNoSourceLogLevelId != level.levelID)
                {
                    _lastNoSourceLogLevelId = level.levelID;
                    int routeCount = FuelRouteConstellationIndexCache.GetKnownRouteIndexesOrFallback(start.levels).Length;
                    ShipSystemsBootstrap.Log?.LogInfo($"[LGUShipSystems.Fuel] Source assignment check failed: moon={level.PlanetName}, route={start.currentLevelID}, levelId={level.levelID}, cachedRouteCount={routeCount}.");
                    ShipSystemsBootstrap.Log?.LogInfo($"[LGUShipSystems.Fuel] Landing check found no oil refinery assignment for {level.PlanetName} (route={start.currentLevelID}, levelId={level.levelID}).");
                }
                return false;
            }

            RefineryPlacement placement = PickSourcePlacement(start);
            GameObject instance = UnityEngine.Object.Instantiate(_prefab, placement.Position, placement.Rotation);
            instance.SetActive(true);
            FuelSourceController source = instance.GetComponent<FuelSourceController>();
            NetworkObject network = instance.GetComponent<NetworkObject>();
            if (network == null || source == null)
            {
                ShipSystemsBootstrap.Log?.LogWarning("[LGUShipSystems.Fuel] Oil refinery prefab was missing its NetworkObject or FuelSourceController; spawn aborted.");
                UnityEngine.Object.Destroy(instance);
                return false;
            }

            try
            {
                network.Spawn();
            }
            catch (Exception ex)
            {
                ShipSystemsBootstrap.Log?.LogWarning($"[LGUShipSystems.Fuel] Oil refinery NetworkObject spawn failed at {placement.Position}: {ex}");
                UnityEngine.Object.Destroy(instance);
                return false;
            }
            source.Initialize(ShipFuelConfig.SourceFillCount);
            source.ConfigureTerrainPlatform(placement.PlatformHeight);
            _spawnedSource = network;
            _spawnedLevelId = level.levelID;
            ShipSystemsBootstrap.Log?.LogInfo($"[LGUShipSystems.Fuel] Spawned oil refinery on {level.PlanetName} at {placement.Position} (groundDelta={placement.GroundHeightDelta:0.00}, platformHeight={placement.PlatformHeight:0.00}, flat={placement.IsFlatEnough}, groundMask={GetGroundRaycastMask()}).");
            return true;
        }

        internal static void ClearRoundSource()
        {
            _spawnedLevelId = int.MinValue;
            _lastNoSourceLogLevelId = int.MinValue;
            _nextRetryAt = 0f;
            _spawnedSource = null;
        }

        private static bool HasSpawnedForLevel(SelectableLevel level)
        {
            return level != null && _spawnedSource != null && _spawnedSource.IsSpawned && _spawnedLevelId == level.levelID;
        }

        private static GameObject BuildPrefab()
        {
            GameObject root = new GameObject(PrefabName);
            root.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(root);
            root.hideFlags = HideFlags.HideAndDontSave;
            root.layer = GetSolidColliderLayer();
            FuelRuntimeUtility.SetTagSafe(root, "InteractTrigger");

            NetworkObject networkObject = root.AddComponent<NetworkObject>();
            networkObject.SynchronizeTransform = true;
            networkObject.SceneMigrationSynchronization = true;
            networkObject.SpawnWithObservers = true;
            networkObject.DontDestroyWithOwner = true;
            FuelRuntimeUtility.AssignStableNetworkHash(networkObject, PrefabName);

            GameObject visual = FuelRefineryAssetLoader.TryInstantiateRefineryVisual(root.transform);
            bool usingFallbackVisual = visual == null;
            if (usingFallbackVisual)
                BuildFallbackVisual(root.transform);

            Material platformMaterial = CreateMaterial("LGUShipSystems_RefineryTerrainPlatform", new Color(0.33f, 0.32f, 0.29f, 1f), 0.04f, 0.12f);
            GameObject terrainPlatform = CreatePrimitive(
                PrimitiveType.Cube,
                "RefineryTerrainPlatform",
                root.transform,
                new Vector3(0f, TerrainPlatformTopLocalY - TerrainPlatformMinHeight * 0.5f, 0f),
                new Vector3(TerrainPlatformWidth, TerrainPlatformMinHeight, TerrainPlatformDepth),
                platformMaterial,
                keepCollider: true);
            terrainPlatform.layer = GetSolidColliderLayer();
            terrainPlatform.SetActive(false);

            // Walk collision comes from the authored prefab's tight box
            // colliders; only the fallback visual needs runtime primitives.
            if (usingFallbackVisual)
                BuildFallbackColliders(root.transform);

            GameObject snapPoint = new GameObject("PumpSnapPoint");
            snapPoint.transform.SetParent(root.transform, false);
            snapPoint.transform.localPosition = PumpSnapLocalPosition;
            snapPoint.transform.localRotation = Quaternion.identity;
            snapPoint.transform.localScale = Vector3.one;

            GameObject triggerObject = new GameObject("PumpHookupTrigger");
            triggerObject.transform.SetParent(root.transform, false);
            triggerObject.transform.localPosition = PumpSnapLocalPosition;
            triggerObject.layer = FuelRuntimeUtility.InteractLayer;
            FuelRuntimeUtility.SetTagSafe(triggerObject, "InteractTrigger");
            BoxCollider triggerCollider = triggerObject.AddComponent<BoxCollider>();
            triggerCollider.isTrigger = true;
            triggerCollider.size = new Vector3(2.2f, 1.8f, 2.2f);
            triggerObject.AddComponent<InteractTrigger>();

            FuelRuntimeUtility.AddScanNode(root.transform, "ScanNode", "Oil Refinery", "drop fuel pump here", Vector3.up * 2.4f, new Vector3(7.0f, 3.0f, 5.0f));
            ApplySolidColliderLayers(root.transform);
            root.AddComponent<FuelSourceController>();
            return root;
        }

        private static void BuildFallbackVisual(Transform root)
        {
            Material darkMetal = CreateMaterial("LGUShipSystems_RefineryFallbackDark", new Color(0.12f, 0.11f, 0.10f, 1f), 0.45f, 0.24f);
            Material yellow = CreateMaterial("LGUShipSystems_RefineryFallbackCounterweight", new Color(0.88f, 0.58f, 0.12f, 1f), 0.25f, 0.28f);
            Material concrete = CreateMaterial("LGUShipSystems_RefineryFallbackBase", new Color(0.52f, 0.50f, 0.46f, 1f), 0.05f, 0.16f);

            CreatePrimitive(PrimitiveType.Cube, "RefineryFallbackBase", root, new Vector3(0f, 0.15f, 0f), new Vector3(6.4f, 0.30f, 3.6f), concrete);
            CreatePrimitive(PrimitiveType.Cube, "RefineryFallbackTowerA", root, new Vector3(-1.7f, 1.7f, 0.9f), new Vector3(0.18f, 3.2f, 0.18f), darkMetal).transform.localRotation = Quaternion.Euler(0f, 0f, -14f);
            CreatePrimitive(PrimitiveType.Cube, "RefineryFallbackTowerB", root, new Vector3(1.6f, 1.7f, 0.9f), new Vector3(0.18f, 3.2f, 0.18f), darkMetal).transform.localRotation = Quaternion.Euler(0f, 0f, 14f);
            CreatePrimitive(PrimitiveType.Cube, "RefineryFallbackBeam", root, new Vector3(0f, 3.25f, -0.35f), new Vector3(4.8f, 0.22f, 0.34f), darkMetal).transform.localRotation = Quaternion.Euler(0f, 0f, -8f);
            CreatePrimitive(PrimitiveType.Sphere, "RefineryFallbackCounterweight", root, new Vector3(-1.15f, 1.4f, -0.85f), new Vector3(1.15f, 1.15f, 0.22f), yellow);
            CreatePrimitive(PrimitiveType.Cylinder, "RefineryFallbackHookPipe", root, PumpSnapLocalPosition + Vector3.up * 0.8f, new Vector3(0.08f, 0.85f, 0.08f), darkMetal);
        }

        private static void BuildFallbackColliders(Transform root)
        {
            CreateBoxColliderChild(root, "RefineryFallbackBaseCollider", new Vector3(0f, 0.15f, 0f), new Vector3(6.4f, 0.3f, 3.6f));
            CreateBoxColliderChild(root, "RefineryFallbackTowerACollider", new Vector3(-1.7f, 1.7f, 0.9f), new Vector3(0.35f, 3.2f, 0.35f));
            CreateBoxColliderChild(root, "RefineryFallbackTowerBCollider", new Vector3(1.6f, 1.7f, 0.9f), new Vector3(0.35f, 3.2f, 0.35f));
        }

        private static BoxCollider CreateBoxColliderChild(Transform parent, string name, Vector3 localPosition, Vector3 size)
        {
            GameObject colliderObject = new GameObject(name);
            colliderObject.transform.SetParent(parent, false);
            colliderObject.transform.localPosition = localPosition;
            colliderObject.transform.localRotation = Quaternion.identity;
            colliderObject.transform.localScale = Vector3.one;
            colliderObject.layer = GetSolidColliderLayer();

            BoxCollider collider = colliderObject.AddComponent<BoxCollider>();
            collider.isTrigger = false;
            collider.center = Vector3.zero;
            collider.size = size;
            return collider;
        }

        private static void ApplySolidColliderLayers(Transform root)
        {
            int solidLayer = GetSolidColliderLayer();
            Collider[] colliders = root != null ? root.GetComponentsInChildren<Collider>(true) : Array.Empty<Collider>();
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider collider = colliders[i];
                if (collider != null && !collider.isTrigger)
                    collider.gameObject.layer = solidLayer;
            }
        }

        private static int GetSolidColliderLayer()
        {
            return ResolveLayer(SolidColliderLayerName, ResolveLayer(SolidColliderLayerFallbackName, SolidColliderLayerFallback));
        }

        private static int ResolveLayer(string layerName, int fallback)
        {
            int layer = LayerMask.NameToLayer(layerName);
            return layer >= 0 ? layer : fallback;
        }

        private static GameObject CreatePrimitive(PrimitiveType type, string name, Transform parent, Vector3 localPosition, Vector3 localScale, Material material, bool keepCollider = false)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = localScale;
            Collider collider = go.GetComponent<Collider>();
            if (collider != null && !keepCollider)
                UnityEngine.Object.Destroy(collider);
            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer != null)
                renderer.sharedMaterial = material;
            return go;
        }

        private static Material CreateMaterial(string name, Color color, float metallic, float smoothness)
        {
            Shader shader = Shader.Find("HDRP/Lit") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Diffuse");
            Material material = new Material(shader) { name = name };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", smoothness);
            return material;
        }

        private static RefineryPlacement PickSourcePlacement(StartOfRound start)
        {
            Vector3 ship = start.elevatorTransform != null ? start.elevatorTransform.position : Vector3.zero;
            Vector3 forward = start.elevatorTransform != null ? start.elevatorTransform.forward : Vector3.forward;
            GameObject[] nodes = GameObject.FindGameObjectsWithTag("OutsideAINode");
            Transform[] candidates = nodes?
                .Where(node => node != null)
                .Select(node => node.transform)
                .OrderBy(transform => Mathf.Abs(Vector3.Distance(transform.position, ship) - PreferredDistanceFromShip))
                .ToArray() ?? Array.Empty<Transform>();

            bool hasBest = false;
            RefineryPlacement best = default;
            for (int i = 0; i < candidates.Length; i++)
            {
                Vector3 candidate = ResolveNavMeshPosition(candidates[i].position);
                if (!TryBuildPlacement(candidate, ship, out RefineryPlacement placement))
                    continue;

                if (!hasBest || placement.Score < best.Score)
                {
                    hasBest = true;
                    best = placement;
                }
            }

            if (hasBest)
                return best;

            if (TryBuildFallbackPlacement(ship, forward, out RefineryPlacement fallbackPlacement))
                return fallbackPlacement;

            Vector3 fallback = ship + FlattenForward(forward) * PreferredDistanceFromShip;
            if (TryRaycastGround(fallback, out RaycastHit centerHit))
                return BuildCenterRayPlacement(fallback, centerHit, ship, 999f);

            ShipSystemsBootstrap.Log?.LogWarning($"[LGUShipSystems.Fuel] Oil refinery could not find any ground hit; using last-resort placement near ship at {fallback}.");
            return new RefineryPlacement
            {
                Position = new Vector3(fallback.x, ship.y, fallback.z),
                Rotation = Quaternion.identity,
                GroundHeightDelta = 999f,
                PlatformHeight = TerrainPlatformMinHeight,
                Score = 9999f,
                IsFlatEnough = false
            };
        }

        private static bool TryBuildFallbackPlacement(Vector3 ship, Vector3 forward, out RefineryPlacement placement)
        {
            placement = default;
            Vector3 flatForward = FlattenForward(forward);
            float[] distances = { PreferredDistanceFromShip, PreferredDistanceFromShip + 12f, Mathf.Max(18f, PreferredDistanceFromShip - 12f) };
            float[] angles = { 0f, 35f, -35f, 70f, -70f, 110f, -110f, 180f };

            bool hasCenterRay = false;
            RefineryPlacement bestCenterRay = default;
            for (int d = 0; d < distances.Length; d++)
            {
                for (int a = 0; a < angles.Length; a++)
                {
                    Vector3 direction = Quaternion.Euler(0f, angles[a], 0f) * flatForward;
                    Vector3 candidate = ResolveNavMeshPosition(ship + direction * distances[d]);
                    if (TryBuildPlacement(candidate, ship, out placement))
                        return true;

                    if (TryRaycastGround(candidate, out RaycastHit hit))
                    {
                        RefineryPlacement centerRay = BuildCenterRayPlacement(candidate, hit, ship, 800f);
                        if (!hasCenterRay || centerRay.Score < bestCenterRay.Score)
                        {
                            hasCenterRay = true;
                            bestCenterRay = centerRay;
                        }
                    }
                }
            }

            if (!hasCenterRay)
                return false;

            placement = bestCenterRay;
            return true;
        }

        private static RefineryPlacement BuildCenterRayPlacement(Vector3 candidate, RaycastHit hit, Vector3 ship, float penalty)
        {
            float rootY = hit.point.y - TerrainPlatformTopLocalY + 0.01f;
            float distanceScore = Mathf.Abs(Vector3.Distance(new Vector3(candidate.x, ship.y, candidate.z), ship) - PreferredDistanceFromShip);
            return new RefineryPlacement
            {
                Position = new Vector3(candidate.x, rootY, candidate.z),
                Rotation = Quaternion.identity,
                GroundHeightDelta = 0f,
                PlatformHeight = TerrainPlatformMinHeight,
                Score = penalty + distanceScore * 0.15f,
                IsFlatEnough = false
            };
        }

        private static Vector3 ResolveNavMeshPosition(Vector3 position)
        {
            RoundManager round = RoundManager.Instance;
            if (round == null)
                return position;

            Vector3 sampled = round.GetNavMeshPosition(position, default(NavMeshHit), 8f);
            return round.GotNavMeshPositionResult ? sampled : position;
        }

        private static Vector3 FlattenForward(Vector3 forward)
        {
            forward.y = 0f;
            return forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
        }

        private static bool TryBuildPlacement(Vector3 candidate, Vector3 ship, out RefineryPlacement placement)
        {
            placement = default;
            if (!TrySampleGround(candidate, out GroundSample sample))
                return false;
            if (sample.MinNormalY < MinimumGroundNormalY)
                return false;
            if (sample.HeightDelta > TerrainPlatformMaxHeight - TerrainPlatformBuriedSkirt)
                return false;

            bool needsPlatform = sample.HeightDelta > FlatGroundHeightDelta || sample.MinNormalY < PreferredGroundNormalY;
            float rootY = sample.MaxY - TerrainPlatformTopLocalY + 0.01f;
            float platformHeight = needsPlatform
                ? Mathf.Clamp(sample.HeightDelta + TerrainPlatformBuriedSkirt, TerrainPlatformMinHeight, TerrainPlatformMaxHeight)
                : 0f;
            Vector3 position = new Vector3(candidate.x, rootY, candidate.z);
            float distanceScore = Mathf.Abs(Vector3.Distance(new Vector3(candidate.x, ship.y, candidate.z), ship) - PreferredDistanceFromShip);
            float flatnessScore = sample.HeightDelta * 120f + (1f - sample.MinNormalY) * 80f;
            float platformPenalty = needsPlatform ? 100f : 0f;

            placement = new RefineryPlacement
            {
                Position = position,
                Rotation = Quaternion.identity,
                GroundHeightDelta = sample.HeightDelta,
                PlatformHeight = platformHeight,
                Score = platformPenalty + flatnessScore + distanceScore * 0.15f,
                IsFlatEnough = !needsPlatform
            };
            return true;
        }

        private static bool TrySampleGround(Vector3 candidate, out GroundSample sample)
        {
            sample = default;
            float minY = float.MaxValue;
            float maxY = float.MinValue;
            float minNormalY = 1f;
            Vector3 center = candidate;
            int groundMask = GetGroundRaycastMask();

            for (int i = 0; i < GroundSampleOffsets.Length; i++)
            {
                Vector3 rayStart = candidate + GroundSampleOffsets[i] + Vector3.up * PlacementRayStartHeight;
                if (!Physics.Raycast(rayStart, Vector3.down, out RaycastHit hit, PlacementRayDistance, groundMask, QueryTriggerInteraction.Ignore))
                    return false;

                minY = Mathf.Min(minY, hit.point.y);
                maxY = Mathf.Max(maxY, hit.point.y);
                minNormalY = Mathf.Min(minNormalY, hit.normal.y);
                if (i == 0)
                    center = hit.point;
            }

            sample = new GroundSample
            {
                CenterPoint = center,
                MinY = minY,
                MaxY = maxY,
                HeightDelta = maxY - minY,
                MinNormalY = minNormalY
            };
            return true;
        }

        private static bool TryRaycastGround(Vector3 candidate, out RaycastHit hit)
        {
            Vector3 rayStart = candidate + Vector3.up * PlacementRayStartHeight;
            return Physics.Raycast(rayStart, Vector3.down, out hit, PlacementRayDistance, GetGroundRaycastMask(), QueryTriggerInteraction.Ignore);
        }

        private static int GetGroundRaycastMask()
        {
            int mask = StartOfRound.Instance != null
                ? StartOfRound.Instance.collidersAndRoomMaskAndDefault
                : Physics.DefaultRaycastLayers;
            if (mask == 0)
                mask = Physics.DefaultRaycastLayers;

            int interactLayer = FuelRuntimeUtility.InteractLayer;
            if (interactLayer >= 0)
                mask &= ~(1 << interactLayer);

            int scanLayer = FuelRuntimeUtility.ScanNodeLayer;
            if (scanLayer >= 0)
                mask &= ~(1 << scanLayer);

            return mask;
        }

        private struct RefineryPlacement
        {
            public Vector3 Position;
            public Quaternion Rotation;
            public float GroundHeightDelta;
            public float PlatformHeight;
            public float Score;
            public bool IsFlatEnough;
        }

        private struct GroundSample
        {
            public Vector3 CenterPoint;
            public float MinY;
            public float MaxY;
            public float HeightDelta;
            public float MinNormalY;
        }
    }
}