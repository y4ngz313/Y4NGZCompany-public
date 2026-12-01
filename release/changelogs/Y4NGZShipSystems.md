# ShipSystems changelog

## 1.0.2

- A ship departure refused during a power outage no longer leaves the ship stuck on the moon; the lever works once power is back and the ship still leaves at midnight (#2095).
- Landing and the first seconds in the ship hitch less: the battery station's smoke effect and the monitor wall prepare without a frame spike. #2128
- The turret console's gun switch keys are rebindable in Change Keybinds (Left and Right arrow by default); ShipSystems now needs LethalCompany InputUtils. #2128
- The turret, fuel chute and battery socket prompts show the keys you have bound. #2128
- Players other than the host see the turret console and can use it, also after joining a game in progress. #2145

## 1.0.1

- With the enhanced terminal off, the store lists every ship upgrade with its price, LOCKED, or its owned state once fully bought (#1878).
- With the enhanced terminal on, other mods' ship upgrades (such as Beanies Ship Upgrades and the CCTV Terminal) are listed under SHIP; SYSTEMS keeps the vanilla upgrades (#1878).
- Without General Improvements, the ship fuel monitor's text and tank icon fit inside the screen with a margin on every side (#1878).
- New host setting Starting Upgrades: every save starts with the listed ship upgrades for free, added each time the save loads and again after the crew is fired (#1904).
- New host setting Fuel Only Travel: routing to any moon costs no credits, only fuel, in both terminals and on modded moons (#1904).
- With the enhanced terminal off, the upgrades page, buy and confirm keep working for the whole session, also with LethalLevelLoader installed, and confirm shows the purchase result (#1904).
- With the enhanced terminal off, the upgrades page lists every upgrade first so all of them fit on screen; locked reasons and paint schemes follow below (#1904).
- With the enhanced terminal on, pressing Enter on another mod's ship upgrade, such as Ship Inventory, buys that upgrade instead of a different one (#1904).
- The enhanced terminal's moon list and detail panel use one format: labelled values, no cut-off words, blanks for zero costs, IN ORBIT on the current moon's list row (#1904).
- On the enhanced terminal's moon list, a route the crew cannot afford is refused at the first ENTER, naming the route's cost and the crew's credits (#1904).
- With ClickableTerminal installed, the enhanced terminal turns itself off and your saved setting is kept (#1904).
- With the enhanced terminal on, the Constellations tab's moon count and moon list leave out moons LethalConstellations keeps hidden; they stay reachable by typing their name (#2110).
- A crewmate's route request no longer mentions fuel when the ship's fuel system is switched off (#2110).
- Ship Systems now needs Core 1.0.14, which frees the ship monitors when you leave a game #1955
- With ClickableTerminal installed, ship upgrades are listed in its SHIP UPGRADES store page and can be bought there, by click or typed confirm (#1904).
- The Fuel Chute is always in the ship and usable: after loading a save, after the crew is fired and after Wider Ship or 2-Story Ship changes the hull, also for players who join later (#1904).
- A Fuel Chute you moved keeps its place after loading; build mode accepts only spots on the ship's ground floor, where the chute belongs (#1904).
- The Wider Ship upgrade builds the side set in Wider Ship's Extended Side setting (Left, Right or Both) for every player; the battery bay, turret console and shelf fit each side (#1904).
- With 2-Story Ship also installed, the Wider Ship upgrade always builds both sides, because 2-Story Ship has no one-sided hull (#1904).
- Players on ShipSystems 1.0.0 can no longer join a host on this version, so host and players never build different hulls (#1904).
- With LethalConstellations, the MOONS page lists the mod's real constellations with price, fuel and lock in a second list beside a full moon table (#1904).
- Routing to a constellation uses the mod's own route, shows its credit and fuel cost before the second ENTER, and refuses a locked or unaffordable one at once (#1904).
- Typing the LethalConstellations command opens the MOONS page on its constellation list instead of the mod's own page while the enhanced terminal is on (#1904).
- The enhanced terminal's moon detail panel shows risk and weather on the left and cost and fuel in the middle; a constellation's shows arrival and weather on the left (#1904).
- The moon and constellation detail panels no longer repeat the selected name or IN ORBIT; the highlighted list row shows both (#1904).
- The moon detail panel leaves a blank line under its stats and between the contract text and the moon description (#1904).
- Ship upgrade details show only the upgrade's description; the green flavour line is gone, also in ClickableTerminal's store page (#1904).
- Ship Systems' log lines for a failure name what failed and what to check; one start-up line lists its version, files and optional mods #1955
- The fuel tank no longer refills when another mod skips the quota rollover; it refills at the real rollover #1955
- The Undetected Constellation Entry Fees setting is gone; a constellation without its own price now costs the Default Constellation Entry Fee #1955
- The Battery Placement Dev Tool setting and the battery placement editor are gone; the battery always uses its authored mount #1955
- The fuel tank refills to full when the crew is fired #1955
- The MOONS page REWARD place shows the first reward plus a count of the rest instead of cutting the text mid-word, and never cuts a number #1955

## 1.0.0

- Initial Thunderstore release (#1760).
- Four modules, each of which can be turned off on its own: fuel, power, ship upgrades and an enhanced terminal (#1760).
- With the enhanced terminal off, type `upgrades` in the normal terminal to list the ship upgrades, then `buy` and an upgrade's name (for example `buy wider ship`) to buy one (#1760).
