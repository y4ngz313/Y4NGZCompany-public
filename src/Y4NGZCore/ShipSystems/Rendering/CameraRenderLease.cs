using System;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Y4NGZCompany.ShipSystems.Rendering
{
    /// <summary>
    /// One effect's hold on a camera, granted by <see cref="CameraRenderProfile"/>. A settings lease
    /// holds one HDRP frame-setting bit at a value; an overlay lease writes nothing and only records
    /// that an effect is composited over the camera's output, so a feed-health guard can see it start
    /// and revoke it. <see cref="Dispose"/> is idempotent.
    /// </summary>
    internal sealed class CameraRenderLease : IDisposable
    {
        internal CameraRenderLease(Camera camera, string effect, bool isOverlay, FrameSettingsField field, bool enabled)
        {
            Camera = camera;
            Effect = effect ?? string.Empty;
            IsOverlay = isOverlay;
            Field = field;
            Enabled = enabled;
            StartFrame = Time.frameCount;
            IsActive = true;
        }

        internal Camera Camera { get; }

        /// <summary>The effect's name, used in diagnostics and as the overlay suppression key.</summary>
        internal string Effect { get; }

        internal bool IsOverlay { get; }

        /// <summary>The held frame setting; meaningless on an overlay lease.</summary>
        internal FrameSettingsField Field { get; }

        /// <summary>The value the lease holds <see cref="Field"/> at; meaningless on an overlay lease.</summary>
        internal bool Enabled { get; }

        /// <summary><see cref="Time.frameCount"/> when the lease was granted.</summary>
        internal int StartFrame { get; }

        /// <summary>False once disposed, revoked, or the camera is gone.</summary>
        internal bool IsActive { get; private set; }

        /// <summary>True when a guard ended the lease rather than its owner.</summary>
        internal bool IsRevoked { get; private set; }

        public void Dispose()
        {
            CameraRenderProfile.End(this);
        }

        internal void MarkEnded(bool revoked)
        {
            IsActive = false;
            if (revoked)
                IsRevoked = true;
        }
    }
}
