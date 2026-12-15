# Building blockouts (greybox)

Source: `Buildings_Greybox.blend`. Exports: `fbx/BLD_*.fbx`, one per building, root empty at the footprint centre on the ground, front (street) facing Blender -Y, 1 unit = 1 m, Unity axes (-Z forward, Y up).

Not imported into Unity: `Docs/TECH.md` brings Blender models in only from roadmap phase C. Until then these are the reference for the greybox built by the editor scripts.

Each building is an empty with separate children: `_Shell` (walls, floors, signs), `_Roof` (hide it when a player is inside), `_Fittings` (counters, shelves), roller doors as their own objects (`_Door*`, closed, ready to animate), and copies of the prop kit (`SM_*_i`).

## Sizes the layouts are built around

| From | Value | Used for |
|---|---|---|
| `Balance` | player 1.8 m tall, radius 0.35 | doorways 1.2 × 2.2 m inside, ≥ 1.6 m at the street |
| GDD 6.2 | vault 1.2 m, climb 2.2 m | yard fences 1.1 m (vaultable), motor-pool fence 2.5 m (not climbable) |
| GDD 6.2 | camera 3.2 m behind | rooms ≥ 4 m across, ceilings ≥ 3 m |
| `VehicleSetup` | van 2.1 × 2.2 × 5.4 m | vehicle doors ≥ 4.2 × 3.8 m, car-park clearance 2.9 m |
| `TargetSetup` | store 10 × 8 × 3.5 m, door 2.4 × 2.5, counter 4 × 1 × 0.7 at +1.4 m | convenience store matches exactly |
| `FenceSetup` | counter 3 × 1.1 × 0.6, bay 4 × 7 m | all three fixed fences |
| GDD 10 rule 6 | ≥ 2 exits per target, one off the street | every target has a back or side exit |

## Buildings

| File | Footprint incl. lot (m) | Height (m) | Notes |
|---|---|---|---|
| BLD_House | 16 × 26 lot, house 11 × 9 | 5.5–10.6 | Maple Heights: ten variants, see the house table below |
| BLD_ConvenienceStore | 10 × 8 | 3.5 + parapet | Matches Unity. ATM outside, back door to the alley |
| BLD_ElectronicsShop | 12 × 10 | 4.0 | Rolled-up shutter rails (smash 6 s), TV wall, stockroom, back door |
| BLD_GunShop | 10 × 10 | 4.0 | Barred windows, gun racks behind the counter |
| BLD_JewelryStore | 10 × 12 | 4.2 | Exactly 6 display cases, 2.2 m apart; back office with safe, back door |
| BLD_Bank | 30 × 24 + 3.4 m portico | 7.0 (lobby) | Teller line, glass offices, vault room with 0.8 m walls and round door, mezzanine lookout, staff door to the alley, loading-dock roller door at the back |
| BLD_PoliceStation | 30 × 20, motor pool 30 × 26 | 2 × 4.0 | Lobby + front desk, bullpen, armory with loadout counter, evidence, 3 cells, lockers, briefing room upstairs; 8 marked bays, 3-bay garage, gate 7 m with booth |
| BLD_Garage | 16 × 20 | 6.0, sawtooth roof | Drive-through bay (in front, out back, both 4.2 × 3.8 roller doors), spray booth, office + safe, parts store. ×3 on the map |
| BLD_Safehouse | 22 × 16 | 7.5 | 5 m roller door, crew-car spot, change-clothes area, planning table, gun rack, 6 spawn pads, bunk mezzanine, back door + roof hatch |
| BLD_Laundromat | 12 × 9 | 3.8 | Fence (Cash). Counter behind a serving hatch on the alley side, 4 × 7 bay behind |
| BLD_PawnBroker | 9 × 10 | 3.6 | Fence (Jewelry). Same alley hatch + bay layout |
| BLD_DockContainer | 40 ft container 12.19 × 2.44 × 2.59 in a 26 × 24 yard | 5.2 (stacks) | Fence (Electronics, Valuables). Hatch faces the bay; container stacks make a cover lane |
| BLD_ParkingGarage | 34 × 56 | 4 drivable levels, 3.2 m apart | Stacked one-way ramps (16 %) in a 6 m east lane, 2.6 × 5 m stalls, 6 m aisles, two stair cores, roof deck |

## Maple Heights houses (×10)

All ten come from one generator, so every house has the same rules: lot 26 m deep with the house front at y = -3, floor 0.45 m up with 3 steps, storeys 3.0 m, front door + back door to the kitchen, back gate to the alley, 1.2 m inside doorways, a home safe and the valuables (TV, console, laptop, jewellery box, watch) in the same rooms, roof as its own object, attached garages with a separate closed door object.

| File | Lot (m) | House (m) | Storeys | Roof | Porch | Garage | Boundary | Yard |
|---|---|---|---|---|---|---|---|---|
| BLD_House | 16 × 26 | 11 × 9, cream | 1 | gable + chimney | front | — | picket | garden shed |
| BLD_House02_Ranch | 24 × 26 | 14 × 8, brick | 1 | hip | stoop | right | low brick wall | doghouse, BBQ deck |
| BLD_House03_Colonial | 16 × 26 | 10 × 9 | 2 | gable + chimney | full width | — | picket | trampoline, shed |
| BLD_House04_LBungalow | 16 × 26 | 11 × 8 + 5 × 5 back wing | 1 | gable + cross gable | front | — | hedge | treehouse, vegetable beds |
| BLD_House05_Modern | 24 × 26 | 13 × 9, floor-to-ceiling glass | 1 | flat with parapet | — | left (flat roof) | low brick wall | pool + loungers |
| BLD_House06_Saltbox | 16 × 26 | 10 × 9 | 2 | saltbox + chimney | front | — | picket | swing set, BBQ deck |
| BLD_House07_Gambrel | 16 × 26 | 9 × 10, barn red | 1 (tall loft roof) | gambrel | full width | — | picket | greenhouse |
| BLD_House08_Cottage | 16 × 26 | 8.6 × 8 | 1 | steep gable facing the street + chimney | front | — | hedge | vegetable beds, BBQ deck |
| BLD_House09_Family | 22 × 26 | 10 × 9 | 2 | hip | front | left, basketball hoop | picket | trampoline, boat on a trailer |
| BLD_House10_ShedRoof | 16 × 26 | 9.6 × 9, dark timber, big glass | 2 | single slope | — | — | hedge | hot tub deck |

Layouts: 1 storey = living (front left), bedroom (front right), kitchen (back right), bath (back left). 2 storeys = living + stairs (left), dining + kitchen (right) downstairs; two bedrooms and a bath upstairs; the safe is in the upstairs bedroom.

## Interiors built from the floor plans (`BLD_*_Plan`)

A second set of twelve buildings sits in the same `.blend`, each built by its own script from the interior floor plans (furniture, cameras, security box, secret room and key). They live next to the blockouts above, not in place of them: the `BLD_*` rows above still describe the blockouts. Each is exported to `fbx/BLD_*_Plan.fbx` with the same settings as the blockouts (root moved to the origin for the export, -Z forward, Y up, scale 1, flat shading), plus the sign text converted to a mesh. The gameplay `_MRK_*` empties are kept in the files.

Each script is safe to re-run in Blender (it removes only its own `BLD_*_Plan*` objects):
`exec(compile(open(path, encoding='utf-8').read(), path, 'exec'))`

Same rules as above (root empty at the footprint centre on the ground, front facing -Y, 1 unit = 1 m, `GB_*` materials), plus:

- Children: `_Shell`, `_Roof` (hide it to see inside), `_Fittings`, doors as their own closed objects (`_Door*`), `_SecretDoor` (purple panel that fills the hidden doorway), `_SecretLoot*`, `_SecurityBox` (orange, on an outside wall), `_CCTV_n`.
- Gameplay spots are empties named `_MRK_*` (menu or action spots, NPCs, the key, secret loot, spawns, car bays, fence bay).
- They stand in a row along y = -40 so they don't overlap anything else.

| Object | Script | Plan size (m) | Height (m) | Root at (x) | Differs from the blockout row above |
|---|---|---|---|---|---|
| BLD_ConvenienceStore_Plan | `build_store_plan.py` | 14 × 12 | 3.5 + parapet | 230 | 14 × 12, not 10 × 8 (Unity is still 10 × 8) |
| BLD_ElectronicsShop_Plan | `build_electronics_plan.py` | 20 × 16 | 4.0 | 262 | 20 × 16, not 12 × 10 |
| BLD_JewelryStore_Plan | `build_jewelry_plan.py` | 15 × 15 | 4.2 | 295 | 15 × 15, not 10 × 12 |
| BLD_Bank_Plan | `build_bank_plan.py` | 35 × 41, basement 4 m down | 7.0 | 335 | 35 × 41, vault, money cages and secret room in a basement reached by stairs |
| BLD_House_Plan | `build_house_plan.py` | house 10 × 9 on a 16 × 26 lot | 2 storeys, 3.0 each, floor 0.45 up | 372 | Two storeys, house 10 × 9 |
| BLD_PawnBroker_Plan | `build_pawn_plan.py` | 12 × 16 | 3.6 | 396 | 12 × 16, not 9 × 10; counter behind a grille, 4 × 7 fence bay behind the back door |
| BLD_Laundromat_Plan | `build_laundromat_plan.py` | 16 × 12 | 3.8 | 420 | 16 × 12, not 12 × 9; 4 × 7 fence bay off the side door |
| BLD_DockContainer_Plan | `build_container_plan.py` | container 12.2 × 2.44 × 2.59 in a 26 × 24 yard | 2.59 (stacks 5.2) | 455 | Same sizes; doors open onto the 4 × 7 bay, glass door inside them |
| BLD_PoliceStation_Plan | `build_police_plan.py` | 26 × 31, motor pool 30 × 26 behind | 4.0, one floor | 492 | 26 × 31, one floor (briefing room on the ground floor), 2 cells, no 3-bay garage |
| BLD_Safehouse_Plan | `build_safehouse_plan.py` | 30 × 20 | 5.0 | 535 | 30 × 20, not 22 × 16; one floor, no bunk mezzanine; 8 m roll-up door, not 5 m; side door instead of a back door |
| BLD_Garage_Plan | `build_garage_plan.py` | 24 × 18 | 4.5 eaves, 6.0 sawtooth | 575 | 24 × 18, not 16 × 20; one 7 × 3.8 m roll-up door at the front, not a drive-through |
| BLD_GunShop_Plan | `build_gunshop_plan.py` | 18 × 14 | 4.0 | 605 | 18 × 14, not 10 × 10; separate stock room, office and back door to the alley |

Shop names on the signs are invented for this game: Corner Comet, Voltbox, Brass & Barrel, Halcyon Jewelers, Brightwater Savings, Suds City, Second Chance Pawn, Flip & Paint, Kestrel Lines, Bristlecone Arms (gun shop). The safehouse carries a faded old sign, Gullwing Boat Repair.
