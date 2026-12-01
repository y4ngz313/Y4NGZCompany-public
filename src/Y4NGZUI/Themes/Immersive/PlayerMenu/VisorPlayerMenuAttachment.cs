using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// Immersive's hold on Y4NGZUpgrades' player menu, the <c>Y4NGZMenu</c> canvas, while the frame draws: the menu restyled in place
    /// and bent onto the visor's curved glass (<see cref="VisorMenuBend"/>). The walk classifies every object by its name and its
    /// parent's (<see cref="VisorPlayerMenuLook"/>) and gives each the state of its owner, the nearest stateful object above it, read
    /// from the cue the menu keeps: a rail tab's or the home cell's label in the highlight, a segment's underline, a row's selected
    /// rail, a cosmetic card's stroke and status, a theme row's badge, a perk node's check, lock, link and price chip with its pointer
    /// hover (<see cref="VisorMenuHover"/>) and its Animator's <c>Focus</c>, a row plate's locked group, an action's interactable and
    /// label, the popup card's stroke. A member's own colour adds Danger and Dim. Y4NGZUpgrades keeps every position, size, string
    /// and colour it writes.
    ///
    /// <para><b>Writes</b>, each through a per-object <see cref="HudStockRestoreLedger"/> (stock follows the consumer) and handed back at
    /// detach, newest first: an Image's <c>sprite</c> (cleared on plates and outlined tiles), a Graphic's <c>enabled</c> (off on a
    /// hidden part that takes no raycast), a clone-art subtree's active, a text's font and shared material (the bundle's IBM Plex Mono,
    /// or its own font, with an edged copy of the font's material), its <c>fontStyle</c> (upper case) and <c>characterSpacing</c>; and
    /// through the placement's ledger (<see cref="VisorPlayerMenuPlacement"/>) the canvas scaler's mode and factor, the panel's
    /// anchored position and, on a shell that carries <see cref="PlayerMenuParts.WidthReflow"/>, the panel's width (its
    /// <c>sizeDelta</c>'s x alone). The overflow guard's auto-size (<c>enableAutoSizing</c>, <c>fontSizeMin</c>, <c>fontSizeMax</c>,
    /// <c>fontSize</c>) follows the shared guard protocol outside the ledger and goes back when the guard lets go and at detach.</para>
    ///
    /// <para><b>Adds</b>, each carrying <see cref="IVisorMenuChrome"/> and swept from the live root at detach, clones included: a
    /// <see cref="HairlineVertexInk"/> with its <see cref="VisorMenuInkMark"/> on each inked graphic (alpha 0 on a hidden part that
    /// takes raycasts), a <see cref="VisorMenuStockMark"/> on each object written through a ledger (so a clone of a styled template
    /// is handed the consumer's values, not the theme's), a <see cref="VisorMenuHover"/> on each perk node, and <c>Immersive*</c>
    /// objects with one <see cref="VisorMenuLineGraphic"/> each for the outlines, rules, corner and focus brackets and the equipped
    /// bar; and the bend's mesh effects and raycaster. The edged materials are owned and destroyed after the restores.</para>
    ///
    /// <para><b>Texts</b> are inked per character from <c>OnPreRenderText</c> in the look's ink, a character marked by its own colour in
    /// the look's marked ink, a Danger one in Warning (not the wallet, headers or node names), a metric line's label words and values by
    /// their tags; the texts' own <c>color</c> is never written. Every role text but a sentence, clipping or overflowing, is measured by
    /// the shared overflow guard (<see cref="PlayerMenuTextFit"/>) at the look's fit floor, again whenever the menu rewrites it.</para>
    ///
    /// <para><b>Per frame</b> only the tick runs (<c>Canvas.willRenderCanvases</c>): three frame points on the HUD plane at the
    /// helmet's rest pose (<see cref="ImmersiveFrame.RestPoint"/>) through the UI camera, the width rule
    /// (<see cref="VisorPlayerMenuWidth"/>) on their gains and the frame's pulls, and a placement write only when the width or the
    /// place moved (the first at attach, so the menu lays out its columns for the width right after the bind); after a walk that
    /// measured a text or a width change, the same handler runs one post-layout fit check first; the bend's tick runs last, its map
    /// being the same three probes. Everything else runs on <see cref="Refresh"/>, on a perk node's pointer hover and on its focus
    /// ring's fade (<c>OnCanvasGroupChanged</c>, a re-ink only when the Animator's <c>Focus</c> changed); the inks and lines run only
    /// when the menu rebuilds a mesh.</para>
    /// </summary>
    internal sealed partial class VisorPlayerMenuAttachment : HudAttachmentBase
    {
        private const string SpriteKey = "sprite";
        private const string EnabledKey = "enabled";
        private const string ActiveKey = "active";
        private const string OutlineName = VisorPlayerMenuLook.ChromePrefix + "Outline";
        private const string RuleName = VisorPlayerMenuLook.ChromePrefix + "Rule";
        private const string BracketsName = VisorPlayerMenuLook.ChromePrefix + "Brackets";
        private const string FocusName = VisorPlayerMenuLook.ChromePrefix + "Focus";
        private const string BarName = VisorPlayerMenuLook.ChromePrefix + "Bar";
        private const string TabLabelPath = PlayerMenuParts.ModeContent + "/" + PlayerMenuParts.Label;
        private const string HomeCellTitle = "FileTitle";
        private const string SegmentUnderline = "TreeTabActiveUnderline";
        private const string CardStatus = "Status";
        private const string RowPrice = "Right";
        private const string Equipped = "EQUIPPED";

        // A perk node's cues: its Animator's focus flag and the children that show its state.
        private static readonly int FocusHash = Animator.StringToHash("Focus");
        private const string NodeCheck = "Check", NodeLock = "Lock", NodeLink = "Link", NodeChip = "Chip";
        private const string NodeBadge = VisorPlayerMenuLook.Badge;
        private const string BadgeCheck = "BadgeCheck", BadgeLock = "BadgeLock", BadgePrice = "BadgePrice";

        [Flags]
        private enum NodeFlags : byte
        {
            None = 0,

            /// <summary>Immersive chrome or hidden clone art: its subtree is never walked.</summary>
            Pruned = 1,

            /// <summary>A section panel: its direct children may be pieces of the cloned vanilla box.</summary>
            SectionPanel = 2,

            /// <summary>A performance row or something under one: its pictures take the frame ink.</summary>
            RecordRow = 4,
        }

        /// <summary>A walked object: its flags and its owner, handed down to the objects built under it later.</summary>
        private struct Node
        {
            internal NodeFlags Flags;
            internal Owner Owner;
        }

        private enum OwnerKind : byte
        {
            Rail,
            HomeCell,
            Segment,
            Card,
            TreeNode,
            RowPlate,
            Action,
            PopupCard,
        }

        /// <summary>A stateful object of the menu, the cues it shows its state by and the styled objects under it.</summary>
        private sealed class Owner
        {
            internal readonly Transform Root;
            internal readonly OwnerKind Kind;
            internal readonly PlayerMenuCard Card;
            internal readonly List<Styled> Members = new List<Styled>();
            internal VisorMenuState State;

            // A rail tab's, the home cell's or an action's label; a cosmetic card's status, a list row's price.
            internal TMP_Text Label;

            // A cosmetic card's or the popup card's stroke.
            internal Graphic Tint;

            // A segment's underline, a list row's selected rails, a theme row's badge, a row plate's locked group.
            internal GameObject Shown;
            internal GameObject ShownToo;

            internal Selectable Gate;

            // A perk node.
            internal GameObject Check;
            internal GameObject Lock;
            internal GameObject Link;
            internal GameObject Badge;
            internal GameObject BadgeCheck;
            internal GameObject BadgeLock;
            internal TMP_Text Chip;
            internal TMP_Text BadgePrice;
            internal Animator Animator;
            // The lift of its name lines (VisorPlayerMenuLook.NameLift), read once from the rects before any line is lifted.
            internal float NameLift;
            internal bool NameLiftRead;
            // The overflow guard of its first name line styled, which the second pairs with.
            internal TextGuard NameGuard;
            internal VisorMenuHover Hover;
            internal bool Focus;

            internal Owner(Transform root, OwnerKind kind, PlayerMenuCard card)
            {
                Root = root;
                Kind = kind;
                Card = card;
            }
        }

        /// <summary>One styled menu object: its stock overrides, the ink and lines it takes, its text ink and overflow guard.</summary>
        private sealed class Styled
        {
            internal readonly GameObject Go;
            internal readonly HudStockRestoreLedger Ledger = new HudStockRestoreLedger();
            private VisorMenuStockMark _stockMark;

            // The object's stock mark (added when it has none), found at the first key written through the ledger.
            internal VisorMenuStockMark StockMark => _stockMark != null ? _stockMark : (_stockMark = VisorMenuStockMark.Of(Go));
            internal readonly string Name;
            internal readonly string Parent;
            internal readonly Owner Owner;
            internal bool OwnerRoot;
            internal PlayerMenuPart Part;

            // A part: its own graphic (null for a text), the vertex ink on it and whether the ledger holds it off.
            internal bool HasPart;
            internal Graphic Graphic;
            internal bool RecordRow;
            internal HairlineVertexInk Ink;
            internal VisorMenuInkMark InkMark;
            internal bool OffTracked;
            internal bool Off;
            internal bool SpriteCleared;
            internal bool TintNeutral;
            internal VisorMenuLineGraphic Outline;
            internal VisorMenuLineGraphic Rule;
            internal VisorMenuLineGraphic Brackets;
            internal VisorMenuLineGraphic Bar;

            // A text.
            internal TMP_Text Text;
            internal PlayerMenuText Role;
            internal TextInk TextInk;
            internal TextGuard Guard;

            // The state the look was last applied at.
            internal bool HasApplied;
            internal VisorMenuState Applied;

            internal Styled(GameObject go, string name, string parent, Owner owner)
            {
                Go = go;
                Name = name;
                Parent = parent;
                Owner = owner;
            }
        }

        private static readonly Predicate<Styled> IsDead = s => s.Go == null;
        private static readonly Predicate<Owner> IsGone = o => o.Root == null;
        private static readonly List<IVisorMenuChrome> Chrome = new List<IVisorMenuChrome>();

        private readonly RectTransform _root;
        private readonly List<Styled> _styled = new List<Styled>();
        private readonly List<Owner> _owners = new List<Owner>();
        private readonly List<TMP_Text> _texts = new List<TMP_Text>();
        // Every object of the last walk and of the current one, by instance id: only new ones are styled, and an object gone from
        // the menu drops out at the next walk.
        private Dictionary<int, Node> _known = new Dictionary<int, Node>();
        private Dictionary<int, Node> _walked = new Dictionary<int, Node>();
        private PlayerMenuPalette _palette;
        // Set while the attachment writes to the menu: a Refresh or an owner event raised by its own writes is dropped.
        private bool _writing;
        private bool _errorReported;
        private bool _failureReported;

        private VisorPlayerMenuAttachment(RectTransform root)
        {
            _root = root;
            _tick = Tick;
            OnRestore(RestoreAll);
            // The color-preset polish leaves the menu to the theme until OnDisposed.
            UpgradesThemeCoverage.Register(root);
        }

        /// <summary>Attaches to <paramref name="root"/>; a failure part-way restores what it did, sweeps what it added and rethrows.</summary>
        internal static VisorPlayerMenuAttachment Attach(RectTransform root)
        {
            var attachment = new VisorPlayerMenuAttachment(root);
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

        /// <summary>The menu keeps its own motion: every cue returns 0.</summary>
        public override float Play(HudMotionCue cue) => 0f;

        /// <summary>Re-asserts the overrides, styles what was built since the last walk, re-reads every owner's state and fits the texts.</summary>
        public override void Refresh()
        {
            if (IsDisposed || _root == null || _writing)
                return;

            _writing = true;
            try
            {
                Pass();
            }
            finally
            {
                _writing = false;
            }

            ReportFailures();
        }

        private void Build()
        {
            _font = HairlineStyle.Font(null);
            _writing = true;
            try
            {
                BuildPlace();
                Pass();
            }
            finally
            {
                _writing = false;
            }

            if (_placement != null)
                _bend = new VisorMenuBend(_root, _canvas, _panel);
            // The first place, with the panel's width, at the bind: the menu lays out its columns for that width right after it.
            Place();
            // uGUI's registry subscribes its PerformUpdate to willRenderCanvases when its singleton is first made and never leaves; made
            // here first, it runs before this tick in every canvas update (handlers run in subscription order), so the tick follows the
            // frame's layout and graphic rebuild.
            _ = CanvasUpdateRegistry.instance;
            Canvas.willRenderCanvases += _tick;
            _ticking = true;
            _bend?.Begin();
            ReportFailures();
        }

        private void Pass()
        {
            _palette = ReadPalette();
            _styled.RemoveAll(IsDead);
            _owners.RemoveAll(IsGone);
            for (int i = 0; i < _styled.Count; i++)
                _styled[i].Ledger.ReapplyAll();
            Walk();
            for (int i = 0; i < _owners.Count; i++)
            {
                _owners[i].Members.RemoveAll(IsDead);
                ReadOwner(_owners[i]);
            }

            for (int i = 0; i < _styled.Count; i++)
                Restyle(_styled[i]);
            FitTexts();
        }

        // ---------------------------------------------------------------- the walk

        private void Walk()
        {
            _walked.Clear();
            VisitChildren(_root, null, default);
            Dictionary<int, Node> known = _known;
            _known = _walked;
            _walked = known;
        }

        private void VisitChildren(Transform parent, string parentName, Node parentNode)
        {
            int count = parent.childCount;
            for (int i = 0; i < count; i++)
            {
                Transform child = parent.GetChild(i);
                int id = child.GetInstanceID();
                string name = null;
                if (!_known.TryGetValue(id, out Node node))
                {
                    // Names are read for new objects only: Unity allocates a string per read.
                    if (parentName == null)
                        parentName = parent.name;
                    name = child.name;
                    node = StyleNode(child, name, parentName, parentNode);
                }

                _walked[id] = node;
                if ((node.Flags & NodeFlags.Pruned) == 0)
                    VisitChildren(child, name, node);
            }
        }

        private Node StyleNode(Transform node, string name, string parentName, Node parentNode)
        {
            var pruned = new Node { Flags = NodeFlags.Pruned, Owner = parentNode.Owner };
            if (name.StartsWith(VisorPlayerMenuLook.ChromePrefix, StringComparison.Ordinal))
                return pruned;

            PlayerMenuPart part = (parentNode.Flags & NodeFlags.SectionPanel) != 0
                ? PlayerMenuParts.ClassifySectionChild(name, parentName)
                : VisorPlayerMenuLook.Classify(name, parentName);
            if (part == PlayerMenuPart.Skip)
                return pruned;
            // A performance row and everything under it.
            NodeFlags flags = (parentNode.Flags & NodeFlags.RecordRow) != 0
                || name.StartsWith(VisorPlayerMenuLook.RecordRowPrefix, StringComparison.Ordinal)
                ? NodeFlags.RecordRow
                : NodeFlags.None;
            try
            {
                if (part == PlayerMenuPart.CloneArt)
                {
                    if (IsCloneArt(node))
                    {
                        HideSubtree(node.gameObject, name, parentName);
                        return pruned;
                    }

                    part = VisorPlayerMenuLook.Classify(name, parentName);
                }

                Owner owner = OwnerOf(node, name, parentName, part) ?? parentNode.Owner;
                StyleObject(node, name, parentName, part, owner, (flags & NodeFlags.RecordRow) != 0);
                return new Node
                {
                    Flags = flags | (PlayerMenuParts.IsSectionPanel(name, parentName) ? NodeFlags.SectionPanel : NodeFlags.None),
                    Owner = owner,
                };
            }
            catch (Exception ex)
            {
                Report(name, ex);
                return new Node { Flags = flags, Owner = parentNode.Owner };
            }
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

        private void HideSubtree(GameObject go, string name, string parentName)
        {
            var record = new Styled(go, name, parentName, null);
            _styled.Add(record);
            VisorMenuStockMark mark = record.StockMark;
            record.Ledger.Apply(go, ActiveKey,
                () => mark.ReadActive(go),
                value => go.SetActive(value),
                stock => mark.MirrorActive(stock, false),
                () => go != null);
        }

        private void StyleObject(Transform node, string name, string parentName, PlayerMenuPart part, Owner owner, bool recordRow)
        {
            Graphic graphic = node.GetComponent<Graphic>();
            var text = graphic as TMP_Text;
            if (text != null)
                graphic = null;

            var record = new Styled(node.gameObject, name, parentName, owner)
            {
                OwnerRoot = owner != null && owner.Root == node,
                Part = part,
                Graphic = graphic,
                RecordRow = recordRow,
            };
            // An icon stand-in is an icon, never themed, except a performance row's marker.
            if (text != null && (!PlayerMenuParts.IsIconText(name) || (recordRow && VisorPlayerMenuLook.IsRecordIcon(name, parentName))))
            {
                record.Text = text;
                record.Role = VisorPlayerMenuLook.TextRole(name, parentName);
            }

            VisorMenuPartLook look = VisorPlayerMenuLook.Of(name, parentName, StateOf(record));
            record.HasPart = (graphic != null && Inks(look.Image))
                || Strokes(look.Outline) || Strokes(look.Rule) || Strokes(look.Bracket) || Strokes(look.Bar);
            if (!record.HasPart && record.Text == null)
                return;

            _styled.Add(record);
            owner?.Members.Add(record);
            if (record.Text != null)
            {
                PrepareText(record);
                LiftNameLine(record);
                PairNameGuards(record);
            }
            Restyle(record);
        }

        private void Report(string name, Exception ex)
        {
            if (_errorReported)
                return;
            _errorReported = true;
            UiPlugin.Log?.LogWarning($"[Y4NGZUI] Immersive player menu could not style '{name}': {ex.Message}");
        }

        // ---------------------------------------------------------------- owners and state

        // A new owner when the object is one, with its cues found once (the menu builds them with the object).
        private Owner OwnerOf(Transform node, string name, string parentName, PlayerMenuPart part)
        {
            Owner owner;
            PlayerMenuCard card = PlayerMenuParts.CardOf(name);
            if (VisorPlayerMenuLook.IsTreeNode(name))
            {
                owner = new Owner(node, OwnerKind.TreeNode, PlayerMenuCard.None)
                {
                    Check = Child(node, NodeCheck),
                    Lock = Child(node, NodeLock),
                    Link = Child(node, NodeLink),
                    Badge = Child(node, NodeBadge),
                    Chip = Find<TMP_Text>(node, NodeChip),
                    Animator = node.GetComponent<Animator>(),
                };
                if (owner.Badge != null)
                {
                    owner.BadgeCheck = Child(owner.Badge.transform, BadgeCheck);
                    owner.BadgeLock = Child(owner.Badge.transform, BadgeLock);
                    owner.BadgePrice = Find<TMP_Text>(owner.Badge.transform, BadgePrice);
                }

                owner.Hover = Adopt<VisorMenuHover>(node.gameObject);
                Owner hovered = owner;
                owner.Hover.Changed = () => OwnerChanged(hovered);
            }
            else if (part == PlayerMenuPart.Tab)
            {
                owner = new Owner(node, OwnerKind.Rail, card) { Label = Find<TMP_Text>(node, TabLabelPath) };
            }
            else if (name == VisorPlayerMenuLook.HomeCell)
            {
                owner = new Owner(node, OwnerKind.HomeCell, card) { Label = Find<TMP_Text>(node, HomeCellTitle) };
            }
            else if (VisorPlayerMenuLook.IsTileFill(name))
            {
                owner = new Owner(node, OwnerKind.Segment, card) { Shown = Child(node, SegmentUnderline) };
            }
            else if (card != PlayerMenuCard.None)
            {
                owner = new Owner(node, OwnerKind.Card, card);
                switch (card)
                {
                    case PlayerMenuCard.Cosmetic:
                        owner.Tint = Find<Graphic>(node, PlayerMenuParts.BorderFrame);
                        owner.Label = Find<TMP_Text>(node, CardStatus);
                        break;
                    case PlayerMenuCard.UpgradeRow:
                    case PlayerMenuCard.Ownable:
                        owner.Shown = Child(node, PlayerMenuParts.RowSelectedRail);
                        owner.ShownToo = Child(node, PlayerMenuParts.OwnableSelectedRail);
                        owner.Label = Find<TMP_Text>(node, RowPrice);
                        break;
                    case PlayerMenuCard.ThemeRow:
                        owner.Shown = Child(node, PlayerMenuParts.ThemeCurrent);
                        break;
                }
            }
            else if (VisorPlayerMenuLook.IsRowPlate(name))
            {
                owner = new Owner(node, OwnerKind.RowPlate, card) { Shown = Child(node, VisorPlayerMenuLook.LockedGroup) };
            }
            else if (VisorPlayerMenuLook.IsAction(name))
            {
                owner = new Owner(node, OwnerKind.Action, card)
                {
                    Gate = node.GetComponent<Selectable>(),
                    Label = Find<TMP_Text>(node, PlayerMenuParts.Label),
                };
            }
            else if (VisorPlayerMenuLook.IsPopupCard(name, parentName))
            {
                owner = new Owner(node, OwnerKind.PopupCard, card) { Tint = Find<Graphic>(node, PlayerMenuParts.BorderFrame) };
            }
            else
            {
                return null;
            }

            ReadOwner(owner);
            _owners.Add(owner);
            return owner;
        }

        // The owner's state from its cues; a cue the menu does not have reads as not shown.
        private void ReadOwner(Owner o)
        {
            var s = new VisorMenuState();
            switch (o.Kind)
            {
                case OwnerKind.Rail:
                case OwnerKind.HomeCell:
                    s.Selected = o.Label != null && PlayerMenuParts.IsTabSelected(ToneOf(o.Label.color));
                    break;
                case OwnerKind.Segment:
                    s.Selected = Shown(o.Shown);
                    break;
                case OwnerKind.Card:
                    switch (o.Card)
                    {
                        case PlayerMenuCard.Cosmetic:
                            s.Selected = o.Tint != null
                                && PlayerMenuParts.IsCardSelected(o.Card, o.Tint.gameObject.activeSelf, ToneOf(o.Tint.color));
                            s.Complete = Shown(o.Label) && string.Equals(o.Label.text, Equipped, StringComparison.Ordinal);
                            s.CannotAfford = InDanger(o.Label);
                            break;
                        case PlayerMenuCard.UpgradeRow:
                        case PlayerMenuCard.Ownable:
                            s.Selected = Shown(o.Shown) || Shown(o.ShownToo);
                            s.Complete = Shown(o.Label) && ToneOf(o.Label.color) == PlayerMenuTone.Highlight;
                            s.CannotAfford = InDanger(o.Label);
                            break;
                        case PlayerMenuCard.ThemeRow:
                            s.Selected = Shown(o.Shown);
                            break;
                    }

                    break;
                case OwnerKind.TreeNode:
                    o.Focus = FocusOf(o);
                    s.PerkNode = true;
                    s.Hovered = o.Hover != null && o.Hover.Hovered;
                    s.Focused = o.Focus;
                    bool badge = Shown(o.Badge);
                    s.Complete = Shown(o.Check) || (badge && Shown(o.BadgeCheck));
                    s.Locked = Shown(o.Lock) || Shown(o.Link) || (badge && Shown(o.BadgeLock));
                    s.CannotAfford = InDanger(o.Chip) || (badge && InDanger(o.BadgePrice));
                    break;
                case OwnerKind.RowPlate:
                    s.Locked = Shown(o.Shown);
                    break;
                case OwnerKind.Action:
                    s.Disabled = o.Gate != null && !o.Gate.interactable;
                    s.CannotAfford = o.Label != null && ToneOf(o.Label.color) == PlayerMenuTone.Danger;
                    break;
                case OwnerKind.PopupCard:
                    s.Danger = o.Tint != null && ToneOf(o.Tint.color) == PlayerMenuTone.Danger;
                    break;
            }

            o.State = s;
        }

        // A perk node's pointer hover or focus moved: its members restyled when its state did.
        private void OwnerChanged(Owner o)
        {
            if (IsDisposed || _writing || o.Root == null)
                return;

            VisorMenuState before = o.State;
            ReadOwner(o);
            if (Same(before, o.State))
                return;

            _writing = true;
            try
            {
                for (int i = 0; i < o.Members.Count; i++)
                    Restyle(o.Members[i]);
            }
            finally
            {
                _writing = false;
            }
        }

        // A perk node's focus ring faded: a restyle only when the Animator's Focus flag itself changed.
        private void FocusChanged(Owner o)
        {
            if (IsDisposed || o.Root == null || FocusOf(o) == o.Focus)
                return;
            OwnerChanged(o);
        }

        private static bool FocusOf(Owner o)
        {
            Animator animator = o.Animator;
            return animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null
                && animator.GetBool(FocusHash);
        }

        // The object's state: its owner's, with its own colour's Danger and Dim (the owner's Danger for the owner itself).
        private VisorMenuState StateOf(Styled record)
        {
            VisorMenuState s = record.Owner != null ? record.Owner.State : default;
            Graphic own = record.Text != null ? record.Text : record.Graphic;
            PlayerMenuTone tone = own != null ? ToneOf(own.color) : PlayerMenuTone.Body;
            s.Danger = (record.OwnerRoot && s.Danger) || tone == PlayerMenuTone.Danger;
            s.Dim = tone == PlayerMenuTone.Dim;
            s.RecordRow = record.RecordRow;
            return s;
        }

        private static bool Same(in VisorMenuState a, in VisorMenuState b) =>
            a.Selected == b.Selected && a.Hovered == b.Hovered && a.Focused == b.Focused && a.Complete == b.Complete
            && a.Locked == b.Locked && a.CannotAfford == b.CannotAfford && a.Disabled == b.Disabled && a.Danger == b.Danger
            && a.Dim == b.Dim && a.PerkNode == b.PerkNode;

        private static bool Shown(GameObject go) => go != null && go.activeSelf;

        private static bool Shown(TMP_Text text) => text != null && text.gameObject.activeSelf;

        private bool InDanger(TMP_Text text) => Shown(text) && ToneOf(text.color) == PlayerMenuTone.Danger;

        private static GameObject Child(Transform node, string name)
        {
            Transform child = node.Find(name);
            return child != null ? child.gameObject : null;
        }

        private static T Find<T>(Transform node, string path) where T : Component
        {
            Transform child = node.Find(path);
            return child != null ? child.GetComponent<T>() : null;
        }

        // The component the attachment adds to a menu object: a clone's live copy of a styled template's is reused; one a detach left
        // to its deferred destroy is off and never is.
        private static T Adopt<T>(GameObject go) where T : Behaviour
        {
            T existing = go.GetComponent<T>();
            return existing != null && existing.enabled ? existing : go.AddComponent<T>();
        }

        // ---------------------------------------------------------------- parts

        // The object's look at its current state, applied when that state or a line the menu cleared away changed.
        private void Restyle(Styled record)
        {
            if (record.Go == null)
                return;

            try
            {
                VisorMenuState s = StateOf(record);
                if (record.HasApplied && Same(s, record.Applied) && !LineLost(record))
                    return;

                record.Applied = s;
                record.HasApplied = true;
                if (record.HasPart)
                    ApplyPart(record, VisorPlayerMenuLook.Of(record.Name, record.Parent, s));
                record.TextInk?.Set(VisorPlayerMenuLook.Text(record.Role, record.Name, record.Parent, s), s);
            }
            catch (Exception ex)
            {
                Report(record.Name, ex);
            }
        }

        private void ApplyPart(Styled record, in VisorMenuPartLook look)
        {
            if (record.Graphic != null)
                ApplyImage(record, look);

            Transform host = record.Go.transform;
            record.Outline = Line(record.Outline, host, OutlineName, look.Outline, VisorMenuLineMode.Outline, VisorMenuRuleEdge.None, 0f,
                look.OutlineOutside ? VisorPlayerMenuLook.OutlineOutset(VisorMenuLineGraphic.UnitsPerPx) : 0f, out _);
            record.Rule = Line(record.Rule, host, RuleName, look.Rule, VisorMenuLineMode.Rule, look.RuleEdge, 0f, 0f, out _);
            record.Bar = Line(record.Bar, host, BarName, look.Bar, VisorMenuLineMode.Bar, VisorMenuRuleEdge.None, 0f, 0f, out _);
            if (record.Part != PlayerMenuPart.FocusRing || host.parent == null)
            {
                record.Brackets = Line(record.Brackets, host, BracketsName, look.Bracket, VisorMenuLineMode.Brackets, VisorMenuRuleEdge.None,
                    look.BracketArm, 0f, out _);
                return;
            }

            // The focus brackets sit on the item's own rect inside the ring the menu draws outset around it, and fade with the ring.
            Transform ring = host.parent;
            record.Brackets = Line(record.Brackets, ring, FocusName, look.Bracket, VisorMenuLineMode.Focus, VisorMenuRuleEdge.None,
                look.BracketArm * VisorMenuLineGraphic.UnitsPerPx, VisorPlayerMenuLook.FocusOutsetPx * VisorMenuLineGraphic.UnitsPerPx,
                out bool fresh);
            if (!fresh)
                return;
            if (ring is RectTransform ringRect && ringRect.anchorMin == Vector2.zero && ringRect.anchorMax == Vector2.one)
            {
                record.Brackets.rectTransform.offsetMin = -ringRect.offsetMin;
                record.Brackets.rectTransform.offsetMax = -ringRect.offsetMax;
            }

            Owner owner = record.Owner;
            if (owner != null && owner.Kind == OwnerKind.TreeNode)
                record.Brackets.CanvasGroupChanged = () => FocusChanged(owner);
        }

        // The part's own graphic: no ink (stock), off through the ledger (hidden, no raycast), or a vertex ink (a colour, a plate, or
        // alpha 0 for a hidden or clear part that takes raycasts or masks its children). A plate, and a tile whose outline stands in
        // for its sprite, draws flat with its sprite cleared.
        private void ApplyImage(Styled record, in VisorMenuPartLook look)
        {
            Graphic graphic = record.Graphic;
            VisorMenuInk ink = look.Image;
            if (!Inks(ink))
            {
                SetOff(record, false);
                if (record.Ink != null)
                    record.Ink.enabled = false;
                return;
            }

            if (!record.SpriteCleared && graphic is Image image && (VisorPlayerMenuLook.IsPlate(ink.Kind) || Strokes(look.Outline)))
            {
                record.SpriteCleared = true;
                VisorMenuStockMark mark = record.StockMark;
                record.Ledger.Apply(image, SpriteKey,
                    () => mark.ReadSprite(image),
                    value => image.sprite = value,
                    stock => mark.MirrorSprite(stock, null),
                    () => image != null);
            }

            bool off = ink.Kind == VisorMenuInkKind.Hidden && !graphic.raycastTarget && graphic.GetComponent<Mask>() == null;
            SetOff(record, off);
            if (off)
            {
                if (record.Ink != null)
                    record.Ink.enabled = false;
                return;
            }

            if (record.Ink == null)
                record.Ink = AddInk(graphic.gameObject, out record.InkMark);
            Color colour = Colour(ink, out bool replacesAlpha);
            record.InkMark.Set(record.Ink, colour, replacesAlpha);
            record.Ink.enabled = true;
            if (VisorPlayerMenuLook.IsPlate(ink.Kind))
                NeutraliseNodeTint(record);
        }

        // The graphic's enabled through the ledger: off while the look hides it, the consumer's own value otherwise.
        private static void SetOff(Styled record, bool off)
        {
            if (record.OffTracked ? record.Off == off : !off)
                return;

            record.Off = off;
            record.OffTracked = true;
            Graphic graphic = record.Graphic;
            VisorMenuStockMark mark = record.StockMark;
            record.Ledger.Apply(graphic, EnabledKey,
                () => mark.ReadEnabled(graphic),
                value => graphic.enabled = value,
                stock => mark.MirrorEnabled(stock, !record.Off && stock),
                () => graphic != null);
        }

        // The graphic's vertex ink and its mark: a clone's copy of a styled template's ink keeps its mark's copy, or gets a mark.
        private static HairlineVertexInk AddInk(GameObject go, out VisorMenuInkMark mark)
        {
            HairlineVertexInk ink = go.GetComponent<HairlineVertexInk>();
            if (ink != null && ink.enabled)
            {
                mark = go.GetComponent<VisorMenuInkMark>();
                if (mark == null)
                    mark = go.AddComponent<VisorMenuInkMark>();
                return ink;
            }

            ink = go.AddComponent<HairlineVertexInk>();
            mark = go.AddComponent<VisorMenuInkMark>();
            return ink;
        }

        // One line on its own Immersive object under host, made when the look first strokes it and switched off while it does not.
        private static VisorMenuLineGraphic Line(VisorMenuLineGraphic line, Transform host, string name, VisorMenuInk ink,
            VisorMenuLineMode mode, VisorMenuRuleEdge edge, float arm, float outset, out bool fresh)
        {
            fresh = false;
            if (!Strokes(ink))
            {
                if (line != null)
                    line.enabled = false;
                return line;
            }

            if (line == null)
            {
                fresh = true;
                Transform existing = host.Find(name);
                line = existing != null ? existing.GetComponent<VisorMenuLineGraphic>() : null;
                if (line == null)
                {
                    RectTransform rect = HairlineChrome.CreateRect(host, name);
                    rect.SetAsFirstSibling();
                    line = rect.gameObject.AddComponent<VisorMenuLineGraphic>();
                    line.raycastTarget = false;
                }
            }

            line.SetShape(mode, edge, arm, outset);
            line.SetInk(Rgb(ink.Kind), ink.Level);
            line.enabled = true;
            return line;
        }

        // True when a line the record drew was destroyed with its host's children.
        private static bool LineLost(Styled record) =>
            Lost(record.Outline) || Lost(record.Rule) || Lost(record.Brackets) || Lost(record.Bar);

        private static bool Lost(VisorMenuLineGraphic line) => (object)line != null && line == null;

        private static bool Inks(VisorMenuInk ink) => ink.Kind != VisorMenuInkKind.None && ink.Kind != VisorMenuInkKind.Stock;

        private static bool Strokes(VisorMenuInk ink) =>
            (ink.Kind == VisorMenuInkKind.Frame || ink.Kind == VisorMenuInkKind.Accent || ink.Kind == VisorMenuInkKind.Warning)
            && ink.Level > 0f;

        private static Color32 Rgb(VisorMenuInkKind kind)
        {
            switch (kind)
            {
                case VisorMenuInkKind.Accent:
                    return ImmersiveStyle.Accent;
                case VisorMenuInkKind.Warning:
                    return ImmersiveStyle.Warning;
                case VisorMenuInkKind.PlateWash:
                    return VisorPlayerMenuLook.WashedPlate;
                case VisorMenuInkKind.Plate:
                    return ImmersiveStyle.Plate;
                default:
                    return ImmersiveStyle.Frame;
            }
        }

        // An ink's colour: its rgb at the alpha VisorPlayerMenuLook.InkAlpha writes, and whether that alpha replaces the vertex's own.
        private static Color Colour(VisorMenuInk ink, out bool replacesAlpha)
        {
            Color32 rgb = Rgb(ink.Kind);
            return new Color(rgb.r / 255f, rgb.g / 255f, rgb.b / 255f, VisorPlayerMenuLook.InkAlpha(ink, out replacesAlpha));
        }

        private static Color Colour(VisorMenuInk ink) => Colour(ink, out _);

        // ---------------------------------------------------------------- palette

        private static PlayerMenuPalette ReadPalette()
        {
            UiPalette palette = UiTheme.Palette;
            return new PlayerMenuPalette(Rgb(palette.Accent), Rgb(palette.Dim), Rgb(palette.Muted),
                Rgb(palette.Warning), Rgb(palette.Danger));
        }

        private static PlayerMenuRgb Rgb(Color color) => new PlayerMenuRgb(color.r, color.g, color.b);

        private PlayerMenuTone ToneOf(Color color) => _palette.Tone(Rgb(color));

        // ---------------------------------------------------------------- restore

        private void RestoreAll()
        {
            _bend?.Detach();
            if (_ticking)
            {
                Canvas.willRenderCanvases -= _tick;
                _ticking = false;
            }

            for (int i = _styled.Count - 1; i >= 0; i--)
            {
                Styled record = _styled[i];
                record.TextInk?.Unhook();
                ReleaseGuard(record);
                record.Ledger.RestoreAll();
            }

            _placeLedger.RestoreAll();
            ReportFailures();
            Sweep();
            _styled.Clear();
            _owners.Clear();
            _known.Clear();
            _walked.Clear();
            _bend = null;
        }

        // Every component the attachment added under the live root, clones of styled templates included.
        private void Sweep()
        {
            if (_root == null)
                return;

            _root.GetComponentsInChildren(true, Chrome);
            for (int i = 0; i < Chrome.Count; i++)
            {
                try
                {
                    Chrome[i].Remove();
                }
                catch (Exception ex)
                {
                    Report("chrome", ex);
                }
            }

            Chrome.Clear();
        }

        protected override void OnDisposed() => UpgradesThemeCoverage.Unregister(_root);

        private void ReportFailures()
        {
            if (_failureReported)
                return;
            bool failed = _placeLedger.Failures > 0;
            for (int i = 0; i < _styled.Count && !failed; i++)
                failed = _styled[i].Ledger.Failures > 0;
            if (!failed)
                return;

            _failureReported = true;
            UiPlugin.Log?.LogWarning(
                "[Y4NGZUI] Immersive player menu could not apply or restore a stock property; further failures are not logged.");
        }
    }
}
