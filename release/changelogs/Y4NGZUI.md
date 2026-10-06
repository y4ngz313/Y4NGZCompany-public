# Changelog

## 1.0.0 - Unreleased

- The vanilla performance report grid is restyled again once Contracted's report finishes applying, so a late report no longer stays un-themed for the round; each pass logs whether it applied and why not (#1160).
- Y4NGZUI is optional for every Y4NGZ package, including Contracted; it publishes its theme, HUD visibility and HUD motion into Y4NGZCore so companions read them without referencing this plugin (#731).
- Fixed the HUD failing to appear for an entire session when another mod clears BepInEx's shared manager object at load (#670).
- Health and stamina bars are now visually distinct, and the STM label is gone (#675).
- Carry weight moved above the bars and fades away when nothing is carried (#675).
- Smoother bar animation and subtle visual polish throughout the player HUD (#675).
- Added the standalone Y4NGZUI plugin and configuration file (#660).
- Centralized the shared theme, gameplay HUD lifecycle, and native player HUD (#660).
- Moved prompt composition and danger feedback out of Y4NGZUpgrades (#660).
- Added the provider-driven combat reticle; its pickup/interactable cue draws inside the crosshair only while Better Armory reports a held weapon (#660).
- Preserved legacy Company reflection facades and first-run UI-theme migration (#660).