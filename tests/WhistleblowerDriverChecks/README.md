# Whistleblower driver checks

Run `tests/run-regressions.ps1 -Suite WhistleblowerDriverChecks -IncludeExternal`, or
`tests/WhistleblowerDriverChecks/run.ps1` directly. It needs Unity 2022.3.9f1 (the bundle's editor) with a
graphics device and the ignored `runtime-assets/y4ngz-whistleblower.bundle` (#1702 S14). It never deploys.

`run.ps1` accepts `-UnityEditor`, `-ProjectDirectory`, `-BundlePath`, `-EvidenceDirectory` and
`-TimeoutMinutes` (20). The project defaults to `<artifacts root>\scratch\whistleblower-driver-checks` and the
evidence to `<artifacts root>\evidence\whistleblower-driver`; a path inside the worktree is refused. Each run
copies the production `WhistleblowerAnimationDriver.cs`, `WhistleblowerVisualAssets.cs`,
`WhistleblowerVanillaRigAssets.cs` and `WhistleblowerFugitivePolicy.cs` with `FixtureStubs.cs` (the
`ContractsBootstrap.Log` stand-in) into `Assets/Production`, and nothing else from the plugin. A driver that
still reads `ContractAssetLoader` does not compile, and the run fails with `FAIL COMPILE`.

The fixture enters play mode without a domain reload (as V6's `WhistleblowerVanillaRigReview`) and writes
`results.txt`, `unity.log`, `fidelity-summary.json`, `frames/WhistleblowerVanilla_<Clip>_driver.png` and the contact
sheets `frames/knockdown/kd_<index>_<ms>.png` and `frames/death-getup/dg_<index>_<ms>.png`. The run
passes only when Unity exits 0 and `results.txt` ends with `WhistleblowerDriverChecks PASS`.

- R1: the bundle's SHA-256 equals its tracked `.sha256` record and `review-poses.json`'s `bundleSha256`.
- R2: `WhistleblowerVisualAssets.Load` accepts the bundle without a warning; the prefab, humanoid avatar and 12
  clips (humanoid, not legacy, documented length and loop) are the documented ones.
- R3: the real driver on the prefab at root scale 1.576 binds all 13 states (`STATES BOUND 13/13`) to the
  fixture's own address table.
- R4: per-frame movement in every mode selects Idle, Guard, Walk or Run as documented, including the last stand:
  1.6 m/s sideways to the right or to the left selects Guard and 1.6 m/s forward selects Walk.
- R5: each action reaches its slot; punch, stumble, evade and knockdown timings; the live Fall, Crawl, GetUp
  chain on schedule; a death halfway through the fall runs the Fall slot's reversed GetUp on to its first frame,
  parks there with no Die clip showing, and lies within 2 cm of that frame posed on a rig without the driver.
- R6: footsteps per Walk and Sprint cycle at the playback speed the driver actually runs.
- R7: Walk and Sprint stance-foot speed at player size (`STRIDE Walk=... Sprint=...`) against
  `WalkReferenceSpeed` and `RunReferenceSpeed` (±10%).
- R8: the 12 bound clips land on V6's source key-bone poses (`review-poses.json`, a copy of V6's report) at
  root scale 1.576 within V6's classes (body 1.5 cm, elbows/knees 8 cm, toes/heels 3 cm) and miss them at root
  scale 1 (`FIDELITY RESULT PASS`).
- R9: seven grabs rendered while the real driver plays each custom clip. HDRP/Lit cannot render in this
  built-in project, so the grabs alone swap each material to `Standard` with its `_BaseColorMap`.
- R10: knockdown and hit continuity. The rig stands at the registry scale facing +Z, subscribed to `RootDisplacement` as the
  server AI is (the root follows the hip travel), and warms up for 1.0 s in Cornered, stopped. `ApplyAction(KnockdownFront)`
  starts the chain and the AI's feed runs every frame: stopped, except 0.72 m/s straight backward to the driver alone
  during the crawl step. A hit rig takes `HeadHit`, `BodyHit` and `RibHit` at 2.5 s, 4.3 s and 6.4 s; a twin beside it
  takes none. Both run on a fixed game clock of 1.001/60 s per frame (`Time.captureDeltaTime`, one player-loop frame
  per step; the frame after the first action lasts half a frame, and the 0.1% stretch makes a step that lasts a whole
  number of frames end on the frame its length reaches rather than where float rounding of the absolute game time
  puts it, so every run plays the same frames) and are sampled every 6 frames from -0.3 s to the knockdown length
  plus 0.7 s: 12 bones (Head, Neck, Chest, Hips, both upper
  and lower legs, feet and hands; the avatar leaves the Neck unmapped, so the joint under the Head stands in) in
  the start frame and in the root's frame, with the active action state, the root mixer's action weight and the
  GetUp slot's clip time. SPIKE: no bone is ever more than 0.25 m from the midpoint of its two neighbouring samples,
  except in the GetUp step after its 0.4 s cross-fade, where the clip's own knee drop scores about that: there the
  limit is the GetUp clip alone, posed at the same clip times on a rig without the driver, plus 0.01 m when that is
  above 0.25 m. HEAD: a camera 2 m in front at 0.92
  of the standing head height, looking at 0.45 of it, always sees the head: the ray to the head (less its last 0.10 m)
  stays clear of the Hips-Neck segment by 0.085 and of each upper-lower leg segment by 0.04 of the standing head height,
  and the head stays at least 0.05 m above the floor. HOLD: in every 1.0 s window of samples inside the knockdown, some
  bone moves at least 0.03 m from its place in the window's first sample (root frame). TWIN: no bone is more than 0.01 m
  from the twin's. Each row prints the worst five samples with time and state, and the hit rig is rendered from the
  attacker camera (70 degrees vertical field of view) at every sample into `frames/knockdown/`. A third rig, stopped
  in Cornered, takes `HeadHit`, `BodyHit` and `RibHit` 0.2 s apart (each restarts the Hurt slot), a fourth takes
  the `HeadHit` alone, and a fifth takes the burst and `KnockdownFront` in the frame of the last hit, after it, as the
  AI orders them; all three are sampled the same way from 0.3 s before the first hit to 1.2 s after the last. The
  burst's SPIKE and the burst-into-knockdown's SPIKE may reach the single hit's SPIKE plus 0.01 m when that is above
  0.25 m (a hit from the guard already moves that fast), and on every frame the burst's root mixer action weight is
  above 0.01 its action mixer's input weights sum to at least 0.99. WRAP, on all three: on every frame the Hurt
  slot's clip phase (its playable time modulo the looping clip's 0.55 s) never falls from one frame to the next
  while both frames show the slot's effective weight (action-layer weight times its action-mixer weight) above 0.01;
  a hit that starts the slot from weight 0 plays it from its first frame and is no wrap.
- R11: death continuity. `ApplyAction(Death)` with the dead flag set lands halfway through the fall, halfway through
  the crawl, 0.9 s into the get-up and 0.2 s before the chain ends (from `CrawlStartTime`, `CrawlEndTime` and
  `KnockdownDuration`) on rigs running R10's feed without hits; the last case must land in the get-up's fade-out, with
  the action weight strictly between 0.01 and 0.99. A fifth rig runs at 6 m/s in Escape (Run) and dies standing at
  0 s; a twin beside it runs on. A sixth, stopped in Cornered, takes a `HeadHit` and dies 0.45 s later, near the end
  of the Hurt clip; a twin beside it takes the hit and lives. Each is sampled every 0.1 s from 0.3 s before to 2.5 s
  after the death (each twin over its case's frames). SPIKE as in R10, the death from Run against its twin as the
  burst against its single hit; PARK: over the last 0.5 s no bone moves more than 0.01 m; the knockdown cases add
  RISE: the head never climbs more than 0.10 m above its height at the death sample; the late flinch adds R10's WRAP.
  The late flinch's SPIKE is printed beside its twin's plus 0.01 m and not judged: the Hurt clip's end pose, held
  under the death's cross-fade, bends the hand's path by about that margin. Each case prints its state sequence and
  the action weight before the death, and the 0.9 s get-up case is rendered at every sample into
  `frames/death-getup/`.

The grabs are pose evidence with a substitute shader, not the in-game look. The suite does not cover the
enemy AI, networking, late join, round reset or in-game lighting; those stay playtest items.
