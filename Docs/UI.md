# Steal and Run — UI Design and Implementation

Version 0.1 · 2026-12-17 · **Proposal, not yet approved.** It covers how the interface looks (glass), what it is built with, and when each piece is built.
What the UI must *show* is decided by [GDD.md §11](GDD.md). Architecture rules are in [TECH.md](TECH.md). The build order is in [ROADMAP.md](ROADMAP.md).

> **Decisions for the user (section 11):** (1) switch from uGUI to **UI Toolkit**, (2) when the glass skin is built, (3) which font to use.

---

## 1. Where the UI stands today

| File | What it is | Fate |
|---|---|---|
| `Scripts/UI/MatchHud.cs` | IMGUI (`OnGUI`): clock banner, lobby panel, scoreboard, results | Replaced by UI Toolkit screens |
| `Scripts/Player/DevHud.cs` | IMGUI dev readout: speed, health, seat, ammo | HUD widgets take over; a slim dev overlay stays behind a dev key |
| `Scripts/Net/ConnectUI.cs` | IMGUI host/join | Becomes the Main menu (M12.2) |

Everything is greybox IMGUI. No canvas, no UXML, no UI art yet.

## 2. Design direction: "glass over a bright city"

The city is bright, flat-coloured and daytime (GDD §12). The UI is **dark, frosted glass** floating above it: the world shows through blurred, so the player keeps a sense of place, while a dark tint keeps the text readable on any background.

### 2.1 Principles
1. **Glass holds content; it is never the content.** Numbers, icons and text sit on glass in solid colour. Nothing important is shown *by* transparency.
2. **Readable at 150 km/h.** HUD text has at least 4.5:1 contrast against the darkest *and* the brightest background the city can produce. The tint, not the blur, guarantees that.
3. **Corners, not the centre.** The HUD hugs the screen edges. The centre third belongs to the crosshair and the interaction prompt only.
4. **Colour means team or state, never decoration.** Reserved colours from GDD §12 are only used for what they mean.
5. **Calm until something changes.** Widgets are quiet; they pulse once when their value changes (heat up, take up, ammo low), then settle.

### 2.2 Glass tiers

One blur pass gives two blur strengths (section 5). Each panel picks a tier.

| Tier (USS class) | Used for | Blur | Tint | Tint alpha | Edge |
|---|---|---|---|---|---|
| `.glass-hud` | HUD chips: health, ammo, heat, take bar, feed | light | `#0D1320` | 0.45 | 1 px white, 10 % |
| `.glass-panel` | Lobby, scoreboard, shop menus, map frame | heavy | `#0D1320` | 0.60 | 1 px white, 14 %, plus a 1 px top highlight at 25 % |
| `.glass-modal` | Results, pause, confirm dialogs | heavy | `#0A0F18` | 0.70 | as panel; the whole screen behind is dimmed 35 % |
| `.solid` | Fallback (Reduce transparency, Low graphics) | none | `#121926` | 0.94 | as tier |

All glass gets a faint grain (±1.5 % noise) so the blur never shows banding.
Corner radius: 10 px for HUD chips, 16 px for panels (at 1080p reference size).

### 2.3 Colour

| Token (USS variable) | Value | Meaning (GDD §12) |
|---|---|---|
| `--c-robber` | `#FF8A1F` orange | Robber team |
| `--c-cop` | `#2F8CFF` blue | Cop team |
| `--c-loot` | `#FFC83A` gold | Loot, money, Crew Take |
| `--c-heat` | `#FF3B3B` red | Heat, Spotted |
| `--c-interact` | `#FFFFFF` white | Interactables, prompts |
| `--c-text` | `#F2F5FA` | Body text |
| `--c-text-dim` | `#9AA6B8` | Labels, secondary text |
| `--c-good` / `--c-bad` | `#43D17A` / `#FF5A5A` | Confirmation and errors only |

Team colour on glass appears as a 3 px accent bar or an icon tint, never as the panel colour. Clean robbers show **no** team colour on any cop's screen (GDD §5); the UI only draws what game code tells it to.

### 2.4 Type and icons
- One sans-serif family, two weights (Regular, Bold), **tabular figures** for every number that ticks (clock, money, ammo, speed) so digits do not jiggle.
- Sizes at 1080p: clock 34, big numbers 26, body 18, labels 14 (all caps, +6 % letter spacing). Never below 14.
- Icons: simple single-colour shapes made in the project (original only), white, tinted by state. Teams also differ by **shape** (robber: mask, cop: badge) so colour-blind players are never relying on orange vs blue.

### 2.5 Motion

| What | Animation |
|---|---|
| Panel open / close | 160 ms, fade + 8 px rise, ease-out; close 120 ms |
| Value changed | 1 pulse: scale 1.0 → 1.08 → 1.0 over 220 ms, accent glow fades out |
| Heat level up | star pops in (scale 0 → 1.2 → 1, 250 ms) and turns red |
| Spotted ↔ Hunted | heat widget border swaps between solid red and a dashed grey in 150 ms |
| Event feed line | slides in from the right (180 ms), fades after 6 s |

Done with USS transitions where possible, otherwise a small tween helper. No animation over 300 ms on the HUD.

## 3. Screen inventory

Every screen comes from GDD §11. Nothing here adds a feature.

| Screen | Tier | Roadmap task that needs it |
|---|---|---|
| HUD, both teams: health/armor, ammo, Crew Take bar + target + timer, event feed, interaction prompt, teammate markers | hud | M5.8 (exists in part as IMGUI) |
| Robber HUD: heat stars + Spotted/Hunted + step timer, wallet, carried bag | hud | M5.7–M5.8 |
| Cop HUD: department budget, alarm/witness markers, search circles, hot-vehicle tags | hud | M5.6–M5.7, M6.2 |
| Vehicle HUD: speed, body health, trunk contents | hud | M5.2 / M5.8 |
| Lobby (team, ready, start, join code) | panel | exists as IMGUI; reskinned at M12.2 |
| Scoreboard (Tab) | panel | exists as IMGUI |
| Results (winner, scoreboard, awards) | modal | exists as IMGUI |
| Shop menus: gun shop, armory, garage, motor pool | panel | M9.1–M9.2 |
| Minimap and full map (M) | hud / panel | M11.5 |
| Main menu, settings | panel | M12.2, M15 |

### 3.1 HUD layout (1920 × 1080 reference)

```
┌───────────────────────────────────────────────────────────────────────────────┐
│ ┌heat───────────────┐        ┌─ CREW TAKE ───────────────────┐    ┌minimap──┐ │
│ │ ★★★☆☆  SPOTTED 0:08│        │ $41,200 ▓▓▓▓▓▓░░░░░░ $120,000 │    │         │ │
│ └───────────────────┘        │            12:41               │    │         │ │
│ ┌wallet──┐                   └───────────────────────────────┘    └─────────┘ │
│ │ $3,400 │                                                   ┌event feed─────┐│
│ └────────┘                                                   │ Bank alarm    ││
│                                                              │ Kai was busted││
│                                   +                          └───────────────┘│
│                         ┌──────────────────────────┐                          │
│                         │ [E]  Hold to cuff  ▓▓▓░░  │                          │
│                         └──────────────────────────┘                          │
│ ┌health────────────┐  ┌bag───────────────┐           ┌weapon────┐ ┌car──────┐│
│ │ ♥ 100  ▮▮▮▮ +50  │  │ Jewelry  $4,000  │           │ Pistol 12│ │ 120 km/h││
│ └──────────────────┘  └──────────────────┘           └──────────┘ │ ▓▓▓▓░ 2/3││
│                                                                   └─────────┘│
└───────────────────────────────────────────────────────────────────────────────┘
```

- **Top centre** (everyone): Crew Take bar, target, clock. Gold fill, the target as a tick at the right end.
- **Top left**: robber heat + wallet, *or* cop department budget.
- **Top right**: minimap, event feed under it.
- **Bottom**: health left, bag next to it (robbers only, only while carrying), weapon and vehicle right.
- **Centre**: crosshair and the one interaction prompt with its hold-progress ring.
- **World markers** (teammates, alarms, search circles, hot cars, fences): flat icons with distance, drawn on a screen-space layer at the world position, clamped to the screen edge when off screen. Not glass: they must stay small.
- Safe area: 48 px margin at 1080p, scaled; respects a user "HUD scale" setting (M15).

## 4. Technology choice

### 4.1 UI Toolkit, not uGUI (recommended)

TECH §1 currently says "uGUI + TextMeshPro". I recommend changing that to **UI Toolkit** before the real HUD is built in M5.8:

| | UI Toolkit | uGUI + TMP |
|---|---|---|
| How screens are made | **UXML + USS text files**, which can be written and reviewed like code | Canvas hierarchies in prefabs, which this project must build through editor scripts (CLAUDE.md forbids hand-editing `.prefab`) |
| Styling the glass tiers | One USS class per tier, variables for colours | A material and a component per panel |
| Custom glass shader | Shader Graph **UI** target (present in the installed Shader Graph: `Editor/Generation/Targets/UITK`) | Shader Graph **Canvas** target (present: `UniversalCanvasSubTarget`) |
| Layout | Flexbox, scales cleanly to any resolution | Anchors and layout groups |
| Gamepad navigation | Built-in focus navigation | Built-in `Selectable` navigation |
| Lists (scoreboard, shop) | `ListView`, virtualised | Manual pooling |
| Rendering in URP | Drawn in URP's screen-space UI pass (`DrawScreenSpaceUIPass`) | Same pass |

Both can do glass. UI Toolkit wins on workflow: screens are text that Claude can write and the user can diff, and that one fact fits this project's "never hand-edit prefabs" rule better than anything else.

No new packages are needed: UI Toolkit is a built-in module (`com.unity.modules.uielements`) and Shader Graph is already installed as a URP dependency.

### 4.2 Why not the simpler blur options

| Option | Why not |
|---|---|
| UI Toolkit `filter: blur()` | It exists in 6000.4, but like CSS `filter` it blurs **the element itself**, not what is behind it. It cannot frost the world. |
| A "grab pass" per panel | URP has no grab pass. |
| `_CameraOpaqueTexture` | Taken before transparents and post-processing, so smoke, VFX and colour grading would not show through. Acceptable only as an emergency fallback. |
| Blurring inside each panel's shader (many taps per pixel) | Cost scales with panel area; a full-screen map or modal would sample 30+ times per pixel. |

## 5. How the glass works

```
 camera renders the city ─► post-processing ─► [UiBlurPass]  ─► screen-space UI pass ─► screen
                                                  │                    ▲
                                                  │ down-sample 1/2    │ glass shader samples
                                                  │ dual-Kawase down   │ _UiBlurLight / _UiBlurHeavy
                                                  │ ×3, up ×2          │ at the pixel's screen UV,
                                                  ▼                    │ then tints, grains, edges
                                     global textures: _UiBlurLight (1/4 res)
                                                      _UiBlurHeavy (1/8 res)
```

### 5.1 The blur pass: `UiBlurFeature` (URP renderer feature)
- A `ScriptableRendererFeature` with one `ScriptableRenderPass` at `RenderPassEvent.AfterRenderingPostProcessing`, written **only** with Render Graph (`RecordRenderGraph`). In this URP version, custom passes at that event are recorded before the screen-space UI pass, so the UI sees the result in the same frame.
- Steps: copy camera colour to ½ res → dual-Kawase down-sample to ¼ and ⅛ → one up-sample step each → publish with `builder.SetGlobalTextureAfterPass(handle, id)` (checked in `RenderGraphBuilders.cs` of the installed core package) as `_UiBlurLight` (¼) and `_UiBlurHeavy` (⅛).
- **Runs only when needed:** a static counter `GlassPanel.Visible` (incremented by visible glass elements). At zero the pass is not added, so gameplay with a minimal HUD pays nothing extra if the HUD tier is set to `.solid`.
- Only the main game camera gets it (`cameraType == Game`, not scene or preview cameras).
- Added to `PC_Renderer.asset` by the editor setup script, never by hand.
- Budget: ≤ 0.3 ms GPU at 1080p on the mid-range target (TECH §9). Measure with the Frame Debugger and Profiler during the spike (section 9, U2.1).

### 5.2 The glass shader: `UI_Glass.shadergraph`
- Shader Graph, **UI** target (UI Toolkit material). The graph is tiny on purpose: all logic is in one text file, `GlassUI.hlsl`, called through a Custom Function node. The HLSL can then be edited and reviewed like code.
- Inputs (material properties, set per tier): `_Tint` (colour + alpha), `_BlurMix` (0 = light, 1 = heavy), `_Grain`, `_EdgeColor`.
- Sketch:

```hlsl
// GlassUI.hlsl — called from the UI_Glass Shader Graph through a Custom Function node.
TEXTURE2D(_UiBlurLight);  TEXTURE2D(_UiBlurHeavy);  SAMPLER(sampler_LinearClamp);

float GlassHash(float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }

void GlassUI_float(float2 screenUV, float2 pixelPos, float4 tint, float blurMix, float grain,
                   out float3 color)
{
    float3 light = SAMPLE_TEXTURE2D(_UiBlurLight, sampler_LinearClamp, screenUV).rgb;
    float3 heavy = SAMPLE_TEXTURE2D(_UiBlurHeavy, sampler_LinearClamp, screenUV).rgb;
    float3 back  = lerp(light, heavy, blurMix);
    color  = lerp(back, tint.rgb, tint.a);              // the tint guarantees contrast
    color += (GlassHash(pixelPos) - 0.5) * grain;       // grain hides banding
}
```

- The graph multiplies the result with the element's own shape/alpha from UI Toolkit's default element node, so `border-radius`, opacity and fades keep working. **Verify in the spike** that rounded corners survive a custom material.
- Applied per element through the element's material style (`-unity-material` in USS; the property exists in the installed UI Toolkit module — confirm the exact syntax for 6000.4 in the spike).
- **Glass-on-glass:** the blur is taken before any UI is drawn, so a panel over another panel shows the blurred world, not the panel below. That is fine and intended; avoid stacking glass anyway.
- **Reduce transparency / Low graphics:** the root gets the `.solid` class; every glass element falls back to plain `background-color`, and the blur feature turns off because `GlassPanel.Visible` stays zero.

### 5.3 Text on glass
- Text is drawn with UI Toolkit's normal text shader, never the glass material.
- HUD numbers get a 1 px dark text shadow (`text-shadow`) as a second guard against a bright frame.

## 6. Architecture

### 6.1 Folders

```
Assets/_Game/
  UI/                      (new: UI source that is not C#)
    Uxml/                  Hud.uxml, Lobby.uxml, Scoreboard.uxml, Results.uxml, Shop.uxml, Map.uxml, MainMenu.uxml
    Uss/                   Theme.uss (variables, tiers), Hud.uss, Panels.uss
    Shaders/               UI_Glass.shadergraph, GlassUI.hlsl, UiBlur.shader (down/up-sample)
    Icons/                 original single-colour icons (from phase C; greybox uses shapes and letters)
    Fonts/
  Scripts/UI/
    UiRoot.cs              one per client: owns the UIDocuments and the layer order
    Screens/               HudScreen, LobbyScreen, ScoreboardScreen, ResultsScreen, ShopScreen, MapScreen, MainMenuScreen
    Widgets/               TakeBar, HeatStars, HoldPrompt, EventFeed, WorldMarkerLayer, ...
    Glass/                 UiBlurFeature.cs, UiBlurPass.cs, GlassPanel.cs (visibility counter)
  Scripts/Editor/
    UiSetup.cs             creates PanelSettings and the Glass materials, adds UiBlurFeature to PC_Renderer
```

`PanelSettings` and materials are `.asset` files: created and changed only by `UiSetup.cs` (a `Steal and Run → Setup` step), never by hand.

### 6.2 Layers

One `UIDocument` per layer, all on one `PanelSettings` (Scale With Screen Size, reference 1920 × 1080, match 0.5):

| Sort order | Layer | Contains |
|---|---|---|
| 0 | World markers | teammate / alarm / fence / hot-car icons |
| 10 | HUD | everything in section 3.1 |
| 20 | Overlay | scoreboard, full map |
| 30 | Panels | lobby, shops, main menu, settings |
| 40 | Modal | results, confirm dialogs |

### 6.3 Rules (from TECH §2 and §6)
1. **The UI never changes game state.** Buttons call the same request RPCs the game already uses (`MatchPlayer` team/ready, shop purchase requests, …). The server decides; the UI redraws when the synced value changes.
2. **Event-driven, not polled.** Screens subscribe to `NetworkVariable.OnValueChanged` and C# events on `MatchManager`, `MatchPlayer`, `PlayerHealth`, `HeatSystem` mirrors, etc. Only the clock and world markers update every frame.
3. **Local presentation only:** `UiRoot` exists once per client, binds to `PlayerAvatar.Local`, and is never created on a headless dev client (`-batchmode`).
4. **Visibility is game logic, not UI logic.** Whether a cop sees a robber's marker is decided by the Spotted / identity code (M5.7, M6.3). The UI draws what it is given.
5. **No allocations per frame:** clock and speed strings come from small caches (0–999 seconds, 0–300 km/h); labels are only set when the value changed.
6. **Input:** a `UI` action map (Navigate, Submit, Cancel, Tab, Map). Opening any panel frees the cursor through the existing `PlayerCamera.SetPanelOpen`; gameplay input is paused while a panel has focus. Gamepad focus works on every panel from the start.
7. **No gameplay numbers in UI code.** Prices, targets and timers come from the data assets the server uses. Pure presentation values (colours, radii, animation times) live in `Theme.uss`.

### 6.4 World markers
`WorldMarkerLayer` keeps a pool of small `VisualElement`s. Each frame it projects each tracked world position with the main camera into panel space (`RuntimePanelUtils.CameraTransformWorldToPanel`), hides markers behind the camera, clamps off-screen ones to the safe-area edge with an arrow, and shows distance in metres. Marker sources register and unregister themselves; the layer does not search the scene.

## 7. Accessibility and settings (built in M15, designed in now)
- **Reduce transparency** → `.solid` everywhere (section 5.2).
- **HUD scale** 80–130 %, **text scale** 100–150 %.
- **Colour-blind safety:** shape and icon differences for teams and states, not colour alone; verify the palette with a deuteranopia/protanopia simulation.
- Every number that matters has a text form, not only a bar.
- Full gamepad navigation and a visible focus ring (2 px `--c-interact`).

## 8. Performance budget

| Item | Budget at 1080p, mid-range PC |
|---|---|
| UI CPU (layout, binding, markers) | ≤ 0.5 ms per frame |
| Blur pass GPU | ≤ 0.3 ms |
| Glass shading GPU | ≤ 0.2 ms with HUD + one open panel |
| Draw calls added by UI | ≤ 15 (UI Toolkit batches; each distinct glass material breaks a batch, so keep to the four tiers) |

## 9. Implementation plan

The structure is built when the roadmap needs each screen; the glass *look* waits for phase C, as the project rules require ("Greybox only until phase C"). Until then glass tiers render as the `.solid` style, which already uses the final layout, colours and type.

### U1 — Foundation (with M5.8, the HUD task)
- [ ] **U1.1** `UiSetup.cs`: PanelSettings, five layers, `Theme.uss` with variables and the four tier classes (tiers drawn as `.solid` for now).
- [ ] **U1.2** `UiRoot` + `HudScreen`: port `MatchHud` banner and `DevHud` health/ammo/speed into `Hud.uxml`; add the Crew Take bar, clock, heat, wallet, prompt (M5.8 content).
- [ ] **U1.3** `LobbyScreen`, `ScoreboardScreen`, `ResultsScreen` replace the IMGUI panels. Delete the IMGUI code they replace.
- [ ] **U1.4** `UI` action map, cursor handling, gamepad focus.
- **Done when:** a non-host dev client sees the same HUD values as the host, the lobby works from both seats, and `MatchHud`'s `OnGUI` is gone. Screenshots of host and client attached to the task.

### U2 — Screens as their systems arrive
- [ ] Cop HUD markers and search circles (M5.7), hot-vehicle tags (M6.2).
- [ ] `WorldMarkerLayer` (first needed for alarms in M5.7).
- [ ] Vehicle HUD trunk count (M5.2).
- [ ] Shop menus (M9.2), minimap and full map (M11.5), main menu (M12.2).

### U3 — Glass skin (M15, phase C)
- [ ] **U3.1 Spike (half a day):** `UiBlurFeature` + `UI_Glass` on one panel in the Sandbox. Check: rounded corners survive, `-unity-material` syntax, pass order (blur visible in the same frame), GPU cost in the Profiler, works in a player build and on a non-host client.
- [ ] **U3.2** Glass tiers on every screen; tune tint alphas against the brightest and darkest spots in Brightwater (contrast check on screenshots).
- [ ] **U3.3** Motion (section 2.5), grain, edge highlights.
- [ ] **U3.4** Reduce transparency, HUD and text scale, Low-graphics fallback.
- [ ] **U3.5** Icons and final font (phase C art, original only).
- **Done when:** every screen passes the contrast check in daylight and under the darkest shadow, the blur costs ≤ 0.3 ms, and `.solid` mode looks complete on its own.

## 10. Risks

| Risk | Mitigation |
|---|---|
| A custom UI Toolkit material drops rounded corners or anti-aliasing | Spike U3.1 checks it first. Fallback: render the glass background as a uGUI Canvas image (Canvas Shader Graph target) behind the UI Toolkit content, for panels only. |
| Blur pass order changes in a URP update | The spike documents the event used; a test screenshot shows blur under a panel. |
| Text unreadable over bright sky or white buildings | The tint, not the blur, carries contrast; contrast check in U3.2; text shadow on HUD numbers. |
| Glass hurts frame rate on weak GPUs | Glass only where `GlassPanel.Visible > 0`; Low graphics → `.solid`. |
| Cop UI leaks robber info | Rule 6.3.4: visibility is decided in game code and tested there, not in the UI. |

## 11. Decisions needed from the user

1. **UI Toolkit instead of uGUI + TMP?** If yes, TECH §1 "UI" changes to "UI Toolkit (UXML/USS), Shader Graph UI target for glass" and §3 gets the `UI/` folder.
2. **When to build glass.** Recommended: layout and `.solid` style now (U1, with M5.8), glass skin in M15 as the roadmap's "final UI skin". Building glass earlier breaks the greybox rule and needs your OK.
3. **Font.** Any font is a third-party asset unless we make one. Choose an open-licence family (for example from Google Fonts, OFL licence) and approve it before U3.5; the greybox uses Unity's default font.
