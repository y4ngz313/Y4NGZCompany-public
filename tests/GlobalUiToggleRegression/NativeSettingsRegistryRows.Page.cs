using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1882 (S4): sets <see cref="NativeSettingsAvailability"/>'s probes for one row and puts the previous probes
    /// back on Dispose. <c>weaponProvider</c> answers the combat reticle probe; <c>loadedPlugins</c> are the plugin
    /// GUIDs the BepInEx probe reports as loaded. The visor stack probe starts absent; <see cref="VisorStackCannotRun"/>
    /// installs an answer.
    /// </summary>
    internal sealed class SettingsAvailabilityScope : IDisposable
    {
        private readonly Func<string, bool> _plugins;
        private readonly Func<bool> _weapon;
        private readonly Func<bool> _visorStack;

        internal SettingsAvailabilityScope(bool weaponProvider, params string[] loadedPlugins)
        {
            _plugins = NativeSettingsAvailability.PluginLoaded;
            _weapon = NativeSettingsAvailability.WeaponProviderRegistered;
            _visorStack = NativeSettingsAvailability.VisorStackCannotRun;
            var loaded = new HashSet<string>(loadedPlugins ?? Array.Empty<string>(), StringComparer.Ordinal);
            NativeSettingsAvailability.PluginLoaded = loaded.Contains;
            NativeSettingsAvailability.WeaponProviderRegistered = () => weaponProvider;
            NativeSettingsAvailability.VisorStackCannotRun = null;
        }

        /// <summary>The answer of the probe for a visor stack that can never run this session.</summary>
        internal bool VisorStackCannotRun
        {
            init => NativeSettingsAvailability.VisorStackCannotRun = () => value;
        }

        public void Dispose()
        {
            NativeSettingsAvailability.PluginLoaded = _plugins;
            NativeSettingsAvailability.WeaponProviderRegistered = _weapon;
            NativeSettingsAvailability.VisorStackCannotRun = _visorStack;
        }
    }

    /// <summary>
    /// #1882: the "&gt; HUD settings" page as the view arranges it (its shown rows, grouped and ordered by the real
    /// <see cref="NativeSettingsLayout.GroupBySection"/>, each with its depth and whether it takes edits), and the
    /// sibling plugins' rows as they register today.
    /// </summary>
    internal static class SettingsPage
    {
        internal const string ShowVisorId = "y4ngz.ui.show-visor";
        internal const string DangerId = "y4ngz.ui.danger-feedback";

        /// <summary>The page's columns in order: each header and its shown rows (id, label, depth, active).</summary>
        internal static List<(string Header, List<(string Id, string Label, int Depth, bool Active)> Rows)> Arrange(
            NativeSettingsRegistry registry)
        {
            var shown = new List<int>();
            for (int index = 0; index < registry.Count; index++)
            {
                if (registry.IsVisible(registry.ControlAt(index).Id))
                    shown.Add(index);
            }
            string[] sections = shown.Select(registry.SectionAt).ToArray();
            string[] ids = shown.Select(index => registry.ControlAt(index).Id).ToArray();
            var page = new List<(string, List<(string, string, int, bool)>)>();
            foreach (List<int> group in NativeSettingsLayout.GroupBySection(sections, ids))
            {
                var rows = new List<(string, string, int, bool)>();
                foreach (int member in group)
                {
                    HudSettingsControl control = registry.ControlAt(shown[member]);
                    rows.Add((control.Id, control.Label, registry.Depth(control.Id), registry.IsActive(control.Id)));
                }
                page.Add((NativeSettingsLayout.ColumnHeader(sections[group[0]], false), rows));
            }
            return page;
        }

        /// <summary>
        /// One line per column, "HEADER: row, row": a child row is led by one '&gt;' per master above it and a row that
        /// takes no edits (a master above it is off) ends in "(off)".
        /// </summary>
        internal static string Describe(NativeSettingsRegistry registry) =>
            string.Join("\n", Arrange(registry).Select(column => column.Header + ": "
                + string.Join(", ", column.Rows.Select(row =>
                    (row.Depth > 0 ? new string('>', row.Depth) + " " : "") + row.Label + (row.Active ? "" : " (off)")))));

        /// <summary>
        /// The rows Contracted (ContractHudSettingsRows) and Monitor Takeover (TakeoverHudSettingsRows) register today:
        /// the same ids, labels, descriptions, kinds, sections and theme limits, with inert callbacks.
        /// </summary>
        internal static void RegisterSiblings(NativeSettingsRegistry registry, bool contracted = true, bool takeover = true)
        {
            if (contracted)
            {
                registry.Register("Contracts", new HudSettingsDropdown("y4ngz.contracted.contract-card", "Contract card",
                    "Always keeps the contract card on screen; Never hides it, though results still show; Fade after 15 s fades it 15 s after its last update.",
                    new[] { "Always", "Never", "Fade after 15 s" }, 0, () => 0, _ => { }));
                registry.Register("Contracts", new HudSettingsDropdown("y4ngz.contracted.card-style", "Contract card style",
                    "Framed draws a full frame around the contract card; Minimal draws a rule under its title; Bracket draws a bracket along its right edge.",
                    new[] { "Framed", "Minimal", "Bracket" }, 1, () => 1, _ => { })
                {
                    VisibleForThemes = new[] { HudTheme.Vanilla },
                    YieldsToImmersive = true
                });
            }
            if (takeover)
            {
                registry.Register(HudSettingsSections.HideHud, new HudSettingsToggle("y4ngz.takeover.hide-hud",
                    "During takeover", "Hide player HUD elements during the monitor takeover.", true, () => true, _ => { }));
            }
        }
    }

    internal static partial class NativeSettingsRegistryRows
    {
        private const string HotbarIdleId = "y4ngz.ui.hide-hotbar-when-idle";
        private const string ThresholdId = "y4ngz.ui.low-health-threshold";

        private static readonly string[] IdleChildren =
        {
            DelayId, RestingId, "y4ngz.ui.vitals-idle", HotbarIdleId, "y4ngz.ui.compass-idle", "y4ngz.ui.control-tips-idle",
            "y4ngz.ui.chat-idle",
        };

        private static readonly string[] DangerChildren = { ThresholdId };

        private static readonly string[] VisorChildren = { HelmetSettings.ImmersionRowId, VisorFogSettings.StrengthRowId };

        // Every master at its key's default: Fade HUD when idle off, Show visor on, Helmet immersion on, Show danger
        // effects off; and Visor Fog off, which Fog strength reads.
        private static void MastersAtDefaults()
        {
            foreach (ConfigEntryBase master in new ConfigEntryBase[]
            {
                HudIdleFadeSettings.Enabled, VisorSettings.ShowVisor, HelmetSettings.ImmersionEntry, VisorFogSettings.VisorFog,
                DangerHudSettings.EnabledEntry,
            })
                master.BoxedValue = master.DefaultValue;
        }

        // #1882 (S1): the page never orders by registration. The built-in and sibling rows, re-registered in many
        // orders (siblings first, reversed, seeded shuffles; a child waits for its master, which the registry requires),
        // arrange into the same page under both themes. A child named before its master is refused with a warning.
        private static void PageOrderIgnoresRegistrationOrder(Fixture fixture, Action<bool, string> assert)
        {
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            MastersAtDefaults();
            using var availability = new SettingsAvailabilityScope(true);
            NativeSettingsRegistry reference = Builtins();
            SettingsPage.RegisterSiblings(reference);
            int builtIns = Builtins().Count;
            string[] expected = PagesUnderBothThemes(reference);

            var orders = new List<(string Name, List<int> Order)>
            {
                ("siblings first", Enumerable.Range(builtIns, reference.Count - builtIns).Concat(Enumerable.Range(0, builtIns)).ToList()),
                ("reversed", Enumerable.Range(0, reference.Count).Reverse().ToList()),
            };
            for (int seed = 1; seed <= 6; seed++)
            {
                var random = new Random(seed * 7919);
                List<int> order = Enumerable.Range(0, reference.Count).ToList();
                for (int i = order.Count - 1; i > 0; i--)
                {
                    int j = random.Next(i + 1);
                    (order[i], order[j]) = (order[j], order[i]);
                }
                orders.Add(("seed " + seed, order));
            }

            foreach ((string name, List<int> order) in orders)
            {
                var warnings = new List<string>();
                NativeSettingsRegistry shuffled = Reregister(reference, order, warnings, out int deferred);
                try
                {
                    string[] got = PagesUnderBothThemes(shuffled);
                    assert(shuffled.Count == reference.Count && warnings.Count == 0 && got.SequenceEqual(expected),
                        $"#1882 S1 order ({name}, {deferred} rows waited for their master): the page matches the reference under Vanilla and Hairline"
                        + (got.SequenceEqual(expected) ? "." : ". Got:\n" + string.Join("\n--\n", got) + "\nExpected:\n" + string.Join("\n--\n", expected)));
                }
                finally { shuffled.Shutdown(); }
            }

            var refused = new List<string>();
            var early = new NativeSettingsRegistry(refused.Add);
            HudSettingsControl delay = Find(reference, DelayId);
            HudSettingsControl fade = Find(reference, FadeId);
            bool first = early.Register(NativeSettingsPageOrder.IdleFade, delay, FadeId, null);
            bool master = early.Register(NativeSettingsPageOrder.IdleFade, fade);
            bool retried = early.Register(NativeSettingsPageOrder.IdleFade, delay, FadeId, null);
            assert(!first && refused.Count == 1 && master && retried && early.Count == 2 && early.ParentId(DelayId) == FadeId,
                "#1882 S1 order: a child registered before its master is refused with one warning and lands once retried after the master.");
        }

        private static string[] PagesUnderBothThemes(NativeSettingsRegistry registry)
        {
            string vanilla = SettingsPage.Describe(registry);
            registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Hairline));
            string hairline = SettingsPage.Describe(registry);
            registry.Discard();
            return new[] { vanilla, hairline };
        }

        // Registers source's rows into a fresh registry in order; a row whose master is not registered yet waits for
        // the next pass. Neither availability nor the outside-themes rule is carried, so the caller's scope must make
        // every availability rule answer true and every outside-themes probe answer false. The editable rule is not
        // readable from the source, so Fog strength's, the only one the built-ins register, is supplied here.
        private static NativeSettingsRegistry Reregister(NativeSettingsRegistry source, List<int> order,
            List<string> warnings, out int deferred)
        {
            var target = new NativeSettingsRegistry(warnings.Add);
            var pending = new List<int>(order);
            deferred = 0;
            while (pending.Count > 0)
            {
                int before = pending.Count;
                for (int i = 0; i < pending.Count;)
                {
                    int index = pending[i];
                    HudSettingsControl control = source.ControlAt(index);
                    string parent = source.ParentId(control.Id);
                    if (parent != null && target.Depth(parent) < 0)
                    {
                        deferred++;
                        i++;
                        continue;
                    }
                    if (control.Id == NativeSettingsRegistry.ThemeId)
                        target.RegisterThemeRow(source.SectionAt(index), _ => (HudSettingsDropdown)control);
                    else
                        target.Register(source.SectionAt(index), control, parent, null,
                            editable: control.Id == VisorFogSettings.StrengthRowId ? (Func<bool>)(() => VisorFogSettings.VisorFog.Value) : null);
                    pending.RemoveAt(i);
                }
                if (pending.Count == before)
                    throw new InvalidOperationException("A row names a master that never registers.");
            }
            target.Open();
            return target;
        }

        // #1882 (S2): the page a player sees under each theme, with no optional plugin, with a weapon mod, and with
        // ImmersiveVisor added; every master at its default. Printed, then compared with the expected table.
        private static void PageTablesPerThemeAndAvailability(Fixture fixture, Action<bool, string> assert)
        {
            TestThemePackages.InstallImmersive();
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            MastersAtDefaults();
            var setups = new[]
            {
                (Name: "no weapon mod or ImmersiveVisor", Weapon: false, Immersive: false),
                (Name: "a weapon mod", Weapon: true, Immersive: false),
                (Name: "a weapon mod and ImmersiveVisor", Weapon: true, Immersive: true),
            };
            foreach (var setup in setups)
            {
                var plugins = new List<string>();
                if (setup.Immersive)
                    plugins.Add(VisorPostFxCoexistence.ImmersiveVisorGuid);
                using var availability = new SettingsAvailabilityScope(setup.Weapon, plugins.ToArray());
                foreach (HudTheme theme in new[] { HudTheme.Vanilla, HudTheme.Hairline, HudTheme.Immersive })
                {
                    NativeSettingsRegistry registry = Builtins();
                    SettingsPage.RegisterSiblings(registry);
                    registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(theme));
                    string page = SettingsPage.Describe(registry);
                    string expected = ExpectedPage(theme, setup.Weapon, setup.Immersive);
                    Console.WriteLine($"[#1882 S2] {theme}, {setup.Name}:\n{page}\n");
                    assert(page == expected,
                        $"#1882 S2 tables: {theme} with {setup.Name} shows the expected page"
                        + (page == expected ? "." : ". Got:\n" + page + "\nExpected:\n" + expected));
                    registry.Shutdown();
                }
            }
        }

        // A staged Immersive pages as Vanilla, less the Color preset (Immersive leaves the stock HUD in the game's colors),
        // and less Control tip style and Contract card style while its frame can draw; ImmersiveVisor stops the frame, so
        // with it the Immersive page is Vanilla's but for the Color preset. Immersive light ends the Theme section while it
        // shows. The idle Compass and Control tips rows show under every theme, and Idle fade has no Clock row. Insanity HUD
        // dropout ends Visor and damage under every theme, top level, directly under Low-health threshold.
        private static string ExpectedPage(HudTheme theme, bool weapon, bool immersiveVisor)
        {
            bool vanilla = theme != HudTheme.Hairline;
            bool stock = theme == HudTheme.Vanilla || theme == HudTheme.Immersive && immersiveVisor;
            var lines = new List<string>
            {
                "THEME: " + Rows("Theme", theme == HudTheme.Vanilla ? "Color preset" : null, "HUD scale", "HUD opacity",
                    theme == HudTheme.Immersive && !immersiveVisor ? "Immersive light" : null),
                "ELEMENTS: " + Rows("Compass", "Clock outside", "Show clock in facility", "Clock format", "Control tips",
                    stock ? "Control tip style" : null, vanilla ? null : "Planet information",
                    "Weight unit", "Animate pickups and scans", "Show crosshair", weapon ? "Vanilla cursor icon" : null),
                "IDLE FADE: " + Rows("Fade HUD when idle", "> Idle delay (off)", "> Resting opacity (off)", "> Vitals (off)",
                    "> Hotbar (off)", "> Compass (off)", "> Control tips (off)", "> Chat (off)", "Chat idle opacity"),
                "HIDE HUD: At stations, During landing, takeoff and report, During takeover, Hide HUD key",
                "VISOR AND DAMAGE: " + Rows("Show visor", immersiveVisor ? null : "> Helmet immersion",
                    immersiveVisor ? null : ">> Glass depth", immersiveVisor ? null : "> Fog strength (off)",
                    "Show danger effects", "> Low-health threshold (off)", "Insanity HUD dropout"),
            };
            if (!vanilla)
                lines.Add("SCAN: Reveal tags in a sweep, Show distance, Mark creature tags, Hold scan to pin scrap");
            lines.Add("CONTRACTS: " + Rows("Contract card", stock ? "Contract card style" : null));
            return string.Join("\n", lines);
        }

        private static string Rows(params string[] rows) => string.Join(", ", rows.Where(row => row != null));

        // #1882 (S3): Fade HUD when idle, Show visor, Helmet immersion and Show danger effects are masters. A child sits
        // one level deeper, shows while its master shows, and takes edits only while every master above it stages on; it
        // keeps its staged value while greyed. Chat idle opacity is not a child. A master must be a registered toggle.
        private static void MastersGreyTheirChildren(Fixture fixture, Action<bool, string> assert)
        {
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            MastersAtDefaults();
            using var availability = new SettingsAvailabilityScope(true);
            NativeSettingsRegistry registry = Builtins();
            string strength = VisorFogSettings.StrengthRowId;
            string glass = HelmetSettings.GlassDepthRowId;

            assert(IdleChildren.All(id => registry.ParentId(id) == FadeId && registry.Depth(id) == 1)
                && DangerChildren.All(id => registry.ParentId(id) == SettingsPage.DangerId && registry.Depth(id) == 1)
                && VisorChildren.All(id => registry.ParentId(id) == SettingsPage.ShowVisorId && registry.Depth(id) == 1)
                && registry.ParentId(glass) == HelmetSettings.ImmersionRowId && registry.Depth(glass) == 2
                && new[] { FadeId, SettingsPage.ShowVisorId, SettingsPage.DangerId, ChatOpacityId }
                    .All(id => registry.ParentId(id) == null && registry.Depth(id) == 0),
                "#1882 S3 masters: the idle rows and the threshold hang one level under their master, Helmet immersion and Fog "
                + "strength one under Show visor, Glass depth two under Show visor via Helmet immersion, and the masters and "
                + "Chat idle opacity are top level.");

            string persistedBefore = File.ReadAllText(fixture.Config.ConfigFilePath);
            int hotbar = registry.GetDropdown(HotbarIdleId);
            float delay = registry.GetSlider(DelayId);
            float threshold = registry.GetSlider(ThresholdId);
            assert(IdleChildren.All(registry.IsVisible) && IdleChildren.All(id => !registry.IsActive(id))
                && DangerChildren.All(registry.IsVisible) && DangerChildren.All(id => !registry.IsActive(id))
                && !registry.SetDropdown(HotbarIdleId, (hotbar + 1) % 4) && registry.GetDropdown(HotbarIdleId) == hotbar
                && !registry.SetSlider(DelayId, 10f) && Near(registry.GetSlider(DelayId), delay)
                && !registry.SetSlider(ThresholdId, 50f) && Near(registry.GetSlider(ThresholdId), threshold),
                "#1882 S3 masters: with Fade HUD when idle and Show danger effects off, their rows show greyed and refuse edits.");
            assert(registry.IsActive(FadeId) && registry.IsActive(ChatOpacityId) && registry.SetSlider(ChatOpacityId, 0.5f),
                "#1882 S3 masters: Chat idle opacity is not a child and takes an edit with Fade HUD when idle off.");

            assert(registry.SetToggle(FadeId, true) && IdleChildren.All(registry.IsActive)
                && registry.SetDropdown(HotbarIdleId, (int)HudIdleMode.Hide) && HudIdleFadeSettings.Hotbar.Value != HudIdleMode.Hide
                && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedBefore,
                "#1882 S3 masters: staging the master on (unsaved) lets its rows take edits at once, still without a write.");
            assert(registry.SetToggle(FadeId, false) && !registry.IsActive(HotbarIdleId)
                && registry.GetDropdown(HotbarIdleId) == (int)HudIdleMode.Hide && !registry.SetDropdown(HotbarIdleId, 0),
                "#1882 S3 masters: staging the master off again greys the row; it keeps its staged Hide and refuses more edits.");
            registry.Discard();

            VisorFogSettings.VisorFog.Value = true;
            assert(VisorChildren.All(registry.IsActive) && registry.IsActive(glass),
                "#1882 S3 masters: Show visor on, Helmet immersion on and Visor Fog on in the file: the visor rows and Glass depth take edits.");
            assert(registry.SetToggle(HelmetSettings.ImmersionRowId, false) && registry.IsVisible(glass) && !registry.IsActive(glass)
                && !registry.SetSlider(glass, 1.5f) && registry.IsActive(strength),
                "#1882 S3 masters: staging Helmet immersion off greys Glass depth; it still shows and refuses an edit, and Fog strength stays active.");
            assert(registry.SetToggle(HelmetSettings.ImmersionRowId, true) && registry.IsActive(glass)
                && registry.SetToggle(SettingsPage.ShowVisorId, false) && VisorChildren.All(id => registry.IsVisible(id) && !registry.IsActive(id))
                && registry.IsVisible(strength) && !registry.IsActive(strength) && !registry.SetSlider(strength, 0.5f)
                && registry.IsVisible(glass) && !registry.IsActive(glass) && !registry.SetSlider(glass, 0.5f),
                "#1882 S3 masters: Helmet immersion staged back on lets Glass depth take edits, and Show visor off then greys Helmet "
                + "immersion, Fog strength and Glass depth too though Helmet immersion and Visor Fog stay on.");
            registry.Discard();

            assert(registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Hairline))
                && registry.SetToggle(FadeId, true)
                && registry.IsActive("y4ngz.ui.compass-idle") && registry.IsActive("y4ngz.ui.control-tips-idle")
                && !registry.IsVisible("y4ngz.ui.clock-idle"),
                "#1882 S3 masters: under Hairline with the master on, the Compass and Control tips rows take edits, and there is no Clock row.");
            registry.Discard();

            var warnings = new List<string>();
            var bare = new NativeSettingsRegistry(warnings.Add);
            bare.Register("Fixture", new HudSettingsDropdown("fixture.mode", "Mode", "", new[] { "A", "B" }, 0, () => 0, _ => { }));
            bool unknown = bare.Register("Fixture", new HudSettingsToggle("fixture.a", "A", "", true, () => true, _ => { }), "fixture.missing", null);
            bool dropdown = bare.Register("Fixture", new HudSettingsToggle("fixture.b", "B", "", true, () => true, _ => { }), "fixture.mode", null);
            assert(!unknown && !dropdown && bare.Count == 1 && warnings.Count == 2
                && bare.Depth("fixture.a") == -1 && bare.ParentId("fixture.mode") == null,
                "#1882 S3 masters: a row whose master is unknown or not a toggle is refused, with one warning each.");
        }

        // #1882 (S4): a row that would change nothing in this game is hidden. The cursor icon row needs a weapon mod's
        // reticle provider or BetterArmory; Helmet immersion, Glass depth and Fog strength hide while ImmersiveVisor is
        // loaded. The probes are asked live, a hidden row refuses edits, and Reset to defaults still writes a hidden
        // row's default.
        private static void AvailabilityHidesDeadRows(Fixture fixture, Action<bool, string> assert)
        {
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            VisorSettings.ShowVisor.Value = true;
            HelmetSettings.ImmersionEntry.Value = true;
            VisorFogSettings.VisorFog.Value = true;
            const string cursor = "y4ngz.ui.reticle-style";
            string[] stages =
            {
                HelmetSettings.ImmersionRowId, HelmetSettings.GlassDepthRowId, VisorFogSettings.StrengthRowId,
            };

            using (new SettingsAvailabilityScope(false))
            {
                NativeSettingsRegistry registry = Builtins();
                assert(!registry.IsVisible(cursor) && !registry.SetDropdown(cursor, 0),
                    "#1882 S4 availability: with no weapon mod the cursor icon row is hidden and refuses an edit.");
                assert(stages.All(registry.IsVisible) && registry.IsVisible(SettingsPage.ShowVisorId),
                    "#1882 S4 availability: without ImmersiveVisor, Helmet immersion, Glass depth and Fog strength show.");
                NativeSettingsAvailability.WeaponProviderRegistered = () => true;
                assert(registry.IsVisible(cursor) && registry.SetDropdown(cursor, 0),
                    "#1882 S4 availability: a provider arriving later shows its row on the next check, without registering again.");
                NativeSettingsAvailability.WeaponProviderRegistered = () => false;
                NativeSettingsAvailability.PluginLoaded = guid => guid == NativeSettingsAvailability.BetterArmoryGuid;
                assert(registry.IsVisible(cursor) && registry.SetDropdown(cursor, 0),
                    "#1882 S4 availability: a plugin arriving later shows its row on the next check, without registering again.");
            }
            using (new SettingsAvailabilityScope(false, NativeSettingsAvailability.BetterArmoryGuid))
                assert(Builtins().IsVisible(cursor), "#1882 S4 availability: BetterArmory loaded alone shows the cursor icon row.");
            using (new SettingsAvailabilityScope(true))
                assert(Builtins().IsVisible(cursor), "#1882 S4 availability: a registered weapon reticle provider alone shows the cursor icon row.");
            using (new SettingsAvailabilityScope(true, VisorPostFxCoexistence.ImmersiveVisorGuid))
            {
                NativeSettingsRegistry registry = Builtins();
                assert(stages.All(id => !registry.IsVisible(id))
                    && registry.IsVisible(SettingsPage.ShowVisorId)
                    && !registry.SetToggle(HelmetSettings.ImmersionRowId, false) && !registry.SetSlider(VisorFogSettings.StrengthRowId, 1.5f)
                    && !registry.SetSlider(HelmetSettings.GlassDepthRowId, 1.5f),
                    "#1882 S4 availability: ImmersiveVisor hides Helmet immersion, Glass depth and Fog strength, keeps "
                    + "Show visor, and a hidden stage row refuses an edit.");

                VisorFogSettings.FogStrength.Value = 2f;
                HelmetSettings.ImmersionEntry.Value = !(bool)HelmetSettings.ImmersionEntry.DefaultValue;
                HelmetSettings.GlassDepthEntry.Value = 2f;
                registry = Builtins();
                registry.ResetToDefaultsAndSave();
                assert(Equals(VisorFogSettings.FogStrength.BoxedValue, VisorFogSettings.FogStrength.DefaultValue)
                    && Equals(HelmetSettings.ImmersionEntry.BoxedValue, HelmetSettings.ImmersionEntry.DefaultValue)
                    && Equals(HelmetSettings.GlassDepthEntry.BoxedValue, HelmetSettings.GlassDepthEntry.DefaultValue),
                    "#1882 S4 availability: Reset to defaults writes the hidden rows' defaults too.");
            }
            using (new SettingsAvailabilityScope(false))
            {
                NativeSettingsAvailability.Clear();
                assert(!NativeSettingsAvailability.IsPluginLoaded(NativeSettingsAvailability.BetterArmoryGuid)
                    && !NativeSettingsAvailability.WeaponProvider() && NativeSettingsAvailability.VisorStagesAllowed(),
                    "#1882 S4 availability: with no probes installed every rule answers absent (the visor stages allowed).");
            }
        }

        // The idle Compass row shows under every theme, one level under Fade HUD when idle, and takes edits there: the
        // compass's own idle fade acts on the stock compass, Hairline's tape and caret and the Immersive frame's strip.
        // The idle Control tips row shows under every theme too. Idle fade has no Clock row under any theme: the clock
        // follows the HUD. Immersive is staged with every frame prerequisite on, so its frame can draw (Control tip style,
        // which yields to the frame, hides).
        private static void IdleRowsShowUnderEveryTheme(Fixture fixture, Action<bool, string> assert)
        {
            TestThemePackages.InstallImmersive();
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            MastersAtDefaults();
            HudIdleFadeSettings.Enabled.Value = true;
            const string compass = "y4ngz.ui.compass-idle";
            const string tips = "y4ngz.ui.control-tips-idle";
            const string clock = "y4ngz.ui.clock-idle";
            string[] order =
            {
                FadeId, DelayId, RestingId, "y4ngz.ui.vitals-idle", HotbarIdleId, compass, tips, "y4ngz.ui.chat-idle",
                ChatOpacityId,
            };

            using (new SettingsAvailabilityScope(false))
            {
                foreach (HudTheme theme in new[] { HudTheme.Vanilla, HudTheme.Hairline, HudTheme.Immersive })
                {
                    NativeSettingsRegistry registry = Builtins();
                    try
                    {
                        bool staged = registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(theme));
                        bool frameDraws = theme != HudTheme.Immersive || !registry.IsVisible(TooltipTypeId);
                        string[] idle = SettingsPage.Arrange(registry)
                            .First(column => column.Rows.Any(row => row.Id == FadeId)).Rows.Select(row => row.Id).ToArray();
                        assert(staged && idle.SequenceEqual(order) && registry.Depth(clock) == -1 && !registry.IsVisible(clock),
                            $"IDLE-B: under {theme} Idle fade has no Clock row and lists Fade HUD when idle, Idle delay, Resting opacity, "
                            + $"Vitals, Hotbar, Compass, Control tips, Chat and Chat idle opacity in that order (got {string.Join(", ", idle)}).");
                        string compassState = RowState(registry, compass);
                        string tipsState = RowState(registry, tips);
                        assert(frameDraws && registry.ParentId(compass) == FadeId && registry.Depth(compass) == 1
                                && compassState == "shown" && tipsState == "shown",
                            $"IDLE-D: under {theme} (the Immersive frame able to draw) the idle Compass and Control tips rows show one "
                            + $"level under Fade HUD when idle and take edits (Compass {compassState}, Control tips {tipsState}, parent "
                            + $"{registry.ParentId(compass)}).");
                    }
                    finally { registry.Shutdown(); }
                }
            }
        }

        // An option of a dropdown other than its staged one.
        private static int Next(NativeSettingsRegistry registry, string id) =>
            (registry.GetDropdown(id) + 1) % ((HudSettingsDropdown)Find(registry, id)).Options.Count;

        // "shown" for a row that shows and takes an edit, "hidden" for one that is hidden and refuses it, else what it did.
        private static string RowState(NativeSettingsRegistry registry, string id)
        {
            bool visible = registry.IsVisible(id);
            int option = Next(registry, id);
            bool edited = registry.SetDropdown(id, option) && registry.GetDropdown(id) == option;
            if (visible == edited)
                return visible ? "shown" : "hidden";
            return (visible ? "shown" : "hidden") + (edited ? " but took an edit" : " but refused an edit");
        }

        // #1882 (S5): the page shows a hovered or selected row's description on one help line, so every description is
        // one line of at most 150 characters.
        private static void DescriptionsFitOneHelpLine(Fixture fixture, Action<bool, string> assert)
        {
            using var availability = new SettingsAvailabilityScope(true);
            NativeSettingsRegistry registry = Builtins();
            SettingsPage.RegisterSiblings(registry);
            var problems = new List<string>();
            for (int index = 0; index < registry.Count; index++)
            {
                HudSettingsControl control = registry.ControlAt(index);
                string text = control.Description;
                if (string.IsNullOrWhiteSpace(text) || text.Length > 150 || text.IndexOf('\n') >= 0)
                    problems.Add($"{control.Id} ({text?.Length ?? 0} characters)");
            }
            assert(problems.Count == 0,
                "#1882 S5 help line: every built-in and sibling row has a one-line description of 1-150 characters (offending: "
                + string.Join(", ", problems) + ").");
        }

        // #1882 (S6): siblings published before #1882 keep working. Contracted 1.0.2 put its report row in Contracts
        // under its old label and registered its card style row without the yield-to-Immersive member, so that row
        // shows under a staged Immersive too; Monitor Takeover had its own section; a section the page does not list
        // follows the listed ones by name. A row in a listed section but not in the page's list follows the listed
        // rows, and a section name in other casing joins the same column.
        private static void OlderSiblingRowsStillLand(Fixture fixture, Action<bool, string> assert)
        {
            TestThemePackages.InstallImmersive();
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            MastersAtDefaults();
            using var availability = new SettingsAvailabilityScope(false);
            foreach (bool siblingsFirst in new[] { false, true })
            {
                var registry = new NativeSettingsRegistry();
                if (!siblingsFirst)
                    NativeHudSettingsBuiltins.Register(registry);
                registry.Register("Contracts", new HudSettingsToggle("y4ngz.contracted.hide-hud-during-report",
                    "Hide HUD during report", "Contracted 1.0.2 row.", true, () => true, _ => { }));
                registry.Register("Contracts", new HudSettingsDropdown("y4ngz.contracted.contract-card", "Contract card",
                    "Contracted 1.0.2 row.", new[] { "Always", "Never", "Fade After 15 Seconds" }, 0, () => 0, _ => { }));
                registry.Register("Contracts", new HudSettingsDropdown("y4ngz.contracted.card-style", "Contract card style",
                    "Contracted 1.0.2 row.", new[] { "Framed", "Minimal", "Bracket" }, 1, () => 1, _ => { })
                {
                    VisibleForThemes = new[] { HudTheme.Vanilla }
                });
                registry.Register("Monitor Takeover", new HudSettingsToggle("y4ngz.takeover.hide-hud",
                    "Hide HUD during takeover", "Older Monitor Takeover row.", true, () => true, _ => { }));
                registry.Register("LethalCCTV", new HudSettingsToggle("y4ngz.cctv.hide-hud-on-focus",
                    "Hide HUD on CCTV focus", "A section the page does not list.", true, () => true, _ => { }));
                registry.Register("hide hud", new HudSettingsToggle("other.plugin.hide-hud-in-cutscene",
                    "During cutscene", "A row the page does not list, in a listed section.", true, () => true, _ => { }));
                if (siblingsFirst)
                    NativeHudSettingsBuiltins.Register(registry);
                registry.Open();

                List<string> page = SettingsPage.Describe(registry).Split('\n').ToList();
                string[] tail =
                {
                    "CONTRACTS: Contract card, Contract card style, Hide HUD during report",
                    "LETHALCCTV: Hide HUD on CCTV focus",
                    "MONITOR TAKEOVER: Hide HUD during takeover",
                };
                string hideHud = page.FirstOrDefault(line => line.StartsWith("HIDE HUD:", StringComparison.Ordinal));
                assert(page.Count >= tail.Length && page.Skip(page.Count - tail.Length).SequenceEqual(tail)
                    && hideHud == "HIDE HUD: At stations, During landing, takeoff and report, Hide HUD key, During cutscene"
                    && page.Count(line => line.StartsWith("HIDE HUD", StringComparison.OrdinalIgnoreCase)) == 1,
                    $"#1882 S6 older siblings ({(siblingsFirst ? "siblings first" : "built-ins first")}): Contracted 1.0.2's rows end the "
                    + "Contracts column with its old report row, LethalCCTV and Monitor Takeover follow by name, and a 'hide hud' row joins "
                    + "HIDE HUD after its listed rows. Got:\n" + string.Join("\n", page));

                bool staged = registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Immersive));
                assert(staged && NativeSettingsAvailability.ImmersiveOffReason() == null
                    && registry.IsVisible("y4ngz.contracted.card-style") && registry.IsActive("y4ngz.contracted.card-style"),
                    $"#1882 S6 older siblings ({(siblingsFirst ? "siblings first" : "built-ins first")}): Contracted 1.0.2's card style "
                    + "row sets no yield-to-Immersive member, so it still shows under a staged Immersive whose frame can draw.");
            }
        }

        // #1882 (S7): each built-in row's page section is its key's cfg section, and every toggle row added or moved by
        // #1882 reads and commits its own key and no other.
        // The Visor and damage rows are the exception to the section rule: they sit in one section and write [Visor FX],
        // [Helmet], [Damage Feedback] or, for Insanity HUD dropout, [Theme].
        private static void EveryRowWritesItsOwnKeyInItsSection(Fixture fixture, Action<bool, string> assert)
        {
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            using var availability = new SettingsAvailabilityScope(true);
            var backing = new Dictionary<string, ConfigEntryBase>
            {
                [NativeSettingsRegistry.ThemeId] = UiTheme.HudThemeSetting,
                [NativeSettingsRegistry.PresetId] = UiTheme.ColorTheme,
                ["y4ngz.ui.hud-scale"] = HudScaleSettings.Scale,
                ["y4ngz.ui.hud-opacity"] = HudOpacitySettings.Opacity,
                ["y4ngz.ui.immersive-light"] = ImmersiveFrameSettings.LightEntry,
                [DropoutId] = HudDropoutSettings.Enabled,
                [CompassId] = UiCoverageSettings.CompassVisibility,
                ["y4ngz.ui.clock-outside"] = ClockVisibilitySettings.Outside,
                ["y4ngz.ui.clock-inside-facility"] = ClockVisibilitySettings.InsideFacility,
                ["y4ngz.ui.clock-format"] = ClockFormatSettings.Format,
                ["y4ngz.ui.control-tips"] = ControlTipsVisibility.Mode,
                [TooltipTypeId] = VanillaTooltipSettings.Type,
                [PlanetInformationId] = PlayerHudSettings.ShowPlanetInformation,
                [WeightUnitId] = PlayerHudSettings.WeightUnitEntry,
                ["y4ngz.ui.pickup-scan-feedback"] = HudFeedbackSettings.PickupAndScanFeedback,
                ["y4ngz.ui.crosshair"] = ReticleSettings.ShowCrosshairEntry,
                ["y4ngz.ui.reticle-style"] = ReticleSettings.CursorIconEntry,
                [FadeId] = HudIdleFadeSettings.Enabled,
                [DelayId] = HudIdleFadeSettings.DelaySeconds,
                [RestingId] = HudIdleFadeSettings.RestingOpacity,
                ["y4ngz.ui.vitals-idle"] = HudIdleFadeSettings.Vitals,
                [HotbarIdleId] = HudIdleFadeSettings.Hotbar,
                ["y4ngz.ui.compass-idle"] = HudIdleFadeSettings.Compass,
                ["y4ngz.ui.control-tips-idle"] = HudIdleFadeSettings.ControlTips,
                ["y4ngz.ui.chat-idle"] = HudIdleFadeSettings.Chat,
                [ChatOpacityId] = UiCoverageSettings.ChatIdleOpacity,
                ["y4ngz.ui.hide-hud-at-stations"] = HudVisibilitySettings.HideHudAtStations,
                ["y4ngz.ui.hide-hud-transit-and-report"] = HudVisibilitySettings.HideHudDuringTransitAndReport,
                ["y4ngz.ui.hide-hud-key"] = HudVisibilitySettings.HideHudHotkey,
                [SettingsPage.ShowVisorId] = VisorSettings.ShowVisor,
                [VisorFogSettings.StrengthRowId] = VisorFogSettings.FogStrength,
                [HelmetSettings.ImmersionRowId] = HelmetSettings.ImmersionEntry,
                [HelmetSettings.GlassDepthRowId] = HelmetSettings.GlassDepthEntry,
                [SettingsPage.DangerId] = DangerHudSettings.EnabledEntry,
                [ThresholdId] = DangerHudSettings.LowHealthThresholdEntry,
                ["y4ngz.ui.scan-sweep-reveal"] = ScanSettings.SweepReveal,
                ["y4ngz.ui.scan-show-distance"] = ScanSettings.ShowDistance,
                ["y4ngz.ui.scan-threat-tags"] = ScanSettings.ThreatTags,
                ["y4ngz.ui.scan-pin-on-hold"] = ScanSettings.PinOnHold,
            };
            NativeSettingsRegistry builtIns = Builtins();
            var mismatched = new List<string>();
            for (int index = 0; index < builtIns.Count; index++)
            {
                string id = builtIns.ControlAt(index).Id;
                if (!backing.TryGetValue(id, out ConfigEntryBase entry))
                    mismatched.Add(id + " has no backing key in this table");
                else if (builtIns.SectionAt(index) != ExpectedPageSection(id, entry.Definition.Section))
                    mismatched.Add($"{id} sits in {builtIns.SectionAt(index)} but writes [{entry.Definition.Section}]");
            }
            assert(mismatched.Count == 0 && builtIns.Count == backing.Count
                    && HelmetSettings.ImmersionEntry.Definition.Section == HelmetSettings.ConfigSection
                    && HelmetSettings.GlassDepthEntry.Definition.Section == HelmetSettings.ConfigSection,
                $"#1882 S7 sections: each of the {backing.Count} built-in rows sits in the page section named like its key's cfg section, "
                + "but the Visor and damage rows, which sit in that one section and write [Visor FX], [Helmet], [Damage Feedback] or, "
                + "for Insanity HUD dropout, [Theme] (" + string.Join("; ", mismatched) + ").");

            var toggles = new (string Id, ConfigEntry<bool> Entry)[]
            {
                (PlanetInformationId, PlayerHudSettings.ShowPlanetInformation),
                ("y4ngz.ui.hide-hud-at-stations", HudVisibilitySettings.HideHudAtStations),
                ("y4ngz.ui.hide-hud-transit-and-report", HudVisibilitySettings.HideHudDuringTransitAndReport),
                (HelmetSettings.ImmersionRowId, HelmetSettings.ImmersionEntry),
                (SettingsPage.DangerId, DangerHudSettings.EnabledEntry),
            };
            foreach ((string id, ConfigEntry<bool> entry) in toggles)
            {
                // Every master above the row on, saved, so the row takes the edit.
                VisorSettings.ShowVisor.Value = true;
                if (id != SettingsPage.DangerId)
                    DangerHudSettings.EnabledEntry.Value = true;
                UiTheme.HudThemeSetting.Value = id == PlanetInformationId ? HudTheme.Hairline : HudTheme.Vanilla;
                fixture.Config.Save();
                bool before = entry.Value;
                var others = toggles.Where(other => other.Id != id).ToDictionary(other => other.Id, other => other.Entry.Value);
                NativeSettingsRegistry registry = Builtins();
                string key = $"[{entry.Definition.Section}] {entry.Definition.Key}";
                assert(registry.GetToggle(id) == before && registry.SetToggle(id, !before) && entry.Value == before,
                    $"#1882 S7 keys: the {id} row reads {key} and stages an edit without writing it.");
                registry.Save();
                assert(entry.Value == !before
                    && Persisted(fixture, entry.Definition.Section, entry.Definition.Key) == (!before ? "true" : "false")
                    && toggles.Where(other => other.Id != id).All(other => other.Entry.Value == others[other.Id])
                    && Builtins().GetToggle(id) == !before,
                    $"#1882 S7 keys: Save writes {key} = {!before} and no other row's key, and reopening reads it back.");
            }
        }

        // The page section a built-in row with this id and cfg section sits in.
        private static string ExpectedPageSection(string id, string cfgSection) =>
            id == DropoutId || cfgSection == HelmetSettings.ConfigSection || cfgSection == VisorSettings.ConfigSection
                || cfgSection == DangerHudSettings.ConfigSection
                ? NativeSettingsPageOrder.VisorAndDamage
                : cfgSection;

        // #1882 (S9): the Low-health threshold row is the [Damage Feedback] Low Health Threshold key itself: a
        // whole-number slider over the key's own range and default, read and written through stage + Save.
        private static void LowHealthThresholdRowRoundTrips(Fixture fixture, Action<bool, string> assert)
        {
            ConfigEntry<int> entry = DangerHudSettings.LowHealthThresholdEntry;
            var range = (AcceptableValueRange<int>)entry.Description.AcceptableValues;
            DangerHudSettings.EnabledEntry.Value = true;
            NativeSettingsRegistry registry = Builtins();
            var row = Find(registry, ThresholdId) as HudSettingsSlider;
            assert(row != null && row.Label == "Low-health threshold" && Near(row.Min, range.MinValue) && Near(row.Max, range.MaxValue)
                && Near(row.Step, 1f) && Near(row.DefaultValue, (int)entry.DefaultValue) && Near(registry.GetSlider(ThresholdId), entry.Value),
                "#1882 S9 threshold: the row is a step-1 slider over the key's range and default, reading the saved value.");
            if (row == null)
                return;

            string persistedBefore = File.ReadAllText(fixture.Config.ConfigFilePath);
            assert(registry.SetSlider(ThresholdId, 42.4f) && Near(registry.GetSlider(ThresholdId), 42f)
                && entry.Value != 42 && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedBefore,
                "#1882 S9 threshold: a staged 42.4 snaps to 42 and changes neither the key nor the disk before Save.");
            assert(!registry.SetSlider(ThresholdId, range.MinValue - 1) && !registry.SetSlider(ThresholdId, range.MaxValue + 1)
                && Near(registry.GetSlider(ThresholdId), 42f),
                "#1882 S9 threshold: a value outside the key's range is refused and the staged 42 stays.");
            registry.Save();
            assert(entry.Value == 42 && Persisted(fixture, DangerHudSettings.ConfigSection, entry.Definition.Key) == "42"
                && Near(Builtins().GetSlider(ThresholdId), 42f),
                "#1882 S9 threshold: Save writes [Damage Feedback] Low Health Threshold = 42 and reopening reads it back.");
        }
    }
}
