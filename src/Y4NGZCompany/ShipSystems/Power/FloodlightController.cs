using UnityEngine;
using Y4NGZCompany.ShipSystems.Layout;

namespace Y4NGZCompany.ShipSystems.Power
{
    internal sealed class FloodlightController
    {
        private readonly ShipSystemsController _controller;
        private GameObject _root;
        private Transform _pivot;
        private Light _spot;

        internal FloodlightController(ShipSystemsController controller)
        {
            _controller = controller;
        }

        internal void Ensure()
        {
            if (!_controller.HasUpgrade(ShipUpgradeId.Floodlight))
            {
                Destroy();
                return;
            }

            StartOfRound sor = StartOfRound.Instance;
            if (sor == null || sor.elevatorTransform == null)
            {
                Destroy();
                return;
            }

            if (_root != null) return;

            _root = new GameObject("LGUShipSystems_RoofFloodlight");
            _root.transform.SetParent(sor.elevatorTransform, worldPositionStays: false);
            _root.transform.localPosition = new Vector3(0f, 4.85f, -2.6f);
            _root.transform.localRotation = Quaternion.identity;

            GameObject mast = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            mast.name = "FloodlightMast";
            mast.transform.SetParent(_root.transform, false);
            mast.transform.localPosition = new Vector3(0f, -0.42f, 0f);
            mast.transform.localScale = new Vector3(0.08f, 0.42f, 0.08f);
            ApplyMaterial(mast, new Color(0.10f, 0.12f, 0.11f, 1f));

            GameObject pivotGo = new GameObject("FloodlightPivot");
            pivotGo.transform.SetParent(_root.transform, false);
            _pivot = pivotGo.transform;

            GameObject housing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            housing.name = "FloodlightHousing";
            housing.transform.SetParent(_pivot, false);
            housing.transform.localPosition = new Vector3(0f, 0f, 0.32f);
            housing.transform.localScale = new Vector3(0.52f, 0.24f, 0.36f);
            ApplyMaterial(housing, new Color(0.13f, 0.14f, 0.12f, 1f));

            GameObject lens = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            lens.name = "FloodlightLens";
            lens.transform.SetParent(_pivot, false);
            lens.transform.localPosition = new Vector3(0f, 0f, 0.53f);
            lens.transform.localEulerAngles = new Vector3(90f, 0f, 0f);
            lens.transform.localScale = new Vector3(0.22f, 0.025f, 0.22f);
            ApplyMaterial(lens, new Color(1.0f, 0.86f, 0.42f, 1f));

            GameObject lightGo = new GameObject("FloodlightSpot");
            lightGo.transform.SetParent(_pivot, false);
            lightGo.transform.localPosition = new Vector3(0f, -0.02f, 0.62f);
            lightGo.transform.localRotation = Quaternion.identity;
            _spot = lightGo.AddComponent<Light>();
            _spot.type = LightType.Spot;
            _spot.range = 62f;
            _spot.spotAngle = 58f;
            _spot.intensity = 7200f;
            _spot.color = new Color(1.0f, 0.86f, 0.55f, 1f);
        }

        internal void Tick()
        {
            if (_root == null) return;
            bool active = _controller.HasUpgrade(ShipUpgradeId.Floodlight) &&
                          _controller.ShipPowerOnline &&
                          !_controller.BatteryBroken &&
                          StartOfRound.Instance != null &&
                          StartOfRound.Instance.shipHasLanded;

            if (_spot != null)
                _spot.enabled = active;

            if (_pivot != null && active)
                _pivot.Rotate(Vector3.up, 42f * Time.deltaTime, Space.Self);
        }

        internal void Destroy()
        {
            if (_root != null)
                Object.Destroy(_root);
            _root = null;
            _pivot = null;
            _spot = null;
        }

        private static void ApplyMaterial(GameObject go, Color color)
        {
            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer == null) return;
            Shader shader = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
            Material mat = shader != null ? new Material(shader) : new Material(Shader.Find("Diffuse"));
            mat.color = color;
            renderer.material = mat;
        }
    }
}
