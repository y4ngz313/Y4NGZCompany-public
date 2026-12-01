using System;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>The menu bend's direct re-bend of one text (<see cref="VisorMenuBendTextPlan.Rebend"/>).</summary>
    internal enum VisorMenuTextRebend : byte
    {
        /// <summary>No live glyph: nothing is bent or uploaded; the record is only stamped.</summary>
        Stamp,

        /// <summary>A flat copy taken from TMP's arrays, then bent and uploaded.</summary>
        CopyFlat,

        /// <summary>The flat copy put back into TMP's arrays, then bent and uploaded.</summary>
        CopyBack,
    }

    /// <summary>Restore step 4 for one text (<see cref="VisorMenuBendTextPlan.Restore"/>).</summary>
    internal enum VisorMenuTextRestore : byte
    {
        /// <summary>Nothing of the bend is drawn: no call.</summary>
        Nothing,

        /// <summary>The text is inactive: <c>havePropertiesChanged</c>, so it generates flat when it is drawn again.</summary>
        MarkDirty,

        /// <summary>The flat copy put back into TMP's arrays and uploaded.</summary>
        Upload,

        /// <summary><c>ForceMeshUpdate</c>: TMP's own flat generation.</summary>
        Regenerate,
    }

    /// <summary>
    /// What the bend's text piece does with TMP's mesh arrays, from the live vertex counts (<c>meshInfo[i].vertexCount</c> for each of
    /// <c>materialCount</c> meshes) and the counts of its flat copy.
    /// <para>
    /// TMP's empty generation (<c>TMP_TextInfo.Clear</c>, which sets every live count to 0, then <c>ClearMesh</c>) keeps the old glyphs
    /// in its arrays, takes the renderer's mesh away and fires no <c>OnPreRenderText</c>, and <c>UpdateVertexData</c> uploads the
    /// whole arrays whatever the counts. So with no live glyph nothing is uploaded: a re-bend only stamps the record, and a restore
    /// makes no call, the drawn mesh being TMP's own (none, or its zeroed arrays). A restore puts the flat copy back only while that
    /// copy holds TMP's last generation (hooked, complete, counts unchanged); otherwise TMP generates again.
    /// </para>
    /// <para>Engine-free; allocates nothing.</para>
    /// </summary>
    internal static class VisorMenuBendTextPlan
    {
        /// <summary>Whether any of the <paramref name="meshes"/> live counts is above 0.</summary>
        internal static bool Live(int[] live, int meshes)
        {
            for (int i = 0; i < meshes; i++)
            {
                if (live[i] > 0)
                    return true;
            }

            return false;
        }

        /// <summary>Whether TMP's mesh count or any live count differs from the flat copy's.</summary>
        internal static bool Changed(int[] live, int liveMeshes, int[] flat, int flatMeshes)
        {
            if (liveMeshes != flatMeshes)
                return true;
            for (int i = 0; i < liveMeshes; i++)
            {
                if (live[i] != flat[i])
                    return true;
            }

            return false;
        }

        /// <summary>
        /// The movers' re-bend: <see cref="VisorMenuTextRebend.Stamp"/> with no live glyph, the flat copy put back when it holds TMP's
        /// last generation (<paramref name="complete"/> and the counts unchanged), else a new flat copy from TMP's arrays.
        /// </summary>
        internal static VisorMenuTextRebend Rebend(int[] live, int liveMeshes, int[] flat, int flatMeshes, bool complete)
        {
            if (!Live(live, liveMeshes))
                return VisorMenuTextRebend.Stamp;
            return complete && !Changed(live, liveMeshes, flat, flatMeshes) ? VisorMenuTextRebend.CopyBack : VisorMenuTextRebend.CopyFlat;
        }

        /// <summary>
        /// Restore step 4: nothing when the text is not drawn bent and its hook did not fault; an inactive text marked to generate
        /// again; a fault mid-bend regenerated; no live glyph, nothing; the flat copy uploaded while it holds TMP's last generation,
        /// else regenerated.
        /// </summary>
        internal static VisorMenuTextRestore Restore(bool bent, bool needsRegen, bool active, bool hooked, bool complete, int[] live,
            int liveMeshes, int[] flat, int flatMeshes)
        {
            if (!bent && !needsRegen)
                return VisorMenuTextRestore.Nothing;
            if (!active)
                return VisorMenuTextRestore.MarkDirty;
            if (needsRegen)
                return VisorMenuTextRestore.Regenerate;
            if (!Live(live, liveMeshes))
                return VisorMenuTextRestore.Nothing;
            return hooked && complete && !Changed(live, liveMeshes, flat, flatMeshes)
                ? VisorMenuTextRestore.Upload
                : VisorMenuTextRestore.Regenerate;
        }
    }

    /// <summary>
    /// TMP's mesh counts as the bend's text piece reads them: <c>materialCount</c> meshes, each with its live
    /// <c>meshInfo[i].vertexCount</c>. The piece implements it as a struct over the text's <c>TMP_TextInfo</c>, so
    /// <see cref="VisorMenuBendTextCounts"/> reaches it without boxing.
    /// </summary>
    internal interface IVisorMenuTextMeshes
    {
        /// <summary>The mesh count; 0 before TMP's first generation.</summary>
        int MeshCount { get; }

        /// <summary>The live vertex count of mesh <paramref name="mesh"/>.</summary>
        int VertexCount(int mesh);
    }

    /// <summary>
    /// One text piece's counts for <see cref="VisorMenuBendTextPlan"/>: TMP's live counts, read into a buffer that grows with TMP's
    /// mesh count, and those of the piece's flat copy. Each plan reads TMP's counts before it passes the buffer, as the read may
    /// replace it. Engine-free; allocates only when TMP's mesh count grew past every earlier one.
    /// </summary>
    internal sealed class VisorMenuBendTextCounts
    {
        private int[] _live = new int[1];
        private int[] _flat = new int[1];

        /// <summary>The flat copy's mesh count.</summary>
        internal int FlatMeshes { get; private set; }

        /// <summary>The flat copy's vertex count of mesh <paramref name="mesh"/>.</summary>
        internal int Flat(int mesh) => _flat[mesh];

        /// <summary>Both buffers at least <paramref name="meshes"/> long.</summary>
        internal void Reserve(int meshes)
        {
            if (_live.Length >= meshes)
                return;
            Array.Resize(ref _live, meshes);
            Array.Resize(ref _flat, meshes);
        }

        /// <summary>The piece copied TMP's arrays: TMP's counts now become the flat copy's.</summary>
        internal void TookFlat<TMeshes>(ref TMeshes meshes) where TMeshes : struct, IVisorMenuTextMeshes
        {
            int count = Read(ref meshes);
            Array.Copy(_live, _flat, count);
            FlatMeshes = count;
        }

        /// <summary>The movers' re-bend (<see cref="VisorMenuBendTextPlan.Rebend"/>) from TMP's counts now.</summary>
        internal VisorMenuTextRebend Rebend<TMeshes>(ref TMeshes meshes, bool complete) where TMeshes : struct, IVisorMenuTextMeshes
        {
            // Arguments run in the order written: the read comes before the buffer it may replace.
            return VisorMenuBendTextPlan.Rebend(liveMeshes: Read(ref meshes), live: _live, flat: _flat, flatMeshes: FlatMeshes,
                complete: complete);
        }

        /// <summary>Restore step 4 (<see cref="VisorMenuBendTextPlan.Restore"/>) from TMP's counts now.</summary>
        internal VisorMenuTextRestore Restore<TMeshes>(ref TMeshes meshes, bool bent, bool needsRegen, bool active, bool hooked,
            bool complete) where TMeshes : struct, IVisorMenuTextMeshes
        {
            return VisorMenuBendTextPlan.Restore(bent, needsRegen, active, hooked, complete, liveMeshes: Read(ref meshes), live: _live,
                flat: _flat, flatMeshes: FlatMeshes);
        }

        private int Read<TMeshes>(ref TMeshes meshes) where TMeshes : struct, IVisorMenuTextMeshes
        {
            int count = meshes.MeshCount;
            Reserve(count);
            for (int i = 0; i < count; i++)
                _live[i] = meshes.VertexCount(i);
            return count;
        }
    }
}
