# Y4NGZ Terminal + Upgrades

I am Y4NGZ, an artist from NYC/Detroit. My mods are inspired by the music I write. You can find more of my work on [SoundCloud](https://soundcloud.com/y4ngz).

## Generative AI usage

The codebase was created with generative AI. Assets are free, licensed, or generated with AI tools. If you do not want AI-generated content, do not install this package.

## What it adds

Y4NGZ Terminal + Upgrades is the independently installable terminal and ship-upgrade half of the former Y4NGZ Ship Systems package.

- A custom moons/constellations terminal with fuel and upgrades screens, disableable per client.
- A reorganized store with a dedicated ship-upgrades page and its purchase networking.
- Purchasable ship upgrades, layouts, refits, lighting, alarms, and requisition votes.
- A travelling LANDING / TAKING OFF ribbon on the top ship monitors (works with GeneralImprovements Better Monitors, whose screens carry the rest of the monitor content).

When the custom terminal is disabled, vanilla or another terminal mod keeps page and input ownership while the store, upgrades, and monitor ribbon continue to run.

## Independent installation

Y4NGZ Terminal + Upgrades requires Y4NGZCore but does not require Ship Systems, Contracted, or Monitor Takeover.

| Installed packages | Result |
|---|---|
| Y4NGZCore + Y4NGZTerminalUpgrades | The custom terminal, store, ship upgrades/refits, and the landing/takeoff ribbon. Fuel pricing is simply absent and routes are never fuel-denied. |
| Add Y4NGZShipSystems | Route fuel prices, the fuel screen's live tank state, and fuel-authorized routing. |
| Add Contracted | Contract and escalation DTOs populate terminal surfaces. |
| Add MonitorTakeover | Milestone unlocks gate upgrades, store items, and constellations, and takeover requests arbitrate through Y4NGZCore. |
| Add LethalCCTV | The CCTV Terminal becomes a single purchasable ship upgrade. |

Optional integrations include LethalLevelLoader, TerminalStuff, LethalConstellations, GeneralImprovements, CustomPosters, and LethalLib. Missing optional integrations are ignored. All multiplayer peers should use the same installed module set.

## Required dependencies

- `BepInEx-BepInExPack-5.4.2305`
- `TeamXiaolan-DawnLib-0.9.25`
- `WhiteSpike-Interactive_Terminal_API-1.3.3`
- `Y4NGZ313-Y4NGZCore-1.0.10`

## Configuration and upgrades

`BepInEx/config/com.y4ngz.company.terminalupgrades.cfg`

Settings live under `74 - Terminal - *`, `75/76 - Shop - *`, `77 - Ship Upgrades - *`, `77 - Terminal Upgrades - Shared`, and `78 - Ship Systems - Monitor Row` (the section name is kept for continuity). Section and key names are byte-identical to their previous Ship Systems owners; only the file changed.

`74 - Terminal - Shared / Enable Custom Terminal` is a per-client preference: turning it off returns terminal page/input ownership to vanilla or another terminal mod without disabling the store, upgrades, or the monitor ribbon.

All multiplayer peers should use the same Terminal + Upgrades module and protocol revision; mixed installs receive a clear module diagnostic.

## Feedback

Include `BepInEx/LogOutput.log` and the installed module set when reporting a problem through the author's public [GitHub profile](https://github.com/y4ngz313).
