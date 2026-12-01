using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.Fonts;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// Hairline's compact ammo display (C2) on BetterArmory's ammo row, bound to the stretched host
    /// <c>Y4NGZUpgrades_AmmoCounterHost</c> and reaching its two rows, <c>AmmoCounter</c> and
    /// <c>ThrowableWidget</c>, by name. BetterArmory keeps every position, size, CanvasGroup, active state and
    /// fade and lays its rows out compact while Hairline holds the claim; the two meet only through Core's
    /// <see cref="HudAmmoReadout"/>.
    ///
    /// <para><b>Active only with a publisher.</b> An owned ticker (<see cref="HairlineUpgradesHudLook.AmmoTicker"/>)
    /// polls <see cref="HudAmmoReadout.HasPublisher"/> and <see cref="HudAmmoReadout.Version"/> every frame. With a
    /// publisher the attachment claims the compact layout for the ticker, registers the host with
    /// <see cref="UpgradesThemeCoverage"/>, hides the counter's own parts through the ledger, draws the ammo
    /// part (<see cref="HairlineAmmoPartView"/>) from the published values, styles the throwable row and draws the
    /// envelope's corner marks. Without one (an older BetterArmory, or its shutdown) nothing is claimed,
    /// covered, hidden or styled and BetterArmory's stock rows show.</para>
    ///
    /// <para><b>Throwable row.</b> The plate stays off; the icon is Ink, the swap icon and the swap mark InkDim,
    /// the label and the count Ink, the throw key and the swap hint InkDim, the held-kind underline Accent; the
    /// texts take the Hairline font on the HUD clock's underlaid material, and the throw key, count and swap hint
    /// fixed type sizes with TMP auto-size off. The icons and the underline get Hairline's drop shadow. The swap
    /// hint is inked through <see cref="HairlineTextInk"/>, since BetterArmory rewrites its color every frame of
    /// the swap flash.</para>
    ///
    /// <para>Deactivation, disposal and a failure release the claim, remove the owned chrome and the added
    /// shadows, take the text hooks off, roll the ledger back, release the underlaid material and the coverage,
    /// in that order. A failure logs once and leaves the rows stock for the attachment's life. Every cue
    /// returns 0.</para>
    /// </summary>
    internal sealed class HairlineAmmoRowAttachment : HudAttachmentBase
    {
        private readonly RectTransform _host;
        private readonly HudStockRestoreLedger _ledger = new HudStockRestoreLedger();
        private readonly HashSet<Component> _tracked = new HashSet<Component>();
        private readonly List<HairlineTextInk> _inks = new List<HairlineTextInk>();
        private readonly List<TMP_Text> _styledTexts = new List<TMP_Text>();
        private readonly List<Shadow> _shadows = new List<Shadow>();
        private readonly HairlineAmmoMotion _motion = new HairlineAmmoMotion();
        private GameObject _ticker;
        private TMP_FontAsset _font;
        private Material _underlaid;
        private RectTransform _counter;
        private HairlineAmmoPartView _ammoPart;
        private RectTransform _throwable;
        private RectTransform _throwableMarks;
        private GameObject _throwableOpening;
        private GameObject _throwableClosing;
        private bool _active;
        private bool _covered;
        private bool _failed;
        private bool _dirty;
        private bool _animating;
        private int _seenVersion;
        private int _failuresReported;

        private HairlineAmmoRowAttachment(RectTransform host)
        {
            _host = host;
            OnRestore(Deactivate);
        }

        /// <summary>Attaches to <paramref name="host"/>; a failure part-way rolls back what it did and rethrows.</summary>
        internal static HairlineAmmoRowAttachment Attach(RectTransform host)
        {
            var attachment = new HairlineAmmoRowAttachment(host);
            try
            {
                RectTransform ticker = attachment.Own(HairlineChrome.CreateRect(host, HairlineUpgradesHudLook.AmmoTicker));
                ticker.gameObject.AddComponent<HairlineAmmoTicker>().Attachment = attachment;
                attachment._ticker = ticker.gameObject;
                attachment.Step(false);
            }
            catch
            {
                attachment.Dispose();
                throw;
            }

            return attachment;
        }

        /// <summary>Re-asserts the stock overrides (change-guarded) and styles rows and parts built since the last pass.</summary>
        public override void Refresh() => Step(true);

        /// <summary>The ticker's per-frame pass: two compares unless the publisher, a value or a fade moved.</summary>
        internal void Tick() => Step(false);

        /// <summary>
        /// The ticker is enabled again after BetterArmory hid and showed its host: the readings published meanwhile
        /// were never seen, so the next one snaps (no shot flash, no low fade from the stale reading) and is read
        /// even if the version has not moved.
        /// </summary>
        internal void Resume()
        {
            if (IsDisposed)
                return;
            _motion.Reset();
            _dirty = true;
        }

        private void Step(bool restyle)
        {
            if (IsDisposed || _failed || _host == null)
                return;

            try
            {
                float now = Time.unscaledTime;
                if (HudAmmoReadout.HasPublisher != _active)
                {
                    if (_active)
                        Deactivate();
                    else
                        Activate(now);
                    return;
                }

                if (!_active)
                    return;

                if (restyle)
                {
                    _ledger.ReapplyAll();
                    ResolveRows();
                    ReportLedgerFailures();
                }

                if (_underlaid == null)
                    AcquireUnderlay();

                if (_dirty || HudAmmoReadout.Version != _seenVersion)
                {
                    ShowReadout(now);
                    return;
                }

                bool animating = _motion.IsAnimating(now);
                // One more sample after the last animated frame settles the end colors.
                if ((animating || _animating) && _ammoPart != null && _ammoPart.IsAlive)
                    _ammoPart.Sample(_motion, now);
                _animating = animating;
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }

        private void Activate(float now)
        {
            _active = true;
            HudAmmoReadout.RequestCompact(_ticker);
            UpgradesThemeCoverage.Register(_host);
            _covered = true;
            _font = HairlineStyle.Font(null);
            AcquireUnderlay();
            ResolveRows();
            ReportLedgerFailures();
            _motion.Reset();
            ShowReadout(now);
        }

        private void Deactivate()
        {
            if (!_active)
                return;
            _active = false;
            try
            {
                HudAmmoReadout.ReleaseCompact(_ticker);
                RemoveChrome();
                RemoveStyling();
            }
            finally
            {
                try
                {
                    _ledger.RestoreAll();
                    ReportLedgerFailures();
                }
                finally
                {
                    _tracked.Clear();
                    _styledTexts.Clear();
                    if (_underlaid != null)
                        VanillaFonts.ReleaseUnderlaid(_underlaid);
                    _underlaid = null;
                    if (_covered)
                        UpgradesThemeCoverage.Unregister(_host);
                    _covered = false;
                    _counter = null;
                    _throwable = null;
                    _motion.Reset();
                    _animating = false;
                }
            }
        }

        private void Fail(Exception e)
        {
            _failed = true;
            UiPlugin.Log?.LogWarning($"[Y4NGZUI] Hairline ammo display failed and hands BetterArmory's rows back: {e}");
            try
            {
                Deactivate();
            }
            catch (Exception restore)
            {
                UiPlugin.Log?.LogWarning($"[Y4NGZUI] Hairline ammo display could not hand BetterArmory's rows back: {restore.Message}");
            }
        }

        private void ShowReadout(float now)
        {
            _seenVersion = HudAmmoReadout.Version;
            _dirty = false;

            HairlineAmmoKind kind = KindOf(HudAmmoReadout.Kind);
            int magazine = HudAmmoReadout.Magazine;
            int size = HudAmmoReadout.Size;
            _motion.Feed(kind, HudAmmoReadout.Weapon, magazine, size, now);

            bool openingInThrowable = HairlineAmmoLook.OpeningMarkSlice(HudAmmoReadout.ThrowableShown) == HairlineAmmoSlice.Throwable;
            bool closingInAmmo = HairlineAmmoLook.ClosingMarkSlice(kind != HairlineAmmoKind.None) == HairlineAmmoSlice.Ammo;
            SetActive(_throwableOpening, openingInThrowable);
            SetActive(_throwableClosing, !closingInAmmo);
            if (_ammoPart != null && _ammoPart.IsAlive)
            {
                _ammoPart.SetMarks(!openingInThrowable, closingInAmmo);
                _ammoPart.Show(kind, magazine, size, HudAmmoReadout.Reserve, HudAmmoReadout.Percent, HudAmmoReadout.Fill,
                    HudAmmoReadout.Prompt, HudAmmoReadout.PromptDanger, _motion, now);
            }

            _animating = _motion.IsAnimating(now);
        }

        private void ResolveRows()
        {
            RectTransform counter = HairlineUpgradesHudChrome.Child<RectTransform>(_host, HairlineUpgradesHudLook.AmmoCounter);
            if (counter != _counter)
            {
                DropAmmoPart();
                _counter = counter;
                if (counter != null)
                {
                    _ammoPart = new HairlineAmmoPartView(counter, _font, TextMaterial);
                    _dirty = true;
                }
            }

            if (_counter != null)
                HideCounterParts(_counter);

            RectTransform throwable = HairlineUpgradesHudChrome.Child<RectTransform>(_host, HairlineUpgradesHudLook.ThrowableWidget);
            if (throwable != _throwable)
            {
                DropThrowableMarks();
                _throwable = throwable;
                if (throwable != null)
                {
                    BuildThrowableMarks(throwable);
                    _dirty = true;
                }
            }

            if (_throwable != null)
                StyleThrowableParts(_throwable);
        }

        // The counter's plate, title strip, rule, header, rounds and rev meter (its fill too) stay off while Hairline draws the ammo part.
        private void HideCounterParts(RectTransform counter)
        {
            for (int i = 0; i < counter.childCount; i++)
            {
                Transform child = counter.GetChild(i);
                HairlineAmmoPart part = HairlineUpgradesHudLook.ClassifyAmmoChild(child.name);
                if (part == HairlineAmmoPart.Unknown)
                    continue;
                Hide(child.GetComponent<Graphic>());
                if (part == HairlineAmmoPart.RevBar)
                    Hide(HairlineUpgradesHudChrome.Child<Graphic>(child, HairlineUpgradesHudLook.AmmoRevFill));
            }
        }

        private void Hide(Graphic graphic)
        {
            if (Untracked(graphic))
                HairlineContractChrome.TrackDisabled(_ledger, graphic);
        }

        private void StyleThrowableParts(RectTransform throwable)
        {
            for (int i = 0; i < throwable.childCount; i++)
            {
                Transform child = throwable.GetChild(i);
                HairlineThrowablePart part = HairlineUpgradesHudLook.ClassifyThrowableChild(child.name);
                switch (part)
                {
                    case HairlineThrowablePart.Plate:
                        Hide(child.GetComponent<Graphic>());
                        break;

                    case HairlineThrowablePart.Icon:
                    case HairlineThrowablePart.SwapIcon:
                    case HairlineThrowablePart.Rule:
                        Graphic mark = child.GetComponent<Graphic>();
                        if (Untracked(mark) && HairlineUpgradesHudLook.TryThrowableInk(part, out HairlineUpgradesInk markInk))
                        {
                            HairlineUpgradesHudChrome.TrackColor(_ledger, mark, HairlineUpgradesHudChrome.InkColor(markInk));
                            _shadows.Add(HairlineUpgradesHudChrome.AddShadow(mark));
                        }
                        break;

                    case HairlineThrowablePart.Label:
                    case HairlineThrowablePart.ThrowKey:
                    case HairlineThrowablePart.Count:
                    case HairlineThrowablePart.SwapGlyph:
                        TMP_Text text = child.GetComponent<TMP_Text>();
                        if (Untracked(text) && HairlineUpgradesHudLook.TryThrowableInk(part, out HairlineUpgradesInk textInk))
                        {
                            StyleText(text, part);
                            HairlineUpgradesHudChrome.TrackColor(_ledger, text, HairlineUpgradesHudChrome.InkColor(textInk));
                        }
                        break;

                    case HairlineThrowablePart.SwapHint:
                        TMP_Text hint = child.GetComponent<TMP_Text>();
                        if (Untracked(hint) && HairlineUpgradesHudLook.TryThrowableInk(part, out HairlineUpgradesInk hintInk))
                        {
                            StyleText(hint, part);
                            _inks.Add(HairlineTextInk.Attach(hint, HairlineUpgradesHudChrome.InkColor(hintInk)));
                        }
                        break;
                }
            }
        }

        // The Hairline font on the underlaid material, and a fixed type size where Hairline sets one.
        private void StyleText(TMP_Text text, HairlineThrowablePart part)
        {
            _styledTexts.Add(text);
            HairlineUpgradesHudChrome.TrackFont(_ledger, text, _font, TextMaterial);
            if (HairlineUpgradesHudLook.TryThrowableTypeSize(part, out float size))
            {
                HairlineUpgradesHudChrome.TrackAutoSizeOff(_ledger, text);
                HairlineUpgradesHudChrome.TrackFontSize(_ledger, text, size);
            }
        }

        private void BuildThrowableMarks(RectTransform throwable)
        {
            _throwableMarks = HairlineChrome.CreateRect(throwable, HairlineUpgradesHudLook.ThrowableMarks);
            _throwableOpening = HairlineUpgradesHudChrome.CreateCornerMark(_throwableMarks, "HairlineThrowableOpening", new Vector2(0f, 1f),
                HairlineAmmoLook.CornerArmPx, HairlineAmmoLook.CornerStrokePx, HairlineStyle.Ink).gameObject;
            _throwableClosing = HairlineUpgradesHudChrome.CreateCornerMark(_throwableMarks, "HairlineThrowableClosing", new Vector2(1f, 0f),
                HairlineAmmoLook.CornerArmPx, HairlineAmmoLook.CornerStrokePx, HairlineStyle.Ink).gameObject;
        }

        // The underlaid copy of the Hairline font's material, once the HUD clock exists; until then the font's own.
        private void AcquireUnderlay()
        {
            if (_font == null)
                return;
            Material look = VanillaFonts.HudClockMaterial();
            if (look == null)
                return;
            Material copy = VanillaFonts.AcquireUnderlaid(_font.material, look);
            if (copy == null || copy == _font.material)
                return;

            _underlaid = copy;
            if (_ammoPart != null && _ammoPart.IsAlive)
                _ammoPart.SetMaterial(copy);
            for (int i = 0; i < _styledTexts.Count; i++)
                HairlineUpgradesHudChrome.TrackFont(_ledger, _styledTexts[i], _font, copy);
        }

        private Material TextMaterial => _underlaid != null ? _underlaid : _font != null ? _font.material : null;

        private static HairlineAmmoKind KindOf(int kind)
        {
            switch (kind)
            {
                case HudAmmoReadout.KindMagazine: return HairlineAmmoKind.Magazine;
                case HudAmmoReadout.KindRev: return HairlineAmmoKind.Rev;
                case HudAmmoReadout.KindTank: return HairlineAmmoKind.Tank;
                default: return HairlineAmmoKind.None;
            }
        }

        // First sight of a live part; a part BetterArmory rebuilt is a new object and is tracked again.
        private bool Untracked(Component part) => part != null && _tracked.Add(part);

        private void DropAmmoPart()
        {
            if (_ammoPart != null)
                _ammoPart.Destroy();
            _ammoPart = null;
        }

        private void DropThrowableMarks()
        {
            HairlineContractChrome.DestroyDetached(_throwableMarks);
            _throwableMarks = null;
            _throwableOpening = null;
            _throwableClosing = null;
        }

        private void RemoveChrome()
        {
            DropAmmoPart();
            DropThrowableMarks();
        }

        private void RemoveStyling()
        {
            for (int i = 0; i < _inks.Count; i++)
                _inks[i].Detach();
            _inks.Clear();
            for (int i = 0; i < _shadows.Count; i++)
                HairlineUpgradesHudChrome.RemoveShadow(_shadows[i]);
            _shadows.Clear();
        }

        private static void SetActive(GameObject gameObject, bool active)
        {
            if (gameObject != null && gameObject.activeSelf != active)
                gameObject.SetActive(active);
        }

        private void ReportLedgerFailures() =>
            HairlineContractChrome.WarnLedgerFailures(_ledger, ref _failuresReported, "ammo row");
    }

    /// <summary>
    /// Drives <see cref="HairlineAmmoRowAttachment.Tick"/> once a frame from the owned ticker object, and
    /// <see cref="HairlineAmmoRowAttachment.Resume"/> each time the host comes back (the first enable runs before
    /// <see cref="Attachment"/> is set and does nothing).
    /// </summary>
    internal sealed class HairlineAmmoTicker : MonoBehaviour
    {
        internal HairlineAmmoRowAttachment Attachment;

        private void OnEnable() => Attachment?.Resume();

        private void LateUpdate() => Attachment?.Tick();
    }
}
