# Characters (greybox)

Seventeen rigged greybox characters. Reference art only: per `Docs/TECH.md` nothing comes into Unity before phase C.

- `build_characters.py`: builds the whole cast. Run it in `ArtSource/Buildings/Buildings_Greybox.blend`, because it uses the `SR_*` helpers from that session. Each character is one `char(...)` entry.
- `Characters_Greybox.blend`: the characters on their own.
- `fbx/CHR_<Name>.fbx`: one per character, an armature plus a mesh.

## Rules every character follows

| | Value | Why |
|---|---|---|
| Height | 1.80 m to the top of the head. Hair and hats reach 1.78–1.84 | Player capsule `standHeight` 1.8 (`Balance.cs`) |
| Pose | T-pose, facing −Y (Unity +Z), origin between the feet | Unity Humanoid import |
| Skeleton | One shared skeleton, 21 bones named after Unity's `HumanBodyBones` (`Hips`, `Spine`, `Chest`, `Neck`, `Head`, `LeftShoulder`…`LeftToes`, same for Right) | The Humanoid avatar maps itself, and every character shares the same animations |
| Skinning | Rigid: each part is 100 % on one bone | Greybox. Joints don't bend smoothly yet |
| Body type | Torso and limb thickness vary (×0.90–1.15). Height and joints never change | A robber must not be spotted by height |
| Size | 730–910 triangles each | |

## Colours (GDD §12)

The reserved colours stay off clothing:
- **Orange (robbers' team colour):** used nowhere.
- **Cop blue:** only on cops.
- **Gold (loot):** used nowhere. Cop badges are silver.

Clothing colours are flat materials named `CH_Cloth_<hex>`. Skin uses `CH_Skin1`–`5`, hair `CH_Hair_*`.

## The cast

**Civilian outfits.** AI pedestrians and residents wear these. So do player robbers: GDD §9.2 says "Player robbers choose from the same outfits AI civilians wear", so there is deliberately no separate criminal model.

| File | Look |
|---|---|
| CHR_CIV_Hoodie | Charcoal hoodie (hood down), black jeans, white trainers |
| CHR_CIV_Leather | Brown leather jacket over a white tee, dark trousers, boots, beard |
| CHR_CIV_Tracksuit | Dark green tracksuit with white stripes, black beanie |
| CHR_CIV_Office | White shirt, burgundy tie, grey trousers, glasses |
| CHR_CIV_Casual | Maroon tee, khaki shorts, green cap on backwards |
| CHR_CIV_Jogger | Purple running top, black leggings, auburn ponytail, headband |
| CHR_CIV_Overcoat | Olive knee-length coat, maroon scarf, long black hair |
| CHR_CIV_Worker | Dock worker: work shirt, lime hi-vis vest, white hard hat, beard |
| CHR_CIV_Elder | Pink cardigan, white shirt, flat cap, glasses, grey hair |
| CHR_CIV_Dress | Rose sundress, long brown hair |

**Special civilians.** These are tied to buildings (GDD §4.1, §4.4, §9.1).

| File | Look | Where |
|---|---|---|
| CHR_NPC_Clerk | Green polo, cream apron, name tag, visor | Convenience store counter |
| CHR_NPC_Teller | Burgundy blazer, white blouse, bun, name tag | Bank |
| CHR_NPC_Fence | Brown waistcoat, rolled sleeves, flat cap, grey beard | Pawn broker, laundromat, dock container, The Van |
| CHR_NPC_Guard | Grey uniform, peaked cap, duty belt and holster. Grey, so it is never mistaken for police | Armored truck crew |

**Police.** Human cops and AI patrols wear the same uniform (GDD §5, §9.3).

| File | Look |
|---|---|
| CHR_COP_Patrol | Navy shirt, black vest, silver badge, shoulder radio, duty belt (holster on the right, cuffs, yellow-grip taser), peaked cap |
| CHR_COP_PatrolB | Same uniform, no cap, hair in a bun |
| CHR_COP_PatrolC | Same uniform, long sleeves, gloves, cap |
