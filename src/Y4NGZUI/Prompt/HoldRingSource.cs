namespace Y4NGZUI
{
    /// <summary>
    /// Reads the current HUD image on every late tick, including direct vanilla writes. The fill's enabled state is not
    /// read here: the theme claim disables the stock graphic itself (#1523), so
    /// <see cref="PromptStockPresentation.HoldSourceAlpha"/> folds it into <c>sourceAlpha</c>.
    /// </summary>
    internal static class HoldRingSource
    {
        internal static HoldRingSample Sample(HUDManager hud, bool owned, bool visible, float sourceAlpha)
        {
            var source = hud != null ? hud.holdInteractionFillAmount : null;
            return HoldRingPolicy.Sample(owned, visible,
                source != null && source.gameObject.activeInHierarchy,
                hud != null ? hud.holdFillAmount : 0f,
                source != null ? source.fillAmount : 0f,
                sourceAlpha);
        }
    }
}
