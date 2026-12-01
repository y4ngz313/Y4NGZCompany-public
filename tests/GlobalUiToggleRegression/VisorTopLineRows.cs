using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The Immersive top line's face, tape box and glow: which face a text draws in (<see cref="VisorTopLineGlyphs"/>),
    /// with the game's 3270 cmap (Fixtures/3270-cmap.txt, every code point the TTF behind vanilla's dynamic
    /// '3270-Regular SDF' maps) as the oracle; every fixed top-line text and every string literal of the compiled code
    /// that feeds the top line against that cmap; the compass box
    /// around the tape; the glow's strength rule and the reach of its ends; and the glow's numbers against the authoring script's. Every message starts with its row id (VTL-n:).
    /// </summary>
    internal static class VisorTopLineRows
    {
        private const char Refused = '\u26A0'; // the frame font draws it, the 3270 does not
        private const char Nowhere = '\u4E2D'; // neither face draws it

        // The compiled code whose string literals reach a top-line text, by Debug assembly: Contracted's card, belt and fault
        // lines, the escalations' alerts, the frame's own texts and the shared HUD and theme strings. A namespace ending in ".*"
        // takes the namespaces under it too.
        private static readonly (string Assembly, string[] Namespaces)[] TextSources =
        {
            ("Y4NGZCompany", new[] { "Y4NGZCompany.Contracts.*", "Y4NGZCompany.Escalations.*" }),
            ("Y4NGZUI", new[] { "Y4NGZUI.Themes.Immersive", "Y4NGZUI" }),
            ("Y4NGZCore", new[] { "Y4NGZCompany.Experience.UITheme.*" }),
        };

        // Types in those namespaces whose strings no top-line text draws, each for its reason.
        private static readonly Dictionary<string, string> NotTopLine = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["PerformanceReportXpLedger"] = "the round-end report's ledger (its CJK and Hangul names)",
        };

        // Each IL opcode's operand size in bytes, from the runtime's own table: [0, 256) the one-byte opcodes, [256, 512) the
        // 0xFE ones; -1 for a switch (a count, then that many targets).
        internal static readonly int[] OperandSizes = BuildOperandSizes();

        internal static void Run(Action<bool, string> assert)
        {
            HashSet<int> cmap = LoadCmap();
            assert(cmap.Count == 1983 && cmap.Contains('A') && cmap.Contains('\u00B7') && cmap.Contains('\u2026'),
                $"VTL-1: the 3270 cmap fixture must hold the TTF's 1983 code points, 'A', '\u00B7' and '\u2026' among them (got {cmap.Count}).");

            var sdf = new Face(c => cmap.Contains(c));
            var frame = new Face(c => c >= ' ' && c <= '~' || c == '\u00B7' || c == '\u2026' || c == Refused);
            ChoosesOneFaceAText(assert, sdf, frame);
            FixedTextsAreIn3270(assert, cmap);
            LiteralsAreIn3270(assert, cmap);
            CompassBoxHoldsTheTape(assert);
            GlowFollowsTheLight(assert);
            ScriptAndCodeAgreeOnTheGlow(assert);
            GlowEndsFadeUnderOneStep(assert);
        }

        private static void ChoosesOneFaceAText(Action<bool, string> assert, Face sdf, Face frame)
        {
            const string plain = "Reset the breaker boxes 1/3";
            bool primary = VisorTopLineGlyphs.Choose(plain, sdf, frame, out string drawn);
            assert(primary && ReferenceEquals(drawn, plain),
                "VTL-2: a text the 3270 draws whole must draw in the 3270 as it is, the same string (no copy).");

            string warned = Refused + " BLACKSITE SHIP INBOUND";
            primary = VisorTopLineGlyphs.Choose(warned, sdf, frame, out drawn);
            assert(!primary && ReferenceEquals(drawn, warned),
                $"VTL-3: a text with one character the 3270 refuses and the frame font draws (U+26A0) must draw whole in the frame font, unchanged (got primary {primary}, '{drawn}').");

            string foreign = "SCAVENGER " + Nowhere + " 2/4";
            primary = VisorTopLineGlyphs.Choose(foreign, sdf, frame, out drawn);
            assert(primary && drawn == "SCAVENGER ? 2/4",
                $"VTL-4: a character neither face draws must become '?' and leave the text in the 3270 (got primary {primary}, '{drawn}').");

            string both = Refused + " \u0416" + Nowhere; // the frame font draws U+26A0 only; the 3270 draws U+0416 only
            primary = VisorTopLineGlyphs.Choose(both, sdf, frame, out drawn);
            assert(!primary && drawn == Refused + " ??",
                $"VTL-5: a text in the frame font must not borrow a 3270 glyph: each character the frame font lacks becomes '?' (got '{drawn}').");

            primary = VisorTopLineGlyphs.Choose(foreign, null, frame, out drawn);
            assert(!primary && drawn == "SCAVENGER ? 2/4",
                $"VTL-6: without the 3270 (no font) a text must draw in the frame font, each character it lacks as '?' (got primary {primary}, '{drawn}').");

            var noQuestion = new Face(c => c != '?' && c >= ' ' && c <= '~');
            VisorTopLineGlyphs.Choose("A" + Nowhere + "B", noQuestion, null, out drawn);
            assert(drawn == "A B", $"VTL-7: a face without '?' must draw a missing character as a space (got '{drawn}').");

            const string lines = "10:42\nAM";
            primary = VisorTopLineGlyphs.Choose(lines, sdf, frame, out drawn);
            assert(primary && ReferenceEquals(drawn, lines),
                "VTL-8: a control character (a line break) must pass as it is and choose no face.");

            primary = VisorTopLineGlyphs.Choose(null, sdf, frame, out drawn);
            assert(primary && drawn.Length == 0, "VTL-9: no text must draw as empty in the 3270.");

            var asked = new Dictionary<char, int>();
            var counting = new Face(c =>
            {
                asked[c] = asked.TryGetValue(c, out int n) ? n + 1 : 1;
                return c >= ' ' && c <= '~';
            });
            VisorTopLineGlyphs.Choose("AB" + Nowhere, counting, frame, out _);
            assert(asked.ContainsKey('A') && asked.ContainsKey(Nowhere) && asked.ContainsKey(VisorTopLineGlyphs.Missing),
                "VTL-10: the choice must ask the chosen face for each character and for '?' once something is missing.");
        }

        private static void FixedTextsAreIn3270(Action<bool, string> assert, HashSet<int> cmap)
        {
            var missing = new StringBuilder();
            void Need(string what, string text)
            {
                foreach (char c in text)
                {
                    if (c >= ' ' && !cmap.Contains(c))
                        missing.Append($" U+{(int)c:X4} in {what};");
                }
            }

            Need("the missing-glyph stand-in", VisorTopLineGlyphs.Missing.ToString());
            for (int heading = 0; heading < 360; heading += 45)
                Need("a compass letter", VisorFrameLayout.LetterOf(heading));
            for (int hp = 0; hp <= 100; hp++)
                Need("the health number", VisorHealthNumber.Text(hp));
            Need("the caption", VisorVitalsTexts.CaptionText);
            Need("the clock", "0123456789: AMP");
            Need("a cut line's ellipsis", "\u2026");
            assert(missing.Length == 0, $"VTL-11: every fixed top-line text must be in the 3270 cmap; missing:{missing}");
        }

        private static void LiteralsAreIn3270(Action<bool, string> assert, HashSet<int> cmap)
        {
            string root = RepoRoot.Find();
            var missing = new StringBuilder();
            var seen = new HashSet<int>();
            int literals = 0;
            int characters = 0;
            foreach ((string assembly, string[] namespaces) in TextSources)
            {
                string path = Path.Combine(root, "src", assembly, "bin", "Debug", assembly + ".dll");
                if (!File.Exists(path))
                {
                    assert(false, $"VTL-12: build {assembly} in Debug before this suite: {path} is missing.");
                    continue;
                }

                using var stream = File.OpenRead(path);
                using var pe = new PEReader(stream);
                MetadataReader reader = pe.GetMetadataReader();
                foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
                {
                    // A lambda's, iterator's or nested type's code belongs to its outermost type.
                    TypeDefinition type = reader.GetTypeDefinition(handle);
                    TypeDefinition outer = type;
                    while (!outer.GetDeclaringType().IsNil)
                        outer = reader.GetTypeDefinition(outer.GetDeclaringType());
                    string space = reader.GetString(outer.Namespace);
                    string name = reader.GetString(outer.Name);
                    if (NotTopLine.ContainsKey(name) || !Array.Exists(namespaces, n => n.EndsWith(".*", StringComparison.Ordinal)
                            ? space == n.Substring(0, n.Length - 2) || space.StartsWith(n.Substring(0, n.Length - 1), StringComparison.Ordinal)
                            : space == n))
                        continue;

                    foreach (MethodDefinitionHandle method in type.GetMethods())
                    {
                        int rva = reader.GetMethodDefinition(method).RelativeVirtualAddress;
                        if (rva == 0)
                            continue;
                        foreach (string literal in StringLiterals(reader, pe.GetMethodBody(rva).GetILBytes()))
                        {
                            literals++;
                            foreach (char c in literal)
                            {
                                characters++;
                                if (c < ' ' || cmap.Contains(c) || !seen.Add(c))
                                    continue;
                                missing.Append($" U+{(int)c:X4} in {assembly} {space}.{name};");
                            }
                        }
                    }
                }
            }

            assert(literals > 2000 && characters > 50000 && missing.Length == 0,
                $"VTL-12: every character of every string literal in the compiled code a top-line text can be given ({literals} literals, {characters} "
                + $"characters) must be in the 3270 cmap, so none switches its text to the frame font or draws as '?'; missing:{missing}");
        }

        // The string of every ldstr in a method body, walking the IL opcode by opcode.
        private static IEnumerable<string> StringLiterals(MetadataReader reader, byte[] il)
        {
            int i = 0;
            while (i < il.Length)
            {
                int opcode = il[i] == 0xFE ? 256 + il[++i] : il[i];
                i++;
                if (opcode == 0x72)
                    yield return reader.GetUserString(MetadataTokens.UserStringHandle(BitConverter.ToInt32(il, i) & 0xFFFFFF));
                int size = OperandSizes[opcode];
                i += size >= 0 ? size : 4 + 4 * BitConverter.ToInt32(il, i);
            }
        }

        private static int[] BuildOperandSizes()
        {
            var sizes = new int[512];
            foreach (FieldInfo field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                var code = (OpCode)field.GetValue(null);
                sizes[code.Size == 1 ? code.Value & 0xFF : 256 + (code.Value & 0xFF)] = code.OperandType switch
                {
                    OperandType.InlineNone => 0,
                    OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                    OperandType.InlineVar => 2,
                    OperandType.InlineI8 or OperandType.InlineR => 8,
                    OperandType.InlineSwitch => -1,
                    _ => 4,
                };
            }

            return sizes;
        }

        // The compass box (the ink the fit keeps on screen and the light's cover) holds the tape at every x of the strip: the
        // upper rail, the ticks, the letters, the lower rail's lower edge, and the index notch from its outlined foot to its apex.
        private static void CompassBoxHoldsTheTape(Action<bool, string> assert)
        {
            VisorFrameCompassModel.Bounds(0f, out float left, out float top, out float right, out float bottom);
            bool inside = left <= VisorFrameLayout.StripLeft && right >= VisorFrameLayout.StripRight;
            double room = double.MaxValue;
            for (float x = VisorFrameLayout.StripLeft; x <= VisorFrameLayout.StripRight; x += 0.5f)
            {
                float baseY = VisorFrameLayout.CompassBaseY(x);
                float lowest = Math.Max(Math.Max(VisorFrameLayout.MajorTick, VisorFrameLayout.LetterRowTop + VisorFrameLayout.LetterCap),
                    VisorFrameLayout.LowerRailGap + VisorFrameLayout.LowerRailWidth / 2f);
                inside &= baseY - VisorFrameLayout.CompassLineWidth / 2f >= top - 0.01f;
                room = Math.Min(room, bottom - (baseY + lowest));
            }

            float rail = VisorFrameLayout.CompassBaseY(VisorFrameLayout.CentreX) + VisorFrameLayout.LowerRailGap;
            float notchFoot = rail + VisorFrameLayout.NotchFoot + VisorFrameLayout.NotchOutline / 2f;
            float notchApex = rail - VisorFrameLayout.NotchHeight;
            room = Math.Min(room, bottom - notchFoot);
            assert(inside && room >= -0.01 && notchApex > VisorFrameLayout.CompassBaseY(VisorFrameLayout.CentreX) + VisorFrameLayout.LetterRowTop,
                $"VTL-17: the compass box must hold the tape at every x: its rails, ticks, letters and the notch's outlined foot, with the notch's apex under the letters' top (inside {inside}, least room {room:F3} px, apex {notchApex:F2}).");
        }

        private static void GlowFollowsTheLight(Action<bool, string> assert)
        {
            double scanOne = VisorHudLightModel.GlowScan(1f);
            double scanMax = VisorHudLightModel.GlowScan(VisorHudLightModel.MaxStrength);
            assert(Near(scanOne, 0.9) && Near(scanMax, 0.85),
                $"VTL-13: the top line's scan must leave 90 % of a glow at strength 1 (dip 0.25 over 1.2 of each 3 px) and 85 % at strength 2 (dip 0.375) (got {scanOne}, {scanMax}).");
            assert(VisorHudLightModel.GlowFactor(0f) == 0f && Near(VisorHudLightModel.GlowFactor(1f), 1.0)
                && Near(VisorHudLightModel.GlowFactor(2f), 0.97 * 0.85 / (0.71 * 0.9)),
                $"VTL-14: the glow factor must be 0 at strength 0, 1 at 1 (the baked look) and gain 0.97 at 85 % over gain 0.71 at 90 % at 2 (got {VisorHudLightModel.GlowFactor(2f)}).");
            assert(Near(VisorHudLightModel.GlowCapAt(1f), 0.198) && Near(VisorHudLightModel.GlowCapAt(2f), 0.187),
                $"VTL-15: a glow alpha must stop at cap 0.22 times the scan's share: 0.198 at strength 1, 0.187 at 2 (got {VisorHudLightModel.GlowCapAt(1f)}, {VisorHudLightModel.GlowCapAt(2f)}).");
        }

        // The authoring script bakes the glow's blur, gain, cap and the scan's share; the code scales the baked bytes by the same
        // numbers. The products gain x scan and cap x scan and the sigma must be the same in both places.
        private static void ScriptAndCodeAgreeOnTheGlow(Action<bool, string> assert)
        {
            string path = Path.Combine(RepoRoot.Find(), "runtime-assets", "source", "ui-themes", "immersive", "author-immersive-hud.py");
            if (!File.Exists(path))
            {
                assert(false, $"VTL-18: the authoring script is missing: {path}.");
                return;
            }

            string[] lines = File.ReadAllLines(path);
            var values = new Dictionary<string, double>();
            foreach (string name in new[] { "GLOW_SIGMA", "GLOW_GAIN", "GLOW_CAP", "GLOW_SCAN" })
            {
                string expression = null;
                foreach (string line in lines)
                {
                    if (!line.StartsWith(name, StringComparison.Ordinal) || !line.Substring(name.Length).TrimStart().StartsWith("=", StringComparison.Ordinal))
                        continue;

                    expression = line.Substring(line.IndexOf('=') + 1);
                    int comment = expression.IndexOf('#');
                    if (comment >= 0)
                        expression = expression.Substring(0, comment);
                    break;
                }

                if (expression == null)
                {
                    assert(false, $"VTL-18: the authoring script has no {name} = line: {path}.");
                    return;
                }

                try
                {
                    values[name] = Convert.ToDouble(new System.Data.DataTable().Compute(expression.Trim(), null), CultureInfo.InvariantCulture);
                }
                catch (Exception e) when (e is System.Data.EvaluateException || e is System.Data.SyntaxErrorException || e is FormatException || e is InvalidCastException)
                {
                    assert(false, $"VTL-18: the authoring script's {name} expression '{expression.Trim()}' cannot be evaluated ({e.GetType().Name}).");
                    return;
                }
            }

            double scriptGain = values["GLOW_GAIN"] * values["GLOW_SCAN"];
            double scriptCap = values["GLOW_CAP"] * values["GLOW_SCAN"];
            double scriptSigma = values["GLOW_SIGMA"];
            double codeScan = VisorHudLightModel.GlowScan(1f);
            double codeGain = VisorHudLightModel.GlowGain * codeScan;
            double codeCap = VisorHudLightModel.GlowCap * codeScan;
            assert(Math.Abs(scriptGain - codeGain) <= 1e-4 && Math.Abs(scriptCap - codeCap) <= 1e-4
                    && Math.Abs(scriptSigma - VisorHudLightModel.GlowSigma) <= 1e-6,
                $"VTL-18: the authoring script and the code must agree on the glow: gain x scan, cap x scan and sigma (script {scriptGain:0.#####}, {scriptCap:0.#####}, {scriptSigma:0.#####}; code {codeGain:0.#####}, {codeCap:0.#####}, {VisorHudLightModel.GlowSigma:0.#####}).");
        }

        // An open strip's glow stops GlowEndSigmas sigmas past its end; there the blurred segment keeps at most Phi(-reach) of
        // its peak, and the peak is at most the glow's gain on a level-1 ink alpha. That last row must be under one 8-bit step
        // at every strength, so no glow or text band shows a cut end.
        private static void GlowEndsFadeUnderOneStep(Action<bool, string> assert)
        {
            double share = NormalCdf(-VisorHudLightModel.GlowEndSigmas);
            double worst = 0;
            for (int i = 0; i <= 8; i++)
            {
                float strength = i * 0.25f;
                double gain = VisorHudLightModel.GlowGainAt(strength) * VisorHudLightModel.GlowScan(strength) * ImmersiveStyle.InkAlphaMax;
                worst = Math.Max(worst, Math.Min(VisorHudLightModel.GlowCapAt(strength), gain * share));
            }

            assert(worst * 255 < 1.0,
                $"VTL-16: a top-line glow's last row past an open end must stay under 1/255 at every strength (worst {worst * 255:F2}/255 at {VisorHudLightModel.GlowEndSigmas} sigmas).");
        }

        private static HashSet<int> LoadCmap()
        {
            var cmap = new HashSet<int>();
            foreach (string line in File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "3270-cmap.txt")))
            {
                string hex = line.Trim();
                if (hex.Length > 0)
                    cmap.Add(int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
            }

            return cmap;
        }

        // The standard normal's cumulative share (Abramowitz and Stegun 7.1.26).
        private static double NormalCdf(double x)
        {
            double z = Math.Abs(x) / Math.Sqrt(2.0);
            double t = 1.0 / (1.0 + 0.3275911 * z);
            double erf = 1.0 - ((((1.061405429 * t - 1.453152027) * t + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t * Math.Exp(-z * z);
            return x >= 0 ? 0.5 * (1.0 + erf) : 0.5 * (1.0 - erf);
        }

        private static bool Near(double actual, double expected) => Math.Abs(actual - expected) < 1e-5;

        private sealed class Face : IVisorGlyphFace
        {
            private readonly Func<char, bool> _draws;

            internal Face(Func<char, bool> draws) => _draws = draws;

            public bool Draws(char character) => _draws(character);
        }
    }
}
