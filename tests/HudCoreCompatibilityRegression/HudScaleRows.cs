using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

// #1882 (R2b): [Theme] HUD Scale's driver (HudScale.cs; its tick and setting glue are plugin-only) over stub transforms
// standing in for HUDManager.HUDContainer, the gameplay host's prefab layer, its Scan group and the ControlTips prefab's
// Cursor. Version counts the driver's writes and its stand-downs.
internal static class HudScaleRows
{
    internal static void Run(Action<bool, string> check)
    {
        HudTheme before = UiThemeState.CurrentHudTheme;
        try
        {
            Identity(check);
            foreach (HudTheme theme in new[] { HudTheme.Vanilla, HudTheme.Hairline })
            {
                UiThemeState.PublishHudTheme(theme);
                ScalesBothAndRestoresOnce(check, theme, 0.7f);
                ScalesBothAndRestoresOnce(check, theme, 0.85f);
            }
            LayerAbsent(check);
            Clamps(check);
            InstancesComeAndGo(check);
            Teardown(check);
            AuthoredBaseKept(check);
            LayoutListeners(check);
            Watch(check);
            ForeignWriteLeftAlone(check);
            ForeignPerFrameWriter(check);
            ForeignValueBecomesBase(check);
            InverseHoldsWorldSize(check);
            InverseNeedsTheLayer(check);
            InverseFollowsNewCursor(check);
            InverseIdentity(check);
            BoxTakenStandsDown(check);
            StandDownLifts(check);
        }
        finally
        {
            HudScale.SetScale(1f);
            HudScale.RestoreAll();
            UiThemeState.PublishHudTheme(before);
        }
    }

    private static Transform New(string name) => new GameObject(name).transform;

    private static Transform New(string name, Vector3 authored)
    {
        Transform transform = New(name);
        transform.localScale = authored;
        return transform;
    }

    private static bool Is(Vector3 value, float x, float y, float z) => value.x == x && value.y == y && value.z == z;

    private static bool Near(Vector3 value, float x, float y, float z) =>
        Math.Abs(value.x - x) < 1e-6f && Math.Abs(value.y - y) < 1e-6f && Math.Abs(value.z - z) < 1e-6f;

    // Ends a row with nothing held and the scale at 1, so the next row starts from the default.
    private static void Settle()
    {
        HudScale.SetScale(1f);
        HudScale.Frame(null, null);
    }

    private static void Identity(Action<bool, string> check)
    {
        Settle();
        Transform box = New("HUDContainer");
        Transform layer = New("Prefabs");
        Transform foreign = New("ForeignBox", new Vector3(0.9f, 0.9f, 1f));
        int version = HudScale.Version;
        HudScale.Frame(box, layer);
        HudScale.Frame(foreign, layer);
        HudScale.Frame(box, layer);
        check(HudScale.Version == version && HudScale.Idle && HudScale.Scale == 1f
            && Is(box.localScale, 1f, 1f, 1f) && Is(layer.localScale, 1f, 1f, 1f) && Is(foreign.localScale, 0.9f, 0.9f, 1f)
            && HudScale.StockBoxScale == 1f && HudScale.PrefabLayerScale == 1f,
            "R2b-SC1: at the default 1.0 the driver writes neither transform, whatever scale it finds, and holds nothing.");
    }

    private static void ScalesBothAndRestoresOnce(Action<bool, string> check, HudTheme theme, float s)
    {
        Settle();
        Transform box = New("HUDContainer");
        Transform layer = New("Prefabs");
        HudScale.SetScale(s);
        int version = HudScale.Version;
        HudScale.Frame(box, layer);
        bool scaled = Is(box.localScale, s, s, 1f) && Is(layer.localScale, s, s, 1f) && HudScale.Version == version + 2
            && HudScale.StockBoxScale == s && HudScale.PrefabLayerScale == s;
        HudScale.Frame(box, layer);
        bool steady = HudScale.Version == version + 2;
        check(scaled && steady,
            $"R2b-SC2: under {theme} at {s} both transforms read ({s}, {s}, 1), written once each and not again while unchanged.");

        HudScale.SetScale(1f);
        HudScale.Frame(box, layer);
        bool restored = Is(box.localScale, 1f, 1f, 1f) && Is(layer.localScale, 1f, 1f, 1f) && HudScale.Version == version + 4;
        HudScale.Frame(box, layer);
        check(restored && HudScale.Version == version + 4 && HudScale.Idle,
            $"R2b-SC3: under {theme} going back to 1.0 from {s} writes each authored scale back once, then nothing.");
    }

    private static void LayerAbsent(Action<bool, string> check)
    {
        Settle();
        Transform box = New("HUDContainer");
        HudScale.SetScale(0.7f);
        int version = HudScale.Version;
        HudScale.Frame(box, null);
        check(Is(box.localScale, 0.7f, 0.7f, 1f) && HudScale.Version == version + 1 && HudScale.PrefabLayerScale == 1f,
            "R2b-SC4: with no gameplay host only the stock HUD box is written.");

        Transform layer = New("Prefabs");
        HudScale.Frame(box, layer);
        check(Is(layer.localScale, 0.7f, 0.7f, 1f) && HudScale.Version == version + 2,
            "R2b-SC4: a prefab layer that appears later takes the same scale on the next tick.");
        Settle();
    }

    private static void Clamps(Action<bool, string> check)
    {
        Settle();
        Transform box = New("HUDContainer");
        HudScale.SetScale(0.5f);
        HudScale.Frame(box, null);
        bool low = HudScale.Scale == 0.7f && Is(box.localScale, 0.7f, 0.7f, 1f);
        HudScale.SetScale(float.NegativeInfinity);
        bool lowest = HudScale.Scale == 0.7f;
        HudScale.SetScale(1.3f);
        HudScale.Frame(box, null);
        bool high = HudScale.Scale == 1f && Is(box.localScale, 1f, 1f, 1f) && HudScale.Idle;
        HudScale.SetScale(float.PositiveInfinity);
        bool highest = HudScale.Scale == 1f;
        HudScale.SetScale(float.NaN);
        check(low && lowest && high && highest && HudScale.Scale == 1f,
            "R2b-SC5: 0.5 applies as 0.7, 1.3 as 1.0 (the identity, which hands the box back), and a non-number as 1.0.");
        Settle();
    }

    private static void InstancesComeAndGo(Action<bool, string> check)
    {
        Settle();
        Transform first = New("HUDContainer");
        Transform layer = New("Prefabs");
        HudScale.SetScale(0.7f);
        HudScale.Frame(first, layer);
        UnityEngine.Object.DestroyImmediate(first.gameObject);
        int version = HudScale.Version;
        HudScale.Frame(null, layer);
        check(HudScale.Version == version && HudScale.StockBoxScale == 1f,
            "R2b-SC6: a destroyed stock HUD box is forgotten without a write.");

        Transform second = New("HUDContainer");
        HudScale.Frame(second, layer);
        check(Is(second.localScale, 0.7f, 0.7f, 1f) && HudScale.Version == version + 1 && HudScale.StockBoxScale == 0.7f,
            "R2b-SC6: the next scene's stock HUD box takes the scale on its first tick.");

        HudScale.Frame(null, layer);
        bool kept = Is(second.localScale, 0.7f, 0.7f, 1f) && HudScale.StockBoxScale == 0.7f && HudScale.Version == version + 1;
        Transform third = New("HUDContainer");
        HudScale.Frame(third, layer);
        check(kept && Is(second.localScale, 1f, 1f, 1f) && Is(third.localScale, 0.7f, 0.7f, 1f) && HudScale.Version == version + 3,
            "R2b-SC6: a frame without a box keeps the live one; a live box replaced by another is handed back before the new one is scaled.");

        HudScale.SetScale(1f);
        HudScale.Frame(null, null);
        check(Is(third.localScale, 1f, 1f, 1f) && Is(layer.localScale, 1f, 1f, 1f) && HudScale.Idle,
            "R2b-SC6: back at 1.0 a live held instance is handed back even on a frame that does not report it.");
    }

    private static void Teardown(Action<bool, string> check)
    {
        Settle();
        Transform box = New("HUDContainer");
        Transform layer = New("Prefabs");
        HudScale.SetScale(0.85f);
        HudScale.Frame(box, layer);
        int version = HudScale.Version;
        HudScale.SetScale(1f);
        HudScale.RestoreAll();
        bool restored = Is(box.localScale, 1f, 1f, 1f) && Is(layer.localScale, 1f, 1f, 1f) && HudScale.Version == version + 2;
        HudScale.RestoreAll();
        check(restored && HudScale.Version == version + 2 && HudScale.Idle,
            "R2b-SC7: the plugin's teardown hands both transforms their authored scale back once.");
    }

    private static void AuthoredBaseKept(Action<bool, string> check)
    {
        Settle();
        Transform box = New("HUDContainer", new Vector3(0.9f, 1.1f, 2f));
        HudScale.SetScale(0.7f);
        HudScale.Frame(box, null);
        bool scaled = Near(box.localScale, 0.9f * 0.7f, 1.1f * 0.7f, 2f);
        HudScale.SetScale(1f);
        HudScale.Frame(box, null);
        check(scaled && Is(box.localScale, 0.9f, 1.1f, 2f),
            "R2b-SC8: a box another mod already scaled is multiplied (x and y, z kept), and gets exactly its own scale back.");
    }

    private static void LayoutListeners(Action<bool, string> check)
    {
        Settle();
        Transform box = New("HUDContainer");
        Transform layer = New("Prefabs");
        int calls = 0;
        Action thrower = () => throw new InvalidOperationException("listener fault");
        Action counter = () => calls++;
        HudScale.Changed += thrower;
        HudScale.Changed += counter;
        try
        {
            int warnings = Debug.Warnings;
            HudScale.SetScale(0.7f);
            HudScale.Frame(box, layer);
            bool once = calls == 1 && Debug.Warnings == warnings + 1;
            HudScale.Frame(box, layer);
            bool quiet = calls == 1;
            HudScale.SetScale(1f);
            HudScale.Frame(box, layer);
            check(once && quiet && calls == 2,
                "R2b-SC9: a tick that wrote tells each Changed listener once, a faulting listener is logged without "
                + "stopping the next, and a tick that wrote nothing tells nobody.");
        }
        finally
        {
            HudScale.Changed -= thrower;
            HudScale.Changed -= counter;
        }
    }

    private static void Watch(Action<bool, string> check)
    {
        Settle();
        Transform box = New("HUDContainer");
        var first = new HudScaleWatch();
        var second = new HudScaleWatch();
        first.Measured();
        second.Measured();
        bool fresh = !first.Stale && !second.Stale;
        HudScale.Frame(box, null);
        bool untouched = !first.Stale;
        HudScale.SetScale(0.85f);
        HudScale.Frame(box, null);
        bool stale = first.Stale && second.Stale;
        first.Measured();
        HudScale.Frame(box, null);
        check(fresh && untouched && stale && !first.Stale && second.Stale,
            "R2b-SC10: a HudScaleWatch goes stale on a scale write and is fresh once measured again; a tick that writes "
            + "nothing leaves it fresh, and each watch keeps its own measurement.");
        Settle();
    }

    private static void ForeignWriteLeftAlone(Action<bool, string> check)
    {
        Settle();
        Transform box = New("HUDContainer");
        Transform layer = New("Prefabs");
        HudScale.SetScale(0.7f);
        HudScale.Frame(box, layer);
        box.localScale = new Vector3(0.9f, 0.9f, 1f);
        HudScale.Frame(box, layer);
        int version = HudScale.Version;
        HudScale.SetScale(1f);
        HudScale.RestoreAll();
        bool ticked = Is(box.localScale, 0.9f, 0.9f, 1f) && Is(layer.localScale, 1f, 1f, 1f) && HudScale.Version == version;
        Settle();

        // The layer's foreign value arrives after the last tick: the teardown alone meets it.
        Transform lateBox = New("HUDContainer");
        Transform lateLayer = New("Prefabs");
        HudScale.SetScale(0.7f);
        HudScale.Frame(lateBox, lateLayer);
        int before = HudScale.Version;
        lateLayer.localScale = new Vector3(0.8f, 0.8f, 1f);
        HudScale.SetScale(1f);
        HudScale.RestoreAll();
        check(ticked && Is(lateLayer.localScale, 0.8f, 0.8f, 1f) && Is(lateBox.localScale, 1f, 1f, 1f)
            && HudScale.Version == before + 1 && HudScale.Idle,
            "R2b-SC11: a value another writer puts on a scaled box survives the teardown, whether a tick saw it first (and "
            + "stood the HUD scale down) or not; the teardown hands back only what still holds this's value.");
    }

    private static void ForeignPerFrameWriter(Action<bool, string> check)
    {
        Settle();
        Transform box = New("HUDContainer");
        HudScale.SetScale(0.7f);
        HudScale.Frame(box, null);
        int version = HudScale.Version;
        int warnings = Debug.Warnings;
        int calls = 0;
        Action counter = () => calls++;
        HudScale.Changed += counter;
        try
        {
            for (int frame = 0; frame < 5; frame++)
            {
                box.localScale = new Vector3(0.9f, 0.9f, 1f);
                HudScale.Frame(box, null);
            }
            check(Is(box.localScale, 0.9f, 0.9f, 1f) && HudScale.Version == version + 1 && calls == 1
                && Debug.Warnings == warnings + 1 && HudScale.StockBoxScale == 1f,
                "R2b-SC12: a writer that sets the stock box every frame is never written over: the first tick that sees it "
                + "stands the HUD scale down (the version and the listeners move once with nothing to hand back, one warning) "
                + "and nothing moves on the ticks after.");
        }
        finally
        {
            HudScale.Changed -= counter;
        }
        Settle();
    }

    private static void ForeignValueBecomesBase(Action<bool, string> check)
    {
        Settle();
        Transform box = New("HUDContainer");
        HudScale.SetScale(0.7f);
        HudScale.Frame(box, null);
        box.localScale = new Vector3(0.9f, 0.9f, 1f);
        HudScale.Frame(box, null);
        int version = HudScale.Version;
        HudScale.SetScale(0.85f);
        HudScale.Frame(box, null);
        bool rebased = Near(box.localScale, 0.9f * 0.85f, 0.9f * 0.85f, 1f) && HudScale.Version == version + 1
            && HudScale.StockBoxScale == 0.85f;
        HudScale.SetScale(1f);
        HudScale.Frame(box, null);
        check(rebased && Is(box.localScale, 0.9f, 0.9f, 1f) && HudScale.Version == version + 2,
            "R2b-SC13: a setting change after another writer's value scales that value as the new base, and 1.0 hands "
            + "exactly that value back.");

        // The setting changes before any tick has seen the foreign value.
        Transform early = New("HUDContainer");
        HudScale.SetScale(0.7f);
        HudScale.Frame(early, null);
        early.localScale = new Vector3(0.9f, 0.9f, 1f);
        HudScale.SetScale(0.85f);
        HudScale.Frame(early, null);
        bool sameTick = Near(early.localScale, 0.9f * 0.85f, 0.9f * 0.85f, 1f);
        Settle();

        // Through 1.0 and back, with no tick at 1.0 (the driver skips its ticks while idle).
        Transform trip = New("HUDContainer");
        HudScale.SetScale(0.7f);
        HudScale.Frame(trip, null);
        trip.localScale = new Vector3(0.9f, 0.9f, 1f);
        HudScale.Frame(trip, null);
        HudScale.SetScale(1f);
        HudScale.SetScale(0.7f);
        HudScale.Frame(trip, null);
        bool roundTrip = Near(trip.localScale, 0.9f * 0.7f, 0.9f * 0.7f, 1f);
        Settle();

        // Another instance after the foreign value: the old one stays as its writer left it, the new one is captured.
        Transform left = New("HUDContainer");
        HudScale.SetScale(0.7f);
        HudScale.Frame(left, null);
        left.localScale = new Vector3(0.9f, 0.9f, 1f);
        HudScale.Frame(left, null);
        Transform next = New("HUDContainer");
        HudScale.Frame(next, null);
        bool newInstance = Is(left.localScale, 0.9f, 0.9f, 1f) && Is(next.localScale, 0.7f, 0.7f, 1f)
            && HudScale.StockBoxScale == 0.7f;
        check(sameTick && roundTrip && newInstance,
            "R2b-SC13: the same holds when the setting changes before a tick sees the foreign value and across a trip "
            + "through 1.0; another instance is captured afresh and the one left to its writer is not touched.");
        Settle();
    }

    // The prefab layer with its Scan group, and a ControlTips prefab instance's Cursor under the prompt's prefab host in the
    // layer's ControlTips group, as the gameplay host and the prompt overlay build them.
    private sealed class Inverse
    {
        internal readonly Transform Box = New("HUDContainer");
        internal readonly Transform Layer = New("Prefabs");
        internal readonly Transform Scan;
        internal readonly Transform Host;
        internal Transform Cursor;

        internal Inverse()
        {
            Scan = Child(Layer, "Scan");
            Host = Child(Child(Layer, "ControlTips"), "Y4NGZUI_PromptPrefabHost");
            NewInstance();
        }

        internal void NewInstance() => Cursor = Child(Child(Host, "ControlTips(Clone)"), "Cursor");

        internal void Frame() => HudScale.Frame(Box, Layer, Scan, Cursor);
    }

    private static Transform Child(Transform parent, string name)
    {
        Transform child = New(name);
        child.SetParent(parent, false);
        return child;
    }

    private static void InverseHoldsWorldSize(Action<bool, string> check)
    {
        Settle();
        var hud = new Inverse();
        float inverse = 1f / 0.7f;
        HudScale.SetScale(0.7f);
        int version = HudScale.Version;
        hud.Frame();
        bool held = Near(hud.Scan.lossyScale, 1f, 1f, 1f) && Near(hud.Cursor.lossyScale, 1f, 1f, 1f)
            && Near(hud.Scan.localScale, inverse, inverse, 1f) && Near(hud.Cursor.localScale, inverse, inverse, 1f)
            && Is(hud.Layer.localScale, 0.7f, 0.7f, 1f) && HudScale.Version == version + 4;
        hud.Frame();
        bool steady = HudScale.Version == version + 4;
        HudScale.SetScale(1f);
        hud.Frame();
        bool restored = Is(hud.Scan.localScale, 1f, 1f, 1f) && Is(hud.Cursor.localScale, 1f, 1f, 1f)
            && HudScale.Version == version + 8 && HudScale.Idle;

        HudScale.SetScale(0.85f);
        hud.Frame();
        bool again = Near(hud.Scan.lossyScale, 1f, 1f, 1f) && Near(hud.Cursor.lossyScale, 1f, 1f, 1f);
        HudScale.SetScale(1f);
        HudScale.RestoreAll();
        check(held && steady && restored && again && Is(hud.Scan.localScale, 1f, 1f, 1f)
            && Is(hud.Cursor.localScale, 1f, 1f, 1f) && HudScale.Idle,
            "R2b-SC14: at 0.7 the Scan group and the ControlTips cursor hold 1/0.7, written once, so their world scale under "
            + "the 0.7 layer is 1; going back to 1.0 and the teardown each hand both their authored scale back.");
    }

    private static void InverseNeedsTheLayer(Action<bool, string> check)
    {
        Settle();
        var hud = new Inverse();
        bool down = StandsDownWhole(hud, hud.Layer);

        // The verifier's case, in 1080-reference units: Contracted reserves 300 below the top of a box centred at 540, and
        // the other writer's 0.9 on the layer puts the layer's top 54 below the canvas's. Stood down, the overlay's inputs
        // are the ones from before the HUD scale, so the column starts at 246 in the layer and the card's edge is 300.
        const float reserved = 300f;
        const float centre = 540f;
        float measured = (1f - 0.9f) * centre;
        float column = PromptPrefabReplay.ColumnTop(reserved, 1f,
            HudScaleGeometry.LayoutTopInset(measured, centre, HudScale.PrefabLayerScale));
        float edge = HudScaleGeometry.ReservedEdge(reserved, centre, HudScale.StockBoxScale);
        bool reservation = column == PromptPrefabReplay.ColumnTop(reserved, 1f, measured)
            && Math.Abs(column - 246f) < 0.001f && edge == reserved;
        Settle();

        // No prefab layer at all (no gameplay host) is not another writer: only the stock HUD box is written.
        var bare = new Inverse();
        HudScale.SetScale(0.7f);
        int before = HudScale.Version;
        HudScale.Frame(bare.Box, null, bare.Scan, bare.Cursor);
        bool absent = Is(bare.Box.localScale, 0.7f, 0.7f, 1f) && Is(bare.Scan.localScale, 1f, 1f, 1f)
            && Is(bare.Cursor.localScale, 1f, 1f, 1f) && HudScale.Version == before + 1;
        check(down && reservation && absent,
            "R2b-SC15: another writer's value on the prefab layer stands the HUD scale down whole: the stock box, the Scan "
            + "group and the cursor get their authored scale back, both boxes report 1, the version and the listeners move "
            + "once with one warning, and nothing moves while it keeps writing (a new cursor included). The prompt column "
            + $"then starts where it did before the HUD scale ({column} for a 300 reservation under the layer's 0.9) and the "
            + "card's edge is the reservation itself. Without a prefab layer the stock box alone is scaled.");
        Settle();
    }

    private static void BoxTakenStandsDown(Action<bool, string> check)
    {
        Settle();
        var hud = new Inverse();
        check(StandsDownWhole(hud, hud.Box),
            "R2b-SC18: another writer's value on the stock box stands the HUD scale down whole: the prefab layer, the Scan "
            + "group and the cursor get their authored scale back, both boxes report 1, the version and the listeners move "
            + "once with one warning, and nothing moves while it keeps writing (a new cursor included).");
        Settle();
    }

    // At 0.7 over every transform, another writer sets `taken` (the stock box or the prefab layer) to 0.9, then keeps
    // setting it for four more ticks while a new ControlTips instance comes. True when the first of those ticks handed back
    // the other box and both inverse children, both boxes report 1, the version moved on that tick alone with one notice and
    // one warning, and nothing moved after.
    private static bool StandsDownWhole(Inverse hud, Transform taken)
    {
        HudScale.SetScale(0.7f);
        hud.Frame();
        Transform other = ReferenceEquals(taken, hud.Box) ? hud.Layer : hud.Box;
        int version = HudScale.Version;
        int warnings = Debug.Warnings;
        int calls = 0;
        Action counter = () => calls++;
        HudScale.Changed += counter;
        try
        {
            taken.localScale = new Vector3(0.9f, 0.9f, 1f);
            hud.Frame();
            bool down = Is(taken.localScale, 0.9f, 0.9f, 1f) && Is(other.localScale, 1f, 1f, 1f)
                && Is(hud.Scan.localScale, 1f, 1f, 1f) && Is(hud.Cursor.localScale, 1f, 1f, 1f)
                && HudScale.StockBoxScale == 1f && HudScale.PrefabLayerScale == 1f
                && HudScale.Version == version + 3 && calls == 1 && Debug.Warnings == warnings + 1;
            for (int frame = 0; frame < 4; frame++)
            {
                taken.localScale = new Vector3(0.9f, 0.9f, 1f);
                hud.Frame();
            }
            hud.NewInstance();
            hud.Frame();
            return down && HudScale.Version == version + 3 && calls == 1 && Debug.Warnings == warnings + 1
                && Is(other.localScale, 1f, 1f, 1f) && Is(hud.Cursor.localScale, 1f, 1f, 1f)
                && HudScale.StockBoxScale == 1f && HudScale.PrefabLayerScale == 1f;
        }
        finally
        {
            HudScale.Changed -= counter;
        }
    }

    private static void StandDownLifts(Action<bool, string> check)
    {
        bool lifted = true;
        foreach (bool takeBox in new[] { true, false })
        {
            Settle();
            var hud = new Inverse();
            HudScale.SetScale(0.7f);
            hud.Frame();
            (takeBox ? hud.Box : hud.Layer).localScale = new Vector3(0.9f, 0.9f, 1f);
            hud.Frame();
            HudScale.SetScale(0.85f);
            hud.Frame();
            float boxBase = takeBox ? 0.9f : 1f;
            float layerBase = takeBox ? 1f : 0.9f;
            lifted &= Near(hud.Box.localScale, boxBase * 0.85f, boxBase * 0.85f, 1f)
                && Near(hud.Layer.localScale, layerBase * 0.85f, layerBase * 0.85f, 1f)
                && HudScale.StockBoxScale == 0.85f && HudScale.PrefabLayerScale == 0.85f
                && Near(hud.Scan.localScale, 1f / 0.85f, 1f / 0.85f, 1f) && Near(hud.Cursor.localScale, 1f / 0.85f, 1f / 0.85f, 1f);
            HudScale.SetScale(1f);
            hud.Frame();
            lifted &= Is(hud.Box.localScale, boxBase, boxBase, 1f) && Is(hud.Layer.localScale, layerBase, layerBase, 1f)
                && Is(hud.Scan.localScale, 1f, 1f, 1f) && Is(hud.Cursor.localScale, 1f, 1f, 1f) && HudScale.Idle;
        }

        // A rebuilt gameplay host (a new prefab layer, Scan group and cursor) lifts it at the same setting.
        Settle();
        var first = new Inverse();
        HudScale.SetScale(0.7f);
        first.Frame();
        first.Layer.localScale = new Vector3(0.9f, 0.9f, 1f);
        first.Frame();
        var rebuilt = new Inverse();
        HudScale.Frame(first.Box, rebuilt.Layer, rebuilt.Scan, rebuilt.Cursor);
        lifted &= Is(first.Box.localScale, 0.7f, 0.7f, 1f) && Is(rebuilt.Layer.localScale, 0.7f, 0.7f, 1f)
            && Is(first.Layer.localScale, 0.9f, 0.9f, 1f) && Near(rebuilt.Scan.lossyScale, 1f, 1f, 1f)
            && Near(rebuilt.Cursor.lossyScale, 1f, 1f, 1f);
        check(lifted,
            "R2b-SC19: after a stand-down (either box taken), a setting change applies the new s to both boxes again from "
            + "the values they then hold, the other writer's value as its new base, the inverse children follow, and 1.0 "
            + "hands those values back; a rebuilt prefab layer lifts it the same way at the same setting.");
        Settle();
    }

    private static void InverseFollowsNewCursor(Action<bool, string> check)
    {
        Settle();
        var hud = new Inverse();
        HudScale.SetScale(0.7f);
        hud.Frame();
        UnityEngine.Object.DestroyImmediate(hud.Cursor.parent.gameObject);
        int version = HudScale.Version;
        // The destroyed instance's frame: its renderer reports no live cursor.
        HudScale.Frame(hud.Box, hud.Layer, hud.Scan, null);
        bool forgotten = HudScale.Version == version;
        hud.NewInstance();
        hud.Frame();
        check(forgotten && Near(hud.Cursor.lossyScale, 1f, 1f, 1f) && HudScale.Version == version + 1,
            "R2b-SC16: a destroyed ControlTips instance's cursor is forgotten without a write, and the re-created "
            + "instance's cursor takes 1/s on the next tick.");
        Settle();
    }

    private static void InverseIdentity(Action<bool, string> check)
    {
        Settle();
        var hud = new Inverse();
        hud.Scan.localScale = new Vector3(1.2f, 1.2f, 1f);
        int version = HudScale.Version;
        hud.Frame();
        hud.Frame();
        check(HudScale.Version == version && HudScale.Idle && Is(hud.Scan.localScale, 1.2f, 1.2f, 1f)
            && Is(hud.Cursor.localScale, 1f, 1f, 1f) && Is(hud.Layer.localScale, 1f, 1f, 1f),
            "R2b-SC17: at the default 1.0 neither the Scan group nor the cursor is written, whatever scale it holds, and "
            + "nothing is held.");
    }
}
