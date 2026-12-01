namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The HUD light's one region over one set of ink on <see cref="ImmersiveFrame.Under"/>, as the scan lays a node's: the
    /// ink's box carried onto the glass plane at the glass's pose now, grown and snapped by <see cref="VisorScanLights"/>,
    /// and laid again only once the box leaves it. Its owner is the object it was made for; it uncovers that owner itself.
    /// Allocates nothing after construction.
    /// </summary>
    internal sealed class VisorUnderLight
    {
        private readonly VisorScanLights _lights = new VisorScanLights(1);
        private readonly object _owner;
        private VisorHudLight _light;

        internal VisorUnderLight(object owner) => _owner = owner;

        /// <summary>Takes <paramref name="light"/> (null for none); a different light first loses this region.</summary>
        internal void Use(VisorHudLight light)
        {
            if (!ReferenceEquals(light, _light))
                Clear();
            _light = light;
        }

        /// <summary>
        /// Covers the ink's box on Under, frame px, through the UI camera <paramref name="ui"/>; a box the glass cannot carry
        /// or no light should cover takes the region away. Nothing without a light.
        /// </summary>
        internal void Cover(UnityEngine.Camera ui, float left, float top, float right, float bottom)
        {
            if (_light == null)
                return;

            if (VisorUnderProjection.Glass(ui, out VisorPlaneMap toUnder))
            {
                toUnder.Inverse().MapBox(left, top, right, bottom, out left, out top, out right, out bottom);
                if (_lights.Want(0, left, top, right, bottom))
                {
                    if (_lights.Decide() > 0)
                    {
                        _lights.Box(0, out left, out top, out right, out bottom);
                        _light.Cover(_owner, left, top, right, bottom, true);
                    }

                    return;
                }
            }

            Clear();
        }

        /// <summary>Takes the region away; the light itself may be gone already.</summary>
        internal void Clear()
        {
            if (_lights.Drop(0) && _light != null)
                _light.Uncover(_owner);
            _lights.Forget();
        }
    }
}
