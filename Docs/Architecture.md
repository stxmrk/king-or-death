# Architecture

## Scenes and assets
`MainMenu.unity` (first in the build) holds the UI Toolkit shell; `Frontier.unity` is chapter I, The First Frontier, and `StoneFord.unity` chapter II. Both are Unity Terrain levels generated once by editor builders (`Editor/FrontierBuilder.cs`, `Editor/LevelBuilder.cs`, sharing `LevelBuilder.Systems`, `AddWater`, `AddCameraAndLight` and `SaveScene`) from a reference map, then edited by hand. `PrototypeBuilder` builds the menu scene, adds the HUD and pause-menu documents and makes the Windows player. Gameplay does not regenerate the map on entering Play. `GameConfig` is a ScriptableObject shared by the systems.

Generated content lives in the project, the generators in `tools/`:

| Content | Where | Made by |
|---|---|---|
| Menu key art, results art, scenario card | `Assets/_Game/Art/UI/*.png` | `tools/art_gen.py` (kie.ai GPT Image 2) |
| Unit portraits, resource and command icons (256 px) | `Assets/_Game/Art/UI/Icons/` | `tools/art_gen.py Icons/` |
| Emblem, frame corner, divider (gold keyed to alpha), panel texture (mirror-tiled) | `Assets/_Game/Art/UI/Ornament/`, `Texture/` | `tools/art_gen.py Ornament/ Texture/` |
| Cursors | `Assets/_Game/Resources/Cursors/` | drawn with Pillow (imported as Cursor textures) |
| UI clicks, alert ping | `Assets/_Game/Resources/Audio/ui_*.ogg` | `tools/audio_gen.py ui` (numpy synthesis) |
| Stingers, ambience, menu and match music | `Resources/Audio/sting_*`, `amb_*`, `music_*` | `tools/audio_gen.py suno` (kie.ai Suno V6) |
| Narrator and advisor lines, EN and RU | `Resources/Audio/vo_<line>_<en|ru>.ogg` | `tools/audio_gen.py voice` (ElevenLabs v3 via kie.ai) |
| Level references, terrain layers, object views | `Docs/Art/StoneFord/`, `Art/Terrain/*.png`, `tools/.art_src/views/` (local) | `tools/level_art.py` (GPT Image 2; terrain equalised, edge-blended, graded) |
| Level models (24) | `Art/Models/<name>.fbx` + `.jpg` | `tools/model_gen.py` (Ranvik TRELLIS from the views) → `tools/blender_fbx.py`; humanoids (A-pose views) → `tools/blender_rig.py`: skeleton fitted by proportions, bone-heat weights on a voxel shell (the finest that solves) copied to the mesh, Idle/Walk/Attack/Work keyed in world axes |
| Unit animator controllers | `Prefabs/Kit/Units/Anim/<model>.controller` | `Editor/LevelForge.cs` (Generic import, Idle↔Walk by Speed, Walk paced by Pace, Work flag, Attack trigger from any state) |
| Kit: prefabs, materials, building defs, unit catalog, terrain layers | `Prefabs/Kit/`, `Art/Models/Materials/`, `ScriptableObjects/Buildings/`, `Resources/UnitCatalog.asset`, `Art/Terrain/*.terrainlayer` | `Editor/LevelForge.cs` (re-runnable; prefab GUIDs stay) |
| Stone Ford scene and terrain | `Scenes/StoneFord.unity`, `Levels/StoneFord/` | `Editor/LevelBuilder.cs` once, then hand-edited |

Audio is trimmed, faded and loudness-matched to OGG; music is imported as streaming. Raw Suno takes stay in the ignored `tools/.audio_raw` and can be re-picked with `audio_gen.py raw name:take`.

## Components
| Module | Responsibility |
|---|---|
| Core | `GameSession`: match clock, speed, log (`Notify` with optional position), announcements, milestones, stats, victory/defeat, autosave. `SaveSystem`: JSON snapshots and thumbnails. Seeded authoring factories |
| Camera | Pan (keys, middle mouse, screen edges), orbit, orthographic zoom, map focus |
| Units | Unit identity/faction/health and the `Damaged` event; selection; movement; grid A* |
| Combat | Units and buildings as targets, melee or ranged (`Projectile` carries its shooter), attack moves; an idle fighter answers whoever hits it; `WarCamp` keeps a guard and sends growing waves at the keep |
| Animation | `UnitAnimator` on kit units: drives the rig's clips from ground speed, `CombatAgent` blows and worker states (facing the work), or a procedural bob, lean and lunge for unrigged models. Death is played by the remains, not the unit |
| Level | `Level`: bounds, terrain, water and ford depth, slope limit, shared stock, build menu; `Level.Height/Ground/Pick` give ground under any point (a `Bridge` deck where one is higher; 0 without a level, as in edit-mode tests). `Bridge`: a walkable lane over water with the deck heights measured from the model, opened in the grid. `Story`: briefing and ordered objective beats with goals (build, population, stock, army, destroy, waves, milestone, capture a post) and inspector events. `WaterFlow` |
| Construction | `BuildingDef` assets; `Building` (footprint obstacle, turned with the building, or with a def: construction by workers, health, housing, passive income, training queue, tower arrows, razing). Placement ghost from the prefab model; territory/slope/evenness/cost validation; obstacle registration |
| Economy | Stores (`ResourceStore.Pool` routes a level's stores into the town stock, except `remote` outpost stores, which keep theirs for the caravan; `onlyOne` for lumber camps and quarries), finite nodes, `Forest` (terrain trees as wood via stand-in nodes, felling edits a runtime TerrainData copy), worker states: gather with hand-over to the next source, build, cleanup |
| Outposts | Presence-based capture, contested state, ownership transitions of the store and its building; the pennant is tinted with the owner's colour (`Buildings/Outpost` prefab: pole, pennant, store) |
| Logistics | Source/destination route state (Loc key), cargo, stops, salvage, escort |
| Ecology | Corpse records/actions; periodic scent aggregation and wolf behaviour. `CorpseSystem.Create(unit)` moves the unit's own "Model" into the remains; `Corpse.Fall` plays the rig's Death state (or tips an unrigged model onto its side), then bakes the skinned mesh into a static one and fits the hit box. A loaded body is a fresh copy of the catalog model (or, without a level, the procedural one) put straight into its last pose |
| UI | UI Toolkit shell, HUD, localization, settings, audio (see below) |
| Tests | EditMode NUnit (logic, UXML wiring, translations, assets) and the opt-in `-verify` player scenario |

## User interface
All screens are UI Toolkit documents in `Assets/_Game/UI` styled by `Shell.uss` (shared) and `Hud.uss`:

| Document | Controller | Contents |
|---|---|---|
| `MainMenu.uxml` | `MainMenu` | main menu with continue card, scenario select, load screen, codex, settings, about, loading screen, embers, fader |
| `PauseMenu.uxml` | `PauseMenu`, `BriefingView` | mission briefing (fresh matches only), pause panel, save and load screens, results (victory/defeat) screen, fader; also F5/F9 |
| `Hud.uxml` | `Hud` | top bar, event log, objectives and threats (with the scent-lens toggle), announcements, tooltips, quick-select bar and control-group tiles, selection panel, command card, caravan panel with the route editor (store menu), minimap (left: camera, right: move order, Shift queues, Ctrl attack-moves), world overlay |
| `Settings.uxml`, `SaveSlots.uxml`, `Confirm.uxml` | `SettingsView`, `SaveSlotsView`, `ConfirmDialog` | templates reused by the main and pause menus |

- **Localization.** `Loc` holds an EN/RU table. UXML text holds keys, which `Loc.Apply` translates (and re-translates on a language switch); code uses `Loc.T`, `Loc.F`, `Loc.Name` (place and unit names stay English ids in data and saves). Element `tooltip` attributes are keys too.
- **Scaling.** `UiFx.UsePanel` gives every document one runtime copy of `PanelSettings`, so the interface-scale option never edits the asset; on screens narrower than 16:9 the panel matches width instead of height. The HUD switches to a compact layout below 1500 logical pixels, the main menu to a short one below 800.
- **Effects.** `UiFx`: gilded corners on `.ornate` panels, `Reveal`/`Stagger` entrances, scene fades, cursors, the `EmberField` particle element. `HudOverlay` draws, with Painter2D, the scent lens (clouds weighted by `EcologySystem.Weight`, fill-up rings on fresh remains, drift to the den, the den ring and the pack heading), the selected units' paths (marching dashes through the current leg and the Shift queue), selection and hover rings, health bars and order markers; countdown labels for fresh remains are pooled by `Hud`. `HudMinimap` shows a top-down render baked once at start, plus the lens.
- **Audio.** `UiAudio` is one persistent object: effects, voice (ducks the music), ambience and two crossfading music sources. `UiAudio.Wire(root)` gives every button hover and click sounds chosen by its style class. Announcements play a stinger and then the advisor line.

## Data flow
Worker → ResourceNode.Harvest → worker cargo → ResourceStore.Add.

TradeRoute → source.Take → caravan cargo → movement → destination.Add.

CombatAgent → Unit.Damage (→ `Unit.Damaged` → HUD numbers, under-attack warning) → CorpseSystem.Create → Corpse.Influence → EcologySystem.TickEcology → wolf commands.

Simulation → `GameSession.Notify` (log, minimap ping, camera jump) and `GameSession.Announce` (headline, stinger, voice) → HUD. `GameSession.Ended` → results screen.

Construction validates territory and available inventory before mutating stock. It rebuilds navigation after the building is created. Ownership is checked again by workers and routes during operation.

## Navigation
On level maps the grid covers `Level.Bounds` (256 x 256 m = 128 x 128 cells). Water deeper than the ford depth and ground steeper than `maxSlope` are measured once per map; terrain trees and footprints are laid over on every rebuild, so felling or building is cheap. A* uses a binary heap and stamped arrays; `UnitMotor` drops grid points it can walk past in a straight line (`NavGrid.Clear`), starts from the next point on a re-path, and follows the terrain height.

128×96 m map, 2 m grid. Diagonal A* does not cut blocked corners. The river is blocked outside the bridge. Building footprints and a reservation for the trade road prevent invalid construction. Failed paths retry every two seconds; a grid revision causes active paths to rebuild. Nearby blocked destination cells resolve to a reachable nearby cell. Buildings are static obstacles; units separate softly; collision-aware formations and decorative vegetation obstacles are not implemented.

## Persistence
`SaveSystem` writes `persistentDataPath/saves/<id>.json` (`autosave` every 3 minutes, `quicksave` on F5, `save_<timestamp>` from the pause menu) plus a `<id>.png` thumbnail rendered off-screen from the game camera. A snapshot holds stores, post capture state, units (position, health, worker cargo and gathering node, caravan route and cargo, escort), resource nodes and salvage, built houses, remains (age, state and facing), milestones, stats, camera and the victory flag. Loading reloads the game scene and applies the snapshot from `GameSession.Start`. Files are written to a temp file and swapped; unreadable or other-version files are skipped. Units and remains carry ids (`Unit.id`, `Corpse.id`, counted per session and restored with `Restore`), so a load brings back attack targets, attack moves, the Shift queue, walks in progress, cleanup jobs, carried bodies (the bearer lifts the body again) and control groups. Saves from before the ids load with those orders idle.

## Extensibility and networking
Gameplay lives outside the HUD. `Unit.Move` (plain or attack move), `Unit.Queue`, `Unit.Halt`, `CombatAgent.Attack`, `WorkerAgent.Gather/Clean`, `TradeRoute.SetRoute` / `SetEnd`, `Corpse.Apply` are explicit command entry points suitable for later authority validation. The single-player implementation uses Unity references and Time.time, and is **not deterministic lockstep/network-ready**. Units and remains have session-stable ids; a multiplayer milestone must make them deterministic and add an authoritative simulation clock and commands, ownership validation, replication and replay tests. No networking package is included.

`IEcologyProcess.TickEcology` defines an extension point; the current EcologySystem implements it for scent/predators. Current ecological scans are periodic; combat target scans run at 0.35-second intervals. Procedural palette materials are shared; profiling at RTS army scale is future work.
