using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Power
{
    internal static class BatteryAssetLoader
    {
        private const string BatteryAssetRoot = "Assets/Battery";
        private const string ObjRelativePath = BatteryAssetRoot + "/source/Battery.obj";
        private const string BaseColorRelativePath = BatteryAssetRoot + "/textures/Battery_initialShadingGroup_BaseColor.png";
        private const string EmissiveRelativePath = BatteryAssetRoot + "/textures/Battery_initialShadingGroup_Emissive.png";
        private const string NormalRelativePath = BatteryAssetRoot + "/textures/Battery_initialShadingGroup_Normal.png";
        private const string OcclusionRoughRelativePath = BatteryAssetRoot + "/textures/Battery_initialShadingGroup_OcclusionRough.png";

        private static Mesh _mesh;
        private static Material _material;
        private static bool _loadAttempted;

        internal static GameObject CreateBatteryVisual(Transform parent, string name, float targetMaxDimension)
        {
            EnsureLoaded();

            if (_mesh == null || _material == null)
            {
                GameObject fallback = GameObject.CreatePrimitive(PrimitiveType.Cube);
                fallback.name = name;
                fallback.transform.SetParent(parent, false);
                fallback.transform.localScale = Vector3.one * Mathf.Max(0.2f, targetMaxDimension);
                fallback.GetComponent<Renderer>().sharedMaterial = CreateFallbackMaterial();
                return fallback;
            }

            GameObject visual = new GameObject(name);
            visual.transform.SetParent(parent, false);
            MeshFilter filter = visual.AddComponent<MeshFilter>();
            MeshRenderer renderer = visual.AddComponent<MeshRenderer>();
            filter.sharedMesh = _mesh;
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;

            NormalizeVisual(visual.transform, targetMaxDimension);
            return visual;
        }

        internal static bool TryGetLocalRendererBounds(Transform root, GameObject source, out Bounds bounds)
        {
            bounds = default;
            if (root == null || source == null)
                return false;

            Renderer[] renderers = source.GetComponentsInChildren<Renderer>(true);
            bool initialized = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null)
                    continue;

                Bounds world = renderer.bounds;
                Vector3 min = world.min;
                Vector3 max = world.max;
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

                for (int corner = 0; corner < corners.Length; corner++)
                {
                    Vector3 local = root.InverseTransformPoint(corners[corner]);
                    if (!initialized)
                    {
                        bounds = new Bounds(local, Vector3.zero);
                        initialized = true;
                    }
                    else
                    {
                        bounds.Encapsulate(local);
                    }
                }
            }

            return initialized;
        }

        private static void EnsureLoaded()
        {
            if (_loadAttempted)
                return;

            _loadAttempted = true;
            string root = ResolvePluginDirectory();
            try
            {
                string objPath = Path.Combine(root, ObjRelativePath.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(objPath))
                {
                    ShipSystemsBootstrap.Log?.LogWarning($"[LGUShipSystems.BatteryAsset] Missing OBJ at '{objPath}'. Using fallback cube.");
                    return;
                }

                _mesh = LoadObjMesh(objPath);
                _material = CreateMaterial(root);
                ShipSystemsBootstrap.Log?.LogInfo($"[LGUShipSystems.BatteryAsset] Loaded battery mesh vertices={(_mesh != null ? _mesh.vertexCount : 0)}.");
            }
            catch (Exception ex)
            {
                ShipSystemsBootstrap.Log?.LogWarning($"[LGUShipSystems.BatteryAsset] Failed loading battery asset: {ex.Message}");
                _mesh = null;
                _material = null;
            }
        }

        private static string ResolvePluginDirectory()
        {
            string path = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            return string.IsNullOrEmpty(path) ? Directory.GetCurrentDirectory() : path;
        }

        private static Mesh LoadObjMesh(string path)
        {
            List<Vector3> positions = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<Vector3> normals = new List<Vector3>();
            List<Vector3> meshPositions = new List<Vector3>();
            List<Vector2> meshUvs = new List<Vector2>();
            List<Vector3> meshNormals = new List<Vector3>();
            List<int> triangles = new List<int>();
            Dictionary<string, int> vertexMap = new Dictionary<string, int>();

            string[] lines = File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrWhiteSpace(line) || line[0] == '#')
                    continue;

                string[] parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 0)
                    continue;

                switch (parts[0])
                {
                    case "v":
                        if (parts.Length >= 4)
                            positions.Add(new Vector3(Parse(parts[1]), Parse(parts[2]), Parse(parts[3])));
                        break;
                    case "vt":
                        if (parts.Length >= 3)
                            uvs.Add(new Vector2(Parse(parts[1]), 1f - Parse(parts[2])));
                        break;
                    case "vn":
                        if (parts.Length >= 4)
                            normals.Add(new Vector3(Parse(parts[1]), Parse(parts[2]), Parse(parts[3])).normalized);
                        break;
                    case "f":
                        AddFace(parts, positions, uvs, normals, meshPositions, meshUvs, meshNormals, triangles, vertexMap);
                        break;
                }
            }

            Mesh mesh = new Mesh { name = "LGUShipSystems_BatteryMesh" };
            if (meshPositions.Count > 65000)
                mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(meshPositions);
            if (meshUvs.Count == meshPositions.Count)
                mesh.SetUVs(0, meshUvs);
            if (meshNormals.Count == meshPositions.Count)
                mesh.SetNormals(meshNormals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            if (meshNormals.Count != meshPositions.Count)
                mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            return mesh;
        }

        private static void AddFace(
            string[] parts,
            List<Vector3> positions,
            List<Vector2> uvs,
            List<Vector3> normals,
            List<Vector3> meshPositions,
            List<Vector2> meshUvs,
            List<Vector3> meshNormals,
            List<int> triangles,
            Dictionary<string, int> vertexMap)
        {
            if (parts.Length < 4)
                return;

            int[] face = new int[parts.Length - 1];
            for (int i = 1; i < parts.Length; i++)
                face[i - 1] = ResolveVertex(parts[i], positions, uvs, normals, meshPositions, meshUvs, meshNormals, vertexMap);

            for (int i = 1; i + 1 < face.Length; i++)
            {
                triangles.Add(face[0]);
                triangles.Add(face[i]);
                triangles.Add(face[i + 1]);
            }
        }

        private static int ResolveVertex(
            string token,
            List<Vector3> positions,
            List<Vector2> uvs,
            List<Vector3> normals,
            List<Vector3> meshPositions,
            List<Vector2> meshUvs,
            List<Vector3> meshNormals,
            Dictionary<string, int> vertexMap)
        {
            if (vertexMap.TryGetValue(token, out int existing))
                return existing;

            string[] indices = token.Split('/');
            int positionIndex = ResolveObjIndex(indices, 0, positions.Count);
            int uvIndex = ResolveObjIndex(indices, 1, uvs.Count);
            int normalIndex = ResolveObjIndex(indices, 2, normals.Count);

            int index = meshPositions.Count;
            meshPositions.Add(positionIndex >= 0 && positionIndex < positions.Count ? positions[positionIndex] : Vector3.zero);
            meshUvs.Add(uvIndex >= 0 && uvIndex < uvs.Count ? uvs[uvIndex] : Vector2.zero);
            meshNormals.Add(normalIndex >= 0 && normalIndex < normals.Count ? normals[normalIndex] : Vector3.up);
            vertexMap[token] = index;
            return index;
        }

        private static int ResolveObjIndex(string[] indices, int slot, int count)
        {
            if (indices == null || slot >= indices.Length || string.IsNullOrWhiteSpace(indices[slot]))
                return -1;
            if (!int.TryParse(indices[slot], NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
                return -1;
            return value < 0 ? count + value : value - 1;
        }

        private static float Parse(string value)
        {
            return float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed)
                ? parsed
                : 0f;
        }

        private static Material CreateMaterial(string root)
        {
            // Unlit matches the game's flat look; HDRP/Lit washed the whole
            // battery out (round-4 test). The old "flat white patch" was the
            // texture's bright-grey panel — repainted dark in the asset itself.
            Shader shader = Shader.Find("HDRP/Unlit") ?? Shader.Find("Unlit/Texture") ?? Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
            Material material = new Material(shader) { name = "LGUShipSystems_BatteryMaterial" };

            Texture2D baseColor = LoadTexture(root, BaseColorRelativePath, linear: false);
            Texture2D emissive = LoadTexture(root, EmissiveRelativePath, linear: false);
            Texture2D normal = LoadTexture(root, NormalRelativePath, linear: true);
            Texture2D mask = LoadTexture(root, OcclusionRoughRelativePath, linear: true);

            SetTexture(material, "_UnlitColorMap", baseColor);
            SetTexture(material, "_BaseColorMap", baseColor);
            SetTexture(material, "_MainTex", baseColor);
            SetTexture(material, "_EmissiveColorMap", emissive);
            SetTexture(material, "_EmissionMap", emissive);
            SetTexture(material, "_NormalMap", normal);
            SetTexture(material, "_BumpMap", normal);
            SetTexture(material, "_MaskMap", mask);
            SetTexture(material, "_OcclusionMap", mask);
            SetColor(material, "_UnlitColor", Color.white);
            SetColor(material, "_BaseColor", Color.white);
            SetColor(material, "_Color", Color.white);
            SetColor(material, "_EmissiveColor", Color.white * 0.55f);
            SetColor(material, "_EmissionColor", Color.white * 0.55f);
            SetFloat(material, "_Metallic", 0.1f);
            SetFloat(material, "_Smoothness", 0.45f);
            material.EnableKeyword("_EMISSION");
            material.EnableKeyword("_EMISSIVE_COLOR_MAP");
            if (normal != null)
            {
                material.EnableKeyword("_NORMALMAP");
                material.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
            }
            if (mask != null)
                material.EnableKeyword("_MASKMAP");
            return material;
        }

        private static Texture2D LoadTexture(string root, string relativePath, bool linear)
        {
            string path = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path))
                return null;

            byte[] bytes = File.ReadAllBytes(path);
            Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: true, linear);
            if (!texture.LoadImage(bytes, markNonReadable: true))
            {
                UnityEngine.Object.Destroy(texture);
                return null;
            }

            texture.name = Path.GetFileNameWithoutExtension(path);
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.filterMode = FilterMode.Trilinear;
            return texture;
        }

        private static void NormalizeVisual(Transform visual, float targetMaxDimension)
        {
            Renderer renderer = visual != null ? visual.GetComponent<Renderer>() : null;
            if (renderer == null)
                return;

            Bounds bounds = renderer.bounds;
            float max = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            if (max > 0.001f && targetMaxDimension > 0.001f)
                visual.localScale = Vector3.one * (targetMaxDimension / max);

            bounds = renderer.bounds;
            visual.localPosition -= visual.parent != null
                ? visual.parent.InverseTransformVector(bounds.center - visual.position)
                : bounds.center;
        }

        private static Material CreateFallbackMaterial()
        {
            Shader shader = Shader.Find("HDRP/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            Material material = new Material(shader) { color = new Color(0.08f, 0.12f, 0.10f, 1f) };
            SetColor(material, "_UnlitColor", material.color);
            SetColor(material, "_BaseColor", material.color);
            return material;
        }

        private static void SetTexture(Material material, string property, Texture texture)
        {
            if (material != null && texture != null && material.HasProperty(property))
                material.SetTexture(property, texture);
        }

        private static void SetColor(Material material, string property, Color color)
        {
            if (material != null && material.HasProperty(property))
                material.SetColor(property, color);
        }

        private static void SetFloat(Material material, string property, float value)
        {
            if (material != null && material.HasProperty(property))
                material.SetFloat(property, value);
        }
    }
}
