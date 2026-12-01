using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using static TestRun;

namespace UiVisorBundleRegression
{
    /// <summary>
    /// #1789 (W4-C, W5-A, W5-R, W5-B, W5-C, W5-F) and #1882 (R6-F; R6-B, the six blood maps; R6-R, the rain bead tile; R6-C,
    /// the crack web and plates and the frost crystals map): the shipped visor bundle (20 textures, the blit, downsample,
    /// fog composite, four rain, blood paint, blood composite, crack, glass and glass field shaders and two
    /// crack clips) against the contract, offline.
    /// The fixture is the UnityPy capture of runtime-assets/y4ngz-ui-visor.bundle (extract-shipped-fixture.py, rerun on
    /// every promote); these rows hold the contract table, the tracked hash and the size budget.
    /// </summary>
    internal static class Program
    {
        private const string BundleName = "y4ngz-ui-visor.bundle";
        private const string FixtureName = "ui-visor-shipped.txt";
        private const long BudgetBytes = 8L * 1024 * 1024;

        // The contract (docs/assets/35-visor-bundle.md), spelled out here rather than read from the builder, so a
        // changed builder or bundle fails these rows: address, width, height, wrap, filter, format, mips, colour space
        // for a texture; address, "Shader", parsed shader name for a shader; address, "AudioClip" for a clip (the
        // extractor's rows for each type). Colour maps are sRGB BC7, the glass wear map (R smudges, G scratches, B dust,
        // A grime) linear BC7, normal maps and the two-channel data maps (the blood maps, R = thickness, G = arrival order;
        // the frost crystals, R = thickness, G = growth order; the crack web, R = distance, G = arrival) linear BC5, the
        // three-channel data maps (the rain bead tile, RG = slope, B = threshold; the crack plates, RG = tilt, B = release)
        // linear RGB24, uncompressed (BC7 moved the bead tile's dry texels under the bead cut; a plate's release and tilt
        // stay exact), single-channel maps (fog noise, fog order maps) linear BC4 (the blood maps and the bead tile are
        // 512 x 512, the frost crystals and crack maps 1024 x 512, the wear map 2048 x 1024); every texture is trilinear
        // with a full mip chain.
        private static readonly string[] Contract =
        {
            "assets/visor/audio/crack-hard.wav\tAudioClip",
            "assets/visor/audio/crack-light.wav\tAudioClip",
            "assets/visor/blood/impact-1.png\t512\t512\tClamp\tTrilinear\tBC5\t10\tLinear",
            "assets/visor/blood/impact-2.png\t512\t512\tClamp\tTrilinear\tBC5\t10\tLinear",
            "assets/visor/blood/impact-heavy.png\t512\t512\tClamp\tTrilinear\tBC5\t10\tLinear",
            "assets/visor/blood/spray-fine.png\t512\t512\tClamp\tTrilinear\tBC5\t10\tLinear",
            "assets/visor/blood/spray-heavy.png\t512\t512\tClamp\tTrilinear\tBC5\t10\tLinear",
            "assets/visor/blood/spray-mixed.png\t512\t512\tClamp\tTrilinear\tBC5\t10\tLinear",
            "assets/visor/crack/plates.png\t1024\t512\tClamp\tTrilinear\tRGB24\t11\tLinear",
            "assets/visor/crack/web.png\t1024\t512\tClamp\tTrilinear\tBC5\t11\tLinear",
            "assets/visor/fog/condensation-normal.png\t512\t512\tRepeat\tTrilinear\tBC5\t10\tLinear",
            "assets/visor/fog/frost-crystals.png\t1024\t512\tMirror\tTrilinear\tBC5\t11\tLinear",
            "assets/visor/fog/noise-hi.png\t256\t256\tRepeat\tTrilinear\tBC4\t9\tLinear",
            "assets/visor/fog/noise-lo.png\t128\t128\tRepeat\tTrilinear\tBC4\t8\tLinear",
            "assets/visor/fog/noise-mid.png\t128\t128\tRepeat\tTrilinear\tBC4\t8\tLinear",
            "assets/visor/fog/order-breath.png\t256\t256\tClamp\tTrilinear\tBC4\t9\tLinear",
            "assets/visor/fog/order-clear.png\t512\t512\tClamp\tTrilinear\tBC4\t10\tLinear",
            "assets/visor/fog/order-rim.png\t512\t512\tClamp\tTrilinear\tBC4\t10\tLinear",
            "assets/visor/fog/order-side.png\t512\t512\tClamp\tTrilinear\tBC4\t10\tLinear",
            "assets/visor/helmet/rim-mask.png\t1024\t1024\tClamp\tTrilinear\tBC7\t11\tsRGB",
            "assets/visor/helmet/wear.png\t2048\t1024\tClamp\tTrilinear\tBC7\t12\tLinear",
            "assets/visor/rain/beads.png\t512\t512\tRepeat\tTrilinear\tRGB24\t10\tLinear",
            "assets/visor/shaders/visor-blit.shader\tShader\tHidden/Y4NGZ/Visor/Blit",
            "assets/visor/shaders/visor-blood-composite.shader\tShader\tHidden/Y4NGZ/Visor/BloodComposite",
            "assets/visor/shaders/visor-blood-paint.shader\tShader\tHidden/Y4NGZ/Visor/BloodPaint",
            "assets/visor/shaders/visor-blur.shader\tShader\tHidden/Y4NGZ/Visor/Blur",
            "assets/visor/shaders/visor-crack-composite.shader\tShader\tHidden/Y4NGZ/Visor/CrackComposite",
            "assets/visor/shaders/visor-downsample.shader\tShader\tHidden/Y4NGZ/Visor/Downsample",
            "assets/visor/shaders/visor-fog-composite.shader\tShader\tHidden/Y4NGZ/Visor/FogComposite",
            "assets/visor/shaders/visor-glass-field.shader\tShader\tHidden/Y4NGZ/Visor/GlassField",
            "assets/visor/shaders/visor-glass.shader\tShader\tHidden/Y4NGZ/Visor/Glass",
            "assets/visor/shaders/visor-levels.shader\tShader\tHidden/Y4NGZ/Visor/Levels",
            "assets/visor/shaders/visor-rain-composite.shader\tShader\tHidden/Y4NGZ/Visor/RainComposite",
            "assets/visor/shaders/visor-rain-height.shader\tShader\tHidden/Y4NGZ/Visor/RainHeight",
        };

        private static int Main()
        {
            string bundlePath = Locate(Path.Combine("runtime-assets", BundleName));
            byte[] bundle = File.ReadAllBytes(bundlePath);
            string bundleSha = Hex(SHA256.HashData(bundle));
            Fixture fixture = Fixture.Load(Locate(Path.Combine("Fixtures", FixtureName), Path.Combine("tests", "UiVisorBundleRegression", "Fixtures", FixtureName)));

            FixtureRowsEqualTheContract(fixture);
            FixtureCapturesTheTrackedBundle(fixture, bundleSha);
            TrackedHashMatchesTheTrackedBundle(bundlePath, bundleSha);
            BundleFitsTheBudget(bundle.LongLength);

            Console.WriteLine($"UiVisorBundleRegression: {bundle.LongLength} bytes, sha256 {bundleSha}.");
            return Exit("UiVisorBundleRegression");
        }

        // VB1: the offline capture lists exactly the contract's 34 addresses (20 textures with their size, wrap, filter,
        // format, mip count and colour space, the 12 shaders with their names and the 2 audio clips by type); a missing,
        // extra, resized, re-imported or renamed object fails here.
        private static void FixtureRowsEqualTheContract(Fixture fixture)
        {
            string[] missing = Contract.Except(fixture.Rows).ToArray();
            string[] unexpected = fixture.Rows.Except(Contract).ToArray();
            Assert(missing.Length == 0 && unexpected.Length == 0 && fixture.Rows.Count == Contract.Length,
                $"VB1: the shipped bundle must hold exactly the {Contract.Length} contract rows; missing [{string.Join(" | ", missing)}], " +
                $"unexpected [{string.Join(" | ", unexpected)}], {fixture.Rows.Count} rows captured.");
        }

        // VB2: the fixture was regenerated from the bundle that is tracked now (promote reruns the extractor).
        private static void FixtureCapturesTheTrackedBundle(Fixture fixture, string bundleSha)
        {
            Assert(string.Equals(fixture.BundleSha, bundleSha, StringComparison.Ordinal),
                $"VB2: {FixtureName} was captured from sha256 {fixture.BundleSha ?? "<none>"} but the tracked bundle is {bundleSha}; rerun extract-shipped-fixture.py.");
        }

        // VB3: runtime-assets/y4ngz-ui-visor.bundle.sha256 ("<hex> *y4ngz-ui-visor.bundle") names the tracked bytes.
        private static void TrackedHashMatchesTheTrackedBundle(string bundlePath, string bundleSha)
        {
            string shaPath = bundlePath + ".sha256";
            if (!File.Exists(shaPath))
            {
                Fail($"VB3: {shaPath} is missing.");
                return;
            }
            string[] fields = File.ReadAllText(shaPath, Encoding.UTF8).Trim().Split(' ');
            Assert(fields.Length == 2 && fields[0] == bundleSha && fields[1] == "*" + BundleName,
                $"VB3: {BundleName}.sha256 must read '{bundleSha} *{BundleName}', got '{string.Join(" ", fields)}'.");
        }

        // VB4: the bundle stays inside the 8 MiB budget the contract sets.
        private static void BundleFitsTheBudget(long bytes)
        {
            Assert(bytes > 0 && bytes <= BudgetBytes, $"VB4: {BundleName} is {bytes} bytes; the budget is {BudgetBytes}.");
        }

        private static string Hex(byte[] bytes) => string.Concat(bytes.Select(b => b.ToString("x2")));

        /// <summary>Finds a file beside the executable, else under the checkout by walking up from it.</summary>
        private static string Locate(params string[] relatives)
        {
            var tried = new List<string>();
            for (string directory = AppContext.BaseDirectory; !string.IsNullOrEmpty(directory); directory = Path.GetDirectoryName(directory))
            {
                foreach (string relative in relatives)
                {
                    string candidate = Path.Combine(directory, relative);
                    if (File.Exists(candidate))
                        return candidate;
                    tried.Add(candidate);
                }
            }
            throw new FileNotFoundException("Not found; tried " + string.Join("; ", tried));
        }

        /// <summary>ui-visor-shipped.txt: '#' header lines (one is "# bundle-sha256 &lt;hex&gt;"), then one tab-separated row per address.</summary>
        private sealed class Fixture
        {
            internal string BundleSha;
            internal readonly List<string> Rows = new List<string>();

            internal static Fixture Load(string path)
            {
                var fixture = new Fixture();
                foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    if (line.Length == 0)
                        continue;
                    if (line.StartsWith("#", StringComparison.Ordinal))
                    {
                        const string key = "# bundle-sha256 ";
                        if (line.StartsWith(key, StringComparison.Ordinal))
                            fixture.BundleSha = line.Substring(key.Length).Trim();
                        continue;
                    }
                    fixture.Rows.Add(line);
                }
                return fixture;
            }
        }
    }
}
