using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// Hides the vanilla control-tip lines and the hold-meter fill while a theme owns Control Tips, and
    /// leaves vanilla text, hold progress and fade writers intact.
    ///
    /// <para><b>Claim mode, resolved once per bind.</b> A tip line on a GameObject that carries no
    /// CanvasGroup gets one of our own, held in <see cref="HudSuppressionRegistry"/>. The hold fill
    /// (<c>MeterFill</c>) and any tip line that already carries a CanvasGroup are hidden by switching the
    /// graphic itself off instead: a foreign group may already sit on <c>MeterFill</c> (Lethal CCTV adds one
    /// for its focus dimming), Unity refuses a second CanvasGroup on one GameObject, and the refused add used
    /// to be retried every frame while the stock meter stayed visible (#1523). The foreign group is never
    /// suppressed, written or destroyed here. The themed ring reads the fill's <c>fillAmount</c> plus
    /// <see cref="HoldSourceAlpha"/>, neither of which needs the graphic enabled.</para>
    ///
    /// <para>A graphic we cannot claim at all (the add returned null on a GameObject without a group) is
    /// logged once per bind, left untouched and never retried until the next bind.</para>
    /// </summary>
    internal sealed class PromptStockPresentation
    {
        internal const string SuppressionHolder = "y4ngzui-control-tips";

        private enum ClaimMode : byte
        {
            Unresolved,
            OwnGroup,
            GraphicSwitch,
            Unclaimable,
        }

        private readonly PromptStockClaims<Graphic> _claims;
        private HUDManager _hud;
        private TextMeshProUGUI[] _tips;
        private Graphic[] _sources;
        private ClaimMode[] _modes;
        // Only groups WE added; a foreign group is never stored here, so Reset never destroys one.
        private CanvasGroup[] _groups;
        // True only while WE turned the graphic off, so a graphic that was already off stays off on release.
        private bool[] _restoreEnabled;
        private readonly List<CanvasGroup> _sourceGroups = new List<CanvasGroup>(4);
        private Color[] _stockColors;

        internal PromptStockPresentation()
        {
            _claims = new PromptStockClaims<Graphic>(Suppress, Release);
        }

        internal void Sync(HUDManager hud, bool owned)
        {
            if (!Matches(hud))
            {
                Reset();
                if (hud != null)
                    Bind(hud);
            }
            _claims.Sync(owned, _sources);
        }

        private bool Matches(HUDManager hud)
        {
            if (_hud != hud || hud == null || _sources == null || _tips != hud.controlTipLines)
                return false;
            int tipCount = _tips == null ? 0 : _tips.Length;
            for (int i = 0; i < tipCount; i++)
            {
                if (!ReferenceEquals(_sources[i], _tips[i]))
                    return false;
            }
            return ReferenceEquals(_sources[tipCount], hud.holdInteractionFillAmount);
        }

        private void Bind(HUDManager hud)
        {
            _hud = hud;
            _tips = hud.controlTipLines;
            int tipCount = _tips == null ? 0 : _tips.Length;
            _sources = new Graphic[tipCount + 1];
            _modes = new ClaimMode[_sources.Length];
            _groups = new CanvasGroup[_sources.Length];
            _restoreEnabled = new bool[_sources.Length];
            _stockColors = new Color[_sources.Length];
            for (int i = 0; i < tipCount; i++)
                _sources[i] = _tips[i];
            _sources[tipCount] = hud.holdInteractionFillAmount;
        }

        private void Suppress(Graphic source)
        {
            if (source == null)
                return;
            int index = Array.IndexOf(_sources, source);
            if (index < 0)
                return;
            ClaimMode mode = _modes[index];
            if (mode == ClaimMode.Unclaimable)
                return;
            // Someone else destroyed our group: resolve again once, as before.
            if (mode == ClaimMode.OwnGroup && _groups[index] == null)
                mode = ClaimMode.Unresolved;
            if (mode == ClaimMode.Unresolved)
            {
                bool firstClaim = _modes[index] == ClaimMode.Unresolved;
                mode = Resolve(index, source);
                _modes[index] = mode;
                if (mode == ClaimMode.Unclaimable)
                    return;
                if (firstClaim)
                    _stockColors[index] = VanillaUiThemePolish.StockColorOf(source);
            }

            if (mode == ClaimMode.GraphicSwitch)
            {
                // Reasserts every frame, so a graphic someone re-enabled is hidden again.
                if (source.enabled)
                {
                    _restoreEnabled[index] = true;
                    source.enabled = false;
                }
                return;
            }
            HudSuppressionRegistry.Suppress(_groups[index], SuppressionHolder);
        }

        private ClaimMode Resolve(int index, Graphic source)
        {
            // The fill is always switched: vanilla's own group sits on its parent, and a foreign one may sit on it.
            if (index == _sources.Length - 1 || source.GetComponent<CanvasGroup>() != null)
                return ClaimMode.GraphicSwitch;

            // Keep our claim separate from pre-existing groups, especially the group that
            // HUDManager animates. Never change the source hierarchy or vanilla fade state.
            CanvasGroup group = source.gameObject.AddComponent<CanvasGroup>();
            if (group == null)
            {
                UiPlugin.Log?.LogInfo($"[Y4NGZUI] Control tips: cannot add a CanvasGroup to '{source.name}'; the stock graphic stays visible.");
                return ClaimMode.Unclaimable;
            }
            _groups[index] = group;
            return ClaimMode.OwnGroup;
        }

        private void Release(Graphic source)
        {
            int index = Array.IndexOf(_sources, source);
            if (index < 0)
                return;
            ClaimMode mode = _modes[index];
            if (mode == ClaimMode.OwnGroup)
                HudSuppressionRegistry.Release(_groups[index], SuppressionHolder);
            else if (mode == ClaimMode.GraphicSwitch && _restoreEnabled[index])
            {
                _restoreEnabled[index] = false;
                if (source != null)
                    source.enabled = true;
            }
            if (source != null && (mode == ClaimMode.OwnGroup || mode == ClaimMode.GraphicSwitch))
                VanillaUiThemePolish.RestoreStockColor(source, _stockColors[index]);
        }

        internal float HoldSourceAlpha(HUDManager hud, Transform sharedAncestor)
        {
            if (hud == null || hud.holdInteractionFillAmount == null
                || hud.holdInteractionCanvasGroup == null)
                return 0f;
            Image fill = hud.holdInteractionFillAmount;
            // The claim switches the fill off itself, so HoldRingSource no longer reads its enabled state:
            // a fill someone else disabled is hidden here, one only our claim disabled is not.
            if (!fill.enabled && !OffByOurClaim(fill))
                return 0f;
            CanvasGroup fade = hud.holdInteractionCanvasGroup;
            float alpha = HudSuppressionRegistry.IsSuppressed(fade) ? 0f : fade.alpha;
            Transform current = fill.transform;
            while (current != null && current != sharedAncestor)
            {
                current.GetComponents(_sourceGroups);
                bool ignoreParents = false;
                for (int i = 0; i < _sourceGroups.Count; i++)
                {
                    CanvasGroup group = _sourceGroups[i];
                    if (!group.enabled)
                        continue;
                    if (group != fade)
                        alpha *= HudSuppressionRegistry.IsSuppressed(group) ? 0f : group.alpha;
                    ignoreParents |= group.ignoreParentGroups;
                }
                if (ignoreParents || alpha <= 0f)
                    break;
                current = current.parent;
            }
            _sourceGroups.Clear();
            return alpha;
        }

        private bool OffByOurClaim(Graphic fill)
        {
            if (_sources == null)
                return false;
            int last = _sources.Length - 1;
            return ReferenceEquals(_sources[last], fill) && _restoreEnabled[last];
        }

        internal void Reset()
        {
            _claims.Release();
            // Release(group) cannot release a destroyed Unity handle. Holder-wide cleanup can.
            HudSuppressionRegistry.ReleaseAll(SuppressionHolder);
            if (_groups != null)
            {
                for (int i = 0; i < _groups.Length; i++)
                {
                    CanvasGroup group = _groups[i];
                    if (group != null && !HudSuppressionRegistry.IsSuppressed(group))
                        UnityEngine.Object.DestroyImmediate(group);
                }
            }
            _hud = null;
            _tips = null;
            _sources = null;
            _modes = null;
            _groups = null;
            _restoreEnabled = null;
            _stockColors = null;
        }
    }
}
