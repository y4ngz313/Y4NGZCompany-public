using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 F1: the binding for one stock settings menu. It lives on the "&gt; HUD settings"
    /// entry button, which is active exactly while the settings root is, so OnEnable means
    /// "settings opened". The HUD page is a KeybindsPanel-style sibling; opening it never rereads
    /// config, so staged HUD edits survive opening it. Its own Back drops them (#1884, `BackOutOfPage`).
    /// </summary>
    internal sealed class NativeHudSettingsPanel : MonoBehaviour
    {
        internal RectTransform Root;
        internal Transform KeybindsPanel;
        internal Transform ConfirmPanel;
        internal Button EntryButton;
        /// <summary>Hides the entry while it does not fit its box; the GameObject stays active as the open hook.</summary>
        internal CanvasGroup EntryGroup;
        /// <summary>The stock "&gt; Change keybinds" button the entry was cloned from; null for the fallback entry.</summary>
        internal Button EntryTemplate;
        /// <summary>#1523 W7: the frame of the vanilla DISPLAY box whose last row the entry is.</summary>
        internal Image BoxFrame;
        /// <summary>#1523 W7: every rect the last placement changed, with its pose before; undone before the next one.</summary>
        internal readonly List<NativeSettingsRectPose> Placed = new List<NativeSettingsRectPose>();
        internal GameObject Page;
        /// <summary>#1523: the opaque page backdrop over the whole settings root, under the cover.</summary>
        internal RectTransform Backdrop;
        internal RectTransform Viewport;
        internal RectTransform Content;
        internal ScrollRect Scroll;
        internal RectMask2D Mask;
        /// <summary>#1523 M1: the page's vertical scrollbar (active only while the plan scrolls).</summary>
        internal Scrollbar Scrollbar;
        internal NativeSettingsViewportSnap ViewportSnap;
        internal NativeSettingsScrollbarSnap ScrollbarSnap;
        internal NativeHudSettingsPageCloser PageCloser;
        internal TMP_Dropdown DropdownTemplate;
        internal float DropdownWidth;
        internal TMP_Text LabelTemplate;
        internal TMP_Text HeaderTemplate;
        internal Image FrameTemplate;
        internal Selectable FirstControl;
        /// <summary>#1882 (S5): the one help line above the footer; <see cref="NativeSettingsHelpLine"/> fills it.</summary>
        internal TMP_Text HelpLine;
        /// <summary>#1882 (S5): the row under the pointer (its label or control); null while none is.</summary>
        internal NativeHudSettingsRow HoveredRow;
        internal readonly List<NativeHudSettingsRow> Rows = new List<NativeHudSettingsRow>();
        internal readonly List<NativeHudSettingsColumn> Columns = new List<NativeHudSettingsColumn>();
        internal bool Ready;
        private bool _subscribed;

        private void OnEnable()
        {
            if (!_subscribed)
            {
                UiTheme.ThemeChanged += OnThemeChanged;
                _subscribed = true;
            }
            if (Ready)
                NativeHudColorSettings.OnSettingsOpened(this);
            ApplyTheme();
        }

        private void OnDisable()
        {
            if (!_subscribed)
                return;
            UiTheme.ThemeChanged -= OnThemeChanged;
            _subscribed = false;
        }

        internal void ApplyTheme()
        {
            foreach (NativeHudSettingsColumn column in Columns)
            {
                if (column.Header != null)
                    column.Header.color = UiTheme.Accent;
                if (column.BorderLines == null)
                    continue;
                Color border = UiTheme.White;
                border.a = 0.88f;
                foreach (Image line in column.BorderLines)
                    if (line != null) line.color = border;
            }
            foreach (NativeHudSettingsRow row in Rows)
            {
                // #1882 (S3): a row under a master that is off is dimmed; its control is not interactable.
                Color text = UiTheme.White;
                if (!row.Active)
                    text.a *= NativeHudColorSettings.InactiveRowAlpha;
                if (row.Label != null) row.Label.color = text;
                if (row.Dropdown != null && row.Dropdown.captionText != null)
                    row.Dropdown.captionText.color = text;
                if (row.ValueLabel != null) row.ValueLabel.color = text;
                if (row.Background != null) row.Background.color = UiTheme.Dim;
                if (row.Fill != null) row.Fill.color = UiTheme.Accent;
                if (row.Handle != null) row.Handle.color = UiTheme.White;
            }
            if (HelpLine != null)
                HelpLine.color = UiTheme.White;
        }

        private void OnThemeChanged(HudColorPreset preset) => ApplyTheme();
    }

    /// <summary>
    /// Sits on the stock confirm-changes panel. Vanilla raises that panel inside the same
    /// settings root (Escape with staged changes), beneath the later-appended HUD page, so the
    /// page steps aside and the prompt stays visible.
    /// </summary>
    internal sealed class NativeHudSettingsPageCloser : MonoBehaviour
    {
        internal GameObject Page;

        private void OnEnable()
        {
            if (Page != null && Page.activeSelf)
                Page.SetActive(false);
        }
    }

    internal sealed class NativeHudSettingsColumn
    {
        internal RectTransform Frame;
        internal Image[] BorderLines;
        internal TMP_Text Header;
    }

    internal sealed class NativeHudSettingsRow
    {
        internal string Id;
        /// <summary>The descriptor this row shows; its description is read again each time the help line picks the row.</summary>
        internal HudSettingsControl Descriptor;
        /// <summary>#1882 (S5): the descriptor's current description, shown on the help line while the row is current.</summary>
        internal string Description => Descriptor != null ? Descriptor.Description : string.Empty;
        internal TMP_Text Label;
        internal TMP_Text ValueLabel;
        internal TMP_Dropdown Dropdown;
        internal Toggle Toggle;
        internal Slider Slider;
        internal Selectable Control;
        internal Image Background;
        internal Image Fill;
        internal Image Handle;
        /// <summary>#1523 V1: whether the row is laid out; a hidden row takes no slot on the page.</summary>
        internal bool Shown = true;
        /// <summary>#1882 (S3): whether the row takes edits (every master above it stages on); an inactive row is dimmed.</summary>
        internal bool Active = true;
    }

    /// <summary>#1523 W7: a rect's anchored position and size before the entry placement changed them.</summary>
    internal readonly struct NativeSettingsRectPose
    {
        internal readonly RectTransform Rect;
        private readonly Vector2 _position;
        private readonly Vector2 _size;

        internal NativeSettingsRectPose(RectTransform rect)
        {
            Rect = rect;
            _position = rect.anchoredPosition;
            _size = rect.sizeDelta;
        }

        internal void Restore()
        {
            if (Rect == null)
                return;
            Rect.anchoredPosition = _position;
            Rect.sizeDelta = _size;
        }
    }

    internal static class NativeHudColorSettings
    {
        private const string EntryName = "Y4NGZ_HudSettingsButton";
        private const string PageName = "Y4NGZ_HudSettingsPage";
        private const string EntryText = "> HUD settings";
        private const string PageTitle = "HUD SETTINGS";
        private const string BackText = "> Back";
        private const string ConfirmText = "> Confirm";
        private const string ResetText = "> Reset to defaults";

        // Page content inset from the page edges, and its gap to the title and the Back button.
        private const float PageInset = 16f;
        private const float PageGap = 8f;
        // #1882 (S5): the help line sits this far above the footer buttons and below the content area.
        private const float HelpGap = 4f;
        // #1882 (S5): the help line auto-sizes down to this share of the row text size before its ellipsis.
        private const float HelpMinSizeScale = 0.85f;
        private const float FallbackTitleHeight = 30f;
        // Float noise between a measured entry graphic's edge and the box frame's inset edge.
        private const float EdgeTolerance = 0.01f;
        private const float BorderThickness = 2f;
        private const float ToggleCheckInset = 4f;
        /// <summary>#1882 (S3): the text alpha of a row whose master is off.</summary>
        internal const float InactiveRowAlpha = 0.45f;
        // Stock Slider/Background is 160x10 inside a 20-tall slider; the handle keeps S1's bar shape
        // (NativeSettingsLayout.SliderTrackHeight / SliderHandleWidth / SliderHandleHeight).
        // LC v81 KeybindsPanel/Back is anchored bottom-left at (33.2, 5); KeybindsPanel/BG color.
        private static readonly Vector2 FallbackBackPosition = new Vector2(33.2f, 5f);
        private static readonly Color FallbackCoverColor = new Color(0.133f, 0.096f, 0.090f, 0.992f);

        private static readonly List<NativeHudSettingsPanel> Bindings = new List<NativeHudSettingsPanel>();
        private static readonly List<LayoutBox> Obstacles = new List<LayoutBox>();
        // #1523 W7: the Graphic behind each Obstacles box, the indices of the block the grown box pushes down,
        // the transforms that carry that block, and the entry's graphics; reused by every placement.
        private static readonly List<Graphic> ObstacleGraphics = new List<Graphic>();
        private static readonly List<int> ShiftedGraphics = new List<int>();
        private static readonly List<RectTransform> ShiftUnits = new List<RectTransform>();
        private static readonly List<Graphic> EntryGraphics = new List<Graphic>();
        private static readonly Vector3[] Corners = new Vector3[4];
        private static readonly HashSet<string> WarnedFallbacks = new HashSet<string>(StringComparer.Ordinal);
        private static NativeSettingsRegistry _registry;
        /// <summary>#1884 (R2b): who set the game's one unsaved flag; <see cref="NativeHudColorMarkPatch"/> feeds it.</summary>
        internal static readonly NativeSettingsDirtyLedger Ledger = new NativeSettingsDirtyLedger();
        // #1884 (R2b): the game's private flag setter, bound by InstallMarkHook; Back calls it with false.
        internal const string MarkMethodName = "SetChangesNotAppliedTextVisible";
        private static Action<IngamePlayerSettings, bool> _setChangesNotApplied;

        internal static void Initialize(NativeSettingsRegistry registry)
        {
            _registry = registry;
            _registry.Registered += OnRegistered;
            _registry.Replaced += OnReplaced;
            // #1882 (S4): the rows' availability rules ask these on every visibility check.
            NativeSettingsAvailability.PluginLoaded = guid => BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey(guid);
            NativeSettingsAvailability.WeaponProviderRegistered = () => CombatReticleProvider.IsRegistered;
            NativeSettingsAvailability.VisorStackCannotRun = () => VisorPostFxHost.StagesCannotRun;
        }

        internal static void Shutdown()
        {
            for (int i = Bindings.Count - 1; i >= 0; i--)
            {
                NativeHudSettingsPanel panel = Bindings[i];
                if (panel == null)
                    continue;
                // #1523 W7: the DISPLAY frame and the block it pushed down go back before our objects go.
                RestorePlacement(panel);
                GameObject page = panel.Page;
                panel.gameObject.SetActive(false);
                foreach (NativeHudSettingsRow row in panel.Rows)
                {
                    if (row.Dropdown != null) row.Dropdown.onValueChanged.RemoveAllListeners();
                    if (row.Toggle != null) row.Toggle.onValueChanged.RemoveAllListeners();
                    if (row.Slider != null) row.Slider.onValueChanged.RemoveAllListeners();
                }
                if (panel.PageCloser != null)
                    UnityEngine.Object.Destroy(panel.PageCloser);
                // Destroy is deferred until end of frame; detach our children now so the
                // menu and other mods' controls retain their relative sibling order.
                if (page != null)
                {
                    page.SetActive(false);
                    page.transform.SetParent(null, false);
                    UnityEngine.Object.Destroy(page);
                }
                panel.transform.SetParent(null, false);
                UnityEngine.Object.Destroy(panel.gameObject);
            }
            if (_registry != null)
            {
                _registry.Registered -= OnRegistered;
                _registry.Replaced -= OnReplaced;
            }
            Bindings.Clear();
            NativeSettingsAvailability.Clear();
            _registry = null;
        }

        internal static void OpenPanel()
        {
            if (_registry == null)
                return;
            _registry.Open();
            RefreshControls();
        }

        internal static void OnSettingsOpened(NativeHudSettingsPanel panel)
        {
            // Re-place on every open, from the vanilla layout, so controls another mod added since are respected.
            ShowEntryInBox(panel);
            OpenPanel();
        }

        // The entry sits among the root's children after its template and box frame and before the stock keybinds
        // and confirm panels, which stay active under their screens and must cover it.
        private static void OrderEntry(NativeHudSettingsPanel panel)
        {
            Transform root = panel.Root;
            Transform self = panel.transform;
            Transform template = panel.EntryTemplate != null ? panel.EntryTemplate.transform : null;
            Transform frame = panel.BoxFrame != null ? panel.BoxFrame.transform : null;
            int entry = self.GetSiblingIndex();
            int index = NativeSettingsLayout.EntrySiblingIndex(entry, RootChildIndex(root, template),
                RootChildIndex(root, frame), RootChildIndex(root, panel.KeybindsPanel),
                RootChildIndex(root, panel.ConfirmPanel));
            if (index >= 0 && index != entry)
                self.SetSiblingIndex(index);
        }

        private static int RootChildIndex(Transform root, Transform member)
        {
            for (Transform current = member; current != null; current = current.parent)
            {
                if (current.parent == root)
                    return current.GetSiblingIndex();
            }
            return -1;
        }

        // The entry shows only when it fits its box. Otherwise the menu stays vanilla, the entry hidden, and one
        // warning names what blocked it.
        private static void ShowEntryInBox(NativeHudSettingsPanel panel)
        {
            OrderEntry(panel);
            bool placed = PlaceEntry(panel, out string refusal);
            SetEntryShown(panel, placed);
            if (!placed)
                WarnOnce($"Native HUD settings could not fit the '> HUD settings' row in the {NativeSettingsLayout.HudEntryBoxTitle} box: {refusal}; the row is hidden until a later open fits it.");
        }

        // Never SetActive: the entry's OnEnable is the settings-open hook.
        private static void SetEntryShown(NativeHudSettingsPanel panel, bool shown)
        {
            CanvasGroup group = panel.EntryGroup;
            if (group == null)
                return;
            group.alpha = shown ? 1f : 0f;
            group.interactable = shown;
            group.blocksRaycasts = shown;
        }

        private static void OnRegistered()
        {
            for (int i = Bindings.Count - 1; i >= 0; i--)
            {
                NativeHudSettingsPanel panel = Bindings[i];
                if (panel == null)
                {
                    Bindings.RemoveAt(i);
                    continue;
                }
                AddRows(panel);
                Layout(panel);
            }
            RefreshControls();
        }

        // #1523 V1: a rebuilt descriptor (the Theme row after a theme package change) replaces its
        // live dropdown's options. Rows are index-aligned with the registry's entries.
        private static void OnReplaced(string id)
        {
            for (int i = Bindings.Count - 1; i >= 0; i--)
            {
                NativeHudSettingsPanel panel = Bindings[i];
                if (panel == null)
                {
                    Bindings.RemoveAt(i);
                    continue;
                }
                for (int index = 0; index < panel.Rows.Count; index++)
                {
                    NativeHudSettingsRow row = panel.Rows[index];
                    if (row.Dropdown == null || !string.Equals(row.Id, id, StringComparison.OrdinalIgnoreCase)
                        || !(_registry.ControlAt(index) is HudSettingsDropdown descriptor))
                        continue;
                    row.Dropdown.ClearOptions();
                    row.Dropdown.AddOptions(new List<string>(descriptor.Options));
                }
            }
            RefreshControls();
        }

        internal static void Inject(QuickMenuManager menu)
        {
            if (menu != null)
                TryInject(menu.transform, menu.settingsPanel, menu.KeybindsPanel, menu.PleaseConfirmChangesSettingsPanel);
        }

        internal static void Inject(MenuManager menu)
        {
            // The InitSceneLaunchOptions MenuManager has no settings screen.
            if (menu != null && !menu.isInitScene)
                TryInject(menu.transform, null, menu.KeybindsPanel, menu.PleaseConfirmChangesSettingsPanel);
        }

        internal static void RefreshControls()
        {
            if (_registry == null)
                return;
            for (int i = Bindings.Count - 1; i >= 0; i--)
            {
                NativeHudSettingsPanel panel = Bindings[i];
                if (panel == null)
                {
                    Bindings.RemoveAt(i);
                    continue;
                }
                bool relayout = false;
                for (int index = 0; index < panel.Rows.Count; index++)
                {
                    NativeHudSettingsRow row = panel.Rows[index];
                    bool visible = _registry.IsVisible(row.Id);
                    relayout |= visible != row.Shown;
                    // #1882 (S3): a row under a master staged off keeps its value but is dimmed and takes no edits.
                    bool active = visible && _registry.IsActive(row.Id);
                    row.Active = active;
                    if (row.Dropdown != null)
                    {
                        SyncOptions(row, index < _registry.Count ? _registry.ControlAt(index) as HudSettingsDropdown : null);
                        row.Dropdown.SetValueWithoutNotify(_registry.GetDropdown(row.Id));
                        row.Dropdown.RefreshShownValue();
                        row.Dropdown.interactable = active;
                    }
                    if (row.Toggle != null)
                    {
                        row.Toggle.SetIsOnWithoutNotify(_registry.GetToggle(row.Id));
                        row.Toggle.interactable = active;
                    }
                    if (row.Slider != null)
                    {
                        row.Slider.SetValueWithoutNotify(_registry.GetSlider(row.Id));
                        row.Slider.interactable = active;
                        row.ValueLabel.text = row.Slider.value.ToString(row.Slider.wholeNumbers ? "0" : "0.##");
                    }
                }
                // A staged theme change shows or hides the theme-limited rows (color preset, scan, ...); close the page up.
                if (relayout)
                    Layout(panel);
                panel.ApplyTheme();
            }
        }

        // #1882 (R2b): a descriptor whose options follow its saved value (the Hide HUD key's off-list key) re-reads them
        // on each read of the registry; the live dropdown is rebuilt only when its options differ. Rows are index-aligned
        // with the registry's entries.
        private static void SyncOptions(NativeHudSettingsRow row, HudSettingsDropdown descriptor)
        {
            if (descriptor == null || !string.Equals(descriptor.Id, row.Id, StringComparison.OrdinalIgnoreCase))
                return;

            List<TMP_Dropdown.OptionData> shown = row.Dropdown.options;
            IReadOnlyList<string> options = descriptor.Options;
            bool same = shown.Count == options.Count;
            for (int i = 0; same && i < options.Count; i++)
                same = string.Equals(shown[i].text, options[i], StringComparison.Ordinal);
            if (same)
                return;

            row.Dropdown.ClearOptions();
            row.Dropdown.AddOptions(new List<string>(options));
        }

        private static void TryInject(Transform manager, GameObject settingsPanel, GameObject keybindsPanel,
            GameObject confirmPanel)
        {
            if (_registry == null)
                return;
            // #1523 F1: the main-menu MenuManager is a sibling of its settings subtree, so the root
            // comes from the menu's own panel references, never from the manager's transform.
            var root = NativeSettingsLayout.ResolveSettingsRoot(manager, TransformOf(settingsPanel),
                TransformOf(keybindsPanel), TransformOf(confirmPanel), child => child.parent) as RectTransform;
            if (root == null || root.GetComponentInChildren<NativeHudSettingsPanel>(true) != null)
                return;

            SettingsOption templateOption = FindDropdownTemplate(root);
            if (templateOption == null)
            {
                UiPlugin.Log?.LogWarning("Native HUD settings could not find a dropdown template in the settings menu.");
                return;
            }
            TMP_Dropdown templateDropdown = templateOption.GetComponentInChildren<TMP_Dropdown>(true);
            if (templateDropdown == null)
                return;

            Transform keybinds = TransformOf(keybindsPanel);
            Transform confirm = TransformOf(confirmPanel);
            // #1523 W7: the entry is the last row of the vanilla DISPLAY box; a menu without that box stays untouched.
            Image boxFrame = FindEntryBox(root, keybinds, confirm);
            if (boxFrame == null)
            {
                WarnOnce($"Native HUD settings found no {NativeSettingsLayout.HudEntryBoxTitle} box in the settings menu; the '> HUD settings' row was not added.");
                return;
            }
            TMP_Text labelTemplate = FindRowLabelText(templateOption.transform, templateDropdown);
            TMP_Text headerTemplate = FindText(root, "GRAPHICS") ?? labelTemplate;
            Image frameTemplate = FindSectionFrame(root, keybinds, confirm);
            Button entryTemplate = FindEntryTemplate(root, keybindsPanel);

            Button entry;
            if (entryTemplate != null)
            {
                entry = CloneButton(entryTemplate, root, EntryName);
                TMP_Text entryLabel = entry.GetComponentInChildren<TMP_Text>(true);
                if (entryLabel != null)
                {
                    entryLabel.text = EntryText;
                    // One line: the box can make the entry narrower than its template.
                    entryLabel.enableWordWrapping = false;
                }
            }
            else
            {
                WarnOnce("Native HUD settings found no '> Change keybinds' button to clone in the settings menu; adding a plain '> HUD settings' button instead.");
                entry = CreateButton(root, EntryName, labelTemplate, EntryText);
            }

            var panel = entry.gameObject.AddComponent<NativeHudSettingsPanel>();
            panel.Root = root;
            panel.KeybindsPanel = keybinds;
            panel.ConfirmPanel = confirm;
            panel.EntryButton = entry;
            panel.EntryTemplate = entryTemplate;
            panel.BoxFrame = boxFrame;
            // Stock buttons carry no CanvasGroup; a fresh one at its defaults (alpha 1, interactable,
            // raycasts) leaves the entry's look unchanged while it fits its box.
            panel.EntryGroup = entry.GetComponent<CanvasGroup>();
            if (panel.EntryGroup == null)
                panel.EntryGroup = entry.gameObject.AddComponent<CanvasGroup>();
            ShowEntryInBox(panel);

            panel.DropdownTemplate = templateDropdown;
            panel.DropdownWidth = BoxIn(root, (RectTransform)templateDropdown.transform).Width;
            panel.LabelTemplate = labelTemplate;
            panel.HeaderTemplate = headerTemplate;
            panel.FrameTemplate = frameTemplate;
            BuildPage(panel, entryTemplate);
            entry.onClick.AddListener(() => OpenPage(panel));
            if (confirm != null)
            {
                panel.PageCloser = confirm.gameObject.AddComponent<NativeHudSettingsPageCloser>();
                panel.PageCloser.Page = panel.Page;
            }

            Bindings.Add(panel);
            panel.Ready = true;
            if (panel.isActiveAndEnabled)
                OpenPanel();
            AddRows(panel);
            Layout(panel);
            RefreshControls();
        }

        private static void OpenPage(NativeHudSettingsPanel panel)
        {
            if (panel == null || panel.Page == null)
                return;
            panel.Page.SetActive(true);
            // Measure the labels and size the backdrop while the page is live.
            if (_registry != null)
                Layout(panel);
            RefreshControls();
            if (panel.FirstControl != null)
                panel.FirstControl.Select();
        }

        // #1884 (R2b): the page's own Back drops its staged edits (sibling rows too) and restores their previews, then
        // clears the game's unsaved flag when only the page set it, so the stock Back reads BACK again. It never calls
        // the game's Save or Discard: unsaved stock edits stay staged and keep the stock Back at DISCARD.
        private static void BackOutOfPage(NativeHudSettingsPanel panel)
        {
            if (_registry != null)
            {
                IngamePlayerSettings settings = IngamePlayerSettings.Instance;
                bool clear = NativeSettingsPageBack.Run(_registry, Ledger, settings != null && settings.changesNotApplied);
                RefreshControls();
                if (clear)
                {
                    try { _setChangesNotApplied(settings, false); }
                    catch (Exception e) { UiPlugin.Log?.LogDebug($"Could not clear the HUD settings' unsaved mark: {e.Message}"); }
                }
            }
            ClosePage(panel);
        }

        private static void ClosePage(NativeHudSettingsPanel panel)
        {
            if (panel == null || panel.Page == null)
                return;
            panel.Page.SetActive(false);
            // A hidden entry (it did not fit its box on this open) must not take focus: fall back to the stock
            // "> Change keybinds" button, else clear the selection.
            if (panel.EntryButton != null && (panel.EntryGroup == null || panel.EntryGroup.interactable))
                panel.EntryButton.Select();
            else if (panel.EntryTemplate != null && panel.EntryTemplate.gameObject.activeInHierarchy)
                panel.EntryTemplate.Select();
            else if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);
        }

        private static void AddRows(NativeHudSettingsPanel panel)
        {
            for (int index = panel.Rows.Count; index < _registry.Count; index++)
            {
                HudSettingsControl descriptor = _registry.ControlAt(index);
                var row = new NativeHudSettingsRow { Id = descriptor.Id, Descriptor = descriptor };
                // Sections are boxed column headers, so the row shows the descriptor's own label.
                row.Label = CreateStyledText(panel.Content, "SettingLabel", panel.LabelTemplate,
                    descriptor.Label, TextAlignmentOptions.Left, NativeSettingsPageMetrics.TextScale);
                // #1523: a label wraps at its planned box's width, and Layout caps it at the planned
                // lines, so no line runs under the control and no third line spills. Overflow, not
                // Ellipsis: Ellipsis blanks a label whose font line is taller than its box.
                row.Label.enableWordWrapping = true;
                if (descriptor is HudSettingsDropdown dropdown)
                    AddDropdown(panel, row, dropdown);
                else if (descriptor is HudSettingsToggle)
                    AddToggle(panel, row);
                else if (descriptor is HudSettingsSlider slider)
                    AddSlider(panel, row, slider);
                // #1882 (S5): pointing at the label or the control makes the row the help line's; the label takes
                // raycasts for that alone (it has no click handler, so a click or the wheel passes on up).
                row.Label.raycastTarget = true;
                NativeSettingsRowHover.Attach(row.Label.gameObject, panel, row);
                if (row.Control != null)
                    NativeSettingsRowHover.Attach(row.Control.gameObject, panel, row);
                panel.Rows.Add(row);
            }
        }

        private static void AddDropdown(NativeHudSettingsPanel panel, NativeHudSettingsRow row,
            HudSettingsDropdown descriptor)
        {
            TMP_Dropdown dropdown = CloneDropdown(panel.Content, panel.DropdownTemplate);
            dropdown.onValueChanged = new TMP_Dropdown.DropdownEvent();
            dropdown.ClearOptions();
            dropdown.AddOptions(new List<string>(descriptor.Options));
            dropdown.onValueChanged.AddListener(value =>
            {
                if (_registry.SetDropdown(row.Id, value))
                {
                    RefreshControls();
                    MarkDirty();
                }
            });
            Navigation navigation = dropdown.navigation;
            navigation.mode = Navigation.Mode.Automatic;
            dropdown.navigation = navigation;
            row.Dropdown = dropdown;
            row.Control = dropdown;
        }

        private static void AddToggle(NativeHudSettingsPanel panel, NativeHudSettingsRow row)
        {
            RectTransform rect = CreateChild("SettingToggle", panel.Content);
            Image background = CreateImage(rect, "Background");
            Stretch(background.rectTransform, 0f);
            Image check = CreateImage(background.rectTransform, "Checkmark");
            Stretch(check.rectTransform, ToggleCheckInset);
            row.Background = background;
            row.Fill = check;
            row.Toggle = rect.gameObject.AddComponent<Toggle>();
            row.Toggle.targetGraphic = row.Background;
            row.Toggle.graphic = row.Fill;
            row.Toggle.onValueChanged.AddListener(value =>
            {
                if (_registry.SetToggle(row.Id, value))
                {
                    RefreshControls();
                    MarkDirty();
                }
            });
            row.Control = row.Toggle;
        }

        private static void AddSlider(NativeHudSettingsPanel panel, NativeHudSettingsRow row,
            HudSettingsSlider descriptor)
        {
            row.ValueLabel = CreateStyledText(panel.Content, "SettingValue", panel.LabelTemplate,
                string.Empty, TextAlignmentOptions.Right, NativeSettingsPageMetrics.TextScale);
            RectTransform rect = CreateChild("SettingSlider", panel.Content);
            Image background = CreateImage(rect, "Background");
            RectTransform backRect = background.rectTransform;
            backRect.anchorMin = new Vector2(0f, 0.5f);
            backRect.anchorMax = new Vector2(1f, 0.5f);
            backRect.sizeDelta = new Vector2(0f, NativeSettingsLayout.SliderTrackHeight);
            Image fill = CreateImage(rect, "Fill");
            RectTransform fillRect = fill.rectTransform;
            fillRect.anchorMin = new Vector2(0f, 0.5f);
            fillRect.anchorMax = new Vector2(0f, 0.5f);
            // The Slider stretches the fill's and the handle's y anchors; FitSliderParts sets their height.
            fillRect.sizeDelta = Vector2.zero;
            Image handle = CreateImage(rect, "Handle");
            RectTransform handleRect = handle.rectTransform;
            handleRect.anchorMin = new Vector2(0f, 0.5f);
            handleRect.anchorMax = new Vector2(0f, 0.5f);
            handleRect.sizeDelta = new Vector2(NativeSettingsLayout.SliderHandleWidth, 0f);
            row.Background = background;
            row.Fill = fill;
            row.Handle = handle;
            row.Slider = rect.gameObject.AddComponent<Slider>();
            row.Slider.minValue = descriptor.Min;
            row.Slider.maxValue = descriptor.Max;
            // #1882 (S9): a whole-step slider over whole bounds (the low-health threshold) drags and reads in whole numbers.
            row.Slider.wholeNumbers = descriptor.Step == 1f
                && descriptor.Min == Mathf.Round(descriptor.Min) && descriptor.Max == Mathf.Round(descriptor.Max);
            row.Slider.fillRect = fillRect;
            row.Slider.handleRect = handleRect;
            row.Slider.targetGraphic = row.Handle;
            row.Slider.onValueChanged.AddListener(value =>
            {
                if (_registry.SetSlider(row.Id, value))
                {
                    RefreshControls();
                    MarkDirty();
                }
            });
            row.Control = row.Slider;
        }

        /// <summary>
        /// Re-runs the page planner for every shown row; called on inject, on each registration, on
        /// each page open and when a row is shown or hidden. #1523 V1: a hidden row (a theme-limited row
        /// under another theme) is deactivated and takes no slot, so the boxed columns close up without a gap.
        /// #1523 SE: each shown label is measured here and the backdrop re-spans the settings root.
        /// </summary>
        private static void Layout(NativeHudSettingsPanel panel)
        {
            var shown = new List<int>(panel.Rows.Count);
            for (int index = 0; index < panel.Rows.Count; index++)
            {
                NativeHudSettingsRow row = panel.Rows[index];
                row.Shown = _registry.IsVisible(row.Id);
                SetRowActive(row, row.Shown);
                if (row.Shown)
                    shown.Add(index);
            }

            var rowSections = new string[shown.Count];
            var rowIds = new string[shown.Count];
            for (int index = 0; index < rowSections.Length; index++)
            {
                rowSections[index] = _registry.SectionAt(shown[index]);
                rowIds[index] = panel.Rows[shown[index]].Id;
            }
            // #1882 (S1): the page's own section and row order, never registration order.
            List<List<int>> members = NativeSettingsLayout.GroupBySection(rowSections, rowIds);

            var inputs = new List<IReadOnlyList<NativeSettingsRowInput>>(members.Count);
            foreach (List<int> section in members)
            {
                var sectionInputs = new NativeSettingsRowInput[section.Count];
                for (int i = 0; i < section.Count; i++)
                {
                    int index = shown[section[i]];
                    sectionInputs[i] = new NativeSettingsRowInput(_registry.ControlAt(index).Kind,
                        LabelWidth(panel.Rows[index].Label), _registry.Depth(panel.Rows[index].Id));
                }
                inputs.Add(sectionInputs);
            }

            Rect viewport = panel.Viewport.rect;
            Vector3 scale = panel.Content.localScale;
            var metrics = new NativeSettingsPageMetrics(viewport.width / scale.x, viewport.height / scale.y,
                panel.DropdownWidth);
            NativeSettingsPagePlan plan = NativeSettingsLayout.PlanPage(inputs, metrics);

            for (int c = 0; c < plan.Columns.Count; c++)
            {
                if (c == panel.Columns.Count)
                    panel.Columns.Add(CreateColumn(panel));
                NativeHudSettingsColumn column = panel.Columns[c];
                NativeSettingsColumnPlan planned = plan.Columns[c];
                SetColumnActive(column, true);
                column.Header.text = NativeSettingsLayout.ColumnHeader(
                    rowSections[members[planned.Section][0]], planned.IsContinuation);
                Place(column.Frame, planned.Frame);
                Place(column.Header.rectTransform, planned.Header);
                // #1523 M1: Ellipsis blanks a one-line text whose font line is taller than its rect, so
                // the header rect keeps at least one line; it grows about the planned box's centre.
                RectTransform headerRect = column.Header.rectTransform;
                float headerLine = column.Header.GetPreferredValues(column.Header.text, float.PositiveInfinity, 0f).y;
                headerRect.sizeDelta = new Vector2(headerRect.sizeDelta.x, Mathf.Max(headerRect.sizeDelta.y, headerLine));
            }
            // Hiding a row can end a tall section's continuation column; spare columns wait hidden.
            for (int c = plan.Columns.Count; c < panel.Columns.Count; c++)
                SetColumnActive(panel.Columns[c], false);

            panel.FirstControl = null;
            foreach (NativeSettingsRowPlan planned in plan.Rows)
            {
                NativeHudSettingsRow row = panel.Rows[shown[members[planned.Section][planned.Row]]];
                Place(row.Label.rectTransform, planned.Label);
                row.Label.maxVisibleLines = planned.LabelLines;
                if (row.ValueLabel != null)
                    Place(row.ValueLabel.rectTransform, planned.Value);
                // A descriptor subclass this view does not know gets its label only.
                if (row.Control == null)
                    continue;
                Place((RectTransform)row.Control.transform, planned.Control);
                if (row.Slider != null)
                    FitSliderParts(row);
                if (panel.FirstControl == null)
                    panel.FirstControl = row.Control;
            }

            panel.Content.sizeDelta = new Vector2(plan.ContentWidth, plan.ContentHeight);
            panel.Content.anchoredPosition = Vector2.zero;
            // Only a page taller than its viewport scrolls; otherwise no scroll or clip work runs.
            panel.Scroll.enabled = plan.Scrolls;
            panel.Mask.enabled = plan.Scrolls;
            // #1523 M1: the scrollbar draws ScrollbarWidth page units wide (the viewport is the scrollbar's
            // parent, the content scale converts) and the snap components rest on the planned page tops.
            ((RectTransform)panel.Scrollbar.transform).sizeDelta = new Vector2(metrics.ScrollbarWidth * scale.x, 0f);
            SetActive(panel.Scrollbar.gameObject, plan.Scrolls);
            panel.ViewportSnap.Stops = plan.ScrollStops;
            panel.ScrollbarSnap.Stops = plan.ScrollStops;
            PlaceBackdrop(panel);
        }

        // #1523: the label's one-line width in page-content units. TMP measures in the label's own
        // rect units; the label is a direct child of the content, so its local scale converts them.
        private static float LabelWidth(TMP_Text label)
            => label.GetPreferredValues(label.text, float.PositiveInfinity, 0f).x
                * Mathf.Abs(label.rectTransform.localScale.x);

        /// <summary>
        /// #1523: the opaque backdrop spans the settings root's rect and every stock graphic under it
        /// (the union, in case a control sits outside the root's rect), in page-local units, so no
        /// stock control shows through or takes a click while the page is open.
        /// </summary>
        private static void PlaceBackdrop(NativeHudSettingsPanel panel)
        {
            RectTransform backdrop = panel.Backdrop;
            if (backdrop == null)
                return;
            RectTransform root = panel.Root;
            Rect rootRect = root.rect;
            var area = new LayoutBox(rootRect.xMin, rootRect.yMin, rootRect.xMax, rootRect.yMax);
            CollectObstacles(panel, Obstacles);
            if (Obstacles.Count > 0)
                area = area.Union(NativeSettingsLayout.Union(Obstacles));
            Transform page = backdrop.parent;
            Vector3 min = page.InverseTransformPoint(root.TransformPoint(new Vector3(area.XMin, area.YMin, 0f)));
            Vector3 max = page.InverseTransformPoint(root.TransformPoint(new Vector3(area.XMax, area.YMax, 0f)));
            backdrop.anchorMin = new Vector2(0.5f, 0.5f);
            backdrop.anchorMax = new Vector2(0.5f, 0.5f);
            backdrop.pivot = new Vector2(0.5f, 0.5f);
            backdrop.sizeDelta = new Vector2(Mathf.Abs(max.x - min.x), Mathf.Abs(max.y - min.y));
            backdrop.localPosition = new Vector3((min.x + max.x) * 0.5f, (min.y + max.y) * 0.5f, 0f);
        }

        private static void SetRowActive(NativeHudSettingsRow row, bool active)
        {
            SetActive(row.Label != null ? row.Label.gameObject : null, active);
            SetActive(row.ValueLabel != null ? row.ValueLabel.gameObject : null, active);
            SetActive(row.Control != null ? row.Control.gameObject : null, active);
        }

        private static void SetColumnActive(NativeHudSettingsColumn column, bool active)
        {
            SetActive(column.Frame != null ? column.Frame.gameObject : null, active);
            SetActive(column.Header != null ? column.Header.gameObject : null, active);
        }

        private static void SetActive(GameObject target, bool active)
        {
            if (target != null && target.activeSelf != active)
                target.SetActive(active);
        }

        private static NativeHudSettingsColumn CreateColumn(NativeHudSettingsPanel panel)
        {
            var column = new NativeHudSettingsColumn();
            if (panel.FrameTemplate != null)
            {
                Image frame = CopyImage(panel.FrameTemplate, panel.Content, "SectionFrame");
                frame.raycastTarget = false;
                column.Frame = frame.rectTransform;
            }
            else
            {
                column.Frame = CreateChild("SectionFrame", panel.Content);
                float half = BorderThickness * 0.5f;
                column.BorderLines = new[]
                {
                    CreateBorderLine(column.Frame, "Top", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -half), new Vector2(0f, BorderThickness)),
                    CreateBorderLine(column.Frame, "Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, half), new Vector2(0f, BorderThickness)),
                    CreateBorderLine(column.Frame, "Left", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(half, 0f), new Vector2(BorderThickness, 0f)),
                    CreateBorderLine(column.Frame, "Right", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-half, 0f), new Vector2(BorderThickness, 0f))
                };
            }
            // Frames draw behind every row and header.
            column.Frame.SetAsFirstSibling();
            column.Header = CreateStyledText(panel.Content, "SectionHeader", panel.HeaderTemplate,
                string.Empty, TextAlignmentOptions.Left, NativeSettingsPageMetrics.TextScale);
            if (panel.HeaderTemplate == panel.LabelTemplate)
                column.Header.fontSize *= 1.45f;
            // #1523 M1: one line, cut with an ellipsis (MONITOR TAKEOVER fits a 148.88-wide card).
            column.Header.enableWordWrapping = false;
            column.Header.overflowMode = TextOverflowModes.Ellipsis;
            return column;
        }

        // Plan boxes are page-content coordinates: origin at the content's top-left, y down.
        private static void Place(RectTransform rect, LayoutBox box)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(box.CenterX, box.CenterY);
            Vector3 scale = rect.localScale;
            rect.sizeDelta = new Vector2(
                box.Width / Mathf.Max(0.001f, Mathf.Abs(scale.x)),
                box.Height / Mathf.Max(0.001f, Mathf.Abs(scale.y)));
        }

        // The Slider rewrites the fill's and the handle's anchors to span the slider's full height, so
        // their sizeDelta.y adds to the slider's own: sizing them at 20 and 10 drew them 40 and 30 tall,
        // and the handle rose into the label line. Their drawn heights are the plan's visual extent.
        private static void FitSliderParts(NativeHudSettingsRow row)
        {
            float parentHeight = ((RectTransform)row.Slider.transform).rect.height;
            Vector2 handle = row.Handle.rectTransform.sizeDelta;
            row.Handle.rectTransform.sizeDelta = new Vector2(handle.x,
                NativeSettingsLayout.StretchedSizeDeltaY(NativeSettingsLayout.SliderHandleHeight, parentHeight));
            Vector2 fill = row.Fill.rectTransform.sizeDelta;
            row.Fill.rectTransform.sizeDelta = new Vector2(fill.x,
                NativeSettingsLayout.StretchedSizeDeltaY(NativeSettingsLayout.SliderTrackHeight, parentHeight));
        }

        // #1884 (R2b): inside the ledger's own-mark scope, so the hook does not count the page's mark as another's.
        private static void MarkDirty()
        {
            Ledger.BeginOwnMark();
            try { IngamePlayerSettings.Instance?.SetOption(SettingsOptionType.CancelOrConfirm, 0); }
            catch (Exception e) { UiPlugin.Log?.LogDebug($"Could not mark HUD settings dirty: {e.Message}"); }
            finally { Ledger.EndOwnMark(); }
        }

        /// <summary>
        /// #1884 (R2b): hooks the game's private flag setter so <see cref="Ledger"/> sees every write of the unsaved flag,
        /// and binds that setter for the page's Back. Optional: a game without it costs this alone, with one warning; the
        /// ledger then stays untracked and Back still drops the page's edits but never clears the flag.
        /// </summary>
        internal static void InstallMarkHook(Harmony harmony)
        {
            if (harmony == null || Ledger.Tracked)
                return;
            try
            {
                var setter = AccessTools.Method(typeof(IngamePlayerSettings), MarkMethodName, new[] { typeof(bool) });
                if (setter == null)
                    throw new MissingMethodException(nameof(IngamePlayerSettings), MarkMethodName);
                var clear = (Action<IngamePlayerSettings, bool>)Delegate.CreateDelegate(
                    typeof(Action<IngamePlayerSettings, bool>), setter);
                harmony.PatchAll(typeof(NativeHudColorMarkPatch));
                _setChangesNotApplied = clear;
                IngamePlayerSettings settings = IngamePlayerSettings.Instance;
                Ledger.Track(settings != null && settings.changesNotApplied);
            }
            catch (Exception e)
            {
                UiPlugin.Log?.LogWarning($"Native HUD settings could not hook the game's unsaved-changes flag ({e.GetType().Name}: {e.Message}); "
                    + "the page's Back still drops its edits but leaves the settings Back reading DISCARD.");
            }
        }

        internal static void Save()
        {
            _registry?.Save();
            RefreshControls();
        }

        internal static void Discard()
        {
            _registry?.Discard();
            RefreshControls();
        }

        internal static void Reset()
        {
            if (_registry == null)
                return;
            _registry.Reset();
            RefreshControls();
            MarkDirty();
        }

        /// <summary>
        /// The page's Reset to defaults button: stages every row's default and commits them through the rows' own
        /// setters, then refreshes the widgets and row visibility as a theme change does.
        /// </summary>
        internal static void ResetToDefaults()
        {
            if (_registry == null)
                return;
            _registry.ResetToDefaultsAndSave();
            RefreshControls();
        }

        /// <summary>
        /// #1523 W7: makes the entry the last row of the vanilla DISPLAY box. The last placement is undone
        /// first, so every open measures the vanilla menu; then the frame's bottom edge grows to hold the
        /// entry, the block under the box (vanilla: the ACCESSIBILITY title and toggles) moves down by the
        /// same amount, and the entry and its highlight are fitted inside the frame. False, with the menu
        /// left vanilla, when <see cref="NativeSettingsLayout.TryPlanHudEntry"/> finds no fit; <paramref name="refusal"/>
        /// then says why, naming the graphic that blocks it, and is null when the entry is placed.
        /// </summary>
        private static bool PlaceEntry(NativeHudSettingsPanel panel, out string refusal)
        {
            refusal = null;
            RestorePlacement(panel);
            Image frameImage = panel.BoxFrame;
            if (frameImage == null)
            {
                refusal = "no box frame";
                return false;
            }
            RectTransform root = panel.Root;
            RectTransform frame = frameImage.rectTransform;
            var entry = (RectTransform)panel.transform;
            CollectObstacles(panel, Obstacles, ObstacleGraphics);
            int frameIndex = ObstacleGraphics.IndexOf(frameImage);
            if (frameIndex >= 0)
            {
                Obstacles.RemoveAt(frameIndex);
                ObstacleGraphics.RemoveAt(frameIndex);
            }
            LayoutBox template = BoxIn(root, entry);
            LayoutBox frameBox = BoxIn(root, frame);
            if (!NativeSettingsLayout.TryPlanHudEntry(frameBox, Obstacles, template.Width, template.Height,
                    ShiftedGraphics, out NativeSettingsEntryPlan plan, out int blocker))
            {
                refusal = blocker >= 0
                    ? $"'{GraphicPath(root, ObstacleGraphics[blocker])}' {BoxText(Obstacles[blocker])} would be crowded by the row or the block it moves (box frame {BoxText(frameBox)})"
                    : $"the box frame {BoxText(frameBox)} is too narrow or holds no row";
                return false;
            }
            if (!CollectShiftUnits(panel, out int stuck))
            {
                refusal = $"'{GraphicPath(root, ObstacleGraphics[stuck])}' {BoxText(Obstacles[stuck])} moves with the block but holds a graphic that stays (box frame {BoxText(frameBox)})";
                return false;
            }

            if (plan.Growth > 0f)
            {
                Remember(panel, frame);
                ExtendEdge(frame, 1, false, ParentDelta(root, frame, new Vector3(0f, plan.Growth, 0f)).y);
                foreach (RectTransform unit in ShiftUnits)
                {
                    Remember(panel, unit);
                    unit.anchoredPosition += (Vector2)ParentDelta(root, unit, new Vector3(0f, -plan.Growth, 0f));
                }
            }

            Remember(panel, entry);
            entry.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,
                entry.rect.width * plan.Entry.Width / template.Width);
            LayoutBox sized = BoxIn(root, entry);
            // The entry is a direct child of the root, so a root-local delta is a parent-space delta.
            entry.anchoredPosition += new Vector2(plan.Entry.XMin - sized.XMin, plan.Entry.YMax - sized.YMax);
            ClipEntryGraphics(panel, plan.Frame.XMax - NativeSettingsLayout.EntryFrameInset);
            return true;
        }

        // Undoes the last placement, newest change first, back to the poses the menu had before it.
        private static void RestorePlacement(NativeHudSettingsPanel panel)
        {
            List<NativeSettingsRectPose> placed = panel.Placed;
            for (int i = placed.Count - 1; i >= 0; i--)
                placed[i].Restore();
            placed.Clear();
        }

        private static void Remember(NativeHudSettingsPanel panel, RectTransform rect)
        {
            foreach (NativeSettingsRectPose pose in panel.Placed)
            {
                if (pose.Rect == rect)
                    return;
            }
            panel.Placed.Add(new NativeSettingsRectPose(rect));
        }

        /// <summary>
        /// #1523 W7: the transforms that carry the block in <see cref="ShiftedGraphics"/>: per block graphic, its
        /// highest ancestor under the root whose measured graphics all belong to the block (vanilla:
        /// <c>Headers/Accessibility</c>, <c>ToggleSprint</c>, <c>HeadBobbing</c>, <c>ArachniphobiaMode</c>; never
        /// <c>Headers</c>, which holds every box frame), none inside another. False when a block graphic holds a
        /// graphic that stays, so it cannot move alone; <paramref name="stuck"/> is then that block graphic's
        /// index in <see cref="ObstacleGraphics"/>, else -1.
        /// </summary>
        private static bool CollectShiftUnits(NativeHudSettingsPanel panel, out int stuck)
        {
            stuck = -1;
            ShiftUnits.Clear();
            foreach (int index in ShiftedGraphics)
            {
                RectTransform unit = ObstacleGraphics[index].rectTransform;
                if (!MovesWithBlock(panel, unit))
                {
                    stuck = index;
                    return false;
                }
                Transform up = unit.parent;
                while (up is RectTransform rect && up != panel.Root && MovesWithBlock(panel, rect))
                {
                    unit = rect;
                    up = up.parent;
                }
                AddShiftUnit(unit);
            }
            return true;
        }

        // A transform moves with the block only when every graphic measured under it is in the block and it
        // holds none of the box frame, the entry, the page and the keybinds and confirm panels.
        private static bool MovesWithBlock(NativeHudSettingsPanel panel, Transform candidate)
        {
            if (Holds(candidate, panel.BoxFrame.transform) || Holds(candidate, panel.transform)
                || Holds(candidate, panel.Page != null ? panel.Page.transform : null)
                || Holds(candidate, panel.KeybindsPanel) || Holds(candidate, panel.ConfirmPanel))
            {
                return false;
            }
            for (int i = 0; i < ObstacleGraphics.Count; i++)
            {
                if (!ShiftedGraphics.Contains(i) && ObstacleGraphics[i].transform.IsChildOf(candidate))
                    return false;
            }
            return true;
        }

        private static bool Holds(Transform ancestor, Transform target) => target != null && target.IsChildOf(ancestor);

        // Keeps only the outermost of nested units, once each.
        private static void AddShiftUnit(RectTransform unit)
        {
            for (int i = ShiftUnits.Count - 1; i >= 0; i--)
            {
                if (unit.IsChildOf(ShiftUnits[i]))
                    return;
                if (ShiftUnits[i].IsChildOf(unit))
                    ShiftUnits.RemoveAt(i);
            }
            ShiftUnits.Add(unit);
        }

        // #1523 W7: the cloned SelectionHighlight is about 312 wide, past the 209.6 button, and would spill into
        // the next box; no entry graphic reaches past `right` (root units). Only the right edge moves.
        private static void ClipEntryGraphics(NativeHudSettingsPanel panel, float right)
        {
            RectTransform root = panel.Root;
            panel.GetComponentsInChildren(true, EntryGraphics);
            foreach (Graphic graphic in EntryGraphics)
            {
                RectTransform part = graphic.rectTransform;
                LayoutBox box = BoxIn(root, part);
                float excess = Mathf.Min(box.XMax - right, box.Width);
                if (!(excess > EdgeTolerance))
                    continue;
                Remember(panel, part);
                ExtendEdge(part, 0, true, -ParentDelta(root, part, new Vector3(excess, 0f, 0f)).x);
            }
            EntryGraphics.Clear();
        }

        // A settings-root vector in the rect's parent's units, where anchoredPosition lives.
        private static Vector3 ParentDelta(RectTransform root, RectTransform rect, Vector3 rootDelta)
            => rect.parent.InverseTransformVector(root.TransformVector(rootDelta));

        /// <summary>
        /// Moves one edge of <paramref name="rect"/> outward by <paramref name="amount"/> parent units (inward when
        /// negative) on <paramref name="axis"/> (0 x, 1 y), keeping the opposite edge in place at any pivot and
        /// local scale; at scale 1 the bottom edge is an <c>offsetMin.y</c> change, the right edge an
        /// <c>offsetMax.x</c> one.
        /// </summary>
        private static void ExtendEdge(RectTransform rect, int axis, bool maxEdge, float amount)
        {
            float scale = rect.localScale[axis];
            if (Mathf.Abs(scale) < 0.0001f)
                return;
            Vector2 size = rect.sizeDelta;
            size[axis] += amount / scale;
            rect.sizeDelta = size;
            Vector2 position = rect.anchoredPosition;
            float pivot = rect.pivot[axis];
            position[axis] += maxEdge ? amount * pivot : -amount * (1f - pivot);
            rect.anchoredPosition = position;
        }

        /// <summary>
        /// Every graphic on an active-self chain under the root, enabled or not (hover highlights
        /// included), outside the keybinds and confirm panels and our own objects, as root-local
        /// boxes, with the Graphic behind each box in <paramref name="sources"/> when given. World
        /// corners convert correctly while the menu is inactive.
        /// </summary>
        private static void CollectObstacles(NativeHudSettingsPanel panel, List<LayoutBox> into,
            List<Graphic> sources = null)
        {
            into.Clear();
            sources?.Clear();
            RectTransform root = panel.Root;
            Transform page = panel.Page != null ? panel.Page.transform : null;
            foreach (Graphic graphic in root.GetComponentsInChildren<Graphic>(true))
            {
                Transform target = graphic.transform;
                if (target == root
                    || IsUnder(target, panel.KeybindsPanel)
                    || IsUnder(target, panel.ConfirmPanel)
                    || IsUnder(target, panel.transform)
                    || IsUnder(target, page)
                    || !IsActiveChain(target, root))
                {
                    continue;
                }
                into.Add(BoxIn(root, graphic.rectTransform));
                sources?.Add(graphic);
            }
        }

        private static void BuildPage(NativeHudSettingsPanel panel, Button entryTemplate)
        {
            // Appended last: stock and other mods' sibling indices stay as they were.
            RectTransform pageRect = CreateChild(PageName, panel.Root);
            pageRect.gameObject.SetActive(false);
            panel.Page = pageRect.gameObject;
            Transform keybinds = panel.KeybindsPanel;
            if (keybinds is RectTransform keybindsRect)
            {
                CopyRect(keybindsRect, pageRect);
            }
            else
            {
                CollectObstacles(panel, Obstacles);
                LayoutBox bounds = NativeSettingsLayout.Union(Obstacles);
                pageRect.anchorMin = new Vector2(0.5f, 0.5f);
                pageRect.anchorMax = new Vector2(0.5f, 0.5f);
                pageRect.pivot = new Vector2(0.5f, 0.5f);
                pageRect.sizeDelta = new Vector2(bounds.Width, bounds.Height);
                pageRect.localPosition = new Vector3(bounds.CenterX, bounds.CenterY, 0f);
            }

            // #1523: an opaque backdrop in the stock panel's tint, drawn first and stretched over the
            // whole settings root by PlaceBackdrop, so stock controls neither show through nor take
            // clicks. It is the page's child, so every path that hides the page hides it too.
            Image coverTemplate = FindCover(keybinds);
            Image backdrop = CreateImage(pageRect, "Backdrop");
            Color tint = coverTemplate != null ? coverTemplate.color : FallbackCoverColor;
            tint.a = 1f;
            backdrop.color = tint;
            backdrop.raycastTarget = true;
            panel.Backdrop = backdrop.rectTransform;

            // The stock opaque cover, never the old translucent panel background.
            if (coverTemplate != null)
            {
                CopyImage(coverTemplate, pageRect, "Cover");
            }
            else
            {
                Image cover = CreateImage(pageRect, "Cover");
                Stretch(cover.rectTransform, 0f);
                cover.color = FallbackCoverColor;
            }

            TMP_Text titleTemplate = FindTitle(keybinds);
            TMP_Text title;
            if (titleTemplate != null)
            {
                GameObject titleObject = UnityEngine.Object.Instantiate(titleTemplate.gameObject, pageRect);
                titleObject.name = "Title";
                title = titleObject.GetComponent<TMP_Text>();
            }
            else
            {
                title = CreateStyledText(pageRect, "Title", panel.HeaderTemplate, string.Empty, TextAlignmentOptions.Center);
                PositionTopStrip(title.rectTransform, -PageInset, -PageInset * 2f, FallbackTitleHeight);
            }
            title.text = PageTitle;

            Button backTemplate = FindBackTemplate(keybinds, entryTemplate);
            Button back;
            if (backTemplate != null)
            {
                back = CloneButton(backTemplate, pageRect, "Back");
            }
            else
            {
                back = CreateButton(pageRect, "Back", panel.LabelTemplate, BackText);
                var backRect = (RectTransform)back.transform;
                backRect.anchorMin = Vector2.zero;
                backRect.anchorMax = Vector2.zero;
                backRect.pivot = Vector2.zero;
                backRect.anchoredPosition = FallbackBackPosition;
            }
            back.onClick.AddListener(() => BackOutOfPage(panel));

            // All three footer buttons use the stock Back template, without its settings action.
            var backBox = (RectTransform)back.transform;
            Button confirm = backTemplate != null
                ? CloneButton(backTemplate, pageRect, "Confirm")
                : CreateButton(pageRect, "Confirm", panel.LabelTemplate, ConfirmText);
            TMP_Text confirmText = confirm.GetComponentInChildren<TMP_Text>(true);
            if (confirmText != null)
            {
                confirmText.text = ConfirmText;
                confirmText.enableWordWrapping = false;
            }
            confirm.enabled = true;
            confirm.interactable = true;
            var confirmRect = (RectTransform)confirm.transform;
            confirmRect.anchorMin = backBox.anchorMin;
            confirmRect.anchorMax = backBox.anchorMax;
            confirmRect.pivot = backBox.pivot;
            confirm.onClick.AddListener(() =>
            {
                IngamePlayerSettings settings = IngamePlayerSettings.Instance;
                if (settings != null)
                    settings.SaveChangedSettings();
            });

            Button reset;
            if (backTemplate != null)
            {
                reset = CloneButton(backTemplate, pageRect, "ResetToDefaults");
                TMP_Text resetLabel = reset.GetComponentInChildren<TMP_Text>(true);
                if (resetLabel != null)
                    resetLabel.text = ResetText;
            }
            else
            {
                reset = CreateButton(pageRect, "ResetToDefaults", panel.LabelTemplate, ResetText);
            }
            TMP_Text resetText = reset.GetComponentInChildren<TMP_Text>(true);
            if (resetText != null)
                resetText.enableWordWrapping = false;
            var resetRect = (RectTransform)reset.transform;
            resetRect.anchorMin = backBox.anchorMin;
            resetRect.anchorMax = backBox.anchorMax;
            resetRect.pivot = backBox.pivot;
            NativeSettingsLayout.FooterButtonPositions(backBox.anchoredPosition.x, BoxIn(pageRect, backBox).Width,
                BoxIn(pageRect, confirmRect).Width, PageInset, out float confirmX, out float resetX);
            confirmRect.anchoredPosition = new Vector2(confirmX, backBox.anchoredPosition.y);
            resetRect.anchoredPosition = new Vector2(resetX, backBox.anchoredPosition.y);
            reset.onClick.AddListener(() => ResetToDefaults());

            // #1882 (S5): one help line, the current row's description, between the content and the footer buttons.
            TMP_Text help = CreateHelpLine(pageRect, panel.LabelTemplate, out float helpHeight);
            LayoutBox area = ContentArea(pageRect, title.rectTransform, backBox, confirmRect, resetRect, helpHeight, out LayoutBox helpBox);
            RectTransform helpRect = help.rectTransform;
            helpRect.anchorMin = new Vector2(0.5f, 0.5f);
            helpRect.anchorMax = new Vector2(0.5f, 0.5f);
            helpRect.pivot = new Vector2(0.5f, 0.5f);
            helpRect.sizeDelta = new Vector2(helpBox.Width, helpBox.Height);
            helpRect.localPosition = new Vector3(helpBox.CenterX, helpBox.CenterY, 0f);
            var helpLine = pageRect.gameObject.AddComponent<NativeSettingsHelpLine>();
            helpLine.Panel = panel;
            helpLine.Text = help;
            panel.HelpLine = help;
            RectTransform viewport = CreateChild("Viewport", pageRect);
            viewport.anchorMin = new Vector2(0.5f, 0.5f);
            viewport.anchorMax = new Vector2(0.5f, 0.5f);
            viewport.pivot = new Vector2(0.5f, 0.5f);
            viewport.sizeDelta = new Vector2(area.Width, area.Height);
            viewport.localPosition = new Vector3(area.CenterX, area.CenterY, 0f);
            // Transparent raycast target so the wheel also scrolls between rows.
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            RectMask2D mask = viewport.gameObject.AddComponent<RectMask2D>();
            ScrollRect scroll = viewport.gameObject.AddComponent<ScrollRect>();

            RectTransform content = CreateChild("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(0f, 1f);
            content.pivot = new Vector2(0f, 1f);
            content.anchoredPosition = Vector2.zero;
            // Content units are settings-root units, so the stock control sizes apply unchanged.
            Vector3 rootScale = panel.Root.lossyScale;
            Vector3 viewportScale = viewport.lossyScale;
            content.localScale = new Vector3(
                SafeScaleRatio(rootScale.x, viewportScale.x),
                SafeScaleRatio(rootScale.y, viewportScale.y),
                1f);

            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = false;
            // #1523 M1: the wheel, drags and the scrollbar snap to the planned pages (see NativeSettingsScrollSnap).
            scroll.scrollSensitivity = 0f;
            Scrollbar scrollbar = CreateScrollbar(viewport, FindScrollbarTemplate(keybinds));
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            scrollbar.gameObject.SetActive(false);
            panel.Scrollbar = scrollbar;
            panel.ViewportSnap = viewport.gameObject.AddComponent<NativeSettingsViewportSnap>();
            panel.ViewportSnap.Scroll = scroll;
            panel.ScrollbarSnap = scrollbar.gameObject.AddComponent<NativeSettingsScrollbarSnap>();
            panel.ScrollbarSnap.Scroll = scroll;
            panel.Viewport = viewport;
            panel.Content = content;
            panel.Scroll = scroll;
            panel.Mask = mask;
        }

        // The Scrollbar a ScrollRect under KeybindsPanel drives (stock: 'Scroll View/Scrollbar Vertical').
        private static Scrollbar FindScrollbarTemplate(Transform keybinds)
        {
            if (keybinds == null)
                return null;
            foreach (ScrollRect stock in keybinds.GetComponentsInChildren<ScrollRect>(true))
            {
                if (stock.verticalScrollbar != null)
                    return stock.verticalScrollbar;
            }
            Transform path = keybinds.Find("Scroll View/Scrollbar Vertical");
            return path != null ? path.GetComponent<Scrollbar>() : null;
        }

        /// <summary>
        /// #1523 M1: the page's vertical scrollbar as the viewport's last child: a clone of the stock one
        /// (its persistent onValueChanged dropped), else a thin orange-handled bar. Its width is set per
        /// Layout; it is bottom-to-top so ScrollRect's value 1 is the top.
        /// </summary>
        private static Scrollbar CreateScrollbar(RectTransform viewport, Scrollbar template)
        {
            Scrollbar scrollbar;
            if (template != null)
            {
                GameObject clone = UnityEngine.Object.Instantiate(template.gameObject, viewport);
                clone.name = "Y4NGZ_HudSettingsScrollbar";
                scrollbar = clone.GetComponent<Scrollbar>();
                scrollbar.onValueChanged = new Scrollbar.ScrollEvent();
            }
            else
            {
                WarnOnce("Native HUD settings found no stock vertical scrollbar under the keybinds panel; using a plain one.");
                RectTransform bar = CreateChild("Y4NGZ_HudSettingsScrollbar", viewport);
                scrollbar = bar.gameObject.AddComponent<Scrollbar>();
                RectTransform sliding = CreateChild("Sliding Area", bar);
                Stretch(sliding, 0f);
                Image handle = CreateImage(sliding, "Handle");
                Stretch(handle.rectTransform, 0f);
                handle.color = new Color(0.7255f, 0.2814f, 0.0039f, 1f);
                scrollbar.handleRect = handle.rectTransform;
                scrollbar.targetGraphic = handle;
            }
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            Navigation navigation = scrollbar.navigation;
            navigation.mode = Navigation.Mode.None;
            scrollbar.navigation = navigation;

            var rect = (RectTransform)scrollbar.transform;
            rect.SetAsLastSibling();
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = Vector2.zero;
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
            return scrollbar;
        }

        /// <summary>
        /// #1882 (S5): the page's help line: one line of row text, no wrap, auto-sized down to
        /// <see cref="HelpMinSizeScale"/> of the row text size, then cut with an ellipsis. Its height is one line at the
        /// row text size, in page-local units.
        /// </summary>
        private static TMP_Text CreateHelpLine(RectTransform page, TMP_Text template, out float height)
        {
            TMP_Text help = CreateStyledText(page, "HelpLine", template, string.Empty, TextAlignmentOptions.Left,
                NativeSettingsPageMetrics.TextScale);
            float size = help.fontSize;
            // Measured before auto-size is on, at the row text size. Ellipsis blanks a line taller than its rect, so the
            // rect is never shorter than the font's line.
            height = Mathf.Max(help.GetPreferredValues("Ag", float.PositiveInfinity, 0f).y, size * 1.2f);
            help.enableWordWrapping = false;
            help.overflowMode = TextOverflowModes.Ellipsis;
            help.enableAutoSizing = true;
            help.fontSizeMax = size;
            help.fontSizeMin = size * HelpMinSizeScale;
            return help;
        }

        // The page area below the title and above the help line, and the help line just above the footer buttons
        // (helpHeight tall, as wide as the content), in page-local units.
        private static LayoutBox ContentArea(RectTransform page, RectTransform title, RectTransform back, RectTransform confirm,
            RectTransform reset, float helpHeight, out LayoutBox help)
        {
            Rect rect = page.rect;
            return NativeSettingsLayout.ContentArea(new LayoutBox(rect.xMin, rect.yMin, rect.xMax, rect.yMax),
                BoxIn(page, title), BoxIn(page, back), BoxIn(page, confirm), BoxIn(page, reset),
                PageInset, PageGap, HelpGap, helpHeight, out help);
        }

        private static LayoutBox BoxIn(Transform space, RectTransform rect)
        {
            rect.GetWorldCorners(Corners);
            float xMin = float.PositiveInfinity;
            float yMin = float.PositiveInfinity;
            float xMax = float.NegativeInfinity;
            float yMax = float.NegativeInfinity;
            for (int i = 0; i < Corners.Length; i++)
            {
                Vector3 local = space.InverseTransformPoint(Corners[i]);
                xMin = Mathf.Min(xMin, local.x);
                yMin = Mathf.Min(yMin, local.y);
                xMax = Mathf.Max(xMax, local.x);
                yMax = Mathf.Max(yMax, local.y);
            }
            return new LayoutBox(xMin, yMin, xMax, yMax);
        }

        private static bool IsActiveChain(Transform target, Transform root)
        {
            for (Transform current = target; current != null && current != root; current = current.parent)
            {
                if (!current.gameObject.activeSelf)
                    return false;
            }
            return true;
        }

        private static bool IsUnder(Transform target, Transform ancestor)
            => ancestor != null && target.IsChildOf(ancestor);

        private static Transform TransformOf(GameObject target) => target != null ? target.transform : null;

        // A graphic's path under the root, or its own name when it is not under it.
        private static string GraphicPath(Transform root, Graphic graphic)
            => Themes.Hairline.HairlineRoundEndStock.PathUnder(graphic.transform, root) ?? graphic.name;

        private static string BoxText(LayoutBox box)
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            return $"({box.XMin.ToString("0.#", c)}, {box.YMin.ToString("0.#", c)}, {box.XMax.ToString("0.#", c)}, {box.YMax.ToString("0.#", c)})";
        }

        private static void WarnOnce(string message)
        {
            if (WarnedFallbacks.Add(message))
                UiPlugin.Log?.LogWarning(message);
        }

        private static Button CloneButton(Button template, Transform parent, string name)
        {
            GameObject clone = UnityEngine.Object.Instantiate(template.gameObject, parent);
            clone.name = name;
            RemoveSettingsOptions(clone);
            Button button = clone.GetComponent<Button>();
            // A fresh event drops the template's persistent calls (KeybindsPanel.SetActive, ...).
            button.onClick = new Button.ButtonClickedEvent();
            Navigation navigation = button.navigation;
            navigation.mode = Navigation.Mode.Automatic;
            button.navigation = navigation;
            return button;
        }

        // Fallback for a menu without the stock button: an invisible click target with a stock-styled label.
        private static Button CreateButton(Transform parent, string name, TMP_Text labelTemplate, string text)
        {
            RectTransform rect = CreateChild(name, parent);
            rect.sizeDelta = new Vector2(NativeSettingsLayout.EntryWidth, NativeSettingsLayout.EntryHeight);
            rect.gameObject.AddComponent<Image>().color = Color.clear;
            TMP_Text label = CreateStyledText(rect, "Text", labelTemplate, text, TextAlignmentOptions.Left);
            Stretch(label.rectTransform, 0f);
            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = label;
            return button;
        }

        // IngamePlayerSettings.UpdateGameToMatchSettings walks every SettingsOption, inactive ones
        // included; a deferred Destroy would leave a clone's copy visible to it for the frame.
        private static void RemoveSettingsOptions(GameObject clone)
        {
            foreach (SettingsOption option in clone.GetComponentsInChildren<SettingsOption>(true))
                UnityEngine.Object.DestroyImmediate(option);
        }

        private static TMP_Dropdown CloneDropdown(Transform parent, TMP_Dropdown template)
        {
            GameObject cloneObject = UnityEngine.Object.Instantiate(template.gameObject, parent);
            cloneObject.name = "Y4NGZ_HudSettingDropdown";
            RemoveSettingsOptions(cloneObject);

            Vector3 sourceScale = template.transform.lossyScale;
            Vector3 parentScale = parent.lossyScale;
            cloneObject.transform.localScale = new Vector3(
                SafeScaleRatio(sourceScale.x, parentScale.x),
                SafeScaleRatio(sourceScale.y, parentScale.y),
                1f);

            TMP_Dropdown dropdown = cloneObject.GetComponent<TMP_Dropdown>();
            CompactDropdownFace(dropdown);
            TMP_Text copiedRowLabel = FindRowLabelText(cloneObject.transform, dropdown);
            if (copiedRowLabel != null)
            {
                copiedRowLabel.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(copiedRowLabel.gameObject);
            }
            return dropdown;
        }

        // #1523 M1: the face text is TextScale of stock, so its caption, that caption's vertical offsets
        // (stock 6 / -7) and the Arrow (stock 20x20 at x -15) shrink with it. The clone's own scale and the
        // 'Template' list stay stock: list items must stay at least 20 tall. Runs once, at clone time.
        private static void CompactDropdownFace(TMP_Dropdown dropdown)
        {
            const float scale = NativeSettingsPageMetrics.TextScale;
            TMP_Text caption = dropdown.captionText;
            if (caption != null)
            {
                caption.fontSize *= scale;
                RectTransform captionRect = caption.rectTransform;
                captionRect.offsetMin = new Vector2(captionRect.offsetMin.x, captionRect.offsetMin.y * scale);
                captionRect.offsetMax = new Vector2(captionRect.offsetMax.x, captionRect.offsetMax.y * scale);
            }
            if (dropdown.transform.Find("Arrow") is RectTransform arrow)
            {
                arrow.sizeDelta *= scale;
                arrow.anchoredPosition = new Vector2(arrow.anchoredPosition.x * scale, arrow.anchoredPosition.y);
            }
        }

        private static RectTransform CreateChild(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private static Image CreateImage(Transform parent, string name)
            => CreateChild(name, parent).gameObject.AddComponent<Image>();

        // A new Image with the template's look and geometry; never clones the template's children.
        private static Image CopyImage(Image template, Transform parent, string name)
        {
            RectTransform rect = CreateChild(name, parent);
            CopyRect(template.rectTransform, rect);
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = template.sprite;
            image.type = template.type;
            image.pixelsPerUnitMultiplier = template.pixelsPerUnitMultiplier;
            image.fillCenter = template.fillCenter;
            image.preserveAspect = template.preserveAspect;
            image.material = template.material;
            image.color = template.color;
            image.raycastTarget = template.raycastTarget;
            return image;
        }

        private static void CopyRect(RectTransform source, RectTransform target)
        {
            target.anchorMin = source.anchorMin;
            target.anchorMax = source.anchorMax;
            target.pivot = source.pivot;
            target.anchoredPosition = source.anchoredPosition;
            target.sizeDelta = source.sizeDelta;
            target.localScale = source.localScale;
            target.localRotation = source.localRotation;
        }

        private static void Stretch(RectTransform rect, float inset)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(inset, inset);
            rect.offsetMax = new Vector2(-inset, -inset);
        }

        private static float SafeScaleRatio(float numerator, float denominator)
        {
            float divisor = Mathf.Max(0.001f, Mathf.Abs(denominator));
            return Mathf.Clamp(Mathf.Abs(numerator) / divisor, 0.1f, 4f);
        }

        private static Image CreateBorderLine(
            RectTransform parent,
            string name,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 position,
            Vector2 size)
        {
            var lineObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            RectTransform rect = lineObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            Image image = lineObject.GetComponent<Image>();
            image.raycastTarget = false;
            return image;
        }

        private static TMP_Text CreateStyledText(
            RectTransform parent,
            string name,
            TMP_Text template,
            string value,
            TextAlignmentOptions alignment,
            float sizeScale = 1f)
        {
            var textObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            RectTransform rect = textObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);

            TextMeshProUGUI text = textObject.GetComponent<TextMeshProUGUI>();
            if (template != null)
            {
                text.font = template.font;
                text.fontSharedMaterial = template.fontSharedMaterial;
                text.fontSize = template.fontSize * sizeScale * SafeScaleRatio(
                    template.transform.lossyScale.y,
                    parent.lossyScale.y);
                text.fontStyle = template.fontStyle;
                text.characterSpacing = template.characterSpacing;
                text.wordSpacing = template.wordSpacing;
                text.lineSpacing = template.lineSpacing;
                text.color = template.color;
            }
            else
            {
                text.fontSize = 28f * sizeScale;
                text.color = Color.white;
            }

            text.text = value;
            text.alignment = alignment;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private static void PositionTopStrip(RectTransform rect, float y, float horizontalInset, float height)
        {
            if (rect == null)
                return;

            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, y);
            rect.sizeDelta = new Vector2(horizontalInset, height);
        }

        private static SettingsOption FindDropdownTemplate(Transform scope)
        {
            SettingsOption fallback = null;
            SettingsOption[] options = scope.GetComponentsInChildren<SettingsOption>(true);
            for (int i = 0; i < options.Length; i++)
            {
                SettingsOption option = options[i];
                if (option == null || option.GetComponentInChildren<TMP_Dropdown>(true) == null)
                    continue;

                if (option.optionType == SettingsOptionType.FramerateCap)
                    return option;
                if (fallback == null)
                    fallback = option;
            }

            return fallback;
        }

        /// <summary>The stock "&gt; Change keybinds" button: its onClick activates the KeybindsPanel.</summary>
        private static Button FindEntryTemplate(RectTransform root, GameObject keybindsPanel)
        {
            if (keybindsPanel == null)
                return null;
            foreach (Button button in root.GetComponentsInChildren<Button>(true))
            {
                if (!button.transform.IsChildOf(keybindsPanel.transform)
                    && CallsPersistent(button, keybindsPanel, "SetActive"))
                {
                    return button;
                }
            }
            return null;
        }

        /// <summary>KeybindsPanel's Back: its onClick reselects the entry template.</summary>
        private static Button FindBackTemplate(Transform keybinds, Button entryTemplate)
        {
            if (keybinds == null)
                return null;
            Button[] buttons = keybinds.GetComponentsInChildren<Button>(true);
            if (entryTemplate != null)
            {
                foreach (Button button in buttons)
                {
                    if (CallsPersistent(button, entryTemplate, "Select"))
                        return button;
                }
            }
            foreach (Button button in buttons)
            {
                if (button.GetComponent<Animator>() != null)
                    return button;
            }
            return null;
        }

        private static bool CallsPersistent(Button button, UnityEngine.Object target, string method)
        {
            Button.ButtonClickedEvent onClick = button.onClick;
            for (int i = 0; i < onClick.GetPersistentEventCount(); i++)
            {
                if (onClick.GetPersistentTarget(i) == target
                    && string.Equals(onClick.GetPersistentMethodName(i), method, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        // KeybindsPanel's direct-child Image without a Selectable with the largest rect (its BG).
        private static Image FindCover(Transform keybinds)
        {
            if (keybinds == null)
                return null;
            Image best = null;
            float bestArea = 0f;
            for (int i = 0; i < keybinds.childCount; i++)
            {
                Transform child = keybinds.GetChild(i);
                Image image = child.GetComponent<Image>();
                if (image == null || child.GetComponent<Selectable>() != null)
                    continue;
                LayoutBox box = BoxIn(keybinds, image.rectTransform);
                float area = box.Width * box.Height;
                if (area > bestArea)
                {
                    best = image;
                    bestArea = area;
                }
            }
            return best;
        }

        // KeybindsPanel's direct-child header text ("REMAP CONTROLS").
        private static TMP_Text FindTitle(Transform keybinds)
        {
            if (keybinds == null)
                return null;
            for (int i = 0; i < keybinds.childCount; i++)
            {
                TMP_Text text = keybinds.GetChild(i).GetComponent<TMP_Text>();
                if (text != null)
                    return text;
            }
            return null;
        }

        /// <summary>
        /// The stock GRAPHICS frame, the template of the page's section frames: the smallest Image without a
        /// Selectable, outside the keybinds and confirm panels, whose rect contains the terrain, motion-blur
        /// and pixel-res options.
        /// </summary>
        private static Image FindSectionFrame(RectTransform root, Transform keybinds, Transform confirm)
        {
            bool found = false;
            LayoutBox options = default;
            foreach (SettingsOption option in root.GetComponentsInChildren<SettingsOption>(true))
            {
                SettingsOptionType type = option.optionType;
                if ((type != SettingsOptionType.TerrainGrass && type != SettingsOptionType.MotionBlur
                        && type != SettingsOptionType.PixelRes)
                    || !(option.transform is RectTransform optionRect)
                    || IsUnder(optionRect, keybinds) || IsUnder(optionRect, confirm))
                {
                    continue;
                }
                LayoutBox box = BoxIn(root, optionRect);
                options = found ? options.Union(box) : box;
                found = true;
            }
            if (!found)
                return null;

            Image best = null;
            float bestArea = float.PositiveInfinity;
            foreach (Image image in root.GetComponentsInChildren<Image>(true))
            {
                Transform target = image.transform;
                if (target == root || IsUnder(target, keybinds) || IsUnder(target, confirm)
                    || image.GetComponent<Selectable>() != null || !IsActiveChain(target, root))
                {
                    continue;
                }
                LayoutBox box = BoxIn(root, image.rectTransform);
                float area = box.Width * box.Height;
                if (!box.Contains(options) || area >= bestArea)
                    continue;
                best = image;
                bestArea = area;
            }
            return best;
        }

        /// <summary>
        /// #1523 W7: the frame of the vanilla box the entry joins, found by its title
        /// (<see cref="NativeSettingsLayout.HudEntryBoxTitle"/>, through <see cref="NativeSettingsLayout.SelectHudEntryBox"/>):
        /// of the Images without a Selectable outside the keybinds and confirm panels, the smallest whose rect
        /// holds the title's. Null when the menu has no such box.
        /// </summary>
        private static Image FindEntryBox(RectTransform root, Transform keybinds, Transform confirm)
        {
            var titles = new List<(string Text, LayoutBox Box)>();
            foreach (TMP_Text text in root.GetComponentsInChildren<TMP_Text>(true))
            {
                Transform target = text.transform;
                if (IsUnder(target, keybinds) || IsUnder(target, confirm) || !IsActiveChain(target, root))
                    continue;
                titles.Add((text.text, BoxIn(root, text.rectTransform)));
            }
            var images = new List<Image>();
            var frames = new List<LayoutBox>();
            foreach (Image image in root.GetComponentsInChildren<Image>(true))
            {
                Transform target = image.transform;
                if (target == root || IsUnder(target, keybinds) || IsUnder(target, confirm)
                    || image.GetComponent<Selectable>() != null || !IsActiveChain(target, root))
                {
                    continue;
                }
                images.Add(image);
                frames.Add(BoxIn(root, image.rectTransform));
            }
            int index = NativeSettingsLayout.SelectHudEntryBox(titles, frames);
            return index >= 0 ? images[index] : null;
        }

        private static TMP_Text FindText(Transform scope, string expected)
        {
            TMP_Text[] texts = scope.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                string value = texts[i] != null ? texts[i].text : null;
                if (!string.IsNullOrWhiteSpace(value)
                    && string.Equals(value.Trim(), expected, StringComparison.OrdinalIgnoreCase))
                {
                    return texts[i];
                }
            }

            return null;
        }

        private static TMP_Text FindRowLabelText(Transform row, TMP_Dropdown dropdown)
        {
            TMP_Text[] texts = row.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                TMP_Text text = texts[i];
                if (IsDropdownValueText(text, dropdown))
                    continue;

                if (!string.IsNullOrWhiteSpace(text.text)
                    && text.text.IndexOf("frame rate cap", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return text;
                }
            }

            for (int i = 0; i < texts.Length; i++)
            {
                TMP_Text text = texts[i];
                if (!IsDropdownValueText(text, dropdown) && text.gameObject.activeSelf)
                    return text;
            }

            return null;
        }

        private static bool IsDropdownValueText(TMP_Text text, TMP_Dropdown dropdown)
        {
            if (text == null || dropdown == null)
                return true;
            if (text == dropdown.captionText || text == dropdown.itemText)
                return true;
            return dropdown.template != null && text.transform.IsChildOf(dropdown.template);
        }
    }

    [HarmonyPatch(typeof(QuickMenuManager), "Start")]
    internal static class NativeHudColorQuickMenuPatch
    {
        [HarmonyPostfix]
        private static void Postfix(QuickMenuManager __instance)
        {
            NativeHudColorSettings.Inject(__instance);
        }
    }

    [HarmonyPatch(typeof(MenuManager), "Awake")]
    internal static class NativeHudColorMainMenuPatch
    {
        [HarmonyPostfix]
        private static void Postfix(MenuManager __instance)
        {
            NativeHudColorSettings.Inject(__instance);
        }
    }

    [HarmonyPatch(typeof(IngamePlayerSettings), nameof(IngamePlayerSettings.SaveChangedSettings))]
    internal static class NativeHudColorSavePatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            NativeHudColorSettings.Save();
        }
    }

    [HarmonyPatch(typeof(IngamePlayerSettings), nameof(IngamePlayerSettings.DiscardChangedSettings))]
    internal static class NativeHudColorDiscardPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            NativeHudColorSettings.Discard();
        }
    }

    [HarmonyPatch(typeof(IngamePlayerSettings), nameof(IngamePlayerSettings.ResetSettingsToDefault))]
    internal static class NativeHudColorResetPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            NativeHudColorSettings.Reset();
        }
    }

    /// <summary>
    /// #1884 (R2b): every write of the game's one unsaved flag, before it happens, so
    /// <see cref="NativeHudColorSettings.Ledger"/> knows whether anything but the HUD page set it. Installed by
    /// <see cref="NativeHudColorSettings.InstallMarkHook"/>.
    /// </summary>
    [HarmonyPatch(typeof(IngamePlayerSettings), NativeHudColorSettings.MarkMethodName, typeof(bool))]
    internal static class NativeHudColorMarkPatch
    {
        [HarmonyPrefix]
        private static void Prefix(bool visible)
        {
            NativeHudColorSettings.Ledger.OnStockMark(visible);
        }
    }
}
