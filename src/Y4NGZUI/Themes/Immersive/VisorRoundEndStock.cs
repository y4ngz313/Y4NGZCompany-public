using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The stock leaves a frame round-end panel hides under its slot root. A page group vanilla's Animator writes
    /// (<c>Text</c>, <c>LevelUp</c>, <c>Penalty</c>, <c>BGBoxes</c>, <c>Lines</c>) is never claimed, so each stock page's
    /// visibility stays readable.
    /// <list type="bullet">
    /// <item>The report (on <c>EndgameStats</c>): every direct child of <c>Text</c> but <c>AllDead</c> and Y4NGZ objects, a
    /// player-count mod's cloned slots included, and the own Graphic of <c>BGBoxes</c> and of <c>Lines</c>.</item>
    /// <item>The XP (on <c>LevelUp</c>): <c>Image</c>, <c>Image (2)</c>, the meter, the counter and the rank (the live HUD's
    /// fields first, else their stock paths), and <c>LevelUpBox</c>'s own Graphic, with an invisible probe planted in it
    /// so a mod that reads the box as drawn still does. No node holding <c>LevelUpBox</c>, and so the token strip under
    /// it, is claimed.</item>
    /// <item>The fines (on <c>Penalty</c>): <c>Image</c>, <c>Header</c>, <c>DividingLine</c>, <c>PointTotalsContainer</c>
    /// and <c>Image (1)</c>.</item>
    /// </list>
    /// A group is hidden through Core's hide-only claim, a Graphic by disabling it; a node that is absent, is the root or
    /// carries its own Canvas is left alone. <see cref="Refresh"/> finds every node again (the report's children are
    /// enumerated there, never per frame); <see cref="Hold"/> hides again, once a frame while the stock page shows, what
    /// vanilla raised since; <see cref="Dispose"/> hands every node back in the call.
    /// </summary>
    internal sealed class VisorRoundEndStock : HudSurfaceAttachment
    {
        private const string AllDead = "AllDead", OwnPrefix = "Y4NGZ_", LevelUpBox = "LevelUpBox";
        private const string XpMeter = "LevelUpMeter", XpCounter = "Total", XpRank = "Header (1)";

        private static readonly HudHideOnlyRenderer Hide = new HudHideOnlyRenderer(() => true);
        private static readonly string[] XpPanels = { "Image", "Image (2)" };
        private static readonly string[] FinesParts = { "Image", "Header", "DividingLine", "PointTotalsContainer", "Image (1)" };

        private readonly HudRoundEndPanel _panel;
        private readonly Transform _root;
        private readonly List<Transform> _nodes = new List<Transform>(12);
        private readonly List<HudPrefabAttachment> _claims = new List<HudPrefabAttachment>(12);
        private readonly List<Transform> _found = new List<Transform>(12);
        private readonly GraphicHold[] _holds;
        private bool _disposed;

        /// <summary>Claims <paramref name="panel"/>'s leaves under its slot root <paramref name="root"/>.</summary>
        /// <exception cref="ArgumentNullException"><paramref name="root"/> is null.</exception>
        internal VisorRoundEndStock(HudRoundEndPanel panel, Transform root)
        {
            _panel = panel;
            _root = root ?? throw new ArgumentNullException(nameof(root));
            _holds = panel == HudRoundEndPanel.Report
                ? new[] { new GraphicHold("BGBoxes", false), new GraphicHold("Lines", false) }
                : panel == HudRoundEndPanel.XpRank
                    ? new[] { new GraphicHold(LevelUpBox, true) }
                    : Array.Empty<GraphicHold>();
            Claim();
        }

        public override void Refresh()
        {
            if (!_disposed)
                Claim();
        }

        /// <summary>
        /// Hides again each claimed group and Graphic something raised since, and plants a probe gone missing; never
        /// finds a node. Allocation-free unless a probe is planted again.
        /// </summary>
        internal void Hold()
        {
            if (_disposed)
                return;
            for (int i = 0; i < _claims.Count; i++)
                _claims[i].HoldStock();
            for (int i = 0; i < _holds.Length; i++)
                Hold(_holds[i]);
        }

        public override void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            for (int i = 0; i < _claims.Count; i++)
                _claims[i].Dispose();
            _claims.Clear();
            _nodes.Clear();
            for (int i = 0; i < _holds.Length; i++)
                Let(_holds[i]);
        }

        // Lets go of every claim whose node went or is no longer found, refreshes the rest, claims each new node, then
        // resolves and holds the Graphics.
        private void Claim()
        {
            if (_root == null)
                return;

            _found.Clear();
            Find(_found);
            for (int i = _claims.Count - 1; i >= 0; i--)
            {
                Transform node = _nodes[i];
                if (node != null && _found.Contains(node))
                {
                    _claims[i].Refresh();
                    continue;
                }

                HudPrefabAttachment claim = _claims[i];
                _claims.RemoveAt(i);
                _nodes.RemoveAt(i);
                claim.Dispose();
            }

            for (int i = 0; i < _found.Count; i++)
            {
                Transform node = _found[i];
                if (_nodes.Contains(node) || !(Hide.Attach(node) is HudPrefabAttachment claim))
                    continue;
                _nodes.Add(node);
                _claims.Add(claim);
            }

            _found.Clear();
            for (int i = 0; i < _holds.Length; i++)
            {
                Resolve(_holds[i]);
                Hold(_holds[i]);
            }
        }

        // The panel's group leaves as they stand now.
        private void Find(List<Transform> found)
        {
            switch (_panel)
            {
                case HudRoundEndPanel.Report:
                    Transform page = _root.Find(HairlineRoundEndStock.ReportPage);
                    for (int i = 0; page != null && i < page.childCount; i++)
                    {
                        Transform child = page.GetChild(i);
                        string name = child.name;
                        if (name != AllDead && !name.StartsWith(OwnPrefix, StringComparison.Ordinal))
                            Add(found, child);
                    }
                    break;
                case HudRoundEndPanel.XpRank:
                    HUDManager hud = HUDManager.Instance;
                    for (int i = 0; i < XpPanels.Length; i++)
                        Add(found, _root.Find(XpPanels[i]));
                    Add(found, Under(hud != null ? hud.playerLevelMeter : null) ?? _root.Find(XpMeter));
                    Add(found, Under(hud != null ? hud.playerLevelXPCounter : null) ?? _root.Find(XpCounter));
                    Add(found, Under(hud != null ? hud.playerLevelText : null) ?? _root.Find(XpRank));
                    break;
                case HudRoundEndPanel.Fines:
                    for (int i = 0; i < FinesParts.Length; i++)
                        Add(found, _root.Find(FinesParts[i]));
                    break;
            }
        }

        // Adds a node this claim may hide: not the root, without its own Canvas, holding no LevelUpBox, listed once.
        private void Add(List<Transform> found, Transform node)
        {
            if (node == null || node == _root || node.GetComponent<Canvas>() != null || found.Contains(node))
                return;
            Transform box = _panel == HudRoundEndPanel.XpRank ? _root.Find(LevelUpBox) : null;
            if (box != null && box.IsChildOf(node))
                return;
            found.Add(node);
        }

        // The component's node when it sits under the root; else null.
        private Transform Under(Component component)
        {
            if (component == null)
                return null;
            Transform node = component.transform;
            return node != _root && node.IsChildOf(_root) ? node : null;
        }

        // Finds a hold's node once it exists; a node that went down with its page is let go and found again.
        private void Resolve(GraphicHold hold)
        {
            if ((object)hold.Node != null && hold.Node == null)
                Let(hold);
            if ((object)hold.Node != null)
                return;

            Transform node = _root.Find(hold.Path);
            if (node == null)
                return;
            Graphic graphic = node.GetComponent<Graphic>();
            if (graphic == null && !hold.KeepDrawn)
                return;
            hold.Node = node;
            hold.Graphic = graphic;
            hold.WasEnabled = false;
        }

        // Disables the Graphic whenever it is enabled (vanilla's wish, kept for the hand-back) and keeps the probe planted.
        private static void Hold(GraphicHold hold)
        {
            Graphic graphic = hold.Graphic;
            if (graphic != null && graphic.enabled)
            {
                hold.WasEnabled = true;
                graphic.enabled = false;
            }

            if (hold.KeepDrawn && hold.Node != null && hold.Probe == null)
                hold.Probe = NewProbe(hold.Node);
        }

        // The probe goes; the Graphic is enabled again when vanilla had it enabled and it is still disabled.
        private static void Let(GraphicHold hold)
        {
            GameObject probe = hold.Probe;
            hold.Probe = null;
            hold.Node = null;
            if (probe != null)
                UnityEngine.Object.DestroyImmediate(probe);

            Graphic graphic = hold.Graphic;
            bool wasEnabled = hold.WasEnabled;
            hold.Graphic = null;
            hold.WasEnabled = false;
            if (graphic != null && wasEnabled && !graphic.enabled)
                graphic.enabled = true;
        }

        // An enabled white Image another mod reads as drawn, under a group that keeps it invisible and inert.
        private static GameObject NewProbe(Transform node)
        {
            var probe = new GameObject(HudRoundEndPrefabAttachment.ProbeName, typeof(RectTransform));
            probe.layer = node.gameObject.layer;
            probe.transform.SetParent(node, false);
            CanvasGroup group = probe.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;
            Image image = probe.AddComponent<Image>();
            image.color = Color.white;
            image.raycastTarget = false;
            return probe;
        }

        /// <summary>A node whose own Graphic is hidden, and with <see cref="KeepDrawn"/> a probe planted in it.</summary>
        private sealed class GraphicHold
        {
            internal readonly string Path;
            internal readonly bool KeepDrawn;
            internal Transform Node;
            internal Graphic Graphic;
            internal bool WasEnabled;
            internal GameObject Probe;

            internal GraphicHold(string path, bool keepDrawn)
            {
                Path = path;
                KeepDrawn = keepDrawn;
            }
        }
    }
}
