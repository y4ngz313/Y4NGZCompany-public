using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.Rendering;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using Y4NGZCompany.Contracts._Shared;
namespace Y4NGZCompany.Contracts.ShadowRaid
{
    internal sealed class BreachContainerController : NetworkBehaviour
    {
        private const string RuntimePrefabKey = "BreachContainerVault";
        private const string RuntimeVisualName = "ShippingContainerVisual";
        private const float BaseWidth = 2.6f;
        private const float BaseHeight = 2.58f;
        private const float TenFootLength = 3.05f;
        private const float TwentyFootLength = 6.1f;
        private const float FortyFootLength = 12.2f;
        private const float ShellThickness = 0.18f;
        private const float DoorOpenDuration = 1.15f;
        private const string EmbeddedCacheName = "EmbeddedBlacksiteCargoCrate";
        private const float EmbeddedCacheBackClearance = 1.02f;
        private const float EmbeddedCacheMinimumDoorClearance = 0.58f;
        private const float EmbeddedCacheFloorClearance = 0.14f;
        private const float EmbeddedCacheApproximateHalfWidth = 0.64f;
        private const float EmbeddedCacheSideWallClearance = 0.18f;
        private const float EmbeddedCacheSideSign = -1f;
        private const float DrillLockAnchorHorizontalOffset = 0f;
        private const string EmbeddedCacheDiagnosticsRootName = "EmbeddedCacheDiagnostics";
        private const float EmbeddedCacheDiagnosticWidth = 1.2f;
        private const float EmbeddedCacheDiagnosticHeight = 0.566f;
        private const float EmbeddedCacheDiagnosticLength = 0.788f;
        private const float EmbeddedCacheDiagnosticEdgeThickness = 0.035f;

        private static readonly List<BreachContainerController> ActiveContainers = new List<BreachContainerController>();
        private static GameObject _runtimePrefab;
        private static bool _runtimePrefabRegistered;
        private static bool _loggedContainerChoice;
        private static Material _generatedContainerMaterial;
        private static Material _generatedContainerDoorMaterial;
        private static Material _embeddedCacheDiagnosticMaterial;
        private static Material _embeddedCacheDiagnosticDoorMaterial;
        private static Material _embeddedCacheDiagnosticDepthMaterial;
        private static Material _embeddedCacheDiagnosticBackMaterial;
        private static readonly Dictionary<Material, Material> RuntimeContainerMaterials = new Dictionary<Material, Material>();

        private readonly NetworkVariable<bool> _openState = new NetworkVariable<bool>(false);
        private readonly NetworkVariable<int> _sizeIndexState = new NetworkVariable<int>(1);
        private readonly List<Collider> _doorColliders = new List<Collider>();

        private NetworkObject _networkObject;
        private Transform _visualRoot;
        private Transform _lockAnchor;
        private Transform _lootAnchor;
        private ShadowRaidCargoCrate _embeddedCache;
        private NetworkObject _embeddedCacheNetworkObject;
        private Transform _leftHinge;
        private Transform _rightHinge;
        private Transform _shellRoot;
        private BoxCollider _doorBlocker;
        private readonly List<Renderer> _fallbackDoorRenderers = new List<Renderer>();
        private Quaternion _leftClosedRotation;
        private Quaternion _rightClosedRotation;
        private Quaternion _leftOpenRotation;
        private Quaternion _rightOpenRotation;
        private bool _opening;
        private bool _openLocal;
        private float _openingProgress;
        private AudioSource _doorAudioSource;
        private bool _playedOpenSound;
        private string _sizeName = "medium";
        private string _visualSizeName = string.Empty;
        private bool _loggedEmbeddedCacheDiagnostics;
        private bool _loggedEmbeddedCacheDiagnosticsWithCache;

        internal ulong NetworkId => _networkObject != null ? _networkObject.NetworkObjectId : 0UL;
        internal bool IsOpen => _openLocal || _openState.Value;
        internal Transform LockAnchor => _lockAnchor != null ? _lockAnchor : transform;
        internal Transform LootAnchor => _lootAnchor != null ? _lootAnchor : transform;
        internal string SizeName => _sizeName;
        internal ShadowRaidCargoCrate EmbeddedCache => _embeddedCache;

        internal bool TryGetEmbeddedHardDriveTarget(
            out ShadowRaidCargoCrate cache,
            out BreachHardDriveItem drive)
        {
            cache = _embeddedCache;
            drive = null;
            return cache != null && (
                cache.TryGetContainedHardDrive(out drive)
                || cache.ContainedItemNetworkId == 0UL);
        }

        internal bool ContainsWorldPointInsideContainer(Vector3 worldPoint)
        {
            ResolveContainerDimensions(_sizeName, out float width, out float height, out float length);
            Vector3 local = transform.InverseTransformPoint(worldPoint);
            float sidePadding = ShellThickness * 0.35f;
            return local.x > -width * 0.5f + sidePadding
                   && local.x < width * 0.5f - sidePadding
                   && local.y > -0.35f
                   && local.y < height + 0.35f
                   && local.z < 0.35f
                   && local.z > -length - 0.15f;
        }

        private void Awake()
        {
            ResolveRuntimeReferences();
            if (!ActiveContainers.Contains(this))
                ActiveContainers.Add(this);
        }

        private void Start()
        {
            EnsureRuntimeParts();
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            _openState.OnValueChanged += OnOpenStateChanged;
            _sizeIndexState.OnValueChanged += OnSizeStateChanged;
            ApplyContainerSize(IndexToSizeName(_sizeIndexState.Value), updateNetwork: false);
            if (_openState.Value)
                StartOpenAnimationLocal();
        }

        public override void OnNetworkDespawn()
        {
            _openState.OnValueChanged -= OnOpenStateChanged;
            _sizeIndexState.OnValueChanged -= OnSizeStateChanged;
            base.OnNetworkDespawn();
        }

        public override void OnDestroy()
        {
            ActiveContainers.Remove(this);
            base.OnDestroy();
        }

        private void Update()
        {
            if (!_opening)
                return;

            _openingProgress = Mathf.MoveTowards(_openingProgress, 1f, Time.deltaTime / DoorOpenDuration);
            if (_leftHinge != null)
                _leftHinge.localRotation = Quaternion.Slerp(_leftClosedRotation, _leftOpenRotation, _openingProgress);
            if (_rightHinge != null)
                _rightHinge.localRotation = Quaternion.Slerp(_rightClosedRotation, _rightOpenRotation, _openingProgress);

            if (_openingProgress >= 0.999f)
            {
                _opening = false;
                SetFallbackDoorRenderersVisible(false);
            }
        }

        internal void ConfigureRuntime(float requestedScale, float _)
        {
            string sizeName = requestedScale <= 0.6f
                ? "small"
                : requestedScale >= 0.9f ? "large" : "medium";
            ConfigureRuntime(sizeName);
        }

        internal void ConfigureRuntime(string sizeName)
        {
            ApplyContainerSize(sizeName, updateNetwork: true);
        }

        internal void OpenContainerLocal()
        {
            if (IsServer && !_openState.Value)
                _openState.Value = true;

            StartOpenAnimationLocal();
        }

        internal bool TryOpenFromBlacksiteOverrideServer(
            BlacksiteRetrievalMissionController mission)
        {
            if (!IsServer
                || !IsSpawned
                || mission == null
                || !mission.IsServer
                || mission.IsTerminal
                || mission.Contract != MoonContractType.ShadowRaid)
            {
                return false;
            }

            ResolveRuntimeReferences();
            if (NetworkId == 0UL || mission.ExpectedTargetNetworkId != NetworkId)
                return false;

            OpenContainerLocal();
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Blacksite] Shipping-container override accepted: " +
                $"containerNetId={NetworkId}, missionNetId={mission.MissionNetworkId}.");
            return IsOpen;
        }

        private void OnOpenStateChanged(bool _, bool isOpen)
        {
            if (isOpen)
                StartOpenAnimationLocal();
        }

        private void OnSizeStateChanged(int _, int newValue)
        {
            ApplyContainerSize(IndexToSizeName(newValue), updateNetwork: false);
        }

        private void ApplyContainerSize(string sizeName, bool updateNetwork)
        {
            _sizeName = NormalizeContainerSizeName(sizeName);
            if (updateNetwork && IsServer && IsSpawned)
            {
                int nextIndex = SizeNameToIndex(_sizeName);
                if (_sizeIndexState.Value != nextIndex)
                    _sizeIndexState.Value = nextIndex;
            }

            EnsureRuntimeParts();
        }

        private void StartOpenAnimationLocal()
        {
            if (_openLocal)
                return;

            EnsureRuntimeParts();
            ApplyDoorClosedPose();
            _openLocal = true;
            PlayOpenSoundLocal();
            for (int i = 0; i < _doorColliders.Count; i++)
            {
                Collider collider = _doorColliders[i];
                if (collider != null)
                    collider.enabled = false;
            }

            _opening = true;
            _openingProgress = 0f;
            if (_leftHinge == null && _rightHinge == null)
                SetFallbackDoorRenderersVisible(false);
        }

        private void PlayOpenSoundLocal()
        {
            if (_playedOpenSound)
                return;

            _playedOpenSound = true;
            AudioClip clip = ContractAssetLoader.BreachContainerDoorOpenClip;
            if (clip == null)
                return;

            if (_doorAudioSource == null)
            {
                _doorAudioSource = GetComponent<AudioSource>();
                if (_doorAudioSource == null)
                    _doorAudioSource = gameObject.AddComponent<AudioSource>();

                _doorAudioSource.playOnAwake = false;
                _doorAudioSource.spatialBlend = 1f;
                _doorAudioSource.rolloffMode = AudioRolloffMode.Linear;
                _doorAudioSource.minDistance = 2f;
                _doorAudioSource.maxDistance = 30f;
                _doorAudioSource.volume = 0.82f;
                _doorAudioSource.loop = false;
            }

            _doorAudioSource.pitch = 1f;
            _doorAudioSource.PlayOneShot(clip, 0.92f);
        }

        private void EnsureRuntimeParts()
        {
            ResolveRuntimeReferences();
            EnsureVisualForCurrentSize();

            if (_lockAnchor == null)
                _lockAnchor = EnsureChildTransform("LockAnchor");
            if (_lootAnchor == null)
                _lootAnchor = EnsureChildTransform("LootAnchor");

            Rigidbody body = GetComponent<Rigidbody>();
            if (body == null)
                body = gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;

            RebuildAnchorsAndColliders();
            CaptureDoorPivots();
        }

        private void EnsureVisualForCurrentSize()
        {
            GameObject source = ContractAssetLoader.GetBreachContainerVisualPrefab(_sizeName);
            if (source == null)
                source = ContractAssetLoader.BreachContainerVisualPrefab;

            if (source == null)
            {
                CreateGeneratedContainerVisual();
                return;
            }

            bool wrongVariant = _visualRoot != null &&
                                !string.Equals(_visualSizeName, _sizeName, System.StringComparison.OrdinalIgnoreCase);
            if (wrongVariant)
            {
                DestroyUnityObject(_visualRoot.gameObject);
                _visualRoot = null;
                _visualSizeName = string.Empty;
                _leftHinge = null;
                _rightHinge = null;
            }

            if (_visualRoot != null)
                return;

            GameObject visual = Instantiate(source, transform, false);
            visual.name = RuntimeVisualName;
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            visual.transform.localScale = Vector3.one;
            StripNestedRuntimeComponents(visual);
            PrepareVisualForRuntime(visual);
            _visualRoot = visual.transform;
            _visualSizeName = _sizeName;
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.ShadowRaid] Shadow Raid container visual instantiated: size={_sizeName}, prefab='{source.name}'.");
        }

        private void CreateGeneratedContainerVisual()
        {
            bool wrongVariant = _visualRoot != null &&
                                !string.Equals(_visualSizeName, _sizeName, System.StringComparison.OrdinalIgnoreCase);
            if (wrongVariant)
            {
                DestroyUnityObject(_visualRoot.gameObject);
                _visualRoot = null;
                _visualSizeName = string.Empty;
                _leftHinge = null;
                _rightHinge = null;
            }

            if (_visualRoot != null)
                return;

            ResolveContainerDimensions(_sizeName, out float width, out float height, out float length);
            var root = new GameObject(RuntimeVisualName);
            root.transform.SetParent(transform, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            float centerZ = -length * 0.5f;
            CreateGeneratedVisualPart(root.transform, "ContainerBody",
                new Vector3(0f, height * 0.5f, centerZ),
                new Vector3(width, height, length),
                GeneratedContainerMaterial);
            CreateGeneratedVisualPart(root.transform, "FrontDoors",
                new Vector3(0f, height * 0.5f, 0.03f),
                new Vector3(width * 0.98f, height * 0.96f, 0.09f),
                GeneratedContainerDoorMaterial);
            CreateGeneratedVisualPart(root.transform, "DoorSeam",
                new Vector3(0f, height * 0.5f, 0.09f),
                new Vector3(0.04f, height * 0.88f, 0.06f),
                GeneratedContainerMaterial);
            CreateGeneratedVisualPart(root.transform, "LockPlate",
                new Vector3(0.23f, height * 0.53f, 0.12f),
                new Vector3(0.26f, 0.38f, 0.08f),
                GeneratedContainerMaterial);

            for (int i = 0; i < 7; i++)
            {
                float t = (i + 1f) / 8f;
                float z = Mathf.Lerp(-0.35f, -length + 0.35f, t);
                CreateGeneratedVisualPart(root.transform, "RibL_" + i,
                    new Vector3(-width * 0.505f, height * 0.5f, z),
                    new Vector3(0.055f, height * 0.92f, 0.08f),
                    GeneratedContainerDoorMaterial);
                CreateGeneratedVisualPart(root.transform, "RibR_" + i,
                    new Vector3(width * 0.505f, height * 0.5f, z),
                    new Vector3(0.055f, height * 0.92f, 0.08f),
                    GeneratedContainerDoorMaterial);
            }

            _visualRoot = root.transform;
            _visualSizeName = _sizeName;
            ContractsBootstrap.Log?.LogWarning(
                $"[MoonContracts.ShadowRaid] Bundled shipping container visual missing; generated procedural {_sizeName} container visual length={length:0.00}m.");
        }

        private void ResolveRuntimeReferences()
        {
            _networkObject = GetComponent<NetworkObject>();
            _visualRoot = transform.Find(RuntimeVisualName);
            _lockAnchor = transform.Find("LockAnchor");
            _lootAnchor = transform.Find("LootAnchor");
            ShadowRaidCargoCrate childCache = GetComponentInChildren<ShadowRaidCargoCrate>(true);
            if (childCache != null || _embeddedCache == null)
                _embeddedCache = childCache;
            _embeddedCacheNetworkObject = _embeddedCache != null ? _embeddedCache.GetComponent<NetworkObject>() : null;
            _shellRoot = transform.Find("RuntimeShell");
            _doorBlocker = transform.Find("RuntimeShell/DoorBlocker")?.GetComponent<BoxCollider>()
                           ?? transform.Find("DoorBlocker")?.GetComponent<BoxCollider>();
        }

        private Transform EnsureChildTransform(string name)
        {
            Transform child = transform.Find(name);
            if (child != null)
                return child;

            var obj = new GameObject(name);
            obj.transform.SetParent(transform, false);
            obj.transform.localPosition = Vector3.zero;
            obj.transform.localRotation = Quaternion.identity;
            return obj.transform;
        }

        private void RebuildAnchorsAndColliders()
        {
            ResolveContainerDimensions(_sizeName, out float width, out float height, out float length);
            float frontZ = 0f;
            float backZ = -length;
            float centerZ = (frontZ + backZ) * 0.5f;

            if (_lockAnchor != null)
            {
                _lockAnchor.localPosition = new Vector3(DrillLockAnchorHorizontalOffset, height * 0.52f, frontZ + 0.13f);
                _lockAnchor.localRotation = Quaternion.identity;
            }

            if (_lootAnchor != null)
            {
                _lootAnchor.localPosition = GetEmbeddedCacheLocalPosition(width, length);
                _lootAnchor.localRotation = Quaternion.identity;
            }

            ResolveEmbeddedCacheByPosition(width, length);
            PositionEmbeddedCache(width, length);
            RebuildShellColliders(width, height, length, centerZ, backZ, frontZ);
            RefreshEmbeddedCacheDiagnostics(width, height, length);
        }

        internal ShadowRaidCargoCrate EnsureEmbeddedCacheServer(out NetworkObject cacheNetworkObject)
        {
            EnsureRuntimeParts();
            cacheNetworkObject = _embeddedCacheNetworkObject;
            if (_embeddedCache != null)
                return _embeddedCache;

            GameObject prefab = ContractAssetLoader.BlacksiteCratePrefab;
            if (prefab == null)
            {
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.ShadowRaid] Cannot embed military cache because BlacksiteCargoCrate prefab is missing.");
                return null;
            }

            ResolveContainerDimensions(_sizeName, out float width, out _, out float length);
            Vector3 targetPosition = transform.TransformPoint(GetEmbeddedCacheLocalPosition(width, length));
            Quaternion targetRotation = GetEmbeddedCacheWorldRotation();
            GameObject spawned = Instantiate(prefab, targetPosition, targetRotation);
            if (spawned == null)
                return null;

            spawned.name = EmbeddedCacheName;
            spawned.SetActive(true);
            _embeddedCache = spawned.GetComponent<ShadowRaidCargoCrate>();
            _embeddedCacheNetworkObject = spawned.GetComponent<NetworkObject>();

            if (_embeddedCacheNetworkObject != null && !_embeddedCacheNetworkObject.IsSpawned && IsServer)
                _embeddedCacheNetworkObject.Spawn();

            PositionEmbeddedCache(width, length);
            cacheNetworkObject = _embeddedCacheNetworkObject;
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.ShadowRaid] Embedded military cache into shipping container {NetworkId}.");
            return _embeddedCache;
        }

        private static Vector3 GetEmbeddedCacheLocalPosition(float width, float length)
        {
            float depth = Mathf.Max(EmbeddedCacheMinimumDoorClearance, length - EmbeddedCacheBackClearance);
            float sideOffset = Mathf.Max(0f, width * 0.5f - EmbeddedCacheApproximateHalfWidth - EmbeddedCacheSideWallClearance);
            return new Vector3(sideOffset * EmbeddedCacheSideSign, EmbeddedCacheFloorClearance, -depth);
        }

        private void PositionEmbeddedCache(float width, float length)
        {
            if (_embeddedCache == null)
                return;

            Transform cacheTransform = _embeddedCache.transform;
            cacheTransform.position = transform.TransformPoint(GetEmbeddedCacheLocalPosition(width, length));
            cacheTransform.rotation = GetEmbeddedCacheWorldRotation();
            cacheTransform.localScale = Vector3.one;
            SetEmbeddedCacheNetworkVisualVisible(true);

            ResolveContainerDimensions(_sizeName, out _, out float height, out _);
            RefreshEmbeddedCacheDiagnostics(width, height, length);
        }

        private Quaternion GetEmbeddedCacheWorldRotation()
        {
            return transform.rotation;
        }

        private void ResolveEmbeddedCacheByPosition(float width, float length)
        {
            if (_embeddedCache != null)
                return;

            Vector3 expectedPosition = transform.TransformPoint(GetEmbeddedCacheLocalPosition(width, length));
            ShadowRaidCargoCrate best = null;
            float bestSqr = 1.25f * 1.25f;
            ShadowRaidCargoCrate[] crates = FindObjectsOfType<ShadowRaidCargoCrate>();
            for (int i = 0; i < crates.Length; i++)
            {
                ShadowRaidCargoCrate crate = crates[i];
                if (crate == null || !crate.gameObject.activeInHierarchy)
                    continue;

                float sqr = (crate.transform.position - expectedPosition).sqrMagnitude;
                if (sqr >= bestSqr)
                    continue;

                bestSqr = sqr;
                best = crate;
            }

            if (best == null)
                return;

            _embeddedCache = best;
            _embeddedCacheNetworkObject = best.GetComponent<NetworkObject>();
        }

        private void SetEmbeddedCacheNetworkVisualVisible(bool visible)
        {
            if (_embeddedCache == null)
                return;

            _embeddedCache.SuppressVisualRenderers = !visible;
            Renderer[] renderers = _embeddedCache.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null)
                    continue;

                renderer.enabled = visible;
                renderer.forceRenderingOff = !visible;
            }
        }

        private void RefreshEmbeddedCacheDiagnostics(float width, float height, float length)
        {
            Transform root = transform.Find(EmbeddedCacheDiagnosticsRootName);
            if (root != null)
                DestroyUnityObject(root.gameObject);

            Vector3 cacheRootLocal = GetEmbeddedCacheLocalPosition(width, length);
            if (BlacksiteDebugDiagnosticsEnabled())
                LogEmbeddedCacheDiagnostics(width, height, length, cacheRootLocal);
        }

        private void LogEmbeddedCacheDiagnostics(float width, float height, float length, Vector3 cacheRootLocal)
        {
            bool hasCache = _embeddedCache != null;
            if (hasCache)
            {
                if (_loggedEmbeddedCacheDiagnosticsWithCache)
                    return;
                _loggedEmbeddedCacheDiagnosticsWithCache = true;
            }
            else
            {
                if (_loggedEmbeddedCacheDiagnostics)
                    return;
                _loggedEmbeddedCacheDiagnostics = true;
            }

            int rendererCount = 0;
            int visibleRendererCount = 0;
            Bounds cacheBounds = default;
            bool hasBounds = false;
            if (_embeddedCache != null)
            {
                Renderer[] renderers = _embeddedCache.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    Renderer renderer = renderers[i];
                    if (renderer == null || renderer.GetComponentInParent<ScanNodeProperties>() != null)
                        continue;

                    rendererCount++;
                    if (renderer.enabled && !renderer.forceRenderingOff)
                        visibleRendererCount++;
                    if (!hasBounds)
                    {
                        cacheBounds = renderer.bounds;
                        hasBounds = true;
                    }
                    else
                    {
                        cacheBounds.Encapsulate(renderer.bounds);
                    }
                }
            }

            Vector3 targetWorld = transform.TransformPoint(cacheRootLocal);
            Vector3 actualWorld = _embeddedCache != null ? _embeddedCache.transform.position : Vector3.zero;
            Vector3 actualLocal = _embeddedCache != null ? transform.InverseTransformPoint(actualWorld) : Vector3.zero;
            float targetDelta = _embeddedCache != null ? Vector3.Distance(actualWorld, targetWorld) : 0f;
            string cacheText = _embeddedCache != null
                ? $"cache='{_embeddedCache.name}', cacheLocal={FormatVector(actualLocal)}, cacheWorld={FormatVector(actualWorld)}, targetDelta={targetDelta:0.000}m"
                : "cache=none";
            string boundsText = hasBounds
                ? $"boundsCenter={FormatVector(cacheBounds.center)}, boundsSize={FormatVector(cacheBounds.size)}"
                : "bounds=none";

            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.ShadowRaid] Embedded cache placement diagnostic: container={NetworkId}, size={_sizeName}, " +
                $"dimensions={width:0.00}x{height:0.00}x{length:0.00}, backClearance={EmbeddedCacheBackClearance:0.00}, " +
                $"clampedDepth={-cacheRootLocal.z:0.00}, floorClearance={cacheRootLocal.y:0.00}, targetLocal={FormatVector(cacheRootLocal)}, " +
                $"targetWorld={FormatVector(targetWorld)}, doorWorld={FormatVector(transform.TransformPoint(Vector3.zero))}, " +
                $"backWorld={FormatVector(transform.TransformPoint(new Vector3(0f, 0f, -length)))}, {cacheText}, " +
                $"renderers={visibleRendererCount}/{rendererCount}, {boundsText}.");
        }

        private static void UpdateDiagnosticBox(Transform parent, string prefix, Vector3 center, Vector3 size, Material material)
        {
            float t = EmbeddedCacheDiagnosticEdgeThickness;
            Vector3 half = size * 0.5f;

            UpdateDiagnosticCube(parent, prefix + "_BottomFrontX", center + new Vector3(0f, -half.y, half.z), new Vector3(size.x, t, t), material);
            UpdateDiagnosticCube(parent, prefix + "_BottomBackX", center + new Vector3(0f, -half.y, -half.z), new Vector3(size.x, t, t), material);
            UpdateDiagnosticCube(parent, prefix + "_TopFrontX", center + new Vector3(0f, half.y, half.z), new Vector3(size.x, t, t), material);
            UpdateDiagnosticCube(parent, prefix + "_TopBackX", center + new Vector3(0f, half.y, -half.z), new Vector3(size.x, t, t), material);

            UpdateDiagnosticCube(parent, prefix + "_BottomLeftZ", center + new Vector3(-half.x, -half.y, 0f), new Vector3(t, t, size.z), material);
            UpdateDiagnosticCube(parent, prefix + "_BottomRightZ", center + new Vector3(half.x, -half.y, 0f), new Vector3(t, t, size.z), material);
            UpdateDiagnosticCube(parent, prefix + "_TopLeftZ", center + new Vector3(-half.x, half.y, 0f), new Vector3(t, t, size.z), material);
            UpdateDiagnosticCube(parent, prefix + "_TopRightZ", center + new Vector3(half.x, half.y, 0f), new Vector3(t, t, size.z), material);

            UpdateDiagnosticCube(parent, prefix + "_FrontLeftY", center + new Vector3(-half.x, 0f, half.z), new Vector3(t, size.y, t), material);
            UpdateDiagnosticCube(parent, prefix + "_FrontRightY", center + new Vector3(half.x, 0f, half.z), new Vector3(t, size.y, t), material);
            UpdateDiagnosticCube(parent, prefix + "_BackLeftY", center + new Vector3(-half.x, 0f, -half.z), new Vector3(t, size.y, t), material);
            UpdateDiagnosticCube(parent, prefix + "_BackRightY", center + new Vector3(half.x, 0f, -half.z), new Vector3(t, size.y, t), material);
        }

        private static void UpdateDiagnosticCube(Transform parent, string name, Vector3 localPosition, Vector3 localScale, Material material)
        {
            Transform existing = parent.Find(name);
            GameObject obj = existing != null ? existing.gameObject : GameObject.CreatePrimitive(PrimitiveType.Cube);
            obj.name = name;
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = localPosition;
            obj.transform.localRotation = Quaternion.identity;
            obj.transform.localScale = localScale;

            Collider collider = obj.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                DestroyUnityObject(collider);
            }

            Renderer renderer = obj.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
                renderer.enabled = true;
                renderer.forceRenderingOff = false;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.allowOcclusionWhenDynamic = false;
            }
        }

        private static bool BlacksiteDebugDiagnosticsEnabled()
        {
            return ContractsBootstrap.ShadowRaidDebugEnabled != null && ContractsBootstrap.ShadowRaidDebugEnabled.Value;
        }

        private void RebuildShellColliders(float width, float height, float length, float centerZ, float backZ, float frontZ)
        {
            if (_shellRoot == null)
            {
                var shell = new GameObject("RuntimeShell");
                shell.transform.SetParent(transform, false);
                shell.transform.localPosition = Vector3.zero;
                shell.transform.localRotation = Quaternion.identity;
                _shellRoot = shell.transform;
            }

            float halfWidth = width * 0.5f;
            float halfHeight = height * 0.5f;
            float wallHeight = Mathf.Max(0.2f, height);
            float wallY = halfHeight;

            CreateShellBox("LeftWall", new Vector3(-halfWidth, wallY, centerZ), new Vector3(ShellThickness, wallHeight, length));
            CreateShellBox("RightWall", new Vector3(halfWidth, wallY, centerZ), new Vector3(ShellThickness, wallHeight, length));
            CreateShellBox("BackWall", new Vector3(0f, wallY, backZ), new Vector3(width, wallHeight, ShellThickness));
            CreateShellBox("Floor", new Vector3(0f, -ShellThickness * 0.5f, centerZ), new Vector3(width, ShellThickness, length));
            CreateShellBox("Roof", new Vector3(0f, height, centerZ), new Vector3(width, ShellThickness, length));
            _doorBlocker = CreateShellBox("DoorBlocker", new Vector3(0f, wallY, frontZ), new Vector3(width, wallHeight, ShellThickness));
            _doorBlocker.enabled = !IsOpen;

            CollectDoorColliders();
        }

        private BoxCollider CreateShellBox(string name, Vector3 localPosition, Vector3 size)
        {
            Transform child = _shellRoot.Find(name);
            if (child == null)
            {
                var obj = new GameObject(name);
                obj.transform.SetParent(_shellRoot, false);
                child = obj.transform;
            }

            child.localPosition = localPosition;
            child.localRotation = Quaternion.identity;
            var collider = child.GetComponent<BoxCollider>();
            if (collider == null)
                collider = child.gameObject.AddComponent<BoxCollider>();
            collider.isTrigger = false;
            collider.center = Vector3.zero;
            collider.size = size;
            return collider;
        }

        private void CaptureDoorPivots()
        {
            if (_visualRoot == null)
                return;

            _leftHinge = FindChildByName(_visualRoot, "Hinge L");
            _rightHinge = FindChildByName(_visualRoot, "Hinge R");
            if (_leftHinge == null)
                _leftHinge = FindDoorTransform(_visualRoot, left: true);
            if (_rightHinge == null)
                _rightHinge = FindDoorTransform(_visualRoot, left: false);
            if (_rightHinge == _leftHinge)
                _rightHinge = null;

            if (_leftHinge != null)
            {
                Quaternion authoredOpenRotation = _leftHinge.localRotation;
                _leftClosedRotation = Quaternion.identity;
                _leftOpenRotation = LooksLikeAuthoredOpenRotation(authoredOpenRotation)
                    ? authoredOpenRotation
                    : _leftClosedRotation * Quaternion.Euler(0f, -105f, 0f);
            }

            if (_rightHinge != null)
            {
                Quaternion authoredOpenRotation = _rightHinge.localRotation;
                _rightClosedRotation = Quaternion.identity;
                _rightOpenRotation = LooksLikeAuthoredOpenRotation(authoredOpenRotation)
                    ? authoredOpenRotation
                    : _rightClosedRotation * Quaternion.Euler(0f, 105f, 0f);
            }

            if (!IsOpen && !_opening)
            {
                ApplyDoorClosedPose();
                SetFallbackDoorRenderersVisible(true);
            }

            CollectDoorColliders();
            CollectFallbackDoorRenderers();
        }

        private void ApplyDoorClosedPose()
        {
            if (_leftHinge != null)
                _leftHinge.localRotation = _leftClosedRotation;
            if (_rightHinge != null)
                _rightHinge.localRotation = _rightClosedRotation;
        }

        private static bool LooksLikeAuthoredOpenRotation(Quaternion rotation)
        {
            return Quaternion.Angle(Quaternion.identity, rotation) > 8f;
        }

        private void CollectDoorColliders()
        {
            _doorColliders.Clear();
            if (_doorBlocker != null)
                _doorColliders.Add(_doorBlocker);
        }

        private void CollectFallbackDoorRenderers()
        {
            _fallbackDoorRenderers.Clear();
            if (_visualRoot == null)
                return;

            Renderer[] renderers = _visualRoot.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null)
                    continue;

                string rendererName = renderer.transform.name;
                if (RendererNameLooksLikeDoorPart(rendererName)
                    || RendererLooksLikeFrontDoor(renderer))
                {
                    _fallbackDoorRenderers.Add(renderer);
                }
            }
        }

        private bool RendererLooksLikeFrontDoor(Renderer renderer)
        {
            if (renderer == null)
                return false;

            ResolveContainerDimensions(_sizeName, out float width, out float height, out float length);
            if (RendererNameLooksStructural(renderer.transform.name))
                return false;

            Vector3 localCenter = transform.InverseTransformPoint(renderer.bounds.center);
            Vector3 localSize = transform.InverseTransformVector(renderer.bounds.size);
            localSize = new Vector3(Mathf.Abs(localSize.x), Mathf.Abs(localSize.y), Mathf.Abs(localSize.z));

            bool nearFront = localCenter.z > -Mathf.Max(0.35f, length * 0.16f);
            bool doorSized = localSize.x > width * 0.22f && localSize.y > height * 0.25f;
            bool notWholeContainer = localSize.z < length * 0.42f;
            return nearFront && doorSized && notWholeContainer;
        }

        private static bool RendererNameLooksLikeDoorPart(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || RendererNameLooksStructural(name))
                return false;

            return name.IndexOf("door", System.StringComparison.OrdinalIgnoreCase) >= 0
                   || name.IndexOf("hinge", System.StringComparison.OrdinalIgnoreCase) >= 0
                   || name.IndexOf("handle", System.StringComparison.OrdinalIgnoreCase) >= 0
                   || name.IndexOf("lock", System.StringComparison.OrdinalIgnoreCase) >= 0
                   || name.IndexOf("rod", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool RendererNameLooksStructural(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return false;

            return name.IndexOf("roof", System.StringComparison.OrdinalIgnoreCase) >= 0
                   || name.IndexOf("floor", System.StringComparison.OrdinalIgnoreCase) >= 0
                   || name.IndexOf("sidewall", System.StringComparison.OrdinalIgnoreCase) >= 0
                   || name.IndexOf("side wall", System.StringComparison.OrdinalIgnoreCase) >= 0
                   || name.IndexOf("wall", System.StringComparison.OrdinalIgnoreCase) >= 0
                   || name.IndexOf("frame", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void SetFallbackDoorRenderersVisible(bool visible)
        {
            for (int i = 0; i < _fallbackDoorRenderers.Count; i++)
            {
                Renderer renderer = _fallbackDoorRenderers[i];
                if (renderer != null)
                    renderer.enabled = visible;
            }
        }

        /// <summary>
        /// Plugin init, every peer. The container template used to be built and registered lazily inside the
        /// host-gated spawn path, so clients never registered the prefab before NetworkManager started (#454).
        /// Idempotent: <see cref="GetOrCreateRuntimeContainerPrefab"/> latches on <c>_runtimePrefab</c>.
        /// </summary>
        internal static bool PrepareNetworkPrefab()
        {
            try
            {
                GameObject prefab = GetOrCreateRuntimeContainerPrefab(ContractsBootstrap.ShadowRaidContainerPrefabName.Value);
                ContractAssetLoader.LogRegisteredPrefab("[MoonContracts.ShadowRaid]", prefab, _runtimePrefabRegistered);
                return prefab != null;
            }
            catch (System.Exception e)
            {
                ContractsBootstrap.Log?.LogError($"[MoonContracts.ShadowRaid] Failed to prepare the Shadow Raid container network prefab at init: {e}");
                return false;
            }
        }

        internal static bool TryGetContainerPrefab(string preferredAssetName, out GameObject prefab)
        {
            prefab = null;
            if (!_loggedContainerChoice)
            {
                _loggedContainerChoice = true;
                ContractsBootstrap.Log?.LogInfo("[MoonContracts.ShadowRaid] Using bundled modular shipping container visuals for Shadow Raid containers.");
            }

            prefab = GetOrCreateRuntimeContainerPrefab(preferredAssetName);
            return prefab != null;
        }

        internal static BreachContainerController FindNearestClosedContainer(Vector3 position, float maxDistance)
        {
            return FindNearestContainer(position, maxDistance, includeOpen: false);
        }

        internal static BreachContainerController FindNearestContainer(Vector3 position, float maxDistance, bool includeOpen)
        {
            BreachContainerController best = null;
            float bestDistance = maxDistance * maxDistance;
            for (int i = 0; i < ActiveContainers.Count; i++)
            {
                BreachContainerController container = ActiveContainers[i];
                if (!IsLiveRuntimeContainer(container) || !includeOpen && container.IsOpen)
                    continue;

                Vector3 anchorPosition = container.LockAnchor != null ? container.LockAnchor.position : container.transform.position;
                float sqr = (anchorPosition - position).sqrMagnitude;
                if (sqr >= bestDistance)
                    continue;

                bestDistance = sqr;
                best = container;
            }

            return best;
        }

        internal static BreachContainerController FindByNetworkId(ulong networkObjectId)
        {
            if (networkObjectId == 0UL)
                return null;

            for (int i = 0; i < ActiveContainers.Count; i++)
            {
                BreachContainerController container = ActiveContainers[i];
                if (container != null && container.NetworkId == networkObjectId)
                    return container;
            }

            return null;
        }

        internal static List<BreachContainerController> GetActiveContainersSnapshot()
        {
            var containers = new List<BreachContainerController>();
            for (int i = 0; i < ActiveContainers.Count; i++)
            {
                BreachContainerController container = ActiveContainers[i];
                if (IsLiveRuntimeContainer(container))
                    containers.Add(container);
            }

            return containers;
        }

        private static bool IsLiveRuntimeContainer(BreachContainerController container)
        {
            if (container == null || !container.gameObject.activeInHierarchy)
                return false;

            container.ResolveRuntimeReferences();
            return container._networkObject != null && container._networkObject.IsSpawned;
        }

        internal static string NormalizeContainerSizeName(string sizeName)
        {
            if (string.IsNullOrWhiteSpace(sizeName))
                return "medium";

            switch (sizeName.Trim().ToLowerInvariant())
            {
                case "s":
                case "small":
                case "50":
                case "0.5":
                case "10":
                    return "small";
                case "l":
                case "large":
                case "100":
                case "1":
                case "40":
                    return "large";
                default:
                    return "medium";
            }
        }

        internal static float ResolveContainerScale(string sizeName)
        {
            return 1f;
        }

        internal static void ResolveContainerDimensions(string sizeName, out float width, out float height, out float length)
        {
            width = BaseWidth;
            height = BaseHeight;
            switch (NormalizeContainerSizeName(sizeName))
            {
                case "small":
                    length = TenFootLength;
                    break;
                case "large":
                    length = FortyFootLength;
                    break;
                default:
                    length = TwentyFootLength;
                    break;
            }
        }

        private static GameObject GetOrCreateRuntimeContainerPrefab(string preferredAssetName)
        {
            if (_runtimePrefab != null)
                return _runtimePrefab;

            GameObject visualPrefab = ContractAssetLoader.GetBreachContainerVisualPrefab("medium")
                                      ?? ContractAssetLoader.BreachContainerVisualPrefab;
            if (visualPrefab == null)
            {
                ContractsBootstrap.Log?.LogWarning(
                    $"[MoonContracts.ShadowRaid] Shipping container prefab '{preferredAssetName}' was not found in lgucontracts.bundle. Runtime will use a generated procedural container visual.");
            }

            GameObject prefab = ContractAssetLoader.CreateHiddenPrefabRoot("LGU_BreachContainerVaultPrefab");

            var networkObject = prefab.AddComponent<NetworkObject>();
            networkObject.SynchronizeTransform = true;
            prefab.AddComponent<NetworkTransform>();

            var body = prefab.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;

            prefab.AddComponent<BreachContainerController>();

            _runtimePrefabRegistered = ContractAssetLoader.PrepareRuntimeInteriorSupportPrefab(prefab, RuntimePrefabKey);
            _runtimePrefab = prefab;
            return _runtimePrefab;
        }

        private static void CreateGeneratedVisualPart(Transform parent, string name, Vector3 localPosition, Vector3 localScale, Material material)
        {
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localRotation = Quaternion.identity;
            part.transform.localScale = localScale;

            Collider collider = part.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                DestroyUnityObject(collider);
            }

            Renderer renderer = part.GetComponent<Renderer>();
            if (renderer != null)
                renderer.sharedMaterial = material;
        }

        private static void PrepareVisualForRuntime(GameObject root)
        {
            if (root == null)
                return;

            SetLayerRecursive(root, 0);
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            int materialSlots = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null)
                    continue;

                renderer.enabled = true;
                renderer.forceRenderingOff = false;
                renderer.gameObject.layer = 0;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;

                Material[] materials = renderer.sharedMaterials;
                if (materials == null || materials.Length == 0)
                {
                    renderer.sharedMaterial = GetRuntimeContainerMaterial(null, renderer.name, 0);
                    materialSlots++;
                    continue;
                }

                for (int slot = 0; slot < materials.Length; slot++)
                {
                    materials[slot] = GetRuntimeContainerMaterial(materials[slot], renderer.name, slot);
                    materialSlots++;
                }

                renderer.sharedMaterials = materials;
            }

            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.ShadowRaid] Prepared shipping container runtime visual with {renderers.Length} renderer(s) and {materialSlots} material slot(s).");
        }

        private static void SetLayerRecursive(GameObject root, int layer)
        {
            if (root == null)
                return;

            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (transforms[i] != null)
                    transforms[i].gameObject.layer = layer;
            }
        }

        private static Material GeneratedContainerMaterial
        {
            get
            {
                if (_generatedContainerMaterial == null)
                    _generatedContainerMaterial = CreateGeneratedMaterial("LGU_BreachGeneratedContainer_Mat", new Color(0.06f, 0.17f, 0.18f, 1f));
                return _generatedContainerMaterial;
            }
        }

        private static Material GeneratedContainerDoorMaterial
        {
            get
            {
                if (_generatedContainerDoorMaterial == null)
                    _generatedContainerDoorMaterial = CreateGeneratedMaterial("LGU_BreachGeneratedContainerDoor_Mat", new Color(0.10f, 0.26f, 0.28f, 1f));
                return _generatedContainerDoorMaterial;
            }
        }

        private static Material EmbeddedCacheDiagnosticMaterial
        {
            get
            {
                if (_embeddedCacheDiagnosticMaterial == null)
                    _embeddedCacheDiagnosticMaterial = CreateDiagnosticMaterial("LGU_EmbeddedCacheDiagnostic_Cache", new Color(0f, 0.85f, 1f, 1f));
                return _embeddedCacheDiagnosticMaterial;
            }
        }

        private static Material EmbeddedCacheDiagnosticDoorMaterial
        {
            get
            {
                if (_embeddedCacheDiagnosticDoorMaterial == null)
                    _embeddedCacheDiagnosticDoorMaterial = CreateDiagnosticMaterial("LGU_EmbeddedCacheDiagnostic_Door", new Color(1f, 0.95f, 0.08f, 1f));
                return _embeddedCacheDiagnosticDoorMaterial;
            }
        }

        private static Material EmbeddedCacheDiagnosticDepthMaterial
        {
            get
            {
                if (_embeddedCacheDiagnosticDepthMaterial == null)
                    _embeddedCacheDiagnosticDepthMaterial = CreateDiagnosticMaterial("LGU_EmbeddedCacheDiagnostic_Depth", new Color(0.1f, 1f, 0.15f, 1f));
                return _embeddedCacheDiagnosticDepthMaterial;
            }
        }

        private static Material EmbeddedCacheDiagnosticBackMaterial
        {
            get
            {
                if (_embeddedCacheDiagnosticBackMaterial == null)
                    _embeddedCacheDiagnosticBackMaterial = CreateDiagnosticMaterial("LGU_EmbeddedCacheDiagnostic_Back", new Color(1f, 0.1f, 0.1f, 1f));
                return _embeddedCacheDiagnosticBackMaterial;
            }
        }

        private static Material CreateGeneratedMaterial(string name, Color color)
        {
            Shader shader = ResolveRuntimeVisualShader();
            Material material = new Material(shader) { name = name, hideFlags = HideFlags.HideAndDontSave };
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", color);
            ForceOpaque(material);
            return material;
        }

        private static Material CreateDiagnosticMaterial(string name, Color color)
        {
            Material material = CreateGeneratedMaterial(name, color);
            Color emissive = new Color(color.r * 1.75f, color.g * 1.75f, color.b * 1.75f, 1f);
            SetColorIfPresent(material, "_EmissionColor", emissive);
            SetColorIfPresent(material, "_EmissiveColor", emissive);
            material.EnableKeyword("_EMISSION");
            material.EnableKeyword("_MATERIAL_FEATURE_EMISSION");
            return material;
        }

        private static Material GetRuntimeContainerMaterial(Material source, string rendererName, int slot)
        {
            if (source != null && RuntimeContainerMaterials.TryGetValue(source, out Material cached))
                return cached;

            Shader shader = ResolveRuntimeVisualShader();
            if (shader == null)
                return source != null ? source : GeneratedContainerMaterial;

            string sourceName = source != null ? source.name : "Fallback";
            var material = new Material(shader)
            {
                name = "LGU_BreachContainerRuntime_" + sourceName,
                hideFlags = HideFlags.HideAndDontSave
            };

            Texture baseColor = GetTextureIfPresent(source, "_BaseColorMap")
                                ?? GetTextureIfPresent(source, "_MainTex")
                                ?? GetTextureIfPresent(source, "_BaseMap");
            if (baseColor != null)
            {
                SetTextureIfPresent(material, "_BaseColorMap", baseColor);
                SetTextureIfPresent(material, "_MainTex", baseColor);
                SetTextureIfPresent(material, "_BaseMap", baseColor);
                SetColorIfPresent(material, "_BaseColor", Color.white);
                SetColorIfPresent(material, "_Color", Color.white);
            }
            else
            {
                Color color = InferContainerColor(sourceName, rendererName, slot);
                SetColorIfPresent(material, "_BaseColor", color);
                SetColorIfPresent(material, "_Color", color);
            }

            Texture normal = GetTextureIfPresent(source, "_NormalMap")
                             ?? GetTextureIfPresent(source, "_BumpMap");
            if (normal != null)
            {
                SetTextureIfPresent(material, "_NormalMap", normal);
                SetTextureIfPresent(material, "_BumpMap", normal);
                material.EnableKeyword("_NORMALMAP");
                material.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
            }

            Texture metallic = GetTextureIfPresent(source, "_MetallicGlossMap")
                               ?? GetTextureIfPresent(source, "_MaskMap");
            if (metallic != null)
            {
                SetTextureIfPresent(material, "_MetallicGlossMap", metallic);
                SetTextureIfPresent(material, "_MaskMap", metallic);
            }

            Texture occlusion = GetTextureIfPresent(source, "_OcclusionMap");
            if (occlusion != null)
                SetTextureIfPresent(material, "_OcclusionMap", occlusion);

            SetFloatIfPresent(material, "_Metallic", 0f);
            SetFloatIfPresent(material, "_Smoothness", 0.34f);
            SetFloatIfPresent(material, "_SmoothnessRemapMax", 0.34f);
            SetFloatIfPresent(material, "_Glossiness", 0.34f);
            SetColorIfPresent(material, "_EmissionColor", Color.black);
            SetColorIfPresent(material, "_EmissiveColor", Color.black);
            ForceOpaque(material);

            if (source != null)
                RuntimeContainerMaterials[source] = material;

            return material;
        }

        private static Shader ResolveRuntimeVisualShader()
        {
            return Shader.Find("HDRP/Lit")
                   ?? Shader.Find("High Definition Render Pipeline/Lit")
                   ?? Shader.Find("HDRenderPipeline/Lit")
                   ?? Shader.Find("Universal Render Pipeline/Lit")
                   ?? Shader.Find("Standard")
                   ?? Shader.Find("Unlit/Color");
        }

        private static Color InferContainerColor(string materialName, string rendererName, int slot)
        {
            string haystack = ((materialName ?? string.Empty) + " " + (rendererName ?? string.Empty)).ToLowerInvariant();
            if (haystack.Contains("rust"))
                return new Color(0.42f, 0.18f, 0.09f, 1f);
            if (haystack.Contains("orange"))
                return new Color(0.63f, 0.28f, 0.08f, 1f);
            if (haystack.Contains("red"))
                return new Color(0.45f, 0.08f, 0.06f, 1f);
            if (haystack.Contains("blue"))
                return new Color(0.48f, 0.07f, 0.035f, 1f);
            if (haystack.Contains("floor") || haystack.Contains("roof") || slot > 0)
                return new Color(0.13f, 0.15f, 0.14f, 1f);

            return new Color(0.42f, 0.08f, 0.045f, 1f);
        }

        private static Transform FindDoorTransform(Transform root, bool left)
        {
            if (root == null)
                return null;

            Transform best = null;
            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                Transform candidate = transforms[i];
                if (candidate == null || candidate == root)
                    continue;

                string name = candidate.name.ToLowerInvariant();
                if (name.IndexOf("door") < 0)
                    continue;

                bool isLeft = name.Contains("left") || name.Contains("_l") || name.Contains(" l") || name.EndsWith("l");
                bool isRight = name.Contains("right") || name.Contains("_r") || name.Contains(" r") || name.EndsWith("r");
                if (left && isLeft)
                    return candidate;
                if (!left && isRight)
                    return candidate;

                best = best ?? candidate;
            }

            return best;
        }

        private static string BuildTransformPath(Transform transform)
        {
            if (transform == null)
                return string.Empty;

            string path = transform.name;
            Transform current = transform.parent;
            while (current != null)
            {
                path = current.name + "/" + path;
                current = current.parent;
            }

            return path;
        }

        private static string FormatVector(Vector3 value)
        {
            return $"{value.x:0.00},{value.y:0.00},{value.z:0.00}";
        }

        private static Texture GetTextureIfPresent(Material material, string property)
        {
            return material != null && material.HasProperty(property) ? material.GetTexture(property) : null;
        }

        private static void SetTextureIfPresent(Material material, string property, Texture texture)
        {
            if (material != null && texture != null && material.HasProperty(property))
                material.SetTexture(property, texture);
        }

        private static void SetColorIfPresent(Material material, string property, Color color)
        {
            if (material != null && material.HasProperty(property))
                material.SetColor(property, color);
        }

        private static void SetFloatIfPresent(Material material, string property, float value)
        {
            if (material != null && material.HasProperty(property))
                material.SetFloat(property, value);
        }

        private static void ForceOpaque(Material material)
        {
            if (material == null)
                return;

            material.renderQueue = 2000;
            material.SetOverrideTag("RenderType", "Opaque");
            material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHATEST_ON");
            material.DisableKeyword("_ALPHABLEND_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            SetFloatIfPresent(material, "_SurfaceType", 0f);
            SetFloatIfPresent(material, "_BlendMode", 0f);
            SetFloatIfPresent(material, "_AlphaCutoffEnable", 0f);
            SetFloatIfPresent(material, "_ZWrite", 1f);
            SetFloatIfPresent(material, "_SrcBlend", (float)BlendMode.One);
            SetFloatIfPresent(material, "_DstBlend", (float)BlendMode.Zero);
            SetFloatIfPresent(material, "_AlphaSrcBlend", (float)BlendMode.One);
            SetFloatIfPresent(material, "_AlphaDstBlend", (float)BlendMode.Zero);
        }

        private static int SizeNameToIndex(string sizeName)
        {
            switch (NormalizeContainerSizeName(sizeName))
            {
                case "small":
                    return 0;
                case "large":
                    return 2;
                default:
                    return 1;
            }
        }

        private static string IndexToSizeName(int index)
        {
            switch (index)
            {
                case 0:
                    return "small";
                case 2:
                    return "large";
                default:
                    return "medium";
            }
        }

        private static Transform FindChildByName(Transform root, string name)
        {
            if (root == null || string.IsNullOrWhiteSpace(name))
                return null;

            if (string.Equals(root.name, name, System.StringComparison.OrdinalIgnoreCase))
                return root;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindChildByName(root.GetChild(i), name);
                if (found != null)
                    return found;
            }

            return null;
        }

        private static void StripNestedRuntimeComponents(GameObject root)
        {
            if (root == null)
                return;

            Component[] components = root.GetComponentsInChildren<Component>(true);
            for (int i = components.Length - 1; i >= 0; i--)
            {
                Component component = components[i];
                if (component == null || component is Transform)
                    continue;

                if (component is NetworkObject ||
                    component is NetworkBehaviour ||
                    component is NetworkTransform ||
                    component is Rigidbody ||
                    component is AudioSource ||
                    component is Collider)
                {
                    Object.DestroyImmediate(component);
                }
            }
        }

        private static void DestroyUnityObject(Object obj)
        {
            if (obj == null)
                return;

            if (Application.isPlaying)
                Destroy(obj);
            else
                DestroyImmediate(obj);
        }
    }
}
