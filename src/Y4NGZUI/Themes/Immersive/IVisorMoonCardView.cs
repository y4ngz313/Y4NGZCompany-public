namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// What the frame's moon card needs beyond Core's <c>IHudPlanetCardView</c>, called by <c>PlanetCardPresenter</c>
    /// beside the Core calls.
    /// </summary>
    internal interface IVisorMoonCardView
    {
        /// <summary>
        /// Called once a frame while the card is bound, with the alpha of the layer the stock card lives in (every hide
        /// term but ship transit). The card steps its motion here.
        /// </summary>
        void SetLayerAlpha(float alpha);
    }
}
