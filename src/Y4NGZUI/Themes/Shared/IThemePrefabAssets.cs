using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Shared
{
    /// <summary>
    /// #1523 (S3): what a theme package reads outside itself: whether the theme bundle's prefabs pass the
    /// bind-point contract and its mesh parts the mesh content rule, a rentable source per contract key, and the
    /// canvas layer an instance goes under. <see cref="ThemeBundlePrefabAssets"/> answers from the shipped bundle;
    /// the regression suites pass a catalog over a fake bundle, so the package's own availability rule and wiring
    /// run there for real. Engine-free apart from <c>Transform</c>.
    /// </summary>
    internal interface IThemePrefabAssets
    {
        /// <summary>True when <paramref name="theme"/> supplies a complete prefab for every required key in <paramref name="keys"/> (#1523 amendment 19).</summary>
        /// <exception cref="System.ArgumentNullException"><paramref name="keys"/> is null.</exception>
        bool IsThemePrefabComplete(HudTheme theme, IReadOnlyList<string> keys);

        /// <summary>
        /// True when <paramref name="theme"/> supplies every mesh part in <paramref name="names"/> and each passes
        /// <c>ThemeMeshContent</c>; false while the bundle lacks one, as an older bundle does.
        /// </summary>
        /// <exception cref="System.ArgumentNullException"><paramref name="names"/> is null.</exception>
        bool HasMeshes(HudTheme theme, IReadOnlyList<string> names);

        /// <summary>The source a renderer rents <paramref name="theme"/>'s prefab for <paramref name="key"/> from; never null.</summary>
        IHudPrefabSource PrefabSource(HudTheme theme, string key);

        /// <summary>The canvas layer <paramref name="surface"/>'s instance goes under; null while there is none.</summary>
        Transform PrefabParent(HudSurface surface);
    }
}
