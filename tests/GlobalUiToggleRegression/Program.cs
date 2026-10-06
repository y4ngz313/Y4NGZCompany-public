using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #615 task 4.1. The global UI overhaul master switch: "Enable Global UI Overhaul" under the
    /// existing, byte-frozen "06 - UI Theme" section of Contracted's config.
    ///
    /// <para>The switch has two halves and both are load-bearing. The GATED half must actually be
    /// gated: the first-party player HUD, the vanilla HUD/scan/hotbar recoloring and polish, the
    /// general terminal recoloring, and the custom UI settings controls. The EXEMPT half must
    /// actually be exempt: the contract HUD and the performance report, the contract UI
    /// coordination seams, the palette other Y4NGZ mods read by reflection, and the palette Ship
    /// Systems and Monitor Takeover read through Y4NGZCore's UiThemeState. A switch that only
    /// gets the first half right is a regression, not a feature, so this suite asserts both.</para>
    ///
    /// <para><b>Why source text, and how it is kept honest.</b> Every one of these sites is a
    /// MonoBehaviour, a BepInEx binding, or a HUDManager/QuickMenuManager caller, so none of them
    /// can be Compile Include'd into a net8.0 console suite the way Y4NGZCore's module contracts
    /// are. What IS executed is the guard matcher itself, against synthetic fixtures that omit or
    /// fake the guard - see <see cref="AssertGuardMatcherMatchesWhatItClaimsTo"/>. That is the
    /// same discipline ModuleLifecycleRegression applies to its plugin-type and bootstrap-type
    /// matchers.</para>
    /// </summary>
    internal static class Program
    {
        private static int _failures;
        private static int _passes;

        /// <summary>The one spelling of the switch. Renaming it must break this suite loudly.</summary>
        private const string GuardMember = "UiTheme.GlobalUiOverhaulEnabled";

        /// <summary>The config key. Byte-frozen the moment it ships; a rename orphans user settings.</summary>
        private const string ConfigKey = "\"Enable Global UI Overhaul\"";

        private const string ConfigSectionLiteral = "\"06 - UI Theme\"";

        /// <summary>
        /// Apply-shaped entry points on <c>VanillaUiThemePolish</c> that are legitimately NOT
        /// behind the general-UI gate, each with the reason it is exempt. Every other one the
        /// enumerator finds must consult <c>RecoloringEnabled()</c>.
        /// </summary>
        private static readonly Dictionary<string, string> UngatedApplyEntryPoints = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // The performance report is contract UI and is exempt from the master switch by the
            // settled exemption list. This member applies PerformanceReportThemeApplicator first
            // and only then consults the gate for the trailing general-HUD sweep, so it is
            // *partly* gated - which is why it cannot be asserted as either.
            ["ApplyPerformanceReportNow"] =
                "the performance report is contract UI; it themes the report before consulting the gate",
        };

        /// <summary>
        /// Matches an externally reachable apply-shaped member declaration. Deliberately limited
        /// to <c>internal</c>/<c>public</c> <c>static</c>: everything private in this file
        /// (<c>ApplyText</c>, <c>ApplyGraphic</c>, <c>ApplyTerminal</c>, the two dozen others) is
        /// interior implementation that is only ever reached through one of these, so requiring a
        /// gate on each of them would assert a redundancy rather than a guarantee. The
        /// <c>Postfix</c> methods on the Harmony patch classes at the bottom of the file are
        /// private too, and are covered by the entry point each of them calls.
        ///
        /// <para><b>Shape coverage.</b> The first version of this pattern hardcoded
        /// <c>internal|public</c> then <c>static</c> then one return-type token then the name then
        /// <c>(</c>. That is the only shape currently in the file, which is exactly the problem: a
        /// NEW entry point written as <c>static internal</c>, as a generic
        /// (<c>ApplyFoo&lt;T&gt;(</c>), or as an expression-bodied member would not have matched,
        /// and with the floor at eight and the count exactly eight nothing would have failed. So
        /// the modifier run is now order-independent and set-based, the generic parameter list is
        /// optional, and <see cref="EnumerateApplyEntryPoints"/> extracts expression bodies as
        /// well as block bodies.</para>
        ///
        /// <para>Broadening a regex cannot prove it is broad enough, so it is not the only line of
        /// defence: <see cref="ApplyDeclarationCandidatePattern"/> is an independently constructed,
        /// deliberately loose scan, and anything it sees that this pattern did not capture is a
        /// hard failure. Unmatchable shapes fail loudly instead of passing silently.</para>
        /// </summary>
        private const string ApplyEntryPointPattern =
            @"^[ \t]*(?<mods>(?:(?:internal|public|private|protected|static|sealed|new|override|virtual|partial|async|unsafe|extern|readonly)[ \t]+)+)"
            + @"(?<ret>[\w<>\[\],\.\?]+[ \t]+)"
            + @"(?<name>(?:Apply|Ensure)\w*)[ \t]*(?:<[^<>()]*>)?[ \t]*\(";

        /// <summary>
        /// The backstop's identifier half: an apply-shaped name followed by a call or generic
        /// bracket, anywhere. Accessibility is decided separately, by
        /// <see cref="ScanApplyDeclarationCandidates"/> walking backwards to the head of the
        /// enclosing declaration — deliberately NOT by a same-line lookahead.
        ///
        /// <para><b>Why not one line.</b> The first version of this backstop required
        /// <c>static</c>, the accessibility and the name to share a line. A live control proved
        /// that hollow: an ungated <c>internal static</c> / newline /
        /// <c>void ApplySplitLeakNow(HUDManager hud)</c> defeated the enumerator's pattern AND the
        /// backstop, and the suite stayed green at its floor — the exact silent skip the backstop
        /// exists to prevent. Spanning back to the previous <c>{</c>, <c>}</c> or <c>;</c> makes
        /// the check independent of how the declaration is wrapped.</para>
        /// </summary>
        private const string ApplyDeclarationCandidatePattern =
            @"\b(?<name>(?:Apply|Ensure)\w*)[ \t]*[<(]";

        private static int Main()
        {
            string root = FindRepositoryRoot();

            AssertGuardMatcherMatchesWhatItClaimsTo();
            AssertApplyEntryPointEnumeratorMatchesWhatItClaimsTo();

            SwitchIsBoundOnceInTheFrozenSection(root);
            SwitchIsLatchedAtStartupAndSaysSoInItsDescription(root);
            SwitchDefaultsToTheOverhaulBeingOn(root);

            GeneralRecoloringIsGatedAtItsSingleChokePoint(root);
            ThemeListenerRestoresVanillaWhenTheSwitchIsOff(root);
            FirstPartyPlayerHudIsGatedButTheSharedHostLayerIsNot(root);
            PlayerHudEffectiveEnabledIsGated(root);
            CustomUiSettingsControlsAreGated(root);

            PerformanceReportIsExemptAndAppliedBeforeTheRecolorGate(root);
            ContractUiIsExempt(root);
            ContractUiCoordinationSeamsAreExempt(root);
            MigratedGameplayPresentationLivesInY4ngzUi(root);
            PublicPaletteSurfaceIsExempt(root);
            CoreUiThemeStatePublishIsExempt(root);
            CustomTerminalFeaturesSurviveTheTerminalRecolorGate(root);
            SiblingPluginsDoNotReferenceContractedUiClasses(root);

            Console.WriteLine(_failures == 0
                ? $"GlobalUiToggleRegression: all {_passes} checks passed."
                : $"GlobalUiToggleRegression: FAILED {_failures} check(s), {_passes} passed.");
            return _failures == 0 ? 0 : 1;
        }

        // ---------------------------------------------------------------- the matcher, and its
        // negative controls. Everything below this point trusts HasGuard/IsConjoinedWithGuard, so
        // these two routines are the only thing standing between "the gate is there" and "the
        // check cannot tell". They are run first, and they are run against sources that are
        // supposed to FAIL as well as sources that are supposed to pass.

        /// <summary>True when <paramref name="body"/> early-returns on the switch being off.</summary>
        private static bool HasEarlyReturnGuard(string body)
        {
            string code = string.Join("\n", CodeLines(body));
            int guard = code.IndexOf("!" + GuardMember, StringComparison.Ordinal);
            if (guard < 0)
                return false;

            // The `return;` has to be what the guard controls, not merely something later in the
            // method. Anything more than a line or two between them is a different statement.
            int ret = code.IndexOf("return", guard, StringComparison.Ordinal);
            if (ret < 0)
                return false;
            return CountOccurrences(code.Substring(guard, ret - guard), "\n") <= 2;
        }

        /// <summary>True when <paramref name="body"/> ANDs the switch into a returned expression.</summary>
        private static bool IsConjoinedWithGuard(string body)
        {
            string code = string.Join("\n", CodeLines(body));
            return code.Contains(GuardMember + " &&", StringComparison.Ordinal)
                || code.Contains("&& " + GuardMember, StringComparison.Ordinal);
        }

        private static void AssertGuardMatcherMatchesWhatItClaimsTo()
        {
            // Positive controls.
            Assert(HasEarlyReturnGuard("if (!" + GuardMember + ")\n    return;\nDoWork();"),
                "The early-return matcher must recognise the guard shape the real sites use.");
            Assert(IsConjoinedWithGuard("return " + GuardMember + " && other;"),
                "The conjunction matcher must recognise a leading AND of the guard.");
            Assert(IsConjoinedWithGuard("return other && " + GuardMember + ";"),
                "The conjunction matcher must recognise a trailing AND of the guard.");

            // Negative controls: an ungated site, and three ways of looking gated without being.
            Assert(!HasEarlyReturnGuard("DoWork();\nreturn;"),
                "The early-return matcher must reject a body with no guard at all.");
            Assert(!IsConjoinedWithGuard("return other;"),
                "The conjunction matcher must reject a body with no guard at all.");
            Assert(!HasEarlyReturnGuard("// if (!" + GuardMember + ")\n//     return;\nDoWork();"),
                "A guard that exists only in a comment must not count as a guard.");
            Assert(!IsConjoinedWithGuard("// return " + GuardMember + " && other;"),
                "A conjunction that exists only in a comment must not count as a guard.");
            Assert(!IsConjoinedWithGuard("return " + GuardMember + " || other;"),
                "An OR of the guard does not gate anything and must not count as a guard.");
            Assert(!HasEarlyReturnGuard(
                    "if (!" + GuardMember + ")\n    Log();\n    Log();\n    Log();\n    Log();\nreturn;"),
                "A `return` several statements away from the guard must not count as guarded by it.");

            // The identifier matcher used by the sibling-plugin scan, and its one interesting
            // negative: Ship Systems' own ShipUiTheme facade must not read as Contracted's UiTheme.
            Assert(ContainsIdentifier("x = UiTheme.Accent;", "UiTheme."),
                "The identifier matcher must recognise a bare reference to the type.");
            Assert(ContainsIdentifier("UiTheme.Accent", "UiTheme."),
                "The identifier matcher must recognise a reference at the start of the input.");
            Assert(!ContainsIdentifier("x = ShipUiTheme.UiAccent;", "UiTheme."),
                "ShipUiTheme is Ship Systems' own facade over UiThemeState and must not be flagged.");
            Assert(!ContainsIdentifier("x = MyPlayerHudSettings.Value;", "PlayerHudSettings"),
                "A longer identifier ending in the searched name must not be flagged.");
        }

        // ---------------------------------------------------------------- the switch itself

        private static void SwitchIsBoundOnceInTheFrozenSection(string root)
        {
            string uiTheme = ReadUiTheme(root);
            string code = string.Join("\n", CodeLines(uiTheme));

            Assert(CountOccurrences(code, ConfigKey) == 1,
                "The master switch's config key must be bound exactly once.");

            string bind = Between(code, ConfigKey, ");");
            // The section is the file's own ConfigSection constant, so assert both halves: that
            // the binding uses it, and that the constant is still the frozen literal.
            Assert(code.Contains("private const string ConfigSection = " + ConfigSectionLiteral + ";",
                    StringComparison.Ordinal),
                "The UI theme section name must stay byte-frozen at " + ConfigSectionLiteral + ".");
            Assert(Between(code, "GlobalUiOverhaul = _config.Bind(", ConfigKey).Contains(
                    "ConfigSection,", StringComparison.Ordinal),
                "The master switch must be bound into the existing UI theme section, not a new one.");
            Assert(bind.Length > 0, "The master switch's binding must carry a description.");

            // No existing key may have been renamed or re-typed to make room for it.
            foreach (string frozen in new[]
                     {
                         "\"Color Theme\"",
                         "\"Vanilla UI Recoloring Enabled\"",
                         "\"Runtime Theme Sweeps Enabled\"",
                         "\"Runtime Theme Sweep Interval Seconds\"",
                     })
            {
                Assert(code.Contains(frozen, StringComparison.Ordinal),
                    $"Existing config key {frozen} must survive the master switch verbatim.");
            }
        }

        private static void SwitchIsLatchedAtStartupAndSaysSoInItsDescription(string root)
        {
            string uiTheme = ReadUiTheme(root);
            string code = string.Join("\n", CodeLines(uiTheme));

            // Latched: assigned exactly once, from the binding, and exposed read-only. Two of the
            // five gated surfaces are built into the game's own menu hierarchy and have no removal
            // path, so a live flip could only half-apply. See the note on GlobalUiOverhaulEnabled.
            // Exactly two writes exist: the field's own declaration default, and the single latch
            // in BindConfig. A third would mean some surface can move the switch at runtime.
            Assert(CountOccurrences(code, "_globalUiOverhaulEnabled = ") == 2,
                "The master switch must be written exactly twice: its declaration default and one latch.");
            Assert(code.Contains("private static bool _globalUiOverhaulEnabled = true;", StringComparison.Ordinal),
                "The latch must default to the overhaul being on before the config is bound.");
            Assert(CountOccurrences(code, "_globalUiOverhaulEnabled = GlobalUiOverhaul.Value;") == 1,
                "The latch must be seeded from the bound config entry, exactly once.");
            Assert(code.Contains("public static bool GlobalUiOverhaulEnabled => _globalUiOverhaulEnabled;",
                    StringComparison.Ordinal),
                "The switch must be exposed read-only; a settable one would reintroduce the half-applied flip.");

            // The acceptance nuance: startup-only is allowed only if the description says so.
            string description = Between(uiTheme, ConfigKey, ");").ToLowerInvariant();
            Assert(description.Contains("restart", StringComparison.Ordinal),
                "A startup-only switch must tell the player a restart is required.");
            Assert(description.Contains("startup only", StringComparison.Ordinal),
                "The description must state plainly that the switch is applied at startup only.");
            Assert(description.Contains("contract", StringComparison.Ordinal),
                "The description must state that contract UI is exempt.");
        }

        private static void SwitchDefaultsToTheOverhaulBeingOn(string root)
        {
            string bind = Between(string.Join("\n", CodeLines(ReadUiTheme(root))), ConfigKey, ");");
            Assert(bind.Contains("true,", StringComparison.Ordinal),
                "The master switch must default to true so an existing install's presentation is unchanged.");
        }

        // ---------------------------------------------------------------- gated sites

        private static void GeneralRecoloringIsGatedAtItsSingleChokePoint(string root)
        {
            string polish = ReadPolish(root);
            string predicate = Between(polish, "private static bool RecoloringEnabled()", "\n        }");

            Assert(IsConjoinedWithGuard(predicate),
                "Vanilla HUD/scan/hotbar/tips/terminal recoloring must be gated by the master switch.");
            Assert(predicate.Contains("HudColorPreset.Default", StringComparison.Ordinal),
                "The master switch must be ANDed onto the existing preset check, not replace it.");

            // Every apply entry point has to funnel through that one predicate. The set is DERIVED
            // from the file, not listed here: a hardcoded list is exactly how a newly added
            // ApplyFooNow() slips past the gate while the suite still reports green, which would
            // make this check attest to a promise the choke-point comment makes and it does not
            // keep. See EnumerateApplyEntryPoints and its fixtures.
            List<KeyValuePair<string, string>> entryPoints = EnumerateApplyEntryPoints(polish);
            Assert(entryPoints.Count >= 8,
                $"The apply-entry-point enumerator found only {entryPoints.Count} members; it has "
                + "stopped matching this file's declaration style and is no longer checking anything.");

            // THE BACKSTOP. A count floor alone cannot catch a NEW entry point written in a shape
            // the enumerator's regex does not handle - the count would simply stay at its floor.
            // This second, independently built scan sees apply-shaped declarations by their
            // accessibility and call bracket alone, and anything it sees that the enumerator did
            // not capture fails here. That is what makes an unmatchable declaration shape a red
            // suite rather than a silent hole.
            var enumerated = new HashSet<string>(entryPoints.Select(e => e.Key), StringComparer.Ordinal);
            foreach (string candidate in ScanApplyDeclarationCandidates(polish))
            {
                Assert(enumerated.Contains(candidate),
                    $"'{candidate}' looks like an externally reachable apply-shaped declaration in "
                    + "VanillaUiThemePolish but the entry-point enumerator did not capture it, so its "
                    + "gate was never checked. Broaden ApplyEntryPointPattern to cover its shape.");
            }

            foreach (KeyValuePair<string, string> entry in entryPoints)
            {
                if (UngatedApplyEntryPoints.TryGetValue(entry.Key, out string reason))
                {
                    // Allowlisted, and the allowlist is itself checked: an entry that stops being
                    // ungated must be removed from it rather than left as dead permission.
                    Assert(!entry.Value.Contains("if (!RecoloringEnabled())", StringComparison.Ordinal),
                        $"{entry.Key} is allowlisted as ungated ({reason}) but now early-returns on "
                        + "the gate; drop it from the allowlist.");
                    continue;
                }

                Assert(entry.Value.Contains("RecoloringEnabled()", StringComparison.Ordinal),
                    $"{entry.Key} is an apply entry point on VanillaUiThemePolish and must consult "
                    + "the gated RecoloringEnabled() choke point, or be added to the allowlist with "
                    + "a reason.");
            }

            // The allowlist may not name a member that no longer exists, or the next reader will
            // believe an exemption is in force that nothing implements.
            foreach (string allowed in UngatedApplyEntryPoints.Keys)
            {
                Assert(entryPoints.Any(e => string.Equals(e.Key, allowed, StringComparison.Ordinal)),
                    $"The ungated allowlist names '{allowed}', which VanillaUiThemePolish no longer declares.");
            }

            // Precision the enumerator cannot give: these specific members are the ones the
            // Harmony patches at the bottom of the file drive, so losing one is a behaviour change
            // even though the derived check above would still be green.
            foreach (string named in new[]
                     {
                         "EnsureInstance", "ApplyNow", "ApplyHotbarNow", "ApplyHotbarAfterSlotChange",
                         "ApplyTipsNow", "ApplyScanNow", "ApplyTerminalNow",
                     })
            {
                Assert(entryPoints.Any(e => string.Equals(e.Key, named, StringComparison.Ordinal)),
                    $"VanillaUiThemePolish must still declare the patched entry point {named}.");
            }
        }

        private static void ThemeListenerRestoresVanillaWhenTheSwitchIsOff(string root)
        {
            string branch = Between(ReadPolish(root), "private static void OnThemeChanged(HudColorPreset preset)", "\n        }");

            Assert(branch.Contains("!" + GuardMember, StringComparison.Ordinal),
                "The theme listener must take its restore branch when the master switch is off.");
            Assert(branch.Contains("RestoreAllCapturedColors();", StringComparison.Ordinal)
                && branch.Contains("DestroyInstance();", StringComparison.Ordinal),
                "The switch-off branch must restore every captured vanilla color and drop the instance.");

            // Still subscribed: the palette is exempt from the switch, so a later theme change must
            // still find this type in a well-defined state.
            string init = Between(ReadPolish(root), "internal static void Initialize()", "\n        }");
            Assert(init.Contains("UiTheme.ThemeChanged += OnThemeChanged;", StringComparison.Ordinal),
                "The polish must stay subscribed to the exempt palette event regardless of the switch.");
            Assert(!init.Contains(GuardMember, StringComparison.Ordinal),
                "Initialize must not itself be gated; the gate belongs at the apply sites.");
        }

        private static void FirstPartyPlayerHudIsGatedButTheSharedHostLayerIsNot(string root)
        {
            string source = ReadPlayerHudController(root);
            string ensure = Between(source, "internal static void Ensure(HUDManager hud)", "\n        }");

            Assert(HasEarlyReturnGuard(ensure),
                "The first-party player HUD must not be constructed when the master switch is off.");

            // ORDERING, and it is the opposite of the obvious one. GameplayHudHost paints nothing
            // of its own - it is a RectTransform/CanvasGroup root plus five bare RectTransform
            // layers - and it is the shared anchor space and visibility fade that other systems
            // parent into, including LethalCCTV's spotting-alert arcs, which resolve
            // GameplayHudHostBridge.SourceCanvas / EdgeAlertLayer by name and silently fall back to
            // the vanilla canvas root when the host is absent. Gating the host would therefore make
            // this switch change another mod's presentation, which it never promised. So the host
            // is ensured FIRST, unconditionally, and only the HUD replacement below it is gated.
            string code = string.Join("\n", CodeLines(ensure));
            int guard = code.IndexOf("!" + GuardMember, StringComparison.Ordinal);
            int host = code.IndexOf("GameplayHudHost.Ensure(", StringComparison.Ordinal);
            Assert(host >= 0, "NativePlayerHudController.Ensure must still build the shared HUD host.");
            Assert(guard >= 0 && host < guard,
                "The shared GameplayHudHost layer must be created BEFORE the master-switch gate, so "
                + "toggle-false leaves the cross-mod coordination layers intact.");

            // Nothing else in the coordination layer may pick up a gate either.
            string hostSource = string.Join("\n", CodeLines(ReadUiThemeFile(root, "GameplayHudHost.cs")));
            Assert(!hostSource.Contains("GlobalUiOverhaul", StringComparison.Ordinal),
                "GameplayHudHost is exempt coordination and must not consult the master switch.");

            // And the host must stay visually neutral, because that is the whole justification for
            // leaving it outside the gate. A Graphic here would be first-party paint the switch is
            // supposed to suppress.
            foreach (string painter in new[] { " Image", " RawImage", " Text", " TextMeshProUGUI", " Graphic" })
            {
                Assert(!hostSource.Contains(painter + " ", StringComparison.Ordinal)
                       && !hostSource.Contains(painter + "(", StringComparison.Ordinal)
                       && !hostSource.Contains(painter + ">", StringComparison.Ordinal),
                    $"GameplayHudHost must stay a neutral container; it now references{painter}, which "
                    + "is first-party paint and would have to be gated.");
            }
        }

        private static void PlayerHudEffectiveEnabledIsGated(string root)
        {
            string settings = ReadPlayerHudSettings(root);
            string effective = Between(settings, "internal static bool EffectiveEnabled", ";");

            Assert(IsConjoinedWithGuard(effective),
                "PlayerHudSettings.EffectiveEnabled must be gated so an already-built HUD stands down.");
            Assert(effective.Contains("_previewEnabled", StringComparison.Ordinal),
                "The master switch must be ANDed onto the existing preview/config resolution, not replace it.");
        }

        private static void CustomUiSettingsControlsAreGated(string root)
        {
            string colorSettings = ReadHudColorSettings(root);
            string tryInject = Between(colorSettings, "private static void TryInject(", "\n        }");
            Assert(HasEarlyReturnGuard(tryInject),
                "The injected COLOR dropdown / settings block must not be built when the switch is off.");

            // Both public entry points must funnel through the gated method.
            foreach (string entry in new[]
                     {
                         "internal static void Inject(QuickMenuManager menu)",
                         "internal static void Inject(MenuManager menu)",
                     })
            {
                string body = Between(colorSettings, entry, "\n        }");
                Assert(body.Contains("TryInject(", StringComparison.Ordinal),
                    $"{entry} must funnel through the gated TryInject.");
            }

            string controls = ReadPlayerHudSettingsControls(root);
            string attach = Between(controls, "internal static void Attach(", "\n            var labels");
            Assert(HasEarlyReturnGuard(attach),
                "The injected player-HUD settings rows must not be built when the switch is off.");
        }

        // ---------------------------------------------------------------- exempt sites

        private static void PerformanceReportIsExemptAndAppliedBeforeTheRecolorGate(string root)
        {
            string polish = ReadPolish(root);
            string body = Between(polish, "internal static void ApplyPerformanceReportNow(HUDManager hud)", "\n        }");
            string code = string.Join("\n", CodeLines(body));

            // #660: the applicator lives with the contract code; Y4NGZUI invokes it through the
            // PerformanceReportApplicator hook Contracted installs. The exemption shape is the
            // same: the hook runs before the gate is consulted.
            int apply = code.IndexOf("reportApplicator(hud);", StringComparison.Ordinal);
            Assert(apply >= 0, "The performance report theming must still be applied.");

            int gate = code.IndexOf("RecoloringEnabled()", StringComparison.Ordinal);
            Assert(gate < 0 || apply < gate,
                "The performance report is exempt: its theming must be applied before any recolor gate.");

            // And the applicator itself knows nothing about the switch.
            string applicator = ReadPerformanceReportTheme(root);
            Assert(!string.Join("\n", CodeLines(applicator)).Contains("GlobalUiOverhaul", StringComparison.Ordinal),
                "The performance report theme applicator must not consult the general-UI master switch.");
        }

        private static void ContractUiIsExempt(string root)
        {
            foreach (string relative in new[]
                     {
                         Path.Combine("Contracts", "_Shared", "ContractHUDManager.cs"),
                         Path.Combine("Contracts", "_Shared", "ContractPerformanceReportUi.cs"),
                         Path.Combine("Contracts", "_Shared", "QuotaOverhaulRules.cs"),
                     })
            {
                string source = string.Join("\n", CodeLines(ReadContracted(root, relative)));
                Assert(!source.Contains("GlobalUiOverhaul", StringComparison.Ordinal),
                    $"{relative} is contract UI and must never consult the general-UI master switch.");
            }
        }

        private static void ContractUiCoordinationSeamsAreExempt(string root)
        {
            // Neutral coordination the contract HUD and the round-end presentation depend on.
            // Gating any of these would take the contract UI down with the general UI.
            foreach (string file in new[] { "GameplayUiVisibility.cs", "GameplayHudMotion.cs", "GameplayHudHost.cs" })
            {
                string source = string.Join("\n", CodeLines(ReadUiThemeFile(root, file)));
                Assert(!source.Contains("GlobalUiOverhaul", StringComparison.Ordinal),
                    $"{file} is contract UI coordination and must stay outside the master switch.");
            }

            string contractHud = string.Join("\n", CodeLines(
                ReadContracted(root, Path.Combine("Contracts", "_Shared", "ContractHUDManager.cs"))));
            Assert(contractHud.Contains("GameplayHudMotion.MotionSampled", StringComparison.Ordinal),
                "The contract HUD must still consume the ungated motion coordination seam.");
        }

        private static void MigratedGameplayPresentationLivesInY4ngzUi(string root)
        {
            string uiRoot = Path.Combine(root, "src", "Y4NGZUI");
            (string Relative, string Declaration)[] surfaces =
            {
                (Path.Combine("Prompt", "Y4ngzPromptOverlay.cs"),
                    "public static class Y4ngzPromptOverlay"),
                (Path.Combine("Danger", "PlayerDangerHud.cs"),
                    "public sealed class PlayerDangerHud"),
                (Path.Combine("Danger", "DirectionalDamageHud.cs"),
                    "public sealed class DirectionalDamageHud"),
                (Path.Combine("Reticle", "CombatReticleHud.cs"),
                    "public sealed class CombatReticleHud"),
                (Path.Combine("Reticle", "ReticleGeometry.cs"),
                    "public enum ReticleShape"),
                (Path.Combine("Reticle", "CombatReticleProvider.cs"),
                    "public static class CombatReticleProvider"),
            };

            foreach ((string relative, string declaration) in surfaces)
            {
                string path = Path.Combine(uiRoot, relative);
                Assert(File.Exists(path), $"The migrated Y4NGZUI surface '{relative}' must exist.");
                if (!File.Exists(path))
                    continue;

                string code = string.Join("\n", CodeLines(File.ReadAllText(path)));
                Assert(code.Contains("namespace Y4NGZUI", StringComparison.Ordinal),
                    $"{relative} must compile in the Y4NGZUI namespace.");
                Assert(code.Contains(declaration, StringComparison.Ordinal),
                    $"{relative} must retain its public cross-plugin presentation surface.");
                Assert(!code.Contains("using Y4NGZUpgrades", StringComparison.Ordinal)
                       && !code.Contains("using BetterArmory", StringComparison.Ordinal),
                    $"{relative} must not take a compile-time implementation dependency on Upgrades or BetterArmory.");
                Assert(!code.Contains("GlobalUiOverhaul", StringComparison.Ordinal),
                    $"{relative} follows GameplayUiVisibility and must stay outside Contracted's general recolor gate.");
            }

            string prompt = File.ReadAllText(
                Path.Combine(uiRoot, "Prompt", "Y4ngzPromptOverlay.cs"));
            Assert(prompt.Contains(
                    "public static void SetPlayerMenuPromptProvider(Func<string> provider)",
                    StringComparison.Ordinal),
                "The centralized prompt composer must accept the optional Player Menu producer.");
            Assert(prompt.Contains(
                    "public static void SetHeldItemPromptSuppressionProbe(Func<GrabbableObject, bool> probe)",
                    StringComparison.Ordinal),
                "The centralized prompt composer must accept BetterArmory's held-item classifier.");

            string provider = File.ReadAllText(
                Path.Combine(uiRoot, "Reticle", "CombatReticleProvider.cs"));
            Assert(provider.Contains("public static bool RegisterProvider(object provider)",
                    StringComparison.Ordinal)
                   && provider.Contains("private sealed class ReflectionAdapter",
                       StringComparison.Ordinal),
                "The reticle must expose a name-only provider registration path for standalone BetterArmory.");

            string renderer = File.ReadAllText(
                Path.Combine(uiRoot, "Reticle", "CombatReticleHud.cs"));
            Assert(renderer.Contains("CombatReticleProvider.ResolveWeaponShape(player)",
                    StringComparison.Ordinal)
                   && renderer.Contains("CombatReticleProvider.ResolveWeaponRadius(player)",
                       StringComparison.Ordinal),
                "Y4NGZUI must own reticle rendering while delegating weapon knowledge to its provider.");

            string uiPlugin = File.ReadAllText(Path.Combine(uiRoot, "UiPlugin.cs"));
            foreach (string patch in new[]
                     {
                         "Y4ngzPromptStartPatch",
                         "Y4ngzPromptTickPatch",
                         "CombatReticlePlayerPatch",
                     })
            {
                Assert(uiPlugin.Contains($"_harmony.PatchAll(typeof({patch}));",
                        StringComparison.Ordinal),
                    $"UiPlugin must install the migrated {patch} hooks.");
            }
            Assert(uiPlugin.Contains("ShutdownGameplayPresentationSurfaces",
                    StringComparison.Ordinal)
                   && uiPlugin.Contains("ModuleTeardownOrder.GameplayHudSurfaces",
                       StringComparison.Ordinal),
                "UiPlugin must register one ordered teardown for the migrated gameplay surfaces.");

            string[] exclusiveDeclarations =
            {
                "class Y4ngzPromptOverlay",
                "class PlayerDangerHud",
                "class DirectionalDamageHud",
            };
            string srcRoot = Path.Combine(root, "src");
            string[] leaks = Directory.EnumerateFiles(srcRoot, "*.cs", SearchOption.AllDirectories)
                .Where(path => !path.StartsWith(uiRoot + Path.DirectorySeparatorChar,
                                   StringComparison.OrdinalIgnoreCase)
                               && !path.Contains(Path.DirectorySeparatorChar + "obj"
                                                + Path.DirectorySeparatorChar,
                                   StringComparison.OrdinalIgnoreCase)
                               && exclusiveDeclarations.Any(declaration =>
                                   string.Join("\n", CodeLines(File.ReadAllText(path)))
                                       .Contains(declaration, StringComparison.Ordinal)))
                .ToArray();
            Assert(leaks.Length == 0,
                "Prompt and danger renderer implementations must live exclusively in Y4NGZUI"
                + (leaks.Length == 0 ? "." : ": " + string.Join(", ", leaks)));
        }
        private static void PublicPaletteSurfaceIsExempt(string root)
        {
            string uiTheme = ReadUiTheme(root);
            string code = string.Join("\n", CodeLines(uiTheme));

            // Y4NGZUpgrades resolves this type assembly-qualified and reads exactly these members.
            // If the switch reached any of them, every Upgrades UI would silently lose its palette.
            foreach (string member in new[]
                     {
                         "public static HudColorPreset CurrentPreset",
                         "public static event Action<HudColorPreset> ThemeChanged;",
                         "public static Func<int, bool> ProtectedSlotResolver;",
                         "public static Color Accent",
                         "public static Color Dim",
                         "public static Color Faint",
                         "public static Color Panel",
                         "public static Color White",
                         "public static Color Muted",
                         "public static Color Warning",
                         "public static Color Danger",
                     })
            {
                Assert(code.Contains(member, StringComparison.Ordinal),
                    $"The companion-visible palette member '{member}' must still exist on UiTheme.");
            }

            // CurrentPreset resolves from the palette config alone.
            string currentPreset = Between(code, "public static HudColorPreset CurrentPreset", "\n");
            Assert(!currentPreset.Contains("GlobalUiOverhaul", StringComparison.Ordinal),
                "CurrentPreset must report the configured palette regardless of the master switch.");
            string readConfigured = Between(code, "private static HudColorPreset ReadConfiguredPreset()", "\n        }");
            Assert(!readConfigured.Contains("GlobalUiOverhaul", StringComparison.Ordinal),
                "The configured palette must not be rewritten by the master switch.");
        }

        private static void CoreUiThemeStatePublishIsExempt(string root)
        {
            string code = string.Join("\n", CodeLines(ReadUiTheme(root)));

            // Two publishes: the seed in BindConfig and the one in RaiseThemeChanged. Ship Systems
            // and Monitor Takeover read UiThemeState, so gating either would take their feature UI
            // down with the general UI - the exact thing the exemption list forbids.
            Assert(CountOccurrences(code, "UiThemeState.Publish(") == 2,
                "Both UiThemeState publishes must survive: they are what sibling plugins read.");

            string raise = Between(code, "private static void RaiseThemeChanged()", "\n        }");
            Assert(!raise.Contains("GlobalUiOverhaul", StringComparison.Ordinal),
                "The palette publish to Y4NGZCore must not be gated by the general-UI master switch.");

            string bind = Between(code, "internal static void BindConfig(ConfigFile config)", "PreviewPreset");
            int latch = bind.IndexOf("_globalUiOverhaulEnabled = ", StringComparison.Ordinal);
            int publish = bind.IndexOf("UiThemeState.Publish(", StringComparison.Ordinal);
            Assert(latch >= 0 && publish >= 0 && latch < publish,
                "The switch must be latched before the seed publish, so no reader sees an undefined latch.");
        }

        private static void CustomTerminalFeaturesSurviveTheTerminalRecolorGate(string root)
        {
            string bridge = ReadUiThemeFile(root, "TerminalThemeBridge.cs");
            string code = string.Join("\n", CodeLines(bridge));

            // The general terminal recolor goes through the gated ApplyTerminalNow. The custom
            // terminal session refresh must NOT: the required refinement is that custom terminal
            // features keep working when the general recolor is off.
            Assert(code.Contains("VanillaUiThemePolish.ApplyTerminalNow(", StringComparison.Ordinal),
                "The terminal bridge must still route the general recolor through the gated apply.");
            Assert(!code.Contains("GlobalUiOverhaul", StringComparison.Ordinal),
                "The terminal bridge must not gate the custom terminal session refresh.");
            Assert(CountOccurrences(code, "PresentationBroker.RefreshActiveTerminalSession();") == 2,
                "Both custom terminal session refreshes must stay ungated.");
        }

        private static void SiblingPluginsDoNotReferenceContractedUiClasses(string root)
        {
            // The required refinement from the review: Ship Systems and Monitor Takeover consume
            // Y4NGZCore's UiThemeState, never Contracted's UI types. That seam predates this task;
            // what this check proves is that it still holds now that the switch exists, because a
            // sibling reaching for UiTheme would be a sibling the switch could reach.
            string[] contractedUiTypes =
            {
                "UiTheme.",
                "VanillaUiThemePolish",
                "NativePlayerHudController",
                "NativeHudColorSettings",
                "PlayerHudSettings",
                "GameplayHudHost",
            };

            foreach (string project in new[] { "Y4NGZShipSystems", "Y4NGZTerminalUpgrades", "Y4NGZMonitorTakeover" })
            {
                string dir = Path.Combine(root, "src", project);
                Assert(Directory.Exists(dir), $"{project} must exist as a sibling project.");
                foreach (string file in Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
                {
                    if (file.Contains(Path.Combine("obj", ""), StringComparison.OrdinalIgnoreCase)
                        || file.Contains(Path.Combine("bin", ""), StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string source = string.Join("\n", CodeLines(File.ReadAllText(file)));
                    foreach (string type in contractedUiTypes)
                    {
                        // Identifier boundary, not substring: Ship Systems' own ShipUiTheme facade
                        // over Y4NGZCore's UiThemeState ends in "UiTheme." and is exactly the seam
                        // this check is supposed to bless, not flag.
                        if (ContainsIdentifier(source, type))
                        {
                            Fail($"{project} references Contracted UI type '{type}' in "
                                 + Path.GetFileName(file) + "; it must read UiThemeState instead.");
                            return;
                        }
                    }
                }

                Pass($"{project} references no Contracted UI class.");
            }
        }

        // ---------------------------------------------------------------- plumbing

        private static string ReadUiTheme(string root) => ReadUiThemeFile(root, "UiTheme.cs");
        private static string ReadPolish(string root) => ReadUiThemeFile(root, "VanillaUiThemePolish.cs");
        private static string ReadPlayerHudController(string root) => ReadUiThemeFile(root, "NativePlayerHudController.cs");
        private static string ReadPlayerHudSettings(string root) => ReadUiThemeFile(root, "PlayerHudSettings.cs");
        private static string ReadHudColorSettings(string root) => ReadUiThemeFile(root, "NativeHudColorSettings.cs");
        private static string ReadPlayerHudSettingsControls(string root) => ReadUiThemeFile(root, "NativePlayerHudSettingsControls.cs");
        private static string ReadPerformanceReportTheme(string root) => ReadUiThemeFile(root, "PerformanceReportThemeMeshEffect.cs");

        private static string ReadUiThemeFile(string root, string fileName)
        {
            // #660: the theme/visibility/motion substrate and the player HUD moved to
            // src/Y4NGZUI; PerformanceReportThemeMeshEffect stayed with the contract code.
            string[] candidates =
            {
                Path.Combine(root, "src", "Y4NGZUI", "Theme", fileName),
                Path.Combine(root, "src", "Y4NGZUI", "Hud", fileName),
                Path.Combine(root, "src", "Y4NGZUI", "PlayerHud", fileName),
                Path.Combine(root, "src", "Y4NGZCompany", "Experience", "UITheme", fileName),
            };
            foreach (string candidate in candidates)
            {
                if (File.Exists(candidate))
                    return File.ReadAllText(candidate);
            }

            throw new FileNotFoundException(
                $"UI theme source '{fileName}' found in neither src/Y4NGZUI nor the legacy Experience/UITheme path.");
        }

        private static string ReadContracted(string root, string relative) =>
            File.ReadAllText(Path.Combine(root, "src", "Y4NGZCompany", relative));

        private static void Assert(bool condition, string message)
        {
            if (condition)
                _passes++;
            else
                Fail(message);
        }

        private static void Pass(string message)
        {
            _passes++;
            Console.WriteLine("PASS: " + message);
        }

        private static void Fail(string message)
        {
            _failures++;
            Console.WriteLine("FAIL: " + message);
        }

        /// <summary>Code lines only: a doc comment explaining a gate is not a gate.</summary>
        private static IEnumerable<string> CodeLines(string text)
        {
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                string trimmed = line.TrimStart();
                if (trimmed.StartsWith("//", StringComparison.Ordinal)
                    || trimmed.StartsWith("*", StringComparison.Ordinal)
                    || trimmed.StartsWith("/*", StringComparison.Ordinal))
                {
                    continue;
                }

                yield return line;
            }
        }

        private static string Between(string text, string from, string to)
        {
            int start = text.IndexOf(from, StringComparison.Ordinal);
            if (start < 0)
                return string.Empty;
            int end = text.IndexOf(to, start, StringComparison.Ordinal);
            return end < 0 ? text.Substring(start) : text.Substring(start, end - start);
        }

        /// <summary>
        /// Every externally reachable apply-shaped member declared in <paramref name="source"/>,
        /// as (name, body). The body runs from the declaration to the next class-level closing
        /// brace, which is the same span convention <see cref="Between"/> uses elsewhere here.
        /// </summary>
        private static List<KeyValuePair<string, string>> EnumerateApplyEntryPoints(string source)
        {
            var found = new List<KeyValuePair<string, string>>();
            var regex = new Regex(ApplyEntryPointPattern, RegexOptions.Multiline);

            // Comment-stripped: a declaration quoted inside a doc comment is not a declaration.
            string code = string.Join("\n", CodeLines(source));
            foreach (Match match in regex.Matches(code))
            {
                string mods = match.Groups["mods"].Value;
                // The modifier run is matched as a set, so accessibility and static-ness are
                // decided here rather than by the order they happen to appear in.
                if (!ContainsWord(mods, "static"))
                    continue;
                if (!ContainsWord(mods, "internal") && !ContainsWord(mods, "public"))
                    continue;

                found.Add(new KeyValuePair<string, string>(
                    match.Groups["name"].Value, ExtractBody(code, match.Index)));
            }

            return found;
        }

        /// <summary>
        /// The member's own body from <paramref name="start"/>: everything up to this class's
        /// closing brace for a block body, or up to the terminating semicolon for an
        /// expression-bodied member. A lambda inside a block body cannot be mistaken for an
        /// expression body because its <c>=&gt;</c> comes after the opening brace.
        /// </summary>
        private static string ExtractBody(string code, int start)
        {
            int brace = code.IndexOf('{', start);
            int arrow = code.IndexOf("=>", start, StringComparison.Ordinal);

            if (arrow >= 0 && (brace < 0 || arrow < brace))
            {
                int semicolon = code.IndexOf(';', arrow);
                return semicolon < 0 ? code.Substring(start) : code.Substring(start, semicolon - start + 1);
            }

            int end = code.IndexOf("\n        }", start, StringComparison.Ordinal);
            return end < 0 ? code.Substring(start) : code.Substring(start, end - start);
        }

        /// <summary>
        /// Every apply-shaped declaration the loose backstop scan can see, by name. Compared
        /// against what the enumerator captured; a difference means a shape slipped past.
        /// </summary>
        private static List<string> ScanApplyDeclarationCandidates(string source)
        {
            var names = new List<string>();
            string code = string.Join("\n", CodeLines(source));
            var regex = new Regex(ApplyDeclarationCandidatePattern);

            foreach (Match match in regex.Matches(code))
            {
                // The head of whatever declaration or statement this name sits in: everything back
                // to the previous brace or semicolon. For a member declaration that is its
                // modifiers and return type however they are wrapped; for a call site inside a
                // method body it is whitespace, which carries no accessibility and is skipped.
                int headStart = code.LastIndexOfAny(new[] { '{', '}', ';' }, Math.Max(match.Index - 1, 0));
                string head = code.Substring(headStart + 1, match.Index - headStart - 1);

                if (!ContainsWord(head, "static"))
                    continue;
                if (!ContainsWord(head, "internal") && !ContainsWord(head, "public"))
                    continue;

                names.Add(match.Groups["name"].Value);
            }

            return names;
        }

        private static bool ContainsWord(string text, string word)
        {
            int index = 0;
            while ((index = text.IndexOf(word, index, StringComparison.Ordinal)) >= 0)
            {
                char before = index == 0 ? ' ' : text[index - 1];
                int after = index + word.Length;
                char next = after >= text.Length ? ' ' : text[after];
                if (!char.IsLetterOrDigit(before) && before != '_'
                    && !char.IsLetterOrDigit(next) && next != '_')
                {
                    return true;
                }

                index = after;
            }

            return false;
        }

        private static void AssertApplyEntryPointEnumeratorMatchesWhatItClaimsTo()
        {
            const string fixture =
                "    internal sealed class Fixture\n"
                + "    {\n"
                + "        internal static void ApplySynthetic(HUDManager hud)\n"
                + "        {\n"
                + "            if (!RecoloringEnabled())\n"
                + "                return;\n"
                + "            Work();\n"
                + "        }\n"
                + "\n"
                + "        public static bool EnsureSynthetic()\n"
                + "        {\n"
                + "            return Leaked();\n"
                + "        }\n"
                + "\n"
                + "        private static void ApplyInterior(Graphic g)\n"
                + "        {\n"
                + "            g.color = c;\n"
                + "        }\n"
                + "\n"
                // Reversed keyword order plus a generic parameter list. Neither shape exists in
                // VanillaUiThemePolish today, which is precisely why the pattern has to cover them.
                + "        static internal void ApplyReversedGeneric<T>(T item)\n"
                + "        {\n"
                + "            if (!RecoloringEnabled())\n"
                + "                return;\n"
                + "            Tint(item);\n"
                + "        }\n"
                + "\n"
                // Expression-bodied member: no block braces at all.
                + "        internal static bool ApplyExpressionBodied(Terminal t) => RecoloringEnabled() && Tint(t);\n"
                + "\n"
                // Multi-line signature: the name and its bracket are still on the declaration line,
                // but the parameter list runs on.
                + "        public static void ApplyMultiLine(\n"
                + "            HUDManager hud,\n"
                + "            Terminal terminal)\n"
                + "        {\n"
                + "            if (!RecoloringEnabled())\n"
                + "                return;\n"
                + "            Tint(hud);\n"
                + "        }\n"
                + "\n"
                + "        internal static void Shutdown()\n"
                + "        {\n"
                + "            Bye();\n"
                + "        }\n"
                + "    }\n";

            List<KeyValuePair<string, string>> found = EnumerateApplyEntryPoints(fixture);
            string[] names = found.Select(f => f.Key).ToArray();

            Assert(names.Contains("ApplySynthetic", StringComparer.Ordinal),
                "The enumerator must find an internal static Apply* member.");
            Assert(names.Contains("EnsureSynthetic", StringComparer.Ordinal),
                "The enumerator must find a public static Ensure* member with a non-void return.");
            Assert(!names.Contains("ApplyInterior", StringComparer.Ordinal),
                "The enumerator must skip private interior helpers.");
            Assert(!names.Contains("Shutdown", StringComparer.Ordinal),
                "The enumerator must skip members that are not apply-shaped.");

            // The four shapes the first version of the pattern silently missed.
            Assert(names.Contains("ApplyReversedGeneric", StringComparer.Ordinal),
                "The enumerator must handle `static internal` keyword order and a generic parameter list.");
            Assert(names.Contains("ApplyExpressionBodied", StringComparer.Ordinal),
                "The enumerator must handle an expression-bodied member.");
            Assert(names.Contains("ApplyMultiLine", StringComparer.Ordinal),
                "The enumerator must handle a signature whose parameter list spans several lines.");
            Assert(names.Length == 5, $"The enumerator must find exactly the five entry points, found {names.Length}.");

            // Expression bodies must be extracted as bodies, not swallowed whole or truncated.
            string expressionBody = found.First(f => f.Key == "ApplyExpressionBodied").Value;
            Assert(expressionBody.Contains("RecoloringEnabled()", StringComparison.Ordinal),
                "An expression-bodied member's gate must be visible in its extracted body.");
            Assert(!expressionBody.Contains("ApplyMultiLine", StringComparison.Ordinal),
                "An expression body must stop at its own semicolon, not run into the next member.");

            string multiLineBody = found.First(f => f.Key == "ApplyMultiLine").Value;
            Assert(multiLineBody.Contains("RecoloringEnabled()", StringComparison.Ordinal),
                "A multi-line signature's body must still be captured past its parameter list.");

            // The backstop must see every one of them too - it is what catches a shape the pattern
            // above does NOT handle, so a fixture where the two disagree is the failure it exists for.
            List<string> candidates = ScanApplyDeclarationCandidates(fixture);
            foreach (string shape in new[]
                     {
                         "ApplySynthetic", "EnsureSynthetic", "ApplyReversedGeneric",
                         "ApplyExpressionBodied", "ApplyMultiLine",
                     })
            {
                Assert(candidates.Contains(shape, StringComparer.Ordinal),
                    $"The backstop scan must see {shape}; it is the guard against unmatchable shapes.");
            }

            Assert(!candidates.Contains("ApplyInterior", StringComparer.Ordinal),
                "The backstop must not flag private interior helpers, or it fires on every file.");

            // The pair must be capable of DISAGREEING, or pairing them proves nothing. This exact
            // shape was found by a live negative control: it defeats the line-based enumerator, and
            // it defeated the backstop too until the backstop stopped being same-line. It is kept
            // as a fixture so the backstop can never quietly regress to a line scan again.
            const string splitDeclaration =
                "        internal static\n"
                + "            void ApplySplitAcrossLines(HUDManager hud)\n"
                + "        {\n"
                + "            Leak();\n"
                + "        }\n";
            Assert(EnumerateApplyEntryPoints(splitDeclaration).Count == 0,
                "Fixture check: a signature split after its modifiers defeats the line-based enumerator.");
            Assert(ScanApplyDeclarationCandidates(splitDeclaration)
                    .Contains("ApplySplitAcrossLines", StringComparer.Ordinal),
                "The backstop MUST see a declaration the enumerator misses - that is the only reason "
                + "it exists. A same-line backstop misses this one and lets an ungated entry point "
                + "through silently.");

            // The backstop must not fire on ordinary call sites, or it is noise rather than a guard.
            Assert(!ScanApplyDeclarationCandidates(
                    "        internal static void Gate()\n        {\n            ApplyHud(hud);\n        }\n")
                    .Contains("ApplyHud", StringComparer.Ordinal),
                "The backstop must not flag a call made from inside a method body.");

            // The bodies have to be the members' own, or the gate check reads the wrong text.
            string applyBody = found.First(f => f.Key == "ApplySynthetic").Value;
            string ensureBody = found.First(f => f.Key == "EnsureSynthetic").Value;
            Assert(applyBody.Contains("RecoloringEnabled()", StringComparison.Ordinal),
                "The enumerator must capture a gated body's gate.");
            Assert(applyBody.Contains("Work();", StringComparison.Ordinal),
                "The enumerator must capture the whole body, not just its first line.");
            Assert(!applyBody.Contains("Leaked();", StringComparison.Ordinal),
                "A member's body must stop at its own closing brace, not run into the next member.");

            // The negative control that matters: an ungated entry point must be VISIBLE as ungated.
            Assert(!ensureBody.Contains("RecoloringEnabled()", StringComparison.Ordinal),
                "The enumerator must report an ungated entry point as ungated - otherwise the "
                + "derived check cannot fail and proves nothing.");

            // A declaration that exists only in a comment is not a declaration.
            Assert(EnumerateApplyEntryPoints("        // internal static void ApplyGhost()\n").Count == 0,
                "A commented-out declaration must not be enumerated.");
        }

        /// <summary>
        /// True when <paramref name="needle"/> occurs with no identifier character immediately
        /// before it — i.e. as its own name rather than as the tail of a longer one.
        /// </summary>
        private static bool ContainsIdentifier(string text, string needle)
        {
            int index = 0;
            while ((index = text.IndexOf(needle, index, StringComparison.Ordinal)) >= 0)
            {
                char before = index == 0 ? ' ' : text[index - 1];
                if (!char.IsLetterOrDigit(before) && before != '_')
                    return true;
                index += needle.Length;
            }

            return false;
        }

        private static int CountOccurrences(string text, string needle)
        {
            int count = 0;
            int index = 0;
            while ((index = text.IndexOf(needle, index, StringComparison.Ordinal)) >= 0)
            {
                count++;
                index += needle.Length;
            }

            return count;
        }

        private static string FindRepositoryRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "Y4NGZCompany.slnx")))
                    return directory.FullName;
                directory = directory.Parent;
            }

            throw new InvalidOperationException("Could not locate the repository root.");
        }
    }
}
