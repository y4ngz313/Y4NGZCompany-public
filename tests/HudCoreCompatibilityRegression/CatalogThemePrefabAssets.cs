using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Shared;

// #1523 (S3): what the real HairlineThemePackage reads outside itself, in this headless project: availability
// from a catalog over a fake bundle, one stub prefab source per contract key and one canvas for every instance.
internal sealed class CatalogThemePrefabAssets : IThemePrefabAssets
{
    private readonly UiThemeAssetCatalog<string, string, string, string> _catalog;
    private readonly Dictionary<string, StubPrefabSource> _sources = new Dictionary<string, StubPrefabSource>(StringComparer.Ordinal);

    internal CatalogThemePrefabAssets(UiThemeAssetCatalog<string, string, string, string> catalog)
    {
        _catalog = catalog;
    }

    // The layer every instance goes under; null keeps every surface vanilla.
    internal Transform Canvas { get; set; }

    // The source the package rents key from; it rents a null prefab until a row sets one.
    internal StubPrefabSource Source(string key)
    {
        if (!_sources.TryGetValue(key, out StubPrefabSource source))
        {
            source = new StubPrefabSource(null);
            _sources.Add(key, source);
        }
        return source;
    }

    public bool IsThemePrefabComplete(HudTheme theme, IReadOnlyList<string> keys) => _catalog.IsThemePrefabComplete(theme, keys);

    public bool HasMeshes(HudTheme theme, IReadOnlyList<string> names) => _catalog.HasMeshes(theme, names);

    public IHudPrefabSource PrefabSource(HudTheme theme, string key) => Source(key);

    public Transform PrefabParent(HudSurface surface) => Canvas;
}
