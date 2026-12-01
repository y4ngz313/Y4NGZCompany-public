using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 H5: Hairline's hold on Y4NGZUpgrades' player menu, the <c>Y4NGZMenu</c> canvas (sheet
    /// <c>34_hairline_player_menu</c>). Walks the menu and classifies every object by its name and its
    /// parent's (<see cref="HairlinePlayerMenuLook"/>): stock plates, strokes and the CRT overlays go off,
    /// the full-screen overlay is tinted black (it stays the raycast target outside the panel), the root
    /// panel becomes a near-opaque black plate, and owned chrome adds the sheet's corner brackets,
    /// rules and the selected tab's underline. Y4NGZUpgrades keeps every position, size and string.
    ///
    /// <para><b>Texts.</b> Every text but an icon stand-in (<see cref="PlayerMenuParts.IsIconText"/>,
    /// left stock like the icons) takes IBM Plex Mono Light, upper case and letter spacing by role
    /// (sentences keep theirs). Its color is inked per character from <c>OnPreRenderText</c>: each
    /// glyph's stock color (base or color tag) is classed against the live preset palette and drawn in
    /// the Hairline ink that tone maps to, so the consumer's tag colors, recolors and fades keep their
    /// meaning without a ledger write. The texts' own <c>color</c> is never written.</para>
    ///
    /// <para><b>Lines (#1523 W7).</b> Every line the attachment draws (the brackets' arms, the header, footer and
    /// metric rules, the tier bands' top rule and left rail, the stock separators and underlines, the focus ring's
    /// four sides) is <see cref="HairlineStyle.StrokePx"/> thick (<see cref="HairlinePlayerMenuLook.LineStrokePx"/>)
    /// and complete: the brackets are drawn as strokes, not the sprite, whose texel is a third of that at the menu
    /// canvas's scale. The stock separators, rails, focus-ring sprite and the list row's selected outline are hidden.
    /// The mode tab underline and the scrollbar handle keep their own sizes.</para>
    ///
    /// <para><b>Overflow guard (#1523 H1).</b> The Hairline font and spacing are wider than the stock ones the
    /// consumer sized its slots for. A role text that clips (Ellipsis) and no longer fits its rect (its width, or for a
    /// single line its line box height, which TMP's Ellipsis never draws past), or that overflows (the perk tree's names,
    /// tabs and tier captions, the requirement rows; <see cref="HairlinePlayerMenuLook.FitOverflow"/>) and runs past its
    /// width, is measured (<see cref="PlayerMenuTextFit"/>) at attach and at each Refresh where its key moved (its string,
    /// rect, or what the consumer writes again when it re-renders the label: auto-size flag, size, style): it first loses
    /// its letter spacing, then, still too long, auto-sizes from the consumer's size down to its floor
    /// (<see cref="HairlinePlayerMenuLook.FitFloor"/>). A perk node's two name lines apply the stronger of their two fits, so
    /// both draw at one size. Refresh runs before the frame's layout pass, so when a pass measured or skipped any text, one
    /// extra check runs after that layout (<c>Canvas.willRenderCanvases</c>, subscribed only for that frame). Whenever the
    /// guard stops auto-sizing a text, and on detach, the consumer's auto-size properties go back with the rest of the stock.</para>
    ///
    /// <para><b>Perk nodes and tier plates.</b> A node's name lines rise by the measured amount that puts line 2's lowest ink
    /// above the rank pips, and its corner marks (check, link, badge) move off the icon they overlap, both as offsets on the
    /// stock anchored positions through the node's ledger, recomputed when the node's size moves. A locked tier plate's
    /// have/gate count takes no letter spacing and one size for every string (<see cref="HairlinePlayerMenuLook.GateSize"/>),
    /// because the consumer centres it beside its lock glyph from the width it measures.</para>
    ///
    /// <para><b>Refresh.</b> Y4NGZUpgrades refreshes once after any rebuild, selection or view change.
    /// Refresh re-asserts the stock overrides (change-guarded), styles objects built since the last walk,
    /// reads each card's and tab's selected state from the stock cue it keeps (a stroke color or a shown
    /// rail) and rebuilds chrome the consumer cleared with its container's children. Nothing runs per
    /// frame except the intro's bracket growth. Each styled object keeps its own
    /// <see cref="HudStockRestoreLedger"/>, dropped with the object, so rebuilds never pile up entries.</para>
    ///
    /// <para><b>Dispose</b> removes the chrome, unhooks the texts and hands every stock property back,
    /// newest first; destroyed objects are skipped.</para>
    /// </summary>
    internal sealed class HairlinePlayerMenuAttachment : HudAttachmentBase
    {
        private const string SpriteKey = "sprite";
        private const string ActiveKey = "active";
        private const string FontStyleKey = "fontStyle";
        private const string SpacingKey = "characterSpacing";
        private const float FitKeyEpsilon = 0.01f;
        private const string TabLabelPath = PlayerMenuParts.ModeContent + "/" + PlayerMenuParts.Label;
        private const string AnchoredPositionKey = "anchoredPosition";
        private const string NodePips = "Pips";
        private static readonly string[] NodeCornerMarks = { "Check", "Link", PlayerMenuParts.NodeBadge };

        [Flags]
        private enum NodeFlags : byte
        {
            None = 0,

            /// <summary>Hairline chrome or hidden clone art: its subtree is never walked.</summary>
            Pruned = 1,

            /// <summary>A section panel: its direct children may be pieces of the cloned vanilla box.</summary>
            SectionPanel = 2,
        }

        /// <summary>One styled menu object: its stock overrides, its text ink and the chrome it hosts.</summary>
        private sealed class Styled
        {
            internal readonly GameObject Owner;
            internal readonly HudStockRestoreLedger Ledger = new HudStockRestoreLedger();
            internal PlayerMenuPart Part;
            internal PlayerMenuCard Card;
            internal MenuTextInk TextInk;

            // Corner brackets: inside Frame's corners, arms Arm long (local units).
            internal RectTransform Frame;
            internal Image[] Corners;
            internal float Arm;
            internal HairlineUpgradesInk CornerInk;

            // A rule, or the tab underline.
            internal Image Rule;

            // A stock separator, underline or tier rule: which owned line replaces it (None: on its own rect), and
            // for a tier rule the band that hosts the line.
            internal PlayerMenuLine Line;
            internal RectTransform Host;

            // The keyboard focus ring: the four sides of its owned rectangle.
            internal Image[] Sides;

            // Card: the child carrying the selected state. Action: its button and whether it was interactable.
            internal Component Cue;
            internal Selectable Gate;
            internal bool Interactable = true;

            // Tab and action: the label.
            internal TMP_Text Label;

            // Role text: its overflow guard (null for sentences and everything that is not a text).
            internal TextGuard Guard;

            // Perk node: its marks (see NodeMarks).
            internal NodeMarks Marks;

            internal Styled(GameObject owner) => Owner = owner;
        }

        /// <summary>
        /// One role text's overflow guard: the fit it applies (<see cref="Fit"/>: its own measured fit, a perk node's name line the stronger of
        /// both lines'), its floor size, the consumer's auto-size stock (read while the guard has not turned auto-size on, so TMP's own
        /// rewrites never become stock) and what its last measurement read.
        /// </summary>
        private sealed class TextGuard
        {
            internal readonly TMP_Text Text;
            internal readonly PlayerMenuText Role;
            internal readonly float Floor;
            internal PlayerMenuFit Fit;

            // The fit its last measurement found, and for a perk node's name line the node's other line.
            internal PlayerMenuFit Measured;
            internal TextGuard Partner;

            // The consumer does not auto-size this text, so the guard may.
            internal bool Owns;

            // The guard turned auto-size on and must give the stock back.
            internal bool AutoOn;
            // (the stock fields below are the consumer's, re-read until the guard turns auto-size on)
            internal float StockMin;
            internal float StockMax;
            internal float StockSize;

            // What the last measurement read; a zero-size rect never sets it.
            internal bool HasKey;
            internal PlayerMenuFitRule.FitKey Key;

            // The slot is shorter than the text's line box at the floor size, as of its last measurement; logged once, after the layout.
            internal bool Short;
            internal bool ReportedShort;

            internal TextGuard(TMP_Text text, PlayerMenuText role, float floor)
            {
                Text = text;
                Role = role;
                Floor = floor;
            }
        }

        /// <summary>
        /// One perk node's marks: its name lines (lifted over the rank pips), its corner marks (moved off the icon) and the offsets they
        /// take, with the node size they were measured at.
        /// </summary>
        private sealed class NodeMarks
        {
            internal readonly RectTransform Node;
            internal readonly RectTransform Icon;
            internal readonly RectTransform Pips;
            internal readonly RectTransform[] Lines;
            internal readonly TMP_Text Line2;
            internal readonly RectTransform[] Corners;
            internal readonly Vector2[] Shift;
            internal float Lift;
            internal bool HasKey;
            internal float KeyWidth;
            internal float KeyHeight;

            internal NodeMarks(
                RectTransform node, RectTransform icon, RectTransform pips, RectTransform[] lines, TMP_Text line2, RectTransform[] corners)
            {
                Node = node;
                Icon = icon;
                Pips = pips;
                Lines = lines;
                Line2 = line2;
                Corners = corners;
                Shift = new Vector2[corners.Length];
            }
        }

        private static readonly Predicate<Styled> IsDead = s => s.Owner == null;
        private static readonly Func<Color, Color> Transparent = c => new Color(c.r, c.g, c.b, 0f);

        private readonly RectTransform _root;
        private readonly List<Styled> _styled = new List<Styled>();
        private readonly List<Styled> _chromed = new List<Styled>();
        private readonly List<TMP_Text> _texts = new List<TMP_Text>();
        // Every object of the last walk and of the current one, by instance id: only new ones are styled,
        // and an object gone from the menu drops out at the next walk.
        private Dictionary<int, NodeFlags> _known = new Dictionary<int, NodeFlags>();
        private Dictionary<int, NodeFlags> _walked = new Dictionary<int, NodeFlags>();
        private TMP_FontAsset _font;
        private PlayerMenuPalette _palette;
        private float _pixel = 1f;
        private float _introT = 1f;
        private HudTweenDriver _motion;
        private int _introTrack;
        private bool _failureReported;
        private bool _errorReported;
        // Set by a guard pass that measured or skipped a text: one post-layout re-check follows.
        private bool _recheck;
        private bool _postLayoutPending;
        private bool _inPostLayout;
        private readonly Canvas.WillRenderCanvases _postLayout;
        // The first name line styled of the node being walked, until its sibling pairs with it.
        private TextGuard _nameGuard;
        private int _nameGuardNode;

        private HairlinePlayerMenuAttachment(RectTransform root)
        {
            _root = root;
            _postLayout = PostLayout;
            OnRestore(RestoreAll);
            // The color-preset polish leaves the menu to the theme until OnDisposed.
            UpgradesThemeCoverage.Register(root);
        }

        // The thickness of one owned line in local units: Hairline's one stroke at the menu's scale.
        private float Stroke(PlayerMenuLine kind) => HairlinePlayerMenuLook.LineStrokePx(kind) * _pixel;

        /// <summary>Attaches to <paramref name="root"/>; a failure part-way rolls back what it did and rethrows.</summary>
        internal static HairlinePlayerMenuAttachment Attach(RectTransform root)
        {
            var attachment = new HairlinePlayerMenuAttachment(root);
            try
            {
                attachment.Build();
            }
            catch
            {
                attachment.Dispose();
                throw;
            }

            return attachment;
        }

        /// <summary>
        /// <c>Intro</c> grows every bracket's arms from nothing to full and returns 0: the menu keeps its own
        /// fade. <c>Hide</c> snaps a running intro to its rest pose and returns 0; every other cue returns 0.
        /// </summary>
        public override float Play(HudMotionCue cue)
        {
            if (IsDisposed || _motion == null)
                return 0f;

            if (cue == HudMotionCue.Intro)
                _motion.Play(_introTrack, HairlinePlayerMenuLook.IntroSeconds, HudEase.OutCubic);
            else if (cue == HudMotionCue.Hide)
                _motion.Stop(_introTrack, snapToEnd: true);
            return 0f;
        }

        /// <summary>Re-asserts the overrides, styles what was built since the last walk and updates the chrome.</summary>
        public override void Refresh()
        {
            if (IsDisposed || _root == null)
                return;

            _palette = ReadPalette();
            _styled.RemoveAll(IsDead);
            _chromed.RemoveAll(IsDead);
            for (int i = 0; i < _styled.Count; i++)
                _styled[i].Ledger.ReapplyAll();
            _recheck = false;
            Walk();
            FitAll();
            SchedulePostLayout();
            UpdateChrome();
            ReportFailures();
        }

        private void Build()
        {
            _font = HairlineContractChrome.ThemeFont();
            _palette = ReadPalette();
            // One scale for every chrome piece: all of it sits under the panel, which alone scales the menu.
            var panel = _root.Find(PlayerMenuParts.Panel) as RectTransform;
            _pixel = HairlineChrome.LocalPer1080Px(panel != null ? panel : _root);

            RectTransform motion = Own(HairlineChrome.CreateRect(_root, HairlinePlayerMenuLook.MotionHost));
            _motion = Own(HudTweenDriver.Ensure(motion.gameObject));
            _introTrack = _motion.Register(ApplyIntro);

            _recheck = false;
            Walk();
            SchedulePostLayout();
            UpdateChrome();
            ReportFailures();
        }

        // ---------------------------------------------------------------- the walk

        private void Walk()
        {
            _walked.Clear();
            VisitChildren(_root, null, NodeFlags.None);
            Dictionary<int, NodeFlags> known = _known;
            _known = _walked;
            _walked = known;
        }

        private void VisitChildren(Transform parent, string parentName, NodeFlags parentFlags)
        {
            int count = parent.childCount;
            for (int i = 0; i < count; i++)
            {
                Transform child = parent.GetChild(i);
                int id = child.GetInstanceID();
                string name = null;
                if (!_known.TryGetValue(id, out NodeFlags flags))
                {
                    // Names are read for new objects only: Unity allocates a string per read.
                    if (parentName == null)
                        parentName = parent.name;
                    name = child.name;
                    flags = StyleNode(child, name, parentName, parentFlags);
                }

                _walked[id] = flags;
                if ((flags & NodeFlags.Pruned) == 0)
                    VisitChildren(child, name, flags);
            }
        }

        private NodeFlags StyleNode(Transform node, string name, string parentName, NodeFlags parentFlags)
        {
            PlayerMenuPart part = (parentFlags & NodeFlags.SectionPanel) != 0
                ? PlayerMenuParts.ClassifySectionChild(name, parentName)
                : PlayerMenuParts.Classify(name, parentName);
            if (part == PlayerMenuPart.Skip)
                return NodeFlags.Pruned;

            try
            {
                if (part == PlayerMenuPart.CloneArt)
                {
                    if (IsCloneArt(node))
                    {
                        HideSubtree(node.gameObject);
                        return NodeFlags.Pruned;
                    }

                    part = PlayerMenuParts.Classify(name, parentName);
                }

                if (part == PlayerMenuPart.None && HairlinePlayerMenuLook.IsTreeBacking(name, parentName))
                    part = PlayerMenuPart.Fill;

                Styled record = null;
                StylePart(node, name, part, ref record);
                StyleText(node, name, parentName, ref record);
                if (PlayerMenuParts.IsTreeNode(name))
                    StyleNodeMarks(node, ref record);
            }
            catch (Exception ex)
            {
                if (!_errorReported)
                {
                    _errorReported = true;
                    UiPlugin.Log?.LogWarning($"[Y4NGZUI] Hairline player menu could not style '{name}': {ex.Message}");
                }
            }

            return PlayerMenuParts.IsSectionPanel(name, parentName) ? NodeFlags.SectionPanel : NodeFlags.None;
        }

        private Styled Record(Transform node, ref Styled record)
        {
            if (record == null)
            {
                record = new Styled(node.gameObject);
                _styled.Add(record);
            }

            return record;
        }

        // A clone's own pieces: no control, no shown text (the clone blanks and disables its texts).
        private bool IsCloneArt(Transform node)
        {
            if (node.GetComponentInChildren<Selectable>(true) != null)
                return false;

            node.GetComponentsInChildren(true, _texts);
            bool shownText = false;
            for (int i = 0; i < _texts.Count; i++)
            {
                if (_texts[i].enabled)
                {
                    shownText = true;
                    break;
                }
            }

            _texts.Clear();
            return !shownText;
        }

        private void HideSubtree(GameObject go)
        {
            Styled record = new Styled(go);
            _styled.Add(record);
            record.Ledger.Apply(go, ActiveKey,
                () => go.activeSelf,
                value => go.SetActive(value),
                _ => false,
                () => go != null);
        }

        // ---------------------------------------------------------------- parts

        private void StylePart(Transform node, string name, PlayerMenuPart part, ref Styled record)
        {
            if (part == PlayerMenuPart.None)
                return;

            // A text is styled as a text; part styling is for plates, strokes and glyphs.
            Graphic graphic = node.GetComponent<Graphic>();
            if (graphic is TMP_Text)
                graphic = null;

            switch (part)
            {
                case PlayerMenuPart.Plate:
                    StylePlate(Record(node, ref record), graphic, HairlinePlayerMenuLook.PlateAlpha);
                    AddChrome(record, part, HairlinePlayerMenuLook.PlateBracketArmPx);
                    return;
                case PlayerMenuPart.Overlay:
                    // Never hidden: it is the raycast target that catches the clicks outside the panel.
                    Record(node, ref record);
                    if (graphic != null)
                        HairlineUpgradesHudChrome.TrackColor(record.Ledger, graphic, new Color(0f, 0f, 0f, HairlinePlayerMenuLook.OverlayAlpha));
                    return;
                case PlayerMenuPart.Backing:
                    StylePlate(Record(node, ref record), graphic, HairlinePlayerMenuLook.BackingAlpha);
                    AddChrome(record, part, HairlinePlayerMenuLook.BackingBracketArmPx);
                    return;
                case PlayerMenuPart.Texture:
                case PlayerMenuPart.StockBorder:
                case PlayerMenuPart.Fill:
                case PlayerMenuPart.ScrollTrack:
                    if (graphic != null)
                        Hide(Record(node, ref record), graphic);
                    return;
                case PlayerMenuPart.Header:
                case PlayerMenuPart.Footer:
                    Record(node, ref record);
                    if (graphic != null)
                        Hide(record, graphic);
                    AddChrome(record, part, 0f);
                    return;
                case PlayerMenuPart.Section:
                    Record(node, ref record);
                    if (graphic != null)
                        Hide(record, graphic);
                    AddChrome(record, part, HairlinePlayerMenuLook.SectionBracketArmPx);
                    return;
                case PlayerMenuPart.Preview:
                    Record(node, ref record);
                    if (graphic != null)
                        Hide(record, graphic);
                    AddChrome(record, part, HairlinePlayerMenuLook.PreviewBracketArmPx);
                    return;
                case PlayerMenuPart.Card:
                    Record(node, ref record);
                    if (graphic != null)
                        Hide(record, graphic);
                    record.Card = PlayerMenuParts.CardOf(name);
                    AddChrome(record, part, HairlinePlayerMenuLook.CardBracketArmPx);
                    return;
                case PlayerMenuPart.Action:
                    Record(node, ref record);
                    if (graphic != null)
                        Hide(record, graphic);
                    record.Gate = node.GetComponent<Selectable>();
                    record.Label = FindText(node, PlayerMenuParts.Label);
                    AddChrome(record, part, HairlinePlayerMenuLook.ActionBracketArmPx);
                    return;
                case PlayerMenuPart.Tab:
                    Record(node, ref record);
                    if (graphic != null)
                        Hide(record, graphic);
                    record.Label = FindText(node, TabLabelPath);
                    AddChrome(record, part, 0f);
                    return;
                case PlayerMenuPart.Metric:
                    AddChrome(Record(node, ref record), part, 0f);
                    return;
                case PlayerMenuPart.Rule:
                    // The stock line keeps its authored 1 or 3 units; an owned Stroke line replaces it.
                    Record(node, ref record);
                    if (graphic != null)
                        Hide(record, graphic);
                    record.Line = PlayerMenuParts.TierLineOf(name);
                    if (record.Line != PlayerMenuLine.None)
                        record.Host = TierBandOf(node);
                    AddChrome(record, part, 0f);
                    return;
                case PlayerMenuPart.FocusRing:
                    // The stock sprite is a 2-texel line and a halo: hidden, an owned Stroke rectangle replaces it.
                    Record(node, ref record);
                    if (graphic != null)
                        Hide(record, graphic);
                    AddChrome(record, part, 0f);
                    return;
                case PlayerMenuPart.RowOutline:
                    Record(node, ref record);
                    if (graphic != null)
                        Hide(record, graphic);
                    return;
            }

            if (graphic == null)
                return;

            Styled styled = Record(node, ref record);
            switch (part)
            {
                case PlayerMenuPart.Pip:
                case PlayerMenuPart.PipOutline:
                    HairlineUpgradesHudChrome.TrackColor(styled.Ledger, graphic, HairlineStyle.Ink);
                    break;
                case PlayerMenuPart.HintGlyph:
                    HairlineUpgradesHudChrome.TrackColor(styled.Ledger, graphic, HairlineStyle.InkDim);
                    break;
                case PlayerMenuPart.Underline:
                case PlayerMenuPart.Marker:
                case PlayerMenuPart.Meter:
                    HairlineUpgradesHudChrome.TrackColor(styled.Ledger, graphic, HairlineStyle.Accent);
                    break;
                case PlayerMenuPart.Track:
                    HairlineUpgradesHudChrome.TrackColor(styled.Ledger, graphic,
                        UiPalette.WithAlpha(HairlineStyle.Ink, HairlinePlayerMenuLook.TrackAlpha));
                    break;
                case PlayerMenuPart.ScrollHandle:
                    HairlineUpgradesHudChrome.TrackColor(styled.Ledger, graphic,
                        UiPalette.WithAlpha(HairlineStyle.Ink, HairlinePlayerMenuLook.HandleAlpha));
                    break;
                case PlayerMenuPart.Glyph:
                case PlayerMenuPart.MarkerOutline:
                    HairlineUpgradesHudChrome.TrackColor(styled.Ledger, graphic, GlyphColor);
                    break;
            }
        }

        // No sprite, a black fill at alpha: the plate the sheet draws the menu on.
        private static void StylePlate(Styled record, Graphic graphic, float alpha)
        {
            if (graphic == null)
                return;
            if (graphic is Image image)
            {
                record.Ledger.Apply(image, SpriteKey,
                    () => image.sprite,
                    value => image.sprite = value,
                    _ => null,
                    () => image != null);
            }

            HairlineUpgradesHudChrome.TrackColor(record.Ledger, graphic, new Color(0f, 0f, 0f, alpha));
        }

        // A plate that takes clicks (a Button's target, a click catcher) goes clear, so it still takes
        // them; any other graphic is switched off. Either way its color stays the consumer's to write.
        private static void Hide(Styled record, Graphic graphic)
        {
            if (graphic.raycastTarget)
                HairlineUpgradesHudChrome.TrackColor(record.Ledger, graphic, Transparent);
            else
                HairlineContractChrome.TrackDisabled(record.Ledger, graphic);
        }

        private Color GlyphColor(Color stock) => Inked(stock, HairlinePlayerMenuLook.GlyphInk(ToneOf(stock)));

        private static TMP_Text FindText(Transform node, string path)
        {
            Transform child = node.Find(path);
            return child != null ? child.GetComponent<TMP_Text>() : null;
        }

        // ---------------------------------------------------------------- texts

        private void StyleText(Transform node, string name, string parentName, ref Styled record)
        {
            // An icon stand-in is an icon, never themed: nothing is tracked and no ink is hooked.
            if (PlayerMenuParts.IsIconText(name))
                return;

            TMP_Text text = node.GetComponent<TMP_Text>();
            if (text == null)
                return;

            PlayerMenuText role = PlayerMenuParts.ClassifyText(name, parentName);
            Styled styled = Record(node, ref record);
            HairlineContractChrome.TrackFont(styled.Ledger, text, _font);
            float spacing = HairlinePlayerMenuLook.Spacing(role);
            if (PlayerMenuParts.IsGateCount(name, parentName))
            {
                StyleGateCount(styled, text);
            }
            else if (!float.IsNaN(spacing))
            {
                var guard = new TextGuard(text, role, HairlinePlayerMenuLook.FitFloor(name, parentName));
                styled.Guard = guard;
                PairNameLine(guard, node, name, parentName);
                styled.Ledger.Apply(text, SpacingKey,
                    () => text.characterSpacing,
                    value => text.characterSpacing = value,
                    _ => HairlinePlayerMenuLook.FitSpacing(role, guard.Fit),
                    () => text != null);
            }

            styled.Ledger.Apply(text, FontStyleKey,
                () => text.fontStyle,
                value => text.fontStyle = value,
                stock => (FontStyles)HairlinePlayerMenuLook.ThemedFontStyle(role, (int)stock),
                () => text != null);

            Selectable gate = null;
            if (role == PlayerMenuText.Action)
            {
                Transform button = node.parent;
                gate = button != null ? button.GetComponent<Selectable>() : null;
            }

            // A price caption's color is the price rule's: never red, its count in Accent when affordable.
            bool price = role == PlayerMenuText.Label && PlayerMenuParts.IsPriceText(name);
            styled.TextInk = MenuTextInk.Hook(this, text, role, gate, price);
            GuardFit(styled);
        }

        // A locked tier plate's have/gate count: no letter spacing and one size for every string. The consumer centres it beside its
        // lock glyph from the width it measures at bind, so a fit that moved the width afterwards would leave the pair off the plate.
        private static void StyleGateCount(Styled styled, TMP_Text text)
        {
            HairlineUpgradesHudChrome.TrackSpacing(styled.Ledger, text, 0f);
            Transform face = text.transform.parent;
            var plate = face != null ? face.parent as RectTransform : null;
            var glyph = face != null ? face.Find(PlayerMenuParts.GateLock) as RectTransform : null;
            if (plate == null || glyph == null)
                return;

            float stock = text.fontSize;
            float reference = PlayerMenuTextFit.Need(text, HairlinePlayerMenuLook.GateReference, false, 0f, 0f);
            float size = HairlinePlayerMenuLook.GateSize(stock, reference, plate.rect.width, glyph.rect.width);
            if (size != stock)
                HairlineUpgradesHudChrome.TrackFontSize(styled.Ledger, text, size);
        }

        // A perk node's two name lines share one fit (PlayerMenuFitRule.PairedFit): the second styled links its guard and the first's
        // as partners, each applying the stronger of the two measured fits.
        private void PairNameLine(TextGuard guard, Transform line, string name, string parentName)
        {
            if (!PlayerMenuParts.IsNodeNameLine(name, parentName))
                return;

            int node = line.parent.GetInstanceID();
            if (_nameGuard != null && _nameGuardNode == node)
            {
                _nameGuard.Partner = guard;
                guard.Partner = _nameGuard;
                _nameGuard = null;
            }
            else
            {
                _nameGuard = guard;
                _nameGuardNode = node;
            }
        }

        // Refresh: every live role text whose measurement is out of date and every perk node whose size moved.
        private void FitAll()
        {
            for (int i = 0; i < _styled.Count; i++)
            {
                Styled record = _styled[i];
                if (record.Guard == null && record.Marks == null)
                    continue;

                try
                {
                    if (record.Guard != null)
                        GuardFit(record);
                    if (record.Marks != null)
                        FitMarks(record);
                }
                catch (Exception ex)
                {
                    if (!_errorReported)
                    {
                        _errorReported = true;
                        UiPlugin.Log?.LogWarning($"[Y4NGZUI] Hairline player menu could not fit a part: {ex.Message}");
                    }
                }
            }
        }

        // The overflow guard of one text (see the class summary). A key that is unchanged costs a string compare and a rect read; a
        // text that is off, inactive or not laid out yet is retried at the next Refresh and at the post-layout re-check.
        private void GuardFit(Styled record)
        {
            TextGuard guard = record.Guard;
            TMP_Text text = guard?.Text;
            if (text == null)
                return;

            if (!text.isActiveAndEnabled)
            {
                _recheck = true;
                return;
            }

            Rect rect = text.rectTransform.rect;
            if (rect.width <= 0f || rect.height <= 0f)
            {
                _recheck = true;
                return;
            }

            float spacing = HairlinePlayerMenuLook.Spacing(guard.Role);
            string content = text.text;
            bool measure = PlayerMenuFitRule.MustRefit(guard.HasKey, guard.Key, Key(text, content, rect, spacing));

            // An unmoved text still applies again when its partner line's measurement moved the fit it applies.
            if (!measure && AppliedFit(guard) == guard.Fit)
                return;

            _recheck = true;
            if (measure)
                guard.Measured = MeasureText(guard, spacing, out guard.Short);

            PlayerMenuFit fit = AppliedFit(guard);
            if (fit != guard.Fit)
            {
                guard.Fit = fit;
                record.Ledger.ReapplyAll();
            }

            if (guard.Owns && fit == PlayerMenuFit.AutoSize)
            {
                PlayerMenuTextFit.ApplyAutoSize(text, true, guard.StockSize, guard.Floor);
                guard.AutoOn = true;
            }
            else
            {
                ReleaseAutoSize(guard);
            }

            // Read after the guard's own writes, so only the consumer's next write, a new string or a new rect moves it.
            guard.HasKey = true;
            guard.Key = Key(text, content, rect, spacing);
        }

        // One measurement of the guard's text: the fit it needs on its own at the consumer's size, with the guard's own auto-size off for
        // a wrapping text's height. A re-render that turned the guard's auto-size off wrote the consumer's size: that is the stock now,
        // and the guard's range goes back. A text the consumer auto-sizes keeps its own auto-size: the guard only drops its spacing.
        private static PlayerMenuFit MeasureText(TextGuard guard, float spacing, out bool tooShort)
        {
            TMP_Text text = guard.Text;
            if (guard.AutoOn && !text.enableAutoSizing)
            {
                guard.StockSize = text.fontSize;
                ReleaseAutoSize(guard);
            }

            // While the guard has auto-size on, TMP rewrites the size; the stock was read before it did.
            if (!guard.AutoOn)
            {
                guard.Owns = !text.enableAutoSizing;
                guard.StockMin = text.fontSizeMin;
                guard.StockMax = text.fontSizeMax;
                guard.StockSize = text.fontSize;
            }

            bool suspend = guard.AutoOn && text.enableWordWrapping;
            if (suspend)
                PlayerMenuTextFit.ApplyAutoSize(text, false, guard.StockSize, guard.Floor);
            PlayerMenuFit fit;
            try
            {
                fit = PlayerMenuTextFit.Measure(
                    text, guard.Role, guard.StockSize, spacing, guard.Floor, out tooShort, HairlinePlayerMenuLook.FitOverflow);
            }
            finally
            {
                if (suspend)
                    PlayerMenuTextFit.ApplyAutoSize(text, true, guard.StockSize, guard.Floor);
            }

            return fit == PlayerMenuFit.AutoSize && !guard.Owns ? PlayerMenuFit.DropSpacing : fit;
        }

        // The fit the guard applies: its own measured fit paired with its partner line's (a partner that is gone, inactive or empty
        // counts as Keep), and never auto-size on a text the consumer auto-sizes.
        private static PlayerMenuFit AppliedFit(TextGuard guard)
        {
            TextGuard partner = guard.Partner;
            bool live = partner != null && partner.Text != null && partner.Text.isActiveAndEnabled && !string.IsNullOrEmpty(partner.Text.text);
            PlayerMenuFit fit = PlayerMenuFitRule.PairedFit(guard.Measured, live ? partner.Measured : PlayerMenuFit.Keep);
            return fit == PlayerMenuFit.AutoSize && !guard.Owns ? PlayerMenuFit.DropSpacing : fit;
        }

        // What a measurement of the text reads: the size TMP measures at is fontSizeMax while it auto-sizes.
        private static PlayerMenuFitRule.FitKey Key(TMP_Text text, string content, Rect rect, float spacing)
        {
            bool autoSizing = text.enableAutoSizing;
            return new PlayerMenuFitRule.FitKey(content, rect.width, rect.height, autoSizing,
                autoSizing ? text.fontSizeMax : text.fontSize, spacing, (int)text.fontStyle);
        }

        // ---------------------------------------------------------------- perk node marks

        // A perk node's name lines and corner marks, as offsets on their stock anchored positions through the node's own ledger.
        // Both are measured by FitMarks when the node's size is first read or moves; until then the offsets are zero.
        private void StyleNodeMarks(Transform node, ref Styled record)
        {
            RectTransform rect = node as RectTransform;
            RectTransform icon = node.Find(PlayerMenuParts.Icon) as RectTransform;
            if (rect == null || icon == null)
                return;

            var lines = new List<RectTransform>(2);
            TMP_Text line2 = null;
            for (int i = 0; i < 2; i++)
            {
                Transform line = node.Find(i == 0 ? PlayerMenuParts.NodeNameLine1 : PlayerMenuParts.NodeNameLine2);
                if (line == null || !(line is RectTransform lineRect))
                    continue;
                lines.Add(lineRect);
                if (i == 1)
                    line2 = line.GetComponent<TMP_Text>();
            }

            var corners = new List<RectTransform>(NodeCornerMarks.Length);
            for (int i = 0; i < NodeCornerMarks.Length; i++)
            {
                if (node.Find(NodeCornerMarks[i]) is RectTransform mark && mark.anchorMin == mark.anchorMax)
                    corners.Add(mark);
            }

            var marks = new NodeMarks(rect, icon, node.Find(NodePips) as RectTransform, lines.ToArray(), line2, corners.ToArray());
            Styled styled = Record(node, ref record);
            styled.Marks = marks;
            HudStockRestoreLedger ledger = styled.Ledger;
            for (int i = 0; i < marks.Lines.Length; i++)
                TrackOffset(ledger, marks.Lines[i], () => new Vector2(0f, marks.Lift));
            for (int i = 0; i < marks.Corners.Length; i++)
            {
                int index = i;
                TrackOffset(ledger, marks.Corners[index], () => marks.Shift[index]);
            }
        }

        private static void TrackOffset(HudStockRestoreLedger ledger, RectTransform rect, Func<Vector2> offset)
        {
            ledger.Apply(rect, AnchoredPositionKey,
                () => rect.anchoredPosition,
                value => rect.anchoredPosition = value,
                stock => stock + offset(),
                () => rect != null);
        }

        // One node's offsets at its current size. Positions are read off anchors and offsets (no layout pass, no transform), with the
        // offsets the ledger has written taken off, so the measurement is of the stock geometry and a node that is resized never stacks.
        private void FitMarks(Styled record)
        {
            NodeMarks marks = record.Marks;
            if (marks.Node == null)
                return;

            Rect node = marks.Node.rect;
            if (node.width <= 0f || node.height <= 0f)
            {
                _recheck = true;
                return;
            }

            if (marks.HasKey
                && Mathf.Abs(node.width - marks.KeyWidth) <= FitKeyEpsilon
                && Mathf.Abs(node.height - marks.KeyHeight) <= FitKeyEpsilon)
            {
                return;
            }

            marks.HasKey = true;
            marks.KeyWidth = node.width;
            marks.KeyHeight = node.height;

            bool changed = false;
            if (marks.Pips != null && marks.Line2 != null && marks.Lines.Length == 2)
            {
                float size = marks.Line2.enableAutoSizing ? marks.Line2.fontSizeMax : marks.Line2.fontSize;
                float lift = HairlinePlayerMenuLook.NameLift(
                    TopBelow(node, marks.Lines[1], marks.Lift), TopBelow(node, marks.Pips, 0f), size);
                changed = lift != marks.Lift;
                marks.Lift = lift;
            }

            if (StockRect(node, marks.Icon, Vector2.zero, out Rect icon))
            {
                for (int i = 0; i < marks.Corners.Length; i++)
                {
                    if (!StockRect(node, marks.Corners[i], marks.Shift[i], out Rect mark))
                        continue;

                    HairlinePlayerMenuLook.MarkShift(
                        mark.xMin, mark.yMin, mark.xMax, mark.yMax, icon.xMin, icon.yMin, icon.xMax, icon.yMax, out float dx, out float dy);
                    var shift = new Vector2(dx, dy);
                    if (shift == marks.Shift[i])
                        continue;
                    marks.Shift[i] = shift;
                    changed = true;
                }
            }

            if (changed)
                record.Ledger.ReapplyAll();
        }

        // The top edge of a part, menu units down from its node's top, with the vertical offset the ledger wrote taken off.
        private static float TopBelow(Rect node, RectTransform part, float applied) =>
            node.height * (1f - part.anchorMax.y) - (part.offsetMax.y - applied);

        // A point-anchored part's rect in its node's local space, with the offset the ledger wrote taken off; false for a stretched one.
        private static bool StockRect(Rect node, RectTransform part, Vector2 applied, out Rect rect)
        {
            rect = default;
            if (part.anchorMin != part.anchorMax)
                return false;

            Vector2 size = part.sizeDelta;
            Vector2 anchor = new Vector2(node.xMin + part.anchorMin.x * node.width, node.yMin + part.anchorMin.y * node.height);
            rect = new Rect(anchor + part.anchoredPosition - applied - Vector2.Scale(part.pivot, size), size);
            return true;
        }

        // The consumer's auto-size back (off, min, max, then size), so that AutoOn false means nothing of the
        // guard's remains on the text. Nothing for a text the guard never auto-sized.
        private static void ReleaseAutoSize(TextGuard guard)
        {
            if (!guard.AutoOn)
                return;

            guard.AutoOn = false;
            if (guard.Text != null)
                PlayerMenuTextFit.RestoreAutoSize(guard.Text, guard.StockMin, guard.StockMax, guard.StockSize);
        }

        // Detach: the consumer's auto-size back, before the ledger hands the spacing back.
        private static void RestoreGuard(Styled record)
        {
            if (record.Guard != null)
                ReleaseAutoSize(record.Guard);
        }

        // One extra guard pass after the frame's layout: Refresh runs in LateUpdate, before the canvas layout
        // rebuild, so a label built or shown this frame was measured against a rect that is not laid out yet.
        // CanvasUpdateRegistry subscribed its PerformUpdate (layout, then graphics) in its constructor, so this
        // handler runs after both and its writes only queue a rebuild for the next frame.
        private void SchedulePostLayout()
        {
            if (!_recheck || _postLayoutPending || _inPostLayout || IsDisposed)
                return;

            _postLayoutPending = true;
            Canvas.willRenderCanvases += _postLayout;
        }

        private void PostLayout()
        {
            Canvas.willRenderCanvases -= _postLayout;
            _postLayoutPending = false;
            if (IsDisposed || _root == null)
                return;

            // Bounded: what this pass still finds unsettled waits for the next Refresh.
            _inPostLayout = true;
            try
            {
                FitAll();
                ReportShortSlots();
            }
            finally
            {
                _inPostLayout = false;
                _recheck = false;
            }
        }

        // A slot shorter than its text's line box at the floor size, reported once per text and only after the frame's layout: Refresh
        // measures a text in the rect it had before the layout, and a layout-sized slot (a level row's cost line) then grows to the
        // theme's line box, so only a fixed slot is still short here.
        private void ReportShortSlots()
        {
            for (int i = 0; i < _styled.Count; i++)
            {
                TextGuard guard = _styled[i].Guard;
                if (guard == null || !guard.Short || guard.ReportedShort || guard.Text == null || !guard.Text.isActiveAndEnabled)
                    continue;

                guard.ReportedShort = true;
                UiPlugin.Log?.LogWarning(
                    $"[Y4NGZUI] Hairline player menu text '{guard.Text.name}' is shorter than its line box at the floor size ({guard.Floor}): TMP draws nothing for it until the prefab slot is taller.");
            }
        }

        // ---------------------------------------------------------------- chrome

        private void AddChrome(Styled record, PlayerMenuPart part, float armPx)
        {
            record.Part = part;
            record.Arm = armPx * _pixel;
            _chromed.Add(record);
        }

        private void UpdateChrome()
        {
            for (int i = 0; i < _chromed.Count; i++)
            {
                Styled record = _chromed[i];
                if (record.Owner == null || !(record.Owner.transform is RectTransform host))
                    continue;

                switch (record.Part)
                {
                    case PlayerMenuPart.Plate:
                        EnsureCorners(record, PlateFrame(record, host), HairlineUpgradesInk.Ink);
                        break;
                    case PlayerMenuPart.Backing:
                    case PlayerMenuPart.Section:
                    case PlayerMenuPart.Preview:
                        EnsureCorners(record, host, HairlineUpgradesInk.InkDim);
                        break;
                    case PlayerMenuPart.Card:
                        EnsureCorners(record, host, HairlinePlayerMenuLook.CardInk(IsCardSelected(record)));
                        break;
                    case PlayerMenuPart.Action:
                        UpdateAction(record, host);
                        break;
                    case PlayerMenuPart.Header:
                        EnsureRule(record, host, PlayerMenuLine.HeaderRule, HairlinePlayerMenuLook.HeaderRule, HairlineStyle.Ink,
                            top: false, HairlinePlayerMenuLook.HeaderRuleInsetPx);
                        break;
                    case PlayerMenuPart.Footer:
                        EnsureRule(record, host, PlayerMenuLine.FooterRule, HairlinePlayerMenuLook.FooterRule, HairlineStyle.Ink,
                            top: true, 0f);
                        break;
                    case PlayerMenuPart.Metric:
                        EnsureRule(record, host, PlayerMenuLine.MetricRule, HairlinePlayerMenuLook.MetricRule, HairlineStyle.InkDim,
                            top: false, 0f);
                        break;
                    case PlayerMenuPart.Rule:
                        if (record.Line == PlayerMenuLine.None)
                            EnsureStockRule(record, host);
                        else
                            EnsureTierLine(record);
                        break;
                    case PlayerMenuPart.FocusRing:
                        EnsureFocusSides(record, host);
                        break;
                    case PlayerMenuPart.Tab:
                        UpdateTab(record);
                        break;
                }
            }
        }

        private void UpdateAction(Styled record, RectTransform host)
        {
            bool interactable = record.Gate == null || record.Gate.interactable;
            EnsureCorners(record, host, HairlinePlayerMenuLook.ActionInk(interactable));
            if (interactable == record.Interactable)
                return;

            // The label inks by the button's state; a state change alone does not rebuild its mesh.
            record.Interactable = interactable;
            if (record.Label != null)
                record.Label.havePropertiesChanged = true;
        }

        private void UpdateTab(Styled record)
        {
            TMP_Text label = record.Label;
            if (label == null)
                return;

            if (Lost(record.Rule))
            {
                HairlineContractChrome.DestroyDetached(record.Rule);
                float height = HairlinePlayerMenuLook.UnderlinePx * _pixel;
                float inset = HairlinePlayerMenuLook.UnderlineInsetPx * _pixel;
                record.Rule = HairlineChrome.CreateLine(label.rectTransform, HairlinePlayerMenuLook.TabUnderline,
                    HairlineStyle.Accent, Vector2.zero, new Vector2(1f, 0f),
                    new Vector2(0f, -(HairlinePlayerMenuLook.UnderlineGapPx * _pixel + height * 0.5f)),
                    new Vector2(-2f * inset, height));
            }

            record.Rule.enabled = PlayerMenuParts.IsTabSelected(ToneOf(label.color));
        }

        private bool IsCardSelected(Styled record)
        {
            if (record.Cue == null)
            {
                Transform cue = record.Owner.transform.Find(PlayerMenuParts.SelectionCue(record.Card));
                if (cue == null)
                    return false;
                // A skill node's stroke is NodeBorder's child; a cosmetic card's is BorderFrame itself.
                record.Cue = PlayerMenuParts.SelectionCueIsTint(record.Card)
                    ? (Component)cue.GetComponentInChildren<Graphic>(true)
                    : cue;
                if (record.Cue == null)
                    return false;
            }

            PlayerMenuTone tone = record.Cue is Graphic stroke ? ToneOf(stroke.color) : PlayerMenuTone.Body;
            return PlayerMenuParts.IsCardSelected(record.Card, record.Cue.gameObject.activeSelf, tone);
        }

        // The plate's brackets sit outside its corners: an owned rect, outset from the panel.
        private RectTransform PlateFrame(Styled record, RectTransform panel)
        {
            if (!Lost(record.Frame))
                return record.Frame;

            HairlineContractChrome.DestroyDetached(record.Frame);
            record.Corners = null;
            float outset = HairlinePlayerMenuLook.PlateBracketOutsetPx * _pixel;
            RectTransform frame = HairlineChrome.CreateRect(panel, HairlinePlayerMenuLook.Brackets);
            frame.offsetMin = new Vector2(-outset, -outset);
            frame.offsetMax = new Vector2(outset, outset);
            record.Frame = frame;
            return frame;
        }

        // (Re)builds the corners when they are missing or the consumer cleared them with its container's
        // children (it deactivates, then destroys them), and re-inks them when the state changed.
        private void EnsureCorners(Styled record, RectTransform frame, HairlineUpgradesInk ink)
        {
            Color color = HairlineUpgradesHudChrome.InkColor(ink);
            if (record.Corners == null || Lost(record.Corners[0]))
            {
                DestroyCorners(record);
                record.Corners = HairlineChrome.CreateBrackets(frame, record.Arm, Stroke(PlayerMenuLine.Bracket), color, useSprite: false);
                record.CornerInk = ink;
                ApplyArms(record.Corners, record.Arm, Stroke(PlayerMenuLine.Bracket), _introT);
                return;
            }

            if (record.CornerInk == ink)
                return;
            record.CornerInk = ink;
            for (int i = 0; i < record.Corners.Length; i++)
            {
                if (record.Corners[i] != null)
                    record.Corners[i].color = color;
            }
        }

        private void EnsureRule(
            Styled record, RectTransform host, PlayerMenuLine line, string name, Color color, bool top, float insetPx)
        {
            if (!Lost(record.Rule))
                return;

            HairlineContractChrome.DestroyDetached(record.Rule);
            float inset = insetPx * _pixel;
            float y = top ? 1f : 0f;
            record.Rule = HairlineChrome.CreateLine(host, name, color,
                new Vector2(0f, y), new Vector2(1f, y), Vector2.zero, new Vector2(-2f * inset, Stroke(line)));
        }

        // A stock separator or underline: an InkDim line on the stock rect's own extent, its thin axis set to the
        // stroke and centred on the stock line (the stock is hidden). The orientation is read off the stock rect's
        // anchors, which need no layout pass: stretched across, a horizontal line; stretched down, a vertical one;
        // otherwise its authored size decides.
        private void EnsureStockRule(Styled record, RectTransform host)
        {
            if (!Lost(record.Rule))
                return;

            HairlineContractChrome.DestroyDetached(record.Rule);
            float stroke = Stroke(PlayerMenuLine.Rule);
            Vector2 span = host.anchorMax - host.anchorMin;
            bool horizontal = span.x != span.y ? span.x > span.y : host.sizeDelta.x >= host.sizeDelta.y;
            record.Rule = horizontal
                ? HairlineChrome.CreateLine(host, HairlinePlayerMenuLook.RuleLine, HairlineStyle.InkDim,
                    new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(0f, stroke))
                : HairlineChrome.CreateLine(host, HairlinePlayerMenuLook.RuleLine, HairlineStyle.InkDim,
                    new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(stroke, 0f));
        }

        // A tier band's stock separator and access rail, replaced by two lines on the band: the top rule across its
        // top edge (to the band's right padding, as the stock separator ended) and the left rail from under that rule
        // down to the band's bottom edge. The rail starts where the rule ends, so the corner is one square, drawn
        // once, and the translucent ink does not darken there.
        private void EnsureTierLine(Styled record)
        {
            if (!Lost(record.Rule))
                return;

            HairlineContractChrome.DestroyDetached(record.Rule);
            RectTransform band = record.Host;
            if (band == null)
                return;

            float stroke = Stroke(record.Line);
            Color ink = UiPalette.WithAlpha(HairlineStyle.Ink, HairlinePlayerMenuLook.TierRuleAlpha);
            if (record.Line == PlayerMenuLine.TierTop)
            {
                LayoutGroup layout = band.GetComponent<LayoutGroup>();
                float right = layout != null ? layout.padding.right : 0f;
                record.Rule = HairlineChrome.CreateLine(band, HairlinePlayerMenuLook.TierTopRule, ink,
                    new Vector2(0f, 1f), Vector2.one, new Vector2(-0.5f * right, -0.5f * stroke), new Vector2(-right, stroke));
            }
            else
            {
                record.Rule = HairlineChrome.CreateLine(band, HairlinePlayerMenuLook.TierRail, ink,
                    Vector2.zero, new Vector2(0f, 1f), new Vector2(0.5f * stroke, -0.5f * stroke), new Vector2(stroke, -stroke));
            }
        }

        // The nearest TierBand_* above a stock tier rule (the separator sits in the band's Heading, the rail in the
        // band itself); its own parent when the name is not found. Called once per styled node.
        private static RectTransform TierBandOf(Transform rule)
        {
            for (Transform t = rule.parent; t != null; t = t.parent)
            {
                if (t.name.StartsWith(PlayerMenuParts.TierBandPrefix, StringComparison.Ordinal))
                    return t as RectTransform;
            }

            return rule.parent as RectTransform;
        }

        // The keyboard focus ring: four Ink sides on the stock ring's rect, the top and bottom across it and the
        // left and right between them, so the rectangle is complete and no corner is drawn twice. They are children
        // of the ring, so the item's animator fading its CanvasGroup still shows and hides them.
        private void EnsureFocusSides(Styled record, RectTransform host)
        {
            if (record.Sides != null && !Lost(record.Sides[0]))
                return;

            DestroySides(record);
            float stroke = Stroke(PlayerMenuLine.FocusRing);
            Color ink = HairlineStyle.Ink;
            string name = HairlinePlayerMenuLook.FocusSide;
            record.Sides = new[]
            {
                HairlineChrome.CreateLine(host, name, ink, new Vector2(0f, 1f), Vector2.one,
                    new Vector2(0f, -0.5f * stroke), new Vector2(0f, stroke)),
                HairlineChrome.CreateLine(host, name, ink, Vector2.zero, new Vector2(1f, 0f),
                    new Vector2(0f, 0.5f * stroke), new Vector2(0f, stroke)),
                HairlineChrome.CreateLine(host, name, ink, Vector2.zero, new Vector2(0f, 1f),
                    new Vector2(0.5f * stroke, 0f), new Vector2(stroke, -2f * stroke)),
                HairlineChrome.CreateLine(host, name, ink, new Vector2(1f, 0f), Vector2.one,
                    new Vector2(-0.5f * stroke, 0f), new Vector2(stroke, -2f * stroke)),
            };
        }

        private static bool Lost(Component chrome) => chrome == null || !chrome.gameObject.activeSelf;

        private static void DestroyCorners(Styled record)
        {
            if (record.Corners == null)
                return;
            for (int i = 0; i < record.Corners.Length; i++)
                HairlineContractChrome.DestroyDetached(record.Corners[i]);
            record.Corners = null;
        }

        private static void DestroySides(Styled record)
        {
            if (record.Sides == null)
                return;
            for (int i = 0; i < record.Sides.Length; i++)
                HairlineContractChrome.DestroyDetached(record.Sides[i]);
            record.Sides = null;
        }

        private static void RemoveChrome(Styled record)
        {
            DestroyCorners(record);
            DestroySides(record);
            HairlineContractChrome.DestroyDetached(record.Frame);
            HairlineContractChrome.DestroyDetached(record.Rule);
            record.Frame = null;
            record.Rule = null;
        }

        // ---------------------------------------------------------------- motion

        private void ApplyIntro(float t01)
        {
            _introT = t01;
            float stroke = Stroke(PlayerMenuLine.Bracket);
            for (int i = 0; i < _chromed.Count; i++)
            {
                Image[] corners = _chromed[i].Corners;
                if (corners != null)
                    ApplyArms(corners, _chromed[i].Arm, stroke, t01);
            }
        }

        // The pose HairlineChrome.CreateBrackets builds without its sprite, with every arm scaled by the intro: a
        // horizontal and a vertical stroke per corner, pivoted on it.
        private static void ApplyArms(Image[] corners, float arm, float stroke, float t01)
        {
            float length = HairlinePlayerMenuLook.IntroArm(arm, t01);
            for (int i = 0; i < corners.Length; i++)
            {
                if (corners[i] == null)
                    continue;
                corners[i].rectTransform.sizeDelta = i % 2 == 0
                    ? new Vector2(length, stroke)
                    : new Vector2(stroke, Mathf.Max(0f, length - stroke));
            }
        }

        // ---------------------------------------------------------------- palette

        private static PlayerMenuPalette ReadPalette()
        {
            UiPalette palette = UiTheme.Palette;
            return new PlayerMenuPalette(Rgb(palette.Accent), Rgb(palette.Dim), Rgb(palette.Muted),
                Rgb(palette.Warning), Rgb(palette.Danger));
        }

        private static PlayerMenuRgb Rgb(Color color) => new PlayerMenuRgb(color.r, color.g, color.b);

        private PlayerMenuTone ToneOf(Color color) => _palette.Tone(Rgb(color));

        private static Color Inked(Color stock, HairlineUpgradesInk ink)
        {
            Color color = HairlineUpgradesHudChrome.InkColor(ink);
            color.a = HairlinePlayerMenuLook.InkAlpha(stock.a, color.a);
            return color;
        }

        // ---------------------------------------------------------------- restore

        private void RestoreAll()
        {
            Canvas.willRenderCanvases -= _postLayout;
            _postLayoutPending = false;
            for (int i = _styled.Count - 1; i >= 0; i--)
            {
                Styled record = _styled[i];
                RemoveChrome(record);
                record.TextInk?.Unhook();
                RestoreGuard(record);
                record.Ledger.RestoreAll();
            }

            ReportFailures();
            _styled.Clear();
            _chromed.Clear();
            _known.Clear();
            _walked.Clear();
        }

        protected override void OnDisposed() => UpgradesThemeCoverage.Unregister(_root);

        private void ReportFailures()
        {
            if (_failureReported)
                return;
            for (int i = 0; i < _styled.Count; i++)
            {
                if (_styled[i].Ledger.Failures == 0)
                    continue;
                _failureReported = true;
                UiPlugin.Log?.LogWarning(
                    "[Y4NGZUI] Hairline player menu could not apply or restore a stock property; further failures are not logged.");
                return;
            }
        }

        /// <summary>
        /// Inks one text per character from <c>OnPreRenderText</c> (every mesh build, before the upload):
        /// each character's stock color (TMP's <c>characterInfo.color</c>, the base or tag color) is classed
        /// against the live palette and its four vertices take the ink of that tone, keeping each vertex's
        /// alpha times the ink's. The text's own color is never written; <see cref="Unhook"/> queues one
        /// rebuild, which draws the consumer's colors again.
        /// </summary>
        private sealed class MenuTextInk
        {
            private readonly HairlinePlayerMenuAttachment _owner;
            private readonly TMP_Text _text;
            private readonly PlayerMenuText _role;
            private readonly Selectable _gate;
            private readonly bool _price;
            private readonly Action<TMP_TextInfo> _recolor;

            private MenuTextInk(
                HairlinePlayerMenuAttachment owner, TMP_Text text, PlayerMenuText role, Selectable gate, bool price)
            {
                _owner = owner;
                _text = text;
                _role = role;
                _gate = gate;
                _price = price;
                _recolor = Recolor;
            }

            /// <summary>Hooks <paramref name="text"/> and queues a rebuild so the inks show at once.</summary>
            internal static MenuTextInk Hook(
                HairlinePlayerMenuAttachment owner, TMP_Text text, PlayerMenuText role, Selectable gate, bool price)
            {
                var ink = new MenuTextInk(owner, text, role, gate, price);
                text.OnPreRenderText += ink._recolor;
                text.havePropertiesChanged = true;
                return ink;
            }

            /// <summary>Unhooks and queues a rebuild; nothing for a destroyed text.</summary>
            internal void Unhook()
            {
                if (_text == null)
                    return;
                _text.OnPreRenderText -= _recolor;
                _text.havePropertiesChanged = true;
            }

            private void Recolor(TMP_TextInfo info)
            {
                TMP_CharacterInfo[] characters = info?.characterInfo;
                TMP_MeshInfo[] meshes = info?.meshInfo;
                if (characters == null || meshes == null)
                    return;

                PlayerMenuPalette palette = _owner._palette;
                bool dimmed = _gate != null && !_gate.interactable;
                bool metric = _role == PlayerMenuText.Metric;
                var split = new PlayerMenuMetricSplit();
                // A price's count is the leading digits of its source text; character.index is the source index.
                int countLength = _price ? PlayerMenuParts.PriceCountLength(_text.text) : 0;
                int count = Mathf.Min(info.characterCount, characters.Length);
                for (int i = 0; i < count; i++)
                {
                    TMP_CharacterInfo character = characters[i];
                    // Fed every character, spaces included: the label ends at the first double space.
                    bool labelWord = metric && split.IsLabel(character.character);
                    if (!character.isVisible || character.elementType != TMP_TextElementType.Character)
                        continue;

                    int mesh = character.materialReferenceIndex;
                    if (mesh < 0 || mesh >= meshes.Length)
                        continue;
                    Color32[] colors = meshes[mesh].colors32;
                    int vertex = character.vertexIndex;
                    if (colors == null || vertex < 0 || vertex + 3 >= colors.Length)
                        continue;

                    Color32 stock = character.color;
                    PlayerMenuTone tone = palette.Tone(PlayerMenuRgb.FromBytes(stock.r, stock.g, stock.b));
                    HairlineUpgradesInk ink = metric
                        ? HairlinePlayerMenuLook.MetricInk(labelWord, tone)
                        : _price
                            ? HairlinePlayerMenuLook.PriceInk(tone, character.index < countLength)
                            : HairlinePlayerMenuLook.TextInk(_role, tone, dimmed);
                    Color32 inkColor = HairlineUpgradesHudChrome.InkColor(ink);
                    for (int v = vertex; v < vertex + 4; v++)
                        colors[v] = new Color32(inkColor.r, inkColor.g, inkColor.b, (byte)(colors[v].a * inkColor.a / 255));
                }
            }
        }
    }
}
