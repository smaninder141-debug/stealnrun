<div align="center">

<img src="https://capsule-render.vercel.app/api?type=waving&height=220&color=0:0f2027,50:203a43,100:f7971e&text=STEAL%20AND%20RUN&fontColor=ffffff&fontSize=64&fontAlignY=38&desc=Rob%20the%20city.%20Lose%20the%20cops.%20Sell%20the%20loot.&descAlignY=60&descSize=20&animation=fadeIn" alt="Steal and Run" width="100%" />

<a href="Docs/GDD.md"><img src="https://readme-typing-svg.demolab.com?font=Fira+Code&weight=600&size=22&duration=2600&pause=900&color=F7971E&center=true&vCenter=true&width=720&lines=8+players.+One+open+city.+15+minutes.;5+robbers+vs+3+cops%2C+backed+by+AI+patrols.;Steal+%E2%86%92+Run+%E2%86%92+Sell.+Then+do+it+louder.;Clients+request.+The+server+decides." alt="8 players. One open city. 15 minutes." /></a>

<br/>

![Unity](https://img.shields.io/badge/Unity-6000.4-000000?style=for-the-badge&logo=unity&logoColor=white)
![Netcode](https://img.shields.io/badge/Netcode_for_GameObjects-2.14-2ea44f?style=for-the-badge)
![URP](https://img.shields.io/badge/URP-17-5c6bc0?style=for-the-badge)
![Platform](https://img.shields.io/badge/PC-Windows-0078D6?style=for-the-badge&logo=windows&logoColor=white)

![Status](https://img.shields.io/badge/status-early_prototype-orange?style=flat-square)
![Last commit](https://img.shields.io/github/last-commit/smaninder141-debug/stealnrun?style=flat-square&color=f7971e)
![Commit activity](https://img.shields.io/github/commit-activity/m/smaninder141-debug/stealnrun?style=flat-square)
![Repo size](https://img.shields.io/github/repo-size/smaninder141-debug/stealnrun?style=flat-square)
![Top language](https://img.shields.io/github/languages/top/smaninder141-debug/stealnrun?style=flat-square)
![Stars](https://img.shields.io/github/stars/smaninder141-debug/stealnrun?style=flat-square)

**[The game](#the-game) · [Progress](#progress) · [Run it](#run-it) · [Controls](#controls) · [How it works](#how-it-works) · [Docs](#documents)**

</div>

---

## The game

An 8-player, third-person, cops-versus-robbers game in one open city. Robbers hit shops, houses, a jewelry store and a bank, stuff the loot in a car, shake off the police, and sell to a fence. Cops — players backed by AI patrols — hunt them down, arrest them and recover the loot.

> [!NOTE]
> **Early prototype.** Everything is greybox (boxes and capsules) in a small test scene. Movement, cars and combat work over the network. The city, robberies, heat, fences and garages are designed in the [GDD](Docs/GDD.md) but not built yet.

```mermaid
flowchart LR
    S(["STEAL<br/>shops, houses,<br/>jewelry, bank"]) --> R(["RUN<br/>shake the heat<br/>on foot or by car"])
    R --> F(["SELL<br/>fences pay less<br/>the more you dump"])
    F -->|"buy guns, armor,<br/>car upgrades"| S
    R -. "caught" .-> B(["BUSTED<br/>bags dropped,<br/>bail off the take"])
    B -. "respawn" .-> S

    style S fill:#f7971e,stroke:#b36b00,color:#000
    style R fill:#203a43,stroke:#0f2027,color:#fff
    style F fill:#2ea44f,stroke:#1b6e33,color:#fff
    style B fill:#b3261e,stroke:#7a1a14,color:#fff
```

<table>
<tr>
<td width="50%" valign="top">

### Robbers

- Hit a target, bag the loot, get it to a fence.
- A clean robber looks like any civilian. A drawn gun or a bag on your back is evidence.
- A sports car outruns anything and holds one bag. A van holds a bank job and outruns nothing.
- Win by reaching the **Crew Take** before time runs out.

</td>
<td width="50%" valign="top">

### Cops

- Information is the weapon: alarms, witness calls, hot vehicles.
- Be sure before you shoot. Hitting a civilian costs the department.
- Tase, down, cuff. Recover the bags.
- Win by keeping the crew under its target for 15 minutes.

</td>
</tr>
</table>

## Progress

<div align="center">

![Milestones](https://img.shields.io/badge/milestones-4_of_18-f7971e?style=for-the-badge)
<img src="https://geps.dev/progress/22?dangerColor=f7971e&warningColor=f7971e&successColor=2ea44f" alt="22 percent" />

</div>

| Phase | Milestone | State |
|---|---|:---:|
| **A · Networked core loop** | M0 Project setup | ✅ |
| | M1 Two players in one world | ✅ |
| | M2 Vehicles | ✅ |
| | M3 Combat | ✅ |
| | M4 Teams and the match | ⏭️ next |
| | M5 Steal → Run → Sell | ⬜ |
| **B · The living city** | M6 Heat, witnesses, hiding in plain sight | ⬜ |
| | M7 Civilians · M8 AI police | ⬜ |
| | M9 Garages and shops · M10 Robbery roster | ⬜ |
| | M11 Brightwater (the map) · M12 Online | ⬜ |
| **C · Make it good** | M13 Art · M14 Audio and juice · M15 UI and onboarding | ⬜ |
| **D · Ship** | M16 Balance and stability · M17 Release | ⬜ |

<details>
<summary><b>What works today, in detail</b></summary>

<br/>

| Area | Built |
|---|---|
| **Networking** | Player-hosted, up to 8 players, connection approval, direct IP |
| **On foot** | Run 5.0 m/s, sprint 7.2 m/s with stamina, crouch, jump, shoulder camera |
| **Vehicles** | Four drivable cars, seats and passengers, ownership hand-off to the driver, crash damage, smoking engines, flat tyres, wrecks |
| **Combat** | Pistol, SMG, shotgun, rifle · server-checked hits · headshots · armor and regeneration · downed, crawl and revive · shooting from the passenger seat · being run over |
| **Tests** | 14 EditMode + 21 PlayMode tests, plus a scripted bot client for two-machine checks |

</details>

The live status and the exact order of work are in [Docs/ROADMAP.md](Docs/ROADMAP.md).

## Run it

**Requires Unity 6000.4.8f1** on Windows. Packages restore by themselves on first open.

```text
1. Clone the repository and open the folder in Unity Hub.
2. Open  Assets/_Game/Scenes/Dev/Sandbox  and press Play.     → you are hosting
3. Menu  Steal and Run → Build → Dev Client (Sandbox)         → builds player 2
4. Run   Builds/DevClient/StealAndRun.exe  while the editor is playing.
         It joins the local host by itself.
```

> [!TIP]
> Prefabs and scenes are generated by code. If something looks missing, run **Steal and Run → Setup → Run All**.

<details>
<summary><b>No second human? Use the bot</b></summary>

<br/>

The dev client can play by itself. Start it with `-bot` and a scenario:

| Flag | What the bot does |
|---|---|
| `-bot drive` | Takes the sedan, drives north, stops, then bails out while moving |
| `-bot fight` | Shoots you down with the pistol, revives you, then stands as a target |
| `-bot passenger` | Waits for you to take the wheel, rides along and shoots from its seat |
| `-bot runover` | Drives the sedan into you |
| `-bot idle` | Just stands there |

Add `-batchmode -nographics -logFile bot.log` to run it without a window; its steps are logged with a `[Bot]` prefix.

</details>

<details>
<summary><b>Tests</b></summary>

<br/>

**Steal and Run → Tests → Run EditMode** or **Run PlayMode**. Results are written to `Temp/test-results.txt`. PlayMode tests drive a virtual keyboard and switch real input devices off while they run.

</details>

## Controls

<div align="center">

| | On foot | In a car |
|---|---|---|
| **Move** | <kbd>W</kbd> <kbd>A</kbd> <kbd>S</kbd> <kbd>D</kbd> | <kbd>W</kbd> <kbd>A</kbd> <kbd>S</kbd> <kbd>D</kbd> |
| **Look** | Mouse | Mouse |
| **Sprint · crouch · jump** | <kbd>Shift</kbd> · <kbd>C</kbd> · <kbd>Space</kbd> | — |
| **Handbrake · flip** | — | <kbd>Space</kbd> · hold <kbd>R</kbd> |
| **Get in / out · revive** | <kbd>E</kbd> · hold <kbd>E</kbd> | <kbd>E</kbd> |
| **Draw weapon · holster** | <kbd>1</kbd>–<kbd>4</kbd> · <kbd>H</kbd> | <kbd>1</kbd>–<kbd>2</kbd> (passengers) |
| **Aim · fire · reload** | Right mouse · left mouse · <kbd>R</kbd> | Left mouse · <kbd>R</kbd> (passengers) |
| **Free the cursor** | <kbd>Esc</kbd> | <kbd>Esc</kbd> |

</div>

## How it works

**Clients request, the server decides.** One player hosts. You move your own character and the car you drive, so controls feel instant; everything that matters to fairness belongs to the server.

```mermaid
sequenceDiagram
    autonumber
    participant C as Shooter (client)
    participant S as Host (server)
    participant O as Everyone else

    C->>C: Raycast, tracer and recoil at once
    C->>S: Shot report: muzzle, pellets, hit point on the target
    S->>S: Check fire rate, ammo, muzzle position,<br/>range, shot line, line of sight
    alt valid
        S->>S: Apply damage (armor first, headshot ×1.5)
        S-->>C: Hit confirmed → hit marker
        S-->>O: Tracers, health, downed state
    else rejected
        S--xC: Nothing happens
    end
```

<details>
<summary><b>Who owns what</b></summary>

<br/>

| Thing | Who decides |
|---|---|
| Your character's movement | You (the server will sanity-check speed) |
| A car's physics | Its driver; an empty car belongs to the server |
| Seats, health, armor, downed and revive | Server |
| Hits and damage | Server, from the shooter's report |
| Money, heat, match state *(planned)* | Server |

</details>

<details>
<summary><b>Tech stack and layout</b></summary>

<br/>

Unity 6 · Universal Render Pipeline · Netcode for GameObjects · Unity Transport · Input System · AI Navigation · Unity Test Framework

```text
Assets/_Game/
  Scripts/    Core, Net, Player, Vehicles, Combat, Match, Editor
  Data/       ScriptableObjects: balance numbers, vehicles, weapons, input
  Prefabs/    Generated by the Setup menu
  Scenes/     Boot, Dev/Sandbox
  Tests/      EditMode and PlayMode tests
Docs/         Design, tech and roadmap
```

No gameplay number lives in code. They sit in ScriptableObjects under `Assets/_Game/Data` and mirror the tables in the GDD.

</details>

## Documents

| | |
|---|---|
| 📘 [**GDD**](Docs/GDD.md) | The game design: rules, numbers, the map |
| 🛠️ [**TECH**](Docs/TECH.md) | How it is built: network model, folders, workflow |
| 🗺️ [**ROADMAP**](Docs/ROADMAP.md) | The order of work, gates and current status |
| 💡 [**IDEAS**](Docs/IDEAS.md) | Parked ideas, not planned work |

<div align="center">

<img src="https://capsule-render.vercel.app/api?type=waving&height=110&color=0:f7971e,50:203a43,100:0f2027&section=footer" alt="" width="100%" />

</div>
