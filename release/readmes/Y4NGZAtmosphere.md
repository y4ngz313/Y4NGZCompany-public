# Y4NGZ ATMOSPHERE

Vanilla facilities are almost silent, and silence stops being tense somewhere around your fortieth run. **Y4NGZAtmosphere** fills them in: a room tone that belongs to the interior you are actually standing in, a drone that thickens the further you get from anyone else, machine loops humming away in rooms you have not reached yet, and one-shot noises that come from somewhere behind you and never from where you are looking.

Pure audio. No items, no enemies, no gameplay changes.

## What you get

- **Ground layer** — 17 room tones across three interior pools. One is picked per round to match the interior and held flat for the whole visit, because a room does not get quieter when you walk across it.
- **Atmos layer** — 18 tonal drones layered over the ground bed, driven by how isolated you are and swelling on spawn waves. It never crossfades or swaps mid-round.
- **Machine anchors** — 13 industrial loops parked in real positions in the level for the round, spatialized in 3D so they mark rooms you can hear before you see.
- **Roving spots** — 20 one-shots, one at a time, deliberately biased toward positions outside your view and low-passed when there is geometry between you and them.
- **Stings** — jumpscare hits on the first time an enemy aggros *you* specifically, on a cooldown so they stay rare enough to work. When one fires, the beds duck under it for exactly as long as it lasts.
- **Escalation music** — a tension bed for being hunted (see below).

Every layer has its own volume and its own on/off switch, so you can take the machine loops and leave the drones, or run this purely for the stings.

## Works great with

- **Contracted** — this is what the music layer is for. The Stranger pushes his own position into the audio system, so the escalation bed rises while he is closing on you and cuts the moment the chase actually begins. Without Contracted installed there is nothing hunting you in a way this can hear, and that cue never fires; everything else plays normally.
- **LethalCCTV** — alarm states, mainframe boot-up and the camera rooms get ambience and interface stings of their own.

## Dependencies

BepInExPack. That is the whole list — this package does not need Y4NGZCore, Contracted, or anything else.

Audio is played client-side, so **it does not have to be installed by everyone in the lobby.** Only you hear your copy.

## Compatibility

This is additive, so it coexists with other ambience mods — but if you already run one, expect to pull some of these layers down. That is what the per-layer volumes are for.

## Config

`BepInEx/config/com.y4ngz.atmosphere.cfg` — per-layer volumes, on/off switches, escalation music range and crossfade.

If you previously ran the merged Y4NGZ Company package, your audio mix is imported into this file once, automatically, on first run — and you should uninstall that old package so the game does not load two copies of this system.

## Generative AI Usage

- The entire code base of this mod was created with generative AI.

## Bugs & Feedback

Include `BepInEx/LogOutput.log` and the installed module set when reporting a problem through the author's public [GitHub profile](https://github.com/y4ngz313).
