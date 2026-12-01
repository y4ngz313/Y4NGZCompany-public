using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// Draws the hotbar's slot frames in their role inks by rewriting the generated vertices after the
    /// Animator has applied the selected/unselected color. This preserves the native animation and avoids
    /// fighting the Animator with recurring Graphic.color writes. #1882 (R4): the stock value maps to the
    /// role (<see cref="StockRoleInk.HotbarFrame"/>): an unselected frame is the Dim RGB, a selected one the
    /// Secondary, the protected slot Danger; every vertex keeps its alpha. Inert under the Default preset.
    ///
    /// <para>#1882 (C2): a copy of the effect (another mod <c>Instantiate</c>s a slot frame) is not ours: it
    /// takes itself off in Awake, passes the stock vertices through until then and is never adopted by
    /// <see cref="Ensure"/> (<see cref="StockInkCopyGuard"/>).</para>
    /// </summary>
    [RequireComponent(typeof(Graphic))]
    internal sealed class HotbarThemeMeshEffect : BaseMeshEffect
    {
        // True only inside Ensure's AddComponent: on an active object Awake runs there, before _original is set.
        private static bool _attaching;
        private static readonly List<HotbarThemeMeshEffect> Scratch = new List<HotbarThemeMeshEffect>();

        // Private and not serialized on purpose: Unity's Instantiate copies serialized data only, so this is
        // false on every copy another mod clones with the slot frame (StockInkCopyGuard).
        private bool _original;
        private int _slotIndex = -1;
        private UIVertex _vertex;

        internal static HotbarThemeMeshEffect Ensure(Graphic graphic, int slotIndex)
        {
            if (graphic == null)
                return null;

            // Never adopt an Instantiate copy: it is disabled and destroyed (deferred; DestroyImmediate is not
            // safe while the graphic may be rebuilding) and ours attached beside it. A stripped original whose
            // destroy is still pending is finished now.
            HotbarThemeMeshEffect effect = null;
            graphic.GetComponents(Scratch);
            for (int i = 0; i < Scratch.Count; i++)
            {
                HotbarThemeMeshEffect found = Scratch[i];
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
                _attaching = true;
                try
                {
                    effect = graphic.gameObject.AddComponent<HotbarThemeMeshEffect>();
                }
                finally
                {
                    _attaching = false;
                }

                effect._original = true;
            }
            effect._slotIndex = slotIndex;
            effect.Refresh();
            return effect;
        }

        // HotbarThemeTargets' attach step.
        internal static void Attach(Graphic graphic, int slotIndex)
        {
            Ensure(graphic, slotIndex);
        }

        /// <summary>
        /// #1523 (D6): HotbarThemeTargets' strip step. Item artwork never carries the frame ink;
        /// one an earlier pass attached is disabled at once (its OnDisable re-dirties the mesh, so
        /// the icon redraws stock this frame) and destroyed. #1882 (R4): also how a frame another
        /// owner draws gives the ink back.
        /// </summary>
        internal static void Strip(Graphic graphic)
        {
            if (graphic == null)
                return;

            // Every effect on the graphic: ours and any copy another mod cloned onto it.
            graphic.GetComponents(Scratch);
            for (int i = 0; i < Scratch.Count; i++)
            {
                Scratch[i].enabled = false;
                Destroy(Scratch[i]);
            }

            Scratch.Clear();
        }

        internal void Refresh()
        {
            if (graphic != null)
                graphic.SetVerticesDirty();
        }

        // An original runs Awake inside Ensure's AddComponent (active object) or on its first activation
        // (_original already set); anything else is an Instantiate copy: it takes itself off the clone, which
        // redraws in its own stock colors. Disabled here, before OnEnable, so it never subscribes to the theme.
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

        public override void OnEnable()
        {
            base.OnEnable();
            UiTheme.ThemeChanged += OnThemeChanged;
            Refresh();
        }

        public override void OnDisable()
        {
            UiTheme.ThemeChanged -= OnThemeChanged;
            base.OnDisable();
        }

        public override void ModifyMesh(VertexHelper vertexHelper)
        {
            if (!StockInkCopyGuard.Recolors(_original) || !IsActive() || vertexHelper == null
                || !StockRoleInk.TryPalette(UiTheme.CurrentPreset, out UiPalette palette))
                return;

            bool protectedSlot = _slotIndex >= 0 && (UiTheme.EffectiveProtectedSlotResolver?.Invoke(_slotIndex) ?? false);
            int count = vertexHelper.currentVertCount;
            for (int i = 0; i < count; i++)
            {
                vertexHelper.PopulateUIVertex(ref _vertex, i);
                Color source = _vertex.color;
                if (source.a <= 0f)
                    continue;

                _vertex.color = StockRoleInk.HotbarFrame(source, palette, protectedSlot);
                vertexHelper.SetUIVertex(_vertex, i);
            }
        }

        private void OnThemeChanged(HudColorPreset preset)
        {
            Refresh();
        }
    }
}
