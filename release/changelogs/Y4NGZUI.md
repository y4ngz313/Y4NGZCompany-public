# Changelog

## 1.0.3

- Hairline's player menu keeps its text inside the boxes: class tabs, token plates, upgrade names and requirement rows no longer run into each other. #2157

## 1.0.2

- The HUD settings row no longer shows on top of the Change keybinds and confirm screens. #2128
- Themed control tips show the right key for a held item's Q and E actions, and leave keys other mods already print alone. #2128
- The HUD settings row now shows on the main-menu Settings screen too, not only in the pause menu. #2128

## 1.0.1

- On a full wipe Hairline no longer shows NO SURVIVORS and keeps its scrap line only without Contracted; Immersive shows neither stamp. #2120
- At the ship terminal the visor glass stops bending the screen and its glare drops to about half; both come back when you step away. #2120
- Under Hairline and Immersive the mic icon also lights in voice activation while you speak or talk on a walkie. #2120
- The Immersive moon card's typing ticks now play during the landing, louder, so they stand out over the descent. #2120

## 1.0.0

- A HUD Theme picks Vanilla, Hairline (thin lines, own font) or Immersive (a visor HUD; picking it enables Show visor and Helmet immersion); other Y4NGZ mods follow it. #1523 #1954
- Immersive replaces the stock HUD on any screen: terminal-font vitals, compass, clock, checklist, O2, hotbar, reticle, tips, scans, chat, radar, pick-ups, cards, round end, curved menu. #1954 #2095
- Hairline redraws the vitals, hotbar, clock with a compass tape, chat, control tips with a hold ring and the combat reticle; the hotbar hides slots Y4NGZUpgrades has not unlocked. #1523
- Under Hairline a scan draws a line from the crosshair to each object, tags appear nearest first with their distance, and the scrap total counts up against the remaining quota. #1523
- Hairline scan tags mark creatures as threats and read UNKNOWN ENTITY until your bestiary has them; holding scan pins the most valuable scrap in view for 20 s with an edge arrow. #1523
- Hairline shows tips, announcements and warnings as queued cards at their stock places with a +N overflow, and a mic icon by the vitals while you transmit. #1523
- Hairline draws the moon card with its hazard level (and facility security with LethalCCTV), a letterboxed loading screen, quota banners, the sale receipt and a row per scrap dropped off. #1523 #1954
- Hairline's round-end report lists the crew in columns, with a result stamp and tiles timed to Contracted's report; the XP card shows your rank, gain and next rank and stamps a promotion. #1523
- Hairline draws Contracted's card as a tag on a thin rule; checks flash orange when done. It restyles the alert belt, Employee File, minimap, XP tokens and ammo row as a count and ruler. #1523 #1954
- Color presets: Vanilla (default) keeps stock colors; Green, Blue, Signal and Mint recolor the HUD, chat and Y4NGZ menus in the Vanilla theme only; Hairline keeps its palette, Immersive stock. #1882
- HUD scale shrinks the HUD toward the screen centre down to 70%, and HUD opacity dims it down to 20%; the reticle keeps its size and strength. #1882
- HUD settings opens from a button in the Settings menu's DISPLAY box, in main and pause menus: a page of sections (Visor and damage), a help line per row, Back, Confirm, Reset to defaults. #1523 #1884
- Elements sets the weight unit (pounds, kilograms or the game's own), the moon card, the clock inside or outside, 12 or 24 hours, the compass, control tips and a crosshair (default off). #1882 #1954
- Under the Vanilla HUD, Animate pickups and scans in Elements pulses the weight counter and the new-scrap box when you pick something up, and fades scan markers in. #1614
- Chat can stay, fade or hide when idle, or go Minimal: only the message text, hidden 8 s after the last message unless you type; Chat idle opacity sets how far it fades. #1523
- Fade HUD when idle (default off) fades or hides vitals, hotbar, compass, control tips and chat in any theme; the clock follows the HUD; vitals wake on weight or battery changes. #1631 #1954
- Hide HUD clears the HUD at the terminal, CCTV, turret, mainframe, upgrades menu and, by default, landing, takeoff and the report; a key (F10) hides it for screenshots. Loading screens stay. #1523
- Show danger effects (off by default) adds a hit flash, an arc toward the attacker, a low-health vignette and an optional heartbeat; if Y4NGZUpgrades gave you these, turn it on here. #1789
- As your health drops the visor cracks in three stages from one impact point, then breaks into plates; cracks catch room light, draw back as you heal and mend on death, revive and takeoff. #1789
- Rain beads, runs and drips on the visor and gathers under the brow before it falls; blood splashes and runs too. With BloodVFX 1.1.8 or newer, Nearby gore adds nearby blood in its color. #1882
- Steam and fog (off by default; turn it on in the config file) mist the visor from its edges: lights glow through, breath fogs it, long exposure grows frost; Fog strength sets how thick. #1789 #1954
- The visor glass follows the helmet's brow and chin: a tinted edge bends the view, lights glare and worn glass shows in hard light. Glass depth sets how strong. #1882
- Helmet, HUD trail turns, breathe, bob, landing dip, hit jolt; Immersive light pulses. Hit, fear, insanity sounds flicker HUD; insanity drops it (toggle). Knock, breath, typing, death cue. #1882 #1954
- Other HUD mods keep their parts: chat, clock, vitals, hotbar and scanner yield to NiceChat, LCBetterClock, EladsHUD, LethalHUD, HotbarPlus, BetterItemScan and others. #1523
- Works with LethalCompanyVR (Vanilla HUD, no visor effects), LCUltrawide (Hairline as wide as the stock HUD), MoreCompany (Hairline: the game's report above four players) and ImmersiveVisor. #1882
