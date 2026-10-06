# Y4NGZUI

Y4NGZUI is the centralized first-party presentation plugin for the Y4NGZ Lethal
Company mod family. It gives shared HUD surfaces one lifecycle, one theme
publisher, and one configuration file instead of duplicating renderers across
feature packages.

## What it owns

- The configurable native player HUD for health, stamina, carry weight, held-item
  battery, and planet information.
- The top-right prompt composer that restyles vanilla interaction prompts,
  composes optional-mod prompt sources, and yields space to Contracted's card.
- Low-health, damage-flash, heartbeat, and directional-damage presentation.
- The combat reticle renderer used by Better Armory weapons, with an in-crosshair
  pickup/interactable cue while one of those weapons is held.
- Shared theme, visibility, motion, terminal-theme, and vanilla-HUD polish
  surfaces used by the other Y4NGZ plugins.

## Independent installation

Y4NGZUI requires BepInExPack 5.4.2305 and
`Y4NGZ313-Y4NGZCore-1.0.6`. Core + Y4NGZUI is a supported standalone
combination: it provides the shared theme, player HUD, and vanilla prompt
treatment without Contracted, Y4NGZUpgrades, or BetterArmory. The combat reticle
and its interaction cue only appear with Better Armory installed and one of its
weapons (or the vanilla shotgun) in hand.

Optional combinations add producer-specific behavior:

- Contracted installs the contract-card stacking and performance-report theme
  callbacks. Contracted does not require Y4NGZUI; without it the contract card
  keeps the default palette and simply follows the vanilla HUD.
- Y4NGZUpgrades feeds its interaction prompts and combat-danger signals through
  name-only bridges.
- BetterArmory feeds weapon family, bloom, fire, and hit state to the hosted
  reticle. BetterArmory retains its own renderer when Y4NGZUI is absent.
- LethalCCTV consumes the HUD host, visibility, and motion publishers when
  available and falls back cleanly when it is not.

## Configuration and migration

Settings live in `BepInEx/config/com.y4ngz.ui.cfg` under `06 - UI Theme`,
`Danger Feedback`, `Crosshair`, and `World Feedback`.

On the first run after upgrading from the merged Company plugin, Y4NGZUI seeds
the legacy `06 - UI Theme` section from `com.y4ngz.company.cfg` only when the
new destination section does not exist. Existing Y4NGZUI values win, and the
legacy file remains unchanged.

## Runtime boundary

Y4NGZUI is client-local presentation. It declares no RPCs or network behaviors,
and its optional integrations are guarded reflection contracts. Removing an
optional producer removes only that producer's extra prompts or signals.

## Feedback

When reporting a UI problem, include the installed Y4NGZ package set, the
relevant `com.y4ngz.ui.cfg` values, and `BepInEx/LogOutput.log`.