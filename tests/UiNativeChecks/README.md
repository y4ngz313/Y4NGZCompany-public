# UI native checks

`Run.ps1` loads a built `Y4NGZUI.dll` and its `Y4NGZCore.dll` by path in a batch-mode Unity 2022.3
editor with a graphics device. It checks Hairline's chrome on Y4NGZUpgrades' XP token strip
(`Y4NGZ_TokensGrantedExtension`) in canvas units, and renders an Immersive chat label through the
light's stencil writer and reads the pixels back. It is a manual suite: it needs Unity 2022.3, the
installed game's `Managed` folder, a Gale profile's `BepInEx/core` (default `Pilot`, read only),
TextMesh Pro 3's `TMP Essential Resources.unitypackage` (default: the newest
`com.unity.textmeshpro@3.*` in Unity's package cache) and a project folder outside the repository. It
never deploys.

## What it proves

- **TS1**: a strip bound while vanilla's EndgameStats clip has `LevelUp` squashed (scale y 0.00850215,
  the frame Y4NGZUpgrades binds it on), then restored to 0.99963, draws every graphic under it (plate,
  brackets, baseline rule, ticks, counter) inside the strip's canvas rect, within 1 canvas unit.
- **TS2**: a strip bound at rest draws the same rects as TS1's, within 0.01 canvas units.
- **CH1**: a chat text label, built by the chat attachment's own `Label` in the frame font
  (`VisorFrameAttachment.Font()`) at `VisorChatModel.TextCap` and drawn with the light's stencil-writing
  copy of its material (`VisorHudLight.Writer`, alpha clip 0.001), marks no glyph quad all round its
  rim at 1920 x 1080 or 2560 x 1440. It is rendered into a float target and read back; a pixel is
  marked when its alpha passes the writer's clip, as the stencil bit is set. A quad is TMP's character
  vertices, padding included, and its rim is its outer ring of pixels that no other quad covers.

The theme bundle (default `runtime-assets/y4ngz-ui-themes.bundle`) is staged beside the DLLs, so the
brackets use the real `bracket-corner` sprite and the chat label the real frame font. The TextMesh Pro
package's shaders are staged into the project once, so the bundle loader rebinds the fonts to
`TextMeshPro/Distance Field` as it does in game.

CH1 judges a ring marked all round, not any marked rim pixel: TMP sizes each quad only 1.25 atlas px
(0.29 frame px at cap 14) past the edge's outer contour (`ShaderUtilities.GetPadding`), so next to a
glyph's outermost strokes the ring holds the glyph's own edge (on the fixed build 465 of 772 rim pixels
at 2560 x 1440 and 407 of 564 at 1920 x 1080), while the box marks the whole ring.

## Base and head

Build each tree in Debug, then run the same runner on each pair of DLLs; only the paths differ. One
Unity process per project folder, so run them one after the other:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/UiNativeChecks/Run.ps1 `
  -ProjectDirectory '<artifacts>\native\ui-project' -Label base-<sha> `
  -UiAssembly '<base export>\src\Y4NGZUI\bin\Debug\Y4NGZUI.dll' `
  -CoreAssembly '<base export>\src\Y4NGZCore\bin\Debug\Y4NGZCore.dll'
powershell -NoProfile -ExecutionPolicy Bypass -File tests/UiNativeChecks/Run.ps1 `
  -ProjectDirectory '<artifacts>\native\ui-project' -Label head `
  -UiAssembly src\Y4NGZUI\bin\Debug\Y4NGZUI.dll -CoreAssembly src\Y4NGZCore\bin\Debug\Y4NGZCore.dll
```

Each run writes `<project>\results\<label>-<timestamp>\`: `results.txt` (one line per row), `dump.txt`
(every drawn strip graphic with its sprite, colour, `sizeDelta` and canvas rect; the chat label's font,
edged material, TMP quad padding and each glyph's quad and rim marks), `chat-marks-1080.png` and
`chat-marks-1440.png` (4 image px per pixel: white marked, red marked on a rim, grey an unmarked rim),
`unity.log`, `inputs.txt` (sources and SHA-256) and the staged `inputs\`. Exit 0 when every row passes,
1 when a row fails, 2 for a harness failure (inputs, staging, a Unity exit other than 0/1, no
`results.txt`, `unity.log` not growing for 5 minutes, or `-TimeoutMinutes`). On a6503b204 every row
fails: the brackets come out about 1568 canvas units square, and all 16 chat glyph quads are marked all
round at both screens.

## What it does not prove

- TS1 and TS2 judge RectTransform rects, not pixels, the 9-slice look or the counter's glyphs. The
  counter's font, case and spacing are not judged.
- The vanilla tree is a stand-in: the authored RectTransform values without the Animator, and the rows
  write the clip's `LevelUp` scale themselves. `EndgameStats` keeps its authored scale 0.98493 (the clip
  writes 1), so the chrome here is 1.5 % smaller than in game.
- Y4NGZUpgrades is not loaded: the strip is built as its c6a9742f source builds it, and the attachment's
  `Attach` is called directly, not through the renderer slot, a theme switch or a refresh.
- CH1 draws with TextMesh Pro 3's own `TextMeshPro/Distance Field`, not the game's build of it; one text
  label at level 1, unleaned, at the frame's px per screen px without the glass pose; not the heavy
  names, the typed row or the ruler, other screens, or a live `VisorHudLight` and its overlay.
- Other Hairline and Immersive surfaces and multiplayer are not covered.
