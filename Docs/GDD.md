# Steal and Run — Game Design Document

Version 3.0 · 2026-12-24 · Source of truth for *what* the game is.
Companion docs: [TECH.md](TECH.md) (how it is built) · [ROADMAP.md](ROADMAP.md) (in what order).

Version 3.0 adds section 14, the big package: more weapons, items, tools, heists, police play, a career between matches, and the fidelity target. Version 2.0 replaced the single-player top-down design. All numbers are **starting values**: they live in data assets and are tuned in playtests. When a number changes in the game, change it here too.

---

## 1. The game in one breath

**Rob the city. Lose the cops. Sell the loot.**

An 8-player, third-person, cops-versus-robbers game in one open city. Robbers hit shops, houses, a jewelry store and a bank, stuff the loot in a car, shake off the police, and sell to a fence. Cops — players backed by AI patrols — hunt them down, arrest them and recover the loot. One match is 15 minutes.

| | |
|---|---|
| Genre | Multiplayer open-city crime action (asymmetric teams) |
| Camera | Third person: over-the-shoulder on foot, chase camera in cars |
| Players | 2–8 online. 8 = 5 robbers vs 3 cops |
| Match | 15 minutes, lobby → match → results → lobby |
| Platform | PC (keyboard + mouse, gamepad) |
| Engine | Unity 6 (6000.4), URP, Netcode for GameObjects |
| Tone | Bright, arcade, cheeky. Stylised, no gore. Downed players are arrested or revived, not killed |

### Decisions I made (change these first if they are wrong)
1. **Player-hosted matches** (one player is the server) with join codes. No dedicated servers.
2. **Match-scoped economy.** Cash, guns and cars reset every match. A career between matches (Stash, unlocks, owned gear, hideout) is designed in section 14.7 and built after the loop has its depth.
3. **Arcade, not simulation.** Cars grip and drift, guns are easy to use, nobody stays dead.
4. **Only robbery targets and service buildings have interiors.** The rest of the city is solid shells you can climb in places.

## 2. Design pillars

Every feature must serve at least one pillar, otherwise it goes to `IDEAS.md`.

1. **Steal → Run → Sell.** Loot is worth nothing until it is fenced, and a fence will not deal with someone the police are chasing. Every robbery therefore creates a getaway. This is the loop the whole game is tuned around.
2. **Greed versus speed.** Loot is physical bags. One bag on foot slows you. More bags need a bigger, slower car, more crew, or more trips.
3. **Hide in plain sight.** A robber with no heat looks like any AI civilian to the cops: they wear the same clothes. Crime, witnesses and visible loot blow that cover. Cops must find the wolves among the sheep; robbers must act normal until they don't.
4. **A city that reacts.** Civilians witness and call it in, traffic gets in the way, AI police escalate with heat. The city is a system, not a backdrop.
5. **Every system feeds the loop.** Cars, guns, garages and fences each have one clear job in Steal → Run → Sell. Nothing is a side game.

## 3. The match

### 3.1 Flow
`Lobby → Prep (30 s) → Play (15:00) → Results (20 s) → Lobby`

- **Lobby:** players join by code, pick a team or auto-balance, ready up. Host sets options (match length, target, AI density).
- **Prep:** robbers spawn at the Safehouse, cops at the Police Station. Everyone picks a starting loadout. Robbers cannot commit crimes yet. Each robber starts the match in an outfit from the civilians' (section 9.2), dealt so that as few robbers as possible share one.
- **Play:** the loop.
- **Results:** winner, scoreboard, awards (Biggest Score, Top Cop, Getaway Driver, Most Wanted).
- Nobody can fire, tase or cuff during Prep or Results.
- The host starts the match once every player is ready. Joining is possible in the Lobby only.
- Starting a match, and returning to the Lobby, puts every car back where it was parked (repaired, empty) and every player at their spawn point with full health and full magazines.

### 3.2 Teams

| Players | 2 | 3 | 4 | 5 | 6 | 7 | 8 |
|---|---|---|---|---|---|---|---|
| Cops | 1 | 1 | 1 | 2 | 2 | 3 | 3 |
| Robbers | 1 | 2 | 3 | 3 | 4 | 4 | 5 |

AI police fill the gap: fewer human cops means more AI units (section 9.3).

- In the Lobby a player asks for Robbers, Cops or "any team". A wish is granted while that team has room, earlier joiners first; everyone else fills the remaining seats. Changing your wish un-readies you.
- Teams are fixed once the match starts. A player alone (development only) is a robber.

### 3.3 Winning — the Crew Take
One number decides the match: the **Crew Take**, the total value the robbers have fenced.

- **Robbers win** the moment the Crew Take reaches the **target** (`$24,000 × number of robbers`; $120,000 at five).
- **Cops win** if the timer runs out first.
- Every arrest subtracts **bail** from the Crew Take: `$1,500 × the robber's heat level` (minimum $1,500). The Crew Take never goes below $0.
- The Crew Take bar and timer are always on everyone's HUD. Both teams always know who is ahead.

Reference pace: a competent crew should reach about 110 % of the target in 15 minutes against no human cops, and about 80 % against competent cops. Tune loot values to hit that.

### 3.4 Personal money
- **Robbers:** fencing a bag pays its value into the seller's **wallet** (and counts fully toward the Crew Take). Wallet buys guns, armor, car services. Spending never lowers the Crew Take.
- **Cops:** arrests and recovered loot pay into a shared **department budget** that buys better guns and vehicles.

## 4. The robber loop

```
        ┌─────────────── spend: guns, armor, car upgrades ◄───────────────┐
        ▼                                                                  │
   Scout a target ─► STEAL (fill bags) ─► load the car ─► RUN (lose heat) ─► SELL at a fence
        ▲                  │ alarm, witnesses                 │ caught            │
        │                  ▼                                  ▼                   │
        └───── respawn ◄── Busted: lose bags, bail off the Crew Take              │
        └─────────────────────────────────────────────────────────────────────────┘
```

### 4.1 Robbery targets

| Tier | Target | On map | How | Bags | Value per bag | Alarm | Re-arms |
|---|---|---|---|---|---|---|---|
| 1 | Parked car | many | Hotwire 4 s, drive to a chop shop | — | $800–4,000 (the car) | 40 % car alarm | — |
| 1 | ATM | 6 | Crowbar 10 s, loud | 1 | $1,200 | on start | 4 min |
| 1 | Convenience store | 4 | Aim a gun at the clerk; register empties over 8 s | 1 | $1,500 | clerk presses it after 5–12 s | 4 min |
| 1 | House | 10 | Pick the door 5 s (or break a window: loud); collect valuables | 2 | $1,800 | only if a resident or neighbour notices | 5 min |
| 2 | Electronics shop | 2 | Smash the shutter 6 s, grab stock | 3 | $2,500 | instant | 5 min |
| 2 | Jewelry store | 1 | Smash 6 display cases, 2 s each | 4 | $4,000 | instant | 6 min |
| 2 | Armored truck | 1 roaming | Stop it, blow the rear doors (charge, 8 s fuse) | 4 | $4,500 | instant, heat 3 | 6 min |
| 3 | Bank | 1 | Control the lobby, drill the vault 60 s (drill can jam; someone must restart it), carry bags out | 10 | $6,000 | silent alarm at 15 s | 8 min |

- Totals are deliberately more than one car can carry in comfort (pillar 2).
- A target being robbed shows on the **cop** map only once its alarm trips.
- Tier 3 is designed for 3+ robbers: one drills, one watches the door, one drives.
- **Convenience store hold-up:** aim a gun at the clerk from within 8 m, the clerk within 25° of where you face, nothing solid in between (cops cannot). The register empties only while a gun is on the clerk (stop and it pauses). The clerk presses the alarm 5–12 s after the hold-up starts, whatever the robbers do next. The alarm rings until the store re-arms, 4 min after the hold-up started; the bag appears on the counter.
- **Jewelry store:** hold Interact at a display case, within 1.6 m of its front, for 2 s to smash it; one robber per case, so a crew empties the store faster. The alarm rings when the first case is started. When the sixth case breaks the four bags appear in front of the counter. Robbers only; no tool needed.
- **Bank, basic for now (ROADMAP M23 for the drill):** aim a gun at the teller, as at the convenience store, and the robbery starts. The vault opens by itself 60 s later, whoever stays; its 10 bags lie inside. The silent alarm trips 15 s after the start: no light or bell, only the cops' map shows it. Robbers within 30 m of the bank see the vault's countdown.
- **Re-arm** counts from the start of the robbery. A target's bag that times out (section 4.2) goes back to the target: it is gone and nobody is paid.

### 4.2 Loot bags
- Loot is a **physical, networked duffel bag** with a category (Cash, Jewelry, Electronics, Valuables) and a value.
- **On foot:** you carry one bag. Speed ×0.75, no sprint, pistols only. Throw it (short arc) into a trunk, over a fence, to a friend.
- **In cars:** bags go in the trunk (section 7). Open-bed pickups show their bags to everyone.
- Pick up with Interact within 2 m. G drops it at your feet; aim + G throws it (about 7 m on flat ground). A thrown bag never passes through walls.
- Going down or being busted drops the bag. Cops cannot carry bags; they recover them (below).
- **Trunks:** stand within 1.8 m of the middle of a car's back and press Interact to put the bag in, or, hands empty, to take the newest bag out. A bag thrown so that it hits the back third of a car with room lands in the trunk. Getting into a car with a bag in hand puts the bag in that car's trunk; with the trunk full you cannot get in until you drop it. Bags in a trunk are out of sight, never time out, and ride with the car; a wrecked car keeps its bags (they can still be taken out) but takes no more.
- A dropped bag stays in the world for 90 s, then returns to its source (no payout for anyone).
- **Cops recover** a bag by holding Interact on it for 2 s: it is removed and the department earns 25 % of its value.
  - Only a bag lying loose (not carried, not in a trunk), within 2 m, on foot, one cop at a time per bag, and only while the match is being played. Walking out of reach stops it.
  - AI officers recover bags the same way, but the department earns nothing for them (section 9.3).

### 4.3 Heat (the wanted level)
Each robber has **heat 0–5**. Heat is how hard the city is looking for you.

| Crime (must be witnessed or alarmed) | Heat |
|---|---|
| Weapon out in public, seen by a witness who phones it in | at least 1 |
| Carjacking, hotwire with alarm, hit-and-run | +1 |
| Robbery alarm trips (tier 1 / 2 / 3) | at least 2 / 3 / 4 |
| Firing a gun | at least 2 |
| Shooting at police | at least 3 |
| Downing an officer | +1 (max 5) |

- **Witnessed** means a cop (player or AI) has line of sight to the robber when it happens, or the victim is the officer, or a civilian who saw it phones it in (section 9.1).
- **Hit-and-run** is a car hitting a player, an AI officer or a civilian hard enough to hurt them.
- **Shooting at police** is a shot that hits an officer; a miss is just firing a gun. Downing that officer adds its +1 on top, so shooting a cop down from heat 0 gives heat 4.
- **Carjacking** and **hotwire with alarm** follow section 7: the carjacked driver sees the carjacking, and hotwire with alarm is being at or in a car while its alarm rings. A car alarm is not a robbery alarm and gives no heat of its own. Both, and a weapon out, are phoned in by civilians (section 9.1); a cop who sees a weapon out exposes the robber instead (section 5).

**Being seen:**
- **Spotted** — a cop (player or AI) has line of sight. You are live on the cops' map with a marker over your head.
  - Line of sight: a cop who is not downed or busted, within **60 m**, with nothing solid between their eyes and yours. The cars the two of you sit in do not block it. Only a robber with heat can be Spotted.
- **Hunted** — nobody sees you. Cops see only your last known position as a shrinking search circle.
  - The circle is **50 m** across the last known position (where a cop last saw you, or where your latest crime was reported) when the trail goes cold, and shrinks to nothing as your heat cools to 0.
- A robbery alarm gives its heat to every robber who worked the target in that robbery, when it trips, and to anyone who joins in while it rings.
- Heat is 0 at the start of every match.
- Heat drops one level for every `12 s × current level` spent Hunted (from 5 to 0 takes 180 s). Being Spotted resets the current step.
- A **vehicle** you were Spotted in becomes *hot*: getting back in it while any cop sees the car re-spots you. Switch cars or respray.
  - A car turns hot when a robber with heat is Spotted while sitting in it (any seat). It stays hot until it is resprayed (section 8.2) or the next match starts.
  - Getting into a hot car (any seat) while a cop has line of sight to it (60 m, nothing solid between) makes you Spotted and raises your heat to at least **1**.
  - Cops see a hot car as a tag over it while one of them can see it, and otherwise at the spot where a cop last saw it.

**Faster ways down:** respray at a garage (section 8.2), or change clothes at the Safehouse (clears all heat; not while Spotted).
- Changing clothes: hold Interact for **3 s** at the Safehouse wardrobe, within **1.8 m** of its doors. Only a robber with heat, on foot, while the match is being played; one robber at a time.
  - It does not start while you are Spotted, and being Spotted during the 3 s stops it. A cop who can see you when it finishes stops it too.
  - It clears heat and changes your outfit; bags, weapons and hot cars stay as they are. You come out in another of the civilians' outfits (section 9.2), never the one you went in with: the next one in the pool after yours, unless you pick another first with next / previous (scroll, D-pad left / right) while the change is offered. The prompt names it: "Hold E — change into the Grey Hoodie (clears heat 2) · scroll for other clothes".

### 4.4 Fences (pillar 1)
Loot only counts when sold.

| Fence | Where | Bonus |
|---|---|---|
| Pawn broker | Downtown back alley | Jewelry +25 % |
| Laundromat | Midtown | Cash +25 % |
| Dock container | Industrial docks | Electronics, Valuables +25 % |
| **The Van** | Moves every 3 minutes between 6 spots; only robbers see it | none, but cops don't know where it is |

- Sell by carrying a bag to the counter, or parking in the fence bay and holding Interact: 3 s per bag.
  - You always hold Interact at the counter (within 2.5 m), on foot. Keep holding to go on selling: the bag in your hands first, then the bags in the trunk of a car parked in the bay, newest first. One seller at a time per counter.
  - Fences deal only while the match is being played (not in the lobby warm-up, Prep or Results).
- **A fence will not deal while you are Spotted or at heat 2+.** At heat 1 they pay 80 %.
- **Demand:** each bag sold to a fence lowers that fence's price by 8 % (floor 60 %), recovering 2 % every 10 s. The 8 % and 2 % are points (100 % → 92 % → 84 %), and the 10 s count from that fence's last sale. Dumping ten bank bags at one fence is a waste; splitting up is a risk.
- Fixed fences are known to cops, so they can be staked out. The Van exists so camping three doors can never lock the robbers out.

### 4.5 Getting busted
- At 0 health a robber is **Downed** for 20 s: can crawl, cannot act.
- A teammate **revives** in 4 s (back at 40 health).
- A cop **cuffs** in 2 s, from within 2.2 m, by holding Interact. A tased robber (stunned 4 s) can be cuffed without being shot. The cuffing stops if the robber gets up, or the cop moves away, is downed or stunned. AI officers cuff by the same rule and also tackle (section 9.3).
- While busted the robber lies where they were caught and cannot move, act or be hurt. They lie in robber colours, never in their outfit, though their heat is 0.
- Cuffed, or the timer runs out → **Busted**: bags dropped, 30 % of wallet lost, bail off the Crew Take, respawn at the Safehouse after 15 s with heat 0, in other clothes: the outfit the fewest other robbers wear, never the one they were caught in. They get up only once they are at the Safehouse, so the cop who caught them never sees what they come back in.

## 5. The cop loop

```
Patrol / stake out ─► alarm or witness call on the map ─► respond ─► chase ─► tase or down ─► cuff ─► recover bags
        ▲                                                                                              │
        └──────────────── budget: better guns, faster cars, spike strips ◄───────────────────────────┘
```

- **Information is the cop's weapon.** The map shows alarms (with target tier), witness calls (approximate area), Spotted robbers (live), Hunted robbers (search circle) and hot vehicles.
- **Clean robbers are invisible.** A robber at heat 0 has no nameplate and no map marker and looks like a civilian. Cops can expose them:
  - **See the evidence:** looking at a player who has a weapon out or a bag on their back for 1 s spots them (heat becomes at least 1).
  - **Search a trunk:** hold Interact on a stopped car's trunk for 3 s. Bags inside → the occupants get heat 3.
  - On a cop's screen a clean robber wears their outfit, drawn exactly like a pedestrian in the same clothes; once they have heat they wear the robbers' orange, head to foot. Robbers always see each other in orange, and a robber sees themselves as the cops see them. Cops wear police blue. In the Lobby everyone wears their team colour.
  - "Looking at" means the same line of sight as being Spotted (a cop who is up, within 60 m, nothing solid between); which way the cop faces does not matter. The second must be unbroken. Exposed this way, or by a search, the robber is also Spotted.
  - A trunk search needs a cop on foot at the back of the car, the car going slower than **5 km/h**, and the match being played; one cop at a time per car. It takes nothing out; the cop learns how many bags are inside. Bags in an empty car give nobody heat.
- **Rules of engagement:** damaging a civilian or a clean player costs the department $500 and locks the cop's weapons for 5 s. Cops must be sure before they shoot. AI officers are never fined: they hold fire unless only the robber they are after can be hit (section 9.3).
  - A clean player is a robber at heat 0. A cop's bullet, taser dart or car counts. The taser does no damage, but it still counts as a shot at someone. Hitting another cop does not count.
  - One fine per lock: all the pellets of one shotgun blast, or a second hit while the weapons are already locked, cost $500 once.
  - Locked weapons are put away and none can be drawn, the taser included. The cop's HUD shows "WEAPONS LOCKED" with the seconds left.
  - Only while the match is being played. The fine may take the budget below $0; the HUD shows a debt as "-$500".
- **Arrest pay:** `$500 + $300 × heat` to the budget. Recovered bag: 25 % of its value. Paid only for a cuff during play (a robber whose downed timer runs out pays nothing). The budget starts each match at $0. AI officers' arrests and recoveries pay nothing (section 9.3).
- **Downed cops** are revived by a teammate (4 s) or respawn at the Station after 10 s. No other penalty; whoever downed them gains heat.
- **Tools:** taser, pistol, siren (AI traffic pulls over; civilians clear the way), spike strip (2 charges, shreds tires), radio ping (mark a spot for the team), request roadblock (AI blocks one bridge or avenue for 45 s, 90 s cooldown).

## 6. On foot

### 6.1 Controls

| Action | Keyboard / mouse | Gamepad |
|---|---|---|
| Move / look | WASD / mouse | Left / right stick |
| Sprint | Shift | L3 |
| Crouch | C | B |
| Jump / vault | Space | A |
| Aim | Right mouse | LT |
| Fire | Left mouse | RT |
| Reload | R | X |
| Interact / enter vehicle | E (tap or hold) | Y |
| Weapon slot / next / holster | 1–5 (same key again holsters), scroll, H | D-pad left / right, down |
| Throw / drop bag | G | RB |
| Siren (cop at the wheel) | Q | D-pad up |
| Request a roadblock (cops) | B | — (later) |
| Map · Scoreboard | M · Tab | Back · hold Back |
| Voice / ping | V / middle mouse | LB |

At the Safehouse wardrobe, while a change of clothes is offered, next / previous pick the outfit instead of switching weapons (section 4.3).

### 6.2 Movement

| | Speed | |
|---|---|---|
| Walk (aiming, crouch-walk) | 2.2 m/s | |
| Run (default) | 5.0 m/s | |
| Sprint | 7.2 m/s | 8 s stamina, refills in 5 s after 1 s rest |
| Carrying a bag | ×0.75, no sprint | |
| Jump | 1.1 m high | Vault obstacles up to 1.2 m, climb ledges up to 2.2 m |

Responsive first: turn-in-place is instant, acceleration 0.15 s. Camera sits over the right shoulder, 3.2 m back, and tightens to 1.6 m when aiming.

### 6.3 Health
- 100 health; regenerates to 50 after 6 s without damage. Armor vest: +50, does not regenerate.
- Regeneration runs at 10 health per second once it starts.
- Being hit by a car: nothing under 8 km/h; from there damage grows with speed (95 just under 60 km/h) and the victim is knocked over for 1.5 s and shoved along; at 60 km/h and above they are downed outright. The car keeps going.
- Headshots are the top 0.32 m of the body. While downed a player crawls at 1 m/s and cannot shoot, drive or get into a car.
- Players in a car cannot be shot directly; wreck the car to get them out.

## 7. Vehicles

Driving is half the game. Handling is arcade: lots of grip, easy handbrake drifts, forgiving collisions, quick recovery (hold a key to flip upright).

| Class | Top speed | Accel | Handling | Durability | Seats | Trunk (bags) | Chop value |
|---|---|---|---|---|---|---|---|
| Compact | 130 km/h | ●●● | ●●●● | 700 | 4 | 2 | $800 |
| Sedan | 150 | ●●● | ●●● | 900 | 4 | 3 | $1,400 |
| Muscle | 180 | ●●●● | ●● | 900 | 2 | 2 | $2,600 |
| Sports | 200 | ●●●●● | ●●●● | 600 | 2 | 1 | $4,000 |
| SUV | 145 | ●● | ●● | 1,300 | 5 | 4 | $2,000 |
| Pickup | 135 | ●● | ●● | 1,200 | 2 (+2 in bed) | 5, visible | $1,600 |
| Van | 120 | ● | ● | 1,400 | 2 (+4 in back) | 8 | $1,800 |
| Police cruiser | 185 | ●●●● | ●●●● | 1,100 | 4 | 3 | — |
| Police SUV | 160 | ●●● | ●●● | 1,600 | 5 | 4 | — |

Dots to numbers (in `VehicleDef`): Accel ● to ●●●●● = 3.5 / 5 / 6.5 / 8.5 / 11 m/s² (three dots is about 3 s to 60 km/h); Handling ● to ●●●●● = 1.3 / 1.6 / 1.9 / 2.3 / 2.6 tyre grip. Engine force fades from 70 % of top speed to zero at top speed.

- **The choice:** a sports car escapes anything but carries one bag. A van carries a bank job but cannot outrun a cruiser — it needs a blocker, a decoy or a clever route.
- **Getting a car:** hotwire a parked one (4 s), carjack an AI driver (1.5 s, a crime), or call your stored car at a garage. Only robbers hotwire or carjack, and not during Prep or Results (a car alarm still ringing then reports nothing more); cops take their cars from the Station motor pool (section 8.3).
  - **Locked cars:** some parked cars are locked. Nobody can get into a locked car or use its trunk until a robber has hotwired it; after that it stays open to anyone. Every match starts with them parked and locked again.
  - **Hotwiring:** a robber on foot holds Interact for **4 s** within **3.5 m** of a locked car. Letting go starts it over, and only one robber can work on a car at a time. With a bag in hand the car's trunk must have room, and the bag goes into it. When it is done the robber is in the driver's seat.
  - **Car alarm:** the first time anyone starts hotwiring a car there is a **40 %** chance its alarm goes off (each car rolls once per match). It rings for **30 s** with flashing lights, whatever the thief does next, and the cops' map shows it as a tier 1 alarm at the car while it rings. A car alarm gives no heat by itself: while it rings, a robber at the car (within 3.5 m) or in it is committing *hotwire with alarm* (section 4.3) in front of anyone who sees them. A cop who can see them witnesses it at once; a passer-by who sees them phones it in (section 9.1). It counts once per robber per alarm.
  - **Carjacking:** a robber on foot holds Interact for **1.5 s** within 3.5 m of an AI-driven car going no faster than **3 m/s** (about 11 km/h); standing in its lane makes it stop. The driver brakes and waits while the robber holds, and drives on if they let go. When it is done the robber is at the wheel and the driver is out on foot at the driver's door, having seen it all: the carjacking is reported like any witnessed crime (section 9.1). The car is then an ordinary car, and another AI car joins the traffic at least 60 m from every player (or as far as the roads allow), as for a wreck (section 9.1).
- **Seats:** driver drives. Passengers can lean out and shoot (pistols and SMGs). Drivers cannot shoot.
- **Damage:** body health drops from crashes and bullets. Below 30 % the engine smokes and top speed falls 30 %. At 0 the car is dead (burns, everyone bails; no explosion damage). Each tire can be shot or spiked: one flat = pulling to that side, two = barely drivable.
- **Ramming** is a real tactic for both sides. A side-swipe at speed spins the target (PIT).

## 8. Service buildings

### 8.1 Gun shops (2) and the Station armory

| Weapon | Damage | Rate | Mag | Best range | Robber price | Cop price |
|---|---|---|---|---|---|---|
| Pistol | 22 | 300 rpm | 12 | 0–25 m | free | free |
| SMG | 16 | 750 rpm | 30 | 0–20 m | $2,500 | $2,000 |
| Shotgun | 9 × 9 pellets | 70 rpm | 6 | 0–10 m | $3,500 | $2,500 |
| Rifle | 30 | 480 rpm | 25 | 15–60 m | $6,000 | $5,000 |
| Taser | stun 4 s | 1 shot, 3 s reload | 1 | 0–12 m | — | free |
| Armor vest | +50 | | | | $1,500 | $1,000 |
| Crowbar | melee 35; opens ATMs, shutters | | | | free | — |
| Charge | opens the armored truck | | | | $2,000 | — |
| Spike strip | | | 2 | | — | $1,000 |

- Basic for now (ROADMAP M22 for the rest): press Interact at the counter for one menu with the SMG, shotgun, rifle and armor vest. Robbers pay from their wallet at a gun shop, cops from the department budget at the armory. Crowbar, charge and spike strips are not sold yet.
- Headshots ×1.5. Hip fire spreads; aiming tightens. Target time-to-down: about 1 second at best range.
- Detail numbers (in `WeaponDef`):

| Weapon | Fire | Reload | Reach | Damage at reach | Spread hip / aimed | From a car | With a bag |
|---|---|---|---|---|---|---|---|
| Pistol | semi | 1.4 s | 60 m | ×0.4 | 2.0° / 0.4° | yes | yes |
| SMG | auto | 2.0 s | 50 m | ×0.35 | 3.5° / 1.2° | yes | no |
| Shotgun | semi | 2.6 s | 28 m | ×0.2 | 5.0° / 3.5° | no | no |
| Rifle | auto | 2.3 s | 120 m | ×0.6 (×0.75 at point blank) | 4.0° / 0.25° | no | no |

- The taser is slot 5, cops only: one dart, 3 s reload, 12 m reach, no damage, not usable from a car. It stuns whoever it hits.
- Magazines are refilled from an unlimited reserve; an empty gun reloads by itself. Weapons start holstered: a drawn gun is evidence (§5).
- Bullets damage cars at face value; a hit low on a wheel flattens that tyre.
- Bought weapons are kept for the whole match, even through an arrest, and are gone when the next match starts. Losing gear on arrest would snowball.
- Guns are deliberately a tool for the *Run* step and for tier 2–3 jobs, not the point of the game: firing always raises heat.

### 8.2 Garages (3 chop-and-spray shops)
Drive in; the door closes behind you. Not usable while Spotted.

Basic for now (ROADMAP M22 for the rest): an open shed with no door; park in the bay, get out, and press Interact at the respray or the repair panel. Robbers only, paid from the wallet. A respray takes the 2 heat off everyone sitting in the car and the robber who pays.

| Service | Cost | Effect |
|---|---|---|
| **Respray** | $500 | Car is no longer hot. Everyone inside loses 2 heat |
| **Repair** | $300 | Full body and tires |
| **Store** | free | Marks this car as yours (one stored car per robber). Call it at any garage for $250 |
| **Upgrade** (stored car only) | $1,500 each | Engine (+10 % speed and accel) · Armor (+40 % durability) · Trunk (+2 bags) · Run-flat tires |
| **Chop** | pays chop value × condition | Sells a stolen car. Counts toward the Crew Take. Each repeat of the same class pays 20 % less |

Cops use the **Station motor pool**: free cruiser, Police SUV for $3,000 of budget, free repairs.

### 8.3 Safehouse and Station
Team spawn points. Safehouse: change clothes (clear heat, another outfit), free pistol and crowbar. Station: armory, motor pool. Each side's base is a no-fire zone for the other side's weapons within 20 m (no spawn camping).

## 9. The living city

### 9.1 Civilians
- About **40 pedestrians** on sidewalks and in parks, **25 traffic cars** on a lane network obeying lights.
- Reactions: gunfire or a visible weapon → panic and flee. Car coming → dodge.
- **Pedestrians** walk the sidewalks and crossings at the players' walk pace (2.2 m/s) and run at their run pace (5 m/s). Each wears an outfit from the civilians' pool (section 9.2), dealt evenly: five of them in each outfit. That is also how a clean robber looks to a cop (section 5).
  - **Panic:** a shot fired within **40 m**, or a drawn weapon they can see within **20 m**, makes them run **25 m** away from it, again and again, for **8 s**. Then they calm down and walk on from the nearest sidewalk point. Any hit panics them too. A robber's crime they can see makes them a witness instead (below).
  - **Dodge:** a car going faster than **15 km/h** whose path passes within **2.5 m** of them in the next **2 s** makes them step **3.5 m** aside, square to its path, at a run; **1.2 s** later they carry on.
  - **Harm:** they have **100** health. Bullets hurt them as they hurt players; a car hits them at the same speeds (section 6.3: knocked about from 8 km/h, down at 60 km/h). At 0 they lie on the ground for **20 s**, then are back on their feet as a new passer-by somewhere at least **60 m** from every player (or as far from them as the sidewalks go), in the outfit the fewest other pedestrians wear (ties at random, their own included). After the even deal that is the outfit they had on; they change only to fill an outfit that has fallen short, so no outfit ever has fewer wearers than the deal gave it.
  - Running one over is a hit-and-run (section 4.3). Any harm a cop does to one breaks the rules of engagement (section 5).
- **Traffic** keeps to the right at about **50 km/h** (each driver up to **10 %** faster or slower). It slows for bends (at most **3.5 m/s²** sideways) and brakes at **4 m/s²** for what is ahead: it stays **2.5 m** behind the car in front and stops short of anyone in its lane or about to step into it.
  - **Lights:** each junction gives its roads green in turn: **14 s** for the main road, **8 s** for the side road, each followed by **3 s** amber and **1.5 s** all red. On amber a driver stops if they can at that braking, and otherwise goes. They stop about 1 m short of the line.
  - **Giving way:** going straight on beats turning right, which beats turning left (traffic keeps right, so the left turn crosses the oncoming lane). A driver gives way to any car already in the junction on a path that crosses or joins theirs, and to a car with right of way that will reach the junction within **3 s**. Nobody drives into a junction they cannot leave.
  - **Sirens:** a police car with its siren on within **40 m** that is coming closer (or is close behind) makes traffic pull **1.6 m** to the right and stop. Traffic drives on **2 s** after the siren is gone or off.
  - Beyond **120 m** from every player, traffic slides along its lanes without physics, still keeping to lights and queues. A wrecked traffic car is cleared once no player is within **60 m**, and another car takes its place at least **60 m** from every player (or as far as the roads allow). A car stuck or off the road for **10 s** is put back on a lane the same way.
  - Nobody can get into a car while an AI is driving it, except by carjacking (section 7).
- **Witnesses:** a civilian who sees a crime within 25 m stops, takes out a phone, and reports after 4 s. The report raises heat and puts a marker on the cop map. Scaring them off, breaking line of sight, or being gone before the call ends prevents it. This is the core stealth interaction.
  - **Seeing a crime:** a pedestrian sees a robber within **25 m** with nothing solid between their eyes. Which way either of them faces does not matter, and the robber's own car does not block it. The crimes are: a weapon out (just holding one counts), firing a gun, shooting or downing an officer, running someone over, carjacking, and being at or in a car whose alarm is ringing (section 7). A crime a cop also witnessed is still phoned in (the call shows on the map), but it counts once. Cops commit no crimes: a cop's (or an AI officer's) drawn gun or shot only panics pedestrians, as above, and so does a robber's shot heard but not seen. A pedestrian who is panicking, down, or already on the phone about another robber starts no call.
  - **The call:** the witness stops where they are with a phone to their ear, which everyone can see. Crimes the same robber commits while the call is on are added to it. After **4 s** the call goes through: its crimes count as witnessed (section 4.3), and the robber's last known position becomes where the witness last saw them. The cops' map shows a witness call for **30 s**: the area within 25 m of the witness, and the worst crime reported. Then the witness runs from the robber as if panicked. Several witnesses can phone in the same crime, but it counts once.
  - **Stopping it:** the call is dropped if, at any moment before it goes through, the robber is out of the witness's sight or farther than 25 m away. A call about a robber stops once they are busted, and nobody starts one while they lie cuffed: they come back with heat 0 (section 4.5). It is also dropped if the witness is scared off: hurt, a robber's gun pointed at them, or a shot within 40 m by anyone but the robber they are reporting (a cop's drawn gun does not scare them). Pointing a gun means the hold-up rule of section 4.1: a robber with a weapon out, within **8 m**, facing them within **25°**. A scared witness panics and runs. A gun pointed at a pedestrian who is not calling scares them off before they can start.
- Clerks and residents are special civilians tied to targets (section 4.1).

### 9.2 Blending in (pillar 3)
- Robbers wear the same outfits as the pedestrians: each is dealt one at the start of the match (section 3.1), can change into another at the Safehouse wardrobe (section 4.3), and comes back from a bust in another (section 4.5). Walking at civilian pace, driving with traffic and stopping at lights is real camouflage.
- The pool has **8** outfits. In the greybox an outfit is a top (body and head) and trousers in everyday colours. None is close to a reserved colour (section 12), in shade or in sun; no top is close to a loot bag's colour or a witness's phone, and every top is clearly different from every other. The 40 pedestrians are dealt five to an outfit and every outfit keeps at least five (section 9.1), so a clean robber is never the only one dressed like that.

| Outfit | Top | Trousers |
|---|---|---|
| Black Jacket | black | stone |
| Grey Hoodie | light grey | charcoal |
| Lilac Sweater | lilac | black |
| Rose Shirt | dusty rose | sand |
| Leaf Windbreaker | leaf green | smoke grey |
| Jade Track Top | jade | black |
| Olive Field Jacket | dark olive | stone |
| Pistachio Polo | pistachio | pine green |

- Tells a sharp cop can read: running, sprinting, jumping fences, driving on the wrong side, carrying a bag, loitering at a target.

### 9.3 AI police
AI units patrol on foot and in cruisers and respond to heat. They are the baseline pressure; human cops are the brains.

| Highest heat nearby | AI response |
|---|---|
| 1 | One unit comes to look |
| 2 | Two units pursue; taser and tackle only |
| 3 | Four units; they shoot |
| 4 | Six units; roadblocks on bridges |
| 5 | Eight units and an armored police truck |

- Global cap: `12 − 2 × human cops` AI units alive at once.
- **The dispatcher.** The patrols (2 officers on foot and 1 cruiser) are always there. When the highest heat among the robbers calls for more units than that, more leave the Station by cruiser, one every **4 s**, up to the table's number and the cap. No more officers go after one robber than the table's number for that robber's heat, unless they see the robber themselves.
- **Roadblock** (from heat **4**): two of the units park their cruisers across the road, one on each lane, at the roadblock place nearest the hottest robber that is at least **50 m** from them, and stand beside their cars. They act like any officer when they see a robber. Roadblock places are the bridges in Brightwater.
- **Standing down:** once the highest heat has been lower for **30 s**, the roadblock is lifted and the units no longer needed leave, each once no player within **60 m** can see it go. At the Lobby and at Prep only the patrols are left.
- **A cop player's roadblock** (section 5): it goes up at the roadblock place nearest that cop, stands **45 s**, and the next request by any cop is taken **90 s** after it was asked for. Refused while a roadblock is already up, while the cap leaves no room for its two units, or while a car is in the way.
- Basic for now (ROADMAP M21): no armored police truck yet, and a roadblock does not move with the chase.
- AI cops arrest downed robbers, recover bags, and can be outrun, outsmarted and hidden from — they obey the same Spotted/Hunted rules as players.

**Officers on foot**
- The patrols: **2** officers on foot start at the Station and work the whole city.
- **Eyes:** an officer sees like a cop (section 4.3: within 60 m, nothing solid between, any direction), and everything an officer sees counts as a cop seeing it: being Spotted, crimes witnessed, evidence, hot cars, the wardrobe and the fences. A downed officer sees nothing.
- **What they know:** what the cops' map shows (Spotted robbers live, Hunted robbers' search circles) and what they see themselves. They go after robbers with heat only: a clean robber looks like anyone else.
- **What they do,** decided 5 times a second, the first that applies:
  1. Finish a cuff or a recovery they have started.
  2. **Cuff** a downed or stunned robber with heat whom they see, by the player cops' rule (2 s from within 2.2 m; it stops if the robber gets up or into a car, or the officer gets away or goes down). They follow a robber who crawls. They leave a robber someone else is cuffing.
  3. **Pursue** a Spotted robber (below).
  4. **Recover** a loose bag they can see within **30 m**, by the player cops' rule (2 s within 2 m, only while the match is being played).
  5. **Search** a Hunted robber's circle: run to the last known position, then walk from one random spot inside the circle to another until the robber is Spotted or the circle is gone.
  6. **Patrol** the sidewalks at walking pace, never within 20 m of the robbers' spawn.
- **Which robber:** first one they see themselves (the one calling for more force, then the one they were already after, then the nearer); then the one they were already after; then Spotted robbers, higher heat first, then nearer; then search circles the same way. At heat 1 one officer goes to look: a heat-1 robber another officer is already after is left to that officer. From heat 2 any number go.
- **Speed:** they walk at 2.2 m/s and run at 5 m/s, the players' paces, and never sprint. A sprinting robber gets away from them; one carrying a bag does not.
- **Force, by the robber's heat** (none at all outside the match being played):
  - **Heat 1 — watch.** They keep the robber in sight from **12 m** behind, walking, and run once the robber is more than **15 m** away. A robber an officer keeps in sight stays Spotted: no cooling, no fence, no wardrobe until they shake it off — sprint and cover, or a car.
  - **Heat 2 — taser and tackle.** They run at the robber and fire the taser from **6 m** (one dart, ready again 3 s later, as a player's taser). A tackle reaches **1.5 m** and knocks the robber over for **3 s** (cuffable, like the taser); each officer tackles at most once every **5 s**.
  - **Heat 3 and up — they shoot.** Pistol from **25 m**, closing in to **10 m**, a shot every **0.7 s** (12 rounds, then the 1.4 s reload), aimed at the chest (**60 %** of the robber's height), straying up to **2.5°**. They tackle too. A robber in a car: their shots hit the car. On foot they do not chase a car going faster than they run.
  - The first dart, shot or tackle comes **0.5 s** after they see the robber, or after the robber's heat reaches a new force.
  - **Holding fire:** they fire only when the robber is the first thing in the line of fire and nobody else (a pedestrian, another player, another officer) is near that line out to the weapon's reach, nor a car between them and the robber. Crowds are cover. They are never fined: they never aim at anyone but a robber with heat or that robber's car.
  - Their weapon is out only while they chase a robber at heat 2+ whom they can see (a drawn officer weapon panics pedestrians, section 9.1).
  - They use no force at all on a robber within **20 m** of the robbers' spawn (section 8.3), and do not cuff one there.
  - If a robber is reviving a downed robber in front of them, they use the reviver's force on the reviver (if the reviver has heat 2+), then cuff.
- **AI arrests and recoveries:** an officer's cuff busts the robber like any cuff (bags dropped, wallet loss, bail, other clothes), but pays no arrest pay and counts for no player. A bag an officer recovers is removed and pays nothing. The department budget is the human cops' own.
- **Harm:** **100** health. Bullets and cars hurt them as they hurt a player (a car can knock one over for the same 1.5 s: it still sees, but does nothing). Hitting one with a shot is shooting at police, downing one is downing an officer, running one over is a hit-and-run, each witnessed by that officer; downing one counts as a down for the robber. A downed officer lies **10 s**, then is back at the Station, whole. A player cop's taser does nothing to them, and nobody revives them. They dodge cars as pedestrians do.
- In the Lobby and at Prep they are back at the Station.

**Officers in cruisers**
- A unit in a cruiser is one officer and its own car. The patrols have **1** cruiser, which starts on the road by the Station with its officer at the wheel, besides the 2 on foot.
- In the car the officer sees as on foot, from the driver's seat, and chooses its job the same way. Out of the car it is an officer on foot in everything (above). In the car it cannot be shot, tased, tackled or run over: shots hit the car, and a shot that hits a cruiser with its officer in it is shooting at police. Nobody else gets into an AI cruiser or uses its trunk, with its officer in it or not.
- **In the car, by job:**
  - **Patrol:** drive the roads as traffic does (section 9.1: lanes, lights, giving way), siren off.
  - **Pursue** a robber on foot, or **cuff** one or **recover** a bag: drive there, stop within **15 m** and get out.
  - **Pursue** a robber in a car. At heat 1 the officer follows **25 m** behind, siren off. From heat 2, siren on, it closes in and rams: alongside the car's rear quarter at over **30 km/h** it steers into it (a PIT: its touch on the side of the rear quarter sets the car turning at **120°/s**, tail away from the cruiser); a slower car it drives into head on, at **15 km/h** more than that car's speed. A robber's car standing still within 15 m is not rammed again: once it has stood still for **2 s**, the officer stops and gets out.
  - **Search** a circle: drive to the last known position, get out and search on foot.
- **Siren:** on while it drives after a robber, or to cuff one, from heat 2; off on patrol, on a search, to recover a bag, at heat 1 and once it is parked. With the siren on it drives through red lights and gives way to nobody, but it still brakes for people and for every car but the one it rams. It never runs anyone over on purpose.
- **Back in the car:** on foot, it walks back to its cruiser and drives on once its job is better done by car: nothing to do on foot (patrol), the robber it is after or the search circle is more than **40 m** away, or the robber drives off faster than it runs.
- **Rams** hurt both cars as crashes do (section 7). A cruiser at 0 health burns like any car: the officer gets out and works on foot. A downed officer is back at the Station with its cruiser (a new one if it burned), and so is everything at the Lobby and at Prep.

## 10. The map — Brightwater (Bay City layout)

One city, about **600 × 600 m**, built on a 10 m grid. **Downtown is an island** in a bay in the north-east, reached by only two ways: the **Bay Bridge** (west) and the **Bay Tunnel** (south). Everywhere else is the mainland. City blocks are about 50 × 50 m between roads.

| District | Contains | Feel |
|---|---|---|
| **Downtown** (the island, north-east) | Bank, jewelry store, Police Station, pawn broker, towers 30–80 m | Dense, tall, many cops, the big scores; two ways in |
| **Midtown** (centre and north) | Convenience stores, gun shop, garage, laundromat | Busy streets, most civilians |
| **Riverside Park** (west) | Grass, paths, a pond | Open ground, no cars, good for losing a car chase on foot |
| **Maple Heights** (south-west) | Houses with yards | Quiet, few witnesses, low pay |
| **Docks** (south) | Warehouses, yards, Safehouse, chop garage, gun shop | Wide yards, hiding places, far from the Station |

**Basic for now (ROADMAP M11; the rest is M24):** one road width (two lanes, 7 m, with sidewalks), flat ground, plain building shells, and the Bay Tunnel as a covered crossing at road level. Wider avenues (17 / 12 m), hills, a real underwater tunnel, parking garages, rooftops and interiors come later. The layout is a text map, `Assets/_Game/Data/City/BayCity.txt`.

**Layout rules**
1. Only the Bay Bridge and the Bay Tunnel reach the island: natural chokepoints for roadblocks and stake-outs, and the place a match meets in the middle.
2. A ring road gives fast driving; alleys, parking garages, the park and the container yard give ways to break line of sight.
3. The Safehouse and the Station are at opposite corners.
4. High-value targets are closest to the Station; fences are far from them. Distance is the difficulty.
5. Verticality: parking garages (3–4 drivable levels, ramps, roof), fire escapes and stairs to selected rooftops, jumpable roof gaps in Downtown. Height is for escaping and scouting, never required.
6. Every robbery target has at least two exits and one of them is not on the street.
7. No dead-end road longer than one block.

## 11. Interface

- **Main menu:** Host · Join with code · Settings · Quit.
- **Lobby:** player list, team, ready state, host options, join code.
- **HUD (both teams):** health and armor, ammo, minimap, Crew Take bar with target and timer (top centre), event feed (robberies, arrests), interaction prompt, team-mate markers.
- **Robber HUD:** heat stars with Spotted/Hunted state and step timer, wallet, carried bag, fence markers, The Van's current spot.
  - The step timer counts down to the next drop while Hunted; while Spotted, or at heat 2+, the HUD also says the fences won't deal. The clock turns red in the last minute.
- **Cop HUD:** department budget, alarm and witness markers, search circles, hot-vehicle tags.
- **Full map (M), scoreboard (Tab), shop menus** (garage, gun shop, armory), **results screen**.
- Vehicle HUD: speed, body health, trunk contents.

## 12. Art and audio direction

- **Style:** stylised realism, readable at speed: clean shapes and strong silhouettes with real materials and real light. The full target is section 14.14.
- **Time of day:** each match is morning, day or evening: lighting only, the same for every player, no change of rules. After the complete game (ROADMAP M20): a moving sun, night, and weather (breeze, rain, falling leaves, dust, fog).
- **Reserved colours:** robbers' team colour orange, cops blue, loot gold, interactables white outline, heat red. Clean robbers have **no** team colour visible to cops. The civilians' outfits (section 9.2) keep clear of all of these.
- **Audio as information:** alarms are positional and audible two blocks away; sirens announce cops; each heat level has a sting; music has a calm layer and a pursuit layer that follows your Spotted state.
- The greybox is being replaced from 2026-12-24 (ROADMAP v3, Stage 1).

## 13. Out of scope

Dedicated servers · shared servers with hundreds or thousands of players · anti-cheat · more than one city · more than 8 players in a session · boats · story missions · mobile and console · anything paid for with real money · gambling.

New ideas go to `Docs/IDEAS.md`, not into the build.

## 14. Version 3 — the big package (added 2026-12-24)

On 2026-12-24 the user asked for the full feature set of a modern cops-and-robbers crime sandbox, at the best quality this project can reach, built onto what already exists. This section is that design. Sections 1–12 stay in force; where this section changes one it says so.

**Two rules for everything below**
1. **The mechanics are the genre's; everything else is ours.** Names, places, weapons, cars, characters, pictures, interface and sound are original to Steal and Run. Reference games and screenshots set a quality bar. They are never a source of names, maps, layouts or looks.
2. **Numbers here are starting values.** Where a table is not written yet, the roadmap task that builds the system writes it here first, then the data asset, then the code.

### 14.1 What stays and what changes

- **Stays:** 8 players, player-hosted, one city (Bay City), Steal → Run → Sell, heat, hiding in plain sight, the 15-minute Heist Match decided by the Crew Take.
- **Changes:**
  - Art is no longer greybox. The target is §14.14 (replaces the style line of §12).
  - A **career** lasts between matches (§14.7–14.10). It replaces decision 2 of §1 for unlocks, owned gear and the hideout. Inside a match the wallet still starts at $0.
  - Ammunition is finite for bought guns (§14.2; changes §8.1).
  - A bust confiscates what the robber carries (§14.5; changes the last line of §8.1).
  - Aircraft: one police helicopter (§14.5), and later one that players fly (§14.6).

### 14.2 Weapons

Sixteen firearms in five classes, each ours by name and by numbers. The four guns that exist today keep their numbers and get their names.

| Class | Weapon | Damage | Rate | Mag | Best range | Robber price | Got from |
|---|---|---|---|---|---|---|---|
| Pistol | **Sidekick** (today's Pistol) | 22 | 300 rpm | 12 | 0–25 m | free | spawn |
| Pistol | **Six-Bell** (revolver) | 45 | 110 | 6 | 0–30 m | $1,800 | shop |
| Pistol | **Paperweight** (heavy) | 38 | 160 | 8 | 0–30 m | $3,000 | shop |
| SMG | **Stapler** | 13 | 600 | 24 | 0–15 m | $1,500 | shop |
| SMG | **Buzzer** (today's SMG) | 16 | 750 | 30 | 0–20 m | $2,500 | shop |
| SMG | **Hornet** | 14 | 950 | 28 | 0–15 m | $4,000 | shop |
| SMG | **Zipline** | 15 | 850 | 50 | 0–20 m | — | found only |
| Rifle | **Dockhand** | 24 | 540 | 30 | 10–45 m | $4,500 | shop |
| Rifle | **Longshore** (today's Rifle) | 30 | 480 | 25 | 15–60 m | $6,000 | shop |
| Rifle | **Foreman** | 36 | 380 | 20 | 15–70 m | $7,500 | shop |
| Rifle | **Postman** (marksman, semi) | 55 | 180 | 10 | 30–120 m | $8,000 | shop |
| Shotgun | **Doorknock** (today's Shotgun, pump) | 9 × 9 | 70 | 6 | 0–10 m | $3,500 | shop |
| Shotgun | **Landlord** (semi) | 8 × 8 | 150 | 7 | 0–10 m | $5,500 | shop |
| Shotgun | **Riot Act** (auto) | 7 × 8 | 220 | 8 | 0–8 m | $7,000 | shop |
| Machine gun | **Overtime** | 20 | 650 | 100 | 10–50 m | — | found only |
| — | Taser (cops), crowbar, nightstick (cops) | as §8.1 | | | | | |

- **Found only** means the armored truck and the Station evidence room (§14.4). They cannot be bought.
- **Tiers.** Every bought gun is **Stock**. At a workbench it becomes **Tuned** (faster to aim, less recoil) and then **Custom** (fit one attachment). Damage and rate of fire never change with tier, so a better tier is a handling edge, not a bigger number.
- **Attachments** (Custom only, one at a time): extended magazine (+40 %), long barrel (+25 % reach), suppressor (pedestrians hear the shot within 12 m instead of 40 m, §9.1; damage ×0.9).
- **Recoil:** each gun kicks up and wanders sideways by its own pattern (`WeaponDef`), settling when the trigger is let go.
- **Ammunition:** a bought gun comes with 3 magazines; more is sold in boxes by class. The Sidekick and the taser never run out.
- **Armor:** vest (+50, today's) and heavy vest (+100, sprint 10 % slower).
- **Melee** (V): a shove with the gun, or the crowbar / nightstick if held. **Shoulder swap** (X) moves the camera to the other shoulder.
- Cop prices, reload times, spread, recoil patterns and ammo prices: written by M30.

### 14.3 Items and inventory

- **Pockets:** 8 slots for everyone, shown as a grid (Tab or I). They hold tools, keys, ammo boxes and small valuables. A gun in a weapon slot takes no pocket.
- **Loot bags are unchanged** (§4.2): they stay the big, physical, slow loot that the Crew Take is built on.
- **Small valuables** are the quick loot: cash bundles, rings and watches, gold bars (2 slots each), phones and tablets, small art, and **collectibles** (a set of 8; the full set sells as one crate for +50 %). A fence buys them like bags (they count toward the Crew Take), by the same heat rules.
- **Scratch cards** turn up in registers and drawers: use one for a random payout between nothing and a lot. In-game money only.
- **Containers:** registers, shelves, drawers, lockers, deposit boxes and small safes hold items. Some open by hand, some need a tool or a key (§14.4).
- **Car trunks** get item cells beside their bag slots (cells per `VehicleDef`).
- **Keys and keycards** open one named lock each. They are found, never sold, and a prompt says what a key is for.

### 14.4 Tools, security and the heist roster

| Tool | What it does | Time | Price |
|---|---|---|---|
| Crowbar | ATMs, shutters, security boxes. Loud | as §4.1 | free |
| Lockpick | Doors, lockers, deposit boxes; a locked car with no alarm roll | 5 s | $300 |
| Hand drill | Small safes | 20 s | $1,200 |
| Vault drill | The bank vault. Can jam; someone must restart it | 60 s | $4,000 |
| Glass cutter | A display case, silently (no alarm from starting it) | 4 s | $2,500 |
| Jammer | For 30 s within 15 m: cameras see nothing, car trackers and alarms are silent | — | $3,000 |
| Bypass kit | A security box, silently; keypads | 8 s | $3,500 |
| Charge | The armored truck's doors | 8 s fuse | $2,000 |

- **Cameras** (2–9 in every usable building): a camera that sees a robber mid-crime puts them on the cops' map like a witness call.
- **Security box** (one outside every usable building): breach it and that building's alarms and cameras are dead until it re-arms. With the crowbar it is loud (witnesses); with the bypass kit it is silent.
- **The roster** is §4.1 (all eight targets, including the four not built yet) plus:

| Tier | Target | How | Take |
|---|---|---|---|
| 2 | **Meridian Gallery** (Downtown) | Cut three paintings from their frames; the centrepiece sits in a laser cage that only a dead security box switches off | 3 Art bags, 1 centrepiece |
| 2 | **Apex Motors showroom** (Midtown) | Drive the car off the turntable. Its tracker shows it to cops until it is chopped, unless a jammer rides along | the car (best chop value) |
| 3 | **Station evidence room** | Get into the Police Station with an officer's keycard and open the locker | everything confiscated this match, and the Overtime |
| 3 | **Bank, full** | Deposit boxes in the lobby wing (lockpick or keys), the vault by drill, the gold cage by the manager's keycard | Cash bags, gold bars, small valuables |

- **Money Run** (city event): every few minutes the armored truck's route is announced to both teams.
- Bag values, alarm rules and re-arm times for the new targets: written by M33.

### 14.5 Police

- **Hands up** (hold Q on foot): a robber surrenders. A cop cuffs them at once, bail is halved and nothing is confiscated. Giving up early is a real choice.
- **Demand surrender:** a cop within 15 m with the siren on, or on foot facing the robber, calls on them to give up. A robber who puts their hands up within 5 s earns that cop a bonus.
- **Confiscation:** a bust that was not a surrender takes the weapon in hand, every tool and every small valuable in the robber's pockets. They go to the Station evidence locker for the rest of the match (the department earns 25 % of their value) and can be stolen back (§14.4). Holstered bought guns stay with the robber, as before.
- **Hiding spots:** dumpsters and wardrobes around the city. Get in unseen and nobody can Spot you; heat cools as while Hunted. A cop can search one (2 s). Getting in while a cop watches hides nothing.
- **More force** (the rest of §5 and §9.3): spike strips, radio ping, the police SUV and the armored police truck at heat 5.
- **Police helicopter:** at heat 5 an AI helicopter circles the hottest robber. While its light is on a robber in the open, that robber is Spotted. Roofs, the tunnel and parking garages break it.

### 14.6 Vehicles

- **Tuning** at a garage, for an owned car: engine, turbo, brakes, steering, trunk (more bag slots and cells), armor, run-flat tires. Paint and plates are looks only. (Replaces the four upgrades of §8.2.)
- **New classes:** a supercar (two seats, no trunk, the fastest thing on the road) and more shapes within the existing classes. Every model gets a maker and a name of ours.
- **Cabin view:** a camera from the driver's seat, with a modelled dashboard and wheel.
- **Player helicopter** (last, behind a decision): one landing pad, two seats.

### 14.7 Career

- A **profile** saved on each player's own machine: Stash, rank, unlocks, owned gear, hideout. The host trusts it, as it trusts movement (TECH §2: a friends game with no anti-cheat goal).
- **Stash:** when a match ends, each robber banks the wallet they have left plus a win bonus; each cop banks a share of the department budget. The Stash pays for everything in §14.8–14.10.
- **Notoriety** (robbers) rises with value fenced and falls a little with each bust. Higher Notoriety raises the price of small valuables, up to +20 %. **Badge rank** (cops) rises with arrests and recoveries.
- **Time Served:** the profile adds up every second spent busted. Milestones unlock a few things nobody can buy. Getting caught is never only a loss.
- **Bringing gear:** in Prep a player may take owned guns and tools from their hideout into the match. They are theirs again next match unless confiscated and not stolen back.

### 14.8 Contacts (research)

- A branching tree of people who can get you things: the gunsmith, the locksmith, the mechanic, the builder, the tailor. Cops have their own tree of commendations for the armory and motor pool.
- Unlocking a node with Stash makes its items **buyable**. It never hands over the item.
- Deeper nodes ask for Notoriety or Badge rank, Time Served, or a hideout of a given size.

### 14.9 Hideout

- Every player owns a lot outside the city. **The lobby happens there:** between matches everyone walks around the host's hideout instead of a panel over the street.
- **Build and upgrade:** trailer → bungalow → house; fence and gate; garage (owned cars, tuning); safe (the Stash, shown as stacks); gun rack; workbench (tiers, attachments); wardrobe (outfits, masks); trophy shelf (collectibles); furniture and garden for looks.
- Raids on hideouts are not designed yet (IDEAS).

### 14.10 Crews, turf and talking

- **Crew:** a saved name, tag and emblem for up to 8 friends, with shared records.
- **Turf:** each of Bay City's five districts has a grip bar in the host's saved world. Robberies and sales there raise it; arrests there lower it. In a district the crew grips, the fence pays +10 % and witnesses take 1 s longer to call.
- **Talking:** text chat (Enter), the ping (§6.1), an emote wheel. Voice chat needs a package the user has not approved yet.

### 14.11 Session modes

- **Heist Match:** the 15-minute match of §3. The default.
- **Open City** (late, behind a decision): no clock and no target. The session lasts while the host stays; money in your pockets is at risk until you bank it at the Safehouse.

### 14.12 Controls added

| Action | Keyboard / mouse |
|---|---|
| Melee | V (voice moves to T) |
| Shoulder swap | X |
| Hands up | hold Q on foot (Q at the wheel stays the siren) |
| Inventory | I, or Tab outside a match screen |
| Contacts · Crew · Field guide | K · L · J |
| Text chat | Enter |
| Cabin view | C at the wheel |

Gamepad bindings are set when each is built. Every key can be rebound (§14.15).

### 14.13 Parked from the reference (see IDEAS)

Thousands of players on shared servers, weekly wipes, 100-member clans, a world map of taxed districts, a casino, a paid cosmetics shop, weapon wear, farms and cooking in the base.

### 14.14 Fidelity target (replaces the first line of §12)

**Stylised realism.** Clean, readable shapes; real materials (metal looks like metal, glass like glass, wet road like wet road); real light (bounce, soft shadow, reflections, haze, night). It should look like a finished game from a studio in every screenshot, without pretending to be a photograph.

- **Surfaces:** every material is a full texture set (colour, normal, roughness / metal / occlusion). Buildings weather: grime under ledges, worn edges, stains. Windows show a room behind the glass and light up at night.
- **Light:** soft cascaded sun shadows, ambient occlusion, bounce light from probes, reflection probes, height fog, bloom and filmic grading per time of day, anti-aliased edges.
- **City:** no bare boxes. Facades with depth, roofs with clutter, shop fronts with our own brands, street furniture, trees, road markings, wear and puddles.
- **People:** proportioned bodies with faces and hands, outfits as clothes rather than tints, animation with weight (start, stop, turn, aim, climb, sit, cuff), a ragdoll when downed.
- **Cars:** panel lines, lights that work, glass you can see through into a modelled cabin, damage you can see, wheels and suspension that move.
- **Guns and effects:** each gun modelled; muzzle flash, shells, tracers, impacts by surface, breaking glass, sparks, smoke, tire marks.
- **Interiors:** every usable building is furnished and lit.
- **Limits, stated honestly:** all art is made in this project from code (Blender scripts, generated textures) with no bought packs. That reaches a polished stylised look. It does not reach photoreal characters or motion-captured animation; those need assets the user approves (ROADMAP, Needs the user).
- **Frame rate:** 60 fps at 1080p on the High preset on a mid-range PC (TECH §9); Low, Medium, High and Ultra presets.

### 14.15 Interface

`Docs/UI.md` is adopted: UI Toolkit, dark frosted glass over the city, the four glass tiers, the colour tokens, the layout. New screens beyond §11: inventory and loadout, the Contacts tree, shop menus with item pictures, garage tuning, hideout building, crew, field guide (how things work), chat, minimap, event feed, and settings for graphics, audio and controls with rebinding. Item and weapon pictures are rendered from the game's own models.
