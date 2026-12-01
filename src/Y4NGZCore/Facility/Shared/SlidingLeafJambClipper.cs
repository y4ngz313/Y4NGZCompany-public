using System.Collections.Generic;
using UnityEngine;

using Y4NGZCore;
using Y4NGZCore.Diagnostics;

namespace Y4NGZCompany.Facility.Shared
{
    /// <summary>
    /// Clips one sliding door leaf against the plane of its door-frame jamb so the leaf is only
    /// ever drawn inside the opening. A retracted leaf physically sits a full leaf-width outside
    /// the frame, on the wall, and simply unhiding it there pops it into view; clipping the part
    /// beyond the jamb every animation frame makes the leaf grow out of the frame edge instead,
    /// as if it were sliding out of a pocket inside the wall. When nothing is clipped the
    /// authored mesh is restored untouched, so the closed gate renders at full quality.
    /// </summary>
    internal sealed class SlidingLeafJambClipper
    {
        private const float KeepEpsilon = 0.0005f;

        private sealed class LeafMesh
        {
            internal MeshFilter Filter;
            internal Mesh Source;
            internal Mesh Working;
            internal Vector3[] Vertices;
            internal Vector3[] Normals;
            internal Vector4[] Tangents;
            internal Vector2[] Uv;
            internal Vector2[] Uv2;
            internal Color32[] Colors;
            internal int[][] SubMeshes;
            internal float[] Distances;
            internal bool ShowingSource;
        }

        private readonly Transform _space;
        private readonly float _outwardSign;
        private readonly float _jambX;
        private readonly List<LeafMesh> _meshes;

        private readonly List<Vector3> _outVertices = new List<Vector3>();
        private readonly List<Vector3> _outNormals = new List<Vector3>();
        private readonly List<Vector4> _outTangents = new List<Vector4>();
        private readonly List<Vector2> _outUv = new List<Vector2>();
        private readonly List<Vector2> _outUv2 = new List<Vector2>();
        private readonly List<Color32> _outColors = new List<Color32>();
        private readonly List<int> _outIndices = new List<int>();
        private readonly int[] _polygon = new int[4];
        private bool _disposed;

        private SlidingLeafJambClipper(Transform space, float outwardSign, float jambX, List<LeafMesh> meshes)
        {
            _space = space;
            _outwardSign = outwardSign;
            _jambX = jambX;
            _meshes = meshes;
        }

        /// <summary>
        /// Builds a clipper for every readable mesh under <paramref name="leaf"/>. Returns null,
        /// with <paramref name="failure"/> explaining why, when no mesh can be clipped; callers
        /// then keep the plain slide.
        /// </summary>
        /// <param name="leaf">The leaf root that translates while the gate animates.</param>
        /// <param name="space">The gate space whose x axis runs across the opening.</param>
        /// <param name="outwardSign">+1 when the leaf retracts toward +x in gate space, -1 toward -x.</param>
        /// <param name="jambX">The jamb plane's x coordinate in gate space; geometry beyond it is hidden.</param>
        internal static SlidingLeafJambClipper TryCreate(Transform leaf, Transform space, float outwardSign, float jambX, out string failure)
        {
            failure = null;
            if (leaf == null || space == null)
            {
                failure = "missing leaf or gate space";
                return null;
            }

            outwardSign = outwardSign < 0f ? -1f : 1f;
            var meshes = new List<LeafMesh>();
            MeshFilter[] filters = leaf.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter filter = filters[i];
                Mesh source = filter != null ? filter.sharedMesh : null;
                if (source == null || source.vertexCount == 0)
                    continue;
                if (!source.isReadable)
                {
                    failure = $"mesh '{source.name}' is not readable";
                    continue;
                }

                Vector3[] vertices = source.vertices;
                int count = vertices.Length;
                var subMeshes = new int[source.subMeshCount][];
                for (int s = 0; s < subMeshes.Length; s++)
                    subMeshes[s] = source.GetTriangles(s);

                var working = new Mesh { name = source.name + "_JambClipped" };
                working.MarkDynamic();
                meshes.Add(new LeafMesh
                {
                    Filter = filter,
                    Source = source,
                    Working = working,
                    Vertices = vertices,
                    Normals = SizedOrNull(source.normals, count),
                    Tangents = SizedOrNull(source.tangents, count),
                    Uv = SizedOrNull(source.uv, count),
                    Uv2 = SizedOrNull(source.uv2, count),
                    Colors = SizedOrNull(source.colors32, count),
                    SubMeshes = subMeshes,
                    Distances = new float[count],
                    ShowingSource = true,
                });
            }

            if (meshes.Count == 0)
            {
                failure ??= "no mesh filters under the leaf";
                return null;
            }

            if (failure != null && LogGate.Once("Y4NGZCore.Lockdown.jambClipMeshSkipped"))
            {
                CorePlugin.Log?.LogWarning(
                    $"[Y4NGZCore.Lockdown] A sliding gate half is only partly jamb-clipped ({failure}); the unclipped mesh can show outside the door frame " +
                    "while it slides; check the gate prefab mesh import settings.");
            }

            failure = null;
            return new SlidingLeafJambClipper(space, outwardSign, jambX, meshes);
        }

        /// <summary>
        /// Re-clips every mesh against the jamb plane for the leaf's current transform. Call after
        /// moving the leaf and before the frame renders.
        /// </summary>
        internal void Apply()
        {
            if (_disposed || _space == null)
                return;

            Matrix4x4 toSpace = _space.worldToLocalMatrix;
            for (int m = 0; m < _meshes.Count; m++)
            {
                LeafMesh leaf = _meshes[m];
                if (leaf.Filter == null || leaf.Working == null)
                    continue;

                Matrix4x4 matrix = toSpace * leaf.Filter.transform.localToWorldMatrix;
                Vector3[] vertices = leaf.Vertices;
                float[] distances = leaf.Distances;
                bool anyOut = false;
                bool anyIn = false;
                for (int i = 0; i < vertices.Length; i++)
                {
                    Vector3 v = vertices[i];
                    float x = matrix.m00 * v.x + matrix.m01 * v.y + matrix.m02 * v.z + matrix.m03;
                    float d = _outwardSign * (_jambX - x);
                    distances[i] = d;
                    if (d >= -KeepEpsilon) anyIn = true;
                    else anyOut = true;
                }

                if (!anyOut)
                {
                    ShowSource(leaf);
                    continue;
                }

                if (!anyIn)
                {
                    leaf.Working.Clear();
                    ShowWorking(leaf);
                    continue;
                }

                BuildClipped(leaf);
                ShowWorking(leaf);
            }
        }

        /// <summary>Puts the authored meshes back on their filters.</summary>
        internal void Restore()
        {
            for (int m = 0; m < _meshes.Count; m++)
                ShowSource(_meshes[m]);
        }

        /// <summary>Restores the authored meshes and destroys the runtime working meshes.</summary>
        internal void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            Restore();
            for (int m = 0; m < _meshes.Count; m++)
            {
                if (_meshes[m].Working != null)
                    Object.Destroy(_meshes[m].Working);
                _meshes[m].Working = null;
            }
        }

        private static void ShowSource(LeafMesh leaf)
        {
            if (leaf.ShowingSource || leaf.Filter == null)
                return;

            leaf.Filter.sharedMesh = leaf.Source;
            leaf.ShowingSource = true;
        }

        private static void ShowWorking(LeafMesh leaf)
        {
            if (!leaf.ShowingSource || leaf.Filter == null)
                return;

            leaf.Filter.sharedMesh = leaf.Working;
            leaf.ShowingSource = false;
        }

        private void BuildClipped(LeafMesh leaf)
        {
            _outVertices.Clear();
            _outNormals.Clear();
            _outTangents.Clear();
            _outUv.Clear();
            _outUv2.Clear();
            _outColors.Clear();

            Mesh working = leaf.Working;
            working.Clear();
            int subMeshCount = leaf.SubMeshes.Length;
            var subMeshIndices = new List<int>[subMeshCount];
            for (int s = 0; s < subMeshCount; s++)
            {
                _outIndices.Clear();
                int[] triangles = leaf.SubMeshes[s];
                for (int t = 0; t + 2 < triangles.Length; t += 3)
                    ClipTriangle(leaf, triangles[t], triangles[t + 1], triangles[t + 2]);
                subMeshIndices[s] = new List<int>(_outIndices);
            }

            working.SetVertices(_outVertices);
            if (leaf.Normals != null) working.SetNormals(_outNormals);
            if (leaf.Tangents != null) working.SetTangents(_outTangents);
            if (leaf.Uv != null) working.SetUVs(0, _outUv);
            if (leaf.Uv2 != null) working.SetUVs(1, _outUv2);
            if (leaf.Colors != null) working.SetColors(_outColors);
            working.subMeshCount = subMeshCount;
            for (int s = 0; s < subMeshCount; s++)
                working.SetTriangles(subMeshIndices[s], s, false);
            working.RecalculateBounds();
        }

        /// <summary>
        /// Sutherland-Hodgman clip of one triangle against the keep half-space. The surviving
        /// polygon has three or four corners in the original winding and is fanned from its
        /// first corner.
        /// </summary>
        private void ClipTriangle(LeafMesh leaf, int a, int b, int c)
        {
            float[] d = leaf.Distances;
            bool inA = d[a] >= -KeepEpsilon;
            bool inB = d[b] >= -KeepEpsilon;
            bool inC = d[c] >= -KeepEpsilon;
            if (inA && inB && inC)
            {
                int ia = Emit(leaf, a);
                int ib = Emit(leaf, b);
                int ic = Emit(leaf, c);
                _outIndices.Add(ia);
                _outIndices.Add(ib);
                _outIndices.Add(ic);
                return;
            }

            if (!inA && !inB && !inC)
                return;

            int corners = 0;
            AppendEdge(leaf, a, b, inA, inB, ref corners);
            AppendEdge(leaf, b, c, inB, inC, ref corners);
            AppendEdge(leaf, c, a, inC, inA, ref corners);
            for (int i = 1; i + 1 < corners; i++)
            {
                _outIndices.Add(_polygon[0]);
                _outIndices.Add(_polygon[i]);
                _outIndices.Add(_polygon[i + 1]);
            }
        }

        private void AppendEdge(LeafMesh leaf, int from, int to, bool fromIn, bool toIn, ref int corners)
        {
            if (fromIn)
                _polygon[corners++] = Emit(leaf, from);
            if (fromIn == toIn)
                return;

            float dFrom = leaf.Distances[from];
            float dTo = leaf.Distances[to];
            float span = dFrom - dTo;
            float t = Mathf.Abs(span) > 1e-9f ? Mathf.Clamp01(dFrom / span) : 0.5f;
            _polygon[corners++] = EmitLerp(leaf, from, to, t);
        }

        private int Emit(LeafMesh leaf, int index)
        {
            int output = _outVertices.Count;
            _outVertices.Add(leaf.Vertices[index]);
            if (leaf.Normals != null) _outNormals.Add(leaf.Normals[index]);
            if (leaf.Tangents != null) _outTangents.Add(leaf.Tangents[index]);
            if (leaf.Uv != null) _outUv.Add(leaf.Uv[index]);
            if (leaf.Uv2 != null) _outUv2.Add(leaf.Uv2[index]);
            if (leaf.Colors != null) _outColors.Add(leaf.Colors[index]);
            return output;
        }

        private int EmitLerp(LeafMesh leaf, int from, int to, float t)
        {
            int output = _outVertices.Count;
            _outVertices.Add(Vector3.LerpUnclamped(leaf.Vertices[from], leaf.Vertices[to], t));
            if (leaf.Normals != null)
            {
                Vector3 normal = Vector3.LerpUnclamped(leaf.Normals[from], leaf.Normals[to], t);
                _outNormals.Add(normal.sqrMagnitude > 1e-12f ? normal.normalized : leaf.Normals[from]);
            }

            if (leaf.Tangents != null)
            {
                Vector4 tangent = Vector4.LerpUnclamped(leaf.Tangents[from], leaf.Tangents[to], t);
                tangent.w = leaf.Tangents[from].w;
                _outTangents.Add(tangent);
            }

            if (leaf.Uv != null) _outUv.Add(Vector2.LerpUnclamped(leaf.Uv[from], leaf.Uv[to], t));
            if (leaf.Uv2 != null) _outUv2.Add(Vector2.LerpUnclamped(leaf.Uv2[from], leaf.Uv2[to], t));
            if (leaf.Colors != null) _outColors.Add(Color32.Lerp(leaf.Colors[from], leaf.Colors[to], t));
            return output;
        }

        private static T[] SizedOrNull<T>(T[] array, int expectedLength)
        {
            return array != null && array.Length == expectedLength ? array : null;
        }
    }
}
