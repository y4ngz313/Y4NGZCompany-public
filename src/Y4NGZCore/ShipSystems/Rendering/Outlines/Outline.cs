using UnityEngine;

namespace Y4NGZCompany.ShipSystems.Rendering.Outlines
{
    [RequireComponent(typeof(Renderer))]
    public sealed class Outline : MonoBehaviour
    {
        private Material[] _sharedMaterials;

        public Renderer Renderer { get; private set; }
        public SpriteRenderer SpriteRenderer { get; private set; }
        public SkinnedMeshRenderer SkinnedMeshRenderer { get; private set; }
        public MeshFilter MeshFilter { get; private set; }

        /// <summary>The outline channel: 0 Red, 1 Green, 2 Blue (<see cref="OutlineHaloStyle.ChannelColor"/>).</summary>
        public int color;

        /// <summary>
        /// Scales this renderer's near and far halo band alphas, clamped to 0 to 1.
        /// 0 draws nothing; 1 uses the full band alphas, including the hidden-part factor.
        /// Its owner writes the pop-in and fade envelope here.
        /// </summary>
        public float opacity = 1f;

        internal bool Highlighted;

        public Material[] SharedMaterials
        {
            get
            {
                if (_sharedMaterials == null && Renderer != null)
                    _sharedMaterials = Renderer.sharedMaterials;

                return _sharedMaterials ?? new Material[0];
            }
        }

        private void Awake()
        {
            Renderer = GetComponent<Renderer>();
            SkinnedMeshRenderer = GetComponent<SkinnedMeshRenderer>();
            SpriteRenderer = GetComponent<SpriteRenderer>();
            MeshFilter = GetComponent<MeshFilter>();
        }

        private void OnEnable()
        {
            OutlineEffect.RegisterOutline(this);
        }

        private void OnDisable()
        {
            OutlineEffect.UnregisterOutline(this);
        }
    }
}
