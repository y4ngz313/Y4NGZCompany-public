using System;
using System.Text;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCore.Modules.Objectives;
using Y4NGZUI.Themes.Immersive;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 G3d: draws vanilla's moon-loading text with the theme's Loading prefab (#1523 G3g: a letterbox over the
    /// ship) for each load the ship lever starts. Vanilla stays the only source and is never written: it shows
    /// <c>LOADING WORLD...</c> (StartOfRound.cs:831-832), <c>Waiting for crew...</c> (:778-781) and <c>Random seed: N</c>
    /// (RoundManager.cs:1179-1180) on <c>HUDManager.loadingText</c>, and clears it once the level is generated
    /// (RoundManager.cs:1562-1563, again StartOfRound.cs:2894-2895).
    ///
    /// <para><b>States.</b> Disarmed until <see cref="Arm"/> (the landing edge: the host's StartGame, a non-host's
    /// delivered landing RPC). Armed, the first tick that finds the stock text enabled and not empty binds the prefab,
    /// copies the text into <c>Status</c>, empties <c>Hint</c>, writes the moon, its weather and (#1523) its contract name
    /// from <c>StartOfRound.currentLevel</c> (#1523 G3g; empty without a level) and plays Show. Showing, every tick copies
    /// the text as it is and rewrites the header when the level, its id, its name or its weather changed since the last
    /// write, so a level assigned after the first frame fills the header in place. The text emptied or disabled, the
    /// stock <c>IsLoading</c> bool falling, or <see cref="LoadEnded"/> plays Hide once and disarms. #1882: the instance
    /// goes and the stock children return once the Hide clip has run (<see cref="HideSeconds"/>) and vanilla's
    /// <c>LoadingText</c> node is idle (<c>IsLoading</c> false, its root group at alpha 0); the stock FadeOut is 0.6 s,
    /// longer than the 0.4 s Hide. The one later write in a round
    /// (StartOfRound.cs:3911-3912) sits in <c>waitingForOtherPlayersToRevive</c>, which nothing in vanilla starts (no
    /// caller in the 2026-04-20 Assembly-CSharp), so it never shows.
    /// <see cref="Release"/> (a round or session boundary, teardown, the HUD gone) disarms and drops the cover and the claim
    /// at once, also while waiting on vanilla's node. A failed bind writes nothing and disarms for that load: vanilla's text
    /// shows. A surface Y4NGZUI does not own (vanilla's under the Vanilla theme, a theme without the renderer, a third
    /// party's) is asked where it decides something: Show binds nothing, and a drawn or showing view whose surface
    /// stops being owned, or whose Loading renderer changes, is handed back at once with no Hide cue, so vanilla's text
    /// shows. Either way a load still running stays armed, so the first tick that finds the surface owned again shows a
    /// new view for the rest of that load; an armed presenter asks only once the stock text is enabled and not empty. A frame view
    /// (<see cref="IVisorLoadingView"/>) gets 1, or 0 while <see cref="Hides"/> says the tick's gate hides it, on every
    /// tick it is drawn, the hide countdown included, and a last 0 when the countdown ends; its state changes go to the
    /// log sink, one line each.</para>
    ///
    /// <para>Client-local: it reads this peer's HUD and level only. Engine-light, so a regression row runs the real code.</para>
    /// </summary>
    internal sealed class LoadingScreenPresenter
    {
        /// <summary>The Loading prefab's Hide clip (docs/assets/34-ui-themes-group3.md, the Loading controller).</summary>
        internal const float HideSeconds = 0.4f;

        private const string FrameNotDrawing = "frame not drawing";

        private static readonly int IsLoadingParameter = Animator.StringToHash("IsLoading");

        // The gate terms' names in value order, for a hidden line; read only when a line is written.
        private static readonly string[] GateNames = Enum.GetNames(typeof(GameplayUiHideReason));

        private readonly HudSurfaceSlot _slot = new HudSurfaceSlot(HudSurface.Loading);
        // Takes one line per state change of a frame view; null logs nothing.
        private readonly Action<string> _log;
        private Phase _phase;
        // A frame view's state as last logged and its term or reason, so a change logs one line and a repeat none;
        // Unlogged from each Arm until the load's first line.
        private LoadingLog _logged;
        private string _loggedWhy;
        // The view Show played on, until its Hide clip has run; null while nothing draws. Null with the slot still bound
        // is the #1882 hold: the instance and the stock claim wait for vanilla's LoadingText node to go idle.
        private IHudLoadingView _drawn;
        // The same view when it is a frame view; null otherwise and whenever _drawn is.
        private IVisorLoadingView _glass;
        // The stock IsLoading bool as last read while showing.
        private bool _loading;
        // Seconds of the Hide clip still to run; 0 when no Hide is playing.
        private float _hideLeft;
        // #1523 G3g: the level, id, name and weather the header shows, so a change while showing rewrites it and an
        // unchanged frame writes (and allocates) nothing; _levelWritten is false until Show writes it.
        private bool _levelWritten;
        private SelectableLevel _level;
        private int _levelId;
        private string _moon;
        private LevelWeatherType _weather;

        private enum Phase
        {
            Disarmed,
            Armed,
            Showing
        }

        private enum LoadingLog
        {
            Unlogged,
            Shown,
            Hidden,
            HandedBack
        }

        /// <summary><paramref name="log"/> takes one line per state change of a frame view (null logs nothing).</summary>
        internal LoadingScreenPresenter(Action<string> log = null)
        {
            _log = log;
        }

        /// <summary>
        /// True from Show until the Hide clip has run, so the cover's layer stays on top. #1882: the instance and the claim
        /// on the stock children may outlast it while vanilla's own loading screen fades out.
        /// </summary>
        internal bool Drawing => _drawn != null;

        /// <summary>True while disarmed with nothing bound: <see cref="Tick"/> returns at once and reads no gate.</summary>
        internal bool Idle => _phase == Phase.Disarmed && (object)_slot.Root == null;

        /// <summary>
        /// True while armed or bound under the Immersive theme: only a frame view reads the gate (<see cref="Hides"/>), so
        /// every other theme's load reads none.
        /// </summary>
        internal bool ReadsGate => !Idle && HudThemePackages.Active?.Theme == HudTheme.Immersive;

        /// <summary>
        /// True when <paramref name="gate"/>, the gameplay gate as the frame's loading text reads it
        /// (<c>GameplayUiVisibility.LoadingTextGate</c>), hides that text: a non-gameplay scene, vanilla's HideHUD, the pause
        /// menu, a competing modal or the round-end presentation. No Hide HUD setting and no insanity HUD dropout hides it.
        /// </summary>
        internal static bool Hides(GameplayUiHideReason gate) => gate != GameplayUiHideReason.None && !HideHudTerm(gate);

        // The gate terms the text stays through: the Hide HUD key, a station (the terminal), the landing/takeoff window and
        // the insanity HUD dropout.
        private static bool HideHudTerm(GameplayUiHideReason gate) =>
            gate == GameplayUiHideReason.ManualHide || gate == GameplayUiHideReason.Terminal
            || gate == GameplayUiHideReason.ShipTransit || gate == GameplayUiHideReason.InsanityDropout;

        /// <summary>The landing edge: the next load this peer shows draws the cover. Only a disarmed presenter arms.</summary>
        internal void Arm()
        {
            if (_phase != Phase.Disarmed)
                return;
            _phase = Phase.Armed;
            _logged = LoadingLog.Unlogged;
        }

        /// <summary>
        /// A step of openingDoorsSequence: this peer finished generating the level, since the sequence starts only after
        /// vanilla cleared the text (RoundManager.cs:1562-1565). A shown cover hides; an armed one disarms.
        /// </summary>
        internal void LoadEnded()
        {
            if (_phase == Phase.Showing)
                Hide();
            else
                _phase = Phase.Disarmed;
        }

        /// <summary>
        /// The ship left, the round ended or reset, the session ended, teardown, the HUD gone: the instance goes at once,
        /// without the Hide clip, and nothing stays armed. Idempotent.
        /// </summary>
        internal void Release()
        {
            if (BoundGlass)
                Log(LoadingLog.HandedBack, "reset");
            Drop();
            _phase = Phase.Disarmed;
        }

        // A frame view is drawn, or bound while its claim waits on vanilla's node.
        private bool BoundGlass => _glass != null || _slot.Attachment is IVisorLoadingView;

        // The cover and the claim go at once, with no Hide cue; the phase is the caller's.
        private void Drop()
        {
            _slot.Unbind();
            _drawn = null;
            _glass = null;
            _hideLeft = 0f;
            _loading = false;
            _levelWritten = false;
            _level = null;
            _levelId = 0;
            _moon = null;
        }

        // The surface stopped being Y4NGZUI's or its renderer changed: the cover goes at once, with no Hide cue, and vanilla's
        // children return. A showing load stays armed, so the first tick that finds the surface Y4NGZUI's again shows a new
        // view for the rest of that load; a cover already hiding stays disarmed.
        private void HandBack(string why)
        {
            if (BoundGlass)
                Log(LoadingLog.HandedBack, why);
            Drop();
            if (_phase == Phase.Showing)
                _phase = Phase.Armed;
        }

        // Why Y4NGZUI does not own the surface, as a hand-back line names it.
        private static string NotOwned() =>
            HudSurfaceOwnership.OwnerOf(HudSurface.Loading).Kind == HudSurfaceOwnerKind.Stock ? FrameNotDrawing : "another owner";

        // One line per change of a frame view's state; a repeat writes nothing and allocates nothing.
        private void Log(LoadingLog state, string why)
        {
            if (_log == null || (state == _logged && why == _loggedWhy))
                return;
            _logged = state;
            _loggedWhy = why;
            _log(state == LoadingLog.Shown ? "Immersive loading text shown."
                : state == LoadingLog.Hidden ? "Immersive loading text hidden (" + why + ")."
                : "Immersive loading text handed back to vanilla (" + why + ").");
        }

        /// <summary>The theme's renderers changed: a bound cover whose Loading renderer is no longer the theme's goes at once.</summary>
        internal void ThemeChanged()
        {
            if ((object)_slot.Root != null && !ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Loading), _slot.Renderer))
                HandBack(HudThemePackages.Active?.Theme == HudTheme.Immersive ? FrameNotDrawing : "theme changed");
        }

        /// <summary>
        /// One frame, after vanilla's RPCs and scene callbacks have written the text. <paramref name="deltaTime"/> is the
        /// prefab Animator's (scaled) frame time, which runs the Hide clip. <paramref name="gate"/> is the gameplay gate as
        /// the frame's loading text reads it (<c>GameplayUiVisibility.LoadingTextGate</c>), None when open; a frame view
        /// shows at 1 unless <see cref="Hides"/> it. Idle while disarmed with nothing bound.
        /// </summary>
        internal void Tick(HUDManager hud, float deltaTime, GameplayUiHideReason gate = GameplayUiHideReason.None)
        {
            if (Idle)
                return;

            // A drawn or showing view goes at once when Y4NGZUI stops owning the surface (a third party's, or vanilla's after a theme switch).
            if ((_drawn != null || _phase == Phase.Showing) && !HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Loading))
            {
                HandBack(NotOwned());
                return;
            }

            ThemeChanged();
            TMP_Text text = hud != null ? hud.loadingText : null;
            Animator screen = hud != null ? hud.LoadingScreen : null;
            if (text == null || screen == null)
            {
                Release();
                return;
            }

            if (_hideLeft > 0f)
            {
                _hideLeft -= deltaTime;
                if (_hideLeft <= 0f)
                {
                    // The Hide clip has run: the cover is down; a landing edge since then arms afresh.
                    _hideLeft = 0f;
                    _glass?.SetLayerAlpha(0f);
                    _drawn = null;
                    _glass = null;
                }
            }

            // #1882: after the Hide clip the instance and the claim on the stock children hold until vanilla's own node is
            // idle, since its FadeOut (0.6 s) outlasts the Hide clip (0.4 s): handing the children back on the clip alone
            // showed vanilla's darkening and band fading out before the doors opened. A Show in the meantime reuses the
            // bound attachment.
            if (_drawn == null && (object)_slot.Root != null && StockIdle(screen))
            {
                if (_slot.Attachment is IVisorLoadingView)
                    Log(LoadingLog.HandedBack, "load over");
                _slot.Unbind();
            }

            if (_phase == Phase.Armed)
            {
                if (text.enabled && !string.IsNullOrEmpty(text.text))
                    Show(text, screen);
            }
            else if (_phase == Phase.Showing)
            {
                bool loading = IsLoading(screen);
                if (!text.enabled || string.IsNullOrEmpty(text.text) || (_loading && !loading))
                {
                    Hide();
                }
                else
                {
                    _drawn.SetStatus(text.text);
                    WriteLevel(_drawn);
                    _loading = loading;
                }
            }

            if (_glass == null)
                return;
            bool hides = Hides(gate);
            if (_phase == Phase.Showing)
                Log(hides ? LoadingLog.Hidden : LoadingLog.Shown, hides ? GateNames[(int)gate] : null);
            _glass.SetLayerAlpha(hides ? 0f : 1f);
        }

        private void Show(TMP_Text text, Animator screen)
        {
            // A surface Y4NGZUI does not own keeps vanilla's screen: nothing binds, and the load stays armed.
            if (!HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Loading))
            {
                if (HudThemePackages.Active?.Theme == HudTheme.Immersive)
                    Log(LoadingLog.HandedBack, NotOwned());
                return;
            }

            // The stock LoadingText node is the view root: the attachment hides its children while bound, never its own group.
            _slot.Bind(screen.transform);
            var view = _slot.Attachment as IHudLoadingView;
            if (view == null)
            {
                if (HudThemePackages.Active?.Theme == HudTheme.Immersive)
                    Log(LoadingLog.HandedBack, "bind failed");
                Release();
                return;
            }

            // Vanilla has no hint line, and the prefab authors none.
            view.SetHint(string.Empty);
            view.SetStatus(text.text);
            _levelWritten = false;
            WriteLevel(view);
            view.Play(HudMotionCue.Show);
            _drawn = view;
            _glass = view as IVisorLoadingView;
            _hideLeft = 0f;
            _loading = IsLoading(screen);
            _phase = Phase.Showing;
        }

        private void Hide()
        {
            _drawn.Play(HudMotionCue.Hide);
            _hideLeft = HideSeconds;
            _phase = Phase.Disarmed;
        }

        // #1523 G3g: the moon being loaded, its weather and (#1523) its contract name; all empty without a round or a
        // level. Writes only when the level, its id, its name or its weather differs from the last write.
        private void WriteLevel(IHudLoadingView view)
        {
            StartOfRound round = StartOfRound.Instance;
            SelectableLevel level = round != null ? round.currentLevel : null;
            string moon = level != null ? level.PlanetName : null;
            LevelWeatherType weather = level != null ? level.currentWeather : LevelWeatherType.None;
            int levelId = level != null ? level.levelID : -1;
            if (_levelWritten && ReferenceEquals(level, _level) && levelId == _levelId && moon == _moon && weather == _weather)
                return;

            _levelWritten = true;
            _level = level;
            _levelId = levelId;
            _moon = moon;
            _weather = weather;
            view.SetMoon(moon ?? string.Empty);
            view.SetWeather(level != null ? WeatherWords(weather) : string.Empty);
            view.SetContract(level != null ? ContractWords(levelId) : string.Empty);
        }

        /// <summary>
        /// #1523 G3g: the weather as the cover prints it: vanilla's enum name (StartOfRound.cs:4531 prints it as is) in upper
        /// case with its words apart, so <c>DustClouds</c> reads <c>DUST CLOUDS</c>; <c>None</c>, which vanilla leaves
        /// blank, reads <c>CLEAR</c> (as the terminal's moon data, MoonDataProvider). A weather another mod adds past the
        /// enum prints its number.
        /// </summary>
        internal static string WeatherWords(LevelWeatherType weather)
        {
            if (weather == LevelWeatherType.None)
                return "CLEAR";
            string name = weather.ToString();
            var words = new StringBuilder(name.Length + 4);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (i > 0 && char.IsUpper(c) && char.IsLower(name[i - 1]))
                    words.Append(' ');
                words.Append(char.ToUpperInvariant(c));
            }
            return words.ToString();
        }

        /// <summary>
        /// #1523: the moon's contract name as the cover prints it, in upper case: <c>SALVAGE</c> for a moon without a
        /// contract (Contracted's catalog name), empty for Contracted's literal <c>None</c> (Company, Gordion, Shutter)
        /// and when no MoonAssignments provider is registered (Contracted absent).
        /// </summary>
        internal static string ContractWords(int levelId)
        {
            // A live read; assignments are frozen out of ship phase (a routed moon is also locked), so loading needs no RefreshAssignments.
            if (!MoonAssignments.TryGetByLevelId(levelId, out MoonAssignmentPresentation assignment))
                return string.Empty;
            string name = assignment.DisplayName;
            if (name.Length == 0 || string.Equals(name, "None", StringComparison.OrdinalIgnoreCase))
                return string.Empty;
            return name.ToUpperInvariant();
        }

        private static bool IsLoading(Animator screen) =>
            screen.isActiveAndEnabled && screen.GetBool(IsLoadingParameter);

        // #1882: vanilla's LoadingText node at rest: IsLoading down and its root group (FadeOut's last frame) transparent.
        private static bool StockIdle(Animator screen)
        {
            if (IsLoading(screen))
                return false;
            CanvasGroup group = screen.GetComponent<CanvasGroup>();
            return group == null || group.alpha <= 0f;
        }
    }
}
