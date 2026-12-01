using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R4): draws a stock Image whose color a vanilla Animator rewrites every frame (the battery icon,
    /// the scan rings and boxes) in its role ink, by rewriting the generated vertices after the Animator has
    /// written the stock color. <see cref="ModifyMesh"/> runs only when the graphic rebuilds, which those
    /// Animators already cause every frame they play; there is no Update and no color write. The mapping is
    /// <see cref="StockRoleInk"/>'s and every vertex keeps its alpha.
    ///
    /// <para>The switch to the Default preset strips it (<see cref="StripAll"/>), so the graphic redraws stock
    /// at once, and the next tinting preset's HUD pass attaches it again; between two tinting presets it stays
    /// and <see cref="RefreshAll"/> queues the redraw. <c>VanillaUiThemePolish</c> attaches it only to a graphic
    /// no other owner draws (and releases it from one another owner took), as
    /// <see cref="StockRoleInk.AttachStep"/> decides. A rebuild under the Default preset passes the stock
    /// vertices through unchanged.</para>
    ///
    /// <para>#1882 (C2): a copy of the effect (another mod <c>Instantiate</c>s the stock graphic, as a cloned
    /// scan node) is not ours, and its private role fields are default. It takes itself off in Awake, passes
    /// the stock vertices through until then and is never adopted by <see cref="Ensure"/>
    /// (<see cref="StockInkCopyGuard"/>).</para>
    /// </summary>
    [RequireComponent(typeof(Graphic))]
    internal sealed class StockRoleMeshEffect : BaseMeshEffect
    {
        internal enum Target
        {
            /// <summary><c>HUDManager.batteryIcon</c>: Secondary, Warning while vanilla blinks it.</summary>
            BatteryIcon,

            /// <summary>A scan node's ring (<c>Circle/Outer</c>, <c>Circle/Inner</c>).</summary>
            ScanRing,

            /// <summary>A scan node's text box (<c>Text/HeaderTextBox</c>, <c>Text/SubTextBox</c>).</summary>
            ScanBox,
        }

        // Every effect attached, for RefreshAll and StripAll, and the instance ids of the graphics carrying
        // one, so the recolor's color writes skip them with a lookup rather than a GetComponent each.
        private static readonly List<StockRoleMeshEffect> Attached = new List<StockRoleMeshEffect>();
        private static readonly HashSet<int> Carriers = new HashSet<int>();

        // True only inside Ensure's AddComponent: on an active object Awake runs there, before _original is set.
        private static bool _attaching;
        private static readonly List<StockRoleMeshEffect> Scratch = new List<StockRoleMeshEffect>();

        // Private and not serialized on purpose: Unity's Instantiate copies serialized data only, so this is
        // false on every copy another mod clones with the stock graphic (StockInkCopyGuard).
        private bool _original;
        private Target _target;
        private Image _batteryMeter;
        private int _graphicId;
        private UIVertex _vertex;

        /// <summary>True when <paramref name="graphic"/> carries a role mesh ink.</summary>
        internal static bool Carries(Graphic graphic) => graphic != null && Carriers.Contains(graphic.GetInstanceID());

        /// <summary>
        /// Attaches the ink to <paramref name="graphic"/> (idempotent) and queues a rebuild.
        /// <paramref name="batteryMeter"/> is the meter whose fill says when the battery icon is low.
        /// </summary>
        internal static void Ensure(Graphic graphic, Target target, Image batteryMeter)
        {
            if (graphic == null)
                return;

            // Never adopt an Instantiate copy (its private state is default): it is disabled and destroyed
            // (deferred; DestroyImmediate is not safe while the graphic may be rebuilding) and ours attached
            // beside it. A released original whose destroy is still pending is finished now.
            StockRoleMeshEffect effect = null;
            graphic.GetComponents(Scratch);
            for (int i = 0; i < Scratch.Count; i++)
            {
                StockRoleMeshEffect found = Scratch[i];
                switch (StockInkCopyGuard.StepFor(found._original, found.enabled))
                {
                    case StockInkCopyGuard.ExistingStep.Keep:
                        effect = found;
                        break;
                    case StockInkCopyGuard.ExistingStep.DestroyNow:
                        DestroyImmediate(found);
                        break;
                    default:
                        found.enabled = false;
                        Destroy(found);
                        break;
                }
            }

            Scratch.Clear();

            if (effect == null)
            {
                // A HUD torn down with its scene leaves effects that never woke behind; drop them as new ones come.
                Sweep(false);
                _attaching = true;
                try
                {
                    effect = graphic.gameObject.AddComponent<StockRoleMeshEffect>();
                }
                finally
                {
                    _attaching = false;
                }

                effect._original = true;
                effect._graphicId = graphic.GetInstanceID();
                Attached.Add(effect);
                Carriers.Add(effect._graphicId);
            }
            else if (effect._target == target && effect._batteryMeter == batteryMeter)
            {
                return;
            }

            effect._target = target;
            effect._batteryMeter = batteryMeter;
            effect.Refresh();
        }

        /// <summary>
        /// Takes the ink off <paramref name="graphic"/>: disabled at once (its OnDisable re-dirties the mesh,
        /// so the graphic redraws stock this frame) and destroyed.
        /// </summary>
        internal static void Strip(Graphic graphic)
        {
            if (graphic == null)
                return;

            // Every effect on the graphic: ours is released, a copy another mod cloned onto it is destroyed too.
            graphic.GetComponents(Scratch);
            for (int i = 0; i < Scratch.Count; i++)
            {
                StockRoleMeshEffect found = Scratch[i];
                if (found._original)
                {
                    Release(found);
                }
                else
                {
                    found.enabled = false;
                    Destroy(found);
                }
            }

            Scratch.Clear();
        }

        /// <summary>Queues a rebuild of every attached ink, so each redraws in the current preset.</summary>
        internal static void RefreshAll() => Sweep(true);

        // Forgets every destroyed effect (one destroyed with its HUD without ever waking has no OnDestroy)
        // and, when asked, queues a rebuild of each live one.
        private static void Sweep(bool refresh)
        {
            for (int i = Attached.Count - 1; i >= 0; i--)
            {
                StockRoleMeshEffect effect = Attached[i];
                if (effect == null)
                {
                    Carriers.Remove(effect._graphicId);
                    Attached.RemoveAt(i);
                }
                else if (refresh)
                {
                    effect.Refresh();
                }
            }
        }

        /// <summary>
        /// Takes every ink off: the switch to the Default preset and plugin teardown. Each is disabled at once
        /// (its OnDisable re-dirties the mesh, so the graphic redraws stock this frame) and destroyed; an
        /// <see cref="Ensure"/> later in the same frame finishes that destroy before it attaches afresh.
        /// </summary>
        internal static void StripAll()
        {
            for (int i = Attached.Count - 1; i >= 0; i--)
            {
                StockRoleMeshEffect effect = Attached[i];
                if (effect != null)
                {
                    effect.enabled = false;
                    Destroy(effect);
                }
            }

            Attached.Clear();
            Carriers.Clear();
        }

        private static void Release(StockRoleMeshEffect effect)
        {
            Attached.Remove(effect);
            Carriers.Remove(effect._graphicId);
            effect.enabled = false;
            Destroy(effect);
        }

        private void Refresh()
        {
            if (isActiveAndEnabled && graphic != null)
                graphic.SetVerticesDirty();
        }

        // An original runs Awake inside Ensure's AddComponent (active object) or on its first activation
        // (_original already set); anything else is an Instantiate copy: it takes itself off the clone, which
        // redraws in its own stock colors.
        public override void Awake()
        {
            base.Awake();
            if (!StockInkCopyGuard.IsCopy(_attaching, _original))
                return;

            enabled = false;
            if (graphic != null)
                graphic.SetVerticesDirty();
            Destroy(this);
        }

        public override void OnDestroy()
        {
            Attached.Remove(this);
            Carriers.Remove(_graphicId);
            base.OnDestroy();
        }

        public override void ModifyMesh(VertexHelper vertexHelper)
        {
            if (!StockInkCopyGuard.Recolors(_original) || !IsActive() || vertexHelper == null
                || !StockRoleInk.TryPalette(UiTheme.CurrentPreset, out UiPalette palette))
                return;
            // #1523: a third-party Scan owner's objects are never preset-tinted, nor ones inked before it took Scan.
            if (_target != Target.BatteryIcon && !StockScanTintGate.MayTint)
                return;

            bool low = _target == Target.BatteryIcon && _batteryMeter != null
                && StockRoleInk.BatteryLow(_batteryMeter.fillAmount);
            // Only the graphic's own vertices carry the Animator's stock color; a Shadow or Outline before this
            // effect adds vertices in its own effect color, which are left alone.
            Color32 own = graphic.color;
            Color32 lastStock = default;
            Color32 lastInk = default;
            bool cached = false;

            int count = vertexHelper.currentVertCount;
            for (int i = 0; i < count; i++)
            {
                vertexHelper.PopulateUIVertex(ref _vertex, i);
                Color32 stock = _vertex.color;
                if (stock.r != own.r || stock.g != own.g || stock.b != own.b)
                    continue;

                if (!cached || stock.a != lastStock.a)
                {
                    lastStock = stock;
                    lastInk = Ink(stock, palette, low);
                    cached = true;
                }

                _vertex.color = lastInk;
                vertexHelper.SetUIVertex(_vertex, i);
            }
        }

        private Color32 Ink(Color stock, in UiPalette palette, bool low)
        {
            switch (_target)
            {
                case Target.BatteryIcon:
                    return StockRoleInk.BatteryIcon(stock, palette, low);
                case Target.ScanBox:
                    return StockRoleInk.Scan(stock, StockRoleInk.ScanPart.Box, palette);
                default:
                    return StockRoleInk.Scan(stock, StockRoleInk.ScanPart.Ring, palette);
            }
        }
    }
}
