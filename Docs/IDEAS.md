# Ideas backlog

Things that are **not** in the GDD. Nothing here gets built until it is moved into the GDD and the roadmap.

- Dedicated servers and host migration.
- Persistent garage: cars you chop or store unlock across matches.
- Helicopter for cops at heat 5.
- Drivers firing pistols from the window.
- Hostages and negotiation at the bank.
- Night matches with a burglary focus (carry-over from the v1 top-down stealth design: vision cones, noise, hiding spots).
- Second map.
- Spectator mode for late joiners.
- Drive-by "getaway contracts": AI crews paying robbers to be their driver.
- A robber's HUD warning while a civilian is phoning them in (M7.3 shows only the phone at the witness's ear), and a sound for it in phase C.
- AI officers shooting from a cruiser at heat 3+ (M8.2 officers get out to use force), and two officers to a cruiser (a driver and a shooter).
- Player-driven rams that spin a car simulated on another machine: M8.2 makes the server work out an AI cruiser's ram and PIT and send them to the rammed car's owner; between two players' cars each machine still sees the other as a kinematic copy, so a player's PIT on another player does not land the same way.

## Map ideas (2026-12-15)

Mockups: https://claude.ai/artifact/KZv5ncwgDigKJMSfXitWM4 (canvas "Brightwater map mockups"). Concept A follows GDD §10; everything below is extra.

- **Railway:** an elevated line across the north bank, Central Station in Midtown, a truss rail bridge over the river, and a freight yard at the Docks. Trains run on a timer and can carry a robber on foot.
- **Rail bridge:** trains only, with a walkway. Gives an on-foot escape that cars can't follow.
- **Footbridge:** a pedestrian crossing from Maple Heights to Riverside Park.
- **Lift bridge:** the east road bridge's middle span rises for boats on a timer.
- **Bus terminal:** in Midtown by the tunnel mouth. Buses loop the ring road; the crowd there is cover for blending in.
- **Harbour basin:** a water basin with piers at the Docks, connected to the river.
- **Downtown underpass:** a second underground road beneath the bank block, with a side ramp into a parking-garage basement for car swaps.
- **Underground roads hide you:** a few seconds without a minimap marker while underground.
- **Other layouts:** "Bay City" (Downtown on an island: suspension bridge, causeway, subsea tunnel) and "Canal City" (river + two canals, many small bridges, rail loop, diagonal underground expressway).
- **Bay City, detailed (chosen 2026-12-22; its basic form is now GDD §10, the rest below stays an idea):** shrunk to **600 × 600 m** (GDD says 700 × 700), drawn to scale with real road widths (17 / 12 / 8 / 7 m) and city blocks of about 50 × 50 m, hills to 60 m, and building footprints. Only **two** ways onto the island (Bay Bridge and Bay Tunnel; causeway dropped) so a 4-player match still meets in the middle. **70 buildings: 20 usable** (white outline), **50 dummy** (solid scenery, no interior). Usable: targets (10) = bank, jewelry store, 3 convenience stores, 2 electronics shops, 3 houses; fences (3) = the GDD §4.4 pawn broker (Downtown back alley), laundromat (Midtown), dock container (Docks); services (7) = Police Station, Safehouse, 3 garages, 2 gun shops. Dummies include Central Station, the bus terminal and both parking garages (still drivable ramps, no rooms). The Van's 6 spots and 6 street ATMs are marked too. GDD §4.1 numbers that would change: houses 10 → 3, convenience stores 4 → 3.

## Building interiors and security (2026-12-15)

Floor plans for the 20 usable Bay City buildings are on the mockup canvas: 12 plans (repeated types share one), with furniture, what sits on it, loot spots and exits. Dummy buildings have no interior.

- **Cameras:** 2 to 9 in every usable building (bank 9, Police Station 8, most shops 4 to 6). Proposal: a camera that sees a robber mid-crime shows them on the cops' map, like a witness call. Not in GDD §5 (heat) yet.
- **Security box:** one outside every usable building. Breach it (proposal: crowbar, 8 s) and every alarm and camera in that building goes dead. This changes GDD §4.1: the clerk's alarm button, the instant alarms (electronics, jewelry) and the bank's silent alarm can all be stopped before the crime starts.
- **Entry doors:** wide glass doors at every main entrance (glass double doors on shops; the electronics shutter sits in front of glass doors; the dock container has a glass door behind its steel doors).
- **Secret rooms:** one in every usable building, behind a hidden door, with no cameras inside. Opening one trips the alarm unless the box was breached. 27 bags across all 20 (1 to 3 each). What a secret bag is worth is not set.
- **Keys:** each building hides one key, picked up while looting or searching a marked spot. It never opens its own building. All 20 form one loop (example on the canvas: the Safehouse holds the first key at match start; Police Station → Bank → Safehouse closes the loop).
- **Open questions:** can robbers rob a fence's secret room, and does that fence then refuse them? Should cops be able to breach the Safehouse box, and robbers the Police Station's? Do the cameras in the two bases work for the owning side? Do keys drop on arrest? Should the loop be shuffled every match?

## Criminal compound (2026-12-15)

A separate map: the robbers' home base outside Brightwater, reached by a road out of the city. Mockups on the same canvas.

- **Storage:** loot vault, money safe, gun locker, and parking for the crew's cars.
- **Businesses** run inside the compound: warehouse (store and move stolen goods), farm fields and greenhouses, a crypto mining shed with solar power, plus empty lots for later businesses.
- **Needs design before it can move to the GDD:** it implies progression that lasts across matches (see "Persistent garage" above) and a second scene, and it changes what the Safehouse is for. Decide how it connects to a match: a lobby you walk around between matches, or a place you can drive to during one.
