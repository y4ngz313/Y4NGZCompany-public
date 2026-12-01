using System;
using System.Collections.Generic;
using System.Linq;
using UiThemeBundleRegression;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Hairline;
using VitalsPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.VitalsPath;

// #1523 S3 (acceptance 3): a saved Hairline over the real bundle catalog, the real HairlineThemePackage
// (its availability rule reads that catalog), the real package registry and the real fallback notice.
// Every message starts with its row id (S3-Fn:) so a failure names its row.
internal static class HudThemeFallbackRows
{
    private const string BundlePath = "C:/profile/BepInEx/plugins/Y4NGZUI/y4ngz-ui-themes.bundle";
    private const string Root = "assets/y4ngzui/themes/";
    private const string FallbackLine = "HUD Theme Hairline unavailable (theme bundle prefabs incomplete); using Vanilla";

    internal static void Run(Action<bool, string> check)
    {
        IncompletePrefabsFallBackToVanillaWithOneLogLine(check);
        CompletePrefabsMakeHairlineAvailableWithoutALogLine(check);
    }

    private static void IncompletePrefabsFallBackToVanillaWithOneLogLine(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        var warnings = new List<string>();
        var catalog = LoadHairline(warnings, (key, snapshot) =>
        {
            if (key == HudPrefabContract.Vitals)
                snapshot.Nodes.RemoveAll(node => node.Path == VitalsPath.HpTick);
        });
        var lines = new List<string>();
        var notice = new HudThemeFallbackNotice(lines.Add);

        // UiPlugin.Awake order: BindConfig publishes the saved theme, the package registers, the notice installs.
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        var package = new HairlineThemePackage(new CatalogThemePrefabAssets(catalog));
        HudThemePackages.Register(package);
        notice.Observe();
        check(!package.IsAvailable && !HudThemePackages.IsAvailable(HudTheme.Hairline)
            && UiThemeState.CurrentHudTheme == HudTheme.Vanilla && UiThemeState.RequestedHudTheme == HudTheme.Hairline,
            "S3-F1: Hairline with a Vitals prefab missing HpTick must be unavailable and draw Vanilla, keeping the saved request.");
        check(lines.Count == 1 && lines[0] == FallbackLine,
            $"S3-F1: the fallback must log exactly one line '{FallbackLine}', got [{string.Join(" | ", lines)}].");
        check(warnings.Count(warning => warning.Contains("HpTick")) == 1,
            $"S3-F1: the catalog must name the missing bind point once, got [{string.Join(" | ", warnings)}].");

        // Further registry changes and setting edits while still falling back say nothing new.
        HudThemePackages.Refresh();
        notice.Observe();
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        notice.Observe();
        check(lines.Count == 1,
            $"S3-F1: re-resolving a fallback already reported must not log again, got {lines.Count} line(s).");

        // Choosing Vanilla ends the fallback; choosing Hairline again is a new transition and logs once more.
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        notice.Observe();
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        notice.Observe();
        notice.Observe();
        check(lines.Count == 2 && lines[1] == FallbackLine,
            $"S3-F1: each new transition into the fallback must log once, got [{string.Join(" | ", lines)}].");
        HudThemePackages.Unregister(package);

        EveryContractKeyGatesHairlineInLockstep(check);
    }

    // #1523 W0b: Hairline's required prefab keys must stay in lockstep with the contract's keys, so a prefab added to
    // the contract can never ship without gating the theme. Each key is omitted and breached in turn on an otherwise complete bundle.

    private static void EveryContractKeyGatesHairlineInLockstep(Action<bool, string> check)
    {
        var contractKeys = new HashSet<string>(HudPrefabContract.Keys);
        var requiredKeys = new HashSet<string>(HairlineThemePackage.RequiredPrefabKeys);
        check(requiredKeys.SetEquals(contractKeys),
            $"S3-F1: Hairline's required prefab keys must equal all contract keys, required [{string.Join(", ", requiredKeys)}] contract [{string.Join(", ", contractKeys)}].");

        foreach (string key in HudPrefabContract.Keys)
        {
            HudThemeContractRows.Reset();
            var missingLines = new List<string>();
            var missingNotice = new HudThemeFallbackNotice(missingLines.Add);
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            var missing = new HairlineThemePackage(new CatalogThemePrefabAssets(
                LoadHairline(new List<string>(), null, HudPrefabContract.Keys.Where(candidate => candidate != key))));
            HudThemePackages.Register(missing);
            missingNotice.Observe();
            check(!missing.IsAvailable && !HudThemePackages.IsAvailable(HudTheme.Hairline)
                && UiThemeState.CurrentHudTheme == HudTheme.Vanilla && UiThemeState.RequestedHudTheme == HudTheme.Hairline,
                $"S3-F1: a bundle without the {key} prefab must make Hairline unavailable and draw Vanilla, keeping the saved request.");
            check(missingLines.Count == 1 && missingLines[0] == FallbackLine,
                $"S3-F1: the missing {key} prefab must log exactly one line '{FallbackLine}', got [{string.Join(" | ", missingLines)}].");
            HudThemePackages.Unregister(missing);

            HudPrefabBindPoint required = HudPrefabContract.BindPoints(key).FirstOrDefault(point => !point.Optional && point.Path != string.Empty);
            check(required != null,
                $"S3-F1: the {key} contract must list a required non-root bind point to breach.");
            if (required == null)
                continue;

            HudThemeContractRows.Reset();
            var warnings = new List<string>();
            var catalog = LoadHairline(warnings, (snapshotKey, snapshot) =>
            {
                if (snapshotKey == key)
                    snapshot.Nodes.RemoveAll(node => node.Path == required.Path);
            });
            var lines = new List<string>();
            var notice = new HudThemeFallbackNotice(lines.Add);
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            var package = new HairlineThemePackage(new CatalogThemePrefabAssets(catalog));
            HudThemePackages.Register(package);
            notice.Observe();
            check(!package.IsAvailable && !HudThemePackages.IsAvailable(HudTheme.Hairline)
                && UiThemeState.CurrentHudTheme == HudTheme.Vanilla && UiThemeState.RequestedHudTheme == HudTheme.Hairline,
                $"S3-F1: Hairline with the {key} prefab missing {required.Path} must be unavailable and draw Vanilla, keeping the saved request.");
            check(lines.Count == 1 && lines[0] == FallbackLine,
                $"S3-F1: the {key} breach must log exactly one line '{FallbackLine}', got [{string.Join(" | ", lines)}].");
            HudThemePackages.Unregister(package);
        }

        // Control: with no prefab breached the same bundle keeps Hairline available and effective, with no fallback line.
        HudThemeContractRows.Reset();
        var intactLines = new List<string>();
        var intactNotice = new HudThemeFallbackNotice(intactLines.Add);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        var intact = new HairlineThemePackage(new CatalogThemePrefabAssets(LoadHairline(new List<string>(), null)));
        HudThemePackages.Register(intact);
        intactNotice.Observe();
        check(intact.IsAvailable && UiThemeState.CurrentHudTheme == HudTheme.Hairline && intactLines.Count == 0,
            "S3-F1: the complete bundle must keep Hairline available with no fallback line, so each breach above is what gated the theme.");
        HudThemePackages.Unregister(intact);
    }

    private static void CompletePrefabsMakeHairlineAvailableWithoutALogLine(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        var warnings = new List<string>();
        var catalog = LoadHairline(warnings, null);
        var lines = new List<string>();
        var notice = new HudThemeFallbackNotice(lines.Add);

        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        var package = new HairlineThemePackage(new CatalogThemePrefabAssets(catalog));
        HudThemePackages.Register(package);
        notice.Observe();
        check(package.IsAvailable && HudThemePackages.IsAvailable(HudTheme.Hairline)
            && UiThemeState.CurrentHudTheme == HudTheme.Hairline && lines.Count == 0 && warnings.Count == 0,
            $"S3-F2: all complete contract prefabs must make Hairline available and effective with no fallback line, got [{string.Join(" | ", lines.Concat(warnings))}].");

        // The bundle going away mid-session is a transition into the fallback: one line on the next resolve.
        catalog.Unload();
        HudThemePackages.Refresh();
        notice.Observe();
        notice.Observe();
        check(UiThemeState.CurrentHudTheme == HudTheme.Vanilla && lines.Count == 1 && lines[0] == FallbackLine,
            $"S3-F2: losing the prefabs must fall back to Vanilla with one line, got [{string.Join(" | ", lines)}].");
        HudThemePackages.Unregister(package);
    }

    /// <summary>
    /// A catalog over a fake bundle holding Hairline's static font and one prefab per contract key (or per key in
    /// <paramref name="keys"/>), each complete unless <paramref name="breach"/> edits it.
    /// </summary>
    internal static UiThemeAssetCatalog<string, string, string, string> LoadHairline(List<string> warnings, Action<string, HudPrefabSnapshot> breach,
        IEnumerable<string> keys = null)
    {
        var source = new FakeThemeSource();
        string manifest = Line("font-static", Root + "hairline/fonts/hairlineface sdf.asset");
        foreach (string key in keys ?? HudPrefabContract.Keys)
        {
            string address = Root + "hairline/prefabs/" + key.ToLowerInvariant() + ".prefab";
            HudPrefabSnapshot snapshot = CompleteSnapshot(key);
            breach?.Invoke(key, snapshot);
            source.Prefabs[address] = snapshot;
            manifest += Line("prefab", address);
        }

        source.Manifest = manifest;
        var catalog = new UiThemeAssetCatalog<string, string, string, string>(warnings.Add, null);
        catalog.Load(BundlePath, path => path == BundlePath, path =>
        {
            source.IsOpen = true;
            return source;
        });
        return catalog;
    }

    /// <summary>A snapshot that satisfies every rule for <paramref name="key"/>, built from the contract's own bind points.</summary>
    private static HudPrefabSnapshot CompleteSnapshot(string key)
    {
        var snapshot = new HudPrefabSnapshot { HasAnimator = true, HasController = true, Parameters = new List<HudPrefabParameter>() };
        foreach (HudPrefabBindPoint bindPoint in HudPrefabContract.BindPoints(key))
        {
            var node = new HudPrefabNode(bindPoint.Path) { FillMethod = bindPoint.FillMethod, FillOrigin = bindPoint.FillOrigin };
            node.Components.AddRange(bindPoint.Components);
            if (bindPoint.Path == string.Empty)
                node.Components.Add("UnityEngine.Animator");
            if (bindPoint.Components.Contains("TMPro.TextMeshProUGUI"))
                node.FontName = "IBMPlexMono-Light SDF";
            if (bindPoint.RequiresIgnoreLayout)
                node.IgnoreLayout = true;
            if (bindPoint.RequiresIgnoreParentGroups)
                node.IgnoreParentGroups = true;
            snapshot.Nodes.Add(node);
        }

        foreach (HudPrefabParameter parameter in HudPrefabContract.RequiredParameters(key))
            snapshot.Parameters.Add(new HudPrefabParameter(parameter.Name, parameter.Type));

        // Each pooled root's Animator is listed in its bind point row; give it a controller with its own parameter list.
        foreach (HudPrefabPooledRoot pooledRoot in HudPrefabContract.PooledRoots(key))
        {
            HudPrefabNode node = snapshot.Find(pooledRoot.Path);
            node.HasController = true;
            node.Parameters = new List<HudPrefabParameter>();
            foreach (HudPrefabParameter parameter in pooledRoot.Parameters)
                node.Parameters.Add(new HudPrefabParameter(parameter.Name, parameter.Type));
        }

        return snapshot;
    }

    private static string Line(string kind, string address) => $"hairline\t{kind}\t{address}\n";
}
