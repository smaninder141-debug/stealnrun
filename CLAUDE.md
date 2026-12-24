# Steal and Run

8-player third-person cops-vs-robbers game in one open city. Unity 6000.4.8f1, URP, Netcode for GameObjects, Input System, AI Navigation.

## Start of every session

1. Read **Current status** at the top of `Docs/ROADMAP.md`. That is where work resumes.
2. Read the GDD section for the task you are about to do.
3. Do that task. Tick it. Update Current status. Commit.

## The documents

- `Docs/GDD.md` — what the game is. Rules, numbers, map. Source of truth for design.
- `Docs/TECH.md` — how it is built. Network model, folders, architecture, workflow.
- `Docs/ROADMAP.md` — order of work with gates.
- `Docs/IDEAS.md` — parking place for anything not in the GDD. Do not build from it.

## Non-negotiables

- One roadmap task at a time, in order.
- **Follow the roadmap's v3 list in its order** (plan change by the user, 2026-12-24: look first, then depth, then the career). Build what the task line says and no more.
- No feature that is not in the GDD. Park it in `Docs/IDEAS.md`.
- **Everything is networked from the first line.** Clients request, the server decides. A feature is not done until it works for a non-host client.
- `MatchManager` owns match state; `HeatSystem` owns heat. Nothing else changes them.
- No gameplay numbers in code; they live in ScriptableObjects under `Assets/_Game/Data`. If a number changes, update the GDD table too.
- Check installed package source in `Library/PackageCache` before using NGO / Services APIs. Do not trust memory.
- Never hand-edit `.unity`, `.prefab` or `.asset` files. Use editor scripts through the Unity MCP.
- After writing scripts: check the Unity console. Zero errors before continuing.
- Art is in production (roadmap v3, Stage 1) to the fidelity target of GDD §14.14. Reference games and screenshots set a quality bar only.
- No new packages or third-party assets without asking the user.
- Everything in the game is original: names, characters, map, art, audio.
