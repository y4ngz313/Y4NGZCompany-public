using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>Local texts for the three vanilla scrap notifications: a theme draws their chrome
    /// (#1523 H2), and unthemed they carry none (#1523 T2). Vanilla owns the queue, sounds,
    /// holograms, motion and lifetime; this renderer never writes any of them.</summary>
    internal static class ScrapCollectedHud
    {
        private const string Holder = "y4ngzui-scrap-collected";
        private static ScrapCollectedDriver _driver;
        private static Harmony _patchedBy;
        private static bool _subscribed;
        private static bool _installed;
        private static bool _warned;
        private static readonly ScrapCollectedCardItems CardItems = new ScrapCollectedCardItems();

        internal static void Install(Harmony harmony)
        {
            _installed = true;
            if (harmony != null && !ReferenceEquals(harmony, _patchedBy))
            {
                _patchedBy = harmony;
                try { harmony.PatchAll(typeof(ScrapCollectedPatches)); }
                catch (Exception e) { Warn(e); }
            }
            if (_subscribed)
                return;
            _subscribed = true;
            HudSurfaceOwnership.OwnershipChanged += OnChanged;
            HudThemePackages.Changed += OnThemePackagesChanged;
        }

        internal static void Teardown()
        {
            _installed = false;
            if (_subscribed)
            {
                _subscribed = false;
                HudSurfaceOwnership.OwnershipChanged -= OnChanged;
                HudThemePackages.Changed -= OnThemePackagesChanged;
            }
            if (_driver != null)
                _driver.StandDown();
            HudSuppressionRegistry.ReleaseAll(Holder);
        }

        internal static void ResetRound()
        {
            CardItems.Reset();
            if (_driver != null)
                _driver.ResetRound();
        }

        internal static void OnHudStart(HUDManager hud, int nextBoxIndex)
        {
            if (!_installed)
                return;
            try { Ensure(hud, nextBoxIndex); }
            catch (Exception e) { Warn(e); }
        }

        internal static void OnStockPopupStarting(HUDManager hud, int nextBoxIndex)
        {
            if (!_installed)
                return;
            try { CaptureQueuedItem(hud, nextBoxIndex); }
            catch (Exception e) { Warn(e); }
        }

        // Only an item vanilla will show: its early return takes an empty queue and an item with no prefab.
        private static void CaptureQueuedItem(HUDManager hud, int nextBoxIndex)
        {
            List<GrabbableObject> queue = hud != null ? hud.itemsToBeDisplayed : null;
            GrabbableObject item = queue != null && queue.Count > 0 ? queue[0] : null;
            if (item == null || item.itemProperties == null || item.itemProperties.spawnPrefab == null)
                return;

            string bodyPlayer = null;
            bool isBody = item is RagdollGrabbableObject;
            if (isBody)
            {
                DeadBodyInfo ragdoll = ((RagdollGrabbableObject)item).ragdoll;
                PlayerControllerB player = ragdoll != null ? ragdoll.playerScript : null;
                bodyPlayer = player != null ? player.playerUsername : null;
            }
            CardItems.Capture(nextBoxIndex, new ScrapCollectedCardItem(item.itemProperties.itemName, item.scrapValue,
                item.itemProperties.twoHanded, isBody, bodyPlayer));
        }

        internal static void OnStockPopup(HUDManager hud, int nextBoxIndex)
        {
            if (!_installed)
                return;
            try
            {
                // The item lands on its card before the driver cues it.
                CardItems.Commit(nextBoxIndex);
                Ensure(hud, nextBoxIndex);
                _driver?.StockDisplayed(nextBoxIndex);
            }
            catch (Exception e) { Warn(e); }
        }

        private static void Ensure(HUDManager hud, int nextBoxIndex)
        {
            if (hud == null || hud.ScrapItemBoxes == null || hud.ScrapItemBoxes.Length < 3)
                return;
            for (int i = 0; i < 3; i++)
            {
                ScrapItemHUDDisplay slot = hud.ScrapItemBoxes[i];
                if (slot?.UIContainer == null || slot.itemObjectContainer == null
                    || slot.headerText == null || slot.valueText == null)
                    return;
            }
            GameplayHudHost host = GameplayHudHost.Ensure(hud);
            if (host == null || host.RightStackLayer == null)
                return;
            if (_driver != null && _driver.Hud == hud && _driver.Host == host)
                return;
            if (_driver != null)
                _driver.StandDown();
            var root = new GameObject("Y4NGZ_ScrapCollected", typeof(RectTransform));
            root.transform.SetParent(host.RightStackLayer, false);
            // The overlapping tips are in the higher host layer. Stay behind them, and never
            // float a filled backing over the untouched vanilla item hologram.
            root.transform.SetAsFirstSibling();
            RectTransform rect = (RectTransform)root.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            _driver = root.AddComponent<ScrapCollectedDriver>();
            _driver.Initialize(hud, host, nextBoxIndex);
        }

        private static void OnChanged()
        {
            try { _driver?.Refresh(); }
            catch (Exception e) { Warn(e); }
        }

        // #1523 (H2): the active theme or its renderers changed; the driver re-resolves a bound slot.
        private static void OnThemePackagesChanged()
        {
            try { _driver?.OnThemePackagesChanged(); }
            catch (Exception e) { Warn(e); }
        }

        /// <summary>
        /// The three-card view as a theme attachment sees it, when <paramref name="root"/> is the live
        /// cards root; null otherwise.
        /// </summary>
        internal static IScrapCollectedThemeHost FindThemeHost(Transform root)
        {
            ScrapCollectedDriver driver = _driver;
            return driver != null && root != null && root == driver.transform && !driver.Ended ? driver : null;
        }

        /// <summary>True while a theme draws the cards and <paramref name="target"/> is under them (the preset walks skip it).</summary>
        internal static bool ThemeOwnsTransform(Transform target)
        {
            ScrapCollectedDriver driver = _driver;
            return driver != null && target != null && driver.ThemeOwns(target);
        }

        private static void Warn(Exception e)
        {
            if (_warned)
                return;
            _warned = true;
            UiPlugin.Log?.LogWarning($"[Y4NGZUI] Scrap popup chrome failed (further failures are not logged): {e}");
        }

        [HarmonyPatch]
        private static class ScrapCollectedPatches
        {
            [HarmonyPatch(typeof(HUDManager), "Start")]
            [HarmonyPostfix]
            private static void StartPostfix(HUDManager __instance, int ___nextBoxIndex) =>
                OnHudStart(__instance, ___nextBoxIndex);

            // Vanilla removes the queued item before it writes a card, so the item is read here, with the index it
            // is about to advance.
            [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.DisplayNewScrapFound))]
            [HarmonyPrefix]
            private static void DisplayPrefix(HUDManager __instance, int ___nextBoxIndex) =>
                OnStockPopupStarting(__instance, ___nextBoxIndex);

            // Postfix only: the original void writer has already queued its 3.5-second timer,
            // selected one of three stock slots and instantiated its hologram and sound.
            [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.DisplayNewScrapFound))]
            [HarmonyPostfix]
            [HarmonyPriority(Priority.Last)]
            private static void DisplayPostfix(HUDManager __instance, int ___nextBoxIndex) =>
                OnStockPopup(__instance, ___nextBoxIndex);
        }

        internal sealed class ScrapCollectedDriver : MonoBehaviour, IScrapCollectedThemeHost
        {
            private readonly ScrapCollectedSlotModel<Transform> _model = new ScrapCollectedSlotModel<Transform>();
            private readonly Slot[] _slots = new Slot[3];
            private readonly Vector3[] _corners = new Vector3[4];
            private bool _ended;
            private int _nextBoxIndex;
            // #1523 (H2): the theme's hold on the cards and the cue bookkeeping that goes with it.
            private readonly HudSurfaceSlot _themeSlot = new HudSurfaceSlot(HudSurface.ScrapCollected);
            private readonly ScrapCollectedCueGate _cues = new ScrapCollectedCueGate();
            private int _cueCard = -1;
            private bool _themeBound;

            internal HUDManager Hud { get; private set; }
            internal GameplayHudHost Host { get; private set; }

            internal void Initialize(HUDManager hud, GameplayHudHost host, int nextBoxIndex)
            {
                Hud = hud;
                Host = host;
                _nextBoxIndex = nextBoxIndex;
                for (int i = 0; i < _slots.Length; i++)
                    _slots[i] = new Slot(this, hud.ScrapItemBoxes[i], i);
                GameplayHudHost.LayoutChanged += OnLayoutChanged;
                Refresh();
            }

            // #1523 (H2): a theme re-fits its strokes and text sizes to the new canvas scale.
            private void OnLayoutChanged()
            {
                _themeSlot.Refresh();
            }

            internal void StockDisplayed(int nextBoxIndex)
            {
                if (_ended || Hud == null || nextBoxIndex == _nextBoxIndex)
                    return; // Empty/invalid vanilla queue: no slot was written.
                _nextBoxIndex = nextBoxIndex;
                int index = ScrapCollectedCards.CardFor(nextBoxIndex);
                _cues.Displayed(index);
                Slot slot = _slots[index];
                Transform child = slot.FindNewestSpawnedChild();
                if (child != null && child != slot.ObservedChild)
                {
                    slot.ObservedChild = child;
                    _model.Displayed(index, child);
                }
                Refresh();
            }

            internal void Refresh()
            {
                if (_ended || Hud == null || Host == null)
                    return;
                HudSurfaceOwnerKind ownerKind = HudSurfaceOwnership.OwnerOf(HudSurface.ScrapCollected).Kind;
                bool rendered = HudThemePackages.RendererFor(HudSurface.ScrapCollected) != null;
                // #1523 (H2): a lost surface unbinds first, so the theme's chrome is gone before any
                // stock hand-back below.
                bool owned = EventReceiptThemeRules.BindsSlot(ownerKind, rendered);
                SetThemeBound(owned);
                bool themed = _themeSlot.IsThemed;
                for (int i = 0; i < _slots.Length; i++)
                {
                    Slot slot = _slots[i];
                    ScrapCollectedSlotTransition state = _model.Update(i, slot.LiveChild, owned,
                        ownerKind == HudSurfaceOwnerKind.Stock, slot.SourceVisible);
                    if (state.Release)
                        slot.Hide(state.TintOnHandback);
                    if (state.Show)
                        slot.Show(state.Claim, themed);
                    if (_cues.Take(i, themed, state.Show))
                        PlayShowCue(i);
                }
            }

            // Bind and Unbind only on an ownership edge; a package change re-resolves through
            // OnThemePackagesChanged, never from the per-frame refresh.
            private void SetThemeBound(bool bind)
            {
                if (bind == _themeBound)
                    return;
                _themeBound = bind;
                if (bind)
                    _themeSlot.Bind(transform);
                else
                    _themeSlot.Unbind();
            }

            internal void OnThemePackagesChanged()
            {
                if (_ended)
                    return;
                if (_themeBound)
                    _themeSlot.SyncIfChanged();
                Refresh();
            }

            // One cue per new popup: the attachment animates that card's own chrome and text only.
            private void PlayShowCue(int card)
            {
                _cueCard = card;
                try { _themeSlot.PlayCue(HudMotionCue.Show); }
                finally { _cueCard = -1; }
            }

            internal bool Ended => _ended;

            internal bool ThemeOwns(Transform target) =>
                !_ended && _themeSlot.IsThemed && target.IsChildOf(transform);

            int IScrapCollectedThemeHost.CardCount => _slots.Length;

            RectTransform IScrapCollectedThemeHost.GetCardRect(int index) => _slots[index].Frame;

            TextMeshProUGUI IScrapCollectedThemeHost.GetCardHeader(int index) => _slots[index].Header;

            TextMeshProUGUI IScrapCollectedThemeHost.GetCardValue(int index) => _slots[index].Value;

            ScrapCollectedCardItem? IScrapCollectedThemeHost.GetCardItem(int index) =>
                CardItems.TryGet(index, out ScrapCollectedCardItem item) ? item : (ScrapCollectedCardItem?)null;

            Transform IScrapCollectedThemeHost.GetCardItemAnchor(int index) => _slots[index].ItemAnchor;

            int IScrapCollectedThemeHost.CueCard => _cueCard;

            private void LateUpdate()
            {
                if (_ended)
                    return;
                try { Refresh(); }
                catch (Exception e) { Warn(e); }
            }

            internal void ResetRound()
            {
                if (_ended)
                    return;
                _model.Clear();
                _cues.Clear();
                _nextBoxIndex = -1;
                for (int i = 0; i < _slots.Length; i++)
                    _slots[i].Hide(false);
            }

            internal void StandDown()
            {
                if (_ended)
                    return;
                _ended = true;
                // #1523 (H2): the theme lets go before any stock hand-back.
                _themeBound = false;
                _themeSlot.Unbind();
                GameplayHudHost.LayoutChanged -= OnLayoutChanged;
                for (int i = 0; i < _slots.Length; i++)
                {
                    _slots[i]?.Hide(false);
                    _slots[i]?.RemoveAddedGroups();
                }
                if (ReferenceEquals(_driver, this))
                    _driver = null;
                HudSuppressionRegistry.ReleaseAll(Holder);
                enabled = false;
                Destroy(gameObject);
            }

            private void OnDestroy()
            {
                StandDown();
            }

            private void Place(RectTransform target, RectTransform source)
            {
                source.GetWorldCorners(_corners);
                RectTransform parent = (RectTransform)target.parent;
                Vector3 leftBottom = parent.InverseTransformPoint(_corners[0]);
                Vector3 rightTop = parent.InverseTransformPoint(_corners[2]);
                target.anchoredPosition = new Vector2((leftBottom.x + rightTop.x) * 0.5f,
                    (leftBottom.y + rightTop.y) * 0.5f);
                target.sizeDelta = new Vector2(Mathf.Abs(rightTop.x - leftBottom.x),
                    Mathf.Abs(rightTop.y - leftBottom.y));
            }

            private static RectTransform MakeRect(string name, Transform parent)
            {
                var go = new GameObject(name, typeof(RectTransform));
                RectTransform rect = (RectTransform)go.transform;
                rect.SetParent(parent, false);
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                return rect;
            }

            private static TextMeshProUGUI MakeText(string name, Transform parent, TextMeshProUGUI stock)
            {
                RectTransform rect = MakeRect(name, parent);
                TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
                text.raycastTarget = false;
                text.font = stock.font;
                text.fontSharedMaterial = stock.fontSharedMaterial;
                text.fontStyle = stock.fontStyle;
                text.alignment = stock.alignment;
                text.enableWordWrapping = stock.enableWordWrapping;
                text.overflowMode = stock.overflowMode;
                return text;
            }

            private sealed class Slot
            {
                private readonly ScrapCollectedDriver _owner;
                private readonly ScrapItemHUDDisplay _stock;
                private readonly RectTransform _frame;
                private readonly TextMeshProUGUI _header;
                private readonly TextMeshProUGUI _value;
                private readonly List<CanvasGroup> _groups = new List<CanvasGroup>();
                private readonly List<bool> _addedGroups = new List<bool>();
                private readonly List<Graphic> _ancestorGraphics = new List<Graphic>();
                private readonly List<bool> _originalGraphicEnabled = new List<bool>();
                private readonly List<CanvasGroup> _animatedGroups = new List<CanvasGroup>();
                private readonly CanvasGroup _frameGroup;
                private bool _claimed;
                private object[] _scope;
                // Set while a theme draws the cards.
                private bool _themedApplied;
                // #1523 (T2): whether the unthemed card already has its bare style (white texts).
                private bool _bare;

                internal RectTransform Frame => _frame;
                internal TextMeshProUGUI Header => _header;
                internal TextMeshProUGUI Value => _value;
                internal Transform ItemAnchor => _stock.itemObjectContainer;

                internal Transform ObservedChild;
                internal Transform LiveChild => ObservedChild != null ? ObservedChild : null;

                internal Transform FindNewestSpawnedChild()
                {
                    Transform container = _stock.itemObjectContainer;
                    if (container == null)
                        return null;
                    // The prefab contains an authored HandBell. Instantiated objects carry
                    // the Unity (Clone) suffix; probe at attach and on each stock postfix,
                    // never during the frame loop.
                    for (int i = container.childCount - 1; i >= 0; i--)
                    {
                        Transform child = container.GetChild(i);
                        if (child != null && child.name.EndsWith("(Clone)", StringComparison.Ordinal))
                            return child;
                    }
                    return null;
                }
                internal bool SourceVisible => _stock.UIContainer != null
                    && _stock.UIContainer.gameObject.activeInHierarchy
                    && _stock.headerText != null && _stock.valueText != null;

                internal Slot(ScrapCollectedDriver owner, ScrapItemHUDDisplay stock, int index)
                {
                    _owner = owner;
                    _stock = stock;
                    ObservedChild = FindNewestSpawnedChild();
                    _frame = MakeRect("ScrapSlot" + index, owner.transform);
                    // The texts live in the measured stock footprint; nothing is ever parented to
                    // the stock hologram or animator.
                    _header = MakeText("Collected item", _frame, stock.headerText);
                    _value = MakeText("Collected value", _frame, stock.valueText);
                    _frameGroup = _frame.gameObject.AddComponent<CanvasGroup>();
                    Transform ancestor = stock.headerText.transform.parent;
                    while (ancestor != null && ancestor != owner.Host.SourceCanvas.transform)
                    {
                        CanvasGroup group = ancestor.GetComponent<CanvasGroup>();
                        if (group != null)
                            _animatedGroups.Add(group);
                        ancestor = ancestor.parent;
                    }
                    _frame.gameObject.SetActive(false);
                    CaptureStockChrome();
                }

                private void CaptureStockChrome()
                {
                    // A CanvasGroup on any hologram ancestor would hide the 3D model.
                    // Ancestor images can instead have only their own Graphic disabled.
                    Graphic[] graphics = _stock.UIContainer.GetComponentsInChildren<Graphic>(true);
                    var scoped = new List<object>(4);
                    for (int i = 0; i < graphics.Length; i++)
                    {
                        Graphic graphic = graphics[i];
                        if (graphic == null)
                            continue;
                        // v81: only BG, Frame, Value and Header are box chrome.
                        // Item/AnimContainer/MeshContainer stays wholly vanilla.
                        if ((graphic.transform.parent != _stock.UIContainer
                                && graphic.transform != _stock.UIContainer)
                            || (graphic != _stock.headerText && graphic != _stock.valueText
                                && graphic.name != "BG" && graphic.name != "Frame"))
                            continue;
                        bool inside = graphic.transform.IsChildOf(_stock.itemObjectContainer);
                        bool contains = _stock.itemObjectContainer.IsChildOf(graphic.transform);
                        if (ScrapCollectedChromeTarget.HideGraphicOnly(inside, contains))
                        {
                            _ancestorGraphics.Add(graphic);
                            _originalGraphicEnabled.Add(graphic.enabled);
                            scoped.Add(graphic);
                            continue;
                        }
                        if (!ScrapCollectedChromeTarget.ClaimCanvasGroup(inside, contains))
                            continue;
                        CanvasGroup group = graphic.GetComponent<CanvasGroup>();
                        bool added = group == null;
                        if (added)
                            group = graphic.gameObject.AddComponent<CanvasGroup>();
                        _groups.Add(group);
                        _addedGroups.Add(added);
                        scoped.Add(graphic);
                    }
                    // Some prefab variants put the text outside UIContainer. Both are still
                    // stock chrome, never model art, and have to be scoped into the handback.
                    CaptureText(_stock.headerText, scoped);
                    CaptureText(_stock.valueText, scoped);
                    _scope = scoped.ToArray();
                }

                private void CaptureText(TextMeshProUGUI text, List<object> scoped)
                {
                    if (text == null || scoped.Contains(text)
                        || text.transform.IsChildOf(_stock.itemObjectContainer)
                        || _stock.itemObjectContainer.IsChildOf(text.transform))
                        return;
                    CanvasGroup group = text.GetComponent<CanvasGroup>();
                    bool added = group == null;
                    if (added)
                        group = text.gameObject.AddComponent<CanvasGroup>();
                    _groups.Add(group);
                    _addedGroups.Add(added);
                    scoped.Add(text);
                }

                internal void Show(bool claim, bool themed)
                {
                    if (claim)
                    {
                        for (int i = 0; i < _groups.Count; i++)
                            HudSuppressionRegistry.Suppress(_groups[i], Holder);
                        for (int i = 0; i < _ancestorGraphics.Count; i++)
                            if (_ancestorGraphics[i] != null)
                                _ancestorGraphics[i].enabled = false;
                        _claimed = true;
                    }
                    else
                    {
                        for (int i = 0; i < _groups.Count; i++)
                            if (_groups[i] != null && _groups[i].alpha != 0f)
                                HudSuppressionRegistry.Suppress(_groups[i], Holder);
                    }
                    if (!_frame.gameObject.activeSelf)
                        _frame.gameObject.SetActive(true);
                    if (themed != _themedApplied)
                        ApplyThemed(themed);
                    _owner.Place(_frame, _stock.UIContainer);
                    _owner.Place(_header.rectTransform, _stock.headerText.rectTransform);
                    _owner.Place(_value.rectTransform, _stock.valueText.rectTransform);
                    if (_header.text != _stock.headerText.text)
                        _header.text = _stock.headerText.text;
                    if (_value.text != _stock.valueText.text)
                        _value.text = _stock.valueText.text;
                    if (!themed)
                    {
                        if (!_bare)
                            ApplyBare();
                        float headerSize = _stock.headerText.fontSize;
                        float valueSize = _stock.valueText.fontSize;
                        if (_header.fontSize != headerSize)
                            _header.fontSize = headerSize;
                        if (_value.fontSize != valueSize)
                            _value.fontSize = valueSize;
                        if (_header.alignment != _stock.headerText.alignment)
                            _header.alignment = _stock.headerText.alignment;
                        if (_value.alignment != _stock.valueText.alignment)
                            _value.alignment = _stock.valueText.alignment;
                    }
                    // The animator changes the vanilla container alpha and position. Copy both
                    // live (rather than starting a competing 3.5-second timer or motion curve).
                    float alpha = _stock.headerText.color.a;
                    for (int i = 0; i < _animatedGroups.Count; i++)
                        if (_animatedGroups[i] != null)
                            alpha *= _animatedGroups[i].alpha;
                    if (_frameGroup.alpha != alpha)
                        _frameGroup.alpha = alpha;
                }

                // #1523 (H2): a theme draws the card's chrome; an edge either way re-applies the bare
                // style on the next unthemed show, after the attachment restored the texts.
                private void ApplyThemed(bool themed)
                {
                    _themedApplied = themed;
                    _bare = false;
                }

                // #1523 (T2): unthemed, the card draws no chrome: its two texts in white.
                private void ApplyBare()
                {
                    _bare = true;
                    _header.color = _value.color = Color.white;
                }

                internal void Hide(bool tintStock)
                {
                    if (_frame != null && _frame.gameObject.activeSelf)
                        _frame.gameObject.SetActive(false);
                    if (!_claimed)
                        return;
                    _claimed = false;
                    if (tintStock)
                        StockHudHandback.HandBack(_scope, Release);
                    else
                        Release();
                }

                private void Release()
                {
                    for (int i = 0; i < _groups.Count; i++)
                        HudSuppressionRegistry.Release(_groups[i], Holder);
                    for (int i = 0; i < _ancestorGraphics.Count; i++)
                    {
                        Graphic graphic = _ancestorGraphics[i];
                        if (graphic != null)
                            graphic.enabled = _originalGraphicEnabled[i];
                    }
                }

                internal void RemoveAddedGroups()
                {
                    for (int i = 0; i < _groups.Count; i++)
                    {
                        CanvasGroup group = _groups[i];
                        if (_addedGroups[i] && group != null && !HudSuppressionRegistry.IsSuppressed(group))
                            UnityEngine.Object.DestroyImmediate(group);
                    }
                }
            }
        }
    }
}
