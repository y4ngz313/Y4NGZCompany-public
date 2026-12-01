using System;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R2b): <c>[Theme] HUD Scale</c> in the game. One value s in [0.7, 1] is written as <c>localScale</c> on four
    /// transforms that scale about their centre:
    /// <list type="bullet">
    /// <item>the stock HUD box (<c>HUDManager.HUDContainer</c>, <c>IngamePlayerHUD</c>), at s, so the stock HUD shrinks
    /// toward the screen centre;</item>
    /// <item>the gameplay host's fitted 16:9 prefab layer (<see cref="GameplayHudHost.PrefabLayer"/>), at s, so the theme
    /// prefabs shrink with it. Both boxes always take the same s, because overlays that convert between them through world
    /// space stay right only then;</item>
    /// <item>the Scan prefab group under that layer, at 1/s: the scan tags stand on world objects and clamp to their group's
    /// rect, so they keep the size and the whole-box clamp they have at 1.0. The group is stretched over the layer with a
    /// centre pivot, so at 1/s it covers exactly the layer's rect at 1.0;</item>
    /// <item>the ControlTips prefab's Cursor node, at 1/s: it stands on vanilla's cursor icon, which the HUD scale does not
    /// shrink, so its ring, hold ring and hover text keep their size about the node's pivot. Its position is written in the
    /// scaled host's own units already.</item>
    /// </list>
    /// The two inverses are written only while this holds s on the prefab layer: with the layer absent or left to another
    /// writer they are handed back and not written. Only <c>localScale</c> is touched: never anchors, offsets, size, pivot or
    /// the aspect fitter. Client-local presentation; nothing replicates.
    /// <para>A scale of 1 writes nothing to a transform this never wrote. Otherwise each instance's authored scale is captured
    /// once, before the first write, and the instance holds authored x (scale, scale, 1), written only when it differs. Back
    /// at 1, or at the plugin's teardown, the authored scale is written back once and the instance is forgotten. A destroyed
    /// instance is forgotten without a write; a new one (a new scene, a rebuilt host, a re-attached prefab) is captured and
    /// scaled on the next tick.</para>
    /// <para><b>Ownership.</b> This owns an instance's scale only while the instance still holds the value this last wrote
    /// there. The two boxes are owned as a pair: the reservation maths assumes both hold the same s, so once another writer
    /// changes either one (at the s this last wrote there), the HUD scale stands down whole. Each instance that still holds
    /// this's value gets its authored scale back, the one another writer holds is left alone, both boxes report 1 (so every
    /// consumer computes what it did before the HUD scale), the version moves once and one warning is logged. It stays down
    /// until the setting changes or either box is replaced (or appears); the next tick then captures the values both hold as
    /// their new authored scales. A missing prefab layer (no gameplay host) is not another writer: the stock box alone is
    /// scaled. Each inverse child is owned on its own: another writer's value on one is forgotten without a write, never
    /// reasserted or restored over, and left alone until the setting changes or another instance comes.</para>
    /// <para><see cref="Version"/> moves on every write and on a stand-down, so a measurement cached in either box
    /// (<see cref="HudScaleWatch"/>) knows to re-measure; <see cref="Changed"/> follows each tick that moved it. Engine-light
    /// (Transform and Vector3), so the HUD suite links it; the tick, the setting and the teardown are in
    /// HudScale.Install.cs.</para>
    /// </summary>
    internal static partial class HudScale
    {
        private static readonly HudScaleTarget Box = new HudScaleTarget();
        private static readonly HudScaleTarget Layer = new HudScaleTarget();
        private static readonly HudScaleTarget ScanGroup = new HudScaleTarget();
        private static readonly HudScaleTarget CursorNode = new HudScaleTarget();
        private static float _scale = 1f;
        // Stood down after another writer took a box, and the two boxes it saw then (the one held, else the one reported).
        private static bool _down;
        private static Transform _downBox;
        private static Transform _downLayer;

        /// <summary>The scale applied from the next tick: the setting, clamped to [0.7, 1].</summary>
        internal static float Scale => _scale;

        /// <summary>The scale the stock HUD box holds now: 1 while this holds no box, stood down included.</summary>
        internal static float StockBoxScale => Box.Scale;

        /// <summary>The scale the prefab layer holds now: 1 while this holds no layer, stood down included.</summary>
        internal static float PrefabLayerScale => Layer.Scale;

        /// <summary>
        /// Counts every <c>localScale</c> write, restores included, and at least one for a stand-down; it never moves while
        /// nothing changes.
        /// </summary>
        internal static int Version { get; private set; }

        /// <summary>
        /// Raised once after a tick, or a teardown, that moved <see cref="Version"/>. Each listener runs on its own; one that
        /// throws is logged.
        /// </summary>
        internal static event Action Changed;

        /// <summary>True while there is nothing to do: s is 1 and no instance is held.</summary>
        internal static bool Idle => _scale == 1f && !Box.Holds && !Layer.Holds && !ScanGroup.Holds && !CursorNode.Holds;

        /// <summary>Takes the setting's value; out of range clamps to [0.7, 1], and a non-number is 1.</summary>
        internal static void SetScale(float value)
        {
            float scale = float.IsNaN(value) ? HudScaleSettings.MaxScale : Mathf.Clamp(value, HudScaleSettings.MinScale, HudScaleSettings.MaxScale);
            // A setting change lifts a stand-down and takes back an instance left to another writer: the next tick captures
            // the values they hold then.
            if (scale != _scale)
            {
                Lift();
                Box.Reclaim();
                Layer.Reclaim();
                ScanGroup.Reclaim();
                CursorNode.Reclaim();
            }
            _scale = scale;
        }

        /// <summary>
        /// One tick over this frame's instances, each null when absent: the stock HUD box and the prefab layer at s, then the
        /// Scan group and the ControlTips cursor at 1/s while this holds the layer, at 1 (handed back) otherwise. Another
        /// writer's value on either box, at the s this wrote there, stands the whole HUD scale down instead.
        /// </summary>
        internal static void Frame(Transform box, Transform layer, Transform scanGroup = null, Transform cursor = null)
        {
            if (_down && (Replaces(box, _downBox) || Replaces(layer, _downLayer)))
                Lift();
            float scale = _down ? 1f : _scale;
            if (scale != 1f && (Box.TakenOverAt(scale) || Layer.TakenOverAt(scale)))
            {
                StandDown(box, layer);
                return;
            }

            int writes = Box.Apply(box, scale) + Layer.Apply(layer, scale);
            float inverse = Layer.Holds ? 1f / Layer.Scale : 1f;
            Publish(writes + ScanGroup.Apply(scanGroup, inverse) + CursorNode.Apply(cursor, inverse));
        }

        /// <summary>Writes every held instance's authored scale back and forgets it (the plugin's teardown).</summary>
        internal static void RestoreAll()
        {
            Lift();
            Publish(Box.Restore() + Layer.Restore() + ScanGroup.Restore() + CursorNode.Restore());
        }

        // Every write of this handed back where it still stands, the other writer's value left alone, one warning, and the
        // version moved even when nothing was left to hand back, since both boxes now report 1.
        private static void StandDown(Transform box, Transform layer)
        {
            _down = true;
            _downBox = Box.Holds ? Box.Instance : box;
            _downLayer = Layer.Holds ? Layer.Instance : layer;
            int writes = Box.Restore() + Layer.Restore() + ScanGroup.Restore() + CursorNode.Restore();
            Debug.LogWarning("[Y4NGZUI] HUD scale is off because another mod is setting the HUD box scale; it applies again "
                + "when the HUD Scale setting changes or the HUD is rebuilt.");
            Publish(Math.Max(writes, 1));
        }

        private static void Lift()
        {
            _down = false;
            _downBox = null;
            _downLayer = null;
        }

        // A box present now that is not the one seen at the stand-down: a new scene's, a rebuilt host's, or a first one.
        private static bool Replaces(Transform reported, Transform seen) => reported != null && !ReferenceEquals(reported, seen);

        private static void Publish(int writes)
        {
            if (writes == 0)
                return;
            Version += writes;
            Action changed = Changed;
            if (changed == null)
                return;
            foreach (Delegate listener in changed.GetInvocationList())
            {
                try { ((Action)listener)(); }
                catch (Exception exception) { Debug.LogWarning("[Y4NGZUI] HUD scale: a layout listener failed: " + exception); }
            }
        }
    }

    /// <summary>
    /// #1882 (R2b): one transform <see cref="HudScale"/> drives: the instance it wrote, that instance's authored scale and
    /// the value it last wrote there, and the instance it left to another writer.
    /// </summary>
    internal sealed class HudScaleTarget
    {
        private Transform _instance;
        private Vector3 _authored;
        private Vector3 _written;
        private float _scale = 1f;
        // The instance another writer took over; left alone until Reclaim, its destruction or another instance.
        private Transform _yielded;

        /// <summary>True while an instance this wrote is remembered.</summary>
        internal bool Holds => !ReferenceEquals(_instance, null);

        /// <summary>The scale the held instance holds; 1 while none is held.</summary>
        internal float Scale => Holds ? _scale : 1f;

        /// <summary>The held instance; null while none is held.</summary>
        internal Transform Instance => _instance;

        /// <summary>True when another writer changed the live held instance since this wrote it at <paramref name="scale"/>.</summary>
        internal bool TakenOverAt(float scale) =>
            Holds && _instance != null && _scale == scale && !Same(_instance.localScale, _written);

        /// <summary>
        /// One tick for <paramref name="transform"/> (null when absent) at <paramref name="scale"/>; returns the writes. A
        /// destroyed held instance is forgotten without a write, and so is a live one another writer has changed since this
        /// last wrote it; that one is then left alone at an unchanged scale. A live held one this still owns is restored when
        /// s is 1, or when another instance replaces it; an absent frame keeps it. At 1 a transform this does not hold is
        /// never read or written.
        /// </summary>
        internal int Apply(Transform transform, float scale)
        {
            if (Holds && _instance == null)
                _instance = null;
            if (Holds && !Same(_instance.localScale, _written))
            {
                // Another writer owns the value now. At the scale this last wrote it is left alone; a setting changed
                // since then captures the value it holds now as its new base, below.
                Transform foreign = _instance;
                float heldAt = _scale;
                Forget();
                if (scale == heldAt)
                    _yielded = foreign;
            }
            if (!ReferenceEquals(_yielded, null) && (_yielded == null || (transform != null && !ReferenceEquals(transform, _yielded))))
                _yielded = null;

            int writes = 0;
            if (Holds && (scale == 1f || (transform != null && !ReferenceEquals(transform, _instance))))
                writes += Restore();
            if (scale == 1f || transform == null || ReferenceEquals(transform, _yielded))
                return writes;

            if (!Holds)
            {
                _instance = transform;
                _authored = transform.localScale;
            }
            _scale = scale;
            _written = new Vector3(_authored.x * scale, _authored.y * scale, _authored.z);
            if (Same(transform.localScale, _written))
                return writes;
            transform.localScale = _written;
            return writes + 1;
        }

        /// <summary>
        /// Writes the authored scale back to a live held instance that still holds the value this wrote, where it differs;
        /// then forgets it, and any instance left to another writer. Returns the writes.
        /// </summary>
        internal int Restore()
        {
            Transform instance = _instance;
            Forget();
            _yielded = null;
            if (instance == null || !Same(instance.localScale, _written) || Same(_written, _authored))
                return 0;
            instance.localScale = _authored;
            return 1;
        }

        /// <summary>Takes back an instance left to another writer: its next tick captures the value it holds then.</summary>
        internal void Reclaim() => _yielded = null;

        private void Forget()
        {
            _instance = null;
            _scale = 1f;
        }

        private static bool Same(Vector3 a, Vector3 b) => a.x == b.x && a.y == b.y && a.z == b.z;
    }

    /// <summary>
    /// #1882 (R2b): a cached measurement's view of <see cref="HudScale.Version"/>: <see cref="Measured"/> when the measurement
    /// is taken, and <see cref="Stale"/> once the HUD scale wrote since. Kept in a mutable field.
    /// </summary>
    internal struct HudScaleWatch
    {
        private int _measuredAt;

        internal bool Stale => HudScale.Version != _measuredAt;

        internal void Measured() => _measuredAt = HudScale.Version;
    }
}
