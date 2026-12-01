using System;
using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.Upgrades.FlashlightShelf;

namespace UnityEngine
{
    public class Object
    {
        public static readonly List<GameObject> Scene = new List<GameObject>();
        public static GameObject Instantiate(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent)
        {
            var clone = new GameObject(prefab.name + "(Clone)");
            clone.transform.position = position;
            clone.transform.rotation = rotation;
            clone.transform.SetParent(parent, true);
            GrabbableObject source = prefab.GetComponent<GrabbableObject>();
            if (source != null)
            {
                GrabbableObject item = source is FlashlightItem ? clone.AddComponent<FlashlightItem>() : clone.AddComponent<GrabbableObject>();
                item.itemProperties = source.itemProperties;
                item.insertedBattery = new Battery { charge = source.insertedBattery?.charge ?? 1f };
            }
            if (prefab.GetComponent<Unity.Netcode.NetworkObject>() != null)
                clone.AddComponent<Unity.Netcode.NetworkObject>();
            return clone;
        }
        public static void Destroy(Object value)
        {
            if (value is not GameObject go) return;
            while (go.transform.childCount > 0)
                Destroy(go.transform.GetChild(0).gameObject);
            go.transform.SetParent(null);
            go.Destroyed = true;
            Scene.Remove(go);
        }
        public static T[] FindObjectsOfType<T>() where T : class
        {
            var found = new List<T>();
            foreach (GameObject go in Scene)
                if (!go.Destroyed && go.GetComponent<T>() is T component) found.Add(component);
            return found.ToArray();
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform => gameObject.transform;
        public T GetComponent<T>() where T : class => gameObject.GetComponent<T>();
    }
    public class MonoBehaviour : Component { }
    public sealed class Renderer : Component { public bool enabled; }
    public sealed class AssetBundle : Object { }
    public sealed class GameObject : Object
    {
        private readonly Dictionary<Type, Component> _components = new Dictionary<Type, Component>();
        public string name;
        public bool activeSelf = true;
        public bool Destroyed;
        public readonly Transform transform;
        public GameObject(string name = "Object") { this.name = name; transform = new Transform { gameObject = this }; Scene.Add(this); }
        public T AddComponent<T>() where T : Component, new()
        {
            T component = new T { gameObject = this };
            _components[typeof(T)] = component;
            return component;
        }
        public T GetComponent<T>() where T : class
        {
            foreach (Component component in _components.Values) if (component is T found) return found;
            return null;
        }
        public void SetActive(bool active) { activeSelf = active; }
    }
    public class Transform : Component
    {
        private readonly List<Transform> _children = new List<Transform>();
        private Transform _parent;
        private Vector3 _position, _localPosition;
        public Vector3 position
        {
            get => _parent == null ? _position : _parent.position + _localPosition;
            set { _position = value; _localPosition = _parent == null ? value : value - _parent.position; }
        }
        public Quaternion rotation = Quaternion.identity;
        public Vector3 localPosition
        {
            get => _localPosition;
            set { _localPosition = value; _position = _parent == null ? value : _parent.position + value; }
        }
        public Quaternion localRotation = Quaternion.identity;
        public Vector3 localScale = Vector3.one;
        public Transform parent => _parent;
        public int childCount => _children.Count;
        public Transform GetChild(int i) => _children[i];
        public void SetParent(Transform parent, bool worldPositionStays = true)
        {
            Vector3 world = position;
            _parent?._children.Remove(this);
            _parent = parent;
            parent?._children.Add(this);
            if (worldPositionStays) position = world;
            else _position = position;
        }
        public Transform Find(string name)
        {
            foreach (Transform child in _children) if (child.gameObject.name == name) return child;
            return null;
        }
        public void SetPositionAndRotation(Vector3 point, Quaternion facing) { position = point; rotation = facing; }
        public Vector3 TransformPoint(Vector3 local) => position + local;
        public Vector3 InverseTransformPoint(Vector3 world) => world - position;
    }
    public readonly struct Quaternion
    {
        public readonly float x, y, z, w;
        public Quaternion(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public static Quaternion identity => new Quaternion(0, 0, 0, 1);
        public static Quaternion Euler(float x, float y, float z)
        {
            double halfYaw = y * Math.PI / 360d;
            return new Quaternion(0f, (float)Math.Sin(halfYaw), 0f, (float)Math.Cos(halfYaw));
        }
    }
    public class BoxCollider : Component
    {
        public Bounds bounds = new Bounds(Vector3.zero, new Vector3(20, 20, 20));
    }
    public static class Time { public static int frameCount; }
}

namespace Unity.Netcode
{
    public sealed class NetworkManager
    {
        public static NetworkManager Singleton;
        public bool IsServer;
        public bool IsListening;
        public int Spawns, Despawns;
    }
    public class NetworkObject : UnityEngine.Component
    {
        public bool IsSpawned;
        public void Spawn() { IsSpawned = true; NetworkManager.Singleton.Spawns++; }
        public void Despawn(bool destroy) { IsSpawned = false; NetworkManager.Singleton.Despawns++; if (destroy) UnityEngine.Object.Destroy(gameObject); }
    }
    public readonly struct NetworkObjectReference
    {
        private readonly NetworkObject _value;
        public NetworkObjectReference(NetworkObject value) { _value = value; }
        public bool TryGet(out NetworkObject value) { value = _value != null && _value.IsSpawned && !_value.gameObject.Destroyed ? _value : null; return value != null; }
    }
}

public sealed class Item
{
    public string itemName;
    public float verticalOffset;
    public UnityEngine.GameObject spawnPrefab;
}
public sealed class ItemList { public List<Item> itemsList = new List<Item>(); }
public sealed class Battery { public float charge = 1f; }
public class GrabbableObject : UnityEngine.Component
{
    public Item itemProperties;
    public Battery insertedBattery = new Battery();
    public object playerHeldBy;
    public bool isHeld, isHeldByEnemy, isInElevator, isInShipRoom, isInFactory;
    public bool hasBeenHeld, hasHitGround, reachedFloorTarget;
    public bool scrapPersistedThroughRounds;
    public float fallTime;
    public UnityEngine.Vector3 startFallingPosition, targetFloorPosition;
    public UnityEngine.Transform parentObject;
    public Unity.Netcode.NetworkObject NetworkObject => GetComponent<Unity.Netcode.NetworkObject>();
    public void SyncBatteryClientRpc(int value) { insertedBattery.charge = value / 100f; }
}
public class FlashlightItem : GrabbableObject { }
public sealed class StartOfRound
{
    public static StartOfRound Instance;
    public UnityEngine.Transform elevatorTransform;
    public UnityEngine.BoxCollider shipBounds;
    public ItemList allItemsList;
}

namespace Y4NGZCore.Diagnostics
{
    internal static class ModuleLog
    {
        internal static TestLog ShipSystems = new TestLog();
    }
    internal sealed class TestLog { public readonly List<string> Warnings = new List<string>(); public void LogWarning(string value) => Warnings.Add(value); }
}
namespace Y4NGZCompany.Bootstrap
{
    internal static class ShipLayoutBootstrap
    {
        internal static readonly Dictionary<string, Action> Registrations = new Dictionary<string, Action>();
    }
}
namespace Y4NGZCompany.ShipSystems.Upgrades.FlashlightShelf
{
    // Harmony's registration layer is excluded: tests call its resulting effect hooks explicitly.
    internal static class FlashlightShelfPatches
    {
        internal static void Install(FlashlightShelfEffect effect) { }
        internal static void Uninstall(FlashlightShelfEffect effect) { }
    }
}

namespace Y4NGZCompany.ShipSystems.Assets
{
    internal static class SidecarBundle
    {
        internal static int Loads, Unloads;
        internal static bool TryLoad(string fileName, out UnityEngine.AssetBundle bundle)
        {
            Loads++;
            bundle = new UnityEngine.AssetBundle();
            return true;
        }
        internal static bool TryInstantiate(UnityEngine.AssetBundle bundle, string address,
            UnityEngine.Transform parent, out UnityEngine.GameObject rack)
        {
            rack = new UnityEngine.GameObject("FlashlightShelf");
            rack.transform.SetParent(parent, false);
            for (int i = 0; i < FlashlightShelfRules.SlotCount; i++)
            {
                var socket = new UnityEngine.GameObject("Slot" + i);
                socket.transform.SetParent(rack.transform, false);
                socket.transform.localPosition = new UnityEngine.Vector3(i * 0.3f, 0, 0);
                var light = new UnityEngine.GameObject("Light" + i);
                light.transform.SetParent(rack.transform, true);
                light.AddComponent<UnityEngine.Renderer>();
            }
            return true;
        }
        internal static void Unload(string fileName) { Unloads++; }
    }
}
