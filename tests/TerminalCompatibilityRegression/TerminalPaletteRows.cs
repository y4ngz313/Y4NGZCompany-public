using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    /// <summary>Exercises the shipped palette, not the palette stub used by the prompt rows.</summary>
    internal static class TerminalPaletteRows
    {
        private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        private const string ThemeNamespace = "Y4NGZCompany.Experience.UITheme.";
        private static Type _terminalPalette;
        private static Type _themeState;
        private static Type _palette;
        private static Type _preset;
        private static Type _colour;
        private static Type _colourUtility;

        internal static void Run()
        {
            LoadProduction();
            var failures = new List<string>();
            Check("[1560-F1-R2 AccentIsScreenGreenWithoutTheme]", AccentIsScreenGreenWithoutTheme, failures);
            Check("[1523-T1-R1 PublishedPresetLeavesTerminalColours]", PublishedPresetLeavesTerminalColours, failures);
            if (failures.Count > 0)
                throw new Exception(string.Join(Environment.NewLine, failures));
        }

        private static void Check(string row, Action test, List<string> failures)
        {
            try
            {
                Reset();
                test();
                Console.WriteLine(row + " PASS");
            }
            catch (Exception exception)
            {
                failures.Add(row + " FAIL: " + exception.GetBaseException().Message);
            }
            finally
            {
                Reset();
            }
        }

        private static void AccentIsScreenGreenWithoutTheme()
        {
            Assert(!(bool)Property(_themeState, "IsPublished"), "The fixture must start without a theme publisher.");
            object vanilla = _terminalPalette.GetField("VanillaScreenGreen", Members).GetValue(null);
            Assert(Terminal("Accent") == "#03E715FF", "Without a capture, the terminal must use vanilla's screen text colour.");
            float hue = Hue(vanilla);
            Assert(hue > 0.25f && hue < 0.45f, "The uncaptured terminal fallback must belong to the green family.");
            object fallback = Call(_palette, "ForHue", hue);
            AssertColours(vanilla, fallback, "uncaptured green");

            object shared = Property(_themeState, "Palette");
            object captured = Colour(0.2f, 0.8f, 1f, 0.4f);
            Call(_terminalPalette, "CaptureScreenColour", captured);
            object opaqueCaptured = WithAlpha(captured, 1f);
            Assert(Terminal("Accent") == "#33CCFFFF", "The captured screen RGB must be preserved exactly and made opaque.");
            AssertColours(opaqueCaptured, Call(_palette, "ForHue", Hue(captured)), "captured cyan");
            Assert(Terminal("Dim") != Hex(Field(shared, "Dim")), "Unpublished Dim must not use Core's shared palette.");
            Assert(Terminal("Chrome") != Hex(Chrome(Field(shared, "Dim"))), "Unpublished Chrome must not use Core's shared palette.");

            Call(_terminalPalette, "CaptureScreenColour", new object[] { null });
            AssertColours(vanilla, fallback, "forgotten capture");
        }

        private static void PublishedPresetLeavesTerminalColours()
        {
            Call(_terminalPalette, "CaptureScreenColour", Colour(0.2f, 0.8f, 1f, 0.4f));
            Assert(!(bool)Property(_themeState, "IsPublished"), "The fixture must start without a theme publisher.");
            Dictionary<string, string> unpublished = TerminalColours();
            Assert(unpublished["Accent"] == "#33CCFFFF", "The captured cyan must drive the unpublished accent.");

            foreach (string name in new[] { "Default", "Green", "Blue", "Signal", "Mint" })
            {
                if (!Enum.IsDefined(_preset, name))
                    continue;

                Call(_themeState, "Publish", Enum.Parse(_preset, name));
                Assert((bool)Property(_themeState, "IsPublished"), name + " must count as a published theme.");
                Assert(Hex(Property(_themeState, "Accent")) != unpublished["Accent"],
                    name + ": the published preset must differ from the captured colour, or this row proves nothing.");

                foreach (KeyValuePair<string, string> expected in unpublished)
                {
                    string actual = TerminalColours()[expected.Key];
                    Assert(actual == expected.Value,
                        name + ": " + expected.Key + " changed from " + expected.Value + " to " + actual + " after publishing the preset.");
                }
            }
        }

        private static Dictionary<string, string> TerminalColours()
        {
            var colours = new Dictionary<string, string>();
            foreach (string property in new[] { "Accent", "Grey", "Warning", "White", "Dim", "Danger", "Chrome", "SelectionMark" })
                colours[property] = Terminal(property);
            foreach (string risk in new[] { "S", "A", "B", "C", "D" })
                colours["RiskTier " + risk] = (string)Call(_terminalPalette, "RiskTier", risk);
            return colours;
        }

        private static void AssertColours(object accent, object palette, string context)
        {
            object dim = Field(palette, "Dim");
            object muted = Property(palette, "Muted");
            object warning = Property(palette, "Warning");
            Equal("Accent", accent, context);
            Equal("Dim", dim, context);
            Equal("Grey", muted, context);
            Equal("Chrome", Chrome(dim), context);
            Equal("Warning", warning, context);
            Equal("SelectionMark", WithAlpha(accent, 0.19f), context);
            // White and Danger are fixed semantic colours of the hue palette; the UI preset has no say.
            Equal("Danger", Property(palette, "Danger"), context);
            Equal("White", Property(palette, "White"), context);
            Assert((string)Call(_terminalPalette, "RiskTier", "B") == Hex(accent), context + ": B risk must use the exact terminal accent.");
            Assert((string)Call(_terminalPalette, "RiskTier", "A") == Hex(warning), context + ": A risk must follow the active hue's warning.");
            Assert((string)Call(_terminalPalette, "RiskTier", "C") == Hex(dim), context + ": C risk must follow the active hue's dim colour.");
            Assert((string)Call(_terminalPalette, "RiskTier", "Unknown") == Hex(muted), context + ": unknown risk must follow the active hue's muted colour.");
            float riskHue = (float)Field(palette, "Hue") * 0.30f - 0.045f;
            riskHue -= MathF.Floor(riskHue);
            object severe = _colour.GetMethod("HSVToRGB", new[] { typeof(float), typeof(float), typeof(float) })
                .Invoke(null, new object[] { riskHue, 0.94f, 1f });
            Assert((string)Call(_terminalPalette, "RiskTier", "S") == Hex(severe), context + ": S risk must rotate the active hue toward the warm side.");
        }

        private static void Equal(string property, object expected, string context)
        {
            string actual = Terminal(property);
            string expectedHex = Hex(expected);
            Assert(actual == expectedHex, context + ": " + property + " expected " + expectedHex + ", got " + actual + ".");
        }

        private static void Reset()
        {
            Call(_themeState, "ResetForTests");
            Call(_terminalPalette, "CaptureScreenColour", new object[] { null });
        }

        private static void LoadProduction()
        {
            if (_terminalPalette != null)
                return;

            string pluginDirectory = Path.Combine(AppContext.BaseDirectory, "ShipSystemsUnderTest");
            string gameDirectory = Environment.GetEnvironmentVariable("GameManagedDir")
                ?? @"C:\Program Files (x86)\Steam\steamapps\common\Lethal Company\Lethal Company_Data\Managed";
            AssemblyLoadContext.Default.Resolving += (_, name) =>
            {
                foreach (string directory in new[] { pluginDirectory, gameDirectory })
                {
                    string path = Path.Combine(directory, name.Name + ".dll");
                    if (File.Exists(path))
                        return AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
                }
                return null;
            };
            Assembly shipSystems = Assembly.LoadFrom(Path.Combine(pluginDirectory, "Y4NGZShipSystems.dll"));
            Assembly core = Assembly.LoadFrom(Path.Combine(pluginDirectory, "Y4NGZCore.dll"));
            _themeState = core.GetType(ThemeNamespace + "UiThemeState", true);
            _palette = core.GetType(ThemeNamespace + "UiPalette", true);
            _preset = core.GetType(ThemeNamespace + "HudColorPreset", true);
            _colour = _themeState.GetProperty("Accent").PropertyType;
            _colourUtility = _colour.Assembly.GetType("UnityEngine.ColorUtility", true);
            _terminalPalette = shipSystems.GetType("Y4NGZCompany.ShipSystems.ShipTerminal.TerminalPalette", true);
        }

        private static object Call(Type type, string method, params object[] arguments)
            => type.GetMethod(method, Members).Invoke(null, arguments);

        private static object Property(Type type, string property)
            => type.GetProperty(property, Members).GetValue(null);

        private static object Property(object value, string property)
            => value.GetType().GetProperty(property, Members).GetValue(value);

        private static object Field(object value, string field)
            => value.GetType().GetField(field, Members).GetValue(value);

        private static string Terminal(string property) => (string)Property(_terminalPalette, property);

        private static object Colour(float r, float g, float b, float a)
            => Activator.CreateInstance(_colour, new object[] { r, g, b, a });

        private static object WithAlpha(object colour, float alpha) => Call(_palette, "WithAlpha", colour, alpha);

        private static object Chrome(object dim)
            => WithAlpha(Call(_colour, "Lerp", dim, Colour(0.16f, 0.16f, 0.18f, 1f), 0.42f), 1f);

        private static float Hue(object colour)
        {
            object[] arguments = { colour, 0f, 0f, 0f };
            Call(_colour, "RGBToHSV", arguments);
            return (float)arguments[1];
        }

        private static string Hex(object colour) => "#" + (string)Call(_colourUtility, "ToHtmlStringRGBA", colour);
    }
}
