using System;
using System.Collections.Generic;
using UnityEngine;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 S10: the hierarchy operations a belt's placement needs, one node per transform.
    /// <typeparamref name="TNode"/> is a <c>Transform</c> in production and a fake hierarchy in
    /// <c>GlobalUiToggleRegression</c>.
    /// </summary>
    internal interface IHairlineDockNodes<TNode> where TNode : class
    {
        TNode ParentOf(TNode node);

        int SiblingIndexOf(TNode node);

        int ChildCountOf(TNode node);

        /// <summary>False once the engine destroyed <paramref name="node"/> (Unity's null check).</summary>
        bool Alive(TNode node);

        /// <summary>Re-parents <paramref name="node"/> as the last child of <paramref name="parent"/>, keeping its local layout.</summary>
        void SetParent(TNode node, TNode parent);

        void SetSiblingIndex(TNode node, int index);
    }

    /// <summary>
    /// #1523 S10: where one escalation belt sits, at Contracted's place or in a card prefab's <c>BeltDock</c>.
    /// <see cref="MoveInto"/> remembers the stock parent and sibling index. <see cref="Return"/> first hands back
    /// the belt's docked layout (its anchors, while it still hangs in the dock), then puts it back exactly at that
    /// parent and index (or the last place that still exists), so a dock that goes away never takes the belt.
    /// </summary>
    internal sealed class HairlineBeltPlacement<TNode> where TNode : class
    {
        private readonly IHairlineDockNodes<TNode> _nodes;
        private readonly TNode _belt;
        private readonly Action _handBackLayout;
        private TNode _stockParent;
        private int _stockIndex;

        internal HairlineBeltPlacement(IHairlineDockNodes<TNode> nodes, TNode belt, Action handBackLayout)
        {
            _nodes = nodes;
            _belt = belt;
            _handBackLayout = handBackLayout;
        }

        /// <summary>The dock the belt sits in; null at its stock place.</summary>
        internal TNode Dock { get; private set; }

        /// <summary>Moves the belt into <paramref name="dock"/>; false when it is already there.</summary>
        internal bool MoveInto(TNode dock)
        {
            if (dock == null || ReferenceEquals(dock, Dock))
                return false;
            if (Dock == null)
            {
                _stockParent = _nodes.ParentOf(_belt);
                _stockIndex = _nodes.SiblingIndexOf(_belt);
            }
            _nodes.SetParent(_belt, dock);
            Dock = dock;
            return true;
        }

        /// <summary>
        /// Hands the docked layout back, then puts the belt under its stock parent at its stock sibling index
        /// (even when the hand-back throws); false when it was not docked.
        /// </summary>
        internal bool Return()
        {
            if (Dock == null)
                return false;
            Dock = null;
            TNode parent = _stockParent;
            _stockParent = null;
            try
            {
                if (_handBackLayout != null)
                    _handBackLayout();
            }
            finally
            {
                if (parent != null && _nodes.Alive(parent) && _nodes.Alive(_belt))
                {
                    _nodes.SetParent(_belt, parent);
                    int last = _nodes.ChildCountOf(parent) - 1;
                    _nodes.SetSiblingIndex(_belt, _stockIndex < last ? _stockIndex : last);
                }
            }
            return true;
        }
    }

    /// <summary>#1523 S10: a Hairline belt attachment as <see cref="HairlineBeltDockRegistry{TNode}"/> sees it.</summary>
    internal interface IHairlineBeltDockable<TNode> where TNode : class
    {
        /// <summary>The card root the belt hangs under at its stock place; null when it is not on a card.</summary>
        TNode Card { get; }

        /// <summary>Moves the belt into <paramref name="dock"/>; a second call with the same dock does nothing.</summary>
        void DockInto(TNode dock);

        /// <summary>Puts the belt back at its stock place; does nothing when it is not docked.</summary>
        void Undock();
    }

    /// <summary>
    /// #1523 S10: one <c>BeltDock</c> per card root, offered by the Hairline card reader once its prefab attached
    /// and withdrawn before that prefab is disposed, so the belt is home before Core destroys the instance. A
    /// belt that binds before its card's dock exists docks when the dock is offered; without a dock it stays
    /// where Contracted put it. Keys compare by reference (a destroyed card root still matches its entry).
    /// Main thread only.
    /// </summary>
    internal sealed class HairlineBeltDockRegistry<TNode> where TNode : class
    {
        private readonly List<TNode> _cards = new List<TNode>();
        private readonly List<TNode> _docks = new List<TNode>();
        private readonly List<IHairlineBeltDockable<TNode>> _belts = new List<IHairlineBeltDockable<TNode>>();

        /// <summary>The dock <paramref name="card"/> offers; null when it offers none.</summary>
        internal TNode DockFor(TNode card)
        {
            int index = IndexOf(card);
            return index >= 0 ? _docks[index] : null;
        }

        /// <summary>
        /// <paramref name="card"/>'s dock is <paramref name="dock"/> now: every belt of that card docks there. A
        /// different dock offered for the same card replaces the old one, whose belts go home first.
        /// </summary>
        internal void Offer(TNode card, TNode dock)
        {
            if (card == null || dock == null)
                return;
            int index = IndexOf(card);
            if (index >= 0)
            {
                if (ReferenceEquals(_docks[index], dock))
                    return;
                Withdraw(card);
            }
            _cards.Add(card);
            _docks.Add(dock);
            for (int i = 0; i < _belts.Count; i++)
            {
                if (ReferenceEquals(_belts[i].Card, card))
                    _belts[i].DockInto(dock);
            }
        }

        /// <summary>Every belt of <paramref name="card"/> goes home, then the card's dock is forgotten.</summary>
        internal void Withdraw(TNode card)
        {
            int index = IndexOf(card);
            if (index < 0)
                return;
            _cards.RemoveAt(index);
            _docks.RemoveAt(index);
            for (int i = 0; i < _belts.Count; i++)
            {
                if (ReferenceEquals(_belts[i].Card, card))
                    _belts[i].Undock();
            }
        }

        /// <summary>A belt attached: it docks at once when its card offers a dock.</summary>
        internal void Join(IHairlineBeltDockable<TNode> belt)
        {
            if (belt == null)
                return;
            if (!_belts.Contains(belt))
                _belts.Add(belt);
            TNode dock = DockFor(belt.Card);
            if (dock != null)
                belt.DockInto(dock);
        }

        /// <summary>A belt is disposing; it has gone home itself.</summary>
        internal void Leave(IHairlineBeltDockable<TNode> belt) => _belts.Remove(belt);

        private int IndexOf(TNode card)
        {
            if (card == null)
                return -1;
            for (int i = 0; i < _cards.Count; i++)
            {
                if (ReferenceEquals(_cards[i], card))
                    return i;
            }
            return -1;
        }
    }

    /// <summary>#1523 S10: the registry Hairline's card reader and belt attachment share in the game.</summary>
    internal static class HairlineBeltDocks
    {
        internal static readonly HairlineBeltDockRegistry<Transform> Shared = new HairlineBeltDockRegistry<Transform>();
    }
}
