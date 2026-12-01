using System;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>The menu bend's state: only <see cref="Bent"/> bends; in the other two every piece passes everything through.</summary>
    internal enum VisorMenuBendState
    {
        /// <summary>Not attached yet, or flat and waiting for a good map or the Menu Scale gate. Logs nothing.</summary>
        Off,

        /// <summary>Attached: the cutters and text hooks bend, the raycaster unbends, the drag patches swap.</summary>
        Bent,

        /// <summary>A latch: the first thing a fault sets, kept by the restore it triggers; only the next menu open clears it.</summary>
        Faulted,
    }

    /// <summary>
    /// One bend of one Immersive menu root, from the attachment's build to its restore: the state machine, the attach, the tick's
    /// order, the faults and the restore, over <see cref="IVisorMenuBendHost"/>.
    /// <para>
    /// <b>Entry points.</b> <see cref="Begin"/> after the attachment's build: a root the latch holds starts
    /// <see cref="VisorMenuBendState.Faulted"/>, any other asks the host for the one-shot layout element. <see cref="Attach"/> from
    /// that element's <c>PostLayout</c>, inside uGUI's layout pass: the state check, the waits (a restore still queued, or an ended
    /// bend of this root whose one-shot handler has not run, <see cref="VisorMenuBendLatch.DeferredRoot"/>: Off and waiting, no log),
    /// the map and the gate (not good: the same), then the patches, the raycasters, the masks off, the native check and the adoption,
    /// then Bent; a throw in those steps is a fault. <see cref="Tick"/> from the attachment's <c>willRenderCanvases</c> handler,
    /// after the place step: the map (Invalid after a good attach of this life, bent or waiting: a fault; Invalid before it: Off and
    /// waiting, no log; Unavailable: a lifecycle restore to Off and a new attach request once it is good again), the gate (closed:
    /// the same), the identity walk, the movers inside scope D, the native check (still set: a fault), then any queued restore.
    /// <see cref="Detach"/> first in the attachment's <c>RestoreAll</c>; it ends the life.
    /// </para>
    /// <para>
    /// <b>Faults.</b> <see cref="Fault"/> sets Faulted and latches the root first, logs <see cref="FaultLine"/> plus the reason on the
    /// first fault only, then restores: at once at a safe point, else at the end of the tick (<see cref="VisorMenuBendScopes"/>).
    /// Until then a stock answer of the bend raycaster puts the masks back first (<see cref="BeforeStockAnswer"/>). A faulted life
    /// never tries again; ticks return at once.
    /// </para>
    /// <para>
    /// <b>The restore</b>, one call, each step in its own <c>try</c> (a failed step is logged once and the rest still run): 1 end the
    /// interrupted interactions, 2 masks on with <c>PerformClipping</c>, 3 graphics flat, 4 texts flat (3 and 4 inside scope D),
    /// 5 raycasters back, 6 hooks off and the layout element inert. It never changes the state: the caller sets Off (lifecycle)
    /// or Faulted (fault) first. A restore the attachment asks for inside a scope logs <see cref="ScopeRestoreLine"/>, runs 1 and 6
    /// at once with 5, or inside scope C with 2 instead (<c>RaycastAll</c> is still walking the raycaster list), and hands the rest to
    /// the host's one-shot handler (<see cref="RunDeferredRestore"/>); until that handler runs, the latch names the root, so a new
    /// bend there attaches only after the raycasters are back and the menu is flat.
    /// </para>
    /// <para>Engine-free. A tick, a scope and a state read allocate nothing; only a fault builds its log line.</para>
    /// </summary>
    internal sealed class VisorMenuBendLife
    {
        /// <summary>The start of the one line the first fault logs; the reason follows.</summary>
        internal const string FaultLine = "[Y4NGZUI] Menu bend off: ";

        /// <summary>The line the attachment's restore logs when it arrives inside a scope.</summary>
        internal const string ScopeRestoreLine =
            "[Y4NGZUI] Menu bend restored inside a geometry or raycast scope; the rest of its restore follows after the canvas update.";

        /// <summary>The start of the one line the first failed restore step logs; the step and the message follow.</summary>
        internal const string StepFailureLine = "[Y4NGZUI] Menu bend restore step failed: ";

        private const string NativeStillSet = "native clip or cull still set after the check";

        private enum Step
        {
            EndInteractions,
            MasksOn,
            GraphicsFlat,
            TextsFlat,
            RaycastersBack,
            HooksOff,
            DeferFlat,
        }

        private readonly IVisorMenuBendHost _host;
        private readonly VisorMenuBendLatch _latch;
        private readonly Func<float, bool> _gate;
        private readonly int _root;

        private float _scale = float.NaN;
        private bool _gateOpen;
        private bool _elementLive; // an attach request is registered and has not run
        private bool _applied; // an attach has changed the menu since the last restore
        private bool _waiting; // ask for an attach once the map is good and the gate open
        private bool _restoreQueued;
        private bool _deferred; // restore steps 2 to 4 wait for the host's one-shot handler
        private bool _raycastersDeferred; // with step 5: the restore came inside scope C
        private bool _masksBack; // the queued restore's step 2 ran before a stock answer
        private bool _attachedOnce; // an attach of this life reached Bent
        private bool _restoring;
        private bool _ticking;
        private bool _ended;
        private bool _stepFailureLogged;

        /// <param name="host">The engine side.</param>
        /// <param name="latch"><see cref="VisorMenuBendLatch.Shared"/> in the product.</param>
        /// <param name="root">The menu root's instance id.</param>
        /// <param name="gate"><see cref="VisorMenuBendGate.Allows"/> in the product.</param>
        internal VisorMenuBendLife(IVisorMenuBendHost host, VisorMenuBendLatch latch, int root, Func<float, bool> gate)
        {
            _host = host;
            _latch = latch;
            _root = root;
            _gate = gate;
            Scopes = new VisorMenuBendScopes(host);
        }

        internal VisorMenuBendState State { get; private set; }

        /// <summary>What every piece checks before it bends, unbends or swaps.</summary>
        internal bool Bent => State == VisorMenuBendState.Bent;

        /// <summary>The cutter and the text hook mark their scopes here; the life marks its own direct re-mesh.</summary>
        internal VisorMenuBendScopes Scopes { get; }

        /// <summary>After the attachment's build: the latch check, then the attach request.</summary>
        internal void Begin()
        {
            if (_latch.StartsFaulted(_root, _host.Frame))
            {
                State = VisorMenuBendState.Faulted;
                return;
            }

            RequestAttach();
        }

        /// <summary>The one-shot layout element's <c>PostLayout</c>. A call after the life ended, or with no request live, does nothing.</summary>
        internal void Attach()
        {
            if (_ended || !_elementLive)
                return;
            _elementLive = false;
            if (State != VisorMenuBendState.Off)
                return;
            if (_restoreQueued || _latch.DeferredRoot == _root)
            {
                _waiting = true;
                return;
            }

            string step = "map";
            try
            {
                if (_host.ReadMap() != VisorMenuBendMapKind.Good || !GateOpen())
                {
                    _waiting = true;
                    return;
                }

                _applied = true;
                step = "patches";
                _host.EnsurePatches();
                step = "raycasters";
                _host.SwapRaycasters();
                step = "masks";
                _host.MasksOff();
                step = "native check";
                if (!_host.NativeClean())
                {
                    Fault(NativeStillSet);
                    return;
                }

                step = "adopt";
                _host.Adopt();
            }
            catch (Exception ex)
            {
                Fault(step + ": " + ex.Message);
                return;
            }

            if (State == VisorMenuBendState.Off)
            {
                State = VisorMenuBendState.Bent;
                _attachedOnce = true;
            }
        }

        /// <summary>
        /// The attachment's <c>willRenderCanvases</c> handler, after the place step. Returns at once after the life ended, inside
        /// itself (a nested canvas update), and while faulted; a waiting tick only reads the map and the scale.
        /// </summary>
        internal void Tick()
        {
            if (_ended || _ticking)
                return;
            _ticking = true;
            try
            {
                Settle();
            }
            finally
            {
                _ticking = false;
                if (_restoreQueued && Scopes.AtSafePoint)
                    Restore();
            }
        }

        private void Settle()
        {
            if (State == VisorMenuBendState.Faulted || (State == VisorMenuBendState.Off && (!_waiting || _restoreQueued)))
                return;

            string step = "map";
            try
            {
                VisorMenuBendMapKind map = _host.ReadMap();
                if (map == VisorMenuBendMapKind.Invalid && _attachedOnce)
                {
                    Fault("invalid map");
                    return;
                }

                if (State == VisorMenuBendState.Off)
                {
                    if (map == VisorMenuBendMapKind.Good && GateOpen())
                    {
                        _waiting = false;
                        RequestAttach();
                    }

                    return;
                }

                if (map == VisorMenuBendMapKind.Unavailable || !GateOpen())
                {
                    Pause();
                    return;
                }

                step = "identity walk";
                _host.Adopt();
                if (!Bent)
                    return;

                step = "re-mesh";
                Scopes.EnterDirect();
                try
                {
                    _host.Movers();
                }
                finally
                {
                    Scopes.ExitDirect();
                }

                if (!Bent)
                    return;

                step = "native check";
                if (!_host.NativeClean())
                    Fault(NativeStillSet);
            }
            catch (Exception ex)
            {
                Fault(step + ": " + ex.Message);
            }
        }

        /// <summary>
        /// A fault from any piece (cutter, text hook, raycaster, drag prefix) or from the life's own steps: Faulted and the latch
        /// first, one log line on the first fault, then the restore at once at a safe point or at the end of the tick. Nothing after
        /// the life ended.
        /// </summary>
        internal void Fault(string reason)
        {
            if (_ended)
                return;
            if (State != VisorMenuBendState.Faulted)
            {
                State = VisorMenuBendState.Faulted;
                _latch.Set(_root);
                _host.Log(FaultLine + reason);
            }

            if (!_restoring)
                RequestRestore();
        }

        /// <summary>
        /// The lifecycle restore, first in the attachment's <c>RestoreAll</c>: Bent becomes Off (Faulted stays), the latch records the
        /// dispose frame, and the restore runs unless one already ran. Later calls of every entry point do nothing.
        /// </summary>
        internal void Detach()
        {
            if (_ended)
                return;
            _ended = true;
            if (State == VisorMenuBendState.Bent)
                State = VisorMenuBendState.Off;
            _latch.Disposed(_root, _host.Frame);
            if (_restoring)
                return;
            if (!_applied || Scopes.AtSafePoint)
            {
                Restore();
                return;
            }

            _host.Log(ScopeRestoreLine);
            _restoreQueued = false;
            _applied = false;
            _restoring = true;
            Run(Step.EndInteractions);
            if (Scopes.InRaycast)
            {
                // RaycastAll is still walking the raycaster list: the swap waits; the masks come back now for the stock answers.
                _raycastersDeferred = true;
                Run(Step.MasksOn);
            }
            else
            {
                Run(Step.RaycastersBack);
            }

            Run(Step.HooksOff);
            _elementLive = false;
            _deferred = true;
            _latch.Defer(_root);
            Run(Step.DeferFlat);
            _restoring = false;
        }

        /// <summary>
        /// The host's one-shot handler: the latch's record of this root cleared, then restore steps 2 to 4 that a restore inside a scope
        /// left for after the canvas update, then step 5 when it came inside scope C.
        /// </summary>
        internal void RunDeferredRestore()
        {
            if (!_deferred)
                return;
            _deferred = false;
            _latch.DeferredRan(_root);
            _restoring = true;
            RestoreFlat();
            if (_raycastersDeferred)
            {
                _raycastersDeferred = false;
                Run(Step.RaycastersBack);
            }

            _restoring = false;
        }

        /// <summary>
        /// The bend raycaster is about to answer with the stock raycast (not Bent, or its own raycast threw). While a restore is
        /// queued, its step 2 runs now, once, so the menu's masks refuse a point they hide; it touches no raycaster list, so it may run
        /// inside scope C. The swap and the flat geometry still wait for the queued restore.
        /// </summary>
        internal void BeforeStockAnswer()
        {
            if (!_restoreQueued || _masksBack)
                return;
            _masksBack = true;
            Run(Step.MasksOn);
        }

        // The gate is read at attach and whenever the scale moved.
        private bool GateOpen()
        {
            float scale = _host.MenuScale;
            if (scale != _scale)
            {
                _scale = scale;
                _gateOpen = _gate(scale);
            }

            return _gateOpen;
        }

        private void RequestAttach()
        {
            _elementLive = true;
            try
            {
                _host.RequestAttach();
            }
            catch (Exception ex)
            {
                Fault("attach request: " + ex.Message);
            }
        }

        // A lifecycle restore that keeps the menu open: the map unavailable or the gate closed. No log, no latch.
        private void Pause()
        {
            State = VisorMenuBendState.Off;
            _waiting = true;
            RequestRestore();
        }

        private void RequestRestore()
        {
            if (!_applied && !_elementLive)
                return;
            if (Scopes.AtSafePoint)
                Restore();
            else
                _restoreQueued = true;
        }

        private void Restore()
        {
            _restoreQueued = false;
            _masksBack = false;
            if (_applied)
            {
                _applied = false;
                _restoring = true;
                Run(Step.EndInteractions);
                RestoreFlat();
                Run(Step.RaycastersBack);
                Run(Step.HooksOff);
                _restoring = false;
            }
            else if (_elementLive)
            {
                Run(Step.HooksOff);
            }

            _elementLive = false;
        }

        // Steps 2 to 4: native clip back before any flat upload; the uploads are the bend's own direct re-mesh.
        private void RestoreFlat()
        {
            Run(Step.MasksOn);
            Scopes.EnterDirect();
            try
            {
                Run(Step.GraphicsFlat);
                Run(Step.TextsFlat);
            }
            finally
            {
                Scopes.ExitDirect();
            }
        }

        private void Run(Step step)
        {
            try
            {
                switch (step)
                {
                    case Step.EndInteractions:
                        _host.EndInteractions();
                        break;
                    case Step.MasksOn:
                        _host.MasksOn();
                        break;
                    case Step.GraphicsFlat:
                        _host.GraphicsFlat();
                        break;
                    case Step.TextsFlat:
                        _host.TextsFlat();
                        break;
                    case Step.RaycastersBack:
                        _host.RaycastersBack();
                        break;
                    case Step.HooksOff:
                        _host.HooksOff();
                        break;
                    case Step.DeferFlat:
                        _host.ScheduleDeferredRestore();
                        break;
                }
            }
            catch (Exception ex)
            {
                if (_stepFailureLogged)
                    return;
                _stepFailureLogged = true;
                _host.Log(StepFailureLine + step + ": " + ex.Message);
            }
        }
    }
}
