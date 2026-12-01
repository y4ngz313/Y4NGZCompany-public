namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// Everything <see cref="VisorMenuBendLife"/> reaches in the engine: the bend's Unity side implements it over the menu root,
    /// its canvas, uGUI's registries, the mask and raycaster ledgers, the piece table and the drag patches. The attach and tick
    /// steps report a failure by throwing (the life turns it into the fault); only <see cref="Movers"/> may also see the life's
    /// state turn <see cref="VisorMenuBendState.Faulted"/> under it, when a cutter or text hook inside its re-mesh raises
    /// <see cref="VisorMenuBendLife.Fault"/>, and then stops after the piece it is on. The life calls each restore step in its own
    /// <c>try</c>. No member may allocate on the per-tick path (<see cref="ReadMap"/>, <see cref="MenuScale"/>, <see cref="Adopt"/>
    /// with nothing new, <see cref="Movers"/> with nothing moved, <see cref="NativeClean"/>).
    /// </summary>
    internal interface IVisorMenuBendHost
    {
        /// <summary>The current frame, <c>Time.frameCount</c>: the latch compares dispose and start frames.</summary>
        int Frame { get; }

        /// <summary>Scope R: <c>CanvasUpdateRegistry.IsRebuildingLayout() || CanvasUpdateRegistry.IsRebuildingGraphics()</c>.</summary>
        bool RegistryRebuilding { get; }

        /// <summary>The panel's uniform scale (<c>Panel.localScale.x</c>), which Upgrades writes from Menu Scale and its fit: the gate's input.</summary>
        float MenuScale { get; }

        /// <summary>Writes one warning line to the plugin log.</summary>
        void Log(string line);

        /// <summary>
        /// Registers a one-shot layout element (<c>CanvasUpdateRegistry.TryRegisterCanvasElementForLayoutRebuild</c>) whose
        /// <c>PostLayout</c> calls <see cref="VisorMenuBendLife.Attach"/> once and is then inert.
        /// </summary>
        void RequestAttach();

        /// <summary>
        /// Classifies this tick's placement probes (<see cref="VisorMenuBendMap.Classify"/>): no frame layer or no camera on the HUD
        /// canvas is Unavailable, a non-finite value or a gain at or under 0 is Invalid. On Good the probed map becomes the drawn
        /// map the pieces read, its version moving only when a value changed. Called at attach and first in every tick; a waiting
        /// tick calls only this and <see cref="MenuScale"/>.
        /// </summary>
        VisorMenuBendMapKind ReadMap();

        /// <summary>
        /// Installs the three drag patches (<c>ScrollRect.OnBeginDrag</c>, <c>ScrollRect.OnDrag</c>, <c>Scrollbar.OnDrag</c>, each
        /// with a prefix and a finalizer over <see cref="VisorMenuBendPress"/>) under the Harmony id <c>y4ngz.ui.menu-bend</c>, once
        /// per process; a later call does nothing. When one fails, it unpatches that id alone and throws.
        /// </summary>
        void EnsurePatches();

        /// <summary>
        /// Adds the bend's raycaster disabled with the stock <c>GraphicRaycaster</c>'s settings, disables the stock one and enables
        /// the bend's, so both are never on. Throws when the root has no stock raycaster or the bend's cannot be added.
        /// </summary>
        void SwapRaycasters();

        /// <summary>Disables every enabled <c>RectMask2D</c> of the menu canvas through the mask ledger, outermost first.</summary>
        void MasksOff();

        /// <summary>
        /// The native check: every maskable graphic and TMP sub-mesh of the menu canvas must read <c>canvasRenderer.cull</c> and
        /// <c>hasRectClipping</c> false. One that does not is fixed once: an active <c>RectMask2D</c> above it is disabled through the
        /// ledger, else <c>RecalculateClipping()</c>, and when its own object holds a disabled mask <c>DisableRectClipping()</c> and
        /// <c>Cull(rootRect, true)</c>. False when one still fails.
        /// </summary>
        bool NativeClean();

        /// <summary>
        /// The identity walk: uGUI's graphic list of the menu canvas (<c>GraphicRegistry.GetGraphicsForCanvas</c>, walked by index),
        /// each entry looked up by instance id in the piece table. One not found is adopted (the mesh effect, or for a text the one
        /// text hook, its clip chain, the native check) and marked for a direct bend by <see cref="Movers"/>; the Overlay is recorded
        /// exempt; destroyed entries are dropped. At attach the table is empty, so every graphic and text is adopted.
        /// </summary>
        void Adopt();

        /// <summary>
        /// Re-meshes directly every piece whose matrix, clip version or map version differs from what it was bent with: a graphic by
        /// <c>SetVerticesDirty()</c> then <c>Rebuild(CanvasUpdate.PreRender)</c>, a text from its flat copy then
        /// <c>UpdateVertexData(Vertices | Uv0)</c>. Runs inside scope D; stops after the piece it is on once
        /// <see cref="VisorMenuBendLife.Bent"/> is false.
        /// </summary>
        void Movers();

        /// <summary>
        /// Restore step 1: with one left-button <c>PointerEventData</c>, <c>OnEndDrag</c> then <c>StopMovement</c> on every
        /// <c>ScrollRect</c> and <c>OnPointerUp</c> on every <c>Scrollbar</c> of the menu canvas. A held handle drag goes on as a stock
        /// drag in the flat menu.
        /// </summary>
        void EndInteractions();

        /// <summary>Restore step 2: every mask of the ledger enabled, outermost first, then <c>PerformClipping()</c> on each; the ledger cleared.</summary>
        void MasksOn();

        /// <summary>Restore step 3: every bent graphic re-meshed flat, <c>SetVerticesDirty()</c> then <c>Rebuild(CanvasUpdate.PreRender)</c>.</summary>
        void GraphicsFlat();

        /// <summary>
        /// Restore step 4: every bent text's <c>vertices</c> and <c>uvs0</c> back from its flat copy, then
        /// <c>UpdateVertexData(Vertices | Uv0)</c>; a text whose hook faulted before its flat copy was complete gets
        /// <c>ForceMeshUpdate()</c> instead.
        /// </summary>
        void TextsFlat();

        /// <summary>Restore step 5: the bend's raycaster disabled, the stock one enabled.</summary>
        void RaycastersBack();

        /// <summary>
        /// Restore step 6: every text hook removed, the layout element made inert, and the piece table forgotten, so a later attach
        /// adopts afresh; the mesh effects stay, pass everything through, and leave with the attachment's sweep.
        /// </summary>
        void HooksOff();

        /// <summary>
        /// Subscribes a one-shot <c>Canvas.willRenderCanvases</c> handler (after <c>PerformUpdate</c>) that calls
        /// <see cref="VisorMenuBendLife.RunDeferredRestore"/> and unsubscribes itself. Used when the attachment's restore arrives inside
        /// a scope; the bent pieces are kept for that handler, with the mask ledger, or inside scope C with the raycaster swap instead.
        /// </summary>
        void ScheduleDeferredRestore();
    }
}
