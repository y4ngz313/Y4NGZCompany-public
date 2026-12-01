using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The stock claim of a frame surface whose stock root must stay as it is (Contracted's card root carries the mode
    /// fade the frame reads and holds the belt; vanilla's top-left corner stays vanilla's to hide and holds children other
    /// claims own, <see cref="VisorVitalsStock"/>): Core's hide-only claim, the one Hairline's prefab card holds on named
    /// paths, taken on each named or found node instead of on the root. A node that is absent or is the root is left
    /// alone, and so is one that carries its own Canvas unless the claim takes those too (vanilla's corner, where a mod's
    /// child may carry one). <see cref="Refresh"/> asks the node count again, finds each node again, re-hides a found one,
    /// claims a rebuilt one in its place and lets go of a destroyed one; <see cref="Dispose"/> hands every node back. Each
    /// node handed back, on either path, is reported to the released callback, if any.
    /// </summary>
    internal sealed class VisorStockLeaves : HudSurfaceAttachment
    {
        private static readonly HudHideOnlyRenderer Hide = new HudHideOnlyRenderer(() => true);

        private readonly Transform _root;
        private readonly Func<Transform, int> _count;
        private readonly Func<Transform, int, Transform> _find;
        private readonly Action<Transform> _released;
        private readonly bool _canvasNodes;
        // Grown only when the count rises past their length; a node past the count is held as null.
        private Transform[] _nodes = Array.Empty<Transform>();
        private HudSurfaceAttachment[] _claims = Array.Empty<HudSurfaceAttachment>();
        private bool _disposed;

        /// <summary>Claims the node at each of <paramref name="paths"/> under <paramref name="root"/>.</summary>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        internal VisorStockLeaves(Transform root, string[] paths)
            : this(root, (paths ?? throw new ArgumentNullException(nameof(paths))).Length, (node, i) => node.Find(paths[i]))
        {
        }

        /// <summary>
        /// Claims <paramref name="count"/> nodes, node i the one <paramref name="find"/> returns for the root and i, asked
        /// again on every refresh; null leaves that node unclaimed.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="root"/> or <paramref name="find"/> is null.</exception>
        internal VisorStockLeaves(Transform root, int count, Func<Transform, int, Transform> find)
            : this(root, _ => count, find, null, false)
        {
        }

        /// <summary>
        /// Claims as many nodes as <paramref name="count"/> returns for the root, asked first on every refresh, node i the
        /// one <paramref name="find"/> returns for the root and i (null leaves it unclaimed); the nodes past a count that
        /// fell are handed back. <paramref name="released"/>, when given, gets each node just after its claim is let go
        /// and its stock state written back. <paramref name="canvasNodes"/> claims a node with its own Canvas too.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="root"/>, <paramref name="count"/> or <paramref name="find"/> is null.</exception>
        internal VisorStockLeaves(Transform root, Func<Transform, int> count, Func<Transform, int, Transform> find,
            Action<Transform> released, bool canvasNodes)
        {
            _root = root ?? throw new ArgumentNullException(nameof(root));
            _count = count ?? throw new ArgumentNullException(nameof(count));
            _find = find ?? throw new ArgumentNullException(nameof(find));
            _released = released;
            _canvasNodes = canvasNodes;
            Claim();
        }

        public override void Refresh()
        {
            if (!_disposed)
                Claim();
        }

        public override void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            for (int i = 0; i < _claims.Length; i++)
            {
                HudSurfaceAttachment claim = _claims[i];
                Transform node = _nodes[i];
                _claims[i] = null;
                _nodes[i] = null;
                if (claim == null)
                    continue;
                claim.Dispose();
                _released?.Invoke(node);
            }
        }

        private void Claim()
        {
            if (_root == null)
                return;

            int count = _count(_root);
            if (count > _nodes.Length)
            {
                Array.Resize(ref _nodes, count);
                Array.Resize(ref _claims, count);
            }

            for (int i = 0; i < _nodes.Length; i++)
            {
                Transform node = i < count ? _find(_root, i) : null;
                if (!Claims(node))
                    node = null;
                if (ReferenceEquals(node, _nodes[i]))
                {
                    _claims[i]?.Refresh();
                    continue;
                }

                HudSurfaceAttachment previous = _claims[i];
                _claims[i] = null;
                if (previous != null)
                {
                    previous.Dispose();
                    _released?.Invoke(_nodes[i]);
                }
                _nodes[i] = node;
                if (node != null)
                    _claims[i] = Hide.Attach(node);
            }
        }

        private bool Claims(Transform node) =>
            node != null && node != _root && (_canvasNodes || node.GetComponent<Canvas>() == null);
    }
}
