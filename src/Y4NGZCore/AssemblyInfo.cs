using System.Runtime.CompilerServices;

// The shared facility/placement layer moved out of Y4NGZCompany with its
// original namespaces and accessibility intact, so the plugins that already
// consumed it keep compiling unchanged. Y4NGZ plugins are one family shipped
// together; internals stay visible to them rather than being widened to a
// public API that nothing outside the family consumes.
[assembly: InternalsVisibleTo("Y4NGZCompany")]
// #613 task 2.1 (the scheduled H7 blocker). Ship Systems' monitor-row code moved out of
// Y4NGZCompany and consumes two internal Core types it has always consumed —
// Y4NGZCompany.ShipSystems.MonitorRow.MonitorRowCeremonyMath and
// Y4NGZCompany.ShipSystems.MonitorPalette — which stopped being same-assembly the moment the
// code moved. Widening either to public would publish presentation arithmetic nothing outside
// the family consumes; the allowlist is the narrower answer and matches how the other four
// siblings are already treated.
// TASK 2.2 will extend this entry's reach, not add another: the netcode weaving needs Core's
// netcode internals visible to this same assembly.
[assembly: InternalsVisibleTo("Y4NGZShipSystems")]
// #614 task 3.1 (the second half of the scheduled H7 blocker). Monitor Takeover's presentation
// moved out of Y4NGZCompany and consumes internal Core types it has always consumed —
// Y4NGZCompany.ShipSystems.MonitorRow.MonitorRowCeremonyMath and
// Y4NGZCompany.ShipSystems.MonitorPalette among them — which stopped being same-assembly the
// moment the code moved. Same argument as the Ship Systems entry above: widening those to public
// would publish presentation arithmetic nothing outside the family consumes.
//
// Netcode internals are deliberately NOT part of what this entry has to reach, because this
// assembly has no netcode surface to weave: it declares no NetworkBehaviour and no
// [ServerRpc]/[ClientRpc], only CustomMessagingManager named messages. See the long note in
// Y4NGZMonitorTakeover.csproj for the verification.
[assembly: InternalsVisibleTo("Y4NGZMonitorTakeover")]
// #666. The terminal, store, upgrade/layout and monitor-row code moved out of
// Y4NGZShipSystems into its own assembly and consumes the same internal Core types the
// monitor-row code has always consumed (MonitorRowCeremonyMath, MonitorPalette, the
// GeneralImprovements monitor compat layer). Same argument as the two entries above. Like
// Monitor Takeover, it has no netcode surface to weave — named messages only.
[assembly: InternalsVisibleTo("Y4NGZTerminalUpgrades")]
// #702. The UI coverage modules hide vanilla HUD elements, and the only sanctioned way to do
// that is Y4NGZCompany.Experience.UITheme.HudSuppressionRegistry — the refcounted owner that
// exists precisely so two holders of the same CanvasGroup cannot duel over the restore
// snapshot (#451). It is internal to Core, so covering an element from Y4NGZUI without this
// entry would mean a private alpha snapshot: the defect the registry was written to delete.
[assembly: InternalsVisibleTo("Y4NGZUI")]
[assembly: InternalsVisibleTo("LethalCCTV")]
[assembly: InternalsVisibleTo("Y4NGZBloodFX")]
[assembly: InternalsVisibleTo("Y4NGZAtmosphere")]
