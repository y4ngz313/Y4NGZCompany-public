// Minimal UnityEngine surface for GeneralImprovementsMonitorPropertyBlock.cs.
//
// Same arrangement InteriorPlacementReservationChecks uses: the REAL Core source
// is compiled into this assembly and executed, and only the engine types it
// touches are modelled here. The property-block lease's whole contract is
// "what is on the renderer after Apply, and what is on it after Release", and
// that is expressible in a dictionary — so it can be proven off-engine, which is
// the only place it can be proven at all.

using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x;
        public float y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 one => new Vector2(1f, 1f);
        public static Vector2 zero => new Vector2(0f, 0f);
    }

    public struct Vector4
    {
        public float x, y, z, w;
        public Vector4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static Color white => new Color(1f, 1f, 1f, 1f);
        public static Color black => new Color(0f, 0f, 0f, 1f);
        public static Color operator *(Color c, float s) => new Color(c.r * s, c.g * s, c.b * s, c.a);
        public override string ToString() => $"({r},{g},{b},{a})";
    }

    public static class Mathf
    {
        public static bool Approximately(float a, float b) => Math.Abs(a - b) < 1e-5f;
    }

    public static class Time
    {
        public static float unscaledTime;
    }

    public static class Shader
    {
        private static readonly Dictionary<string, int> Ids =
            new Dictionary<string, int>(StringComparer.Ordinal);
        private static int _next = 1;

        public static int PropertyToID(string name)
        {
            if (!Ids.TryGetValue(name, out int id))
            {
                id = _next++;
                Ids[name] = id;
            }
            return id;
        }
    }

    public class Texture
    {
        public string name;
        public Texture(string name) { this.name = name; }
        public override string ToString() => name;
    }

    public class Material
    {
        private readonly HashSet<string> _properties;
        private readonly HashSet<string> _keywords;

        public string name;

        public Material(string name, IEnumerable<string> properties, IEnumerable<string> keywords)
        {
            this.name = name;
            _properties = new HashSet<string>(properties, StringComparer.Ordinal);
            _keywords = new HashSet<string>(keywords ?? Array.Empty<string>(), StringComparer.Ordinal);
        }

        public bool HasProperty(string property) => _properties.Contains(property);
        public bool IsKeywordEnabled(string keyword) => _keywords.Contains(keyword);
    }

    public class MaterialPropertyBlock
    {
        internal readonly Dictionary<int, float> Floats = new Dictionary<int, float>();
        internal readonly Dictionary<int, Texture> Textures = new Dictionary<int, Texture>();
        internal readonly Dictionary<int, Vector4> Vectors = new Dictionary<int, Vector4>();
        internal readonly Dictionary<int, Color> Colors = new Dictionary<int, Color>();

        public bool isEmpty =>
            Floats.Count == 0 && Textures.Count == 0 && Vectors.Count == 0 && Colors.Count == 0;

        public void Clear()
        {
            Floats.Clear();
            Textures.Clear();
            Vectors.Clear();
            Colors.Clear();
        }

        public void SetFloat(int id, float value) => Floats[id] = value;
        public void SetTexture(int id, Texture value) => Textures[id] = value;
        public void SetVector(int id, Vector4 value) => Vectors[id] = value;
        public void SetColor(int id, Color value) => Colors[id] = value;

        public float GetFloat(int id) => Floats.TryGetValue(id, out float value) ? value : 0f;
        public Texture GetTexture(int id) => Textures.TryGetValue(id, out Texture value) ? value : null;
        public Color GetColor(int id) => Colors.TryGetValue(id, out Color value) ? value : default;

        internal void CopyFrom(MaterialPropertyBlock other)
        {
            Clear();
            if (other == null) return;
            foreach (var kv in other.Floats) Floats[kv.Key] = kv.Value;
            foreach (var kv in other.Textures) Textures[kv.Key] = kv.Value;
            foreach (var kv in other.Vectors) Vectors[kv.Key] = kv.Value;
            foreach (var kv in other.Colors) Colors[kv.Key] = kv.Value;
        }
    }

    public class Renderer
    {
        public string name;
        public Material[] sharedMaterials = Array.Empty<Material>();

        // One stored block per material slot, which is what a renderer really
        // keeps and what makes "slot 0 restored, slot 2 untouched" observable.
        private readonly Dictionary<int, MaterialPropertyBlock> _blocks =
            new Dictionary<int, MaterialPropertyBlock>();

        public void GetPropertyBlock(MaterialPropertyBlock destination) =>
            GetPropertyBlock(destination, 0);

        public void GetPropertyBlock(MaterialPropertyBlock destination, int materialIndex)
        {
            if (destination == null) return;
            _blocks.TryGetValue(materialIndex, out MaterialPropertyBlock stored);
            destination.CopyFrom(stored);
        }

        public void SetPropertyBlock(MaterialPropertyBlock source) =>
            SetPropertyBlock(source, 0);

        public void SetPropertyBlock(MaterialPropertyBlock source, int materialIndex)
        {
            if (source == null)
            {
                _blocks.Remove(materialIndex);
                return;
            }
            var copy = new MaterialPropertyBlock();
            copy.CopyFrom(source);
            _blocks[materialIndex] = copy;
        }

        /// <summary>Test-only view of what the renderer is currently carrying.</summary>
        public MaterialPropertyBlock PeekBlock(int materialIndex) =>
            _blocks.TryGetValue(materialIndex, out MaterialPropertyBlock stored) ? stored : null;
    }

    public class MeshRenderer : Renderer
    {
        public MeshRenderer(string name, params Material[] materials)
        {
            this.name = name;
            sharedMaterials = materials;
        }

        public override string ToString() => name;
    }
}
