# Payload cart physics checks

Run `./tests/PayloadCartPhysicsChecks/Run.ps1` from PowerShell with Unity 2022.3 installed, or pass `-UnityEditor` explicitly.

The runner creates an isolated project under `artifacts/payload-cart-physics`, copies the production motor, grounding sampler, and movement policy without modification, and runs them against real Unity box colliders. It never opens the asset-authoring project or deploys into the game. Results and the editor log stay in that generated directory.

`GameStubs.cs` supplies only the surrounding game, network transport, and presentation services. It does not replace Unity physics or the cart movement implementation. Tests exercise the actual input-RPC validation method, but do not establish transport behavior between two running games. Player character following, real authored maps, NPC navigation/portals/elevators, camera feel, docking, and multiplayer interpolation still require the gameplay check documented in `docs/CONTRACT_BALANCE_CONFIGURATION.md`.
