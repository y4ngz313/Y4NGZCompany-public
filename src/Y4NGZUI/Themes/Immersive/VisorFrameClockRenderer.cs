using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>Draws <see cref="HudSurface.Clock"/> on the Immersive frame: the compass group under the brow.</summary>
    [ImmersiveSurface(HudSurface.Clock, Carries = HudSurface.Compass)]
    internal sealed class VisorFrameClockRenderer : VisorFrameRenderer
    {
        private readonly List<VisorFrameAttachment> _attachments = new List<VisorFrameAttachment>(1);

        internal override bool HasLiveAttachment => VisorFrameAttachment.AnyLive(_attachments);

        public override HudSurfaceAttachment Attach(Transform root) =>
            VisorFrameAttachment.Open(new VisorFrameClockAttachment(), root, _attachments);
    }

    /// <summary>
    /// The frame's compass group (<see cref="IHudClockView"/>, fed by <c>ClockRenderer</c> as Hairline's clock prefab
    /// is): a heading tape under the brow line (<see cref="VisorFrameLayout"/>'s baseline as its upper rail, the lower
    /// rail with the index notch, the ticks hanging from the baseline and the letters between the rails), the clock text
    /// at the strip's right end and the clock icon before it, leaned with the baseline. The letters and the clock text are
    /// top-line labels (<see cref="VisorFrameLabel"/>), each with its glow band; the tape's lines and the bands draw the top
    /// line's glow at the light's (<see cref="VisorHudLight.Glow"/>) and take its scan look. While the ship leaves early
    /// the icon slot shows vanilla's ship-leaving icon, and its rise pulses the group. The strip and the clock each draw in
    /// a group of their own under the root's. The strip shows once the ship has landed and Compass Visibility is not Hidden
    /// (<see cref="SetCompassShown"/>), at the compass's alpha (<see cref="SetCompassAlpha"/>) whatever the clock's alpha
    /// is; the clock text and icon show while <c>visible</c> is true, at the clock's alpha, and keep their place either way. The
    /// root takes the larger of the two alphas and each part its share of it (<see cref="VisorFrameCompassModel.GroupAlpha"/>),
    /// so HUD opacity and the turn-on apply once. The strip rebuilds only when the heading, the clock's reach or the strip's
    /// showing changes, the clock text's band when the text moves, shows or hides, and each glow when the light's glow does.
    /// </summary>
    internal sealed class VisorFrameClockAttachment : VisorFrameAttachment, IHudClockView, IVisorInkUser
    {
        private const int LetterSlots = 3; // a 105 degree window holds at most three 45 degree letters
        private const int ShipLeavingChannel = 0;
        private const float RegionMargin = 8f;
        private const float PulseMargin = 3f;

        private readonly VisorFrameMark[] _marks = new VisorFrameMark[VisorFrameLayout.MaxMarks];
        private readonly VisorFrameStrokes _baseline = new VisorFrameStrokes();
        private readonly VisorFrameStrokes _strokes = new VisorFrameStrokes();
        private readonly VisorFrameStrokes _timeBand = new VisorFrameStrokes();
        private readonly VisorFrameLabel[] _letters = new VisorFrameLabel[LetterSlots];
        private VisorFrameInk _baselineGlow;
        private VisorFrameInk _glow;
        private VisorFrameInk _baselineInk;
        private VisorFrameInk _ink;
        private VisorFrameInk _timeGlow;
        private VisorFrameLabel _time;
        private VisorFrameSprite _icon;
        private VisorHudLight _light;
        private VisorInk _visorInk;
        private VisorFrameClock _clock;
        private string _text = string.Empty;
        private float _heading = float.NaN;
        private bool _compassShown;
        private bool _visible = true;
        private float _alpha = 1f;
        private float _compassAlpha = 1f;
        private CanvasGroup _stripGroup;
        private CanvasGroup _clockGroup;
        private bool _stripShows;
        private bool _clockShows;
        private bool _shipLeaving;
        private HudCueEdge _leavingEdge;
        private VisorHudPulseGate _leavingGate;
        private float _drawnHeading;
        private float _drawnStart;
        private int _drawnShown;
        private bool _timeBandShown;

        internal VisorFrameClockAttachment()
            : base("VisorFrameClock")
        {
        }

        public void SetVisible(bool animatorVisible)
        {
            _visible = animatorVisible;
            ShowClock();
            ApplyGroupAlpha();
        }

        public void SetAlpha(float alpha)
        {
            _alpha = alpha;
            ApplyGroupAlpha();
        }

        public void SetCompassAlpha(float alpha)
        {
            _compassAlpha = alpha;
            ApplyGroupAlpha();
        }

        public void SetTime(string text)
        {
            _text = text ?? string.Empty;
            if (Built && _time.SetText(_text))
                PlaceClock();
        }

        public void SetShipLeaving(bool shown)
        {
            _shipLeaving = shown;
            bool rose = _leavingEdge.Step(shown) > 0;
            if (!Built)
                return;

            DrawIcon();
            if (rose && _visible && _light != null)
            {
                VisorFrameCompassModel.ClockBounds(_clock, PulseMargin, out float left, out float top, out float right, out float bottom);
                _light.Pulse(this, ShipLeavingChannel, 0, left, top, right, bottom, ref _leavingGate);
            }
        }

        public void SetHeading(float uv)
        {
            long start = VisorFrameCost.Begin();
            VisorHudLight.Follow();
            _heading = VisorFrameCompassModel.HeadingOf(uv);
            if (Built)
            {
                FollowGlow();
                DrawIcon();
                DrawStrip();
            }

            VisorFrameCost.End(VisorFrameCost.Strip, start);
        }

        /// <summary>
        /// The strip (baseline, ticks, letters) shows: the ship has landed and Compass Visibility is not Hidden. The clock
        /// keeps its place either way.
        /// </summary>
        internal void SetCompassShown(bool shown)
        {
            if (shown == _compassShown)
                return;

            _compassShown = shown;
            ApplyGroupAlpha();
            if (Built)
                DrawStrip();
        }

        public override float Play(HudMotionCue cue)
        {
            if (cue == HudMotionCue.Show || cue == HudMotionCue.Intro)
                SetVisible(true);
            else if (cue == HudMotionCue.Hide)
                SetVisible(false);
            return 0f;
        }

        public override void UseLight(VisorHudLight light)
        {
            _light = light;
            if (!Built)
                return;

            Material graphic = light != null ? light.GraphicMaterial : null;
            _baselineInk.material = graphic;
            _ink.material = graphic;
            _icon.material = graphic;
            _time.UseLight(light);
            for (int i = 0; i < LetterSlots; i++)
                _letters[i].UseLight(light);
            ReportBox();
        }

        protected override void Build(RectTransform root)
        {
            TMP_FontAsset font = Font();
            RectTransform strip = HairlineChrome.CreateRect(root, "Strip");
            RectTransform clock = HairlineChrome.CreateRect(root, "Clock");
            _stripGroup = strip.gameObject.AddComponent<CanvasGroup>();
            _clockGroup = clock.gameObject.AddComponent<CanvasGroup>();
            _baselineGlow = VisorFrameInk.Create(strip, "BaselineGlow", _baseline, true);
            _glow = VisorFrameInk.Create(strip, "Glow", _strokes, true);
            _baselineInk = VisorFrameInk.Create(strip, "BaselineInk", _baseline, false);
            _ink = VisorFrameInk.Create(strip, "Ink", _strokes, false);
            _baselineGlow.CostPart = _glow.CostPart = _baselineInk.CostPart = _ink.CostPart = VisorFrameCost.StripMesh;
            _timeGlow = VisorFrameInk.Create(clock, "TimeGlow", _timeBand, true);
            _timeGlow.CostPart = VisorFrameCost.StripMesh;
            _icon = VisorFrameSprite.Create(clock, "Icon");
            _icon.color = VisorFrameInk.ColourAt(ImmersiveStyle.Frame, VisorFrameLayout.ClockLevel);
            for (int i = 0; i < LetterSlots; i++)
            {
                _letters[i] = new VisorFrameLabel(strip, "Letter", font, VisorFrameLayout.LetterCap, VisorFrameLayout.LetterLevel,
                    TextAlignmentOptions.Baseline, ImmersiveStyle.Frame, topLine: true);
                _letters[i].Show(false);
            }

            _time = new VisorFrameLabel(clock, "Time", font, VisorFrameLayout.ClockCap, VisorFrameLayout.ClockLevel,
                TextAlignmentOptions.BaselineRight, ImmersiveStyle.Frame, topLine: true);
            _time.SetText(_text);
            _timeBandShown = true;
            _drawnHeading = _drawnStart = float.NaN;
            _drawnShown = -1;
            PlaceClock();
            DrawIcon();
            ShowClock();
            ApplyGroupAlpha();
        }

        // The clock's text and icon for the text's measured width; the strip follows the clock's reach.
        private void PlaceClock()
        {
            float width = _time.Measure();
            _clock = VisorFrameLayout.PlaceClock(width);
            _time.Place(_clock.Right, _clock.TextTop + VisorFrameLayout.ClockCap, _clock.Slope, -width / 2f);
            _icon.Place(_clock.SunX, _clock.SunY);
            DrawTimeBand();
            DrawStrip();
            ReportBox();
        }

        // The clock text's glow band, under the icon and the text in the clock's group.
        private void DrawTimeBand()
        {
            _timeBand.Clear();
            _time.AddBand(_timeBand);
            _timeGlow.SetVerticesDirty();
        }

        // Vanilla's clock icon, or its ship-leaving icon while the ship leaves early; re-read each frame, written on change.
        private void DrawIcon()
        {
            HUDManager hud = HUDManager.Instance;
            Sprite sprite = null;
            if (hud != null)
            {
                Image leaving = hud.shipLeavingEarlyIcon;
                Image clock = hud.clockIcon;
                sprite = _shipLeaving && leaving != null && leaving.sprite != null ? leaving.sprite
                    : clock != null ? clock.sprite : null;
            }

            _icon.Set(sprite, VisorFrameCompassModel.SunBox, -_clock.Slope);
        }

        // The clock's text and icon draw only while the quota animator shows the clock; the strip follows its own rule.
        private void ShowClock()
        {
            if (!Built)
                return;
            _time.Show(_visible);
            if (_icon.enabled != _visible)
                _icon.enabled = _visible;
            if (_timeBandShown != _visible)
            {
                _timeBandShown = _visible;
                DrawTimeBand();
            }
        }

        // The root takes the larger of the strip's and the clock's alphas and each part's group its share of it, so the strip
        // draws at the compass's alpha whatever the clock's is and the clock at its own. The box is reported again when either
        // part starts or stops showing.
        private void ApplyGroupAlpha()
        {
            float strip = VisorFrameCompassModel.StripAlpha(_compassShown, _compassAlpha);
            float clock = VisorFrameCompassModel.ClockAlpha(_visible, _alpha);
            float group = VisorFrameCompassModel.GroupAlpha(_visible, _alpha, strip);
            bool partsChanged = (strip > 0f) != _stripShows || (clock > 0f) != _clockShows;
            _stripShows = strip > 0f;
            _clockShows = clock > 0f;
            SetGroupAlpha(group);
            if (Built)
            {
                SetPartAlpha(_stripGroup, VisorFrameCompassModel.Share(strip, group));
                SetPartAlpha(_clockGroup, VisorFrameCompassModel.Share(clock, group));
            }

            if (partsChanged)
                ReportBox();
        }

        private static void SetPartAlpha(CanvasGroup group, float alpha)
        {
            if (group.alpha != alpha)
                group.alpha = alpha;
        }

        private void DrawStrip()
        {
            int shown = _compassShown ? 1 : 0;
            bool showChanged = shown != _drawnShown;
            if (!showChanged && _clock.StartX == _drawnStart && (!_compassShown || _heading == _drawnHeading))
                return;
            _drawnShown = shown;
            _drawnStart = _clock.StartX;
            _drawnHeading = _heading;
            VisorFrameCost.StripRebuilt();

            if (showChanged)
                DrawBaseline();
            _strokes.Clear();
            int count = VisorFrameCompassModel.Marks(_compassShown, _heading, _clock.StartX, _marks);
            int letter = 0;
            for (int i = 0; i < count; i++)
            {
                VisorFrameMark mark = _marks[i];
                bool minor = mark.Kind == VisorFrameMarkKind.Minor;
                _strokes.AddTick(mark.X, mark.BaseY, minor ? VisorFrameLayout.MinorTick : VisorFrameLayout.MajorTick,
                    (minor ? VisorFrameLayout.MinorLevel : VisorFrameLayout.MajorLevel) * mark.Fade,
                    VisorFrameLayout.CompassLineWidth, ImmersiveStyle.Frame);
                if (mark.Kind == VisorFrameMarkKind.Letter && letter < LetterSlots)
                {
                    VisorFrameLabel label = _letters[letter++];
                    label.SetText(VisorFrameLayout.LetterOf(mark.Heading));
                    label.SetLevel(VisorFrameLayout.LetterLevel * mark.Fade);
                    label.Place(mark.X, mark.BaseY + VisorFrameLayout.LetterRowTop + VisorFrameLayout.LetterCap, mark.Slope, 0f);
                    label.Show(true);
                    label.AddBand(_strokes);
                }
            }

            for (; letter < LetterSlots; letter++)
                _letters[letter].Show(false);
            _glow.SetVerticesDirty();
            _ink.SetVerticesDirty();
        }

        // The tape's rails from end to end through every rim sample between, fading over the strip's ends, and the index
        // notch on the lower rail at the centre: a lit fill with an outline that carries its edge, halo and glow. They do
        // not move with the heading, so they live in their own strokes and graphics, rebuilt only when the compass shows or
        // hides.
        private void DrawBaseline()
        {
            _baseline.Clear();
            if (_compassShown)
            {
                DrawRail(0f, 1f, VisorFrameLayout.CompassLineWidth);
                DrawRail(VisorFrameLayout.LowerRailGap, VisorFrameLayout.LowerRailLevel, VisorFrameLayout.LowerRailWidth);

                float x = VisorFrameLayout.CentreX;
                float rail = VisorFrameLayout.CompassBaseY(x) + VisorFrameLayout.LowerRailGap;
                float foot = rail + VisorFrameLayout.NotchFoot;
                float apex = rail - VisorFrameLayout.NotchHeight;
                float half = VisorFrameLayout.NotchHalfWidth;
                _baseline.BeginFill(VisorFrameInk.ColourAt(ImmersiveStyle.Frame, VisorFrameLayout.NotchLevel), true);
                _baseline.FillColumn(x - half, foot, foot);
                _baseline.FillColumn(x, apex, foot);
                _baseline.FillColumn(x + half, foot, foot);
                _baseline.EndFill();
                _baseline.Begin();
                _baseline.Point(x - half, foot, VisorFrameLayout.NotchLevel);
                _baseline.Point(x, apex, VisorFrameLayout.NotchLevel);
                _baseline.Point(x + half, foot, VisorFrameLayout.NotchLevel);
                _baseline.End(VisorFrameLayout.NotchOutline, true, ImmersiveStyle.Frame);
            }

            _baselineGlow.SetVerticesDirty();
            _baselineInk.SetVerticesDirty();
        }

        // One rail, gap px under the baseline, at share of the baseline's level and width px.
        private void DrawRail(float gap, float share, float width)
        {
            float fade = VisorFrameLayout.FadeShare * (VisorFrameLayout.StripRight - VisorFrameLayout.StripLeft);
            float inner = VisorFrameLayout.StripLeft + fade;
            float outer = VisorFrameLayout.StripRight - fade;
            _baseline.Begin();
            RailPoint(VisorFrameLayout.StripLeft, gap, share);
            RailPoint(inner, gap, share);
            for (int i = 0; i < VisorFrameRim.Samples; i++)
            {
                float x = VisorFrameRim.SampleX(i);
                if (x > inner && x < outer)
                    RailPoint(x, gap, share);
            }

            RailPoint(outer, gap, share);
            RailPoint(VisorFrameLayout.StripRight, gap, share);
            _baseline.End(width, false, ImmersiveStyle.Frame);
        }

        private void RailPoint(float x, float gap, float share) =>
            _baseline.Point(x, VisorFrameLayout.CompassBaseY(x) + gap, VisorFrameLayout.StripLevel(x) * share);

        // The top line's glow at the light's, on the tape's and the clock text's glow graphics; each rebuilds only when it
        // changed.
        private void FollowGlow()
        {
            float factor = VisorHudLight.Glow;
            float cap = VisorHudLight.GlowCap;
            if (_baselineGlow.SetGlow(factor, cap))
                _baselineGlow.SetVerticesDirty();
            if (_glow.SetGlow(factor, cap))
                _glow.SetVerticesDirty();
            if (_timeGlow.SetGlow(factor, cap))
                _timeGlow.SetVerticesDirty();
        }

        // The ink's box while the group shows: the strip's while the strip shows and the clock's while the clock shows,
        // without a margin; the light covers that box grown by the margin. While neither shows nothing is reported and the
        // light's region is parked.
        private void ReportBox()
        {
            if (!Built)
            {
                _visorInk?.Clear(this);
                return;
            }

            if (Shows && VisorFrameCompassModel.DrawnBounds(_stripShows, _clockShows, _clock, 0f,
                    out float left, out float top, out float right, out float bottom))
            {
                _visorInk?.Report(this, left, top, right, bottom);
                _light?.Cover(this, left - RegionMargin, top - RegionMargin, right + RegionMargin, bottom + RegionMargin,
                    VisorHudScanLook.TopLine);
            }
            else
            {
                _visorInk?.Clear(this);
                _light?.Uncover(this);
            }
        }

        public void UseInk(VisorInk ink)
        {
            if (!ReferenceEquals(ink, _visorInk))
                _visorInk?.Clear(this);
            _visorInk = ink;
            ReportBox();
        }

        protected override void ShowsChanged() => ReportBox();
    }
}
