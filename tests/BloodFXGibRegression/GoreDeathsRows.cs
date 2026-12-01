using System.Collections.Generic;
using BepInEx.Configuration;
using Y4NGZCompany.Experience.BloodFX;
using static Checks;

namespace BloodFXGibRegression
{
    /// <summary>
    /// 'Gore Deaths', the host's one choice of which deaths burst a body or tear off a limb: the
    /// choice parse and the gore inputs each choice gives the host's policy, run through the real
    /// policy decision, resolver and API gate. The schema-1 move table fills every key the rule
    /// and impact configs bind. The BloodVFXTweaks warning names this settings file.
    /// </summary>
    internal static partial class Program
    {
        private const int Kicking = 12;

        private static void RunGoreDeathsRows()
        {
            Run("Gore Deaths: each choice parses exactly, anything else (other case, empty, null, unknown) reads as Standard, and Standard is the first choice",
                GoreDeathsParsesExactly);
            Run("Gore Deaths Standard: the host's gore inputs are a fresh config's Custom read (Blast, the default rules and the chainsaw at Variant 100), "
                + "with default impact tears when this machine shows them and none when it does not; the host decides Allowed with impact tears",
                GoreDeathsStandardIsTheDefaults);
            Run("Gore Deaths Explosions Only: Blast deaths burst at any speed; Mauling, Crushing and Gunshots at 5, 31 and 80 m/s, Kicking at 31 m/s, a sliced "
                + "death and every killer's tag stay vanilla; the policy carries no impact tears; Bundy.Chainsaw keeps Full, Partial and Split on this build "
                + "and the Policy.v4 copy refuses it",
                GoreDeathsExplosionsOnlyBurstsBlastAlone);
            Run("Gore Deaths Off: Standard with gore deaths off, so the host decides HostConfigOff with no impact tears and the API gate refuses; "
                + "Blood Effects Enabled off does the same under Standard and Explosions Only",
                GoreDeathsOffGrantsNoGibs);
            Run("Gore Deaths Custom: the host's gore inputs are exactly what the Custom settings read, the master switch included; Standard and "
                + "Explosions Only ignore those settings",
                GoreDeathsCustomIsTheSettings);
            Run("config schema 1: the nine sections in order, and every key the rule and impact configs bind but the two later head crush keys is the "
                + "target of exactly one of the 51 moves",
                MoveTableFillsTheGoreKeys);
            Run("BloodVFXTweaks warning: loaded gives the one line (its settings no longer change BloodVFX, it still makes heads unpickable and "
                + "overrides Blood Shine, remove it, names the settings file); absent gives none; only com.mavka.bloodvfxtweaks is asked",
                TweaksWarningFollowsTheAddOn);
        }

        private static void TweaksWarningFollowsTheAddOn()
        {
            var asked = new List<string>();
            string line = BloodFXTweaksWarning.LineFor(id => { asked.Add(id); return true; }, "com.y4ngz.bloodfx.cfg");
            const string expected = "[Y4NGZCompany.BloodFX] BloodVFXTweaks is loaded. Its settings no longer change BloodVFX, but it still makes "
                                    + "severed heads unpickable and overrides Blood Shine on your game. Remove it; "
                                    + "BloodVFX's own settings are in BepInEx/config/com.y4ngz.bloodfx.cfg.";
            Assert(line == expected && line.IndexOf('\n') < 0,
                $"With BloodVFXTweaks loaded the warning was not the one expected line: '{line}'.");
            Assert(asked.Count == 1 && asked[0] == "com.mavka.bloodvfxtweaks",
                $"The warning asked for [{string.Join(", ", asked)}], not only com.mavka.bloodvfxtweaks.");

            asked.Clear();
            Assert(BloodFXTweaksWarning.LineFor(id => { asked.Add(id); return false; }, "com.y4ngz.bloodfx.cfg") == null,
                "Without BloodVFXTweaks a warning was still written.");
            Assert(asked.Count == 1 && asked[0] == "com.mavka.bloodvfxtweaks",
                $"Without the add-on the warning asked for [{string.Join(", ", asked)}], not only com.mavka.bloodvfxtweaks.");
        }

        private static void GoreDeathsParsesExactly()
        {
            (string Value, BloodFXGoreDeathsMode Mode)[] exact =
            {
                ("Standard", BloodFXGoreDeathsMode.Standard),
                ("Explosions Only", BloodFXGoreDeathsMode.ExplosionsOnly),
                ("Off", BloodFXGoreDeathsMode.Off),
                ("Custom", BloodFXGoreDeathsMode.Custom)
            };
            foreach ((string value, BloodFXGoreDeathsMode mode) in exact)
                Assert(BloodFXGoreDeaths.Parse(value) == mode, $"'{value}' parsed as {BloodFXGoreDeaths.Parse(value)}, expected {mode}.");

            foreach (string other in new[] { null, "", "standard", "OFF", "explosions only", "ExplosionsOnly", "Bogus" })
            {
                Assert(BloodFXGoreDeaths.Parse(other) == BloodFXGoreDeathsMode.Standard,
                    $"'{other}' parsed as {BloodFXGoreDeaths.Parse(other)}, expected Standard.");
            }

            AssertSequence(BloodFXGoreDeaths.Choices, new[] { "Standard", "Explosions Only", "Off", "Custom" },
                "The Gore Deaths choices are wrong or out of order.");
        }

        private static void GoreDeathsStandardIsTheDefaults()
        {
            WithConfig(config =>
            {
                Dictionary<string, int> supported = BloodFXGibCauseList.SelectSupported(V81Causes());
                BloodFXGibRuleConfig rules = BloodFXGibRuleConfig.Bind(config);
                BloodFXGibImpactConfig impact = BloodFXGibImpactConfig.Bind(config);
                foreach (bool tears in new[] { true, false })
                {
                    BloodFXGoreInputs standard = HostGore(BloodFXGoreDeathsMode.Standard, impactTears: tears);
                    AssertSameGore(standard, CustomRead(rules, impact, "Blast", true, tears, supported),
                        tears ? "Standard" : "Standard on a host without impact tears");
                    Assert(standard.Impact.IsOn == tears, $"Standard issued impact tears {standard.Impact.IsOn} from a host that shows them: {tears}.");
                }

                BloodFXGoreInputs gore = HostGore(BloodFXGoreDeathsMode.Standard);
                Assert(gore.GibDeathsEnabled && gore.CauseMask == Bits(Blast), $"Standard: gore deaths {gore.GibDeathsEnabled}, causes 0x{gore.CauseMask:X}.");
                BloodFXPolicy issued = Decided(gore, out BloodFXGibVerdict verdict);
                Assert(verdict == BloodFXGibVerdict.Allowed && issued.GibAllowed && issued.AllowsImpactTears && issued.HasAllowances,
                    $"Standard decided {verdict}: allowed {issued.GibAllowed}, impact tears {issued.AllowsImpactTears}, allowances {issued.HasAllowances}.");
            });
        }

        private static void GoreDeathsExplosionsOnlyBurstsBlastAlone()
        {
            WithHandlers(() =>
            {
                BloodFXGoreInputs gore = HostGore(BloodFXGoreDeathsMode.ExplosionsOnly);
                BloodFXGibRules rules = gore.Rules;
                Assert(gore.GibDeathsEnabled && gore.CauseMask == Bits(Blast),
                    $"Explosions Only: gore deaths {gore.GibDeathsEnabled}, causes 0x{gore.CauseMask:X}.");
                Assert(rules.RoundSalt == Salt && rules.DeathChance == BloodFXGibRules.MaxChance && rules.PartialCauseMask == 0u
                       && rules.PartialChance == 0 && rules.HostKindMask == AllKindsMask && rules.HasVelocityRules
                       && rules.FullVelocity == 0f && rules.PartialVelocity == 0f,
                    $"Explosions Only rules: salt 0x{rules.RoundSalt:X8}, {rules.DeathChance}%, partial 0x{rules.PartialCauseMask:X} at {rules.PartialChance}%, "
                    + $"kinds 0x{rules.HostKindMask:X2}, velocity {rules.HasVelocityRules} {rules.FullVelocity}/{rules.PartialVelocity}.");
                for (int i = 0; i < BloodFXGibSourceTable.Count; i++)
                {
                    BloodFXGibSourceRule source = rules.Source(i);
                    Assert(source.Kind == BloodFXGibKind.None && source.Chance == 0,
                        $"Explosions Only left {BloodFXGibSourceTable.ConfigName(i)} at {source.Kind} {source.Chance}%.");
                }

                Assert(!gore.Impact.IsOn, "Explosions Only carries impact tears.");
                Assert(gore.Allowances.SameContentAs(BloodFXGibSourceAllowances.Defaults), "Explosions Only changed the Stranger chainsaw's allowance.");

                BloodFXPolicy issued = Decided(gore, out BloodFXGibVerdict verdict);
                Assert(verdict == BloodFXGibVerdict.Allowed && issued.GibAllowed && !issued.AllowsImpactTears && issued.HasAllowances,
                    $"Explosions Only decided {verdict}: allowed {issued.GibAllowed}, impact tears {issued.AllowsImpactTears}, allowances {issued.HasAllowances}.");
                BloodFXPolicy policy = ReceivedV5(issued);

                foreach (float speed in new[] { 0f, 5f, 31f, 80f })
                    AssertDecision($"Explosions Only, {speed} m/s Blast", policy, "", Blast, Up(speed), BloodFXGibKind.Full);
                foreach (int cause in new[] { Mauling, Crushing, Gunshots })
                {
                    foreach (float speed in new[] { 5f, 31f, 80f })
                        AssertDecision($"Explosions Only, {speed} m/s cause {cause}", policy, "", cause, Up(speed), BloodFXGibKind.None);
                }

                AssertDecision("Explosions Only, 31 m/s Kicking", policy, "", Kicking, Up(31f), BloodFXGibKind.None);
                AssertDecision("Explosions Only, a sliced 14 m/s Snipping death", policy, "", Snipping, Up(14f), BloodFXGibKind.None, sliced: true);

                (string Key, int Cause, bool Body)[] killers =
                {
                    (BloodFXGibSourceTable.Key(BloodFXGibSourceTable.JesterIndex), Mauling, true),
                    (BloodFXGibSourceTable.Key(BloodFXGibSourceTable.GhostGirlIndex), Unknown, true),
                    (BloodFXGibSourceTable.Key(BloodFXGibSourceTable.EyelessDogIndex), Mauling, true),
                    (BloodFXGibSourceTable.Key(BloodFXGibSourceTable.ForestGiantIndex), Crushing, false),
                    (BloodFXGibSourceTable.Key(BloodFXGibSourceTable.CadaverBloomIndex), Suffocation, false),
                    ("MyMod.Wolf", Mauling, true)
                };
                foreach ((string key, int cause, bool body) in killers)
                    AssertDecision($"Explosions Only, a '{key}' death", policy, key, cause, default, BloodFXGibKind.None, bodyKept: body);

                uint mask = SupportedMask();
                var living = new BloodFXGibApiVictim(true, true, Slot);
                const uint counter = 41u;
                foreach (BloodFXGibKind kind in VariantKinds)
                {
                    Assert(BloodFXGibApiGate.Evaluate(living, true, true, policy, Chainsaw, (int)kind, out _) == BloodFXGibApiVerdict.Accepted,
                        $"Explosions Only refused a Bundy.Chainsaw {kind} request.");
                    BloodFXGibResolution owner = BloodFXGibResolver.ResolveOwner(
                        policy, Chainsaw, kind, Mauling, true, BloodFXGibMotion.None, RollSeed(counter), mask);
                    Assert(owner.Kind == kind && owner.SourceKey == Chainsaw,
                        $"Explosions Only resolved a Bundy.Chainsaw {kind} request as {owner.Kind} ({owner.Reason}) under '{owner.SourceKey}'.");
                    BloodFXGibClaim claim = RoundTripClaim(OwnerClaim(policy, Mauling, counter, owner));
                    Assert(BloodFXGibResolver.ExpectedKind(issued, claim, mask, AllKindsMask, ThisBuildFeatures, out _) == kind,
                        $"Under Explosions Only the host refused a genuine Bundy.Chainsaw {kind} claim.");
                }

                // BloodVFX before 1.1.2 has no allowances and follows the Modded Creature rule, which is Off.
                BloodFXPolicy v4 = ReceivedV4(issued);
                for (int kind = 1; kind <= BloodFXGibKinds.MaxKindValue; kind++)
                {
                    BloodFXGibApiVerdict old = BloodFXGibApiGate.Evaluate(living, true, true, v4, Chainsaw, kind, out _);
                    Assert(old == BloodFXGibApiVerdict.SourceOff, $"The Policy.v4 copy of Explosions Only gave Bundy.Chainsaw kind {kind} {old}, expected SourceOff.");
                }
            }, FullHandler, PartialHandler, SplitHandler, TearHandler, SpillHandler);
        }

        private static void GoreDeathsOffGrantsNoGibs()
        {
            BloodFXGoreInputs standard = HostGore(BloodFXGoreDeathsMode.Standard);
            BloodFXGoreInputs off = HostGore(BloodFXGoreDeathsMode.Off);
            AssertSameGore(off, new BloodFXGoreInputs(false, standard.CauseMask, standard.Rules, standard.Impact, standard.Allowances), "Off");

            var living = new BloodFXGibApiVictim(true, true, Slot);
            BloodFXPolicy issued = Decided(off, out BloodFXGibVerdict verdict);
            Assert(verdict == BloodFXGibVerdict.HostConfigOff && !issued.GibAllowed && !issued.AllowsImpactTears && !issued.Impact.IsOn,
                $"Off decided {verdict}: allowed {issued.GibAllowed}, impact tears {issued.AllowsImpactTears}.");
            Assert(BloodFXGibApiGate.Evaluate(living, true, true, issued, Chainsaw, (int)BloodFXGibKind.Full, out _) == BloodFXGibApiVerdict.NoPolicy,
                "Under Off the API gate did not refuse a Bundy.Chainsaw request.");

            foreach (BloodFXGoreDeathsMode mode in new[] { BloodFXGoreDeathsMode.Standard, BloodFXGoreDeathsMode.ExplosionsOnly })
            {
                BloodFXGoreInputs dark = HostGore(mode, enabled: false);
                BloodFXPolicy darkPolicy = Decided(dark, out BloodFXGibVerdict darkVerdict);
                Assert(!dark.GibDeathsEnabled && darkVerdict == BloodFXGibVerdict.HostConfigOff && !darkPolicy.GibAllowed && !darkPolicy.AllowsImpactTears,
                    $"{mode} with Blood Effects Enabled off decided {darkVerdict}: allowed {darkPolicy.GibAllowed}, impact tears {darkPolicy.AllowsImpactTears}.");
            }
        }

        private static void GoreDeathsCustomIsTheSettings()
        {
            WithConfig(config =>
            {
                Dictionary<string, int> supported = BloodFXGibCauseList.SelectSupported(V81Causes());
                BloodFXGibRuleConfig rules = BloodFXGibRuleConfig.Bind(config);
                BloodFXGibImpactConfig impact = BloodFXGibImpactConfig.Bind(config);
                rules.DeathChance.Value = 37;
                rules.PartialCauses.Value = "Gunshots";
                rules.PartialChance.Value = 20;
                rules.SourceKinds[BloodFXGibSourceTable.JesterIndex].Value = "Off";
                rules.FullVelocity.Value = 45f;
                rules.StrangerChainsawKind.Value = "Full";
                impact.Velocity.Value = 20f;
                impact.MaxLimbs.Value = 1;

                BloodFXGoreInputs custom = CustomRead(rules, impact, "Blast, Gunshots", true, true, supported);
                Assert(custom.CauseMask == Bits(Blast, Gunshots) && !custom.Rules.SameContentAs(HostGore(BloodFXGoreDeathsMode.Standard).Rules)
                       && !custom.Allowances.SameContentAs(BloodFXGibSourceAllowances.Defaults),
                    "Setup: the edited Custom settings read as the defaults.");
                AssertSameGore(HostGore(BloodFXGoreDeathsMode.Custom, custom: custom), custom, "Custom");

                BloodFXGoreInputs dark = CustomRead(rules, impact, "Blast", false, true, supported);
                AssertSameGore(HostGore(BloodFXGoreDeathsMode.Custom, enabled: false, custom: dark), dark, "Custom with Blood Effects Enabled off");
                Assert(Decided(dark, out BloodFXGibVerdict verdict).GibAllowed == false && verdict == BloodFXGibVerdict.HostConfigOff,
                    $"Custom with Blood Effects Enabled off decided {verdict}.");

                foreach (BloodFXGoreDeathsMode mode in new[] { BloodFXGoreDeathsMode.Standard, BloodFXGoreDeathsMode.ExplosionsOnly, BloodFXGoreDeathsMode.Off })
                    AssertSameGore(HostGore(mode, custom: custom), HostGore(mode), $"{mode} with edited Custom settings");
            });
        }

        private static void MoveTableFillsTheGoreKeys()
        {
            string[] sections =
            {
                BloodFXConfigSections.General, BloodFXConfigSections.GoreDeaths, BloodFXConfigSections.GoreByKiller,
                BloodFXConfigSections.WallsAndFloors, BloodFXConfigSections.Bodies, BloodFXConfigSections.Footprints,
                BloodFXConfigSections.CreatureBlood, BloodFXConfigSections.Performance, BloodFXConfigSections.Advanced
            };
            AssertSequence(sections, new[]
            {
                "1 - General", "2 - Gore Deaths", "3 - Gore By Killer", "4 - Blood On Walls And Floors", "5 - Blood On Bodies",
                "6 - Footprints", "7 - Creature Blood", "8 - Performance", "9 - Advanced"
            }, "The BloodVFX config sections are wrong or out of order.");

            var known = new HashSet<string>(sections);
            var oldKeys = new HashSet<string>();
            var targets = new HashSet<string>();
            foreach ((string oldKey, string section, string newKey) in BloodFXConfigMigration.Moves)
            {
                Assert(oldKeys.Add(oldKey), $"'{oldKey}' moves twice.");
                Assert(targets.Add(section + " / " + newKey), $"'{section}' / '{newKey}' is the target of two moves.");
                Assert(known.Contains(section), $"'{oldKey}' moves to the unknown section '{section}'.");
            }

            Assert(BloodFXConfigMigration.Moves.Length == 51, $"The schema-1 table has {BloodFXConfigMigration.Moves.Length} moves, expected 51.");

            WithConfig(config =>
            {
                BloodFXGibRuleConfig.Bind(config);
                BloodFXGibImpactConfig.Bind(config);
                Assert(config.Count == 8 + 2 * BloodFXGibSourceTable.Count + 5, $"The rule and impact configs bound {config.Count} keys.");
                foreach (ConfigDefinition definition in config.Keys)
                {
                    // The head crush keys came after schema 1: no old key moves to them.
                    if (definition.Key == BloodFXGibRuleConfig.HeadCrushKindKey || definition.Key == BloodFXGibRuleConfig.HeadCrushChanceKey)
                        continue;

                    Assert(targets.Contains(definition.Section + " / " + definition.Key),
                        $"'{definition.Section}' / '{definition.Key}' is bound but no schema-1 move fills it.");
                }
            });
        }

        /// <summary>BloodFXGoreDeaths.ForHost at <see cref="Salt"/> on a host showing every kind, with the v81 causes.</summary>
        private static BloodFXGoreInputs HostGore(
            BloodFXGoreDeathsMode mode, bool enabled = true, bool impactTears = true, in BloodFXGoreInputs custom = default)
        {
            return BloodFXGoreDeaths.ForHost(
                mode, enabled, custom, Salt, AllKindsMask, impactTears, BloodFXGibCauseList.SelectSupported(V81Causes()));
        }

        /// <summary>What BloodFXNet reads from the Custom settings, 'Deaths That Burst The Body' given as <paramref name="causes"/>.</summary>
        private static BloodFXGoreInputs CustomRead(
            BloodFXGibRuleConfig rules, BloodFXGibImpactConfig impact, string causes, bool enabled, bool impactTears, Dictionary<string, int> supported)
        {
            return new BloodFXGoreInputs(
                enabled,
                BloodFXCauseMask.Parse(causes, supported, null),
                rules.Read(Salt, AllKindsMask, supported, null, null),
                impactTears ? impact.Read() : BloodFXGibImpactRules.Off,
                rules.ReadAllowances());
        }

        /// <summary>The policy the host decides from <paramref name="gore"/> with no client connected, stamped <see cref="RulesEpoch"/>.</summary>
        private static BloodFXPolicy Decided(in BloodFXGoreInputs gore, out BloodFXGibVerdict verdict)
        {
            var peers = new BloodFXCapabilityRegistry();
            peers.Reset(0ul);
            var inputs = new BloodFXPolicyInputs(gore.GibDeathsEnabled, true, false, gore.CauseMask, 60f, gore.Rules, gore.Impact, gore.Allowances);
            return BloodFXPolicyDecision.Decide(inputs, peers, out verdict).WithEpoch(RulesEpoch);
        }

        private static void AssertSameGore(in BloodFXGoreInputs actual, in BloodFXGoreInputs expected, string what)
        {
            Assert(actual.GibDeathsEnabled == expected.GibDeathsEnabled && actual.CauseMask == expected.CauseMask,
                $"{what}: gore deaths {actual.GibDeathsEnabled}, causes 0x{actual.CauseMask:X}; expected {expected.GibDeathsEnabled}, 0x{expected.CauseMask:X}.");
            AssertSameRules(actual.Rules, expected.Rules, what);
            Assert(actual.Rules.SameContentAs(expected.Rules), $"{what}: the rules are not SameContentAs the expected rules.");
            Assert(actual.Impact.SameContentAs(expected.Impact),
                $"{what}: impact tears {actual.Impact.Velocity} m/s, {actual.Impact.WindowSeconds} s, {actual.Impact.MaxLimbs} limbs; "
                + $"expected {expected.Impact.Velocity}, {expected.Impact.WindowSeconds}, {expected.Impact.MaxLimbs}.");
            Assert(actual.Allowances.SameContentAs(expected.Allowances), $"{what}: the source allowances differ.");
        }
    }
}
