using System;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

// #1523 (N1): Hairline's chat lifts above the Command Net minimap. N1a is the lift's size, N1b no lift without a map,
// N1c the tween's retargets (smooth, monotonic, never past the end), N1d the chats that never lift (stock, not Core's chat prefab),
// N1e the lift added to the layer's other offsets. Lengths are the chat layer's parent-local units; times are explicit
// seconds. Every message starts with its row id (N1a:) so a failure names its row.
internal static partial class HudPrefabRendererRows
{
    private const float LiftFrame = 1f / 60f;
    private const float LiftTolerance = 1e-4f;

    // The frames a 60 fps tween needs to finish: the first step at or past ChatLiftSeconds.
    private static readonly int LiftSettleFrames = (int)Math.Ceiling(ChatMinimapLift.ChatLiftSeconds / LiftFrame);

    internal static void RunChatLift(Action<bool, string> check)
    {
        ChatLiftSizeIsTopPlusGapLessRest(check);
        ChatLiftNeedsAnAttachedActiveMap(check);
        ChatLiftTweenRetargetsSmoothly(check);
        ChatLiftSkipsStockAndNonChatViews(check);
        ChatLiftAddsToOtherOffsets(check);
    }

    private static void ChatLiftSizeIsTopPlusGapLessRest(Action<bool, string> check)
    {
        float lift = ChatMinimapLift.Target(true, true, true, 148f, 10f, 72f);
        check(lift == 86f,
            $"N1a: a map top of 148 with a 10 gap over a chat resting at 72 must lift the chat by exactly 86 (top + gap - rest), got {lift}.");

        float other = ChatMinimapLift.Target(true, true, true, 98.6667f, 6.6667f, 48f);
        check(Math.Abs(other - 57.3334f) <= LiftTolerance,
            $"N1a: the same sum in other units (top 98.6667, gap 6.6667, rest 48) must lift by 57.3334, got {other}.");

        float above = ChatMinimapLift.Target(true, true, true, 148f, 10f, 200f);
        float exactly = ChatMinimapLift.Target(true, true, true, 148f, 10f, 158f);
        check(above == 0f && exactly == 0f,
            $"N1a: a chat already resting above the map's top plus the gap (rest 200, or exactly 158) must not move, and never down; got {above} and {exactly}.");
    }

    private static void ChatLiftNeedsAnAttachedActiveMap(Action<bool, string> check)
    {
        float inactive = ChatMinimapLift.Target(true, true, false, 148f, 10f, 72f);
        check(inactive == 0f,
            $"N1b: an attached but inactive minimap must not lift the chat, got {inactive}.");

        float detached = ChatMinimapLift.Target(true, false, true, 148f, 10f, 72f);
        check(detached == 0f,
            $"N1b: an active but detached minimap must not lift the chat, got {detached}.");
    }

    private static void ChatLiftTweenRetargetsSmoothly(Action<bool, string> check)
    {
        // Down mid-rise: 0 -> 100, then retarget 40 after 5 frames (about 0.08 s).
        var down = new ChatLiftTween();
        down.Retarget(100f);
        float mid = LiftStepFrames(down, 5);
        down.Retarget(40f);
        check(mid > 40f && mid < 100f && down.Value == mid,
            $"N1c: a retarget to 40 mid-rise (at {mid:0.###}) must keep the value where it is, got {down.Value:0.###}.");
        bool descending = LiftMonotone(down, LiftSettleFrames - 1, rising: false, limit: 40f);
        check(descending && down.Value > 40f,
            $"N1c: after a mid-rise retarget down to 40 the chat must descend without dipping below 40 and still be above 40 one frame before ChatLiftSeconds, got {down.Value:0.####}.");
        down.Step(LiftFrame);
        check(down.Value == 40f,
            $"N1c: the chat must rest at exactly 40 once ChatLiftSeconds have passed since the retarget, got {down.Value:0.####}.");

        // Up mid-rise: 0 -> 100, then retarget 150.
        var up = new ChatLiftTween();
        up.Retarget(100f);
        float rise = LiftStepFrames(up, 5);
        up.Retarget(150f);
        bool continuous = up.Value == rise;
        bool ascending = LiftMonotone(up, LiftSettleFrames - 1, rising: true, limit: 150f);
        float before = up.Value;
        up.Step(LiftFrame);
        check(continuous && ascending && before < 150f && up.Value == 150f,
            $"N1c: a mid-rise retarget up to 150 must continue from {rise:0.###} without a jump or overshoot, stay below 150 one frame before ChatLiftSeconds and end at exactly 150; got {before:0.####} then {up.Value:0.####}.");

        // The slide back down from a settled lift.
        var settled = new ChatLiftTween();
        settled.Retarget(100f);
        LiftStepFrames(settled, LiftSettleFrames);
        float rest = settled.Value;
        settled.Retarget(0f);
        bool drop = LiftMonotone(settled, LiftSettleFrames - 1, rising: false, limit: 0f);
        float beforeRest = settled.Value;
        settled.Step(LiftFrame);
        check(rest == 100f && drop && beforeRest > 0f && settled.Value == 0f,
            $"N1c: a settled 100 retargeted to 0 must drop monotonically and reach exactly 0 in ChatLiftSeconds; settled {rest}, one frame before {beforeRest:0.####}, end {settled.Value:0.####}.");

        // A retarget within RetargetEpsilon is the same target: the tween keeps its schedule.
        var steady = new ChatLiftTween();
        steady.Retarget(100f);
        LiftStepFrames(steady, 5);
        steady.Retarget(100f + ChatMinimapLift.RetargetEpsilon / 2f);
        LiftStepFrames(steady, LiftSettleFrames - 5);
        check(steady.Value == 100f && steady.Target == 100f,
            $"N1c: a retarget within RetargetEpsilon of the running target must not restart the tween (it must end on schedule at exactly 100), got {steady.Value:0.####} toward {steady.Target:0.####}.");
    }

    private static void ChatLiftSkipsStockAndNonChatViews(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Chat, HudPrefabContract.Chat);
        fixture.Slot.Bind(fixture.StockObject.transform);
        object chat = fixture.Slot.Attachment;

        // Another surface's real prefab attachment, not a chat view.
        var clock = new PrefabFixture(HudSurface.Clock, HudPrefabContract.Clock);
        clock.Slot.Bind(clock.StockObject.transform);
        object notAView = clock.Slot.Attachment;
        // Another theme's chat view: the Immersive frame chat lifts itself over the visor radar through its own corner seam, never through ChatMinimapLift.
        var frame = new FrameChatView();

        bool themed = ChatMinimapLift.Engages(true, chat);
        bool stock = ChatMinimapLift.Engages(false, chat);
        bool other = ChatMinimapLift.Engages(true, notAView);
        bool framed = ChatMinimapLift.Engages(true, frame);
        bool none = ChatMinimapLift.Engages(true, null);
        check(chat is HudChatPrefabAttachment && themed,
            "N1d: a chat Y4NGZUI owns, drawn as Core's chat prefab (Hairline), must engage the lift.");
        check(!stock,
            "N1d: the stock chat (not owned by Y4NGZUI) must never engage the lift, even with a chat view attached.");
        check(notAView != null && !(notAView is IHudChatView) && !other && !framed && !none,
            $"N1d: an owned chat whose attachment is not Core's chat prefab (another surface's prefab, another theme's chat view, or none) must never engage the lift; got {other}, {framed} and {none}.");

        float stockLift = ChatMinimapLift.Target(stock, true, true, 148f, 10f, 72f);
        float otherLift = ChatMinimapLift.Target(other, true, true, 148f, 10f, 72f);
        float noneLift = ChatMinimapLift.Target(none, true, true, 148f, 10f, 72f);
        check(stockLift == 0f && otherLift == 0f && noneLift == 0f,
            $"N1d: with an active map the stock chat, a chat that is not a chat view and no chat must keep a lift of 0, got {stockLift}, {otherLift} and {noneLift}.");

        clock.Slot.Unbind();
        fixture.Slot.Unbind();
    }

    // A chat view that is not Core's chat prefab, as the Immersive frame chat's attachment is.
    private sealed class FrameChatView : HudSurfaceAttachment, IHudChatView
    {
        public void SetLog(string text) { }

        public void SetHint(string text, bool shown) { }

        public void SetInput(string text, bool shown) { }

        public void SetAlpha(float alpha) { }

        public void SetChrome(bool shown) { }

        public override void Dispose() { }
    }

    private static void ChatLiftAddsToOtherOffsets(Action<bool, string> check)
    {
        float ours = ChatMinimapLift.Baseline(30.5f, 30.5f, 20f, true);
        check(ours == 10.5f,
            $"N1e: while the layer still holds the value the lift wrote, the baseline must be that value less the lift (30.5 - 20 = 10.5), got {ours}.");

        float replaced = ChatMinimapLift.Baseline(55f, 30.5f, 20f, true);
        check(replaced == 55f,
            $"N1e: a layer value another writer replaced must be the new baseline with none of our lift taken off (55), got {replaced}.");

        float fresh = ChatMinimapLift.Baseline(12f, 12f, 20f, false);
        check(fresh == 12f,
            $"N1e: before the lift has written anything the baseline must be the layer's own value (12), got {fresh}.");
    }

    private static float LiftStepFrames(ChatLiftTween tween, int frames)
    {
        for (int i = 0; i < frames; i++)
            tween.Step(LiftFrame);
        return tween.Value;
    }

    // Steps frame by frame; false once the value turns back, or crosses the limit it runs to.
    private static bool LiftMonotone(ChatLiftTween tween, int frames, bool rising, float limit)
    {
        float previous = tween.Value;
        for (int i = 0; i < frames; i++)
        {
            float value = tween.Step(LiftFrame);
            if (rising ? value < previous || value > limit : value > previous || value < limit)
                return false;
            previous = value;
        }

        return true;
    }
}
