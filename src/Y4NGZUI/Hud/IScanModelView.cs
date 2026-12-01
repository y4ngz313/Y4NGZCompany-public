namespace Y4NGZUI
{
    /// <summary>
    /// A theme attachment that draws every slot of the scan from the mirrored model itself: <see cref="ScanOverlay"/> hides
    /// its own labels and total and hands it the model once a frame, and the controller conceals every pooled element.
    /// </summary>
    internal interface IScanModelView
    {
        /// <summary>The frame's mirrored scan, its change flags left for the overlay's own labels.</summary>
        void Present(ScanViewModel model);
    }
}
