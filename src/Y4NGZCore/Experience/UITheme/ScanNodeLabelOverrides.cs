using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// A per-scan-node label override. A null <see cref="Header"/> or <see cref="Subtext"/> keeps
    /// the stock text for that field.
    /// </summary>
    public readonly struct ScanNodeLabel : IEquatable<ScanNodeLabel>
    {
        /// <summary>The header text, or null to keep the stock header.</summary>
        public string Header { get; }

        /// <summary>The subtext, or null to keep the stock subtext.</summary>
        public string Subtext { get; }

        /// <summary>True when <see cref="ColorHint"/> is meaningful.</summary>
        public bool HasColorHint { get; }

        /// <summary>
        /// Replaces the reader's per-class colour for this node's label (lead line, marker, accents).
        /// It does not change the skin's text colour. Meaningful only when <see cref="HasColorHint"/>.
        /// </summary>
        public Color ColorHint { get; }

        /// <summary>Creates a label override without a colour hint.</summary>
        public ScanNodeLabel(string header, string subtext)
            : this(header, subtext, false, default)
        {
        }

        /// <summary>Creates a label override with a colour hint.</summary>
        public ScanNodeLabel(string header, string subtext, Color colorHint)
            : this(header, subtext, true, colorHint)
        {
        }

        private ScanNodeLabel(string header, string subtext, bool hasColorHint, Color colorHint)
        {
            Header = header;
            Subtext = subtext;
            HasColorHint = hasColorHint;
            ColorHint = colorHint;
        }

        /// <summary>Compares text ordinally; the colour counts only when both carry a hint.</summary>
        public bool Equals(ScanNodeLabel other)
        {
            return string.Equals(Header, other.Header, StringComparison.Ordinal)
                && string.Equals(Subtext, other.Subtext, StringComparison.Ordinal)
                && HasColorHint == other.HasColorHint
                && (!HasColorHint || ColorHint.Equals(other.ColorHint));
        }

        /// <summary>Compares this label with another boxed label.</summary>
        public override bool Equals(object obj)
        {
            return obj is ScanNodeLabel other && Equals(other);
        }

        /// <summary>Returns a hash consistent with <see cref="Equals(ScanNodeLabel)"/>.</summary>
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = Header != null ? StringComparer.Ordinal.GetHashCode(Header) : 0;
                hash = (hash * 397) ^ (Subtext != null ? StringComparer.Ordinal.GetHashCode(Subtext) : 0);
                hash = (hash * 397) ^ (HasColorHint ? ColorHint.GetHashCode() : 0);
                return hash;
            }
        }

        /// <summary>Compares two labels.</summary>
        public static bool operator ==(ScanNodeLabel left, ScanNodeLabel right) => left.Equals(right);

        /// <summary>Reports whether two labels differ.</summary>
        public static bool operator !=(ScanNodeLabel left, ScanNodeLabel right) => !left.Equals(right);
    }

    /// <summary>
    /// Neutral seam (#1523 S3) through which any plugin supplies a per-scan-node label override
    /// that Y4NGZUI's scan renderer reads. Both sides reference Y4NGZCore only; Y4NGZShipSystems
    /// and other writers never reference Y4NGZUI. Main-thread only.
    /// <para>Precedence: a non-null override field beats the stock scan text; a null field falls
    /// back to it.</para>
    /// <para>Writers: call <see cref="Set"/> when the label text changes, not per frame, and
    /// <see cref="Clear"/> on release and in OnDestroy.</para>
    /// <para>Reader: Y4NGZUI's scan renderer attaches through <see cref="AttachReader"/>.
    /// <see cref="HasReader"/> is true only while a renderer actually presents scan labels; while
    /// it is false every writer keeps its own stock fallback presentation. Readers poll
    /// <see cref="Version"/> to notice content changes without allocating.</para>
    /// </summary>
    public static class ScanNodeLabelOverrides
    {
        private sealed class ReferenceComparer : IEqualityComparer<ScanNodeProperties>
        {
            public bool Equals(ScanNodeProperties x, ScanNodeProperties y) => ReferenceEquals(x, y);

            public int GetHashCode(ScanNodeProperties obj) => RuntimeHelpers.GetHashCode(obj);
        }

        private static readonly Dictionary<ScanNodeProperties, ScanNodeLabel> Labels =
            new Dictionary<ScanNodeProperties, ScanNodeLabel>(new ReferenceComparer());

        private static object reader;

        /// <summary>Raised when <see cref="HasReader"/> flips.</summary>
        public static event Action ReaderChanged;

        /// <summary>True while a reader is attached.</summary>
        public static bool HasReader => reader != null;

        /// <summary>Incremented on every content change; not by identical sets or reader changes.</summary>
        public static int Version { get; private set; }

        /// <summary>The number of stored overrides.</summary>
        public static int Count => Labels.Count;

        /// <summary>
        /// Stores an override. Returns false (no change) for a null or destroyed node or when the
        /// stored label is already equal.
        /// </summary>
        public static bool Set(ScanNodeProperties node, ScanNodeLabel label)
        {
            if (node == null)
                return false;
            if (Labels.TryGetValue(node, out ScanNodeLabel existing) && existing.Equals(label))
                return false;
            Labels[node] = label;
            Version++;
            return true;
        }

        /// <summary>
        /// Removes an override. Uses a reference null check so an OnDestroy caller can still clear
        /// a destroyed node. Returns true only when an entry was removed.
        /// </summary>
        public static bool Clear(ScanNodeProperties node)
        {
            if (ReferenceEquals(node, null) || !Labels.Remove(node))
                return false;
            Version++;
            return true;
        }

        /// <summary>Reads the override for a node without allocating.</summary>
        public static bool TryGet(ScanNodeProperties node, out ScanNodeLabel label)
        {
            if (ReferenceEquals(node, null))
            {
                label = default;
                return false;
            }
            return Labels.TryGetValue(node, out label);
        }

        /// <summary>
        /// Attaches the reader. False for null, for the already attached reader, or when another
        /// reader holds the slot.
        /// </summary>
        public static bool AttachReader(object newReader)
        {
            if (newReader == null || reader != null)
                return false;
            reader = newReader;
            RaiseReaderChanged();
            return true;
        }

        /// <summary>Detaches the reader; only the attached instance may detach.</summary>
        public static bool DetachReader(object oldReader)
        {
            if (oldReader == null || !ReferenceEquals(reader, oldReader))
                return false;
            reader = null;
            RaiseReaderChanged();
            return true;
        }

        /// <summary>Clears entries, reader, subscribers and the version. Tests only.</summary>
        public static void ResetForTests()
        {
            Labels.Clear();
            reader = null;
            ReaderChanged = null;
            Version = 0;
        }

        private static void RaiseReaderChanged()
        {
            Action handlers = ReaderChanged;
            if (handlers == null)
                return;
            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try
                {
                    ((Action)callback)();
                }
                catch (Exception)
                {
                    // This neutral contract has no engine logger. A broken reader cannot block another.
                }
            }
        }
    }
}
