using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Escalations._Shared;
using Y4NGZCompany.Escalations.Congregation;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Power;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// Owns lifecycle and priority arbitration for the physical row.
    /// Observability is deliberately evaluated before any render/composition
    /// dirty state so an unseen row performs no recurring GPU work.
    ///
    /// Presentation model: the row rests on an aligned page whose columns are
    /// the physical screens, and changes page with one bounded sweep. It never
    /// rests on content that a bezel would cut in half.
    /// </summary>
    internal sealed class MonitorRowDirector
    {
        private const float MaxObservableDistance = 18f;
        private const int ConsecutiveBudgetViolationsBeforeDegrade = 3;

        // How long a construction pass keeps the guard's hands off the sample.
        // Building a feed, a flight-status page or a wipe tile costs multiple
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

        // The alert belts travel slower than the wipe. A wipe is a phase marker
        // the crew glance at and already know the meaning of; an alert belt
        // carries a sentence they have to read once, all the way through.
        private const float BeltTravelPixelsPerSecond = 110f;

        // How long the objective belt stays off the row between returns. Short
        // enough that a player who walks in mid-run learns the objective without
        // asking, long enough that the row is a board rather than a ticker.
        private const float ObjectiveBeltDwellSeconds = 45f;

        // The escalation reminder cadence, from Company#368.
        private const float EscalationBeltCadenceSeconds = 60f;

        // Letter-spaced to match the landing and takeoff wipe. A belt is read
        // sideways at a glance from across the ship, and one word spread across
        // the row reads at that distance where a tight one does not.
        private const string DangerHeadline = "D A N G E R";

        // Six variants is enough that three ring slots do not obviously repeat,
        // and few enough that the pool plus everything else the surface can hold
        // at once stays inside MonitorRowCardCache.MaxEntries.
        private const int SeraphimScramblePoolSize = 6;
        private const int SeraphimScrambleLines = 3;
        private const int SeraphimScrambleColumns = 24;

        // Every cycle is three texture copies and no render at all, so the rate
        // is bounded by what reads as churning rather than by what it costs.
        private const float SeraphimScrambleIntervalSeconds = 0.08f;

        // Fixed, so the pool is the same in the game and in the suite. Which
        // particular glyphs churn is not something anybody can read anyway.
        private const uint SeraphimScrambleSeed = 0x5E7A9411u;
        private const int ScrambleCycleWrap = 3600;
        private const string ScrambleSignature = "seraphim-scramble";

        private const int FaceTileWidthPixels = 256;

        // Known-safe fallbacks for the ceremony marquees: plain ASCII, so they
        // survive any font the sanitizer is asked to check against.
        private const string CeremonyTopFallbackText = "REWARDS * REWARDS";
        private const string CeremonyMiddleFallbackText = "AUTHORIZED - QUOTA MET";

        private readonly ShipSystemsController _controller;
        private readonly MonitorWallFaceMap _faceMap;
        private readonly MonitorRowStrip _strip;
        private readonly MonitorRowSurface _surface;
        private readonly MonitorRowCardCache _cardCache;
        private readonly MonitorRowMoonThumbnailCache _thumbnailCache;
        private readonly OrbitFeed _orbitFeed;
        private readonly LandedFeed _landedFeed;
        private readonly AscentFeed _ascentFeed;
        private readonly Plane[] _frustumPlanes = new Plane[6];

        /// <summary>
        /// Where each belt was in its travel when it lost the row. A suppressed
        /// belt resumes from here rather than restarting, which is the
        /// difference between an interruption and a glitch, and is how the
        /// battery-critical banner has always treated the wipe beneath it.
        /// </summary>
        private readonly Dictionary<MonitorRowClaimant, MonitorRowBeltTravel> _beltTravel =
            new Dictionary<MonitorRowClaimant, MonitorRowBeltTravel>();

        /// <summary>
        /// The renders and the travel each belt is part-way through. Belts are
        /// run from this table rather than from a branch each, because the four
        /// of them differ only in what makes them want the row, what they say,
        /// and whether they run one pass or hold it — which is data, and was
        /// nested conditionals in <c>TickFrame</c> until Company#364.
        /// </summary>
        private readonly Dictionary<MonitorRowClaimant, BeltState> _belts =
            new Dictionary<MonitorRowClaimant, BeltState>();

        private readonly MonitorRowObjectiveWatch _objectiveWatch = new MonitorRowObjectiveWatch();
        private readonly MonitorRowEscalationWatch _escalationWatch = new MonitorRowEscalationWatch();

        private MonitorRowClaimant _rowOwner;
        private MonitorRowClaimant _activeBelt;
        private string _objectiveHeadline = string.Empty;
        private bool _objectiveBeltRequested;
        private float _objectiveBeltNextAt;
        private ShipFlightPhase _objectivePhase = ShipFlightPhase.None;
        private bool _dangerBeltActive;
        private bool _escalationBeltRequested;
        private string _escalationTitle = string.Empty;
        private bool _seraphimBeltActive;
        private string[] _scrambleCompositions;
        private int _scrambleCycle;
        private float _nextScrambleAt;

        /// <summary>
        /// Reused every belt frame so placing the ring's tiles allocates
        /// nothing. It holds one entry per ring slot and never more.
        /// </summary>
        private readonly List<Texture> _beltTiles = new List<Texture>(4);

        private MonitorRowPageLayout _layout;
        private MonitorRowPageLayout _faceLayout;
        private int _layoutGeneration = -1;
        private Texture2D _placeholderPage;
        private Texture _takeoverTexture;
        private MonitorRowCard _batteryCriticalPage;
        private MonitorRowCard _flightStatusPage;
        private MonitorRowCard _wipeTilePage;
        private bool _wipeBeltStarted;
        private MonitorRowCard _presentationRowPage;
        private MonitorRowCard _presentationFacePage;

        // The ceremony ribbons: two wrap-repeat tiles the marquees sample.
        // The wrap RTs are copies of the cached tile renders, so a cache
        // eviction cannot pull the texture out from under a live binding.
        private MonitorRowCard _ceremonyTopTile;
        private MonitorRowCard _ceremonyMiddleTile;
        private RenderTexture _ceremonyTopWrapTexture;
        private RenderTexture _ceremonyMiddleWrapTexture;
        private Texture _ceremonyTopCopiedFrom;
        private Texture _ceremonyMiddleCopiedFrom;
        private float _ceremonyTopOffset;
        private float _ceremonyMiddleOffset;
        private bool _ceremonyBannerBound;
        private float _batteryBannerUntil;
        private float _flightStatusUntil;
        private float _nextPageAt;
        private ShipFlightPhase _flightStatusPhase;
        private bool _batteryBannerRequested;
        private bool _flightStatusRequested;
        private bool _flightStatusActive;
        private bool _flightStatusCompleted;
        private bool _presentationRequested;
        private bool _presentationActive;
        private bool _powered = true;
        private bool _externalTakeoverActive;
        private bool _feedDirty = true;
        private bool _feedActive;
        private bool _stripPrimed;
        private bool _loggedBannerFailure;
        private bool _degraded;
        private bool _loggedUnavailable;
        private int _consecutiveBudgetViolations;

        // Degrade episode bookkeeping. _degradedAt/_degradeReArmSeconds time-box
        // the current episode; _degradeEpisodes escalates the next one.
        private float _degradedAt;
        private float _degradeReArmSeconds;
        private int _degradeEpisodes;
        private float _constructionExemptUntil;

        // What the recovery watch last saw. Both are deliberately separate from
        // _feedPhase and _layoutGeneration: those live behind the observability
        // and degrade gates, and recovery has to observe a frozen row.
        private ShipFlightPhase _recoveryPhase = ShipFlightPhase.None;
        private int _recoveryFaceGeneration = -1;
        private bool _recoveryInShipPhase;
        private bool _recoveryWatchPrimed;
        private int _presentationQuota;
        private int _lastFeedStateToken = int.MinValue;
        private ShipFlightPhase _feedPhase;
        private Terminal _terminal;
        private long _slowTickPasses;
        private long _unobservedPasses;

        internal MonitorRowDirector(
            ShipSystemsController controller,
            MonitorWallFaceMap faceMap)
        {
            _controller = controller;
            _faceMap = faceMap;
            _strip = new MonitorRowStrip();
            _surface = new MonitorRowSurface(faceMap);
            _cardCache = new MonitorRowCardCache();
            _thumbnailCache = new MonitorRowMoonThumbnailCache();
            _orbitFeed = new OrbitFeed();
            _landedFeed = new LandedFeed();
            _ascentFeed = new AscentFeed();
            UiTheme.ThemeChanged += OnThemeChanged;
            ShipFlightState.PhaseChanged += OnFlightPhaseChanged;
        }

        internal bool IsReady => _surface.IsReady && _strip.Texture != null;
        internal bool IsDegraded => _degraded;
        internal bool IsQuotaPresentationActive => _presentationActive || _presentationRequested;

        /// <summary>
        /// One physical screen's worth of the Company broadcast, for the other
        /// claim-owned faces that join the quota presentation.
        /// </summary>
        internal Texture QuotaPresentationFaceTexture { get; private set; }

        /// <summary>
        /// The middle-row ceremony marquee, published in place of
        /// <see cref="QuotaPresentationFaceTexture"/> while the ceremony is
        /// live. Default (null texture) whenever the ribbon is not ready, in
        /// which case consumers keep the static broadcast face.
        /// </summary>
        internal MonitorRowCeremonyRibbon CeremonyRibbon { get; private set; }

        internal void TickFrame()
        {
            if (!FeatureEnabled())
                return;
            if (_faceMap == null || !_faceMap.Ensure())
                return;
            if (!_powered && !_externalTakeoverActive)
                return;

            // The gate intentionally precedes Ensure(), feedDirty, composition,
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

            // Keep runtime rendering limited to the UI-only card rig. Rendering
            // arbitrary planet prefabs required a second HDRP camera and a live
            // directional light; that state escaped the thumbnail target and
            // could white out the gameplay camera when this observed path ran.
            if (!_degraded ||
                _batteryBannerRequested ||
                _flightStatusRequested ||
                _presentationRequested)
            {
                _cardCache.RenderOneQueued();
            }

            // Who owns the row is one tested function rather than the shape of
            // the conditionals below it. Nine things can want it, and the order
            // between them is not derivable from reading this method.
            MonitorRowClaimant claimants = CollectClaimants();
            MonitorRowClaimant owner = MonitorRowClaims.Resolve(claimants);
            _rowOwner = owner;

            // Both halves matter: the winner alone cannot tell a belt that was
            // outranked from one that never claimed at all.
            if (MonitorRowDiagnostics.Enabled)
                MonitorRowDiagnostics.Transition("row owner", owner + " won, wanted by " + claimants);

            // A belt losing the row is three different things.
            //
            // One that still wants it has been outranked, and is parked with its
            // travel so it picks up mid-composition when it wins the row back.
            //
            // One that is finished and is handing over to another belt just
            // stops. The incoming belt lays its own tiles over the whole ring on
            // the same frame, so sweeping onto a page in between would put a
            // page on screen that nothing asked for — which is exactly what the
            // scramble ending and giving THE CONGREGATION back its belt does.
            //
            // One that is finished with nothing travelling behind it is swept
            // off, because otherwise its last frame stays frozen on the row
            // until something else happens to paint over it.
            if (_activeBelt != MonitorRowClaimant.None && owner != _activeBelt)
            {
                if ((claimants & _activeBelt) != 0)
                    SuppressBelt(_activeBelt);
                else if (MonitorRowClaims.IsBelt(owner))
                    EndBelt(_activeBelt);
                else
                    RetireBelt(_activeBelt);
                _activeBelt = MonitorRowClaimant.None;
            }

            // Always attempted, even when the row is owned by something above
            // it: the presentation publishes a single-face broadcast that the
            // fuel screen adopts whether or not the row itself is showing it.
            TryActivateQuotaPresentation();
            if (owner == MonitorRowClaimant.BatteryBanner)
                TryActivateBatteryBanner();
            else if (owner == MonitorRowClaimant.FlightWipe)
                TryActivateFlightStatus();

            // Behind the observability and power gates above on purpose: the
            // marquee only travels while somebody can see the wall, exactly as
            // every other motion on this row does.
            TickCeremonyRibbons();

            if (owner == MonitorRowClaimant.ExternalTakeover ||
                owner == MonitorRowClaimant.QuotaPresentation ||
                owner == MonitorRowClaimant.BatteryBanner ||
                _degraded)
            {
                return;
            }

            // Belts run above the wipe because three of the four outrank it:
            // DANGER, Seraphim and an escalation describe something happening to
            // the ship, which matters more than what the ship is doing. The
            // objective belt is below the wipe and only reaches here once the
            // transition is over.
            if (MonitorRowClaims.IsBelt(owner))
            {
                TickBelt(owner);
                return;
            }

            // The wipe owns the row for the whole of descent and ascent, so it
            // is driven here rather than waiting on the feed.
            if (_flightStatusActive && _wipeTilePage != null)
            {
                TickWipe();
                return;
            }

            // Touchdown arrives by sweeping out of the wipe, so a flight-status
            // page still in flight has to be allowed to land. Only one already
            // at rest holds the row without any per-frame work.
            if (_flightStatusActive && _strip.IsSweeping)
            {
                if (_strip.TickSweep(Time.unscaledDeltaTime, PageSweepSeconds))
                    _surface.SetScrollOffset(_strip.Offset);
                return;
            }

            if (_flightStatusRequested || _flightStatusActive)
                return;

            // Steady state is a held, aligned page. The only per-frame work is
            // the bounded sweep between two pages, which has to be allowed to
            // land even before the feed has rebuilt or leaving the wipe would
            // stall part-way across the row.
            if (_strip.TickSweep(Time.unscaledDeltaTime, PageSweepSeconds))
            {
                _surface.SetScrollOffset(_strip.Offset);
                if (!_strip.IsSweeping)
                    _nextPageAt = Time.unscaledTime + DwellSeconds();
            }
        }

        internal void TickSlow()
        {
            _slowTickPasses++;
            if (!FeatureEnabled() || _faceMap == null || !_faceMap.Ensure())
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

            UpdateFeedState();
            UpdateAlertBelts();

            // The rotation only advances when the pages actually own the row.
            // Anything above them is holding it, and sweeping a page in
            // underneath would take the row off whatever that is — which, for a
            // belt, would also erase the ring it is travelling on.
            if (MonitorRowClaims.Resolve(CollectClaimants()) != MonitorRowClaimant.Pages ||
                _strip.IsSweeping)
            {
                return;
            }

            if (Time.unscaledTime < _nextPageAt)
                return;

            if (!TryGetFeedPage(out Texture next))
                return;

            if (_strip.ShowPage(next, ScrollDirection(), sweep: true))
                _surface.SetScrollOffset(_strip.Offset);
        }

        /// <summary>
        /// What the surface alert belts want, polled here rather than in
        /// <see cref="CollectClaimants"/>. Neither answer is cheap enough to ask
        /// every frame — <c>HasActiveBatterySabotage</c> walks the spawned enemy
        /// list — and neither can change faster than a crew can read a belt.
        ///
        /// The objective belt is not resolved here: its chime has to fire while
        /// the row is unobserved, and this method sits behind that gate.
        /// </summary>
        private void UpdateAlertBelts()
        {
            if (_feedPhase != ShipFlightPhase.Landed)
            {
                _dangerBeltActive = false;
                _seraphimBeltActive = false;
                _escalationBeltRequested = false;
                _escalationTitle = string.Empty;
                _escalationWatch.Reset();
                return;
            }

            // The pool has to exist before the belt can claim the row, and it
            // cannot be built until the font is resolvable. Failing closed here
            // means a summon during loading shows nothing rather than a row of
            // boxes, and the belt starts a tick later.
            _seraphimBeltActive =
                CongregationEscalationState.HasSpawnedSeraphim &&
                EnsureScrambleCompositions();

            // Already means "a masked, mimic or Bundy is at the battery", and it
            // goes true well before the battery actually breaks. The
            // battery-critical page and banner still fire on the break itself,
            // above this belt, which is the sequence rather than a duplicate.
            _dangerBeltActive = BatterySabotageDirector.HasActiveBatterySabotage;

            string title = MoonEscalationState.HasActiveEscalation
                ? MoonEscalationState.ActiveTitle ?? string.Empty
                : string.Empty;
            if (_escalationWatch.Observe(title, Time.unscaledTime, EscalationBeltCadenceSeconds))
                _escalationBeltRequested = true;

            _escalationTitle = _escalationWatch.Title;
            if (_escalationTitle.Length == 0)
                _escalationBeltRequested = false;
        }

        /// <summary>
        /// Composes the scramble pool once. Everything expensive about the
        /// Seraphim belt happens here and never again: six compositions, six
        /// renders, and after that the belt is texture copies and UV offsets for
        /// as long as it runs.
        ///
        /// The alphabet is narrowed to what the row's font reports it can draw,
        /// rather than asserted to be safe. A missing glyph renders as a box,
        /// and a row of boxes is a bug report rather than an effect.
        /// </summary>
        private bool EnsureScrambleCompositions()
        {
            if (_scrambleCompositions != null)
                return true;

            TMP_FontAsset font = ShipPowerDisplay.ResolveVanillaFont();
            if (font == null)
                return false;

            string alphabet = MonitorRowScramble.RestrictTo(
                MonitorRowScramble.CandidateAlphabet,
                character => font.HasCharacter(character));

            string[] compositions = new string[SeraphimScramblePoolSize];
            for (int i = 0; i < compositions.Length; i++)
            {
                compositions[i] = MonitorRowScramble.Compose(
                    alphabet,
                    SeraphimScrambleSeed + (uint)i * 2654435761u,
                    SeraphimScrambleLines,
                    SeraphimScrambleColumns);
            }

            _scrambleCompositions = compositions;
            MarkConstructionCost();
            ShipSystemsBootstrap.Log.LogInfo(
                "[LGUShipSystems.MonitorRow] Seraphim scramble alphabet resolved against " +
                font.name + " to " + alphabet.Length + " of " +
                MonitorRowScramble.CandidateAlphabet.Length + " candidates: " + alphabet);
            return true;
        }

        /// <summary>
        /// The next page of whichever feed the current phase owns. Shared with
        /// the belts, which hand the row back to exactly this rotation.
        /// </summary>
        private bool TryGetFeedPage(out Texture texture)
        {
            texture = null;
            if (!_feedActive)
                return false;

            switch (_feedPhase)
            {
                case ShipFlightPhase.Orbit:
                    return _orbitFeed.TryGetNextReady(_cardCache, out texture);
                case ShipFlightPhase.Leaving:
                    return _ascentFeed.TryGetNextReady(_cardCache, out texture);
                default:
                    return _landedFeed.TryGetNextReady(_cardCache, out texture);
            }
        }

        /// <summary>
        /// Objectives are watched outside the observability gate the rest of the
        /// row lives behind, and this is the one thing in the director that is.
        /// The belt only matters when somebody is looking at the wall, but the
        /// chime has to reach the crew member who just finished the objective,
        /// and that player is nearly always inside the facility with the row
        /// unobserved and its slow tick returning early. Gating the chime on the
        /// wall being visible would mean it only ever played for people who did
        /// not do the work.
        ///
        /// It is deliberately cheap: one objective read while landed, on the
        /// row's existing slow-tick slot, and nothing at all anywhere else.
        /// </summary>
        internal void TickObjectives()
        {
            if (!FeatureEnabled())
                return;

            ShipFlightPhase phase = ShipFlightState.Resolve(StartOfRound.Instance);
            bool phaseChanged = phase != _objectivePhase;
            _objectivePhase = phase;

            if (phase != ShipFlightPhase.Landed)
            {
                // Objectives belong to the moon the ship is standing on. Dropping
                // the baseline is what primes the next landing rather than
                // comparing one moon's objectives against another's.
                _objectiveWatch.Reset();
                _objectiveHeadline = string.Empty;
                _objectiveBeltRequested = false;
                _objectiveBeltNextAt = 0f;
                return;
            }

            _controller?.PrewarmObjectiveChime();

            MonitorRowObjectiveChange change = _objectiveWatch.Observe(ReadObjectives());
            _objectiveHeadline = change.Headline;
            if (change.Completed)
                _controller?.PlayObjectiveChime();

            // Touchdown owes one pass, an objective changing owes another, and
            // the dwell owes one periodically. All three are the same request.
            if (phaseChanged || change.HeadlineChanged || Time.unscaledTime >= _objectiveBeltNextAt)
                _objectiveBeltRequested = true;
        }

        private static List<MonitorRowObjective> ReadObjectives()
        {
            List<MoonContractObjective> source = MoonEscalationState.GetActiveObjectives();
            if (source == null || source.Count == 0)
                source = MoonContractState.GetCurrentObjectives();

            List<MonitorRowObjective> objectives =
                new List<MonitorRowObjective>(source != null ? source.Count : 0);
            if (source == null)
                return objectives;

            for (int i = 0; i < source.Count; i++)
            {
                MoonContractObjective objective = source[i];
                objectives.Add(new MonitorRowObjective(
                    objective.Text,
                    objective.Complete,
                    objective.Total,
                    objective.Failed));
            }
            return objectives;
        }

        internal void RecordSlowTickCost(double elapsedMilliseconds)
        {
            if (_degraded || !FeatureEnabled())
                return;

            // A pass that built something is not a sample of what the row costs
            // to run. Feeds, flight-status pages and wipe tiles are constructed
            // once per transition and are trivially multi-millisecond, which is
            // exactly the false positive that froze the row at the first ascent
            // (issue #448). Such passes are dropped from the series rather than
            // counted or used to clear the streak, so the guard still measures
            // three consecutive genuine steady-state overruns.
            //
            // The budget itself stays at 0.5ms: steady state is a held page or a
            // bounded sweep — a handful of offset writes — and lands well under
            // it, so with construction excluded the remaining headroom is real
            // rather than an allowance for one-shot work.
            if (Time.unscaledTime < _constructionExemptUntil)
                return;

            double budget = Math.Max(
                0.01d,
                ShipSystemsBootstrap.MonitorRowMaxFrameBudgetMs?.Value ?? 0.5f);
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
            ShipSystemsBootstrap.Log.LogWarning(
                $"[LGUShipSystems.MonitorRow.Perf] Row exceeded {budget:0.###}ms for " +
                $"{_consecutiveBudgetViolations} consecutive passes; degraded to a static board. " +
                $"Re-arming in {_degradeReArmSeconds:0.#}s or at the next phase change.");
        }

        /// <summary>
        /// How long this degrade episode lasts before the row tries again.
        /// Doubling per episode is the anti-oscillation rule: a row that really
        /// is over budget degrades again immediately after each recovery, and
        /// each of those costs twice the quiet time of the last, so the pattern
        /// decays to almost-permanent instead of flickering. A row that was only
        /// caught by a one-off spike recovers on the first interval and never
        /// escalates, because the episode counter only advances on a degrade.
        /// </summary>
        private float NextReArmSeconds()
        {
            float configured = Mathf.Clamp(
                ShipSystemsBootstrap.MonitorRowDegradeReArmSeconds?.Value ??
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
        /// director's ordinary Ensure/liveness path rebuilds the placeholder,
        /// layout and feed on the next observed pass once <c>_degraded</c> is
        /// false, and dropping <c>_stripPrimed</c> is what makes it do so
        /// instead of resuming a composition frozen mid-sweep.
        /// </summary>
        private void RecoverFromDegraded(string reason)
        {
            if (!_degraded)
                return;

            _degraded = false;
            _consecutiveBudgetViolations = 0;
            _strip.ResumeFromStatic();
            _stripPrimed = false;
            _feedDirty = true;
            _lastFeedStateToken = int.MinValue;
            _nextPageAt = 0f;
            // Everything the row rebuilds on the way back is construction cost.
            MarkConstructionCost();
            ShipSystemsBootstrap.Log.LogWarning(
                "[LGUShipSystems.MonitorRow.Perf] Row recovered from the static board after " +
                $"{Time.unscaledTime - _degradedAt:0.#}s ({reason}); episode {_degradeEpisodes}.");
        }

        internal void MarkFeedDirty()
        {
            _feedDirty = true;
        }

        internal void ShowBatteryCriticalBanner()
        {
            _batteryBannerUntil = Time.unscaledTime + 7f;
            _batteryBannerRequested = true;
            EnsureBatteryCriticalPage();
            _loggedBannerFailure = false;
            MarkConstructionCost();

            // This page is prewarmed when the row binds, so the normal path is
            // a same-frame material handoff beside the alarm sound and popup.
            if (FeatureEnabled() && IsWallObservable() && EnsureRuntime())
                TryActivateBatteryBanner();
        }

        /// <summary>
        /// Holds the whole row on the Company broadcast for the duration of a
        /// quota reward. Nothing below this priority resumes until release.
        /// </summary>
        internal void SetQuotaPresentationActive(bool active, int quota)
        {
            if (!active)
            {
                if (_presentationActive)
                    _surface.EndBanner();
                _presentationActive = false;
                _presentationRequested = false;
                _presentationRowPage = null;
                _presentationFacePage = null;
                QuotaPresentationFaceTexture = null;
                ClearCeremonyRibbons(destroyWrapTextures: true);
                _feedDirty = true;
                _nextPageAt = 0f;
                return;
            }

            _presentationRequested = true;
            _presentationRowPage = null;
            _presentationFacePage = null;
            _presentationQuota = quota;
            _loggedBannerFailure = false;
            MarkConstructionCost();
            if (FeatureEnabled() && IsWallObservable() && EnsureRuntime())
            {
                _cardCache.RenderOneQueued();
                TryActivateQuotaPresentation();
            }
        }

        internal void SetPowered(bool powered)
        {
            _powered = powered;
            _surface.SetPowered(powered);
            if (powered)
            {
                _feedDirty = true;
                return;
            }

            // Losing the battery takes the ship's power with it, and the row
            // goes dark through the surface's own gate. Every belt ends there
            // rather than being parked behind it: by the time power is back the
            // saboteur has either succeeded or been driven off, so a belt
            // resumed from here would be warning about a settled moment.
            ClearBelts();
        }

        internal void SetExternalTakeoverActive(bool active, Texture takeoverTexture)
        {
            _externalTakeoverActive = active;
            _takeoverTexture = active ? takeoverTexture : null;
            if (!active)
            {
                _surface.EndTakeover();
                _feedDirty = true;
                return;
            }

            if (!FeatureEnabled() || takeoverTexture == null || !IsWallObservable())
                return;
            if (EnsureRuntime() && !_surface.BeginTakeover(takeoverTexture, out string detail))
            {
                ShipSystemsBootstrap.Log.LogWarning(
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
                $"observable={IsWallObservable()}, phase={_feedPhase}, feedActive={_feedActive}, " +
                $"owner={_rowOwner}, activeBelt={_activeBelt}, suspendedBelts={_beltTravel.Count}, " +
                $"banner={_batteryBannerRequested}, presentation={_presentationActive}, " +
                $"degraded={_degraded}, degradeEpisodes={_degradeEpisodes}, " +
                $"reArmSeconds={_degradeReArmSeconds:0.#}, layout=[{_layout?.Signature ?? "none"}], " +
                $"slowTicks={_slowTickPasses}, unobserved={_unobservedPasses}, " +
                $"offsetWrites={_strip.OffsetWriteCount}, copies={_strip.CopyCount}, " +
                $"cardRenders={_cardCache.RenderCount}, " +
                $"thumbnailRenders={_thumbnailCache.RenderCount}, faceMap=[{_faceMap?.Describe()}]";
        }

        internal void Destroy()
        {
            UiTheme.ThemeChanged -= OnThemeChanged;
            ShipFlightState.PhaseChanged -= OnFlightPhaseChanged;
            _surface.Destroy();
            _strip.Destroy();
            _cardCache.Destroy();
            _thumbnailCache.Destroy();
            MonitorRowGlyphs.DestroyAll();
            if (_placeholderPage != null) UnityEngine.Object.Destroy(_placeholderPage);
            _placeholderPage = null;
            _takeoverTexture = null;
            _batteryCriticalPage = null;
            _flightStatusPage = null;
            _wipeTilePage = null;
            _wipeBeltStarted = false;
            _presentationRowPage = null;
            _presentationFacePage = null;
            QuotaPresentationFaceTexture = null;
            ClearCeremonyRibbons(destroyWrapTextures: true);
            _layout = null;
            _faceLayout = null;
            _layoutGeneration = -1;
            _flightStatusPhase = ShipFlightPhase.None;
            _flightStatusUntil = 0f;
            _flightStatusRequested = false;
            _flightStatusActive = false;
            _flightStatusCompleted = false;
            _presentationRequested = false;
            _presentationActive = false;
            _beltTravel.Clear();
            _belts.Clear();
            _objectiveWatch.Reset();
            _escalationWatch.Reset();
            _dangerBeltActive = false;
            _seraphimBeltActive = false;
            _escalationBeltRequested = false;
            _escalationTitle = string.Empty;
            _scrambleCompositions = null;
            _scrambleCycle = 0;
            _nextScrambleAt = 0f;
            _beltTiles.Clear();
            _objectiveHeadline = string.Empty;
            _objectiveBeltRequested = false;
            _objectiveBeltNextAt = 0f;
            _objectivePhase = ShipFlightPhase.None;
            _activeBelt = MonitorRowClaimant.None;
            _rowOwner = MonitorRowClaimant.None;
            _terminal = null;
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

        private static float DwellSeconds()
        {
            return Mathf.Clamp(
                ShipSystemsBootstrap.MonitorRowPageDwellSeconds?.Value ?? 6f,
                1.5f,
                60f);
        }

        private static MonitorRowScrollDirection ScrollDirection()
        {
            return ShipSystemsBootstrap.MonitorRowScrollDirection?.Value ??
                MonitorRowScrollDirection.LeftToRight;
        }

        /// <summary>
        /// Everything that wants the row this pass. Membership is deliberately
        /// separate from precedence: this method knows what is happening, and
        /// <see cref="MonitorRowClaims"/> knows what wins.
        /// </summary>
        private MonitorRowClaimant CollectClaimants()
        {
            MonitorRowClaimant active = MonitorRowClaimant.None;
            if (_externalTakeoverActive)
                active |= MonitorRowClaimant.ExternalTakeover;
            if (_presentationActive || _presentationRequested)
                active |= MonitorRowClaimant.QuotaPresentation;
            if (_batteryBannerRequested)
                active |= MonitorRowClaimant.BatteryBanner;
            if (_dangerBeltActive && BeltEnabled(MonitorRowBelts.Danger))
                active |= MonitorRowClaimant.Danger;
            if (_seraphimBeltActive && BeltEnabled(MonitorRowBelts.Seraphim))
                active |= MonitorRowClaimant.Seraphim;
            if (_escalationBeltRequested && _escalationTitle.Length > 0 && BeltEnabled(MonitorRowBelts.Escalation))
                active |= MonitorRowClaimant.Escalation;
            if (_flightStatusRequested || _flightStatusActive)
                active |= MonitorRowClaimant.FlightWipe;
            if (_objectiveBeltRequested && _objectiveHeadline.Length > 0 && BeltEnabled(MonitorRowBelts.Objective))
                active |= MonitorRowClaimant.Objective;
            if (_feedActive)
                active |= MonitorRowClaimant.Pages;
            return active;
        }

        /// <summary>
        /// A disabled belt is refused here rather than where its state is
        /// computed. The watches stay running either way, so turning a belt off
        /// silences the row without also making the director forget that a
        /// saboteur is at the battery — which other things read.
        /// </summary>
        private static bool BeltEnabled(MonitorRowBelts belt)
        {
            MonitorRowBelts enabled = ShipSystemsBootstrap.MonitorRowBelts?.Value ??
                (MonitorRowBelts.Objective | MonitorRowBelts.Danger |
                 MonitorRowBelts.Escalation | MonitorRowBelts.Seraphim);
            return (enabled & belt) != 0;
        }

        /// <summary>
        /// Parks a belt that has lost the row, keeping its travel. It is not
        /// cancelled: re-laying it later from a fresh origin would restart the
        /// composition at the window's left edge.
        /// </summary>
        private void SuppressBelt(MonitorRowClaimant claimant)
        {
            if (!MonitorRowClaims.IsBelt(claimant))
                return;

            MonitorRowBeltTravel travel = _strip.BeltTravel;
            if (travel.HasTravel)
                _beltTravel[claimant] = travel;
            _strip.EndBelt();
        }

        /// <summary>
        /// Hands the row back to a suppressed belt at the exact position it was
        /// interrupted at. Returns false when the belt has no stored travel, in
        /// which case the caller starts it fresh.
        /// </summary>
        private bool ResumeBelt(MonitorRowClaimant claimant, Texture tile)
        {
            if (!_beltTravel.TryGetValue(claimant, out MonitorRowBeltTravel travel))
                return false;
            return _strip.ResumeBelt(tile, ScrollDirection(), travel);
        }

        /// <summary>
        /// No belt survives the return to space: every one of them describes
        /// something happening on a surface the ship has left.
        /// </summary>
        private void ClearBelts()
        {
            _beltTravel.Clear();
            _belts.Clear();
            _activeBelt = MonitorRowClaimant.None;
            _objectiveBeltRequested = false;
            _dangerBeltActive = false;
            _seraphimBeltActive = false;
            _escalationBeltRequested = false;
            _escalationTitle = string.Empty;
            _escalationWatch.Reset();
            _beltTiles.Clear();
            _strip.EndBelt();
        }

        /// <summary>
        /// Sweeps a finished belt off the row. The distinction from
        /// <see cref="SuppressBelt"/> is the whole difference between an
        /// interruption and an ending: a suppressed belt is coming back and
        /// keeps its place, and a retired one is over and leaves the way it
        /// arrived. Falls back to the placeholder when the feed has no page to
        /// hand back to, because holding a stopped belt would freeze the row on
        /// a warning that no longer applies.
        /// </summary>
        private void RetireBelt(MonitorRowClaimant claimant)
        {
            if (_strip.IsBeltRunning)
            {
                Texture exit = TryGetFeedPage(out Texture page) ? page : _placeholderPage;
                if (exit != null && _strip.ExitBelt(exit, ScrollDirection()))
                    _surface.SetScrollOffset(_strip.Offset);
            }

            EndBelt(claimant);
        }

        /// <summary>
        /// Runs whichever belt has won the row. Entering one is the transition
        /// the wipe established: a bounded sweep onto a page-wide render of the
        /// composition, then the tiled ring laid over exactly those pixels, so
        /// the handover into the loop shows nothing. After that the belt writes
        /// UV offsets and nothing else — a timer-driven repaint of these panels
        /// is what dragged the ship from ~144fps to ~60 on 2026-07-22.
        /// </summary>
        private void TickBelt(MonitorRowClaimant claimant)
        {
            MonitorRowBeltRequest request = ResolveBelt(claimant);
            if (!request.IsValid)
            {
                EndBelt(claimant);
                return;
            }

            BeltState state = EnsureBeltState(claimant, request);

            // The entry sweep has to be allowed to land before the ring is
            // tiled, or the belt would be laid over a page half-way across.
            if (_strip.IsSweeping)
            {
                if (_strip.TickSweep(Time.unscaledDeltaTime, PageSweepSeconds))
                    _surface.SetScrollOffset(_strip.Offset);
                return;
            }

            if (_activeBelt != claimant && !StartBelt(claimant, state))
                return;

            if (_strip.TickBelt(Time.unscaledDeltaTime, BeltTravelPixelsPerSecond))
                _surface.SetScrollOffset(_strip.Offset);
            state.Travelled += Time.unscaledDeltaTime * BeltTravelPixelsPerSecond;
            TickScramble(state);

            if (request.Continuous)
                return;
            if (MonitorRowRingMath.CompletedBeltPasses(
                    state.Travelled,
                    MonitorRowStrip.BeltTileWidthPixels) < 1)
            {
                return;
            }

            TryEndBeltPass(claimant, state);
        }

        /// <summary>
        /// Puts a belt on the row. One that was interrupted resumes at the
        /// position it was suppressed at; one that has never run sweeps in from
        /// a page-wide render of its own composition first. Returns false while
        /// a render is still queued or a sweep is still in flight.
        /// </summary>
        private bool StartBelt(MonitorRowClaimant claimant, BeltState state)
        {
            // Laid down as a single composition even when the belt is pooled.
            // The entry render is a copy of variant zero, so the first tiling
            // has to be too or the handover would show a seam; the pool starts
            // cycling on its own timer a moment later.
            if (!TryCollectBeltTiles(state, cycle: 0, pooled: false))
                return false;

            Texture tile = _beltTiles[0];

            // The wipe's ring goes with the belt's. It re-lays its own tiles
            // when it gets the row back rather than resuming onto these ones.
            _wipeBeltStarted = false;

            if (ResumeBelt(claimant, tile))
            {
                _activeBelt = claimant;
                _nextScrambleAt = Time.unscaledTime + SeraphimScrambleIntervalSeconds;
                _surface.SetScrollOffset(_strip.Offset);
                return true;
            }

            if (!state.SweptIn)
            {
                Texture entry = _cardCache.Request(state.EntryPage);
                if (entry == null)
                    return false;
                if (!_strip.ShowPage(entry, ScrollDirection(), sweep: true))
                    return false;

                _surface.SetScrollOffset(_strip.Offset);
                state.SweptIn = true;
                return false;
            }

            if (!_strip.BeginBelt(tile, ScrollDirection()))
            {
                // Fails closed onto the page already swept in rather than
                // looping on a composition that would show its seam.
                ShipSystemsBootstrap.Log.LogWarning(
                    "[LGUShipSystems.MonitorRow] " + claimant +
                    " belt could not tile the ring; holding its entry page instead.");
                EndBelt(claimant);
                return false;
            }

            _activeBelt = claimant;
            _nextScrambleAt = Time.unscaledTime + SeraphimScrambleIntervalSeconds;
            _surface.SetScrollOffset(_strip.Offset);
            return true;
        }

        /// <summary>
        /// The textures for the ring's slots. A pooled belt puts a different
        /// variant in each; an ordinary one repeats a single composition, which
        /// is what lets it loop with no seam anywhere in ring space.
        ///
        /// Every slot goes through the cache rather than through a list captured
        /// when the belt started. It is a dictionary hit and never a render, and
        /// it keeps the pool at the front of the LRU: a variant that aged out
        /// and was evicted would be re-rendered, and a re-render is the one cost
        /// this row cannot afford.
        /// </summary>
        private bool TryCollectBeltTiles(BeltState state, int cycle, bool pooled)
        {
            _beltTiles.Clear();
            if (state.Tiles.Length == 0)
                return false;

            int slots = Math.Max(1, MonitorRowStrip.RingWidthPixels /
                Math.Max(1, MonitorRowStrip.BeltTileWidthPixels));
            for (int slot = 0; slot < slots; slot++)
            {
                int variant = pooled && state.IsPooled
                    ? MonitorRowScramble.SelectPoolIndex(cycle, slot, state.Tiles.Length)
                    : 0;
                Texture texture = _cardCache.Request(state.Tiles[variant]);
                if (texture == null)
                {
                    _beltTiles.Clear();
                    return false;
                }
                _beltTiles.Add(texture);
            }
            return true;
        }

        /// <summary>
        /// Moves the pooled variants between the ring's slots. Every write is a
        /// texture copy of something already rendered, so the composition churns
        /// without a camera being involved and the belt keeps travelling on UV
        /// offsets throughout. Nothing here may build a card: a new composition
        /// is a new cache key, and a new cache key is the timer-driven repaint
        /// that dragged the ship from ~144fps to ~60 on 2026-07-22.
        /// </summary>
        private void TickScramble(BeltState state)
        {
            if (!state.IsPooled || Time.unscaledTime < _nextScrambleAt)
                return;

            _nextScrambleAt = Time.unscaledTime + SeraphimScrambleIntervalSeconds;
            // Bounded so the index arithmetic cannot run off after a long round.
            _scrambleCycle = (_scrambleCycle + 1) % ScrambleCycleWrap;
            if (TryCollectBeltTiles(state, _scrambleCycle, pooled: true))
                _strip.RefreshBeltTiles(_beltTiles);
        }

        /// <summary>
        /// A completed pass hands the row back to the page rotation. On the
        /// surface with nobody aboard there is nothing to hand it back to — the
        /// crew pages are gone precisely because nobody is on them — so the belt
        /// keeps travelling rather than leaving the row blank.
        /// </summary>
        private void TryEndBeltPass(MonitorRowClaimant claimant, BeltState state)
        {
            if (!_feedActive)
            {
                state.Travelled = 0f;
                return;
            }

            // A page whose render is still queued is not a reason to start
            // another pass. The travel is left standing so the belt hands over
            // on the frame the render lands rather than a whole period later.
            if (!TryGetFeedPage(out Texture next))
                return;

            if (!_strip.ExitBelt(next, ScrollDirection()))
                return;

            _surface.SetScrollOffset(_strip.Offset);
            EndBelt(claimant);
        }

        /// <summary>
        /// Retires a belt outright, as opposed to suppressing it. A finished
        /// pass is not an interruption, so its travel is dropped: the next pass
        /// starts the message from the beginning rather than half-way through.
        /// </summary>
        private void EndBelt(MonitorRowClaimant claimant)
        {
            if (_activeBelt == claimant)
            {
                _activeBelt = MonitorRowClaimant.None;
                _strip.EndBelt();
            }

            _beltTravel.Remove(claimant);
            if (_belts.TryGetValue(claimant, out BeltState state))
            {
                state.SweptIn = false;
                state.Travelled = 0f;
            }

            switch (claimant)
            {
                case MonitorRowClaimant.Objective:
                    _objectiveBeltRequested = false;
                    _objectiveBeltNextAt = Time.unscaledTime + ObjectiveBeltDwellSeconds;
                    break;
                case MonitorRowClaimant.Escalation:
                    // The reminder deadline is the watch's, not this method's:
                    // a pass ending is not what schedules the next one.
                    _escalationBeltRequested = false;
                    break;
            }
        }

        /// <summary>
        /// The renders a belt needs, rebuilt when its message changes. A belt
        /// saying something else is a different belt: swapping the texture under
        /// a running loop would leave the ring's tiles and the composition
        /// disagreeing about what is written on them.
        /// </summary>
        private BeltState EnsureBeltState(MonitorRowClaimant claimant, MonitorRowBeltRequest request)
        {
            if (!_belts.TryGetValue(claimant, out BeltState state))
            {
                state = new BeltState();
                _belts[claimant] = state;
            }

            if (state.EntryPage != null &&
                state.Tiles.Length > 0 &&
                string.Equals(state.Signature, request.Signature, StringComparison.Ordinal))
            {
                return state;
            }

            string[] compositions = request.Compositions;
            state.Signature = request.Signature;
            state.EntryPage = MonitorRowCard.CreateWipe(
                compositions[0],
                MonitorRowStrip.VisibleWidthPixels,
                request.Style);
            state.Tiles = new MonitorRowCard[compositions.Length];
            for (int i = 0; i < compositions.Length; i++)
            {
                state.Tiles[i] = MonitorRowCard.CreateWipe(
                    compositions[i],
                    MonitorRowStrip.BeltTileWidthPixels,
                    request.Style);
            }
            state.SweptIn = false;
            state.Travelled = 0f;
            _beltTravel.Remove(claimant);
            if (_activeBelt == claimant)
            {
                _activeBelt = MonitorRowClaimant.None;
                _strip.EndBelt();
            }

            _cardCache.Request(state.EntryPage);
            for (int i = 0; i < state.Tiles.Length; i++)
                _cardCache.Request(state.Tiles[i]);
            return state;
        }

        /// <summary>
        /// What each belt is this pass. Resolved fresh rather than cached, so a
        /// message that changes while the belt is running is noticed on the next
        /// frame instead of at the next pass.
        /// </summary>
        private MonitorRowBeltRequest ResolveBelt(MonitorRowClaimant claimant)
        {
            switch (claimant)
            {
                case MonitorRowClaimant.Seraphim:
                    // No ribbon: the belt is its own graphic and takes the full
                    // height of the row. The colour is the monitor's own accent
                    // rather than an alert colour, because the effect is the row
                    // itself coming apart rather than the row reporting
                    // something.
                    return new MonitorRowBeltRequest(
                        ScrambleSignature,
                        _scrambleCompositions != null && _scrambleCompositions.Length > 0
                            ? _scrambleCompositions[0]
                            : string.Empty,
                        _scrambleCompositions,
                        MonitorRowBeltStyle.Bare(ShipUiTheme.UiAccent),
                        continuous: true);
                case MonitorRowClaimant.Danger:
                    // Continuous, because the belt is the warning and the
                    // warning is true for exactly as long as somebody is
                    // standing at the battery. A DANGER that ran one pass and
                    // handed back would say the threat had passed.
                    return new MonitorRowBeltRequest(
                        DangerHeadline,
                        DangerHeadline,
                        null,
                        MonitorRowBeltStyle.Hazard(
                            MonitorRowBeltStyle.HazardRed,
                            MonitorRowBeltStyle.HazardGap,
                            MonitorRowBeltStyle.HazardRed),
                        continuous: true);
                case MonitorRowClaimant.Escalation:
                    return new MonitorRowBeltRequest(
                        _escalationTitle,
                        _escalationTitle,
                        null,
                        MonitorRowBeltStyle.Hazard(
                            MonitorRowBeltStyle.HazardAmber,
                            MonitorRowBeltStyle.HazardGap,
                            MonitorRowBeltStyle.HazardAmber),
                        continuous: false);
                case MonitorRowClaimant.Objective:
                    return new MonitorRowBeltRequest(
                        _objectiveHeadline,
                        _objectiveHeadline,
                        null,
                        MonitorRowBeltStyle.Hazard(
                            MonitorRowBeltStyle.ObjectiveBlue,
                            MonitorRowBeltStyle.HazardGap,
                            MonitorRowBeltStyle.ObjectiveBlue),
                        continuous: false);
                default:
                    return default;
            }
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

            if (_batteryBannerRequested && Time.unscaledTime >= _batteryBannerUntil)
            {
                if (!_presentationActive)
                    _surface.EndBanner();
                _batteryBannerRequested = false;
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
                _feedDirty = true;
                _lastFeedStateToken = int.MinValue;
                if (_flightStatusPage != null && !_flightStatusCompleted)
                {
                    _flightStatusRequested = true;
                    _flightStatusActive = false;
                    // The ring went with the texture, so the belt has to be
                    // laid down again rather than resumed.
                    _wipeBeltStarted = false;
                }
                // Every belt's ring went with it too. Their stored travel points
                // at pixels that no longer exist, so a belt that still wants the
                // row re-enters from a fresh sweep rather than resuming.
                _beltTravel.Clear();
                _belts.Clear();
                _activeBelt = MonitorRowClaimant.None;
                if (previousTexture != null)
                {
                    ShipSystemsBootstrap.Log.LogInfo(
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
                    ShipSystemsBootstrap.Log.LogWarning(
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
                _nextPageAt = 0f;
            }

            EnsureBatteryCriticalPage();
            _cardCache.Request(_batteryCriticalPage);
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
            _faceLayout = new MonitorRowPageLayout(
                new[] { new MonitorRowFaceSlot(0, FaceTileWidthPixels) },
                FaceTileWidthPixels);

            if (!changed)
                return;

            MarkConstructionCost();
            _cardCache.InvalidateAll();
            _batteryCriticalPage = null;
            _flightStatusPage = null;
            _presentationRowPage = null;
            _presentationFacePage = null;
            // The topology changed under the ceremony too; its tiles rebuild
            // and recopy on the next observed activate pass.
            ClearCeremonyRibbons(destroyWrapTextures: false);
            _feedDirty = true;
            _lastFeedStateToken = int.MinValue;
            ShipSystemsBootstrap.Log.LogInfo(
                "[LGUShipSystems.MonitorRow] Page layout bound to " + layout.FaceCount +
                " physical screens: " + layout.Signature + ".");
        }

        private void EnsureBatteryCriticalPage()
        {
            if (_batteryCriticalPage == null && _layout != null)
                _batteryCriticalPage = LandedFeed.BuildBatteryCriticalPage(_layout);
        }

        private void TryActivateBatteryBanner()
        {
            if (!_batteryBannerRequested ||
                _externalTakeoverActive ||
                !_powered ||
                _layout == null ||
                Time.unscaledTime >= _batteryBannerUntil)
            {
                return;
            }

            EnsureBatteryCriticalPage();
            Texture texture = _cardCache.Request(_batteryCriticalPage);
            if (texture == null)
                return;

            if (_surface.BeginBanner(texture, out string detail))
            {
                _loggedBannerFailure = false;
                return;
            }

            if (_loggedBannerFailure)
                return;
            _loggedBannerFailure = true;
            ShipSystemsBootstrap.Log.LogWarning(
                "[LGUShipSystems.MonitorRow] Battery-critical banner could not claim the row: " +
                detail + ".");
        }

        private void TryActivateQuotaPresentation()
        {
            if (!_presentationRequested || _externalTakeoverActive || _layout == null)
                return;

            if (_presentationRowPage == null)
                _presentationRowPage = BuildPresentationRowPage(_layout, _presentationQuota);
            if (_presentationFacePage == null && _faceLayout != null)
                _presentationFacePage = BuildPresentationFacePage(_faceLayout, _presentationQuota);

            // The single-face broadcast is published as soon as it exists so the
            // fuel screen joins the presentation even if the row is not visible.
            // It stays published under the ceremony too: it is the fallback the
            // middle faces hold until the ribbon is ready.
            if (_presentationFacePage != null)
                QuotaPresentationFaceTexture = _cardCache.Request(_presentationFacePage);

            bool ceremony = CeremonyEnabled();
            if (ceremony)
                PublishCeremonyMiddleRibbon();

            if (!_powered)
                return;

            // The ceremony banner binds ahead of the static page and replaces
            // it in place if the static page got there first. Any failure falls
            // through to exactly the static presentation below.
            if (ceremony && TryBindCeremonyTopBanner())
            {
                _presentationActive = true;
                _loggedBannerFailure = false;
                return;
            }

            Texture texture = _cardCache.Request(_presentationRowPage);
            if (texture == null)
                return;

            if (_surface.BeginBanner(texture, out string detail))
            {
                _ceremonyBannerBound = false;
                _presentationActive = true;
                _loggedBannerFailure = false;
                return;
            }

            if (_loggedBannerFailure)
                return;
            _loggedBannerFailure = true;
            ShipSystemsBootstrap.Log.LogWarning(
                "[LGUShipSystems.MonitorRow] Quota presentation could not claim the row: " +
                detail + ".");
        }

        private static bool CeremonyEnabled()
        {
            return Y4NGZCompany.Core.QuotaProgressionRegistry.RewardsCeremonyEnabled;
        }

        private static float CeremonySpeedPixelsPerSecond()
        {
            return Mathf.Clamp(
                ShipSystemsBootstrap.CeremonyRibbonPixelsPerSecond?.Value ?? 110f,
                1f,
                600f);
        }

        /// <summary>
        /// Builds the two ceremony tiles once per ceremony. Text is narrowed to
        /// what the row's font reports it can draw, exactly as the scramble
        /// alphabet is: a missing glyph renders as a box, and a row of boxes is
        /// a bug report rather than a ceremony.
        /// </summary>
        private void EnsureCeremonyTiles()
        {
            if (_ceremonyTopTile != null && _ceremonyMiddleTile != null)
                return;

            TMP_FontAsset font = ShipPowerDisplay.ResolveVanillaFont();
            if (font == null)
                return;

            string top = MonitorRowCeremonyMath.SanitizeRibbonText(
                ShipSystemsBootstrap.CeremonyRibbonTopText?.Value,
                character => font.HasCharacter(character),
                CeremonyTopFallbackText);
            string middle = MonitorRowCeremonyMath.SanitizeRibbonText(
                ShipSystemsBootstrap.CeremonyRibbonMiddleText?.Value,
                character => font.HasCharacter(character),
                CeremonyMiddleFallbackText);

            _ceremonyTopTile = MonitorRowCard.CreateWipe(
                top,
                MonitorRowStrip.BeltTileWidthPixels,
                MonitorRowBeltStyle.Hazard(
                    MonitorRowBeltStyle.HazardAmber,
                    MonitorRowBeltStyle.HazardGap,
                    MonitorRowBeltStyle.HazardAmber));
            _ceremonyMiddleTile = MonitorRowCard.CreateWipe(
                middle,
                MonitorRowStrip.BeltTileWidthPixels,
                MonitorRowBeltStyle.Bare(ShipUiTheme.UiAccent));
            _cardCache.Request(_ceremonyTopTile);
            _cardCache.Request(_ceremonyMiddleTile);
        }

        /// <summary>
        /// Publishes the middle marquee for the styled quota/deadline faces and
        /// the fuel face. Runs before the power gate for the same reason the
        /// static face texture does: those consumers manage their own power
        /// state and pick the broadcast up as soon as it exists.
        /// </summary>
        private void PublishCeremonyMiddleRibbon()
        {
            EnsureCeremonyTiles();
            if (_ceremonyMiddleTile == null)
                return;

            Texture source = _cardCache.Request(_ceremonyMiddleTile);
            if (source == null)
                return;
            if (!EnsureCeremonyWrapCopy(
                    source,
                    ref _ceremonyMiddleWrapTexture,
                    ref _ceremonyMiddleCopiedFrom,
                    "CeremonyMiddleRibbon"))
            {
                return;
            }

            CeremonyRibbon = new MonitorRowCeremonyRibbon(
                _ceremonyMiddleWrapTexture,
                _ceremonyMiddleOffset,
                MonitorRowCeremonyMath.ComputeRibbonPeriodWorldLength(
                    _surface.RowSpan,
                    MonitorRowStrip.VisibleWidthPixels,
                    MonitorRowStrip.BeltTileWidthPixels));
        }

        /// <summary>
        /// Binds the ticker-row marquee. Re-applied on every observed frame the
        /// presentation is requested — the same cadence the static banner has
        /// always been re-applied at — so the binding self-heals after anything
        /// that ended the banner underneath it. Returns false whenever the
        /// ribbon is not ready, which is the caller's cue to fall back to the
        /// static presentation page.
        /// </summary>
        private bool TryBindCeremonyTopBanner()
        {
            if (_ceremonyTopTile == null || !_surface.IsReady)
            {
                _ceremonyBannerBound = false;
                return false;
            }

            Texture source = _cardCache.Request(_ceremonyTopTile);
            if (source == null ||
                !EnsureCeremonyWrapCopy(
                    source,
                    ref _ceremonyTopWrapTexture,
                    ref _ceremonyTopCopiedFrom,
                    "CeremonyTopRibbon"))
            {
                _ceremonyBannerBound = false;
                return false;
            }

            float scale = MonitorRowCeremonyMath.ComputeBannerRibbonScale(
                _surface.VirtualProjectionLength,
                _surface.RowSpan,
                MonitorRowStrip.VisibleWidthPixels,
                MonitorRowStrip.BeltTileWidthPixels);
            if (!_surface.BeginBanner(_ceremonyTopWrapTexture, scale, out string detail))
            {
                _ceremonyBannerBound = false;
                if (!_loggedBannerFailure)
                {
                    _loggedBannerFailure = true;
                    ShipSystemsBootstrap.Log.LogWarning(
                        "[LGUShipSystems.MonitorRow] Ceremony ribbon could not claim the row: " +
                        detail + ".");
                }
                return false;
            }

            _ceremonyBannerBound = true;
            return true;
        }

        /// <summary>
        /// Advances both marquees. Transform writes only: no renders, no
        /// copies, no allocation. The middle offset is state the controller
        /// fans out; only the top offset touches the row surface here.
        /// </summary>
        private void TickCeremonyRibbons()
        {
            // The two marquees gate independently: the middle ribbon must keep
            // travelling when the ticker row could not be claimed (its faces
            // belong to other components), or the styled panels and fuel face
            // would hold a frozen tile that reads as a hang.
            MonitorRowCeremonyRibbon published = CeremonyRibbon;
            if (!_ceremonyBannerBound && published.Texture == null)
                return;

            float speed = CeremonySpeedPixelsPerSecond();
            float delta = Time.unscaledDeltaTime;
            if (_ceremonyBannerBound)
            {
                _ceremonyTopOffset = MonitorRowCeremonyMath.AdvanceRibbonOffset(
                    _ceremonyTopOffset,
                    delta,
                    speed,
                    MonitorRowStrip.BeltTileWidthPixels,
                    travelSign: 1);
                _surface.SetBannerScrollOffset(_ceremonyTopOffset);
            }

            _ceremonyMiddleOffset = MonitorRowCeremonyMath.AdvanceRibbonOffset(
                _ceremonyMiddleOffset,
                delta,
                speed,
                MonitorRowStrip.BeltTileWidthPixels,
                travelSign: -1);
            MonitorRowCeremonyRibbon ribbon = CeremonyRibbon;
            if (ribbon.Texture != null)
            {
                CeremonyRibbon = new MonitorRowCeremonyRibbon(
                    ribbon.Texture,
                    _ceremonyMiddleOffset,
                    ribbon.PeriodWorldLength);
            }
        }

        /// <summary>
        /// Copies a rendered tile into its wrap-repeat twin. The copy repeats
        /// only when the cache hands back a different texture instance, so the
        /// steady state costs a reference compare and nothing else.
        /// </summary>
        private static bool EnsureCeremonyWrapCopy(
            Texture source,
            ref RenderTexture wrap,
            ref Texture copiedFrom,
            string name)
        {
            if (wrap != null && !wrap.IsCreated())
            {
                wrap.Release();
                UnityEngine.Object.Destroy(wrap);
                wrap = null;
                copiedFrom = null;
            }

            if (wrap == null)
            {
                wrap = new RenderTexture(
                    MonitorRowStrip.BeltTileWidthPixels,
                    MonitorRowStrip.HeightPixels,
                    0,
                    RenderTextureFormat.ARGB32)
                {
                    name = "LGUShipSystems_" + name,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Repeat,
                    useMipMap = false,
                    autoGenerateMips = false
                };
                if (!wrap.Create())
                {
                    UnityEngine.Object.Destroy(wrap);
                    wrap = null;
                    return false;
                }
                copiedFrom = null;
            }

            if (ReferenceEquals(copiedFrom, source))
                return true;

            int width = Mathf.Min(source.width, wrap.width);
            int height = Mathf.Min(source.height, wrap.height);
            if ((SystemInfo.copyTextureSupport & CopyTextureSupport.Basic) != 0)
            {
                try
                {
                    Graphics.CopyTexture(source, 0, 0, 0, 0, width, height, wrap, 0, 0, 0, 0);
                    copiedFrom = source;
                    return true;
                }
                catch
                {
                    // Some drivers advertise Basic support but reject RT region
                    // copies; the blit below is the fallback the strip uses.
                }
            }

            try
            {
                Graphics.Blit(source, wrap);
                copiedFrom = source;
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Drops every piece of ceremony state. Wrap textures are cheap to
        /// recreate per ceremony, so release paths destroy them; cache
        /// invalidations keep them and only force the tiles to rebuild and the
        /// pixels to recopy.
        /// </summary>
        private void ClearCeremonyRibbons(bool destroyWrapTextures)
        {
            _ceremonyTopTile = null;
            _ceremonyMiddleTile = null;
            _ceremonyTopCopiedFrom = null;
            _ceremonyMiddleCopiedFrom = null;
            _ceremonyBannerBound = false;
            CeremonyRibbon = default;
            if (!destroyWrapTextures)
                return;

            _ceremonyTopOffset = 0f;
            _ceremonyMiddleOffset = 0f;
            if (_ceremonyTopWrapTexture != null)
            {
                if (_ceremonyTopWrapTexture.IsCreated()) _ceremonyTopWrapTexture.Release();
                UnityEngine.Object.Destroy(_ceremonyTopWrapTexture);
            }
            _ceremonyTopWrapTexture = null;
            if (_ceremonyMiddleWrapTexture != null)
            {
                if (_ceremonyMiddleWrapTexture.IsCreated()) _ceremonyMiddleWrapTexture.Release();
                UnityEngine.Object.Destroy(_ceremonyMiddleWrapTexture);
            }
            _ceremonyMiddleWrapTexture = null;
        }

        private void UpdateFlightStatus(ShipFlightPhase phase, StartOfRound round, bool phaseChanged)
        {
            if (phase == ShipFlightPhase.Landing)
            {
                _flightStatusCompleted = false;
                if (phaseChanged || (!_flightStatusActive && !_flightStatusRequested))
                    RequestFlightStatus(phase, round);
                return;
            }

            if (phase == ShipFlightPhase.Landed || phase == ShipFlightPhase.Leaving)
            {
                if (phaseChanged)
                {
                    _flightStatusCompleted = false;
                    RequestFlightStatus(phase, round);
                }
                else if (!_flightStatusCompleted && !_flightStatusActive && !_flightStatusRequested)
                {
                    RequestFlightStatus(phase, round);
                }
                return;
            }

            // Orbit. Every belt describes something happening on a surface the
            // ship has left, so none of them survives the return to space.
            ClearBelts();
            _flightStatusCompleted = false;
            if (phaseChanged || _flightStatusActive || _flightStatusRequested)
                EndFlightStatus(resetStrip: true);
        }

        private void RequestFlightStatus(ShipFlightPhase phase, StartOfRound round)
        {
            if (_layout == null)
                return;

            bool preserveCurrentStatus = _flightStatusActive;
            _flightStatusPage = BuildFlightStatusPage(phase, round);
            _flightStatusPhase = phase;
            _flightStatusUntil = 0f;
            _flightStatusRequested = true;
            _flightStatusActive = false;
            _wipeBeltStarted = false;
            _wipeTilePage = ShipFlightPhaseMath.IsTransition(phase)
                ? MonitorRowCard.CreateWipe(
                    WipeHeadline(phase),
                    MonitorRowStrip.BeltTileWidthPixels,
                    WipeStyle())
                : null;
            _cardCache.Request(_flightStatusPage);
            if (_wipeTilePage != null)
                _cardCache.Request(_wipeTilePage);

            if (!preserveCurrentStatus)
                ResetStripForFeed(sweepToPlaceholder: false);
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
            // replace would be the hard cut the presentation rules out, so the
            // only page still shown that way is one arriving from ordinary
            // content rather than from or into the wipe.
            bool shown;
            if (_wipeTilePage != null)
                shown = _strip.ShowPage(texture, ScrollDirection(), sweep: true);
            else if (_strip.IsBeltRunning)
                shown = _strip.ExitBelt(texture, ScrollDirection());
            else
                shown = _strip.ShowPinnedPage(texture);
            if (!shown)
                return;

            _surface.SetScrollOffset(_strip.Offset);
            _flightStatusRequested = false;
            _flightStatusActive = true;
            switch (_flightStatusPhase)
            {
                case ShipFlightPhase.Landed:
                    _flightStatusUntil = Time.unscaledTime + TouchdownHoldSeconds;
                    break;
                case ShipFlightPhase.Leaving:
                    _flightStatusUntil = Time.unscaledTime + AscentHoldSeconds;
                    break;
                default:
                    // Descent holds until the ship actually touches down.
                    _flightStatusUntil = 0f;
                    break;
            }
            ShipSystemsBootstrap.Log.LogInfo(
                "[LGUShipSystems.MonitorRow] Showing " +
                (_wipeTilePage != null ? "travelling " : "pinned ") +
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
                    ShipSystemsBootstrap.Log.LogWarning(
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

            // Leaving the wipe is a transition as well: sweep back onto normal
            // content instead of cutting to it.
            if (hadWipe &&
                _placeholderPage != null &&
                _strip.ExitBelt(_placeholderPage, ScrollDirection()))
            {
                _surface.SetScrollOffset(_strip.Offset);
                _stripPrimed = true;
                _nextPageAt = 0f;
                return;
            }

            ResetStripForFeed(sweepToPlaceholder: true);
        }

        private void ResetStripForFeed(bool sweepToPlaceholder)
        {
            if (_strip.Texture == null || _placeholderPage == null)
            {
                _stripPrimed = false;
                return;
            }

            _strip.ResetContent(_placeholderPage, ScrollDirection(), ShipUiTheme.MonitorBackground);
            _surface.SetScrollOffset(_strip.Offset);
            _stripPrimed = true;
            // A released hold hands straight back to the feed rather than
            // dwelling on the placeholder.
            _nextPageAt = sweepToPlaceholder ? 0f : Time.unscaledTime + DwellSeconds();
        }

        /// <summary>
        /// Descent and ascent show the travelling wipe and nothing else.
        /// Touchdown is not a transition: it is the arrival summary, and it
        /// keeps its own page.
        /// </summary>
        private MonitorRowCard BuildFlightStatusPage(ShipFlightPhase phase, StartOfRound round)
        {
            if (phase == ShipFlightPhase.Landed)
                return MonitorRowFlightStatus.BuildTouchdown(_layout, round);

            return MonitorRowCard.CreateWipe(
                WipeHeadline(phase),
                MonitorRowStrip.VisibleWidthPixels,
                WipeStyle());
        }

        private static string WipeHeadline(ShipFlightPhase phase)
        {
            return phase == ShipFlightPhase.Leaving
                ? "T A K I N G  O F F"
                : "L A N D I N G";
        }

        /// <summary>
        /// The landing and takeoff wipe keeps the amber hazard ribbon it shipped
        /// with, and takes its headline colour from the shared flight state so
        /// it agrees with the quota, deadline and fuel faces beside it. The
        /// alert belts supply their own styles instead of inheriting this one.
        /// </summary>
        private static MonitorRowBeltStyle WipeStyle()
        {
            return MonitorRowBeltStyle.Hazard(
                MonitorRowBeltStyle.HazardAmber,
                MonitorRowBeltStyle.HazardGap,
                ShipFlightState.Accent);
        }

        private static MonitorRowCard BuildPresentationRowPage(MonitorRowPageLayout layout, int quota)
        {
            List<MonitorRowPageTile> tiles = new List<MonitorRowPageTile>(4)
            {
                new MonitorRowPageTile(
                    MonitorRowPageBuilder.Tile("The Company", "QUOTA", MonitorRowGlyph.Credits, "company"),
                    0),
                new MonitorRowPageTile(
                    MonitorRowPageBuilder.Plain("Milestone", quota > 0 ? "#" + quota : "MET"),
                    2),
                new MonitorRowPageTile(
                    MonitorRowPageBuilder.Tile("Status", "REWARDS", MonitorRowGlyph.Upgrade),
                    1),
                new MonitorRowPageTile(
                    MonitorRowPageBuilder.Tile("Notice", "AUTHORIZED", MonitorRowGlyph.Contract, "authorized"),
                    3)
            };

            return MonitorRowPageBuilder.Compose(
                "quota-presentation:" + quota,
                MonitorRowCardSemantic.Normal,
                layout,
                tiles);
        }

        private static MonitorRowCard BuildPresentationFacePage(MonitorRowPageLayout layout, int quota)
        {
            List<MonitorRowPageTile> tiles = new List<MonitorRowPageTile>(1)
            {
                new MonitorRowPageTile(
                    MonitorRowPageBuilder.Tile("The Company", "BROADCAST", MonitorRowGlyph.Credits, "company"),
                    0)
            };

            return MonitorRowPageBuilder.Compose(
                "quota-presentation-face:" + quota,
                MonitorRowCardSemantic.Normal,
                layout,
                tiles);
        }

        private void UpdateFeedState()
        {
            StartOfRound round = StartOfRound.Instance;
            ShipFlightPhase nextPhase = ShipFlightState.Resolve(round);
            bool phaseChanged = nextPhase != _feedPhase;
            int stateToken = ComputeFeedStateToken(nextPhase, round);
            if (!_feedDirty && nextPhase == _feedPhase && stateToken == _lastFeedStateToken)
                return;

            _feedPhase = nextPhase;
            _lastFeedStateToken = stateToken;
            _feedDirty = false;
            _feedActive = false;
            // Everything past this point is one-shot: the flight-status page and
            // wipe tile below, then a whole feed rebuilt. This is the pass the
            // guard used to mistake for the row's running cost.
            MarkConstructionCost();
            UpdateFlightStatus(nextPhase, round, phaseChanged);

            try
            {
                switch (nextPhase)
                {
                    case ShipFlightPhase.Landing:
                        break;
                    case ShipFlightPhase.Orbit:
                        _orbitFeed.Rebuild(_layout);
                        _feedActive = _orbitFeed.Count > 0;
                        break;
                    case ShipFlightPhase.Landed:
                        _landedFeed.Rebuild(_layout);
                        _feedActive = _landedFeed.Count > 0;
                        break;
                    case ShipFlightPhase.Leaving:
                        _ascentFeed.Rebuild(_layout);
                        _feedActive = _ascentFeed.Count > 0;
                        break;
                }
            }
            catch (Exception ex)
            {
                _feedActive = false;
                ShipSystemsBootstrap.Log.LogWarning(
                    "[LGUShipSystems.MonitorRow] Feed rebuild failed closed: " + ex.Message);
            }
        }

        private int ComputeFeedStateToken(ShipFlightPhase phase, StartOfRound round)
        {
            unchecked
            {
                int hash = 17;
                hash = AddHash(hash, (int)phase);
                hash = AddHash(hash, (int)(ShipSystemsBootstrap.MonitorRowOrbitContent?.Value ?? 0));
                hash = AddHash(hash, (int)(ShipSystemsBootstrap.MonitorRowLandedContent?.Value ?? 0));
                hash = AddHash(hash, ShipSystemsBootstrap.MonitorRowPaAnnouncements?.Value);
                hash = AddHash(hash, _layout?.Signature);
                hash = AddHash(hash, round?.currentLevel?.levelID ?? -1);
                hash = AddHash(hash, Mathf.RoundToInt(_controller.Fuel * 10f));
                hash = AddHash(hash, Mathf.RoundToInt(_controller.ReservedRouteFuel * 10f));
                hash = AddHash(hash, _controller.ShipPowerOnline ? 1 : 0);
                hash = AddHash(hash, _controller.BatteryBroken ? 1 : 0);
                hash = AddHash(hash, CrewStateHash());

                if (phase == ShipFlightPhase.Orbit)
                {
                    hash = AddHash(hash, MoonContractState.GetAssignmentStateToken());
                    if (_terminal == null)
                        _terminal = UnityEngine.Object.FindObjectOfType<Terminal>();
                    hash = AddHash(hash, _terminal != null ? _terminal.groupCredits : -1);
                    hash = AddHash(hash, round?.currentLevel?.currentWeather.ToString());
                    return hash;
                }

                if (phase == ShipFlightPhase.Leaving)
                {
                    hash = AddHash(hash, MoonContractState.GetShipScrapValue());
                    hash = AddHash(hash, ObjectiveStateHash());
                    TimeOfDay leavingTime = TimeOfDay.Instance;
                    if (leavingTime != null)
                    {
                        hash = AddHash(hash, Mathf.RoundToInt(leavingTime.profitQuota));
                        hash = AddHash(hash, Mathf.RoundToInt(leavingTime.quotaFulfilled));
                    }
                    return hash;
                }

                if (phase != ShipFlightPhase.Landed)
                    return hash;

                hash = AddHash(hash, BatterySabotageDirector.HasActiveBatterySabotage ? 1 : 0);
                hash = AddHash(hash, MoonEscalationState.HasActiveEscalation ? 1 : 0);
                hash = AddHash(hash, MoonEscalationState.ActiveTitle);
                hash = AddHash(hash, ShipClock24h.GetShipTime24h());

                TimeOfDay time = TimeOfDay.Instance;
                if (time != null)
                {
                    hash = AddHash(hash, time.daysUntilDeadline);
                    hash = AddHash(hash, time.quotaVariables.deadlineDaysAmount);
                }
                hash = AddHash(hash, ObjectiveStateHash());
                return hash;
            }
        }

        private static int ObjectiveStateHash()
        {
            List<MoonContractObjective> objectives = MoonEscalationState.GetActiveObjectives();
            if (objectives == null || objectives.Count == 0)
                objectives = MoonContractState.GetCurrentObjectives();
            if (objectives == null)
                return 0;

            unchecked
            {
                int hash = 19;
                for (int i = 0; i < objectives.Count; i++)
                {
                    hash = AddHash(hash, objectives[i].Complete);
                    hash = AddHash(hash, objectives[i].Total);
                    hash = AddHash(hash, objectives[i].Failed ? 1 : 0);
                }
                return hash;
            }
        }

        private static int CrewStateHash()
        {
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null)
                return 0;

            unchecked
            {
                int hash = 23;
                for (int i = 0; i < players.Length; i++)
                {
                    PlayerControllerB player = players[i];
                    if (player == null || !player.isPlayerControlled)
                        continue;
                    hash = AddHash(hash, player.playerUsername);
                    hash = AddHash(hash, player.health);
                    hash = AddHash(hash, player.isPlayerDead ? 1 : 0);
                    hash = AddHash(hash, player.isInHangarShipRoom ? 1 : 0);
                    hash = AddHash(hash, player.isInsideFactory ? 1 : 0);
                }
                return hash;
            }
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
            // Every page, tile and ribbon below is rebuilt from scratch. That is
            // one-shot cost, not the cost of running the row.
            MarkConstructionCost();
            // Do not leave a material bound to a page RT that the cache is
            // about to destroy. The still-pending request is re-rendered and
            // reclaims the banner on the next observed frame.
            if (_presentationActive || _batteryBannerRequested)
                _surface.EndBanner();
            bool replayPresentation = _presentationActive || _presentationRequested;
            bool replayFlightStatus = !_flightStatusCompleted &&
                (_flightStatusActive || _flightStatusRequested) &&
                _flightStatusPhase != ShipFlightPhase.None;
            _cardCache.InvalidateAll();
            _batteryCriticalPage = null;
            _presentationRowPage = null;
            _presentationFacePage = null;
            QuotaPresentationFaceTexture = null;
            // Ceremony renders went with the cache. The tiles rebuild against
            // the new theme and rebind on the same replay path the static
            // presentation uses; offsets survive so the marquee resumes rather
            // than restarting.
            ClearCeremonyRibbons(destroyWrapTextures: false);
            _presentationActive = false;
            _presentationRequested = replayPresentation;
            _flightStatusActive = false;
            _flightStatusRequested = replayFlightStatus;
            // Both wipe renders went with the cache, so the belt is laid down
            // again from the entry sweep rather than resumed mid-loop.
            _wipeBeltStarted = false;
            // The alert belts lose both of their renders the same way, and the
            // ring they were travelling on is reset below. One that still wants
            // the row re-enters from a fresh sweep; what it wants is untouched.
            _belts.Clear();
            _beltTravel.Clear();
            _activeBelt = MonitorRowClaimant.None;
            if (replayFlightStatus)
            {
                _cardCache.Request(_flightStatusPage);
                if (_wipeTilePage != null)
                    _cardCache.Request(_wipeTilePage);
            }
            else
            {
                _wipeTilePage = null;
            }
            _feedDirty = true;
            _lastFeedStateToken = int.MinValue;

            if (_placeholderPage != null)
                UnityEngine.Object.Destroy(_placeholderPage);
            _placeholderPage = null;
            if (_strip.Texture == null)
            {
                _stripPrimed = false;
                return;
            }

            _placeholderPage = CreatePlaceholderPage();
            ResetStripForFeed(sweepToPlaceholder: !replayFlightStatus && !replayPresentation);
        }

        private static int AddHash(int hash, int value)
        {
            return unchecked(hash * 31 + value);
        }

        private static int AddHash(int hash, string value)
        {
            if (string.IsNullOrEmpty(value))
                return AddHash(hash, 0);
            unchecked
            {
                for (int i = 0; i < value.Length; i++)
                    hash = hash * 31 + value[i];
                return hash;
            }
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
            MeshRenderer wall = _faceMap?.SourceRenderer;
            if (camera == null || wall == null || !camera.enabled)
                return false;

            Bounds bounds = _surface.IsReady ? _surface.WorldBounds : wall.bounds;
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

        private static bool FeatureEnabled()
        {
            return ShipSystemsBootstrap.MonitorRowEnabled?.Value == true;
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

        /// <summary>
        /// What a belt is this pass. <see cref="Continuous"/> belts hold the row
        /// until whatever raised them clears; the rest run one whole period of
        /// their own composition and hand it back.
        ///
        /// <see cref="Pool"/> is the Seraphim scramble's shape: several
        /// compositions rendered once and cycled between the ring's slots. It is
        /// passed by reference to a field the caller already holds, because this
        /// is resolved every frame a belt owns the row and composing a scramble
        /// per frame is exactly the repaint the whole design exists to avoid.
        /// </summary>
        private readonly struct MonitorRowBeltRequest
        {
            internal MonitorRowBeltRequest(
                string signature,
                string headline,
                string[] pool,
                MonitorRowBeltStyle style,
                bool continuous)
            {
                Signature = signature ?? string.Empty;
                Headline = headline ?? string.Empty;
                Pool = pool;
                Style = style;
                Continuous = continuous;
            }

            internal string Signature { get; }
            internal string Headline { get; }
            internal string[] Pool { get; }
            internal MonitorRowBeltStyle Style { get; }
            internal bool Continuous { get; }

            /// <summary>
            /// A belt with nothing to say does not claim the row. It is the only
            /// thing stopping a completed contract holding the surface on a
            /// blank ribbon.
            /// </summary>
            internal bool IsValid => Headline.Length > 0;

            internal string[] Compositions => Pool ?? new[] { Headline };
        }

        /// <summary>
        /// One belt's renders and how far through a pass it is. The page-wide
        /// entry render is separate from the ring-tiling ones: both lay the
        /// composition out from the same left edge, so the entry render is
        /// exactly what the tiled belt shows at the moment the sweep lands.
        ///
        /// <see cref="Tiles"/> is usually one composition repeated across every
        /// ring slot, which is what makes an ordinary belt loop seamlessly. The
        /// scramble is the case with more than one.
        /// </summary>
        private sealed class BeltState
        {
            internal string Signature = string.Empty;
            internal MonitorRowCard EntryPage;
            internal MonitorRowCard[] Tiles = Array.Empty<MonitorRowCard>();
            internal bool SweptIn;
            internal float Travelled;

            internal bool IsPooled => Tiles.Length > 1;
        }
    }
}
