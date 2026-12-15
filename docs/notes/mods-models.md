# Mods: models and textures

Notes moved from `CLAUDE.md` (its index lists every notes file). Code comments citing `CLAUDE.md "<section>"` mean the section or bullet of that name here.

## Mods (remake-only)

- **Ship models** (`ModShips`, `ModShipBuilder`, `ModMaterials`, `ModGltfMaterials`; glTFast 6.20, `com.unity.cloud.gltfast`):
  each new ship's GLB loads with glTFast (asynchronous: `Preload` from the main menu, the menu's Leave and `NetGame.EnterWorld`
  wait for `Ready` / `WhenReady`, at most 30 s) into an AssembledObject template under a hidden DontDestroyOnLoad holder
  (the run-time port of PR #34's CustomShipBuilder: hull turned by modelYaw and scaled to modelLength (a skinned mesh
  baked into a plain one in its drawn pose first,
  `ModShipBuilder.FlattenSkinned`: the sizing, collision, shadows and the Mod Builder read the bind-pose mesh, which the
  bones drew elsewhere and at another size, so bone animations don't play; the GLB's node animations, parts moving on
  their own, loop: `ModGltf.LoopAnimations`, glTFast's legacy Animation at the default wrap mode played its clip once;
  2026-11-11: ships.json `animations` names clips by state instead, `ModShipAnimator` on the built ship: idle on a loop,
  Chorus flight's drift start / loop / end cross-faded, driven by `PlayerEngine` from `FlightModel.Drifting` (and a `braking`
  state the same way while `SetPoses`' brake is past half, Chorus's capital ship's flaps); for Chorus's
  Forsaken, whose rigid skin the importer splits into parts on its skeleton's nodes),
  engine glow discs at the
  slot-3 mounts on mat_34813 (a mount's `glowSize` [half width, half height, flame length] makes an ellipse, its
  `glowShape` another outline in that box: rounded / square / hexagon / diamond / triangle, `EngineGlowShape`, the
  2026-11-01 request of a modder whose flame clipped a wide nozzle; the sprite read along each point's direction, so
  corners take the rim's glow, and the exhaust styles take it as the nozzle's outline, `ModExhausts.Glow`; the builder's
  Hardpoints page: shape buttons, half width, half height, length; checked in Play mode on a .glb ship: round, square,
  hexagon, triangle and a 70 x 18 rectangle; a `glowColor`
  or the ship's `engineGlowColor` switches the glow to `ModAssets.engineGlowTint`, the sprite in white
  (`Resources/GoF2Mods/ModEngineGlowWhite.png`, Build Mod Assets; the glow sprite there made round and soft, its ring of
  dashes averaged away) tinted by vertex colour, white-hot at the centre, and
  `ShipExhaust` tints the exhaust particles with it, on the particles.png cell whose product comes closest and
  brightest), throttle glows from their masks (`ThrottleGlow` with its trails), one LOD culled at 80000);
  `AssembledObject.LoadPrefab` hands it out for pack "mod" (while loading the game's own model of that ship stands in,
  else the Phantom's, always the original prefab: `Database.ShipAssembly(..., original: true)`; a project replacing the
  Phantom's model looped Template / LoadPrefab into a stack overflow on the builder's Exit), `NetProxy` for an
  "Assembled/mod/..." path. Materials are always copies of the URP Lit templates in `Resources/GoF2Mods/ModAssets`
  (**GoF2 > Build > Mod Assets**, `ModAssetsBuilder`: opaque / cutout / transparent, with and without detail maps; the
  templates hold placeholder textures and a faint emission so URP keeps their keywords and a build keeps the variants;
  a platform switch can drop their `_EMISSION` (seen switching to Android), so `ModAssetsGuard` (Editor) puts it back before
  every build: without it Linux / Android shipped without the emission variants, mod ships' glowing parts dark): the
  GLB's own glTF materials (`ModGltfMaterials`; metallic-roughness converted by `Hidden/GoF2/MetallicRoughnessToGloss`,
  the material's `metallicFactor` / `roughnessFactor` baked in, also on the CPU path, per factor pair
  (`ModGlbImages.Image.mrFactors`, `ModMaterials.RoleKey`): they were taken as 1, and the GoF3 Ships mod's maps are all
  metal in B with metallicFactor 0, so its hulls were mirrors, black against space) or
  the entry's `materials` (`ModMaterials.FromSpec`: the PR's fields plus `doubleSided`). **Specular setup** (2026-11-02):
  a `materials` entry with `specularGlossiness` (RGB specular, sRGB; A smoothness) or `specularColor`, a glTF material with
  `KHR_materials_pbrSpecularGlossiness` (its diffuse, map, factors; `ModGlbImages` marks both maps as colour) and a kit skin's
  `specularGlossiness` take the `ModSpec_*` templates (URP's `_SPECULAR_SETUP`, `_SpecGlossMap`; `ModAssetsGuard` keeps the
  keyword on them for builds; assets built before them fall back to the metallic ones). Galaxy on Fire 3 lights its hulls
  that way: a coloured specular map over the diffuse (structures: the `_n_s_g` map's B x `Specular_Color` x
  `Specular_Multiplier`, gloss in A; ships: their `specular_gloss` map), no metal; as metallic 0 the GoF3 Systems mod's
  stations, gates and capital ships had a flat 4 % and looked matte, and the ships lost their panel masks and the gold
  schemes' gold. GoF3's values are gamma-space shader values, so the maps are read as sRGB (0.4 -> a reflectance of 0.13).
  **Lit by GoF3's own ship shader** (2026-11-02, the user's report: the Betty II's rust and orange washed out grey next to
  GoF3's copper): GoF2/Hull's `_GOF2_PBR` + `_SPECULAR_SETUP` variant skips URP's PBR (`HullForwardPass.hlsl`
  `GoF3ShipShader`), a port of GoF3's ShipShader fragment (the retro body's `shader_1873945865.ae4shader`, read with the
  importer's `ae4_shaders.text`): in gamma space, Phong `pow(R.V, exp2(9 gloss + 1))`, spec and gloss raised by a fresnel
  `(1 - N.V)^2`, the diffuse cut only by the highlight, `Specular_Multiplier` 1.5 on the highlight alone, the environment
  (the material's own GoF3 cube, its blurs by gloss, below; else the place's brightness) x spec x (light + fresnel) blended over, a 0.1 rim; one light (the main, in a GoF2
  hangar the key light from above, `_GoF2PbrLight`), URP's ambient, both and the environment dimmed by `_GoF2PbrIndirectDim`
  (the room cubemap's sheen). URP's PBR specular setup cut the diffuse to `albedo x (1 - max(spec))`, turned panels white at
  grazing angles and reflected the room at the map's strength; URP's Blinn-Phong (N.H) of GoF3's exponent is four times as
  wide. Only these materials: the game's hulls and the metallic mod materials (ES2) never take the variant. **Per kind**
  (2026-11-02, GoF3's other shaders read the same way: its ship glass, the structures' platings / glass / largeship parts, the
  generic guns): the same lighting, different in `_GoF3Params` (GoF2/Hull, `HullInput.hlsl`'s UnityPerMaterial): x the
  environment (`Environment_Amount`: ship bodies and glass), y the rim (bodies, station glass, capital parts, guns), z
  `Specular_Multiplier`, w 1 = the map carries it (the importer's ship and gun maps: the whole specular x it) / 0 = the
  highlight x it (glass, capital parts); GoF3's glass also turns opaque with its highlight, reflection and fresnel. Set from
  a JSON material's `environment` / `rim` / `highlightMultiplier` / `multiplierInMap` (`ModMaterials.FromSpec`) or a glTF
  material's `extras` (`ModGlbImages.Strip` reads them by material name off the main thread, `ModGlbImages.GoF3Params`,
  `ModGltfMaterials` -> `FromGltf`); a kit skin copies the hull's material and keeps them. Default (1, 1, 1, 0). The GoF3
  importer writes them per kind (`tools/gof3_shading.py`) and gives the ship glass GoF3's specular. `ModHullLightingTests`.
  An `additive` entry (2026-11-02) is a glow layer: `GoF2/ModGlow` (`ModAssets.glow`, `ModMaterials.Glow`), unlit, `Blend One
  One`, texture rgb x alpha x `_EmissionColor` (colour x intensity) x vertex colours (`_UseVertexColor`, off with
  `ignoreVertexColors`), `_Scroll` UV units a second; no shadow pass, and `HullCollision` skips every `GoF2/Mod*` effect
  shader. The GoF3 Systems mod's gates use it for GoF3's BlendMode 2 layers (`_add`, `_glow`, `_electricity`): DiffuseColor x
  Opacity, `UVAnim_Speed` x `UVAnim_SpeedMultiplier` unless `UVAnim_FlowOnly` (the flow map isn't drawn).
  Textures load from the mod's PNGs,
  compressed with mipmaps. Normal maps (ships / stations / rooms `normal` / `detailNormal`, glTF normal textures, `*_normal`
  texture replacements) are loaded with `normal: true`: Android's normal map encoding is "DXT5nm-style" (Player settings),
  so URP there reads X from alpha and Y from green (`UNITY_ASTC_NORMALMAP_ENCODING`); the game's Normal Map imports are
  re-encoded by Unity, a mod's RGB PNG wasn't, and every mod hull came out nearly black on Android (and in the Editor with
  the Android target). On Android `ModMaterials.NormalToAlpha` copies red into alpha before compressing (the glTF ones by
  `Hidden/GoF2/NormalToAlpha`, `Resources/GoF2Mods`); desktop reads either layout and is unchanged. **A GLB's embedded
  images** (`ModGltf.Load`, used by ships, stations, rooms and weapon fx) don't go through glTFast: `ModGlbImages.Strip` takes
  them out on a worker thread (each pointed at one shared 1 x 1 PNG, the indices kept, the other bufferViews packed into a
  new BIN; not for several / external buffers or meshopt) and `ModMaterials.PreloadImage` makes each different image once per
  mod by its MD5 (`ModInfo.LocalImage` writes it out for the decoder and it is deleted afterwards; `ModTextureCache.FileForContent`),
  compressed like the PNGs, the role's conversion on the CPU before compression (metallic-roughness to metallic / smoothness,
  Android's normal layout), and `ModGltfMaterials` / `FromGltf` take those (glTFast's own texture and the GPU conversions only
  for an image not taken out). glTFast kept every model's images uncompressed, one copy per model, plus an uncompressed
  render texture per metallic map (and per normal map on Android): the GoF3 Ships mod (79 GLBs, 1452 images, 251 different)
  crashed phones (2026-10; measured in the Editor: driver memory 4.9 GB -> 1.3 GB, its textures ~195 MB of DXT, 84 ships
  10 s from the cache). Textures load once per key however many ask at once (`ModMaterials.Once`), at most 6 decodes at once
  (2 on phones, `DecodeSlots`), phones compress in Texture2D.Compress's fast mode; at most 8 ships load at once (3 on phones,
  `ModShips.ShipSlots`), each holding its GLB until glTFast has read it. Shop icon: the entry's PNG
  (`ItemInfo.ShipIcon`), else one drawn from the built template on the loading screen (`ModShipIcons`, 2026-11-21: the
  Mod Builder's `ShipIconMaker`, GoF2's camera, light and ship frame, the model's own flames and its light-only cards
  left out (`IsGlowCard`: ES2's freighters' beams stretched the framing), so are nozzle shimmers (`IsShimmer`: the
  supercharged Forsaken's shield-wing sheets hid its hull); `ModLoading.Busy` waits for it, "Ship icons n / m";
  cached as `ModCache/ShipIcons/<mod id>/<key>.png`, the key the hull's triangles, its materials' shaders and main
  textures, the mod's version and `IconVersion`; pruned like the hangar shadows; none in batch mode), else the
  Phantom's (a ship whose model failed). The GoF3 importer ships no ship icons since then; the dialogue tints mod
  ship names (no sprite). Code that sizes a ship by its renderers must skip trails (empty at the origin): the item window and
  `NetPlayer` use mesh renderers only. Another player's ship built before the session's mods were on (they join before
  NetState applies them) is built again on `ModShips.ModelsChanged`.
  **GoF3's effect terms on the glow layers** (2026-11-12, the user's request after the missed GoF3 ships: GoF3's effect vertex
  shaders, ae4_shaders): `GoF2/ModGlow` takes `_FxAngle` (on, min, max, absolute: |N.E| with E the eye's direction faded in
  between, AngleBlend), `_FxPulse` / `_FxPulseMode` (frequency, threshold, min, max; on, step, smooth, vertex offset:
  |sin((t [+ vertex red]) x f)|, [step], then smoothstep into min..max or clamped: Pulsate) and `_Billboard` (UV1 = the
  corner's view-space offset x length(MV (1, 1, 1) / sqrt 3): GoF3's sprites, whose vertices sit at their centre with
  a_pos2dOffset), all off by default (`ModMaterials.GlowTerms`, declared in the shader so a kit skin's copy keeps them). From a
  JSON material's `angleFade` / `pulse` / `billboard`, or a glTF material whose `extras` say `"additive": true`
  (`ModGlbImages.Glow`, `ModGltfMaterials` -> `ModMaterials.GlowFromGltf`: a ModGlow copy of its emissive texture x
  `intensity`, no lit material). The GoF3 importer bakes each effect's colour into that texture (`tools/gof3_fx.py`) and
  writes the rest. **A GoF3 material's own environment cube** (2026-11-12, the user's report: the Key Art Sutoe-Shii had no
  shine): GoF3ShipShader reflects `_GoF3EnvMap` (a 6:1 strip, `_GoF3Env` x 1 on, y its texel height) where a material has
  one (`environmentCube`, JSON or glTF extras; `ModMaterials.GoF3Environment`), reading its four blurs (RGBA, R the
  sharpest) by gloss as GoF3's ShipShader does ("Generic cube maps are monochrome and contain four blurriness levels
  separated into RGBA"; its ETC2 RGB cubes give A = 1, a flat full reflection for low gloss), else the place's environment.
  The place's sky too (2026-11-12, the user's choice over GoF3's cube alone, which ignored where the ship is): the system's
  reflection cubemap (`_GoF2ReflectionCube`, SkyReflection) at the gloss's blur tints that reflection by its hue, as much as
  the sky is bright there (a dark sky leaves GoF3's grey), and adds its light, so a sun or nebula shows on the hull.
  `ModHullLightingTests`.
  **Game shading** (2026-12-01, a modder's request: a reworked Phantom on the Phantom's own textures looked unlike it):
  a material entry's `"gameShading": true` (`ModMaterials.GameShaded`) copies a game ship's hull material (ship_001's;
  every game hull material is the same but for its maps: GoF2/Hull with `_NORMALMAP` and `_METALLICSPECGLOSSMAP`, no
  `_GOF2_PBR`, so the variant is in every build) and sets the entry's diffuse, normal and metallic map; opaque only, the
  PBR extras left out. A build without the originals has no game ship to copy: the PBR look then. Not yet seen in Play mode.
- **How a ship is seen** (`ModShipView`, 2026-10-24; GoF3's ship files): ships.json `"camera"` { distance, height,
  lookHeight, lookAhead } game units (`ShipData.chaseCamera`; `ModShipView.CameraOffsets` in `SpaceLevel`'s camera
  set-up and `PlayerHull.FitCamera`, the original's 1338 / 600 / 600 / -650 for a field left out; a hull over 150 m
  across keeps it too, shifted with its centred model, `PlayerHull.BigHullOffsets`: it was fitted to the hull before,
  so the builder's values changed nothing there, the user's report 2026-11-16; free flight's EVERSPACE 2 camera takes
  only distance and height, it looks along the ship),
  `"cockpit"` [x, y, z] (`ShipData.cockpit`, mount axes; `ChaseCamera.FirstPersonSeat` takes it, still behind the
  frontmost primary, not for the debug Big hulls), `"smoke"` up to 4 points (`ShipData.smokePoints`; `ShipSmoke` makes a
  smoke / fire pair at each, the rate and pool shared, the fire on the point) and `"explosionScale"` 0.25..20
  (`NpcShip.FighterExplosionScale`, mirrored by `NetProxy`; the player's death, `PlayerHealth`, and other players'
  ships, `NetPlayer`). The Mod Builder's ship page, **Camera and damage** (`ModBuilderView.BuildShipView`). The GoF3
  builder writes the cockpit and smoke from the hulls' `_cam` / `_damaged_NNN` helpers, the explosion from EffectScale /
  1.5 and the camera from the hull's length past 1400 units x CameraThirdPerson's distance (field 89702: 7 fighters, 8
  gunships). Tests in `ModContentTests`.
- **Engine effect** (`EngineFx`, ships.json `engineFx`, `CustomEngineFx`; the GoF3 Ships mod): Galaxy on Fire 3's engine at every
  exhaust mount in place of the glow discs (`BuildEngineGlow` without discs: the empty part marks the engines on / off) and the
  exhaust particles (`ShipExhaust` skips the ship), drawn as GoF3 draws it (next bullet). A mount's `fxScale` sizes it
  (GoF3's helper scale) and its `rotation` turns it (`ModHardpoints.MountTurn`; five Vossk hulls' engines 8.5-10 deg
  inward; an engine on the centreline keeps no sideways turn, the builder's `centreline_turn`). Removed 2026-10-24 (the
  user: "completely remove the imitations"): the remake's own imitation of GoF3's engines from PNGs, camera-facing flare
  and crossed cone cards (`coneProfile` / `coneFade` / `coneFlow` with `ModEngineFlow.shader`), a ribbon helix with a
  lightning texture and wavering ribbon streams, with per-part colours and the importer's tuning (`RACE_TRAIL`,
  `NOZZLE_FLARE`, `nozzle_tinted`...); old files' card fields are ignored. In git history before that date if ever
  needed. An engineFx still giving `glow` / `cone` / `spiral` / `trail` (a ship's, an exhaust style's) gets a mod warning
  naming the replacement (`ModContent.CheckEngineFx`: `meshes`, `trailParticles`; review of #168); a mod station's
  `engineFx` (`ModWorld.ParseMobile`, no mod to warn) isn't checked.
- **GoF3's engines as GoF3 draws them** (2026-10-24, the user's request: "decompile the GoF3 binary and use it";
  libgofm.so of the Android APK, Ghidra headless without auto analysis, `~/GOF2UnityRemakeMods/gof3_re`: the full
  analysis ran out of Java heap; the library is Thumb and Ghidra loads it at 0x10000). GoF3's resource ids
  (`ae::resource::getResourceId` 0x15fdad8): MurmurHash3_x86_128 of "/assets/<path>" with seed 1, the 64-bit halves
  xor-ed (importer `ae4_ids.py`), which resolves every texture a material names (the large flare's is
  `vfx_generic_lens_flare_000`, the core's `smoke_001`; before, "GUID only"). engineFx `"meshes":
  "fx/engines/<name>.json"` (+ `meshScale` 53.5, `meshGlow`; `Modding.EngineModel`, the importer's `engine_meshes.py`):
  each part of the engine scene (vfx/engines/<race>/vfx_engine_<race>_000, the capitals'
  vfx/engines/large/vfx_enigne_large_<race>) with its own mesh, place, textures, the options of the shader variant GoF3
  compiled for its material (read from the variant's GLSL in romfs shaders/: the material's own flags overstate them,
  e.g. the Vossk exhaust's DiffuseColor and the Terran exhaust's Colorize are compiled out) and its animations (the
  Nivelian spiral's turn, the Terran "ignite" burst on lighting and boosting, the capitals' "engines_off" flicker),
  drawn by `GoF2/ModEngineMesh` (`Resources/GoF2Mods`: GoF3's sprite, flow map, UV scroll, colourise 1 / 2, angle blend
  |N.E| / -N.E / N.E, pulsate, vertex wobble; computed on raw texture values, clamped and turned to linear as GoF3's
  8-bit gamma frame; the addition x the part's `intensity` before the clamp, `_Intensity`: GoF3's ship viewer shows them
  brighter than the formula (a bloom none of its shaders holds), matched by eye against clips of the Argus, Moornta and
  Shamash rotating there: 4 for the Terran and capital engines, the Nivelian / Inouac flare 1.5, plume 2, helix 5, the
  Vossk flare 1.5 and plume 5, the importer's `INTENSITY` table; linear-light blending was tried and dropped: it lost
  the dim helix; an exhaust style's colours as `_Tint` per renderer, each pixel's hue replaced and its smallest channel,
  its white, kept: the second colour on the helix (a part named "...spiral" or `"tint": "second"`) and the Fork
  particles, the first on the rest), in the engine frame (+z backward: the holder's z scale negative), each exhaust by
  its fxScale, warped to its outline (not sprites), 0.6 x long at idle. GoF3's trails / contrails / booster flash
  (`trailParticles` / `contrailParticles` + `contrails` / `boostParticles`, `Data.CustomForkEmitter`; importer
  `fork_psb.py`): the Fork Particle Studio .psb emitters each ship's VfxList names (Trail* at the engine helpers,
  Contrails at the contrail helpers; not the buffs), decoded from the Fork runtime (chunks: a 256-byte name, +0x100
  size, +0x104 data, +0x108 type; EData: colour keys +0x10.., key times +0x50 / 0x54, life +0x58 / 0x5c, speed +0x60 /
  0x64, sizes +0x6c.. / +0xb8.., mid time +0x78, rate +0xcc, max +0xe4) and run as Fork runs them
  (`EngineFx.UpdateFork`): still particles born at the rate along the path moved, quads facing the camera stretched
  along the wake, each x N^1.2 (N its overlap: GoF3 sums the streaks in its gamma frame, `_VertexGain`), none while the
  ship stands still (`EngineFx.MinWakeSpeed` 2 m/s: parked in the Customize preview they piled into a blot on the
  nozzle, which GoF3's viewer never shows). Checked in Play mode: the Manticore and a capital freighter (body, core,
  flare per nozzle), the Moornta and Argus flying with their wakes, the Argus, Moornta and Shamash in the Customize
  preview and the three races' capitals in space. Tests `EngineModelTests`.
- **GoF3's engines bend in turns** (2026-11-04, the user: "bend them like ES2's"; the remake's, not GoF3's): GoF3 keeps them
  rigid on the hull (`ECS::EngineAttachmentSystem::tryToAttachEngines` places each engine scene once at its helper, its
  position, turn and scale, and never again; only the Fork trails, world space, lag; `engineSteer` / `engineThrottle` /
  `engineAccel` are the engine sound's parameters). On the player's ship in space `EngineFx` bends them as EVERSPACE 2 bends
  its flames (`EngineFlame.SteerBend`: the tip against the velocity, x the thrust's forward share, at most `SteerShare`
  0.16 of the length at `SteerTopSpeed` 100 m/s; the input eased as `EngineFlame` eases it, `PilotInput`): each vertex
  u^2 x that x L in world space, u its way 0..1 from the nozzle to the parts' far end (`GoF2/ModEngineMesh`'s `_SteerBend`,
  `_BendOrigin`, `_BendAxis` per exhaust; L from the parts' rest bounds, x the holder's length that frame), a sprite (the
  glare) with its centre; the parts' bounds grown by the bend. NPCs, mobile stations, the Customize preview and the Fork
  particles don't bend. Not yet checked in Play mode (another session had the Editor).
  **The turn's own bend** (2026-11-17, the user's video of a Shotér Paah in the original flight: three Nivelian helixes
  rigid through every turn): that bend follows the drift alone, and the original flight has none (the ship flies where its
  nose points: the offset lay along the flame and only lengthened it). Added to it, for `EngineFx` and `EngineFlame` alike:
  `EngineFlame.TurnBend`, the tip where the nozzle pointed `TurnLag` 0.15 s ago, -(spin x back) x 0.15 of the length, at
  most `TurnShare` 0.25 (~95 deg/s), toward the inside of the turn; the spin measured from the model's rotation each frame
  (`TrackSpin`: eased at 12 / s, a turn of more than 12 rad/s in a frame a cut), so the autopilot's and a cutscene's turns
  bend them too; a roll about the flame's axis bends nothing. The same scope: the player's ship in space. Tests
  `EngineModelTests.ATurnTrailsTheTipTowardItsInside`. Not yet checked in Play mode.
- **Exhaust styles** (`ModExhausts`, a mod's `exhausts.json`; the guide's "Exhaust styles"): engine effects any ship can wear,
  picked in the hangar's Customize screen (`ShipCustomizePanel`'s Exhaust row and the style's two colour rows; with styles in
  the mods that are on every ship has the screen: `ModShipKits.CustomizationOf` gives a ship without other customizations a
  kit of its own with nothing else, `Kit.weaponColorRow` false). A style is a GoF3 `engineFx` (`EngineFx.Create`: GoF3's
  own engine meshes and particles; its colours, `_Tint` per renderer: every part but the helix, then the helix and the
  particles; "Original" GoF3's own) or a flame `model` with flame `materials` (an ES2 thruster: loaded with the mod
  ships as the one
  part of the style's own kit, `ModShips.LoadAll` / `EnsureExhaust`; per exhaust an instance named `exhaust_nozzle_N` at the
  mount, `MountTurn` x the style's `yaw`, scaled by its nozzle's size (below) against the style's `nozzle`, driven by an `EngineFlame` on
  the holder that blows each along its nozzle's -Z; colours: copies of the flame materials with `_EmissionColor` / `_BoostColor`
  at their own intensity; a flame style's boost cards are its own mod's ships' boost jets (`OwnShip`: the ship's key in the
  style's mod): on any other ship the holder's `EngineFlame.boostOverride` sets GoF2/ModEngineFlame's `_BoostOverride`, the boost
  cards stay hidden and the boost turns the main cards to the boost colour). The player's Exhaust size row (`exhaustsize=`,
  `ModExhausts.ParseSize`: 0.5..2 in 0.1 steps) multiplies each exhaust's fitted scale. Each exhaust takes its nozzle's outline
  (`ModExhausts.ShapesOf`, `NozzleShape`: the convex hull of the nozzle's geometry in the mount's plane, its area centroid as the
  centre, kept as `profile`, its radius at 32 angles; `FromPoints`): the mount's `outline` (game units, position_engine's axes:
  the GoF3 builder writes it from the nozzle's glowing surface, `engine_glows.engines`), else a mod ship's readable meshes with
  "nozzle" materials measured on the instance (`Measure`: vertices to the nearest mount; an ES2 hexagonal rear), else the mount's
  `glowSize` as an oval, else the game ship's measured glow (`nozzle_shapes.json`, x1.1: the glow sits inside the nozzle, median
  0.91 of the round size), else round (`NozzleRadius`). Sized by its mean radius; the shape itself: a flame model's meshes are
  copied per nozzle and bent to the outline (`Warp`: each vertex's distance from the axis x the profile's factor at its angle;
  freed with the holder's `EngineFlame.ownedMeshes`), an engineFx's parts (all but sprites) are spread to it (a mesh
  copy per shaped nozzle, `EngineFx.Warped`), centred on the nozzle. A GoF3 engine is also drawn longer than its width's
  fit by how much smaller the ship's nozzles are for its length than GoF3's hulls' (`ModExhausts.EngineLength`: GoF3's
  median nozzle is 0.062 of its hull, `Gof3NozzleToLength`; the Phantom's 25 on 940 game units, 0.027, so its plume
  x2.3; 1 on GoF3's own hulls, at most 3; a player's report on the Phantom, 2026-10-24: fitted across its small nozzles
  the plume was short for the ship. The stretch skewed GoF2/ModEngineMesh's angle blend while it was computed in object
  space: the glare and the body faded out seen a little from the side, only the helix left; it is computed in world
  space now. A sprite (the glare) is drawn `_SpriteBias` (1.6 GoF3 units x its scale) toward the camera: on the game's
  ships the near rim of the nozzle housing cut a dark crescent out of it seen at an angle (the Betty, the Phantom).
  Tested on a spread of ships (2026-10-24): the Betty, Phantom, Inflict, ship 7, Groza, Veteran (also with the Terran
  capital drive: large, very bright plumes), S'Kanarr, 45, 55, two ES2 ships. Its exhaust points do sit at the nozzle
  exits: measured, the hull ends 0.11 m in front of the Phantom's mount). Checked in Play mode: ship 7's wide nozzle
  blocks (both styles fill them), an ES2 Sentinel's hexagon (measured
  from its nozzle meshes) with a GoF3 drive, the Moornta's GoF3 outlines with an ES2 thruster. `NozzleRadius`: a mount's
  `glowSize`, a mod ship's `engineGlowRadius`, else 55 game units x the game
  ship's exhaust anchor scale (`turretAngles`). An `outline` is used only when plausible against the mount's `glowSize` (mean
  at least half of it, centre within 1.5 x it; `ModExhausts.Plausible`; the builder writes no others, `outline_plausible`):
  the Vossk hulls' outlines were slivers of a few lit texels of their nozzle rings (the Shaan'ra-Grth's 1 unit wide, 18 off
  its mount), which shrank any style on them to nothing. Sizes (2026-10-17): every source but one measures the whole nozzle
  (the game ships, ES2's nozzle meshes); the GoF3 builder's `glowSize` / `outline` are the hottest core of the nozzle's glow,
  1 to 5 x smaller (the Atauno Rheep's 16 units in its ~90-unit hexagon). An `engineFx` now says which nozzle it is drawn
  for (`nozzle`, game units, default 87; `CustomEngineFx.NozzleRadius`), measured by the builder on the hulls from
  behind (`ENGINE_NOZZLE`: Nivelian 60 (its exhaust's 87 fills its nozzles, but as a style on the Phantom it was the
  smallest of the three, its glare dimmer: 87 / 1.45 by eye, the user's report); Terran 100, the Argus' 75-110 under a
  138 exhaust; Vossk 45, the K'ssshar Ka's ~46 and the Shaan'ra-Grth's ~34 under a 138 exhaust; the others their exhaust
  mesh's radius, Inouac 138, the capital engines 108-117); on a ship with an `engineFx` of its own that gives a `nozzle`
  the shapes
  are scaled to it (`FitToOwnEffect`: the median of mean / fxScale becomes `nozzle`; without one, a mod written before
  the field, the shapes are kept, each keeping its shape and its
  size against the others), and an `engineFx` style's default `nozzle` is its `NozzleRadius`: a GoF3 hull wearing its own
  race's style shows it exactly as its own effect, and the styles fit game, GoF3 and ES2 hulls alike (on GoF3 hulls they
  were a fifth of the size, on the Vossk ones next to nothing; with the exhaust's width as every engine's nozzle the
  Vossk hulls' were three times too big). Offered (`ModExhausts.For`,
  `Offered`, `Find(key, ship)`; the Customize panel takes the ship, `Apply` ignores a style the ship isn't offered): every
  style but a flame style on its own mod's ships (ES2's thrusters are cut from the ES2 ships' own rear parts, which choose
  their exhaust there). Checked in Play mode (2026-10-17): the Phantom (Nivelian drive, ES2 thruster), the Cronus (Terran),
  the Argus (Vossk), the K'ssshar Ka (ES2 heavy thruster), the Shaan'ra-Grth (Nivelian), the ES2 Sentinel (Terran; its own
  thruster refused), the Customize screen's Exhaust row on the Sentinel, a Vossk hull and the Phantom. Groups (exhausts.json
  `group` / `groupName` / `scale`, `Style.lead` / `members` / `ForNozzle`): flame styles of one mod with the same group are
  one choice, its first (`For` lists only leads, `Find(key, ship)` turns a member's key, an older build, into its group);
  each nozzle wears the member whose `nozzle` x `scale` is nearest its size on a log scale (the player's Exhaust size
  counted; the instance is named `exhaust_nozzle_<i>_<member>`). The ES2 importer groups its three thrusters as "EVERSPACE
  2 thruster" (`scale` 3.6, the kit scale: nozzles of 1.38 / 1.53 / 2.21 m): the game's ships take the light thruster
  (the Phantom, the Inflict), larger nozzles the heavy one (ship 7, the GoF3 hulls; the Cronus both). The build carries
  it (`exhaust=mod_id:id;exhaustcolor=;exhaustcolor2=;exhaustsize=`,
  `ModShipKits.Build`, kept out of `VariantAssembly`'s name like the weapon colour) and `ModExhausts.Apply` puts it on each model
  instance (the player's in `SpaceLevel` spawn / swap, the turntable and hangar guests in `StationLevel.SpawnShip`, other players'
  ships in `NetPlayer.BuildModel`): a holder `exhaust_style` under the engine glow part aligned with the ship's root (it goes with
  the engines), the model's own exhaust hidden (the glow part's renderers `forceRenderingOff`: `ShipController.UpdateEngineParts`
  only toggles `enabled`; a built-in `EngineFx` disabled; the model's `EngineFlame` `suppressed`, its own flames dark; no
  particles: `ShipExhaust` finds the holder's effect), the manoeuvring jets kept. The Customize screen runs the turntable's
  engines (`StationLevel.PreviewEngines` / `PreviewEngineDrive`, `Visuals.EnginePreview` read by `EngineDrive`, past the
  station's full-throttle cap: boosting while a boost colour row is selected, `ShipCustomizePanel.BoostRowSelected`). The GoF3
  Ships mod's builder writes GoF3's Nivelian (helix), Terran and Vossk drives with their trails and booster flashes and
  its three capital drives (`exhaust_styles`, `STYLE_TRAIL`, GoF3's engine colours as the palette); the ES2 importer
  three thrusters cut from one-nozzle rear parts (`exhaust_module`: the flame cards with their UV1,
  the main cards' nozzle ring at the origin, ES2's +X nose turned to +Z; ES2's exhaust palette). Verified in Play mode: the
  Nivelian helix and an ES2 thruster on the Phantom, a GoF3 Terran drive on an ES2 Sentinel (its flames dark), an ES2 ring
  thruster in custom colours on the GoF3 Moornta (its engine effect off, the boost cards in the second colour), the Customize
  screen's rows and the turntable preview; after the imitation was removed (2026-10-24) all six GoF3 styles on the
  Phantom (Original and recoloured: gold with a red helix), the Moornta's own engine. Not tested in multiplayer.
- **Textures / skins** (`ModTextures`, a mod's `textures/<game texture name>.png | .jpg`, e.g. `ship_028_terran_diffuse` for
  the Veteran's hull; `textures/<assembly>/<name>` for one model only, e.g. `textures/ship_028_terran/glow_terran.png`: the
  shared lights / engine glow on the Veteran alone, before the every-object file; the scope is `AssembledObject.ModScope`,
  its prefab's name taken in Awake, and such objects get their own material copies, keyed (scope, material); the builder's
  Skins tab offers "This ship..." / "All ships..." on a shared texture): replaces that texture on every assembled object
  using it (`AssembledObject.Awake` -> `Apply`: the
  object's renderers get cached copies of their materials with the mod's texture in `_BaseMap` / `_MainTex` / `_BumpMap` /
  `_MetallicGlossMap` / `_EmissionMap`; the game's material assets are never touched; when the mods change in a scene, the
  Mod Builder's skins, the objects there get the game's materials back before the copies go and the new textures once
  loaded, `ModTextures.Revert` / `ReapplyAll`: a cleared skin drew the hangar's other ships of that model magenta); `_normal` / `_metallic` names load
  linear; loaded with the rest (`ModMaterials.PreloadTexture`, `ModLoading`). **Per ship** (a mod's new ship on a game model,
  `"model": "gof2:<model>"`): `textures/ships/<ship id>/<name>` replaces the texture on that ship alone, the game's ship of
  that model and the others on it keep theirs (2026-10-17). `ModContent.ApplyShips` marks such ships
  (`Database.ShipOwnTextures`, `ModContent.HasShipTextures`), `Database.ShipAssembly` then hands out a copy of the model of
  their own, "<model>#ship=N" (`KitRules.ShipToken`; `ModShipKits.ParseShipCopy`, ParseSkinned = one with a skin;
  `ModShips.SkinnedTemplate` makes a plain copy under the holder; `VariantAssembly`'s skins of such a ship go on the model's
  name), whose instances' `ModScope` leads `ModTextures` to the ship's key (`ShipScope`: "<mod id>:<ship id>", keys
  "<key>/<name>"), then the scope's own, its model's (`ModelScope`, so `textures/<model>/` still reaches the copies), then
  every object's; `HangarShipShadow.Attach` takes the model's map for "#" names. Builder: the Skins kind lists the project's
  new ships on a game model (`ModProject.OwnsSkinOf` / `OwnSkinShip` / `ShipSkinScope` "ships/<id>"; builder.json "skins"
  keeps them by id, their number being this run's), each texture has one Replace into the ship's folder and its ✕ leaves
  the project's every-ship file alone; the Ship tab's **Its own textures…** opens it. Tests: `GameModelsTests`
  (`ANewShipOnAGameModelWithTexturesOfItsOwn`, `TheBuilderGivesAShipOnAGameModelTexturesOfItsOwn`). Not run in
  Unity yet. The rest verified in Play mode: a BountyBot
  (/make_skin_texture) Veteran skin on the hangar turntable (`Mods/veteran_skin`, git-ignored). The backdrop's planets, suns
  and rings too (#66, `Backdrop.Load` -> `ModTextures.Replace(material)`: their Resources/GoF2Backdrop materials aren't on
  assembled objects; the copy's texture clamped). A mod's `backdrop.json` (`ModBackdrop.StarPlanets`, the last mod in the load
  order with one wins) `{ "planets": "star", "planetGlow": 2, "planetFlare": 0.35 }` draws the retextured planets as stars:
  facing the camera with its roll, not mirrored, no ring, their core at `_CoreGlow` planetGlow under the remake's bloom, and
  looked at, the sun's flare at planetFlare of its strength (a slight swell, an additive horizontal streak of their own
  texture, `Body.starStreak`).
- **Loading** (startup lag, `ModLoading`, `UI.ModLoadingView`): everything the mods bring loads at once in the background
  from the main menu's start (and again when the mods change): every ship together (`ModShips.LoadShip`: the files read on
  worker threads, the textures decoded by UnityWebRequestTexture off the main thread (`ModMaterials.PreloadTexture`, into
  the cache `ModMaterials.Texture` reads; zip files copied out once by `ModInfo.LocalFile`, cache folder by the zip's date and
  size), glTFast's main-thread work for all of them in one `TimeBudgetPerFrameDeferAgent` (0.6 of a frame; the old
  `UninterruptedDeferAgent` built each model in one go), the stations and rooms (`ModStations`), the weapon fx
  (`ModWeapons`), the music tracks and sound effects (`ModAudio`, `ModMusic`, `ModSounds`), the texture replacements
  (`ModTextures`), then the ships' hangar shadows
  (`World.ShipShadowBaker.ModShipsBaked`, see "Station scene"). Textures are compressed to DXT1 /
  DXT5 with their mipmaps by a Burst job (`ModTextureEncoder`, van Waveren's real-time encoder, native buffers: Texture2D.Compress
  took 110-145 ms per 2048 px texture on the main thread, a managed encoder's garbage a 2 s collection) where the GPU reads
  DXT; elsewhere (phones) Texture2D.Compress, one texture per frame. The result is kept on disk (`ModTextureCache`,
  `persistentDataPath/ModCache/Textures/<mod id>/<hash>.tex`, the hash of the file's path, size, change time, linear and the
  kind of compression): a later start reads it back on a worker thread instead of decoding and compressing (five PR ships
  2.3 s -> 1.3 s; the first start writes it, 126 MB for their 65 textures); an uninstalled mod's folder goes on `Scan`.
  They start loading with the startup logos (`StartupSplash`); the menu's black splash after them shows "Loading mods"
  with a progress bar and the ship / track in progress until it is done (`MainMenu.WaitForMods`, then the title; not shown when
  the mods that are on bring nothing to load, `ModLoading.HasWork`: no mods or only quests), so does the fade before a
  game scene when the mods changed in the menu (Leave). Measured in the Editor with the five PR ships: 5.3 s with frames of
  100-180 ms before, 0.9-1.9 s after with smooth frames (two of 83 / 164 ms right after the menu scene's load).
  Faster loading (2026-10-11, measured with the GoF3 Ships mod: 79 GLBs, 329 textures, 24-thread CPU, Editor, from the
  ships' start): cold 5.25 -> 2.92 s, warm 1.2 -> 1.0-1.1 s with the hangar shadows done 0.1 s after the ships (were up to a
  second, one hull per frame; now hull reads until 3 ms of the frame, `ShipShadowBaker.PrebakeReadMs`), GCs 25 -> 12 cold.
  The encoder spreads a texture over the job workers (`IJobParallelFor`: the role's conversion per pixel row, each mip level
  per row, every block row of every level at once; one serial job per texture before) and does the metallic-roughness /
  normal conversion itself (`ModTextureEncoder.Remap`; `ModMaterials.Convert` on the main thread is now only the fallback);
  output byte-identical to the old encoder (all 329 cached files compared). Cached textures don't wait for a decode slot
  (`CacheSlots` 16 / phones 4; `DecodeSlots` now processorCount / 2, 4..12, phones 2), their data and the encoder's output
  stay native (`ModTextureCache.Entry.data` is a NativeArray read straight from the file; the cache file written from
  `Work.Data` on a worker thread: the 1-5 MB managed copies drove the collections), and uploads share a 4 ms budget per
  frame (`ModMaterials.UploadTurn`). `ModShips.Ready` asks `ModContent.AnyShipModels` (ActiveShips rebuilt every entry: ~200
  KB and 2 ms per call for 79 ships, three calls a frame from the loading screen). Left: the GLBs are read whole into
  managed arrays for glTFast (~430 MB for this mod, most of the warm load's GCs).
  Phones (no DXT): the same jobs encode ETC2 (`ModTextureEncoder.Target.Etc2`, ETC2_RGB / ETC2_RGBA8, cache kind "etc2";
  every OpenGL ES 3 / Vulkan device reads it) instead of Texture2D.Compress on the main thread, one texture a frame: the colour
  in ETC1's individual / differential modes, never T / H / planar, the table and indices chosen by each pixel's brightness
  offset, the alpha as EAC. Checked in the Editor with Unity's own ETC2 decoder (2048 px ship maps): RGB 33.1 dB (Unity's
  fast ETC2 32.9, normal 36.6), a normal map with X in alpha 30.3 / 53.9 dB (Unity fast 30.1 / 54.1); with 4 job workers
  and Burst safety checks off 34-41 ms per opaque texture with its mipmaps, 104-135 ms with alpha, off the main thread (Unity
  fast: 31-51 / 363-418 ms on it, the top level only); the whole loader forced through it built all 79 GoF3 ships. On a
  phone (S24 Ultra): the 79 GoF3 ships cold in 9.5 s, nothing compressed on the main thread, the hulls
  checked up close. Texture2D.Compress stays for a GPU that reads neither; a phone's old "gpu" cache files are no longer read
  (nothing deletes them).
- **EVERSPACE 2's structure layers** (remake 2026-11-04, the ES2 importer's warships.structure_layers; a material's
  `wear` / `wearNormal` / `wearNoise` / `grunge` and their numbers on `CustomShipMaterial`, `ModMaterials`; GoF2/Hull's
  `Es2StructureLayers` in HullForwardPass.hlsl, on while `_Es2Wear2.z` > 0): after M_Structures_Parent's compiled base-pass
  shader: the vertex alpha is the occlusion and the wear mask; the wear map (C_R_MT_H, linear) worn in where it is low,
  broken up by the noise, with its own normal; the grunge darkening and roughening; `baseRoughness` remapping the
  roughness map (0.5 = as it is); the rim x (1 + `rimBoost` (1 - N.V)^3). The vertex colour reaches the fragment through
  HullLitForwardPass.hlsl, URP 17.7's LitForwardPass.hlsl copied with the lines marked GoF2 (copy it again when URP is
  updated). The ModLit / ModSpec materials gain the new properties' defaults when Unity imports the shader. Landed 2026-11-06.
- **Chorus's layers** (remake 2026-11-11, the Chorus importer's NPC hulls; a material's `chorus` block, `ChorusLayersSpec` in
  Database.cs, `ModMaterials.ChorusLayers`; GoF2/Hull's `ChorusLayers` / `ChorusFarEmission` in HullForwardPass.hlsl, on
  while `_ChorusParams.x` > 0: 1 trim, 2 plating; `ChorusLayersTests`): Chorus's M_TrimLayersMaster, M_NPCShipTrimMaster
  and M_PlatingMaster after their compiled base-pass pixel and vertex shaders (the exporter's `shaders` command, d3dcompiler's
  disassembly; the importer's tools/npcs.py TRIM_SHADER has the formulas). A baked texture set over the lightmap UVs lost the
  trim sheet's detail (a 2K map over a 4 km warship: metres a texel), so the hull keeps Chorus's UV sets: UV0 the trim sheet
  (or plating), UV1 the tiling layer and dirt (Attributes .staticLightmapUV: mod hulls have no lightmaps), UV3 the palette
  (a new TEXCOORD3 attribute), both carried in Varyings .chorusUV. The palette PNG is LayerColors and LayerData side by
  side, read by texel (`LOAD_TEXTURE2D`, frac of the UVs: UE wraps it) so no filtering bleeds between swatches. The other
  maps take URP's slots, which the template's keywords (no detail, no occlusion) leave unread by Lit itself: _BaseMap the
  tiling diffuse, _MetallicGlossMap its RMO, _DetailNormalMap the tiling normal (in its own UVs' frame from the derivatives,
  as Chorus builds it, then reoriented onto the trim normal in _BumpMap), _OcclusionMap Trim AAO (R the accent mask),
  _EmissionMap Trim Emissive, _DetailAlbedoMap / _DetailMask the dirt; the dirt's roughness in _ChorusDirtRough. glTFast
  flips V, so the masters' emissive "UV shift" mask (UV3.v < 0) is UV3.y > 1 here. M_NPCShipTrimMaster's emissive is 2x up
  close; past Kicker Fade Offset (view depth) it fades to the kicker rim plus the emissive x Emissive Channel Distance Boost.
  Its dirt permutation (2026-11-11, the Disruptor's MI_TER_Disruptor_Trim_Emissive decompiled): the same mask, x the
  vertex alpha instead of its red, and the dirt covering the trim emissive (e x (1 - d)): `_ChorusDirt3` y / z
  (`dirtByAlpha`, `dirtOverEmissive`). Its "Accent 1 Contrast" (saturate(x (1 + 2c) - c)) is 0 on every wear instance:
  the fighters' accent formula stands for them.
  Kind "shell" (`_ChorusParams.x` 3, 2026-11-11, Chorus's Guilt; `ModMaterials.ChorusShell`, HullForwardPass.hlsl
  `ChorusShell`, HullInput.hlsl `ChorusShellFlow` / `ChorusShellPush`): M_Guilt_Shell after its compiled base, masked depth
  and vertex passes. Its flowing noise (two phases half a cycle apart, a triangle-wave blend) dissolves it
  (`ChorusShellClip`, with InterleavedGradientNoise for UE's screen dither) and pushes it out along its normals: in
  LitPassVertex and, since 2026-11-11, in the ShadowCaster, DepthOnly and DepthNormals passes too (Hull.shader's
  `HullShadowPassVertex` / `HullDepthOnlyVertex` (its own Attributes with the normal) / `HullDepthNormalsVertex` and their
  fragments; those passes at target 3.0 for the vertex texture read; the material turns `_ALPHATEST_ON` on with a
  `_Cutoff` of 0 so URP's passes carry the UVs, its own test never clipping).
  `ChorusIsShell()` (x 3 only, and only under `_GOF2_PBR`, 2026-11-30) gates the push:
  before, `x > 2.5` pushed the crystal and the tissue too, by their unrelated `_ChorusEmitG`. Its normal (the base pass's)
  is the noise map's red and green at the two flowed UVs as a tangent normal, blended as the noise, Unreal's green
  flipped (`_NORMALMAP` on). Slots: _BaseMap the mask (T_Guilt_A), _OcclusionMap the noise (and its normal),
  _DetailNormalMap the flow vectors (loaded as plain data), _DetailMask the phase, _EmissionMap the glow map that flows
  (`glow`; none: the mask). The Chorus importer's maps per the masked depth pass's five textures in the master's
  referenced-texture order (2026-11-11; before, each was one slot off): phase FlowmapRandomness (Noise_01), flow
  T_Guilt_Flow, noise asteroid_obsidian_rock_000_norm_spec_diff, glow its _ao, mask T_Guilt_A.
- **Chorus crystal and tissue** (remake, 2026-11-11, two more Chorus layer kinds from their compiled base passes; GoF2/Hull
  `ChorusCrystal` (`_ChorusParams.x` 4) and `ChorusTissue` (5) in HullForwardPass.hlsl, `ModMaterials.ChorusCrystal` /
  `ChorusTissue`; the far kicker skips both, its vectors carry their numbers). Both reuse the template's slots (no new
  samplers; the slot map is in each function's header) and turn `_NORMALMAP` on for the tangent frame. Crystal
  (M_JTU_Blend, MI_JTU_Blend / _LocTRN): surfaces A / B mapped by the object-space position (cm) on the tangent and
  bitangent / their world scales; the blend from the vertex colour's red, a 3-octave value-noise turbulence (Unreal's
  noise texture stands in) and the breath, height-blended against A's mask by VC Transition Softness; macro tint and
  roughness; overlay with the inner variation (green) read through the vein heightmap's parallax and the normal's tilt;
  the glow variation x Inner Glow x the breath (CA_BaseVFX row: R glow, G blend) x each surface's mask and intensities.
  A Breath Interval of 0 (the Prophet's) holds the breath at the row's start. Tissue (M_JTU_Faceless): the formula above
  `_faceless` in the importer, with the ice scrolling 0.1 a second, the parallax and fresnel per pixel and the breath
  rippling from the origin; its warp-in dissolve edge left out (the remake's `warpIn`). Its core permutation (Enable Core,
  2026-11-11, MI_JTU_OmenDroneCore's compiled base pass: the Omen drones' and bat swarms' cores) adds m x (the glow +
  saturate(N.V)^Inner Contrast x Inner Core Color), m = saturate(1 - |p - Sphere Offset| / sphere radius) (object space,
  cm, as the breath's) x Thickness.r x (1 - (0.04 + 0.96 (1 - N.V)^5)): `coreColor` / `coreContrast` in `_ChorusAccent`,
  `sphereOffset` / `sphereRadius` in `_ChorusDirt` (both unused by the tissue otherwise). Tests in `ChorusLayersTests`.
- **Skinned mod ships** (2026-11-11, ships.json `skinned`; `CustomShipData.skinned`, `ModShipBuilder.KeepSkinned`): the
  model's SkinnedMeshRenderers are kept (updateWhenOffscreen, its arms swing past the bind pose's bounds) instead of
  `FlattenSkinned`, so `animations` play on the bones (Chorus's Guilt: a soft skin, 26 joints, its 42 s idle). Measuring,
  collision and the LODs (AutoLods takes MeshFilters only: none for it) read or skip the bind pose.
- **Quantized models** (2026-11-11): glTFast 6.20 reads KHR_mesh_quantization (`GltfImport`'s supported extensions), so a
  mod model may carry its normals and tangents as normalized bytes and its vertex colours as normalized unsigned bytes
  (the Chorus importer's stations, `glb.save(quantize=True)`: a third smaller, as Unreal itself keeps them); `ModGltf`
  needs nothing for it. The test assembly references glTFast for it. Tests `ModGltfQuantizedTests` (a `[UnityTest]`
  loading a quantized triangle through `ModGltf.Load` / `InstantiateMain`).
- **Image formats** (`ImageImport`): every mod image (ModMaterials' `Texture` and background `PreloadTexture`, so skins,
  portraits, icons, hull textures, planets / suns / skies; ModInfo's preview; ModTextures' file list) and the Mod Builder's
  pickers (which store a picked image as PNG) read PNG / JPG by Unity's decoders and TGA (plain / RLE), BMP (8 / 24 / 32-bit),
  DDS (DXT1 / 3 / 5, ATC "ATC " / "ATCA" / "ATCI", uncompressed; not DX10) and the game's `.aei` by its type byte, as the
  engine's loader maps it (the function before `TextureCreateFromFile`): raw RGBA 1 / 3 / 0x81, ETC1 0x14 / 0x16 / 0x17 /
  0x40 / 0x42 (Android), PVRTC 2bpp 0x0d / 0x0f and 4bpp 0x10 / 0x12 (iOS), ATC with explicit alpha 0x11 / 0x13, DXT1 0x20 /
  0x22, DXT3 0x21 / 0x23, DXT5 0x24 / 0x26 (PC); bit 1 = mipmaps, only the top level read; the engine has no ATC RGB (4bpp)
  kind. They are decoded by its own decoders (`DecodePixels`, worker-thread safe, by magic; TGA by extension). Until
  2026-10-23 the .aei types past ETC1 were guessed by the data's size, so an iOS PVRTC texture (a player's
  `tex_mido_ships.aei`) came out as DXT1 noise. Verified: each format against a reference image (size, orientation,
  colours, alpha), a PC `.aei` skin identical to an independent decode and shown on the turntable through the background
  loader; PVRTC 4bpp on that iOS file (the Midorian ships' atlas, identical to an independent Python decode); PVRTC 2bpp
  and ATC only against hand-built blocks (`ImageImportTests`), no real file.

- **Animated textures** (remake, 2026-12-01, the user's wish after the Discord suggestion "A weapon has multiple visual
  effects": animated textures "not just for weapons but also ships and anything else"; `ModAnimatedTextures`,
  `GifDecoder`, `ModAnimatedTextureDriver`): `ModMaterials.Texture` (and `PreloadTexture`) hands a GIF, a .webm / .mp4 or a
  PNG / JPG that mod.json `"animatedTextures"` names (`{ "<file>": { "sheet": [c, r], "fps": 12, "frames": n } }`,
  `ModManifest.Sheet`; a bad entry is a warning and a still, `ModManifest.warnings` -> `ModInfo.Warnings`) to
  ModAnimatedTextures: one texture the size of a frame, into which the frame due is copied on the GPU
  (`Graphics.CopyTexture`, whole frame with its mips) by a hidden DontDestroyOnLoad object's Update (`Tick(Time.time)`), so
  every material taking the file animates unchanged (materials, skins / ModTextures, weapon sprites, particle images, the
  shield look). Frames are made once: GIF decoded in the background (`Preload`; global / local tables, LZW,
  interlacing, delay (< 2 cs plays at 10, as browsers), transparency, disposal 2 / 3; at most 256 frames), a sheet split on
  the CPU (rows from the top left); each frame RGBA32 with mips, compressed when its sides are multiples of 4. A video:
  Unity's VideoPlayer (APIOnly, URL from `ModInfo.LocalFile`, looping, no audio, GameTime) blitted into a render texture
  with mips made, then copied; the texture starts 4 x 4 black and is `Reinitialize`d to the video's size at its first frame
  (kept readable for that). Not covered: `readable` textures, Android's normal-map layout, images inside a GLB.
  `ModMaterials.Release` releases them. ModTextures' file list and the builder's skin lookups take .gif / .webm / .mp4;
  the builder's `PickTexture` keeps them as they are (by their first bytes). Tests `AnimatedTexturesTests` (a Pillow-made
  GIF, interlaced rows, the frame clock, a sheet and a GIF as frame-sized textures, a bad entry); checked in the Editor:
  the GIF's and the sheet's frames read back from the GPU after `Tick` (red, then the second frame's blue), and in Play
  mode a 2 s red / blue .webm read back blue, red, blue a second apart at 64 x 64 with 7 mips.
  Blinking lights on game ships (2026-12-01, the user's question): a game ship's lights are its `*_lights_add` mesh on the
  race's glow atlas (GoF2/Additive), so a per-model `textures/<model>/glow_<race>` sheet recolouring the lights' UV patch
  per frame makes them blink. Most ships' `*_engine_add` meshes sample the same patch (the Veteran's lights sit at UV
  0.10-0.12 x 0.34-0.36 inside its engine strips 0.094-0.119 x 0.31-0.39); a scan of every main-pack ship (UV boxes of
  the lights against each other renderer's triangles on the same texture) found only ship_017 / 027 / 033 / 034 / 036
  terran (and cargo_003_terran, battleship_terran) with lights on a patch of their own. Seen live on the title screen
  (ship_036 under the menu camera, red / green / blue under the bloom).
- **Chorus portals** (remake, 2026-11-11, for Chorus's jumpgate): a material's `"portal"` block (`ChorusPortalSpec` in
  Database.cs, `ModMaterials.Portal`, GoF2/ChorusPortal in Resources/GoF2Fx) after Chorus's FTL portal's compiled shaders:
  M_FTL_Portal's base pass (a bump offset by HeightRatioInput x the spherical gradient along the view, the UVs to polar
  coordinates about the card's middle x (1, Tiling V) scrolling by Panning V, T_main there ^ Structure Power x Structure
  Mult into a CA_BaseVFX row, x FadeInAndOut, additive) and its distortion pass (SphericalNormal_001 zoomed about the
  middle by frac(t x VeinPulse_speed) x B - 2, plus T_Circle_N, in view space, x (IOR - 1) x the gradient's mask squared;
  here a pass before the veins sampling URP's opaque texture at that offset x `refraction`, blended in by the mask, as
  Chorus's screen offsets aren't the remake's: the scale is the remake's own); M_FTL_PortalGlow (T_Gradient_Vertical_04 at
  -UV, lerp(Color1 x g, the curve, LerpColorParm) x g, additive). `World.PortalRefraction` switches the opaque texture on
  for the main camera while a gate with one is in the orbit (`OrbitBuilder.SpawnJumpgate`, `Flight.OpaqueTexture`).
  Kind `"core"` (2026-11-11, Guilt's core: MP_Guilt_Core_Radial_02 on M_Warpin_Omen_Portal, its compiled translucent base
  pass): the card's UVs about its middle pinched by `pinch` (Threads Pinch Max: d x (1 - max(edge, 0))^pinch, edge
  1 - 2|d|), in polar coordinates x (`tilingU`, `tilingV`), `noise` (the threads, R) read there panned by (`speedU`,
  `panningV`) and by (-`speedU`, `panningV`) + 0.5, added; the core g = 1 - e^-(2.333 edge)^2, g^`corePower` x `coreMult`;
  the colour `curve` at threads + core (x `fade`); the alpha saturate((threads + threads^`threadsPower` x `threadsMult` +
  core) x g) - (1 - `masterAlpha`), faded within `depthFade` (game units) of the scene behind it (the camera depth
  texture; none on mobile: no fade); alpha-blended (`_SrcBlend` / `_DstBlend`, the other kinds stay added). Its UV
  distortion (off on Guilt) and CompAmount (Chorus's auto-exposure compensation) are left out. No refraction pass.
  Tests `ChorusPortalTests`.
- **Wrecks that break apart** (remake, 2026-11-11, after Chorus's wrecks: SK_*_Wreck skeletal meshes, a bone a piece, flung
  apart by their ABP_Explosion_* blueprints' ExplosionPhysics node, a C++ node whose impulses aren't in the assets):
  ships.json `"wreck"` (`CustomWreck` in Database.cs: model, seconds 6, speed 1, spin 1). `ModCrates` loads its model with
  the crates (`wreckKeys`, painted with the ship's `materials`; `InstantiateWreck` at the hull node's world pose and
  scale: ModShipBuilder's "hull" child carries the glTF scene's turn and size). `World.WreckBreakup` (`Spawn` / `Break`,
  `Step`): each renderer a piece, out from the wreck's bounds' middle at speed x length / 10 per second (x 0.6-1.4, a
  little scatter) plus the ship's motion, x2/3 a second, turning about its own bounds' middle, the two largest with a
  `ShipBurn` for the first half, shrunk about their middles over the last quarter, gone at the end. Hooked at the final
  explosion: `NpcShipDamage.UpdateDying` (not fixed objects, turrets or ships with the game's wreck; the dying fighter's
  tumble velocity, a freighter's none; the model hidden) and `PlayerHealth.UpdateDeath` (at 3 s). Local only (proxies
  explode plainly). Tests `WreckBreakupTests`. Chorus's own burn (2026-11-11, MF_WreckBurn's compiled base pass, M_WreckBurn
  / MI_MountWreck_Burn01): `"burnMap"` (its Burn_Noise, T_DamageSurface01_D, R) with `burnTiling` / `burnOffset` /
  `burnFalloff` / `burnTemperature` / `burnVertexRed` / `burnUv1`, loaded with the wreck (`ModCrates.WreckBurnMap`), set on
  each hull piece's block (`_WreckBurnMap`, `_WreckBurn`, the temperature in `_WreckBurnColor.a`): b = saturate((saturate(R
  + offset) x saturate(1 - vertex red) - (0.975 - the burn amount)) x falloff), so the burn shrinks onto the map's highs as
  it cools; its glow Chorus's Planckian-locus blackbody at b x T x (b T / 2500)^4, scaled so a full burn's brightest
  channel is `burnColor`'s; the burnt part rough. The cut keeps the value noise (no UVs in the depth passes); the burn's
  map is the wreck's first material's (the trims' over UV1, Burn_Noise_UseUV1; M_WreckBurn's over UV0).
- **Chorus flowing lava** (remake, 2026-11-11, Nimika Prime's broken planet's core: M_BrokenPlanet_Core's compiled base
  pass): a material's `"lava"` block (`ChorusLavaSpec`, `ModMaterials.LavaFlow`) adds GoF2/Hull's `LavaFlow` to the
  emission of an ordinary hull material (its surface baked as before): two flowmap flows of the flow emissives (each two
  phases half a cycle apart, a time-offset map, a triangle-wave blend), mixed by the first's ^ 2nd core mask curve, x the
  part mask twice into a temperature, Chorus's blackbody there x the core mask (`HullWreckBlackbody`); `_LavaA`..`_LavaF`,
  three packed maps (`_LavaEmit`, `_LavaFlowMaps`, `_LavaMasks`), on when `_LavaE.w` > 0. Unreal's flow offsets turned
  to the remake's v-up UVs. The flowing normals stay baked. Tests in `ChorusLayersTests`.
- **Chorus shield shell** (remake, 2026-11-11, the player capital ship's Shield Overcharge: BP_Effect_Auxiliary_Shield_
  PlayerCapitalShip's P_Buff_Auxiliary_Shield_PlayerCapitalShip, one mesh particle of SM_PlayerControlledLargeShip_01_Shield in
  MI_Shield_PlayerCapital_Auxiliary on M_Shield, EmitterDelay 0.5, Lifetime 4.8, colour (0.7, 10, 3.025) x alpha 25 and
  its colour / alpha over life): ships.json `"overcharge"` (`CustomOvercharge`) and a material's `"shield"` block
  (`ChorusShieldSpec`, `ModMaterials.Shield`, Resources/GoF2Fx/ChorusShield.shader after M_Shield's compiled translucent
  pass; its formula in the shader's header: the ModulationMask (T_ShieldPattern_M) panned two ways, T_Mosaic_A over UV1
  turned, the reversed time ^ TimeExponent, the fresnel, a glow and a ring from the model's origin, the facing and
  backface scales, the camera and depth fades; additive; the flicker below StartFrizzHealthPercentage and CompAmount
  left out; the shell's distances in object space, the particle's pivot the model's origin). `ModCrates` loads the model
  with the crates (`overchargeKeys`, the ship's materials; `InstantiateOvercharge` under the hull node, inactive).
  `Flight.ShieldShell` (plain C#: `Show` / `Wrap`, `Step`, `LifeAt`, `TintAt` through `FxFlash.Sample`) shows it after
  the delay, sets `_ShieldLife` / `_ShieldTint` per renderer (a property block), and is gone at its end;
  `PlayerDevices` shows it on overcharge (`model.Find("hull")`), else `EmergencyBubble` as before. Tests
  `ChorusShieldTests`.
- **Shield look** (remake, 2026-12-01, Discord suggestion 2026-10-28, shton13275's "Custom Shield Textures and Impact
  Effects in Mod Builder", with Camera-Guy's flare colour, fade time and full / empty colours; the user: "build it"):
  ships.json / items.json `"shieldLook"` (`CustomShieldLook` in CustomShipData.cs, read from the JSON by
  `Modding.ModShieldLook` through `ModContent.ShipField` / `ItemField`: CustomShips and ItemEntry miss plain overrides).
  The mounted shield item's (category 9) look first, else the ship's; on only with `color` or `texture` (a builder
  round trip through JsonUtility fills an absent block with defaults). `Flight.ShieldLook` (a component on the model, the
  bubble a child): a generated UV sphere fitted to the model's mesh box x 1.3 (no axis under a quarter of the longest)
  x `size`, drawn by Resources/GoF2Fx/ModShield.shader (additive, `_Color` x pattern x (1 - N.V)^rim, Cull Back: no fog
  in the cockpit view). Driven only by the shield's share (`Step` / `ColorAt`, plain): a drop is a hit (whole-bubble
  flare, `flareMs`), 0 a break (`breakColor`, swells to 1.2 over `breakMs`, `breakSound`), back from 0 a restore (fades
  in over `restoreMs`, `restoreSound`; sounds are `ModSounds.Named`). Attached by `PlayerHealth.UpdateShieldLook` (model
  or shield item changed), `NpcShip` with its model (the ship's look only: NPCs carry no shield items), `NetPlayer`
  (`ApplyEquipment`: the owner's `shieldItem` network variable, the streamed `Shield` share) and `NetProxy` (the NPC's
  `netShield`). Not done: a mod's own shell model, a hit's position, flares on an overcharged shield (it takes nothing
  off). Mod Builder: `ModBuilderView.ShieldLookFields` (Ship page, a shield item's page). Tests `ShieldLookTests`.
  `"shape": "hull"` (2026-12-01, Spectre's "a slightly scaled up size of the hull instead of a bubble"): `BuildShell` puts
  a "Shield look shell" child on each MeshRenderer under the model's "hull" (every mesh when there is none), the same
  mesh with the shield material on every submesh; GoF2/ModShield's `_Inflate` pushes it out along the world normals by
  3 % of the longest side x `size` (x up to 2 during the break's swell); the texture over the hull's UVs (tiling square).
  Split normals open a seam at hard edges. Builder switch "In the hull's shape" (`mbShieldHullShape`).
- **Drift energy field** (remake, 2026-11-19, the user's "did we get forsakens drifting energy field in?" then "yes, write
  the drift field"): ships.json `"driftFx"` (`CustomDriftFx` / `CustomDriftPart` / `CustomDriftField` / `CustomFxMesh` in
  Database.cs; `World.ModDriftFx`; Resources/GoF2Fx/ChorusDriftField.shader). Chorus: BP_Player_Ship_Phoenix's "FX Drift
  Started" activates four Cascade systems and "FX Drift Recovery Started" deactivates them (its graph, the exporter's
  `CHORUS_SCRIPT=1`): DriftStartParticles_L1 / R1 (P_Drift_L / _R) on the skeleton's SCK_VFX_Drift_L2 / R2 sockets
  (BONE_SM_Phoenix_wingLow_l1 / r1), P_Drift_L_Top / _R_Top on L4 / R4 (wingBase_Top_l / r), so they ride the wings. Each
  has a dot (MI_Drift_Dot on M_Pulse_Glow, 1.2-1.3 s, again every 1 s), on the side ones 100 GPU sparks once (MI_Spark_Hit_GPU,
  a turbulence) and a light pulsing every 1 s (its brightness curve 0 -> peak -> 0: 0.06 on the explosions' scale), a
  refraction shock wave (left out) and the field: mesh emitters of SM_Drift_HalfSphere on M_Drift_MagnetField ("Bot" and
  "vertical" on the sides, "Top" on the top ones), emitted again every 0.2 s with a 0.2 s life, so a shell that stays.
  The Chorus importer (tools/drift.py) puts the four sockets into models/forsaken.glb as nodes on their bones and writes a
  part per system in that node's frame: the emitters through explosions.py's reader (its `cascade` option: emitters off in
  the editor left out, Unreal's EmitterLoops 0 as `"loop"`, bUseLocalSpace `"local"`, the Location start `"at"`), each shell's
  mesh baked into the node's frame (its Size per axis, MeshRotation as FRotator(Y, Z, X) turns, its Location; the mesh's X
  along the velocity under PSA_Velocity is no turn, the velocity being zero: my reading, unchecked in Chorus) as fx/drift/
  `*.json`. Its brightness the shield shell's rule (3 / the colour's peak: exposure 3 for (0.4, 1, 0.9)).
  - **The shader** (M_Drift_MagnetField's compiled translucent base pass, the mesh-particle pixel shader; its uniform slots
    from the 4.26 preshader bytes: 03 a parameter, 02 a constant, 24 append, 23 a component, 07 multiply; its textures by
    ReferencedTextures order through the uniform texture list): the formula in the shader's header. Two shock-wave bands
    (T_ShockWave_Rect_G) panned both ways, an ellipse mask (T_VFX_Masks_Ellipse) distorted by the first, a core line
    (T_Line_01) racing along u distorted by two fractal noises (T_Noise_Fractal_07), its glow x 26 at the shell's v edges, two
    background noises (T_Noise_Tiled03), the whole x (N.V)^1.6 (both faces), added. Left out: Exposure Compensation (0.4
    of the colour made exposure-independent), SelectionColor, the height fog.
  - **The remake:** `PlayerEngine` starts `ModDriftFx` as `FlightModel.Drifting` turns on and stops it as it turns off (with
    `ModShipAnimator.SetDrift`). Each part is a root on its node (`SetParent(node, true)`: it rides the animation, its world
    scale stays 1); emitters through `ModDeathFx.Build` (its new `loop`: Unity's main.loop, the particles still alive from
    earlier cycles counted; `local`: local simulation; `at`: the shape's position), lights through `FxFlash` (its new loop:
    a flash every `duration` until `StopLooping`; `at` its position); shells a MeshRenderer of the JSON mesh on the
    material (cached per mod and values). Stop: emitters stop emitting (their particles live out), lights end with their
    flash, shells go after 0.2 s, the roots after the longest life. The player's own look only (other players' ships and
    NPCs don't drift). Tests `ModDriftFxTests`; the importer's `DriftTests`.
  - **Not checked:** compiled with dotnet against the Library's assemblies (Game, Space, the tests); not run in Unity (the
    edit-mode tests included) nor seen in Play mode: the shells' brightness, size and place, the dots' camera-facing (Chorus
    locks them to X), and whether Chorus's shells really turn with the socket under PSA_Velocity. Left out: the refraction
    shock waves, the hull's own drift glow (the Drift_Emissive_ON / Off timelines on DMI_DriftEmissive's
    Emissive02_Multiplier), the supercharged Forsaken's drift (its own skeleton clips, not its effects).
- **Glow waves** (remake, 2026-11-11, Chorus's M_Phoenix glow lines, from its compiled base pass): a material's `"wave"`
  block (`GlowWaveSpec` in Database.cs, `ModMaterials.GlowWave`, GoF2/Hull's `GlowWave` in HullForwardPass.hlsl, on when
  `_WaveParams.x` > 0: x multiplier, y tiling, z speed, w the mask's channel; `_WaveMin` / `_WaveMax`; `_WavePattern`,
  `_WaveMask` linear). The pattern P over UV0 x tiling: phase = frac(P.g - P.b - time x speed), t = 1 - 2|phase - 0.5|,
  lerp(min, max, t) x t x P.r x mask x multiplier added to `surfaceData.emission` after the layers. M_Phoenix reads
  Emissive02 Min / Max there (its plain Emissive02 isn't in its uniforms), the Magnetic Plates Pattern
  (T_HexPatternNoise_01_A) x Magnetic Pattern Tiling, the emissive masks' green x Emissive02_Multiplier; left out: its
  world-space AFX pattern (scaled by a per-primitive value, 0 at rest). Its hit flash (2026-11-11, MF_HitEffect in the
  same pass): a material's `"hit"` block (`HitFlashSpec`, `ModMaterials.HitFlash`: `_HitFx` y radius m, z duration, w 1
  pattern / 2 none; `_HitColor`), HullForwardPass.hlsl `HitFlash`: the ring max(1 - |max(1 - d / (uR), 0) - 0.07| / 0.07, 0)
  plus (1 - N.V)^7 x saturate(1 - d / R), x (1 - u) x colour x min(((P(2uv) + P(turned 5uv)) / 2)^4, 1), P =
  T_Lu_Noise_29 (M_Phoenix's referenced texture 1) in `_WavePattern.a` (no 19th texture on the hull shader).
  `World.HullHitFlash` (PlayerHealth.OnHit on armour / hull hits) puts `_HitPos` on the hull's box toward the shooter
  (Target.lastHitVector) and ages `_HitFx.x` over the duration; rescans its renderers when the hierarchy changes. Maps preloaded with the ship's (`ModShips`) and stations' (`ModStations`). Tests in
  `ChorusLayersTests`.
- **Warp-in** (remake, 2026-11-11, Chorus's Omen tissue: M_JTU_Faceless's Driver, Edge Thickness 0.02, Edge Glow Color
  50 red): ships.json `"warpIn"` (`CustomWarpIn`); `NpcShip.Setup` starts `World.HullWarpIn` on a flying spawn (not a fixed
  object, turret or stationary ship) after the level's first 3 s. It runs HullWreck.hlsl's cut backward (`_WreckFx` y =
  1 - progress, w the edge; `_WreckBurnColor` half the colour, the shader doubling the edge) on renderers whose materials
  are all GoF2/Hull, rescanning while the hierarchy grows (async mod models), shadows off until whole; then cleared and the
  component removed. Chorus's WarpStretchFactor (the vertices stretched along the warp) is left out. Tests
  `HullWarpInTests`.
- **Wreck burn and disintegration** (remake, 2026-11-11, Chorus's MF_WreckBurn (Burn_Amount, Burn_Temperature 1500,
  Burn_Tiling 4) and the masters' Dissolve / DissolveWidth / DissolveBoost 2): `HullWreck.hlsl` (GoF2/Hull's
  `_WreckFx` x burn, y cut away, z pattern cells a unit, w edge width; `_WreckBurnColor`): two octaves of value noise in
  the piece's object space; the burn glows above smoothstep(0.75 - 0.35 a, 0.95); the cut clips under y in ForwardLit and,
  through `HullDepthOnlyFragment` / `HullDepthNormalsFragment` (the world position rebuilt from the pixel), the depth
  passes; its edge glows at 2x. `WreckBreakup.Paint` sets them per piece with a property block (pieces whose materials
  are all GoF2/Hull; BurnAt: cold by halfway, DissolveAt: from 0.6 of the life), shadows off once cutting (the shadow pass
  doesn't clip); others still shrink. Since 2026-11-30 on `WreckVariant` copies of their materials (`_GOF2_WRECK`: the
  effects are compiled into that variant alone, so the other hulls carry no discard; "No discard in the game's hulls" in
  space-scene.md); the warp-in wears them too and puts the ship's own back once whole. Tests: WreckBreakupTests (the
  passes compiled with ShaderUtil.CompilePass), HullWarpInTests.
- **Death effects** (remake, 2026-11-11, after Chorus's death effect configs and their Cascade explosions): ships.json
  `"deathFx"` (`CustomShipData.deathFx`, a JSON file: `CustomFxFile` / `CustomFx` / `CustomFxEmitter` in Database.cs).
  `World.ModDeathFx`: the files read once per mod revision (by ship); `SpawnMain` in place of `Explosion.Spawn` at the
  NPC's final explosion (`NpcShipDamage.UpdateDying`, not fixed objects; `explosion` left null, which reads as played
  out) and the player's (`PlayerHealth.UpdateDeath`), with the game's explosion sound (`Sfx.PlayAt`); `SpawnDying`
  `DyingCount` times at random moments of the tumble (`NpcShip.dyingFxMs`, scheduled in `OnDied` for fighters and
  freighters) at random points within 0.6 of the hull's bounds. `Build`: one ParticleSystem an emitter (bursts / rate,
  life, size, speed from a sphere or a zero-angle cone along +Z, Limit Velocity's drag, a custom emitter velocity for the
  inherited motion, rotation, size and colour over life, the texture sheet, the stretched renderer), on the mods' glow
  material (`ModMaterials.FromSpec` with an additive entry: the image as its emission map, the colour's brightness its HDR
  emission, the particles' colours the fade; cached by image and colour). The root destroys itself after its longest
  emitter. Local only. Tests `ModDeathFxTests`.
  `"blend": "alpha"` (Chorus's fireball smoke and impostor debris): `ModAssets.fxAlpha` (GoF2/AlphaBlend, the weapon
  smoke's; `_MainTex`, `_Color` the tint) instead of the additive glow, `sortingFudge` 10 behind the added fire.
  `"light"` (Chorus's lights-only emitters, ParticleModuleLight): `World.FxFlash`, one point light an emitter (not the
  particle Lights module: its light template would be a scene object), its range x size over life, colour / alpha over
  life, from its first burst; `ModDeathFx.Play` spawns it instead of a particle system.
  `"trail"` (`CustomFxTrail`, Chorus's SpawnPerUnit emitters on another's particles, LocationEmitter): a child system made by
  `Build(asTrail)` with `rateOverDistance` 1 / every, added as a Birth sub-emitter (InheritNothing); no image: the parent's
  renderer `None`. `"noise"` (Chorus's VectorFieldLocal turbulence): Unity's noise module, strength x scale, frequency 1 / cell.
- **Chorus rifts** (remake, 2026-11-11, for the Chorus rift look and Nimika's dormant rift): a material's `"rift"` block
  (`ChorusRiftSpec` in Database.cs, `ModMaterials.Rift`, GoF2/ChorusRift in Resources/GoF2Fx) after M_PortalRift_2's
  compiled base pass (MI_PortalRift_2_LocAST_Outside's parameters as the defaults; its uniform slots decoded from the
  preshaders): two T_HeroRift_Tileable samples (one at v^Acc_pow_Main, one offset ^ pow x mul) and their product x v^9 (the
  red centre, x mul_RedCenter), T_Cloud_03's R pushed along the view by its G (a bump offset, Height Ratio), an N x N
  flipbook of T_Lightning_Random over UV0 x T_CloudMask over UV1 pulsed by two T_NoiseStrip_B reads, the obsidian rock as the
  dark background where the sum is under 1; colour lerp(Color Outer, Color Inner) x the sum plus those, opacity from
  v^pow_Gradation; additive. The hard-wired textures (T_NoiseStrip_B, T_Cloud_03) come from the material's referenced
  textures by their slot order. Its vertex shader's world position offset (2026-11-11, decoded from the VS:
  normalWS x T_Noise_Tiled04.R at UV x (ucoord_WP, Vcoord_WP) + t x (Upannel_WP, Vpannel_WP) x saturate(5 v (1 - v)) x
  WP_Strenth, in world cm): `wpoMap` / `wpo` (the strength in the model's units: the importer divides by the actor's
  scale), applied in object space along the normal. `"mode": "bottom"` (2026-11-11): M_PortalRift_BOTTOM's base pass
  (MI_PortalRift_2_RFA_Outside, LocRFA's vortex: the Rift from inside): the same layers but Emmisive_Color for the blend
  and the clouds (no g^2), Base_Color for the rock, the bolts and the cloud lightning not x r, translucent (`_SrcBlend` /
  `_DstBlend`) with its depth fade (Dapthfade, `SampleSceneDepth`; without a depth texture on a non-reversed-Z device
  none) and camera fade (Fade Offset / Length); its D x cb2[0].x (a parameter collection) taken as 1. Left out: the
  fog, the pre-exposure (`exposure` instead: the importer's 0.4 puts the vortex's 99th-percentile brightness, about 5 in
  Chorus's units, near 2). Tests `ChorusRiftTests`.
