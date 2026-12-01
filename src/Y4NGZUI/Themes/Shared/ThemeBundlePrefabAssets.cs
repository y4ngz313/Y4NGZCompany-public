using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Shared
{
    /// <summary>
    /// #1523 (S3): <see cref="IThemePrefabAssets"/> at runtime: the shipped theme bundle
    /// (<see cref="UiThemeBundle"/>) and the gameplay host's prefab layer (<see cref="GameplayHudHost"/>).
    /// </summary>
    internal sealed class ThemeBundlePrefabAssets : IThemePrefabAssets
    {
        internal static readonly ThemeBundlePrefabAssets Instance = new ThemeBundlePrefabAssets();

        private ThemeBundlePrefabAssets()
        {
        }

        public bool IsThemePrefabComplete(HudTheme theme, IReadOnlyList<string> keys) => UiThemeBundle.IsThemePrefabComplete(theme, keys);

        public bool HasMeshes(HudTheme theme, IReadOnlyList<string> names) => UiThemeBundle.HasMeshes(theme, names);

        public IHudPrefabSource PrefabSource(HudTheme theme, string key) => UiThemeBundle.PrefabSource(theme, key);

        public Transform PrefabParent(HudSurface surface) => GameplayHudHost.PrefabParent(surface);
    }
}
