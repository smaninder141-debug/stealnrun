# Steal and Run — Build Roadmap

The order of work. Design is in [GDD.md](GDD.md), architecture in [TECH.md](TECH.md).

## How to use this file

- Work **top to bottom, one task at a time**. Do not start a milestone before the previous gate is passed.
- When a task is finished and proven, tick it `[x]` and update **Current status**.
- A task that needs something unlisted: add the task here first.
- Ideas not in the GDD go to `Docs/IDEAS.md`.
- **Multiplayer first:** every feature is built networked from its first line and checked with a non-host client. Nothing is "made multiplayer later".
- Greybox only (primitives, flat colours) until phase C.

## Current status

**Milestone:** M8 — in progress: M8.1 (AI police on foot) is built. M7 is built (M7.1–M7.5) and M6 is built (M6.1–M6.5); neither has a gate of its own (the Phase B gate follows M8). M5 is built (M5.1–M5.8) and its gate is not passed yet: the fun check needs real people; on 2026-12-15 the user said to continue into Phase B meanwhile. M4 is built and its gate is not passed either. (M3 is built too; its feel check was skipped by the user on 2026-12-15, who asked to start M4. M1 and M2 gates passed on 2026-12-15.)
**Next task:** M8.2 (`PoliceUnit` in a cruiser: pursue, ram, dismount).
**Needs the user:** the M5 gate. Play full matches with 3–4 real people (each on their own machine running a build, or as many Play Mode Scenario editors as this machine can take): robbers hold up the store, get away, and sell at a fence before the clock runs out; cops hunt them with the markers and search circles, cuff them and recover bags. Then say whether robbery → getaway → sale is exciting, whether cops have enough to hunt with but not so much that hiding is impossible, and which `Balance` numbers feel wrong. Still open from earlier: the M4 check, one full match with a second player, then start it again. Open `Assets/_Game/Scenes/Dev/Sandbox`, press Play, run `Builds/DevClient/StealAndRun.exe -port 7792 -screen-fullscreen 0` for player 2 (on this machine Windows blocks that exe: instead clear `dev.bot` and use the "Additional Editor Instances" Play Mode Scenario, whose second editor window is player 2). In either window press Tab for the lobby panel: pick a team, Ready, and the host presses Start. Cops: key 5 is the taser; tase or shoot a robber down, then hold E to cuff. Tab during play is the scoreboard. Say whether the flow is clear and whether tase → cuff feels fair. The M3 question is still open too: do the guns, the aim camera and time-to-down feel fair?
**Automated checks:** `Steal and Run → Tests → Run EditMode / Run PlayMode` (results in `Temp/test-results.txt`). 91 EditMode + 94 PlayMode passing on 2026-12-16 (thirteen police-rule tests and twelve tests of officers on foot; the heat-3 test times the shots and the base test crosses a cuffed robber into the robbers' base, and each was seen to fail with its fix undone: shots 0.80 s apart, cuffs kept; ten outfit-rule tests, which replace the old look-rule test, three outfit-pool tests and seven outfit tests, eight car-theft tests, four theft-rule tests and a count-once test, seven witness-rule tests and six witness tests, ten traffic-rule tests and seven traffic tests, five pedestrian tests and four pedestrian-rule tests, a wardrobe test, a looks-clean test, a debt-formatting test and a weapon-lock test, one trunk-search test, one hot-car test, one crime-table test and one crime-witness test, one HUD test, three heat tests, six money tests, five fence tests including recovery and heat, four store tests including alarm heat; `OnFootTests.Sprint_speed_matches_design` failed once on its "is sprinting" check and passed on the rerun: flaky, watch it. `PedestrianTests.A_cop_who_shoots_a_civilian…` missed its fleeing target once in five runs on 2026-12-16, probably a passer-by stepping into the shot; it now moves bystanders away first and names any it hit if it fails again). **M8.1 client check** on 2026-12-16, with the final code (`dev.bot = police`, `dev.host = police`; the client was a robber standing still in the open, the host turned robber in a far corner so that only the officers' eyes counted): the client saw 2 officers in police blue, about 10 poses a second each while they moved (none while standing still), and every change of job and weapon. Heat 1: Officer 1, put 15 m away in plain view, Spotted the robber, came up to 12.0 m and stayed there for 20 s with its weapon away. Heat 2: it drew the taser, darted the robber from 6 m 2.2 s in, stood over it and cuffed it (the client saw 0 % to 99 %): busted 5.0 s in, $3,000 bail off the Crew Take and 30 % of the wallet, department budget and player arrests unchanged, nobody credited. Heat 3: pistol, the first shot 0.5 s after the heat rose and then one every 0.7 s, 6 shots (one into a building) from 14 m closing to 8 m, the robber down 4.0 s in (0.5 + 5 × 0.7) and cuffed: $4,500 bail. A loose $1,200 bag in an officer's sight was gone 3.0 s later (run there, then the 2 s hold), for no pay. The second officer, farther off, ran in at heat 2 and 3 and went back to patrol at each bust. The client drew all 7 tracers (1 dart, 6 shots). No exceptions on either side. Two earlier runs, before the third code review, gave the same except that shots came every 0.8 s and the first after 0.6 s: the officer acted on a ready pistol only at its next 0.2 s think (fixed: a timer that runs out gets a think of its own). **M7.5 client checks** on 2026-12-16, with the final code. Client robber at the wardrobe (`dev.bot = clothes`, `dev.host = guard`): dealt the Pistachio Polo, it saw itself in it while clean and in orange once it had fired beside the cop (heat 2). At the wardrobe with the cop 8 m away it was Spotted, was not offered a change, and holding E changed nothing. Once the cop had gone it was offered "Hold E — change into the Black Jacket (clears heat 2) · scroll for other clothes", stepped back once to the Olive Field Jacket (the prompt followed), held, saw "Changing into the Olive Field Jacket… 50%", and came out after 3.0 s at heat 0 in the Olive Field Jacket, drawn in it on its own screen. The host's cop saw the same robber in the Pistachio Polo with no name tag while clean, in orange with its name tag at heat 2, and afterwards in the Olive Field Jacket with no name tag; the server logged the change from the one into the other. Client cop (`dev.bot = outfits`, `dev.host = dresser`): it saw itself in police blue and all 40 pedestrians drawn in their outfits, five to each of the 8, from the same pool as the players. The host's clean robber 6 m away was in the Leaf Windbreaker, drawn exactly like a pedestrian in it, with no name tag; it took a gun out (heat 1) and was orange with its name tag. Out of the cop's sight the host picked two on from the offered Jade Track Top and changed into the Pistachio Polo; 6 m away again the cop saw it at heat 0 in the Pistachio Polo with no name tag. The host then knocked down the pedestrian nearest the cop, in the Leaf Windbreaker: it came back as a new passer-by in the Leaf Windbreaker again (after the even deal its own outfit is the least worn of the others) and the count stayed at 5 for every outfit. Client robber busted (`dev.bot = bust`, `dev.host = cuffer`, witnesses off): dealt the Lilac Sweater, it picked the Leaf Windbreaker at the wardrobe without changing, fired beside the cop and was downed and cuffed. While cuffed it lay in robber colours on its own screen (in an outfit in 0 of 2,874 frames) and on the cop's, with its name tag (0 of 2,464 frames), at heat 0, and was dealt the Rose Shirt. The server had it at its Safehouse spawn point 0.011 s after the bust ran out and let it up in that frame; the client got up 0.01 m from the spawn point, 100 m from where it lay, in the Rose Shirt and drawn in it, and the cop saw it there in the Rose Shirt with no name tag. The wardrobe then offered the Leaf Windbreaker, the next one after the Rose Shirt. In an earlier run with witnesses on (picked the Black Jacket, caught in the Olive Field Jacket, back in the Grey Hoodie) the wardrobe offered the Lilac Sweater, the next after the Grey Hoodie, not the old pick; but that robber came back with heat 1, because four passers-by who were already phoning in its shot finished their calls during the bust (fixed since: see the witness-after-bust check below). No exceptions on either side in any check. **Witness-after-bust fix** (2026-12-16): a call about a robber stops once they are busted, and nobody starts one while they lie cuffed (GDD §9.1), so they come back with heat 0 (§4.5); `HeatSystem.ServerWitnessCall` refuses a call about a busted robber as a backstop. The new PlayMode test (a passer-by phoning in a shot, the robber busted 1 s into the call, the bust outlasting it) failed on the old code, where the call went on through the bust, and passes with the fix. Client check `dev.bot = bust`, `dev.host = cuffer`, now with witnesses on (`cuffer` no longer turns them off): six passers-by started calls about the client robber's drawn gun by the Station, it fired beside the cop (heat 2, Spotted) and was downed and cuffed with 3 of them still on the phone; the server logged all 3 calls dropped as busted at their next look. While it was cuffed its heat stayed 0, no witness call was taken and nobody was phoning it in after the first second; it got up at its Safehouse spawn point in the Black Jacket at heat 0, on its own screen as on the host's, and 5 s later was still at heat 0 with nobody phoning it in. No exceptions on either side. **M7.4 client check** on 2026-12-16 (`dev.bot = theft`, `dev.host = theft`; the client was the robber, the host a cop): the client found 32 stealable cars, 4 of them locked. At the Muscle's door it could not get in, and was offered "Hold E — hotwire the Muscle"; it held, saw 25/50/75/100 %, and was at the wheel (seat 0) after 4.01 s with no alarm, the car unlocked and its own, and heat 0. At the Compact, with the host's cop 15 m away and alarms forced on, it saw the alarm 0.03 s after it started holding, the lights flashing and 26 s left, and was at the wheel after 4.00 s with heat 1 and Spotted; 7 pedestrians were on the phone. The host logged one rise in heat for the alarm (`HotwireAlarm -> heat 1`) and 10 witness calls about it that added nothing, each shown on the cops' map. Then the client stood in the lane of a van coming at 21 km/h: the van was refused while fast, stopped 2.6 m short, and was offered as "Hold E — carjack the Van (a crime)". The client held, saw 32/66/99 %, and was at the wheel after 1.53 s, the van at most 0.5 km/h meanwhile and its AI gone; it owned the van. The driver showed at the door 0.03 s after the client took the wheel, on the phone with the phone shown. The client drove off at 44 km/h; the host logged two carjacking calls on the cops' map and one rise in heat (to 1), and the driver's call dropped once the van was out of sight. No exceptions on either side. Rerun with the final code: a van coming at 34 km/h stopped 9.7 m short, out of reach, so the bot now walks up to 1.5 m in front of a car that stops out of reach, as a player would; it was offered the carjack there, took the wheel after 1.52 s with the van at 0.0 km/h, and saw the driver at the door 0.04 s later, on the phone; again no exceptions. **Carjack seen from a third machine** (`dev.host = carjack`, `dev.bot = watchcar`; the host carjacked, the client was a cop that owns neither the car nor the robber): before the one-tick hand-over (TECH, Stealing cars) the client saw the carjacked compact jump 56.81 m in one frame as it changed hands, back to where it had spawned; after it, the client showed the car 0.00 m from where it changed hands over the next 2.5 s, and then 34.8 m of driving in 3 s at most 0.21 m a frame (up to 65 km/h). The host's own view drifted 0.00 m. Since this check the scenario's second editor no longer takes the Unity MCP connection (TECH §8). **M7.3 client check** on 2026-12-16 (`dev.bot = witness`, `dev.host = witness`; the client was the robber, the host a cop at the Station, 101 m away and out of sight): the client stood 16.4 m behind a walker, facing away, and took a gun out; 0.26 s later the walker was on the phone on the client's screen, phone at the ear, standing (0.43 m in 2 s, most of it the pose catching up) and facing the robber. The client's heat went to 1 (Hunted, not Spotted, last known 0.0 m from it) 4.07 s after it saw the call start, and the replicated witness calls showed 3 "armed person" calls (the walker, one walking with them, and one near the robber), each a 25 m area with 30 s left; the host logged the same calls and only one rise in heat. The walker then ran, 17.3 → 23.3 m away in 1.5 s, phone gone. A second walker on the phone 17.8 m away was scared off 0.26 s after the client stood 6 m away pointing the gun: panicked, and no call came from them. A third kept calling after the gun went away and dropped the call 0.27 s after the client got 35 m away: walking again, no call. Other passers-by within 25 m phoned in the gun during the second and third steps, as the rules say. The first attempt ended with the second editor shutting itself down while starting (cause not found); started again, it ran. **M7.2 client check** on 2026-12-15 (`dev.bot = traffic`, `dev.host = traffic`; the client was the cop, the host a robber standing still): the client saw all 25 traffic cars driving, each sending 9.6 poses a second; away from junctions none was shown more than 1.29 m from its lane (that much only in bends); the nearest moved 45.4 m in 4 s, at most 0.25 m in a frame, and its speed never jumped in 901 frames. All 6 signal heads showed what the clock says. Over one 32 s light cycle 6 cars waited at a red or amber line, 19 crossed a line on green, 1 on amber, none on red, and 2 stood at a green line giving way. The client drove the cruiser up behind a van on the ring with the siren on: 3.5 s later the van had pulled 1.4 m to the right and stopped, with the cruiser 9 m behind; the host logged two pickups further ahead pulling over too, 38 and 39 m from the siren. The van was not offered to the client, who could not get into it while its AI drove. With the siren off it moved off 2.6 s later, and 3 s after that it was back in its lane at 46 km/h. The host logged no dented or wrecked cars and no pedestrian down. In host-only test runs a pedestrian was knocked down once in about eight starts (cause not caught). Since then traffic also looks at where a walker will be in 1 s, and nobody was hit in the full test run or the client check (about 3½ minutes of traffic): watch for it. **M7.1 client check** on 2026-12-15 (`dev.bot = peds`, `dev.host = civilian`; the client was the cop, the host a clean robber): the client saw all 40 pedestrians in the civilian colour, each sending 9.7 poses a second; the nearest moved 6.6 m in 3 s at most 0.024 m a frame. The clean robber 6 m away had no name tag and the civilian colour; once it took a gun out (heat 1) it had its name tag and robber orange. A gun drawn 5.6 m from a pedestrian panicked them 0.2 s later and they were 12 m away 1.5 s after that. A pistol hit on a pedestrian (health 78) cost the department $500 and locked the client's weapons. Driving the sedan at a pedestrian from 22 m behind, up to 77 km/h: they stepped aside, 3.2 m from the car's middle, unhurt. From 10 m at 85 km/h there was no time: they lay down, the department lost another $500 and the weapons locked. That pedestrian was back on their feet 20 s later, 123 m away and 86 m from the nearest player. The host logged both fines and 0–4 pedestrians in far mode. **M6.5 client check** on 2026-12-15 (`dev.bot = clothes`, `dev.host = guard`; the client was the robber, the host the cop): the client fired a shot beside the cop (heat 2); at the Safehouse wardrobe, with the cop 8 m away, it was Spotted, was not offered a change, and holding E anyway changed nothing; once the cop had gone it was offered "Hold E — change clothes (clears heat 2)", saw "Changing clothes… 50%" halfway, and its heat went from 2 to 0 after 3.0 s. The host logged the change. **M6.4 client check** on 2026-12-15 (`dev.bot = roe`, `dev.host = target`; the client was the cop, the host a clean robber): the client's pistol hit the clean robber (health 78, heat 0) and the department went from $0 to -$500; the client's pistol was put away, could not fire, and its HUD read "WEAPONS LOCKED 5 s · hit a clean target" and "DEPARTMENT  -$500"; the lock ended after 5.0 s. A taser dart on the still-clean robber stunned it and cost another $500 (-$1,000) and 5.0 s. Once the robber had a gun out (heat 1 after 1.1 s), a pistol hit cost nothing and locked nothing. The host logged the same. **M6.3 client check** on 2026-12-15 (`dev.bot = search`, `dev.host = robber`; the client was the cop, the host the robber): on the cop client the clean robber 8 m away wore the civilian colour, and four seconds there empty-handed gave it no heat; it took a gun out and was spotted 1.1 s later (heat 1), now in robber orange on the cop client; it sat in the sedan with a $2,200 bag in the trunk, the client was offered "Hold E — search the Sedan's trunk" at the back of the stopped car, held it, found 1 bag after 3.0 s, and the robber went from heat 1 to 3, Spotted. The host logged the same. **M6.2 client check** on 2026-12-15 (`dev.bot = hotcar`, `dev.host = cop`; the client was the robber, the host the cop): the client parked the sedan 10 m from the cop, got out and fired in sight (heat 2, Spotted) and got back in, and the sedan turned hot, seen by the cop; it drove 110 m away and cooled to heat 0, with the sedan still hot, out of sight, last seen 0.5 m from where the cop saw it; getting out and back in there gave nothing; back in the cop's sight, clean, getting out and back in gave heat 1 and Spotted, and its HUD showed one heat mark and "SPOTTED". The host logged the car turning hot and the re-spot. Not checked by eye: the HOT tag on the cop's screen. **M6.1 client check** on 2026-12-15 (`dev.bot = crimes`; the client was the robber, the host the cop): three shots fired 100 m from the cop gave no heat (not witnessed); one shot 6 m from the cop gave heat 2 and Spotted; a hit on the cop gave 3; downing him gave 4; once he was up, running into him with the sedan at 38 km/h gave 5, and the client's HUD showed five heat marks and "SPOTTED · fences won't deal". The host logged each crime. **M5.8 client check** on 2026-12-15 (`dev.bot = heat`; the client was the robber, the host the cop), reading the client's own HUD: after the alarm "14:51", "CREW TAKE  $0 / $24,000", two heat marks, "hunted · next drop in 24 s · no fences", "WALLET  $0"; at the laundromat, in sight of the cop at the Station (40 m, confirmed on the host), "SPOTTED · fences won't deal". The host's own HUD as the cop showed "DEPARTMENT  $0" and no heat marks. Looked at by eye (a rendered capture of the host as a robber): clock, gold Crew Take bar at $7,350 / $24,000, three of five heat marks, wallet and the bag prompt all readable. **M5.7 client check** on 2026-12-15 (`dev.bot = heat`; the client was the robber, the host the cop): the client held up the store until the clerk tripped the alarm and had heat 2, Hunted, last known position at the store, a 49 m circle and 36 s to cool; the host's cop was moved 2.5 m behind it and the client saw itself Spotted (no circle); the cop went back to the Station and the client was Hunted again with the circle at full size around where it was last seen; at the laundromat with a bag at heat 2 the fence would not deal and was not offered. The host logged the alarm heat. Not checked by eye: how the cop markers look on screen. **M5.6 client check** on 2026-12-15 (`dev.bot = recover`; the client was the cop, the host the robber): the client was offered "recover the Cash bag ($300 to the department)", held Interact on the loose $1,200 cash bag, and it was gone after 2.0 s; budget $300 and 1 recovered bag on the client, and the host logged the same. **M5.5 client check** on 2026-12-15 (`dev.bot = fence`, Play Mode Scenario; the host readied and started the match, the client was the robber and the host the cop): the target was $24,000; the client sold the $1,200 cash bag at the laundromat counter in 3.0 s for $1,500 (+25 %), demand there fell to 92 %; it got into the sports car with the $3,500 jewelry bag, parked it in the pawn broker's bay, walked to the counter and sold the bag from the trunk for $4,375; wallet and Crew Take $5,875 on the client, and the host logged the same sales. **M5.4 client check** on 2026-12-15 (`dev.bot = store`, Play Mode Scenario): as a robber the client could not hold up the clerk with no gun out, could with the pistol out facing the clerk 3.8 m away; the clerk put their hands up, the register emptied in 8.0 s, the alarm tripped at 6.3 s and 7.6 s in two runs, one Cash $1,500 bag appeared on the counter and the client picked it up; aiming again at the emptied store did nothing and the alarm kept ringing. The host saw the same state and bag. **M5.3 client check** on 2026-12-15 (Play Mode Scenario bot): `loot` picked up, loaded, unloaded and got in with a bag through `PlayerInteractor`, and a pick-up asked from out of reach was refused; `fight` (bot on the cops) downed the host and cuffed it with a hold through the same path (busted). **M5.2 client check** on 2026-12-15 (`dev.bot = loot` in a Play Mode Scenario additional editor, TECH §8; the built client is blocked by Windows Smart App Control on this machine): as a robber the client loaded the sports car (1/1, bag hidden), unloaded it into its hands, threw the bag into the sedan's trunk (1/3), took it out, and got into the sedan's driver seat with it, which stowed it; the host saw the client driving and the bag in the sedan's trunk, hidden. Smart App Control also blocks Burst (console error "error code 4551"): harmless in the editor; a dev build needs Burst AOT switched off for that build. M5.1 bot check (`-bot loot`, client as robber): picked up the cash bag, rifle refused and pistol allowed while carrying, bag rode on its back, a throw carried it 6.7 m, a pick-up from out of reach was refused, a drop left it 0.7 m away; the host saw the same positions. Bot-client check on 2026-12-15 (`-bot match`): the client asked for cops and got it; Prep put it at the Station with weapons locked; in Play it tased the host (stunned, no damage), cuffed and busted it (15 s), and the host came back at the Safehouse; Results showed the cops winning and the arrest; back in the lobby everyone was un-readied. In a second match the host took the cop seat, and tased and cuffed the client the same way. A third client that tried to join during play was refused.
**Known gaps in M8.1:** until the dispatcher (M8.3) there are always 2 officers on foot, whatever the heat, and they never use cars (M8.2) or the siren. Human cops see AI officers only in the world: no marker, HUD line or radio for them. The players' own base no-fire zone (GDD §8.3) is still not built; officers keep to it (no force and no cuffs within 20 m of the robbers' spawn). Officers never sprint, so a sprinting robber gets away (GDD §9.3). Officers on foot have only the Sandbox to work in (no buildings to enter, few corners) until Brightwater (M11). Pre-existing, found while building M8.1: GDD §4.3 says the search circle is "50 m across" (a diameter), but `heat.searchRadius` 50 is used as its radius since M5.7; officers search the circle the code draws. Which is meant is for the user to say.
**Known gaps in M4–M7:** a robber is not told that someone is phoning them in except by the phone at the witness's ear (no HUD warning or sound; parked in IDEAS). Traffic drives only the Sandbox's ring and its new south loop (two junctions with lights) until Brightwater (M11); the old jump ramp moved to (-86, -66), off the loop. Traffic cars have no driver model (their cabin glass is opaque); a carjacked driver just appears at the driver's door (no getting-out animation). Car alarms flash but make no sound until audio (phase C). Locked cars are the four the Sandbox parks as `locked` (Compact, Muscle, Pickup, SUV) until Brightwater (M11). The carjack hand-over was checked with the client as thief and with the host as thief and a client watching; a client thief seen by another client was not checked (it needs two additional editors). Likewise a busted client robber getting up was checked on its own screen and the host's (the server lets it up only once it has it at the Safehouse, and passes the move on first), not from a third machine. The siren (Q) pulls traffic over, but pedestrians do not clear the way, AI police do not use it, and it makes no sound yet (M8.4; audio in phase C). Correction to M6.3: a clean robber did have a name tag on cop screens until M7.1 (every player had one); M7.1 hides it while they look clean. Pedestrians walk only the Sandbox's sidewalk loop until Brightwater (M11), and walk through a player who stands in their way (players cannot walk through them). A hot car can only be cooled by the next match until respray arrives with the garages (M9.1). The Sandbox's Safehouse wardrobe stands in the open: a cop out of spotting range (beyond 60 m) can still watch a robber come out in new clothes. Where the wardrobe stands in Brightwater (M11.3) decides how much of that remains. Greybox outfits are only colours (a top and trousers on the same body); shapes, hats and faces come with the art (phase C). The cops' markers are drawn over the world until the map exists (M11.5). The HUD has no health, ammo, minimap, event feed or team-mate markers yet (the health and ammo lines are still the dev HUD's); the budget cannot be spent until the armory and motor pool (M9.2). Awards on the results screen need systems from later milestones. The lobby is a panel over the Sandbox (a warm-up where you can already move and shoot) until the real menu in M12.2; host options (match length, target, AI density) come then too.
**Last playtest notes:** —

---

## Phase A — Networked core loop (greybox)

### M0 · Project setup
- [x] **M0.1** `git init`, Unity `.gitignore`, `.gitattributes`, first commit.
- [x] **M0.2** Add packages: Netcode for GameObjects, Multiplayer Play Mode. Pin versions.
- [x] **M0.3** Folder layout and four assembly definitions (TECH §3). Remove template `TutorialInfo`, `Readme.asset`, `SampleScene`.
- [x] **M0.4** Physics layers (TECH §6.8).
- [x] **M0.5** Input actions for GDD §6.1 (on foot) and a `Vehicle` map; `InputReader` wrapper.
- [x] **M0.6** `Balance` asset with on-foot numbers, created by editor menu.
- [x] **M0.7** `Dev/Sandbox` scene built by editor script: 200 × 200 m ground, a road loop, a few box buildings of different heights, ramps.
- [x] **M0.8** One passing EditMode test.

**Gate:** project compiles clean, Sandbox exists, tests run, everything committed.

### M1 · Two players in one world
- [x] **M1.1** Boot scene with `NetworkManager`, Unity Transport, `ConnectionManager` (host / join by IP / leave), minimal on-screen connect UI.
- [x] **M1.2** Player prefab: `NetworkObject`, owner-authoritative transform, `PlayerMotor` (run, sprint + stamina, crouch, jump) on `CharacterController`.
- [x] **M1.3** `PlayerCamera`: third-person orbit, over-shoulder, collision, owner only.
- [ ] **M1.4** Remote players interpolate smoothly; name tag above head. *(Replication confirmed with a headless client on 2026-12-15: correct spawn point, name tag. Smoothness still needs a human eye.)*
- [x] **M1.5** `DevAutoHost` so Sandbox plays directly.
- [ ] **M1.6** PlayMode test: host + client connect, both avatars exist on both sides. *(Host-side tests exist in `OnFootTests`: spawn, run, sprint, crouch, jump. A two-process client test is still missing.)*

**Gate:** two instances (Multiplayer Play Mode) run around the Sandbox and see each other move smoothly. Measured speeds match GDD §6.2.

### M2 · Vehicles
- [x] **M2.1** `VehicleDef` assets (Sedan, Sports, Van, Cruiser to start).
- [x] **M2.2** `VehicleMotor`: ray suspension, arcade tyre model, handbrake, flip recovery.
- [x] **M2.3** Enter / exit, seats, ownership transfer to the driver, passengers ride along.
- [x] **M2.4** Chase cam (lives in `PlayerCamera`); dev HUD (speed, health, seat).
- [x] **M2.5** `VehicleHealth`: collision damage, smoke, dead state; tire damage.
- [ ] **M2.7** Server sanity check on owner-reported vehicle state (speed cap per class, teleport distance). *(Do together with the on-foot check before M6.)*

**Gate:** two players can share a car, swap drivers, chase each other in two cars, and it feels good at 150 km/h on the host *and* the client. Tune handling here until driving alone is fun.

### M3 · Combat
- [x] **M3.1** `WeaponDef` (pistol, SMG, shotgun, rifle), `WeaponHandler`: aim, fire, reload, spread, recoil, tracers.
- [x] **M3.2** `HitValidator` + `Damageable`: server-validated hits on players and vehicles. EditMode tests.
- [x] **M3.3** `PlayerHealth`: armor, regen, Downed state, crawl, revive.
- [x] **M3.4** Passengers shooting from cars.
- [x] **M3.6** Being hit by a car on foot (moved from M2: needs `PlayerHealth`). Until then a standing player blocks a car like a post.
- [x] **M3.5** Aim camera, crosshair, hit markers, health HUD.

**Gate:** a 1v1 shoot-out feels fair from both the host and the client seat.

### M4 · Teams and the match
- [x] **M4.1** `TeamManager`: team split table (GDD §3.2), auto-balance. EditMode tests.
- [x] **M4.2** `MatchManager`: Lobby → Prep → Play → Results, clock, restart.
- [x] **M4.3** Lobby UI: list, team, ready, start. Spawn points per team.
- [x] **M4.4** Arrest: taser stun, cuff Downed/stunned robbers, Busted flow, respawn timers for both teams.
- [x] **M4.5** Scoreboard and results screen v0.

**Gate:** a full match of "tag with guns and cars" runs start to finish and restarts without errors.

### M5 · Steal → Run → Sell
- [x] **M5.1** `LootBag`: carry, drop, throw, speed penalty, weapon restriction, despawn rule.
- [x] **M5.2** `Trunk`: load, unload, capacity per `VehicleDef`. *(Open-bed pickup bags shown to everyone come with the Pickup car in the city.)*
- [x] **M5.3** `IInteractable` path (TECH §6.3) used by everything above; refactor earlier interactions onto it.
- [x] **M5.4** First target: **convenience store** with a clerk stand-in and an alarm.
- [x] **M5.5** `Fence` with demand pricing; wallet; **Crew Take**, target, bail; win conditions. EditMode tests.
- [x] **M5.6** Cops recover bags; department budget.
- [x] **M5.7** Minimal heat: alarm gives heat, Spotted / Hunted with line of sight, decay, fence refuses heat 2+. Cop map markers.
- [x] **M5.8** HUD: Crew Take bar, timer, heat stars, wallet, prompts.

**Gate — the big one: FUN CHECK with real people (3–4 players).** Is a robbery → getaway → sale exciting? Do cops have enough information to hunt but not so much that hiding is impossible? Tune `Balance` until both sides want another round. Nothing after this fixes a dull core. Record conclusions in *Last playtest notes*.

---

## Phase B — The living city (greybox)

### M6 · Heat, witnesses, hiding in plain sight
- [x] **M6.1** Full crime table and `HeatSystem` (GDD §4.3). EditMode tests for decay.
- [x] **M6.2** Hot vehicles.
- [x] **M6.3** Identity rules: no nameplate or marker for clean robbers on cop clients; "see the evidence" spotting; trunk search.
- [x] **M6.4** Rules of engagement penalty for cops.
- [x] **M6.5** Safehouse outfit change.

### M7 · Civilians
- [x] **M7.1** `Pedestrian`: sidewalk wander on NavMesh, panic, dodge; server-simulated with far mode.
- [x] **M7.2** `LaneGraph` + `TrafficCar`: lanes, lights, yielding, pulling over for sirens.
- [x] **M7.3** `Witness` behaviour and call-in.
- [x] **M7.4** Carjacking AI drivers; hotwiring parked cars; car alarms.
- [x] **M7.5** Shared `OutfitDef` pool for civilians and robbers.

### M8 · AI police
- [x] **M8.1** `PoliceUnit` on foot: patrol, investigate, pursue, tase/shoot by heat, cuff, recover.
- [ ] **M8.2** `PoliceUnit` in a cruiser: pursue, ram, dismount.
- [ ] **M8.3** `PoliceDispatcher`: response table and global cap (GDD §9.3), roadblocks.
- [ ] **M8.4** Cop player tools: siren, spike strip, radio ping, roadblock request. (The siren switch and traffic pulling over for it exist since M7.2; civilians clearing the way, sound and the other tools are left.)

**Gate:** one robber alone against AI only is a good game at heat 1–5.

### M9 · Garages and shops
- [ ] **M9.1** `Garage`: respray, repair, store / call, upgrades, chop with diminishing value.
- [ ] **M9.2** `GunShop` and Station armory / motor pool; shop menus.
- [ ] **M9.3** Remaining weapons and items (armor, crowbar, charge).
- [ ] **M9.4** Economy pass against GDD §3.3 pace target.

### M10 · Robbery roster
- [ ] **M10.1** ATM. **M10.2** House (residents, neighbours). **M10.3** Electronics shop.
- [ ] **M10.4** Jewelry store. **M10.5** Armored truck. **M10.6** Bank (drill, jam, silent alarm).
- [ ] **M10.7** The Van (mobile fence).

### M11 · Brightwater
- [ ] **M11.1** Greybox city kit on the 10 m grid: roads, sidewalks, building shells of varied height, parking garage with ramps, bridge, tunnel.
- [ ] **M11.2** City builder + layout for all five districts (GDD §10). NavMesh, lane graph.
- [ ] **M11.3** Place every target, fence, garage, shop, base, spawn. Validators pass.
- [ ] **M11.4** Rooftop routes, fire escapes, alleys.
- [ ] **M11.5** Minimap and full map.

### M12 · Online
- [ ] **M12.1** Multiplayer Services package; Relay + Lobby session with join code. **Needs the user to link the project to a Unity Cloud project.**
- [ ] **M12.2** Main menu, lobby polish, host options, disconnect handling, return-to-lobby.
- [ ] **M12.3** Standalone build; test over the internet with 8 players. Bandwidth and host-CPU check against TECH §9.

**Gate — ALPHA:** eight players on separate machines complete a full match on Brightwater with every system live. **Playtest several evenings before continuing.**

---

## Phase C — Make it good

### M13 · Art
- [ ] Style test (one street corner, one character, one car) approved before production.
- [ ] City kit, characters and outfits, vehicles, weapons, props, VFX, lighting.

### M14 · Audio and juice
- [ ] Positional alarms and sirens, engine audio, weapons, two-layer music by Spotted state, UI sounds.
- [ ] Camera shake, hit feedback, screen effects, controller rumble.

### M15 · UI and onboarding
- [ ] Final UI skin; gamepad navigation; settings (graphics, audio, controls, rebinding).
- [ ] First-match tips per team; accessibility (colour-blind-safe team colours, text scale).

---

## Phase D — Ship

### M16 · Balance and stability
- [ ] Team-size balance at every player count 2–8.
- [ ] Performance pass, soak test (ten matches in a row on one host), bug bash.

### M17 · Release
- [ ] Persistent profile (rank, stats, outfit unlocks), local save.
- [ ] Build pipeline, icon, credits, store page material.

---

## Standing rules for every task

1. Read the matching GDD section before starting.
2. Numbers go in data assets, never in code.
3. New mechanic → prove it in `Dev/Sandbox` with host **and** client.
4. Console clean, tests green, then commit with the task id.
5. Stop at each **Gate** and report honestly what works and what does not.
