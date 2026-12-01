using System;
using System.Collections.Generic;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    internal static partial class ImmersivePlayerMenuRows
    {
        // The menu bend's settle core (VisorMenuBendSettle: the identity walk, the active flags, the gated movers, the native check)
        // under the lifecycle core, through a fake wired as the product wires them: the host's Adopt is the identity walk and the
        // active flags, Movers the gated movers, NativeClean the native check. The fake stands for uGUI's list of the menu canvas's
        // active, enabled graphics (by index, in order), each graphic's matrix, mask parent, hasMoved flag and native clip and cull,
        // one uGUI frame (the layout pass with the one-shot element, the graphic rebuild of dirty graphics, the tick, the render) and
        // the bend's mesh effects and text hooks. The render flags every listed graphic not drawn bent with the current map, matrix
        // and clip, or still natively clipped.
        private static void RunBendSettle(Action<bool, string> assert)
        {
            BendSettleRows.SteadyTick(assert);
            BendSettleRows.Replacement(assert);
            BendSettleRows.ReparentAndRent(assert);
            BendSettleRows.LateActivation(assert);
            BendSettleRows.QueuedCallbackAfterOff(assert);
            BendSettleRows.TextUploads(assert);
            BendSettleRows.TextCountsGrow(assert);
        }

        private static class BendSettleRows
        {
            private const int Root = 4201;
            private const int Parents = 4;

            // ------------------------------------------------------------------------------------------------ IPM-G10

            // 700 warm pieces, nothing changed (100 of them with hasMoved raised by our own upload): the tick re-meshes nothing,
            // uploads nothing, fixes nothing and allocates nothing. The window measured is the 100 ticks after the three frames that
            // attach and adopt the 700 pieces; the first window's one-time table growth after an attach is not measured by this row.
            internal static void SteadyTick(Action<bool, string> assert)
            {
                World world = World.Menu(589, 100, 10);
                for (int i = 0; i < 3; i++)
                    world.RunFrame();
                bool warm = world.Life.Bent && world.Settle.Count == 700 && world.Violations == 0 && world.Adoptions == 700;
                for (int i = 0; i < world.Listed.Count; i += 7)
                    world.Listed[i].HasMoved = true;

                world.ResetCounters();
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 100; i++)
                    world.Life.Tick();
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                assert(warm && world.Remeshes == 0 && world.Uploads == 0 && world.NativeFixes == 0 && world.Adoptions == 0 && bytes == 0
                        && world.Life.Bent,
                    "IPM-G10: the settle over 700 warm pieces with nothing changed must re-mesh nothing, upload nothing and allocate nothing: "
                    + $"warm {warm}, {world.Remeshes} re-meshes, {world.Uploads} uploads, {world.NativeFixes} native fixes, "
                    + $"{world.Adoptions} adoptions, {bytes} B over 100 ticks");
            }

            // ------------------------------------------------------------------------------------------------ IPM-G11a

            // A graphic and a text replaced by new objects at the same index, so uGUI's list keeps its count: both new ones are
            // adopted once, the text with one hook, and drawn bent at the first render; the old records leave the table.
            internal static void Replacement(Action<bool, string> assert)
            {
                World world = World.Menu(40, 10, 0);
                world.RunFrame();
                FakeGraphic oldPlate = world.Listed[5], oldLabel = world.Listed[44];
                FakeGraphic plate = world.Replace(5, VisorMenuBendPieceKind.Graphic);
                FakeGraphic label = world.Replace(44, VisorMenuBendPieceKind.Text);
                int count = world.Listed.Count;
                world.ResetCounters();
                world.RunFrame();
                bool dropped = !world.Settle.TryGet(oldPlate.Id, out _) && !world.Settle.TryGet(oldLabel.Id, out _);
                assert(world.Listed.Count == count && world.Adoptions == 2 && plate.Adoptions == 1 && label.Adoptions == 1 && label.Hooks == 1
                        && plate.Effects == 1 && dropped && world.Settle.Count == count && world.Violations == 0,
                    "IPM-G11a: a replacement at an equal count must be adopted by its instance id, once, with one hook, and drawn bent at "
                    + $"its first render, the replaced records dropped: {world.Adoptions} adoptions, plate {plate.Adoptions}, label "
                    + $"{label.Adoptions} with {label.Hooks} hooks, dropped {dropped}, {world.Settle.Count} of {count} pieces, "
                    + $"{world.Violations} bad draws");
            }

            // ------------------------------------------------------------------------------------------------ IPM-G11b

            // A re-parent under another mask at the same matrix is re-clipped and re-meshed, not adopted again; a pooled row parked
            // off the canvas stays in the table untouched and, rented back moved, is re-meshed with its one hook; a first rent is
            // adopted once. A listed piece that is not active and enabled is inactive: skipped while so, re-meshed once it is again.
            internal static void ReparentAndRent(Action<bool, string> assert)
            {
                World world = World.Menu(40, 10, 0);
                world.RunFrame();
                FakeGraphic moved = world.Listed[3];
                int newParent = (moved.Parent + 1) % Parents;
                world.Reparent(moved, newParent);
                world.ResetCounters();
                world.RunFrame();
                assert(world.Adoptions == 0 && moved.Adoptions == 1 && moved.Remeshes == 1 && moved.Record.BentClip == world.ParentClips[newParent]
                        && world.Violations == 0,
                    "IPM-G11b: a re-parent at the same matrix must be found by its chain going stale, re-clipped and re-meshed once, never "
                    + $"adopted again: {world.Adoptions} adoptions, {moved.Remeshes} re-meshes, bent clip {moved.Record.BentClip} against "
                    + $"{world.ParentClips[newParent]}, {world.Violations} bad draws");

                FakeGraphic row = world.Listed[45];
                world.Listed.RemoveAt(45);
                world.ResetCounters();
                world.RunFrame();
                bool kept = world.Settle.TryGet(row.Id, out VisorMenuBendPiece parked) && !parked.Active;
                assert(kept && world.Remeshes == 0 && world.Adoptions == 0 && world.Violations == 0,
                    $"IPM-G11b: a row parked off the canvas must stay in the table, inactive and untouched: kept {kept}, "
                    + $"{world.Remeshes} re-meshes, {world.Adoptions} adoptions");

                row.Matrix += 48f;
                row.HasMoved = true;
                row.Record.ChainStale = true;
                world.Listed.Insert(12, row);
                FakeGraphic fresh = world.Pooled(VisorMenuBendPieceKind.Text);
                world.Listed.Add(fresh);
                world.ResetCounters();
                world.RunFrame();
                assert(row.Adoptions == 1 && row.Hooks == 1 && row.Remeshes == 1 && fresh.Adoptions == 1 && fresh.Hooks == 1 && world.Adoptions == 1
                        && world.Violations == 0,
                    "IPM-G11b: a rented row must be re-meshed with its one hook and a first rent adopted once, both drawn bent at the "
                    + $"render: row {row.Adoptions} adoptions, {row.Hooks} hooks, {row.Remeshes} re-meshes; first rent {fresh.Adoptions} "
                    + $"adoptions, {fresh.Hooks} hooks; {world.Violations} bad draws");

                FakeGraphic off = world.Listed[7];
                off.Enabled = false;
                off.Matrix += 16f;
                off.HasMoved = true;
                world.ResetCounters();
                world.RunFrame();
                bool skipped = !off.Record.Active && off.Remeshes == 0 && world.Remeshes == 0;
                off.Enabled = true;
                off.HasMoved = true;
                world.RunFrame();
                assert(skipped && off.Record.Active && off.Remeshes == 1 && off.Adoptions == 1 && world.Violations == 0,
                    "IPM-G11b: a listed piece that is not active and enabled must be inactive and skipped, then re-meshed once it is "
                    + $"again: skipped {skipped}, active {off.Record.Active}, {off.Remeshes} re-meshes, {off.Adoptions} adoptions, "
                    + $"{world.Violations} bad draws");
            }

            // ------------------------------------------------------------------------------------------------ IPM-G11c

            // A graphic and a text activated while the masks are off, each still carrying the native clip and cull it had when it
            // went inactive under a live mask (uGUI does not notify inactive objects): adopted once in the tick, native state fixed,
            // re-meshed bent, one hook, all before the render.
            internal static void LateActivation(Action<bool, string> assert)
            {
                World world = World.Menu(40, 10, 0);
                world.RunFrame();
                FakeGraphic icon = world.Pooled(VisorMenuBendPieceKind.Graphic);
                FakeGraphic name = world.Pooled(VisorMenuBendPieceKind.Text);
                icon.NativeClip = icon.Cull = name.NativeClip = name.Cull = true;
                icon.Dirty = name.Dirty = true;
                world.Listed.Insert(20, icon);
                world.Listed.Add(name);
                world.ResetCounters();
                world.RunFrame();
                assert(!world.MasksEnabled && icon.Adoptions == 1 && name.Adoptions == 1 && name.Hooks == 1 && icon.Effects == 1 && world.NativeFixes == 2
                        && !icon.NativeClip && !icon.Cull && !name.NativeClip && !name.Cull && icon.Remeshes == 1 && name.Remeshes == 1
                        && world.Uploads == 1 && world.Violations == 0,
                    "IPM-G11c: a late activation under disabled masks must be adopted once, natively unclipped and bent before its first "
                    + $"render: icon {icon.Adoptions} adoptions, {icon.Remeshes} re-meshes; name {name.Adoptions} adoptions, {name.Hooks} "
                    + $"hooks, {name.Remeshes} re-meshes; {world.NativeFixes} native fixes, {world.Uploads} uploads, {world.Violations} bad draws");
            }

            // ------------------------------------------------------------------------------------------------ IPM-G11d

            // Layout callbacks already queued when the bend goes off (a detach, a fault) do nothing: no host call, no adoption, no
            // hook; a tick after the detach returns at once.
            internal static void QueuedCallbackAfterOff(Action<bool, string> assert)
            {
                World detached = World.Menu(40, 10, 0, begin: false);
                detached.Life.Begin();
                bool queued = detached.Queued;
                detached.Life.Detach();
                int calls = detached.HostCalls;
                detached.RunFrame();
                detached.Life.Attach();
                detached.Life.Tick();
                assert(queued && detached.HostCalls == calls && detached.Settle.Count == 0 && detached.TotalHooks() == 0 && !detached.Life.Bent,
                    "IPM-G11d: an attach callback queued before a detach must do nothing once it runs, and a tick after the detach must "
                    + $"return at once: queued {queued}, {detached.HostCalls - calls} host calls, {detached.Settle.Count} pieces, "
                    + $"{detached.TotalHooks()} hooks");

                World faulted = World.Menu(40, 10, 0);
                faulted.RunFrame();
                faulted.Life.Fault("injected G11d");
                calls = faulted.HostCalls;
                faulted.Queued = true; // the element's callback, queued before the fault
                faulted.RunFrame();
                faulted.Life.Attach();
                assert(faulted.Life.State == VisorMenuBendState.Faulted && faulted.HostCalls == calls && faulted.Settle.Count == 0
                        && faulted.TotalHooks() == 0 && faulted.MasksEnabled,
                    "IPM-G11d: an attach callback queued before a fault must do nothing once it runs: "
                    + $"{faulted.Life.State}, {faulted.HostCalls - calls} host calls, {faulted.Settle.Count} pieces, {faulted.TotalHooks()} hooks");
            }

            // ------------------------------------------------------------------------------------------------ IPM-G11e

            // A text's re-bend and restore from TMP's live vertex counts against its flat copy's. TMP's empty generation sets every
            // live count to 0 and keeps the old glyphs in its arrays, which UpdateVertexData uploads whole: with no live glyph a
            // re-bend only stamps and a restore makes no call. A count TMP changed without the hook (fewer glyphs, another mesh count)
            // never takes the flat copy back.
            internal static void TextUploads(Action<bool, string> assert)
            {
                int[] none = { 0, 0 }, two = { 40, 8 }, fewer = { 24, 8 }, one = { 40 };

                bool emptyStamps = VisorMenuBendTextPlan.Rebend(none, 2, two, 2, true) == VisorMenuTextRebend.Stamp
                    && VisorMenuBendTextPlan.Rebend(none, 2, two, 2, false) == VisorMenuTextRebend.Stamp
                    && VisorMenuBendTextPlan.Rebend(none, 0, two, 2, true) == VisorMenuTextRebend.Stamp
                    && VisorMenuBendTextPlan.Rebend(none, 2, none, 2, true) == VisorMenuTextRebend.Stamp;
                assert(emptyStamps,
                    "IPM-G11e: a re-bend of a text with no live glyph (TMP's empty generation, or nothing generated yet) must only stamp, "
                    + "never bend or upload TMP's arrays");

                VisorMenuTextRebend steady = VisorMenuBendTextPlan.Rebend(two, 2, two, 2, true);
                VisorMenuTextRebend first = VisorMenuBendTextPlan.Rebend(two, 2, none, 0, false);
                VisorMenuTextRebend shrunk = VisorMenuBendTextPlan.Rebend(fewer, 2, two, 2, true);
                VisorMenuTextRebend remeshed = VisorMenuBendTextPlan.Rebend(one, 1, two, 2, true);
                assert(steady == VisorMenuTextRebend.CopyBack && first == VisorMenuTextRebend.CopyFlat && shrunk == VisorMenuTextRebend.CopyFlat
                        && remeshed == VisorMenuTextRebend.CopyFlat,
                    "IPM-G11e: a re-bend must take the flat copy back only while it holds TMP's last generation, else copy TMP's arrays: "
                    + $"steady {steady}, first bend {first}, fewer glyphs {shrunk}, another mesh count {remeshed}");

                VisorMenuTextRestore empty = VisorMenuBendTextPlan.Restore(true, false, true, true, true, none, 2, two, 2);
                VisorMenuTextRestore kept = VisorMenuBendTextPlan.Restore(true, false, true, true, true, two, 2, two, 2);
                VisorMenuTextRestore fewerGlyphs = VisorMenuBendTextPlan.Restore(true, false, true, true, true, fewer, 2, two, 2);
                VisorMenuTextRestore otherMeshes = VisorMenuBendTextPlan.Restore(true, false, true, true, true, one, 1, two, 2);
                VisorMenuTextRestore unhooked = VisorMenuBendTextPlan.Restore(true, false, true, false, true, two, 2, two, 2);
                VisorMenuTextRestore torn = VisorMenuBendTextPlan.Restore(true, true, true, true, false, none, 2, two, 2);
                VisorMenuTextRestore inactive = VisorMenuBendTextPlan.Restore(true, false, false, true, true, two, 2, two, 2);
                VisorMenuTextRestore flat = VisorMenuBendTextPlan.Restore(false, false, true, true, true, two, 2, two, 2);
                assert(empty == VisorMenuTextRestore.Nothing && kept == VisorMenuTextRestore.Upload && fewerGlyphs == VisorMenuTextRestore.Regenerate
                        && otherMeshes == VisorMenuTextRestore.Regenerate && unhooked == VisorMenuTextRestore.Regenerate
                        && torn == VisorMenuTextRestore.Regenerate && inactive == VisorMenuTextRestore.MarkDirty && flat == VisorMenuTextRestore.Nothing,
                    "IPM-G11e: a restore must upload nothing for a text with no live glyph, take the flat copy back only while it holds "
                    + $"TMP's last generation, and regenerate otherwise: empty {empty}, unchanged {kept}, fewer glyphs {fewerGlyphs}, "
                    + $"another mesh count {otherMeshes}, unhooked {unhooked}, a hook fault mid-bend {torn}, inactive {inactive}, "
                    + $"never bent {flat}");

                long before = GC.GetAllocatedBytesForCurrentThread();
                int expected = 0;
                for (int i = 0; i < 1000; i++)
                {
                    if (VisorMenuBendTextPlan.Rebend(none, 2, two, 2, true) == VisorMenuTextRebend.Stamp)
                        expected++;
                    if (VisorMenuBendTextPlan.Restore(true, false, true, true, true, fewer, 2, two, 2) == VisorMenuTextRestore.Regenerate)
                        expected++;
                }

                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                assert(expected == 2000 && bytes == 0, $"IPM-G11e: the text plan must allocate nothing ({bytes} B over 2000 calls).");
            }

            // ------------------------------------------------------------------------------------------------ IPM-G11f

            // A text whose mesh count grows between two plans (a second material: a fallback font or a sprite). Each plan reads TMP's
            // counts into the piece's buffer, growing it, before it passes that buffer, so it never plans from the old, shorter one:
            // with the old one an empty text that grows indexes past its end, and TMP's empty generation reads the old glyph count.
            internal static void TextCountsGrow(Action<bool, string> assert)
            {
                var tmp = new TmpCounts { Live = new[] { 0 } };
                var grows = new VisorMenuBendTextCounts();
                var emptied = new VisorMenuBendTextCounts();
                var restored = new VisorMenuBendTextCounts();
                string thrown = "nothing";
                VisorMenuTextRebend first = VisorMenuTextRebend.CopyBack, grown = VisorMenuTextRebend.Stamp, empty = VisorMenuTextRebend.CopyBack;
                VisorMenuTextRestore emptyRestore = VisorMenuTextRestore.Upload;
                int flatMeshes = 0, flatSecond = 0;
                try
                {
                    // Empty at adoption, then a generation with a second mesh, then its flat copy.
                    first = grows.Rebend(ref tmp, false);
                    tmp.Live = new[] { 40, 8 };
                    grown = grows.Rebend(ref tmp, false);
                    grows.TookFlat(ref tmp);
                    flatMeshes = grows.FlatMeshes;
                    flatSecond = grows.Flat(1);

                    // A flat copy of one mesh, then TMP's empty generation with two: a re-bend and a restore.
                    tmp.Live = new[] { 40 };
                    emptied.TookFlat(ref tmp);
                    restored.TookFlat(ref tmp);
                    tmp.Live = new[] { 0, 0 };
                    empty = emptied.Rebend(ref tmp, true);
                    emptyRestore = restored.Restore(ref tmp, true, false, true, true, true);
                }
                catch (Exception ex)
                {
                    thrown = ex.GetType().Name + ": " + ex.Message;
                }

                assert(thrown == "nothing" && first == VisorMenuTextRebend.Stamp && grown == VisorMenuTextRebend.CopyFlat && flatMeshes == 2
                        && flatSecond == 8 && empty == VisorMenuTextRebend.Stamp && emptyRestore == VisorMenuTextRestore.Nothing,
                    "IPM-G11f: a text plan must read TMP's counts into the grown buffer before it passes that buffer: an empty text that "
                    + $"generates a second mesh re-bends from a new flat copy (first {first}, grown {grown}, the flat copy {flatMeshes} "
                    + $"meshes, {flatSecond} vertices in the second), and TMP's empty generation with a second mesh only stamps and "
                    + $"restores nothing (re-bend {empty}, restore {emptyRestore}); thrown: {thrown}");

                long before = GC.GetAllocatedBytesForCurrentThread();
                int expected = 0;
                for (int i = 0; i < 1000; i++)
                {
                    if (emptied.Rebend(ref tmp, true) == VisorMenuTextRebend.Stamp)
                        expected++;
                    if (restored.Restore(ref tmp, true, false, true, true, true) == VisorMenuTextRestore.Nothing)
                        expected++;
                }

                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                assert(expected == 2000 && bytes == 0, $"IPM-G11f: the counts' plans must allocate nothing once grown ({bytes} B over 2000 calls).");
            }

            // TMP's counts of one generation, as the text piece's struct over TMP_TextInfo gives them.
            private struct TmpCounts : IVisorMenuTextMeshes
            {
                internal int[] Live;

                public int MeshCount => Live.Length;

                public int VertexCount(int mesh) => Live[mesh];
            }

            // ------------------------------------------------------------------------------------------------ the fake

            private sealed class FakeGraphic
            {
                internal readonly int Id;
                internal readonly VisorMenuBendPieceKind Kind;
                internal int Parent; // the masked object above it: its clip is that parent's clip
                internal float Matrix; // stands for its matrix into canvas px
                internal bool HasMoved; // its renderer's hasMoved this frame
                internal bool Dirty; // in uGUI's graphic rebuild queue
                internal bool Destroyed;
                internal bool Enabled = true; // isActiveAndEnabled
                internal bool NativeClip, Cull;
                internal int Adoptions, Hooks, Effects, Remeshes;
                internal Piece Record; // the record its effect or hook is bound to

                internal FakeGraphic(int id, VisorMenuBendPieceKind kind, int parent, float matrix)
                {
                    Id = id;
                    Kind = kind;
                    Parent = parent;
                    Matrix = matrix;
                }
            }

            private sealed class Piece : VisorMenuBendPiece
            {
                internal readonly FakeGraphic Graphic;
                internal float BentMatrix = float.NaN;
                internal float BentClip = float.NaN;

                internal Piece(FakeGraphic graphic)
                    : base(graphic.Id, graphic.Kind) => Graphic = graphic;
            }

            private sealed class World : IVisorMenuBendHost, IVisorMenuBendSettleHost
            {
                private static readonly Func<float, bool> Gate = VisorMenuBendGate.Allows;

                internal readonly List<FakeGraphic> Listed = new List<FakeGraphic>();
                internal readonly float[] ParentClips = new float[Parents];
                internal readonly VisorMenuBendSettle Settle = new VisorMenuBendSettle();
                internal readonly VisorMenuBendLife Life;
                private readonly float[] _epochClips = new float[Parents];
                private int _nextId = 9000;
                private bool _drawn;
                internal int FrameCount = 500;
                internal bool Queued; // the one-shot element is in uGUI's layout queue
                internal bool Inert = true;
                internal bool MasksEnabled = true;
                internal int HostCalls, Adoptions, Remeshes, Uploads, NativeFixes, Violations;

                private World()
                {
                    Life = new VisorMenuBendLife(this, new VisorMenuBendLatch(), Root, Gate);
                    for (int p = 0; p < Parents; p++)
                        ParentClips[p] = 100f * (p + 1);
                }

                // The Overlay, then graphics, texts and TMP sub-meshes over four mask parents, all listed and dirty.
                internal static World Menu(int graphics, int texts, int subMeshes, bool begin = true)
                {
                    var world = new World();
                    world.Listed.Add(world.Make(VisorMenuBendPieceKind.Exempt));
                    for (int i = 0; i < graphics; i++)
                        world.Listed.Add(world.Make(VisorMenuBendPieceKind.Graphic));
                    for (int i = 0; i < texts; i++)
                        world.Listed.Add(world.Make(VisorMenuBendPieceKind.Text));
                    for (int i = 0; i < subMeshes; i++)
                        world.Listed.Add(world.Make(VisorMenuBendPieceKind.SubMesh));
                    if (begin)
                        world.Life.Begin();
                    return world;
                }

                internal FakeGraphic Pooled(VisorMenuBendPieceKind kind) => Make(kind);

                internal FakeGraphic Replace(int index, VisorMenuBendPieceKind kind)
                {
                    Listed[index].Destroyed = true;
                    FakeGraphic graphic = Make(kind);
                    graphic.Matrix = Listed[index].Matrix;
                    Listed[index] = graphic;
                    return graphic;
                }

                // A re-parent at the same matrix: the effect's OnTransformParentChanged (or TMP's regeneration) marks the chain stale.
                internal void Reparent(FakeGraphic graphic, int parent)
                {
                    graphic.Parent = parent;
                    if (graphic.Record != null)
                        graphic.Record.ChainStale = true;
                }

                internal void ResetCounters() => HostCalls = Adoptions = Remeshes = Uploads = NativeFixes = Violations = 0;

                internal int TotalHooks()
                {
                    int hooks = 0;
                    for (int i = 0; i < Listed.Count; i++)
                        hooks += Listed[i].Hooks;
                    return hooks;
                }

                private FakeGraphic Make(VisorMenuBendPieceKind kind)
                {
                    int id = _nextId++;
                    return new FakeGraphic(id, kind, id % Parents, id * 0.5f) { Dirty = true };
                }

                // One frame: the layout pass (the element's PostLayout), the graphic rebuild of dirty graphics through their effects
                // and hooks, the tick, the render.
                internal void RunFrame()
                {
                    FrameCount++;
                    if (Queued)
                    {
                        Queued = false;
                        if (!Inert)
                        {
                            Inert = true;
                            Life.Attach();
                        }
                    }

                    for (int i = 0; i < Listed.Count; i++)
                    {
                        FakeGraphic graphic = Listed[i];
                        if (!graphic.Dirty)
                            continue;
                        graphic.Dirty = false;
                        if (graphic.Record == null || graphic.Kind == VisorMenuBendPieceKind.Exempt || graphic.Kind == VisorMenuBendPieceKind.SubMesh)
                            continue;
                        if (Life.Bent)
                            Draw(graphic.Record);
                        else
                            graphic.Record.Flat();
                    }

                    Life.Tick();
                    Render();
                }

                private void Render()
                {
                    for (int i = 0; i < Listed.Count; i++)
                    {
                        FakeGraphic graphic = Listed[i];
                        graphic.HasMoved = false;
                        if (!Life.Bent || graphic.Kind == VisorMenuBendPieceKind.Exempt || !graphic.Enabled)
                            continue;
                        Piece record = graphic.Record;
                        bool clean = !graphic.NativeClip && !graphic.Cull;
                        bool bent = graphic.Kind == VisorMenuBendPieceKind.SubMesh
                            || (record != null && record.Bent && record.BentMap == Settle.MapVersion && record.BentMatrix == graphic.Matrix
                                && record.BentClip == ParentClips[graphic.Parent]);
                        if (record == null || !clean || !bent)
                            Violations++;
                    }
                }

                private void Draw(Piece record)
                {
                    record.BentMatrix = record.Graphic.Matrix;
                    record.BentClip = ParentClips[record.Graphic.Parent];
                    record.ChainStale = false;
                    record.Stamp(Settle.MapVersion);
                }

                // ---------------------------------------------------------------- the lifecycle host

                public int Frame => FrameCount;

                public bool RegistryRebuilding => false;

                public float MenuScale
                {
                    get
                    {
                        HostCalls++;
                        return 1f;
                    }
                }

                public void Log(string line)
                {
                }

                public void RequestAttach()
                {
                    HostCalls++;
                    Inert = false;
                    Queued = true;
                }

                public VisorMenuBendMapKind ReadMap()
                {
                    HostCalls++;
                    if (!_drawn)
                    {
                        _drawn = true;
                        Settle.NewMap();
                    }

                    return VisorMenuBendMapKind.Good;
                }

                public void EnsurePatches() => HostCalls++;

                public void SwapRaycasters() => HostCalls++;

                public void MasksOff()
                {
                    HostCalls++;
                    MasksEnabled = false;
                }

                public bool NativeClean()
                {
                    HostCalls++;
                    if (Settle.Count > 0)
                        return Settle.Native(this);
                    for (int i = 0; i < Listed.Count; i++)
                    {
                        FakeGraphic graphic = Listed[i];
                        if (graphic.Kind != VisorMenuBendPieceKind.Exempt && (graphic.NativeClip || graphic.Cull))
                            Fix(graphic);
                    }

                    return true;
                }

                public void Adopt()
                {
                    HostCalls++;
                    Settle.Identity(this);
                    Settle.Activity(this);
                }

                public void Movers()
                {
                    HostCalls++;
                    bool changed = false;
                    for (int p = 0; p < Parents; p++)
                    {
                        if (_epochClips[p] == ParentClips[p])
                            continue;
                        _epochClips[p] = ParentClips[p];
                        changed = true;
                    }

                    if (changed)
                        Settle.NewClipEpoch();
                    Settle.ForceCompare = false;
                    Settle.Movers(this);
                }

                public void EndInteractions() => HostCalls++;

                public void MasksOn()
                {
                    HostCalls++;
                    MasksEnabled = true;
                }

                public void GraphicsFlat() => HostCalls++;

                public void TextsFlat() => HostCalls++;

                public void RaycastersBack() => HostCalls++;

                public void HooksOff()
                {
                    HostCalls++;
                    Inert = true;
                    for (int i = 0; i < Settle.Count; i++)
                    {
                        var record = (Piece)Settle[i];
                        if (record.Kind == VisorMenuBendPieceKind.Text)
                            record.Graphic.Hooks--;
                        record.Graphic.Record = null;
                    }

                    Settle.Clear();
                }

                public void ScheduleDeferredRestore() => HostCalls++;

                // ---------------------------------------------------------------- the settle host

                public int ListGraphics() => Listed.Count;

                public bool IsAt(int index, VisorMenuBendPiece piece) => ReferenceEquals(Listed[index], ((Piece)piece).Graphic);

                public int IdAt(int index) => Listed[index].Id;

                public VisorMenuBendPiece Adopt(int index)
                {
                    FakeGraphic graphic = Listed[index];
                    Adoptions++;
                    graphic.Adoptions++;
                    var record = new Piece(graphic);
                    if (graphic.Kind != VisorMenuBendPieceKind.Exempt)
                    {
                        if (graphic.NativeClip || graphic.Cull)
                            Fix(graphic);
                        record.ChainStale = false;
                        if (graphic.Kind == VisorMenuBendPieceKind.Text)
                            graphic.Hooks++;
                        else if (graphic.Kind == VisorMenuBendPieceKind.Graphic && graphic.Effects == 0)
                            graphic.Effects++;
                    }

                    graphic.Record = record;
                    return record;
                }

                public bool Destroyed(VisorMenuBendPiece piece) => ((Piece)piece).Graphic.Destroyed;

                public bool ActiveAndEnabled(VisorMenuBendPiece piece) => ((Piece)piece).Graphic.Enabled;

                public bool HasMoved(VisorMenuBendPiece piece) => ((Piece)piece).Graphic.HasMoved;

                public bool MatrixMoved(VisorMenuBendPiece piece) => ((Piece)piece).Graphic.Matrix != ((Piece)piece).BentMatrix;

                public bool ClipMoved(VisorMenuBendPiece piece)
                {
                    var record = (Piece)piece;
                    record.ChainStale = false;
                    return ParentClips[record.Graphic.Parent] != record.BentClip;
                }

                public void Remesh(VisorMenuBendPiece piece)
                {
                    var record = (Piece)piece;
                    Remeshes++;
                    record.Graphic.Remeshes++;
                    if (record.Kind == VisorMenuBendPieceKind.Text)
                        Uploads++;
                    Draw(record);
                }

                public bool NativeSet(VisorMenuBendPiece piece) => ((Piece)piece).Graphic.NativeClip || ((Piece)piece).Graphic.Cull;

                public void NativeFix(VisorMenuBendPiece piece) => Fix(((Piece)piece).Graphic);

                public bool Bending => Life.Bent;

                private void Fix(FakeGraphic graphic)
                {
                    graphic.NativeClip = false;
                    graphic.Cull = false;
                    NativeFixes++;
                }
            }
        }
    }
}
