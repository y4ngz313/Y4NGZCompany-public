using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Core.Compat;
using Y4NGZCompany.ShipSystems.Layout;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// Discovers the anchored monitor rows carried by MonitorWall/Cube's
    /// BlackScreen submesh once, gives them stable row/column identities, and
    /// arbitrates ownership between every small-monitor consumer.
    /// </summary>
    internal sealed class MonitorWallFaceMap
    {
        internal const string MonitorCubePath = "Environment/HangarShip/ShipModels2b/MonitorWall/Cube";
        internal const float FaceOverlayOffset = 0.006f;

        // The world probe runs every 0.4s. A transient bootstrap failure used to
        // re-run the whole rebuild on every one of those probes, which during a
        // moon load meant a synchronous GPU readback plus clustering for the
        // entire load window (issue #447). Transient retries now sit behind this
        // cooldown; a real layout invalidation still rebuilds immediately.
        private const float TransientRetryCooldownSeconds = 3f;

        private readonly List<MonitorWallRow> _rows = new List<MonitorWallRow>(2);
        private int[] _sourceTriangles;
        private Vector3[] _sourceVertices;
        private Vector3[] _sourceNormals;
        private bool _rebuildRequested = true;
        private bool _retryOnWorldProbe;
        private float _nextTransientRetryAt;
        private int _suppressedRebuildRetries;
        private bool _warnedInvalid;
        private bool _generalImprovementsClaimsScanned;
        private int _deadlineRowIndex = -1;
        private GameObject _debugPaintRoot;
        private readonly List<Mesh> _debugMeshes = new List<Mesh>();
        private readonly List<Material> _debugMaterials = new List<Material>();
        private readonly List<Texture2D> _debugTextures = new List<Texture2D>();

        // MonitorWall/Cube's mesh is a shared asset, so its extracted geometry
        // outlives any one face map and every Invalidate/Rebuild cycle. The key
        // is the mesh identity plus the two counts a ship-layout mod would have
        // to change if it ever swapped the BlackScreen geometry underneath us.
        private static int _cachedMeshInstanceId;
        private static int _cachedMeshSubmeshIndex = -1;
        private static int _cachedMeshVertexCount = -1;
        private static int _cachedMeshIndexCount = -1;
        private static int[] _cachedMeshTriangles;
        private static Vector3[] _cachedMeshVertices;
        private static Vector3[] _cachedMeshNormals;

        internal int Generation { get; private set; }
        internal bool IsValid { get; private set; }
        internal string InvalidReason { get; private set; } = "face map has not been built";
        internal MeshRenderer SourceRenderer { get; private set; }
        internal Mesh SourceMesh { get; private set; }
        internal Material SourceMaterial { get; private set; }
        internal int BlackScreenMaterialIndex { get; private set; } = -1;
        internal Vector3 RightAxis { get; private set; } = Vector3.right;
        internal Vector3 UpAxis { get; private set; } = Vector3.up;
        internal Vector3 ForwardAxis { get; private set; } = Vector3.forward;
        internal IReadOnlyList<MonitorWallRow> Rows => _rows;

        internal bool Ensure(bool retryTransientFailure = false)
        {
            if (IsCurrentSourceAlive())
                return true;

            // A previously valid source disappearing is itself a rebuild
            // trigger. A failed validation, however, stays latched until an
            // explicit layout/world invalidation so it cannot re-read GPU
            // buffers every frame on an unsupported wall.
            if (IsValid)
            {
                _rebuildRequested = true;
            }
            else if (retryTransientFailure && _retryOnWorldProbe)
            {
                // Retry on a 3s cooldown rather than on every 0.4s probe. The
                // failure this covers (vanilla anchors not yet assigned) lasts
                // the whole moon load, so probe-rate retries were paying for a
                // full rebuild dozens of times per load (issue #447).
                if (Time.unscaledTime < _nextTransientRetryAt)
                {
                    _suppressedRebuildRetries++;
                    return false;
                }
                _rebuildRequested = true;
            }
            if (!_rebuildRequested)
                return false;

            _rebuildRequested = false;
            return Rebuild();
        }

        /// <summary>
        /// Reports and clears the transient rebuild retries the cooldown skipped
        /// so the caller can fold them into its own perf telemetry.
        /// </summary>
        internal int ConsumeSuppressedRebuildRetries()
        {
            int suppressed = _suppressedRebuildRetries;
            _suppressedRebuildRetries = 0;
            return suppressed;
        }

        internal void Invalidate(string reason)
        {
            DestroyDebugPaint();
            IsValid = false;
            InvalidReason = string.IsNullOrWhiteSpace(reason) ? "face map invalidated" : reason;
            _generalImprovementsClaimsScanned = false;
            _deadlineRowIndex = -1;
            _rows.Clear();
            _sourceTriangles = null;
            _sourceVertices = null;
            _sourceNormals = null;
            SourceRenderer = null;
            SourceMesh = null;
            SourceMaterial = null;
            BlackScreenMaterialIndex = -1;
            _retryOnWorldProbe = false;
            // A layout change is an explicit trigger, so it bypasses the
            // transient-retry cooldown. The extracted mesh cache survives: the
            // wall's shared mesh is not what a layout change moves.
            _nextTransientRetryAt = 0f;
            _rebuildRequested = true;
        }

        internal void Destroy()
        {
            Invalidate("face map destroyed");
        }

        internal bool TryClaimNearestFace(
            RectTransform target,
            string owner,
            out MonitorWallFace face,
            out string detail)
        {
            face = null;
            detail = "target monitor rect is unavailable";
            if (target == null || !Ensure())
            {
                if (target != null) detail = InvalidReason;
                return false;
            }

            face = FindNearestFace(target.position, target);
            if (face == null)
            {
                detail = $"no mapped monitor face was near '{target.name}'";
                return false;
            }

            if (!face.TryClaim(owner, out detail))
            {
                face = null;
                return false;
            }

            detail = $"{face.Key}, target='{target.name}', worldCenter={face.WorldCenter}";
            return true;
        }

        internal bool TryClaimReferenceRowFarRightFace(
            string owner,
            out MonitorWallFace face,
            out string detail)
        {
            face = null;
            detail = InvalidReason;
            if (!Ensure())
            {
                return false;
            }

            int rowIndex = _deadlineRowIndex;
            if (rowIndex < 0 || rowIndex >= _rows.Count)
            {
                detail = "could not identify the quota/deadline monitor row";
                return false;
            }

            MonitorWallRow row = _rows[rowIndex];
            face = row.Faces[row.Faces.Count - 1];
            if (!face.TryClaim(owner, out detail))
            {
                face = null;
                return false;
            }

            detail = $"{face.Key}, row={row.WallRowNumber}, worldCenter={face.WorldCenter}";
            return true;
        }

        internal bool TryClaimTickerRow(
            string owner,
            out MonitorWallRow row,
            out string detail)
        {
            row = null;
            detail = InvalidReason;
            if (!Ensure())
                return false;

            ScanGeneralImprovementsClaims();
            int targetIndex = _deadlineRowIndex == 0 ? 1 : 0;
            if (targetIndex < 0 || targetIndex >= _rows.Count)
            {
                detail = "target ticker row could not be separated from the deadline row";
                return false;
            }

            row = _rows[targetIndex];
            for (int i = 0; i < row.Faces.Count; i++)
            {
                MonitorWallFace candidate = row.Faces[i];
                if (candidate.IsUnclaimed || candidate.IsClaimedBy(owner))
                    continue;

                detail = $"{candidate.Key} is already claimed by '{candidate.ClaimedBy}'";
                row = null;
                return false;
            }

            int claimed = 0;
            for (int i = 0; i < row.Faces.Count; i++)
            {
                if (row.Faces[i].TryClaim(owner, out detail))
                {
                    claimed++;
                    continue;
                }

                for (int rollback = 0; rollback < claimed; rollback++)
                    row.Faces[rollback].Release(owner);
                row = null;
                return false;
            }

            detail = $"row={row.WallRowNumber}, faces={row.Faces.Count}, span={row.Span:0.000}";
            return true;
        }

        internal void ReleaseTickerRow(string owner)
        {
            for (int rowIndex = 0; rowIndex < _rows.Count; rowIndex++)
            {
                MonitorWallRow row = _rows[rowIndex];
                for (int column = 0; column < row.Faces.Count; column++)
                    row.Faces[column].Release(owner);
            }
        }

        /// <summary>
        /// Maps a whole texture onto one screen through that screen's own
        /// in-plane basis, so it lands square to the bezel and stops exactly at
        /// the screen's edges.
        /// </summary>
        /// <remarks>
        /// This replaced a mapping that reused the wall mesh's authored UVs.
        /// Those UVs do not span exactly the face they cover, which is why the
        /// fuel readout's border drew outside its screen.
        /// </remarks>
        internal Mesh BuildFaceLocalOverlayMesh(MonitorWallFace face, string meshName)
        {
            if (!CanBuild(face) || !face.HasLocalFrame)
                return null;

            // Resolved again here rather than reused from face-map build: these
            // are world-space axes, and the ship can have moved since.
            if (!TryResolveFaceAxes(face, out Vector3 right, out Vector3 up, out _))
            {
                right = face.FaceRight;
                up = face.FaceUp;
            }

            return BuildFacePlanarOverlayMesh(face, meshName, right, up);
        }

        internal Mesh BuildFacePlanarOverlayMesh(
            MonitorWallFace face,
            string meshName,
            Vector3 rightAxis,
            Vector3 upAxis)
        {
            if (!CanBuild(face))
                return null;

            GetProjectionBounds(face, rightAxis, upAxis, out float minRight, out float maxRight, out float minUp, out float maxUp);
            if (maxRight - minRight < 0.001f || maxUp - minUp < 0.001f)
                return null;

            return BuildOverlayMesh(face, meshName, delegate(int _, Vector3 world)
            {
                return new Vector2(
                    Mathf.InverseLerp(minRight, maxRight, Vector3.Dot(world, rightAxis)),
                    Mathf.InverseLerp(minUp, maxUp, Vector3.Dot(world, upAxis)));
            });
        }

        /// <summary>
        /// Maps one screen onto its slice of the row page. The slice is placed
        /// by arc length along the row and sampled through the face's own
        /// in-plane basis, so the tile sits square to this bezel and covers
        /// exactly this screen however the screen is angled.
        /// </summary>
        internal Mesh BuildRowSliceOverlayMesh(
            MonitorWallFace face,
            string meshName,
            float rowArcMin,
            float virtualProjectionLength)
        {
            if (!CanBuild(face) || virtualProjectionLength <= 0.001f || !face.HasLocalFrame)
                return null;

            if (!TryResolveFaceAxes(face, out Vector3 right, out Vector3 up, out _))
            {
                right = face.FaceRight;
                up = face.FaceUp;
            }

            // Axes and bounds are both taken now rather than reused from
            // face-map build: the arc position is a length along the row and so
            // survives the ship moving between the two, but an axis or a bound
            // taken against world axes does not.
            GetProjectionBounds(
                face,
                right,
                up,
                out float localRightMin,
                out float localRightMax,
                out float localUpMin,
                out float localUpMax);
            if (localRightMax - localRightMin < 0.0001f || localUpMax - localUpMin < 0.0001f)
                return null;

            float widthInverse = 1f / (localRightMax - localRightMin);
            float heightInverse = 1f / (localUpMax - localUpMin);
            float arcMin = face.ArcMin - rowArcMin;
            float arcWidth = face.ArcWidth;

            return BuildOverlayMesh(face, meshName, delegate(int _, Vector3 world)
            {
                float across = (Vector3.Dot(world, right) - localRightMin) * widthInverse;
                float upward = (Vector3.Dot(world, up) - localUpMin) * heightInverse;
                return new Vector2(
                    (arcMin + across * arcWidth) / virtualProjectionLength,
                    upward);
            });
        }

        internal string Describe()
        {
            StringBuilder builder = new StringBuilder();
            builder.Append("valid=").Append(IsValid)
                .Append(", generation=").Append(Generation)
                .Append(", reason='").Append(InvalidReason).Append('\'');

            for (int rowIndex = 0; rowIndex < _rows.Count; rowIndex++)
            {
                MonitorWallRow row = _rows[rowIndex];
                builder.Append(" | row ").Append(row.WallRowNumber).Append(':');
                for (int column = 0; column < row.Faces.Count; column++)
                {
                    MonitorWallFace face = row.Faces[column];
                    builder.Append(' ').Append(face.Key)
                        .Append(" center=").Append(face.WorldCenter)
                        .Append(" claim=").Append(face.IsUnclaimed ? "<none>" : face.ClaimedBy);
                }
            }

            return builder.ToString();
        }

        internal bool SetDebugPaint(bool enabled, out string detail)
        {
            detail = "face-map debug paint disabled";
            if (!enabled)
            {
                DestroyDebugPaint();
                return true;
            }
            if (_debugPaintRoot != null)
            {
                detail = "face-map debug paint already active";
                return true;
            }
            if (!Ensure() || SourceRenderer == null || SourceMaterial == null)
            {
                detail = InvalidReason ?? "face map is unavailable";
                return false;
            }

            _debugPaintRoot = new GameObject("LGUShipSystems_MonitorRowFaceMapDebug");
            _debugPaintRoot.transform.SetParent(SourceRenderer.transform, false);
            _debugPaintRoot.layer = SourceRenderer.gameObject.layer;
            for (int row = 0; row < _rows.Count; row++)
            {
                for (int column = 0; column < _rows[row].Faces.Count; column++)
                {
                    MonitorWallFace face = _rows[row].Faces[column];
                    // Deliberately the face-local path the fuel screen uses, so
                    // a label that reads square here proves that basis square.
                    string meshName = "LGUShipSystems_MonitorFaceDebug_" + face.Key;
                    Mesh mesh = BuildFaceLocalOverlayMesh(face, meshName) ??
                                BuildFacePlanarOverlayMesh(face, meshName, RightAxis, UpAxis);
                    if (mesh == null)
                    {
                        detail = "could not build debug mesh for " + face.Key;
                        DestroyDebugPaint();
                        return false;
                    }

                    Texture2D label = CreateFaceLabelTexture(face.Key);
                    Material material = new Material(SourceMaterial)
                    {
                        name = "LGUShipSystems_MonitorFaceDebugMaterial_" + face.Key
                    };
                    MonitorScreenUtil.ApplyTextureToMaterial(material, label);
                    MonitorMaterialBinding.SetTextureTransform(material, Vector2.one, Vector2.zero);

                    GameObject root = new GameObject(
                        "LGUShipSystems_MonitorFaceDebug_" + face.Key,
                        typeof(MeshFilter),
                        typeof(MeshRenderer));
                    root.transform.SetParent(_debugPaintRoot.transform, false);
                    root.layer = SourceRenderer.gameObject.layer;
                    root.GetComponent<MeshFilter>().sharedMesh = mesh;
                    MeshRenderer renderer = root.GetComponent<MeshRenderer>();
                    renderer.sharedMaterial = material;
                    renderer.receiveShadows = false;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;

                    _debugMeshes.Add(mesh);
                    _debugMaterials.Add(material);
                    _debugTextures.Add(label);
                }
            }

            detail = "painted mapped faces with row:column labels";
            return true;
        }

        private void DestroyDebugPaint()
        {
            if (_debugPaintRoot != null) UnityEngine.Object.Destroy(_debugPaintRoot);
            for (int i = 0; i < _debugMeshes.Count; i++)
                if (_debugMeshes[i] != null) UnityEngine.Object.Destroy(_debugMeshes[i]);
            for (int i = 0; i < _debugMaterials.Count; i++)
                if (_debugMaterials[i] != null) UnityEngine.Object.Destroy(_debugMaterials[i]);
            for (int i = 0; i < _debugTextures.Count; i++)
                if (_debugTextures[i] != null) UnityEngine.Object.Destroy(_debugTextures[i]);
            _debugPaintRoot = null;
            _debugMeshes.Clear();
            _debugMaterials.Clear();
            _debugTextures.Clear();
        }

        private static Texture2D CreateFaceLabelTexture(string label)
        {
            const int width = 96;
            const int height = 48;
            Color32 background = ShipUiTheme.MonitorBackground;
            Color32 accent = ShipUiTheme.UiAccentDim;
            Color32 faint = ShipUiTheme.UiAccentFaint;
            Color32[] pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    bool border = x < 3 || x >= width - 3 || y < 3 || y >= height - 3;
                    pixels[y * width + x] = border ? faint : background;
                }
            }

            int glyphScale = 6;
            int startX = 11;
            int startY = 9;
            for (int i = 0; i < label.Length; i++)
            {
                DrawDebugGlyph(
                    pixels,
                    width,
                    height,
                    label[i],
                    startX + i * 25,
                    startY,
                    glyphScale,
                    accent);
            }

            Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false)
            {
                name = "LGUShipSystems_MonitorFaceDebugLabel_" + label,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return texture;
        }

        private static void DrawDebugGlyph(
            Color32[] pixels,
            int width,
            int height,
            char value,
            int originX,
            int originY,
            int scale,
            Color32 color)
        {
            string[] rows = GetDebugGlyph(value);
            for (int y = 0; y < rows.Length; y++)
            {
                for (int x = 0; x < rows[y].Length; x++)
                {
                    if (rows[y][x] != '#') continue;
                    for (int py = 0; py < scale; py++)
                    {
                        for (int px = 0; px < scale; px++)
                        {
                            int targetX = originX + x * scale + px;
                            int targetY = height - 1 - (originY + y * scale + py);
                            if (targetX >= 0 && targetX < width && targetY >= 0 && targetY < height)
                                pixels[targetY * width + targetX] = color;
                        }
                    }
                }
            }
        }

        private static string[] GetDebugGlyph(char value)
        {
            switch (value)
            {
                case '0': return new[] { "###", "#.#", "#.#", "#.#", "###" };
                case '1': return new[] { ".#.", "##.", ".#.", ".#.", "###" };
                case '2': return new[] { "###", "..#", "###", "#..", "###" };
                case '3': return new[] { "###", "..#", "###", "..#", "###" };
                case ':': return new[] { ".", "#", ".", "#", "." };
                default: return new[] { "...", "...", "...", "...", "..." };
            }
        }

        private bool Rebuild()
        {
            Invalidate("face map rebuild in progress");
            _rebuildRequested = false;

            StartOfRound sor = StartOfRound.Instance;
            // Cheapest possible gate, deliberately ahead of the clone scan, the
            // hierarchy lookup and every GPU buffer read. While the vanilla
            // anchors are unassigned - which is the whole moon-load window - the
            // failure path must not cost more than these two null checks.
            if (sor == null ||
                (sor.profitQuotaMonitorBGImage == null && sor.profitQuotaMonitorText == null) ||
                (sor.deadlineMonitorBGImage == null && sor.deadlineMonitorText == null))
            {
                return Fail(
                    "profit/deadline monitor references are missing",
                    retryOnWorldProbe: true);
            }

            var originalProfitBackground = sor != null
                ? sor.profitQuotaMonitorBGImage
                : null;
            var originalDeadlineBackground = sor != null
                ? sor.deadlineMonitorBGImage
                : null;
            var originalProfitText = sor != null
                ? sor.profitQuotaMonitorText
                : null;
            var originalDeadlineText = sor != null
                ? sor.deadlineMonitorText
                : null;
            ShipMonitorDisplaySources.ResolveDisplaySources(
                sor,
                out var profitBackground,
                out var deadlineBackground,
                out var profitText,
                out var deadlineText);
            RectTransform profit = profitBackground != null &&
                profitBackground != originalProfitBackground
                ? profitBackground.rectTransform
                : profitText != null && profitText != originalProfitText
                    ? profitText.rectTransform
                    : profitBackground != null ? profitBackground.rectTransform : null;
            RectTransform deadline = deadlineBackground != null &&
                deadlineBackground != originalDeadlineBackground
                ? deadlineBackground.rectTransform
                : deadlineText != null && deadlineText != originalDeadlineText
                    ? deadlineText.rectTransform
                    : deadlineBackground != null ? deadlineBackground.rectTransform : null;
            if (profit == null || deadline == null)
                return Fail(
                    "profit/deadline monitor references are missing",
                    retryOnWorldProbe: true);

            if (profit != originalProfitBackground?.rectTransform ||
                deadline != originalDeadlineBackground?.rectTransform)
            {
                TerminalUpgradesBootstrap.Log.LogInfo(
                    "[LGUShipSystems.MonitorRow] Resolved visible monitor anchors " +
                    $"profit='{profit.name}' deadline='{deadline.name}' " +
                    $"instead of disabled originals profit='{originalProfitBackground?.name ?? "<none>"}' " +
                    $"deadline='{originalDeadlineBackground?.name ?? "<none>"}'.");
            }

            GameObject cube = GameObject.Find(MonitorCubePath);
            SourceRenderer = cube != null ? cube.GetComponent<MeshRenderer>() : null;
            MeshFilter filter = cube != null ? cube.GetComponent<MeshFilter>() : null;
            SourceMesh = filter != null ? filter.sharedMesh : null;
            if (SourceRenderer == null || SourceMesh == null)
                return Fail("MonitorWall/Cube mesh is missing");

            BlackScreenMaterialIndex = ResolveBlackScreenMaterialIndex(SourceRenderer);
            Material[] materials;
            try { materials = SourceRenderer.sharedMaterials; }
            catch { return Fail("MonitorWall/Cube materials could not be read"); }

            if (BlackScreenMaterialIndex < 0 ||
                BlackScreenMaterialIndex >= SourceMesh.subMeshCount ||
                BlackScreenMaterialIndex >= materials.Length ||
                materials[BlackScreenMaterialIndex] == null)
            {
                return Fail("shared BlackScreen material slot was not found");
            }
            SourceMaterial = materials[BlackScreenMaterialIndex];

            if (!TryGetSharedMeshData(
                    SourceMesh,
                    BlackScreenMaterialIndex,
                    out _sourceTriangles,
                    out _sourceVertices,
                    out _sourceNormals,
                    out bool reusedMeshData,
                    out string extractError))
            {
                return Fail(extractError);
            }

            ResolveAxes(profit, deadline);
            List<RawFaceComponent> components = FindConnectedScreenComponents(_sourceTriangles, _sourceVertices);
            if (!TryClusterRows(
                    components,
                    profit,
                    deadline,
                    out List<List<RawFaceComponent>> clustered,
                    out string clusterError))
                return Fail(clusterError);

            for (int rowIndex = 0; rowIndex < clustered.Count; rowIndex++)
            {
                List<RawFaceComponent> componentRow = clustered[rowIndex];
                componentRow.Sort((left, right) => left.CenterRight.CompareTo(right.CenterRight));
                MonitorWallRow row = new MonitorWallRow(rowIndex + 2);
                for (int column = 0; column < componentRow.Count; column++)
                {
                    RawFaceComponent component = componentRow[column];
                    MonitorWallFace face = new MonitorWallFace(
                        this,
                        rowIndex,
                        column,
                        component.TriangleIndices,
                        component.LocalBounds,
                        component.WorldCenter,
                        component.MinRight,
                        component.MaxRight,
                        component.MinUp,
                        component.MaxUp);
                    ResolveFaceFrame(face);
                    row.Add(face);
                }

                // Sealing walks the faces' own frames, so it has to follow them.
                row.Seal();
                _rows.Add(row);
            }

            _deadlineRowIndex = FindNearestRowIndex(deadline.position, deadline);
            if (_deadlineRowIndex < 0)
            {
                _deadlineRowIndex = _rows[0].CenterUp > _rows[1].CenterUp ? 1 : 0;
                TerminalUpgradesBootstrap.Log.LogWarning(
                    "[LGUShipSystems.MonitorRow] Deadline-row proximity failed; using the lower clustered row as fallback.");
            }

            IsValid = true;
            InvalidReason = null;
            _retryOnWorldProbe = false;
            Generation++;
            _warnedInvalid = false;
            _generalImprovementsClaimsScanned = false;
            TerminalUpgradesBootstrap.Log.LogInfo(
                "[LGUShipSystems.MonitorRow] Built monitor face map with " +
                (reusedMeshData ? "cached mesh data (no GPU extraction)" : "one GPU extraction") +
                $": {Describe()}.");
            return true;
        }

        private void ResolveAxes(RectTransform profit, RectTransform deadline)
        {
            Vector3 right = deadline.position - profit.position;
            if (right.sqrMagnitude < 0.0001f) right = deadline.right;
            if (right.sqrMagnitude < 0.0001f) right = SourceRenderer.transform.right;
            RightAxis = right.normalized;

            Vector3 up = deadline.up;
            if (up.sqrMagnitude < 0.0001f) up = SourceRenderer.transform.up;
            UpAxis = up.sqrMagnitude > 0.0001f ? up.normalized : Vector3.up;

            Vector3 forward = deadline.forward;
            if (forward.sqrMagnitude < 0.0001f) forward = SourceRenderer.transform.forward;
            ForwardAxis = forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
        }

        private bool TryClusterRows(
            List<RawFaceComponent> components,
            RectTransform profit,
            RectTransform deadline,
            out List<List<RawFaceComponent>> rows,
            out string error)
        {
            rows = new List<List<RawFaceComponent>>();
            error = null;
            if (components == null || components.Count < MonitorWallFaceSelectionMath.MinimumPhysicalFaceCount)
            {
                error = $"expected at least six connected BlackScreen faces; found {components?.Count ?? 0}";
                return false;
            }

            var projections = new List<MonitorFaceProjection>(components.Count);
            for (int i = 0; i < components.Count; i++)
            {
                RawFaceComponent component = components[i];
                PopulateProjectionBounds(component);
                int sourceOrder = int.MaxValue;
                for (int triangleIndex = 0; triangleIndex < component.TriangleIndices.Count; triangleIndex++)
                    sourceOrder = Mathf.Min(sourceOrder, component.TriangleIndices[triangleIndex]);
                projections.Add(new MonitorFaceProjection(
                    i,
                    sourceOrder,
                    component.TriangleIndices.Count,
                    component.MinRight,
                    component.MaxRight,
                    component.MinUp,
                    component.MaxUp));
            }

            var profitAnchor = new MonitorFaceAnchorProjection(
                Vector3.Dot(profit.position, RightAxis),
                Vector3.Dot(profit.position, UpAxis));
            var deadlineAnchor = new MonitorFaceAnchorProjection(
                Vector3.Dot(deadline.position, RightAxis),
                Vector3.Dot(deadline.position, UpAxis));
            if (!MonitorWallFaceSelectionMath.TrySelectCanonical(
                    projections,
                    profitAnchor,
                    deadlineAnchor,
                    out int[] selectedIndices,
                    out int ignoredProjectionDuplicates,
                    out int[] rejectedIndices,
                    out string selectionDetail))
            {
                error = "anchored monitor rows were not unique: " + selectionDetail +
                    $"; source={components.Count}, " +
                    $"ignoredProjectionDuplicates={ignoredProjectionDuplicates}; geometry: " +
                    DescribeProjectionGeometry(
                        projections,
                        profitAnchor,
                        deadlineAnchor,
                        Array.Empty<int>(),
                        Array.Empty<int>());
                return false;
            }

            LogComponentSelectionDiagnostics(components, profitAnchor, deadlineAnchor, selectedIndices);

            var selectedComponents = new List<RawFaceComponent>(selectedIndices.Length);
            for (int i = 0; i < selectedIndices.Length; i++)
                selectedComponents.Add(components[selectedIndices[i]]);
            components = selectedComponents;
            if (ignoredProjectionDuplicates > 0 || rejectedIndices.Length > 0)
            {
                TerminalUpgradesBootstrap.Log.LogInfo(
                    "[LGUShipSystems.MonitorRow] Selected anchored monitor rows; " +
                    $"ignoredProjectionDuplicates={ignoredProjectionDuplicates}, " +
                    $"unpairedComponents={rejectedIndices.Length}; {selectionDetail}; geometry: " +
                    DescribeProjectionGeometry(
                        projections,
                        profitAnchor,
                        deadlineAnchor,
                        selectedIndices,
                        rejectedIndices) + ".");
            }

            List<float> heights = new List<float>(components.Count);
            for (int i = 0; i < components.Count; i++)
            {
                RawFaceComponent component = components[i];
                heights.Add(Mathf.Max(0.001f, component.MaxUp - component.MinUp));
            }
            heights.Sort();
            int middleHeight = heights.Count / 2;
            float medianHeight = (heights.Count & 1) == 0
                ? (heights[middleHeight - 1] + heights[middleHeight]) * 0.5f
                : heights[middleHeight];
            float rowTolerance = Mathf.Max(0.05f, medianHeight * 0.65f);

            components.Sort((left, right) => left.CenterUp.CompareTo(right.CenterUp));
            for (int i = 0; i < components.Count; i++)
            {
                RawFaceComponent component = components[i];
                List<RawFaceComponent> target = null;
                for (int rowIndex = 0; rowIndex < rows.Count; rowIndex++)
                {
                    List<RawFaceComponent> candidate = rows[rowIndex];
                    float average = 0f;
                    for (int c = 0; c < candidate.Count; c++) average += candidate[c].CenterUp;
                    average /= candidate.Count;
                    if (Mathf.Abs(component.CenterUp - average) <= rowTolerance)
                    {
                        target = candidate;
                        break;
                    }
                }

                if (target == null)
                {
                    target = new List<RawFaceComponent>(components.Count);
                    rows.Add(target);
                }
                target.Add(component);
            }

            rows.Sort((left, right) => AverageUp(left).CompareTo(AverageUp(right)));
            bool validRowCounts = rows.Count == 2 &&
                rows[0].Count >= 3 &&
                rows[1].Count >= 3 &&
                (rows[0].Count == 3 || rows[1].Count == 3) &&
                rows[0].Count + rows[1].Count == selectedIndices.Length;
            if (!validRowCounts)
            {
                error = $"BlackScreen clustering did not preserve the anchored rows; rows={rows.Count}, " +
                    $"counts={string.Join(",", rows.ConvertAll(row => row.Count.ToString()).ToArray())}, " +
                    $"selected={selectedIndices.Length}, " +
                    $"medianHeight={medianHeight:0.000}, tolerance={rowTolerance:0.000}";
                return false;
            }

            return true;
        }

        // Always-on diagnostics for the seven-vs-six component mystery: one
        // line per candidate component (selected or not) recording its
        // projected size, world center, triangle count, and which anchor
        // role (if any) it was chosen for. This is the evidence trail the
        // next live run needs to identify an unexpectedly large component
        // before it can ever reach overlay construction.
        private void LogComponentSelectionDiagnostics(
            List<RawFaceComponent> components,
            MonitorFaceAnchorProjection profitAnchor,
            MonitorFaceAnchorProjection deadlineAnchor,
            int[] selectedIndices)
        {
            var selected = new HashSet<int>(selectedIndices);
            for (int i = 0; i < components.Count; i++)
            {
                RawFaceComponent component = components[i];
                float width = component.MaxRight - component.MinRight;
                float height = component.MaxUp - component.MinUp;
                bool isSelected = selected.Contains(i);
                string role = !isSelected
                    ? "unselected"
                    : AnchorContains(component, profitAnchor)
                        ? "quota"
                        : AnchorContains(component, deadlineAnchor)
                            ? "deadline"
                            : "row";
                TerminalUpgradesBootstrap.Log.LogInfo(
                    "[LGUShipSystems.MonitorRow] Component candidate " +
                    $"#{i} selected={isSelected} role={role} " +
                    $"width={width:0.000} height={height:0.000} " +
                    $"center=({component.WorldCenter.x:0.000},{component.WorldCenter.y:0.000}," +
                    $"{component.WorldCenter.z:0.000}) triangles={component.TriangleIndices.Count}.");
            }
        }

        private static bool AnchorContains(RawFaceComponent component, MonitorFaceAnchorProjection anchor)
        {
            return anchor.Right >= component.MinRight && anchor.Right <= component.MaxRight &&
                anchor.Up >= component.MinUp && anchor.Up <= component.MaxUp;
        }

        private void PopulateProjectionBounds(RawFaceComponent component)
        {
            component.MinRight = float.PositiveInfinity;
            component.MaxRight = float.NegativeInfinity;
            component.MinUp = float.PositiveInfinity;
            component.MaxUp = float.NegativeInfinity;
            for (int i = 0; i < component.TriangleIndices.Count; i++)
            {
                int triangle = component.TriangleIndices[i];
                for (int corner = 0; corner < 3; corner++)
                {
                    int sourceIndex = _sourceTriangles[triangle * 3 + corner];
                    Vector3 world = SourceRenderer.transform.TransformPoint(_sourceVertices[sourceIndex]);
                    float right = Vector3.Dot(world, RightAxis);
                    float up = Vector3.Dot(world, UpAxis);
                    component.MinRight = Mathf.Min(component.MinRight, right);
                    component.MaxRight = Mathf.Max(component.MaxRight, right);
                    component.MinUp = Mathf.Min(component.MinUp, up);
                    component.MaxUp = Mathf.Max(component.MaxUp, up);
                }
            }

            component.WorldCenter = SourceRenderer.transform.TransformPoint(component.LocalBounds.center);
            component.CenterRight = (component.MinRight + component.MaxRight) * 0.5f;
            component.CenterUp = (component.MinUp + component.MaxUp) * 0.5f;
        }

        private static string DescribeProjectionGeometry(
            IReadOnlyList<MonitorFaceProjection> projections,
            MonitorFaceAnchorProjection profitAnchor,
            MonitorFaceAnchorProjection deadlineAnchor,
            IReadOnlyList<int> selectedSourceIndices,
            IReadOnlyList<int> rejectedSourceIndices)
        {
            var selected = new HashSet<int>();
            if (selectedSourceIndices != null)
            {
                for (int i = 0; i < selectedSourceIndices.Count; i++)
                    selected.Add(selectedSourceIndices[i]);
            }
            var rejected = new HashSet<int>();
            if (rejectedSourceIndices != null)
            {
                for (int i = 0; i < rejectedSourceIndices.Count; i++)
                    rejected.Add(rejectedSourceIndices[i]);
            }

            var builder = new StringBuilder();
            for (int i = 0; i < projections.Count; i++)
            {
                if (i > 0) builder.Append(" | ");
                MonitorFaceProjection face = projections[i];
                builder.Append('#').Append(face.SourceIndex)
                    .Append(" order=").Append(face.SourceOrder)
                    .Append(" triangles=").Append(face.TriangleCount)
                    .Append(" right=[").Append(face.MinRight.ToString("0.000"))
                    .Append(',').Append(face.MaxRight.ToString("0.000"))
                    .Append("] up=[").Append(face.MinUp.ToString("0.000"))
                    .Append(',').Append(face.MaxUp.ToString("0.000"))
                    .Append("] center=(").Append(face.CenterRight.ToString("0.000"))
                    .Append(',').Append(face.CenterUp.ToString("0.000"))
                    .Append(") profitDistance=")
                    .Append(DistanceToProjection(face, profitAnchor).ToString("0.000"))
                    .Append(" deadlineDistance=")
                    .Append(DistanceToProjection(face, deadlineAnchor).ToString("0.000"))
                    .Append(" role=")
                    .Append(selected.Count == 0
                        ? "candidate"
                        : selected.Contains(face.SourceIndex)
                            ? "selected"
                            : rejected.Contains(face.SourceIndex)
                                ? "unpaired"
                                : "projectionDuplicate");
            }
            return builder.ToString();
        }

        private static float DistanceToProjection(
            MonitorFaceProjection face,
            MonitorFaceAnchorProjection anchor)
        {
            float rightDistance = anchor.Right < face.MinRight
                ? face.MinRight - anchor.Right
                : anchor.Right > face.MaxRight ? anchor.Right - face.MaxRight : 0f;
            float upDistance = anchor.Up < face.MinUp
                ? face.MinUp - anchor.Up
                : anchor.Up > face.MaxUp ? anchor.Up - face.MaxUp : 0f;
            return Mathf.Sqrt(
                rightDistance * rightDistance +
                upDistance * upDistance);
        }

        private static float AverageUp(List<RawFaceComponent> row)
        {
            float total = 0f;
            for (int i = 0; i < row.Count; i++) total += row[i].CenterUp;
            return row.Count > 0 ? total / row.Count : 0f;
        }

        private void ScanGeneralImprovementsClaims()
        {
            if (_generalImprovementsClaimsScanned || !IsValid)
                return;

            _generalImprovementsClaimsScanned = true;

            // #599: the yield used to cover only the ticker row. Every face in
            // this map lives on MonitorWall/Cube, whose MeshRenderer GI disables
            // wholesale — and each consumer paints by parenting a fresh overlay
            // quad to that renderer's transform, which GI does *not* disable. So
            // the un-yielded rows did not merely paint a hidden mesh, they drew
            // loose quads into the space GI's own screens occupy. Yield the
            // whole map instead: fuel readout, quota/deadline panels and ticker
            // row all stand down together.
            if (GeneralImprovementsUsesReplacementMesh())
            {
                int yielded = 0;
                for (int r = 0; r < _rows.Count; r++)
                {
                    MonitorWallRow row = _rows[r];
                    for (int i = 0; i < row.Faces.Count; i++)
                    {
                        if (row.Faces[i].TryClaim("GeneralImprovements:replacement-monitor-mesh", out _))
                            yielded++;
                    }
                }
                TerminalUpgradesBootstrap.Log.LogWarning(
                    "[LGUShipSystems.MonitorRow] GeneralImprovements replacement monitor mesh is active; " +
                    $"all {yielded} monitor-wall face(s) yielded.");
                return;
            }

            int targetIndex = _deadlineRowIndex == 0 ? 1 : 0;
            if (targetIndex < 0 || targetIndex >= _rows.Count)
                return;

            MonitorWallRow targetRow = _rows[targetIndex];

            StartOfRound sor = StartOfRound.Instance;
            Transform root = sor != null && sor.profitQuotaMonitorBGImage != null
                ? sor.profitQuotaMonitorBGImage.transform.parent
                : null;
            if (root == null)
                return;

            RectTransform[] rects = root.GetComponentsInChildren<RectTransform>(true);
            HashSet<MonitorWallFace> claimed = new HashSet<MonitorWallFace>();
            for (int i = 0; i < rects.Length; i++)
            {
                RectTransform rect = rects[i];
                if (rect == null || !rect.gameObject.activeInHierarchy ||
                    !LooksLikeGeneralImprovementsMonitorClone(rect.name))
                    continue;

                MonitorWallFace nearest = FindNearestFaceInRow(targetRow, rect.position, rect);
                if (nearest == null || !IsRectCloseEnoughToFace(rect, nearest))
                    continue;

                if (nearest.TryClaim($"GeneralImprovements:{rect.name}", out _))
                    claimed.Add(nearest);
            }

            if (claimed.Count > 0)
            {
                TerminalUpgradesBootstrap.Log.LogWarning(
                    $"[LGUShipSystems.MonitorRow] GeneralImprovements owns {claimed.Count} target-row face(s); ticker row yielded.");
            }
        }

        // Delegated to the assembly's single GeneralImprovements monitor probe
        // (#599). The old copy read NewMonitorMeshActive, which misreports on GI
        // builds before 1.5.4 and left the ticker row painting a mesh GI had
        // already disabled.
        private static bool GeneralImprovementsUsesReplacementMesh() =>
            GeneralImprovementsMonitors.BetterMonitorsActive;

        private static bool LooksLikeGeneralImprovementsMonitorClone(string name)
        {
            if (string.IsNullOrEmpty(name))
                return false;

            int last = name.Length - 1;
            while (last >= 0 && char.IsDigit(name[last])) last--;
            if (last == name.Length - 1)
                return false;

            return name.IndexOf("BG", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Text", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.StartsWith("ExtraBackground", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsRectCloseEnoughToFace(RectTransform rect, MonitorWallFace face)
        {
            Vector3 localDelta = rect.InverseTransformVector(face.WorldCenter - rect.position);
            float weighted = localDelta.x * localDelta.x + localDelta.y * localDelta.y + localDelta.z * localDelta.z * 9f;
            return weighted <= 4f;
        }

        private int FindNearestRowIndex(Vector3 worldPosition, RectTransform reference)
        {
            MonitorWallFace nearest = FindNearestFace(worldPosition, reference);
            return nearest != null ? nearest.RowIndex : -1;
        }

        private MonitorWallFace FindNearestFace(Vector3 worldPosition, RectTransform reference)
        {
            MonitorWallFace best = null;
            float bestDistance = float.PositiveInfinity;
            for (int rowIndex = 0; rowIndex < _rows.Count; rowIndex++)
            {
                MonitorWallFace candidate = FindNearestFaceInRow(_rows[rowIndex], worldPosition, reference);
                if (candidate == null) continue;
                float distance = WeightedDistanceSquared(candidate.WorldCenter, worldPosition, reference);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = candidate;
                }
            }
            return best;
        }

        private static MonitorWallFace FindNearestFaceInRow(
            MonitorWallRow row,
            Vector3 worldPosition,
            RectTransform reference)
        {
            MonitorWallFace best = null;
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < row.Faces.Count; i++)
            {
                MonitorWallFace candidate = row.Faces[i];
                float distance = WeightedDistanceSquared(candidate.WorldCenter, worldPosition, reference);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = candidate;
                }
            }
            return best;
        }

        private static float WeightedDistanceSquared(
            Vector3 candidate,
            Vector3 target,
            RectTransform reference)
        {
            Vector3 delta = candidate - target;
            if (reference == null)
                return delta.sqrMagnitude;

            Vector3 local = reference.InverseTransformVector(delta);
            return local.x * local.x + local.y * local.y + local.z * local.z * 9f;
        }

        private Mesh BuildOverlayMesh(
            MonitorWallFace face,
            string meshName,
            Func<int, Vector3, Vector2> uvForVertex)
        {
            Vector3 localNormal = ComputeAverageLocalNormal(face.TriangleIndices);
            Vector3 worldNormal = SourceRenderer.transform.TransformDirection(localNormal);
            Vector3 inward = ResolveInteriorDirection(face.WorldCenter, worldNormal);
            Vector3 localOffset = SourceRenderer.transform.InverseTransformDirection(inward * FaceOverlayOffset);

            List<Vector3> vertices = new List<Vector3>(face.TriangleIndices.Count * 3);
            List<Vector3> normals = new List<Vector3>(face.TriangleIndices.Count * 3);
            List<Vector2> uvs = new List<Vector2>(face.TriangleIndices.Count * 3);
            List<int> triangles = new List<int>(face.TriangleIndices.Count * 3);
            for (int i = 0; i < face.TriangleIndices.Count; i++)
            {
                int triangle = face.TriangleIndices[i];
                for (int corner = 0; corner < 3; corner++)
                {
                    int sourceIndex = _sourceTriangles[triangle * 3 + corner];
                    Vector3 local = _sourceVertices[sourceIndex];
                    Vector3 world = SourceRenderer.transform.TransformPoint(local);
                    vertices.Add(local + localOffset);
                    normals.Add(_sourceNormals != null && sourceIndex < _sourceNormals.Length
                        ? _sourceNormals[sourceIndex]
                        : localNormal);
                    uvs.Add(uvForVertex(sourceIndex, world));
                    triangles.Add(triangles.Count);
                }
            }

            Mesh mesh = new Mesh { name = meshName };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private void GetProjectionBounds(
            MonitorWallFace face,
            Vector3 rightAxis,
            Vector3 upAxis,
            out float minRight,
            out float maxRight,
            out float minUp,
            out float maxUp)
        {
            minRight = float.PositiveInfinity;
            maxRight = float.NegativeInfinity;
            minUp = float.PositiveInfinity;
            maxUp = float.NegativeInfinity;
            for (int i = 0; i < face.TriangleIndices.Count; i++)
            {
                int triangle = face.TriangleIndices[i];
                for (int corner = 0; corner < 3; corner++)
                {
                    int sourceIndex = _sourceTriangles[triangle * 3 + corner];
                    Vector3 world = SourceRenderer.transform.TransformPoint(_sourceVertices[sourceIndex]);
                    float right = Vector3.Dot(world, rightAxis);
                    float up = Vector3.Dot(world, upAxis);
                    minRight = Mathf.Min(minRight, right);
                    maxRight = Mathf.Max(maxRight, right);
                    minUp = Mathf.Min(minUp, up);
                    maxUp = Mathf.Max(maxUp, up);
                }
            }
        }

        /// <summary>
        /// Gives a face the in-plane basis its own content is mapped through.
        /// The frame is taken from the screen's own boundary edges, so it is
        /// square to the bezel by construction; world up only decides which of
        /// the quad's two edge directions is the vertical and which way up is.
        /// A screen angled toward the pilot seat therefore keeps its content
        /// square to its bezel and spanning its full width, neither of which
        /// survives projection onto the wall's shared axes.
        /// </summary>
        private void ResolveFaceFrame(MonitorWallFace face)
        {
            if (!TryResolveFaceAxes(face, out Vector3 right, out Vector3 up, out Vector3 normal))
                return;

            GetProjectionBounds(
                face,
                right,
                up,
                out float minRight,
                out float maxRight,
                out float minUp,
                out float maxUp);

            // right/up/normal is orthonormal, so a point is recovered exactly
            // from its three components. The face's own plane offset comes from
            // its centre.
            float planeOffset = Vector3.Dot(face.WorldCenter, normal);
            float midUp = (minUp + maxUp) * 0.5f;
            Vector3 leftEdge = right * minRight + up * midUp + normal * planeOffset;
            Vector3 rightEdge = right * maxRight + up * midUp + normal * planeOffset;

            face.SetLocalFrame(right, up, minRight, maxRight, minUp, maxUp, leftEdge, rightEdge);
        }

        /// <summary>
        /// Resolves a face's world-space in-plane basis from the geometry as it
        /// stands right now. Called both when the map is built and again
        /// whenever an overlay mesh is built, because these are world-space
        /// axes and the ship moves between the two.
        /// </summary>
        /// <remarks>
        /// The plane comes from the averaged triangle normal, which is exact
        /// for a flat screen. The in-plane rotation comes from the face's own
        /// boundary edges rather than from flattened world up: a screen yawed
        /// toward the pilot seat has side edges that do not run along flattened
        /// world up, and a frame off by those few degrees draws content rotated
        /// and then stretches it across the bounding box it spans in that
        /// rotated frame. Flattened world up remains the fallback for a face
        /// with no usable boundary, and remains what decides which way is up.
        /// </remarks>
        private bool TryResolveFaceAxes(
            MonitorWallFace face,
            out Vector3 right,
            out Vector3 up,
            out Vector3 normal)
        {
            right = Vector3.right;
            up = Vector3.up;
            normal = Vector3.forward;

            Vector3 localNormal = ComputeAverageLocalNormal(face.TriangleIndices);
            Vector3 planeNormal = SourceRenderer.transform.TransformDirection(localNormal);
            if (planeNormal.sqrMagnitude < 0.000001f)
                return false;
            planeNormal = planeNormal.normalized;

            Vector3 referenceUp = UpAxis - planeNormal * Vector3.Dot(UpAxis, planeNormal);
            if (referenceUp.sqrMagnitude < 0.000001f)
            {
                // Degenerate only if the screen faces straight up or down.
                referenceUp = ForwardAxis - planeNormal * Vector3.Dot(ForwardAxis, planeNormal);
                if (referenceUp.sqrMagnitude < 0.000001f)
                    return false;
            }
            referenceUp = referenceUp.normalized;

            Vector3 referenceRight = Vector3.Cross(referenceUp, planeNormal);
            if (referenceRight.sqrMagnitude < 0.000001f)
                return false;
            referenceRight = referenceRight.normalized;

            up = referenceUp;
            if (TryResolveDominantEdgeAxis(face, referenceRight, referenceUp, out Vector3 edgeAxis))
            {
                // The edge axis names a line, not a direction, and either of the
                // quad's two edge families may have won it. Take whichever of
                // the pair leans closer to the screen's own vertical as up, so
                // content can never come out sideways, and orient it with that
                // vertical so it can never come out upside down.
                Vector3 perpendicular = Vector3.Cross(planeNormal, edgeAxis);
                up = Mathf.Abs(Vector3.Dot(edgeAxis, referenceUp)) >= Mathf.Abs(Vector3.Dot(perpendicular, referenceUp))
                    ? edgeAxis
                    : perpendicular;
                if (Vector3.Dot(up, referenceUp) < 0f)
                    up = -up;
                if (up.sqrMagnitude < 0.000001f)
                    up = referenceUp;
                up = up.normalized;
            }

            right = Vector3.Cross(up, planeNormal);
            if (right.sqrMagnitude < 0.000001f)
                return false;
            right = right.normalized;
            if (Vector3.Dot(right, RightAxis) < 0f)
                right = -right;

            // right/up stay orthonormal, so the plane normal that pairs with
            // them — including the flip above — is their cross product.
            normal = Vector3.Cross(right, up);
            if (normal.sqrMagnitude < 0.000001f)
                return false;
            normal = normal.normalized;
            return true;
        }

        /// <summary>
        /// Finds the direction the face's boundary edges run, in world space.
        /// </summary>
        /// <remarks>
        /// Edges are pooled on the same quantized vertex key the component walk
        /// welds on, so an edge shared by two triangles — a quad's diagonal —
        /// is seen twice and skipped, leaving only the outline. Each remaining
        /// edge is accumulated at four times its in-plane angle: the two edge
        /// families of a rectangle sit 90 degrees apart and so land on the same
        /// accumulated direction instead of cancelling, which makes a square
        /// screen as well determined as a long one and stops a face near 45
        /// degrees from flipping between sessions — both branches of that flip
        /// name the same pair of axes, and the caller picks between the pair by
        /// uprightness rather than by sign.
        /// </remarks>
        private bool TryResolveDominantEdgeAxis(
            MonitorWallFace face,
            Vector3 referenceRight,
            Vector3 referenceUp,
            out Vector3 axis)
        {
            axis = Vector3.zero;
            Dictionary<string, FaceBoundaryEdge> edges =
                new Dictionary<string, FaceBoundaryEdge>(
                    Mathf.Max(4, face.TriangleIndices.Count * 3),
                    StringComparer.Ordinal);
            for (int i = 0; i < face.TriangleIndices.Count; i++)
            {
                int triangle = face.TriangleIndices[i];
                for (int corner = 0; corner < 3; corner++)
                {
                    int from = _sourceTriangles[triangle * 3 + corner];
                    int to = _sourceTriangles[triangle * 3 + (corner + 1) % 3];
                    string fromKey = QuantizedVertexKey(_sourceVertices[from]);
                    string toKey = QuantizedVertexKey(_sourceVertices[to]);
                    if (string.Equals(fromKey, toKey, StringComparison.Ordinal))
                        continue;

                    string key = string.CompareOrdinal(fromKey, toKey) < 0
                        ? fromKey + "|" + toKey
                        : toKey + "|" + fromKey;
                    if (edges.TryGetValue(key, out FaceBoundaryEdge existing))
                    {
                        existing.Uses++;
                        edges[key] = existing;
                        continue;
                    }

                    edges[key] = new FaceBoundaryEdge
                    {
                        Uses = 1,
                        Direction = SourceRenderer.transform.TransformVector(
                            _sourceVertices[to] - _sourceVertices[from])
                    };
                }
            }

            float sumRight = 0f;
            float sumUp = 0f;
            float total = 0f;
            foreach (KeyValuePair<string, FaceBoundaryEdge> entry in edges)
            {
                if (entry.Value.Uses != 1)
                    continue;

                float across = Vector3.Dot(entry.Value.Direction, referenceRight);
                float upward = Vector3.Dot(entry.Value.Direction, referenceUp);
                float lengthSquared = across * across + upward * upward;
                if (lengthSquared < 0.000001f)
                    continue;

                float inverse = 1f / lengthSquared;
                float doubledRight = (across * across - upward * upward) * inverse;
                float doubledUp = 2f * across * upward * inverse;
                sumRight += (doubledRight * doubledRight - doubledUp * doubledUp) * lengthSquared;
                sumUp += 2f * doubledRight * doubledUp * lengthSquared;
                total += lengthSquared;
            }

            if (total < 0.000001f)
                return false;

            // One for a clean rectangle, near zero for a boundary with no
            // consistent direction at all, which falls back to flattened up.
            float coherence = Mathf.Sqrt(sumRight * sumRight + sumUp * sumUp) / total;
            if (coherence < 0.25f)
                return false;

            float angle = Mathf.Atan2(sumUp, sumRight) * 0.25f;
            axis = referenceRight * Mathf.Cos(angle) + referenceUp * Mathf.Sin(angle);
            return axis.sqrMagnitude > 0.000001f;
        }

        private struct FaceBoundaryEdge
        {
            internal int Uses;
            internal Vector3 Direction;
        }

        private Vector3 ComputeAverageLocalNormal(IReadOnlyList<int> triangleIndices)
        {
            Vector3 normal = Vector3.zero;
            for (int i = 0; i < triangleIndices.Count; i++)
            {
                int triangle = triangleIndices[i];
                int a = _sourceTriangles[triangle * 3];
                int b = _sourceTriangles[triangle * 3 + 1];
                int c = _sourceTriangles[triangle * 3 + 2];
                Vector3 triangleNormal = Vector3.Cross(
                    _sourceVertices[b] - _sourceVertices[a],
                    _sourceVertices[c] - _sourceVertices[a]);
                if (triangleNormal.sqrMagnitude > 0.000001f)
                    normal += triangleNormal.normalized;
            }
            return normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.forward;
        }

        private bool CanBuild(MonitorWallFace face)
        {
            return IsCurrentSourceAlive() && face != null && face.OwnerMap == this &&
                   _sourceTriangles != null && _sourceVertices != null;
        }

        private bool IsCurrentSourceAlive()
        {
            if (!IsValid || SourceRenderer == null || SourceMesh == null || SourceMaterial == null)
                return false;

            MeshFilter filter = SourceRenderer.GetComponent<MeshFilter>();
            return filter != null && filter.sharedMesh == SourceMesh;
        }

        private bool Fail(string reason, bool retryOnWorldProbe = false)
        {
            IsValid = false;
            InvalidReason = string.IsNullOrWhiteSpace(reason) ? "unknown face-map failure" : reason;
            _retryOnWorldProbe = retryOnWorldProbe;
            if (retryOnWorldProbe)
                _nextTransientRetryAt = Time.unscaledTime + TransientRetryCooldownSeconds;
            if (!_warnedInvalid)
            {
                _warnedInvalid = true;
                TerminalUpgradesBootstrap.Log.LogWarning(
                    $"[LGUShipSystems.MonitorRow] Refusing to bind small-monitor faces: {InvalidReason}.");
            }
            return false;
        }

        internal static int ResolveBlackScreenMaterialIndex(MeshRenderer renderer)
        {
            if (renderer == null)
                return -1;

            Material[] materials;
            try { materials = renderer.sharedMaterials; }
            catch { return -1; }

            for (int i = 0; i < materials.Length; i++)
            {
                string name = materials[i] != null ? materials[i].name ?? string.Empty : string.Empty;
                if (name.IndexOf("BlackScreen", StringComparison.OrdinalIgnoreCase) >= 0)
                    return i;
            }
            return -1;
        }

        /// <summary>
        /// Returns the BlackScreen submesh geometry, extracting it from the GPU
        /// buffers only when the cached copy does not belong to this exact mesh.
        /// The readback is a synchronous GPU stall, so paying it once per mesh
        /// instead of once per rebuild is what keeps the world probe cheap.
        /// </summary>
        private static bool TryGetSharedMeshData(
            Mesh mesh,
            int submeshIndex,
            out int[] triangles,
            out Vector3[] vertices,
            out Vector3[] normals,
            out bool reused,
            out string error)
        {
            reused = false;
            triangles = null;
            vertices = null;
            normals = null;
            error = null;
            if (mesh == null || submeshIndex < 0 || submeshIndex >= mesh.subMeshCount)
            {
                error = "invalid mesh or BlackScreen submesh index";
                return false;
            }

            // Instance id alone would miss a ship-layout mod that rewrites the
            // wall mesh in place, so the counts ride along as a cheap dirty
            // check. Both are CPU-side descriptors; neither touches the buffers.
            int instanceId = mesh.GetInstanceID();
            int vertexCount = mesh.vertexCount;
            int indexCount = (int)mesh.GetIndexCount(submeshIndex);
            if (_cachedMeshTriangles != null &&
                _cachedMeshVertices != null &&
                _cachedMeshInstanceId == instanceId &&
                _cachedMeshSubmeshIndex == submeshIndex &&
                _cachedMeshVertexCount == vertexCount &&
                _cachedMeshIndexCount == indexCount)
            {
                triangles = _cachedMeshTriangles;
                vertices = _cachedMeshVertices;
                normals = _cachedMeshNormals;
                reused = true;
                return true;
            }

            if (!ExtractMeshDataFromGpuBuffers(
                    mesh,
                    submeshIndex,
                    out triangles,
                    out vertices,
                    out normals,
                    // The wall's authored UVs are no longer a mapping source;
                    // every overlay projects through its own face's basis.
                    out _,
                    out error))
            {
                InvalidateSharedMeshData();
                return false;
            }

            _cachedMeshInstanceId = instanceId;
            _cachedMeshSubmeshIndex = submeshIndex;
            _cachedMeshVertexCount = vertexCount;
            _cachedMeshIndexCount = indexCount;
            _cachedMeshTriangles = triangles;
            _cachedMeshVertices = vertices;
            _cachedMeshNormals = normals;
            return true;
        }

        private static void InvalidateSharedMeshData()
        {
            _cachedMeshInstanceId = 0;
            _cachedMeshSubmeshIndex = -1;
            _cachedMeshVertexCount = -1;
            _cachedMeshIndexCount = -1;
            _cachedMeshTriangles = null;
            _cachedMeshVertices = null;
            _cachedMeshNormals = null;
        }

        private static bool ExtractMeshDataFromGpuBuffers(
            Mesh mesh,
            int submeshIndex,
            out int[] triangles,
            out Vector3[] vertices,
            out Vector3[] normals,
            out Vector2[] uvs,
            out string error)
        {
            triangles = null;
            vertices = null;
            normals = null;
            uvs = null;
            error = "mesh data could not be read";
            if (mesh == null || submeshIndex < 0 || submeshIndex >= mesh.subMeshCount)
            {
                error = "invalid mesh or BlackScreen submesh index";
                return false;
            }

            int vertexCount = mesh.vertexCount;
            if (vertexCount <= 0)
            {
                error = "GPU mesh data had no vertices";
                return false;
            }

            if (!TryReadVector3AttributeFromGpu(mesh, VertexAttribute.Position, vertexCount, true, out vertices, out error))
                return false;
            if (!TryReadVector3AttributeFromGpu(mesh, VertexAttribute.Normal, vertexCount, false, out normals, out error))
            {
                normals = new Vector3[vertexCount];
                for (int i = 0; i < vertexCount; i++) normals[i] = Vector3.forward;
            }
            if (!TryReadVector2AttributeFromGpu(mesh, VertexAttribute.TexCoord0, vertexCount, false, out uvs, out error))
                uvs = new Vector2[vertexCount];
            if (!TryReadSubmeshIndicesFromGpu(mesh, submeshIndex, out triangles, out error))
                return false;

            error = null;
            return true;
        }

        private static bool TryReadVector3AttributeFromGpu(
            Mesh mesh,
            VertexAttribute attribute,
            int vertexCount,
            bool required,
            out Vector3[] values,
            out string error)
        {
            values = null;
            if (!TryReadAttributeBytes(mesh, attribute, required, out byte[] bytes, out int stride, out int offset,
                    out VertexAttributeFormat format, out int dimension, out error))
                return false;

            values = new Vector3[vertexCount];
            int componentSize = VertexAttributeFormatSize(format);
            for (int i = 0; i < vertexCount; i++)
            {
                int baseOffset = i * stride + offset;
                values[i] = new Vector3(
                    dimension > 0 ? ReadVertexAttributeComponent(bytes, baseOffset, format) : 0f,
                    dimension > 1 ? ReadVertexAttributeComponent(bytes, baseOffset + componentSize, format) : 0f,
                    dimension > 2 ? ReadVertexAttributeComponent(bytes, baseOffset + componentSize * 2, format) : 0f);
            }
            return true;
        }

        private static bool TryReadVector2AttributeFromGpu(
            Mesh mesh,
            VertexAttribute attribute,
            int vertexCount,
            bool required,
            out Vector2[] values,
            out string error)
        {
            values = null;
            if (!TryReadAttributeBytes(mesh, attribute, required, out byte[] bytes, out int stride, out int offset,
                    out VertexAttributeFormat format, out int dimension, out error))
                return false;

            values = new Vector2[vertexCount];
            int componentSize = VertexAttributeFormatSize(format);
            for (int i = 0; i < vertexCount; i++)
            {
                int baseOffset = i * stride + offset;
                values[i] = new Vector2(
                    dimension > 0 ? ReadVertexAttributeComponent(bytes, baseOffset, format) : 0f,
                    dimension > 1 ? ReadVertexAttributeComponent(bytes, baseOffset + componentSize, format) : 0f);
            }
            return true;
        }

        private static bool TryReadAttributeBytes(
            Mesh mesh,
            VertexAttribute attribute,
            bool required,
            out byte[] bytes,
            out int stride,
            out int offset,
            out VertexAttributeFormat format,
            out int dimension,
            out string error)
        {
            bytes = null;
            stride = 0;
            offset = 0;
            format = VertexAttributeFormat.Float32;
            dimension = 0;
            error = null;
            if (!mesh.HasVertexAttribute(attribute))
            {
                error = required ? $"GPU mesh data missing required {attribute} attribute" : null;
                return false;
            }

            int stream = mesh.GetVertexAttributeStream(attribute);
            stride = mesh.GetVertexBufferStride(stream);
            offset = mesh.GetVertexAttributeOffset(attribute);
            format = mesh.GetVertexAttributeFormat(attribute);
            dimension = mesh.GetVertexAttributeDimension(attribute);
            if (stride <= 0 || dimension <= 0 || VertexAttributeFormatSize(format) <= 0)
            {
                error = $"GPU mesh {attribute} attribute has unsupported layout format={format}, dimension={dimension}, stride={stride}";
                return false;
            }

            GraphicsBuffer buffer = null;
            try
            {
                buffer = mesh.GetVertexBuffer(stream);
                if (buffer == null || buffer.count <= 0 || buffer.stride <= 0)
                {
                    error = $"GPU mesh {attribute} vertex buffer was empty";
                    return false;
                }
                bytes = new byte[buffer.count * buffer.stride];
                buffer.GetData(bytes);
                return true;
            }
            catch (Exception ex)
            {
                error = $"GPU mesh {attribute} buffer read failed: {ex.Message}";
                return false;
            }
            finally
            {
                buffer?.Dispose();
            }
        }

        private static bool TryReadSubmeshIndicesFromGpu(
            Mesh mesh,
            int submeshIndex,
            out int[] indices,
            out string error)
        {
            indices = null;
            error = null;
            int indexCount = (int)mesh.GetIndexCount(submeshIndex);
            int indexStart = (int)mesh.GetIndexStart(submeshIndex);
            if (indexCount < 3)
            {
                error = "BlackScreen submesh had fewer than three indices";
                return false;
            }

            int indexSize = mesh.indexFormat == IndexFormat.UInt16 ? 2 : 4;
            GraphicsBuffer buffer = null;
            try
            {
                buffer = mesh.GetIndexBuffer();
                if (buffer == null || buffer.count <= 0 || buffer.stride <= 0)
                {
                    error = "GPU mesh index buffer was empty";
                    return false;
                }

                byte[] bytes = new byte[buffer.count * buffer.stride];
                buffer.GetData(bytes);
                int byteStart = indexStart * indexSize;
                int byteCount = indexCount * indexSize;
                if (byteStart < 0 || byteStart + byteCount > bytes.Length)
                {
                    error = $"GPU mesh index range was outside buffer: start={indexStart}, count={indexCount}, bufferBytes={bytes.Length}";
                    return false;
                }

                indices = new int[indexCount];
                for (int i = 0; i < indexCount; i++)
                {
                    int byteOffset = byteStart + i * indexSize;
                    indices[i] = indexSize == 2
                        ? BitConverter.ToUInt16(bytes, byteOffset)
                        : BitConverter.ToInt32(bytes, byteOffset);
                }
                return true;
            }
            catch (Exception ex)
            {
                error = $"GPU mesh index buffer read failed: {ex.Message}";
                return false;
            }
            finally
            {
                buffer?.Dispose();
            }
        }

        private static int VertexAttributeFormatSize(VertexAttributeFormat format)
        {
            switch (format)
            {
                case VertexAttributeFormat.Float32:
                case VertexAttributeFormat.UInt32:
                case VertexAttributeFormat.SInt32:
                    return 4;
                case VertexAttributeFormat.Float16:
                case VertexAttributeFormat.UNorm16:
                case VertexAttributeFormat.SNorm16:
                case VertexAttributeFormat.UInt16:
                case VertexAttributeFormat.SInt16:
                    return 2;
                case VertexAttributeFormat.UNorm8:
                case VertexAttributeFormat.SNorm8:
                case VertexAttributeFormat.UInt8:
                case VertexAttributeFormat.SInt8:
                    return 1;
                default:
                    return 0;
            }
        }

        private static float ReadVertexAttributeComponent(byte[] bytes, int offset, VertexAttributeFormat format)
        {
            if (bytes == null || offset < 0 || offset >= bytes.Length)
                return 0f;

            switch (format)
            {
                case VertexAttributeFormat.Float32:
                    return offset + 4 <= bytes.Length ? BitConverter.ToSingle(bytes, offset) : 0f;
                case VertexAttributeFormat.Float16:
                    return offset + 2 <= bytes.Length ? HalfToFloat(BitConverter.ToUInt16(bytes, offset)) : 0f;
                case VertexAttributeFormat.UNorm8:
                    return bytes[offset] / 255f;
                case VertexAttributeFormat.SNorm8:
                    return Mathf.Clamp(unchecked((sbyte)bytes[offset]) / 127f, -1f, 1f);
                case VertexAttributeFormat.UNorm16:
                    return offset + 2 <= bytes.Length ? BitConverter.ToUInt16(bytes, offset) / 65535f : 0f;
                case VertexAttributeFormat.SNorm16:
                    return offset + 2 <= bytes.Length ? Mathf.Clamp(BitConverter.ToInt16(bytes, offset) / 32767f, -1f, 1f) : 0f;
                case VertexAttributeFormat.UInt8:
                    return bytes[offset];
                case VertexAttributeFormat.SInt8:
                    return unchecked((sbyte)bytes[offset]);
                case VertexAttributeFormat.UInt16:
                    return offset + 2 <= bytes.Length ? BitConverter.ToUInt16(bytes, offset) : 0f;
                case VertexAttributeFormat.SInt16:
                    return offset + 2 <= bytes.Length ? BitConverter.ToInt16(bytes, offset) : 0f;
                case VertexAttributeFormat.UInt32:
                    return offset + 4 <= bytes.Length ? BitConverter.ToUInt32(bytes, offset) : 0f;
                case VertexAttributeFormat.SInt32:
                    return offset + 4 <= bytes.Length ? BitConverter.ToInt32(bytes, offset) : 0f;
                default:
                    return 0f;
            }
        }

        private static float HalfToFloat(ushort half)
        {
            int sign = (half >> 15) & 1;
            int exponent = (half >> 10) & 0x1f;
            int mantissa = half & 0x3ff;
            if (exponent == 0)
            {
                if (mantissa == 0) return sign == 0 ? 0f : -0f;
                return (sign == 0 ? 1f : -1f) * Mathf.Pow(2f, -14f) * (mantissa / 1024f);
            }
            if (exponent == 31)
            {
                if (mantissa == 0) return sign == 0 ? float.PositiveInfinity : float.NegativeInfinity;
                return float.NaN;
            }
            return (sign == 0 ? 1f : -1f) * Mathf.Pow(2f, exponent - 15) * (1f + mantissa / 1024f);
        }

        private static List<RawFaceComponent> FindConnectedScreenComponents(int[] triangles, Vector3[] vertices)
        {
            List<RawFaceComponent> components = new List<RawFaceComponent>();
            int triangleCount = triangles.Length / 3;
            Dictionary<string, List<int>> vertexToTriangles = new Dictionary<string, List<int>>();
            for (int triangle = 0; triangle < triangleCount; triangle++)
            {
                for (int corner = 0; corner < 3; corner++)
                {
                    int vertexIndex = triangles[triangle * 3 + corner];
                    string key = QuantizedVertexKey(vertices[vertexIndex]);
                    if (!vertexToTriangles.TryGetValue(key, out List<int> adjacent))
                    {
                        adjacent = new List<int>();
                        vertexToTriangles[key] = adjacent;
                    }
                    adjacent.Add(triangle);
                }
            }

            bool[] visited = new bool[triangleCount];
            Queue<int> queue = new Queue<int>();
            for (int start = 0; start < triangleCount; start++)
            {
                if (visited[start]) continue;
                RawFaceComponent component = new RawFaceComponent();
                visited[start] = true;
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    int triangle = queue.Dequeue();
                    component.TriangleIndices.Add(triangle);
                    for (int corner = 0; corner < 3; corner++)
                    {
                        int vertexIndex = triangles[triangle * 3 + corner];
                        component.Encapsulate(vertices[vertexIndex]);
                        string key = QuantizedVertexKey(vertices[vertexIndex]);
                        if (!vertexToTriangles.TryGetValue(key, out List<int> adjacent)) continue;
                        for (int i = 0; i < adjacent.Count; i++)
                        {
                            int neighbor = adjacent[i];
                            if (visited[neighbor]) continue;
                            visited[neighbor] = true;
                            queue.Enqueue(neighbor);
                        }
                    }
                }
                components.Add(component);
            }
            return components;
        }

        private static string QuantizedVertexKey(Vector3 vertex)
        {
            return $"{Mathf.RoundToInt(vertex.x * 10000f)}:{Mathf.RoundToInt(vertex.y * 10000f)}:{Mathf.RoundToInt(vertex.z * 10000f)}";
        }

        private static Vector3 ResolveInteriorDirection(Vector3 monitorTarget, Vector3 candidateNormal)
        {
            Vector3 normal = candidateNormal;
            normal.y = 0f;
            if (normal.sqrMagnitude < 0.0001f)
            {
                Transform ship = ResolveShipTransform();
                normal = ship != null ? ship.forward : Vector3.forward;
                normal.y = 0f;
            }
            if (normal.sqrMagnitude < 0.0001f) normal = Vector3.forward;
            normal.Normalize();

            Vector3 interior = Vector3.zero;
            Transform shipTransform = ResolveShipTransform();
            if (shipTransform != null) interior = shipTransform.position;
            try
            {
                ShipTeleporter teleporter = UnityEngine.Object.FindObjectOfType<ShipTeleporter>();
                if (teleporter != null) interior = teleporter.transform.position;
            }
            catch { }

            Vector3 toInterior = interior - monitorTarget;
            toInterior.y = 0f;
            if (toInterior.sqrMagnitude < 0.0001f) return normal;
            return Vector3.Dot(toInterior, normal) >= 0f ? normal : -normal;
        }

        private static Transform ResolveShipTransform()
        {
            if (StartOfRound.Instance != null && StartOfRound.Instance.elevatorTransform != null)
                return StartOfRound.Instance.elevatorTransform;
            GameObject hangar = GameObject.Find("Environment/HangarShip");
            return hangar != null ? hangar.transform : null;
        }

        private sealed class RawFaceComponent
        {
            internal readonly List<int> TriangleIndices = new List<int>();
            internal Bounds LocalBounds;
            internal Vector3 WorldCenter;
            internal float MinRight;
            internal float MaxRight;
            internal float MinUp;
            internal float MaxUp;
            internal float CenterRight;
            internal float CenterUp;
            private bool _hasBounds;

            internal void Encapsulate(Vector3 point)
            {
                if (!_hasBounds)
                {
                    LocalBounds = new Bounds(point, Vector3.zero);
                    _hasBounds = true;
                }
                else
                {
                    LocalBounds.Encapsulate(point);
                }
            }
        }
    }

    internal sealed class MonitorWallRow
    {
        private readonly List<MonitorWallFace> _faces = new List<MonitorWallFace>(3);

        internal MonitorWallRow(int wallRowNumber)
        {
            WallRowNumber = wallRowNumber;
        }

        internal int WallRowNumber { get; }
        internal IReadOnlyList<MonitorWallFace> Faces => _faces;
        internal float MinRight { get; private set; }
        internal float MaxRight { get; private set; }
        internal float CenterUp { get; private set; }
        internal float Span => MaxRight - MinRight;

        /// <summary>
        /// Length of the row measured across its real surface — every screen's
        /// true width plus every bezel gap. This is what page pixels are
        /// distributed over; <see cref="Span"/> is the flattened shadow of it
        /// and is short by the foreshortening of any angled screen.
        /// </summary>
        internal float ArcSpan { get; private set; }

        internal void Add(MonitorWallFace face)
        {
            _faces.Add(face);
        }

        internal void Seal()
        {
            MinRight = float.PositiveInfinity;
            MaxRight = float.NegativeInfinity;
            CenterUp = 0f;
            for (int i = 0; i < _faces.Count; i++)
            {
                MonitorWallFace face = _faces[i];
                MinRight = Mathf.Min(MinRight, face.MinRight);
                MaxRight = Mathf.Max(MaxRight, face.MaxRight);
                CenterUp += (face.MinUp + face.MaxUp) * 0.5f;
            }
            if (_faces.Count > 0) CenterUp /= _faces.Count;

            // Faces arrive ordered along the row, so walking them accumulates
            // the real surface: each screen's own width, and between two
            // screens the straight-line bezel distance from one screen's
            // trailing edge to the next screen's leading edge.
            float arc = 0f;
            for (int i = 0; i < _faces.Count; i++)
            {
                MonitorWallFace face = _faces[i];
                if (i > 0)
                {
                    arc += Vector3.Distance(
                        _faces[i - 1].RightEdgeCenter,
                        face.LeftEdgeCenter);
                }

                float width = face.HasLocalFrame
                    ? face.PhysicalWidth
                    : Mathf.Max(0.0001f, face.MaxRight - face.MinRight);
                face.SetArc(arc, arc + width);
                arc += width;
            }
            ArcSpan = arc;
        }
    }

    internal sealed class MonitorWallFace
    {
        private readonly List<int> _triangleIndices;

        internal MonitorWallFace(
            MonitorWallFaceMap ownerMap,
            int rowIndex,
            int columnIndex,
            List<int> triangleIndices,
            Bounds localBounds,
            Vector3 worldCenter,
            float minRight,
            float maxRight,
            float minUp,
            float maxUp)
        {
            OwnerMap = ownerMap;
            RowIndex = rowIndex;
            ColumnIndex = columnIndex;
            _triangleIndices = new List<int>(triangleIndices);
            LocalBounds = localBounds;
            WorldCenter = worldCenter;
            MinRight = minRight;
            MaxRight = maxRight;
            MinUp = minUp;
            MaxUp = maxUp;
        }

        internal MonitorWallFaceMap OwnerMap { get; }
        internal int RowIndex { get; }
        internal int ColumnIndex { get; }
        internal string Key => $"{RowIndex + 2}:{ColumnIndex + 1}";
        internal IReadOnlyList<int> TriangleIndices => _triangleIndices;
        internal Bounds LocalBounds { get; }
        internal Vector3 WorldCenter { get; }

        /// <summary>Extent projected on the wall's shared axes. Only meaningful
        /// for ordering and clustering: a face angled away from those axes is
        /// foreshortened, so this is not its physical size.</summary>
        internal float MinRight { get; }
        internal float MaxRight { get; }
        internal float MinUp { get; }
        internal float MaxUp { get; }

        /// <summary>
        /// The face's own in-plane basis. Content mapped through it is square
        /// to this screen's bezel whatever angle the screen is mounted at,
        /// which the shared wall axes cannot promise.
        /// </summary>
        internal Vector3 FaceRight { get; private set; } = Vector3.right;
        internal Vector3 FaceUp { get; private set; } = Vector3.up;
        internal float LocalRightMin { get; private set; }
        internal float LocalRightMax { get; private set; }
        internal float LocalUpMin { get; private set; }
        internal float LocalUpMax { get; private set; }
        internal Vector3 LeftEdgeCenter { get; private set; }
        internal Vector3 RightEdgeCenter { get; private set; }
        internal bool HasLocalFrame { get; private set; }

        /// <summary>True width of the screen, measured in its own plane.</summary>
        internal float PhysicalWidth => LocalRightMax - LocalRightMin;

        /// <summary>
        /// Where this screen starts and ends along the row's real surface,
        /// walking face widths and bezel gaps. Page pixels are allotted from
        /// this rather than from the projected extent, so an angled screen is
        /// not handed fewer pixels than its surface needs.
        /// </summary>
        internal float ArcMin { get; private set; }
        internal float ArcMax { get; private set; }
        internal float ArcWidth => ArcMax - ArcMin;

        internal string ClaimedBy { get; private set; }
        internal bool IsUnclaimed => string.IsNullOrEmpty(ClaimedBy);

        internal void SetLocalFrame(
            Vector3 faceRight,
            Vector3 faceUp,
            float localRightMin,
            float localRightMax,
            float localUpMin,
            float localUpMax,
            Vector3 leftEdgeCenter,
            Vector3 rightEdgeCenter)
        {
            FaceRight = faceRight;
            FaceUp = faceUp;
            LocalRightMin = localRightMin;
            LocalRightMax = localRightMax;
            LocalUpMin = localUpMin;
            LocalUpMax = localUpMax;
            LeftEdgeCenter = leftEdgeCenter;
            RightEdgeCenter = rightEdgeCenter;
            HasLocalFrame =
                localRightMax - localRightMin > 0.0001f &&
                localUpMax - localUpMin > 0.0001f;
        }

        internal void SetArc(float arcMin, float arcMax)
        {
            ArcMin = arcMin;
            ArcMax = arcMax;
        }

        internal bool IsClaimedBy(string owner)
        {
            return !string.IsNullOrEmpty(owner) && string.Equals(ClaimedBy, owner, StringComparison.Ordinal);
        }

        internal bool TryClaim(string owner, out string detail)
        {
            if (string.IsNullOrWhiteSpace(owner))
            {
                detail = $"{Key} cannot be claimed without an owner";
                return false;
            }
            if (IsUnclaimed || IsClaimedBy(owner))
            {
                ClaimedBy = owner;
                detail = $"{Key} claimed by '{owner}'";
                return true;
            }
            detail = $"{Key} is already claimed by '{ClaimedBy}'";
            return false;
        }

        internal void Release(string owner)
        {
            if (IsClaimedBy(owner)) ClaimedBy = null;
        }
    }
}
