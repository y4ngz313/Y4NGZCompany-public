<!--
  GIF SLOTS: every image below points at previews/thunderstore/<name>.gif in the
  GitHub repo. Drop a .gif with the matching name into that folder, push to main,
  and the slot fills in automatically. Delete any image line you don't want.
-->

# Generative AI Usage
 - The entire code base of this mod was created with generative AI.


# Y4NGZ COMPANY

**Y4NGZ Company** is a massive mod that adds several different modules that all integrate with one another to improve the Lethal Company experience. Upon request I can split this up into several mods, but for the time being any module can be entirely disable via config. The main modules are Contracts, Escalations, Experience, Facility and Ship Systems. This project is entirely open source and anybody can fork, re-upload, or modify anything in the repo as they please. Chances are I will not be maintaining this project into the future.

---

## Ship Systems

### Quota

Rather than the collection of scrap to meet quota being the only main gameplay valve. Player deaths and contract completions/failures will now increase or decrease the live quota in relation to the risk level of the moon that was being run.

 - Initial quota = # of players in lobby
 - Subsequent quota totals are based on the initial quota, not the modified final quota amount
	- Initial Quota amount = 200 + (10% per player in lobby)
	- Subsequent Quotas = Prior Initial Quota x 20%
 	- Player death = 5% increase of the current quota
 	- Contract Failure = 10-25% increase of the current quota
 	- Contract completion = 10-25% decrease of the current quota

The performance report now details all additions and subtractions to the quota based on player performance at the end of the round. If Y4NGZ Upgrades is installed, then detailed information about XP sourcing is included as well.

### Takeover

The Monitor takeover is a way to allow quota completion to have a little more flavor and feel like an accomplishment rather than just a boring increase. Quota rewards can be modified to include constellations, store unlocks, ship upgrade unlocks, suits, cosmetics, emotes, moons, and tokens. You can choose all of this per quota, or have it be fully randomized. By default, this mod ships with my intended content for the quota takeover.

**Swapping in your own content.** The mod creates `BepInEx/config/Y4NGZCompany/MonitorTakeovers/` on first launch. Drop your files in there and point the config at them by filename — files anywhere else are rejected, and anything missing or unreadable quietly falls back to the built-in content.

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

**In multiplayer, every player needs the files.** The host only sends the filename and a checksum, never the file itself — so each player has to drop identical copies into their own `MonitorTakeovers` folder. Anyone missing a file, or holding a different version of it, just sees and hears the built-in content on their end; nobody else is affected.

One limitation: the Mask Man takeover, the final orbit takeover and the ending broadcasts are authored sequences and are not replaceable.


### Terminal

Since this mod fundamentally changes the way moons work, the custom terminal is basically a requirement, without it there would be no way to know what moon is attached to what contract. That being said, I don't know how compatible this mod is with other mods that heavily modify the moons menu or terminal. For the best experience I would recommend setting up LethalConstellations. 

### Store

The store is visually different, but functionally the same. There is a new ship upgrades menu containing all of the ship upgrades that exist here, as well as compatibility with some other mods. Important to note is that the listed compatible mods below will not be active in-game when this mod is installed unless the upgrade is purchased. 

	- Turret
	- CCTV Station
	- Battery Upgrades
	- Fuel Upgrades
	- Alarm
	- Lighting
	- Compatibility
		- 2 story ship as purchasable upgrade
		- Wider ship as purchasable upgrade
		- Ship Windows as purchasable upgrade
		- Bodycams as purchasable upgrade (viewed in CCTV)

### Fuel
 - Cost per constellation/cost per moon
 - Fuel Chute
 - Oil Rig
	- If you're running low on fuel during a run, moons with an active oil rig will be identified on the terminal allowing players to purchase a fuel tank and fill it up to gather more fuel
 - In Facility Spawns

### Power
 - Certain actions cost power
 - The Stranger/Masked can destroy the battery, preventing players from leaving before the auto-pilot takes off
  	- Restoring power via
	   - Spare Battery found/purchased
	   - Apparatus in facility
	   - Upgrade from Y4NGZ Upgrades Technician Class

![Surveillance](https://raw.githubusercontent.com/y4ngz313/Y4NGZCompany/main/release/previews/thunderstore/CCTV.gif)

### Surveillance
 - CCTV view, purchasable from the store, allows players in the ship to observe the CCTV feed from the ship
	- Interactions with other upgrades
	- Can ping enemies/objective/items for in-facility players
 	- Can hack mainframe
		- Turn on/off alarm
		- Obtain access to company stashes
		- Speak to players via intercom system
		- Interact with interactive objects (doors, buttons, etc)

---

## Facility

![Facility](https://raw.githubusercontent.com/y4ngz313/Y4NGZCompany/main/release/previews/thunderstore/Alarm%20Active.gif)

### CCTV Cameras
 - CCTV cameras with red dots are passive
 - CCTV cameras with orange dots are active and upon spotting a player will activate alarm
	- Alert monsters
	- Lock Doors
	- Turn off all facility lights

(https://raw.githubusercontent.com/y4ngz313/Y4NGZCompany/main/release/previews/thunderstore/Alarm%20Active.gif)

### Mainframe
 - The central control of the whole Facility
 - Successfully hacking it will allow the player to control alarms, access security codes, and speak on the facility intercom
 
### Stash
 - Vaults containing stashed items as set by config
 - Opening them will require entering randomized 4 digit codes
 
---

## Contracts

### Blackout Audit
 - Restore power to the facility
 - Number of breakers scales with risk level of moon

### Containment Breach
 - Survive a set number of waves in a locked facility

### Defuse
 - Defuse a bomb by a set time period

### Payload
 - Retrieve the asset from the facility

### Shadow Raid
 - Get the drill. Find the container. Acquire the drive. Escape.

### Survey
- Place a set number of survey beacons in the facility based on sound.

### Whistleblower
- Eliminate the snitch.

### Pest Control
- Trap creatures within a cage.

### Waste Disposal
- Burn scrap for a quota reduction.

---

## Escalations

### Congregation
- A band of mysterious travelers has appeared

### Blacksite Retrieval
- Spec Ops unit after the same thing as you are

### The Stranger
- Deranged psycho who will stalk players

---

## Experience

** Custom UI
 - 4 Different color themes
** Interactive Audio
 - Better ambience upon entering facilities

** Interactive combat
 - Dynamic crosshair
	- Heavily compatible with firearms in Y4NGZUpgrades
 - Directional Damage flashes
 - World Feedback
 - Custom player blood VFX
 - Procedural hit reactions from monsters

**Several Custom animations via Y4NGZ Interactions API
 - Enter/exit on CCTV ship control
 - Enter/exit on mainframe control/hack
 - Payload cart operations

---

## Interior Support

Interior objects (cameras, mainframe, stashes, objectives) spawn **per tile**, so the mod works on modded interiors — but not every interior is 100% functional out of the box.

**Authored placements ship for:** all vanilla interiors, all Beaniebe interiors, SlaughterHouse, ACF Interior, Subsystems Interior, CIDOM Metro Interior, The Baroness, and Generic Interiors.

For anything else, placements fall back in three tiers:

| Tier | Source |
|---|---|
| Authored | Hand-placed via Y4NGZ Diagnostics |
| Rated | Scored spots from the CCTV debug menu |
| Random | Runtime generation |

What each system needs:

- **CCTV / Alarms** - mostly happy with random placements; authored is not normally needed.
- **Mainframe / Company Stashes** — work on random, but benefit a lot from authored tiles.
- **Objective objects (Defuse, Shadow Raid)** — require authored placements; those contracts won't roll on unsupported interiors.

Want your favorite interior fully supported? Enable the placement settings in config to generate placement files for **any** interior — and feel free to share them.

---

## Compatibility

**Required dependencies** install automatically with a mod manager:

- `BepInEx-BepInExPack-5.4.2305`
- `Evaisa-LethalLib-1.2.0`
- `TeamXiaolan-DawnLib-0.9.25`
- `WhiteSpike-Interactive_Terminal_API-1.3.3`
- `Sigurd-CSync-5.0.1`
- `xilophor-LethalNetworkAPI-3.4.2`
- `Rune580-LethalCompany_InputUtils-0.7.13`

**Plays nice with:**

- **Y4NGZ Upgrades** — contract completion grants XP, Lucky-8 spawning, Technician Tablet hacking of stashes/security.
- **OpenBodyCams**, 
- **LethalConstellations**
	- Terminal modifications are essentially based around Lethal Constellations being installed, although it technically isn't required.
- **2 Story Ship** (`MelanieMelicious-2StoryShip`, tested 2.2.14) — optional integration, not bundled. Install it and its layout appears as a purchasable ship upgrade instead of applying itself at the start of the round; without it, the upgrade simply doesn't appear.
- **Wider Ship Mod** (`mborsh-Wider_Ship_Mod`, tested 1.4.3) — optional integration, not bundled. Install it and its layout appears as a purchasable ship upgrade instead of applying itself at the start of the round; without it, the upgrade simply doesn't appear.
- **Wesley's Moons**
- **Wesley's Interiors**
- **Generic Interiors**
- **Most of DemonMae Interiors**
- **Code Rebirth**

**Not compatible with:**

- Mods that change the general behavior of the **terminal**.
- Mods that change the general behavior of the **ship monitors**.
- Mods that too heavily change the **UI**.

---

## Bugs & Feedback

Found a bug or an interior that misbehaves? Open an issue on [GitHub](https://github.com/y4ngz313/Y4NGZCompany) — include your log (`BepInEx/LogOutput.log`) and the moon/interior you were on.

## Assets Used

https://assetstore.unity.com/packages/3d/animations/chainsaw-attacks-227373

https://assetstore.unity.com/packages/3d/characters/chainsaw-industrial-with-blood-fx-88655

https://assetstore.unity.com/packages/3d/props/weapons/asgs-interactive-ied-briefcase-290206

https://assetstore.unity.com/packages/3d/props/industrial/hq-shipping-container-modular-203201

https://assetstore.unity.com/packages/3d/props/electronics/keypad-free-262151

https://assetstore.unity.com/packages/vfx/particles/spells/realistic-blood-vfx-blood-effects-blood-blood-vfx-334130

https://pizzadoggy.itch.io/the-humble-bundle

https://sketchfab.com/3d-models/payday-2-drill-3bb1dd716d2a4b8b9d794c6da71828ea

https://assetstore.unity.com/packages/3d/characters/creatures/ophanim-throne-angel-281106

https://sketchfab.com/3d-models/scp-mtf-ninetailedfox-2673984b99a24836986c9987d2977100

https://sketchfab.com/3d-models/cctv-ea4b5571f08049adbe9069ebf71aeff8

