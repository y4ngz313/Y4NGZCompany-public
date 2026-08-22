using GameNetcodeStuff;
using UnityEngine;

using Y4NGZCompany.Contracts._Shared;
namespace Y4NGZCompany.Contracts.Survey
{
    internal class SurveyDroneItem : MonoBehaviour
    {
        private static AudioClip _beepClip;

        private int _index;
        private bool _initialized;
        private bool _placed;
        private float _nextBeepTime;
        private ulong _lastHolderClientId = ulong.MaxValue;
        private GrabbableObject _grabbable;
        private AudioSource _audio;
        private GameObject _pointer;
        private Renderer _pointerRenderer;
        private Light _signalLight;
        private ScanNodeProperties _scanNode;
        private Material _signalMaterial;

        internal void Initialize(int index)
        {
            _index = index;
            _initialized = true;
            _grabbable = GetComponent<GrabbableObject>();
            _scanNode = GetComponentInChildren<ScanNodeProperties>();
            EnsureVisuals();
            UpdateScanNode();
        }

        private void Start()
        {
            if (!_initialized)
                Initialize(_index);
        }

        private void Update()
        {
            if (!_initialized)
                Initialize(_index);

            if (!MoonContractState.TryGetSurveyTarget(
                    _index,
                    out Vector3 target,
                    out float radius,
                    out float floorY,
                    out string label,
                    out bool statePlaced))
                return;

            if (_grabbable != null && _grabbable.isHeld && _grabbable.playerHeldBy != null)
                _lastHolderClientId = _grabbable.playerHeldBy.actualClientId;

            if (statePlaced && !_placed)
                SetPlacedLocal();

            if (!_placed && _grabbable != null && !_grabbable.isHeld && MoonContractState.IsSurveyDroneInTarget(_index, transform.position))
            {
                MoonContractState.MarkSurveyDronePlaced(_index, _lastHolderClientId);
                SetPlacedLocal();
            }

            UpdateSignal(target, radius, floorY);
            UpdateScanNode(label);
        }

        private void EnsureVisuals()
        {
            if (_audio == null)
            {
                _audio = gameObject.GetComponent<AudioSource>();
                if (_audio == null)
                    _audio = gameObject.AddComponent<AudioSource>();
                _audio.spatialBlend = 1f;
                _audio.volume = 0.35f;
                _audio.maxDistance = 14f;
                _audio.playOnAwake = false;
            }

            if (_pointer != null)
                return;

            _pointer = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _pointer.name = "SurveyDirectionPointer";
            _pointer.transform.SetParent(transform, worldPositionStays: true);
            _pointer.transform.localScale = new Vector3(0.06f, 0.06f, 0.55f);

            var collider = _pointer.GetComponent<Collider>();
            if (collider != null)
                Destroy(collider);

            _pointerRenderer = _pointer.GetComponent<Renderer>();
            Shader shader = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
            _signalMaterial = shader != null ? new Material(shader) : null;
            if (_signalMaterial != null && _pointerRenderer != null)
                _pointerRenderer.material = _signalMaterial;

            var lightObject = new GameObject("SurveySignalLight");
            lightObject.transform.SetParent(transform, false);
            lightObject.transform.localPosition = new Vector3(0f, 0.18f, 0f);
            _signalLight = lightObject.AddComponent<Light>();
            _signalLight.type = LightType.Point;
            _signalLight.range = 1.35f;
            _signalLight.intensity = 1.1f;
        }

        private void UpdateSignal(Vector3 target, float radius, float floorY)
        {
            EnsureVisuals();

            Vector3 origin = transform.position + Vector3.up * 0.35f;
            Vector3 toTarget = target - origin;
            float flatDistance = Vector2.Distance(
                new Vector2(transform.position.x, transform.position.z),
                new Vector2(target.x, target.z));
            float verticalDelta = floorY - transform.position.y;
            bool wrongFloor = Mathf.Abs(verticalDelta) > 7f;
            bool localHeld = IsHeldByLocalPlayer();
            float closeness = Mathf.Clamp01(1f - flatDistance / 55f);

            Color color;
            if (_placed)
            {
                color = new Color(0.15f, 1f, 0.45f, 1f);
            }
            else if (wrongFloor)
            {
                color = verticalDelta > 0f
                    ? new Color(0.15f, 0.55f, 1f, 1f)
                    : new Color(0.85f, 0.25f, 1f, 1f);
            }
            else if (flatDistance <= radius)
            {
                color = new Color(0.1f, 1f, 0.25f, 1f);
            }
            else if (closeness > 0.55f)
            {
                color = Color.Lerp(new Color(1f, 0.75f, 0.1f, 1f), new Color(0.1f, 1f, 0.25f, 1f), (closeness - 0.55f) / 0.45f);
            }
            else
            {
                color = Color.Lerp(new Color(1f, 0.15f, 0.05f, 1f), new Color(1f, 0.75f, 0.1f, 1f), closeness / 0.55f);
            }

            ApplySignalColor(color);

            _pointer.SetActive(localHeld || _placed || flatDistance <= radius * 1.35f);
            if (_pointer.activeSelf)
            {
                _pointer.transform.position = origin;
                if (toTarget.sqrMagnitude > 0.01f && !_placed)
                    _pointer.transform.rotation = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
                else
                    _pointer.transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            }

            if (localHeld && !_placed && Time.time >= _nextBeepTime)
            {
                float interval = Mathf.Lerp(1.15f, 0.16f, Mathf.Clamp01(closeness + (flatDistance <= radius ? 0.3f : 0f)));
                _audio.pitch = wrongFloor
                    ? (verticalDelta > 0f ? 1.35f : 0.72f)
                    : Mathf.Lerp(0.85f, 1.25f, closeness);
                _audio.PlayOneShot(GetBeepClip(), wrongFloor ? 0.28f : 0.42f);
                _nextBeepTime = Time.time + interval;
            }
        }

        private bool IsHeldByLocalPlayer()
        {
            PlayerControllerB localPlayer = GameNetworkManager.Instance?.localPlayerController;
            return _grabbable != null
                && localPlayer != null
                && _grabbable.isHeld
                && !_grabbable.isPocketed
                && _grabbable.playerHeldBy == localPlayer;
        }

        private void ApplySignalColor(Color color)
        {
            if (_signalLight != null)
                _signalLight.color = color;

            if (_signalMaterial != null)
            {
                if (_signalMaterial.HasProperty("_BaseColor"))
                    _signalMaterial.SetColor("_BaseColor", color);
                if (_signalMaterial.HasProperty("_EmissiveColor"))
                    _signalMaterial.SetColor("_EmissiveColor", color * 1.8f);
                if (_signalMaterial.HasProperty("_Color"))
                    _signalMaterial.SetColor("_Color", color);
            }
            else if (_pointerRenderer != null)
            {
                _pointerRenderer.material.color = color;
            }
        }

        private void SetPlacedLocal()
        {
            _placed = true;

            if (_grabbable != null)
            {
                _grabbable.grabbable = false;
                _grabbable.grabbableToEnemies = false;
                _grabbable.EnablePhysics(enable: false);
                if (_grabbable.propBody != null)
                    _grabbable.propBody.isKinematic = true;
            }

            ApplySignalColor(new Color(0.15f, 1f, 0.45f, 1f));
            if (_audio != null)
                _audio.PlayOneShot(GetBeepClip(), 0.55f);
        }

        private void UpdateScanNode(string label = null)
        {
            if (_scanNode == null)
                return;

            _scanNode.headerText = $"Survey Drone {_index + 1}";
            _scanNode.subText = _placed
                ? "Survey locked"
                : string.IsNullOrWhiteSpace(label)
                    ? "Company survey equipment"
                    : $"Target: {label}";
            _scanNode.scrapValue = 0;
        }

        private static AudioClip GetBeepClip()
        {
            if (_beepClip != null)
                return _beepClip;

            const int sampleRate = 22050;
            const float duration = 0.08f;
            int samples = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sampleRate;
                float envelope = Mathf.Clamp01(1f - i / (float)samples);
                data[i] = Mathf.Sin(2f * Mathf.PI * 980f * t) * envelope * 0.45f;
            }

            _beepClip = AudioClip.Create("LGU Survey Drone Beep", samples, 1, sampleRate, stream: false);
            _beepClip.SetData(data, 0);
            return _beepClip;
        }
    }
}
