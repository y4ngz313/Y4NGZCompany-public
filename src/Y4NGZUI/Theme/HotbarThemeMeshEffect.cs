using UnityEngine;
using UnityEngine.UI;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// Re-hues the hotbar's generated vertices after its Animator has applied the
    /// selected/unselected color. This preserves the native animation and avoids
    /// fighting the Animator with recurring Graphic.color writes.
    /// </summary>
    [RequireComponent(typeof(Graphic))]
    internal sealed class HotbarThemeMeshEffect : BaseMeshEffect
    {
        private int _slotIndex = -1;
        private UIVertex _vertex;

        internal static HotbarThemeMeshEffect Ensure(Graphic graphic, int slotIndex)
        {
            if (graphic == null)
                return null;

            HotbarThemeMeshEffect effect = graphic.GetComponent<HotbarThemeMeshEffect>();
            if (effect == null)
                effect = graphic.gameObject.AddComponent<HotbarThemeMeshEffect>();
            effect._slotIndex = slotIndex;
            effect.Refresh();
            return effect;
        }

        internal void Refresh()
        {
            if (graphic != null)
                graphic.SetVerticesDirty();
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
            if (!IsActive() || vertexHelper == null || UiTheme.CurrentPreset == HudColorPreset.Default)
                return;

            bool protectedSlot = _slotIndex >= 0 && (UiTheme.EffectiveProtectedSlotResolver?.Invoke(_slotIndex) ?? false);
            Color target = protectedSlot ? UiTheme.Danger : UiTheme.Accent;
            Color.RGBToHSV(target, out float targetHue, out float targetSaturation, out _);

            int count = vertexHelper.currentVertCount;
            for (int i = 0; i < count; i++)
            {
                vertexHelper.PopulateUIVertex(ref _vertex, i);
                Color source = _vertex.color;
                if (source.a <= 0f)
                    continue;

                Color.RGBToHSV(source, out _, out _, out float sourceValue);
                Color recolored = Color.HSVToRGB(targetHue, targetSaturation, sourceValue);
                recolored.a = source.a;
                _vertex.color = recolored;
                vertexHelper.SetUIVertex(_vertex, i);
            }
        }

        private void OnThemeChanged(HudColorPreset preset)
        {
            Refresh();
        }
    }
}
