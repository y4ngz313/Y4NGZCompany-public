using System;
using System.Collections.Generic;

namespace Y4NGZUI
{
    /// <summary>
    /// A loader throws this to say why an address cannot be used (the object is the wrong type, or unsupported on this
    /// GPU); <see cref="VisorAssetCatalog"/> logs the message as the reason and treats the address as missing.
    /// </summary>
    internal sealed class VisorAssetUnavailableException : Exception
    {
        internal VisorAssetUnavailableException(string reason) : base(reason)
        {
        }
    }

    /// <summary>
    /// #1789 (W4-D): the engine-free half of <c>VisorAssets</c>. Resolves a contract address through a loader
    /// (the bundle's <c>LoadAsset</c>) at most once per address and caches the result; every address the bundle cannot
    /// supply resolves to null, so the stage that needs it stays off (a missing sound stays silent). Each miss is one
    /// info line, once: a missing bundle is one line in the constructor (plus one per
    /// shader or sound address asked for), a missing, failing or unknown address is one line the first time it is asked for.
    /// </summary>
    internal sealed class VisorAssetCatalog
    {
        private static readonly HashSet<string> KnownAddresses =
            new HashSet<string>(VisorAssetAddresses.All, StringComparer.Ordinal);

        private readonly Func<string, object> _loader;
        private readonly Action<string> _info;
        private readonly Dictionary<string, object> _loaded = new Dictionary<string, object>(StringComparer.Ordinal);
        private readonly HashSet<string> _missing = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _unknown = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _reportedAbsent = new HashSet<string>(StringComparer.Ordinal);
        private bool _nullAddressReported;

        /// <summary>A null <paramref name="loader"/> means the bundle is absent: one info line now, and every address resolves to null.</summary>
        internal VisorAssetCatalog(Func<string, object> loader, Action<string> info)
        {
            _loader = loader;
            _info = info;
            if (loader == null)
                _info?.Invoke("Visor bundle absent; every visor stage that needs it stays off.");
        }

        /// <summary>True when a bundle loader was supplied.</summary>
        internal bool BundleLoaded => _loader != null;

        /// <summary>
        /// Contract addresses that resolve to null (the stage that needs them stays off): all of them when the bundle is absent, otherwise
        /// each address the bundle failed to supply (null or a throw) once it has been asked for. Unknown addresses do not count.
        /// </summary>
        internal int MissingCount => _loader == null ? VisorAssetAddresses.All.Length : _missing.Count;

        /// <summary>The asset at <paramref name="address"/>, or null when the bundle is absent, lacks it, fails on it or the address is not in the contract.</summary>
        internal object Resolve(string address)
        {
            if (_loader == null)
            {
                if (VisorAssetAddresses.IsShader(address) && _reportedAbsent.Add(address))
                    ReportShader(address, "bundle absent");
                else if (VisorAssetAddresses.IsAudio(address) && _reportedAbsent.Add(address))
                    ReportAudio(address, "bundle absent");
                return null;
            }
            if (address == null)
            {
                if (!_nullAddressReported)
                {
                    _nullAddressReported = true;
                    ReportUnknown("(null)");
                }
                return null;
            }
            if (_loaded.TryGetValue(address, out object asset))
                return asset;
            if (_missing.Contains(address))
                return null;
            if (!KnownAddresses.Contains(address))
            {
                if (_unknown.Add(address))
                    ReportUnknown(address);
                return null;
            }

            try
            {
                asset = _loader(address);
            }
            catch (VisorAssetUnavailableException ex)
            {
                _missing.Add(address);
                ReportMissing(address, ex.Message);
                return null;
            }
            catch (Exception ex)
            {
                _missing.Add(address);
                ReportMissing(address, $"failed to load, {ex.GetType().Name}: {ex.Message}");
                return null;
            }

            if (asset == null)
            {
                _missing.Add(address);
                ReportMissing(address, "not in the bundle");
                return null;
            }

            _loaded.Add(address, asset);
            return asset;
        }

        private void ReportMissing(string address, string reason)
        {
            if (VisorAssetAddresses.IsShader(address))
                ReportShader(address, reason);
            else if (VisorAssetAddresses.IsAudio(address))
                ReportAudio(address, reason);
            else
                _info?.Invoke($"Visor asset '{address}' unavailable ({reason}); the stage that needs it stays off.");
        }

        private void ReportShader(string address, string reason) =>
            _info?.Invoke($"shader {address} unavailable ({reason}); its stage stays off.");

        private void ReportAudio(string address, string reason) =>
            _info?.Invoke($"Visor sound '{address}' unavailable ({reason}); that sound stays silent.");

        private void ReportUnknown(string shown) =>
            _info?.Invoke($"Unknown visor asset address '{shown}'; nothing is loaded for it and the stage that asked stays off.");
    }
}
