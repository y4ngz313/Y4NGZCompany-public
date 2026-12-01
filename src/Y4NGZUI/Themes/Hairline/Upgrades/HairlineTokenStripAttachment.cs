using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 H5: Hairline's hold on Y4NGZUpgrades' XP token strip (<c>Y4NGZ_TokensGrantedExtension</c> under
    /// vanilla's <c>LevelUpBox</c>, sheet <c>35_hairline_minimap_ammo_tokens</c>). The red plate turns into
    /// a see-through black one and the four red frame lines go off; <c>HairlineTokenStripChrome</c> adds
    /// Ink brackets on the corners and an InkDim baseline rule with ticks at its quarter points. The
    /// counter takes Plex Mono Ink, upper case and letter-spaced, with <c>overrideColorTags</c> on so the
    /// counter's embedded yellow color tag yields to the ink. Y4NGZUpgrades keeps the layout, the lifetime
    /// and the text.
    ///
    /// <para>The counter is built after the strip, so <see cref="Refresh"/> picks it up when it appears.
    /// Every cue returns 0. Dispose removes the chrome and rolls the ledger back, the color-tag override
    /// included.</para>
    /// </summary>
    internal sealed class HairlineTokenStripAttachment : HudAttachmentBase
    {
        private readonly RectTransform _root;
        private readonly HudStockRestoreLedger _ledger = new HudStockRestoreLedger();
        private readonly HashSet<Component> _tracked = new HashSet<Component>();
        private TMP_FontAsset _font;
        private RectTransform _chrome;
        private float _appliedPixel = float.NaN;
        private int _failuresReported;

        private HairlineTokenStripAttachment(RectTransform root)
        {
            _root = root;
            // HudAttachmentBase runs these in reverse: the chrome goes, then the ledger hands the stock
            // properties back.
            OnRestore(RestoreStock);
            OnRestore(RemoveChrome);
            // The color-preset polish leaves the strip to the theme until OnDisposed.
            UpgradesThemeCoverage.Register(root);
        }

        /// <summary>Attaches to <paramref name="root"/>; a failure part-way rolls back what it did and rethrows.</summary>
        internal static HairlineTokenStripAttachment Attach(RectTransform root)
        {
            var attachment = new HairlineTokenStripAttachment(root);
            try
            {
                attachment._font = HairlineStyle.Font(null);
                attachment.BuildChrome();
                attachment.ResolveParts();
                attachment.ReportLedgerFailures();
            }
            catch
            {
                attachment.Dispose();
                throw;
            }

            return attachment;
        }

        /// <summary>Re-asserts the stock overrides (change-guarded), styles the counter once it exists and follows a canvas resize.</summary>
        public override void Refresh()
        {
            if (IsDisposed || _root == null)
                return;

            _ledger.ReapplyAll();
            BuildChrome();
            ResolveParts();
            ReportLedgerFailures();
        }

        // Sized in canvas units: the strip hangs under vanilla's EndgameStats/LevelUp, whose clip squashes LevelUp on
        // the frame Y4NGZUpgrades binds the strip. Their rest scale is 1, so the measure leaves those scales out and
        // still follows a canvas resize. Rebuilt only when it changes; first under the plate, so it draws beneath the counter.
        private void BuildChrome()
        {
            float pixel = HairlineChrome.CanvasPer1080Px(_root);
            if (pixel == _appliedPixel && _chrome != null)
                return;
            _appliedPixel = pixel;

            HairlineContractChrome.DestroyDetached(_chrome);
            _chrome = HairlineChrome.CreateRect(_root, HairlineUpgradesHudLook.TokenStripChrome);
            _chrome.SetAsFirstSibling();

            float stroke = HairlineStyle.StrokePx * pixel;
            HairlineChrome.CreateBrackets(_chrome, HairlineUpgradesHudLook.TokenBracketArmPx * pixel, stroke, HairlineStyle.Ink);

            Color dim = HairlineUpgradesHudChrome.InkColor(HairlineUpgradesInk.InkDim);
            float inset = HairlineUpgradesHudLook.TokenRuleInsetPx * pixel;
            Image rule = HairlineChrome.CreateLine(_chrome, HairlineUpgradesHudLook.TokenStripChrome + "Rule", dim,
                Vector2.zero, new Vector2(1f, 0f),
                new Vector2(0f, HairlineUpgradesHudLook.TokenRuleBottomPx * pixel + stroke * 0.5f),
                new Vector2(-2f * inset, stroke));

            float[] ticks = HairlineUpgradesHudLook.TokenRuleTickFractions;
            var tickSize = new Vector2(stroke, HairlineUpgradesHudLook.TokenRuleTickHeightPx * pixel);
            for (int i = 0; i < ticks.Length; i++)
            {
                var anchor = new Vector2(ticks[i], 0.5f);
                HairlineChrome.CreateLine(rule.rectTransform, HairlineUpgradesHudLook.TokenStripChrome + "Tick" + i, dim,
                    anchor, anchor, Vector2.zero, tickSize);
            }
        }

        private void ResolveParts()
        {
            Image plate = _root.GetComponent<Image>();
            if (Untracked(plate))
                HairlineUpgradesHudChrome.TrackColor(_ledger, plate, HairlineUpgradesHudChrome.InkColor(HairlineUpgradesInk.Plate));

            for (int i = 0; i < _root.childCount; i++)
            {
                Transform child = _root.GetChild(i);
                switch (HairlineUpgradesHudLook.ClassifyTokenStripChild(child.name))
                {
                    case HairlineTokenStripPart.Frame:
                        Graphic frame = child.GetComponent<Graphic>();
                        if (Untracked(frame))
                            HairlineContractChrome.TrackDisabled(_ledger, frame);
                        break;

                    case HairlineTokenStripPart.Counter:
                        TMP_Text counter = child.GetComponent<TMP_Text>();
                        if (Untracked(counter))
                        {
                            HairlineContractChrome.TrackFont(_ledger, counter, _font);
                            HairlineUpgradesHudChrome.TrackColor(_ledger, counter, HairlineStyle.Ink);
                            HairlineContractChrome.TrackOverrideColorTags(_ledger, counter);
                            HairlineUpgradesHudChrome.TrackUpperCase(_ledger, counter);
                            HairlineUpgradesHudChrome.TrackSpacing(_ledger, counter, HairlineUpgradesHudLook.LabelSpacing);
                        }
                        break;
                }
            }
        }

        private bool Untracked(Component part) => part != null && _tracked.Add(part);

        private void RemoveChrome()
        {
            HairlineContractChrome.DestroyDetached(_chrome);
            _chrome = null;
        }

        private void RestoreStock()
        {
            _ledger.RestoreAll();
            ReportLedgerFailures();
        }

        protected override void OnDisposed() => UpgradesThemeCoverage.Unregister(_root);

        private void ReportLedgerFailures() =>
            HairlineContractChrome.WarnLedgerFailures(_ledger, ref _failuresReported, "token strip");
    }
}
