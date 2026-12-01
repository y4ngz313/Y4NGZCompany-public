using System;
using System.Collections.Generic;
using Y4NGZUI.Themes.Immersive;
using Vector2 = UnityEngine.Vector2;

namespace GlobalUiToggleRegression
{
    internal static partial class ImmersivePlayerMenuRows
    {
        // The menu bend's lifecycle core (VisorMenuBendLife with its latch, scopes, gate and drag-press state) driven through a fake
        // host that models one uGUI frame: the layout pass (scope R, where the attach runs), the graphic rebuild (R, the cutters),
        // TMP's rebuild (scope T, the text hooks), the attachment's tick and the render, with the menu's masks, native clip and cull,
        // raycasters, scroll views and scrollbars. The fake records every host call in order and flags any render or flat upload
        // that would show an unclipped flat piece, any bent piece under a stale native clip, and any restore step inside a scope.
        private static void RunBendState(Action<bool, string> assert)
        {
            BendStateRows.AttachAndRestoreOrder(assert);
            BendStateRows.LifecycleRestores(assert);
            BendStateRows.InterruptedInteractions(assert);
            BendStateRows.FaultPoints(assert);
            BendStateRows.FaultsInsideScopes(assert);
            BendStateRows.StateMachineAndLatch(assert);
        }

        private static class BendStateRows
        {
            private const int RootA = 4101;
            private const int RootB = 4102;
            private const int RootC = 4103;
            private const float FlatShift = 6.5f; // how far the fake's unbend moves a drag point up

            private static readonly string[] RestoreSteps =
                { "EndInteractions", "MasksOn", "GraphicsFlat", "TextsFlat", "RaycastersBack", "HooksOff" };

            private static readonly string[] PatchedCalls = { "ScrollRect.OnBeginDrag", "ScrollRect.OnDrag", "Scrollbar.OnDrag" };

            // ------------------------------------------------------------------------------------------------ IPM-G7

            // Attach: masks off, then the native check, then adoption; restore: native clip back (masks on, PerformClipping) before
            // any flat upload. At no render is a flat piece unclipped or a bent piece under a stale native clip.
            internal static void AttachAndRestoreOrder(Action<bool, string> assert)
            {
                var fake = new Fake(new VisorMenuBendLatch(), RootA);
                fake.Begin();
                fake.RunFrame();
                bool attachOrder = InOrder(fake.Calls, fake.Calls.IndexOf("#layout"),
                    "ReadMap", "EnsurePatches", "SwapRaycasters", "MasksOff", "NativeClean", "Adopt");
                assert(attachOrder && fake.AllBent && fake.NativeFixes > 0 && fake.Violations.Count == 0,
                    "IPM-G7: the attach must run map, patches, raycasters, masks off, the native check (it resets the graphic on the mask's own "
                    + $"object, which the mask does not notify: {fake.NativeFixes} fixed) and adoption in that order, and the first frame must draw "
                    + $"every piece bent with no native clip or cull: {fake.Describe()}");

                // A pooled row and its label rented from under an active mask arrive with a stale clip and cull.
                Piece row = fake.AddPiece("PooledRow", false);
                row.NativeClip = true;
                row.Cull = true;
                row.Dirty = true;
                Piece label = fake.AddPiece("PooledRowLabel", true);
                label.NativeClip = true;
                label.Dirty = true;
                int mark = fake.Calls.Count;
                fake.RunFrame();
                bool tickOrder = InOrder(fake.Calls, fake.Calls.IndexOf("#tick", mark), "Adopt", "Movers", "NativeClean");
                assert(tickOrder && row.Adopted && row.Bent && !row.NativeClip && !row.Cull && label.Hooks == 1 && label.Bent && !label.NativeClip
                        && fake.Violations.Count == 0,
                    "IPM-G7: a piece adopted in the tick must have its native clip and cull reset and be re-meshed bent before the render "
                    + $"(adopt, movers, native check in order: {tickOrder}): {fake.Describe()}");

                int bent = fake.CountBent();
                mark = fake.Calls.Count;
                fake.Life.Detach();
                fake.Render();
                assert(InOrder(fake.Calls, mark, RestoreSteps) && fake.FlatUploads == bent && fake.WholeFlat && fake.Violations.Count == 0,
                    "IPM-G7: the restore must end interactions, put the masks on with PerformClipping, then upload every bent piece flat "
                    + $"({fake.FlatUploads} of {bent}), then swap the raycasters back and unhook: {fake.Describe()}");

                var faulted = BentMenu();
                mark = faulted.Calls.Count;
                faulted.Life.Fault("injected G7");
                faulted.Render();
                assert(InOrder(faulted.Calls, mark, RestoreSteps) && faulted.WholeFlat && faulted.Violations.Count == 0,
                    $"IPM-G7: a fault's restore must keep the same order: {faulted.Describe()}");

                // The attachment's restore inside the registry rebuild: 1, 5 and 6 at once, 2 to 4 after the canvas update.
                var inside = BentMenu();
                inside.DuringRebuild = () => inside.RestoreAll();
                int insideMark = inside.Calls.Count;
                inside.RunFrame();
                bool split = InOrder(inside.Calls, insideMark, "#rebuild", "EndInteractions", "RaycastersBack", "HooksOff", "ScheduleDeferredRestore",
                    "#rebuild end", "#tick", "MasksOn", "GraphicsFlat", "TextsFlat", "#render");
                bool scoped = inside.ScopedSteps.Count == 3 && !inside.ScopedSteps.Contains("MasksOn") && !inside.ScopedSteps.Contains("GraphicsFlat")
                    && !inside.ScopedSteps.Contains("TextsFlat");
                assert(split && scoped && inside.Logs.Count == 1 && inside.Logs[0] == VisorMenuBendLife.ScopeRestoreLine && inside.NothingLeft
                        && inside.Violations.Count == 0,
                    "IPM-G7: a restore asked for inside the registry rebuild must log once, end interactions, swap the raycasters back and unhook "
                    + "at once, and leave masks on and the flat uploads to the one-shot handler after the canvas update, before the render "
                    + $"(steps in the scope: {string.Join(", ", inside.ScopedSteps)}): {inside.Describe()}");
            }

            // ------------------------------------------------------------------------------------------- IPM-G8a-h

            internal static void LifecycleRestores(Action<bool, string> assert)
            {
                // G8a: Esc or P mid-drag; Upgrades fades the menu out, then the close coroutine unbinds, at a safe point.
                var close = BentMenu();
                close.Views[0].Dragging = true;
                close.Views[0].Velocity = 140f;
                close.RestoreAll();
                close.Render();
                AssertNothingLeft(assert, close, "IPM-G8a", "closing the menu mid-drag", 1);

                // G8b: MenuController.OnDisable in LateUpdate; the frame goes on without the bend.
                var detach = BentMenu();
                detach.Pieces[1].Dirty = true;
                detach.RestoreAll();
                detach.FrameCount++;
                detach.Layout();
                detach.Rebuild();
                detach.TmpPass();
                detach.Render();
                AssertNothingLeft(assert, detach, "IPM-G8b", "a detach before the frame's canvas update", 1);

                // G8c: the HUD Theme setting, every ordered pair of Vanilla, Hairline and Immersive, on the open menu.
                string[] themes = { "Vanilla", "Hairline", "Immersive" };
                foreach (string from in themes)
                {
                    foreach (string to in themes)
                    {
                        if (from == to)
                            continue;
                        var fake = new Fake(new VisorMenuBendLatch(), RootA);
                        if (from == "Immersive")
                        {
                            fake.Begin();
                            fake.RunFrame();
                        }

                        if (from == "Immersive")
                            fake.RestoreAll();
                        if (to == "Immersive")
                            fake.NewLife();
                        fake.RunFrame();
                        string what = $"a HUD Theme switch {from} to {to}";
                        if (to == "Immersive")
                            assert(fake.AllBent && fake.Logs.Count == 0 && fake.Latch.Root == 0 && fake.PatchInstalls == 1 && fake.Violations.Count == 0
                                    && fake.Pieces.TrueForAll(p => !p.Text || p.Hooks == 1) && fake.Pieces.TrueForAll(p => p.Text || p.EffectsAdded == 1),
                                $"IPM-G8c: {what} must bend the open menu through the normal attach, one hook per text and one effect per graphic: "
                                + fake.Describe());
                        else if (from == "Immersive")
                            AssertNothingLeft(assert, fake, "IPM-G8c", what, 1);
                        else
                            assert(fake.HostCallsSince(0) == 0 && fake.WholeFlat,
                                $"IPM-G8c: {what} must never reach the bend: {fake.Describe()}");
                    }
                }

                // G8d: the palette rebuild unbinds and builds a new root inside one ThemeChanged callback.
                var rebuildLatch = new VisorMenuBendLatch();
                var oldRoot = BentMenu(rebuildLatch, RootA);
                oldRoot.RestoreAll();
                var newRoot = new Fake(rebuildLatch, RootB) { FrameCount = oldRoot.FrameCount };
                newRoot.Begin();
                newRoot.RunFrame();
                oldRoot.Render();
                AssertNothingLeft(assert, oldRoot, "IPM-G8d", "a menu rebuild (the palette's unbind)", 1);
                assert(newRoot.AllBent && newRoot.Logs.Count == 0 && rebuildLatch.Root == 0 && newRoot.Violations.Count == 0,
                    $"IPM-G8d: the rebuilt root must bend through its own attach: {newRoot.Describe()}");

                // G8e: death while holding a handle and a track repeat: the frame stops drawing and Upgrades starts the close.
                var death = BentMenu();
                death.Views[1].Dragging = true;
                death.Bars[0].Repeating = true;
                death.Bars[1].HandleHeld = true;
                death.RestoreAll();
                death.Render();
                AssertNothingLeft(assert, death, "IPM-G8e", "death with the menu open", 1);
                assert(death.Bars[1].HandleHeld,
                    "IPM-G8e: the held handle drag must go on as a stock drag in the flat menu (it is not ended).");

                // G8f: round end: the HUD canvas loses its camera under the open menu, then the attachment is disposed.
                var roundEnd = BentMenu();
                roundEnd.Map = VisorMenuBendMapKind.Unavailable;
                roundEnd.RunFrame();
                bool flatFirst = roundEnd.WholeFlat && roundEnd.Life.State == VisorMenuBendState.Off;
                roundEnd.RestoreAll();
                roundEnd.Render();
                assert(flatFirst, $"IPM-G8f: the HUD gone at round end must put the open menu flat at once: {roundEnd.Describe()}");
                AssertNothingLeft(assert, roundEnd, "IPM-G8f", "a round end (the HUD gone, then the menu closed)", 1);

                // G8g: the frame flips off: ImmersiveFrame's own willRenderCanvases handler restores before ours in the same pass,
                // and .NET still calls our handler once.
                var flip = BentMenu();
                flip.FrameCount++;
                flip.Layout();
                flip.Rebuild();
                flip.TmpPass();
                flip.RestoreAll();
                int mark = flip.Calls.Count;
                flip.Life.Tick();
                bool quiet = flip.HostCallsSince(mark) == 0;
                flip.Render();
                assert(quiet, $"IPM-G8g: the tick still in the pass after a frame flip must return at once: {flip.Describe()}");
                AssertNothingLeft(assert, flip, "IPM-G8g", "a frame flip", 1);

                // G8h: the Menu Scale gate (Q4) turning false and true again, on a gate that closes above 1.25; the product's gate is
                // open at every Menu Scale.
                bool productOpen = true;
                foreach (float scale in new[] { 0.5f, 0.75f, 1f, 1.25f, 1.5f, 2f })
                    productOpen &= VisorMenuBendGate.Allows(scale);
                var product = new Fake(new VisorMenuBendLatch(), RootA, true) { Scale = 1.5f };
                product.Begin();
                product.RunFrame();
                assert(productOpen && product.AllBent, $"IPM-G8h: the product's gate must allow every Menu Scale today: {product.Describe()}");

                var gate = new Fake(new VisorMenuBendLatch(), RootA) { GateLimit = 1.25f };
                gate.Begin();
                gate.RunFrame();
                bool bentAtOne = gate.AllBent;
                gate.Scale = 1.5f;
                gate.RunFrame();
                bool off = gate.Life.State == VisorMenuBendState.Off && gate.WholeFlat && gate.EndCalls == 1 && gate.Logs.Count == 0
                    && gate.Latch.Root == 0 && !gate.ElementLive && gate.Pieces.TrueForAll(p => p.Hooks == 0);
                gate.RunFrame();
                gate.RunFrame();
                bool stillOff = gate.Life.State == VisorMenuBendState.Off && gate.EndCalls == 1;
                gate.Scale = 1f;
                gate.RunFrame();
                gate.RunFrame();
                assert(bentAtOne && off && stillOff && gate.AllBent && gate.Violations.Count == 0,
                    "IPM-G8h: the gate turning false must restore the open menu to Off (no log, no latch) and keep it flat until the gate is "
                    + $"open again, then bend it through the normal attach (bent at 1: {bentAtOne}, off at 1.5: {off}, still off: {stillOff}): "
                    + gate.Describe());
                gate.RestoreAll();
                gate.Render();
                AssertNothingLeft(assert, gate, "IPM-G8h", "the Menu Scale gate turning false, then the close", 2);
            }

            // Every piece flat, the masks and the stock raycaster back, no hook, effect, raycaster or layout element of the bend, the
            // interactions ended, no log and no latch; a tick still in a handler snapshot and a queued layout callback do nothing,
            // and a drag passes through.
            private static void AssertNothingLeft(Action<bool, string> assert, Fake fake, string id, string what, int restores)
            {
                int mark = fake.Calls.Count;
                fake.Life.Tick();
                fake.Life.Attach();
                bool silent = fake.HostCallsSince(mark) == 0;
                var e = new PointerEvent { Position = new Vector2(420f, 310f) };
                Patched(fake.Life, e, null, out VisorMenuBendPress press, out Vector2 seen);
                bool passes = !press.Swapped && e.Writes == 0 && Same(seen, new Vector2(420f, 310f));
                assert(fake.NothingLeft && fake.EndCalls == restores && fake.Logs.Count == 0 && fake.Latch.Root == 0
                        && fake.Life.State == VisorMenuBendState.Off && silent && passes && fake.Violations.Count == 0,
                    $"{id}: {what} must end with every piece flat and nothing of the bend left ({restores} restore(s), later calls silent: {silent}, "
                    + $"drags pass through: {passes}): {fake.Describe()}");
            }

            // -------------------------------------------------------------------------------------------------- IPM-G8i

            internal static void InterruptedInteractions(Action<bool, string> assert)
            {
                foreach (string cause in new[] { "a close", "a fault", "the map unavailable" })
                {
                    var fake = BentMenu();
                    fake.Views[0].Dragging = true;
                    fake.Views[1].Velocity = -320f;
                    fake.Bars[0].Repeating = true;
                    fake.Bars[1].HandleHeld = true;

                    // While bent, a drag reads the unbent point and gets its raw point back.
                    var held = new PointerEvent { Position = new Vector2(612f, 1210f) };
                    Patched(fake.Life, held, null, out VisorMenuBendPress bentPress, out Vector2 bentSeen);
                    bool swapped = bentPress.Swapped && Same(bentSeen, new Vector2(612f, 1210f - FlatShift)) && Same(held.Position, new Vector2(612f, 1210f));

                    if (cause == "a close")
                        fake.RestoreAll();
                    else if (cause == "a fault")
                        fake.Life.Fault("injected under a held press");
                    else
                    {
                        fake.Map = VisorMenuBendMapKind.Unavailable;
                        fake.RunFrame();
                    }

                    bool ended = fake.EndCalls == 1 && fake.Views.TrueForAll(v => !v.Dragging && v.Velocity == 0f && v.Ends == 1)
                        && fake.Bars.TrueForAll(b => !b.Repeating && b.Ups == 1) && fake.Bars[1].HandleHeld;
                    foreach (string call in PatchedCalls)
                    {
                        var raw = new Vector2(980f, 160f);
                        var e = new PointerEvent { Position = raw };
                        var thrown = new InvalidOperationException("the original threw");
                        Exception returned = Patched(fake.Life, e, thrown, out VisorMenuBendPress press, out Vector2 seen);
                        bool untouched = !press.Swapped && e.Writes == 0 && Same(seen, raw) && Same(e.Position, raw) && ReferenceEquals(returned, thrown);
                        assert(swapped && ended && untouched,
                            $"IPM-G8i: a restore by {cause} during a content drag, a glide, a click-repeat and a handle drag must end the drag, zero "
                            + "the velocity and stop the repeat on every scroll view and scrollbar once (the handle drag goes on), and afterwards "
                            + $"{call} must run the original untouched (swapped while bent: {swapped}, ended: {ended}, untouched: {untouched}): "
                            + fake.Describe());
                    }
                }
            }

            // ----------------------------------------------------------------------------------------------- IPM-G9a-l

            internal static void FaultPoints(Action<bool, string> assert)
            {
                var f1 = new Fake(new VisorMenuBendLatch(), RootA) { Inject = Inject.F1Adopt };
                f1.Begin();
                f1.RunFrame();
                AssertFaulted(assert, f1, "IPM-G9a", "F1, a throw in the attach after the masks are off", "adopt: injected F1");

                var f2 = BentMenu();
                MarkDirty(f2, false, 3);
                f2.Inject = Inject.F2Cutter;
                f2.InjectAt = 1;
                f2.RunFrame();
                AssertFaulted(assert, f2, "IPM-G9b", "F2, a throw in the cutter during the registry rebuild", "cutter: injected F2");

                var f3 = BentMenu();
                MarkDirty(f3, true, 3);
                f3.Inject = Inject.F3Hook;
                f3.InjectAt = 2;
                int hookBends = f3.HookBends;
                f3.RunFrame();
                assert(f3.HookBends - hookBends == 2,
                    $"IPM-G9c: two texts must upload bent before the third text's hook throws ({f3.HookBends - hookBends}).");
                AssertFaulted(assert, f3, "IPM-G9c", "F3, a throw in the text hook after some texts uploaded bent", "text hook: injected F3");

                var f4 = BentMenu();
                MarkMoved(f4, 4);
                f4.Inject = Inject.F4Movers;
                f4.InjectAt = 2;
                int moverUploads = f4.MoverUploads;
                f4.RunFrame();
                assert(f4.MoverUploads - moverUploads == 2,
                    $"IPM-G9d: two pieces must re-mesh in the tick before the third one's cutter throws ({f4.MoverUploads - moverUploads}).");
                AssertFaulted(assert, f4, "IPM-G9d", "F4, a throw in the tick's direct re-mesh after some uploads", "cutter: injected F4");
                var f4Text = BentMenu();
                MarkMoved(f4Text, 4);
                f4Text.Inject = Inject.F4MoversThrow;
                f4Text.InjectAt = 1;
                f4Text.RunFrame();
                AssertFaulted(assert, f4Text, "IPM-G9d", "F4, a text re-bend throwing out of the tick's re-mesh loop", "re-mesh: injected F4");

                var f5 = BentMenu();
                var pointer = new PointerEvent { Position = new Vector2(300f, 900f) };
                int raycastMark = f5.Calls.Count;
                f5.Raycast(pointer, true);
                // RaycastAll walks the raycaster list it read first: a stock raycaster turned on inside this raycast would answer the
                // menu again in the same pass, after the catch's stock raycast.
                int answers = f5.StockAnswers + (f5.StockOn ? 1 : 0);
                bool waited = f5.EndCalls == 0 && f5.ScopedSteps.Count == 0 && f5.Calls.IndexOf("RaycastersBack", raycastMark) < 0
                    && f5.Calls.IndexOf("GraphicsFlat", raycastMark) < 0 && f5.OursOn && !f5.StockOn && answers == 1
                    && Same(pointer.Position, new Vector2(300f, 900f));
                // A later pass in the same frame, before the tick: not Bent, the stock raycast again. The pointer is on a row scrolled
                // out above the viewport, which the viewport's mask refuses only while it is on.
                f5.Raycast(pointer, false);
                bool refused = f5.StockAnswers == 2 && f5.ScrolledOutHits == 0 && f5.MasksEnabled
                    && f5.Calls.IndexOf("MasksOn", raycastMark) >= 0;
                int frameMark = f5.Calls.Count;
                f5.RunFrame();
                bool atTick = f5.EndCalls == 1 && f5.WholeFlat && f5.Violations.Count == 0
                    && InOrder(f5.Calls, frameMark, "#tick", "EndInteractions", "RaycastersBack", "#tick end", "#render");
                assert(waited && refused && atTick,
                    "IPM-G9e: a raycast fault is inside scope C: the masks back on before its stock answer and no other restore step or "
                    + "raycaster swap during the raycast, its pass answered once by the stock raycast, the row scrolled out under the "
                    + "pointer refusing that answer and the next pass's, and the whole restore once at the tick's end before the render "
                    + $"(waited: {waited}, answers {answers}, scrolled-out hits {f5.ScrolledOutHits} of {f5.StockAnswers} stock answers, "
                    + $"at the tick: {atTick}): {f5.Describe()}");
                AssertFaulted(assert, f5, "IPM-G9e", "F5, a throw in Raycast after the position swap", "raycast: injected F5");

                var f6 = new Fake(new VisorMenuBendLatch(), RootA) { Inject = Inject.F6Patches };
                f6.Begin();
                f6.RunFrame();
                assert(f6.Unpatched && !f6.Calls.Contains("SwapRaycasters") && !f6.Calls.Contains("MasksOff"),
                    $"IPM-G9f: a patch that fails to install must unpatch the bend's own Harmony id and stop the attach there: {f6.Describe()}");
                AssertFaulted(assert, f6, "IPM-G9f", "F6, one patch failing to install", "patches: injected F6");

                PrefixFault(assert);

                var f8 = BentMenu();
                f8.Map = VisorMenuBendMapKind.Invalid;
                int mark = f8.Calls.Count;
                f8.RunFrame();
                int tick = f8.Calls.IndexOf("#tick", mark);
                int tickEnd = f8.Calls.IndexOf("#tick end", mark);
                int settle = f8.Calls.FindIndex(tick, c => c == "Adopt" || c == "Movers");
                assert((settle < 0 || settle > tickEnd) && InOrder(f8.Calls, tick, "ReadMap", "EndInteractions"),
                    $"IPM-G9h: an invalid map must fault at the tick's first step, before any adoption or re-mesh: {f8.Describe()}");
                AssertFaulted(assert, f8, "IPM-G9h", "F8, an invalid map after a good attach", "invalid map");

                var f9 = new Fake(new VisorMenuBendLatch(), RootA) { Inject = Inject.F9Raycasters };
                f9.Begin();
                f9.RunFrame();
                AssertFaulted(assert, f9, "IPM-G9i", "F9, no stock raycaster at the attach", "raycasters: injected F9");

                var f10Attach = new Fake(new VisorMenuBendLatch(), RootA) { Inject = Inject.F10Native };
                f10Attach.Begin();
                f10Attach.RunFrame();
                AssertFaulted(assert, f10Attach, "IPM-G9j", "F10 at the attach, native clip or cull still set after the check",
                    "native clip or cull still set");
                var f10Tick = BentMenu();
                f10Tick.Inject = Inject.F10Native;
                f10Tick.RunFrame();
                AssertFaulted(assert, f10Tick, "IPM-G9j", "F10 in the tick, native clip or cull still set after the check",
                    "native clip or cull still set");

                var f11R = BentMenu();
                MarkDirty(f11R, false, 2);
                f11R.Inject = Inject.F11Cutter;
                f11R.RunFrame();
                AssertFaulted(assert, f11R, "IPM-G9k", "F11, a NaN clip rect in the cutter (scope R)", "NaN clip rect");
                var f11D = BentMenu();
                MarkMoved(f11D, 2);
                f11D.Inject = Inject.F11Movers;
                f11D.RunFrame();
                AssertFaulted(assert, f11D, "IPM-G9k", "F11, a NaN clip rect in the tick's re-mesh (scope D)", "NaN clip rect");
                var f11T = BentMenu();
                MarkDirty(f11T, true, 2);
                f11T.Inject = Inject.F11Hook;
                f11T.RunFrame();
                AssertFaulted(assert, f11T, "IPM-G9k", "F11, a NaN clip rect in the text hook (scope T)", "NaN clip rect");

                var f12 = BentMenu();
                f12.Inject = Inject.F12Walk;
                f12.RunFrame();
                AssertFaulted(assert, f12, "IPM-G9l", "F12, the identity walk throwing", "identity walk: injected F12");
            }

            // F7 and the patches' per-call state: (a) nested calls keep their own state, (c) the finalizer puts the raw point back when
            // the original throws and returns its exception unchanged, (b) and (d) a throw before the swap leaves nothing swapped,
            // raises the fault once and the original runs with the raw point.
            private static void PrefixFault(Action<bool, string> assert)
            {
                var fake = BentMenu();
                var outer = new PointerEvent { Position = new Vector2(100f, 200f) };
                var inner = new PointerEvent { Position = new Vector2(700f, 1300f) };
                var outerDrag = new Drag { Event = outer };
                var innerDrag = new Drag { Event = inner };
                VisorMenuBendPress outerPress = VisorMenuBendPress.Prefix(fake.Life, ref outerDrag);
                VisorMenuBendPress innerPress = VisorMenuBendPress.Prefix(fake.Life, ref innerDrag);
                bool bothSwapped = Same(outer.Position, new Vector2(100f, 200f - FlatShift)) && Same(inner.Position, new Vector2(700f, 1300f - FlatShift));
                VisorMenuBendPress.Finalizer(innerPress, ref innerDrag, null);
                VisorMenuBendPress.Finalizer(outerPress, ref outerDrag, null);
                bool nested = outerPress.Swapped && innerPress.Swapped && bothSwapped && Same(outer.Position, new Vector2(100f, 200f))
                    && Same(inner.Position, new Vector2(700f, 1300f));

                var throwing = new PointerEvent { Position = new Vector2(50f, 60f) };
                var originalThrew = new InvalidOperationException("the original threw");
                Exception returned = Patched(fake.Life, throwing, originalThrew, out VisorMenuBendPress throwingPress, out _);
                bool restoredOnThrow = throwingPress.Swapped && ReferenceEquals(returned, originalThrew) && Same(throwing.Position, new Vector2(50f, 60f));

                var bad = new PointerEvent { Position = new Vector2(30f, 40f), ThrowOnFlat = true };
                returned = Patched(fake.Life, bad, originalThrew, out VisorMenuBendPress badPress, out Vector2 seen);
                bool raw = !badPress.Swapped && bad.Writes == 0 && Same(seen, new Vector2(30f, 40f)) && ReferenceEquals(returned, originalThrew);
                bool atOnce = fake.EndCalls == 1 && fake.WholeFlat;
                fake.RunFrame();
                assert(nested && restoredOnThrow && raw && atOnce,
                    $"IPM-G9g: the drag patches' state (nested: {nested}, raw back when the original throws: {restoredOnThrow}, a prefix throw "
                    + $"leaves the raw point: {raw}, restore at once: {atOnce}): {fake.Describe()}");
                AssertFaulted(assert, fake, "IPM-G9g", "F7, a throw inside a drag prefix", "drag patch: injected F7");
            }

            // Whole flat at the render, exactly one log line naming the reason, the latch on the root, one restore and none inside a
            // scope; five more frames retry nothing; the attachment's restore afterwards restores nothing again.
            private static void AssertFaulted(Action<bool, string> assert, Fake fake, string id, string what, string reason)
            {
                bool whole = fake.WholeFlat && fake.Violations.Count == 0 && fake.ScopedSteps.Count == 0;
                bool oneLine = fake.Logs.Count == 1 && fake.Logs[0].StartsWith(VisorMenuBendLife.FaultLine, StringComparison.Ordinal)
                    && fake.Logs[0].Contains(reason);
                bool latched = fake.Life.State == VisorMenuBendState.Faulted && fake.Latch.Root == fake.Root;
                int restores = fake.EndCalls;
                int mark = fake.Calls.Count;
                for (int i = 0; i < 5; i++)
                    fake.RunFrame();
                bool noRetry = fake.HostCallsSince(mark) == 0 && fake.Logs.Count == 1 && fake.EndCalls == restores && fake.WholeFlat
                    && fake.Violations.Count == 0;
                fake.RestoreAll();
                bool once = fake.EndCalls == 1 && fake.Life.State == VisorMenuBendState.Faulted && fake.Latch.Frame == fake.FrameCount;
                assert(whole && oneLine && latched && restores == 1 && noRetry && once,
                    $"{id}: {what} must draw the frame whole flat with exactly one log line and no retry (whole flat: {whole}, one line: {oneLine}, "
                    + $"latched: {latched}, restores {restores}, no retry: {noRetry}, nothing restored twice: {once}): {fake.Describe()}");
            }

            // ----------------------------------------------------------------------------------------------- IPM-G9m-q

            // A fault inside each geometry scope: at the moment of the fault the latch is set, the piece flat and no restore has run;
            // the one restore runs after the scope closes and before the render.
            internal static void FaultsInsideScopes(Action<bool, string> assert)
            {
                var r = BentMenu();
                MarkDirty(r, false, 3);
                r.Inject = Inject.F2Cutter;
                int mark = r.Calls.Count;
                r.RunFrame();
                AssertScopedFault(assert, r, mark, "IPM-G9m", "the registry rebuild (R)", "#rebuild end");

                var d = BentMenu();
                MarkMoved(d, 4);
                d.Inject = Inject.F4Movers;
                d.InjectAt = 1;
                mark = d.Calls.Count;
                int remeshed = d.MoverUploads;
                d.RunFrame();
                remeshed = d.MoverUploads - remeshed;
                bool stopped = remeshed == 1 && d.Pieces.FindAll(p => p.Moved).Count == 3;
                assert(stopped,
                    $"IPM-G9n: the tick's re-mesh loop must stop at the piece it faulted on and leave the rest untouched ({remeshed} re-meshed): "
                    + d.Describe());
                AssertScopedFault(assert, d, mark, "IPM-G9n", "the tick's direct re-mesh (D)", "#movers end");

                var t = BentMenu();
                MarkDirty(t, true, 3);
                t.Inject = Inject.F3Hook;
                mark = t.Calls.Count;
                t.RunFrame();
                AssertScopedFault(assert, t, mark, "IPM-G9o", "TMP's rebuild in the text hook (T)", "#tmp end");

                // A ForceMeshUpdate in Update: the hook's fault waits for the tick, not for the next safe point in Update.
                var update = BentMenu();
                update.Inject = Inject.F3Hook;
                mark = update.Calls.Count;
                update.ForceMeshUpdate(update.Pieces.Find(p => p.Text));
                bool waits = update.EndCalls == 0 && update.Life.State == VisorMenuBendState.Faulted;
                update.RunFrame();
                assert(waits, $"IPM-G9o: a hook fault from a ForceMeshUpdate in Update must wait for the tick: {update.Describe()}");
                AssertScopedFault(assert, update, mark, "IPM-G9o", "a text hook run by a ForceMeshUpdate in Update (T)", "#force end");

                // The attachment's restore inside the bend raycaster's raycast (C): RaycastAll is still walking the raycaster list, so
                // the swap waits for the one-shot handler with the flat uploads, and the masks come back at once for the stock answers.
                var c = BentMenu();
                mark = c.Calls.Count;
                c.Life.Scopes.EnterRaycast();
                c.RestoreAll();
                bool held = c.Calls.IndexOf("RaycastersBack", mark) < 0 && c.Calls.IndexOf("GraphicsFlat", mark) < 0 && c.OursOn
                    && !c.StockOn && c.MasksEnabled && c.DeferredScheduled && c.Logs.Count == 1
                    && c.Logs[0] == VisorMenuBendLife.ScopeRestoreLine;
                c.Life.Scopes.ExitRaycast();
                mark = c.Calls.Count;
                c.RunFrame();
                bool handler = InOrder(c.Calls, mark, "#tick", "GraphicsFlat", "TextsFlat", "RaycastersBack", "#tick end", "#render")
                    && c.NothingLeft && c.Violations.Count == 0;
                assert(held && handler,
                    "IPM-G9p: a restore asked for inside the bend raycaster's raycast (scope C) must leave the raycaster swap and the flat "
                    + $"uploads to the one-shot handler and put the masks back at once ({held}); the handler then uploads flat and swaps "
                    + $"the raycasters back before the render ({handler}): {c.Describe()}");

                // The attachment's restore inside scope C, then a new attachment on the same root in that frame (a theme or frame
                // re-attach), the two bends over one latch: the new bend's attach waits until the ended bend's one-shot handler put the
                // stock raycaster back and uploaded flat, and attaches through the request its tick makes, so the stock raycaster never
                // comes on after the new bend's swap.
                var latch = new VisorMenuBendLatch();
                var again = BentMenu(latch, RootA);
                again.FrameCount++;
                again.Life.Scopes.EnterRaycast();
                again.RestoreAll();
                again.Life.Scopes.ExitRaycast();
                bool recorded = latch.DeferredRoot == RootA && again.DeferredScheduled;
                again.NewLife();
                mark = again.Calls.Count;
                again.Layout();
                bool waited = again.Life.State == VisorMenuBendState.Off && again.Calls.IndexOf("SwapRaycasters", mark) < 0 && again.Logs.Count == 1;
                again.Rebuild();
                again.TmpPass();
                again.Tick();
                again.Render();
                bool handed = InOrder(again.Calls, mark, "#tick", "GraphicsFlat", "TextsFlat", "RaycastersBack", "#tick end", "#render")
                    && InOrder(again.Calls, mark, "#tick", "RequestAttach", "#tick end") && latch.DeferredRoot == 0
                    && again.Life.State == VisorMenuBendState.Off && again.WholeFlat;
                again.RunFrame();
                bool stockStaysOff = again.Calls.IndexOf("SwapRaycasters", mark) > again.Calls.LastIndexOf("RaycastersBack");
                assert(recorded && waited && handed && stockStaysOff && again.AllBent && again.Logs.Count == 1 && again.Violations.Count == 0,
                    "IPM-G9q: a new attachment on the same root after a restore inside scope C must stay Off at its attach in that frame's "
                    + $"layout, with no raycaster swap and no log ({waited}; the latch names the root: {recorded}); in that frame's canvas "
                    + $"update the ended bend's handler uploads flat and puts the stock raycaster back and the new bend's tick asks again "
                    + $"({handed}); the next frame's layout bends it with the stock raycaster turned on before its swap, never after "
                    + $"({stockStaysOff}): {again.Describe()}");
            }

            private static void AssertScopedFault(Action<bool, string> assert, Fake fake, int mark, string id, string scope, string scopeEnd)
            {
                ScopedFault seen = fake.LastScopedFault;
                int end = fake.Calls.IndexOf(scopeEnd, mark);
                int restore = fake.Calls.IndexOf("EndInteractions", mark);
                int render = fake.Calls.IndexOf("#render", mark);
                bool atFault = seen != null && seen.Latched && seen.PieceFlat && seen.RestoresBefore == 0;
                bool placed = end >= 0 && restore > end && render > restore;
                assert(atFault && placed && fake.EndCalls == 1 && fake.ScopedSteps.Count == 0 && fake.WholeFlat && fake.Violations.Count == 0
                        && fake.Logs.Count == 1,
                    $"{id}: a fault inside {scope} must set the latch and leave the piece flat with no restore inside the scope, then run exactly "
                    + $"one restore after the scope and before the render (at the fault: {atFault}, restore after the scope and before the render: "
                    + $"{placed}): {fake.Describe()}");
            }

            // --------------------------------------------------------------------------------------------------- IPM-G12

            internal static void StateMachineAndLatch(Action<bool, string> assert)
            {
                // The latch alone.
                var latch = new VisorMenuBendLatch();
                bool empty = !latch.StartsFaulted(RootA, 10);
                latch.Set(RootA);
                latch.Disposed(RootB, 11);
                bool otherDispose = latch.Frame == -1;
                latch.Disposed(RootA, 12);
                bool sameRoot = latch.StartsFaulted(RootA, 40) && latch.Root == RootA;
                bool carried = latch.StartsFaulted(RootB, 12) && latch.Root == RootB;
                latch.Disposed(RootB, 13);
                bool cleared = !latch.StartsFaulted(RootC, 14) && latch.Root == 0 && latch.Frame == -1;
                assert(empty && otherDispose && sameRoot && carried && cleared,
                    $"IPM-G12: the latch table (empty {empty}, another root's dispose ignored {otherDispose}, same root stays {sameRoot}, a new "
                    + $"root in the dispose frame carries it {carried}, a new root later clears it {cleared}).");

                // The state machine on one root, then its re-attach, a same-frame rebuild and a later open.
                latch = new VisorMenuBendLatch();
                var a = new Fake(latch, RootA);
                bool offAtStart = a.Life.State == VisorMenuBendState.Off;
                a.Begin();
                bool requested = a.Life.State == VisorMenuBendState.Off && a.Calls.Contains("RequestAttach");
                a.RunFrame();
                bool bent = a.AllBent;
                a.Life.Fault("injected G12");
                bool keptFaulted = a.Life.State == VisorMenuBendState.Faulted && a.EndCalls == 1 && a.WholeFlat && latch.Root == RootA
                    && a.Logs.Count == 1;
                a.Life.Fault("a second fault");
                bool once = a.Logs.Count == 1 && a.EndCalls == 1;
                a.RunFrame();
                a.RestoreAll();
                bool afterDetach = a.Life.State == VisorMenuBendState.Faulted && latch.Frame == a.FrameCount && a.EndCalls == 1;
                assert(offAtStart && requested && bent && keptFaulted && once && afterDetach,
                    $"IPM-G12: Off, then Bent after the attach, then Faulted, kept through its restore and the detach (off {offAtStart}, "
                    + $"requested {requested}, bent {bent}, faulted after the restore {keptFaulted}, a second fault logs and restores nothing "
                    + $"{once}, after the detach {afterDetach}): {a.Describe()}");

                a.FrameCount += 5;
                int mark = a.Calls.Count;
                a.NewLife();
                a.RunFrame();
                bool reattach = a.Life.State == VisorMenuBendState.Faulted && a.HostCallsSince(mark) == 0 && a.Logs.Count == 1 && a.WholeFlat;
                a.RestoreAll();
                var b = new Fake(latch, RootB) { FrameCount = a.FrameCount };
                b.Begin();
                b.RunFrame();
                bool rebuild = b.Life.State == VisorMenuBendState.Faulted && latch.Root == RootB && b.HostCallsSince(0) == 0 && b.Logs.Count == 0
                    && b.WholeFlat;
                b.RestoreAll();
                var c = new Fake(latch, RootC) { FrameCount = b.FrameCount + 1 };
                c.Begin();
                bool clearedOnOpen = c.Life.State == VisorMenuBendState.Off && latch.Root == 0;
                c.RunFrame();
                assert(reattach && rebuild && clearedOnOpen && c.AllBent && c.Logs.Count == 0,
                    $"IPM-G12: a re-attach to the faulted root stays Faulted with no new log ({reattach}); a new root in the dispose frame carries "
                    + $"it ({rebuild}); a new root in a later frame clears it and bends ({clearedOnOpen}): {c.Describe()}");

                // No good map before the attach: Off and waiting, no log; the map good again: the normal attach.
                var wait = new Fake(new VisorMenuBendLatch(), RootA) { Map = VisorMenuBendMapKind.Unavailable };
                wait.Begin();
                wait.RunFrame();
                mark = wait.Calls.Count;
                wait.RunFrame();
                wait.RunFrame();
                wait.Map = VisorMenuBendMapKind.Invalid;
                wait.RunFrame();
                bool waiting = wait.Life.State == VisorMenuBendState.Off && wait.Logs.Count == 0 && wait.Latch.Root == 0
                    && OnlyProbes(wait, mark) && !wait.Calls.Contains("EnsurePatches") && wait.WholeFlat && wait.EndCalls == 0;
                wait.Map = VisorMenuBendMapKind.Good;
                wait.RunFrame();
                wait.RunFrame();
                bool attached = wait.AllBent;
                wait.Map = VisorMenuBendMapKind.Invalid;
                wait.RunFrame();
                assert(waiting && attached && wait.Life.State == VisorMenuBendState.Faulted && wait.Logs.Count == 1 && wait.WholeFlat,
                    $"IPM-G12: no good map before the attach is Off with no log, waiting ticks only probe ({waiting}); a good map attaches ({attached}); "
                    + $"an invalid map after the good attach faults: {wait.Describe()}");

                // Q6 after a good attach: Off and waiting, an invalid map is a fault too.
                var invalid = BentMenu();
                invalid.Map = VisorMenuBendMapKind.Unavailable;
                invalid.RunFrame();
                bool paused = invalid.Life.State == VisorMenuBendState.Off && invalid.Logs.Count == 0 && invalid.EndCalls == 1 && invalid.WholeFlat;
                invalid.Map = VisorMenuBendMapKind.Invalid;
                invalid.RunFrame();
                bool invalidFaults = invalid.Life.State == VisorMenuBendState.Faulted && invalid.Logs.Count == 1
                    && invalid.Logs[0] == VisorMenuBendLife.FaultLine + "invalid map" && invalid.Latch.Root == RootA && invalid.EndCalls == 1
                    && invalid.WholeFlat && invalid.Violations.Count == 0;
                invalid.Map = VisorMenuBendMapKind.Good;
                mark = invalid.Calls.Count;
                invalid.RunFrame();
                invalid.RunFrame();
                bool stays = invalid.Life.State == VisorMenuBendState.Faulted && invalid.HostCallsSince(mark) == 0 && invalid.Logs.Count == 1;
                var request = BentMenu();
                request.Map = VisorMenuBendMapKind.Unavailable;
                request.RunFrame();
                request.Map = VisorMenuBendMapKind.Good;
                mark = request.Calls.Count;
                request.RunFrame();
                request.Map = VisorMenuBendMapKind.Invalid;
                request.RunFrame();
                bool atRequest = request.Calls.IndexOf("RequestAttach", mark) >= 0 && request.Life.State == VisorMenuBendState.Faulted
                    && request.Logs.Count == 1 && request.Latch.Root == RootA && request.WholeFlat;
                var early = new Fake(new VisorMenuBendLatch(), RootB) { Map = VisorMenuBendMapKind.Invalid };
                early.Begin();
                early.RunFrame();
                early.RunFrame();
                bool silent = early.Life.State == VisorMenuBendState.Off && early.Logs.Count == 0 && early.Latch.Root == 0;
                assert(paused && invalidFaults && stays && atRequest && silent,
                    "IPM-G12: Q6, after a good attach an invalid map is a fault while Off and waiting too: bent, then unavailable (Off with no "
                    + $"log {paused}), then invalid faults once and latches with nothing left to restore ({invalidFaults}), and a good map "
                    + $"later attaches nothing ({stays}); invalid when a live attach request runs faults in that frame ({atRequest}); "
                    + $"invalid before any good attach waits with no log ({silent}): {invalid.Describe()}");

                // Q6: bent, the map unavailable, bent again with the menu open.
                var q6 = BentMenu();
                q6.Map = VisorMenuBendMapKind.Unavailable;
                mark = q6.Calls.Count;
                q6.RunFrame();
                int tick = q6.Calls.IndexOf("#tick", mark);
                bool firstStep = InOrder(q6.Calls, tick, "ReadMap", "EndInteractions", "MasksOn", "GraphicsFlat", "TextsFlat", "RaycastersBack",
                    "HooksOff", "#tick end") && !q6.Calls.GetRange(tick, q6.Calls.Count - tick).Contains("Movers");
                bool flat = q6.Life.State == VisorMenuBendState.Off && q6.WholeFlat && q6.Logs.Count == 0 && q6.Latch.Root == 0
                    && q6.Violations.Count == 0 && q6.ScopedSteps.Count == 0;
                mark = q6.Calls.Count;
                q6.RunFrame();
                q6.RunFrame();
                bool probesOnly = OnlyProbes(q6, mark);
                q6.Map = VisorMenuBendMapKind.Good;
                mark = q6.Calls.Count;
                q6.RunFrame();
                bool rearmed = q6.Calls.GetRange(mark, q6.Calls.Count - mark).FindAll(s => s == "RequestAttach").Count == 1
                    && q6.Life.State == VisorMenuBendState.Off;
                q6.RunFrame();
                assert(firstStep && flat && probesOnly && rearmed && q6.AllBent && q6.Logs.Count == 0 && q6.Latch.Root == 0 && q6.EndCalls == 1
                        && q6.PatchInstalls == 1 && q6.Pieces.TrueForAll(p => !p.Text || p.Hooks == 1) && q6.Violations.Count == 0,
                    "IPM-G12: Q6, bent then the map unavailable then bent again with the menu open: the lifecycle restore at the tick's first step "
                    + $"({firstStep}), flat with no log and no latch ({flat}), waiting ticks run only the placement probes ({probesOnly}), one "
                    + $"attach request when the map is back ({rearmed}), then the normal attach: {q6.Describe()}");

                // A nested canvas update inside the tick's own re-mesh does nothing.
                var nested = BentMenu();
                MarkMoved(nested, 1);
                int nestedCalls = -1;
                nested.DuringMovers = () =>
                {
                    int m = nested.Calls.Count;
                    nested.Life.Tick();
                    nestedCalls = nested.HostCallsSince(m);
                };
                nested.RunFrame();
                assert(nestedCalls == 0 && nested.AllBent, $"IPM-G12: a tick nested in the tick must return at once ({nestedCalls} host calls).");

                // Per-tick paths allocate nothing: the bent idle tick, the waiting tick, the drag patches on both branches.
                var idle = BentMenu();
                idle.Quiet = true;
                var idleWait = new Fake(new VisorMenuBendLatch(), RootA) { Map = VisorMenuBendMapKind.Unavailable, Quiet = true };
                idleWait.Begin();
                idleWait.RunFrame();
                var drag = new Drag { Event = new PointerEvent { Position = new Vector2(10f, 20f) } };
                long bentBytes = TickBytes(idle), waitBytes = TickBytes(idleWait);
                long pressBytes = PressBytes(idle.Life, ref drag) + PressBytes(idleWait.Life, ref drag);
                assert(bentBytes == 0 && waitBytes == 0 && pressBytes == 0 && idle.AllBent && idleWait.Life.State == VisorMenuBendState.Off,
                    $"IPM-G12: per-tick paths must allocate nothing (bent idle tick {bentBytes} B, waiting tick {waitBytes} B, drag patches {pressBytes} B "
                    + "over 2000 calls each).");
            }

            private static long TickBytes(Fake fake)
            {
                for (int i = 0; i < 50; i++)
                    fake.Life.Tick();
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 2000; i++)
                    fake.Life.Tick();
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }

            private static long PressBytes(VisorMenuBendLife life, ref Drag drag)
            {
                for (int i = 0; i < 50; i++)
                    VisorMenuBendPress.Finalizer(VisorMenuBendPress.Prefix(life, ref drag), ref drag, null);
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 2000; i++)
                    VisorMenuBendPress.Finalizer(VisorMenuBendPress.Prefix(life, ref drag), ref drag, null);
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }

            // ------------------------------------------------------------------------------------------------- helpers

            private static Fake BentMenu(VisorMenuBendLatch latch = null, int root = RootA)
            {
                var fake = new Fake(latch ?? new VisorMenuBendLatch(), root);
                fake.Begin();
                fake.RunFrame();
                return fake;
            }

            private static void MarkDirty(Fake fake, bool texts, int count)
            {
                foreach (Piece p in fake.Pieces)
                {
                    if (count == 0)
                        return;
                    if (p.Text != texts)
                        continue;
                    p.Dirty = true;
                    count--;
                }
            }

            private static void MarkMoved(Fake fake, int count)
            {
                foreach (Piece p in fake.Pieces)
                {
                    if (count == 0)
                        return;
                    p.Moved = true;
                    count--;
                }
            }

            // One patched call: the prefix, the original (it reads the position; its throw is handed to the finalizer), the finalizer.
            private static Exception Patched(VisorMenuBendLife life, PointerEvent e, Exception original, out VisorMenuBendPress press, out Vector2 seen)
            {
                var drag = new Drag { Event = e };
                press = VisorMenuBendPress.Prefix(life, ref drag);
                seen = e.Position;
                return VisorMenuBendPress.Finalizer(press, ref drag, original);
            }

            private static bool OnlyProbes(Fake fake, int mark)
            {
                for (int i = mark; i < fake.Calls.Count; i++)
                {
                    string call = fake.Calls[i];
                    if (call[0] != '#' && call != "ReadMap" && call != "MenuScale")
                        return false;
                }

                return true;
            }

            private static bool InOrder(List<string> calls, int from, params string[] names)
            {
                if (from < 0)
                    return false;
                int at = from;
                foreach (string name in names)
                {
                    at = calls.IndexOf(name, at);
                    if (at < 0)
                        return false;
                    at++;
                }

                return true;
            }

            private static bool Same(Vector2 a, Vector2 b) => a.x == b.x && a.y == b.y;

            // ------------------------------------------------------------------------------------------------- the fake

            private enum Inject
            {
                None,
                F1Adopt,
                F2Cutter,
                F3Hook,
                F4Movers,
                F4MoversThrow,
                F6Patches,
                F9Raycasters,
                F10Native,
                F11Cutter,
                F11Movers,
                F11Hook,
                F12Walk,
            }

            private sealed class Piece
            {
                internal readonly string Name;
                internal readonly bool Text;
                internal bool Active = true;
                internal bool Adopted; // in the bend's piece table
                internal bool Effect; // the bend's mesh effect sits on it, until the sweep
                internal int EffectsAdded;
                internal int Hooks;
                internal bool Bent; // the uploaded mesh is bent and clipped on the CPU
                internal bool NativeClip = true; // canvasRenderer.hasRectClipping
                internal bool Cull;
                internal bool Dirty;
                internal bool Moved;
                internal bool OnMaskObject; // a graphic on the mask's own object: disabling the mask does not notify it

                internal Piece(string name, bool text)
                {
                    Name = name;
                    Text = text;
                }
            }

            private sealed class ScrollView
            {
                internal bool Dragging;
                internal float Velocity;
                internal int Ends;
            }

            private sealed class Bar
            {
                internal bool Repeating;
                internal bool HandleHeld;
                internal int Ups;
            }

            private sealed class ScopedFault
            {
                internal bool Latched;
                internal bool PieceFlat;
                internal int RestoresBefore;
            }

            private sealed class PointerEvent
            {
                internal Vector2 Position;
                internal bool ThrowOnFlat;
                internal int Writes;
            }

            private struct Drag : IVisorMenuBendPointer
            {
                internal PointerEvent Event;

                public Vector2 Position
                {
                    get => Event.Position;
                    set
                    {
                        Event.Writes++;
                        Event.Position = value;
                    }
                }

                public Vector2 Flat(Vector2 screen)
                {
                    if (Event.ThrowOnFlat)
                        throw new InvalidOperationException("injected F7");
                    return new Vector2(screen.x, screen.y - FlatShift);
                }
            }

            // The menu, uGUI's frame and the bend's Unity side, as far as the lifecycle core can tell them apart.
            private sealed class Fake : IVisorMenuBendHost
            {
                internal readonly VisorMenuBendLatch Latch;
                internal readonly int Root;
                internal readonly List<Piece> Pieces = new List<Piece>();
                internal readonly List<ScrollView> Views = new List<ScrollView> { new ScrollView(), new ScrollView() };
                internal readonly List<Bar> Bars = new List<Bar> { new Bar(), new Bar() };
                internal readonly List<string> Calls = new List<string>();
                internal readonly List<string> Logs = new List<string>();
                internal readonly List<string> Violations = new List<string>();
                internal readonly List<string> ScopedSteps = new List<string>();
                internal VisorMenuBendLife Life;
                internal int FrameCount = 1000;
                internal float Scale = 1f;
                internal float GateLimit = float.MaxValue;
                internal VisorMenuBendMapKind Map = VisorMenuBendMapKind.Good;
                internal bool Quiet;
                internal bool MasksEnabled = true;
                internal bool Clipped = true; // PerformClipping ran since the masks came on
                internal bool StockOn = true;
                internal bool OursOn;
                internal bool OursAdded;
                internal bool ElementLive;
                internal bool PatchesInstalled;
                internal bool Unpatched;
                internal int PatchInstalls;
                internal int StockAnswers; // stock raycasts the bend raycaster answered with: its fault path and its passes while not Bent
                internal int ScrolledOutHits; // stock answers that hit the row scrolled out above the viewport
                internal int EndCalls;
                internal int FlatUploads;
                internal int NativeFixes;
                internal int HookBends;
                internal int MoverUploads;
                internal Inject Inject;
                internal int InjectAt;
                internal ScopedFault LastScopedFault;
                internal Action DuringRebuild;
                internal Action DuringMovers;
                private readonly bool _productGate;
                private int _injectSeen;
                private Inject _lastHit;
                private bool _rebuilding;
                private bool _inMovers;
                private bool _inHook;
                private bool _inRaycast;
                private VisorMenuBendLife _deferredBy; // the life whose one-shot deferred-restore handler is subscribed

                internal Fake(VisorMenuBendLatch latch, int root, bool productGate = false)
                {
                    Latch = latch;
                    Root = root;
                    _productGate = productGate;
                    foreach (string name in new[] { "Plate", "Icon", "SlicedFrame", "Connector", "Handle" })
                        AddPiece(name, false);
                    AddPiece("ViewportImage", false).OnMaskObject = true;
                    foreach (string name in new[] { "FileTitle", "Currency", "RowLabel" })
                        AddPiece(name, true);
                    Life = MakeLife();
                }

                internal bool WholeFlat => MasksEnabled && Clipped && StockOn && !OursOn
                    && Pieces.TrueForAll(p => !p.Active || (!p.Bent && p.NativeClip));

                internal bool AllBent => Life.Bent && !MasksEnabled && OursOn && !StockOn
                    && Pieces.TrueForAll(p => !p.Active || (p.Bent && p.Adopted && !p.NativeClip && !p.Cull));

                internal bool NothingLeft => WholeFlat && !ElementLive && !OursAdded && !DeferredScheduled
                    && Pieces.TrueForAll(p => p.Hooks == 0 && !p.Effect && !p.Adopted)
                    && Views.TrueForAll(v => !v.Dragging && v.Velocity == 0f) && Bars.TrueForAll(b => !b.Repeating);

                internal bool DeferredScheduled => _deferredBy != null;

                // ---------------------------------------------------------------- the host

                public int Frame => FrameCount;

                public bool RegistryRebuilding => _rebuilding;

                public float MenuScale
                {
                    get
                    {
                        Call("MenuScale");
                        return Scale;
                    }
                }

                public void Log(string line) => Logs.Add(line);

                public void RequestAttach()
                {
                    Call("RequestAttach");
                    ElementLive = true;
                }

                public VisorMenuBendMapKind ReadMap()
                {
                    Call("ReadMap");
                    return Map;
                }

                public void EnsurePatches()
                {
                    Call("EnsurePatches");
                    if (Hit(Inject.F6Patches))
                    {
                        Unpatched = true;
                        throw new InvalidOperationException("injected F6, ScrollRect.OnDrag did not patch");
                    }

                    if (PatchesInstalled)
                        return;
                    PatchesInstalled = true;
                    PatchInstalls++;
                }

                public void SwapRaycasters()
                {
                    Call("SwapRaycasters");
                    if (Hit(Inject.F9Raycasters))
                        throw new InvalidOperationException("injected F9, no stock raycaster");
                    OursAdded = true;
                    StockOn = false;
                    OursOn = true;
                }

                public void MasksOff()
                {
                    Call("MasksOff");
                    MasksEnabled = false;
                    Clipped = false;
                    foreach (Piece p in Pieces)
                    {
                        if (!p.Active || p.OnMaskObject)
                            continue;
                        p.NativeClip = false;
                        p.Cull = false;
                    }
                }

                public bool NativeClean()
                {
                    Call("NativeClean");
                    if (Hit(Inject.F10Native))
                        return false;
                    foreach (Piece p in Pieces)
                    {
                        if (!p.Active || (!p.NativeClip && !p.Cull))
                            continue;
                        p.NativeClip = false;
                        p.Cull = false;
                        NativeFixes++;
                    }

                    return true;
                }

                public void Adopt()
                {
                    Call("Adopt");
                    if (Hit(Inject.F12Walk))
                        throw new InvalidOperationException("injected F12, the walk threw");
                    int adopted = 0;
                    foreach (Piece p in Pieces)
                    {
                        if (!p.Active || p.Adopted)
                            continue;
                        if (adopted == 3 && !Life.Bent && Hit(Inject.F1Adopt))
                            throw new InvalidOperationException("injected F1 after three pieces");
                        p.Adopted = true;
                        if (p.Text)
                            p.Hooks++;
                        else if (!p.Effect)
                        {
                            p.Effect = true;
                            p.EffectsAdded++;
                        }

                        p.NativeClip = false;
                        p.Cull = false;
                        adopted++;
                    }
                }

                public void Movers()
                {
                    Call("Movers");
                    _inMovers = true;
                    try
                    {
                        DuringMovers?.Invoke();
                        foreach (Piece p in Pieces)
                        {
                            if (!Life.Bent)
                                break;
                            if (!p.Active || !p.Adopted || (p.Bent && !p.Moved))
                                continue;
                            if (Hit(Inject.F4MoversThrow))
                                throw new InvalidOperationException("injected F4, a text re-bend threw");
                            if (Hit(Inject.F4Movers) || Hit(Inject.F11Movers))
                            {
                                FaultInScope(p, _lastHit == Inject.F11Movers ? "cutter: NaN clip rect" : "cutter: injected F4");
                                continue;
                            }

                            p.Bent = true;
                            p.Moved = false;
                            MoverUploads++;
                        }
                    }
                    finally
                    {
                        _inMovers = false;
                        Call("#movers end");
                    }
                }

                public void EndInteractions()
                {
                    Step("EndInteractions");
                    EndCalls++;
                    foreach (ScrollView v in Views)
                    {
                        v.Dragging = false;
                        v.Velocity = 0f;
                        v.Ends++;
                    }

                    foreach (Bar b in Bars)
                    {
                        b.Repeating = false;
                        b.Ups++;
                    }
                }

                public void MasksOn()
                {
                    Step("MasksOn");
                    MasksEnabled = true;
                    Clipped = true;
                    foreach (Piece p in Pieces)
                    {
                        if (!p.Active)
                            continue;
                        p.NativeClip = true;
                        p.Cull = false;
                    }
                }

                public void GraphicsFlat()
                {
                    Step("GraphicsFlat");
                    foreach (Piece p in Pieces)
                        if (!p.Text && p.Bent)
                            FlatUpload(p);
                }

                public void TextsFlat()
                {
                    Step("TextsFlat");
                    foreach (Piece p in Pieces)
                        if (p.Text && p.Bent)
                            FlatUpload(p);
                }

                public void RaycastersBack()
                {
                    Step("RaycastersBack");
                    OursOn = false;
                    StockOn = true;
                }

                public void HooksOff()
                {
                    Step("HooksOff");
                    foreach (Piece p in Pieces)
                    {
                        p.Hooks = 0;
                        p.Adopted = false;
                    }

                    ElementLive = false;
                }

                // Each bend's handler is its own: it runs the restore of the life that subscribed it.
                public void ScheduleDeferredRestore()
                {
                    Call("ScheduleDeferredRestore");
                    _deferredBy = Life;
                }

                // ---------------------------------------------------------------- the menu and the attachment

                internal Piece AddPiece(string name, bool text)
                {
                    var piece = new Piece(name, text);
                    Pieces.Add(piece);
                    return piece;
                }

                internal void Begin() => Life.Begin();

                // A new attachment on the same root (a theme or frame re-attach).
                internal void NewLife()
                {
                    Life = MakeLife();
                    Life.Begin();
                }

                // The attachment's RestoreAll: the bend first, then today's ledgers and the sweep of its components.
                internal void RestoreAll()
                {
                    Life.Detach();
                    foreach (Piece p in Pieces)
                        p.Effect = false;
                    OursAdded = false;
                }

                // The bend's raycaster in EventSystem.Update. Bent, scope C: the position swapped, the base raycast, the raw position
                // back; a throw is a fault and the stock raycast at the pointer answers. Not Bent: the stock raycast. Each stock answer
                // follows the life's BeforeStockAnswer, as in the product.
                internal void Raycast(PointerEvent e, bool throwAfterSwap)
                {
                    Call("#raycast");
                    if (!OursOn)
                        return;
                    if (!Life.Bent)
                    {
                        Life.BeforeStockAnswer();
                        StockAnswer(e.Position);
                        return;
                    }

                    Vector2 raw = e.Position;
                    Life.Scopes.EnterRaycast();
                    _inRaycast = true;
                    try
                    {
                        e.Position = new Vector2(raw.x, raw.y - FlatShift);
                        if (throwAfterSwap)
                            throw new InvalidOperationException("injected F5 after the swap");
                    }
                    catch (Exception ex)
                    {
                        Life.Fault("raycast: " + ex.Message);
                        Life.BeforeStockAnswer();
                        StockAnswer(raw);
                    }
                    finally
                    {
                        e.Position = raw;
                        _inRaycast = false;
                        Life.Scopes.ExitRaycast();
                    }
                }

                // uGUI's stock raycast at a canvas point. A row scrolled out above the viewport (y 850 to 950) takes the hit unless the
                // viewport's RectMask2D (up to y 800) refuses it, which it does only while enabled: a disabled one accepts every point.
                private void StockAnswer(Vector2 at)
                {
                    StockAnswers++;
                    bool onRow = at.y >= 850f && at.y < 950f;
                    bool maskRefuses = MasksEnabled && at.y >= 800f;
                    if (onRow && !maskRefuses)
                        ScrolledOutHits++;
                }

                // A ForceMeshUpdate in some Update: TMP regenerates and raises the hook at once, outside the canvas update.
                internal void ForceMeshUpdate(Piece text)
                {
                    Call("#force");
                    Hook(text);
                    Call("#force end");
                }

                // ---------------------------------------------------------------- one frame

                internal void RunFrame()
                {
                    FrameCount++;
                    Layout();
                    Rebuild();
                    TmpPass();
                    Tick();
                    Render();
                }

                // PerformUpdate's layout pass: the one-shot element's PostLayout runs here.
                internal void Layout()
                {
                    Call("#layout");
                    _rebuilding = true;
                    if (ElementLive)
                    {
                        ElementLive = false;
                        Life.Attach();
                    }

                    _rebuilding = false;
                    Call("#layout end");
                }

                // PerformUpdate's graphic rebuild: every dirty graphic through its mesh effect.
                internal void Rebuild()
                {
                    Call("#rebuild");
                    _rebuilding = true;
                    DuringRebuild?.Invoke();
                    DuringRebuild = null;
                    foreach (Piece p in Pieces)
                    {
                        if (!p.Active || p.Text || !p.Dirty)
                            continue;
                        p.Dirty = false;
                        if (!Life.Bent || !p.Adopted)
                        {
                            p.Bent = false;
                            continue;
                        }

                        if (Hit(Inject.F2Cutter) || Hit(Inject.F11Cutter))
                        {
                            FaultInScope(p, _lastHit == Inject.F11Cutter ? "cutter: NaN clip rect" : "cutter: injected F2");
                            continue;
                        }

                        p.Bent = true;
                    }

                    _rebuilding = false;
                    Call("#rebuild end");
                }

                // TMP's DoRebuilds: every dirty text regenerates and raises its OnPreRenderText.
                internal void TmpPass()
                {
                    Call("#tmp");
                    foreach (Piece p in Pieces)
                    {
                        if (!p.Active || !p.Text || !p.Dirty)
                            continue;
                        p.Dirty = false;
                        Hook(p);
                    }

                    Call("#tmp end");
                }

                // The attachment's willRenderCanvases handler, then the one-shot deferred-restore handler if one was subscribed, for the
                // life that subscribed it (an attachment on the same root since then has a life of its own).
                internal void Tick()
                {
                    Call("#tick");
                    Life.Tick();
                    VisorMenuBendLife deferred = _deferredBy;
                    _deferredBy = null;
                    deferred?.RunDeferredRestore();
                    Call("#tick end");
                }

                // The canvas draws: a flat piece must sit under its native clip, a bent one under none, and only while bent.
                internal void Render()
                {
                    Call("#render");
                    if (StockOn && OursOn)
                        Violations.Add("both raycasters on");
                    foreach (Piece p in Pieces)
                    {
                        if (!p.Active)
                            continue;
                        if (p.Bent)
                        {
                            if (!Life.Bent)
                                Violations.Add($"{p.Name} drawn bent while the bend is {Life.State}");
                            if (p.NativeClip || p.Cull)
                                Violations.Add($"{p.Name} drawn bent under a native clip or cull");
                        }
                        else if (!MasksEnabled || !Clipped || !p.NativeClip)
                        {
                            Violations.Add($"{p.Name} drawn flat and unclipped");
                        }
                    }
                }

                internal int CountBent() => Pieces.FindAll(p => p.Active && p.Bent).Count;

                internal int HostCallsSince(int mark)
                {
                    int count = 0;
                    for (int i = mark; i < Calls.Count; i++)
                        if (Calls[i][0] != '#')
                            count++;
                    return count;
                }

                internal string Describe() =>
                    $"state {Life.State}, masks {(MasksEnabled ? "on" : "off")}{(Clipped ? "" : " (not clipped)")}, stock raycaster {StockOn}, "
                    + $"ours {OursOn} (added {OursAdded}), bent {CountBent()}, natively unclipped {Pieces.FindAll(p => p.Active && !p.NativeClip).Count}, "
                    + $"hooks {Pieces.FindAll(p => p.Hooks > 0).Count}, effects {Pieces.FindAll(p => p.Effect).Count}, element {ElementLive}, "
                    + $"restores {EndCalls}, logs [{string.Join(" | ", Logs)}], latch {Latch.Root}@{Latch.Frame}, "
                    + $"violations [{string.Join("; ", Violations)}], steps in a scope [{string.Join(", ", ScopedSteps)}]";

                private VisorMenuBendLife MakeLife()
                {
                    Func<float, bool> gate = Gate;
                    if (_productGate)
                        gate = VisorMenuBendGate.Allows;
                    return new VisorMenuBendLife(this, Latch, Root, gate);
                }

                private bool Gate(float scale) => scale <= GateLimit;

                // The text hook: the bend's T scope around its body; a fault copies the flat copy back before TMP uploads.
                private void Hook(Piece p)
                {
                    Life.Scopes.EnterText();
                    _inHook = true;
                    try
                    {
                        if (!Life.Bent || p.Hooks == 0)
                        {
                            p.Bent = false;
                            return;
                        }

                        if (Hit(Inject.F3Hook) || Hit(Inject.F11Hook))
                        {
                            FaultInScope(p, _lastHit == Inject.F11Hook ? "text hook: NaN clip rect" : "text hook: injected F3");
                            return;
                        }

                        p.Bent = true;
                        HookBends++;
                    }
                    finally
                    {
                        _inHook = false;
                        Life.Scopes.ExitText();
                    }
                }

                // A piece's fault inside a scope: it writes nothing (its mesh stays flat), raises the fault, and the moment is recorded.
                private void FaultInScope(Piece p, string reason)
                {
                    p.Bent = false;
                    Life.Fault(reason);
                    LastScopedFault = new ScopedFault
                    {
                        Latched = Latch.Root == Root && Life.State == VisorMenuBendState.Faulted,
                        PieceFlat = !p.Bent,
                        RestoresBefore = EndCalls,
                    };
                }

                private void FlatUpload(Piece p)
                {
                    if (!MasksEnabled || !Clipped || !p.NativeClip)
                        Violations.Add($"{p.Name} uploaded flat before the masks were on and clipped");
                    p.Bent = false;
                    FlatUploads++;
                }

                private void Step(string name)
                {
                    Call(name);
                    // Inside scope C only step 2 may run: it touches no raycaster list.
                    if (_rebuilding || _inMovers || _inHook || (_inRaycast && name != "MasksOn"))
                        ScopedSteps.Add(name);
                }

                private void Call(string name)
                {
                    if (!Quiet)
                        Calls.Add(name);
                }

                // The armed fault fires on its InjectAt-th chance, once.
                private bool Hit(Inject kind)
                {
                    if (Inject != kind)
                        return false;
                    if (_injectSeen++ < InjectAt)
                        return false;
                    Inject = Inject.None;
                    _lastHit = kind;
                    return true;
                }
            }
        }
    }
}
