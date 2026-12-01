using System;
using System.Collections.Generic;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>The kind of widget needed to present a HUD setting.</summary>
    public enum HudSettingsControlKind
    {
        /// <summary>A choice from a fixed list.</summary>
        Dropdown = 0,

        /// <summary>A boolean choice.</summary>
        Toggle = 1,

        /// <summary>A numeric value within a range.</summary>
        Slider = 2
    }

    /// <summary>A neutral description of a HUD setting, without a renderer or registry.</summary>
    public abstract class HudSettingsControl
    {
        /// <summary>Creates a descriptor with a non-blank stable id and label.</summary>
        /// <exception cref="ArgumentException">The id or label is blank.</exception>
        protected HudSettingsControl(string id, string label, string description)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("A setting id must not be blank.", nameof(id));
            if (string.IsNullOrWhiteSpace(label))
                throw new ArgumentException("A setting label must not be blank.", nameof(label));

            Id = id;
            Label = label;
            _description = description ?? string.Empty;
        }

        private readonly string _description;

        /// <summary>The stable setting key, such as <c>y4ngz.ui.hud-theme</c>.</summary>
        public string Id { get; }

        /// <summary>The user-facing setting label.</summary>
        public string Label { get; }

        /// <summary>
        /// The explanatory text; null input becomes an empty string. <see cref="DescriptionSource"/> wins when set; a
        /// source that throws or answers null falls back to the fixed text, with at most one warning per control.
        /// </summary>
        public string Description
        {
            get
            {
                Func<string> source = DescriptionSource;
                if (source == null)
                    return _description;

                try
                {
                    return source() ?? _description;
                }
                catch (Exception exception)
                {
                    Y4NGZCore.Modules.ModuleDiagnostics.WarnOnce(
                        "settings.description." + Id,
                        "Settings row '" + Id + "': its description source threw " + exception.GetType().Name
                        + "; showing the fixed description.");
                    return _description;
                }
            }
        }

        /// <summary>
        /// Optional: read on every <see cref="Description"/> read, for a help line that names what is loaded. A row is
        /// registered in its plugin's Awake, before the plugins that load after it exist, so such a text cannot be
        /// fixed then; the page reads it each time the help line picks the row.
        /// </summary>
        public Func<string> DescriptionSource { get; set; }

        /// <summary>
        /// Null (the default) makes the row visible under every theme; otherwise it shows only while
        /// the staged theme is in this list. A hidden row keeps its staged value and refuses edits. The settings page
        /// treats a staged Immersive as Vanilla here, so a list that names Vanilla also shows the row under Immersive
        /// (Immersive leaves every surface it does not draw to Vanilla).
        /// </summary>
        public IReadOnlyList<HudTheme> VisibleForThemes { get; set; }

        /// <summary>
        /// False (the default) leaves the row to <see cref="VisibleForThemes"/>. True marks a row that styles a surface
        /// the Immersive frame draws: the settings page hides it while the frame takes that surface over (a staged
        /// Immersive with the frame's prerequisites met) and shows it again otherwise.
        /// </summary>
        public bool YieldsToImmersive { get; set; }

        /// <summary>The widget kind required by this descriptor.</summary>
        public abstract HudSettingsControlKind Kind { get; }
    }

    /// <summary>A HUD setting selected by index from a non-empty list of labels.</summary>
    public sealed class HudSettingsDropdown : HudSettingsControl
    {
        /// <summary>Creates a dropdown with valid labels, a default index and read/save callbacks.</summary>
        /// <exception cref="ArgumentNullException">Options, read or commit is null.</exception>
        /// <exception cref="ArgumentException">An id, label or option is blank, options are empty, or the default index is outside the list.</exception>
        public HudSettingsDropdown(string id, string label, string description, IReadOnlyList<string> options,
            int defaultIndex, Func<int> read, Action<int> commit, Action<int> preview = null)
            : base(id, label, description)
        {
            if (options == null)
                throw new ArgumentNullException(nameof(options));
            if (options.Count == 0)
                throw new ArgumentException("A dropdown needs at least one option.", nameof(options));
            for (int i = 0; i < options.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(options[i]))
                    throw new ArgumentException("Dropdown options must not be blank.", nameof(options));
            }
            if (defaultIndex < 0 || defaultIndex >= options.Count)
                throw new ArgumentOutOfRangeException(nameof(defaultIndex));

            Options = options;
            DefaultIndex = defaultIndex;
            Read = read ?? throw new ArgumentNullException(nameof(read));
            Commit = commit ?? throw new ArgumentNullException(nameof(commit));
            Preview = preview;
        }

        /// <summary>Identifies this descriptor as a dropdown.</summary>
        public override HudSettingsControlKind Kind => HudSettingsControlKind.Dropdown;

        /// <summary>The labels in selection order.</summary>
        public IReadOnlyList<string> Options { get; }

        /// <summary>The index used by Reset.</summary>
        public int DefaultIndex { get; }

        /// <summary>Reads the selected index on open or Discard.</summary>
        public Func<int> Read { get; }

        /// <summary>Commits the selected index on Save.</summary>
        public Action<int> Commit { get; }

        /// <summary>Optionally previews an index when the selection changes.</summary>
        public Action<int> Preview { get; }
    }

    /// <summary>A boolean HUD setting.</summary>
    public sealed class HudSettingsToggle : HudSettingsControl
    {
        /// <summary>Creates a toggle with a default value and read/save callbacks.</summary>
        /// <exception cref="ArgumentNullException">Read or commit is null.</exception>
        /// <exception cref="ArgumentException">The id or label is blank.</exception>
        public HudSettingsToggle(string id, string label, string description, bool defaultValue,
            Func<bool> read, Action<bool> commit, Action<bool> preview = null)
            : base(id, label, description)
        {
            DefaultValue = defaultValue;
            Read = read ?? throw new ArgumentNullException(nameof(read));
            Commit = commit ?? throw new ArgumentNullException(nameof(commit));
            Preview = preview;
        }

        /// <summary>Identifies this descriptor as a toggle.</summary>
        public override HudSettingsControlKind Kind => HudSettingsControlKind.Toggle;

        /// <summary>The value used by Reset.</summary>
        public bool DefaultValue { get; }

        /// <summary>Reads the value on open or Discard.</summary>
        public Func<bool> Read { get; }

        /// <summary>Commits the value on Save.</summary>
        public Action<bool> Commit { get; }

        /// <summary>Optionally previews a value when the selection changes.</summary>
        public Action<bool> Preview { get; }
    }

    /// <summary>A finite numeric HUD setting constrained to a range.</summary>
    public sealed class HudSettingsSlider : HudSettingsControl
    {
        /// <summary>Creates a slider with finite bounds, a non-negative step and an in-range default.</summary>
        /// <exception cref="ArgumentNullException">Read or commit is null.</exception>
        /// <exception cref="ArgumentException">The id or label is blank, or a numeric constraint is invalid.</exception>
        public HudSettingsSlider(string id, string label, string description, float min, float max, float step,
            float defaultValue, Func<float> read, Action<float> commit, Action<float> preview = null)
            : base(id, label, description)
        {
            RequireFinite(min, nameof(min));
            RequireFinite(max, nameof(max));
            RequireFinite(step, nameof(step));
            RequireFinite(defaultValue, nameof(defaultValue));
            if (min >= max)
                throw new ArgumentException("Minimum must be less than maximum.", nameof(max));
            if (step < 0f)
                throw new ArgumentOutOfRangeException(nameof(step));
            if (defaultValue < min || defaultValue > max)
                throw new ArgumentOutOfRangeException(nameof(defaultValue));

            Min = min;
            Max = max;
            Step = step;
            DefaultValue = defaultValue;
            Read = read ?? throw new ArgumentNullException(nameof(read));
            Commit = commit ?? throw new ArgumentNullException(nameof(commit));
            Preview = preview;
        }

        /// <summary>Identifies this descriptor as a slider.</summary>
        public override HudSettingsControlKind Kind => HudSettingsControlKind.Slider;

        /// <summary>The inclusive minimum value.</summary>
        public float Min { get; }

        /// <summary>The inclusive maximum value.</summary>
        public float Max { get; }

        /// <summary>The increment between values; zero means continuous.</summary>
        public float Step { get; }

        /// <summary>The value used by Reset.</summary>
        public float DefaultValue { get; }

        /// <summary>Reads the value on open or Discard.</summary>
        public Func<float> Read { get; }

        /// <summary>Commits the value on Save.</summary>
        public Action<float> Commit { get; }

        /// <summary>Optionally previews a value when the selection changes.</summary>
        public Action<float> Preview { get; }

        private static void RequireFinite(float value, string parameterName)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                throw new ArgumentOutOfRangeException(parameterName, "Slider values must be finite.");
        }
    }

    /// <summary>Section names a sibling plugin passes to <see cref="IHudSettingsHost.Register"/> to join a host section.</summary>
    public static class HudSettingsSections
    {
        /// <summary>
        /// The host's shared Hide HUD section: one toggle per activity that hides the HUD while it runs (a station, the
        /// ship landing, a report, a takeover). A <c>const</c>, so a sibling compiled against it carries the string itself
        /// and runs on an older Core too.
        /// </summary>
        public const string HideHud = "Hide HUD";
    }

    /// <summary>A HUD settings panel that accepts neutral control descriptors.</summary>
    public interface IHudSettingsHost
    {
        /// <summary>
        /// Adds a control to the named section of the HUD settings panel. False when the id is already
        /// registered or the control is rejected. Commit is called on Save, Preview (when given) on
        /// change, Read on open/Discard, and the default is used on Reset.
        /// <para><paramref name="section"/> is the display name of the section the row shows under; pass
        /// <see cref="HudSettingsSections.HideHud"/> to join the host's shared Hide HUD section. The host orders
        /// sections and rows by its own list, never by registration order. Sections it does not list follow its own,
        /// sorted by name. Rows it does not list follow its listed rows in their section, grouped by id owner (the id
        /// up to its last '.') sorted by name, in registration order within one owner.</para>
        /// </summary>
        bool Register(string section, HudSettingsControl control);
    }
}
