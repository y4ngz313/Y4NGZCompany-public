using System;
using System.Collections.Generic;
using UnityEngine;

namespace Y4NGZCompany.Core.Compat
{
    /// <summary>
    /// Temporary GI monitor binding which never changes a material reference.
    /// GI uses shared-material identity to adopt third-party screens across
    /// power toggles and group rebuilds; a property block is renderer-local and
    /// therefore leaves AssignedMaterial/OverwrittenMaterial untouched.
    /// </summary>
    internal sealed class GeneralImprovementsMonitorPropertyBlock
    {
        private static readonly int OwnerProperty =
            Shader.PropertyToID("_Y4NGZTransientMonitorOwner");

        private static readonly string[] TextureProperties =
        {
            "_MainTex",
            "_BaseColorMap",
            "_BaseMap",
            "_UnlitColorMap",
            "_EmissiveColorMap",
            "_EmissionMap"
        };

        private static int _nextOwnerToken = 1024;

        private readonly MeshRenderer _renderer;
        private readonly int _materialIndex;
        private readonly float _ownerToken;
        private readonly MaterialPropertyBlock _saved = new MaterialPropertyBlock();
        private readonly MaterialPropertyBlock _working = new MaterialPropertyBlock();
        private readonly MaterialPropertyBlock _probe = new MaterialPropertyBlock();
        private readonly bool _savedWasEmpty;
        private readonly float _displacedOwnerToken;
        private bool _released;

        internal GeneralImprovementsMonitorPropertyBlock(
            MeshRenderer renderer,
            int materialIndex,
            int ownerToken)
        {
            _renderer = renderer;
            _materialIndex = Math.Max(0, materialIndex);
            _ownerToken = ownerToken;
            if (_renderer != null)
            {
                try { _renderer.GetPropertyBlock(_saved, _materialIndex); }
                catch { _renderer.GetPropertyBlock(_saved); }
            }

            // #680. What we just captured is only "the screen's own state" when
            // no other transient lease was painting it. If one was — the monitor
            // takeover's whole-wall lease, the fuel readout on Screen9, the
            // terminal-upgrades monitor row — the block carries THEIR owner token
            // and THEIR texture, and putting it back on release would resurrect a
            // presentation that has since ended. That is the "screen stuck on
            // content nobody owns" failure: two upper-row monitors kept showing
            // the takeover's RenderTexture after both the takeover and the
            // announcement had released, because a second lease had snapshotted
            // the first lease's paint and faithfully replayed it.
            //
            // A foreign token means the true underlying state is GI's own
            // material, reached by clearing the block rather than by restoring
            // one. The token is remembered so the log/diagnostics can say a
            // handover happened, and so this stays a decision rather than an
            // accident of isEmpty.
            _displacedOwnerToken = _saved.GetFloat(OwnerProperty);
            bool displacedForeignOwner =
                !Mathf.Approximately(_displacedOwnerToken, 0f) &&
                !Mathf.Approximately(_displacedOwnerToken, _ownerToken);

            _savedWasEmpty = _saved.isEmpty || displacedForeignOwner;
            if (displacedForeignOwner)
                _saved.Clear();
        }

        /// <summary>
        /// True when this binding took the renderer from another transient lease
        /// rather than from General Improvements, so releasing it hands the
        /// surface back to GI instead of to that lease's paint (#680).
        /// </summary>
        internal bool DisplacedAnotherLease =>
            !Mathf.Approximately(_displacedOwnerToken, 0f) &&
            !Mathf.Approximately(_displacedOwnerToken, _ownerToken);

        internal MeshRenderer Renderer => _renderer;
        internal int MaterialIndex => _materialIndex;
        internal bool IsAlive => !_released && _renderer != null;

        internal static int NextOwnerToken()
        {
            _nextOwnerToken++;
            if (_nextOwnerToken >= 16000000) _nextOwnerToken = 1024;
            return _nextOwnerToken;
        }

        internal void Apply(Texture texture, Vector2 scale, Vector2 offset)
        {
            if (_released || _renderer == null || texture == null)
                return;

            Material material = ResolveMaterial();
            if (material == null)
                return;

            _working.Clear();
            try { _renderer.GetPropertyBlock(_working, _materialIndex); }
            catch { _renderer.GetPropertyBlock(_working); }

            _working.SetFloat(OwnerProperty, _ownerToken);
            for (int i = 0; i < TextureProperties.Length; i++)
            {
                string property = TextureProperties[i];
                if (!material.HasProperty(property)) continue;
                _working.SetTexture(Shader.PropertyToID(property), texture);
                _working.SetVector(
                    Shader.PropertyToID(property + "_ST"),
                    new Vector4(scale.x, scale.y, offset.x, offset.y));
            }

            SetColorIfPresent(material, "_BaseColor", Color.white);
            SetColorIfPresent(material, "_Color", Color.white);
            // A monitor material's visible colour is a tint multiplied with the
            // map we just swapped. Left at GI's own value it repaints our content
            // in the screen's stock hue; forced to white the content reads as
            // itself. Same argument as _BaseColor above, for the unlit shader
            // variant GI's screens use.
            SetColorIfPresent(material, "_UnlitColor", Color.white);
            // #659: a property block cannot enable shader keywords, so on a
            // material whose emissive-map keyword is off the map set above is
            // never sampled while a forced white _EmissiveColor floods the
            // whole face — the "harsh white monitors" failure. Push emissive
            // white only where the shader will actually multiply it with our
            // texture.
            if (material.IsKeywordEnabled("_EMISSIVE_COLOR_MAP"))
            {
                SetColorIfPresent(material, "_EmissiveColor", Color.white * 1.5f);
                SetColorIfPresent(material, "_EmissiveColorLDR", Color.white);
            }
            else
            {
                // #668: "leave the material's own emission alone" was the wrong
                // half of the #659 lesson. With the keyword off the emissive map
                // is not sampled, so GI's stock _EmissiveColor — a flat green on
                // its screens — is the ONLY thing the face emits, and it floods
                // out the base-colour map that is carrying our picture. That is
                // the "monitors are a flat green rectangle while the log says the
                // lease bound 15 surfaces and the CRT-static fallback is running"
                // report, and it is why the static was invisible.
                //
                // Zeroing the emission cannot reproduce #659 (that was a forced
                // WHITE flood) and cannot dim real content, because in this
                // branch the emission is not showing content in the first place.
                // It hands the face to the base/unlit map, which is where our
                // texture actually is.
                SetColorIfPresent(material, "_EmissiveColor", Color.black);
                SetColorIfPresent(material, "_EmissiveColorLDR", Color.black);
            }

            try { _renderer.SetPropertyBlock(_working, _materialIndex); }
            catch { _renderer.SetPropertyBlock(_working); }
        }

        internal bool StillOwnsRenderer()
        {
            if (_released || _renderer == null) return false;
            _probe.Clear();
            try { _renderer.GetPropertyBlock(_probe, _materialIndex); }
            catch { _renderer.GetPropertyBlock(_probe); }
            return Mathf.Approximately(_probe.GetFloat(OwnerProperty), _ownerToken);
        }

        internal void Release()
        {
            if (_released) return;
            _released = true;
            if (_renderer == null || !StillOwnsAfterReleaseFlag()) return;

            try
            {
                _renderer.SetPropertyBlock(_savedWasEmpty ? null : _saved, _materialIndex);
            }
            catch
            {
                _renderer.SetPropertyBlock(_savedWasEmpty ? null : _saved);
            }
        }

        private bool StillOwnsAfterReleaseFlag()
        {
            if (_renderer == null) return false;
            _probe.Clear();
            try { _renderer.GetPropertyBlock(_probe, _materialIndex); }
            catch { _renderer.GetPropertyBlock(_probe); }
            return Mathf.Approximately(_probe.GetFloat(OwnerProperty), _ownerToken);
        }

        private Material ResolveMaterial()
        {
            try
            {
                Material[] materials = _renderer.sharedMaterials;
                return materials != null && _materialIndex < materials.Length
                    ? materials[_materialIndex]
                    : null;
            }
            catch
            {
                return null;
            }
        }

        private void SetColorIfPresent(Material material, string property, Color color)
        {
            if (material.HasProperty(property))
                _working.SetColor(Shader.PropertyToID(property), color);
        }
    }

    /// <summary>
    /// Re-resolving property-block lease for the whole GI wall or the large
    /// announcement screens. A MonitorGroup rebuild swaps renderer identities;
    /// Maintain notices and binds the new group without retaining stale Unity
    /// objects.
    /// </summary>
    internal sealed class GeneralImprovementsMonitorLease
    {
        internal enum SurfaceSet
        {
            WholeWall,
            AnnouncementPrimary,
            AnnouncementMirrored
        }

        private const float RefreshSeconds = 0.10f;

        private readonly SurfaceSet _surfaceSet;
        private readonly int _ownerToken =
            GeneralImprovementsMonitorPropertyBlock.NextOwnerToken();
        private readonly List<GeneralImprovementsMonitorPropertyBlock> _bindings =
            new List<GeneralImprovementsMonitorPropertyBlock>();
        private Texture _texture;
        // #662. Optional per-binding override, index-aligned with _bindings —
        // which is index-aligned with EnumerateAllSurfaces() and therefore
        // deterministic across peers. Null (or a null/short entry) means the
        // binding paints the shared primary, so a caller that never passes a
        // map behaves exactly as before this existed.
        private IReadOnlyList<Texture> _perSurfaceTextures;
        private float _nextRefreshAt;
        private bool _active;

        internal GeneralImprovementsMonitorLease(SurfaceSet surfaceSet)
        {
            _surfaceSet = surfaceSet;
        }

        internal bool IsActive => _active;
        internal int BoundCount => _bindings.Count;

        internal bool Acquire(Texture texture, out string detail) =>
            Acquire(texture, null, out detail);

        /// <summary>
        /// #662. Binds the wall and paints binding <c>i</c> with
        /// <paramref name="perSurfaceTextures"/>[i] where that entry exists and
        /// is non-null, and with <paramref name="texture"/> everywhere else.
        /// Binding order is <see cref="GeneralImprovementsMonitors.EnumerateAllSurfaces"/>'s
        /// order (map screen first, then API screens by ascending probe index),
        /// so the same index means the same face on every peer. A GI
        /// <c>MonitorGroup</c> rebuild re-resolves the bindings and can therefore
        /// reshuffle which face carries which entry; that is a visual reshuffle
        /// only, never an unpainted or stale surface.
        /// </summary>
        internal bool Acquire(
            Texture texture,
            IReadOnlyList<Texture> perSurfaceTextures,
            out string detail)
        {
            detail = "GI monitor lease has no texture";
            if (texture == null) return false;
            _texture = texture;
            _perSurfaceTextures = perSurfaceTextures;
            _active = true;
            _nextRefreshAt = 0f;
            Maintain(force: true);
            // #680: say when a bind took surfaces off another live lease. Those
            // surfaces go back to General Improvements on release rather than to
            // the displaced lease's paint, and that is exactly the case where a
            // screen used to be left stuck on a presentation that had ended.
            int displaced = DisplacedBindingCount();
            detail = _bindings.Count > 0
                ? $"GI property-block lease bound {_bindings.Count} visible surface(s)"
                    + (displaced > 0 ? $", {displaced} taken from another live lease" : string.Empty)
                : "GI monitor surfaces are currently rebuilding or unavailable";
            return _bindings.Count > 0;
        }

        /// <summary>
        /// Repaints the whole wall from one texture. #662: this deliberately
        /// clears any per-surface map, because its callers are the whole-wall
        /// moments — the CRT flash, the static fallback — that must cover every
        /// face rather than leave a subset still carrying per-monitor content.
        /// </summary>
        internal void UpdateTexture(Texture texture)
        {
            if (!_active || texture == null) return;
            _texture = texture;
            _perSurfaceTextures = null;
            ApplyAll();
        }

        /// <summary>#662. Repaints with a new primary and a new per-surface map.</summary>
        internal void UpdateTextures(Texture texture, IReadOnlyList<Texture> perSurfaceTextures)
        {
            if (!_active || texture == null) return;
            _texture = texture;
            _perSurfaceTextures = perSurfaceTextures;
            ApplyAll();
        }

        internal void Maintain(bool force = false)
        {
            if (!_active || _texture == null) return;
            float now = Time.unscaledTime;
            if (!force && now < _nextRefreshAt) return;
            _nextRefreshAt = now + RefreshSeconds;

            List<(MeshRenderer renderer, int materialIndex)> targets = ResolveTargets();
            if (!Matches(targets))
                Rebind(targets);
            ApplyAll();
        }

        internal void Release()
        {
            for (int i = 0; i < _bindings.Count; i++)
                _bindings[i].Release();
            _bindings.Clear();
            _texture = null;
            _perSurfaceTextures = null;
            _active = false;
            _nextRefreshAt = 0f;
        }

        private int DisplacedBindingCount()
        {
            int count = 0;
            for (int i = 0; i < _bindings.Count; i++)
                if (_bindings[i].DisplacedAnotherLease) count++;
            return count;
        }

        private List<(MeshRenderer renderer, int materialIndex)> ResolveTargets()
        {
            switch (_surfaceSet)
            {
                case SurfaceSet.WholeWall:
                    return GeneralImprovementsMonitors.EnumerateAllSurfaces();
                case SurfaceSet.AnnouncementMirrored:
                    return GeneralImprovementsMonitors.EnumerateAnnouncementSurfaces(mirror: true);
                default:
                    return GeneralImprovementsMonitors.EnumerateAnnouncementSurfaces(mirror: false);
            }
        }

        private bool Matches(List<(MeshRenderer renderer, int materialIndex)> targets)
        {
            if (targets.Count != _bindings.Count) return false;
            for (int i = 0; i < targets.Count; i++)
            {
                if (_bindings[i].Renderer != targets[i].renderer ||
                    _bindings[i].MaterialIndex != targets[i].materialIndex)
                    return false;
            }
            return true;
        }

        private void Rebind(List<(MeshRenderer renderer, int materialIndex)> targets)
        {
            for (int i = 0; i < _bindings.Count; i++)
                _bindings[i].Release();
            _bindings.Clear();

            for (int i = 0; i < targets.Count; i++)
            {
                var target = targets[i];
                if (target.renderer == null) continue;
                _bindings.Add(new GeneralImprovementsMonitorPropertyBlock(
                    target.renderer,
                    target.materialIndex,
                    _ownerToken));
            }
        }

        private void ApplyAll()
        {
            IReadOnlyList<Texture> map = _perSurfaceTextures;
            for (int i = 0; i < _bindings.Count; i++)
            {
                Texture texture = map != null && i < map.Count && map[i] != null
                    ? map[i]
                    : _texture;
                _bindings[i].Apply(texture, Vector2.one, Vector2.zero);
            }
        }
    }
}
