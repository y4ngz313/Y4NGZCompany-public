using System;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// Immersive's renderer for Y4NGZUpgrades' token strip (<see cref="HudSurface.TokenStrip"/>): the strip's line moves
    /// onto the frame round-end page's XP block. It takes only the strip itself (a RectTransform named
    /// <see cref="HairlineUpgradesHudLook.TokenStripRoot"/>) and hides it with the hide-only claim, a CanvasGroup
    /// suppression: Y4NGZUpgrades keeps showing and hiding the strip, and others read its <c>activeInHierarchy</c>.
    /// </summary>
    internal sealed class VisorRoundEndTokenStripRenderer : HudSurfaceRenderer
    {
        private static readonly HudHideOnlyRenderer Hide = new HudHideOnlyRenderer(() => true);

        /// <exception cref="ArgumentException"><paramref name="root"/> is not Y4NGZUpgrades' token strip.</exception>
        public override HudSurfaceAttachment Attach(Transform root)
        {
            if (!(root is RectTransform) || HairlineUpgradesHudLook.ClassifyRoot(root.name) != HairlineUpgradesHudRoot.TokenStrip)
            {
                throw new ArgumentException(
                    $"The token strip root must be the RectTransform {HairlineUpgradesHudLook.TokenStripRoot}.", nameof(root));
            }

            return new VisorRoundEndTokenStrip(root, Hide.Attach(root));
        }
    }

    /// <summary>
    /// One attached token strip, hidden while attached and the page's <see cref="Current"/> strip until it is disposed;
    /// dispose hands the strip back and lets it go in the same call. The page reads its count off <see cref="Counter"/>
    /// while the strip is active.
    /// </summary>
    internal sealed class VisorRoundEndTokenStrip : HudSurfaceAttachment
    {
        private static VisorRoundEndTokenStrip _current;

        private readonly HudSurfaceAttachment _hide;
        private TMP_Text _counter;
        private int _searchedChildCount = -1;
        private bool _disposed;

        internal VisorRoundEndTokenStrip(Transform root, HudSurfaceAttachment hide)
        {
            Root = root;
            _hide = hide;
            _current = this;
        }

        /// <summary>
        /// The strip the page reads: the last one attached, not yet disposed and not destroyed; null for none. A strip
        /// whose root is gone is dropped here; Core's slot still disposes the attachment.
        /// </summary>
        internal static VisorRoundEndTokenStrip Current
        {
            get
            {
                if (_current != null && _current.Root == null)
                    _current = null;
                return _current;
            }
        }

        /// <summary>The strip's root.</summary>
        internal Transform Root { get; }

        /// <summary>
        /// The strip's count text (its child <see cref="HairlineUpgradesHudLook.TokenStripCounter"/>), looked up until
        /// Y4NGZUpgrades has built it, then only when the root's child count changed since the last failed lookup; null
        /// before that and once the strip is destroyed.
        /// </summary>
        internal TMP_Text Counter
        {
            get
            {
                // Y4NGZUpgrades creates the counter GameObject with its name and parents it to the strip, so a new
                // counter always changes the child count and the guard cannot miss it.
                if (_counter == null && Root != null)
                {
                    int children = Root.childCount;
                    if (children != _searchedChildCount)
                    {
                        Transform child = Root.Find(HairlineUpgradesHudLook.TokenStripCounter);
                        _counter = child != null ? child.GetComponent<TMP_Text>() : null;
                        _searchedChildCount = _counter == null ? children : -1;
                    }
                }

                return _counter;
            }
        }

        /// <summary>Hides the strip again when something raised it.</summary>
        public override void Refresh() => _hide.Refresh();

        public override void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            _hide.Dispose();
            if (ReferenceEquals(_current, this))
                _current = null;
        }
    }
}
