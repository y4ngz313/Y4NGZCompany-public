using System;
using GameNetcodeStuff;
using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Core.Compat;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCompany.ShipSystems.Layout;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// Owns lifecycle and priority arbitration for the physical row.
    /// Observability is deliberately evaluated before any render/composition
    /// dirty state so an unseen row performs no recurring GPU work.
    ///
    /// #659 removed every content system this director used to run — page
    /// feeds, alert belts, the quota ceremony, the battery banner — because
    /// GeneralImprovements Better Monitors covers that ground. What survives
    /// is the one thing it does not: the travelling LANDING / TAKING OFF
    /// flight wipe, plus the external-takeover stand-down so Monitor Takeover
    /// can still claim the row.
    /// </summary>
    internal sealed class MonitorRowDirector
    {
        private const float MaxObservableDistance = 18f;
        private const int ConsecutiveBudgetViolationsBeforeDegrade = 3;

        // How long a construction pass keeps the guard's hands off the sample.
        // Building a flight-status page or a wipe tile costs multiple
        // milliseconds once and nothing afterwards, and the row's slow tick only
        // reaches it every third pass, so the window has to span a few passes
        // rather than exactly the one that did the work. Steady state is
        // unaffected: nothing marks construction while the row is just holding a
        // page (issue #448).
        private const float ConstructionExemptionSeconds = 3f;

        // First re-arm after a degrade. Each further degrade in the same session
        // doubles it up to the cap, so a row that is genuinely over budget backs
        // off instead of oscillating between live and static every minute.
        private const float DegradeReArmSecondsDefault = 60f;
        private const float DegradeReArmSecondsMax = 480f;
        private const float PageSweepSeconds = 0.45f;
        private const float TouchdownHoldSeconds = 3.5f;
        private const float AscentHoldSeconds = 4.5f;
        // Ring pixels per second. One belt period is 704px, so the composition
        // reads for about five seconds before the next copy of it arrives.
        private const float WipeTravelPixelsPerSecond = 140f;

        private readonly ShipCommandController _controller;
        private readonly MonitorWallFaceMap _faceMap;
        private readonly MonitorRowStrip _strip;
        private readonly MonitorRowSurface _surface;
        private readonly MonitorRowCardCache _cardCache;
        private readonly Plane[] _frustumPlanes = new Plane[6];

        private MonitorRowClaimant _rowOwner;
        private MonitorRowPageLayout _layout;
        private int _layoutGeneration = -1;
        private Texture2D _placeholderPage;
        private Texture _takeoverTexture;
        private MonitorRowCard _flightStatusPage;
        private MonitorRowCard _wipeTilePage;
        private bool _wipeBeltStarted;
        private float _flightStatusUntil;
        private ShipFlightPhase _flightStatusPhase;
        private bool _flightStatusRequested;
        private bool _flightStatusActive;
        private bool _flightStatusCompleted;
        private bool _powered = true;
        private bool _externalTakeoverActive;
        private bool _phaseDirty = true;
        private bool _stripPrimed;
        private bool _degraded;
        private bool _loggedUnavailable;
        private int _consecutiveBudgetViolations;

        // Degrade episode bookkeeping. _degradedAt/_degradeReArmSeconds time-box
        // the current episode; _degradeEpisodes escalates the next one.
        private float _degradedAt;
        private float _degradeReArmSeconds;
        private int _degradeEpisodes;
        private float _constructionExemptUntil;

        // What the recovery watch last saw. Deliberately separate from _phase:
        // that lives behind the observability and degrade gates, and recovery
        // has to observe a frozen row.
        private ShipFlightPhase _recoveryPhase = ShipFlightPhase.None;
        private int _recoveryFaceGeneration = -1;
        private bool _recoveryInShipPhase;
        private bool _recoveryWatchPrimed;
        private ShipFlightPhase _phase;
        private long _slowTickPasses;
        private long _unobservedPasses;

        internal MonitorRowDirector(
            ShipCommandController controller,
            MonitorWallFaceMap faceMap)
        {
            _controller = controller;
            _faceMap = faceMap;
            _strip = new MonitorRowStrip();
            _surface = new MonitorRowSurface(faceMap);
            _cardCache = new MonitorRowCardCache();
            UiThemeState.ThemeChanged += OnThemeChanged;
            ShipFlightState.PhaseChanged += OnFlightPhaseChanged;
        }

        internal bool IsReady => _surface.IsReady && _strip.Texture != null;
        internal bool IsDegraded => _degraded;

        internal void TickFrame()
        {
            if (!FeatureEnabled())
                return;
            if (!MonitorTopologyAvailable())
                return;
            if (!_powered && !_externalTakeoverActive)
                return;

            // The gate intentionally precedes Ensure(), dirty state, composition,
            // cache rendering, and offset mutation.
            if (!IsWallObservable())
            {
                _unobservedPasses++;
                return;
            }

            if (!EnsureRuntime())
                return;
            if (!_powered || _externalTakeoverActive)
                return;

            ReleaseExpiredHolds();

            if (!_degraded || _flightStatusRequested)
                _cardCache.RenderOneQueued();

            MonitorRowClaimant claimants = CollectClaimants();
            MonitorRowClaimant owner = MonitorRowClaims.Resolve(claimants);
            _rowOwner = owner;
            _surface.SetFlightRibbonVisible(owner == MonitorRowClaimant.FlightWipe && _flightStatusActive);

            if (MonitorRowDiagnostics.Enabled)
                MonitorRowDiagnostics.Transition("row owner", owner + " won, wanted by " + claimants);

            if (owner == MonitorRowClaimant.FlightWipe)
                TryActivateFlightStatus();

            if (owner == MonitorRowClaimant.ExternalTakeover || _degraded)
                return;

            // The wipe owns the row for the whole of descent and ascent, so it
            // is driven here rather than waiting on a phase poll.
            if (_flightStatusActive && _wipeTilePage != null)
            {
                TickWipe();
                return;
            }

            // Steady state is a held page; the only per-frame work is the
            // bounded sweep between two pages, which has to be allowed to land.
            if (_strip.TickSweep(Time.unscaledDeltaTime, PageSweepSeconds))
                _surface.SetScrollOffset(_strip.Offset);
        }

        internal void TickSlow()
        {
            _slowTickPasses++;
            if (!FeatureEnabled() || !MonitorTopologyAvailable())
                return;

            // Ahead of every gate below, including the degrade gate itself: the
            // frozen row is exactly the state this has to be able to leave, and
            // the watch is three field reads whether or not it is degraded.
            TickDegradeRecovery();
            if (!_powered && !_externalTakeoverActive)
                return;

            // Same ordering as TickFrame: nothing below this line may dirty or
            // render if the player cannot observe the wall.
            if (!IsWallObservable())
            {
                _unobservedPasses++;
                return;
            }

            if (!EnsureRuntime() || !_powered || _externalTakeoverActive || _degraded)
                return;

            UpdateFlightPhaseState();
        }

        private void UpdateFlightPhaseState()
        {
            StartOfRound round = StartOfRound.Instance;
            ShipFlightPhase nextPhase = ShipFlightState.Resolve(round);
            bool phaseChanged = nextPhase != _phase;
            if (!_phaseDirty && !phaseChanged)
                return;

            _phase = nextPhase;
            _phaseDirty = false;
            // Everything past this point is one-shot: the flight-status page and
            // wipe tile are construction cost, not the row's running cost.
            MarkConstructionCost();
            UpdateFlightStatus(nextPhase, phaseChanged);
        }

        internal void RecordSlowTickCost(double elapsedMilliseconds)
        {
            if (_degraded || !FeatureEnabled())
                return;

            // A pass that built something is not a sample of what the row costs
            // to run. Flight-status pages and wipe tiles are constructed once
            // per transition and are trivially multi-millisecond, which is
            // exactly the false positive that froze the row at the first ascent
            // (issue #448). Such passes are dropped from the series rather than
            // counted or used to clear the streak, so the guard still measures
            // three consecutive genuine steady-state overruns.
            if (Time.unscaledTime < _constructionExemptUntil)
                return;

            double budget = Math.Max(
                0.01d,
                TerminalUpgradesBootstrap.MonitorRowMaxFrameBudgetMs?.Value ?? 0.5f);
            if (elapsedMilliseconds <= budget)
            {
                _consecutiveBudgetViolations = 0;
                return;
            }

            _consecutiveBudgetViolations++;
            if (_consecutiveBudgetViolations < ConsecutiveBudgetViolationsBeforeDegrade)
                return;

            _degraded = true;
            _degradedAt = Time.unscaledTime;
            _degradeEpisodes++;
            _degradeReArmSeconds = NextReArmSeconds();
            _strip.DegradeToStatic();
            TerminalUpgradesBootstrap.Log.LogWarning(
                $"[LGUShipSystems.MonitorRow.Perf] Row exceeded {budget:0.###}ms for " +
                $"{_consecutiveBudgetViolations} consecutive passes; degraded to a static board. " +
                $"Re-arming in {_degradeReArmSeconds:0.#}s or at the next phase change.");
        }

        /// <summary>
        /// How long this degrade episode lasts before the row tries again.
        /// Doubling per episode is the anti-oscillation rule: a row that really
        /// is over budget degrades again immediately after each recovery, and
        /// each of those costs twice the quiet time of the last, so the pattern
        /// decays to almost-permanent instead of flickering.
        /// </summary>
        private float NextReArmSeconds()
        {
            float configured = Mathf.Clamp(
                TerminalUpgradesBootstrap.MonitorRowDegradeReArmSeconds?.Value ??
                    DegradeReArmSecondsDefault,
                5f,
                DegradeReArmSecondsMax);
            int doublings = Mathf.Clamp(_degradeEpisodes - 1, 0, 8);
            return Mathf.Min(configured * (1 << doublings), DegradeReArmSecondsMax);
        }

        /// <summary>
        /// Marks the current slow-tick pass as one that constructed something,
        /// exempting it and its immediate neighbours from the budget guard. Cost
        /// that only exists because content changed is not evidence that running
        /// the row is expensive.
        /// </summary>
        private void MarkConstructionCost()
        {
            _constructionExemptUntil = Time.unscaledTime + ConstructionExemptionSeconds;
        }

        /// <summary>
        /// The one path that runs while the row is frozen. Degradation is a
        /// guess about cost made from a sample that may not describe what the
        /// row is doing now, so every event that changes what it is doing —
        /// a flight-phase change, the ship phase resetting for a new run, or the
        /// wall being rebound under a new face-map generation — retires the
        /// guess. Failing that, the episode is time-boxed and re-arms on its own.
        /// </summary>
        private void TickDegradeRecovery()
        {
            ShipFlightPhase phase = ShipFlightState.Resolve(StartOfRound.Instance);
            bool inShipPhase = StartOfRound.Instance != null && StartOfRound.Instance.inShipPhase;
            int faceGeneration = _faceMap?.Generation ?? -1;

            if (!_recoveryWatchPrimed)
            {
                _recoveryPhase = phase;
                _recoveryInShipPhase = inShipPhase;
                _recoveryFaceGeneration = faceGeneration;
                _recoveryWatchPrimed = true;
                return;
            }

            bool phaseChanged = phase != _recoveryPhase;
            bool shipPhaseReset = inShipPhase && !_recoveryInShipPhase;
            bool faceMapRebound = faceGeneration != _recoveryFaceGeneration;
            _recoveryPhase = phase;
            _recoveryInShipPhase = inShipPhase;
            _recoveryFaceGeneration = faceGeneration;

            if (!_degraded)
                return;

            if (phaseChanged)
            {
                RecoverFromDegraded("flight phase changed to " + phase);
                return;
            }
            if (shipPhaseReset)
            {
                RecoverFromDegraded("ship phase reset");
                return;
            }
            if (faceMapRebound)
            {
                RecoverFromDegraded("face map rebound to generation " + faceGeneration);
                return;
            }

            float elapsed = Time.unscaledTime - _degradedAt;
            if (elapsed >= _degradeReArmSeconds)
                RecoverFromDegraded($"re-arm interval of {_degradeReArmSeconds:0.#}s elapsed");
        }

        /// <summary>
        /// Puts the row back on the live path. <see cref="MonitorRowStrip.DegradeToStatic"/>
        /// releases nothing, so recovery is the strip flag plus a re-prime: the
        /// director's ordinary Ensure/liveness path rebuilds the placeholder and
        /// layout on the next observed pass once <c>_degraded</c> is false, and
        /// dropping <c>_stripPrimed</c> is what makes it do so instead of
        /// resuming a composition frozen mid-sweep.
        /// </summary>
        private void RecoverFromDegraded(string reason)
        {
            if (!_degraded)
                return;

            _degraded = false;
            _consecutiveBudgetViolations = 0;
            _strip.ResumeFromStatic();
            _stripPrimed = false;
            _phaseDirty = true;
            // Everything the row rebuilds on the way back is construction cost.
            MarkConstructionCost();
            TerminalUpgradesBootstrap.Log.LogWarning(
                "[LGUShipSystems.MonitorRow.Perf] Row recovered from the static board after " +
                $"{Time.unscaledTime - _degradedAt:0.#}s ({reason}); episode {_degradeEpisodes}.");
        }

        internal void MarkFeedDirty()
        {
            _phaseDirty = true;
        }

        internal void SetPowered(bool powered)
        {
            _powered = powered;
            _surface.SetPowered(powered);
            if (powered)
                _phaseDirty = true;
        }

        internal void SetExternalTakeoverActive(bool active, Texture takeoverTexture)
        {
            _externalTakeoverActive = active;
            _takeoverTexture = active ? takeoverTexture : null;
            if (!active)
            {
                _surface.EndTakeover();
                _phaseDirty = true;
                return;
            }

            if (!FeatureEnabled() || takeoverTexture == null || !IsWallObservable())
                return;
            if (EnsureRuntime() && !_surface.BeginTakeover(takeoverTexture, out string detail))
            {
                TerminalUpgradesBootstrap.Log.LogWarning(
                    "[LGUShipSystems.MonitorRow] External takeover could not claim the row: " + detail + ".");
            }
        }

        internal void UpdateExternalTakeoverTexture(Texture takeoverTexture)
        {
            if (!_externalTakeoverActive || takeoverTexture == null)
                return;

            _takeoverTexture = takeoverTexture;
            _surface.UpdateTakeoverTexture(takeoverTexture);
        }

        internal bool OwnsRenderer(MeshRenderer renderer)
        {
            return _surface.OwnsRenderer(renderer);
        }

        internal string Describe()
        {
            return $"ready={IsReady}, powered={_powered}, takeover={_externalTakeoverActive}, " +
                $"observable={IsWallObservable()}, phase={_phase}, " +
                $"owner={_rowOwner}, flightStatus={_flightStatusActive}, " +
                $"degraded={_degraded}, degradeEpisodes={_degradeEpisodes}, " +
                $"reArmSeconds={_degradeReArmSeconds:0.#}, layout=[{_layout?.Signature ?? "none"}], " +
                $"slowTicks={_slowTickPasses}, unobserved={_unobservedPasses}, " +
                $"offsetWrites={_strip.OffsetWriteCount}, copies={_strip.CopyCount}, " +
                $"cardRenders={_cardCache.RenderCount}, faceMap=[{_faceMap?.Describe()}]";
        }

        internal void Destroy()
        {
            UiThemeState.ThemeChanged -= OnThemeChanged;
            ShipFlightState.PhaseChanged -= OnFlightPhaseChanged;
            _surface.Destroy();
            _strip.Destroy();
            _cardCache.Destroy();
            if (_placeholderPage != null) UnityEngine.Object.Destroy(_placeholderPage);
            _placeholderPage = null;
            _takeoverTexture = null;
            _flightStatusPage = null;
            _wipeTilePage = null;
            _wipeBeltStarted = false;
            _layout = null;
            _layoutGeneration = -1;
            _flightStatusPhase = ShipFlightPhase.None;
            _flightStatusUntil = 0f;
            _flightStatusRequested = false;
            _flightStatusActive = false;
            _flightStatusCompleted = false;
            _rowOwner = MonitorRowClaimant.None;
            _phase = ShipFlightPhase.None;
            _phaseDirty = true;
            // The degrade episode belongs to the runtime that just went away.
            // Its escalation does not carry into a freshly built row.
            _degraded = false;
            _consecutiveBudgetViolations = 0;
            _degradedAt = 0f;
            _degradeReArmSeconds = 0f;
            _degradeEpisodes = 0;
            _constructionExemptUntil = 0f;
            _recoveryWatchPrimed = false;
            _recoveryPhase = ShipFlightPhase.None;
            _recoveryFaceGeneration = -1;
            _recoveryInShipPhase = false;
        }

        private static MonitorRowScrollDirection ScrollDirection()
        {
            return TerminalUpgradesBootstrap.MonitorRowScrollDirection?.Value ??
                MonitorRowScrollDirection.LeftToRight;
        }

        /// <summary>
        /// Everything that wants the row this pass. Membership is deliberately
        /// separate from precedence: this method knows what is happening, and
        /// <see cref="MonitorRowClaims"/> knows what wins. After #659 only the
        /// external takeover and the flight wipe ever claim it.
        /// </summary>
        private MonitorRowClaimant CollectClaimants()
        {
            MonitorRowClaimant active = MonitorRowClaimant.None;
            if (_externalTakeoverActive)
                active |= MonitorRowClaimant.ExternalTakeover;
            if (_flightStatusRequested || _flightStatusActive)
                active |= MonitorRowClaimant.FlightWipe;
            return active;
        }

        private void ReleaseExpiredHolds()
        {
            if (_flightStatusActive &&
                _flightStatusUntil > 0f &&
                Time.unscaledTime >= _flightStatusUntil)
            {
                _flightStatusCompleted = true;
                EndFlightStatus(resetStrip: true);
            }
        }

        private bool EnsureRuntime()
        {
            RenderTexture previousTexture = _strip.Texture;
            if (!_strip.Ensure())
                return false;

            if (!ReferenceEquals(previousTexture, _strip.Texture))
            {
                // The trace's change detection describes the runtime that just
                // went away, so it is dropped with it rather than swallowing
                // the first pass on the new one.
                MonitorRowDiagnostics.Reset();
                _stripPrimed = false;
                _phaseDirty = true;
                if (_flightStatusPage != null && !_flightStatusCompleted)
                {
                    _flightStatusRequested = true;
                    _flightStatusActive = false;
                    // The ring went with the texture, so the belt has to be
                    // laid down again rather than resumed.
                    _wipeBeltStarted = false;
                }
                if (previousTexture != null)
                {
                    TerminalUpgradesBootstrap.Log.LogInfo(
                        "[LGUShipSystems.MonitorRow] Recreated row render texture after its native surface was lost.");
                }
            }

            if (_placeholderPage == null)
                _placeholderPage = CreatePlaceholderPage();

            if (!_surface.Ensure(_strip.Texture, 0f, out string detail))
            {
                if (!_loggedUnavailable)
                {
                    _loggedUnavailable = true;
                    TerminalUpgradesBootstrap.Log.LogWarning(
                        "[LGUShipSystems.MonitorRow] Row yielded or failed validation: " + detail + ".");
                }
                return false;
            }

            _loggedUnavailable = false;
            _surface.SetPowered(_powered);
            EnsureLayout();
            if (_layout == null)
                return false;

            if (!_stripPrimed)
            {
                _strip.Prime(_placeholderPage, ScrollDirection());
                _surface.SetScrollOffset(_strip.Offset);
                _stripPrimed = true;
            }

            if (_externalTakeoverActive && _takeoverTexture != null)
                _surface.BeginTakeover(_takeoverTexture, out _);
            return true;
        }

        /// <summary>
        /// Page geometry follows the claimed row. A topology change invalidates
        /// every cached page, because a page is only correct for the slots it
        /// was laid out against.
        /// </summary>
        private void EnsureLayout()
        {
            if (_layout != null && _layoutGeneration == _surface.LayoutGeneration)
                return;

            if (!_surface.TryBuildPageLayout(out MonitorRowPageLayout layout))
            {
                _layout = null;
                return;
            }

            bool changed = _layout == null ||
                !string.Equals(_layout.Signature, layout.Signature, StringComparison.Ordinal);
            _layout = layout;
            _layoutGeneration = _surface.LayoutGeneration;

            if (!changed)
                return;

            MarkConstructionCost();
            _cardCache.InvalidateAll();
            _flightStatusPage = null;
            _phaseDirty = true;
            TerminalUpgradesBootstrap.Log.LogInfo(
                "[LGUShipSystems.MonitorRow] Page layout bound to " + layout.FaceCount +
                " physical screens: " + layout.Signature + ".");
        }

        private void UpdateFlightStatus(ShipFlightPhase phase, bool phaseChanged)
        {
            if (phase == ShipFlightPhase.Landing || phase == ShipFlightPhase.Leaving)
            {
                if (phaseChanged)
                {
                    _flightStatusCompleted = false;
                    RequestFlightStatus(phase);
                }
                else if (!_flightStatusCompleted && !_flightStatusActive && !_flightStatusRequested)
                {
                    RequestFlightStatus(phase);
                }
                return;
            }

            if (phase == ShipFlightPhase.Landed)
            {
                // Touchdown: the LANDING belt holds a beat, then sweeps off.
                // There is no arrival page any more — GI's monitors carry the
                // steady-state content.
                if (_flightStatusActive)
                {
                    if (_flightStatusUntil <= 0f)
                        _flightStatusUntil = Time.unscaledTime + TouchdownHoldSeconds;
                }
                else if (_flightStatusRequested)
                {
                    _flightStatusCompleted = true;
                    EndFlightStatus(resetStrip: true);
                }
                return;
            }

            // Orbit: whatever the wipe was saying is over.
            _flightStatusCompleted = false;
            if (phaseChanged || _flightStatusActive || _flightStatusRequested)
                EndFlightStatus(resetStrip: true);
        }

        private void RequestFlightStatus(ShipFlightPhase phase)
        {
            if (_layout == null)
                return;

            bool preserveCurrentStatus = _flightStatusActive;
            _flightStatusPage = MonitorRowCard.CreateWipe(
                WipeHeadline(phase),
                MonitorRowStrip.VisibleWidthPixels,
                WipeStyle());
            _wipeTilePage = MonitorRowCard.CreateWipe(
                WipeHeadline(phase),
                MonitorRowStrip.BeltTileWidthPixels,
                WipeStyle());
            _flightStatusPhase = phase;
            _flightStatusUntil = 0f;
            _flightStatusRequested = true;
            _flightStatusActive = false;
            _wipeBeltStarted = false;
            _cardCache.Request(_flightStatusPage);
            _cardCache.Request(_wipeTilePage);

            if (!preserveCurrentStatus)
                ResetStripForIdle(sweepToPlaceholder: false);
        }

        private void TryActivateFlightStatus()
        {
            if (!_flightStatusRequested ||
                _flightStatusPage == null ||
                _externalTakeoverActive ||
                !_powered ||
                _degraded)
            {
                return;
            }

            Texture texture = _cardCache.Request(_flightStatusPage);
            if (texture == null)
                return;

            // Entering and leaving the wipe are both bounded sweeps. A pinned
            // replace would be a hard cut.
            if (!_strip.ShowPage(texture, ScrollDirection(), sweep: true))
                return;

            _surface.SetScrollOffset(_strip.Offset);
            _flightStatusRequested = false;
            _flightStatusActive = true;
            _surface.SetFlightRibbonVisible(true);
            _flightStatusUntil = _flightStatusPhase == ShipFlightPhase.Leaving
                ? Time.unscaledTime + AscentHoldSeconds
                : 0f; // Descent holds until the ship actually touches down.
            TerminalUpgradesBootstrap.Log.LogInfo(
                "[LGUShipSystems.MonitorRow] Showing travelling " +
                _flightStatusPhase.ToString().ToUpperInvariant() + " status.");
        }

        /// <summary>
        /// One sweep onto the wipe, then a belt that writes nothing but UV
        /// offsets. An endless loop is exactly the shape of change that can
        /// reintroduce the timer-driven repaint which dragged the ship from
        /// ~144fps to ~60 on 2026-07-22, so it deliberately runs on the same
        /// motion path a page sweep already uses.
        /// </summary>
        private void TickWipe()
        {
            if (_strip.IsSweeping)
            {
                if (_strip.TickSweep(Time.unscaledDeltaTime, PageSweepSeconds))
                    _surface.SetScrollOffset(_strip.Offset);
                return;
            }

            if (!_wipeBeltStarted)
            {
                Texture tile = _cardCache.Request(_wipeTilePage);
                if (tile == null)
                    return;

                if (!_strip.BeginBelt(tile, ScrollDirection()))
                {
                    // Fails closed onto the page already swept in rather than
                    // looping on a composition that would show its seam.
                    TerminalUpgradesBootstrap.Log.LogWarning(
                        "[LGUShipSystems.MonitorRow] Wipe belt could not tile the ring; " +
                        "holding the entry page instead.");
                    _wipeTilePage = null;
                    return;
                }
                _wipeBeltStarted = true;
            }

            if (_strip.TickBelt(Time.unscaledDeltaTime, WipeTravelPixelsPerSecond))
                _surface.SetScrollOffset(_strip.Offset);
        }

        private void EndFlightStatus(bool resetStrip)
        {
            _surface.SetFlightRibbonVisible(false);
            bool hadStatus = _flightStatusActive ||
                _flightStatusRequested ||
                _flightStatusPage != null;
            bool hadWipe = _wipeTilePage != null && _strip.IsBeltRunning;
            _flightStatusPage = null;
            _wipeTilePage = null;
            _wipeBeltStarted = false;
            _flightStatusPhase = ShipFlightPhase.None;
            _flightStatusUntil = 0f;
            _flightStatusRequested = false;
            _flightStatusActive = false;
            if (!resetStrip || !hadStatus)
                return;

            // Leaving the wipe is a transition as well: sweep back onto the
            // idle board instead of cutting to it.
            if (hadWipe &&
                _placeholderPage != null &&
                _strip.ExitBelt(_placeholderPage, ScrollDirection()))
            {
                _surface.SetScrollOffset(_strip.Offset);
                _stripPrimed = true;
                return;
            }

            ResetStripForIdle(sweepToPlaceholder: true);
        }

        private void ResetStripForIdle(bool sweepToPlaceholder)
        {
            if (_strip.Texture == null || _placeholderPage == null)
            {
                _stripPrimed = false;
                return;
            }

            _strip.ResetContent(_placeholderPage, ScrollDirection(), ShipUiTheme.MonitorBackground);
            _surface.SetScrollOffset(_strip.Offset);
            _stripPrimed = true;
        }

        private static string WipeHeadline(ShipFlightPhase phase)
        {
            return phase == ShipFlightPhase.Leaving
                ? "T A K I N G  O F F"
                : "L A N D I N G";
        }

        /// <summary>
        /// The landing and takeoff wipe keeps the amber hazard ribbon it shipped
        /// with, and takes its headline colour from the shared flight state.
        /// </summary>
        private static MonitorRowBeltStyle WipeStyle()
        {
            return MonitorRowBeltStyle.Hazard(
                MonitorRowBeltStyle.HazardAmber,
                MonitorRowBeltStyle.HazardGap,
                ShipFlightState.Accent);
        }

        private void OnThemeChanged(HudColorPreset preset)
        {
            RepaintEverything();
        }

        /// <summary>
        /// A page texture has its colour baked in, so a flight-state change
        /// invalidates every cached page exactly as a theme change does.
        /// </summary>
        private void OnFlightPhaseChanged(ShipFlightPhase phase)
        {
            // Before the repaint, not after: the repaint re-primes the strip,
            // and ResetContent deliberately preserves static mode, so a row that
            // is still degraded here would be repainted straight back into the
            // freeze (issue #448).
            RecoverFromDegraded("flight phase changed to " + phase);
            RepaintEverything();
        }

        private void RepaintEverything()
        {
            // Every page and tile below is rebuilt from scratch. That is
            // one-shot cost, not the cost of running the row.
            MarkConstructionCost();
            bool replayFlightStatus = !_flightStatusCompleted &&
                (_flightStatusActive || _flightStatusRequested) &&
                _flightStatusPhase != ShipFlightPhase.None;
            _cardCache.InvalidateAll();
            _flightStatusActive = false;
            _flightStatusRequested = replayFlightStatus;
            // Both wipe renders went with the cache, so the belt is laid down
            // again from the entry sweep rather than resumed mid-loop.
            _wipeBeltStarted = false;
            if (replayFlightStatus)
            {
                if (_flightStatusPage != null)
                    _cardCache.Request(_flightStatusPage);
                if (_wipeTilePage != null)
                    _cardCache.Request(_wipeTilePage);
            }
            else
            {
                _wipeTilePage = null;
            }
            _phaseDirty = true;

            if (_placeholderPage != null)
                UnityEngine.Object.Destroy(_placeholderPage);
            _placeholderPage = null;
            if (_strip.Texture == null)
            {
                _stripPrimed = false;
                return;
            }

            _placeholderPage = CreatePlaceholderPage();
            ResetStripForIdle(sweepToPlaceholder: !replayFlightStatus);
        }

        private bool IsWallObservable()
        {
            PlayerControllerB player =
                GameNetworkManager.Instance?.localPlayerController ??
                StartOfRound.Instance?.localPlayerController;
            if (player == null || player.isPlayerDead ||
                (!player.isInHangarShipRoom && !player.isInElevator))
            {
                return false;
            }

            Camera camera = player.gameplayCamera;
            if (camera == null || !camera.enabled)
                return false;

            Bounds bounds;
            if (_surface.UsesGeneralImprovementsMonitors)
            {
                if (_surface.IsReady)
                    bounds = _surface.WorldBounds;
                else if (!GeneralImprovementsMonitors.TryGetRibbonRowBounds(out bounds))
                    return false;
            }
            else
            {
                MeshRenderer wall = _faceMap?.SourceRenderer;
                if (wall == null)
                    return false;
                bounds = _surface.IsReady ? _surface.WorldBounds : wall.bounds;
            }

            if ((camera.transform.position - bounds.center).sqrMagnitude >
                MaxObservableDistance * MaxObservableDistance)
            {
                return false;
            }

            try
            {
                GeometryUtility.CalculateFrustumPlanes(camera, _frustumPlanes);
                return GeometryUtility.TestPlanesAABB(_frustumPlanes, bounds);
            }
            catch
            {
                return false;
            }
        }

        private bool MonitorTopologyAvailable()
        {
            if (_surface.UsesGeneralImprovementsMonitors)
                return true;
            return _faceMap != null && _faceMap.Ensure();
        }

        private static bool FeatureEnabled()
        {
            return TerminalUpgradesBootstrap.MonitorRowEnabled?.Value == true;
        }

        private static Texture2D CreatePlaceholderPage()
        {
            const int width = MonitorRowStrip.VisibleWidthPixels;
            const int height = MonitorRowStrip.HeightPixels;
            Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false)
            {
                name = "LGUShipSystems_MonitorRowPlaceholder",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            Color32 background = ShipUiTheme.MonitorBackground;
            Color32 faint = ShipUiTheme.UiAccentFaint;
            Color32[] pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                bool scanline = (y & 7) == 0;
                for (int x = 0; x < width; x++)
                    pixels[y * width + x] = scanline ? faint : background;
            }
            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return texture;
        }
    }
}
