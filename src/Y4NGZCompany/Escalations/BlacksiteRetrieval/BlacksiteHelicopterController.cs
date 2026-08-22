using System;
using System.Linq;
using UnityEngine;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Escalations._Shared;
namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal sealed class BlacksiteHelicopterController : MonoBehaviour
    {
        private const float DefaultFlightSeconds = 32f;
        private const float DesiredVisualLength = 13.5f;
        private const float RotorSpinDegreesPerSecond = 1280f;
        private const float RotorStopSeconds = 4f;
        private const float RotorSpinupSeconds = 4.5f;
        private const float RotorClientSmoothingRate = 1f;
        private const float RotorMinPitch = 0.75f;
        private const float RotorMaxPitch = 1.08f;
        private const float LandingHorizontalPhase = 0.72f;
        private const float DepartureVerticalPhase = 0.35f;
        private const float ModelForwardYawOffset = 90f;

        private Vector3 _startPosition;
        private Vector3 _landingPosition;
        private Quaternion _landingRotation;
        private Vector3 _departureStartPosition;
        private Vector3 _departureEndPosition;
        private Quaternion _departureRotation;
        private float _startTime;
        private float _flightSeconds = DefaultFlightSeconds;
        private float _departureStartTime;
        private float _departureFlightSeconds = 24f;
        private bool _landing;
        private bool _landed;
        private bool _touchdown;
        private bool _troopsReleased;
        private bool _departing;
        private bool _departed;
        private bool _departureSpinupComplete;
        private bool _visualsRepaired;
        private bool _visualScaleNormalized;
        private bool _wholeModelAnimationDisabled;
        private bool _rotorsSearched;
        private bool _rotorPlacementAdjusted;
        private bool _doorRenderersSearched;
        private bool _doorsOpen;
        private float _rotorSpeed01 = 1f;
        private float _rotorRampStartTime;
        private AudioSource _rotorAudio;
        private BoxCollider _collider;
        private BlacksiteRetrievalMissionController _mission;
        private Transform[] _manualRotorTransforms = Array.Empty<Transform>();
        private Renderer[] _doorRenderers = Array.Empty<Renderer>();

        internal void InitializeServer(Vector3 startPosition, Vector3 landingPosition, Quaternion landingRotation, float flightSeconds)
        {
            _startPosition = startPosition;
            _landingPosition = landingPosition;
            _landingRotation = landingRotation;
            _flightSeconds = Mathf.Max(3f, flightSeconds);
            _startTime = Time.time;
            _landing = true;
            _landed = false;
            _touchdown = false;
            _troopsReleased = false;
            _departing = false;
            _departed = false;
            _departureSpinupComplete = false;
            _rotorSpeed01 = 1f;
            transform.SetPositionAndRotation(startPosition, ComputeFlightRotation(landingPosition - startPosition, landingRotation, 1f));
            EnsureRuntimeShape();
            SetDoorOpen(false);
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Helicopter flight initialized start={startPosition}, landing={landingPosition}, duration={_flightSeconds:0.0}s.");
        }

        internal void BeginDepartureServer(Vector3 endPosition, float flightSeconds)
        {
            if (_departing || _departed)
                return;

            _departureStartPosition = transform.position;
            _departureEndPosition = endPosition;
            Vector3 look = _departureEndPosition - _departureStartPosition;
            look.y = 0f;
            _departureRotation = look.sqrMagnitude > 1f ? Quaternion.LookRotation(look.normalized, Vector3.up) : transform.rotation;
            _departureFlightSeconds = Mathf.Max(8f, flightSeconds);
            _rotorRampStartTime = Time.time;
            _departureStartTime = Time.time;
            _landing = false;
            _landed = false;
            _touchdown = false;
            _departureSpinupComplete = false;
            _departing = true;
            _rotorSpeed01 = 0f;
            SetDoorOpen(false);
            transform.rotation = ComputeFlightRotation(_departureEndPosition - _departureStartPosition, _departureRotation, 0.2f);
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Helicopter departure spinup initialized start={_departureStartPosition}, end={_departureEndPosition}, duration={_departureFlightSeconds:0.0}s.");
        }

        private void Start()
        {
            EnsureRuntimeShape();
            SetDoorOpen(_doorsOpen);
            DisableWholeModelAnimation();
            EnsureRotorAudio();
        }

        private void Update()
        {
            EnsureRuntimeShape();
            DisableWholeModelAnimation();
            UpdateReplicatedRotorSpeed();
            SpinRotorsManually();
            UpdateRotorAudio();

            if (!IsServerAuthority())
                return;

            if (_landing && !_landed)
                UpdateLandingFlight();
            else if (_departing && !_departed)
                UpdateDepartureFlight();
        }

        private void UpdateReplicatedRotorSpeed()
        {
            if (_mission == null)
                _mission = GetComponent<BlacksiteRetrievalMissionController>();
            if (_mission == null)
                return;

            // Only the server runs the flight state machine, so remote peers follow the mission's
            // replicated rotor target instead of holding the initial full-speed value forever.
            if (IsServerAuthority())
            {
                _mission.SetRotorSpeedTargetServer(_rotorSpeed01);
                return;
            }

            _rotorSpeed01 = Mathf.MoveTowards(
                _rotorSpeed01,
                _mission.RotorSpeedTarget,
                Time.deltaTime * RotorClientSmoothingRate);
        }

        private void UpdateLandingFlight()
        {
            if (_touchdown)
            {
                float stopT = Mathf.Clamp01((Time.time - _rotorRampStartTime) / RotorStopSeconds);
                _rotorSpeed01 = 1f - Mathf.SmoothStep(0f, 1f, stopT);
                transform.SetPositionAndRotation(_landingPosition, GetLandingDisplayRotation());

                if (stopT < 1f || _troopsReleased)
                    return;

                _troopsReleased = true;
                _landing = false;
                _landed = true;
                _rotorSpeed01 = 0f;
                SetDoorOpen(true);
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Helicopter rotors stopped; releasing soldiers at {_landingPosition}.");
                MoonEscalationState.NotifyBlacksiteHelicopterLanded(this, _landingPosition, _landingRotation);
                return;
            }

            float t = Mathf.Clamp01((Time.time - _startTime) / _flightSeconds);
            Vector3 hoverPosition = _landingPosition;
            hoverPosition.y = Mathf.Max(_landingPosition.y + 28f, _startPosition.y);

            Vector3 position;
            if (t < LandingHorizontalPhase)
            {
                float horizontalT = Mathf.SmoothStep(0f, 1f, t / LandingHorizontalPhase);
                position = Vector3.Lerp(_startPosition, hoverPosition, horizontalT);
                position.y = hoverPosition.y;
            }
            else
            {
                float verticalT = Mathf.SmoothStep(0f, 1f, (t - LandingHorizontalPhase) / (1f - LandingHorizontalPhase));
                position = Vector3.Lerp(hoverPosition, _landingPosition, verticalT);
            }

            Vector3 movement = t < LandingHorizontalPhase
                ? hoverPosition - _startPosition
                : _landingPosition - hoverPosition;
            SetFlightPose(position, movement, _landingRotation, t < LandingHorizontalPhase ? 1f : 0.35f);

            if (t < 1f)
                return;

            _touchdown = true;
            _rotorRampStartTime = Time.time;
            _rotorSpeed01 = 1f;
            transform.SetPositionAndRotation(_landingPosition, GetLandingDisplayRotation());
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Helicopter touched down at {_landingPosition}; waiting for rotor stop before deployment.");
        }

        private void UpdateDepartureFlight()
        {
            if (!_departureSpinupComplete)
            {
                float spinupT = Mathf.Clamp01((Time.time - _rotorRampStartTime) / RotorSpinupSeconds);
                _rotorSpeed01 = Mathf.SmoothStep(0f, 1f, spinupT);
                transform.SetPositionAndRotation(_departureStartPosition, ComputeFlightRotation(_departureEndPosition - _departureStartPosition, _departureRotation, 0.2f));

                if (spinupT < 1f)
                    return;

                _departureSpinupComplete = true;
                _departureStartTime = Time.time;
                _rotorSpeed01 = 1f;
                ContractsBootstrap.Log?.LogInfo("[MoonContracts.Blacksite] Helicopter rotors at takeoff speed; departing.");
            }

            float t = Mathf.Clamp01((Time.time - _departureStartTime) / _departureFlightSeconds);
            Vector3 hoverPosition = _departureStartPosition + Vector3.up * 34f;

            Vector3 position;
            if (t < DepartureVerticalPhase)
            {
                float verticalT = Mathf.SmoothStep(0f, 1f, t / DepartureVerticalPhase);
                position = Vector3.Lerp(_departureStartPosition, hoverPosition, verticalT);
            }
            else
            {
                float horizontalT = Mathf.SmoothStep(0f, 1f, (t - DepartureVerticalPhase) / (1f - DepartureVerticalPhase));
                position = Vector3.Lerp(hoverPosition, _departureEndPosition, horizontalT);
            }

            Vector3 movement = t < DepartureVerticalPhase
                ? hoverPosition - _departureStartPosition
                : _departureEndPosition - hoverPosition;
            SetFlightPose(position, movement, _departureRotation, t < DepartureVerticalPhase ? 0.45f : 1f);

            if (t < 1f)
                return;

            _departing = false;
            _departed = true;
            transform.SetPositionAndRotation(_departureEndPosition, _departureRotation);
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Helicopter departed to {_departureEndPosition}.");
            MoonEscalationState.NotifyBlacksiteHelicopterDeparted(this);
        }

        private void SetFlightPose(Vector3 position, Vector3 movement, Quaternion fallbackRotation, float tilt01)
        {
            Quaternion target = ComputeFlightRotation(movement, fallbackRotation, tilt01);
            float rotationBlend = Mathf.Clamp01(Time.deltaTime * 12f);
            Quaternion rotation = Quaternion.Slerp(transform.rotation, target, rotationBlend);
            transform.SetPositionAndRotation(position, rotation);
        }

        private Quaternion GetLandingDisplayRotation()
        {
            return ComputeFlightRotation(_landingPosition - _startPosition, _landingRotation, 0f);
        }

        private static Quaternion ComputeFlightRotation(Vector3 movement, Quaternion fallbackRotation, float tilt01)
        {
            Vector3 flat = movement;
            flat.y = 0f;
            Quaternion look = flat.sqrMagnitude > 0.25f
                ? Quaternion.LookRotation(flat.normalized, Vector3.up)
                : fallbackRotation;

            float speedTilt = Mathf.Clamp01(tilt01);
            float pitch = Mathf.Lerp(0f, -7f, speedTilt);
            // The wobble amplitudes reach zero at tilt01 == 0 so a grounded helicopter sits still.
            float roll = Mathf.Sin(Time.time * 1.75f) * Mathf.Lerp(0f, 1.35f, speedTilt);
            float yawWobble = Mathf.Sin(Time.time * 0.93f) * Mathf.Lerp(0f, 0.55f, speedTilt);
            return look * Quaternion.Euler(pitch, yawWobble + ModelForwardYawOffset, roll);
        }

        private void EnsureRuntimeShape()
        {
            NormalizeVisualScale();

            if (!_visualsRepaired)
            {
                RepairRendererMaterials();
                _visualsRepaired = true;
            }

            if (_collider != null)
                return;

            _collider = GetComponent<BoxCollider>();
            if (_collider == null)
                _collider = gameObject.AddComponent<BoxCollider>();

            _collider.enabled = false;
            _collider.isTrigger = true;
            _collider.center = new Vector3(0f, 2.6f, 0f);
            _collider.size = new Vector3(7.25f, 4.6f, 15f);
        }

        private void RepairRendererMaterials()
        {
            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null)
                    continue;

                renderer.enabled = true;
                renderer.forceRenderingOff = false;
                var materials = renderer.materials;
                for (int i = 0; i < materials.Length; i++)
                {
                    Material material = materials[i];
                    if (material == null)
                        continue;

                    ForceOpaque(material);
                    Color color = GetMaterialColor(material, new Color(0.1f, 0.12f, 0.12f, 1f));
                    if (color.a < 0.92f)
                        SetMaterialColor(material, new Color(color.r, color.g, color.b, 1f));
                }
                renderer.materials = materials;
            }
        }

        private void SetDoorOpen(bool open)
        {
            _doorsOpen = open;
            if (!_doorRenderersSearched)
            {
                _doorRenderersSearched = true;
                _doorRenderers = GetComponentsInChildren<Renderer>(true)
                    .Where(IsDoorRenderer)
                    .ToArray();
                if (_doorRenderers.Length > 0)
                    ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Helicopter door renderers found: {_doorRenderers.Length}.");
            }

            if (_doorRenderers == null)
                return;

            foreach (Renderer renderer in _doorRenderers)
            {
                if (renderer != null)
                    renderer.enabled = open;
            }
        }

        private static bool IsDoorRenderer(Renderer renderer)
        {
            if (renderer == null)
                return false;
            Transform current = renderer.transform;
            while (current != null)
            {
                if ((current.name ?? string.Empty).IndexOf("door", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
                current = current.parent;
            }
            return false;
        }

        private void NormalizeVisualScale()
        {
            if (_visualScaleNormalized)
                return;

            _visualScaleNormalized = true;
            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            foreach (Renderer renderer in renderers)
            {
                if (renderer == null)
                    continue;

                renderer.enabled = true;
                renderer.forceRenderingOff = false;
            }

            if (TryCalculateRendererBounds(out Bounds before))
            {
                float largest = Mathf.Max(before.size.x, before.size.y, before.size.z);
                if (largest > 0.01f)
                {
                    Transform visualRoot = transform.Find("Visual") ?? transform;
                    float multiplier = Mathf.Clamp(DesiredVisualLength / largest, 0.15f, 16f);
                    visualRoot.localScale *= multiplier;
                    if (TryCalculateRendererBounds(out Bounds after))
                        ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Helicopter FBX visual resized from bounds={before.size} to bounds={after.size} using multiplier={multiplier:0.00}.");
                }
            }
        }

        private void DisableWholeModelAnimation()
        {
            if (_wholeModelAnimationDisabled)
                return;

            _wholeModelAnimationDisabled = true;
            Animation animation = GetComponentInChildren<Animation>(true);
            if (animation != null)
            {
                try
                {
                    animation.playAutomatically = false;
                    animation.Stop();
                }
                catch (Exception e)
                {
                    ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Blacksite] Helicopter animation stop skipped: {e.Message}");
                }
            }

            Animator animator = GetComponentInChildren<Animator>(true);
            if (animator != null)
            {
                animator.enabled = false;
                animator.applyRootMotion = false;
            }
        }

        private void EnsureRotorAudio()
        {
            if (_rotorAudio != null)
                return;

            var audioObject = new GameObject("BlacksiteHelicopterRotorAudio");
            audioObject.transform.SetParent(transform, false);
            audioObject.transform.localPosition = new Vector3(0f, 2.5f, 0f);
            _rotorAudio = audioObject.AddComponent<AudioSource>();
            _rotorAudio.clip = ContractAssetLoader.BlacksiteHelicopterRotorClip;
            _rotorAudio.loop = true;
            _rotorAudio.playOnAwake = false;
            _rotorAudio.spatialBlend = 1f;
            _rotorAudio.rolloffMode = AudioRolloffMode.Linear;
            _rotorAudio.minDistance = 12f;
            _rotorAudio.maxDistance = 110f;
            _rotorAudio.priority = 64;
            _rotorAudio.volume = 0f;
            _rotorAudio.pitch = RotorMinPitch;
            if (_rotorAudio.clip != null)
                _rotorAudio.Play();
        }

        private void UpdateRotorAudio()
        {
            EnsureRotorAudio();
            if (_rotorAudio == null)
                return;

            if (_rotorAudio.clip == null)
            {
                _rotorAudio.clip = ContractAssetLoader.BlacksiteHelicopterRotorClip;
                if (_rotorAudio.clip != null)
                    _rotorAudio.Play();
            }

            float speed = Mathf.Clamp01(_rotorSpeed01);
            _rotorAudio.pitch = Mathf.Lerp(RotorMinPitch, RotorMaxPitch, speed);
            _rotorAudio.volume = Mathf.Lerp(0f, 0.88f, speed);
            if (_rotorAudio.clip != null && !_rotorAudio.isPlaying)
                _rotorAudio.Play();
        }

        private void SpinRotorsManually()
        {
            if (!_rotorsSearched)
            {
                _rotorsSearched = true;
                NormalizeRotorPlacement();
                _manualRotorTransforms = SelectRotorTransforms();
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Helicopter manual rotor fallback found {_manualRotorTransforms.Length} rotor transforms.");
            }

            if (_manualRotorTransforms == null)
                return;

            float degrees = RotorSpinDegreesPerSecond * Mathf.Clamp01(_rotorSpeed01) * Time.deltaTime;
            if (degrees <= 0.001f)
                return;

            foreach (Transform rotor in _manualRotorTransforms)
            {
                if (rotor == null)
                    continue;

                rotor.Rotate(ResolveRotorAxis(rotor), degrees, Space.Self);
            }
        }

        private void NormalizeRotorPlacement()
        {
            if (_rotorPlacementAdjusted)
                return;

            _rotorPlacementAdjusted = true;
            Transform spinner = GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(t => string.Equals(t.name, "SPINNER", StringComparison.OrdinalIgnoreCase));
            if (spinner == null)
                return;

            Vector3 before = spinner.localPosition;
            spinner.localPosition = new Vector3(0.04f, before.y, 0f);
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Helicopter main rotor repositioned from local={before} to local={spinner.localPosition}.");
        }

        private Transform[] SelectRotorTransforms()
        {
            Transform[] transforms = GetComponentsInChildren<Transform>(true);
            Transform[] preferred = transforms
                .Where(IsPreferredRotorTransform)
                .Distinct()
                .ToArray();

            if (preferred.Length > 0)
                return preferred;

            return transforms
                .Where(IsLikelyRotorTransform)
                .Distinct()
                .ToArray();
        }

        private static bool IsPreferredRotorTransform(Transform transform)
        {
            if (transform == null)
                return false;

            string name = transform.name ?? string.Empty;
            if (name.IndexOf("blade", StringComparison.OrdinalIgnoreCase) >= 0)
                return false;

            return name.IndexOf("spinner", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("rotor", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("propeller", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsLikelyRotorTransform(Transform transform)
        {
            if (transform == null)
                return false;

            string name = transform.name ?? string.Empty;
            return name.IndexOf("rotor", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("blade", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("spinner", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("spin", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("propeller", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("prop", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static Vector3 ResolveRotorAxis(Transform rotor)
        {
            string name = rotor != null ? rotor.name ?? string.Empty : string.Empty;
            if (name.IndexOf("tail", StringComparison.OrdinalIgnoreCase) >= 0)
                return Vector3.right;

            return Vector3.forward;
        }

        private bool TryCalculateRendererBounds(out Bounds bounds)
        {
            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            bounds = default;
            bool initialized = false;
            foreach (Renderer renderer in renderers)
            {
                if (renderer == null)
                    continue;

                if (!initialized)
                {
                    bounds = renderer.bounds;
                    initialized = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            return initialized;
        }

        private static void ForceOpaque(Material material)
        {
            material.renderQueue = 2000;
            material.SetOverrideTag("RenderType", "Opaque");
            material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHATEST_ON");
            material.DisableKeyword("_ALPHABLEND_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            TrySetFloat(material, "_SurfaceType", 0f);
            TrySetFloat(material, "_BlendMode", 0f);
            TrySetFloat(material, "_ZWrite", 1f);
            TrySetFloat(material, "_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
            TrySetFloat(material, "_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
            TrySetFloat(material, "_AlphaSrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
            TrySetFloat(material, "_AlphaDstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
        }

        private static Color GetMaterialColor(Material material, Color fallback)
        {
            if (material.HasProperty("_BaseColor"))
                return material.GetColor("_BaseColor");
            if (material.HasProperty("_Color"))
                return material.GetColor("_Color");
            return fallback;
        }

        private static void SetMaterialColor(Material material, Color color)
        {
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", color);
        }

        private static void TrySetFloat(Material material, string property, float value)
        {
            if (material != null && material.HasProperty(property))
                material.SetFloat(property, value);
        }

        private static bool IsServerAuthority()
        {
            return RoundManager.Instance != null && RoundManager.Instance.IsServer;
        }
    }
}
