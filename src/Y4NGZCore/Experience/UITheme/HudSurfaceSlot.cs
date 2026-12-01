using System;
using UnityEngine;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// One consumer view's binding to the active theme's renderer for one <see cref="HudSurface"/>,
    /// so every consumer shares one attach and dispose lifecycle (#1523).
    ///
    /// <para><b>Use.</b> <see cref="Bind"/> the view's root when it is built, call
    /// <see cref="SyncIfChanged"/> from the view's update (or <see cref="Sync"/> from a
    /// <see cref="HudThemePackages.Changed"/> handler), <see cref="Refresh"/> after changing the view's
    /// content or structure, and <see cref="Unbind"/> before tearing the view down. While
    /// <see cref="IsThemed"/> is false the consumer draws its own vanilla view.</para>
    ///
    /// <para><b>Destroyed roots.</b> <see cref="Bind"/> compares roots with <c>(object)root == null</c> and
    /// by reference. A root destroyed while bound (for example with its parent on a scene change) is
    /// caught by one Unity null check in <see cref="Sync"/>, <see cref="SyncIfChanged"/> and
    /// <see cref="Refresh"/>: the slot disposes the attachment, forgets the root and attaches nothing
    /// until the next <see cref="Bind"/>. A consumer still unbinds a root it destroys itself, so the
    /// attachment restores the view while it exists. Off-engine harnesses bind a stub
    /// <see cref="Transform"/>, since Unity's null check needs the engine.</para>
    ///
    /// <para>A throwing <see cref="HudSurfaceRenderer.Attach"/> leaves the slot unthemed, and a throwing
    /// <see cref="HudSurfaceAttachment.Dispose"/> or <see cref="HudSurfaceAttachment.Refresh"/> is isolated;
    /// each logs one warning. Main-thread API like <see cref="HudThemePackages"/>.</para>
    /// </summary>
    public sealed class HudSurfaceSlot
    {
        private int _version;

        /// <summary>Creates an unbound slot for <paramref name="surface"/>.</summary>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="surface"/> is not a defined surface.</exception>
        public HudSurfaceSlot(HudSurface surface)
        {
            if ((uint)surface >= HudSurfaces.Count)
                throw new ArgumentOutOfRangeException(nameof(surface), surface, "Not a defined HUD surface.");

            Surface = surface;
            // One behind the registry, so the first SyncIfChanged always resolves.
            _version = unchecked(HudThemePackages.Version - 1);
        }

        /// <summary>The surface this slot resolves.</summary>
        public HudSurface Surface { get; }

        /// <summary>The bound view root; null while unbound.</summary>
        public Transform Root { get; private set; }

        /// <summary>
        /// The renderer this slot resolved at its last <see cref="Bind"/> or <see cref="Sync"/>; null after
        /// <see cref="Unbind"/>. A <see cref="Sync"/> is due while it differs from
        /// <see cref="HudThemePackages.RendererFor"/>, so a consumer whose views nest can release an inner
        /// view before the outer one changes.
        /// </summary>
        public HudSurfaceRenderer Renderer { get; private set; }

        /// <summary>The theme's hold on the view; null means the consumer draws vanilla.</summary>
        public HudSurfaceAttachment Attachment { get; private set; }

        /// <summary>True while a theme renderer is attached to the view.</summary>
        public bool IsThemed => Attachment != null;

        /// <summary>
        /// The consumer's data source for the view (#1523 S8); null while it has none. It belongs to the
        /// consumer: <see cref="Unbind"/> and <see cref="Bind"/> keep it, and every attachment this slot makes
        /// receives it through <see cref="HudSurfaceAttachment.BindSource"/> right after attaching.
        /// </summary>
        public IHudSurfaceSource Source { get; private set; }

        /// <summary>
        /// Sets <see cref="Source"/> and hands it, null included, to the live attachment, if any, on every
        /// call. A throwing <see cref="HudSurfaceAttachment.BindSource"/> is isolated and logs one warning.
        /// </summary>
        public void SetSource(IHudSurfaceSource source)
        {
            Source = source;
            HudSurfaceAttachment attachment = Attachment;
            if (attachment != null)
                BindSource(attachment, source);
        }

        /// <summary>
        /// Binds the view rooted at <paramref name="root"/>. A null root unbinds and the same root does
        /// nothing. A new root disposes the old attachment, then attaches the surface's current
        /// renderer, if any, to the new root.
        /// </summary>
        public void Bind(Transform root)
        {
            if ((object)root == null)
            {
                Unbind();
                return;
            }
            if (ReferenceEquals(root, Root))
                return;

            Detach();
            Root = root;
            _version = HudThemePackages.Version;
            Renderer = HudThemePackages.RendererFor(Surface);
            AttachRenderer();
        }

        /// <summary>
        /// Re-resolves the surface's renderer. When it is a different instance from the one this slot
        /// attached, disposes the old attachment and attaches the new renderer, if any, to the bound
        /// root. A destroyed root is released and forgotten instead. Returns whether
        /// <see cref="Attachment"/> changed.
        /// </summary>
        public bool Sync()
        {
            _version = HudThemePackages.Version;
            HudSurfaceAttachment previous = Attachment;
            if (ReleaseDestroyedRoot())
                return previous != null;

            HudSurfaceRenderer renderer = HudThemePackages.RendererFor(Surface);
            if (ReferenceEquals(renderer, Renderer))
                return false;

            Detach();
            Renderer = renderer;
            if ((object)Root != null)
                AttachRenderer();
            return !ReferenceEquals(previous, Attachment);
        }

        /// <summary>
        /// <see cref="Sync"/> only when <see cref="HudThemePackages.Version"/> moved since this slot last
        /// resolved or its root was destroyed: one int compare and one null check otherwise, safe to call
        /// every frame.
        /// </summary>
        public bool SyncIfChanged()
        {
            return (HudThemePackages.Version != _version || RootDestroyed) && Sync();
        }

        /// <summary>
        /// Tells the attachment, if any, that the consumer changed its view's content or structure. A
        /// destroyed root is released and forgotten instead.
        /// </summary>
        public void Refresh()
        {
            HudSurfaceAttachment attachment = Attachment;
            if (ReleaseDestroyedRoot() || attachment == null)
                return;
            try
            {
                attachment.Refresh();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Y4NGZCore] HUD theme attachment for {Surface} failed to refresh: {ex.Message}");
            }
        }

        /// <summary>Disposes the attachment, restoring the consumer's vanilla view, and forgets the root.</summary>
        public void Unbind()
        {
            Detach();
            Renderer = null;
            Root = null;
        }

        // Bound, but Unity reports the root destroyed: the only overloaded-equality check on the root.
        private bool RootDestroyed => (object)Root != null && Root == null;

        // Releases a destroyed root's attachment and forgets the root; false while the root lives.
        private bool ReleaseDestroyedRoot()
        {
            if (!RootDestroyed)
                return false;
            Unbind();
            return true;
        }

        private void AttachRenderer()
        {
            if (Renderer == null)
                return;
            try
            {
                Attachment = Renderer.Attach(Root);
            }
            catch (Exception ex)
            {
                Attachment = null;
                Debug.LogWarning($"[Y4NGZCore] HUD theme renderer for {Surface} failed to attach; keeping vanilla: {ex.Message}");
            }

            // #1523 (S8): a fresh attachment learns the consumer's source in the same call.
            HudSurfaceAttachment attachment = Attachment;
            IHudSurfaceSource source = Source;
            if (attachment != null && source != null)
                BindSource(attachment, source);
        }

        // The attachment keeps the view even when it cannot take the source: only the data is missing.
        private void BindSource(HudSurfaceAttachment attachment, IHudSurfaceSource source)
        {
            try
            {
                attachment.BindSource(source);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Y4NGZCore] HUD theme attachment for {Surface} failed to bind its source: {ex.Message}");
            }
        }

        private void Detach()
        {
            HudSurfaceAttachment attachment = Attachment;
            if (attachment == null)
                return;
            Attachment = null;
            try
            {
                attachment.Dispose();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Y4NGZCore] HUD theme attachment for {Surface} failed to dispose: {ex.Message}");
            }
        }
    }
}
