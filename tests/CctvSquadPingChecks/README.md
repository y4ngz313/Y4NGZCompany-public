# CCTV squad ping checks

Run `tests/run-regressions.ps1 -Suite CctvSquadPingChecks -IncludeExternal`.
Build the candidate `LethalCCTV.dll` and `Y4NGZCore.dll` in Debug first.
The check needs Unity 2022.3, a graphics device, installed game/BepInEx dependencies,
and the outline halo (`runtime-assets/y4ngz-outlinehalo.lethalbundle`) and night-vision
bundles. It never deploys.

One HDRP 14.0.8 project is reused under the worktree's external artifacts root.
`run.ps1 -Check Logic|Native|All` selects the checks. Inputs are hashed in
`inputs.sha256`; logs and baked/raw screenshots remain beside the fixture.

- The logic unit compiles production ping, target-path, outline and Core profile
  sources against small game/network stubs. It covers host rejection, occlusion,
  target identity, expiry, counted lease restoration and Feed immutability. Nothing
  renders there, so the halo's pop-in, hold, fade, resume and reset, its colours and
  the beacon's halo are checked through what decides the draw (marker opacity and
  each effect's drawable targets). Shared fades are checked the same way: a squad
  ping during a CCTV fade resumes, a CCTV request moving to another feed starts
  over, the feed going off leaves a shared squad fade running, and an inactive
  root gets no halo.
- The native unit loads the built candidate DLLs. Real cameras render a lit,
  textured background through `QuadMonitor`, `NightVisionBaker` and the feed
  overlay. After each source-rendered frame, the held display is measured outside
  rendering from ping activation through expiry, including the first two frames.
  This rejects outlines visible only inside a camera callback and overwritten
  before consumers see them. Background luminance must remain within 10% of
  baseline. Separate halo checks count red near-band pixels (at least a quarter
  of the target's near ring in half the ping frames, none before the ping or
  after the fade) and take a held midpoint capture.
  Both baked and missing-bake-bundle paths run.
  The room disables inherited sky lighting. Baseline preparation waits for
  completed source-render time so editor startup stalls cannot count as AGC
  settling. The raw cold-first-ping case runs before that warm-up.
- Under Lawson's 2026-09-27 timing approval, the guard checks the first two newly
  rendered CCTV images, with asynchronous GPU completion. It does not force extra
  production renders or promise a two-Unity-frame deadline. The fixture checks
  sample association and once-only revocation logging, and reports the actual
  game-frame and monotonic wall-time delay.
- A separate overlap case queues two real healthy-image GPU readbacks, then
  starts a blacking replacement lease before either completes. Two bursts of
  four test-owned renders outside the performance window exercise this ordering
  without changing production cadence. The newer lease must capture and judge
  its own images; older captures must keep their original lease association.
  After the first burst completes, the repeated four-request peak must reuse
  every capture, meter, callback and luminance buffer from that first burst.
- Real registry boundaries cover inactive bootstrap objects, mod items skipping
  base `Start`, duplicate spawn, despawn without destruction, respawn, nested
  independent network ownership and destroyed-object pruning.
- A five-second focused/pinging window records actual `Tick`, scheduler `Pump`,
  ping preparation and combined timings. Camera callbacks independently enforce
  at most one manual render per Unity frame.
- A separate contention window runs all three fixed production render callbacks.
  It checks fairness, cadence, the 30 Hz dirty cap, duplicate `Pump` calls and
  cancellation using actual camera-render events.

The fixture supplies scene stand-ins, purchase/focus state, fresh default config
and font-less TMP settings. A no-override subclass supplies the real game's
`ScanNodeProperties` to Unity's editor; the actual CCTV camera `Start` still
discovers and configures it. The fixture does not run the game loader or a
multiplayer session. It does not measure live text glyph cost or prove the live
Tick/FPS goal.
Live acceptance still covers transport, late join, round reset, actual NGO spawn
hooks, modded targets, CullFactory and Upgrades coexistence.
