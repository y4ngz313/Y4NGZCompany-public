using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// Client-local settings host. Consumers resolve IHudSettingsHost through
    /// ModuleCapabilityRegistry.TryGet using CapabilityId and subscribe to
    /// CapabilityRegistered if Y4NGZUI may load later. An absent host is normal.
    /// </summary>
    public sealed class NativeSettingsRegistry : IHudSettingsHost
    {
        public const string CapabilityId = "y4ngz.ui.hud-settings";
        public const string ThemeId = "y4ngz.ui.hud-theme";
        public const string PresetId = "y4ngz.ui.color-preset";

        private sealed class Entry
        {
            internal string Section;
            internal HudSettingsControl Control;
            // #1882 (S3/S4): the master toggle this row hangs under (null for a top-level row), its depth under the
            // top-level row (0 for one), the predicate that says whether the row exists in this game (null: always),
            // the predicate that also shows it under a theme its VisibleForThemes leaves out (null: never), and the
            // predicate that says whether the row takes edits while its masters stage on (null: always).
            internal Entry Parent;
            internal int Depth;
            internal Func<bool> Available;
            internal Func<bool> ShownOutsideThemes;
            internal Func<bool> Editable;
            // A row that acts only on a stock surface the Immersive frame draws: its VisibleForThemes leaves it out under
            // a staged Immersive whose frame can draw (FrameTakesOver).
            internal bool YieldsToImmersive;
            internal int Dropdown;
            internal bool Toggle;
            internal float Slider;
            internal bool Changed;
            internal bool Previewed;
        }

        private readonly Dictionary<string, Entry> _byId = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Entry> _entries = new List<Entry>();
        private readonly HashSet<string> _warnedDuplicates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Action<string> _warning;
        private bool _opened;

        // #1523 V1: the theme each Theme option stands for, index-aligned with that row's options
        // (null until RegisterThemeRow), and the factory that rebuilds the row (null outside
        // RegisterThemeRow..Shutdown).
        private IReadOnlyList<HudTheme> _themes;
        private Func<IReadOnlyList<HudTheme>, HudSettingsDropdown> _buildThemeRow;

        // VR temporarily disables the shipped Hairline package, not the saved choice. Keep it offered
        // so opening or saving this page cannot turn that temporary fallback into a preference change.
        // Immersive is not offered in VR: a saved Immersive reads as the Theme row's fallback and stays saved.
        private static IReadOnlyList<HudTheme> _vrThemeChoices;
        private static IReadOnlyList<HudTheme> ThemeChoices => LcvrSession.InVr
            ? _vrThemeChoices ?? (_vrThemeChoices = Array.AsReadOnly(new[] { HudTheme.Vanilla, HudTheme.Hairline }))
            : HudThemePackages.Available;

        public NativeSettingsRegistry(Action<string> warning = null) => _warning = warning;

        /// <summary>Raised when a row is registered; menu views add only their own children.</summary>
        public event Action Registered;

        /// <summary>Raised with a row's id after its descriptor was rebuilt; views refresh that row's options.</summary>
        internal event Action<string> Replaced;

        public int Count => _entries.Count;
        public string SectionAt(int index) => _entries[index].Section;
        public HudSettingsControl ControlAt(int index) => _entries[index].Control;

        /// <summary>Registers a top-level row; the control's <see cref="HudSettingsControl.YieldsToImmersive"/> is its yieldsToImmersive.</summary>
        public bool Register(string section, HudSettingsControl control) =>
            Register(section, control, null, null, yieldsToImmersive: ControlYieldsToImmersive(control));

        // An older Core lacks the member: the read throws at its call here, and such a row never yields.
        private static bool ControlYieldsToImmersive(HudSettingsControl control)
        {
            try
            {
                return control != null && ReadYieldsToImmersive(control);
            }
            catch (MissingMemberException)
            {
                return false;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool ReadYieldsToImmersive(HudSettingsControl control) => control.YieldsToImmersive;

        /// <summary>
        /// #1882 (S3/S4): <see cref="Register(string, HudSettingsControl)"/> for a row under a master toggle and with an
        /// availability rule. <paramref name="parentId"/> (or null) names a toggle registered earlier: the row shows only
        /// while its master shows and takes edits only while every master above it stages on.
        /// <paramref name="available"/> (or null for always) is asked on every visibility check, never cached, and hides
        /// the row while false. <paramref name="shownOutsideThemes"/> (or null for never) also shows the row while a
        /// theme its <see cref="HudSettingsControl.VisibleForThemes"/> leaves out is staged on this registry; it is asked
        /// on every visibility check too, and <paramref name="available"/> still applies. <paramref name="yieldsToImmersive"/>
        /// marks a row that acts only on a stock surface the Immersive frame draws: it leaves the theme list while a
        /// staged Immersive's frame can draw. <paramref name="editable"/> (or null for always) is asked on every
        /// <see cref="IsActive"/> check, never cached: while it is false the row stays shown but is inactive, as under a
        /// master staged off. False, with a warning, when the parent is not a registered toggle.
        /// </summary>
        internal bool Register(string section, HudSettingsControl control, string parentId, Func<bool> available,
            Func<bool> shownOutsideThemes = null, bool yieldsToImmersive = false, Func<bool> editable = null)
        {
            if (string.IsNullOrWhiteSpace(section) || control == null)
                return false;
            if (_byId.ContainsKey(control.Id))
            {
                if (_warnedDuplicates.Add(control.Id))
                    _warning?.Invoke($"HUD setting '{control.Id}' was registered more than once; keeping the first registration.");
                return false;
            }

            Entry parent = null;
            if (parentId != null
                && (!_byId.TryGetValue(parentId, out parent) || parent.Control.Kind != HudSettingsControlKind.Toggle))
            {
                _warning?.Invoke($"HUD setting '{control.Id}' names '{parentId}' as its master, which is not a registered toggle; the row was not added.");
                return false;
            }

            var entry = new Entry
            {
                Section = section.Trim(),
                Control = control,
                Parent = parent,
                Depth = parent == null ? 0 : parent.Depth + 1,
                Available = available,
                ShownOutsideThemes = shownOutsideThemes,
                YieldsToImmersive = yieldsToImmersive,
                Editable = editable,
            };
            _entries.Add(entry);
            _byId.Add(control.Id, entry);
            if (_opened)
                Read(entry);
            Registered?.Invoke();
            return true;
        }

        /// <summary>
        /// #1523 V1: registers the Theme row for available packages (in VR Vanilla and Hairline, Hairline kept offered and
        /// Immersive not) and rebuilds it when its choices change, until <see cref="Shutdown"/>. <paramref name="build"/>
        /// makes the row for one list of themes, its options index-aligned with the list.
        /// </summary>
        internal bool RegisterThemeRow(string section, Func<IReadOnlyList<HudTheme>, HudSettingsDropdown> build)
        {
            if (_buildThemeRow != null || build == null)
                return false;
            IReadOnlyList<HudTheme> previous = _themes;
            IReadOnlyList<HudTheme> themes = ThemeChoices;
            _themes = themes;
            if (!Register(section, build(themes)))
            {
                _themes = previous;
                return false;
            }
            _buildThemeRow = build;
            HudThemePackages.Changed += OnThemePackagesChanged;
            return true;
        }

        /// <summary>Stops rebuilding the Theme row; the plugin teardown calls it with the page's.</summary>
        internal void Shutdown()
        {
            if (_buildThemeRow == null)
                return;
            HudThemePackages.Changed -= OnThemePackagesChanged;
            _buildThemeRow = null;
        }

        /// <summary>The index of <paramref name="theme"/> in <paramref name="themes"/>, or -1.</summary>
        internal static int IndexOfTheme(IReadOnlyList<HudTheme> themes, HudTheme theme)
        {
            for (int i = 0; i < themes.Count; i++)
            {
                if (themes[i] == theme)
                    return i;
            }
            return -1;
        }

        /// <summary>Read persisted values without writing or normalizing any config key.</summary>
        public void Open()
        {
            foreach (Entry entry in _entries)
            {
                RestorePreview(entry);
                Read(entry);
            }
            _opened = true;
        }

        public bool SetDropdown(string id, int value)
        {
            if (!TryGet(id, HudSettingsControlKind.Dropdown, out Entry entry)
                || !IsActive(id)
                || value < 0 || value >= ((HudSettingsDropdown)entry.Control).Options.Count)
                return false;
            entry.Dropdown = value;
            entry.Changed = true;
            HudSettingsDropdown descriptor = (HudSettingsDropdown)entry.Control;
            if (descriptor.Preview != null)
            {
                descriptor.Preview(value);
                entry.Previewed = true;
            }
            return true;
        }

        public bool SetToggle(string id, bool value)
        {
            if (!TryGet(id, HudSettingsControlKind.Toggle, out Entry entry) || !IsActive(id))
                return false;
            entry.Toggle = value;
            entry.Changed = true;
            HudSettingsToggle descriptor = (HudSettingsToggle)entry.Control;
            if (descriptor.Preview != null)
            {
                descriptor.Preview(value);
                entry.Previewed = true;
            }
            return true;
        }

        public bool SetSlider(string id, float value)
        {
            if (!TryGet(id, HudSettingsControlKind.Slider, out Entry entry) || !IsActive(id)
                || float.IsNaN(value) || float.IsInfinity(value))
                return false;
            HudSettingsSlider descriptor = (HudSettingsSlider)entry.Control;
            if (value < descriptor.Min || value > descriptor.Max)
                return false;
            if (descriptor.Step > 0f)
                value = Math.Min(descriptor.Max, descriptor.Min + (float)Math.Round((value - descriptor.Min) / descriptor.Step) * descriptor.Step);
            entry.Slider = value;
            entry.Changed = true;
            if (descriptor.Preview != null)
            {
                descriptor.Preview(value);
                entry.Previewed = true;
            }
            return true;
        }

        public int GetDropdown(string id) => Required(id, HudSettingsControlKind.Dropdown).Dropdown;
        public bool GetToggle(string id) => Required(id, HudSettingsControlKind.Toggle).Toggle;
        public float GetSlider(string id) => Required(id, HudSettingsControlKind.Slider).Slider;

        /// <summary>
        /// Whether a registered row shows: the staged theme is in its VisibleForThemes list (a staged Immersive counts as
        /// Vanilla; a null list allows every theme), its availability rule holds, and its master shows. A hidden row keeps
        /// its staged value and refuses edits.
        /// </summary>
        public bool IsVisible(string id) =>
            id != null && _byId.TryGetValue(id, out Entry entry) && IsVisible(entry, StagedTheme());

        /// <summary>
        /// #1882 (S3): whether a registered row takes edits: it shows, every master above it stages on and its
        /// <c>editable</c> rule holds. An inactive row keeps its staged value; Reset still stages its default.
        /// </summary>
        internal bool IsActive(string id)
        {
            if (id == null || !_byId.TryGetValue(id, out Entry entry) || !IsVisible(entry, StagedTheme()))
                return false;
            for (Entry master = entry.Parent; master != null; master = master.Parent)
            {
                if (!master.Toggle)
                    return false;
            }
            return entry.Editable == null || entry.Editable();
        }

        /// <summary>#1882 (S3): how many masters a registered row hangs under (0 for a top-level row); -1 for an unknown id.</summary>
        internal int Depth(string id) => id != null && _byId.TryGetValue(id, out Entry entry) ? entry.Depth : -1;

        /// <summary>#1882 (S3): the id of a registered row's master toggle; null for a top-level row or an unknown id.</summary>
        internal string ParentId(string id) =>
            id != null && _byId.TryGetValue(id, out Entry entry) && entry.Parent != null ? entry.Parent.Control.Id : null;

        // A row and every master above it show for the theme (its VisibleForThemes, or its outside-themes rule) and
        // are available.
        private static bool IsVisible(Entry entry, HudTheme stagedTheme)
        {
            for (Entry row = entry; row != null; row = row.Parent)
            {
                bool themed = (ShowsFor(row.Control.VisibleForThemes, stagedTheme) && !FrameTakesOver(row, stagedTheme))
                    || (row.ShownOutsideThemes != null && row.ShownOutsideThemes());
                if (!themed || (row.Available != null && !row.Available()))
                    return false;
            }
            return true;
        }

        // A staged Immersive counts as Vanilla: it leaves every surface its frame does not draw to Vanilla.
        private static bool ShowsFor(IReadOnlyList<HudTheme> themes, HudTheme stagedTheme)
        {
            if (themes == null)
                return true;
            for (int i = 0; i < themes.Count; i++)
            {
                if (themes[i] == stagedTheme || (stagedTheme == HudTheme.Immersive && themes[i] == HudTheme.Vanilla))
                    return true;
            }
            return false;
        }

        // A row that yields to Immersive under a staged Immersive whose frame can draw: the saved prerequisites only, never
        // the moment (alive, in control, an unmirrored picture), so the row does not flicker while the page is open.
        private static bool FrameTakesOver(Entry row, HudTheme stagedTheme) =>
            row.YieldsToImmersive && stagedTheme == HudTheme.Immersive && NativeSettingsAvailability.ImmersiveOffReason() == null;

        /// <summary>
        /// Commit only edited or explicitly reset controls, never unrelated config. A save that switches the saved theme
        /// to Immersive also commits Show visor and Helmet immersion on (<see cref="ConfirmTurnsOnVisor"/>).
        /// </summary>
        public void Save()
        {
            if (ConfirmTurnsOnVisor())
            {
                StageOn(VisorSettings.ShowVisorRowId);
                StageOn(HelmetSettings.ImmersionRowId);
            }
            foreach (Entry entry in _entries)
            {
                if (!entry.Changed)
                    continue;
                switch (entry.Control)
                {
                    case HudSettingsDropdown dropdown:
                        dropdown.Commit(entry.Dropdown);
                        break;
                    case HudSettingsToggle toggle:
                        toggle.Commit(entry.Toggle);
                        break;
                    case HudSettingsSlider slider:
                        slider.Commit(entry.Slider);
                        break;
                }
            }
            Open();
        }

        /// <summary>Undo optional runtime previews, then read the actual persisted values.</summary>
        public void Discard() => Open();

        /// <summary>
        /// Whether <see cref="Save"/> turns Show visor and Helmet immersion on, whatever the page staged for them: the
        /// staged Theme changes the saved theme to Immersive while either would stay off, so Immersive's frame could not
        /// draw. Never with ImmersiveVisor loaded, in VR or with the visor effects unable to start this session, where the
        /// frame cannot draw anyway, and never while the saved theme already is Immersive, so a later switch-off of either
        /// row commits as staged.
        /// </summary>
        internal bool ConfirmTurnsOnVisor() =>
            _byId.TryGetValue(ThemeId, out Entry theme) && theme.Changed && StagedTheme() == HudTheme.Immersive
            && _themes[((HudSettingsDropdown)theme.Control).Read()] != HudTheme.Immersive
            && NativeSettingsAvailability.VisorStagesAllowed() && !NativeSettingsAvailability.VisorStackDown()
            && (StaysOff(VisorSettings.ShowVisorRowId) || StaysOff(HelmetSettings.ImmersionRowId));

        // A registered toggle that Save leaves off: staged off, or not edited and saved off.
        private bool StaysOff(string id) =>
            TryGet(id, HudSettingsControlKind.Toggle, out Entry entry)
            && !(entry.Changed ? entry.Toggle : ((HudSettingsToggle)entry.Control).Read());

        private void StageOn(string id)
        {
            if (!TryGet(id, HudSettingsControlKind.Toggle, out Entry entry))
                return;
            entry.Toggle = true;
            entry.Changed = true;
        }

        /// <summary>Stage every row's default, hidden and inactive rows included; only Save persists them.</summary>
        public void Reset()
        {
            foreach (Entry entry in _entries)
            {
                entry.Changed = true;
                switch (entry.Control)
                {
                    case HudSettingsDropdown dropdown:
                        entry.Dropdown = dropdown.DefaultIndex;
                        if (dropdown.Preview != null)
                        {
                            dropdown.Preview(entry.Dropdown);
                            entry.Previewed = true;
                        }
                        break;
                    case HudSettingsToggle toggle:
                        entry.Toggle = toggle.DefaultValue;
                        if (toggle.Preview != null)
                        {
                            toggle.Preview(entry.Toggle);
                            entry.Previewed = true;
                        }
                        break;
                    case HudSettingsSlider slider:
                        entry.Slider = slider.DefaultValue;
                        if (slider.Preview != null)
                        {
                            slider.Preview(entry.Slider);
                            entry.Previewed = true;
                        }
                        break;
                }
            }
        }

        /// <summary>
        /// Stage every registered row's default (theme-hidden and sibling-plugin rows included), then commit them
        /// through each row's own setter as <see cref="Save"/> does. The page's Reset to defaults button.
        /// </summary>
        public void ResetToDefaultsAndSave()
        {
            Reset();
            Save();
        }

        private bool TryGet(string id, HudSettingsControlKind kind, out Entry entry)
        {
            entry = null;
            return id != null && _byId.TryGetValue(id, out entry) && entry.Control.Kind == kind;
        }

        private Entry Required(string id, HudSettingsControlKind kind)
        {
            if (!TryGet(id, kind, out Entry entry))
                throw new ArgumentException("Unknown HUD setting or incorrect control kind.", nameof(id));
            return entry;
        }

        // The theme the Theme row stages; Vanilla while no registry-built Theme row exists.
        internal HudTheme StagedTheme()
        {
            if (_themes == null || !_byId.TryGetValue(ThemeId, out Entry theme)
                || (uint)theme.Dropdown >= (uint)_themes.Count)
                return HudTheme.Vanilla;
            return _themes[theme.Dropdown];
        }

        // #1523 V1 (R10): HudThemePackages.Changed also fires for an effective-theme or package
        // change; only a new choices list rebuilds the row. An edited theme stays staged while it
        // is still offered; otherwise the row rereads the saved theme and writes nothing.
        private void OnThemePackagesChanged()
        {
            IReadOnlyList<HudTheme> themes = ThemeChoices;
            if (ReferenceEquals(themes, _themes) || !_byId.TryGetValue(ThemeId, out Entry entry))
                return;

            int staged = entry.Changed ? IndexOfTheme(themes, StagedTheme()) : -1;
            HudSettingsDropdown row = _buildThemeRow(themes);
            _themes = themes;
            entry.Control = row;
            if (staged >= 0)
            {
                entry.Dropdown = staged;
            }
            else if (_opened)
            {
                Read(entry);
            }
            else
            {
                entry.Dropdown = row.DefaultIndex;
                entry.Changed = false;
            }
            Replaced?.Invoke(ThemeId);
        }

        private static void Read(Entry entry)
        {
            switch (entry.Control)
            {
                case HudSettingsDropdown dropdown:
                    entry.Dropdown = dropdown.Read();
                    break;
                case HudSettingsToggle toggle:
                    entry.Toggle = toggle.Read();
                    break;
                case HudSettingsSlider slider:
                    entry.Slider = slider.Read();
                    break;
            }
            entry.Changed = false;
            entry.Previewed = false;
        }

        private static void RestorePreview(Entry entry)
        {
            if (!entry.Previewed)
                return;
            switch (entry.Control)
            {
                case HudSettingsDropdown dropdown:
                    dropdown.Preview?.Invoke(dropdown.Read());
                    break;
                case HudSettingsToggle toggle:
                    toggle.Preview?.Invoke(toggle.Read());
                    break;
                case HudSettingsSlider slider:
                    slider.Preview?.Invoke(slider.Read());
                    break;
            }
        }
    }
}
