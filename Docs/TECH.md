# Steal and Run — Technical Design

How the game in [GDD.md](GDD.md) is built. Read this before writing code.

## 1. Stack

| | |
|---|---|
| Unity | 6000.4.8f1, URP 17.4 |
| Networking | **Netcode for GameObjects** (NGO) + Unity Transport |
| Sessions | Direct IP until milestone 12, then Unity Multiplayer Services (Relay + Lobby, join codes) |
| Multi-client testing | Multiplayer Play Mode (virtual players in the editor) |
| Input | Input System (`Assets/InputSystem_Actions.inputactions`) |
| AI navigation | AI Navigation (`NavMeshSurface`, `NavMeshAgent`) for people; a custom lane graph for traffic |
| UI | uGUI + TextMeshPro |
| Tests | Unity Test Framework; NGO integration test helpers |

Package versions are whatever the Package Manager resolves for this editor; they are pinned in `Packages/manifest.json`. **Before using any package API, check the installed source in `Library/PackageCache/<package>` — do not trust memory for NGO or Services signatures.**

No other packages or third-party assets without asking the user.

Unity 6 reminders: `Rigidbody.linearVelocity`, `FindFirstObjectByType<T>()`.

## 2. Network model

**Player-hosted, server-authoritative state, owner-driven movement.**

| Thing | Who simulates | How it syncs |
|---|---|---|
| Player character movement | Owning client | Owner-authoritative `NetworkTransform`; server sanity-checks speed |
| Vehicle | The driver's client (ownership transfers on entering the driver seat; server owns empty cars) | Owner-authoritative `NetworkTransform` + `NetworkRigidbody` |
| Health, downed, arrests | Server | `NetworkVariable` |
| Shooting | Client does the raycast and shows effects immediately; sends hit claim to server; server validates (fire rate, ammo, range, rough line of sight, target position tolerance) and applies damage | RPC |
| Loot bags, robbery progress, fences, garages, money, heat, Crew Take, match clock | Server | `NetworkVariable` / RPC |
| AI civilians, AI police | Server | Pose (position + yaw) in a `NetworkVariable` written 10 times a second, interpolated on clients (`NetworkTransform` has no per-object send rate) |
| Traffic | Server (they are ordinary server-owned `Vehicle`s driven through `VehicleMotor`) | While an AI drives, the `NetworkTransform` sends nothing and a 20-byte `CarPose` `NetworkVariable` goes out 10 times a second (2 in far mode, at most once a second for a car standing still); clients show it 1.5 poses late, interpolated. Lights are worked out on every machine from the network clock: nothing is sent |
| Animation, VFX, audio | Each client, driven by synced state | — |

Rules:
1. **Clients request, the server decides.** Every gameplay action is `client → ServerRpc(request) → server validates → state changes → everyone sees it`. A client never changes shared state locally.
2. **Movement is the one exception** (owner-authoritative) because it must feel instant. It is the right trade for a friends-lobby game with no anti-cheat goal.
3. **Tick rate 30 Hz.** AI transforms send at 10 Hz.
4. **Late join** is allowed in the Lobby only. A disconnect mid-match removes the player and re-balances AI police; host disconnect ends the match (no host migration).
5. **Everything spawned at runtime** goes through one `NetworkSpawner` helper with pooling for bags, bullets-FX, AI.
6. **Budget:** ≤ 8 players, ≤ 40 pedestrians, ≤ 25 traffic cars, ≤ 12 AI police, ≤ 60 loot bags. AI beyond 120 m from every player is simulated in a cheap "far" mode (no physics, no animation, position on its path only).

## 3. Folder layout

```
Assets/_Game/
  Scripts/
    Core/        GameBootstrap, Balance, Layers, EventFeed
    Net/         ConnectionManager, NetworkSpawner, PlayerSession, SessionService (M12)
    Match/       MatchManager (states, clock, Crew Take), MatchPlayer, TeamManager, TeamMath, SpawnPoints
    Player/      PlayerAvatar, PlayerMotor, InputReader, PlayerCamera, PlayerHealth, PlayerInteractor, PlayerCarry
    Combat/      WeaponDef, WeaponHandler, HitValidator, Damageable, Taser, Arrest
    Vehicles/    Vehicle, VehicleMotor, VehicleSeats, VehicleHealth, Trunk, VehicleCamera, Siren
    Loot/        LootBag, RobberyTarget (+ per-target scripts), Fence, MobileFence
    Heat/        HeatSystem, Witness, SpottedTracker, HotVehicle
    City/        Garage, GunShop, Safehouse, Station, Door, Alarm
    AI/          Pedestrian, PedestrianMath, PedestrianSpawner, SidewalkGraph, TrafficCar, TrafficMath, TrafficSpawner, LaneGraph, SignalHead, Clerk, Resident, PoliceUnit, PoliceDispatcher
    UI/          MainMenu, Lobby, HUD/*, Map, ShopMenus, ResultsScreen
    Editor/      City builder, validators, data creation menus
  Data/          ScriptableObjects (Balance, Weapons/, Vehicles/, Targets/, Outfits/)
  Prefabs/       Player, Vehicles/, Loot/, AI/, City/, UI/, Network/
  Scenes/        Boot, MainMenu, City, Dev/Sandbox
  Art/  Audio/
  Tests/         EditMode/, PlayMode/
Docs/            GDD.md, TECH.md, ROADMAP.md, IDEAS.md   (outside Assets on purpose)
```

Namespace root `StealAndRun`. Assembly definitions: `StealAndRun.Runtime`, `StealAndRun.Editor`, `StealAndRun.Tests.EditMode`, `StealAndRun.Tests.PlayMode`.

## 4. Scenes

- **Boot** — holds the `NetworkManager` and persistent services, then loads MainMenu.
- **MainMenu** — menu and lobby UI.
- **City** — the match map (Brightwater). Loaded through NGO's scene manager so all clients follow.
- **Dev/Sandbox** — one greybox block with a road loop. Every mechanic is proven here first, with two or more clients.

Any gameplay scene must be playable by pressing Play in it directly: a `DevAutoHost` object starts a host if no network is running (editor only).

## 5. Data

No gameplay number is hard-coded in a behaviour. GDD tables map to:

| Asset | Holds |
|---|---|
| `Balance` (single) | On-foot speeds, stamina, health, carry penalties, heat timings, fence demand, bail, match length, take target per robber, AI caps |
| `WeaponDef` | Damage, rate, magazine, spread, falloff, prices |
| `VehicleDef` | Speed, acceleration, grip, durability, seats, trunk size, chop value, prefab |
| `RobberyTargetDef` | Tier, timings, bag count, bag value, category, alarm rule, re-arm time |
| `OutfitDef` | Shared by player robbers and AI civilians |

Stable string ids (`weapon.smg`, `vehicle.van`) are what goes over the network and into saves.

## 6. Architecture rules

1. **`MatchManager` (server) is the only owner of match state**: phase, clock, Crew Take, winner. Others raise events to it.
2. **`HeatSystem` (server) is the only thing that changes heat.** Crimes are reported to it as `ReportCrime(robber, crimeType, position)`.
3. **One interaction path:** `PlayerInteractor` finds the best `IInteractable`, shows the prompt locally, sends one RPC; the interactable's server code validates and executes. Hotwiring, bagging, cuffing, fencing, garages all use it.
4. **Pure logic is separate from behaviours and unit-tested:** team split, bail, heat decay, fence demand pricing, damage falloff, hit validation, chop pricing.
5. **Player:** `CharacterController` motor. **Vehicles:** `Rigidbody` with a custom four-ray suspension and arcade tyre forces (not `WheelCollider`), so handling is fully tunable from `VehicleDef`.
6. **AI:** one enum-state machine per agent class with `Enter/Tick/Exit`. No generic framework. Server only.
7. **Communication:** C# events and `NetworkVariable.OnValueChanged`. Allowed statics: `NetworkManager.Singleton`, `MatchManager.Instance`, `HeatSystem.Instance`.
8. **Physics layers:** `Player`, `Vehicle`, `Loot`, `Interactable`, `AI`, `World`, `VisionBlocker`, `Trigger`.
9. **Local-only presentation** (camera, HUD, audio, VFX) never runs on a non-owner or on a headless path; guard with `IsOwner` / `IsClient`.

## 7. Editor tooling

- **City builder** editor scripts place kit pieces on the 10 m grid from a layout description, so the map is reviewable and regenerable.
- **Validators:** every target has two exits and a re-arm time; every spawn point is on the NavMesh; lane graph is connected; no missing `NetworkObject` on a network prefab; network prefab list is complete.
- **Data creation menus** create all defs by script.

## 8. How Claude works in this project

1. **Scripts:** write `.cs` on disk, let Unity recompile, read the console (`Unity_GetConsoleLogs`). Zero errors before moving on.
2. **Scenes, prefabs, assets:** create and change them through editor code (`Unity_RunCommand`). Never hand-edit `.unity` / `.prefab` / `.asset` YAML.
3. **Look at the result:** capture the scene or camera after visual changes.
4. **Prove it:** pure logic → EditMode test. Networked behaviour → PlayMode test with host + client where practical, otherwise a written manual check that the user runs with Multiplayer Play Mode. **A feature is not done until it works for a non-host client.**
5. **Run the tests** from the menu `Steal and Run → Tests`; read `Temp/test-results.txt`. PlayMode tests drive a virtual keyboard and disable real input devices, so they are safe to run while the user is at the machine. They load the Sandbox with no traffic (`TrafficSpawner.Enabled = false`, set by `SandboxTestBase` before the scene loads) so 25 AI cars do not wander into tests of something else; a test class that wants traffic overrides `WithTraffic`. Likewise civilians phone in no crimes (`Witness.Enabled = false`; pedestrians then panic at any drawn gun, as before M7.3), so a passer-by cannot change a robber's heat in the middle of a store or heat test; `PedestrianTests` and `WitnessTests` override `WithWitnesses`.
6. **Regenerate, don't hand-fix:** prefabs and scenes come from `Steal and Run → Setup` (`ProjectSetup.cs`). Change the builder and re-run it.
7. **Commit** after every finished task, message starting with the roadmap id (`M3.2 server-validated hits`).
8. **Models** come from Blender as `.fbx`, 1 unit = 1 m, origin at floor centre — only from phase C.

### Unity MCP quirks found in practice
- After any script or asmdef change Unity reloads its domain and the MCP bridge answers "Unity not detected" for roughly 20–30 s. Wait, then retry; it is not a crash.
- `Unity_RunCommand` code cannot use `System.IO` file writes or deletes ("user interaction not supported"). Put such work in a menu item in `StealAndRun.Editor` and call it with `EditorApplication.ExecuteMenuItem`.
- `Unity_RunCommand` code can reference `StealAndRun.Runtime`, `Unity.Netcode` and `UnityEngine.InputSystem` directly, including while in play mode.
- Long editor jobs (builds, test runs) are started from a menu item and report to a file in `Temp/`: `test-results.txt`, `build-result.txt`.
- A game-view screenshot in play mode: `ScreenCapture.CaptureScreenshot("Temp/game.png")`, then read the file.
- A headless second player: `Steal and Run → Build → Dev Client (Sandbox)`, then run `Builds/DevClient/StealAndRun.exe -batchmode -nographics -logFile <path>` while the editor is hosting the Sandbox.

- The dev client takes `-bot [drive|fight|loot|match|passenger|runover|idle]` (a scripted second player, see `DevBot.cs`; its log lines start with `[Bot]`) and `-port N`.
- **A bot without a build** (for machines where Windows Smart App Control blocks the unsigned dev client): set the PlayerPrefs key `dev.bot` to a mode (for example `loot`), make a Play Mode Scenario with one Additional Editor Instance active (Window → Play Mode → Scenarios; the dropdown next to Play picks the active one), and press Play. The main editor hosts as you; the additional editor joins and runs the bot (`DevAutoHost` never lets a Play Mode bot host, so it waits for the main editor even when it starts first). From a script the scenario API is `Unity.PlayMode.Editor.PlayModeScenarioManager` and `PlayModeScenario` (in the editor's `UnityEditor.PlayModeModule`, not in the package). Set the active scenario back to "Default" afterwards (`PlayModeScenarioManager.ActiveScenario = null`): PlayMode tests refuse to start while another scenario is active ("EditorApplication.isPlaying was set to true while a custom Play Mode Scenario is active"). From a script, set `PlayModeScenarioManager.ActiveScenario` to the scenario asset and call `PlayModeScenarioManager.Start()` (setting it and then entering Play mode the usual way does not stick). Its log is `Library/VP/<id>/Logs/Editor.log`. Clear `dev.bot` to play with a human second editor. Scenario assets live in `Assets/Settings/PlayMode/` and are per machine: not committed.
- If the editor keeps UDP 7777 bound after a failed session (`netstat -ano -p UDP | grep 7777` shows Unity.exe while not playing), hosting fails with "Server failed to bind". Restart the editor, or set `PlayerPrefs` key `dev.port` in the editor and pass the same `-port` to the client. **`dev.port` is currently 7792 on this machine (7777 and 7791 are stuck until the editor restarts); delete the key after the next editor restart.**
- A player build cannot start while play mode is still closing: check `EditorApplication.isPlayingOrWillChangePlaymode` first. Confirm a build is fresh by the timestamp of `Temp/build-result.txt`.
- A client that teleports must wait for the server to receive its new position before a range-checked request (entering a car) will pass.

- **Leave play mode before editing scripts.** A recompile while the editor is hosting used to leak the UDP port; `NetworkReloadGuard` now closes the transport first, but the session is lost either way.
- Launch the dev client from Bash with its output sent to `/dev/null`, and read its log file; piping the launch command makes the shell wait for the client to exit.

- **Two Unity editors open at once confuse the MCP.** Each call may land on either editor. Every `RunCommand` for this project must use a `StealAndRun` type (it then fails to compile on the other editor and does nothing), and a menu call must check that `ExecuteMenuItem` returned true.

### Networking facts learned the hard way
- **Crashed client on the same machine or LAN can deafen the host** (Unity Transport 2.7.2, Windows). Packets the host keeps sending to a dead client bounce back as errors, and each one permanently uses up one of the host's receive slots (`UDPNetworkInterface` never re-queues a failed receive). With the default 128 slots the host stopped accepting anyone about four seconds of traffic later. Mitigation in `Balance.network`: `packetQueueSize = 4096` and `disconnectTimeoutSeconds = 10`. It is a mitigation, not a cure: revisit when the transport is updated, and it does not arise through Unity Relay.
- **A CharacterController's collider is smaller than its numbers** (by about twice its skin width), so bullets use a separate trigger capsule on the `Hitbox` layer (14) that matches the visible body. Shot raycasts include that layer with triggers on, and ignore every other trigger.
- **Teleports go through `PlayerAvatar.TeleportTo`.** Moving only the local body makes other machines glide the avatar there, sweeping its collider through cars on the way.
- **Hits are judged in the target's own space.** A shot reports its hit point relative to the target; the server places that point on where it sees the target, then checks range, that the claimed shot line passes near it, and line of sight against the static world.
- A remotely driven car's Rigidbody is kinematic on other machines and reports zero velocity; use `VehicleHealth.Speed` (from position change) instead.
- **The match object is spawned by `ConnectionManager` when hosting starts** (`Prefabs/Network/Match.prefab`: `MatchManager` + `MatchHud`). It is not part of any scene and lives as long as the session. `MatchPlayer` on the player prefab holds team, wish, ready and score.
- **`TeamMath` is the pure part** (split table, wishes, start rule, phase order); `TeamManager` applies it to the players; `MatchManager` owns phase, clock and winner and is the only thing that calls a bust (`ServerPlayerOut`). `PlayerHealth` reports "cuffed" or "nobody came" to it and never decides the consequence itself.
- **Holding Interact on a player is one request** (through `PlayerInteractor`, see Interactions below); the server works out from the two teams whether it is a revive or a cuffing (`HoldFor`), and the same function drives the prompt on the client.
- `MatchManager.ServerSkipPhase()` ends the current phase now (tests, bot checks).
- **Loot bags are server-owned physics objects** (`LootBag`, server-authoritative `NetworkTransform` + `NetworkRigidbody`). While carried they are kinematic and every machine places them on the carrier's back in `LateUpdate`. Teleporting one must move its `Rigidbody` as well, or interpolation puts it straight back.
- **Trunks** (`Trunk` on every car) hold no list of their own: a stowed bag sets `LootBag.StowedIn` to the car's `NetworkObjectId`, and the trunk counts the bags that point at it. A stowed bag is kinematic, hidden and has its colliders off on every machine, and follows the car's `Trunk.LoadPoint` in `LateUpdate`. A car that despawns sends its bags home. Loading and unloading are `Trunk`'s own interaction; getting in with a bag loads it inside `Vehicle.ServerInteract`.
- **Interactions** (TECH §6.3) are `IInteractable` NetworkBehaviours that register in `Interactables` while spawned: `LootBag` (pick up), `Trunk` (load / unload), `Vehicle` (get in), `PlayerHealth` (hold: revive or cuff). `PlayerInteractor` (owner) picks the lowest `InteractPriority`, then the nearest, shows its `Prompt` and sends one RPC naming the behaviour; the server runs `CanInteract` again with `Balance.network.interactRangeSlack` before `ServerInteract` / `ServerHold`. Bots and tests call `PlayerInteractor.Use` / `Hold`. Drop and throw (G) and leaving a car stay on their own keys.
- `LootSpawner` places the Sandbox practice bags and resets them with the match. They stay alongside the store as practice loot until the city replaces the Sandbox.
- **Robbery targets** (`RobberyTarget`, server state: `Ready → Robbing → Emptied`, progress, alarm) are network prefabs spawned by a scene `NetworkPlacer` into plain scene buildings (`TargetSetup` builds both). The target's own script does the work and calls `ServerWork`; the base trips the alarm at a random delay from the start (`RobberyTarget.AlarmTripped`, for heat and the cop map), spawns the bags (`LootBag.Source` = the target) and re-arms at `rearmSeconds` from the start; `MatchManager` re-arms every target on a reset. `ConvenienceStore` is an `InteractKind.Aim` interactable: `PlayerInteractor` holds it while the owner aims (`WeaponHandler.IsAiming`) at a clerk that passes `CanInteract`, and the server re-checks every aimer each frame (range, angle with `Balance.network.aimAngleSlack`, line of sight, gun out). Numbers live in `RobberyTargetDef` (`Data/Targets`).
- **Money** (GDD §3.3–3.4, §4.4–4.5): `MoneyMath` is the pure part (take target, bail, wallet loss, fence payout and demand; EditMode tests). `MatchManager` owns the Crew Take, the take target (set at Prep from the robber count) and every wallet (`MatchPlayer.Wallet`, written only through `ServerFenced` and `ServerPlayerOut`); reaching the target ends the match with the robbers winning. `Fence` is a Hold interactable with one seller at a time: it sells a bag every `sellSeconds` (hands first, then the newest bag in a car whose centre is in its bay) and reports the payout to `MatchManager.ServerFenced`. Demand is replicated as a value plus the server time of the last sale, and every machine works out the current figure (`MoneyMath.DemandAfter`). The heat rules are in `MoneyMath` but the fence passes heat 0 until `HeatSystem` exists (M5.7). `FenceSetup` builds the three fences; a second `NetworkPlacer` spawns them.
- **HUD** (GDD §11): `GameHud` (on the match object, clients only) builds its uGUI canvas in code: clock and Crew Take bar top centre, heat marks with the step timer plus wallet (robbers) or department budget (cops) top right, the interaction prompt lower middle. It reads replicated state only and exposes what it shows for tests (`HudTests`) and the bot. TextMeshPro's Essential Resources are imported under `Assets/TextMesh Pro` (default font LiberationSans SDF). The IMGUI `MatchHud` keeps the phase hint, lobby panel, scoreboard and results; `DevHud` keeps the debug lines (health, ammo, car, carried bag) until they get their own HUD pieces.
- **The host's side of a bot check** (`DevHost`): set the PlayerPrefs key `dev.host` as well, and the main editor takes a team, readies, starts the match once the bot is ready, and skips Prep by itself, so nothing has to be sent to the host while the scenario runs: `cop` just stands at the Station; `robber` plays the robber's side of the bot's `search` mode; `target` stands still, clean, for the bot's `roe` mode, then takes a gun out; `guard` takes the cops and watches the Safehouse wardrobe for 8 s once the robber has heat (the bot's `clothes` mode). Clear both keys afterwards.
- **Burst compilation is off in the editor** on this machine (Jobs → Burst → Enable Compilation, an editor preference shared by both editors): Smart App Control blocks the DLLs Burst compiles ("error code 4551"), and the same code runs without Burst.
- **Before a bot check, open the Sandbox scene.** A PlayMode test run that is cut off (Unity closed, play mode stopped) leaves its `Assets/InitTestScene<guid>.unity` open, and entering play mode in that scene runs the whole PlayMode suite again. Open `Assets/_Game/Scenes/Dev/Sandbox.unity` and delete the leftover scene. The cut-off run can also leave `runInBackground` switched on in Player Settings; put it back.
- **The scenario can look stuck at "Running".** `PlayModeScenarioManager.Stop()` takes some seconds, and longer when the second editor is busy; check `PlayModeScenarioManager.State` is `Idle` before starting again or changing the active scenario.
- **The Unity MCP can attach to the Play Mode Scenario clone.** After a scenario starts, commands may run in the second editor (`Application.dataPath` contains `/Library/VP/`), which can even end up as the host. Guard host-side commands with that check; to get back, quit the clone from inside it (`EditorApplication.Exit`), and the scenario starts it again next time.
- **Heat** (GDD §4.3): `HeatMath` is the pure part (the crime table `AfterCrime` over the `Crime` enum, at least / add, alarm heat by tier, cooling 12 s × level, the search circle; EditMode tests). Changing clothes: the Safehouse `Wardrobe` (its prefab and the Sandbox cabinet come from `SafehouseSetup`) holds the 3 s and then asks `HeatSystem.ServerChangeClothes`, which clears the heat unless the robber is Spotted or a cop can see them. Clean robbers: `TeamMath.LooksClean(viewer, team, heat)` decides who passes for a civilian; `TeamColors.SeenBy` is the look rule built on it and `PlayerAvatar` applies it every frame for the local viewer (`BodyColour`). `HeatSystem` checks every clean robber on the spot-check clock and exposes one a cop has seen with the evidence (`ShowsEvidence`: a weapon out or a bag carried) for `Balance.heat.evidenceSeconds`; `TrunkSearch` (a cop's hold on every vehicle prefab, `VehicleSetup`) reports to `HeatSystem.ServerTrunkSearched`, which exposes the robbers in the car. Exposing writes heat at least N and Spotted. `VehicleMotor.GroundSpeedKmh` measures a car's speed from its replicated motion on machines that do not simulate it (their body is kinematic). Hot cars: `Vehicle` replicates whether it is hot, whether a cop sees it now and where one last did, written only by `HeatSystem`, which marks the car of a robber it finds Spotted, rechecks every hot car's line of sight on the spot-check clock, and on `Vehicle.Entered` spots a robber who gets into a hot car in a cop's sight (`Balance.heat.hotVehicleHeat`). `HeatSystem` (server, on the match object) is the only writer: `ServerReportCrime(robber, crime, position, tier, witness)`, which drops a crime nobody witnessed (an alarm needs no witness; a cop who is the victim is the witness; otherwise some cop must have line of sight now) and returns whether it counted. It listens to `WeaponHandler.ShotFired` (firing a gun), `PlayerHealth.Shot` (a bullet hit an officer), `PlayerHealth.WentDown` (an officer downed), `PlayerHealth.RunOver` and `Pedestrian.RunOver` (hit-and-run); carjacking and hotwire alarms get reported by M7.4. Every robber's crime that needs a witness gets a number and goes out as `HeatSystem.CrimeCommitted` before the cop check, so civilians can phone it in (Witnesses, below); numbers already counted (`_counted`) never count again. Also the line-of-sight check from every cop to every robber with heat (`Balance.heat.spotCheckSeconds`), cooling, and clearing on `MatchManager.Busted` and at Prep/Lobby. Each player's replicated state is `PlayerHeat` (level, Spotted, last known position, and when the trail went cold plus how long it then took to cool, so every machine works out the circle without more traffic). Robbery targets record who worked them (`ServerAddRobber`) and raise `RobberAlarmed` per robber. Fences, bail and arrest pay read `HeatSystem.LevelOf`. `CopMarkers` (match object, cops only) draws Spotted robbers, search circles, tripped alarms, witness calls and hot cars over the world until the map exists (M11.5).
- **Department budget** (GDD §4.2, §5): `MatchManager` owns it too (`DepartmentBudget`, reset at Prep). Arrest pay is added in `ServerPlayerOut` when a cop cuffs; recovery pay in `ServerRecovered`. Recovery is `BagRecovery`, a second interactable on the loot bag prefab (Hold, cops only) beside `LootBag`'s own Press pick-up (robbers only), so each team is offered the one that fits. A sold or recovered bag leaves through `LootBag.ServerRemove`. The individual setup menus do not save; after one, save with `AssetDatabase.SaveAssets` (Run All does).
- **Pedestrians** (GDD §9.1): `PedestrianMath` is the pure part (next sidewalk point, will a car pass close, dodge and flee directions, where one comes back; EditMode tests). `SidewalkGraph` is a scene object of points and links along the sidewalks and crossings, each link a clear straight line. `PedestrianSpawner` spawns `civilians.pedestrianCount` of them along random links when the server starts; they stay all session (one who goes down is reused, which bumps `Life` so clients jump instead of sliding). `Pedestrian` runs only on the server: within `farRange` of a player a `NavMeshAgent` walks it between points; beyond, the agent is off and it slides along its link (far mode). It senses every `senseInterval`: a drawn weapon in clear sight, or a car whose `VehicleMotor.GroundVelocity` (measured from movement on machines that do not simulate it) will pass close. Gunfire comes from `WeaponHandler.ShotFired`. Its pose goes out at `network.aiSendRate` in a `NetworkVariable<Vector4>`; clients lerp from where they show it to each new pose over the time between poses. It is an `IDamageable` (Hitbox child as for players); a car hit is reported by the machine simulating the car (`VehicleHealth.HitPedestrian`) and checked by the server as for players. `Pedestrian.Hurt` (any player's hit, the taser's too) lets `MatchManager` fine a cop; `Pedestrian.RunOver` lets `HeatSystem` report a robber's hit-and-run. Cars carry a `NavMeshObstacle` (carving when stopped) that only the server turns on. The server sees a client's car a little late and its measured speed lags behind a car speeding up, so the dodge look-ahead is 2 s: at 1.5 s a pedestrian stepping aside from a client's car at 69 km/h was still clipped.
- **Witnesses** (GDD §9.1): `Witness` (Heat/) is plain C#: one pedestrian's call (the robber's client id, when it started, the crimes seen with their numbers, where the robber was last seen; `See`, `Tick` → calling / through / dropped) and the rules around it (`PointsAt`, the store's hold-up rule; `Severity`; `AfterCall`, which counts each crime number once); EditMode tests. Each `Pedestrian` holds one and does the sensing on the server: every `senseInterval` it checks its call (the robber must still be in `HeatSystem.LineOfSight(eye, robber, witnessRange)`, which a car the robber sits in does not block), then every drawn gun in sight: a robber's pointed at it within `threatRange`/`threatAngle` scares it (panic, any call dropped), any other robber's gun is the `WeaponSeen` crime (number 0, since "at least 1" never adds up), a cop's only panics it within `seeWeaponRange`. `HeatSystem.CrimeCommitted` brings the other crimes (a shot it can see starts a call instead of a panic). A call is the `Calling` mood, replicated like the others: the agent stops, the pedestrian turns to the robber, and every machine shows the phone. Once a call has lasted `callSeconds` with the robber in sight all along, `HeatSystem.ServerWitnessCall` applies `Witness.AfterCall`, moves the last known position to where the witness last saw the robber, and adds a `WitnessReport` (where, radius, worst crime, until when in network time) to the replicated `HeatSystem.WitnessReports` list, swept once a second and cleared at Prep/Lobby; the pedestrian then panics away from the robber. The bot check is `dev.bot = witness` with `dev.host = cop`.
- **Traffic** (GDD §9.1): `TrafficMath` is the pure part (the light cycle, the amber rule, stopping and bend speeds, turn rank, pure-pursuit steering, whether a siren wants the road, placing a point on a path; EditMode tests). `LaneGraph` is a scene object: lane points and one-way links (right-hand traffic), stop lines with their junction and signal group, and junctions with their phases (bitmasks of groups) and cycle offset. From the links through each junction it works out the movements (stop line, way out, straight/right/left rank) and which of them conflict (paths that cross or share an exit). `LightAt(stop)` is a function of `LaneGraph.Now` (the server time), so every machine shows the same lights with nothing sent; `ForceLight` overrides a group for tests. `SignalHead` lights a pole's lamps from it. `TrafficSpawner` keeps `traffic.carCount` cars driving: it spawns them along the straights when the server starts, clears a wreck once no player is within `replaceMinDistance` and puts a replacement that far from every player, and puts a lost car (stuck or off the road for `stuckSeconds`, or on its roof for `flippedSeconds`) back on a lane the same way; `MatchManager.ServerResetWorld` respawns them all. `TrafficCar` sits on each civilian `Vehicle` prefab and runs only on the server: it keeps a random route a little ahead, senses every `senseInterval` (the path ahead, its bends, the nearest car or person in its lane, where a walker will be in 1 s, the next stop line, sirens) and keeps the one place to stop that asks for the lowest speed now; it drives by setting `VehicleMotor` throttle, steering and handbrake. At a stop line it commits once its front is within a car's reaction distance, and otherwise holds for red, for a movement it must give way to (`MustYield`: a conflicting car in the junction, or one with right of way arriving within `yieldSeconds`) or a blocked exit. A siren that wants the road (`Siren.All`) makes it aim `pullOverOffset` to the right and stop. Beyond `civilians.farRange` of every player it goes kinematic and slides along its route at its own speed with `MovePosition` (far mode), still keeping to lights and queues. While it drives, the server sets the `NetworkTransform` thresholds out of reach so it sends nothing and clients turn theirs off; the pose goes out as described in §2. Each car's `NavMeshObstacle` stays on (carving only while it stands still), as for parked cars: without it pedestrians crossing between queued cars walk into them and turn them round. `Vehicle.CanInteract` refuses anyone while an AI drives (carjacking is M7.4). `Siren` is on the police prefabs: the cop in the driver seat asks to switch it (Q), the server checks seat and team, and the light bar flashes on every machine.
- A host that enters two phases in one frame shows clients only the last one: never rely on a client seeing every phase.
- A server RPC called on the host runs at once, inside the call.
- **Network prefab ids on disk:** a prefab saved by script from a scene object keeps the `GlobalObjectIdHash` it had as that scene object, so several prefabs could share one in their files. NGO recomputes the right id when the asset loads, so the editor was never affected, but `ProjectSetup.RegisterNetworkPrefab` now marks the `NetworkObject` dirty so the real id is saved (fixed 2026-12-15; check with `grep GlobalObjectIdHash` that no two prefabs match).

## 8b. Two people, two computers

The GitHub repository is the meeting point: <https://github.com/smaninder141-debug/stealnrun>. Each person works in their own Claude session on their own machine.

**Setting up a machine (once)**
1. Install Git, Unity Hub and **Unity 6000.4.8f1** (exactly this version) with Windows Build Support.
2. Clone: `git clone https://github.com/smaninder141-debug/stealnrun.git` and open the folder in Unity Hub. The first open rebuilds `Library/` and takes several minutes. Packages, including the Unity AI assistant that provides the MCP bridge, come from `Packages/manifest.json`.
3. Claude Code: open the clone as the project folder and connect the Unity MCP (`unity-mcp`, the relay at `%USERPROFILE%/.unity/relay/relay_win.exe --mcp`, which the Unity AI assistant installs). `CLAUDE.md` and the docs come with the repository; Claude's memory does not, so everything that matters goes in these documents.
4. Push access: the repository owner adds the second person under GitHub → Settings → Collaborators.

**Working side by side**
- **`main` always works.** Each roadmap task is done on its own branch (`m5-2-trunk`), then merged into `main` when its tests pass. Pull `main` before starting anything.
- **Split by roadmap task, never inside one.** Before starting, claim the task: write your name next to it in `ROADMAP.md` and push that one-line change. Whoever pushes the claim first has it.
- **`Current status` in `ROADMAP.md` is the hand-over note** between people and sessions. Update it at the end of every task.
- **Generated files** (`.unity`, `.prefab`, most `.asset`) are rebuilt by `Steal and Run → Setup → Run All`. On a merge conflict in one of them, take either side, run Run All, and commit the result. Never hand-merge them.
- **Tuned numbers** live in `Data/Balance.asset` and the `Data/*/` defs; only one person tunes at a time, and the GDD table changes in the same commit.
- **Playtesting together across the internet** needs the online milestone (M12, Relay join codes). Until then, two machines can only play together on the same network: both open `Scenes/Boot` and press Play (the Sandbox would host by itself); one presses Host, the other types the host's local IP address and presses Join. Both must use the same port (7777 unless a `dev.port` override is set) and the host must allow Unity through the Windows firewall.

## 9. Performance targets

60 fps on a mid-range PC with a full match. Bandwidth under 256 kbit/s per client. Host CPU: all AI in under 4 ms per frame.
