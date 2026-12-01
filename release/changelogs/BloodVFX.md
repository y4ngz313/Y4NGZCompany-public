# BloodVFX changelog

## 1.1.8

- Mod managers now install FixPluginTypesSerialization with BloodVFX, so blood and gib deaths work when BloodVFX is the only mod you add #2106
- A creature mod can crush a player's head: the head is destroyed with a burst of blood at the neck and the body stays whole; the host sets it with Creature Head Crush Effect and its chance #2100
- A head crush throws a big blood blast away from the blow, larger and faster than a wound, and its floor pool appears where that blood lands Y4NGZMonsters#603
- Settings are regrouped by what you see, with plain names and a host Gore Deaths choice (Standard, Explosions Only, Off, Custom); old values move over once and your settings file is backed up #2054
- The host can turn off Severed Head Can Be Picked Up: a severed head then stays where it fell, cannot be scanned, picked up or taken by hoarder bugs, and the body counts as lost #2054
- Blood is duller by default: the new Blood Shine setting sets how glossy blood on floors, walls and bodies looks, and 1 gives the old shiny look #2054
- The log warns once when BloodVFXTweaks is installed: it still makes severed heads unpickable and overrides Blood Shine, so remove it #2054
- The first gib of a session no longer stalls the game: gib code is prepared in small slices at the main menu, and the gib sounds and limb variants are readied at round start (#1863).
- A creature's blood colour now reaches the Y4NGZUI visor: blood from a green-blooded creature hit near you splashes your visor green. #1882
- Mods that listen for nearby blood bursts can now tell which ones come from a gibbed body, so the Y4NGZUI visor splash reacts to every gib near you (#1863).
- Blood on your own body no longer shows up on your first-person hands or the ground when you look down holding a weapon, and shin wounds on a standing player no longer paint the floor under their feet (#1843).
- Other mods can listen for nearby blood bursts with `BloodFXGoreSignal` (where, which way, how heavy), on each machine with no extra network traffic; Y4NGZUI uses it to splash the visor (#1789).
- A creature wound or stream that ends stops at once: its live drops play fast and finish within 0.6 s instead of lingering up to 2.5 s (#1439, Y4NGZUpgrades#765).
- The first creature wound, slash and body mark no longer hitch: the wound graphs, slash pool and body-mark projector are warmed off-screen at round start, and other mods can request the same prewarm (#1439, Y4NGZUpgrades#765).
- Creature wounds for other mods (chainsaw): the blood pack's own artery gush on the bone, drip, floor splash and per-cut slash, in each creature's blood colour, plus body blood marks (#1439, Y4NGZUpgrades#765).
- Creature stream and burst particles take the caller's tint (#1439).
- Creature stream takes the caller's blood colour, so insect streams are green (#1439).
- The Stranger's chainsaw finisher can burst, split or take a limb off a body, as the host sets in Stranger Chainsaw Effect and its chance; creature mods can read which effects are allowed (#1702).
- Mods can ask whether a dead player's body was gibbed (full, partial, split or tear) with `BloodFXGibApi.IsBodyGibbed`, host only, so a revive can refuse a body that is not intact (Y4NGZUpgrades#701).

## 1.1.1

- Creature mods can open sustained, pulsed blood streams (six per creature) with a Creature Streams Enabled toggle, caps and a Creature Stream Emission Multiplier (default 4) for thickness (#1439).
- `BloodFXGibApi.RequestGib` accepts a living host DebugTools dummy as the victim, so a creature mod's kill of a dummy can gib it on the host (Y4NGZPerformance#48, #1414).
- Named-killer gib outcomes (Jester, Ghost Girl, Eyeless Dog, Forest Giant, Cadaver Bloom) now also work on a living host DebugTools dummy (Y4NGZPerformance#48, #1414).
- Gib deaths can come from named killers (Jester, Ghost Girl) and from creature mods, with per-source rules and chances the host sets in new `08 - Blood FX` keys (#1414).
- Partial gibs: an Eyeless Dog tears one or two limbs off while it shakes the body, and causes in `Gib Partial Causes` take one limb from `Gib Partial Limbs`; the body stays recoverable (#1414).
- Forest Giant and Cadaver Bloom deaths now throw flesh chunks and blood from the giant's mouth or the bursting bloom for every player; death, items and body count stay vanilla (#1414).
- Gib deaths follow how hard a body is thrown, whatever the killer: `Gib Full Velocity` (30 m/s) bursts it, `Gib Partial Velocity` (12 m/s) takes a limb or splits the Barber's body (#1571).
- The `Gib Source Spike Trap` and `Gib Source Barber` settings are gone; old entries in an existing config are ignored (#1571).
- A corpse's limb that hits something hard soon after death tears off on every player's screen: `Gib Impact Velocity` (14 m/s), `Gib Impact Window Seconds` (2), `Gib Impact Max Limbs` (2) (#1571).
- Impact tears are host-decided and stay off while any player runs a BloodVFX without them (#1571).

## 1.1.0

- Every distinct hit now leaves a wound on the torso, arms or legs that moves onto the corpse, and arm wounds show on your first-person arms (#1301).
- `Body Decal Cap Per Player` now defaults to 8 for new configs, and new settings cover gib deaths and bloody footprints (#1301).
- Bloody footprints: a wound or a fresh death pool leaves a short, fading trail of prints that other players and late joiners see (#1301).
- Gib deaths: a fatal death from a chosen cause, Blast by default, bursts the body into pieces and leaves only the head, only when every player runs a compatible BloodVFX (#1301).
- A gibbed player's head can now be picked up; carried to the ship it counts as a recovered body (8% penalty instead of 20%). It shows as `Head of <name>` on the scanner, Hoarding bugs can carry it off like a body, and a Maneater baby can eat it like a body, after which that body cannot be recovered. Gibs also scatter torso, pelvis and more flesh pieces, throw a bigger blood cloud and can play burst and landing sounds; new settings Gib Survivor Pieces, Gib Chunk Pieces and Gib Audio Volume (#1301).
- The blood bundle adds the gib kit and boot-print decals, and body wound decals use redder, more readable materials (#1301).
- Gib pieces from a landmine or other explosion now fly outward from the blast in different directions instead of dropping where the player stood, and the death splatters blood over the floor and walls around it (#1301).
- The last player's death no longer wipes its gore: gib pieces, blood decals and pools stay until the ship reaches orbit, and on a normal departure gore now clears at orbit rather than at lever pull (#1301).
- More gibs: a blast death throws every survivor piece the config allows and most of its chunks; `Gib Survivor Pieces` now defaults to 6 and `Gib Chunk Pieces` to 14 (max 16), and existing configs keep their stored values (4 and 12) and say so once at load (#1301).
- Explosive gib deaths splatter more blood on the walls around the blast, flying gib pieces smear the walls they hit, and each gib death's blood marks share half the `World Decal Cap`, keeping room for its wall marks ahead of chunk spots (#1301).
- Gib deaths are louder: the burst layers two clips and plays through the same mixer as a landmine's explosion, flesh chunks make quieter landing sounds, the sounds stay at full volume out to 3 m, and a landing sound no longer cuts off the burst (#1301).
- A gib burst now also throws a short plume of blood splats from the blast (new setting Gib Blood Plume, on by default), and the gib burst and landing sounds are slightly louder (#1301).
- Gib deaths prewarm their pieces, plume, decals, head and sounds at round start, and log per-stage timings, to remove the first-gib hitch (#1301).

## 1.0.0

- Initial release: HDRP decal-based blood and gore for Lethal Company, split out of Y4NGZCompany into its own plugin (#393).
- Persistent wound decals, pooling and splatter, driven by a small public API so other mods can use it too.
- The blood prefab bundle includes the chute and wound blood categories (#374).
