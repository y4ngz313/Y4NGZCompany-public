using System;
using System.Collections.Generic;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>What the menu bend does with one graphic of the menu canvas (<see cref="VisorMenuBendPiece"/>).</summary>
    internal enum VisorMenuBendPieceKind : byte
    {
        /// <summary>A uGUI graphic: its mesh effect cuts and bends its mesh.</summary>
        Graphic,

        /// <summary>A TextMeshPro text: its one text hook bends each glyph quad, its sub-meshes included.</summary>
        Text,

        /// <summary>A TextMeshPro sub-mesh: its text uploads its mesh; only the native check reads it.</summary>
        SubMesh,

        /// <summary>The full-screen Overlay: never bent, never checked; recorded so the walk does not adopt it again.</summary>
        Exempt,
    }

    /// <summary>
    /// One graphic of the menu canvas in the bend's piece table, keyed by its instance id. <see cref="VisorMenuBendSettle"/> keeps the
    /// walk fields (<see cref="Seen"/>, <see cref="Active"/>, <see cref="ClipEpoch"/>); the piece's cutter or text hook stamps what it
    /// drew (<see cref="Stamp"/>, <see cref="Flat"/>). Engine-free; the Unity side derives the record that holds the graphic.
    /// </summary>
    internal abstract class VisorMenuBendPiece
    {
        protected VisorMenuBendPiece(int id, VisorMenuBendPieceKind kind)
        {
            Id = id;
            Kind = kind;
        }

        internal int Id { get; }

        internal VisorMenuBendPieceKind Kind { get; }

        /// <summary>The identity walk that last found it in uGUI's list. Written by <see cref="VisorMenuBendSettle"/> only.</summary>
        internal int Seen;

        /// <summary>
        /// Found by this tick's identity walk and its graphic <c>isActiveAndEnabled</c>. Written by <see cref="VisorMenuBendSettle"/> only.
        /// </summary>
        internal bool Active;

        /// <summary>Its mask chain must be found again before its clip is read: it moved, or its parent changed.</summary>
        internal bool ChainStale = true;

        /// <summary>The clip epoch its clip was last confirmed at. Written by <see cref="VisorMenuBendSettle"/> only.</summary>
        internal int ClipEpoch = -1;

        /// <summary>The map version its drawn mesh was bent with; -1 before its first bend.</summary>
        internal int BentMap { get; private set; } = -1;

        /// <summary>Its drawn mesh is bent.</summary>
        internal bool Bent { get; private set; }

        /// <summary>Its cutter or text hook drew it bent with map version <paramref name="mapVersion"/>.</summary>
        internal void Stamp(int mapVersion)
        {
            BentMap = mapVersion;
            Bent = true;
        }

        /// <summary>Its mesh was drawn flat: a pass-through or a flat upload.</summary>
        internal void Flat() => Bent = false;
    }

    /// <summary>
    /// What <see cref="VisorMenuBendSettle"/> reaches in the engine. The walk calls (<see cref="ListGraphics"/>, <see cref="IsAt"/>,
    /// <see cref="IdAt"/>, <see cref="Adopt"/>) read uGUI's list of the menu canvas's enabled graphics by index; the per-piece reads are
    /// the M5 and M6 gates' inputs. None may allocate on a tick where nothing changed.
    /// </summary>
    internal interface IVisorMenuBendSettleHost
    {
        /// <summary>Reads uGUI's list of the menu canvas's active, enabled graphics for this walk and returns its length.</summary>
        int ListGraphics();

        /// <summary>Whether entry <paramref name="index"/> of that list is <paramref name="piece"/>'s graphic: the walk's reference compare.</summary>
        bool IsAt(int index, VisorMenuBendPiece piece);

        /// <summary>The instance id of entry <paramref name="index"/>.</summary>
        int IdAt(int index);

        /// <summary>
        /// Adopts entry <paramref name="index"/>: its native check, its clip chain, then its mesh effect or its one text hook. Returns
        /// its record; throws when its native state cannot be fixed.
        /// </summary>
        VisorMenuBendPiece Adopt(int index);

        /// <summary>Its graphic was destroyed.</summary>
        bool Destroyed(VisorMenuBendPiece piece);

        /// <summary>Its graphic's <c>isActiveAndEnabled</c>, read for a piece the walk found this tick.</summary>
        bool ActiveAndEnabled(VisorMenuBendPiece piece);

        /// <summary>M5: its renderer's <c>hasMoved</c>.</summary>
        bool HasMoved(VisorMenuBendPiece piece);

        /// <summary>Its matrix into canvas px differs from the one it was bent with.</summary>
        bool MatrixMoved(VisorMenuBendPiece piece);

        /// <summary>Its clip now differs from the one it was bent with; finds a stale chain first.</summary>
        bool ClipMoved(VisorMenuBendPiece piece);

        /// <summary>Re-meshes it directly with the drawn map.</summary>
        void Remesh(VisorMenuBendPiece piece);

        /// <summary>Its renderer reads a native rect clip or cull (always false for a piece no mask can clip).</summary>
        bool NativeSet(VisorMenuBendPiece piece);

        /// <summary>Fixes its native clip and cull once.</summary>
        void NativeFix(VisorMenuBendPiece piece);

        /// <summary>The bend is <see cref="VisorMenuBendState.Bent"/>: the movers stop after the piece they are on when it is not.</summary>
        bool Bending { get; }
    }

    /// <summary>
    /// The menu bend's piece table and the per-tick decisions that need no engine: the identity walk (adoption by instance id, so a
    /// replacement at an equal count, a pool rent and a late activation are all adopted, each once), the active flags and the drop of
    /// destroyed pieces, the gated movers and the native check.
    /// <para>
    /// <b>Identity.</b> uGUI's list is walked by index; each entry is first compared with the piece found at that index last walk
    /// (a reference compare), and only on a miss looked up by id, so a steady menu does no dictionary lookup. An id not in the table
    /// is adopted. <b>Active</b> is "found by this walk and <c>isActiveAndEnabled</c>", read per piece: a piece parked off the canvas,
    /// deactivated or disabled is inactive and kept, and an unseen piece whose graphic is destroyed is dropped.
    /// </para>
    /// <para>
    /// <b>Movers</b> (M5 and M6). A piece drawn with an older map version is re-meshed. Otherwise its matrix is compared only when its
    /// renderer moved, its chain is stale or the place moved this tick (<see cref="ForceCompare"/>); a move marks its chain stale. A
    /// piece that did not move, whose chain is current and whose clip was confirmed at this clip epoch is skipped without another read;
    /// any other has its clip compared. The loop stops after a re-mesh once the bend is no longer Bent.
    /// </para>
    /// <para>Engine-free. A tick over a warm table where nothing changed allocates nothing; adoption grows the table.</para>
    /// </summary>
    internal sealed class VisorMenuBendSettle
    {
        private readonly Dictionary<int, VisorMenuBendPiece> _byId = new Dictionary<int, VisorMenuBendPiece>();
        private VisorMenuBendPiece[] _pieces = new VisorMenuBendPiece[64];
        private VisorMenuBendPiece[] _order = new VisorMenuBendPiece[64];
        private int _walk;

        /// <summary>The pieces in the table.</summary>
        internal int Count { get; private set; }

        /// <summary>The piece at <paramref name="index"/>, [0, <see cref="Count"/>).</summary>
        internal VisorMenuBendPiece this[int index] => _pieces[index];

        /// <summary>The drawn map's version: moves when the map or the root's canvas px space changed.</summary>
        internal int MapVersion { get; private set; }

        /// <summary>Moves when any known mask's canvas px rect changed.</summary>
        internal int ClipEpoch { get; private set; }

        /// <summary>This tick compares every piece's matrix: the place step wrote the panel or the scaler.</summary>
        internal bool ForceCompare;

        internal bool TryGet(int id, out VisorMenuBendPiece piece) => _byId.TryGetValue(id, out piece);

        internal void NewMap() => MapVersion++;

        internal void NewClipEpoch() => ClipEpoch++;

        /// <summary>The identity walk; returns the number of pieces adopted.</summary>
        internal int Identity(IVisorMenuBendSettleHost host)
        {
            int count = host.ListGraphics();
            if (_order.Length < count)
                Array.Resize(ref _order, Math.Max(count, _order.Length * 2));
            _walk++;
            int adopted = 0;
            for (int i = 0; i < count; i++)
            {
                VisorMenuBendPiece piece = _order[i];
                if (piece == null || !host.IsAt(i, piece))
                {
                    if (!_byId.TryGetValue(host.IdAt(i), out piece))
                    {
                        piece = host.Adopt(i);
                        Add(piece);
                        adopted++;
                    }

                    _order[i] = piece;
                }

                piece.Seen = _walk;
            }

            return adopted;
        }

        /// <summary>
        /// After <see cref="Identity"/>: each piece's active flag, found by the walk and active and enabled; an unseen piece whose
        /// graphic is destroyed leaves the table.
        /// </summary>
        internal void Activity(IVisorMenuBendSettleHost host)
        {
            for (int i = Count - 1; i >= 0; i--)
            {
                VisorMenuBendPiece piece = _pieces[i];
                bool seen = piece.Seen == _walk;
                piece.Active = seen && host.ActiveAndEnabled(piece);
                if (!seen && host.Destroyed(piece))
                    Drop(i);
            }
        }

        /// <summary>The gated movers; returns the number of pieces re-meshed.</summary>
        internal int Movers(IVisorMenuBendSettleHost host)
        {
            int remeshed = 0;
            for (int i = 0; i < Count; i++)
            {
                VisorMenuBendPiece piece = _pieces[i];
                if (!piece.Active || piece.Kind == VisorMenuBendPieceKind.Exempt || piece.Kind == VisorMenuBendPieceKind.SubMesh)
                    continue;

                bool remesh;
                if (piece.BentMap != MapVersion)
                {
                    remesh = true;
                }
                else
                {
                    bool moved = (piece.ChainStale || ForceCompare || host.HasMoved(piece)) && host.MatrixMoved(piece);
                    if (moved)
                        piece.ChainStale = true;
                    else if (!piece.ChainStale && piece.ClipEpoch == ClipEpoch)
                        continue;
                    remesh = moved || host.ClipMoved(piece);
                }

                piece.ClipEpoch = ClipEpoch;
                if (!remesh)
                    continue;
                host.Remesh(piece);
                remeshed++;
                if (!host.Bending)
                    break;
            }

            return remeshed;
        }

        /// <summary>The native check over the active pieces: each one set is fixed once; false when one still reads set.</summary>
        internal bool Native(IVisorMenuBendSettleHost host)
        {
            bool clean = true;
            for (int i = 0; i < Count; i++)
            {
                VisorMenuBendPiece piece = _pieces[i];
                if (!piece.Active || piece.Kind == VisorMenuBendPieceKind.Exempt || !host.NativeSet(piece))
                    continue;
                host.NativeFix(piece);
                if (host.NativeSet(piece))
                    clean = false;
            }

            return clean;
        }

        /// <summary>Forgets every piece, so the next walk adopts afresh; the map version and clip epoch keep counting.</summary>
        internal void Clear()
        {
            Array.Clear(_pieces, 0, Count);
            Array.Clear(_order, 0, _order.Length);
            _byId.Clear();
            Count = 0;
        }

        private void Add(VisorMenuBendPiece piece)
        {
            if (Count == _pieces.Length)
                Array.Resize(ref _pieces, Count * 2);
            _byId.Add(piece.Id, piece);
            _pieces[Count++] = piece;
        }

        private void Drop(int index)
        {
            _byId.Remove(_pieces[index].Id);
            Count--;
            _pieces[index] = _pieces[Count];
            _pieces[Count] = null;
        }
    }
}
