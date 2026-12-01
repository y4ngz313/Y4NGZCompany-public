# ScanRendererRegression

Last updated: 2026-11-23

Off-engine proof of the Y4NGZUI Scan renderer (#1523 S3/F2). It links the real engine-light
`ScanViewModel`, `ScanSurfaceController`, `ScanStockConcealer`, `ScanLabelClass`,
`StockScanTintGate`, `StockHudHandback`, and the Core seams they read (`HudSurfaceOwnership`,
`UiThemeState`/`UiSkin`, `HudSuppressionRegistry`, `ScanNodeLabelOverrides`). Only Unity, game
and TMP types are stubs (`Stubs.cs`); vanilla's own writes are played by `HudFixture`, and the
overlay by a fake that consumes changes like the real one.

Hairline takes effect only while a theme package is registered, so `Program` registers an
always-available stub package for it (`ThemePackageStubs.cs`) before any row runs. The H2
rows check the edges and gates behind the scan cues. The G2 rows (#1523 S10) run the
Scan prefab reader's real `ScanPrefabRules` (object cage, Hairline texts), `ScanWaveTint` (the vanilla
wave's retint) and `ScanLabelClasses.ToPrefabClass`, and the controller with the fake overlay
reporting a bound prefab view (`FakeOverlay.DrawnSlots = 16`); the prefab itself is Core's and not
linked here.

The K1 rows (#1523) run the real `ScanSweep` (the sweep reveal's hold, release, tally and clock, driven with an
explicit `now`) and the sweep, tally and distance rules of `ScanPrefabRules`; the ring and bar drawing are Core's
(HudCoreCompatibilityRegression K1-C2/K1-C3) and the overlay wiring is not linked here.

The K2 rows (#1523) run the real `ScanBestiary` (which creatures a threat tag names), `ScanPinHold`, `ScanPins` and
`ScanPinPick` (hold-to-pin's hold, lifetime, fade, capacity and pick, driven with an explicit `now`), `ScanPinTagGate`
(a tag's suppression, return grace and hide edge around its marker), `ScanSweep.Holds` and the threat and pin rules of
`ScanPrefabRules`; the brackets, pulse and pin markers are drawn by Core's Scan prefab (HudCoreCompatibilityRegression
K2-C rows), Core's pin owners are K2-P rows there, and the overlay wiring is not linked here.

The VS rows run the real controller under an Immersive package that renders Scan while the row lets it, with the
fake overlay handing its model to a model view (`FakeOverlay.ModelView`) as `ScanOverlay` hands it to the frame's scan
attachment; the view feeds the real `VisorScanFeed` into the real `VisorScanModel`. The attachment's Unity half (camera
reads, meshes, labels, the ring and the pickup line's total) is not linked here.

## Rows

| Row | Proves |
|---|---|
| S1 | The pool: 13 elements give 13 slots, slot i always mirrors `scanElements[i]` across assign/free/reassign, a 20-element HUD gets 20 slots. |
| S2 | A header, subtext or position changed after vanilla flags `Text`/`Position` next frame; an equal string in a new reference and an unchanged frame flag nothing. |
| S3 | `totalValueText` written after `UpdateScanNodes` is mirrored the same frame; visibility follows the `display` bool; the anchor follows the text position. |
| S4 | Override precedence, the colour hint, clearing, and the reader being held only while Rendered. |
| S5 | A loaded third-party scan mod (BetterItemScan, ScanTweaks) leaves the surface Yielded: root component lists unchanged, no concealer/Canvas, no registry suppression, reader, tint or overlay. |
| S5b | A hot Rendered to ThirdParty switch reveals every stock root with its original components and untouched group alphas, without stock or preset tint. |
| S5c | Auto/On/Off with ScanTweaks loaded, third-party release without tint, and Vanilla overriding On with stock restoration before one scoped preset tint. |
| S6 | A hot Rendered to Stock hand-back hides once, ends concealment before one stock tint request, applies one scoped preset tint, clears the model and re-conceals on switch back. |
| S7 | Concealment balance: one per root, old HUD revealed on rebind, independent foreign suppression preserved, ForceRestoreAll cannot reveal the scan, double Shutdown is safe, and existing components/Canvas enabled states survive. |
| S8 | `ScanLabelClasses` maps node type 2 to Scrap, 1 to Enemy, and 0 or any unknown type to Location. |
| H2-S1 | The NodeAppear edge fires once on a node's first appearance (new assignment, reuse after a free, a 20-slot pool) and never on a move, a text change or a park off screen (#1523 H2). |
| H2-S2 | The overlay's accepted-ping path (the K1 sweep and K2 pin arming, the theme slot's wave cue) plays once per accepted ping while the surface renders, and not for a refused ping, a HUD the surface does not render, Vanilla, or a known third-party scan owner (`ScanPingGate`). Hairline draws no wave of its own: vanilla's `ScanSphere` plays on vanilla's ping, retinted (G2-S3). |
| H2-S3 | The total's show edge fires once per hidden-to-shown change, and not on a count-up text change, a move or hiding. |
| H2-S4 | Vanilla stays silent: no ping, node or total reaches the overlay, and a hot switch to Vanilla hands back once. |
| G2-S1 | `ScreenBoxProjection`: a box's projected bounds, its 8 viewport corners mapped through the player screen's corners exactly as vanilla maps a node (flipCamera mirrors x), as the min and max of their extent; a box running off screen keeps its unclamped extent; no box when a corner is behind the camera, on the camera plane (z <= 0), NaN, or there is no box (#1523 S10, W1b; #2066 S3). |
| G2-S2 | Overflow: with the Scan prefab bound (16 nodes) a 20-element pool keeps slots 0..15 and the total concealed and 16..19 stock (no concealer or Canvas); a switch to an overlay drawing every slot conceals them, a switch back restores them with one concealer per drawn slot, and a hand-back reveals all. |
| G2-S3 | The wave retint: tinting writes white with each colour's own alpha (v81 `_BaseColor` keeps 0.263; `Bloom.tint`, `Vignette.color` keep 1), tinting twice writes nothing, unbinding or a theme switch restores the exact vanilla values, restoring without a tint writes nothing, a retarget restores the old wave and leaves the new one untouched, and a destroyed colour is skipped. |
| G2-S3b | The wave's bloom (#1523 S11), over stub parameters that clamp like HDRP's: the v81 tint (0.103, 0, 1) has a peak gain of 13.44, so white asks intensity log2(1 + (2^0.431 - 1) x 13.44) = 2.506, a 0..1 intensity stores 1 and the lens dirt takes the 4.68 x shortfall (352.08 -> 1647.64); an unclamped intensity reaches 2.506 with the dirt unchanged; tinting twice does not compound; unbind and retarget restore intensity, dirt and tint exactly; a destroyed intensity is skipped; a white or black tint keeps both strengths. |
| G2-S4 | The contract class: scrap (nodeType 2) -> 0, enemy (1) -> 2, utility/location (0) and unknown types -> 1. |
| G2-S5 | Hairline's total: the total reads `TOTAL $N`, and an empty or null text stays empty. |
| G2-S6 | `BoxClampAndScreenClip` (#2066 S3): a 10 px object is a 40 px box about its centre and a 2000 px one 720 px, at root heights 506.25 and 450; the clamp comes before the clip (a 2000 px box beside an edge is 720 px about its centre, then cut); the 8 px screen inset on both sides; the lane keeps the bottom at 89.0625 u above the root's bottom (a sliver above it grows back to 40 px); a box mostly or wholly past an edge or the top is a 40 px box hugging it; a corner behind the camera gives a 720 px box about the point, cut like any box. `ScreenBox`: centred, tall, wide, off-centre and flipped boxes give their min and max, a corner behind, on the camera plane or NaN, or a missing input gives none, and a box past the screen keeps its unclamped extent (810 u, not the 450 u edge). |
| G2-S7 | `MergeSameClassSameNameAboveIoU`: two boxes merge above IoU 0.6 (0.61 yes, 0.59 and 0.55 no); a merged pair holds at 0.55 and 0.51 and splits at 0.49, then needs 0.6 again; another class, another name (ordinal, so another case too) or two unscanned creatures of different vanilla names never merge; a chain whose ends overlap under 0.5 merges transitively with the union of all three boxes; the group is drawn by its lowest appear order (the lower slot on a tie); a member leaving shrinks the group, changes its version once and keeps the drawing slot; `Forget` and `Clear` drop a pair's hysteresis; a slot outside the 16-slot pool is ignored. |
| G2-S8 | `TagText`: ten values read two lines of five, highest first, with ` · 4 m` on the last and the values as the accent, the listed values sum to the inputs; five values are one line, six break after five, eleven make three lines; a negative value reads `$0`; the second line of a scrap, creature, point of interest (empty or modded subtext) and the pin, each with the distance on and off and the accent range exact; a point of interest's rich-text tags are stripped and its text kept (tags alone read as none, a `<` with no `>` stays); the header is upper-cased with the invariant culture, a 25-glyph name is 23 glyphs and `…`, a 24-glyph name stays whole, a count of 1 has no ` ×`, a count of 10 puts the tail on the space; an empty name reads `[]` (the codebase has no `[?]` convention); a name already holding brackets is wrapped, not stripped (`[TAG] axle` reads `[[TAG] AXLE]` with the tail at 12, `[axle` reads `[[AXLE]`). |
| G2-S9 | `MergeAllocatesNothing`: 600 frames of 16 boxes in four breathing clusters, groups forming and splitting by IoU (over 50 frames each way), allocate 0 bytes after two warm-up frames. |
| G2-S10 | `BoundsFilterAndJoin`: the renderer filter keeps only a mesh or skinned renderer with a mesh, enabled, active, off the radar layer and not under a canvas (each flag dropped alone fails it); the join of three boxes is their union, only the first `count` join, a NaN entry is skipped, nothing left or no size on any axis gives none, a flat box joins; nine volumes keep the eight largest (largest first, ties to the lower index, a NaN never kept, fewer than the limit keep all). |
| G2-S11 | `MergeLeavesTotal`: ten stacked scrap boxes merge into one group, yet `CountScrap` still counts all ten scrap slots (merged or not, only the slots given); the tally reads `TOTAL $467 · 10 ITEMS` with no sweep and `TOTAL $307 · 6 ITEMS` with four scrap boxes the sweep still holds back; the plain total reads `TOTAL $467` (#2066 S3). |
| G2-S12 | `ImmersiveGetsNoPrefabCalls`: `PrefabViewOf` gives no view for an attachment that draws from the model (the Immersive frame's `IScanModelView`) or for none, so it receives no prefab-view call, and returns Hairline's prefab attachment as it is. `ScanOverlay` needs Unity and Harmony, so the suite reaches this seam, not the overlay (#2066 S3). |
| G2-S13 | `MergeHoldsThroughTheHide`: `ScanBoxMerge.Absorbed` keeps each slot's last answer while the slot is not added, so a group of three whose nodes all go on one frame draws exactly one box (the representative's) on every frame of the hide; a member leaving alone stays absorbed, the representative leaving alone reads absorbed too (draws nothing) through its hide while the next member draws the group, so the pile shows one box; `Forget` clears only its slot's answer, `Clear` every one, a slot added on its own reads not absorbed at once, and a slot outside the pool reads not absorbed (#2066 S3). |
| K1-S1 | `ScanPrefabRules.SweepDelay`: a negative, NaN or zero distance waits 0, half of `SweepRange` waits half of `SweepSeconds`, at or past `SweepRange` waits `SweepSeconds`, and the delay never shrinks as the distance grows (#1523 K1). |
| K1-S2 | Stagger order: three nodes arriving in one frame (18 m, 3 m, 10 m) are all held and `TakeDue` fires them nearest first, each on the first 1/60 s frame at or past start + `SweepDelay`. |
| K1-S3 | The first arrival starts the clock: an armed sweep reads progress -1 on every frame before the first node, 0 on the arrival frame, about 0.5 at +0.3 s and -1 after `SweepSeconds`. |
| K1-S4 | Late nodes appear at once: a node whose due time has passed, or that arrives after the sweep ended, is not held or counted into the pending scrap; with no `Arm` (Sweep Reveal off) every node appears at once and no ring runs. |
| K1-S5 | An empty scan: progress stays -1 just inside `ArmWindowSeconds`, the first `Advance` past it starts the ring (progress 0, then 0.5 at +0.3 s), and a frame with no ping armed never starts one. |
| K1-S6 | Cancel and Stop: a cancelled held node never becomes due and leaves the pending scrap value and count; `Stop` releases every held node at once, disarms (a later `Advance` starts nothing) and hides the ring. |
| K1-T1 | `TallyText`: `TOTAL $412 · 6 ITEMS`, `TOTAL $17 · 1 ITEM`, `TOTAL $0 · 0 ITEMS`. |
| K1-T2 | The tally ticks to vanilla's value: vanilla 150 with three held scrap nodes (30, 50, 70 at increasing distances, in shuffled slots) reads 0, 30, 80, 150 and 0, 1, 2, 3 items, never above vanilla's total, ending on it. |
| K1-T3 | `QuotaFraction`: no quota reads 0 whatever the total, 206 of 412 reads 0.5, a total past the quota or a quota already met reads 1, a zero total reads 0. |
| K1-D1 | Distance on the tag's second line (`SecondLine`): scrap at 12 m reads `$48 · 12 m`, a creature reads `12 m`, a point of interest reads its subtext then ` · 38 m`, an empty or null subtext reads `7 m` with no separator. |
| K1-O1 | Settings off: the second line carries no distance (`$48`, `Main entrance`, empty); an unknown distance adds no suffix, even on a distance-only tag; `TotalText` reads `TOTAL $412`. |
| K2-S1 | `ScanBestiary.IsKnown` over `scannedEnemyIDs`: no creature id (-1) is known, a listed id is known, an unlisted one unknown, a listed id this scan discovered unknown until `Clear` (the next ping), a null list (no terminal) known; negative and duplicate `MarkDiscovered` ids are ignored and a full set (16) drops the oldest. `ThreatHeader` reads `UNKNOWN ENTITY` only for an unknown enemy (a null header stays null when known) (#1523 K2). |
| K2-S2 | `IsThreat` is true only for the enemy class (nodeType 1) with threat tags on; scrap and locations never, and nothing with them off. |
| K2-S3 | `ThreatPulse`: every sample in [-3, 3] s (0.01 s steps) stays within 0.7..1, t = 0 reads 1, t = 0.5 reads 0.7, t and t + 1 match within 1e-4, and NaN or infinite times read 1. |
| K2-S4 | `ScanPinHold`: armed at 10 s, held at 10.49 s does not pin, 10.5 s pins, and later frames do not (one pin per hold; over 1/60 s frames it fires once on the first frame at or past 0.5 s); letting go before 0.5 s cancels, pressing again without a ping pins nothing, a second ping restarts the clock, `Cancel` disarms, and an unarmed hold never fires. |
| K2-S5 | `ScanPinPick`: the highest value among visible, unheld scrap (an invisible, an enemy, a held and a location node with higher values are skipped), a tie keeps the first offer, nothing eligible reads -1 (also `default`), `Reset` forgets, a $0 scrap alone is still picked. |
| K2-S6 | `ScanPins`: a pin added at 0 is live at 19.999 s and not at 20 s; alpha 1 to 18 s, 0.5 at 19 s, 0 from 20 s and never rising; an ended pin stays in its slot until `Remove`; null pins nothing; out-of-range slots read inactive. |
| K2-S7 | Capacity: four pins fill four slots, a fifth replaces the oldest pinned, re-pinning a pinned node refreshes its own slot for 20 s and makes it the newest; with no free slot a released (fading) pin is replaced before an older live one, and of two released pins the one pinned longer ago goes first. |
| K2-S8 | Pickup: `Release` keeps the alpha it had, reads 0.5 half way through the 0.25 s fade and is gone at +0.25 s; a release in the last 2 s (alpha 0.5 at 19 s) ends 0.25 x 0.5 s later; a second release and a release of a free or out-of-range slot change nothing; re-pinning a released node makes it a full pin. |
| K2-S9 | `PinPlacement`: off-screen nodes right, left, above and below sit on the matching inset edge; behind the camera the direction mirrors ((0.8, 0.5, -1) is Left); dead behind, z = 0 at the centre or NaN points down; an on-screen node (corners included) keeps its point with no edge; a diagonal crosses the inset rectangle along its direction; insets clamp to 0..0.49. The pin's texts are G2-S8's. |
| K2-S10 | `ScanPinTagGate` return grace: a pin-only node suppresses its tag at 1 s; with pin-only off it stays suppressed at 1.29 s and not at 1.3 s (`PinReturnSeconds` 0.3); `TakeReturn` is false while not visible, then true once on the first visible frame; a pin-only refresh at 1.2 s extends the grace to 1.5 s; `Reset` forgets a node's marker, `Clear` every node's; nodes are independent and out-of-range nodes never read suppressed. |
| K2-S11 | `ScanPinTagGate.HidesTag`: a shown tag hides when its node is unassigned (even while held) or its marker takes over while the sweep does not hold it; not when the sweep holds a suppressed tag, the tag was dropped, it was not shown last frame, or it is assigned with no marker. |
| K2-S12 | `ScanSweep.Holds`: false before any `Schedule` and out of range; true for a slot a `Schedule` held (only that slot), false for one that appeared at once; still true before its due time, false once `TakeDue` fires, false after `Cancel` (other slots kept), still true after `Stop` (held tags stay pending), false after `Clear`. |
| K2-O1 | Settings off read wave 5 / K1: with threat tags off an enemy is no threat and an unknown enemy reads vanilla's header; with pin on hold off `ScanPinHold.Tick` does not pin a hold armed and held past 0.5 s and disarms it, so turning it back on does not pin without a new ping. |
| F2a — StockLabelHiddenAfterReactivation | Vanilla reactivation plus foreign root alpha writes cannot reveal the stock CCTV texts or boxes; the overlay alone presents the label. |
| F2b — RingsHiddenWhileOwned | Animator Circle alpha and foreign root fades cannot reveal any assigned element's rings or the stock TotalNum while Rendered. |
| F2c — StockRecolourSkippedWhileOwned | Preset tint is forbidden while concealed, allowed inside stock hand-back before the destroy flush and afterward, and forbidden for a known third-party owner. |
| F2d — ExactHandback | Hand-back and Shutdown restore exact root component references/order and retain the last foreign alpha writes; stock labels/rings render, and re-owning conceals them again. |
| F2e — CopiesStripConcealment | Active and inactive-then-activated survey copies strip copied concealment without revealing the original; an original attached while inactive remains concealed on activation. |
| F2f — SameFrameReown | Hand-back then re-own before deferred destruction leaves exactly one concealer and one disabled Canvas on every root, with only the overlay visible. |
| VS-O1 | Under Immersive with the frame's package rendering Scan, the surface renders, every pooled element and the total's branch carry one concealer, and the model view takes the shown nodes from alpha 0; the refresh that stops the frame ends the concealment and hides the overlay once in that call, and after the flush every root renders with no concealer or Canvas and the view gets no further frame. |
| VS-O2 | With two nodes drawn under Immersive, a plain mark under `ObjectScanner` and later survey copies of a concealed element render with no concealer and no Canvas, `ObjectScanner` itself carries neither, and the pooled originals stay concealed. The visor's scan has 13 slots and is fed only the 2 assigned nodes, so a mark never becomes a slot. |
| VS-O3 | After a skipped ping (before = after = idle, before unread) `Waves` stays 0, no node is fed and no ring ever shows; the earlier nodes fall to alpha 0 within `NodeFadeOut` plus 2 frames and the model is inactive and stays so past the ring's 0.6 s. A control run with an accepted ping shows the ring and keeps the model active. |
| VS-O4 | With BetterItemScan or ScanTweaks loaded from the start the surface is Yielded: the visor's scan gets no show, frame, hide or wave and runs no ring; no root, `ObjectScanner` or total branch carries a concealer or Canvas, the assigned elements and the total render, and no tint is requested. |
| VS-O5 | A scan mod loading mid-scan: in the `Resolve()` call the concealment ends, the visor's scan is hidden once and no preset tint is requested; after the flush every root renders clean, and later frames and an accepted ping never reach the visor's scan. |
| VS-Y1 | Under the same package a loaded BetterItemScan or ScanTweaks leaves the surface Yielded: no overlay call, no model-view frame, no concealment (the frame's scan is never attached). The other half of VS-Y1, ownership with the real Immersive package, lives in `HudCoreCompatibilityRegression` on purpose. |
| VS-Y2 | On frames without `UpdateScanNodes` after vanilla disables its elements, `VisorScanFeed.Feed` gives every slot node 0, the shown nodes' alpha only falls, and the model is inactive at alpha 0 within `NodeFadeOut` and a frame, with nothing back later; each node has its light (`VisorScanLights`) on every frame it draws and none after. |
| VS-P1 | 16:9 (1920 x 1080 px screen, picture 2844.4 x 1600 frame px about (1280, 720)): `VisorScanFeed.View` gives that centre and gain 0.9 on both axes, and after a ping nodes at viewport (0.95, 0.95), (0.95, 0.5) and (0.5, 0.95), 0.9 of the half diagonal, half width and half height out, first show on the step after the ring's radius reaches them; each node's light lies over its ink box carried onto a swayed glass plane, grown by `LightPad` and `LightSlack` and snapped outward to `LightSnap`; a picture with no width gives no view. |
| VS-P2 | The same at 21:9 (2560 x 1080 px, picture 3413.3 x 1440 frame px): gain 1 on both axes, aspect 2.370. The corners are px as the attachment reads them, so the HUD canvas's 900 x 450 reference does not enter. |
| VS-V1 | The labels are placed at the frame's final camera pose: with Present seeing a node at (1000, 500) and the canvas callback at (1060, 500) beside visor ink, the label keeps `InkClear` from that ink on every frame from the first, its point the final pose's. |
| VS-F1 | The scan flash under Immersive (`VisorScanFlashRows`, the real `ScanWaveTint` under the real controller with an overlay mirroring `ScanOverlay`'s wave seam): a model view takes the markers' ink #BEE5FB, a Scan prefab view white, anything else none; one bind writes the ink's RGB with each colour's stock alpha (decal 0.263, bloom and vignette 1), a 0..1 bloom intensity stores 1 (asks log2(1 + 4.68 / 1.3045) = 2.198) and the dirt takes the shortfall (352.08 -> 1263.01); later frames, a ping and the same ink again write nothing. |
| VS-F2 | From the inked flash, a switch to Vanilla, Scan Off, a scan mod loading and teardown each write the exact stock colours, intensity and dirt in the call that hands back; later frames and a ping write nothing. |
| VS-F3 | Immersive to Hairline mid-scan writes Hairline's white over the stock originals (dirt 1647.64) in the publish call, back to Immersive the visor ink with a first bind's strengths, and the hand-back after both the exact stock values. |
| VS-F4 | The HUD destroyed with its scene: its LateUpdate gives the flash back exactly; a new HUD drawing the same shared wave captures it again and inks it, and hands back exactly. A wave destroyed under the ink takes no write from a theme switch or the HUD going away, and the new HUD's own wave is inked. |
| VS-F5 | BetterItemScan or ScanTweaks owning Scan, the Vanilla theme, and Scan Off under Immersive: frames and a ping never write the flash and never show the overlay. |

S5/S5b/S5c call the production `ScanKnownOwnerRegistration.RegisterKnownOwners` with synthetic
plugin-presence probes. The shared registration table, not duplicate fixture GUIDs, selects the
owner. This checks the hand-back behaviour for both known scan owners without linking Harmony.

The fixture follows v81 `ScanObject`: inactive pooled roots with authored alpha-0.68 CanvasGroups,
`Circle/Outer` and `Circle/Inner` rings, and `Text` containing both boxes and TMP labels. The
`GlobalScanInfo` total branch has no authored group. Rows that need visible stock elements
activate them through assignment; compatibility rows may add explicit foreign components.

The stubs run a component's instance `Awake` once on active `AddComponent`, or defer it until
`SetActive(true)`. `Destroy` leaves the component discoverable and non-null until
`Object.FlushDestroyed`; `DestroyImmediate` removes it at once. `Scenario.Frame` flushes after
the controller's LateUpdate, and scenario reset flushes pending destroys. `HudFixture.Rendered`
models UI visibility through the full ancestor chain: inactive objects, enabled nonpositive-alpha
CanvasGroups and disabled Canvases prevent rendering. It is a stub visibility model, not native
Unity rendering proof.

F2a/F2b/F2d use only production APIs present on base `17eabae0`; the new-API F2 rows are isolated
in `ConcealerRows.cs` behind one registration line.


Not proved here: the Unity overlay (`ScanOverlay`, including the Scan prefab replay and the camera
projection it feeds `ScanPrefabRules`), the real wave colours and HDRP bloom parameters (`ScanWaveTargets`), Core's Scan prefab,
the Immersive frame's scan attachment (`VisorFrameScanAttachment`: its projection, meshes, labels, ring and total),
the Harmony postfixes (`ScanRenderer`), real `HUDManager` behaviour, and how any of it looks in game.

## Run

```
powershell -NoProfile -ExecutionPolicy Bypass -File tests/run-regressions.ps1 -Suite ScanRendererRegression -Configuration Debug
```

It prints `all N checks passed.` and exits nonzero on any failure. Each failure message starts with its
row id.
