using System.Runtime.CompilerServices;

// Y4NGZ plugins are one family shipped together: Core's internals stay visible to them rather
// than being widened to a public API that nothing outside the family consumes. Contracted uses
// the shared facility and placement layer, which keeps its Y4NGZCompany.* namespaces here.
[assembly: InternalsVisibleTo("Y4NGZCompany")]
// Ship Systems uses family-only Core internals. Keep that access scoped to the sibling assembly
// instead of widening those APIs to public.
[assembly: InternalsVisibleTo("Y4NGZShipSystems")]
// Monitor Takeover uses Core internals for the monitor wall (MonitorWallLookup, the
// GeneralImprovements screen helpers, MonitorPalette), its offscreen camera rigs
// (CameraRenderProfile, OffscreenRigParking), HUD hiding (HudSuppressionRegistry), save and
// config files (SaveFiles, ConfigValuesFile, Y4NGZCompanyPaths), the plugin host base
// (PluginHost), loaded-bundle lookup (PluginAssets.FindLoadedBundle) and the split-assembly
// report (SplitAssemblyDiagnostics). Same argument as the Ship Systems entry above: widening
// those to public would publish helpers nothing outside the family consumes.
//
// Netcode internals are not part of what this entry has to reach: Monitor Takeover has no
// netcode surface to weave. It declares no NetworkBehaviour and no [ServerRpc]/[ClientRpc],
// only CustomMessagingManager named messages; see the note in Y4NGZMonitorTakeover.csproj.
[assembly: InternalsVisibleTo("Y4NGZMonitorTakeover")]
// The UI coverage modules hide vanilla HUD elements, and the only sanctioned way to do that is
// Y4NGZCompany.Experience.UITheme.HudSuppressionRegistry, the refcounted owner that keeps two
// holders of the same CanvasGroup from fighting over the restore snapshot. It is internal to
// Core, so covering an element from Y4NGZUI without this entry would need a private alpha
// snapshot, which the registry exists to prevent.
[assembly: InternalsVisibleTo("Y4NGZUI")]
[assembly: InternalsVisibleTo("LethalCCTV")]
[assembly: InternalsVisibleTo("Y4NGZBloodFX")]
