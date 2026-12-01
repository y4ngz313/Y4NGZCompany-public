using System;
using System.Collections.Generic;
using System.Linq;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace UiThemeBundleRegression
{
    /// <summary>
    /// A theme bundle without Unity: fonts, sprites, prefabs and meshes are strings named after their address, so a
    /// row can tell a static font, a built font, a sprite, a prefab and a mesh apart and count every source call.
    /// </summary>
    internal sealed class FakeThemeSource : IUiThemeAssetSource<string, string, string, string>
    {
        internal const string StaticPrefix = "static:";
        internal const string DynamicPrefix = "dynamic:";
        internal const string SpritePrefix = "sprite:";
        internal const string PrefabPrefix = "prefab:";
        internal const string MeshPrefix = "mesh:";

        /// <summary>The manifest text; null means the bundle has no manifest asset.</summary>
        internal string Manifest;

        /// <summary>Addresses <see cref="Contains"/> rejects; every other address is in the bundle.</summary>
        internal readonly HashSet<string> Absent = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Addresses whose load or build returns null with <see cref="FailureOf"/> as the reason, as an unusable Unity asset would.</summary>
        internal readonly HashSet<string> Broken = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Prefab address to the snapshot <see cref="CapturePrefab"/> returns; an address not listed loads as null, like a non-GameObject asset.</summary>
        internal readonly Dictionary<string, HudPrefabSnapshot> Prefabs = new Dictionary<string, HudPrefabSnapshot>(StringComparer.Ordinal);

        /// <summary>Mesh address to the reason <see cref="MeshFailure"/> gives; a mesh not listed passes the content rule.</summary>
        internal readonly Dictionary<string, string> MeshFailures = new Dictionary<string, string>(StringComparer.Ordinal);

        internal readonly Dictionary<string, int> StaticLoads = new Dictionary<string, int>(StringComparer.Ordinal);
        internal readonly Dictionary<string, int> DynamicBuilds = new Dictionary<string, int>(StringComparer.Ordinal);
        internal readonly Dictionary<string, int> SpriteLoads = new Dictionary<string, int>(StringComparer.Ordinal);
        internal readonly Dictionary<string, int> PrefabLoads = new Dictionary<string, int>(StringComparer.Ordinal);
        internal readonly Dictionary<string, int> PrefabCaptures = new Dictionary<string, int>(StringComparer.Ordinal);
        internal readonly Dictionary<string, int> MeshLoads = new Dictionary<string, int>(StringComparer.Ordinal);
        internal readonly Dictionary<string, int> MeshChecks = new Dictionary<string, int>(StringComparer.Ordinal);
        internal readonly List<KeyValuePair<string, string[]>> Attached = new List<KeyValuePair<string, string[]>>();
        internal readonly List<string> Released = new List<string>();

        internal int CloseCalls { get; private set; }

        /// <summary>True from the harness's open until <see cref="Close"/>; a real bundle cannot be loaded twice meanwhile.</summary>
        internal bool IsOpen;

        internal int StaticLoadCalls => StaticLoads.Values.Sum();

        internal int DynamicBuildCalls => DynamicBuilds.Values.Sum();

        internal int SpriteLoadCalls => SpriteLoads.Values.Sum();

        internal int PrefabLoadCalls => PrefabLoads.Values.Sum();

        internal int PrefabCaptureCalls => PrefabCaptures.Values.Sum();

        internal int MeshLoadCalls => MeshLoads.Values.Sum();

        internal int MeshCheckCalls => MeshChecks.Values.Sum();

        internal static int CountOf(Dictionary<string, int> calls, string address) =>
            calls.TryGetValue(address, out int count) ? count : 0;

        /// <summary>The failure reason this source reports for a broken font address.</summary>
        internal static string FailureOf(string address) => "broken asset " + address;

        public string ReadManifest(string address) =>
            address == UiThemeAssetCatalog.ManifestAddress ? Manifest : null;

        public bool Contains(string address) => !Absent.Contains(address);

        public string LoadStaticFont(string address, out string failure)
        {
            Count(StaticLoads, address);
            failure = Broken.Contains(address) ? FailureOf(address) : null;
            return failure != null ? null : StaticPrefix + address;
        }

        public string BuildDynamicFont(string sourceAddress, out string failure)
        {
            Count(DynamicBuilds, sourceAddress);
            failure = Broken.Contains(sourceAddress) ? FailureOf(sourceAddress) : null;
            return failure != null ? null : DynamicPrefix + sourceAddress;
        }

        public string LoadSprite(string address)
        {
            Count(SpriteLoads, address);
            return Broken.Contains(address) ? null : SpritePrefix + address;
        }

        public string LoadPrefab(string address)
        {
            Count(PrefabLoads, address);
            return Prefabs.ContainsKey(address) && !Broken.Contains(address) ? PrefabPrefix + address : null;
        }

        public HudPrefabSnapshot CapturePrefab(string prefab)
        {
            string address = prefab.Substring(PrefabPrefix.Length);
            Count(PrefabCaptures, address);
            return Prefabs[address];
        }

        public string LoadMesh(string address)
        {
            Count(MeshLoads, address);
            return Broken.Contains(address) ? null : MeshPrefix + address;
        }

        public string MeshFailure(string mesh)
        {
            string address = mesh.Substring(MeshPrefix.Length);
            Count(MeshChecks, address);
            return MeshFailures.TryGetValue(address, out string failure) ? failure : null;
        }

        public void AttachFallbacks(string font, IReadOnlyList<string> fallbacks) =>
            Attached.Add(new KeyValuePair<string, string[]>(font, fallbacks.ToArray()));

        public void ReleaseBuiltFont(string font) => Released.Add(font);

        public void Close()
        {
            CloseCalls++;
            IsOpen = false;
        }

        private static void Count(Dictionary<string, int> calls, string address) =>
            calls[address] = CountOf(calls, address) + 1;
    }
}
