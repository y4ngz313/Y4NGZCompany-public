using System;
using UnityEngine;
using UnityEngine.UI;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// One graphic of the menu canvas in <see cref="VisorMenuBend"/>'s piece table: the graphic, its transform and renderer cached at
    /// adoption, its mask chain, the mesh effect or text hook that bends it, whether it sits under the panel (the raycaster's filter),
    /// and what it was last bent with: the matrix into canvas px, the clip and the map version (<see cref="VisorMenuBendPiece.BentMap"/>).
    /// Those three are the movers' guard and what the Unity check's shadow compare reads after each tick.
    /// </summary>
    internal sealed class VisorMenuBendRecord : VisorMenuBendPiece
    {
        internal readonly Graphic Graphic;
        internal readonly Transform Transform;
        internal readonly CanvasRenderer Renderer;

        /// <summary>The graphic as a maskable one; null for a graphic no mask clips.</summary>
        internal readonly MaskableGraphic Maskable;

        internal VisorMenuBendMesh Effect;
        internal VisorMenuBendText Text;

        /// <summary>Under the menu's Panel, found with its chain.</summary>
        internal bool UnderPanel;

        private RectMask2D[] _masks;

        internal VisorMenuBendRecord(int id, VisorMenuBendPieceKind kind, Graphic graphic)
            : base(id, kind)
        {
            Graphic = graphic;
            Transform = graphic.transform;
            Renderer = graphic.canvasRenderer;
            Maskable = graphic as MaskableGraphic;
        }

        /// <summary>The matrix from its local space into canvas px it was last bent with.</summary>
        internal Matrix4x4 BentMatrix { get; private set; }

        /// <summary>The flat clip it was last bent with.</summary>
        internal VisorMenuClip BentClip { get; private set; }

        /// <summary>The masks of its chain, nearest first, [0, <see cref="MaskCount"/>).</summary>
        internal int MaskCount { get; private set; }

        internal RectMask2D Mask(int index) => _masks[index];

        internal void ClearMasks() => MaskCount = 0;

        internal void AddMask(RectMask2D mask)
        {
            if (_masks == null)
                _masks = new RectMask2D[4];
            else if (MaskCount == _masks.Length)
                Array.Resize(ref _masks, MaskCount * 2);
            _masks[MaskCount++] = mask;
        }

        /// <summary>Its cutter or text hook drew it bent with <paramref name="matrix"/>, <paramref name="clip"/> and <paramref name="mapVersion"/>.</summary>
        internal void Stamp(Matrix4x4 matrix, in VisorMenuClip clip, int mapVersion)
        {
            BentMatrix = matrix;
            BentClip = clip;
            Stamp(mapVersion);
        }
    }
}
