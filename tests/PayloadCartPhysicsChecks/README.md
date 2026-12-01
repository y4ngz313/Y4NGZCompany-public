# Payload cart physics checks

Run `./tests/PayloadCartPhysicsChecks/Run.ps1` from PowerShell with Unity 2022.3 installed, or pass `-UnityEditor` explicitly.

The runner creates an isolated project under `artifacts/payload-cart-physics`, copies the production motor, magnet dock, grounding sampler, and movement policy without modification, and runs them against real Unity box colliders. It never opens the asset-authoring project or deploys into the game. Results and the editor log stay in that generated directory.

## What the suite proves

- The production motor, wheel sampler, drive validation, and hop phase logic (`PayloadCartController.Motion.cs`, `PayloadCartGroundSampler.cs`, `PayloadCartMotionMath.cs`) against real Unity colliders: stepping, ledge holds, walls, slopes, and the Railing layer.
- `V2Bounds` (#1718/#1702) uses independently measured geometry to stop the cart below a 1.36 m lintel, accept a post just outside its narrower padded side, and retain the cabinet/magnet-plate sweep bounds within 1 mm.
- The ship magnet (#1305 H1): the eased pull across a slope and at a ledge, and the swept dock (`PayloadCartController.MagnetDock.cs`) onto a magnet built to the vanilla ship magnet's measured collider. A clear dock seats the plate on the dock pose without touching the magnet; a slab across the path stops the box and the dock stalls.
- The hop (#1702) follows a scripted pusher transform. The rows drive the real server path, the pusher's drive and hop sample and then the motor step, with the pusher's height scripted tick by tick. They prove that the cart root follows the pusher's rise at different apexes, never goes below its wheels' support, stops at a ceiling, lands grounded and held, refuses other clients and repeat requests, expires an unused request, and releases the pusher at the grace and at 3 m of vertical separation.
- The owner client's cosmetic lift math (`TryGetOwnerHopLift`): the pusher's rise less the replicated root, capped by a ceiling sweep, ended by landing. The wheel probes ignore a lifted `PayloadCart_Visual` child.

## What it does not prove

`GameStubs.cs` supplies only the surrounding game, network transport, and presentation services. It does not replace Unity physics or the cart movement implementation. The suite does not establish:

- Netcode transport or RPC delivery between two running games. The tests call the input and hop RPC methods directly with a chosen sender.
- `NetworkTransform` interpolation of the cart or the pusher.
- Vanilla jump timing, or that `isJumping` rises when a real player jumps. The pusher's height is scripted.
- The visual-juice writer (`PayloadCartVisualJuice`) and on-screen presentation of the lift. The owner lift is checked as a number, and the owner's time-based grace does not run because `Time.unscaledTime` does not advance within one batchmode call.
- Authored maps, NPC navigation, portals, elevators, camera feel, the magnet's host side (lever, Blacksite claim, delivery, abort cooldown, dock sounds), and player character following.

Those need the gameplay check documented in `docs/PAYLOAD_CART_MOVEMENT.md`.
