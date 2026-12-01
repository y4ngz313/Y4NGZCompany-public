using System.Collections.Generic;
using GameNetcodeStuff;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// Draws <see cref="HudSurface.Vitals"/> on the Immersive frame: the health and stamina lines under the brow, and the
    /// utility slot it carries beside the frame hotbar's row.
    /// </summary>
    [ImmersiveSurface(HudSurface.Vitals, Carries = HudSurface.UtilitySlot)]
    internal sealed class VisorFrameVitalsRenderer : VisorFrameRenderer
    {
        private readonly List<VisorFrameAttachment> _attachments = new List<VisorFrameAttachment>(1);

        internal override bool HasLiveAttachment => VisorFrameAttachment.AnyLive(_attachments);

        public override HudSurfaceAttachment Attach(Transform root) =>
            VisorFrameAttachment.Open(new VisorFrameVitalsAttachment(), root, _attachments);
    }

    /// <summary>
    /// The frame's vitals (<see cref="IHudVitalsView"/> and <see cref="IVisorVitalsView"/>, fed by
    /// <c>NativePlayerHudController</c> as Hairline's Vitals prefab is): the authored lines
    /// (<see cref="ImmersiveThemePackage.MeshParts"/>, copied out of the bundle once) showing health and stamina, the
    /// health number, the three top-left texts (<see cref="VisorVitalsTexts"/>: the carried weight, the push-to-talk icon
    /// and the CRITICAL INJURY caption, each with the dark edge, leaning with the health track, the weight and the caption
    /// with the small warning triangle where they ask for it), the utility slot (<see cref="VisorFrameUtility"/>) and the
    /// Oxygen mod's level beside it (<see cref="VisorFrameOxygenRow"/>). Of the stock top-left it hides every piece no
    /// other claim owns (<see cref="VisorVitalsStock"/>): each child of vanilla's corner but the battery readout, the
    /// utility slot, the status text, the planet card, the clock and the compass, the weight's only while the weight draws
    /// and the Oxygen mod's meter only while the oxygen row draws, and outside it the push-to-talk icon and, while it
    /// draws, the caption; the corner itself stays vanilla's. The weight and the caption draw only while the bundle's small
    /// warning triangle copied (a bundle without it leaves both stock, and the icon still draws), whatever mod draws the
    /// stock weight; the caption also only while the health cue hook is applied
    /// (<see cref="VitalsHealthCuePatch.CueHookApplied"/>), since its cue comes through it. The number, the weight and the
    /// caption are top-line labels (<see cref="VisorFrameLabel"/>) whose glow bands draw with the lines' glow, again once a
    /// frame after one of them changed. Every edge, glow and halo
    /// draws before every ink. The lines and the number sit in a nested canvas of their own, so a stamina cut re-batches
    /// only them and nothing else on the glass re-batches them. A health change pulses the light over the health line and
    /// number; stamina never pulses. A change of the carried pounds raises the weight's level and settles it back, while
    /// <see cref="HudFeedbackSettings.Enabled"/>; a CriticalHit cue shows the caption flickering for a while and a
    /// HealFromCritical cue hides it. Motion runs on unscaled time, once a frame, from <see cref="SetAlpha"/>, which is the
    /// Vitals sub-layer's alpha as the controller fades and holds it.
    /// </summary>
    internal sealed class VisorFrameVitalsAttachment : VisorFrameAttachment, IHudVitalsView, IVisorVitalsView, IVisorInkUser
    {
        // The health number's level; its place and lean are VisorHealthNumber's.
        private const float NumberLevel = 1f;
        private const string WidestNumber = "100";
        private const float RegionMargin = 8f;
        private const float PulseMargin = 3f;
        private const int HealthChannel = 0;

        private readonly VisorFrameUtility _utility = new VisorFrameUtility();
        private readonly VisorFrameOxygenRow _oxygen = new VisorFrameOxygenRow();
        private readonly VisorFrameStrokes _bands = new VisorFrameStrokes(); // the number's, weight's and caption's glow bands
        // The parts as groups, copied on the first build that finds them all and kept for the attachment's life.
        private VisorMeshGroup _static;
        private VisorMeshGroup _health;
        private VisorMeshGroup _stamina;
        private VisorFrameBounds _lines; // every vitals part, frame px
        private VisorFrameBounds _healthLine; // the health parts, frame px
        private VisorFrameMeshPair _staticPair;
        private VisorFrameMeshPair _healthPair;
        private VisorFrameMeshPair _staminaPair;
        private VisorFrameLabel _number;
        private VisorFrameInk _textGlow;
        private bool _bandsDirty;
        // The small warning mark is in the bundle: the weight and the caption are the vitals' to draw and to hide.
        private bool _smallTriangle;
        private int _pounds = -1; // the carried weight in pounds; -1 until the first reading
        // The top-left texts: the small triangle as one group per use, the labels, the icon and what they were last fed.
        private VisorMeshGroup _weightMark;
        private VisorMeshGroup _captionMark;
        private VisorFrameLabel _weight;
        private VisorFrameLabel _caption;
        private VisorFrameMeshPair _weightTriangle;
        private VisorFrameMeshPair _captionTriangle;
        private VisorFrameSprite _micIcon;
        private string _weightStock; // the stock text last fed
        private float _weightWidth; // the shown text's width, frame px
        private VisorWeightStep _weightStep;
        private float _weightLevel = VisorVitalsTexts.WeightRest;
        private VisorWeightPulse _pulse;
        private bool _mic;
        private float _captionLevel = float.NaN; // the level last written; NaN until the labels are built
        private VisorCaptionRun _run;
        private VisorHudLight _light;
        private VisorInk _visorInk;
        private VisorHudPulseGate _healthGate;
        private float _numberWidth;
        private float _crossRight; // the authored cross's right ink edge, frame px
        private float _threeDigitSpacing; // px between the digits of "100" (0 or less)
        private int _hp = -1; // -1 until the first reading
        private float _sprint;
        // The first replay after attach (it ends with SetAlpha) records its values without a pulse.
        private bool _primed;

        internal VisorFrameVitalsAttachment()
            : base("VisorFrameVitals")
        {
        }

        // The lines and number exist: built, with every part found.
        private bool Drawn => Built && _staticPair != null;

        public void SetHealth(int hp)
        {
            hp = hp < 0 ? 0 : hp > 100 ? 100 : hp;
            if (hp == _hp)
                return;
            _hp = hp;
            // The reading changes only when vanilla's health does, so the frame before a hit never ends a fresh show.
            _run.Health(hp);
            if (!_run.Running)
                ApplyCaption(0f);
            if (!Drawn)
                return;

            _healthPair.SetValue(hp / 100f);
            ShowNumber(hp);
            if (_primed && _light != null)
            {
                VisorFrameBounds b = NumberBox(_healthLine);
                _light.Pulse(this, HealthChannel, 0, b.Left - PulseMargin, b.Top - PulseMargin, b.Right + PulseMargin,
                    b.Bottom + PulseMargin, ref _healthGate);
            }
        }

        public void SetSprint(float fill)
        {
            _sprint = fill;
            if (Drawn)
                _staminaPair.SetValue(fill);
        }

        /// <summary>The frame shows health as its line and number: nothing draws the missing share.</summary>
        public void SetDamage(float missing)
        {
        }

        /// <summary>The weight's stock text, shown upper-cased while the vitals draw the weight (<see cref="VisorVitalsTexts.WeightText"/>).</summary>
        public void SetWeight(string text)
        {
            if (string.Equals(text, _weightStock, System.StringComparison.Ordinal))
                return;
            _weightStock = text;
            ShowWeight();
        }

        /// <summary>
        /// The vitals draw no battery: a battery item's charge shows on its hotbar cell's or the utility slot's bar, and the
        /// stock meter is vanilla's, hidden only while the frame hotbar draws its bars (<see cref="VisorFrameHotbarAttachment.DrawsBars"/>).
        /// </summary>
        public void SetBattery(bool shown, float fill, string pct)
        {
        }

        /// <summary>The push-to-talk icon shows while vanilla's does, drawn from the sprite vanilla's holds.</summary>
        public void SetMic(bool on)
        {
            if (on == _mic)
                return;
            _mic = on;
            ShowMic();
        }

        public void SetUtility(bool shown, Sprite icon) => _utility.SetItem(shown, icon, _primed);

        public void SetUtilitySelected(bool selected) => _utility.SetHeld(selected, _primed);

        /// <summary>The carried pounds: the weight's colour step, and a change after the first reading raises its level.</summary>
        public void SetLoad(int pounds)
        {
            if (pounds == _pounds)
                return;
            _pounds = pounds;
            if (_pulse.Start(_primed, HudFeedbackSettings.Enabled, WeightDrawn, Time.unscaledTime))
                ApplyWeightLevel(VisorVitalsTexts.WeightLevel(0f));

            ShowWeight();
        }

        public void SetUtilityGauge(VisorHotbarGauge gauge) => _utility.SetGauge(gauge);

        public void SetOxygen(VisorHotbarGauge gauge) => _oxygen.Set(gauge);

        /// <summary>
        /// The controller's vitals alpha, once a frame: it also follows the light's strength (the overlay and the top line's
        /// glow) and the frame hotbar the utility slot and the oxygen row sit beside.
        /// </summary>
        public void SetAlpha(float alpha)
        {
            VisorHudLight.Follow();
            SetGroupAlpha(alpha);
            FollowGlow();
            _utility.Follow();
            _oxygen.Follow();
            TickTexts();
            if (_bandsDirty)
                DrawBands();
            _primed = true;
        }

        // The lines' and the texts' glow at the light's strength; nothing when it has not changed.
        private void FollowGlow()
        {
            if (_staticPair == null || !Built)
                return;
            float glow = VisorHudLight.Glow;
            float cap = VisorHudLight.GlowCap;
            _staticPair.SetGlow(glow, cap);
            _healthPair.SetGlow(glow, cap);
            _staminaPair.SetGlow(glow, cap);
            if (_textGlow.SetGlow(glow, cap))
                _textGlow.SetVerticesDirty();
        }

        // The shown texts' glow bands, under every ink.
        private void DrawBands()
        {
            _bandsDirty = false;
            if (!Drawn)
                return;
            _bands.Clear();
            _number.AddBand(_bands);
            _weight?.AddBand(_bands);
            _caption?.AddBand(_bands);
            _textGlow.SetVerticesDirty();
        }

        public override void UseLight(VisorHudLight light)
        {
            _light = light;
            if (!Built)
            {
                // The objects went with the root: the utility slot's root goes too, and the oxygen row forgets its own.
                _staticPair = _healthPair = _staminaPair = null;
                _textGlow = null;
                _number = null;
                _weight = _caption = null;
                _weightTriangle = _captionTriangle = null;
                _micIcon = null;
                _utility.Drop();
                _oxygen.Drop();
                return;
            }

            if (!Drawn)
                return;
            _staticPair.UseLight(light);
            _healthPair.UseLight(light);
            _staminaPair.UseLight(light);
            _number.UseLight(light);
            _weight?.UseLight(light);
            _caption?.UseLight(light);
            _weightTriangle?.UseLight(light);
            _captionTriangle?.UseLight(light);
            if (_micIcon != null)
                _micIcon.material = light != null ? light.GraphicMaterial : null;
            _oxygen.UseLight(light);
            ReportBox();
        }

        /// <summary>
        /// The stock pieces the frame replaces (<see cref="VisorVitalsStock"/>), never the corner itself; the hit flash
        /// handed back takes the alpha vanilla gives the local player's health now (<see cref="ReleasedStock"/>).
        /// </summary>
        protected override HudSurfaceAttachment ClaimStock(Transform stockRoot)
        {
            _smallTriangle = ImmersiveThemePackage.DrawsWarningTriangleSmall(ThemeBundlePrefabAssets.Instance);
            return VisorVitalsStock.Claim(stockRoot, () => _smallTriangle, () => VitalsHealthCuePatch.CueHookApplied,
                () => _oxygen.Drawn, ReleasedStock);
        }

        protected override void Build(RectTransform root)
        {
            if (_static == null && !CopyParts())
            {
                // Nothing draws, so the weight and the caption stay vanilla's.
                _smallTriangle = false;
                return;
            }

            CopySmallTriangle();

            root.gameObject.AddComponent<Canvas>();
            _staticPair = VisorFrameMeshPair.Create(root, "Static", _static);
            _healthPair = VisorFrameMeshPair.Create(root, "Health", _health);
            _staminaPair = VisorFrameMeshPair.Create(root, "Stamina", _stamina);
            _textGlow = VisorFrameInk.Create(root, "TextGlow", _bands, true);
            _textGlow.CostPart = VisorFrameCost.Mesh;
            // Each pair is its edge and halo, then its ink: the inks move behind every edge, glow and halo.
            _staticPair.Light.transform.SetAsLastSibling();
            _healthPair.Light.transform.SetAsLastSibling();
            _staminaPair.Light.transform.SetAsLastSibling();
            if (_hp >= 0)
                _healthPair.SetValue(_hp / 100f);
            _staminaPair.SetValue(_sprint);

            _number = new VisorFrameLabel(root, "HealthNumber", Font(), VisorHealthNumber.Cap, NumberLevel,
                TextAlignmentOptions.BaselineRight, ImmersiveStyle.Frame, topLine: true);
            _number.SetText(WidestNumber);
            _numberWidth = _number.Measure();
            _threeDigitSpacing = VisorHealthNumber.Spacing(_numberWidth, _crossRight);
            if (_hp >= 0)
                ShowNumber(_hp);
            else
                _number.SetText(string.Empty);
            // Leaned with the brow as the frame's other brow texts are.
            _number.Place(VisorHealthNumber.Right, VisorHealthNumber.Baseline, VisorHealthNumber.Slope, 0f);
            BuildTexts(root);
            _bandsDirty = true;

            _utility.Build(root.parent, Font());
            _oxygen.Build(root, Font(), _utility.InkLeft, Shows);
        }

        // Copies every part out of the bundle; false, and nothing kept, while one is missing.
        private bool CopyParts()
        {
            VisorMeshPart stat = ImmersiveThemePackage.Part(ImmersiveThemePackage.VitalsStatic);
            VisorMeshPart healthFill = ImmersiveThemePackage.Part(ImmersiveThemePackage.HealthFill);
            VisorMeshPart healthRest = ImmersiveThemePackage.Part(ImmersiveThemePackage.HealthRest);
            VisorMeshPart staminaFill = ImmersiveThemePackage.Part(ImmersiveThemePackage.StaminaFill);
            VisorMeshPart staminaRest = ImmersiveThemePackage.Part(ImmersiveThemePackage.StaminaRest);
            VisorMeshPart outline = ImmersiveThemePackage.Part(ImmersiveThemePackage.UtilityOutline);
            VisorMeshPart selected = ImmersiveThemePackage.Part(ImmersiveThemePackage.UtilitySelected);
            if (stat == null || healthFill == null || healthRest == null || staminaFill == null || staminaRest == null
                || outline == null || selected == null)
                return false;

            _static = AtTopLine(out VisorFrameBounds statBounds, stat);
            _health = AtTopLine(out _healthLine, healthFill, healthRest);
            _stamina = AtTopLine(out VisorFrameBounds staminaBounds, staminaFill, staminaRest);
            _crossRight = VisorHealthNumber.CrossRight(stat);
            _lines = statBounds.Union(_healthLine).Union(staminaBounds);
            _utility.SetParts(outline, selected);
            return true;
        }

        // The parts as one group where the vitals draw them, moved by VisorFrameLayout.TopLineShift from where vitals.fbx authors
        // them, and their bounds there, frame px.
        private static VisorMeshGroup AtTopLine(out VisorFrameBounds bounds, params VisorMeshPart[] parts)
        {
            var group = new VisorMeshGroup(parts);
            group.Place(0f, VisorFrameLayout.TopLineShift, 0f);
            bounds = VisorFrameBounds.Of(parts[0], -1);
            for (int i = 1; i < parts.Length; i++)
                bounds = bounds.Union(VisorFrameBounds.Of(parts[i], -1));
            bounds = bounds.Placed(0f, VisorFrameLayout.TopLineShift, 0f, 1f);
            return group;
        }

        // The lines', number's and top-left texts' box, frame px: the ink's own while the surface shows, and the light's
        // cover grown by the margin.
        private void ReportBox()
        {
            if (!Drawn)
            {
                _visorInk?.Clear(this);
                return;
            }

            VisorFrameBounds b = NumberBox(_lines).With(VisorVitalsTexts.CoverLeft, VisorVitalsTexts.CoverTop,
                VisorVitalsTexts.CoverRight, VisorVitalsTexts.CoverBottom);
            if (Shows)
                _visorInk?.Report(this, b.Left, b.Top, b.Right, b.Bottom);
            else
                _visorInk?.Clear(this);
            _light?.Cover(this, b.Left - RegionMargin, b.Top - RegionMargin, b.Right + RegionMargin, b.Bottom + RegionMargin,
                VisorHudScanLook.TopLine);
        }

        public void UseInk(VisorInk ink)
        {
            if (!ReferenceEquals(ink, _visorInk))
                _visorInk?.Clear(this);
            _visorInk = ink;
            _utility.UseInk(ink);
            _oxygen.UseInk(ink);
            ReportBox();
        }

        protected override void ShowsChanged()
        {
            ReportBox();
            _oxygen.ShowsChanged(Shows);
        }

        // The widest number's box, its left end lifted by the lean, joined to bounds.
        private VisorFrameBounds NumberBox(VisorFrameBounds bounds) =>
            bounds.With(VisorHealthNumber.Right - _numberWidth, VisorHealthNumber.Top(_numberWidth), VisorHealthNumber.Right,
                VisorHealthNumber.Baseline);

        // The small triangle's part copied once into a group per use; the weight and the caption are the vitals' only while
        // it is there, so the claim follows the copy.
        private void CopySmallTriangle()
        {
            bool gate = ImmersiveThemePackage.DrawsWarningTriangleSmall(ThemeBundlePrefabAssets.Instance);
            if (gate && _weightMark == null)
            {
                VisorMeshPart part = ImmersiveThemePackage.Part(ImmersiveThemePackage.WarningTriangleSmall);
                if (part != null)
                {
                    _weightMark = new VisorMeshGroup(part);
                    _captionMark = new VisorMeshGroup(part);
                }
            }

            _smallTriangle = gate && _weightMark != null;
        }

        // The icon always; the weight and the caption with their triangles while the small triangle copied. Each text is
        // given what it was last fed.
        private void BuildTexts(RectTransform root)
        {
            _weight = _caption = null;
            _weightTriangle = _captionTriangle = null;
            _micIcon = VisorFrameSprite.Create(root, "PushToTalk", ink: true);
            _micIcon.color = VisorFrameSpriteInk.Tint(VisorVitalsTexts.IconLevel);
            _micIcon.Place(VisorVitalsTexts.IconX, VisorVitalsTexts.IconY);
            _micIcon.material = _light != null ? _light.GraphicMaterial : null;
            ShowMic();
            if (!_smallTriangle)
                return;

            TMP_FontAsset font = Font();
            _weight = new VisorFrameLabel(root, "Weight", font, VisorVitalsTexts.WeightCap, _weightLevel,
                TextAlignmentOptions.BaselineRight, ImmersiveStyle.Frame, edgeClear: VisorVitalsTexts.EdgeClearPx, topLine: true);
            _weight.SetSpacing(VisorVitalsTexts.WeightGap);
            _weight.Place(VisorVitalsTexts.WeightRight, VisorVitalsTexts.WeightBaselineAt(VisorVitalsTexts.WeightRight),
                VisorVitalsTexts.Lean, 0f);
            _weightTriangle = VisorFrameMeshPair.Create(root, "WeightTriangle", _weightMark);
            _weightTriangle.Light.transform.SetAsLastSibling();
            _weightMark.SetLevel(0, _weightLevel);
            _weightStep = VisorWeightStep.Ink;
            ShowWeight();
            if (!VitalsHealthCuePatch.CueHookApplied)
                return;

            _caption = new VisorFrameLabel(root, "Caption", font, VisorVitalsTexts.CaptionCap, VisorVitalsTexts.FlickerHigh,
                TextAlignmentOptions.BaselineLeft, ImmersiveStyle.Warning, edgeClear: VisorVitalsTexts.EdgeClearPx, topLine: true);
            _caption.SetSpacing(VisorVitalsTexts.CaptionGap);
            _caption.SetText(VisorVitalsTexts.CaptionText);
            _caption.Place(VisorVitalsTexts.CaptionX, VisorVitalsTexts.CaptionBaselineAt(VisorVitalsTexts.CaptionX),
                VisorVitalsTexts.Lean, 0f);
            _captionTriangle = VisorFrameMeshPair.Create(root, "CaptionTriangle", _captionMark);
            _captionTriangle.Light.transform.SetAsLastSibling();
            _captionTriangle.Place(VisorVitalsTexts.CaptionTriangleX, VisorVitalsTexts.CaptionBaselineAt(VisorVitalsTexts.CaptionTriangleX),
                VisorVitalsTexts.Lean);
            _captionLevel = float.NaN;
            ApplyCaption(_run.Advance(Time.unscaledTime));
        }

        // The weight is the vitals' to draw: its text built, which needs the small triangle.
        private bool WeightDrawn => Drawn && _weight != null;

        // The weight's text, colour and triangle from what was fed; the text is measured and the triangle moved only when
        // the text changed. None while the text is empty.
        private void ShowWeight()
        {
            if (!WeightDrawn)
                return;

            string text = VisorVitalsTexts.WeightText(_weightStock);
            bool shown = text.Length > 0;
            _weight.Show(shown);
            bool textChanged = _weight.SetText(text);
            _bandsDirty = true;
            VisorWeightStep step = VisorVitalsTexts.Step(_pounds);
            if (step != _weightStep)
            {
                _weightStep = step;
                _weight.SetColour(step == VisorWeightStep.Ink ? ImmersiveStyle.Frame : ImmersiveStyle.Warning);
            }

            bool triangle = shown && step == VisorWeightStep.WarningTriangle;
            if (_weightTriangle.Light.enabled != triangle)
                _weightTriangle.Under.enabled = _weightTriangle.Light.enabled = triangle;
            if (!shown)
                return;

            if (textChanged)
                _weightWidth = _weight.Measure();
            if (triangle)
            {
                float x = VisorVitalsTexts.WeightTriangleX(_weightWidth);
                _weightTriangle.Place(x, VisorVitalsTexts.WeightBaselineAt(x), VisorVitalsTexts.Lean);
            }
        }

        // The icon from the sprite vanilla's PTTIcon holds, set again only when that sprite changed, so its ink copy is
        // made once; it shows while the mic is on and is culled while it is off, which keeps the copy. A culled graphic
        // skips its rebuilds and stays dirty, and writing cull by hand does not queue it again: OnCullingChanged does, so
        // the geometry of a sprite set or copied while culled is built when the icon shows.
        private void ShowMic()
        {
            if (!Drawn || _micIcon == null)
                return;

            HUDManager hud = HUDManager.Instance;
            Sprite sprite = hud != null && hud.PTTIcon != null ? hud.PTTIcon.sprite : null;
            _micIcon.Set(sprite, VisorVitalsTexts.IconBox, -VisorVitalsTexts.Lean);
            CanvasRenderer renderer = _micIcon.canvasRenderer;
            if (renderer.cull == _mic)
            {
                renderer.cull = !_mic;
                if (_mic)
                    _micIcon.OnCullingChanged();
            }
        }

        // The weight's level on its text and its triangle, written on change.
        private void ApplyWeightLevel(float level)
        {
            if (level == _weightLevel)
                return;
            _weightLevel = level;
            if (!Drawn || _weight == null)
                return;

            _weight.SetLevel(level);
            _bandsDirty = true;
            if (_weightMark.SetLevel(0, level))
                Dirty(_weightTriangle);
        }

        // The caption's level on its text and its triangle, written on change; none at 0.
        private void ApplyCaption(float level)
        {
            if (level == _captionLevel)
                return;
            _captionLevel = level;
            if (!Drawn || _caption == null)
                return;

            bool shown = level > 0f;
            _caption.Show(shown);
            _bandsDirty = true;
            if (_captionTriangle.Light.enabled != shown)
                _captionTriangle.Under.enabled = _captionTriangle.Light.enabled = shown;
            if (!shown)
                return;

            _caption.SetLevel(level);
            if (_captionMark.SetLevel(0, level))
                Dirty(_captionTriangle);
        }

        private static void Dirty(VisorFrameMeshPair pair)
        {
            pair.Under.SetVerticesDirty();
            pair.Light.SetVerticesDirty();
        }

        // Once a frame: the icon's sprite, the weight's pulse settling and the caption's flicker, each writing only while
        // it runs or when its value changed.
        private void TickTexts()
        {
            ShowMic();
            if (!_pulse.Running && !_run.Running)
                return;

            float now = Time.unscaledTime;
            if (_pulse.Running)
                ApplyWeightLevel(_pulse.Advance(now));
            if (_run.Running)
                ApplyCaption(_run.Advance(now));
        }

        /// <summary>
        /// A CriticalHit cue shows the caption for <see cref="VisorVitalsTexts.CaptionSeconds"/>, again from the start if it
        /// already shows; a HealFromCritical cue hides it at once. No cue has a length.
        /// </summary>
        public override float Play(HudMotionCue cue)
        {
            if (cue == HudMotionCue.CriticalHit)
            {
                _run.Trigger(Time.unscaledTime);
                ApplyCaption(VisorVitalsTexts.CaptionLevel(0f));
            }
            else if (cue == HudMotionCue.HealFromCritical)
            {
                _run.Heal();
                ApplyCaption(0f);
            }

            return 0f;
        }

        // The number's text; "100" alone is tightened so its left end clears the cross.
        private void ShowNumber(int hp)
        {
            _number.SetSpacing(hp >= VisorHealthNumber.ThreeDigitFrom ? _threeDigitSpacing : 0f);
            _number.SetText(VisorHealthNumber.Text(hp));
            _bandsDirty = true;
        }

        // A stock node's claim let go: the hit flash's group got back the alpha it had when claimed, but vanilla writes
        // that alpha only when health changes, so it is written from the health now unless another holder still hides it.
        private static void ReleasedStock(Transform node)
        {
            HUDManager hud = HUDManager.Instance;
            CanvasGroup selfRed = hud != null ? hud.selfRedCanvasGroup : null;
            if (selfRed == null || node != selfRed.transform || HudSuppressionRegistry.IsSuppressed(selfRed))
                return;
            PlayerControllerB player = LocalPlayer();
            if (player != null)
                selfRed.alpha = VisorVitalsStock.SelfRedAlpha(player.health);
        }

        private static PlayerControllerB LocalPlayer()
        {
            PlayerControllerB player = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            if (player == null && StartOfRound.Instance != null)
                player = StartOfRound.Instance.localPlayerController;
            return player;
        }
    }

    /// <summary>
    /// The vitals' utility slot on the glass, a light member of its own: the authored outline, the selected one while the
    /// slot is held, with the item's icon in it, beside the frame hotbar's row
    /// (<see cref="VisorFrameHotbarModel.UtilityAnchor"/>) at the row's fit and on the cells' bottom line, at that row's alpha
    /// (<see cref="VisorFrameHotbarAttachment.Alpha"/>) as vanilla fades the slot with the inventory. It draws while
    /// vanilla shows the slot and a frame hotbar is on the glass (<see cref="VisorFrameHotbarAttachment.Shown"/>), under
    /// its own root on the plane, outside the vitals' group and canvas. Over the outline, while that hotbar draws its bars
    /// (<see cref="VisorFrameHotbarAttachment.DrawsBars"/>), the item has a gauge and the slot is held or easing from held
    /// (<see cref="VisorHotbarGauge.Readout"/>), it draws the item's bar as a cell's (<see cref="VisorFrameHotbarBar"/>
    /// from the hotbar's parts, at full fit, under a canvas of its own; <see cref="VisorFrameHotbarBars.PlaceOverUtility"/>),
    /// at its held weight's levels; its cover grows to the bar and a low charge's mark. It
    /// moves only when the row's count or fit changes. Holding the slot or leaving it eases its held weight over
    /// <see cref="VisorSlotFade.Duration"/>, at once before the first
    /// alpha and while the slot does not show: the outlines crossfade (<see cref="Outlines"/>) and the bar's levels follow.
    /// A new item, or the slot becoming held, pulses it.
    /// </summary>
    internal sealed class VisorFrameUtility : IVisorHudLightMember
    {
        private const float IconBox = 0.68f; // the icon's box, share of the outline's height
        private const float RegionMargin = 8f;
        private const float PulseMargin = 3f;
        private const int Channel = 0;
        private const int BarSlot = 0; // the item's slot in _bars

        private readonly VisorFrameHotbarBars _bars = new VisorFrameHotbarBars();

        private VisorMeshGroup _outline;
        private VisorMeshGroup _selected;
        private float _outlineLevel; // the plain outline's own level
        private float _selectedLevel; // the selected outline's own level
        private VisorFrameBounds _parts; // both outlines, part px with y down
        private VisorFrameBounds _ink; // the plain outline's ink, part px with y down: the cell the icon sits in
        private RectTransform _root;
        private CanvasGroup _group;
        private VisorFrameMeshPair _outlinePair;
        private VisorFrameMeshPair _selectedPair;
        private VisorFrameSprite _icon;
        private VisorHudLight _light;
        private VisorInk _visorInk;
        private bool _visible; // the slot's group alpha is above 0
        private VisorHudPulseGate _gate;
        private Sprite _sprite;
        private bool _shown;
        private bool _held;
        private VisorSlotFade _fade; // held
        private float _lit; // the held weight as last stepped: 0 at rest, 1 held
        private bool _drawn;
        private int _placedCount = -1;
        private float _placedScale = float.NaN;
        private VisorFrameHotbarModel _row; // the shown hotbar's layout the slot last followed
        private float _shear;
        private float _iconBox;
        private VisorFrameBounds _placed; // frame px at the last placement
        private TMP_FontAsset _font;
        // The shown hotbar's bar parts while it draws its bars, else null; the bar is made from them on its first draw.
        private VisorMeshPart[] _barParts;
        private VisorFrameHotbarBar _bar;
        private bool _barShown;
        private VisorHotbarBarPlace _barPlace;

        /// <summary>The outlines' arrays, plain and selected, kept for the slot's life.</summary>
        internal void SetParts(VisorMeshPart outline, VisorMeshPart selected)
        {
            _outline = new VisorMeshGroup(outline);
            _selected = new VisorMeshGroup(selected);
            _outlineLevel = outline.Level;
            _selectedLevel = selected.Level;
            _parts = VisorFrameBounds.Of(outline, -1).Union(VisorFrameBounds.Of(selected, -1));
            _ink = VisorFrameBounds.Of(outline, VisorMeshPart.InkBand);
        }

        /// <summary>The plain outline's ink's left edge, part px with y down, after <see cref="SetParts"/>: the oxygen row keeps its distance from it.</summary>
        internal float InkLeft => _ink.Left;

        /// <summary>
        /// Builds the slot's objects under <paramref name="plane"/>, hidden until <see cref="Follow"/> finds a row, and joins
        /// the light; its bar's number takes <paramref name="font"/>.
        /// </summary>
        internal void Build(Transform plane, TMP_FontAsset font)
        {
            _font = font;
            _bar = null;
            _barShown = false;
            _root = HairlineChrome.CreateRect(plane, "VisorFrameUtility");
            _group = _root.gameObject.AddComponent<CanvasGroup>();
            _group.interactable = false;
            _group.blocksRaycasts = false;
            _group.alpha = 0f;
            _outlinePair = VisorFrameMeshPair.Create(_root, "Outline", _outline);
            _selectedPair = VisorFrameMeshPair.Create(_root, "Selected", _selected);
            _outlinePair.Light.transform.SetAsLastSibling();
            _selectedPair.Light.transform.SetAsLastSibling();
            _icon = VisorFrameSprite.Create(_root, "Icon", ink: true);
            _icon.color = VisorFrameSpriteInk.Tint(VisorFrameLayout.UtilityIconLevel);
            Show(false);
            _fade.Snap(_held);
            _placedCount = -1;
            _placedScale = float.NaN;
            VisorHudLight.Join(this);
            Follow();
        }

        /// <summary>Leaves the light and destroys the slot's objects, if it has any.</summary>
        internal void Drop()
        {
            if ((object)_root == null)
                return;

            VisorHudLight.Leave(this);
            if (_root != null)
                Object.DestroyImmediate(_root.gameObject);
            _root = null;
            _group = null;
            _outlinePair = _selectedPair = null;
            _icon = null;
            _bar = null;
            _barShown = false;
            _light = null;
            _drawn = false;
            _visible = false;
            _visorInk?.Clear(this);
        }

        /// <summary>Vanilla's slot: shown with its frame, and its item's icon; a new item pulses when <paramref name="pulse"/>.</summary>
        internal void SetItem(bool shown, Sprite icon, bool pulse)
        {
            bool newItem = !ReferenceEquals(icon, _sprite) && icon != null;
            if (shown == _shown && ReferenceEquals(icon, _sprite))
                return;

            _shown = shown;
            _sprite = icon;
            Follow();
            if (pulse && newItem)
                Pulse();
        }

        /// <summary>
        /// The local player holds the slot; becoming held pulses when <paramref name="pulse"/>. The held weight eases toward
        /// it while the slot shows and <paramref name="pulse"/> (the attachment primed), else shows it at once.
        /// </summary>
        internal void SetHeld(bool held, bool pulse)
        {
            if (held == _held)
                return;

            _held = held;
            if (pulse && _visible)
                _fade.Set(held, Time.unscaledTime);
            else
                _fade.Snap(held);
            StepFade();
            DrawBar();
            if (_root != null)
                Show(_drawn);
            if (pulse && held)
                Pulse();
        }

        /// <summary>
        /// The item's gauge, of which the slot shows only its <see cref="VisorHotbarGauge.Readout"/> while held or easing
        /// from held; its bar redraws only when what it shows changed.
        /// </summary>
        internal void SetGauge(VisorHotbarGauge gauge)
        {
            if (_bars.Set(BarSlot, gauge.Readout(_fade.Shows(_lit))))
                DrawBar();
        }

        /// <summary>
        /// Follows the frame hotbar on the glass, once a frame: draws beside its row while vanilla shows the slot, at its
        /// alpha, and steps the held weight, relighting the outlines and the bar while it moves.
        /// </summary>
        internal void Follow()
        {
            if (_root == null)
                return;

            bool relit = StepFade();
            VisorFrameHotbarAttachment bar = VisorFrameHotbarAttachment.Shown;
            VisorFrameHotbarModel row = bar != null ? bar.Layout : null;
            float x = 0f, y = 0f, shear = 0f;
            bool drawn = _shown && row != null && row.UtilityAnchor(out x, out y, out shear);
            bool redraw = drawn != _drawn;
            if (drawn && !ReferenceEquals(row, _row))
            {
                _row = row;
                redraw = true;
            }

            if (drawn && (row.Count != _placedCount || row.Scale != _placedScale))
            {
                Place(row.Count, x, y, shear, row.Scale);
                redraw = true;
            }

            Show(drawn);
            VisorMeshPart[] parts = drawn && bar.DrawsBars ? bar.BarParts : null;
            if (!ReferenceEquals(parts, _barParts))
            {
                _barParts = parts;
                _bars.SetMarkDrawn(parts != null && parts[VisorFrameHotbarBar.MarkPart] != null);
                redraw = true;
            }

            if (redraw)
                DrawBar();
            else if (relit && _barShown)
                _bar.Light(_bars, BarSlot, _lit);
            float alpha = drawn ? bar.Alpha : 0f;
            if (_group.alpha != alpha)
                _group.alpha = alpha;
            if ((alpha > 0f) != _visible)
            {
                _visible = alpha > 0f;
                ReportBox();
            }
        }

        /// <summary>The alpha the slot's ink shows at: its group's; 0 without objects.</summary>
        public float LightAlpha => _group != null ? _group.alpha : 0f;

        public void UseLight(VisorHudLight light)
        {
            _light = light;
            if (_root == null)
                return;

            _outlinePair.UseLight(light);
            _selectedPair.UseLight(light);
            _icon.material = light != null ? light.GraphicMaterial : null;
            _bar?.UseLight(light);
            ReportBox();
        }

        /// <summary>The frame's ink registry, or null; the slot's box leaves the old one and shows in the new at once.</summary>
        internal void UseInk(VisorInk ink)
        {
            if (!ReferenceEquals(ink, _visorInk))
                _visorInk?.Clear(this);
            _visorInk = ink;
            ReportBox();
        }

        private void Place(int count, float x, float y, float shear, float scale)
        {
            _placedCount = count;
            _placedScale = scale;
            _shear = shear;
            _outlinePair.Place(x, y, shear, scale);
            _selectedPair.Place(x, y, shear, scale);
            _placed = _parts.Placed(x, y, shear, scale);
            float centreX = (_ink.Left + _ink.Right) / 2f;
            float centreY = (_ink.Top + _ink.Bottom) / 2f;
            _icon.Place(x + scale * centreX, y + scale * centreY + shear * scale * centreX);
            _iconBox = IconBox * (_ink.Bottom - _ink.Top) * scale;
            ReportBox();
        }

        // The outlines at the held weight and the icon while drawn; nothing otherwise. Writes only on change.
        private void Show(bool drawn)
        {
            bool changed = drawn != _drawn;
            _drawn = drawn;
            Outlines(_outlinePair, _selectedPair, _outlineLevel, _selectedLevel, drawn, _lit);
            _icon.Set(drawn ? _sprite : null, _iconBox, -_shear);
            if (changed)
                ReportBox();
        }

        // The held weight now; true when it moved since the last step.
        private bool StepFade()
        {
            float lit = _fade.Weight(Time.unscaledTime);
            if (lit == _lit)
                return false;
            _lit = lit;
            return true;
        }

        // The item's bar over the outline while the slot draws, the shown hotbar draws its bars and the item has a bar (a
        // gauge other than a pull prompt, which only a cell draws), else hidden, at the held weight's levels; called only on
        // a change of the gauge's drawn values, the hold, the placement or either condition.
        private void DrawBar()
        {
            if (_root == null)
                return;

            VisorHotbarGaugeKind kind = _bars.Kind(BarSlot);
            bool shown = _drawn && _barParts != null && kind != VisorHotbarGaugeKind.None && kind != VisorHotbarGaugeKind.Pull;
            if (shown)
            {
                if (_bar == null)
                {
                    // Under a canvas of its own, so a new number re-batches only the bar; the slot's group still fades it.
                    RectTransform root = HairlineChrome.CreateRect(_root, "Bar");
                    root.gameObject.AddComponent<Canvas>();
                    _bar = new VisorFrameHotbarBar(root, _barParts, _font, null, _light);
                }

                _bar.SetNumber(_bars, BarSlot);
                _bars.PlaceOverUtility(_row, BarSlot, _ink.Left, _ink.Top, _ink.Right, out _barPlace);
                _bar.Draw(_bars, BarSlot, _barPlace, _lit, 1f);
            }
            else
            {
                _bar?.Hide();
            }

            _barShown = shown;
            ReportBox();
        }

        internal static void Enable(VisorFrameMeshPair pair, bool on)
        {
            if (pair.Under.enabled != on)
                pair.Under.enabled = on;
            if (pair.Light.enabled != on)
                pair.Light.enabled = on;
        }

        /// <summary>
        /// The <paramref name="plain"/> and <paramref name="selected"/> outlines at lit weight <paramref name="lit"/> while
        /// <paramref name="drawn"/>, each part's own level <paramref name="plainLevel"/> and <paramref name="selectedLevel"/>:
        /// at 0 the plain one alone and at 1 the selected one alone, each at its own level; between them both, the plain at
        /// its level times 1 - <paramref name="lit"/> and the selected at its level times <paramref name="lit"/>. Writes only
        /// on change.
        /// </summary>
        internal static void Outlines(VisorFrameMeshPair plain, VisorFrameMeshPair selected, float plainLevel,
            float selectedLevel, bool drawn, float lit)
        {
            Enable(plain, drawn && lit < 1f);
            Enable(selected, drawn && lit > 0f);
            SetLevel(plain, plainLevel * (1f - lit));
            SetLevel(selected, selectedLevel * lit);
        }

        // The pair's one part at `level`; both graphics redraw when it changed.
        private static void SetLevel(VisorFrameMeshPair pair, float level)
        {
            if (!pair.Group.SetLevel(0, level))
                return;
            pair.Under.SetVerticesDirty();
            pair.Light.SetVerticesDirty();
        }

        private void Pulse()
        {
            if (_light == null || _root == null || !_drawn)
                return;
            _light.Pulse(this, Channel, 0, _placed.Left - PulseMargin, _placed.Top - PulseMargin, _placed.Right + PulseMargin,
                _placed.Bottom + PulseMargin, ref _gate);
        }

        // The slot's box, frame px, grown by the bar while it shows: the ink's own while the slot draws and shows, and the
        // light's cover grown by the margin while it draws.
        private void ReportBox()
        {
            if (_root == null || !_drawn)
            {
                _visorInk?.Clear(this);
                return;
            }

            float left = _placed.Left, top = _placed.Top, right = _placed.Right;
            if (_barShown)
                VisorFrameHotbarBars.Grow(_barPlace, ref left, ref top, ref right);
            if (_visible)
                _visorInk?.Report(this, left, top, right, _placed.Bottom);
            else
                _visorInk?.Clear(this);
            _light?.Cover(this, left - RegionMargin, top - RegionMargin, right + RegionMargin, _placed.Bottom + RegionMargin);
        }
    }

    /// <summary>A rectangle in frame px (y down), or in a part's own px with its y turned down.</summary>
    internal readonly struct VisorFrameBounds
    {
        internal readonly float Left, Top, Right, Bottom;

        internal VisorFrameBounds(float left, float top, float right, float bottom)
        {
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
        }

        /// <summary>
        /// The extent of <paramref name="part"/>'s vertices in <paramref name="band"/>; for -1, of every band but the glow
        /// (<see cref="VisorMeshPart.GlowBand"/>), whose soft light reaches well past the strokes and claims no room.
        /// </summary>
        internal static VisorFrameBounds Of(VisorMeshPart part, int band)
        {
            float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
            for (int i = 0; i < part.Positions.Length; i++)
            {
                int at = part.BandOf(i);
                if (band >= 0 ? at != band : at == VisorMeshPart.GlowBand)
                    continue;
                float x = part.Positions[i].x;
                float y = -part.Positions[i].y;
                left = Mathf.Min(left, x);
                right = Mathf.Max(right, x);
                top = Mathf.Min(top, y);
                bottom = Mathf.Max(bottom, y);
            }

            return new VisorFrameBounds(left, top, right, bottom);
        }

        internal VisorFrameBounds Union(VisorFrameBounds other) =>
            new VisorFrameBounds(Mathf.Min(Left, other.Left), Mathf.Min(Top, other.Top), Mathf.Max(Right, other.Right),
                Mathf.Max(Bottom, other.Bottom));

        internal VisorFrameBounds With(float left, float top, float right, float bottom) =>
            Union(new VisorFrameBounds(left, top, right, bottom));

        /// <summary>
        /// This part-px rectangle placed as <see cref="VisorMeshGroup.Place"/> places its part: the frame px rectangle that
        /// holds its four corners.
        /// </summary>
        internal VisorFrameBounds Placed(float offsetX, float offsetY, float shear, float scale)
        {
            float left = offsetX + scale * Left;
            float right = offsetX + scale * Right;
            float leftTop = offsetY + scale * Top + shear * scale * Left;
            float leftBottom = offsetY + scale * Bottom + shear * scale * Left;
            float rightTop = offsetY + scale * Top + shear * scale * Right;
            float rightBottom = offsetY + scale * Bottom + shear * scale * Right;
            return new VisorFrameBounds(left, Mathf.Min(leftTop, rightTop), right, Mathf.Max(leftBottom, rightBottom));
        }
    }
}
