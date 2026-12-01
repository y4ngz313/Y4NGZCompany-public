# ArtifactRetentionChecks

Pure PowerShell suite for #1342 (artifact retention). Run it with
`tests/run-regressions.ps1 -Suite ArtifactRetentionChecks -Configuration Debug` or
`powershell -NoProfile -ExecutionPolicy Bypass -File tests/ArtifactRetentionChecks/run.ps1`.
No Unity, git fixture or network is needed; the A4 and A5 rows read this machine's Orca list
and canonical `git worktree list` for liveness, and touch nothing outside the fixture.
It drives `.agents/scripts/clean-artifacts.ps1` and `.agents/scripts/sweep-orphan-artifacts.ps1`
as a session does (each in its own `powershell -File` process), so the class rules and the D4
whitelist in `.agents/scripts/artifact-rules.ps1` are exercised end to end. The F rows dot-source
`.agents/scripts/fixture-lock.ps1` into the suite process and hold the competing lock from a hidden
`powershell -EncodedCommand` process that each row using one kills in `finally`.

## Fixture

Everything lives under `<own artifacts folder>\retention-check-<guid>` (the folder
`artifacts-root.ps1` prints for this checkout) and is deleted in `finally`. Nothing is written
inside the worktree, and no row runs `-Apply` on anything but that fixture.

## Rows

- **A1** One directory or file per D3 class (Unity caches, export trees, build output, archives,
  fixture project copies, a 150-PNG directory with an `.mp4` beside it), one file per D4 whitelist
  rule inside a deleted class directory, files that must not be retained (a `.json` over 2 MB, an
  `.mp4` over 50 MB, files under `src\` and under a Unity `Library\`), a Unity project with a
  `.lock`, a 150-PNG directory without a video, a Unity project whose `Assets\Models\Head` matches
  `head*`, and a `.git\refs\heads`. Report mode deletes nothing and ends with the
  `Would free about` line; `-Root <fixture> -Apply` removes every class path, moves each whitelist
  file to `<fixture>\_retained\<rel>`, keeps the locked project, the bare frames, the Unity sources
  and `.git`, and ends with the `Freed about` line. A missing whitelist file is named by its rule.
- **A3** `-Root <x>\basered -Apply` deletes the export whole and retains to `<x>\_retained\basered\...`
  (files under `src\` are not retained). A differing `summary.txt` already in `_retained` stays and
  the new one lands beside it as `summary~<yyyyMMdd-HHmmss>.txt`; an identical `same.md` is kept once.
- **R1** The report-only loose-candidate lines: a lone 3 MB PNG, a 51 MB `.mp4` and
  `deploy\x-backup-1` (newest file 20 days old) are counted as `loose png` 1 file, `loose mp4` 1 file
  and `deploy backup` 1 folder; a 3 MB PNG among 100 other PNGs, a 3 MB PNG inside `basered` (a deleted
  class) and a fresh `deploy\y-backup-2` are not. Report mode and `-Apply` print the same counts, both
  leave every counted file in place (`-Apply` still deletes `basered`), and each run ends with its
  `Would free about` / `Freed about` line.
- **L1** `logs\basered\head\unity.log`, `logs\mutexport\m1\unity.log` and `logs\a.tar` survive
  `-Apply` on the parent, on `logs\basered` and on `logs`; a Unity project's `Logs` cache beside them
  is deleted.
- **S1** `-Root <proj>\Library -Apply` leaves `Library` alone when `<proj>\.lock` exists.
- **S3** A `.lock` nested in `baseline\abc12345\run\` (a non-Unity class directory) keeps that
  class directory from `clean-artifacts -Apply` (an unlocked `mutexport` beside it is deleted) and
  keeps its cold orphan folder from `sweep-orphan-artifacts -Apply`; both report the lock.
- **C1** Coordinator limit, with a fake Orca JSON (`-OrcaWorktreeJson`) and the test-only
  `Y4NGZ_FOLDER_LIMIT_BYTES=1000` (coordinator limit three times it) in report mode: a folder whose
  entry has `childWorktreeIds`, or is another entry's `parentWorktreeId`, is a coordinator and gets
  the larger limit (`(limit … GB, coordinator folder)` once over it); a child's folder gets the plain
  limit; with an unreadable Orca JSON every folder gets the plain limit and the line says so. The
  sweep `-Json` marks `coordinator` true for both coordinators and false for the child.
- **S2** A root that is a junction, or lies under one, is refused (exit 1) and the target keeps its
  files. Skipped with a printed reason when `mklink /J` is unavailable.
- **A5** With `Y4NGZ_ARTIFACTS_ROOT` pointed at the fixture, `-Apply` is refused for a root outside a
  `Y4NGZ*` repo folder and for a root inside a warm orphan folder.
- **A4** `-Apply` is refused (exit 1) for a root outside the artifacts tree and for a folder of
  another live worktree without `-IncludeLive`; both paths do not exist.
- **A2** A fake artifacts root (`-ArtifactsRoot`), workspaces root and Orca JSON with
  `-NoGitWorktrees`: `-Json -Apply` is refused; the `-Json` states are own, live (workspaces
  directory), live (Orca displayName), orphan warm, two orphans cold (one named `release`) and
  protected (`_fixtures`); `_retained` is never listed; `liveSetComplete` is true with no
  `liveSetReasons`. With an unreadable Orca JSON, `-Json` reports `liveSetComplete: false` and the
  reason, and `-Apply` is refused. `-Apply` deletes only the cold orphans. Their whitelisted files
  outside class directories and source roots (`logs\x\results.txt`, `release\summary.txt`,
  `docs\notes.md`, `export-abc\artifacts\run\results.txt`, and the folder named `release`) are
  retained; files under an excluded segment of a class directory (`basered\src\a.json`,
  `proj-a\Library\b.json`) or of a source root (`export-abc\src\a.json`, `export-abc\docs\x.md`,
  `rig\Assets\InteriorTiles\t.json`, `rig\ProjectSettings\ProjectVersion.txt`) are not. An earlier
  `_retained\<Repo>\cold-orphan\notes.md` stays and the new copy lands beside it.
- **F1** With the lock held by another process, `Enter-FixtureLock -TimeoutMinutes 0` throws within
  5 s with the plain `is in use by PID <holder>` message (no `after waiting` suffix) and prints nothing.
- **F2** The holder releases after 5 s; `-TimeoutMinutes (20/60) -PollSeconds 1` prints only
  `waiting for fixture <path>: held by PID <holder> ...; <m> min left` lines, then returns with the
  `.lock` record naming this process and the stream in `$global:Y4NGZFixtureLocks`;
  `Exit-FixtureLock` removes the `.lock`.
- **F3** The holder never releases; `-TimeoutMinutes (10/60) -PollSeconds 1` throws after about 10 s
  with `(gave up after waiting 0.17 min)` appended to the in-use message.
- **F4** An unheld `.lock` whose JSON record names an exited pid is deleted with one
  `removed stale fixture lock` line and `-TimeoutMinutes 0` takes the lock for this process.
- **F5** `[IO.File]::Delete` on a `.lock` held by a live process fails and the file stays.
- **F6** A live holder whose own record names an exited pid is not stale: `-TimeoutMinutes 0` refuses
  it naming that pid, prints no `removed stale` line, and the `.lock` and holder survive.
- **F7** A `.lock` that is a directory makes `-TimeoutMinutes (20/60) -PollSeconds 1` throw within
  5 s with the open error, not the `in use by PID` message, and with no `waiting for fixture` line.
- **F8** A second `Enter-FixtureLock` on a lock this process holds throws within 5 s with
  `already held by this process (PID <pid>); call Exit-FixtureLock first`, without waiting.
- **F9** A `-Path` that is an existing file (so the fixture folder cannot be created) makes
  `-TimeoutMinutes (20/60) -PollSeconds 1` throw within 5 s with `cannot be created` and no
  `waiting for fixture` line.

## Evidence logs directories

A directory named `logs` (any case) that is not a Unity project's `Logs` cache holds logs a session
kept on purpose (`$A\logs\basered\head\unity.log`). `clean-artifacts.ps1` never classifies anything
inside it and never deletes it, whether the root is above it, the directory itself or inside it.
The orphan sweep still deletes a cold orphan whole, keeping the whitelisted files.

## Retention exclusion

A file is not retained when a directory between a reference directory and the file, or the
reference directory itself, is named `Library`, `Temp`, `Logs`, `obj`, `bin`, `.vs`,
`PackageCache`, `node_modules`, `Assets`, `Packages`, `ProjectSettings`, `src`, `tests`, `docs`,
`release`, `.claude`, `.agents`, `.omp` or `.github` (case-sensitive). The reference directory is a
deleted class directory and, in the orphan sweep, also a source root's child: a source root is a
Unity project (`Assets` and `ProjectSettings`) or a repo export (`src` plus a `*.slnx` file or a
`tests` directory), and the source root's own name does not count. Directories above the
reference directory never count, and other whitelisted files in an orphan folder are retained.
Counting the class directory's own name keeps a Unity `Library\` or a `bin\` from flooding
`_retained` with cache `.json`/`.txt` files.
