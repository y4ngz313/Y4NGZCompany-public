using System;
using UnityEngine;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// The Vitals prefab's setters, reached as <c>slot.Attachment as IHudVitalsView</c> (#1523). Each setter
    /// writes only when its value changed (an alpha: when the live alpha differs and nothing suppresses the
    /// group, so a replay repairs a stale restore) and does nothing once the prefab instance is gone.
    /// </summary>
    public interface IHudVitalsView
    {
        /// <summary>Health: <c>HpText</c> reads "<paramref name="hp"/> HP" and <c>HpTick</c> shows below 100 (any injury).</summary>
        void SetHealth(int hp);

        /// <summary>Sprint meter 0..1 on <c>Ring</c>'s fill.</summary>
        void SetSprint(float fill);

        /// <summary>
        /// Missing health 0..1 on <c>SilhouetteFill</c>'s vertical fill (0 at full health, 1 at none), so the
        /// red fill rises inside the outline as the player is hurt (#1523 wave 1, V1).
        /// </summary>
        void SetDamage(float missing);

        /// <summary>Carried weight text (vanilla <c>weightCounter</c>).</summary>
        void SetWeight(string text);

        /// <summary>The battery row: shown while a battery item is held, charge 0..1 and its percent text.</summary>
        void SetBattery(bool shown, float fill, string pct);

        /// <summary>The utility box: shown with vanilla's frame, with its item icon only (hidden when null).</summary>
        void SetUtility(bool shown, Sprite icon);

        /// <summary>
        /// The push-to-talk mark: <c>Mic</c> enabled while <paramref name="on"/> (the consumer mirrors vanilla's
        /// <c>PTTIcon.enabled</c>). A prefab without the optional <c>Mic</c> ignores it and keeps vanilla's icon
        /// (#1523 wave 1, V1).
        /// </summary>
        void SetMic(bool on);

        /// <summary>Forwards a vanilla vitals trigger to the prefab Animator; always 0 seconds.</summary>
        float Play(HudMotionCue cue);
    }

    /// <summary>
    /// The Hotbar prefab's setters, reached as <c>slot.Attachment as IHudHotbarView</c> (#1523). Each setter
    /// writes only when its value changed (an alpha: when the live alpha differs and nothing suppresses the
    /// group, so a replay repairs a stale restore) and does nothing once the prefab instance is gone.
    /// </summary>
    public interface IHudHotbarView
    {
        /// <summary>
        /// Activates <c>Slot0</c> up to <paramref name="unlocked"/> (clamped to 0..8) so the layout group centres
        /// them, and deactivates the rest: only unlocked slots show, never a placeholder. A slot that goes
        /// inactive forgets its selection, so its next <see cref="SetSlot"/> snaps as after attach.
        /// </summary>
        void SetSlotCount(int unlocked);

        /// <summary>
        /// One slot's item icon (hidden when null) and selection: <c>Selected</c> alpha goes to 1 or 0 while the
        /// slot's <c>Frame</c> and <c>Index</c> alpha follow at 1 minus it. The selection crossfades over 0.1 s,
        /// except the slot's first call after attach, which snaps; an index outside 0..7 is ignored.
        /// </summary>
        void SetSlot(int index, Sprite icon, bool selected);

        /// <summary>Shows HANDS FULL (vanilla <c>holdingTwoHandedItem</c>).</summary>
        void SetHandsFull(bool full);

        /// <summary>Select plays the prefab's optional Select trigger; always 0 seconds.</summary>
        float Play(HudMotionCue cue);
    }

    /// <summary>
    /// The Clock prefab's setters, reached as <c>slot.Attachment as IHudClockView</c> (#1523). Each setter
    /// writes only when its value changed (an alpha: when the live alpha differs and nothing suppresses the
    /// group, so a replay repairs a stale restore) and does nothing once the prefab instance is gone.
    /// </summary>
    public interface IHudClockView
    {
        /// <summary>The Animator's <c>visible</c> bool (vanilla <c>quotaAnimator</c>); the first call after attach is never skipped as unchanged.</summary>
        void SetVisible(bool animatorVisible);

        /// <summary>
        /// The clock's alpha 0..1 (vanilla <c>HUDManager.Clock.targetAlpha</c>): its time, rule and ship-leaving icon. The
        /// compass it carries draws at <see cref="SetCompassAlpha"/> instead.
        /// </summary>
        void SetAlpha(float alpha);

        /// <summary>The alpha 0..1 of the compass the clock carries (its tape and caret), whatever the clock's alpha is.</summary>
        void SetCompassAlpha(float alpha);

        /// <summary>The time text (vanilla <c>clockNumber</c>).</summary>
        void SetTime(string text);

        /// <summary>Shows the ship-leaving-early icon (vanilla <c>shipLeavingEarlyIcon</c>).</summary>
        void SetShipLeaving(bool shown);

        /// <summary>
        /// Heading <paramref name="uv"/> = yaw / 360 (vanilla <c>compassImage</c> offset): the 360-degree tape's
        /// <c>uvRect</c> becomes (<paramref name="uv"/>, 0, 1, 1).
        /// </summary>
        void SetHeading(float uv);

        /// <summary>Show and Intro set <c>visible</c>, Hide clears it; always 0 seconds.</summary>
        float Play(HudMotionCue cue);
    }

    /// <summary>
    /// One scan node as the Scan prefab draws it: a thin box around the object with a tag of two lines above
    /// it. Every position and size is in Scan-root units from the root's centre (the crosshair), so the caller
    /// projects and Core never does.
    /// </summary>
    public readonly struct HudScanNode
    {
        /// <summary>A node with its box, its tag's two lines and their runs, its barcode pattern and its state.</summary>
        public HudScanNode(Vector2 centre, Vector2 size, string header, int headerTail, string sub, int accentStart,
            int accentEnd, int barcode, bool visible, bool merged, float distance)
        {
            Centre = centre;
            Size = size;
            Header = header;
            HeaderTail = headerTail;
            Sub = sub;
            AccentStart = accentStart;
            AccentEnd = accentEnd;
            Barcode = barcode;
            Visible = visible;
            Merged = merged;
            Distance = distance;
        }

        /// <summary>The settled box's centre, where <c>Node{i}</c> sits; the box grows from here.</summary>
        public Vector2 Centre { get; }

        /// <summary>The settled box's size, already clamped by the caller; <c>Box</c> grows to it.</summary>
        public Vector2 Size { get; }

        /// <summary>The first line on <c>Tag/Name</c>, in Ink: the bracketed name with its count tail.</summary>
        public string Header { get; }

        /// <summary>
        /// The first character of <see cref="Header"/>'s tail (<c> ×10</c>), drawn at alpha 0.85; at or past the
        /// header's length there is none.
        /// </summary>
        public int HeaderTail { get; }

        /// <summary>
        /// The second line on <c>Tag/Sub</c>, in Ink at alpha 0.85 outside the accent run; it may hold <c>\n</c>
        /// for a stack's further value lines. Null or empty draws none, and the tick then sits by the name.
        /// </summary>
        public string Sub { get; }

        /// <summary>
        /// The accent run <c>[AccentStart, AccentEnd)</c> of <see cref="Sub"/> (the values), drawn in the node's
        /// class colour at full alpha; an empty range has none.
        /// </summary>
        public int AccentStart { get; }

        /// <summary>The end (exclusive) of <see cref="Sub"/>'s accent run.</summary>
        public int AccentEnd { get; }

        /// <summary>
        /// The barcode pattern (0..7, <c>Sprites/Barcode{n}</c>) drawn 5 px under the box's bottom-left corner;
        /// below 0 draws none.
        /// </summary>
        public int Barcode { get; }

        /// <summary>Assigned and shown: the node draws while its clock runs.</summary>
        public bool Visible { get; }

        /// <summary>Absorbed into another slot's box: its clock runs, nothing of it draws.</summary>
        public bool Merged { get; }

        /// <summary>
        /// Metres from the local player's eye to the node, -1 for none. It orders the tag layout, nearest first;
        /// the formatted metres arrive in <see cref="Sub"/>.
        /// </summary>
        public float Distance { get; }
    }

    /// <summary>One pinned-node marker on the Scan prefab, in the same Scan-root units as <see cref="HudScanNode"/>.</summary>
    public readonly struct HudScanPin
    {
        /// <summary>The most markers the prefab holds; the same as <c>PinnedScanNodes.Capacity</c> (a literal: this file is linked where the Scan folder is not).</summary>
        public const int MaxCount = 4;

        /// <summary>
        /// A marker at <paramref name="point"/> with its tag's two lines and accent run, its barcode pattern, faded
        /// to <paramref name="alpha"/>; with <paramref name="edge"/> a chevron pointing <paramref name="angle"/>
        /// degrees replaces the bracket.
        /// </summary>
        public HudScanPin(Vector2 point, string name, string sub, int accentStart, int accentEnd, int barcode,
            float alpha, bool edge, float angle)
        {
            Point = point;
            Name = name;
            Sub = sub;
            AccentStart = accentStart;
            AccentEnd = accentEnd;
            Barcode = barcode;
            Alpha = alpha;
            Edge = edge;
            Angle = angle;
        }

        /// <summary>The bracket's centre, or with <see cref="Edge"/> the chevron's tip.</summary>
        public Vector2 Point { get; }

        /// <summary>The first line on <c>Tag/Name</c>, in Ink: the bracketed name.</summary>
        public string Name { get; }

        /// <summary>The second line on <c>Tag/Sub</c>, in Ink at alpha 0.85 outside the accent run.</summary>
        public string Sub { get; }

        /// <summary>The accent run <c>[AccentStart, AccentEnd)</c> of <see cref="Sub"/>, in the scrap class colour.</summary>
        public int AccentStart { get; }

        /// <summary>The end (exclusive) of <see cref="Sub"/>'s accent run.</summary>
        public int AccentEnd { get; }

        /// <summary>The barcode pattern under the bracket (0..7), below 0 none; an edge marker draws none.</summary>
        public int Barcode { get; }

        /// <summary>0..1; at or below 0 the marker is hidden, so <c>default(HudScanPin)</c> hides.</summary>
        public float Alpha { get; }

        /// <summary>True: a chevron pointing <see cref="Angle"/> replaces the bracket and the tag sits inward of it.</summary>
        public bool Edge { get; }

        /// <summary>Degrees counter-clockwise from screen right (+x): the direction toward the node; used with <see cref="Edge"/>.</summary>
        public float Angle { get; }
    }

    /// <summary>
    /// The Scan prefab's setters, reached as <c>slot.Attachment as IHudScanView</c>. The node, pin and total
    /// setters store; <see cref="Advance"/> is the only member that draws them, and a cue given before it starts
    /// at that call's time. <see cref="SetSweep"/> and <see cref="SetTotalBar"/> have no clock and draw at once.
    /// Every write happens only when its value changed (an alpha: when the live alpha differs and nothing
    /// suppresses the group), and nothing happens once the prefab instance is gone. An index outside 0..15 is
    /// ignored.
    /// </summary>
    public interface IHudScanView
    {
        /// <summary>
        /// The player-screen rect in Scan-root units from the root's centre; tags stay 4 px inside it. Until the
        /// first call it is the root's own rect.
        /// </summary>
        void SetScreen(Vector2 min, Vector2 max);

        /// <summary>Nodes <c>Node0</c> up to <paramref name="active"/> (clamped to 0..16) may draw; the rest are inactive.</summary>
        void SetNodeCount(int active);

        /// <summary>Stores node <paramref name="index"/>'s box, tag texts, barcode and state for the next <see cref="Advance"/>.</summary>
        void SetNode(int index, in HudScanNode node);

        /// <summary>
        /// Tints node <paramref name="index"/>'s <c>Tag/Tick</c> and its second line's accent run with the theme's
        /// colour for <paramref name="nodeClass"/>: the contract's class, not vanilla's nodeType (0 scrap,
        /// 1 utility/other, 2 enemy). A class the theme has no colour for is ignored.
        /// </summary>
        void SetNodeClass(int index, int nodeClass);

        /// <summary>
        /// Starts node <paramref name="index"/>'s appear: the box grows from its centre over 150 ms (OutCubic) and
        /// fades in over the first 50 ms; from +50 ms the tag decodes and the barcode swaps patterns, settling by
        /// +250 ms. On a node already showing it shrinks first, then grows again.
        /// </summary>
        void PlayNodeAppear(int index);

        /// <summary>
        /// Starts node <paramref name="index"/>'s hide: the box shrinks to its centre and the tag scrambles and
        /// fades over 100 ms; the node is inactive at its end.
        /// </summary>
        void HideNode(int index);

        /// <summary>
        /// Puts node <paramref name="index"/> at rest at the next <see cref="Advance"/>, with no hide: nothing of it
        /// draws, its tag forgets the spot it last took, and the next <see cref="PlayNodeAppear"/> grows it from
        /// nothing instead of replaying. For a node that starts over (a new node, an element vanilla shows again); a
        /// node parked off screen keeps its motion.
        /// </summary>
        void CutNode(int index);

        /// <summary>
        /// The sweep ring, a code-built hairline circle in the theme's ink on the crosshair (the prefab root's
        /// centre), drawn under the nodes and the total. <paramref name="progress"/> 0..1 shows it at
        /// <paramref name="progress"/> times the sweep's end radius (half the root's diagonal times 1.05, past the far
        /// corner), a 1.5 px stroke at the 1080p reference, at alpha 0.6 * (1 - <paramref name="progress"/>) on its own
        /// <c>CanvasGroup</c>; any other value (below 0, above 1, NaN) hides it.
        /// </summary>
        void SetSweep(float progress);

        /// <summary>
        /// Turns node <paramref name="index"/>'s threat corners (<c>Box/Threat</c>, authored 6 px outside the box)
        /// on or off. The caller sets it only for the enemy class.
        /// </summary>
        void SetNodeThreat(int index, bool threat);

        /// <summary>
        /// This frame's pulse alpha (clamped to 0..1) for the <c>Box/Threat</c> group of every node set as a threat;
        /// the box and the tag keep their own alpha.
        /// </summary>
        void SetThreatPulse(float alpha);

        /// <summary>
        /// Stores pinned-node marker <paramref name="index"/> (<c>Pins/Pin{index}</c>, 0..<see cref="HudScanPin.MaxCount"/> - 1):
        /// on screen the 28 px bracket, the dot, the tag and the barcode; with <see cref="HudScanPin.Edge"/> the
        /// chevron at the point, rotated by <see cref="HudScanPin.Angle"/>, with the tag inward and no barcode.
        /// Its grow and decode start when the marker goes from hidden to shown or its name changes. An
        /// <see cref="HudScanPin.Alpha"/> of 0 or less (and <c>default</c>) hides it. An index outside the range is
        /// ignored.
        /// </summary>
        void SetPin(int index, in HudScanPin pin);

        /// <summary>The scan total (vanilla <c>totalValueText</c>) and its visibility; the visibility is written at once.</summary>
        void SetTotal(string text, bool visible);

        /// <summary>
        /// The quota bar, a code-built 1 px (1080p reference) bar across the <c>Total</c>'s width just below its
        /// lowest authored element: a track at the theme's ink at alpha 0.2 and a fill from the left over
        /// <paramref name="fraction"/> of it at full ink (above 1 reads as 1). Below 0 (or NaN) hides both. A child of
        /// <c>Total</c>, so it fades and hides with it; a prefab without a <c>Total</c> ignores it.
        /// </summary>
        void SetTotalBar(float fraction);

        /// <summary>
        /// Starts the total's show: its text decodes over 250 ms and <c>Total/RuleUpper</c>, <c>Total/RuleLower</c>
        /// and the quota bar draw in from their right edge over 150 ms (OutCubic). The <c>Total</c> rect never moves.
        /// </summary>
        void PlayShow();

        /// <summary>Starts the total's hide: its text scrambles while the total fades in place over 100 ms.</summary>
        void PlayHide();

        /// <summary>
        /// Draws every node, pin and the total at <paramref name="now"/> (unscaled seconds): their motion, the
        /// decode steps, the barcodes and the tag layout. It allocates nothing.
        /// </summary>
        void Advance(float now);
    }

    /// <summary>The Notifications prefab's three lanes, each a pool of <c>HudPrefabContract.NotificationPath.CardCount</c> cards (#1523 S8).</summary>
    public enum HudNotificationLane
    {
        /// <summary>Vanilla's tip panel, lower right: header, body and a warning badge.</summary>
        Tip = 0,

        /// <summary>Vanilla's global notification, lower middle: body only.</summary>
        Global = 1,

        /// <summary>Vanilla's status text, upper left: header and body.</summary>
        Status = 2
    }

    /// <summary>
    /// The Notifications prefab's setters, reached as <c>slot.Attachment as IHudNotificationView</c>
    /// (#1523 S8). A lane or index outside the pool is ignored; setters write only on a change and do
    /// nothing once the prefab instance is gone. The Play methods return the lane's clip length (read
    /// from its controller, else the contract's fallback), so the consumer's queue keeps its timing.
    /// </summary>
    public interface IHudNotificationView
    {
        /// <summary>
        /// Writes card <paramref name="index"/> of <paramref name="lane"/> and activates it while
        /// <paramref name="active"/>. Tip draws all three values, Global only the body, Status the header and
        /// body; a value the lane has no node for is ignored.
        /// </summary>
        void SetCard(HudNotificationLane lane, int index, string header, string body, bool warning, bool active);

        /// <summary>Plays the card's <c>Show</c> trigger; returns the lane's Show length in seconds.</summary>
        float PlayShow(HudNotificationLane lane, int index);

        /// <summary>Plays the card's <c>Hide</c> trigger; returns the lane's Hide length in seconds.</summary>
        float PlayHide(HudNotificationLane lane, int index);

        /// <summary>Plays the card's <c>Warning</c> trigger; returns the lane's Warning length in seconds.</summary>
        float PlayWarning(HudNotificationLane lane, int index);

        /// <summary>
        /// The <paramref name="lane"/> parent's alpha (clamped to 0..1; NaN is ignored), which multiplies every
        /// card of that lane (#1523 amendment 28). It mirrors a vanilla HUD element's fade onto a lane: mod-set,
        /// never animated by the prefab.
        /// </summary>
        void SetLaneAlpha(HudNotificationLane lane, float alpha);
    }

    /// <summary>
    /// The ControlTips prefab's setters, reached as <c>slot.Attachment as IHudControlTipsView</c> (#1523 S8).
    /// Setters write only on a change and do nothing once the prefab instance is gone.
    /// </summary>
    public interface IHudControlTipsView
    {
        /// <summary>Line <paramref name="index"/> (0..11, else ignored): composed text, fade alpha, and active while <paramref name="active"/>.</summary>
        void SetLine(int index, string text, float alpha, bool active);

        /// <summary>The cursor: shown while <paramref name="visible"/>, at <paramref name="point"/> (canvas units), hold fill 0..1 and its tip text.</summary>
        void SetCursor(bool visible, Vector2 point, float hold, string text);

        /// <summary>
        /// The rows line <paramref name="index"/>'s text wraps to after its last <see cref="SetLine"/>: 0 for an
        /// inactive line (or an index outside 0..11, or once the instance is gone), at least 1 otherwise. Measured
        /// once per text change and cached, so an unchanged line costs nothing (#1523 wave 1).
        /// </summary>
        int LineRows(int index);
    }

    /// <summary>
    /// The ContractCard prefab's setters, reached as <c>slot.Attachment as IHudContractCardView</c>
    /// (#1523 S8). Setters write only on a change and do nothing once the prefab instance is gone.
    /// </summary>
    public interface IHudContractCardView
    {
        /// <summary>The title text on <c>Header/Title</c> and the contract icon on <c>Header/Icon</c> (hidden when null).</summary>
        void SetTitle(string text, Sprite icon);

        /// <summary>Objective row <paramref name="index"/> (0..3, else ignored): text, check state, and active while <paramref name="active"/>.</summary>
        void SetObjective(int index, string text, HudCheckState state, bool active);

        /// <summary>The side objective row: text, check state, and active while <paramref name="active"/>.</summary>
        void SetSide(string text, HudCheckState state, bool active);

        /// <summary>
        /// The side row text's visible character count (TMP <c>maxVisibleCharacters</c>, #1523 W7-2): a
        /// <paramref name="count"/> of 0 or more shows that many characters, a negative one shows all
        /// (<see cref="int.MaxValue"/>). Writes only on a change, but the first call after attach always writes; does
        /// nothing once the instance is gone. Never marks the layout dirty (no <see cref="PreferredHeight"/> relayout,
        /// no width refit), and a later <see cref="SetSide"/> text write keeps it.
        /// </summary>
        void SetSideVisibleCharacters(int count);

        /// <summary>The power-fault row: text, and active while <paramref name="active"/>.</summary>
        void SetFault(string text, bool active);

        /// <summary>The result row: text, and active while <paramref name="active"/>.</summary>
        void SetResult(string text, bool active);

        /// <summary>
        /// The card height in card units that holds the header and every active row: the laid-out distance from
        /// the card's top edge to the bottom edge of <c>Rows</c>, plus a bottom margin equal to <c>Header</c>'s
        /// authored top inset. Laid out again only after a setter changed text, a sprite, a row's activity or the
        /// belt dock's shown state, and cached otherwise; 0 once the instance is gone (#1523 wave 1). The same pass
        /// fits the plate's width to the widest live line (#1523 P3), <see cref="BeltDock"/> included, before it
        /// returns, so a read can widen the card at an unchanged height: a consumer with something docked there
        /// re-measures it after every read. An inactive instance cannot lay out, so a read while it is inactive
        /// returns the last laid-out height and fits nothing; <see cref="HeightIsProvisional"/> says so (#1523 W8-2).
        /// The consumer sizes its card's height with it; the host's width never moves a wrap.
        /// </summary>
        float PreferredHeight { get; }

        /// <summary>
        /// True while a layout a setter, <see cref="SetBeltShown"/> or a new source dirtied has not been laid out yet:
        /// the value <see cref="PreferredHeight"/> returned is the last laid-out height, not this content's (the read
        /// came while the prefab instance was inactive, or no read has come since the change). False once a read laid
        /// the card out, and false once the instance is gone. Read <see cref="PreferredHeight"/> first, then this
        /// flag; a consumer that sized its card with a provisional height reads again once the instance is active
        /// (#1523 W8-2).
        /// </summary>
        bool HeightIsProvisional { get; }

        /// <summary>
        /// Where the consumer's escalation belt is re-parented; null once the instance is gone. Whatever sits
        /// here goes back under the card root, unharmed, before the instance is destroyed.
        /// </summary>
        RectTransform BeltDock { get; }

        /// <summary>
        /// Shows <c>BeltDock</c> (its group's alpha 1) while the consumer's belt is shown, else hides it (alpha 0, as
        /// authored); no clip touches that group (#1523 wave 1). A change of the shown state marks the layout dirty,
        /// so the next <see cref="PreferredHeight"/> read lays the card out again; a repeated call does not
        /// (#1523 W8-2).
        /// </summary>
        void SetBeltShown(bool shown);

        /// <summary>Plays the root's <c>Intro</c> trigger, as <c>Play(HudMotionCue.Intro)</c> does.</summary>
        void PlayIntro();

        /// <summary>Plays the root's <c>Hide</c> trigger, as <c>Play(HudMotionCue.Hide)</c> does.</summary>
        void PlayHide();
    }

    /// <summary>
    /// The Chat prefab's setters, reached as <c>slot.Attachment as IHudChatView</c> (#1523 wave 1, H1). Vanilla's
    /// input field keeps the focus, caret and submit logic on the stock object; the prefab only draws. Setters
    /// write only on a change and do nothing once the prefab instance is gone.
    /// </summary>
    public interface IHudChatView
    {
        /// <summary>The chat log on <c>Log</c> (vanilla <c>chatText.text</c>, rich text kept).</summary>
        void SetLog(string text);

        /// <summary>The hint line on <c>Hint</c> (vanilla's input placeholder), enabled while <paramref name="shown"/>.</summary>
        void SetHint(string text, bool shown);

        /// <summary>The compose line on <c>Input</c>, enabled while <paramref name="shown"/> (while composing).</summary>
        void SetInput(string text, bool shown);

        /// <summary>The root group's alpha 0..1; the consumer mirrors vanilla's <c>hud.Chat.canvasGroup</c> alpha.</summary>
        void SetAlpha(float alpha);

        /// <summary>
        /// The chrome: <c>Plate</c> and <c>Rule</c>, enabled while <paramref name="shown"/> (authored shown). #1523 C1:
        /// the Minimal chat hides them while the player is not composing.
        /// </summary>
        void SetChrome(bool shown);
    }

    /// <summary>The RoundEnd prefab's panels, one shown at a time (#1523 G3a).</summary>
    public enum HudRoundEndPanel
    {
        /// <summary>The performance report: title, outcome stamp, meter cells, player rows and the all-dead overlay.</summary>
        Report = 0,

        /// <summary>The fines (vanilla <c>EndgameStats/Penalty</c>): title, penalty line and total.</summary>
        Fines = 1,

        /// <summary>The XP and rank box (vanilla <c>playerLevelBoxAnimator</c>): rank, XP value and meter.</summary>
        XpRank = 2,

        /// <summary>The fired screen (vanilla <c>playersFiredAnimator</c>): title and lifetime summary.</summary>
        Fired = 3
    }

    /// <summary>
    /// One report meter cell (#1523 G3a-2; a footer cell until G3e): a small caption over its figure, such as <c>SCRAP</c> over
    /// <c>$1,234 / $1,690</c>, over an optional muted <see cref="Qualifier"/> (#1523 G3a-3: Contracted's third band, such
    /// as <c>RECOVERED</c>; null or empty disables the cell's <c>Qualifier</c>). <see cref="IsGrade"/> marks the grade
    /// cell, whose value is drawn as the large grade glyph.
    /// </summary>
    public readonly struct HudRoundEndFooterCell
    {
        public readonly string Label;
        public readonly string Value;
        public readonly string Qualifier;
        public readonly bool IsGrade;

        public HudRoundEndFooterCell(string label, string value, string qualifier, bool isGrade)
        {
            Label = label;
            Value = value;
            Qualifier = qualifier;
            IsGrade = isGrade;
        }
    }

    /// <summary>
    /// The RoundEnd prefab's setters, reached as <c>slot.Attachment as IHudRoundEndView</c> (#1523 G3a). Setters write
    /// only on a change and do nothing once the prefab instance is gone. Every value here is the mod's: no clip writes a
    /// text, an image, the XP fill, a row's activity, the all-dead group or a panel's group.
    /// </summary>
    public interface IHudRoundEndView
    {
        /// <summary>
        /// The panel selector: <paramref name="panel"/>'s group (<c>Report</c>, <c>Fines</c>, <c>XpRank</c> or
        /// <c>Fired</c>) at alpha 1 and the other three at 0, at once. An undefined value is ignored. The prefab authors
        /// <see cref="HudRoundEndPanel.Report"/> shown.
        /// </summary>
        void SetPanel(HudRoundEndPanel panel);

        /// <summary>The report's title on <c>Report/Title</c> (vanilla's header text).</summary>
        void SetTitle(string text);

        /// <summary>
        /// The report's outcome stamp on <c>Report/Outcome</c> (#1523 G3e), such as Contracted's <c>SUCCESSFUL</c> or
        /// <c>FAILURE</c>: tinted with the stamp's authored colour while <paramref name="success"/>, else with
        /// <c>Report/Rows/AllDead/Survivors</c>' authored colour (the prefab's warning colour). Null or empty disables it.
        /// </summary>
        void SetOutcome(string text, bool success);

        /// <summary>
        /// Row[n] is active for n &lt; <paramref name="count"/> (clamped to 0..4); inactive rows close up. In the column form
        /// (a prefab with <c>RowN/Total</c>, #1523 G3h) the count also sets each row's notes cap.
        /// </summary>
        void SetRowCount(int count);

        /// <summary>
        /// Row <paramref name="index"/> (0..3, else ignored): <c>Name</c> and <c>Notes</c> (vanilla's player name and notes).
        /// A row with the optional <c>Total</c> takes the notes' column form (<see cref="HudPrefabContract.RoundEndPath.Total"/>).
        /// </summary>
        void SetRow(int index, string name, string notes);

        /// <summary>Row <paramref name="index"/>'s <c>State</c> image (0..3, else ignored): vanilla's state icon, hidden when null.</summary>
        void SetRowState(int index, Sprite state);

        /// <summary>
        /// The report's meter strip, left to right. Cell 5 is the grade cell, pinned to the strip's right end: the last
        /// cell with <see cref="HudRoundEndFooterCell.IsGrade"/> goes there, and Cell5 is disabled when none has it. The
        /// other cells fill <c>Report/Meters/Cell0..4</c> in order (each <c>Label</c> over <c>Value</c> over
        /// <c>Qualifier</c>; a sixth is dropped) and the view disables the cells past them. A cell's <c>Qualifier</c> is
        /// disabled when its <see cref="HudRoundEndFooterCell.Qualifier"/> is null or empty. The method and cell type
        /// keep the footer's name the strip had until #1523 G3e.
        /// </summary>
        void SetFooterCells(ReadOnlySpan<HudRoundEndFooterCell> cells);

        /// <summary>
        /// The all-dead flag: <c>Report/Rows/AllDead</c>'s group at alpha 1 while <paramref name="shown"/> and the scrap
        /// loss is the theme's to report (<see cref="HudRoundEndStamps"/>), else 0 (as authored). Of its lanes only the
        /// prefab's own <c>ALL SCRAP LOST</c> text draws; <c>NO SURVIVORS</c> never does.
        /// </summary>
        void SetAllDead(bool shown);

        /// <summary>The fines panel: <c>Fines/Title</c>, <c>Fines/Line</c> (vanilla's penalty line) and <c>Fines/Total</c>.</summary>
        void SetFines(string title, string line, string total);

        /// <summary>
        /// The XP panel's texts: <c>XpRank/Rank</c> (vanilla <c>playerLevelText</c>) and <c>XpRank/Value</c> (its XP counter).
        /// #1523 G3i: the prefab's optional <c>Promote</c> trigger fires once per XP entry, on the rank write that changes
        /// the rank text from one non-empty rank to another while <paramref name="promoted"/> (the entry raised the rank)
        /// and the XP panel is selected: vanilla's level box shakes at that write. The first write after a bind or an
        /// invalidation is not a change, a demotion never fires it, and a write with <paramref name="promoted"/> false or
        /// the card's next move to the XP panel lets the next promoted change fire it again.
        /// </summary>
        void SetXpRank(string rank, string value, bool promoted);

        /// <summary>The XP meter 0..1 (clamped; NaN is ignored) on <c>XpRank/Fill</c>'s horizontal fill, which grows from the left.</summary>
        void SetXpFill(float fill);

        /// <summary>
        /// The XP panel's optional detail lines (#1523 G3i). <c>XpRank/Gain</c> reads <c>+139 XP</c> for a positive
        /// <paramref name="gain"/> and <c>-20 XP</c> for a negative one (invariant digits), and is inactive at 0.
        /// <c>XpRank/Next</c> reads <c>NEXT: EMPLOYEE  757 XP</c> (the next rank upper-cased, two spaces, then
        /// <paramref name="remaining"/>) while <paramref name="remaining"/> is 0 or more, <c>NEXT: EMPLOYEE</c> while it is
        /// negative (unknown), and is inactive while <paramref name="next"/> is null or empty. A prefab without either
        /// bind point ignores its half.
        /// </summary>
        void SetXpDetail(int gain, string next, int remaining);

        /// <summary>
        /// The tint of <c>XpRank/Rank</c> (#1523 G3i), such as the theme's colour for the rank's tier; null restores the
        /// colour the prefab authored on it.
        /// </summary>
        void SetXpRankColor(Color? color);

        /// <summary>The fired panel: <c>Fired/Title</c> and <c>Fired/Body</c> (the lifetime summary).</summary>
        void SetFired(string title, string body);

        /// <summary>
        /// Plays the root's <c>Show</c>, <c>Advance</c> or <c>Hide</c> trigger for that cue and returns the clip's length in
        /// seconds; any other cue does nothing and returns 0. Show fades the root group in and raises the panels into place,
        /// Advance (called after <see cref="SetPanel"/>) slides the panels in from the right, Hide fades the root group out.
        /// </summary>
        float Play(HudMotionCue cue);

        /// <summary>
        /// Starts the report's per-tile reveal (#1523 G3f): the root Animator's optional <c>Revealing</c> bool goes true,
        /// so the tiles <see cref="RevealCell"/> has not shown yet sit hidden. A reveal already running ends first. A
        /// prefab whose Animator lacks <c>Revealing</c> stays settled: the reveal calls do nothing until the next
        /// <see cref="BeginReveal"/>. While the Animator cannot run yet the reveal waits, the card settled and
        /// <see cref="SetCellValue"/>'s text held unpainted; it starts once the Animator runs, unless a
        /// <see cref="RevealCell"/> or <see cref="ConfirmCell"/> came first, which leaves the card settled for the rest
        /// of that reveal.
        /// </summary>
        void BeginReveal();

        /// <summary>
        /// Shows tile <paramref name="slot"/> (the meter slot: 0..4 the plain cells in order, 5 the grade cell) through
        /// the Animator's optional <c>Reveal0..5</c> trigger. Nothing outside a reveal or for any other slot.
        /// </summary>
        void RevealCell(int slot);

        /// <summary>
        /// Tile <paramref name="slot"/>'s transient count-up text on its <c>Value</c> (null reads as empty), written alone
        /// without a repaint; until <see cref="EndReveal"/>, <see cref="SetFooterCells"/> keeps that tile on it. Nothing
        /// outside a reveal or for a slot past 0..5.
        /// </summary>
        void SetCellValue(int slot, string value);

        /// <summary>
        /// Flashes tile <paramref name="slot"/> through the Animator's optional <c>Confirm0..5</c> trigger. Nothing outside
        /// a reveal or for any other slot.
        /// </summary>
        void ConfirmCell(int slot);

        /// <summary>
        /// Ends the reveal: every bound tile shows its settled value from <see cref="SetFooterCells"/>, and the
        /// Animator's optional <c>Revealing</c> bool goes false, outside a reveal too, so a settled card hides no tile.
        /// </summary>
        void EndReveal();
    }

    /// <summary>
    /// The QuotaBanners prefab's setters, reached as <c>slot.Attachment as IHudQuotaBannersView</c> (#1523 G3c): vanilla's
    /// days-left and new-quota banners. Setters write only on a change and do nothing once the prefab instance is gone.
    /// The clips own every group (the root's and both panels'); the view writes the texts, the lanes' activity and the
    /// Urgent bool. Sequencing stays vanilla's: the view only presents.
    /// </summary>
    public interface IHudQuotaBannersView
    {
        /// <summary>The days banner: <c>DaysLeft/Value</c> (the count, vanilla's 1-2 digits) and <c>DaysLeft/Label</c> (its caption, such as <c>DAYS LEFT</c>).</summary>
        void SetDaysLeft(string value, string label);

        /// <summary>The Animator's <c>Urgent</c> bool: the days rule turns orange while set and grey while clear (vanilla picks the urgent or calm cue by day count).</summary>
        void SetUrgent(bool urgent);

        /// <summary>The new quota: <c>NewQuota/Label</c> and <c>NewQuota/Value</c> (vanilla's counting amount, such as <c>$1,234</c>).</summary>
        void SetNewQuota(string label, string value);

        /// <summary><c>NewQuota/Overtime</c>: the overtime line, its node inactive (the lanes close up) when null or empty.</summary>
        void SetOvertime(string text);

        /// <summary><c>NewQuota/Met</c>'s activity: the prefab's own <c>QUOTA REACHED!</c> stamp lane, active as authored; inactive, the lanes close up.</summary>
        void SetMet(bool shown);

        /// <summary>
        /// Plays the root's <c>Show</c>, <c>Advance</c> or <c>Hide</c> trigger for that cue and returns the clip's length in
        /// seconds; any other cue does nothing and returns 0. Show fades the root in with the days banner, Advance cuts the
        /// days banner and raises the new quota in (from hidden too), Hide fades the root out.
        /// </summary>
        float Play(HudMotionCue cue);
    }

    /// <summary>One desk-sale receipt row (#1523 G3c): the item on the left, its summed value on the right.</summary>
    public readonly struct HudDeskSaleRow
    {
        public readonly string Name;
        public readonly string Value;

        public HudDeskSaleRow(string name, string value)
        {
            Name = name;
            Value = value;
        }
    }

    /// <summary>
    /// The DeskSale prefab's setters, reached as <c>slot.Attachment as IHudDeskSaleView</c> (#1523 G3c): the Company desk's
    /// sale receipt. Setters write only on a change and do nothing once the prefab instance is gone. The clips own the root
    /// group; the view writes the texts, the rows' activity and the list's scroll.
    /// </summary>
    public interface IHudDeskSaleView
    {
        /// <summary>The receipt's heading on <c>Heading</c>.</summary>
        void SetHeading(string text);

        /// <summary>
        /// The receipt's lines, top-down: <c>Rows/List/Row0..15</c> (each <c>Name</c> and <c>Value</c>) in order, a
        /// seventeenth dropped; the view deactivates the rows past them and the list closes up.
        /// </summary>
        void SetRows(ReadOnlySpan<HudDeskSaleRow> rows);

        /// <summary>
        /// The list's scroll, 0 (the first row at the window's top) to 1 (the last row at its bottom), clamped; NaN is ignored.
        /// A list no taller than the <c>Rows</c> window stays at 0. The window's mask clips the rows outside it.
        /// </summary>
        void SetScroll(float fraction);

        /// <summary><c>ScrollHint</c>: the line that says the list scrolls, its node inactive when null or empty.</summary>
        void SetScrollHint(string text);

        /// <summary>The total: <c>Total/Label</c> and <c>Total/Value</c> (vanilla's earned credits).</summary>
        void SetTotal(string label, string value);

        /// <summary>
        /// Plays the root's <c>Show</c> or <c>Hide</c> trigger for that cue and returns the clip's length in seconds; any other
        /// cue does nothing and returns 0. Show fades the root in, Hide fades it out; neither moves the list.
        /// </summary>
        float Play(HudMotionCue cue);
    }

    /// <summary>
    /// The PlanetCard prefab's setters, reached as <c>slot.Attachment as IHudPlanetCardView</c> (#1523 G3c): the landing
    /// intro card (vanilla's <c>CELESTIAL BODY:</c>, the moon's description and its risk level). Setters write only on a
    /// change and do nothing once the prefab instance is gone. The clips own the root group; the view writes the texts.
    /// </summary>
    public interface IHudPlanetCardView
    {
        /// <summary>The header: <c>Header/Label</c> (such as <c>CELESTIAL BODY:</c>) and <c>Header/Name</c> (the moon's name).</summary>
        void SetHeader(string label, string name);

        /// <summary><c>Summary</c>: the moon's description, multi-line; the card grows downward with its lines.</summary>
        void SetSummary(string text);

        /// <summary><c>Security</c>: optional status stamp; null or empty hides the node and its layout space.</summary>
        void SetSecurity(string text);

        /// <summary>The risk stamp: <c>Risk/Label</c> (such as <c>HAZARD LEVEL:</c>) over <c>Risk/Value</c> (the grade, such as <c>S+</c>).</summary>
        void SetRisk(string label, string value);

        /// <summary>
        /// Plays the root's <c>Show</c> or <c>Hide</c> trigger for that cue and returns the clip's length in seconds; any other
        /// cue does nothing and returns 0. Show fades the root in while the frame draws in and the grade settles, Hide fades
        /// the root out.
        /// </summary>
        float Play(HudMotionCue cue);
    }

    /// <summary>
    /// The Loading prefab's setters, reached as <c>slot.Attachment as IHudLoadingView</c> (#1523 G3c): the cover shown while
    /// a moon loads (#1523 G3g: a letterbox, two opaque bands over the ship). Setters write only on a change and do nothing
    /// once the prefab instance is gone. The clips own the root group; a looping layer runs the ticker beside the status
    /// whenever the prefab is active.
    /// </summary>
    public interface IHudLoadingView
    {
        /// <summary><c>Status</c>: the main line (vanilla's loading text, such as <c>Random seed: 12345678</c>).</summary>
        void SetStatus(string text);

        /// <summary><c>Hint</c>: the caption above the status; null or empty makes it inactive.</summary>
        void SetHint(string text);

        /// <summary><c>Moon</c>: the moon being loaded, such as <c>41 Experimentation</c> (#1523 G3g); empty when unknown.</summary>
        void SetMoon(string text);

        /// <summary><c>Weather</c>: the moon's weather beside its name, such as <c>CLEAR</c> (#1523 G3g); null or empty makes it inactive.</summary>
        void SetWeather(string text);

        /// <summary><c>Contract</c>: the moon's contract name at the top band's right edge, such as <c>SALVAGE</c> (#1523), written as given; null or empty makes it inactive.</summary>
        void SetContract(string text);

        /// <summary>
        /// Plays the root's <c>Show</c> or <c>Hide</c> trigger for that cue and returns the clip's length in seconds; any other
        /// cue does nothing and returns 0. Show fades the cover in, Hide fades it out.
        /// </summary>
        float Play(HudMotionCue cue);
    }

    /// <summary>
    /// The PickupRows prefab, reached as <c>slot.Attachment as IHudPickupRowsView</c>: a row per item dropped off at the ship,
    /// stacked upward from the <c>Rows</c> anchor, the newest lowest. The view runs each row's reveal, decode, hold and exit
    /// on unscaled time by itself, and does nothing once the prefab instance is gone.
    /// </summary>
    internal interface IHudPickupRowsView
    {
        /// <summary>
        /// A new row, behind every post still waiting: it shows once fewer rows stay than the lane fits, after the older
        /// rows slid up one pitch, and never cuts a shown row short.
        /// </summary>
        void Post(in HudPickupRowItem item);

        /// <summary>Hides every row at once, with no exit, and drops every waiting post.</summary>
        void Clear();

        /// <summary>
        /// The bounds the rows keep between, read once per motion step while a row holds an object or a post waits; null
        /// leaves the rows on their anchor with room for four.
        /// </summary>
        void SetLane(IHudPickupLane lane);
    }

    /// <summary>
    /// The DeathScreen prefab, reached as <c>slot.Attachment as IHudDeathScreenView</c>: the local player's death screen on the
    /// presenter's clock. <see cref="Play"/> starts a death at t = 0; each tick then settles the log's items once
    /// <see cref="SettlementDue"/> and calls <see cref="Advance"/>. Does nothing once the prefab instance is gone.
    /// </summary>
    internal interface IHudDeathScreenView
    {
        /// <summary>Starts <paramref name="log"/>'s death at t = 0; each text's scramble derives from <paramref name="seed"/>.</summary>
        void Play(HudDeathLog log, int seed);

        /// <summary>Writes the screen at <paramref name="t"/> seconds since <see cref="Play"/>; false once its fade has ended.</summary>
        bool Advance(float t);

        /// <summary>True when the playing log's items are due to settle at <paramref name="t"/>.</summary>
        bool SettlementDue(float t);

        /// <summary>Vanilla's <c>GameOverText</c> TMP is enabled: its clip still shows the text the claim hides.</summary>
        bool StockTextShowing { get; }

        /// <summary>This attachment's own claim on vanilla's <c>GameOverText</c> is held; another holder's does not count.</summary>
        bool StockClaimed { get; }

        /// <summary>The prefab instance exists.</summary>
        bool InstanceAlive { get; }
    }
}
