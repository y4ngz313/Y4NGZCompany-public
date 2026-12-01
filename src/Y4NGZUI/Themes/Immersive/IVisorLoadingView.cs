namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// What the frame's loading text needs beyond Core's <c>IHudLoadingView</c>, called by <c>LoadingScreenPresenter</c> beside
    /// the Core calls.
    /// </summary>
    internal interface IVisorLoadingView
    {
        /// <summary>
        /// Called once a frame while the view is drawn, its hide countdown included, with 1, or 0 while the gameplay gate
        /// hides the loading text (<c>LoadingScreenPresenter.Hides</c>: never a Hide HUD setting or the insanity HUD
        /// dropout); the last call is 0 when the countdown ends. The text steps its fade here.
        /// </summary>
        void SetLayerAlpha(float alpha);
    }
}
