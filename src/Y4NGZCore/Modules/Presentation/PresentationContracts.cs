using System;

namespace Y4NGZCore.Modules.Presentation
{
    /// <summary>
    /// Stable IDs for the display surfaces a feature can ask another feature to draw on.
    ///
    /// A surface ID names <em>where</em>, never <em>what</em> or <em>who</em>. It appears in
    /// logs and may be config-selectable, so renaming one is a compatibility break.
    ///
    /// <para><b>These are not leases.</b> This layer expresses "please show this here" and
    /// nothing about who holds a surface, who may pre-empt whom, or when the HUD is
    /// suppressed. Surface ownership and arbitration are a separate contract; nothing in this
    /// file may be read as granting or reserving a surface.</para>
    /// </summary>
    public static class PresentationSurfaces
    {
        /// <summary>The ship's large primary monitors — the vanilla camera-feed screens.</summary>
        public const string PrimaryMonitor = "monitor.primary";

        /// <summary>
        /// The auxiliary/external monitor slot that renders a supplied texture rather than a
        /// camera feed.
        /// </summary>
        public const string ExternalMonitor = "monitor.external";

        /// <summary>The scrolling status row above the monitor wall.</summary>
        public const string MonitorTicker = "monitor.ticker";

        /// <summary>Centre-screen gameplay alert layer.</summary>
        public const string CenterAlert = "hud.center_alert";

        /// <summary>Screen-edge gameplay alert layer.</summary>
        public const string EdgeAlert = "hud.edge_alert";
    }

    /// <summary>What a presentation provider did with a request.</summary>
    public enum PresentationOutcome
    {
        /// <summary>The content is now on screen.</summary>
        Presented = 0,

        /// <summary>
        /// There is nowhere to draw. Either no provider is registered for the capability — the
        /// presenting feature is not installed in this profile — or the provider has no such
        /// surface right now (the ship monitors have not spawned, the terminal is not in use).
        ///
        /// <b>This is the documented default for an absent provider and is never an error.</b>
        /// Callers must carry on without the presentation.
        /// </summary>
        NoSurface = 1,

        /// <summary>
        /// A provider exists and has the surface, but declined this request — malformed
        /// content, an unrecognized payload, or the surface is busy with something the provider
        /// will not interrupt. Retrying unchanged will be declined again.
        /// </summary>
        Rejected = 2
    }

    /// <summary>
    /// One thing to show on one surface.
    /// </summary>
    public readonly struct PresentationRequest
    {
        private readonly string _requestId;
        private readonly string _surfaceId;
        private readonly string _ownerId;
        private readonly string _text;

        /// <summary>
        /// Caller-chosen stable ID for this request, unique within the caller. Passed back to
        /// <see cref="IPresentationProvider.Dismiss"/> and reported in provider logs. A blank
        /// request ID makes the request undismissable, so <see cref="IsValid"/> rejects it.
        /// </summary>
        public string RequestId => _requestId ?? string.Empty;

        /// <summary>A <see cref="PresentationSurfaces"/> ID.</summary>
        public string SurfaceId => _surfaceId ?? string.Empty;

        /// <summary>
        /// Stable ID of the requesting module, e.g. a plugin GUID. Diagnostic only — it does
        /// <em>not</em> confer ownership of the surface.
        /// </summary>
        public string OwnerId => _ownerId ?? string.Empty;

        /// <summary>Text to display. May be empty when <see cref="Payload"/> carries the content.</summary>
        public string Text => _text ?? string.Empty;

        /// <summary>
        /// How long to hold the content before the provider clears it. Zero or less means
        /// "hold until dismissed", which obliges the caller to call
        /// <see cref="IPresentationProvider.Dismiss"/>.
        /// </summary>
        public readonly float DurationSeconds;

        /// <summary>
        /// Optional renderer-specific content — a <c>UnityEngine.Texture</c> for the external
        /// monitor is the motivating case.
        ///
        /// <para>Typed as <see cref="object"/> on purpose: the contract layer stays engine-free
        /// so the off-engine regression harnesses can execute it, and a provider that does not
        /// recognize the payload's runtime type must ignore the payload and present
        /// <see cref="Text"/> rather than reporting
        /// <see cref="PresentationOutcome.Rejected"/>.</para>
        /// </summary>
        public readonly object Payload;

        public PresentationRequest(
            string requestId,
            string surfaceId,
            string ownerId,
            string text,
            float durationSeconds = 0f,
            object payload = null)
        {
            _requestId = (requestId ?? string.Empty).Trim();
            _surfaceId = ModuleCapabilityRegistry.Normalize(surfaceId);
            _ownerId = (ownerId ?? string.Empty).Trim();
            _text = text ?? string.Empty;
            DurationSeconds = durationSeconds;
            Payload = payload;
        }

        /// <summary>
        /// False when the request could never be honoured or dismissed — a blank request ID, a
        /// blank surface ID, or no content of either kind.
        /// </summary>
        public bool IsValid =>
            RequestId.Length > 0
            && SurfaceId.Length > 0
            && (Text.Length > 0 || Payload != null);
    }

    /// <summary>
    /// Published by whichever assembly owns the ship's display surfaces, under
    /// <see cref="ModuleCapabilities.Presentation"/>.
    ///
    /// <para><b>Absent:</b> nothing is displayed. <see cref="PresentationBroker.Present"/>
    /// returns <see cref="PresentationOutcome.NoSurface"/> and
    /// <see cref="PresentationBroker.Dismiss"/> is a no-op. No caller needs a presence check,
    /// and no caller may treat the absence as a failure of its own operation — a reward is
    /// still granted when the ceremony that would have announced it cannot run.</para>
    /// </summary>
    public interface IPresentationProvider
    {
        /// <summary>
        /// Shows <paramref name="request"/>. Returns
        /// <see cref="PresentationOutcome.NoSurface"/> when the named surface does not exist
        /// right now, which is normal in orbit and before the ship has spawned.
        /// </summary>
        PresentationOutcome Present(PresentationRequest request);

        /// <summary>
        /// Clears whatever <paramref name="requestId"/> put on screen. Must be idempotent and
        /// must not throw for an unknown, already-expired, or already-dismissed ID.
        /// </summary>
        void Dismiss(string requestId);

        /// <summary>
        /// True while this provider is displaying something on <paramref name="surfaceId"/>.
        /// A read for diagnostics and for a caller deciding whether to bother asking — not a
        /// lock, and not a lease check.
        /// </summary>
        bool IsPresenting(string surfaceId);
    }

    /// <summary>
    /// Published by whichever assembly owns the ship terminal, under
    /// <see cref="ModuleCapabilities.TerminalSession"/>.
    ///
    /// <para><b>Scope is deliberately tiny.</b> The real terminal session is a multi-view
    /// interactive menu owned entirely by the terminal's assembly, and nothing outside it
    /// authors terminal pages. The one thing another assembly needs is what the local UI-theme
    /// bridge needs today: when the palette changes, ask "is a session on screen right now?"
    /// and, if so, "re-render it with the new colours". That is the whole contract. Begin/End,
    /// page DTOs and row callbacks are not modelled - no consumer exists for them, and a
    /// speculative page API would be unimplementable against the real menu.</para>
    ///
    /// <para><b>Absent:</b> <see cref="IsAnySessionActive"/> reads false through
    /// <see cref="PresentationBroker.IsAnyTerminalSessionActive"/>, and
    /// <see cref="PresentationBroker.RefreshActiveTerminalSession"/> is a no-op. Correct rather
    /// than merely safe: with no session owner installed there is no session on screen, so
    /// there is nothing to re-render and the vanilla terminal is already drawing itself.</para>
    ///
    /// <para>Client-local presentation. Nothing here replicates.</para>
    /// </summary>
    public interface ITerminalSessionCoordinator
    {
        /// <summary>
        /// True while any feature-authored session is on screen on this machine.
        ///
        /// Deliberately not scoped to a particular <c>Terminal</c> instance: the contract layer
        /// holds no engine types, and the owner already knows which terminal its session is on.
        /// A profile has one terminal in practice, so "any" and "this one" coincide.
        /// </summary>
        bool IsAnySessionActive { get; }

        /// <summary>
        /// Re-renders whatever session is currently on screen, picking up externally-changed
        /// presentation state such as a new palette. Must be a no-op - never a throw - when no
        /// session is active, so a caller may skip the <see cref="IsAnySessionActive"/> check.
        /// </summary>
        void RefreshActiveSession();

        /// <summary>
        /// True when a session is on screen <em>for this particular terminal</em>.
        ///
        /// <para><paramref name="terminal"/> is the engine's <c>Terminal</c> component, typed as
        /// <see cref="object"/> because this layer is plain BCL so the off-engine harnesses can
        /// execute it; the owner casts at its own boundary. An argument of an unexpected runtime
        /// type, or null, must read false rather than throw.</para>
        ///
        /// <para><b>Why this exists next to <see cref="IsAnySessionActive"/>.</b> The unscoped
        /// read is what a caller with no terminal in hand needs, and it coincides with this one
        /// in the single-terminal profile everyone actually runs. But a caller that <em>has</em>
        /// a specific terminal - a focus handler patched on <c>Terminal.BeginUsingTerminal</c> -
        /// is asking a narrower question, and answering the broader one silently themes the
        /// wrong terminal the moment a mod adds a second. Losing that scoping in translation is
        /// a real loss of information, so the contract carries both.</para>
        ///
        /// <para><b>Absent:</b> false.</para>
        /// </summary>
        bool IsSessionActiveFor(object terminal);

        /// <summary>
        /// The terminal a session is currently on screen for, or null when none is. The engine's
        /// <c>Terminal</c> component, typed as <see cref="object"/> for the reason on
        /// <see cref="IsSessionActiveFor"/>; the consumer casts back.
        ///
        /// <para>This is how a palette change re-themes the session's <em>own</em> terminal
        /// rather than an arbitrary one found by a scene search - which is what a
        /// <c>FindObjectOfType</c> fallback would do, and which is wrong for exactly the same
        /// reason.</para>
        ///
        /// <para><b>Absent:</b> null.</para>
        /// </summary>
        object ActiveSessionTerminal { get; }
    }

    /// <summary>
    /// Consumer-side facade for both presentation contracts. Every member has a defined answer
    /// with no provider registered, so callers never write the absence check themselves and a
    /// throwing provider can never propagate into gameplay code.
    /// </summary>
    public static class PresentationBroker
    {
        /// <summary>
        /// Sends <paramref name="request"/> to the registered
        /// <see cref="IPresentationProvider"/>. Returns
        /// <see cref="PresentationOutcome.NoSurface"/> when none is registered and
        /// <see cref="PresentationOutcome.Rejected"/> for an invalid request or a provider that
        /// threw.
        /// </summary>
        public static PresentationOutcome Present(PresentationRequest request)
        {
            if (!request.IsValid)
                return PresentationOutcome.Rejected;

            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.Presentation, out IPresentationProvider provider))
            {
                return PresentationOutcome.NoSurface;
            }

            try
            {
                return provider.Present(request);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "presentation.present",
                    $"[Presentation] Provider threw presenting '{request.RequestId}' on " +
                    $"'{request.SurfaceId}': {ex.GetType().Name}: {ex.Message}");
                return PresentationOutcome.Rejected;
            }
        }

        /// <summary>
        /// Dismisses <paramref name="requestId"/>. A no-op when no provider is registered, and
        /// safe to call for a request that already expired.
        /// </summary>
        public static void Dismiss(string requestId)
        {
            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.Presentation, out IPresentationProvider provider))
            {
                return;
            }

            try
            {
                provider.Dismiss(requestId);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "presentation.dismiss",
                    $"[Presentation] Provider threw dismissing '{requestId}': " +
                    $"{ex.GetType().Name}: {ex.Message}");
            }
        }

        /// <summary>
        /// True when a provider is registered and reports content on
        /// <paramref name="surfaceId"/>. False with no provider — nothing installed means
        /// nothing displayed.
        /// </summary>
        public static bool IsPresenting(string surfaceId)
        {
            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.Presentation, out IPresentationProvider provider))
            {
                return false;
            }

            try
            {
                return provider.IsPresenting(ModuleCapabilityRegistry.Normalize(surfaceId));
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "presentation.isPresenting",
                    $"[Presentation] Provider threw querying '{surfaceId}': " +
                    $"{ex.GetType().Name}: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// True while a feature-authored terminal session is on screen. False when no
        /// coordinator is registered - nothing installed means nothing on screen - and false
        /// when the coordinator threw.
        /// </summary>
        public static bool IsAnyTerminalSessionActive
        {
            get
            {
                if (!ModuleCapabilityRegistry.TryGet(
                        ModuleCapabilities.TerminalSession, out ITerminalSessionCoordinator coordinator))
                {
                    return false;
                }

                try
                {
                    return coordinator.IsAnySessionActive;
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.WarnOnce(
                        "terminal.isAnySessionActive",
                        "[Terminal] Coordinator threw querying session state: " +
                        $"{ex.GetType().Name}: {ex.Message}");
                    return false;
                }
            }
        }

        /// <summary>
        /// <see cref="ITerminalSessionCoordinator.IsSessionActiveFor"/>, or false when no
        /// coordinator is registered, <paramref name="terminal"/> is null, or the coordinator
        /// threw.
        /// </summary>
        public static bool IsTerminalSessionActiveFor(object terminal)
        {
            if (terminal == null)
                return false;

            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.TerminalSession, out ITerminalSessionCoordinator coordinator))
            {
                return false;
            }

            try
            {
                return coordinator.IsSessionActiveFor(terminal);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "terminal.isSessionActiveFor",
                    "[Terminal] Coordinator threw querying scoped session state: " +
                    $"{ex.GetType().Name}: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// <see cref="ITerminalSessionCoordinator.ActiveSessionTerminal"/>, or null when no
        /// coordinator is registered, none is on screen, or the coordinator threw.
        /// </summary>
        public static object ActiveTerminalSessionTerminal
        {
            get
            {
                if (!ModuleCapabilityRegistry.TryGet(
                        ModuleCapabilities.TerminalSession, out ITerminalSessionCoordinator coordinator))
                {
                    return null;
                }

                try
                {
                    return coordinator.ActiveSessionTerminal;
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.WarnOnce(
                        "terminal.activeSessionTerminal",
                        "[Terminal] Coordinator threw resolving the active session's terminal: " +
                        $"{ex.GetType().Name}: {ex.Message}");
                    return null;
                }
            }
        }

        /// <summary>
        /// Asks the coordinator to re-render whatever session is on screen. A no-op with no
        /// coordinator registered, and safe to call when no session is active.
        /// </summary>
        public static void RefreshActiveTerminalSession()
        {
            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.TerminalSession, out ITerminalSessionCoordinator coordinator))
            {
                return;
            }

            try
            {
                coordinator.RefreshActiveSession();
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "terminal.refreshActiveSession",
                    "[Terminal] Coordinator threw refreshing the active session: " +
                    $"{ex.GetType().Name}: {ex.Message}");
            }
        }
    }
}
