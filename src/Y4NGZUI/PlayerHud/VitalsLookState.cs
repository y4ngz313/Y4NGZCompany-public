using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (S3): the engine half of <see cref="VitalsLookState"/>. The vitals controller implements it over the
    /// stock HUD; rows use a stub.
    /// </summary>
    internal interface IVitalsLookSink
    {
        /// <summary>
        /// The stock root <paramref name="renderer"/> binds: a Vitals prefab draws the vitals on the theme canvas and
        /// claims that root (the stock player-info group) itself. Null binds nothing.
        /// </summary>
        Transform OutsideRoot(HudSurfaceRenderer renderer);
    }

    /// <summary>
    /// #1523 (S3): the vitals controller's Vitals slot, engine-free so rows run it with the real theme slot. The slot
    /// binds the stock root the current Vitals renderer draws over (<see cref="IVitalsLookSink.OutsideRoot"/>) and
    /// follows package and theme changes; a renderer that names no root binds nothing.
    /// </summary>
    internal sealed class VitalsLookState
    {
        private readonly HudSurfaceSlot _slot = new HudSurfaceSlot(HudSurface.Vitals);
        private readonly IVitalsLookSink _sink;

        internal VitalsLookState(IVitalsLookSink sink)
        {
            _sink = sink;
        }

        /// <summary>The theme's hold on the vitals; null while no renderer is attached.</summary>
        internal HudSurfaceAttachment Attachment => _slot.Attachment;

        /// <summary>Binds the root the current Vitals renderer draws over, once the stock captures exist.</summary>
        internal void Bind() => _slot.Bind(RootFor(HudThemePackages.RendererFor(HudSurface.Vitals)));

        /// <summary>
        /// #1523 (H1): a package or theme change may attach, swap or drop the Vitals renderer. A renderer on another
        /// root rebinds (the old attachment lets go first); on the same root the slot re-syncs.
        /// </summary>
        internal void SyncTheme()
        {
            Transform root = RootFor(HudThemePackages.RendererFor(HudSurface.Vitals));
            if (ReferenceEquals(root, _slot.Root))
                _slot.SyncIfChanged();
            else
                _slot.Bind(root);
        }

        /// <summary>
        /// #1523 (H1): the theme lets go of the stock root before any restore or destroy. The slot isolates a failing
        /// dispose.
        /// </summary>
        internal void ReleaseTheme() => _slot.Unbind();

        /// <summary>Tells the attachment, if any, to re-assert its stock claim.</summary>
        internal void Refresh() => _slot.Refresh();

        private Transform RootFor(HudSurfaceRenderer renderer) =>
            renderer != null ? _sink.OutsideRoot(renderer) : null;
    }
}
