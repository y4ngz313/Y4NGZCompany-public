using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// #1789 (W5-A): what every visor post-process stage gets for one frame of the local gameplay camera. Built by
    /// <see cref="VisorPostFxPass"/> after the inactive early-out, passed by <c>in</c>.
    /// </summary>
    internal readonly struct VisorFrameInfo
    {
        internal VisorFrameInfo(
            int width,
            int height,
            float deltaTime,
            float gravityX,
            float gravityY,
            float lookUpDot,
            bool sprinting,
            Texture rimMask,
            Texture rainHeight,
            float helmetOffsetU = 0f,
            float helmetOffsetV = 0f,
            float helmetScale = 1f,
            float rainWetness = 0f,
            float rigOffsetX = 0f,
            float rigOffsetY = 0f,
            float rigRoll = 0f)
        {
            Width = width;
            Height = height;
            Aspect = height > 0 ? (float)width / height : 1f;
            DeltaTime = deltaTime;
            GravityX = gravityX;
            GravityY = gravityY;
            LookUpDot = lookUpDot;
            Sprinting = sprinting;
            RimMask = rimMask;
            RainHeight = rainHeight;
            HelmetOffsetU = helmetOffsetU;
            HelmetOffsetV = helmetOffsetV;
            HelmetScale = helmetScale;
            RainWetness = rainWetness;
            RigOffsetX = rigOffsetX;
            RigOffsetY = rigOffsetY;
            RigRoll = rigRoll;
        }

        /// <summary>The camera's actual pixel width (<c>hdCamera.actualWidth</c>), the size of every stage source.</summary>
        internal readonly int Width;

        /// <summary>The camera's actual pixel height (<c>hdCamera.actualHeight</c>).</summary>
        internal readonly int Height;

        /// <summary><see cref="Width"/> / <see cref="Height"/>; 1 for a zero height.</summary>
        internal readonly float Aspect;

        /// <summary><c>Time.deltaTime</c> of this frame.</summary>
        internal readonly float DeltaTime;

        /// <summary>Screen-space down from <see cref="VisorGravityModel"/> (+x right, +y up), a unit vector.</summary>
        internal readonly float GravityX;

        /// <summary>See <see cref="GravityX"/>.</summary>
        internal readonly float GravityY;

        /// <summary><c>Vector3.Dot(view.forward, Vector3.up)</c>: 1 looking straight up, -1 straight down.</summary>
        internal readonly float LookUpDot;

        /// <summary>The local player's <c>isSprinting</c>.</summary>
        internal readonly bool Sprinting;

        /// <summary>
        /// The helmet rim, never null: the half-size R8 mask with the rim in red (1 on the helmet), drawn from the helmet
        /// renderers' silhouette or the shipped <c>helmet/rim-mask</c> texture's alpha (<see cref="VisorRimMaskPass.Source"/>
        /// is for the probe), or black. Fixed size, UV scale (1, 1). Stages multiply their output by (1 - rim.r).
        /// </summary>
        internal readonly Texture RimMask;

        /// <summary>The rain height map <see cref="VisorPostFxHost.RainHeight"/>, black while nothing publishes one. Never null.</summary>
        internal readonly Texture RainHeight;

        /// <summary>
        /// R6-F: where the glass sits on screen this frame in the helmet's rest pose, the u offset of
        /// <c>VisorHelmetSpaceModel</c>: a feature at helmet UV h shows at screen UV 0.5 + offset + (h - 0.5) *
        /// <see cref="HelmetScale"/> before the helmet rig's sway. The helmet's own offset (negative while the lagging
        /// helmet trails a turn to the right, 0 at rest and whenever the helmet is unknown) without the sway, which the
        /// composites add through <c>_Y4HelmetRig</c> (<see cref="VisorPostFxHost.BuildFrameInfo"/>).
        /// </summary>
        internal readonly float HelmetOffsetU;

        /// <summary>See <see cref="HelmetOffsetU"/>, v up: the helmet's part is negative while it trails a look up.</summary>
        internal readonly float HelmetOffsetV;

        /// <summary>
        /// R6-F: the helmet's on-screen scale from the camera's field of view, 1 at the rest FOV, below 1 for a wider FOV.
        /// 1 (never 0) whenever the helmet is unknown, so the constructor's default is 1; a <c>default</c> struct is never used.
        /// </summary>
        internal readonly float HelmetScale;

        /// <summary>
        /// R6-R (#1882): the glass wetness <see cref="VisorPostFxHost.RainWetness"/>: wetness x (1 - drying), 0..1; 0 when
        /// nothing is published. Like <see cref="RainHeight"/> it is one frame stale for the stages after Rain: this info is
        /// built before any stage prepares.
        /// </summary>
        internal readonly float RainWetness;

        /// <summary>
        /// The helmet rig's sway this frame (<see cref="HelmetRig.OffsetHeights"/>: frame heights, +x right, +y up), which
        /// the composites add with <see cref="RigRoll"/> through <c>_Y4HelmetRig</c> (<c>VisorRigHelmetUv</c>) and which
        /// <see cref="HelmetOffsetU"/> leaves out: a stage placing something at a screen point takes both off to find the
        /// helmet's rest pose there. 0 at rest.
        /// </summary>
        internal readonly float RigOffsetX;

        /// <summary>See <see cref="RigOffsetX"/>, y up.</summary>
        internal readonly float RigOffsetY;

        /// <summary>
        /// The helmet rig's roll about the frame centre this frame (<see cref="HelmetRig.RollRadians"/>), radians,
        /// counter-clockwise; 0 at rest.
        /// </summary>
        internal readonly float RigRoll;
    }
}
