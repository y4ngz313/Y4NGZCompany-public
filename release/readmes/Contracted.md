I am Y4NGZ, an up and coming rapper out of NYC/Detroit. All of my mods are inspired by the music I write, if you are interested in knowing more about me please check out my soundcloud: https://soundcloud.com/y4ngz

### Generative AI Usage

- The entire code base of this mod was created with generative AI. All assets are either free, paid for, or generated using AI tools. If you do not wish to play with anything AI generated do NOT install any of my mods.

# CONTRACTED

Every moon now comes with a job attached. **Contracted** puts a contract on the board for each destination — defuse the bomb, survive the waves, get the drive out — and hangs your quota on whether you finish it. Vanilla behavior, AKA Salvage, still exists. Deaths push the quota up. Completions pull it down. Between the rewritten terminal you route from, the ship store you outfit from, the escalations that come looking for you on the way, and the monitor takeover that plays when a quota lands, it is the whole shift, not a side objective.

---

## What you get

### Contracts

Nine directives, rolled per moon and scaled to its risk level:

- **Blackout Audit** — restore facility power, breaker count scales with the moon

- **Containment Breach** — survive a set number of waves in a locked facility

![Facility](https://raw.githubusercontent.com/y4ngz313/Y4NGZCompany/main/release/gifs/contract4.png)

- **Defuse** — crack the case and disarm it before the timer runs out

- **Payload Haul** — get the asset out of the facility

- **Shadow Raid** — get the drill, find the container, take the drive, leave

- **Survey** — place survey beacons by sound

- **Whistleblower** — eliminate the snitch

![Facility](https://raw.githubusercontent.com/y4ngz313/Y4NGZCompany/main/release/gifs/contract2.png)

- **Pest Control** — trap creatures in a cage and winch them out

- **Waste Disposal** — burn scrap for a quota cut

The contract you saw on the terminal is the contract you land on: routing locks the assignment, so it cannot re-roll under you between the listing and the drop.

### Quota that tracks performance

Scrap stops being the only valve.

- Starting quota is 200 plus 10% per player in the lobby
- Each following quota is 20% above the previous starting figure, not the modified one
- Every player death adds 5% to the live quota
- A failed contract adds 10–25%, a completed one takes 10–25% off

The end-of-round performance report itemizes every addition and subtraction so nobody has to guess who cost the crew what. All of these numbers are configurable via the config as well as the additions/subtractions for each Contract.

### Escalations

- **The Stranger** — a chainsaw psycho who stalks one player at a time, you can hide from him but you can't escape him
- **Blacksite Retrieval** — a spec-ops unit on the moon for the same asset you are
- **Congregation** — a band of travelers has appeared, and they are not here to help

### Ship systems

![Facility](https://raw.githubusercontent.com/y4ngz313/Y4NGZCompany/main/release/gifs/contract1.gif)

- **Terminal** — a rebuilt moons and constellations menu. Contracts are attached to moons, so this is effectively load-bearing rather than cosmetic


- **Store** — a reorganized shop with a dedicated ship upgrades menu: turret, CCTV station, battery, fuel, alarm, lighting. Ship windows and bodycams become purchasable upgrades too. **2 Story Ship** and **Wider Ship Mod** are optional integrations, not bundled with this pack: install one (or both) and Contracted suppresses its normal start-of-round auto-apply, so the ship starts vanilla and the layout appears as a purchasable upgrade instead; without them, those upgrades simply don't appear. Tested against Wider Ship Mod 1.4.3 and 2 Story Ship 2.2.14
- **Fuel** — priced per moon and per constellation, with a fuel chute, in-facility tank spawns, and oil-rig moons flagged on the terminal when you are running dry
- **Power** — actions draw ship power, and the Stranger/Masked enemies can destroy the battery outright, stranding the crew until the auto-pilot fires. Spares can be found, bought, or pulled from a facility apparatus

All of these features are fully configurable and can be disabled outright. Fuel is disabled by default as I am not fully happy with the current state of it, it is fully functional though. Disabling the custom terminal is not recommended as it will be harder to tell what Contracts are on what moon without it. The power system can be somewhat glitchy if an interior has no apparatus or a spare battery fails to spawn inside the interior.

### Takeover

![Facility](https://raw.githubusercontent.com/y4ngz313/Y4NGZCompany/main/release/gifs/contract3.png)

The Monitor takeover is a way to allow quota completion to have a little more flavor and feel like an accomplishment rather than just a boring increase. Quota rewards can be modified to include constellations, store unlocks, ship upgrade unlocks, suits, cosmetics, emotes, moons, and tokens. You can choose all of this per quota, or have it be fully randomized. By default, this mod ships with my intended content for the quota takeover.

**Swapping in your own content.** The mod creates `BepInEx/config/Y4NGZCompany/MonitorTakeovers/` on first launch. Drop your files in there and point the config at them by filename — files anywhere else are rejected, and anything missing or unreadable quietly falls back to the built-in content. Every player needs an identical copy of each custom file, or clients without it will see the built-in content instead.

Per quota (`70 - Quota Progression - Quota NN`):

 - `MediaFile` - what plays on the screen. PNG, JPG/JPEG or MP4 (H.264 is the safest bet). Up to 512 MB for MP4, 32 MB for images
 - `Dialogue` - the lines that play with it, typed inline (use `\n` for a line break)
 - `DialogueFile` - the same thing as a UTF-8 `.txt` file in the folder

Shared across every quota (`71 - Monitor Takeover - Shared`):

 - `DefaultMediaFile` - used for any quota that has no `MediaFile` of its own
 - `LoopMedia` - loops an MP4 for the length of the takeover
 - `EnableMediaAudio` - off by default; turn it on to hear an MP4's own audio track
 - `MumbleAudioFiles` - comma-separated MP3/WAV/OGG filenames that replace the takeover's mumble voices (up to 12 clips, 32 MB each)
 - `AlarmAudioFile` - one MP3/WAV/OGG that replaces the takeover alarm

### Interior support

Objectives spawn per tile, so modded interiors are supported. Authored placements ship for all vanilla interiors, all Beaniebe interiors, SlaughterHouse, ACF, Subsystems, CIDOM Metro, The Baroness and Generic Interiors; everything else falls back to rated and then random spots. Defuse and Shadow Raid prefer authored placements and steer the interior pool toward them; where none exist, Shadow Raid places its container procedurally and Defuse falls back to procedural spots. You can generate placement files for any interior by enabling the debug menu and creating placements with the placement tool, and sharing them is encouraged.

---

## Works great with

Each of these is a separate Thunderstore package and each is entirely optional. Contracted runs fine alone — a missing companion degrades quietly instead of breaking.

- **LethalCCTV** — the biggest one. Contract objectives ping on the camera feed for whoever stayed in the ship, hacking the mainframe hands out company stash codes, and facility security reacts to what the contract is doing. The ship CCTV station also becomes a store upgrade rather than always-on.
- **Y4NGZBloodFX** — Bundy's finishers and his own accumulated wounds switch from particle rigs to persistent HDRP decals. Without it he falls back to the classic particles and nothing else changes.
- **Y4NGZAtmosphere** — the escalation music tier goes live: it swells while Bundy is closing on you unseen and cuts the moment the chase actually starts. Without it, that cue simply never fires.
- **Y4NGZ Upgrades** — contracts pay XP, and the Technician Tablet can hack security and stashes.
- **LethalConstellations** — strongly recommended. The terminal rework is built around constellation routing.

Also plays nicely with OpenBodyCams, Wesley's Moons, Wesley's Interiors, Generic Interiors, most of DemonMae's interiors, Code Rebirth and FacilityMeltdown. 2 Story Ship and Wider Ship Mod are covered above as optional ship-upgrade integrations, not general compatibility.

**Not compatible with** mods that rewrite terminal behavior, mods that rewrite ship monitor behavior, or mods that heavily replace the UI.

---

## Dependencies

The only one worth knowing about is **Y4NGZCore**, the shared library this package is built on.

BepInExPack, LethalLib, DawnLib, Interactive Terminal API, CSync, LethalNetworkAPI, InputUtils, Y4NGZCore.

The other Y4NGZ packages are deliberately *not* listed as dependencies. They are companions, and listing them would force the install.

## Config

`BepInEx/config/com.y4ngz.company.cfg`

Every module can be turned off individually.

## Coming from the old Y4NGZ Company package?

Uninstall it — leaving the old merged package installed loads both DLL sets at once. Your settings carry over: this package keeps the same config file the old one used.

## Bugs & Feedback

Found a bug or an interior that misbehaves? Open an issue on [GitHub](https://github.com/y4ngz313/Y4NGZCompany) — include your log (`BepInEx/LogOutput.log`) and the moon and interior you were on.

This project is entirely open source; fork, re-upload or modify anything in the repo as you please.

## Assets Used

https://assetstore.unity.com/packages/3d/animations/chainsaw-attacks-227373

https://assetstore.unity.com/packages/3d/characters/chainsaw-industrial-with-blood-fx-88655

https://assetstore.unity.com/packages/3d/props/weapons/asgs-interactive-ied-briefcase-290206

https://assetstore.unity.com/packages/3d/props/industrial/hq-shipping-container-modular-203201

https://assetstore.unity.com/packages/3d/props/electronics/keypad-free-262151

https://pizzadoggy.itch.io/the-humble-bundle

https://sketchfab.com/3d-models/payday-2-drill-3bb1dd716d2a4b8b9d794c6da71828ea

https://assetstore.unity.com/packages/3d/characters/creatures/ophanim-throne-angel-281106

https://sketchfab.com/3d-models/scp-mtf-ninetailedfox-2673984b99a24836986c9987d2977100
