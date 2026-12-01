using System;
using TMPro;
using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The menu bend's one text hook on one TextMeshPro text of the menu canvas, subscribed at adoption after the theme's ink hook.
    /// <para>
    /// <b>Hook</b> (<c>OnPreRenderText</c>, scope T): while the bend is <see cref="VisorMenuBendState.Bent"/>, a full flat copy of every
    /// mesh's <c>vertices</c> and <c>uvs0</c> (sub-meshes included) into pooled arrays, then each glyph quad clipped, bent and shifted
    /// in place through <see cref="VisorMenuBendGlyph"/>; <c>uvs2</c> is never written. A fault copies the flat copy back, or marks the
    /// text for <c>ForceMeshUpdate</c> when the copy was not complete. Otherwise the hook only records that TMP draws it flat.
    /// <b>Re-bend</b> (the movers, inside scope D): from the flat copy, or from TMP's arrays when it generated since the last bend,
    /// then <c>UpdateVertexData(Vertices | Uv0)</c>; with no live glyph only a stamp. <b>Restore</b>: the flat copy back and uploaded
    /// while it holds TMP's last generation, nothing with no live glyph, else <c>ForceMeshUpdate</c> (<see cref="VisorMenuBendTextPlan"/>).
    /// </para>
    /// <para>The flat copies take the lengths of TMP's own mesh arrays and are first sized at adoption, so a hook or re-bend allocates
    /// only after TMP itself grew its arrays.</para>
    /// </summary>
    internal sealed class VisorMenuBendText
    {
        private const TMP_VertexDataUpdateFlags Upload = TMP_VertexDataUpdateFlags.Vertices | TMP_VertexDataUpdateFlags.Uv0;

        private readonly VisorMenuBend _bend;
        private readonly VisorMenuBendRecord _record;
        private readonly TMP_Text _text;
        private readonly Action<TMP_TextInfo> _onPreRender;
        private readonly VisorMenuBendTextCounts _counts = new VisorMenuBendTextCounts();
        private Vector3[][] _vertices = new Vector3[1][];
        private Vector2[][] _uvs = new Vector2[1][];
        private bool _complete; // the flat copy holds TMP's last generation
        private bool _needsRegen;
        private bool _hooked;

        internal VisorMenuBendText(VisorMenuBend bend, VisorMenuBendRecord record, TMP_Text text)
        {
            _bend = bend;
            _record = record;
            _text = text;
            _onPreRender = OnPreRender;
            TMP_TextInfo info = text.textInfo;
            if (info != null && info.meshInfo != null)
                Reserve(info, Math.Min(info.materialCount, info.meshInfo.Length));
            text.OnPreRenderText += _onPreRender;
            _hooked = true;
        }

        internal void Unhook()
        {
            if (!_hooked)
                return;
            _hooked = false;
            if ((object)_text != null)
                _text.OnPreRenderText -= _onPreRender;
        }

        private void OnPreRender(TMP_TextInfo info)
        {
            using (VisorMenuBendMarkers.TextHook.Auto())
            {
                if (!_bend.Bent || _text.canvas != _bend.Canvas)
                {
                    _record.Flat();
                    _complete = false;
                    return;
                }

                VisorMenuBendScopes scopes = _bend.Scopes;
                scopes.EnterText();
                try
                {
                    CopyFlat(info);
                    // TMP regenerates after a re-parent, so the hook finds its chain again.
                    _record.ChainStale = true;
                    BendInPlace(info);
                }
                catch (Exception ex)
                {
                    if (_complete)
                        CopyBack(info);
                    else
                        _needsRegen = true;
                    _bend.Fault("text hook: " + ex.Message);
                }
                finally
                {
                    scopes.ExitText();
                }
            }
        }

        /// <summary>The movers' direct re-bend with the drawn map, then the upload of vertices and uv0; with no live glyph only a stamp.</summary>
        internal void Rebend()
        {
            var meshes = new TmpMeshes(_text.textInfo);
            VisorMenuTextRebend plan = _counts.Rebend(ref meshes, _complete);
            if (plan == VisorMenuTextRebend.Stamp)
            {
                // Nothing generated yet, or TMP's empty generation, whose arrays still hold the old glyphs: no bend, no upload.
                _record.Stamp(_bend.ToPx(_record.Transform), _bend.ClipOf(_record), _bend.MapVersion);
                return;
            }

            TMP_TextInfo info = _text.textInfo;
            if (plan == VisorMenuTextRebend.CopyFlat)
                CopyFlat(info); // not bent since TMP's last generation: its arrays are flat
            else
                CopyBack(info);
            BendInPlace(info);
            _text.UpdateVertexData(Upload);
        }

        /// <summary>Restore step 4 for this text: drawn as TMP draws it flat.</summary>
        internal void Restore()
        {
            if (_text == null)
                return;
            var meshes = new TmpMeshes(_text.textInfo);
            switch (_counts.Restore(ref meshes, _record.Bent, _needsRegen, _text.isActiveAndEnabled, _hooked, _complete))
            {
                case VisorMenuTextRestore.MarkDirty:
                    _text.havePropertiesChanged = true;
                    break;
                case VisorMenuTextRestore.Upload:
                    CopyBack(_text.textInfo);
                    _text.UpdateVertexData(Upload);
                    break;
                case VisorMenuTextRestore.Regenerate:
                    _text.ForceMeshUpdate();
                    break;
            }

            _record.Flat();
            _complete = false;
            _needsRegen = false;
        }

        private void CopyFlat(TMP_TextInfo info)
        {
            _complete = false;
            int meshes = info.materialCount;
            Reserve(info, meshes);
            for (int i = 0; i < meshes; i++)
            {
                TMP_MeshInfo mesh = info.meshInfo[i];
                int count = mesh.vertexCount;
                Array.Copy(mesh.vertices, _vertices[i], count);
                Array.Copy(mesh.uvs0, _uvs[i], count);
            }

            var counts = new TmpMeshes(info);
            _counts.TookFlat(ref counts);
            _complete = true;
        }

        private void CopyBack(TMP_TextInfo info)
        {
            int meshes = Math.Min(_counts.FlatMeshes, info.materialCount);
            for (int i = 0; i < meshes; i++)
            {
                TMP_MeshInfo mesh = info.meshInfo[i];
                int count = Math.Min(_counts.Flat(i), mesh.vertexCount);
                Array.Copy(_vertices[i], mesh.vertices, count);
                Array.Copy(_uvs[i], mesh.uvs0, count);
            }
        }

        // Every glyph quad (TMP's corner order: bottom left, top left, top right, bottom right) into canvas px, clipped, bent and
        // shifted, then back into the text's local space with each corner's own depth.
        private void BendInPlace(TMP_TextInfo info)
        {
            Matrix4x4 toPx = _bend.ToPx(_record.Transform);
            Matrix4x4 toLocal = toPx.inverse;
            VisorMenuClip clip = _bend.ClipOf(_record);
            VisorMenuBendMap map = _bend.Drawn;
            int meshes = Math.Min(_counts.FlatMeshes, info.materialCount);
            for (int i = 0; i < meshes; i++)
            {
                TMP_MeshInfo mesh = info.meshInfo[i];
                Vector3[] v = mesh.vertices;
                Vector2[] uv = mesh.uvs0;
                int count = _counts.Flat(i);
                for (int q = 0; q + 3 < count; q += 4)
                {
                    Vector3 bl = toPx.MultiplyPoint3x4(v[q]);
                    Vector3 tl = toPx.MultiplyPoint3x4(v[q + 1]);
                    Vector3 tr = toPx.MultiplyPoint3x4(v[q + 2]);
                    Vector3 br = toPx.MultiplyPoint3x4(v[q + 3]);
                    var glyph = new VisorMenuGlyph
                    {
                        BottomLeft = bl,
                        TopLeft = tl,
                        TopRight = tr,
                        BottomRight = br,
                        UvBottomLeft = uv[q],
                        UvTopLeft = uv[q + 1],
                        UvTopRight = uv[q + 2],
                        UvBottomRight = uv[q + 3],
                    };
                    VisorMenuBendGlyph.Apply(ref glyph, clip, map, out _, out _);
                    v[q] = toLocal.MultiplyPoint3x4(new Vector3(glyph.BottomLeft.x, glyph.BottomLeft.y, bl.z));
                    v[q + 1] = toLocal.MultiplyPoint3x4(new Vector3(glyph.TopLeft.x, glyph.TopLeft.y, tl.z));
                    v[q + 2] = toLocal.MultiplyPoint3x4(new Vector3(glyph.TopRight.x, glyph.TopRight.y, tr.z));
                    v[q + 3] = toLocal.MultiplyPoint3x4(new Vector3(glyph.BottomRight.x, glyph.BottomRight.y, br.z));
                    uv[q] = glyph.UvBottomLeft;
                    uv[q + 1] = glyph.UvTopLeft;
                    uv[q + 2] = glyph.UvTopRight;
                    uv[q + 3] = glyph.UvBottomRight;
                }
            }

            _record.Stamp(toPx, clip, _bend.MapVersion);
            _bend.Drew();
        }

        // TMP's counts of the text's current generation, read by the plan.
        private readonly struct TmpMeshes : IVisorMenuTextMeshes
        {
            private readonly TMP_TextInfo _info;

            internal TmpMeshes(TMP_TextInfo info) => _info = info;

            public int MeshCount => _info == null || _info.meshInfo == null ? 0 : _info.materialCount;

            public int VertexCount(int mesh) => _info.meshInfo[mesh].vertexCount;
        }

        // Each flat copy as long as TMP's mesh array: it grows only when TMP grew its own.
        private void Reserve(TMP_TextInfo info, int meshes)
        {
            if (_vertices.Length < meshes)
            {
                Array.Resize(ref _vertices, meshes);
                Array.Resize(ref _uvs, meshes);
            }

            _counts.Reserve(meshes);

            for (int i = 0; i < meshes; i++)
            {
                Vector3[] vertices = info.meshInfo[i].vertices;
                int length = vertices != null ? vertices.Length : 0;
                if (_vertices[i] != null && _vertices[i].Length >= length)
                    continue;
                _vertices[i] = new Vector3[length];
                _uvs[i] = new Vector2[length];
            }
        }
    }
}
