using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

// These doubles model object identity, destroyed-object null semantics, and Unity's material-array
// copying API only. The linked production effect/cache/target/donor decisions are under test.
// They do NOT prove native shader rendering, engine destruction timing, networking or authority.
namespace UnityEngine
{
    public class Object
    {
        private string _name;
        internal bool Destroyed;
        internal int DestroyCalls;
        public virtual string name { get => _name; set => _name = value; }
        public static bool operator ==(Object a, Object b)
        {
            bool aNull = ReferenceEquals(a, null) || a.Destroyed;
            bool bNull = ReferenceEquals(b, null) || b.Destroyed;
            return aNull || bNull ? aNull == bNull : ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) => !(a == b);
        public override bool Equals(object other) => ReferenceEquals(this, other);
        public override int GetHashCode() => RuntimeHelpers.GetHashCode(this);
        public static void Destroy(Object value)
        {
            if (ReferenceEquals(value, null)) return;
            value.DestroyCalls++;
            value.Destroyed = true;
            if (value is GameObject go) go.DestroyContents();
        }
    }

    public class Component : Object
    {
        public GameObject gameObject { get; internal set; }
        public Transform transform => gameObject.transform;
        public override string name { get => gameObject.name; set => gameObject.name = value; }
        public T GetComponent<T>() where T : Component => gameObject.GetComponent<T>();
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> result) where T : Component
            => gameObject.GetComponentsInChildren(includeInactive, result);
    }

    public sealed class Transform : Component
    {
        internal readonly List<Transform> Children = new List<Transform>();
        public Transform parent { get; private set; }
        public int childCount => Children.Count;
        public Transform GetChild(int index) => Children[index];
        public void SetParent(Transform value, bool worldPositionStays = false)
        {
            if (parent != null) parent.Children.Remove(this);
            parent = value;
            if (value != null) value.Children.Add(this);
        }
        public Transform Find(string path)
        {
            int slash = path.IndexOf('/');
            string first = slash < 0 ? path : path.Substring(0, slash);
            foreach (Transform child in Children)
            {
                if (child == null || child.name != first) continue;
                return slash < 0 ? child : child.Find(path.Substring(slash + 1));
            }
            return null;
        }
    }

    public sealed class GameObject : Object
    {
        private readonly List<Component> _components = new List<Component>();
        public Transform transform { get; }
        public bool activeSelf { get; private set; } = true;
        public bool activeInHierarchy => activeSelf && (transform.parent == null || transform.parent.gameObject.activeInHierarchy);
        public GameObject(string name)
        {
            this.name = name;
            transform = new Transform { gameObject = this };
            _components.Add(transform);
        }
        public void SetActive(bool active) => activeSelf = active;
        public T AddComponent<T>() where T : Component, new()
        {
            var component = new T { gameObject = this };
            _components.Add(component);
            return component;
        }
        public T GetComponent<T>() where T : Component
        {
            foreach (Component component in _components)
                if (component != null && component is T typed) return typed;
            return null;
        }
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> result) where T : Component
        {
            result.Clear();
            Collect(includeInactive, result);
        }
        private void Collect<T>(bool includeInactive, List<T> result) where T : Component
        {
            if (this == null || (!includeInactive && !activeInHierarchy)) return;
            foreach (Component component in _components)
                if (component != null && component is T typed) result.Add(typed);
            foreach (Transform child in transform.Children)
                if (child != null) child.gameObject.Collect(includeInactive, result);
        }
        internal void DestroyContents()
        {
            foreach (Component component in _components) Destroy(component);
            foreach (Transform child in transform.Children) Destroy(child.gameObject);
        }
    }

    public class Renderer : Component
    {
        private Material[] _materials = Array.Empty<Material>();
        internal int Assignments;
        public bool enabled = true;
        public Material[] sharedMaterials
        {
            get => (Material[])_materials.Clone();
            set { _materials = (Material[])value.Clone(); Assignments++; }
        }
        public void GetSharedMaterials(List<Material> materials)
        {
            materials.Clear();
            materials.AddRange(_materials);
        }
    }
    public sealed class MeshRenderer : Renderer { }
    public sealed class Texture : Object { }
    public readonly record struct Color(float r, float g, float b, float a)
    {
        public static Color white => new Color(1f, 1f, 1f, 1f);
    }
    public readonly record struct Vector2(float x, float y);

    public sealed class Shader : Object
    {
        private static readonly Dictionary<string, int> Ids = new Dictionary<string, int>();
        internal readonly HashSet<int> Properties = new HashSet<int>();
        public Shader(string name, params string[] properties)
        {
            this.name = name;
            foreach (string property in properties) Properties.Add(PropertyToID(property));
        }
        public static int PropertyToID(string name)
        {
            if (!Ids.TryGetValue(name, out int id)) Ids.Add(name, id = Ids.Count + 1);
            return id;
        }
    }

    public sealed class Material : Object
    {
        private readonly Dictionary<int, Texture> _textures;
        private readonly Dictionary<int, float> _floats;
        private readonly Dictionary<int, Color> _colors;
        private readonly Dictionary<int, Vector2> _scales;
        private readonly Dictionary<int, Vector2> _offsets;
        private readonly HashSet<string> _keywords;
        internal static int CloneCount;
        public Shader shader;
        public Material(Shader shader)
        {
            this.shader = shader;
            _textures = new Dictionary<int, Texture>();
            _floats = new Dictionary<int, float>();
            _colors = new Dictionary<int, Color>();
            _scales = new Dictionary<int, Vector2>();
            _offsets = new Dictionary<int, Vector2>();
            _keywords = new HashSet<string>();
        }
        public Material(Material source)
        {
            CloneCount++;
            shader = source.shader;
            name = source.name + " (Instance)";
            _textures = new Dictionary<int, Texture>(source._textures);
            _floats = new Dictionary<int, float>(source._floats);
            _colors = new Dictionary<int, Color>(source._colors);
            _scales = new Dictionary<int, Vector2>(source._scales);
            _offsets = new Dictionary<int, Vector2>(source._offsets);
            _keywords = new HashSet<string>(source._keywords);
        }
        public bool HasProperty(int id) => shader != null && shader.Properties.Contains(id);
        public Texture GetTexture(int id) => _textures.TryGetValue(id, out Texture value) ? value : null;
        public void SetTexture(int id, Texture value) => _textures[id] = value;
        public float GetFloat(int id) => _floats.TryGetValue(id, out float value) ? value : 0f;
        public void SetFloat(int id, float value) => _floats[id] = value;
        public Color GetColor(int id) => _colors.TryGetValue(id, out Color value) ? value : Color.white;
        public void SetColor(int id, Color value) => _colors[id] = value;
        public Vector2 GetTextureScale(int id) => _scales.TryGetValue(id, out Vector2 value) ? value : new Vector2(1f, 1f);
        public void SetTextureScale(int id, Vector2 value) => _scales[id] = value;
        public Vector2 GetTextureOffset(int id) => _offsets.TryGetValue(id, out Vector2 value) ? value : default;
        public void SetTextureOffset(int id, Vector2 value) => _offsets[id] = value;
        public void EnableKeyword(string keyword) => _keywords.Add(keyword);
        public bool IsKeywordEnabled(string keyword) => _keywords.Contains(keyword);
    }

    public sealed class AssetBundle : Object
    {
        private readonly Dictionary<string, Object> _assets = new Dictionary<string, Object>();
        internal int Loads;
        internal void Add(string address, Object asset) => _assets[address] = asset;
        public T LoadAsset<T>(string address) where T : Object
        {
            Loads++;
            return _assets.TryGetValue(address, out Object asset) ? asset as T : null;
        }
    }
}

namespace Y4NGZCompany.ShipSystems.Assets
{
    internal static class SidecarBundle
    {
        internal static AssetBundle Bundle;
        internal static bool TryLoad(string fileName, out AssetBundle bundle)
        {
            bundle = fileName == "y4ngz-ship-paint.bundle" ? Bundle : null;
            return bundle != null;
        }
    }
}

namespace Y4NGZCompany.ShipSystems.Layout
{
    // Required-mod discovery is outside the material/lifecycle fixture.
    internal static class ShipLayoutModIntegration
    {
        internal const string WiderShipModGuid = "fixture.wider";
        internal const string TwoStoryShipModGuid = "fixture.two-story";
    }
}
