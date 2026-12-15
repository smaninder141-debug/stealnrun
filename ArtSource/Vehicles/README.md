# Vehicles (greybox)

Nine vehicles, one per `Assets/_Game/Data/Vehicles/*.asset`. Reference art only: per `Docs/TECH.md` nothing comes into Unity before phase C.

- `build_cars.py`: builds every car. Run it in `ArtSource/Buildings/Buildings_Greybox.blend`, because it uses the `SR_*` helpers from that session.
- `Vehicles_Greybox.blend`: the cars on their own.
- `fbx/VEH_<Name>.fbx`: one per car.

## Rules every car follows

Sizes come straight from the VehicleDef assets, so the mesh matches the BoxCollider that `VehicleSetup.cs` builds.

| | Value | From |
|---|---|---|
| Length including bumpers | `size.z` (±2 cm) | asset |
| Body width | `size.x` (±2 cm). Mirrors stick out 9 cm each side | asset |
| Roof height | `size.y`. Police light bars and antenna sit on top, as in VehicleSetup | asset |
| Wheelbase | `size.z × 0.62` | `VehicleDef.WheelBase` |
| Track | `size.x − 0.3` | `VehicleDef.Track` |
| Wheel radius / axle height | 0.35 m / 0.35 m | VehicleSetup |
| Ground clearance | 0.3 m | VehicleSetup |
| Paint | `bodyColor` from the asset | asset |

**Hierarchy:** `VEH_<Name>` (root, origin at floor centre) holds `_Body`, `_Interior` and four wheels: `_Wheel_FL`, `_Wheel_FR`, `_Wheel_RL`, `_Wheel_RR`. The van also has `_Glass`.
- Each wheel's origin is at its hub, so Unity can spin and steer it.
- Front is −Y in Blender, which is +Z in Unity. FL is on the driver's side (Unity −X).

## The cars

| File | Size W × H × L (m) | Seats / bags | Look |
|---|---|---|---|
| VEH_Compact | 1.75 × 1.45 × 3.8 | 4 / 2 | Yellow hatchback, roof spoiler, short nose |
| VEH_Sedan | 1.90 × 1.45 × 4.6 | 4 / 3 | Grey three-box saloon, chrome grille |
| VEH_Muscle | 1.95 × 1.35 × 4.8 | 2 / 2 | Rust-red two-door, long hood with scoop, twin white stripes, round lamps, chrome bumpers, ducktail, twin exhausts |
| VEH_Sports | 1.95 × 1.20 × 4.4 | 2 / 1 | Red wedge, fastback, side intakes, splitter, diffuser, rear wing, full-width tail light |
| VEH_SUV | 2.05 × 1.80 × 4.8 | 5 / 4 | Green, tall, black cladding, roof rails, slatted grille |
| VEH_Pickup | 2.05 × 1.80 × 5.3 | 4 / 5 | Brown, chrome grille and bumpers, open bed (where the bags show), cab marker lights |
| VEH_Van | 2.10 × 2.20 × 5.4 | 6 / 8 | White one-box, sliding side door, twin rear doors, roof rack |
| VEH_Cruiser | 1.95 × 1.45 × 4.8 | 4 / 3 | Police navy, white doors, blue side stripe, red/blue light bar, push bar, antenna |
| VEH_PoliceSUV | 2.05 × 1.80 × 4.9 | 5 / 4 | Police navy, white doors, stripe, light bar, push bar, rear-window flasher |

The police cars are the only vehicles in cops' blue. Each car is 1.8–2.6k triangles, interior included.

## Interiors

- **Body:** the cabin is cut out of `_Body`. The glass is a 3 cm see-through shell (`GB_CarGlass`, alpha 0.35). The cabin walls, floor (0.45 m up) and ceiling use `GB_Interior`.
- **Van:** it is one box, so it has real window holes with panes in `VEH_Van_Glass`.
- **`_Interior` object:** the dash with gauges and a centre screen, the steering wheel, the centre console and the seats. It is a separate object so Unity can hide it at a distance.
- **Wheel arches:** where an arch reaches into the cabin, a floor patch at 0.72–0.80 m and inner wheel-tub walls close it off.
- **Seats:** each seat sits where `VehicleDef.SeatLocalPosition` puts that passenger, and the driver is on Unity −X. Front seats are separate. A full back row is a bench, and an odd last seat is a single seat (SUV row 3).
- **Police:** a barred cage between the front seats and the back.
- **Two-seaters:** a shelf behind the seats.

### Where the seat formula doesn't fit the body

`SeatLocalPosition` places rows at `z = 0.1 L − row × 0.24 L` for every vehicle:

- **Pickup:** row 1 (seats 2 and 3) lands in the open bed, behind the cab, so no seats are modelled there. Passengers 3 and 4 would sit in the bed.
- **Van:** row 0 is about 1 m behind the windscreen. The van has a deep cab dash to reach the steering wheel.
- **Muscle and sports:** their cabins were moved forward so the driver is not under the windscreen.

Fixing this in Unity would mean seat positions per vehicle. That is a gameplay change for the roadmap, not an art change.
