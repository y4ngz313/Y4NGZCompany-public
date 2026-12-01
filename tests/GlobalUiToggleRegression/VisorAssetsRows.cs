using System;
using System.Collections.Generic;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>#1789 (W4-D): the visor bundle addresses and the once-only fallback resolver.</summary>
    internal static class VisorAssetsRows
    {
        // The address column of the visor bundle contract table (20 textures: the 9 fog textures (3 W5-F noise tiles, the
        // R6-C frost crystals, 5 R6-F order maps and condensation relief), the 6 blood maps, helmet rim, the 2 R6-C crack
        // maps, the rain bead tile, the glass wear; the 12 shaders: blit, downsample, fog composite, the four rain shaders,
        // blood paint, blood composite, crack composite, glass, glass field; the two crack clips; 34 rows), in table order.
        private static readonly string[] ContractTable =
        {
            "assets/visor/fog/noise-hi.png",
            "assets/visor/fog/noise-mid.png",
            "assets/visor/fog/noise-lo.png",
            "assets/visor/fog/frost-crystals.png",
            "assets/visor/fog/order-rim.png",
            "assets/visor/fog/order-side.png",
            "assets/visor/fog/order-clear.png",
            "assets/visor/fog/order-breath.png",
            "assets/visor/fog/condensation-normal.png",
            "assets/visor/blood/impact-1.png",
            "assets/visor/blood/impact-2.png",
            "assets/visor/blood/impact-heavy.png",
            "assets/visor/blood/spray-fine.png",
            "assets/visor/blood/spray-mixed.png",
            "assets/visor/blood/spray-heavy.png",
            "assets/visor/helmet/rim-mask.png",
            "assets/visor/crack/web.png",
            "assets/visor/crack/plates.png",
            "assets/visor/rain/beads.png",
            "assets/visor/helmet/wear.png",
            "assets/visor/shaders/visor-blit.shader",
            "assets/visor/shaders/visor-downsample.shader",
            "assets/visor/shaders/visor-fog-composite.shader",
            "assets/visor/shaders/visor-rain-height.shader",
            "assets/visor/shaders/visor-blur.shader",
            "assets/visor/shaders/visor-levels.shader",
            "assets/visor/shaders/visor-rain-composite.shader",
            "assets/visor/shaders/visor-blood-paint.shader",
            "assets/visor/shaders/visor-blood-composite.shader",
            "assets/visor/shaders/visor-crack-composite.shader",
            "assets/visor/shaders/visor-glass.shader",
            "assets/visor/shaders/visor-glass-field.shader",
            "assets/visor/audio/crack-light.wav",
            "assets/visor/audio/crack-hard.wav",
        };

        internal static void Run(Action<bool, string> assert)
        {
            AddressesMatchTheBundleContract(assert);
            AbsentBundleUsesTheFallbackForEveryAddress(assert);
            MissingAssetLogsOnceAndFallsBack(assert);
            UnknownAddressIsRefused(assert);
            LoaderExceptionIsTreatedAsMissing(assert);
            ShaderMissingFromAPresentBundleUsesShaderWording(assert);
            ShaderRefusedByTheLoaderLogsItsReasonOnce(assert);
            AudioMissingFromAPresentBundleUsesSoundWording(assert);
        }

        private static void AddressesMatchTheBundleContract(Action<bool, string> assert)
        {
            string[] all = VisorAssetAddresses.All;
            assert(all.Length == ContractTable.Length,
                $"VA-ADDRESSES: All lists {all.Length} addresses; the bundle contract table has {ContractTable.Length}.");
            int shared = Math.Min(all.Length, ContractTable.Length);
            for (int i = 0; i < shared; i++)
                assert(string.Equals(all[i], ContractTable[i], StringComparison.Ordinal),
                    $"VA-ADDRESSES: row {i} is '{all[i]}'; the contract table says '{ContractTable[i]}'.");
        }

        private static void AbsentBundleUsesTheFallbackForEveryAddress(Action<bool, string> assert)
        {
            var lines = new List<string>();
            var catalog = new VisorAssetCatalog(null, lines.Add);
            int lineCountAfterConstruction = lines.Count;

            var reportedAddresses = new List<string>();
            foreach (string address in VisorAssetAddresses.All)
            {
                assert(catalog.Resolve(address) == null && catalog.Resolve(address) == null,
                    $"VA-ABSENT: with no bundle, '{address}' resolves to null (the stage that needs it stays off).");
                if (VisorAssetAddresses.IsShader(address) || VisorAssetAddresses.IsAudio(address))
                    reportedAddresses.Add(address);
            }
            assert(catalog.Resolve("assets/visor/rain/not-in-contract.png") == null && catalog.Resolve(null) == null,
                "VA-ABSENT: with no bundle, unknown and null addresses resolve to null too.");

            bool reportLinesMatch = lines.Count == 1 + reportedAddresses.Count;
            for (int i = 0; reportLinesMatch && i < reportedAddresses.Count; i++)
            {
                string address = reportedAddresses[i];
                string wording = VisorAssetAddresses.IsShader(address) ? "its stage stays off" : "that sound stays silent";
                reportLinesMatch = lines[1 + i].Contains(address) && lines[1 + i].Contains(wording);
            }
            assert(lineCountAfterConstruction == 1 && reportLinesMatch,
                $"VA-ABSENT: a missing bundle is one info line when the catalog is built plus one per shader and per sound address asked for (got {lines.Count} for {reportedAddresses.Count} shaders and sounds).");
            assert(!catalog.BundleLoaded, "VA-ABSENT: a catalog without a loader reports no bundle.");
            assert(catalog.MissingCount == VisorAssetAddresses.All.Length,
                "VA-ABSENT: with no bundle every contract address counts as missing.");
        }

        private static void MissingAssetLogsOnceAndFallsBack(Action<bool, string> assert)
        {
            string missing = VisorAssetAddresses.FogFrostCrystals;
            string present = VisorAssetAddresses.BloodImpact1;
            var calls = new Dictionary<string, int>(StringComparer.Ordinal);
            var lines = new List<string>();
            var catalog = new VisorAssetCatalog(address =>
            {
                calls.TryGetValue(address, out int count);
                calls[address] = count + 1;
                return address == missing ? null : new object();
            }, lines.Add);

            assert(catalog.BundleLoaded && lines.Count == 0,
                "VA-MISSING: a catalog with a loader reports the bundle and logs nothing before an address is asked for.");

            object firstMissing = catalog.Resolve(missing);
            object secondMissing = catalog.Resolve(missing);
            assert(firstMissing == null && secondMissing == null,
                "VA-MISSING: an address the bundle lacks resolves to null (the stage that needs it stays off) every time.");
            assert(lines.Count == 1 && lines[0].Contains(missing),
                $"VA-MISSING: two lookups of a missing address write one info line naming it (got {lines.Count}).");
            assert(calls[missing] == 1, "VA-MISSING: the bundle is asked for a missing address only once.");

            object firstPresent = catalog.Resolve(present);
            object secondPresent = catalog.Resolve(present);
            assert(firstPresent != null && ReferenceEquals(firstPresent, secondPresent),
                "VA-MISSING: a present asset resolves to the same cached object on every lookup.");
            assert(calls[present] == 1, $"VA-MISSING: two lookups of a present asset load it once (loader calls {calls[present]}).");

            bool othersResolve = true;
            foreach (string address in VisorAssetAddresses.All)
            {
                if (address != missing && catalog.Resolve(address) == null)
                    othersResolve = false;
            }
            assert(othersResolve, "VA-MISSING: one missing asset leaves every other address loading from the bundle.");
            assert(lines.Count == 1 && catalog.MissingCount == 1,
                $"VA-MISSING: present assets log nothing and only the missing address counts as missing (lines {lines.Count}, missing {catalog.MissingCount}).");
        }

        private static void UnknownAddressIsRefused(Action<bool, string> assert)
        {
            const string unknown = "assets/visor/fog/haze-colour.png";
            int loaderCalls = 0;
            var lines = new List<string>();
            var catalog = new VisorAssetCatalog(address =>
            {
                loaderCalls++;
                return new object();
            }, lines.Add);

            assert(catalog.Resolve(unknown) == null && catalog.Resolve(unknown) == null,
                "VA-UNKNOWN: an address outside the contract resolves to null even though the bundle would supply it.");
            assert(lines.Count == 1 && lines[0].Contains(unknown),
                $"VA-UNKNOWN: two lookups of an unknown address write one info line naming it (got {lines.Count}).");
            assert(catalog.Resolve(null) == null && catalog.Resolve(null) == null && lines.Count == 2,
                $"VA-UNKNOWN: a null address resolves to null with one more info line (got {lines.Count}).");
            assert(loaderCalls == 0, "VA-UNKNOWN: the bundle is never asked for an address outside the contract.");
            assert(catalog.MissingCount == 0, "VA-UNKNOWN: unknown addresses do not count as missing contract assets.");
        }

        private static void LoaderExceptionIsTreatedAsMissing(Action<bool, string> assert)
        {
            string failing = VisorAssetAddresses.BloodSprayHeavy;
            int failingCalls = 0;
            var lines = new List<string>();
            var catalog = new VisorAssetCatalog(address =>
            {
                if (address == failing)
                {
                    failingCalls++;
                    throw new InvalidOperationException("bundle read failed");
                }
                return new object();
            }, lines.Add);

            object first = null;
            object second = null;
            bool threw = false;
            try
            {
                first = catalog.Resolve(failing);
                second = catalog.Resolve(failing);
            }
            catch (Exception)
            {
                threw = true;
            }

            assert(!threw && first == null && second == null,
                "VA-THROW: a loader that throws resolves to null (the stage that needs it stays off) and never escapes Resolve.");
            assert(lines.Count == 1 && lines[0].Contains(failing) && lines[0].Contains(nameof(InvalidOperationException)),
                $"VA-THROW: a throwing address writes one info line naming it and the exception type (got {lines.Count}).");
            assert(failingCalls == 1, $"VA-THROW: the bundle is asked for a failing address only once (calls {failingCalls}).");
            assert(catalog.MissingCount == 1, "VA-THROW: a failing address counts as missing.");
            assert(catalog.Resolve(VisorAssetAddresses.HelmetRimMask) != null,
                "VA-THROW: a throw on one address leaves the other addresses loading.");
        }

        private static void ShaderMissingFromAPresentBundleUsesShaderWording(Action<bool, string> assert)
        {
            string shader = VisorAssetAddresses.BlitShader;
            int shaderCalls = 0;
            var lines = new List<string>();
            var catalog = new VisorAssetCatalog(address =>
            {
                if (address == shader)
                {
                    shaderCalls++;
                    return null;
                }
                return new object();
            }, lines.Add);

            object first = catalog.Resolve(shader);
            object second = catalog.Resolve(shader);
            assert(first == null && second == null,
                "VA-SHADER-MISSING: a shader the present bundle lacks resolves to null every time (its stage stays off).");
            assert(lines.Count == 1,
                $"VA-SHADER-MISSING: two lookups of a missing shader write one info line (got {lines.Count}).");
            string line = lines.Count > 0 ? lines[0] : string.Empty;
            assert(line.StartsWith($"shader {shader} unavailable (", StringComparison.Ordinal)
                && line.EndsWith("); its stage stays off.", StringComparison.Ordinal),
                $"VA-SHADER-MISSING: the line uses the shader wording, not the texture one (got '{line}').");
            assert(shaderCalls == 1, $"VA-SHADER-MISSING: the bundle is asked for the shader only once (calls {shaderCalls}).");
            assert(catalog.Resolve(VisorAssetAddresses.FogNoiseHi) != null && lines.Count == 1,
                "VA-SHADER-MISSING: a missing shader leaves the textures loading and logs nothing more.");
        }

        private static void AudioMissingFromAPresentBundleUsesSoundWording(Action<bool, string> assert)
        {
            string clip = VisorAssetAddresses.CrackLightAudio;
            int clipCalls = 0;
            var lines = new List<string>();
            var catalog = new VisorAssetCatalog(address =>
            {
                if (address == clip)
                {
                    clipCalls++;
                    return null;
                }
                return new object();
            }, lines.Add);

            object first = catalog.Resolve(clip);
            object second = catalog.Resolve(clip);
            assert(first == null && second == null,
                "VA-AUDIO-MISSING: a clip the present bundle lacks resolves to null every time (the sound stays silent).");
            assert(lines.Count == 1,
                $"VA-AUDIO-MISSING: two lookups of a missing clip write one info line (got {lines.Count}).");
            string line = lines.Count > 0 ? lines[0] : string.Empty;
            assert(line.StartsWith($"Visor sound '{clip}' unavailable (", StringComparison.Ordinal)
                && line.EndsWith("); that sound stays silent.", StringComparison.Ordinal),
                $"VA-AUDIO-MISSING: the line uses the sound wording, not the texture or shader one (got '{line}').");
            assert(clipCalls == 1, $"VA-AUDIO-MISSING: the bundle is asked for the clip only once (calls {clipCalls}).");
            assert(catalog.Resolve(VisorAssetAddresses.CrackHardAudio) != null && catalog.Resolve(VisorAssetAddresses.FogNoiseHi) != null
                && lines.Count == 1,
                "VA-AUDIO-MISSING: a missing clip leaves the other clip and the textures loading and logs nothing more.");
        }

        private static void ShaderRefusedByTheLoaderLogsItsReasonOnce(Action<bool, string> assert)
        {
            const string reason = "unsupported on this GPU";
            string shader = VisorAssetAddresses.BlitShader;
            var lines = new List<string>();
            var catalog = new VisorAssetCatalog(address =>
            {
                if (address == shader)
                    throw new VisorAssetUnavailableException(reason);
                return new object();
            }, lines.Add);

            object first = null;
            object second = null;
            bool threw = false;
            try
            {
                first = catalog.Resolve(shader);
                second = catalog.Resolve(shader);
            }
            catch (Exception)
            {
                threw = true;
            }

            assert(!threw && first == null && second == null,
                "VA-SHADER-REFUSED: a shader the loader refuses resolves to null and never escapes Resolve.");
            assert(lines.Count == 1,
                $"VA-SHADER-REFUSED: two lookups of a refused shader write one info line (got {lines.Count}).");
            string line = lines.Count > 0 ? lines[0] : string.Empty;
            assert(line.StartsWith($"shader {shader} unavailable (", StringComparison.Ordinal)
                && line.Contains(reason)
                && line.EndsWith("); its stage stays off.", StringComparison.Ordinal),
                $"VA-SHADER-REFUSED: the line carries the loader's reason in the shader wording (got '{line}').");
            assert(catalog.MissingCount == 1, "VA-SHADER-REFUSED: a refused shader counts as missing.");
        }
    }
}
