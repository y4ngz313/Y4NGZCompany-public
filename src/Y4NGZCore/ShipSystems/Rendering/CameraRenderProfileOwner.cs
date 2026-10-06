using UnityEngine;

namespace Y4NGZCompany.ShipSystems.Rendering
{
    /// <summary>
    /// Ties <see cref="CameraRenderProfile"/>'s registry entry for a camera to the camera's lifetime:
    /// when the camera's GameObject is destroyed the entry and its leases go with it, and nothing is
    /// written to the dying camera. Added on first registration and reused afterwards.
    /// </summary>
    [DisallowMultipleComponent]
    internal sealed class CameraRenderProfileOwner : MonoBehaviour
    {
        internal CameraRenderProfile.CameraState State;

        private void OnDestroy()
        {
            CameraRenderProfile.Forget(this);
        }
    }
}
